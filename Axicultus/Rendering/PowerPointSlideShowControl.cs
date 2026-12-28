using System;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Wpf.Interop;
using Axicultus.Wpf.Platform;
using Axicultus.Wpf.Shell;

namespace Axicultus.Wpf.Rendering;

public enum PowerPointSlideShowTarget
{
    Preview,
    Output,
}

public sealed record PowerPointSlideShowRequest(
    string FilePath,
    int SlideNumber,
    PowerPointSlideShowTarget Target);

public sealed record PowerPointOutputPosition(int Slide, int Count, OfficeLib.SlideImageManifest.SourceVersion? SourceVersion)
{
    /// <summary>a116: the show's window is gone (ended in PowerPoint itself), other than null: not known just now.</summary>
    internal static readonly PowerPointOutputPosition ShowGone = new(0, 0, null);
}

/// <summary>
/// a133: the output window on a monitor of its own. Deck: the file whose slide show is to be seen over it, null when the
/// window itself is (black, another item, a clip). PlayerOver: the media player's window covers both.
/// </summary>
public sealed record PowerPointAudience(nint Window, string? Deck, bool PlayerOver)
{
    internal bool Shows(string path) => Deck != null && string.Equals(System.IO.Path.GetFullPath(Deck), path, StringComparison.OrdinalIgnoreCase);
}

public interface IPowerPointSlideShowControl
{
    Task StartAsync(
        PowerPointSlideShowRequest request,
        string outputMonitorName,
        CancellationToken cancellationToken = default);

    Task TriggerNextAsync(
        PowerPointSlideShowRequest request,
        CancellationToken cancellationToken = default);

    Task StopAsync(CancellationToken cancellationToken = default);
    Task<int?> ReadOutputPositionAsync(string path) => Task.FromResult<int?>(null);
    async Task<PowerPointOutputPosition?> PollOutputAsync(string path) =>
        await ReadOutputPositionAsync(path).ConfigureAwait(false) is int slide ? new(slide, 0, null) : null;
    bool HasOutputShow => false;
    Task SetBlackoutAsync(bool black) => Task.CompletedTask;
    bool OwnsOutputWindow(nint window) => false;
    void RevealOutputAfterMedia(OutputWindowPlacement bounds, bool playerHadFocus) { }
    /// <summary>Puts the output show over the audience's output window or under it; null: there is no such window on a monitor of
    /// its own, and the show is not topmost.</summary>
    void OrderOutput(PowerPointAudience? audience) { }
    /// <summary>Why the output show is not over the output window although it should be, else null.</summary>
    string? OutputShowError => null;

    /// <summary>
    /// Returned by <see cref="AdvanceOutputAsync"/> when the step ran past the last slide: the end of the item, as
    /// -1 from OfficeLib.ImplementPowerpointSlideMovement. The show is back on its last slide.
    /// </summary>
    const int EndOfShow = -1;

    /// <summary>
    /// One native Next of the output show (click animations play, hidden slides are skipped). Returns the slide
    /// now shown, <see cref="EndOfShow"/>, or null when there is no output show of this file to move.
    /// </summary>
    Task<int?> AdvanceOutputAsync(string path) => Task.FromResult<int?>(null);

    /// <summary>
    /// One native Previous of the output show. Returns the slide now shown (the last slide when the show was
    /// past its end), or null when there is no output show of this file to move.
    /// </summary>
    Task<int?> RetreatOutputAsync(string path) => Task.FromResult<int?>(null);
}

public sealed class NullPowerPointSlideShowControl : IPowerPointSlideShowControl
{
    public static NullPowerPointSlideShowControl Instance { get; } = new();

    private NullPowerPointSlideShowControl()
    {
    }

    public Task StartAsync(
        PowerPointSlideShowRequest request,
        string outputMonitorName,
        CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task TriggerNextAsync(
        PowerPointSlideShowRequest request,
        CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

/// <summary>
/// The saved version of the live deck's source file, read on the thread pool at most once per interval and never
/// twice at a time: a share that stopped answering holds up only this read, not the calls to PowerPoint and not
/// the caller, who gets the last version read (null until the first read of that file has finished).
/// </summary>
internal sealed class PowerPointSourceWatch(Func<string, OfficeLib.SlideImageManifest.SourceVersion?> read, int intervalMs = 2000)
{
    private sealed record Known(string Path, OfficeLib.SlideImageManifest.SourceVersion? Version);
    private Task _reading = Task.CompletedTask;
    private long _nextRead;
    private volatile Known? _known;

    internal OfficeLib.SlideImageManifest.SourceVersion? Latest(string path)
    {
        long now = Environment.TickCount64;
        if (_reading.IsCompleted && now >= _nextRead)
        {
            _nextRead = now + intervalMs;
            _reading = Task.Run(() =>
            {
                try { _known = new(path, read(path)); }
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
            });
        }
        return _known is { } known && string.Equals(known.Path, path, StringComparison.OrdinalIgnoreCase) ? known.Version : null;
    }
}

public sealed class OfficePowerPointSlideShowControl : IPowerPointSlideShowControl, IDisposable
{
    private readonly Lazy<OfficePptSession> _session;
    private readonly IDisplayService? _displays;
    private readonly IWindowPlacementService? _placement;
    private long _operatorAction;
    private OfficePptSession.OutputShow? Output => _session.IsValueCreated ? _session.Value.CurrentOutput : null;

    public Task<int?> ReadOutputPositionAsync(string path) =>
        Output is { } show && string.Equals(System.IO.Path.GetFullPath(path), show.Path, StringComparison.OrdinalIgnoreCase)
            ? _session.Value.ReadShowPositionAsync(show.Path)
            : Task.FromResult<int?>(null);

    public bool HasOutputShow => Output != null;
    private readonly PowerPointSourceWatch _source = new(OfficeLib.SlideImageManifest.ReadSource);

    public Task<PowerPointOutputPosition?> PollOutputAsync(string path)
    {
        long action = Volatile.Read(ref _operatorAction);
        return Output is { } show && string.Equals(System.IO.Path.GetFullPath(path), show.Path, StringComparison.OrdinalIgnoreCase)
            ? _session.Value.PollOutputAsync(show, () => Volatile.Read(ref _operatorAction) == action, _source.Latest(show.Path))
            : Task.FromResult<PowerPointOutputPosition?>(null);
    }
    public Task SetBlackoutAsync(bool black)
    {
        Interlocked.Increment(ref _operatorAction);
        return Output is { } show ? _session.Value.SetBlackoutAsync(show.Path, black) : Task.CompletedTask;
    }

    public bool OwnsOutputWindow(nint window) => window != 0 && Output?.Handle == window;

    public void RevealOutputAfterMedia(OutputWindowPlacement bounds, bool playerHadFocus)
    {
        if (Output is { Handle: not 0 } show)
            DesktopWindowPlacement.RevealSlideShow(show.Handle, bounds, playerHadFocus);
    }

    private volatile PowerPointAudience? _audience;

    public string? OutputShowError => _session.IsValueCreated ? _session.Value.OutputShowError : null;

    public void OrderOutput(PowerPointAudience? audience)
    {
        _audience = audience;
        if (Output is not { Handle: not 0, Topmost: true } show) return;
        // At once and without PowerPoint: black must come also when PowerPoint does not answer.
        if (audience?.Shows(show.Path) == false) DesktopWindowPlacement.PutOver(audience.Window, show.Handle);
        _ = OrderAsync();
    }

    private async Task OrderAsync()
    {
        try { await _session.Value.OrderOutputShowAsync().ConfigureAwait(false); }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); } // the next poll puts it right
    }

    public Task<int?> AdvanceOutputAsync(string path) => MoveOutputAsync(path, forward: true);

    public Task<int?> RetreatOutputAsync(string path) => MoveOutputAsync(path, forward: false);

    private Task<int?> MoveOutputAsync(string path, bool forward)
    {
        Interlocked.Increment(ref _operatorAction);
        if (Output is not { } show || !string.Equals(System.IO.Path.GetFullPath(path), show.Path, StringComparison.OrdinalIgnoreCase))
            return Task.FromResult<int?>(null);
        return forward ? _session.Value.AdvanceShowAsync(show.Path) : _session.Value.RetreatShowAsync(show.Path);
    }

    /// <summary>a129: loads the libraries PowerPoint is driven with. After an install Windows checks them at their first load,
    /// about a quarter of a second, which held up the window of the first deck sent. No PowerPoint is started by it.</summary>
    internal static void LoadLibraries() => GC.KeepAlive(typeof(NetOffice.PowerPointApi.Application));

    public OfficePowerPointSlideShowControl(IDisplayService? displays = null, IWindowPlacementService? placement = null)
        : this(static () => new OfficePptSession())
    {
        _displays = displays;
        _placement = placement;
    }

    internal OfficePowerPointSlideShowControl(Func<OfficePptSession> sessionFactory)
        => _session = new Lazy<OfficePptSession>(() =>
        {
            var session = sessionFactory();
            session.Audience = () => _audience;
            return session;
        });

    public Task StartAsync(
        PowerPointSlideShowRequest request,
        string outputMonitorName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        Interlocked.Increment(ref _operatorAction);
        return StartCoreAsync(request, outputMonitorName, cancellationToken);
    }

    private async Task StartCoreAsync(
        PowerPointSlideShowRequest request,
        string outputMonitorName,
        CancellationToken cancellationToken)
    {
        bool isOutput = request.Target == PowerPointSlideShowTarget.Output;
        OutputWindowPlacement? bounds = isOutput && _displays != null && _placement != null
            ? _placement.CreateOutputPlacement(_displays.GetPreferredDisplay(outputMonitorName), windowed: false)
            : null;
        var started = await _session.Value.StartSlideShowAsync(
            request.FilePath,
            request.SlideNumber,
            outputMonitorName,
            cancellationToken, isOutput, bounds, bounds != null && DesktopWindowPlacement.IsSeparateAudienceMonitor(bounds)).ConfigureAwait(false);
        if (!started)
        {
            throw new InvalidOperationException("PowerPoint slide show window was not created.");
        }
    }

    public Task TriggerNextAsync(
        PowerPointSlideShowRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        Interlocked.Increment(ref _operatorAction);
        return TriggerNextCoreAsync(request, cancellationToken);
    }

    private async Task TriggerNextCoreAsync(
        PowerPointSlideShowRequest request,
        CancellationToken cancellationToken)
    {
        var triggered = await _session.Value.TriggerSlideShowNextAsync(
            request.FilePath,
            request.SlideNumber,
            cancellationToken, request.Target == PowerPointSlideShowTarget.Output).ConfigureAwait(false);
        if (!triggered)
        {
            throw new InvalidOperationException("PowerPoint slide show window was not available.");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _operatorAction);
        return _session.IsValueCreated
            ? _session.Value.CloseAsync()
            : Task.CompletedTask;
    }

    public void Dispose()
    {
        Interlocked.Increment(ref _operatorAction);
        if (_session.IsValueCreated)
        {
            _session.Value.Dispose();
        }
    }
}
