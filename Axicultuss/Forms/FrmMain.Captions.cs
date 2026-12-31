#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Forms.Integration;
using Axicultus.Captions;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Wpf.Captions;
using Axicultus.Licensing;
using Sw = System.Windows;
using SwInput = System.Windows.Input;

namespace Axicultus;

/// <summary>
/// The camera caption tab of the output column (a047 Phase 2): the tab strip over the column and the caption tab in its
/// place (the shared Axicultus.Captions library, WPF, in two ElementHosts), the Output menu's two items (F2, F6), and the
/// commands the caption host takes from this form, and (Phase 2b) the camera caption over the show window. The captions never take the main form down: their start and every
/// callback are guarded and logged; on a failure only the captions stop.
/// </summary>
public partial class FrmMain : ICaptionCommands
{
    /// <summary>The caption server's port, the address OBS's browser source reads. The harness gives its own (not a setting).</summary>
    internal static int CaptionServerPort = 17948;

    // The caption tab's least width, DIP: its column's 300 (CaptionConsole.xaml) with the scroll viewer's margins (2 x 8)
    // and vertical scroll bar (17) round it; at 300 the tab scrolled sideways (harness picture).
    private const int CaptionColumnMinimum = 336;

    private WinFormsCaptionHost? _captionHost;
    private CaptionSession? _captionSession;
    private CaptionBroadcastServer? _captionServer;
    private CaptionRecoveryStore? _captionRecovery;
    private ObsOperator? _captionObs;
    private CaptionConsole? _captionConsole;
    private ElementHost? _captionStripHost, _captionTabHost;
    private ToolStripItem[] _captionMenu = [];
    private int _captionSends; // the caption tab's sends of the picked row under way (IsLoadingAnItem)
    private bool _captionsEnded;

    /// <summary>The caption tab while it is open (the harness drives it).</summary>
    internal CaptionConsole? CaptionTab => _captionConsole;

    internal WinFormsCaptionHost? CaptionHost => _captionHost;

    /// <summary>Whether the caption tab is shown in the output column (else the live tab).</summary>
    internal bool CaptionTabShown => _captionConsole?.Strip.CaptionTab.IsChecked == true;

    // The output column's least width with the tab strip and the caption tab in it (SizeMainColumns); 0 without them.
    private int CaptionColumnMinimumWidth => _captionStripHost == null ? 0 : LogicalToDeviceUnits(CaptionColumnMinimum);

    // From Form1_Load, on the UI thread (the session follows the live output on the thread it is made on). The strip is
    // there from the start, the live tab shown, once OBS's saved settings are read (the caption tab shows them).
    private async void StartCaptions()
    {
        try
        {
            // (the WPF dispatcher's exceptions are caught from Form1_Load on, before the ATEM row and these)
            _captionPicks = new WorshipListPicks(WorshipListItems, SystemInformation.DoubleClickTime);
            _globalShortcuts.TypingInCaptions = () => IsCaptionTextInput(SwInput.Keyboard.FocusedElement, _captionConsole, _captionConsole?.Settings);
            _captionHost = new WinFormsCaptionHost(this) { Atem = _atem }; // (or once StartAtem has made it)
            string folder = _captionHost.StorageFolder;
            _captionSession = NewCaptionSession(_captionHost.Live, Path.Combine(folder, "caption-style.json"));
            // A caption is no item of the service order. A refused one is told in the caption tab and in the banner.
            _captionSession.MayShow = () => Licence.Gate.Allows(LicenceAction.SendOutsideOrder);
            _captionSession.Refusal = () => Licence.Refuse(LicenceAction.SendOutsideOrder);
            // The camera caption on the congregation screen follows the state the host polls and the session's caption
            // (F6, the destination "camera"): nothing in the show window or the show's start and end calls it (design 2h.1).
            _captionHost.Polled += FollowShowWithCameraCaption;
            _captionSession.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName is nameof(CaptionSession.HasAudienceText) or nameof(CaptionSession.HasText)) FollowShowWithCameraCaption();
            };
            // The main form's own show end (GoLive(false): the button, F12, the show window telling it stopped) unchecks the
            // Go Live box first, before its clean-up: the caption goes at that moment (design 2i.3).
            cbGoLive.CheckedChanged += (_, _) => { if (!cbGoLive.Checked) ConcealCameraCaption(); };
            StartKeyScreen(_captionSession, _captionHost);
            _captionServer = new CaptionBroadcastServer(_captionSession, CaptionServerPort);
            _captionRecovery = new CaptionRecoveryStore(Path.Combine(folder, "CaptionRecovery"));
            _captionObs = new ObsOperator(folder, System.Windows.Threading.Dispatcher.CurrentDispatcher);
            await _captionObs.StartAsync();
            if (MainFormClosing || _captionsEnded) return;
            KeepingOutputSplit(() =>
            {
                PlaceCaptionHosts();
                OpenCaptions(captionTab: false);
                FitStripHost();
            });
            AddCaptionMenu();
            _leastWidthsBefore = (MinimumSize, splitContainerMain.Panel2MinSize, splitContainer2.Panel2MinSize);
            SizeMainColumns(); // the output column's least width now holds the caption tab's
        }
        catch (Exception error) // any step: nothing of the captions is left half made (a047 design 2g.7)
        {
            WriteDebugLogThrottled("start the camera captions", error);
            StopCaptions();
            return;
        }
        if (!_captionObs!.AutoConnect) return;
        try { await _captionServer!.StartAsync(); }
        catch (Exception error) { WriteDebugLogThrottled("start the caption server", error); } // (the tab tells it again when used)
    }

    private WorshipListPicks? _captionPicks;
    private (System.Drawing.Size Form, int Main, int Panes)? _leastWidthsBefore;

    /// <summary>
    /// Catches what reaches the WPF dispatcher of the captions (its queued work, its window messages, an async handler
    /// after an await, its timers): written to the log and marked handled. Returns the way to stop.
    /// </summary>
    internal static Action CatchCaptionExceptions(System.Windows.Threading.Dispatcher dispatcher, Action<Exception> log)
    {
        void Caught(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
        {
            try { log(e.Exception); }
            catch { } // (a log that cannot be written is no reason to end)
            e.Handled = true;
        }
        dispatcher.UnhandledException += Caught;
        return () => dispatcher.UnhandledException -= Caught;
    }

    /// <summary>Whether the keyboard is in a text box (or password box) of the caption tab or its settings window.</summary>
    internal static bool IsCaptionTextInput(object? focused, params Sw.Media.Visual?[] roots) =>
        focused is Sw.Controls.Primitives.TextBoxBase or Sw.Controls.PasswordBox && focused is Sw.Media.Visual element
        && Array.Exists(roots, root => root != null && (ReferenceEquals(root, element) || root.IsAncestorOf(element)));

    // The strip docked over the output column and the caption tab filling it. The caption tab's handle is made now, so
    // the tab is loaded and follows the screen from the start; made while the host is shown (an ElementHost made hidden
    // keeps its WPF window hidden when it is shown later: a blank tab), then hidden by OpenCaptions (the live tab shown).
    private void PlaceCaptionHosts()
    {
        var column = splitContainer2.Panel2;
        _captionStripHost = new ElementHost { Name = "captionStripHost", Dock = DockStyle.Top, Height = 0, TabStop = false };
        _captionTabHost = new ElementHost { Name = "captionTabHost", Dock = DockStyle.Fill };
        column.SuspendLayout();
        try
        {
            column.Controls.Add(_captionTabHost);
            column.Controls.Add(_captionStripHost);
            // docked from the back: the strip first, then the column or the tab under it
            column.Controls.SetChildIndex(_captionStripHost, column.Controls.Count - 1);
            KeepNextStripOrder(); // the next strip and the next slides under both (a073 D3, a076)
        }
        finally { column.ResumeLayout(true); }
        _ = _captionTabHost.Handle;
        // The output column, hidden behind the caption tab, keeps the tab's size as the window changes: a hidden control is
        // not laid out, and the splitter the form saves at close would be that of the size it had when it was hidden.
        var tabHost = _captionTabHost;
        tabHost.SizeChanged += (_, _) =>
        {
            if (!splitContainerOutput.Visible && tabHost.Visible && splitContainerOutput.Bounds != tabHost.Bounds)
                Guard("size the hidden output column", () => splitContainerOutput.Bounds = tabHost.Bounds);
        };
    }

    // The strip's height, set at once from its WPF content (an auto-sized host took it later, after the output column's
    // splitter had been given back: the splitter shrank all the same).
    private void FitStripHost()
    {
        var strip = _captionConsole!.Strip;
        strip.Measure(new Sw.Size(double.PositiveInfinity, double.PositiveInfinity));
        _captionStripHost!.Height = (int)Math.Ceiling(strip.DesiredSize.Height * DeviceDpi / 96.0);
        splitContainer2.Panel2.PerformLayout();
    }

    // The strip takes the output column's height from splitContainerOutput, which scales its splitter with its height: the
    // operator's distance (saved at close) would shrink at every start (a047 design 2g.2). Given back after the change.
    private void KeepingOutputSplit(Action change)
    {
        int kept = splitContainerOutput.SplitterDistance, height = splitContainerOutput.Height;
        change();
        if (!LivePictureShown) // (a079: the collapsed container keeps its distance: now for this height)
        {
            _lyricsHiddenAt += splitContainerOutput.Height - height;
            return;
        }
        Guard("keep the output column's splitter", () =>
        {
            int most = splitContainerOutput.Height - splitContainerOutput.SplitterWidth - splitContainerOutput.Panel2MinSize;
            int distance = Math.Max(splitContainerOutput.Panel1MinSize, Math.Min(kept, most));
            if (splitContainerOutput.SplitterDistance != distance) splitContainerOutput.SplitterDistance = distance;
        });
    }

    // The tab strip and the caption tab in the output column, the tab given shown (no keyboard moved).
    private void OpenCaptions(bool captionTab)
    {
        var console = new CaptionConsole(_captionHost!, _captionSession!, _captionServer!, _captionRecovery!, _captionObs!);
        CaptionTheme.Apply(console, dark: false); // (Axicultuss has a light look only)
        ElementHost.EnableModelessKeyboardInterop(console.Settings); // typing in the settings window
        console.Ended += CaptionsEnded;
        console.Strip.CaptionTab.IsChecked = captionTab;
        console.Strip.LiveTab.Checked += (_, _) => ShowCaptionColumn();
        console.Strip.CaptionTab.Checked += (_, _) => ShowCaptionColumn();
        // A click on the strip leaves the keyboard with the tab shown (as the WPF app does); not the ATEM row's (a081): a
        // click on a camera leaves the keyboard where it was.
        console.Strip.AddHandler(Sw.Controls.Primitives.ButtonBase.ClickEvent,
            new Sw.RoutedEventHandler((_, e) => { if (!console.Strip.InAtem(e.OriginalSource)) BeginInvoke(FocusCaptionColumn); }));
        // a081: the ATEM row on its line or under the tabs: the strip's host as high as the strip.
        console.Strip.LinesChanged += () => Guard("fit the caption strip", () =>
        {
            if (_captionConsole == console && _captionStripHost != null) KeepingOutputSplit(FitStripHost);
        });
        var tab = new Sw.Controls.Border { Child = console };
        tab.PreviewKeyDown += CaptionTabKey;
        _captionStripHost!.Child = console.Strip;
        _captionTabHost!.Child = tab;
        _captionConsole = console;
        PlaceAtemRow(); // a081: on the strip's line
        Guard("the output buttons on the caption strip", PlaceOutputButtons); // a082: so are the live header's buttons
        ShowCaptionColumn(focus: false);
    }

    /// <summary>F2 and Output › Camera captions: the caption tab, or the live tab (the hidden one keeps following).</summary>
    internal void ShowCaptionTab(bool captions)
    {
        if (_captionConsole is not { } console) return;
        (captions ? console.Strip.CaptionTab : console.Strip.LiveTab).IsChecked = true;
        ShowCaptionColumn();
    }

    private void ShowCaptionColumn(bool focus = true)
    {
        if (_captionConsole is not { } console || _captionTabHost == null) return;
        bool captions = CaptionTabShown, wasHidden = !splitContainerOutput.Visible;
        console.Visibility = captions ? Sw.Visibility.Visible : Sw.Visibility.Collapsed; // (its IsVisible: only shown it picks rows)
        _captionTabHost.Visible = captions;
        if (captions && !wasHidden)
        {
            _outputTopWhenHidden = panelOutputTop.Size;
            KeepOutputRows();
        }
        splitContainerOutput.Visible = !captions;
        SetNextSlidesTabStop(!captions);
        if (_atem is { } atem) Guard("ATEM: show the row's status dot", () => atem.Row.StatusDotShown = !captions); // (a077: the ATEM chip says it)
        // a076: the next slides' rows changed under the caption tab: the live picture fitted to the column now shown.
        if (!captions) FitOutputPictureIfPending();
        // The output column back at another size (the window changed while it was hidden): its deck's thumbnails, which
        // its own Resize handler skips while hidden, are laid out again for that size.
        if (!captions && wasHidden && panelOutputTop.Size != _outputTopWhenHidden && flowLayoutOutputPowerPoint.Visible)
            Guard("lay out the output column's slides again", () => DisplayOutputPowerPointThumbnails(Gf.OutputItem.CurSlide));
        if (focus) BeginInvoke(FocusCaptionColumn);
    }

    private System.Drawing.Size _outputTopWhenHidden;

    private void FocusCaptionColumn()
    {
        if (MainFormClosing) return;
        if (!FocusCaptionTabInstead()) FocusOutputArea();
    }

    /// <summary>
    /// FocusOutputArea's keyboard while the caption tab is shown (the output column it would focus is hidden): the
    /// caption tab, never left in the worship list. Not while the tab's own send of a picked row runs: the operator's
    /// keyboard stays where it is (picking the next row with the arrows). False when the output column is shown.
    /// </summary>
    internal bool FocusCaptionTabInstead()
    {
        if (_captionConsole is not { } console || !CaptionTabShown) return false;
        if (_captionSends > 0 || MainFormClosing) return true;
        _captionTabHost!.Focus();
        console.ReleaseFocus();
        return true;
    }

    // Another worship list: a new caption tab for it, on the tab shown; the main form closing: the strip goes.
    private void CaptionsEnded(bool planChanged)
    {
        bool captions = CaptionTabShown, keyboard = _captionTabHost?.ContainsFocus == true;
        if (_captionStripHost != null) _captionStripHost.Child = null;
        if (_captionTabHost != null) _captionTabHost.Child = null;
        _captionConsole = null;
        Guard("ATEM: the row back in its own place", PlaceAtemRow); // (a new strip takes it again)
        Guard("the output buttons back in the live header", PlaceOutputButtons);
        if (!planChanged || _captionsEnded) return;
        BeginInvoke(() =>
        {
            if (_captionConsole != null || _captionsEnded || MainFormClosing) return;
            try
            {
                OpenCaptions(captions);
                if (keyboard) FocusCaptionColumn();
            }
            catch (Exception error)
            {
                WriteDebugLogThrottled("open the camera captions of another worship list", error);
                StopCaptions();
            }
        });
    }

    // Output › Camera captions (F2) and Camera captions on/off (F6), after Restart current item.
    private void AddCaptionMenu()
    {
        var tab = new ToolStripMenuItem(MenuText.Output_CameraCaptions) { Name = "Menu_CameraCaptions", ShortcutKeys = Keys.F2 };
        tab.Click += (_, _) => Guard("switch the caption tab", () => ShowCaptionTab(!CaptionTabShown));
        var onAir = new ToolStripMenuItem(MenuText.Output_CaptionToggle) { Name = "Menu_CaptionOnAir", ShortcutKeys = Keys.F6 };
        onAir.Click += (_, _) => Guard("show or hide the camera caption", () => _captionConsole?.ToggleOnAir());
        _captionMenu = [new ToolStripSeparator(), tab, onAir];
        Menu_MainOutput.DropDownItems.AddRange(_captionMenu);
    }

    private static void Guard(string action, Action step)
    {
        try { step(); }
        catch (Exception error) { WriteDebugLogThrottled(action, error); }
    }

    /// <summary>
    /// One step per key press (a047 design 2f.1): whether a global hook of the main form acts on this key. The arrow hook
    /// (on key up) and the media player's (Space, Esc, Enter) pass the key on, so the caption tab must not act on it too.
    /// F7 and F8 pass on as well, but the tab has no function key of its own; F9 and F10 the hook swallows.
    /// </summary>
    internal bool GlobalHookTakes(SwInput.Key key, SwInput.ModifierKeys modifiers) => key switch
    {
        SwInput.Key.Up or SwInput.Key.Down => Gf.Shortcuts.GlobalArrow || modifiers.HasFlag(SwInput.ModifierKeys.Control) && Gf.Shortcuts.GlobalCtrlArrow,
        SwInput.Key.Space or SwInput.Key.Enter or SwInput.Key.Escape => _isMediaPlayerHookActive && VideoHasTheKeys,
        _ => false,
    };

    // Before the caption tab sees a key: one a global hook acts on is left to the hook (a step, a list's or a button's
    // move, Space as the tab's Next: a077); in a text box it is the text's, as in every box of the app.
    private void CaptionTabKey(object sender, SwInput.KeyEventArgs e)
    {
        if (e.Key == SwInput.Key.Escape && EscCancelsTheDrag(e.IsRepeat)) // a119: also in a text box
        {
            e.Handled = true;
            return;
        }
        if (e.OriginalSource is Sw.Controls.Primitives.TextBoxBase or Sw.Controls.PasswordBox) return;
        if (GlobalHookTakes(e.Key == SwInput.Key.System ? e.SystemKey : e.Key, SwInput.Keyboard.Modifiers)) e.Handled = true;
    }

    // A failure in starting or remaking the captions: all of them go (menu, strip, tab, the pick and key watchers, the
    // timer, the least widths), and the main form is as it was without them.
    private void StopCaptions()
    {
        foreach (var item in _captionMenu) Guard("remove the caption menu", () => Menu_MainOutput.DropDownItems.Remove(item));
        _captionMenu = [];
        Guard("stop watching the worship list's picks", () => _captionPicks?.Dispose());
        _captionPicks = null;
        _globalShortcuts.TypingInCaptions = () => false;
        Guard("remove the caption tab", () => KeepingOutputSplit(() =>
        {
            foreach (var host in new[] { _captionStripHost, _captionTabHost })
            {
                if (host == null) continue;
                host.Parent?.Controls.Remove(host);
                host.Dispose();
            }
            _captionStripHost = _captionTabHost = null;
            splitContainerOutput.Visible = true;
        }));
        Guard("ATEM: the row back in its own place", PlaceAtemRow);
        Guard("the output buttons back in the live header", PlaceOutputButtons);
        FitOutputPictureIfPending(); // (a fit left while the tab hid the column)
        SetNextSlidesTabStop(true);
        if (_atem is { } atem) Guard("ATEM: show the row's status dot", () => atem.Row.StatusDotShown = true); // (no tab, no chip)
        if (_leastWidthsBefore is var (form, main, panes))
            Guard("give back the least widths", () => (MinimumSize, splitContainerMain.Panel2MinSize, splitContainer2.Panel2MinSize) = (form, main, panes));
        _leastWidthsBefore = null;
        EndCaptions();
    }

    // The main form closing (RunClosingWork) or the captions stopping: the tab's recovery saved, its settings window
    // closed, the caption server and OBS let go. Each part on its own.
    private void EndCaptions()
    {
        if (_captionsEnded) return;
        _captionsEnded = true;
        Guard("close the camera caption", () => _cameraCaption?.Close());
        _cameraCaption = null;
        Guard("close the key screen", () => _keyScreen?.Dispose());
        _keyScreen = null;
        Guard("leave the ATEM media pool", () => _atemPool?.Dispose());
        _atemPool = null;
        Guard("end the caption tab", () => _captionConsole?.EndSession());
        Guard("stop following the output for the captions", () => _captionHost?.Dispose());
        var (server, obs) = (_captionServer, _captionObs);
        // (off the UI thread: both wait for their own connections to end)
        Guard("stop the caption server and OBS", () => Task.Run(() =>
        {
            Guard("stop OBS", () => obs?.Dispose());
            Guard("stop the caption server", () => server?.Dispose());
        }).Wait(TimeSpan.FromSeconds(3)));
        Guard("save the caption recovery", () => _captionRecovery?.Dispose()); // (waits for the tab's last save)
        Guard("end the caption session", () => _captionSession?.Dispose());
    }

    // ---- the camera caption on the congregation screen (a047 design 2.13, 2h) ----

    private CameraCaptionWindow? _cameraCaption;
    private bool _cameraCaptionFailed;

    /// <summary>The camera caption window over the show window, once made (the harness looks at it).</summary>
    internal CameraCaptionWindow? CameraCaption => _cameraCaption;

    // After each poll of the host and each change of the session's caption for the camera: the caption window shown over
    // the show window's area, or hidden. The show window is only read (its handle, bounds, visibility). A failure stops the
    // camera caption for this run (logged once, not tried again 5 times a second); the show goes on as always.
    private void FollowShowWithCameraCaption()
    {
        if (_captionsEnded || _cameraCaptionFailed || _captionSession is not { } session) return;
        try
        {
            var show = LiveShow;
            if (show != null && !ReferenceEquals(show, _watchedShow)) // (the show window object, made again after a failed load)
            {
                _watchedShow = show;
                // Its hide (after the show end's clean-up) and its handle's end are followed at once, not at the next poll:
                // an owned window stays shown when its owner is only hidden (design 2i.3). Its events, heard from here.
                show.VisibleChanged += (_, _) => FollowShowWithCameraCaption();
                show.HandleDestroyed += (_, _) => ConcealCameraCaption();
            }
            bool shown = show is { IsDisposed: false, IsHandleCreated: true, Visible: true };
            // a084: with no show running, over the live camera's own window.
            Form? owner = Gf.Show.Running ? (shown ? show : null) : CameraWindow is { IsHandleCreated: true, Visible: true } camera ? camera : null;
            var area = owner != null ? CameraCaptionRules.Area(owner.Bounds, Gf.OutputScreen.Bounds) : default;
            // a083: over the live camera the caption goes out with the destination "camera" off too (its default here): the
            // congregation sees the camera, not the full text that is the reason for that default.
            bool cameraText = session.HasAudienceText || Gf.ShowLiveCam && session.HasText;
            if (!CameraCaptionRules.Shows(owner != null, owner != null, Gf.Show.Running && Gf.Show.Black, cameraText, area))
            {
                _cameraCaption?.Conceal();
                return;
            }
            if (_cameraCaption is { } made && made.OwnerHandle != owner!.Handle) // another owner window: one owned by it
            {
                _cameraCaption = null;
                Guard("close the camera caption of an earlier show window", made.Close);
            }
            if (_cameraCaption == null)
            {
                // (a cloak that failed: not shown, written while it repeats (throttled), tried again at the next poll; not latched)
                var window = new CameraCaptionWindow(session, owner!.Handle, error => WriteDebugLogThrottled("cloak the camera caption", error));
                window.Closed += (_, _) => { if (_cameraCaption == window) _cameraCaption = null; }; // (also when its show window goes)
                _cameraCaption = window;
            }
            _cameraCaption.Reveal(area);
        }
        catch (Exception error)
        {
            _cameraCaptionFailed = true;
            WriteDebugLogThrottled("show the camera caption on the congregation screen", error);
            var window = _cameraCaption;
            _cameraCaption = null;
            Guard("close the camera caption", () => window?.Close());
        }
    }

    private FrmLaunchShow? _watchedShow;

    private void ConcealCameraCaption() => Guard("hide the camera caption", () => _cameraCaption?.Conceal());

    // ---- the key screen for an ATEM keyer (a053: the library's CaptionKeyScreen) ----

    private CaptionKeyScreen? _keyScreen;

    /// <summary>The key screen while the captions run (the harness looks at it).</summary>
    internal CaptionKeyScreen? KeyScreen => _keyScreen;

    // Made with the session, ended with the captions (EndCaptions). Looked at again after each poll of the host (the main form
    // moved, the outputs changed with the options or a show opened a media window: a check of a few values while it is on,
    // only the choice while it is off) and once the form has read its monitors again after a change of the display settings
    // (OnMonitorSettingsChanged). Its decisions go to the debug log, a line each time one changes (a064).
    private void StartKeyScreen(CaptionSession session, WinFormsCaptionHost host)
    {
        _keyScreen = new CaptionKeyScreen(session, () => MainFormArea(this), () => OutputAreas(Axicultus.Util.DisplayInfo.Output,
                MediaMonitor(Axicultus.Util.DisplayInfo.GetDisplays(), Gf.ListFormat.MediaOutputMonitorName, Axicultus.Util.DisplayInfo.Output, Gf.Monitors.Wide), LiveShow?.LiveMediaArea),
            (action, error) => WriteDebugLogThrottled("captions: " + action, error), line => WriteDebugLog("captions: " + line));
        FollowPolls(host, _keyScreen);
        _onAir?.Watch(_keyScreen); // a089: the key screen is on air
        // a068: the ATEM media pool destination, through the camera switch's output once it is made (StartAtem)
        _atemPool = new CaptionAtemPool(session, (action, error) => WriteDebugLogThrottled("captions: " + action, error)) { Output = _atem?.Stills };
        host.AtemPool = _atemPool;
    }

    private CaptionAtemPool? _atemPool;

    /// <summary>The ATEM media pool destination while the captions run (the harness looks at it).</summary>
    internal CaptionAtemPool? AtemPool => _atemPool;

    internal static void FollowPolls(WinFormsCaptionHost host, CaptionKeyScreen key)
    {
        host.KeyScreen = key;
        host.Polled += key.Update;
    }

    // Where the show puts media without an item's own monitor (MonitorLayout.ResolveMedia, as FrmLaunchShow does): the
    // options' media monitor, else the output's.
    internal static Axicultus.Util.MonitorPlacement MediaMonitor(IReadOnlyList<Axicultus.Util.MonitorDevice> displays, string name, Axicultus.Util.MonitorPlacement output, bool wide) =>
        Axicultus.Util.MonitorLayout.ResolveMedia(displays, "", name, output, wide);

    // The main form in device pixels; minimized (the form minimizes itself when a show starts in single mode), where it comes
    // back to; none before its window exists.
    internal static Sw.Rect? MainFormArea(Form form) => form.IsHandleCreated && !form.IsDisposed ? CaptionWindowPlacement.Main(form.Handle) : null;

    // The congregation output (its monitor or the custom area, as the show window is placed), the media monitor of the options
    // and the live media window's monitor (an item may set its own), each while in use ("None": not).
    internal static IReadOnlyList<CaptionOutputArea> OutputAreas(Axicultus.Util.MonitorPlacement output,
        Axicultus.Util.MonitorPlacement media, Axicultus.Util.MonitorPlacement? liveMedia)
    {
        var areas = new List<CaptionOutputArea>();
        foreach (var (placement, congregation) in new[] { (output, true), (media, false), (liveMedia ?? default, false) })
            if (placement is { Enabled: true, Bounds: { Width: > 0, Height: > 0 } area } && !(placement.Equals(output) && !congregation))
                areas.Add(new(new Sw.Rect(area.X, area.Y, area.Width, area.Height), congregation));
        return areas;
    }

    /// <summary>
    /// The caption session. In Axicultuss the destination "camera" starts off unless a saved choice of "on" is read (design 2i.1):
    /// the congregation screen shows the full text already. Turned off through the library's own setter, which saves it,
    /// so from then on the operator's choice rules. (The library's default, on, stays for the WPF app.)
    /// </summary>
    internal static CaptionSession NewCaptionSession(Axicultus.Wpf.Captions.ICaptionLiveSource live, string stylePath)
    {
        var session = new CaptionSession(live, null, stylePath);
        // Decided from what was read: a file that is missing, locked, not JSON or without a camera choice leaves the library
        // on its default (on); only a saved "on" keeps it on. (Turning it off saves the style, over an unreadable file too.)
        if (SavedCamera(stylePath) != true) session.AudienceEnabled = false;
        return session;
    }

    private sealed record CameraChoice(bool? Camera = null);

    // The style file's camera choice, read with the library's tolerant reader; null when there is none to read.
    private static bool? SavedCamera(string stylePath)
    {
        try { return File.Exists(stylePath) ? SettingsJson.Read<CameraChoice>(File.ReadAllText(stylePath))?.Camera : null; }
        catch (Exception) { return null; } // (unreadable: no choice was read)
    }

    // ---- ICaptionCommands (a047 design 4) ----

    bool ICaptionCommands.IsLoadingAnItem => _captionSends > 0 || OfficeLib.PowerPointCallLimit.Current != null;

    string ICaptionCommands.PlanName => Gf.OpenLists.WorshipList ?? "";

    // The row the operator picked (WorshipListPicks: a left click once no double-click came, or a key that moved the
    // selection), while it is still in the list and selected. A selection the app makes itself (the first row at the
    // start, the list read again, a template loaded) is no pick: it never sends a row to the output column.
    private ListViewItem? PickedListRow => _captionPicks?.Picked is { ListView: not null, Selected: true } row ? row : null;

    bool ICaptionCommands.PickedInPreview => PickedListRow is { } row && PreviewHolds(row);

    // The preview holds this worship list row (as WorshipListIndexChanged loads it).
    private static bool PreviewHolds(ListViewItem row) => Gf.PreviewItem.Source == ItemSource.WorshipList
        && Gf.PreviewItem.CurItemNo == row.Index + 1 && Gf.PreviewItem.Type + Gf.PreviewItem.ItemID == row.SubItems[1].Text;

    CaptionRow? ICaptionCommands.PickedRow => PickedListRow is { } row
        ? new CaptionRow(row, row.SubItems.Count > 1 ? row.SubItems[1].Text : "", row.SubItems[0].Text) : null;

    bool ICaptionCommands.HasItemBeside(int direction) =>
        direction > 0 ? Gf.OutputItem.CurItemNo < WorshipListItems.Items.Count : Gf.OutputItem.CurItemNo > 1;

    void ICaptionCommands.StepOutput(int direction) => MoveToSlide(Gf.OutputItem, direction > 0 ? KeyDirection.NextOne : KeyDirection.PrevOne);

    void ICaptionCommands.ShowOutputSlide(int slide) => OutputRichTextBox_ShowSlide(slide);

    // As the preview's send to output: the picked row into the preview if it is not there yet, then into the output column.
    void ICaptionCommands.SendPickedToOutput()
    {
        _captionSends++;
        try
        {
            if (PickedListRow is not { } row) throw new InvalidOperationException("No row of the worship list is picked.");
            int index = row.Index;
            string id = row.SubItems[1].Text;
            // The tab never loads the preview (CanSendPicked asks PickedInPreview first): the row's own click or key put it
            // there before the pick was told. Again right before the send (a047 design 2g.6): the show may have started,
            // or another row been picked or the preview been given something else meanwhile.
            if (!PreviewHolds(row)) throw new InvalidOperationException($"The preview no longer holds the picked row {id}: not sent.");
            if (Gf.Show.Running) throw new InvalidOperationException("The show started: the picked row is not sent to the output column.");
            if (!ReferenceEquals(PickedListRow, row) || Gf.GetSelectedIndex(WorshipListItems) != index)
                throw new InvalidOperationException($"The picked row {id} is no longer the selected one: not sent.");
            CopyPreviewToOutput();
            if (Gf.OutputItem.Type + Gf.OutputItem.ItemID != Gf.PreviewItem.Type + Gf.PreviewItem.ItemID)
                throw new InvalidOperationException($"The picked row {id} did not reach the output column.");
            TellReady();
        }
        finally { _captionSends--; }
    }

    void ICaptionCommands.WriteError(string action, Exception error) => WriteDebugLogThrottled("captions: " + action, error);

    void ICaptionCommands.ToggleLiveCamera() => ToggleLiveCamera();

    void ICaptionCommands.StopLiveCamera()
    {
        if (IsCameraOn) ToggleLiveCamera(); // (a row's camera too: OBS wants the device, a141)
    }
}
