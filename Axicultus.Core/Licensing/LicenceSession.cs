using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Axicultus.Licensing;

/// <summary>
/// The licence state of one run of a program. The gate is set when the start check ends and after a registration
/// that succeeded, at no other moment. Nothing here shows a window, and no call throws.
/// </summary>
public sealed class LicenceSession : IDisposable
{
    internal static readonly TimeSpan OpenTimeInterval = TimeSpan.FromMinutes(5);

    private readonly LicenceStore? _store;
    private readonly LicenceCheck? _check;
    private readonly Func<HardwareReads?> _readHardware = static () => null;
    private readonly HttpClient? _ownHttp;
    private readonly TimeProvider _time = TimeProvider.System;
    private readonly CancellationTokenSource _closing = new();
    private readonly SemaphoreSlim _oneRegistration = new(1, 1);

    private readonly Lock _state = new(); // _gate (written), _start, _disposed
    private volatile LicenceGate _gate;
    private Task? _start;
    private bool _disposed;

    private readonly Lock _counting = new(); // all below; held while the state file is written
    private LicenceStoreState? _since; // the state the open time is counted from
    private long _sinceAt; // the time stamp of that moment
    private ITimer? _timer;
    private bool _countClosed;

    /// <param name="options">The accounts service and the keys; null: the check is off, and nothing is read or written.</param>
    /// <param name="stateFolder">The folder of the state file. Not used, and may be null, when options is null.</param>
    /// <param name="readHardware">Reads this PC (HardwareRead.All of Axicultus.Win32). Called on the thread pool only.</param>
    /// <param name="http">The tests give theirs. Null: the session has its own, which follows no redirect.</param>
    /// <param name="time">The PC clock, the count of the open time and the timer; null: the system's.</param>
    public LicenceSession(LicenceCheckOptions? options, string? stateFolder, Func<HardwareReads?> readHardware,
        HttpClient? http = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(readHardware);
        _gate = LicenceGate.Off;
        if (options is null) return;
        _readHardware = readHardware;
        _time = time ?? _time;
        _store = new LicenceStore(stateFolder!);
        // A redirect would carry the password on to another address (AccountsClient).
        http ??= _ownHttp = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false });
        _check = new LicenceCheck(options, _store, http, () => _time.GetUtcNow());
        _gate = LicenceGate.Checking;
    }

    private LicenceSession(LicenceGate gate) => _gate = gate;

    /// <summary>A session without a check: it allows everything and touches nothing.</summary>
    public static LicenceSession Off() => new(LicenceGate.Off);

    /// <summary>For the tests and the harnesses: a session that stays in one gate, without a server and a file.</summary>
    internal static LicenceSession Fixed(LicenceGate gate) => new(gate);

    /// <summary>What is allowed now. Any thread may read it; a gate that was given out never changes.</summary>
    public LicenceGate Gate => _gate;

    /// <summary>
    /// The gate has changed. It can come on any thread, and one that is on its way still comes after Dispose: the
    /// receiver passes it on to its UI thread and bears one that comes late.
    /// </summary>
    public event Action? Changed;

    /// <summary>False when there is no server to sign in at.</summary>
    public bool CanRegister => _check is not null;

    /// <summary>
    /// Starts the check of this program start on the thread pool and returns at once. The task ends when the gate is
    /// set and never fails. A second call gives the same task.
    /// </summary>
    public Task StartAsync()
    {
        lock (_state)
            return _start ??= _check is null || _disposed ? Task.CompletedTask : Task.Run(StartCheckAsync);
    }

    private async Task StartCheckAsync()
    {
        LicenceCheckResult result;
        try
        {
            result = await _check!.RunAsync(ReadHardware(), _closing.Token).ConfigureAwait(false);
        }
        // Not expected. "Checking" for the whole run would refuse every send and give no way out.
        catch (Exception)
        {
            result = new(LicenceCheckKind.NotRegistered);
        }
        Set(LicenceGate.Of(result));
        CountOpenTime(); // takes the state as the check left it as the start of the count
        lock (_counting)
        {
            if (_countClosed) return;
            _timer = _time.CreateTimer(static session => ((LicenceSession)session!).CountOpenTime(), this,
                OpenTimeInterval, OpenTimeInterval);
        }
    }

    /// <summary>
    /// For the sign-in window: signs in, registers this PC and writes the state, after the start check has ended. Null
    /// when <see cref="CanRegister"/> is false. The gate changes only when a licence was accepted and nothing that was
    /// allowed is taken away; <see cref="LicenceText.Registration"/> gives the sentence for the operator.
    /// </summary>
    public Task<LicenceCheckResult?> RegisterAsync(string email, string password, string pcName) =>
        _check is null ? Task.FromResult<LicenceCheckResult?>(null)
            : Task.Run<LicenceCheckResult?>(() => RegisterPcAsync(_check, email, password, pcName));

    private async Task<LicenceCheckResult?> RegisterPcAsync(LicenceCheck check, string email, string password, string pcName)
    {
        try
        {
            await StartAsync().ConfigureAwait(false);
            await _oneRegistration.WaitAsync(_closing.Token).ConfigureAwait(false);
            try
            {
                // Read again: a read that failed at the start can be right now.
                var result = await check.RegisterAsync(ReadHardware(), email, password, pcName, _closing.Token)
                    .ConfigureAwait(false);
                var next = LicenceGate.Of(result);
                if (next.HoldsLicence)
                {
                    // Nothing is closed that was open: a show may be running.
                    if (next.AllowsAllOf(Gate)) Set(next);
                    CountOpenTime(); // from the new state on
                }
                return result;
            }
            finally { _oneRegistration.Release(); }
        }
        // Closed while it waited. For the caller that is a registration without an answer.
        catch (Exception)
        {
            return new(LicenceCheckKind.NotRegistered);
        }
    }

    private HardwareReads? ReadHardware()
    {
        try { return _readHardware(); }
        catch (Exception) { return null; } // the check then says that the hardware could not be read
    }

    private void Set(LicenceGate next)
    {
        lock (_state)
        {
            if (_disposed) return;
            _gate = next;
        }
        foreach (var handler in Delegate.EnumerateInvocationList(Changed))
        {
            try { handler(); }
            catch (Exception) { } // a window that is closing; the next receiver is still told
        }
    }

    /// <summary>
    /// Moves the latest time of the state file forward by the time this program has been open. The timer and Dispose
    /// call it. It writes one small file.
    /// </summary>
    internal void CountOpenTime()
    {
        if (_store is null) return;
        try
        {
            lock (_counting)
            {
                if (_countClosed) return;
                long seconds = _since is null ? 0 : (long)_time.GetElapsedTime(_sinceAt).TotalSeconds;
                var kept = _store.MoveLatestTimeForward(_since, seconds);
                // A file that could not be read at this moment does not end the count.
                if (kept is null) return;
                if (_since is not null && _since.DeviceId == kept.DeviceId && _since.LastServerTime == kept.LastServerTime)
                    return;
                // The first state, or one that an answer of the server has put in its place. The time stamp is taken
                // after the file was read: the wait for the lock is not counted twice.
                (_since, _sinceAt) = (kept, _time.GetTimestamp());
            }
        }
        // On the timer's thread an exception would end the program, and with it a running show.
        catch (Exception) { }
    }

    /// <summary>
    /// Ends a check that still runs, stops the timer and writes the open time once more. The gate stays as it is.
    /// </summary>
    public void Dispose()
    {
        lock (_state)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _closing.Cancel(); // a call that waits for the server ends as "no answer"
        CountOpenTime();
        lock (_counting)
        {
            _countClosed = true;
            _timer?.Dispose();
        }
        _ownHttp?.Dispose();
    }
}
