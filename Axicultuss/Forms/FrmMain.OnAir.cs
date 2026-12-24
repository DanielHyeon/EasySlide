#nullable enable
using System;
using System.Windows.Forms;
using Axicultus.Wpf.Captions;
using Axicultus.Module;

namespace Axicultus;

// a089: the on-air mark (Axicultus.Core OnAirMark) while any audience output of this app is on, so the service preparation
// server changes no file during a show. Nothing else of the app changes; a failure to take the mark is logged.
public partial class FrmMain
{
    /// <summary>The mark's name. The test assembly sets one of its own, so tests never hold the real mark.</summary>
    internal static string OnAirMarkName = OnAirMark.Name;

    private OnAirWatch? _onAir;

    /// <summary>Whether this app holds the mark now (the harness looks at it).</summary>
    internal bool OnAirMarkHeld => _onAir?.Held == true;

    /// <summary>
    /// Audience output: the show (its window, or PowerPoint's slide show, which runs only with it), the live camera's own
    /// window (a084), media on the output monitor's own player (an audio file too, its window hidden: a116), the caption
    /// key screen for the ATEM keyer (a053).
    /// </summary>
    internal static bool AudienceOutputOn(bool showRunning, Form? camera, Form? mediaPlayer, bool keyScreenShown) =>
        showRunning || Up(camera) || Up(mediaPlayer) || keyScreenShown;

    private static bool Up(Form? window) => window is { IsDisposed: false, Visible: true } or FrmLaunchMediaPlayer { IsDisposed: false, InUse: true };

    // From the constructor: the show's start and end.
    private void WatchOnAir() => _onAir = new OnAirWatch(this, Gf.Show, () => _cameraWindow, () => _mediaPlayerWindow,
        () => _keyScreen?.Shown == true, OnAirMarkName, error => WriteDebugLogThrottled("on-air mark", error));

    // A window on the output monitor: looked at again when it is shown, hidden or closed.
    private void WatchOnAir(Form window) => _onAir?.Watch(window);

    // The app closes (the end of RunClosingWork): the mark goes and nothing takes it again.
    private void EndOnAirMark() => _onAir?.End();
}

/// <summary>
/// a089: the app's hold on the on-air mark, looked at again on each change it is told of (the show's start and end, an
/// output window shown, hidden or closed, the key screen shown or gone); <see cref="End"/> when the app closes. Apart from
/// the main form, so a test can drive it with a show and windows of its own.
/// </summary>
internal sealed class OnAirWatch
{
    private readonly Control _ui;
    private readonly LiveShowState _show;
    private readonly Func<Form?> _camera, _mediaPlayer;
    private readonly Func<bool> _keyScreenShown;
    private readonly OnAirSwitch _mark;
    private bool _ended;

    /// <param name="ui">The main form: a change heard on another thread is looked at on its thread.</param>
    internal OnAirWatch(Control ui, LiveShowState show, Func<Form?> camera, Func<Form?> mediaPlayer, Func<bool> keyScreenShown,
        string name, Action<Exception> failed)
    {
        (_ui, _show, _camera, _mediaPlayer, _keyScreenShown) = (ui, show, camera, mediaPlayer, keyScreenShown);
        _mark = new OnAirSwitch(name, failed);
        show.RunningChanged += MayChange;
        show.PowerPointShowMayBeUpChanged += MayChange;
    }

    internal bool Held => _mark.Held;

    internal void Watch(Form window)
    {
        window.VisibleChanged += MayChange;
        window.FormClosed += MayChange;
        if (window is FrmLaunchMediaPlayer player) player.PlayingUnseenChanged += MayChange;
    }

    internal void Watch(CaptionKeyScreen keyScreen)
    {
        keyScreen.ShownChanged += MayChange;
        Sync();
    }

    private void MayChange(object? sender, EventArgs e)
    {
        if (_ended) return;
        bool here = !_ui.InvokeRequired;
        if (here) Sync();
        // (again once the change has settled: a window being closed still counts as visible now)
        if ((!here || sender is Form) && _ui.IsHandleCreated && !_ui.IsDisposed) _ui.BeginInvoke((MethodInvoker)Sync);
    }

    // (the show counts until its PowerPoint clean-up has reported that no slide show of the app is left)
    private void Sync() => _mark.Set(!_ended
        && FrmMain.AudienceOutputOn(_show.Running || _show.PowerPointShowMayBeUp, _camera(), _mediaPlayer(), _keyScreenShown()));

    internal void End()
    {
        _ended = true;
        _show.RunningChanged -= MayChange;
        _show.PowerPointShowMayBeUpChanged -= MayChange;
        _mark.Dispose();
    }
}
