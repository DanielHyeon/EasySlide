// The liveview phase (a065, a062 in the WinForms app): one click in the worship order picks and a double click sends;
// a format change of the live row reaches the show on its page; the item settings panel and the preview collapse and
// expand from their header, rail and View menu; the live badge; the next-item strip and Shift+F11; Ctrl+K and the
// unified search. a066: the rails open a peek over the live area (Esc closes it, its pin pins it), Ctrl+[ and Ctrl+]. Results are [LIVEVIEW] PASS/FAIL lines; pictures go next to the log as liveview-*.png.
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Axicultus.Wpf;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private static async Task LiveViewPhase()
    {
        Ctx("liveview");
        if (_vm.Queue.Count < 3) { Log("LIVEVIEW", $"FAIL the worship list has {_vm.Queue.Count} items; the phase needs three"); return; }
        void Check(bool pass, string what) => Log("LIVEVIEW", $"{(pass ? "PASS" : "FAIL")} {what}");
        T Named<T>(string name) where T : class => (T)_main.FindName(name);
        var clickCount = typeof(MouseButtonEventArgs).GetProperty(nameof(MouseButtonEventArgs.ClickCount))!.GetSetMethod(true)!;
        void Clicks(UIElement target, params int[] counts)
        {
            foreach (int clicks in counts)
            {
                var press = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseDownEvent };
                clickCount.Invoke(press, [clicks]);
                target.RaiseEvent(press);
                target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Mouse.MouseUpEvent });
            }
        }
        void Press(ButtonBase button)
        {
            if (UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke) invoke.Invoke();
            else if (button is ToggleButton toggle) toggle.IsChecked = !toggle.IsChecked;
        }
        // A format change replaces the row with an edited copy (the same id), so rows are matched by id.
        bool Out(LiveQueueItem item) => _vm.OutputItem?.Id == item.Id && _vm.LiveRow?.Id == item.Id;
        string State() => $"selected=\"{_vm.SelectedItem?.Title}\" live={_vm.Session.Current.State} liveRow=\"{_vm.LiveRow?.Title}\" output=\"{_vm.OutputItem?.Title}\" " +
            $"page={_vm.Session.Current.CurrentLyricsPageIndex} keyboard={(Keyboard.FocusedElement as FrameworkElement)?.Name}:{Keyboard.FocusedElement?.GetType().Name}";

        var work = SystemParameters.WorkArea;
        _main.WindowState = WindowState.Normal;
        _main.Left = work.Left + 20;
        _main.Top = work.Top + 20;
        _main.Width = 1600;
        _main.Height = 1000;
        await Exec("OpenOutputCommand", null, 2000);
        _main.Activate();
        await Settle(1500);

        // The defaults: the panel expanded with its three tabs and no title, the preview expanded, the strip under the live picture.
        Ctx("liveview default");
        var panelBody = Named<FrameworkElement>("ItemSettingsBody");
        var panelRail = Named<ButtonBase>("itemSettingsExpand");
        var panelToggle = Named<ButtonBase>("itemSettingsToggle");
        var previewRail = Named<FrameworkElement>("previewRail");
        var previewColumn = Named<ColumnDefinition>("ClassicPreviewColumn");
        string toggleTip = UiText.Get("MainWindow", "ItemSettingsToggleTip"), peekTip = UiText.Get("MainWindow", "ItemSettingsPeekTip");
        var panelTexts = Logical(Named<FrameworkElement>("ItemSettingsPanel")).OfType<TextBlock>().Select(t => t.Text).ToList();
        Check(_vm.IsItemSettingsPanelShown && panelBody.IsVisible && !panelRail.IsVisible && _vm.IsPreviewPaneShown && !previewRail.IsVisible
                && Named<FrameworkElement>("IndradioButtonText").IsVisible && Named<FrameworkElement>("IndradioButtonFormat").IsVisible && Named<FrameworkElement>("IndradioButtonInfo").IsVisible
                && !panelTexts.Any(t => t.Contains("검사기", StringComparison.Ordinal)) && Named<FrameworkElement>("nextStrip").IsVisible,
            $"default: the panel expanded ({panelBody.ActualWidth:0} DIP) with 텍스트·서식·정보 and no 검사기, the preview expanded ({previewColumn.ActualWidth:0} DIP), the next strip shown");
        Check(Equals(panelToggle.ToolTip, toggleTip) && AutomationProperties.GetName(panelToggle) == toggleTip
                && Equals(panelRail.ToolTip, peekTip) && AutomationProperties.GetName(panelRail) == peekTip
                && Named<MenuItem>("Menu_ItemSettingsPanel").IsChecked && Named<MenuItem>("Menu_PreviewPane").IsChecked,
            $"the panel's header toggle says \"{toggleTip}\", its rail \"{peekTip}\" (tooltip and name); both View menu items checked");
        SaveWindowPicture(_main, "liveview-default.png");

        // The least window width keeps the open panel and the live column in the window.
        _main.Width = 700; // below any least width: the window takes its MinWidth
        await Settle(1500);
        var outputHost = Named<FrameworkElement>("OutputColumnHost");
        double outputRight = outputHost.TranslatePoint(new Point(outputHost.ActualWidth, 0), panelBody).X;
        Check(_main.ActualWidth > 780 && outputHost.ActualWidth >= 200 && outputRight <= 1 && panelBody.IsVisible,
            $"at the least width ({_main.ActualWidth:0} DIP, MinWidth {_main.MinWidth:0}) the live column ({outputHost.ActualWidth:0} DIP) ends before the panel");
        SaveWindowPicture(_main, "liveview-narrowest.png");
        _main.Width = 1600;
        await Settle(1000);

        // One click picks, a double click sends (a062 decisions).
        Ctx("liveview pick and send");
        var list = Logical(_main).OfType<ListView>().First(l => l.Name == "QueueList");
        UIElement? Row(LiveQueueItem item)
        {
            list.UpdateLayout();
            return list.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem row ? Logical(row).OfType<TextBlock>().FirstOrDefault(t => t.Text == item.Title) : null;
        }
        var song = _vm.Queue.FirstOrDefault(i => LiveItemKindMatcher.IsSong(i.Kind) && (i.Lyrics ?? "").Split('[').Length > 3) ?? _vm.Queue[1];
        var other = _vm.Queue.First(i => !ReferenceEquals(i, song) && !LiveItemKindMatcher.IsMedia(i.Kind));
        _vm.SelectedItem = other;
        await Settle(1000);
        if (Row(song) is { } songRow)
        {
            var liveBefore = _vm.LiveRow;
            Clicks(songRow, 1);
            await Settle(1500);
            Check(ReferenceEquals(_vm.SelectedItem, song) && ReferenceEquals(_vm.LiveRow, liveBefore), $"one click picks \"{song.Title}\" and sends nothing: " + State());
            Clicks(songRow, 1, 2);
            await Settle(3000);
            Check(Out(song), "a double click sends it: " + State());
        }
        else Check(false, $"\"{song.Title}\" has no row in the worship order");

        // A format change of the live row reaches the show on its page.
        Ctx("liveview format to live");
        if (Out(song))
        {
            await Exec("NextOutputSlideCommand", null, 800);
            int page = _vm.Session.Current.CurrentLyricsPageIndex;
            _vm.SetSelectedItemFontSize("72");
            await Settle(1500);
            Check(_vm.Session.Current.OverrideFontSizePx == 96 && _vm.Session.Current.CurrentLyricsPageIndex == page && Out(song),
                $"72 pt on the live row reaches the show at once ({_vm.Session.Current.OverrideFontSizePx} px) on its page {page}: " + State());
        }

        // The live badge.
        Ctx("liveview badge");
        var badge = (TextBlock)Named<Border>("liveBadge").Child;
        Check(_vm.IsPreviewItemInOutput && badge.Text == UiText.Get("MainWindow", "LiveBadgeOn"), $"the live row picked: the badge says \"{badge.Text}\"");
        SaveWindowPicture(_main, "liveview-badge.png");
        _vm.SelectedItem = other;
        await Settle(1500);
        Check(!_vm.IsPreviewItemInOutput && badge.Text == UiText.Get("MainWindow", "LiveBadgeOff") && Out(song),
            $"another row picked: the badge says \"{badge.Text}\", the live row still out: " + State());

        // The next strip: the picked row's title and picture, its send button sends it; Shift+F11 the one before the live row.
        Ctx("liveview next strip");
        var nextTitle = Named<TextBlock>("nextTitle");
        var thumb = Named<FrameworkElement>("nextThumb");
        // The rail title is three runs: TextBlock.Text stays empty for inline content.
        string RailTitle() => string.Concat(Named<TextBlock>("previewRailTitle").Inlines.OfType<System.Windows.Documents.Run>().Select(r => r.Text));
        string Strip() => $"picture {thumb.Visibility} visible={thumb.IsVisible} strip visible={Named<FrameworkElement>("nextStrip").IsVisible} "
            + $"live column visible={Named<FrameworkElement>("ClassicOutputSlidePane").IsVisible} item=\"{_vm.PreviewPanelItem?.Title}\" pair={_vm.IsPreviewPairShown}/{_vm.IsPreviewPairVisible}";
        Check(nextTitle.Text == _vm.PreviewPanelTitleText && thumb.IsVisible && thumb.ActualWidth > 10,
            $"the strip shows the picked row \"{nextTitle.Text}\" with its picture ({thumb.ActualWidth:0}x{thumb.ActualHeight:0} DIP), heading \"{Named<TextBlock>("nextHeading").Text}\"");
        SaveWindowPicture(_main, "liveview-next.png");
        Press(Named<ButtonBase>("nextSend"));
        await Settle(3000);
        Check(Out(other), "다음 송출 sends the picked row: " + State());
        var shortcuts = _sp.GetRequiredService<ShortcutRegistry>();
        int at = _vm.Queue.IndexOf(other);
        if (at > 0)
        {
            shortcuts.TryHandle(Key.F11, ModifierKeys.Shift);
            await Settle(3000);
            Check(Out(_vm.Queue[at - 1]), $"Shift+F11 sends row {at} (the one before the live row {at + 1}): " + State());
        }
        _vm.SelectedItem = _vm.Queue[0];
        await Settle(1000);
        Clicks(Row(_vm.Queue[0])!, 1, 2);
        await Settle(3000);
        bool firstOut = Out(_vm.Queue[0]);
        shortcuts.TryHandle(Key.F11, ModifierKeys.Shift);
        await Settle(2000);
        Check(firstOut && Out(_vm.Queue[0]), "Shift+F11 on the first row sends nothing else: " + State());

        // The panel: the header collapses it to the rail, the rail and the View menu expand it; the state is saved.
        Ctx("liveview panel");
        var settings = _sp.GetRequiredService<ISettingsService>();
        Press(panelToggle);
        await Settle(1000);
        Check(!_vm.IsItemSettingsPanelShown && !panelBody.IsVisible && panelRail.IsVisible && !settings.Get(AxicultusSettingKeys.MainItemSettingsPanelShown)
                && !Named<MenuItem>("Menu_ItemSettingsPanel").IsChecked,
            $"the header toggle collapses the panel to its rail ({panelRail.ActualWidth:0} DIP), saved, the menu unchecked");
        SaveWindowPicture(_main, "liveview-panel-collapsed.png");
        // a066: the rail is 32 DIP; its icon opens the pages over the live area (the live picture does not move), Esc
        // closes them, the rail's Format button opens them on that page, and the header's pin pins them.
        var livePicture = Named<FrameworkElement>("ClassicOutputHolder");
        Rect PictureBounds() => new(livePicture.TranslatePoint(new Point(0, 0), _main), livePicture.RenderSize);
        var pictureBefore = PictureBounds();
        Press(panelRail);
        await Settle(1000);
        Check(_vm.IsItemSettingsPeekOpen && !_vm.IsItemSettingsPanelShown && panelBody.IsVisible && Named<FrameworkElement>("itemSettingsRail").ActualWidth is > 31 and < 33
                && PictureBounds() == pictureBefore && !settings.Get(AxicultusSettingKeys.MainItemSettingsPanelShown),
            $"the rail ({Named<FrameworkElement>("itemSettingsRail").ActualWidth:0} DIP) opens the pages over the live area; the live picture stays at {pictureBefore} ({PictureBounds()})");
        SaveWindowPicture(_main, "liveview-panel-peek.png");
        PressKey(list, Key.Escape);
        await Settle(800);
        Check(!_vm.IsItemSettingsPeekOpen && !panelBody.IsVisible && _vm.Session.Current.State != Axicultus.Wpf.Controls.LiveState.Off, "Esc closes the peek and keeps the show: " + State());
        Press(Named<ButtonBase>("itemSettingsRailFormat"));
        await Settle(800);
        Check(_vm.IsItemSettingsPeekOpen && _vm.IsPreviewFormatMode, "the rail's 서식 button opens the peek on 서식");
        Check(Equals(panelToggle.ToolTip, UiText.Get("MainWindow", "PeekPinTip")), $"in the peek the header's icon pins: \"{panelToggle.ToolTip}\"");
        Press(panelToggle);
        await Settle(1000);
        Check(_vm.IsItemSettingsPanelShown && !_vm.IsItemSettingsPeekOpen && panelBody.IsVisible && settings.Get(AxicultusSettingKeys.MainItemSettingsPanelShown),
            "the pin pins the panel open, saved");
        _vm.ShowPreviewTextModeCommand.Execute(null);
        _main.TryHandlePeekKey(Key.OemCloseBrackets, ModifierKeys.Control);
        await Settle(800);
        bool bracketCollapsed = !_vm.IsItemSettingsPanelShown;
        _main.TryHandlePeekKey(Key.OemCloseBrackets, ModifierKeys.Control);
        await Settle(800);
        Check(bracketCollapsed && _vm.IsItemSettingsPanelShown, "Ctrl+] collapses and pins it");
        Named<MenuItem>("Menu_ItemSettingsPanel").IsChecked = false;
        await Settle(800);
        bool menuCollapsed = !panelBody.IsVisible;
        Named<MenuItem>("Menu_ItemSettingsPanel").IsChecked = true;
        await Settle(800);
        Check(menuCollapsed && panelBody.IsVisible, "the View menu item collapses and expands it");

        // The preview: collapsed to its rail (title, F8 · F11 · →), the next strip's picture still drawn; the state saved.
        Ctx("liveview preview");
        _vm.SelectedItem = _vm.Queue[1];
        await Settle(1500);
        Press(Named<ButtonBase>("previewToggle"));
        await Settle(1500);
        Check(!_vm.IsPreviewPaneShown && previewRail.IsVisible && previewColumn.ActualWidth < 40 && !settings.Get(AxicultusSettingKeys.MainPreviewPaneShown)
                && RailTitle().Contains(_vm.PreviewPanelTitleText, StringComparison.Ordinal) && thumb.IsVisible,
            $"the preview collapses to its rail ({previewColumn.ActualWidth:0} DIP) titled \"{RailTitle()}\", saved; the strip's picture still shown ({Strip()})");
        SaveWindowPicture(_main, "liveview-preview-collapsed.png");
        // a066: one line by default; two lines (the grip's double click) put the preview picture beside the live one at its
        // size, the strip's thumbnail hidden; saved; back to one line.
        var pair = Named<FrameworkElement>("previewPair");
        var grip = Named<FrameworkElement>("previewPairGrip");
        // One line keeps the pair (sized to the live picture) in a zero-width column: still IsVisible, so it is drawn only
        // when its column has a width.
        bool PairDrawn() => pair.IsVisible && Named<ColumnDefinition>("PreviewPairColumn").ActualWidth > 1;
        Check(!_vm.IsPreviewPairShown && grip.IsVisible && !PairDrawn() && thumb.IsVisible && grip.ActualHeight is > 7 and < 9,
            $"one line: the grip ({grip.ActualHeight:0} DIP) over the strip, its picture shown ({Strip()})");
        Clicks(grip, 1, 2);
        await Settle(1500);
        var livePictureNow = Named<FrameworkElement>("ClassicOutputHolder");
        Check(_vm.IsPreviewPairShown && PairDrawn() && !thumb.IsVisible && settings.Get(AxicultusSettingKeys.MainPreviewPairShown)
                && Math.Abs(pair.ActualWidth - livePictureNow.ActualWidth) < 1 && Named<TextBlock>("previewPairLabel").Text == _vm.PreviewPairHeading,
            $"two lines: \"{Named<TextBlock>("previewPairLabel").Text}\" {pair.ActualWidth:0}x{pair.ActualHeight:0} beside the live picture {livePictureNow.ActualWidth:0}x{livePictureNow.ActualHeight:0}, saved");
        SaveWindowPicture(_main, "liveview-preview-pair.png");
        Clicks(grip, 1, 2);
        await Settle(1500);
        Check(!_vm.IsPreviewPairShown && !PairDrawn() && thumb.IsVisible && !settings.Get(AxicultusSettingKeys.MainPreviewPairShown), $"a double click again: one line ({Strip()})");
        Press(Named<ButtonBase>("previewRailbtnToOutput"));
        await Settle(3000);
        Check(Out(_vm.Queue[1]), "the rail's F8 copies the preview to the output: " + State());
        // a066: the rail's icon opens the preview over the live area (the column stays 32 DIP), Esc closes it, Ctrl+[ pins it.
        Press(Named<ButtonBase>("previewExpand"));
        await Settle(1500);
        var previewSplit = Named<FrameworkElement>("PreviewSplit");
        Check(_vm.IsPreviewPeekOpen && !_vm.IsPreviewPaneShown && previewColumn.ActualWidth < 40 && previewSplit.IsEnabled && previewSplit.ActualWidth > 120,
            $"the rail's icon opens the preview ({previewSplit.ActualWidth:0} DIP) over the live area, the column still {previewColumn.ActualWidth:0} DIP");
        SaveWindowPicture(_main, "liveview-preview-peek.png");
        PressKey(list, Key.Escape);
        await Settle(800);
        Check(!_vm.IsPreviewPeekOpen && !previewSplit.IsEnabled, "Esc closes it");
        _main.TryHandlePeekKey(Key.OemOpenBrackets, ModifierKeys.Control);
        await Settle(1500);
        Check(_vm.IsPreviewPaneShown && !previewRail.IsVisible && previewColumn.ActualWidth > 200, $"Ctrl+[ brings it back pinned ({previewColumn.ActualWidth:0} DIP)");

        // Ctrl+K: not from a text entry; from the worship order it goes to the search box. Enter picks, Esc closes.
        Ctx("liveview search");
        var box = Named<TextBox>("Main_UnifiedSearch");
        var phrase = Named<ComboBox>("Main_QuickFind"); // an editable box: its text box takes the keyboard
        phrase.Focus();
        await Settle(500);
        Check(phrase.IsKeyboardFocusWithin && !_main.TryFocusUnifiedSearch(Key.K, ModifierKeys.Control) && phrase.IsKeyboardFocusWithin,
            "Ctrl+K in the search-phrase box stays there: " + State());
        list.Focus();
        await Settle(300);
        Check(_main.TryFocusUnifiedSearch(Key.K, ModifierKeys.Control) && box.IsKeyboardFocusWithin, "Ctrl+K from the worship order goes to the search box: " + State());
        var target = _vm.Queue[2];
        string query = target.Title.Length > 4 ? target.Title[..4] : target.Title;
        box.Text = query;
        await Settle(1500);
        var results = Named<ListBox>("UnifiedSearchResults");
        var hits = results.Items.OfType<UnifiedSearchHit>().ToList();
        Check(Named<Popup>("UnifiedSearchPopup").IsOpen && hits.Any(h => h.Kind == UnifiedSearchHitKind.WorshipRow && h.Row == 2),
            $"\"{query}\" lists {hits.Count} hits, row 3 among them: {string.Join(" | ", hits.Take(6).Select(h => h.Text))}");
        SaveWindowPicture(_main, "liveview-search.png");
        SaveElementPicture(results, "liveview-search-results.png");
        results.SelectedItem = hits.FirstOrDefault(h => h.Kind == UnifiedSearchHitKind.WorshipRow && h.Row == 2);
        var liveNow = _vm.LiveRow;
        PressKey(box, Key.Enter);
        await Settle(1500);
        Check(ReferenceEquals(_vm.SelectedItem, target) && ReferenceEquals(_vm.LiveRow, liveNow) && box.Text.Length == 0 && !Named<Popup>("UnifiedSearchPopup").IsOpen,
            "Enter picks row 3, sends nothing and closes the search: " + State());
        if (hits.FirstOrDefault(h => h.Kind == UnifiedSearchHitKind.WorshipRow && h.Row == 1) is { } second)
        {
            await _vm.OpenUnifiedSearchHitAsync(second, send: true); // Ctrl+Enter (the harness cannot hold Ctrl)
            await Settle(3000);
            Check(Out(_vm.Queue[1]), "Ctrl+Enter's open sends row 2: " + State());
        }
        list.Focus();
        _main.TryFocusUnifiedSearch(Key.K, ModifierKeys.Control);
        box.Text = query;
        await Settle(1000);
        var stillLive = _vm.Session.Current.State;
        PressKey(box, Key.Escape);
        await Settle(1000);
        Check(box.Text.Length == 0 && !Named<Popup>("UnifiedSearchPopup").IsOpen && _vm.Session.Current.State == stillLive && list.IsKeyboardFocusWithin,
            "Esc closes the search, keeps the show and gives the worship order the keyboard: " + State());

        await Exec("StopLiveCommand", null, 1500);

        // Paging on the real list (a065 paging fix): the lists are JSON since 2026-11-21 and their text rows are Notice
        // rows reading a .txt file under D:\예배자료. The Sunday list (else the first saved list) is opened again so the
        // rows come through the JSON load path; each text row's slides together hold every line of its text.
        Ctx("liveview paging");
        var lists = _vm.GetSavedWorshipLists();
        var sunday = lists.FirstOrDefault(n => n.StartsWith("01.", StringComparison.Ordinal)) ?? lists.FirstOrDefault();
        if (sunday is null) { Log("LIVEVIEW", "FAIL no saved worship list to check the paging on"); return; }
        await _vm.LoadWorshipListAsync(sunday);
        await Settle(2000);
        static string[] Lines(string? text) => (text ?? "").Replace("\r", "").Split('\n')
            .Select(line => line.Trim()).Where(line => line.Length > 0).ToArray();
        var textRows = _vm.Queue.Where(r => r.Kind == LiveItemKinds.Notice && !string.IsNullOrWhiteSpace(r.Lyrics)).ToList();
        Check(textRows.Count > 0, $"\"{sunday}\" opened from JSON with {textRows.Count} text row(s) of {_vm.Queue.Count}");
        foreach (var row in textRows.Take(8))
        {
            _vm.SelectedItem = row;
            await Settle(800);
            var pages = _vm.PreviewLyricsPages.Select(p => p.BodyText).ToList();
            var paged = pages.SelectMany(Lines).ToArray();
            Check(pages.Count >= 1 && paged.SequenceEqual(Lines(row.Lyrics)),
                $"\"{row.Title}\" ({System.IO.Path.GetExtension(row.ContentPath)}): {Lines(row.Lyrics).Length} lines on {pages.Count} slide(s), {paged.Length} lines shown");
        }

        // a066: on the same list, no slide text is cut (SlideFitChecks.cs).
        await SlideFitChecks();
    }

    // A key as the keyboard sends it to an element: the window's preview of it first, then the element's own.
    private static void PressKey(UIElement at, Key key)
    {
        var source = PresentationSource.FromVisual(at);
        var down = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        at.RaiseEvent(down);
        if (!down.Handled) at.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
    }
}
