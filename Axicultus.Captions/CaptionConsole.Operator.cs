using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Axicultus.Wpf.Captions;

// The operator's side of the console (a037): its place on screen, keys, the settings window, the step strip and the
// next preview. What goes on air is decided in CaptionConsole.xaml.cs as before.
public partial class CaptionConsole
{
    /// <summary>OBS, camera, scenes, browser source, recovery and PPT fine-tuning, in a window of their own.</summary>
    internal CaptionSettingsWindow Settings { get; }

    // The settings window's controls, by the names the console has always used for them.
    private TextBox Host => Settings.Host;
    private TextBox Port => Settings.Port;
    private PasswordBox Password => Settings.Password;
    private TextBlock SavedPassword => Settings.SavedPassword;
    private CheckBox AutoObs => Settings.AutoObs;
    private TextBlock ServerLabel => Settings.ServerLabel;
    private Button AddObsSource => Settings.AddObsSource;
    private TextBox CameraSource => Settings.CameraSource;
    private CheckBox PreviewObsCamera => Settings.PreviewObsCamera;
    private ComboBox Scenes => Settings.Scenes;
    private TextBox SourceName => Settings.SourceName;
    private CheckBox EnableSource => Settings.EnableSource;
    private TextBox Scene1 => Settings.Scene1;
    private TextBox Scene2 => Settings.Scene2;
    private TextBox Scene3 => Settings.Scene3;
    private TextBox Scene4 => Settings.Scene4;
    private Button RecoverButton => Settings.RecoverButton;
    private ComboBox Slides => Settings.Slides;
    private ComboBox Boxes => Settings.Boxes;
    private TextBox Cue => Settings.Cue;

    private void WireSettings()
    {
        Settings.ConnectButton.Click += ConnectObs;
        Settings.CopyUrlButton.Click += CopyBrowserUrl;
        Settings.AddObsSource.Click += AddCaptionSource;
        Settings.ToggleCameraButton.Click += ToggleCamera;
        Settings.SwitchSceneButton.Click += SwitchScene;
        Settings.RecoverButton.Click += Recover;
        Settings.ReloadDeckButton.Click += OpenLiveDeck;
        Settings.OpenDeckButton.Click += OpenDeck;
        Settings.Slides.SelectionChanged += SlideSelected;
        Settings.Boxes.SelectionChanged += BoxSelected;
        Settings.SaveCueButton.Click += SaveOverride;
        Settings.PreviewKeyDown += OnSettingsKey;
    }

    // A message about something done in the settings window: shown there and on the console.
    private string Told { set => Status.Text = Settings.SettingsStatus.Text = value; }

    // While nothing goes out (hidden, or the output screen off), what would go out, for the dim preview. The camera
    // hint stays behind captions and is hidden while one (or the dim one) is drawn.
    private void UpdateHeld()
    {
        if (!IsVisible) return; // (not seen: laid out when shown, IsVisibleChanged)
        _editor.Held = _captions.Visible && !_captions.ScreenOff ? null
            : new("", _captions.ReadyImage, _captions.ReadyText, _captions.CaptionLines, _captions.ScoreSize,
                _captions.CaptionBackground, _captions.CaptionForeground, _captions.CaptionSize, _captions.ScoreBackground);
        PreviewHint.Visibility = _captions.HasText || _editor.Held?.HasText == true ? Visibility.Collapsed : Visibility.Visible;
    }

    // a094: the look tried in the preview with a test text of 1 to 3 lines, as high as that many lines. Nothing is sent and
    // the kept line count stays; it ends when the caption moves on (CaptionChanged) or the fold or the tab is left.
    private bool _testedOnAir; // the caption was on air when the test began

    private void TestChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized) return; // (during InitializeComponent)
        _testedOnAir = _captions.Visible;
        ShowTest();
    }

    private void EndTest() => TestOff.IsChecked = true;

    private void ShowTest()
    {
        int lines = Test1.IsChecked == true ? 1 : Test2.IsChecked == true ? 2 : Test3.IsChecked == true ? 3 : 0;
        RealCaption.Visibility = lines == 0 ? Visibility.Visible : Visibility.Collapsed;
        TestCaption.Visibility = TestBadge.Visibility = lines == 0 ? Visibility.Collapsed : Visibility.Visible;
        TestCaption.DataContext = lines == 0 ? null
            : new CaptionLook("", null, string.Join('\n', CaptionText.Get("CaptionConsole", "TestText").Split(" / ").Take(lines)), lines, _captions.ScoreSize,
                _captions.CaptionBackground, _captions.CaptionForeground, _captions.CaptionSize);
    }

    private ComboBox[] LookLists => [LinesBox, ScoreSizeBox, ScoreBackBox, TextSizeBox, ClearBox];

    /// <summary>The tab strip over the output (live) column: the live and caption tabs and the on-air switch.</summary>
    internal CaptionTabStrip Strip { get; }

    /// <summary>The camera preview's height: the column's width at 16:9 (auto) until its splitter is moved.</summary>
    internal GridLength PreviewHeight => StageRow.Height;

    // The splitter was let go (the mouse, or a key on it): the height is kept with the caption's other choices, for the
    // tab of another worship list and the next start of the app.
    private void KeepPreview(object sender, RoutedEventArgs e)
    {
        if (StageRow.Height.IsAbsolute && StageRow.Height.Value != _captions.Style.Preview)
            _captions.SetStyle(_captions.Style with { Preview = StageRow.Height.Value });
    }

    // The splitter is about to move (the mouse or a key pressed on it): the preview grows no further than leaves the upper
    // part its least in the height seen. (Beside a row of a set height a splitter asks only that row's limits, not the
    // other's least.)
    private void LimitPreview(object sender, RoutedEventArgs e) =>
        StageRow.MaxHeight = Math.Max(StageRow.ActualHeight,
            Body.ViewportHeight - UpperRow.MinHeight - Column.RowDefinitions[1].ActualHeight - Column.RowDefinitions[3].ActualHeight);

    /// <summary>The on-air switch (on the tab strip, seen on both tabs).</summary>
    internal Button AirButton => Strip.AirButton;

    // After a mouse click on a button, check box, radio or the strip the keyboard does not stay there: typing, it goes to
    // the box; following, to the tab itself (no focus mark). Lists and text boxes keep it. A click anywhere else in the
    // tab (its empty space) brings the keyboard here from the rest of the main window, so Space is the on-air switch.
    private void ReleaseClickFocus(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || !ClickedControl(e.OriginalSource as DependencyObject) && IsKeyboardFocusWithin) return;
        Dispatcher.InvokeAsync(ReleaseFocus, System.Windows.Threading.DispatcherPriority.Input);
    }

    // The look lists: picked with the mouse, the keyboard does not stay in the list when it closes (an arrow would change
    // the caption's look on air); opened with the keyboard, it stays.
    private bool _listByMouse;

    private void WatchLookLists()
    {
        foreach (var list in LookLists)
        {
            list.PreviewMouseDown += (_, _) => _listByMouse = true;
            list.PreviewKeyDown += (_, _) => { if (!list.IsDropDownOpen) _listByMouse = false; };
            list.DropDownClosed += (_, _) =>
            {
                if (!_listByMouse) return;
                _listByMouse = false;
                Dispatcher.InvokeAsync(ReleaseFocus, System.Windows.Threading.DispatcherPriority.Input);
            };
        }
    }

    private static bool ClickedControl(DependencyObject? element)
    {
        // (up to the top: a look list's click lands on the button inside it, and a list left by the keyboard closes again)
        bool clicked = false;
        for (; element != null; element = element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) ?? LogicalTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element))
        {
            if (element is TextBoxBase or PasswordBox or ComboBox or ComboBoxItem) return false;
            clicked |= element is ButtonBase or ListBoxItem or ListBox or GridSplitter;
        }
        return clicked;
    }

    /// <summary>The keyboard to the tab while it shows: typing, to the box; following, to the tab itself.</summary>
    internal void ReleaseFocus()
    {
        if (IsVisible) FocusKeepingColumn(DirectMode.IsChecked == true ? Draft : Surface);
    }

    // The keyboard to the box or the tab itself. A focused box asks to be seen: a scrolled column stays where it is.
    private void FocusKeepingColumn(IInputElement target)
    {
        double kept = Body.VerticalOffset;
        if (target is DependencyObject element && FocusManager.GetFocusScope(element) is { } scope)
            FocusManager.SetFocusedElement(scope, target); // (also when the window is not the active one)
        target.Focus();
        Body.ScrollToVerticalOffset(kept);
    }

    // The wheel over the steps or the typed box scrolls them; at their end (a low column) it scrolls the column.
    private void ColumnWheel(object sender, MouseWheelEventArgs e)
    {
        if (DropDownOpen(LookLists)) return; // an open list's own wheel
        for (var at = e.OriginalSource as DependencyObject; at != null && at != Body;
             at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            if (at is Popup) return;
            if (at is not ScrollViewer inner) continue;
            if (e.Delta > 0 ? inner.VerticalOffset > 0 : inner.VerticalOffset < inner.ScrollableHeight) return; // its own
            Body.ScrollToVerticalOffset(Body.VerticalOffset - e.Delta / 120d * WheelStep(SystemParameters.WheelScrollLines, Body.ViewportHeight));
            e.Handled = true;
            return;
        }
    }

    // A wheel notch, as a ScrollViewer's own: the system's lines of 16 DIP, or a screen ("one screen at a time": -1).
    internal static double WheelStep(int lines, double viewport) => lines > 0 ? lines * 16 : viewport;

    // After a click on the take button or the on-air switch while typing, the next words go into the box.
    private void BackToDraft(object sender, RoutedEventArgs e)
    {
        if (DirectMode.IsChecked == true && IsVisible) FocusKeepingColumn(Draft);
    }

    private void OpenSettings(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is { } window) Settings.Owner ??= window;
        else if (HostWindow() is var top and not 0) new System.Windows.Interop.WindowInteropHelper(Settings).Owner = top; // (no WPF window: an ElementHost's form)
        PlaceSettings();
        if (Settings.AtemSection.Content != null) FillKeyMonitors(); // (the monitors as they are now; else in the ATEM settings window)
        Settings.Show();
        Settings.Activate();
    }

    // Every time it opens: over the window the tab is in (the main window), within the work area of its screen as the
    // screens are now (scrolling below its own minimum).
    private void PlaceSettings()
    {
        var screens = _screens();
        if (screens.Count == 0 || CaptionWindowPlacement.Bounds(HostWindow()) is not { } console) return;
        var screen = CaptionWindowPlacement.At(new Point(console.Left + console.Width / 2, console.Top + console.Height / 2), screens);
        var size = CaptionWindowPlacement.Bounds(Settings) is { } shown && Settings.IsVisible ? shown.Size
            : new Size(Settings.Width * screen.Scale, Settings.Height * screen.Scale);
        var wanted = new Rect(console.Left + (console.Width - size.Width) / 2, console.Top + (console.Height - size.Height) / 2, size.Width, size.Height);
        CaptionWindowPlacement.Apply(Settings, CaptionWindowPlacement.Inside(wanted, screen.WorkArea),
            CaptionWindowPlacement.Minimum(new Size(SettingsMinWidth, SettingsMinHeight), screen));
    }

    // The top-level window the tab is in: its WPF window, else (hosted in another toolkit's window: Axicultuss's
    // ElementHost) the top-level window of its HWND; 0 while it is in none.
    private nint HostWindow() => Window.GetWindow(this) is { } window ? new System.Windows.Interop.WindowInteropHelper(window).Handle
        : PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource source ? Axicultus.Interop.DesktopWindows.GetRootWindow(source.Handle) : 0;

    // ---- the settings window's screens ----

    private readonly Func<IReadOnlyList<CaptionScreen>> _screens; // read again each time the settings window opens
    private const double SettingsMinWidth = 680, SettingsMinHeight = 480;

    // ---- the ATEM destination: its check box here; in the settings window its method, the key screen's (a053) monitor and
    // colour, the media pool's (a068) keyer, stills and transition ----

    private CaptionKeyScreen? _key; // the host's (null: it has none, and none of it is shown)
    private CaptionAtemPool? _pool; // the host's (null: it has none, and only the key screen is offered)
    private bool _showingKey; // the settings window's key controls are being set from the choices: no choice of the operator

    private void WireKeyScreen()
    {
        _key = _host.KeyScreen;
        if (_key == null)
        {
            ToKey.Visibility = AtemCard.KeyScreenCard.Visibility = Visibility.Collapsed;
            ShowKeyChip();
            return;
        }
        _key.Changed += KeyScreenChanged;
        AtemCard.KeyMonitors.SelectionChanged += KeyMonitorPicked;
        AtemCard.KeyMonitors.PreviewMouseWheel += ScrollPastList;
        AtemCard.KeyGreen.Checked += (_, _) => PickKey(style => style with { KeyColor = CaptionStyle.GreenKey });
        AtemCard.KeyBlack.Checked += (_, _) => PickKey(style => style with { KeyColor = CaptionStyle.BlackKey });
        _pool = _host.AtemPool;
        if (_pool == null)
        {
            AtemCard.KeyMethods.Visibility = Visibility.Collapsed;
            // (a media pool kept from a run of a host that had one: this one only has the key screen, and no way to choose it)
            if (_captions.Style.KeyMethod == CaptionStyle.PoolMethod) _captions.SetStyle(_captions.Style with { KeyMethod = CaptionStyle.ScreenMethod });
        }
        else
        {
            _pool.Changed += KeyScreenChanged;
            AtemCard.KeyMethodScreen.Checked += (_, _) => PickKey(style => style with { KeyMethod = CaptionStyle.ScreenMethod });
            AtemCard.KeyMethodPool.Checked += (_, _) => PickKey(style => style with { KeyMethod = CaptionStyle.PoolMethod });
            AtemCard.PoolDsk.Checked += (_, _) => PickKey(style => style with { PoolKeyer = CaptionStyle.DownstreamKeyer });
            AtemCard.PoolUsk.Checked += (_, _) => PickKey(style => style with { PoolKeyer = CaptionStyle.UpstreamKeyer });
            AtemCard.PoolCut.Checked += (_, _) => PickKey(style => style with { PoolAuto = false });
            AtemCard.PoolAuto.Checked += (_, _) => PickKey(style => style with { PoolAuto = true });
            foreach (var slots in new[] { AtemCard.PoolFirst, AtemCard.PoolLast })
            {
                for (int slot = 1; slot <= CaptionStyle.PoolSlots; slot++) slots.Items.Add(slot);
                slots.PreviewMouseWheel += ScrollPastList;
            }
            // (a first after the last moves the last with it)
            AtemCard.PoolFirst.SelectionChanged += (_, _) =>
            {
                if (AtemCard.PoolFirst.SelectedItem is int first) PickKey(style => style with { PoolFirst = first, PoolLast = Math.Max(first, style.PoolLast) });
            };
            AtemCard.PoolLast.SelectionChanged += (_, _) =>
            {
                if (AtemCard.PoolLast.SelectedItem is int last) PickKey(style => style with { PoolLast = Math.Max(style.PoolFirst, last) });
            };
        }
        ShowKeyScreen();
    }

    private void KeyScreenChanged(object? sender, EventArgs e) => ShowKeyScreen();

    // The check box (named for the method; for the key screen off and saying where to choose a monitor while none is), why
    // the caption is not shown that way, and the settings window's choices.
    private void ShowKeyScreen()
    {
        if (_key == null) return;
        var style = _captions.Style;
        bool pool = _pool != null && style.KeyMethod == CaptionStyle.PoolMethod;
        bool chosen = pool || style.KeyMonitor != null;
        ToKey.Content = CaptionText.Get("CaptionConsole", pool ? "ToPool" : "ToKey");
        ToKey.IsEnabled = chosen;
        ToKey.ToolTip = CaptionText.Get("CaptionConsole", pool ? "ToPoolTip" : chosen ? "ToKeyTip" : "ToKeyNoMonitorTip");
        ShowKeyChip();
        _showingKey = true;
        try
        {
            (style.KeyColor == CaptionStyle.BlackKey ? AtemCard.KeyBlack : AtemCard.KeyGreen).IsChecked = true;
            if (_pool == null) return;
            (pool ? AtemCard.KeyMethodPool : AtemCard.KeyMethodScreen).IsChecked = true;
            AtemCard.PoolPanel.Visibility = pool ? Visibility.Visible : Visibility.Collapsed;
            AtemCard.KeyScreenPanel.Visibility = pool ? Visibility.Collapsed : Visibility.Visible;
            (style.PoolKeyer == CaptionStyle.UpstreamKeyer ? AtemCard.PoolUsk : AtemCard.PoolDsk).IsChecked = true;
            // USK 1 by CUT only (its AUTO would be the whole transition's): shown as such; the choice is kept for DSK 1.
            bool upstream = style.PoolKeyer == CaptionStyle.UpstreamKeyer;
            AtemCard.PoolAuto.IsEnabled = !upstream;
            AtemCard.PoolAuto.ToolTip = upstream ? CaptionText.Get("CaptionSettingsWindow", "PoolAutoUskTip") : null;
            (style.PoolAuto && !upstream ? AtemCard.PoolAuto : AtemCard.PoolCut).IsChecked = true;
            AtemCard.PoolFirst.SelectedItem = style.PoolFirst;
            AtemCard.PoolLast.SelectedItem = style.PoolLast;
        }
        finally { _showingKey = false; }
    }

    // "Not used" first, then each monitor (number, size, the primary marked); the main window's monitor and the output screen
    // are marked and cannot be picked; a kept monitor not connected now stays in the list, chosen and marked.
    private void FillKeyMonitors()
    {
        if (_key == null) return;
        var items = new List<ComboBoxItem> { new() { Content = CaptionText.Get("CaptionSettingsWindow", "KeyNone"), Tag = null } };
        string? chosen = _captions.Style.KeyMonitor;
        try
        {
            foreach (var (screen, refusal) in _key.Listed())
            {
                var text = CaptionText.Format("CaptionSettingsWindow", "KeyMonitorItem", CaptionKeyScreen.Label(screen.Name), (int)screen.Bounds.Width, (int)screen.Bounds.Height);
                if (screen.Primary) text += " " + CaptionText.Get("CaptionSettingsWindow", "KeyPrimary");
                if (refusal != null) text += " " + CaptionText.Get("CaptionSettingsWindow", refusal switch { "KeyOnOutput" => "KeyOutputMark", "KeyOnOtherOutput" => "KeyOtherOutputMark", _ => "KeyMainWindowMark" });
                items.Add(new() { Content = text, Tag = screen.Name, IsEnabled = refusal == null });
            }
        }
        catch (Exception error) { _host.WriteError("list the monitors for the key screen", error); } // (the list then has the choice only)
        if (chosen != null && !items.Any(item => string.Equals(item.Tag as string, chosen, StringComparison.OrdinalIgnoreCase)))
            items.Add(new() { Content = CaptionKeyScreen.Label(chosen) + " " + CaptionText.Get("CaptionSettingsWindow", "KeyMissingMark"), Tag = chosen, IsEnabled = false });
        _keyOnBeforeNotUsed = false;
        _showingKey = true;
        try
        {
            AtemCard.KeyMonitors.Items.Clear();
            foreach (var item in items) AtemCard.KeyMonitors.Items.Add(item);
            AtemCard.KeyMonitors.SelectedItem = items.FirstOrDefault(item => string.Equals(item.Tag as string, chosen, StringComparison.OrdinalIgnoreCase)) ?? items[0];
        }
        finally { _showingKey = false; }
    }

    // The key screen was on when "not used" was passed in this opening of the settings window (the arrows on the closed list
    // go through it on the way to another monitor): a monitor picked after it turns the key screen back on.
    private bool _keyOnBeforeNotUsed;

    // A monitor picked (the destination stays as it was; "not used" turns it off).
    private void KeyMonitorPicked(object sender, SelectionChangedEventArgs e)
    {
        if (_showingKey || AtemCard.KeyMonitors.SelectedItem is not ComboBoxItem item) return;
        var monitor = item.Tag as string;
        if (monitor == null) _keyOnBeforeNotUsed |= _captions.Style.Key;
        bool on = monitor != null && (_captions.Style.Key || _keyOnBeforeNotUsed);
        if (monitor != null) _keyOnBeforeNotUsed = false;
        _captions.SetStyle(_captions.Style with { KeyMonitor = monitor, Key = on });
    }

    // The wheel over a closed list (the monitors, the stills) scrolls the settings window, never picks another item (a closed
    // list that has the keyboard turns its choice with the wheel).
    private void ScrollPastList(object sender, System.Windows.Input.MouseWheelEventArgs e)
    {
        if (sender is not ComboBox list || list.IsDropDownOpen) return;
        e.Handled = true;
        for (DependencyObject? at = list; at != null; at = VisualTreeHelper.GetParent(at))
            if (at is ScrollViewer scroll)
            {
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset - e.Delta / 120d * WheelStep(SystemParameters.WheelScrollLines, scroll.ViewportHeight));
                return;
            }
    }

    // (shown again after: a choice the style puts back in range, as it was, changes nothing the console would hear of)
    private void PickKey(Func<CaptionStyle, CaptionStyle> choice)
    {
        if (_showingKey) return;
        _captions.SetStyle(choice(_captions.Style));
        ShowKeyScreen();
    }

    // ---- keys ----

    private static readonly Dictionary<Key, int> DisplayKeys = new()
    {
        [Key.D1] = 0, [Key.NumPad1] = 0, [Key.D2] = 1, [Key.NumPad2] = 1, [Key.D3] = 2, [Key.NumPad3] = 2, [Key.D4] = 3, [Key.NumPad4] = 3,
    };

    // Space is Next (a077: F6 and the switch alone show and hide; typing, Space is the text's), 1-4 the display (auto, text,
    // score, score and text; only while following the screen, where those buttons are), Esc hides, the arrows step. Space
    // and the digits are the text's own in a text box or while a syllable is being put together; the arrows in a text box
    // too. A held key does not race the output screen when a step turns it.
    private void OnKey(object sender, KeyEventArgs e)
    {
        if (_obs.TrySceneShortcut(e)) { e.Handled = true; return; }
        bool typing = e.OriginalSource is TextBoxBase or PasswordBox or ComboBox or ComboBoxItem;
        // A button, check box, radio, step, list or the preview's splitter the operator chose with Tab keeps its own Space and arrows.
        bool chosen = e.OriginalSource is ButtonBase or ListBoxItem or ListBox or GridSplitter;
        bool plain = !typing && !_editor.IsComposing && e.Key != Key.ImeProcessed && Keyboard.Modifiers == ModifierKeys.None;
        if (e.Key == Key.Escape && ChipDetail.IsOpen) // (the first Esc closes the chip's details only)
        {
            ChipDetail.IsOpen = false;
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !_editor.IsComposing && !e.IsRepeat && !DropDownOpen(LookLists))
        {
            _editor.HideCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Space && plain && !chosen)
        {
            if (!e.IsRepeat && ScreenPanel.IsVisible) Step(1);
            e.Handled = true;
        }
        else if (plain && ScreenMode.IsChecked == true && DisplayKeys.TryGetValue(e.Key, out int display))
        {
            new[] { AutoShow, TextOnly, ScoreOnly, ScoreAndText }[display].IsChecked = true;
            e.Handled = true;
        }
        else if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right && ScreenPanel.IsVisible && !typing && !chosen)
        {
            if (!(e.IsRepeat && StepsTurnOutput)) Step(e.Key is Key.Down or Key.Right ? 1 : -1);
            e.Handled = true;
        }
    }

    // In the settings window: the scene shortcuts, and Esc hides the caption (an open list only closes).
    private void OnSettingsKey(object sender, KeyEventArgs e)
    {
        if (_obs.TrySceneShortcut(e)) { e.Handled = true; return; }
        if (e.Key != Key.Escape || e.IsRepeat || DropDownOpen(Settings.Scenes, Settings.Slides, Settings.Boxes, AtemCard.KeyMonitors, AtemCard.PoolFirst, AtemCard.PoolLast)) return;
        _editor.HideCommand.Execute(null);
        e.Handled = true;
    }

    private static bool DropDownOpen(params ComboBox[] boxes) => boxes.Any(box => box.IsDropDownOpen);

    // The typed caption's box shows at least three lines (a caption has up to three) at any interface size; the steps
    // at least one row. A lower column (a small main window) scrolls rather than cutting a control off: its least height
    // is that of the rows of fixed height and the source's least. Fitted again when those rows change size, when the
    // source changes and when the box's font changes. Three lines are measured as Hangul lays them out (a fallback font
    // may space lines wider).
    private void FitColumn()
    {
        var lines = new FormattedText("가나다\n가나다\n가나다", System.Globalization.CultureInfo.CurrentUICulture, Draft.FlowDirection, // not UI text
            new Typeface(Draft.FontFamily, Draft.FontStyle, Draft.FontWeight, Draft.FontStretch), Draft.FontSize, Brushes.Black,
            VisualTreeHelper.GetDpi(Draft).PixelsPerDip);
        Draft.MinHeight = lines.Height + Draft.Padding.Top + Draft.Padding.Bottom + Draft.BorderThickness.Top + Draft.BorderThickness.Bottom
            + 1; // (1: layout rounding)
        double source = DirectMode.IsChecked == true
            ? Draft.MinHeight + TakeButton.ActualHeight + TakeButton.Margin.Top + InstantRow.ActualHeight + InstantRow.Margin.Top
            : StepsLabel.ActualHeight + StepsLabel.Margin.Top + StepArea.Margin.Top + StepStrip.MinHeight;
        static double Fixed(Grid grid) => grid.RowDefinitions.Where(row => !row.Height.IsStar).Sum(row => row.ActualHeight);
        double upper = Fixed(Upper) + SourceArea.Margin.Top + source;
        UpperRow.MinHeight = upper; // the splitter over the camera preview stops there
        // A preview the operator never sized: 16:9 of the column's width, but no taller than leaves the rest of the tab in
        // view (a wide, short column pushed the look row out; a047 design 2g.8). A height the operator gave is kept. (On the
        // stage, not its row: an auto row measures what it holds with no height limit.)
        Stage.MaxHeight = !StageRow.Height.IsAuto ? double.PositiveInfinity : Math.Max(StageRow.MinHeight,
            Body.ViewportHeight - upper - Column.RowDefinitions[1].ActualHeight - Column.RowDefinitions[3].ActualHeight - 2); // (2: layout rounding)
        double least = upper + Fixed(Column);
        // The column's width comes and goes with its scroll bar, and the camera row and the look row with the width: a
        // least height that followed every such change would show and hide the bar for ever (a layout loop). It grows at
        // once; it shrinks only by more than the bar's change can make (a little extra to scroll, never a control cut).
        Fits++;
        // (a preview at its cap no longer follows the width: no loop to guard against, the column fits at once)
        bool capped = StageRow.Height.IsAuto && Stage.ActualHeight >= Stage.MaxHeight - 1;
        if (least > Column.MinHeight || Column.MinHeight - least > ScrollBarSlack || capped && least < Column.MinHeight) Column.MinHeight = least;
    }

    private const double ScrollBarSlack = 64;

    /// <summary>How often the column was fitted (a test sees that it settles).</summary>
    internal int Fits { get; private set; }

    private bool _fitPending;

    // After the layout that changed a row (the rows' heights are known then); once for many changes.
    private void RefitColumn()
    {
        if (_fitPending) return;
        _fitPending = true;
        Dispatcher.InvokeAsync(() => { _fitPending = false; if (!_closed) FitColumn(); }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private Action? _stopWatchingFonts;

    private void WatchColumn()
    {
        foreach (var part in new FrameworkElement[] { StepsLabel, TakeButton, InstantRow, Status, RecoveryRow, NavArea, ChipsArea, Stage, LookArea, Body })
            part.SizeChanged += (_, _) => RefitColumn();
        EventHandler refit = (_, _) => RefitColumn();
        var fonts = new[] { Control.FontSizeProperty, Control.FontFamilyProperty }
            .Select(font => System.ComponentModel.DependencyPropertyDescriptor.FromProperty(font, typeof(TextBox))).ToArray();
        foreach (var font in fonts) font.AddValueChanged(Draft, refit);
        _stopWatchingFonts = () => { foreach (var font in fonts) font.RemoveValueChanged(Draft, refit); }; // (the descriptor holds the box)
    }

    // ---- the step strip ----

    // Row thumbnails per slide, made once per deck (small copies: they keep no whole picture alive).
    private readonly Dictionary<(string Path, int Slide), ImageSource?[]> _rowThumbs = [];
    private bool _showingSteps; // the strip is being filled or its step set: no pick of the operator
    private CaptionStep? _scrolledTo;

    // Whether slide n sends its score (the rule of ScoreOn for any slide).
    private bool ScoreOnFor(int slide) => ScoreOnly.IsChecked == true || ScoreAndText.IsChecked == true
        || AutoShow.IsChecked == true && _captions.Deck is { } deck && slide <= deck.Slides.Length
            && deck.Slides[slide - 1].Picture != null
            && (_scoreDeck is not { } prepared || !ReferenceEquals(prepared.Deck, deck) || prepared.Slides.Contains(slide));

    // With the recognized lyrics as the caption, a score row gets its own line of them.
    // (the recognized lyrics box, or the whole text they replaced: the caption is the lyrics read on this slide)
    private string? RowLyrics(CaptionDeck deck, int slide, int row, int rows) =>
        deck.Slides[slide - 1].Boxes.FirstOrDefault(b => b.Key == CaptionSession.RecognizedKey)?.Text is { Length: > 0 } read
        && _captions.TextFor(slide, _captions.BoxKey) == read
        && _rowLyrics.TryGetValue((deck.Path, slide), out var lyrics) && lyrics.Length == rows ? lyrics[row] : null;

    // The strip shows the pages of the output panel's song, passage or text (no deck is followed): Slide is the page, from 1.
    private bool _pageSteps;
    private bool _pagesChanged;

    // The panel's pages are replaced one by one, after its text is told: the strip is filled once, afterwards.
    private void OutputPagesChanged()
    {
        if (_pagesChanged) return;
        _pagesChanged = true;
        Dispatcher.InvokeAsync(() =>
        {
            _pagesChanged = false;
            if (_closed) return;
            UpdateSteps();
            TellSinging(); // (the page shown and the one after it, once all are told)
        });
    }

    private static string PageLabel(CaptionPage page) => page.Position.Length > 0 ? page.Position : "1/1";

    private void UpdateSteps()
    {
        if (!IsVisible) return; // (not seen: built when shown)
        DropStepProblemOfElsewhere();
        bool following = ScreenMode.IsChecked == true && _captions.Following && _captions.Deck != null;
        CaptionPage[] pages = ScreenMode.IsChecked == true && !following && _captions.Mirroring ? [.. _host.OutputPages] : [];
        _pageSteps = pages.Length > 0;
        int at = Array.FindIndex(pages, page => page.IsCurrent);
        // a song's, passage's or text's place, large over its name (a deck's slide is UpdateScoreCore's to say)
        if (!following) ScoreRowLabel.Text = at >= 0 ? CaptionText.Format("CaptionConsole", "CaptionPosition", at + 1, pages.Length) : "";
        AutomationProperties.SetName(StepStrip, CaptionText.Get("CaptionConsole", _pageSteps ? "StepsPages" : "StepsDeck"));
        _showingSteps = true;
        try
        {
            IReadOnlyList<CaptionStep> steps = following ? DeckSteps(_captions.Deck!)
                : [.. pages.Select(page => new CaptionStep(page.Index + 1, 0, PageLabel(page), PageLabel(page), StepText(page.Text), null))];
            if (!steps.SequenceEqual(_editor.Steps)) _editor.Steps = steps;
            steps = _editor.Steps; // the strip's own steps (equal ones are kept): the marks below are found by reference
            int row = _rowShown ? _scoreRow : 0;
            _editor.CurrentStep = _pageSteps ? (at >= 0 ? steps[at] : null)
                : steps.FirstOrDefault(s => s.Slide == _captions.CurrentSlide && s.Row == row)
                    ?? steps.FirstOrDefault(s => s.Slide == _captions.CurrentSlide);
            StepStrip.SetCurrentValue(Selector.SelectedItemProperty, _editor.CurrentStep);
            _editor.NextStep = _pageSteps ? (at >= 0 && at + 1 < steps.Count ? steps[at + 1] : null)
                : following ? NextDeckStep(steps) : null;
        }
        finally { _showingSteps = false; }
        // (scrolled to only when the step changes: the operator may be looking further along the strip)
        if (_editor.CurrentStep is { } current && current != _scrolledTo && StepStrip.IsVisible) StepStrip.ScrollIntoView(_scrolledTo = current);
    }

    private List<CaptionStep> DeckSteps(CaptionDeck deck)
    {
        var steps = new List<CaptionStep>();
        for (int n = 1; n <= deck.Slides.Length; n++)
        {
            if (ScoreOnFor(n) && RowThumbs(deck, n) is { Length: > 0 } rows)
                for (int k = 0; k < rows.Length; k++)
                    steps.Add(new(n, k, $"{n}-{k + 1}", CaptionText.Format("CaptionConsole", "StepRow", n, k + 1), "", rows[k]));
            else steps.Add(new(n, 0, $"{n}", CaptionText.Format("CaptionConsole", "StepSlide", n), StepText(_captions.TextFor(n, _chosenKey)), null));
        }
        return steps;
    }

    // The step's whole text in one paragraph, every run of white space (line breaks, tabs) one space: the card wraps it (a054).
    private static string StepText(string text) => string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // shortcut: only slides whose content picture is in the cache get row steps (a render-path score is one step per
    // slide); make rows for renders too if operators ask for them.
    private ImageSource?[]? RowThumbs(CaptionDeck deck, int slide)
    {
        if (_rowThumbs.TryGetValue((deck.Path, slide), out var kept)) return kept;
        if (_scoreDeck is not { } prepared || !ReferenceEquals(prepared.Deck, deck) || !prepared.Slides.Contains(slide)
            || _pictures.Packed((deck.Path, slide)) is not { } picture) return null;
        return _rowThumbs[(deck.Path, slide)] = picture.Thumbs;
    }

    internal static BitmapSource? Thumbnail(BitmapSource image, Int32Rect area)
    {
        try
        {
            BitmapSource cut = new CroppedBitmap(image, area);
            double scale = Math.Min(1, 96d / Math.Max(1, area.Height));
            if (scale < 1) cut = new TransformedBitmap(cut, new ScaleTransform(scale, scale));
            // (made on pool threads: a WriteableBitmap would leave each of them a hidden window)
            int stride = (cut.PixelWidth * cut.Format.BitsPerPixel + 7) / 8;
            var pixels = new byte[stride * cut.PixelHeight];
            cut.CopyPixels(pixels, stride, 0);
            var copy = BitmapSource.Create(cut.PixelWidth, cut.PixelHeight, 96, 96, cut.Format, cut.Palette, pixels, stride);
            copy.Freeze();
            return copy;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException)
        {
            System.Diagnostics.Debug.WriteLine(error.Message);
            return null;
        }
    }

    // A picked step of a deck: only the caption goes there (the output screen stays, sync or not), as one caption.
    // A picked page of the output panel's song, passage or text: the panel turns to it and the caption follows.
    private void StepPicked(object sender, SelectionChangedEventArgs e)
    {
        if (_showingSteps || StepStrip.SelectedItem is not CaptionStep step || step == _editor.CurrentStep) return;
        if (_pageSteps)
        {
            _host.GoToOutputPage(step.Slide - 1);
            UpdateSteps(); // (a page the panel did not turn to: the strip shows the page it is on)
            return;
        }
        if (!_captions.Following) return;
        using (_captions.Hold())
        {
            if (step.Slide != _captions.CurrentSlide) _captions.MoveToSlide(step.Slide);
            if (step.Row != _scoreRow) SetScoreRow(step.Row);
        }
        Changed();
    }

    // The step the next button goes to (Next): the next score row of the slide on air, else the next slide (its first
    // row); none at the end, or when the next row is not a step of its own (a score made by rendering the slide).
    private CaptionStep? NextDeckStep(IReadOnlyList<CaptionStep> steps)
    {
        int slide = _captions.CurrentSlide;
        if (_rowShown && _scoreRow + 1 < _scoreRows) return steps.FirstOrDefault(s => s.Slide == slide && s.Row == _scoreRow + 1);
        return steps.FirstOrDefault(s => s.Slide == slide + 1);
    }}
