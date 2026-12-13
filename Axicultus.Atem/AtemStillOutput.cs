using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Axicultus.Atem;

/// <summary>The media pool destination's choices (a068): the keyer, the still slots it may use (1-based, both included), AUTO or CUT.</summary>
public sealed record AtemStillSettings(AtemKeyer Keyer = AtemKeyer.Downstream1, int First = 11, int Last = 20, bool Auto = false);

/// <summary>
/// A picture for media player 1: <paramref name="Content"/> says what it shows (the same content draws the same picture), and
/// <paramref name="Render"/> draws it at a size as premultiplied BGRA rows (started on the UI thread; the drawing itself belongs
/// off it: a page may take 50-200 ms).
/// </summary>
public sealed record AtemStill(string Content, Func<int, int, Task<byte[]>> Render);

public enum AtemStillState
{
    /// <summary>The destination is off.</summary>
    Off,

    /// <summary>No switcher is connected (Detail: the connection's state).</summary>
    NotConnected,

    /// <summary>The connection has no media pool and no SDK connection could be had for it (not in the apps: the tests').</summary>
    UsbOnly,

    /// <summary>The SDK of ATEM Software Control is not installed (or not its 64-bit part): no media pool, USB or network.</summary>
    SdkMissing,

    /// <summary>The installed SDK does not give the interfaces this app was written against.</summary>
    SdkIncompatible,

    /// <summary>Connected: the switcher is being read and the keyer set (a078).</summary>
    SettingUp,

    /// <summary>The page to show is being uploaded; nothing else is on air meanwhile.</summary>
    Uploading,

    /// <summary>The page is in media player 1 (on air or not, as asked).</summary>
    Ready,

    /// <summary>Something the switcher did not take (Detail says what); tried again shortly and at the next change.</summary>
    Failed,
}

/// <param name="Failure">NotConnected: why the connection with the media pool failed, kept while it is tried again; null before its first answer.</param>
public sealed record AtemStillStatus(AtemStillState State, string? Detail = null, AtemFailure? Failure = null);

/// <summary>
/// The media pool destination's rules (a068), for one app: the pages go as stills into the slot range, the current page first
/// and then those around it (a slot already holding a page's picture, by its name, is not written again), media player 1
/// shows the current page, and the chosen keyer is set to fill media player 1, key media player 1 key, pre-multiplied, and
/// goes on and off air as asked. Before it is set its settings, and media player 1's source, are kept and put back when the
/// destination goes off, the connection changes or the app ends. After a reconnect (or a power loss) everything is read
/// and set again; a dropped USB connection is taken back by itself while the destination is on. A network ATEM's camera
/// connection (UDP) has no media pool: the destination opens its own SDK connection to the same address while it is on, and
/// keeps it until the camera switch's connection changes.
/// Made and used on the UI thread; nothing here blocks it (but <see cref="Dispose"/>, up to a second) or throws at the host.
/// </summary>
public sealed class AtemStillOutput : IDisposable
{
    private const string NamePrefix = "AX ";
    private static readonly TimeSpan ReleaseWait = TimeSpan.FromSeconds(1);
    private readonly Action<string, bool> _log;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer _retry;
    private IAtemConnection? _given;      // the camera switch's
    private Func<IAtemConnection>? _open; // makes an SDK connection for a camera connection without a media pool
    private IAtemConnection? _connection; // the one with the media pool: the given one, or one made by _open (owned)
    private bool _owned;
    private IAtemMediaPool? _pool;
    private bool _connected, _disposed, _pumping, _again, _reconnectAsked;
    private bool _swept; // this connection was looked at for a page left on air by an earlier run
    private AtemFailure? _connectFailure; // the last failure of this connection, until it connects (a078)
    private int _session; // a (re)connection, another connection or a release: work begun before it is dropped
    private int _asked;   // a change of what is asked: a step that waited does not act on what was asked before

    // what is asked
    private bool _active, _onAir;
    private AtemStill? _current;
    private IReadOnlyList<AtemStill> _next = [];
    private AtemStillSettings _settings = new();

    // what this connection's switcher is known to hold (read again after each connection)
    private AtemVideoSize? _size;
    private string?[]? _names;
    private int _playerSlot = -1;
    private bool? _keyerOnAir;
    private AtemKeyer? _taken; // the keyer set up on this connection
    private string? _failure;
    private string? _failureLogged; // (a failure that keeps coming back is logged once, until something works)

    // what was there before: put back on release (kept across connections until then)
    private readonly HashSet<AtemKeyer> _owed = []; // keyers set by this destination and not put back yet
    private readonly Dictionary<AtemKeyer, AtemKeyerState> _originals = [];
    private AtemPlayerSource? _originalPlayer;

    /// <param name="log">The ATEM log: a line and whether it is a failure.</param>
    public AtemStillOutput(Action<string, bool> log)
    {
        _log = log;
        _retry = new DispatcherTimer(DispatcherPriority.Background, _dispatcher);
        _retry.Tick += (_, _) => Retry();
    }

    public AtemStillStatus Status { get; private set; } = new(AtemStillState.Off);

    /// <summary><see cref="Status"/> changed (on the UI thread).</summary>
    public event EventHandler? StatusChanged;

    public AtemStillSettings Settings
    {
        get => _settings;
        set
        {
            value = value with { First = Math.Max(1, value.First), Last = Math.Max(Math.Max(1, value.First), value.Last) };
            if (value == _settings) return;
            _settings = value;
            Asked();
        }
    }

    /// <summary>How long after a failure it tries again, and after a USB drop it reconnects (the tests' is shorter).</summary>
    internal TimeSpan RetryAfter { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Steps are being taken for what is asked (the tests wait for their end).</summary>
    internal bool Working => _pumping;

    /// <summary>How long a page took to go up, the last time (for the log and the harness).</summary>
    internal TimeSpan? LastUpload { get; private set; }

    /// <summary>
    /// What to show: whether the destination is on, the page for media player 1 (null: none, off air), the pages to have
    /// ready after it (nearest first), and whether the keyer is on air.
    /// </summary>
    public void Show(bool active, AtemStill? current, IReadOnlyList<AtemStill> next, bool onAir)
    {
        if (_disposed) return;
        bool same = active == _active && onAir == _onAir && current?.Content == _current?.Content
            && next.Select(still => still.Content).SequenceEqual(_next.Select(still => still.Content));
        (_active, _current, _next, _onAir) = (active, current, next, onAir);
        if (!same) Asked();
    }

    // Something else is asked: a failure is tried again at once.
    private void Asked()
    {
        _asked++;
        _failure = null;
        _retry.Stop();
        Pump();
    }

    /// <summary>
    /// The camera switch's connection (null: none), and for one without a media pool how to make an SDK connection that has one
    /// (opened when the destination is first on). The old one's keyer is put back first, and an SDK connection made for it
    /// closed.
    /// </summary>
    internal void Use(IAtemConnection? connection, Func<IAtemConnection>? openPool = null)
    {
        if (ReferenceEquals(connection, _given)) return;
        Leave();
        (_given, _open) = (connection, connection is IAtemMediaPool ? null : openPool);
        if (connection is IAtemMediaPool) Attach(connection, owned: false);
        else Reset(false);
        Pump();
    }

    private void Attach(IAtemConnection connection, bool owned)
    {
        (_connection, _owned, _pool) = (connection, owned, connection as IAtemMediaPool);
        _swept = false;
        _connectFailure = null;
        Reset(connection.Status.State == AtemState.Connected);
        connection.StatusChanged += Changed;
    }

    // The keyer put back on the connection with the media pool, which is let go (closed if made here).
    private void Leave()
    {
        if (_connection is not { } old) return;
        old.StatusChanged -= Changed;
        ReleaseNow();
        if (_owned) Guard("close the media pool's connection", old.Dispose);
        (_connection, _owned, _pool) = (null, false, null);
    }

    private void Changed(object? sender, AtemStatus status)
    {
        try
        {
            _dispatcher.BeginInvoke(() =>
            {
                if (_disposed || !ReferenceEquals(sender, _connection)) return;
                bool connected = status.State == AtemState.Connected;
                if (connected) _reconnectAsked = false;
                else if (_active) TakeBack(RetryAfter);
                if (connected != _connected)
                {
                    _log(connected ? "media pool: connected, setting up again" : "media pool: not connected", false);
                    Reset(connected);
                }
                Pump();
            });
        }
        catch (Exception e) { _log($"media pool: follow the connection: {e}", true); }
    }

    // shortcut: a drop (a power loss) is taken back once until it connects again: 5 s after it while the destination is on;
    // if it was ATEM Software Control taking the USB connection, this takes it back once.
    private void TakeBack(TimeSpan wait)
    {
        if (_reconnectAsked || _connection is not { Status.Failure: AtemFailure.UsbConnectionLost } connection) return;
        _reconnectAsked = true;
        var timer = new DispatcherTimer(wait, DispatcherPriority.Background, (s, _) =>
        {
            ((DispatcherTimer)s!).Stop();
            if (_disposed || !ReferenceEquals(connection, _connection) || _connected) return;
            if (_active) Guard("reconnect", connection.Reconnect);
            else _reconnectAsked = false; // (turned off meanwhile: asked again when it is on)
        }, _dispatcher);
        timer.Start();
    }

    // A new switcher state: nothing of it is known; what was kept from before stays.
    private void Reset(bool connected)
    {
        _session++;
        _connected = connected;
        if (connected) _connectFailure = null;
        (_size, _names, _playerSlot, _keyerOnAir, _taken, _failure) = (null, null, -1, null, null, null);
    }

    private void Retry()
    {
        _retry.Stop();
        _failure = null;
        Pump();
    }

    /// <summary>Runs the steps until what is asked is done; a call meanwhile makes it look again once it is.</summary>
    private void Pump()
    {
        if (_disposed) return;
        if (_pumping)
        {
            _again = true;
            return;
        }
        _pumping = true;
        _dispatcher.BeginInvoke(async () => // (a dispatcher callback: the awaits come back to this thread)
        {
            try
            {
                do
                {
                    _again = false;
                    await Step();
                } while (_again && !_disposed);
            }
            catch (Exception e) { Fail($"unexpected: {e}"); }
            finally { _pumping = false; }
            ShowStatus();
        });
    }

    private async Task Step()
    {
        int session = _session, asked = _asked;
        bool Stale() => session != _session || asked != _asked || _disposed;
        if (_active && _connection == null && _open is { } open)
        {
            IAtemConnection? made = null;
            Guard("open the media pool's connection", () => made = open());
            if (made != null)
            {
                Attach(made, owned: true);
                _log("media pool: an SDK connection opened for it", false);
                Guard("start the media pool's connection", made.Start);
                _again = true; // (looked at again: connected already, or its status tells when it is)
                return;
            }
        }
        ShowStatus();
        if (_active && _owned && !_connected) TakeBack(TimeSpan.Zero); // (dropped while the destination was off: nobody else takes it back)
        if (_pool is not { } pool || !_connected) return;
        foreach (var keyer in _owed.Where(keyer => !_active || keyer != _settings.Keyer).ToList())
            if (!await Release(pool, keyer, session)) return;
        if (!_active)
        {
            if (!_swept) await Sweep(pool, Stale);
            return;
        }
        if (_failure != null) return; // (until the retry or the next change)
        var keyerNow = _settings.Keyer;
        // The video mode and the stills each time: the operator may change the mode, or clear or replace a still.
        var size = await pool.ReadVideoSizeAsync();
        if (Stale()) return;
        if (size == null)
        {
            Fail("the video mode could not be read");
            return;
        }
        _size = size;
        var names = await pool.ReadStillNamesAsync();
        if (Stale()) return;
        if (names == null)
        {
            Fail("the media pool could not be read");
            return;
        }
        _names = names;
        var slots = Enumerable.Range(_settings.First - 1, _settings.Last - _settings.First + 1).Where(slot => slot < names.Length).ToList();
        if (slots.Count == 0)
        {
            Fail($"the switcher has {names.Length} stills: none in {_settings.First}-{_settings.Last}");
            return;
        }
        if (_taken == null && !await Take(pool, keyerNow, slots, session)) return;
        if (Stale()) return;
        // The pages for the slots: the current one first, then the next, each once, as many as there are slots.
        var wanted = new List<(AtemStill Still, string Name)>();
        foreach (var still in (_current is { } now ? new[] { now } : []).Concat(_next))
        {
            var name = Name(still);
            if (wanted.Count < slots.Count && wanted.All(item => item.Name != name)) wanted.Add((still, name));
        }
        var keep = wanted.Select(item => item.Name).ToHashSet();
        if (_current != null)
        {
            var (still, name) = wanted[0];
            int slot = Slot(slots, name);
            if (slot < 0)
            {
                if (_keyerOnAir != false && !await OnAir(pool, keyerNow, false, false, session)) return; // never another page in its place
                SetStatus(new(AtemStillState.Uploading));
                slot = await Upload(pool, still, name, slots, keep, session, Stale);
                if (slot < 0 || Stale()) return;
            }
            if (_playerSlot != slot)
            {
                bool shown = await pool.SetPlayerSourceAsync(new(AtemSdkValues.PlayerSourceStill, (uint)slot));
                if (Stale()) return;
                if (!shown)
                {
                    Fail($"media player 1 did not take still {slot + 1}");
                    return;
                }
                _playerSlot = slot;
            }
            if (_keyerOnAir != _onAir && !await OnAir(pool, keyerNow, _onAir, _settings.Auto, session)) return;
        }
        else if (_keyerOnAir != false && !await OnAir(pool, keyerNow, false, _settings.Auto, session)) return;
        SetStatus(new(AtemStillState.Ready));
        _failureLogged = null;
        // The next pages, one at a time: the current one may change meanwhile.
        foreach (var (still, name) in wanted.Skip(_current != null ? 1 : 0))
        {
            if (Slot(slots, name) >= 0) continue;
            if (await Upload(pool, still, name, slots, keep, session, Stale) >= 0) _again = true;
            return;
        }
    }

    // A page of this app's left on air by a run that did not end well (killed, a power cut to the PC), found while the
    // destination is off: the switcher keeps keying it over the camera, under whatever the captions show elsewhere. Taken
    // off air, once per connection; only a keyer filled by media player 1 while that shows one of this app's stills. With
    // the destination on, Take does it.
    // shortcut: a network ATEM is not looked at while the destination is off (no SDK connection is opened for it: turning
    // the destination on and off clears it); open one at the start if a leftover is seen there.
    private async Task Sweep(IAtemMediaPool pool, Func<bool> stale)
    {
        var names = await pool.ReadStillNamesAsync();
        if (stale()) return;
        var player = await pool.ReadPlayerSourceAsync();
        if (stale() || names == null || player is not { } source) return; // (not read: looked at again at the next change)
        if (source.Type == AtemSdkValues.PlayerSourceStill && source.Index < names.Length
            && names[source.Index]?.StartsWith(NamePrefix, StringComparison.Ordinal) == true)
            foreach (var keyer in new[] { AtemKeyer.Downstream1, AtemKeyer.Upstream1 })
            {
                var state = await pool.ReadKeyerAsync(keyer);
                if (stale() || state == null) return;
                if (state is not { OnAir: true, Fill: AtemSdkValues.MediaPlayer1Fill, Cut: AtemSdkValues.MediaPlayer1Key }) continue;
                bool done = await pool.SetOnAirAsync(keyer, false, false);
                if (stale()) return;
                _log(done ? $"media pool: {keyer} was on air with a page left by an earlier run: taken off air"
                    : $"media pool: {keyer} is on air with a page left by an earlier run and did not go off air", !done);
                if (!done) return;
            }
        _swept = true;
    }

    // The slot in the range holding the picture with this name, or -1.
    private int Slot(List<int> slots, string name) => slots.FirstOrDefault(slot => _names![slot] == name, -1);

    /// <summary>
    /// Renders and uploads into a slot of the range that holds none of the pages wanted (an empty one first); the slot, or
    /// -1 when it failed (told).
    /// </summary>
    private async Task<int> Upload(IAtemMediaPool pool, AtemStill still, string name, List<int> slots, HashSet<string> keep, int session, Func<bool> stale)
    {
        var free = slots.Where(slot => !keep.Contains(_names![slot] ?? "")).OrderBy(slot => _names![slot] == null ? 0 : 1).ToList();
        if (free.Count == 0) return -1; // (cannot be: no more pages are wanted than there are slots)
        int target = free[0];
        var size = _size!;
        byte[] pixels;
        var clock = Stopwatch.StartNew();
        try { pixels = await still.Render(size.Width, size.Height); }
        catch (Exception e)
        {
            if (stale()) return -1;
            Fail($"the page could not be drawn: {e.Message}");
            return -1;
        }
        if (stale()) return -1; // (something else asked meanwhile: looked at again)
        long drawn = clock.ElapsedMilliseconds;
        clock.Restart();
        _names![target] = null; // (what was there is being replaced)
        var error = await pool.UploadStillAsync(target, name, pixels, size.Width, size.Height);
        if (session != _session || _disposed) return -1;
        if (error != null)
        {
            Fail($"still {target + 1} was not uploaded: {error}");
            return -1;
        }
        LastUpload = clock.Elapsed;
        _names[target] = name;
        _log($"media pool: still {target + 1} uploaded in {clock.ElapsedMilliseconds} ms ({size.Width}x{size.Height}, {name}, drawn in {drawn} ms)", false);
        return target;
    }

    // Keeps what is there (unless it is this destination's own, left by an earlier connection or run), then sets the keyer: off
    // air first, so what media player 1 shows does not go out before it is the page.
    private async Task<bool> Take(IAtemMediaPool pool, AtemKeyer keyer, List<int> slots, int session)
    {
        var state = await pool.ReadKeyerAsync(keyer);
        if (session != _session || _disposed) return false;
        if (state == null)
        {
            Fail($"{keyer} could not be read");
            return false;
        }
        var ours = new AtemKeyerState(AtemSdkValues.MediaPlayer1Fill, AtemSdkValues.MediaPlayer1Key, true, false,
            keyer == AtemKeyer.Upstream1 ? AtemSdkValues.KeyTypeLuma : 0);
        // The first reading is the original until it is put back: a try after a part-done one reads what this changed.
        if (state with { OnAir = false } != ours) _originals.TryAdd(keyer, state);
        var player = await pool.ReadPlayerSourceAsync();
        if (session != _session || _disposed) return false;
        if (player is { } source && !(source.Type == AtemSdkValues.PlayerSourceStill && slots.Contains((int)source.Index)
            && _names![source.Index]?.StartsWith(NamePrefix, StringComparison.Ordinal) == true))
            _originalPlayer ??= source;
        _owed.Add(keyer); // (before anything is changed: put back even if the set-up fails part way)
        _keyerOnAir = state.OnAir;
        if (state.OnAir && !await OnAir(pool, keyer, false, false, session)) return false;
        bool set = await pool.ApplyKeyerAsync(keyer, ours);
        if (session != _session || _disposed) return false;
        if (!set)
        {
            Fail($"{keyer} was not set");
            return false;
        }
        _taken = keyer;
        _log($"media pool: {keyer} set (it was fill {state.Fill}, key {state.Cut}, premultiplied {state.PreMultiplied}, on air {state.OnAir})", false);
        return true;
    }

    private async Task<bool> OnAir(IAtemMediaPool pool, AtemKeyer keyer, bool onAir, bool auto, int session)
    {
        bool done = await pool.SetOnAirAsync(keyer, onAir, auto);
        if (session != _session || _disposed) return false;
        if (!done)
        {
            Fail($"{keyer} did not go {(onAir ? "on" : "off")} air");
            _keyerOnAir = null;
            return false;
        }
        _keyerOnAir = onAir;
        return true;
    }

    /// <summary>
    /// Off air, then the keyer and media player 1 as they were; false when it was not all done (the keyer stays owed: put back
    /// at the end, or on the next connection, or tried again shortly when a call failed).
    /// </summary>
    private async Task<bool> Release(IAtemMediaPool pool, AtemKeyer keyer, int session)
    {
        if (_taken == keyer) (_taken, _keyerOnAir, _playerSlot) = (null, null, -1);
        foreach (var step in ReleaseSteps(pool, keyer))
        {
            bool done = await step();
            if (session != _session || _disposed) return false;
            if (!done)
            {
                _log($"media pool: {keyer} was not all put back; trying again", true);
                if (_active) SetStatus(new(AtemStillState.Failed, $"{keyer} was not put back")); // (nothing goes out meanwhile)
                _retry.Stop();
                _retry.Interval = RetryAfter;
                _retry.Start();
                return false;
            }
        }
        Released(keyer);
        _log($"media pool: {keyer} put back", false);
        return true;
    }

    // Each step starts its call when invoked.
    private List<Func<Task<bool>>> ReleaseSteps(IAtemMediaPool pool, AtemKeyer keyer)
    {
        var steps = new List<Func<Task<bool>>> { () => pool.SetOnAirAsync(keyer, false, false) };
        if (_originals.TryGetValue(keyer, out var original))
        {
            steps.Add(() => pool.ApplyKeyerAsync(keyer, original));
            if (original.OnAir) steps.Add(() => pool.SetOnAirAsync(keyer, true, false));
        }
        if (_originalPlayer is { } player) steps.Add(() => pool.SetPlayerSourceAsync(player));
        return steps;
    }

    // Put back: no longer owed, and what was there forgotten (the next set-up reads it again).
    private void Released(AtemKeyer keyer)
    {
        _owed.Remove(keyer);
        _originals.Remove(keyer);
        _originalPlayer = null;
    }

    /// <summary>
    /// Puts the keyer and media player 1 back at once, waiting up to a second (the connection is about to go): the calls are
    /// queued in order on the SDK thread before anything that comes after.
    /// </summary>
    private void ReleaseNow()
    {
        if (_pool is not { } pool || !_connected || _owed.Count == 0) return;
        var keyers = _owed.ToList();
        var steps = keyers.SelectMany(keyer => ReleaseSteps(pool, keyer)).ToList();
        _session++;
        _taken = null;
        try
        {
            var calls = steps.Select(step => step()).ToArray();
            if (!Task.WaitAll(calls, ReleaseWait) || calls.Any(call => !call.Result))
                _log($"media pool: {string.Join(", ", keyers)} not all put back (kept for the next connection)", true);
            else
            {
                keyers.ForEach(Released);
                _log($"media pool: {string.Join(", ", keyers)} put back", false);
            }
        }
        catch (Exception e) { _log($"media pool: put {string.Join(", ", keyers)} back: {e}", true); }
    }

    /// <summary>The still's name: the content and the size it is drawn at, hashed (the same page keeps its slot across runs).</summary>
    internal string Name(AtemStill still)
    {
        var size = _size ?? new AtemVideoSize(0, 0);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{still.Content}|{size.Width}x{size.Height}"));
        return NamePrefix + Convert.ToHexString(hash, 0, 6);
    }

    private void Fail(string detail)
    {
        if (_failureLogged != detail) _log($"media pool: {detail}", true);
        _failureLogged = detail;
        _failure = detail;
        SetStatus(new(AtemStillState.Failed, detail));
        _retry.Stop();
        _retry.Interval = RetryAfter;
        _retry.Start();
    }

    // The state from what is known; an upload or a failure is set by the steps and kept until a step ends it.
    private void ShowStatus()
    {
        if (!_active) SetStatus(new(AtemStillState.Off));
        else if (_connection == null) SetStatus(new(_given != null && _open == null ? AtemStillState.UsbOnly : AtemStillState.NotConnected));
        else if (_pool == null) SetStatus(new(AtemStillState.UsbOnly));
        else if (!_connected)
        {
            var now = _connection.Status;
            if (now.State == AtemState.Failed) _connectFailure = now.Failure;
            SetStatus(_connectFailure switch
            {
                AtemFailure.SdkNotFound => new(AtemStillState.SdkMissing),
                AtemFailure.SdkIncompatible => new(AtemStillState.SdkIncompatible),
                var failure => new(AtemStillState.NotConnected, $"{now.State} {now.Failure}", failure),
            });
        }
        else if (_failure != null) SetStatus(new(AtemStillState.Failed, _failure));
        else if (Status.State is AtemStillState.Off or AtemStillState.NotConnected or AtemStillState.SdkMissing or AtemStillState.SdkIncompatible) SetStatus(new(AtemStillState.SettingUp));
    }

    private void SetStatus(AtemStillStatus status)
    {
        if (status == Status) return;
        Status = status;
        try { StatusChanged?.Invoke(this, EventArgs.Empty); }
        catch (Exception e) { _log($"media pool: tell the status: {e}", true); }
    }

    private void Guard(string action, Action step)
    {
        try { step(); }
        catch (Exception e) { _log($"media pool: {action}: {e}", true); }
    }

    /// <summary>The app ends: the keyer and media player 1 are put back (waiting up to a second), and nothing more is done.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        Leave();
        _disposed = true;
        _retry.Stop();
        (_given, _open) = (null, null);
    }
}
