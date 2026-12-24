using Axicultus.Module;
using Axicultus.Wpf.Media;

namespace Axicultus.Wpf.Shell;

// a089: the on-air mark (Axicultus.Core OnAirMark) while any audience-facing output of this app is on, so the service
// preparation server changes no file during a show. Nothing else of the app changes; a failure to take the mark is logged.
public sealed partial class MainViewModel
{
    /// <summary>The mark's name. The test assembly sets one of its own, so tests never hold the real mark.</summary>
    internal static string OnAirMarkName = OnAirMark.Name;

    private OnAirSwitch? _onAirMark;
    private bool _keyScreenShown;

    /// <summary>The main window tells whether the caption key screen for the ATEM keyer (a053) is on screen.</summary>
    public bool KeyScreenShown
    {
        get => _keyScreenShown;
        set
        {
            _keyScreenShown = value;
            SyncOnAirMark();
        }
    }

    /// <summary>
    /// Audience output now: the output window (open with or without a show: the live camera plays in it), a running show,
    /// file media on the output monitor's own player, a PowerPoint slide show that may still be up after a failed stop,
    /// the caption key screen, a sound file that plays with no window (a116: the audience hears it).
    /// </summary>
    internal bool AudienceOutputOn =>
        _output.Current.IsOpen || IsShowRunning || Media.IsOutputPlayerVisible || _nativeShowMayExist || _keyScreenShown
        || Media is { MediaType: "Audio", State: MediaPlaybackState.Playing or MediaPlaybackState.Paused };

    /// <summary>Whether this app holds the mark now (tests).</summary>
    internal bool OnAirMarkHeld => _onAirMark?.Held == true;

    private void SyncOnAirMark()
    {
        bool on = !_disposed && AudienceOutputOn;
        if (_onAirMark == null && !on) return;
        (_onAirMark ??= new OnAirSwitch(OnAirMarkName, error => Axicultus.Wpf.Support.OperationalErrorLog.Default.Write("On-air mark", error))).Set(on);
    }
}
