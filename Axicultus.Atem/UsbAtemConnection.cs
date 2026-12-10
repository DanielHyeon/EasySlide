using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Axicultus.Atem;

/// <summary>The SDK calls the USB connection makes, so its state machine can be tested without the SDK.</summary>
internal interface IUsbSdk
{
    /// <summary>
    /// Connects over USB ("" address), or to the IPv4 address over the network, blocking for as long as the SDK takes. Called
    /// on the SDK thread. The two callbacks may come on any thread until the switcher is disposed.
    /// </summary>
    UsbConnect Connect(string address, Action programInputChanged, Action disconnected);
}

/// <summary>A connected switcher. All calls on the SDK thread.</summary>
internal interface IUsbSwitcher : IDisposable
{
    /// <summary>The program input id, 0 when the SDK cannot say.</summary>
    long ProgramInput();

    bool SetProgramInput(long input);

    // a068: the media pool, media player 1 and the keyers (null or false: could not)

    AtemVideoSize? VideoSize();

    /// <summary>Each still's name, null where the slot is empty.</summary>
    string?[]? StillNames();

    /// <summary>
    /// Starts uploading premultiplied BGRA rows into the 0-based still slot. The SDK's answers are handed to
    /// <paramref name="post"/> to run on the SDK thread; <paramref name="done"/> is called there once, with null when it was
    /// uploaded, else why not.
    /// </summary>
    void Upload(int index, string name, byte[] pixels, int width, int height, Action<Action> post, Action<string?> done);

    AtemPlayerSource? PlayerSource();

    bool SetPlayerSource(AtemPlayerSource source);

    AtemKeyerState? Keyer(AtemKeyer keyer);

    bool ApplyKeyer(AtemKeyer keyer, AtemKeyerState state);

    bool SetOnAir(AtemKeyer keyer, bool onAir, bool auto);
}

/// <summary>A switcher, or why there is none.</summary>
internal readonly record struct UsbConnect(IUsbSwitcher? Switcher, AtemFailure Failure = AtemFailure.None, string? Detail = null);

/// <summary>
/// The one MTA thread that makes every SDK call, for the life of the process: atem-sweep, the one program known to work
/// with the real SDK, never uninitialises COM and keeps one discovery object, and notes that the process crashes when
/// COM goes away while the SDK's threads wind down. Connections come and go on top of it.
/// </summary>
internal sealed class SdkThread
{
    private static readonly Lazy<SdkThread> SharedThread = new(() => new SdkThread());
    private readonly BlockingCollection<Action> _work = [];
    private readonly Thread _thread;

    internal SdkThread()
    {
        _thread = new Thread(Run) { IsBackground = true, Name = "ATEM SDK" };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    /// <summary>Created at the first USB use, never ended.</summary>
    internal static SdkThread Shared => SharedThread.Value;

    internal bool IsCurrent => Thread.CurrentThread == _thread;

    internal void Post(Action work) => _work.Add(work);

    private void Run()
    {
        foreach (var work in _work.GetConsumingEnumerable())
        {
            try { work(); }
            catch (Exception) { } // each connection reports its own failures; nothing may end this thread
        }
    }
}

/// <summary>
/// The program input of the ATEM on USB, through Blackmagic's SDK, on the <see cref="SdkThread"/>; the SDK's callbacks
/// only queue work for it. A connection that drops is not taken back by itself: over USB the last program to connect
/// takes control, so retrying would fight ATEM Software Control. Only "no switcher answered" and a connect that took
/// too long are retried, every 30 s. While a connect that took too long is still inside the SDK, nothing else is
/// queued: the status stays "timed out" and the next attempt starts, with its own time limit, once that call returns.
/// </summary>
/// <remarks>
/// a068: given an address, the same connection reaches a network ATEM through the SDK, for the media pool of a network ATEM
/// (the camera buttons keep their own UDP connection, <see cref="NetworkAtemConnection"/>). Its failures keep their USB
/// names: "no switcher answered" is retried every 30 s, a dropped connection is not taken back by itself.
/// </remarks>
internal sealed class UsbAtemConnection : AtemConnectionBase, IAtemMediaPool
{
    internal sealed record Timing(TimeSpan ConnectLimit, TimeSpan Retry, TimeSpan DisposeWait)
    {
        internal static Timing Default { get; } = new(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(1));
    }

    private readonly object _gate = new();
    private readonly IUsbSdk _sdk;
    private readonly Timing _timing;
    private readonly SdkThread? _givenThread;
    private readonly string _address; // "" for USB

    private bool InvalidAddress => _address.Length > 0 && NetworkAtemConnection.Dotted(_address) is null;
    private readonly HashSet<Action> _calls = []; // each ends a call still queued or under way as failed
    private SdkThread? _thread;
    private int _attempt; // a connect that finds another number when it returns was abandoned
    private bool _pending; // a connect of ours is queued or inside the SDK
    private bool _again;   // connect once the abandoned one returns
    private Timer? _limit, _retry;

    // SDK thread only
    private IUsbSwitcher? _switcher;
    private int _switcherAttempt;

    /// <param name="address">"" for USB, else the IPv4 address of a network ATEM (four plain decimal parts).</param>
    public UsbAtemConnection(string address = "") : this(BlackmagicSdk.Shared, Timing.Default, address: address) { }

    /// <param name="thread">The tests' own; by default the process's <see cref="SdkThread.Shared"/>, taken at <see cref="Start"/>.</param>
    internal UsbAtemConnection(IUsbSdk sdk, Timing timing, SdkThread? thread = null, string address = "")
    {
        _sdk = sdk;
        _timing = timing;
        _givenThread = thread;
        _address = address.Trim();
    }

    public override void Start()
    {
        lock (_gate)
        {
            if (_thread is not null || Disposed) return;
            _thread = _givenThread ?? SdkThread.Shared;
            // (as the network connection: an address that is not four plain parts is refused, never sent)
            if (InvalidAddress) SetStatus(new(AtemState.Failed, AtemFailure.InvalidAddress));
            else BeginConnect();
        }
        Publish();
    }

    public override void Reconnect()
    {
        bool start;
        lock (_gate)
        {
            start = _thread is null;
            if (!start && !Disposed && !InvalidAddress)
            {
                if (!_pending) Post(ReleaseSwitcher);
                BeginConnect();
            }
        }
        if (start) Start();
        else Publish();
    }

    public override Task<bool> SetProgramInputAsync(int camera)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(camera, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(camera, 4);
        return Call(switcher => switcher.SetProgramInput(camera), false);
    }

    public Task<AtemVideoSize?> ReadVideoSizeAsync() => Call(switcher => switcher.VideoSize(), null);

    public Task<string?[]?> ReadStillNamesAsync() => Call(switcher => switcher.StillNames(), null);

    public Task<AtemPlayerSource?> ReadPlayerSourceAsync() => Call(switcher => switcher.PlayerSource(), null);

    public Task<bool> SetPlayerSourceAsync(AtemPlayerSource source) => Call(switcher => switcher.SetPlayerSource(source), false);

    public Task<AtemKeyerState?> ReadKeyerAsync(AtemKeyer keyer) => Call(switcher => switcher.Keyer(keyer), null);

    public Task<bool> ApplyKeyerAsync(AtemKeyer keyer, AtemKeyerState state) => Call(switcher => switcher.ApplyKeyer(keyer, state), false);

    public Task<bool> SetOnAirAsync(AtemKeyer keyer, bool onAir, bool auto) => Call(switcher => switcher.SetOnAir(keyer, onAir, auto), false);

    /// <summary>Waits on the SDK thread only for the frame to be filled: the lock and the transfer are answered by callbacks.</summary>
    public Task<string?> UploadStillAsync(int index, string name, byte[] pixels, int width, int height)
    {
        const string NotConnected = "not connected";
        lock (_gate)
        {
            if (Disposed || Status.State != AtemState.Connected) return Task.FromResult<string?>(NotConnected);
            var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            Action fail = () => result.TrySetResult(NotConnected);
            _calls.Add(fail);
            int attempt = _attempt;
            void Done(string? error)
            {
                lock (_gate) _calls.Remove(fail);
                result.TrySetResult(error);
            }
            Post(() =>
            {
                bool started = false;
                try
                {
                    if (Disposed || _switcher is not { } switcher || _switcherAttempt != attempt) return;
                    started = true;
                    switcher.Upload(index, name, pixels, width, height, Post, Done);
                }
                catch (Exception e)
                {
                    Done(e.Message);
                    throw; // (reported as the connection's failure, as any SDK exception)
                }
                finally { if (!started) Done(NotConnected); }
            });
            return result.Task;
        }
    }

    /// <summary>
    /// Runs the work on the SDK thread with this connection's switcher, if it is still the one connected when the work
    /// starts; <paramref name="failed"/> when it is not connected, or it is disposed before the work ends.
    /// </summary>
    private Task<T> Call<T>(Func<IUsbSwitcher, T> work, T failed)
    {
        lock (_gate)
        {
            if (Disposed || Status.State != AtemState.Connected) return Task.FromResult(failed);
            var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
            Action fail = () => result.TrySetResult(failed);
            _calls.Add(fail);
            int attempt = _attempt;
            Post(() =>
            {
                T done = failed;
                try { if (!Disposed && _switcher is { } switcher && _switcherAttempt == attempt) done = work(switcher); }
                finally
                {
                    lock (_gate) _calls.Remove(fail);
                    result.TrySetResult(done);
                }
            });
            return result.Task;
        }
    }

    /// <summary>
    /// Releases this connection's switcher on the SDK thread, waiting for that only <see cref="Timing.DisposeWait"/>: a
    /// hung SDK call must not hold the app. The thread itself goes on.
    /// </summary>
    public override void Dispose()
    {
        var released = new ManualResetEventSlim();
        SdkThread? thread;
        lock (_gate)
        {
            if (Disposed) return;
            Disposed = true;
            _attempt++;
            _limit?.Dispose();
            _retry?.Dispose();
            foreach (var fail in _calls) fail();
            _calls.Clear();
            thread = _thread;
            thread?.Post(() =>
            {
                try { ReleaseSwitcher(); }
                finally { released.Set(); }
            });
        }
        if (thread is not null && !thread.IsCurrent) released.Wait(_timing.DisposeWait);
    }

    /// <summary>Under the lock. Queues a connect unless one of ours is still queued or inside the SDK.</summary>
    private void BeginConnect()
    {
        _retry?.Dispose();
        _retry = null;
        if (_pending)
        {
            if (Status.State != AtemState.Connecting) _again = true; // the pending one was abandoned
            return;
        }
        QueueConnect();
    }

    /// <summary>Under the lock.</summary>
    private void QueueConnect()
    {
        int attempt = ++_attempt;
        _pending = true;
        _again = false;
        SetStatus(new(AtemState.Connecting));
        _limit?.Dispose();
        _limit = new Timer(_ => Guard(() => TimedOut(attempt)), null, _timing.ConnectLimit, Timeout.InfiniteTimeSpan);
        Post(() => Connect(attempt));
    }

    /// <summary>Work for the SDK thread; skipped once this connection is disposed. A failure fails this connection.</summary>
    private void Post(Action work) => _thread!.Post(() =>
    {
        if (Disposed) return;
        try { work(); }
        catch (Exception e)
        {
            lock (_gate) if (!Disposed) SetStatus(new(AtemState.Failed, AtemFailure.Unexpected, 0, e.ToString()));
            Publish();
        }
    });

    /// <summary>For timer callbacks: an exception on a pool thread would end the app.</summary>
    private void Guard(Action work)
    {
        try { work(); }
        catch (Exception e)
        {
            try
            {
                lock (_gate) if (!Disposed) SetStatus(new(AtemState.Failed, AtemFailure.Unexpected, 0, e.ToString()));
                Publish();
            }
            catch (Exception) { }
        }
    }

    private void Connect(int attempt)
    {
        bool abandoned;
        lock (_gate)
        {
            abandoned = attempt != _attempt;
            if (abandoned)
            {
                // Abandoned while it waited behind another call; start afresh if someone asked meanwhile.
                _pending = false;
                if (_again) QueueConnect();
            }
        }
        if (abandoned)
        {
            Publish();
            return;
        }
        UsbConnect result;
        try { result = _sdk.Connect(_address, () => Post(() => ReadProgram(attempt)), () => Post(() => Dropped(attempt))); }
        catch (Exception e) { result = new(null, AtemFailure.Unexpected, e.ToString()); }
        bool current;
        lock (_gate)
        {
            _pending = false;
            current = attempt == _attempt && !Disposed;
            if (current)
            {
                _limit?.Dispose();
                _limit = null;
                if (result.Switcher is null)
                {
                    SetStatus(new(AtemState.Failed, result.Failure, 0, result.Detail));
                    if (result.Failure == AtemFailure.UsbNoResponse) RetryLater();
                }
            }
        }
        if (result.Switcher is { } switcher)
        {
            if (current)
            {
                ReleaseSwitcher();
                _switcher = switcher;
                _switcherAttempt = attempt;
                ReadProgram(attempt);
            }
            else
            {
                switcher.Dispose(); // a late success
            }
        }
        lock (_gate) if (!current && _again && !Disposed) QueueConnect();
        Publish();
    }

    private void TimedOut(int attempt)
    {
        lock (_gate)
        {
            if (attempt != _attempt || !_pending || Disposed) return;
            _attempt++; // abandons the connect still queued or inside the SDK
            SetStatus(new(AtemState.Failed, AtemFailure.UsbConnectTimedOut));
            RetryLater();
        }
        Publish();
    }

    /// <summary>Under the lock.</summary>
    private void RetryLater()
    {
        int attempt = _attempt;
        _retry?.Dispose();
        _retry = new Timer(_ => Guard(() =>
        {
            lock (_gate)
            {
                if (attempt != _attempt || Disposed) return;
                BeginConnect();
            }
            Publish();
        }), null, _timing.Retry, Timeout.InfiniteTimeSpan);
    }

    private void ReadProgram(int attempt)
    {
        if (_switcher is not { } switcher || _switcherAttempt != attempt) return;
        long input = switcher.ProgramInput();
        lock (_gate)
        {
            if (attempt != _attempt || Disposed) return;
            SetStatus(new(AtemState.Connected, AtemFailure.None, Camera(input)));
        }
        Publish();
    }

    private void Dropped(int attempt)
    {
        if (_switcher is null || _switcherAttempt != attempt) return;
        ReleaseSwitcher();
        lock (_gate)
        {
            if (attempt != _attempt || Disposed) return;
            SetStatus(new(AtemState.Failed, AtemFailure.UsbConnectionLost));
        }
        Publish();
    }

    private void ReleaseSwitcher()
    {
        var switcher = _switcher;
        _switcher = null;
        switcher?.Dispose();
    }
}
