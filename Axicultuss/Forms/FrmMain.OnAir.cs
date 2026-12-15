#nullable enable
using System;
using System.Windows.Forms;
using Axicultus.Module;

namespace Axicultus;

// a089: the on-air mark (Axicultus.Core OnAirMark) while any audience output of this app is on, so the service preparation
// server changes no file during a show. Nothing else of the app changes; a failure to take the mark is logged.
public partial class FrmMain
{
    /// <summary>The mark's name. The test assembly sets one of its own, so tests never hold the real mark.</summary>
    internal static string OnAirMarkName = OnAirMark.Name;

    private OnAirSwitch? _onAirMark;
    private bool _onAirEnded;

    /// <summary>Whether this app holds the mark now (the harness looks at it).</summary>
    internal bool OnAirMarkHeld => _onAirMark?.Held == true;

    /// <summary>
    /// Audience output: the show (its window, or PowerPoint's slide show, which runs only with it), the live camera's own
    /// window (a084), media on the output monitor's own player, the caption key screen for the ATEM keyer (a053).
    /// </summary>
    internal static bool AudienceOutputOn(bool showRunning, Form? camera, Form? mediaPlayer, bool keyScreenShown) =>
        showRunning || Up(camera) || Up(mediaPlayer) || keyScreenShown;

    private static bool Up(Form? window) => window is { IsDisposed: false, Visible: true };

    // From the constructor: the show's start and end.
    private void WatchOnAir() => Gf.Show.RunningChanged += OnAirMayChange;

    // A window on the output monitor: looked at again when it is shown, hidden or closed.
    private void WatchOnAir(Form window)
    {
        window.VisibleChanged += OnAirMayChange;
        window.FormClosed += OnAirMayChange;
    }

    private void OnAirMayChange(object? sender, EventArgs e)
    {
        if (_onAirEnded) return;
        bool here = !InvokeRequired;
        if (here) SyncOnAirMark();
        // (again once the change has settled: a window being closed still counts as visible now)
        if ((!here || sender is Form) && IsHandleCreated && !IsDisposed) BeginInvoke((MethodInvoker)SyncOnAirMark);
    }

    private void SyncOnAirMark()
    {
        bool on = !_onAirEnded && AudienceOutputOn(Gf.Show.Running, _cameraWindow, _mediaPlayerWindow, _keyScreen?.Shown == true);
        if (_onAirMark == null && !on) return;
        (_onAirMark ??= new OnAirSwitch(OnAirMarkName, error => WriteDebugLogThrottled("on-air mark", error))).Set(on);
    }

    // The app closes (the end of RunClosingWork): the mark goes and nothing takes it again.
    private void EndOnAirMark()
    {
        _onAirEnded = true;
        Gf.Show.RunningChanged -= OnAirMayChange;
        _onAirMark?.Dispose();
    }
}
