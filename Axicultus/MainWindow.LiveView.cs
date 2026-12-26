using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;

namespace Axicultus.Wpf;

// a065 (a062 live view stage 1): the item settings panel toggle, the unified search box and Ctrl+K (a073: no preview column).
// a066: the 32 DIP rails, the live picture refitted on a collapse or an expand (the peek: MainWindow.LiveView.Peek.cs).
public partial class MainWindow
{
    private const double DefaultMinWidth = 780; // MainWindow.xaml MinWidth
    private int _unifiedSearchRequest;

    private void LiveView_Loaded(object sender, RoutedEventArgs e)
    {
        FitItemSettingsWidth();
        ClassicRightConsole.SizeChanged += (_, e) => { if (e.WidthChanged) FitItemSettingsWidth(); };
        PlaceNextStrip();
        ItemSettingsPanelHost.SizeChanged += (_, _) => SizeNextPicture();
        NextSlides_Loaded(); // the saved split between the live list and the picture is kept at the start
        LivePicture_Loaded();
        // A popup does not follow its window: the results close when the window moves, resizes or loses the keyboard.
        LocationChanged += (_, _) => UnifiedSearchPopup.IsOpen = false;
        SizeChanged += (_, _) => UnifiedSearchPopup.IsOpen = false;
        Deactivated += (_, _) => UnifiedSearchPopup.IsOpen = false;
        ItemSettingsPanel.SizeChanged += (_, e) =>
        {
            if (e.NewSize.Width > e.PreviousSize.Width) GrowForOpenPanel();
            FitMinWidthToItemSettingsPanel();
        };
        FitMinWidthToItemSettingsPanel();
        double panelAtStart = ItemSettingsDefaultWidth;
        SetSourceColumnWidth(SourceShare(_settings) * (ClassicFrmMainConsole.ActualWidth - ConsoleSplitterWidth - panelAtStart));
        // (the window made larger or smaller: the same share of what the panel leaves, wherever the splitter was dragged)
        // a086: the window's width, not the console's: the console's moves by a rounded pixel with the columns' stars, and a new
        // share for that moved it back, without end (the window hung unfolding the panel at 1150 DIP).
        SizeChanged += (_, e) =>
        {
            if (!e.WidthChanged || e.PreviousSize.Width <= 0) return;
            if (_keepSourceWidth is double keep)
            {
                _keepSourceWidth = null;
                SetSourceColumnWidth(keep);
                return;
            }
            double frame = e.NewSize.Width - ClassicFrmMainConsole.ActualWidth + ConsoleSplitterWidth;
            double source = ClassicSourceColumn.Width.Value, right = ClassicRightColumn.Width.Value;
            SetSourceColumnWidth(SourceWidthAfterResize(source / (source + right), e.PreviousSize.Width - frame, e.NewSize.Width - frame, panelAtStart));
        };
        Peek_Loaded();
        // a066: the picked preview slide's light colour is not used in high contrast.
        System.ComponentModel.PropertyChangedEventHandler contrast = (_, e) =>
        {
            if (e.PropertyName == nameof(SystemParameters.HighContrast)) Dispatcher.BeginInvoke(_viewModel.RefreshPickedColours);
        };
        SystemParameters.StaticPropertyChanged += contrast;
        Closed += (_, _) => SystemParameters.StaticPropertyChanged -= contrast;
    }

    // a079: the worship order's column starts a quarter of what the item settings panel (beside the live column since then)
    // leaves, as when the panel stood at the window's right end: the panel takes its width from the live side alone.
    private void SetSourceColumnWidth(double source)
    {
        double both = ClassicFrmMainConsole.ActualWidth - ConsoleSplitterWidth;
        if (source <= 0 || source >= both) return;
        (ClassicSourceColumn.Width, ClassicRightColumn.Width) = (new GridLength(source, GridUnitType.Star), new GridLength(both - source, GridUnitType.Star));
    }

    // a120: the splitter beside the worship order and the one over the live picture, kept at the close as FrmMain keeps its
    // three (FolderWidthRatio, outputLyricsHeightRatio). The column as a share of what the panel leaves, so the same window
    // and panel give the same width; a quarter, and the two rows as in the XAML, when never kept.
    private const int SplitLeastPercent = 5, SplitMostPercent = 95;

    internal static double SourceShare(ISettingsService? settings)
        => settings?.Get(AxicultusSettingKeys.MainSourceColumnPercent) is >= SplitLeastPercent and <= SplitMostPercent and var percent ? percent / 100.0 : .25;

    internal static (GridLength List, GridLength Picture)? LiveListRows(ISettingsService? settings)
        => settings?.Get(AxicultusSettingKeys.MainLiveListPercent) is >= SplitLeastPercent and <= SplitMostPercent and var percent
            ? (new GridLength(percent, GridUnitType.Star), new GridLength(100 - percent, GridUnitType.Star)) : null;

    // place: the window's place, saved with them as one change: after a start with the settings file held it is the file's or this
    // window's, never some of each.
    internal static void SaveSplits(ISettingsService settings, double source, double both, double panel, (GridLength List, GridLength Picture) rows,
        Dictionary<string, object>? place = null)
    {
        var values = place ?? [];
        int column = source <= 0 ? 0 : WindowPlacementCalculator.ComputeSplitPercent(source, both - panel - source, SplitLeastPercent, SplitMostPercent);
        if (column > 0) values[AxicultusSettingKeys.MainSourceColumnPercent.Id] = column;
        int list = rows is ({ IsStar: true }, { IsStar: true })
            ? WindowPlacementCalculator.ComputeSplitPercent(rows.List.Value, rows.Picture.Value, SplitLeastPercent, SplitMostPercent) : 0;
        if (list > 0) values[AxicultusSettingKeys.MainLiveListPercent.Id] = list;
        settings.SetValues(values, SettingsChangeSource.App);
    }

    // panel: the panel's (or its rail's) width at the start, whatever it is now: the same window width gives the same column
    // however the panel stood on the way, and the one the app would start with.
    internal static double SourceWidthAfterResize(double share, double before, double after, double panel)
        => before > panel && after > panel ? share * before / (before - panel) * (after - panel) : 0;

    private const double ItemSettingsOpenWidth = 340; // MainWindow.xaml: ItemSettingsBody's width, the default (a118)
    private const double ItemSettingsEdge = 5; // MainWindow.xaml: itemSettingsGrip and the panel's right border
    private const double RailWidth = 33; // MainWindow.xaml: itemSettingsRail and the panel's right border

    // a118: what the window's and the columns' widths reckon with: the panel at its default width, however wide or narrow it was
    // dragged, so a drag neither grows the window (GrowForOpenPanel) nor raises its least width, and the default always has room.
    private double ItemSettingsDefaultWidth => _viewModel.IsItemSettingsPanelShown ? ItemSettingsOpenWidth + ItemSettingsEdge : RailWidth;

    /// <summary>a118: the item settings panel's width (one rule in both apps).</summary>
    internal static class ItemSettingsWidth
    {
        /// <summary>a121: the narrowest width: the tab row and every control of the pages still whole.</summary>
        internal const double Least = 260;

        /// <summary>The width dragged to (0: never dragged, the default), never under the least; one over the default at most the
        /// room the live column leaves.</summary>
        internal static double Shown(double wanted, double least, double room)
            => Math.Max(least, Math.Min(wanted > 0 ? wanted : ItemSettingsOpenWidth, Math.Max(room, ItemSettingsOpenWidth)));
    }

    private double _itemSettingsDragFrom;

    // a118: the saved width as far as there is room, again whenever the live side's width changes (the saved one stays).
    private void FitItemSettingsWidth() => SetItemSettingsWidth(_viewModel.ItemSettingsPanelWidth);

    // The room from the live side's column alone, which the panel does not move: never from the panel's own width, the result
    // (two widths moving each other hung the window, a086). The folded panel's pages have it too, for the peek.
    private void SetItemSettingsWidth(double wanted)
    {
        double shown = ItemSettingsWidth.Shown(wanted, ItemSettingsWidth.Least, ClassicRightColumn.ActualWidth - OpenLiveColumnMinWidth - ItemSettingsEdge);
        if (shown == ItemSettingsBody.Width) return;
        ItemSettingsBody.Width = shown;
        if (nextStrip.Parent == ItemSettingsPanelHost) nextStrip.Width = shown;
        SizeNextPicture();
    }

    private void ItemSettingsGrip_DragStarted(object sender, DragStartedEventArgs e) => _itemSettingsDragFrom = ItemSettingsBody.Width;

    // (not down to 0 or less, which is the default)
    private void ItemSettingsGrip_DragDelta(object sender, DragDeltaEventArgs e)
        => SetItemSettingsWidth(Math.Max(ItemSettingsWidth.Least, ItemSettingsBody.Width + e.HorizontalChange));

    // Saved once, at the end. A press that moved nothing keeps the saved width (it may be wider than there is room for now).
    // Ended by anything but the release (Esc, the mouse taken away): the width from before the drag, nothing saved.
    private void ItemSettingsGrip_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        if (e.Canceled) FitItemSettingsWidth();
        else if (ItemSettingsBody.Width != _itemSettingsDragFrom) _viewModel.ItemSettingsPanelWidth = (int)Math.Round(ItemSettingsBody.Width);
    }

    // a118, a119: Esc while the mouse drags a handle (the panel's edge, a splitter, the caption tab's too, the slides
    // row's grip; also a scroll bar's) ends that drag only. CancelDrag raises DragCompleted as cancelled.
    private bool CancelHandleDrag(KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return false;
        if (_nextGripFrom != null && nextSlidesGrip.IsMouseCaptured)
        {
            CancelNextSlidesDrag();
            return true;
        }
        if (Mouse.Captured is not Thumb { IsDragging: true } handle) return false;
        // A GridSplitter puts its sizes back on its own Esc only: a cancelled DragCompleted leaves them as dragged.
        if (handle is GridSplitter)
            handle.RaiseEvent(new KeyEventArgs(e.KeyboardDevice, e.InputSource, e.Timestamp, Key.Escape) { RoutedEvent = Keyboard.KeyDownEvent });
        handle.CancelDrag();
        return true;
    }

    // The preview event, handled: the second press starts no drag, which would pull the edge back to the mouse.
    private void ItemSettingsGrip_PreviewMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _viewModel.ItemSettingsPanelWidth = 0;
    }

    // a079: one strip in two places. The item settings panel open: at its foot, a large picture over the row. Folded: the row
    // alone under the live column, with a small picture. The row begins at the rail's width in the open panel, so the send
    // buttons stay where they are when the panel folds: a press there must not send another item.
    // a088: Copy to Output and Start the show stand on the open panel's tab row (operator 2026-12-13); folded, in the row.
    private void PlaceNextStrip()
    {
        bool open = _viewModel.IsItemSettingsPanelShown;
        if (open == (nextStrip.Parent == ItemSettingsPanelHost)) return;
        var keyboard = nextStrip.IsKeyboardFocusWithin ? Keyboard.FocusedElement : null;
        ((Panel)nextStrip.Parent).Children.Remove(nextStrip);
        ((Panel)nextThumb.Parent).Children.Remove(nextThumb);
        foreach (var send in new[] { copySend, showSend })
        {
            ((Panel)send.Parent).Children.Remove(send);
            if (open) itemSettingsSends.Children.Add(send);
            else nextRow.Children.Insert(nextRow.Children.IndexOf(send == copySend ? nextSend : copySend) + 1, send); // (after next, as written)
        }
        nextRow.Margin = new Thickness(open ? RailWidth : 0, 0, 0, 0);
        if (open)
        {
            nextStripBody.Children.Add(nextThumb);
            Grid.SetRow(nextStrip, 1);
            nextStrip.Width = ItemSettingsBody.Width; // (the panel is as wide as its content: not as a long title)
            ItemSettingsPanelHost.Children.Add(nextStrip);
            SizeNextPicture();
        }
        else
        {
            (nextThumb.Width, nextThumb.Height, nextThumb.Margin) = (84, double.NaN, new Thickness(0, 0, 6, 0));
            nextRow.Children.Insert(nextRow.Children.IndexOf(showSend) + 1, nextThumb); // (after the buttons, before the words)
            Grid.SetRow(nextStrip, 5);
            nextStrip.Width = double.NaN;
            OutputColumnHost.Children.Add(nextStrip);
        }
        keyboard?.Focus();
    }

    // The picture in the open panel: the panel's width, the output's shape, smaller in a low window.
    private void SizeNextPicture()
    {
        if (nextStrip.Parent != ItemSettingsPanelHost || ItemSettingsPanelHost.ActualHeight <= 0) return;
        double head = ItemSettingsBody.Children.OfType<FrameworkElement>().SkipLast(1).Sum(part => part.ActualHeight);
        double ratio = 960 / SceneArea.Height;
        double height = NextPictureHeight(ItemSettingsBody.Width - 12, ratio, ItemSettingsPanelHost.ActualHeight, Math.Max(84, head) + 60);
        (nextThumb.Width, nextThumb.Height, nextThumb.Margin) = (height * ratio, height, new Thickness(0, 0, 0, height > 0 ? 4 : 0));
    }

    /// <summary>The height of the picture in the open panel: its width's at the output's shape, at most a third of the panel
    /// and what its other rows and the list's three rows (a deck's, 58 DIP each) leave; 0 when that is next to nothing.</summary>
    internal static double NextPictureHeight(double width, double ratio, double panel, double rows)
    {
        double height = Math.Floor(Math.Min(width / ratio, Math.Min(panel / 3, panel - rows - 176)));
        return height < 24 ? 0 : height;
    }

    private const double LiveColumnMinWidth = 500, ConsoleSplitterWidth = 4; // MainWindow.xaml: ClassicRightColumn MinWidth, the splitter's column
    private const double OpenLiveColumnMinWidth = 340; // a086: beside the open panel (FrmMain: the caption column's 336)

    private double? _keepSourceWidth; // a086: the worship order's width over the window's growth for the open panel

    // a086: the panel opened where the live column cannot give all its width (operator 2026-12-13: a smaller window still
    // narrowed the worship order by about a button's width): the window grows by the rest, within its screen's working area,
    // and the worship order keeps its width. Before the live column's least is raised (FitMinWidthToItemSettingsPanel), while
    // the worship order still has its width. Maximized, or no room on the screen: the worship order gives what is missing.
    private void GrowForOpenPanel()
    {
        if (WindowState != WindowState.Normal || ClassicFrmMainConsole.ActualWidth <= 0) return;
        double source = ClassicSourceColumn.ActualWidth;
        double shortfall = OpenLiveColumnMinWidth + ItemSettingsDefaultWidth - (ClassicFrmMainConsole.ActualWidth - ConsoleSplitterWidth - source);
        if (shortfall < 1) return;
        double dip = System.Windows.Media.VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var area = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle).WorkingArea;
        double left = area.Left / dip, right = area.Right / dip;
        double width = Math.Min(ActualWidth + Math.Ceiling(shortfall), right - left);
        if (width <= ActualWidth) return;
        _keepSourceWidth = source;
        if (Left + width > right) Left = Math.Max(left, right - width);
        Width = width;
    }

    // The live column keeps its least width beside the item settings panel (or its rail), and the window is never narrower
    // than the console's least widths, so the open panel does not push the live column off the window (as FrmMain widens its
    // MinimumSize). a086: the open panel takes its width from the live column down to OpenLiveColumnMinWidth before the
    // worship order's column gives any (operator 2026-12-13: unfolding in a smaller window narrowed the worship order).
    private void FitMinWidthToItemSettingsPanel()
    {
        if (ClassicFrmMainConsole.ActualWidth <= 0) return;
        double panel = ItemSettingsDefaultWidth;
        ClassicRightColumn.MinWidth = Math.Max(LiveColumnMinWidth + Math.Min(panel, RailWidth), OpenLiveColumnMinWidth + panel);
        double console = ClassicFrmMainConsole.ColumnDefinitions.Sum(column => column.Width.IsAbsolute ? column.Width.Value : column.MinWidth);
        double around = ActualWidth - ClassicFrmMainConsole.ActualWidth; // the window frame
        MinWidth = Math.Max(DefaultMinWidth, Math.Ceiling(console + around));
    }

    // a073 D4: the preview item in its editor. Only an order row is edited here (a song, a passage or a notice, as the
    // worship order's edit button); a preview from the library or the Bible tab is not an item of the list.
    private async void ItemSettingsEdit_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.PreviewPanelItem is null || !ReferenceEquals(_viewModel.PreviewPanelItem, _viewModel.SelectedItem))
        {
            _viewModel.StatusText = UiText.Get("MainWindow", "SelectWorshipItemToEdit");
            return;
        }
        await OpenSelectedWorshipItemEditorAsync(_viewModel).ConfigureAwait(true);
    }

    // The headers' icons: collapse when pinned, pin in the peek.
    private void ItemSettingsToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.IsItemSettingsPeekOpen) _viewModel.PinPeek();
        else _viewModel.ToggleItemSettingsPanel();
    }

    // The rail's icon, where the header's was: the panel again (a079; it opened the peek before).
    private void ItemSettingsExpand_Click(object sender, RoutedEventArgs e) => _viewModel.IsItemSettingsPanelShown = true;

    // The rail's title: the peek.
    private void ItemSettingsRail_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.IsItemSettingsPeekOpen) _viewModel.ClosePeek();
        else _viewModel.OpenItemSettingsPeek();
    }

    // The rail's Text, Set and Info buttons: the peek on that page (or moved there); a086: the same button again closes it.
    private void ItemSettingsRailTab_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is not FrameworkElement { Tag: string tag } || !Enum.TryParse<PreviewPanelMode>(tag, out var page)) return;
        if (_viewModel.IsItemSettingsPeekOpen && _viewModel.PreviewPanelMode == page) _viewModel.ClosePeek();
        else _viewModel.OpenItemSettingsPeek(page);
    }

    // a066: a collapse or an expand gives the live picture the output column's new width (it was fitted at the start
    // only): the picture as wide as the converter draws it (LegacySampleScreenSizeConverter: 90 % of its host and 15 DIP
    // under it), the live lyrics list keeping at least 180 DIP. After the layout has taken the change.
    private void RefitOutputPictureSoon()
    {
        if (!IsLoaded) return;
        Dispatcher.BeginInvoke(RefitOutputPicture, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    // a080: the live list and picture rows as they were before a fold, given back when the panel opens again (operator
    // 2026-12-12: a refit there did not bring back the size before the fold). Star rows: a window resized meanwhile keeps
    // their share. None when the picture was hidden or the caption tab hid the column: the open panel refits then.
    private (GridLength Top, GridLength Bottom)? _rowsBeforeFold;

    private void KeepRowsBeforeFold() => _rowsBeforeFold = OutputSplit.IsVisible && _viewModel.IsLivePictureShown
        ? (OutputTopControlRow.Height, OutputBottomScreenRow.Height) : null;

    private bool RestoreRowsBeforeFold()
    {
        var rows = _rowsBeforeFold;
        _rowsBeforeFold = null;
        if (rows is not var (top, bottom) || !OutputSplit.IsVisible || !_viewModel.IsLivePictureShown) return false;
        (OutputTopControlRow.Height, OutputBottomScreenRow.Height) = (top, bottom);
        return true;
    }

    // a080: a fold keeps the live picture's size (it grew into the wider column before, operator 2026-12-12): its rows get
    // just the picture's height, the live list takes the rest. After the layout has taken the fold and the strip.
    private void KeepOutputPictureSoon(double picture)
    {
        if (!IsLoaded || picture <= 0 || !OutputSplit.IsVisible || !_viewModel.IsLivePictureShown) return;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            double total = OutputSplit.ActualHeight, most = total - 4 - OutputTopControlRow.MinHeight;
            double chrome = ClassicOutputSlidePane.ActualHeight - ClassicOutputSampleScreenHost.ActualHeight;
            if (most < OutputBottomScreenRow.MinHeight) return;
            double bottom = Math.Clamp(chrome + picture + 15, OutputBottomScreenRow.MinHeight, most); // (15: the converter's slack under it)
            OutputTopControlRow.Height = new GridLength(total - 4 - bottom, GridUnitType.Star);
            OutputBottomScreenRow.Height = new GridLength(bottom, GridUnitType.Star);
        });
    }

    // a076: a refit asked for while the caption tab hid the output column (the next slides' rows changed there), or while
    // the picture was hidden (a079), done when it shows again.
    private bool _refitOutputWhenShown;

    private void RefitOutputPictureIfPending()
    {
        if (!_refitOutputWhenShown) return;
        _refitOutputWhenShown = false;
        RefitOutputPictureSoon();
    }

    private void RefitOutputPicture()
    {
        if (!OutputSplit.IsVisible || !_viewModel.IsLivePictureShown)
        {
            _refitOutputWhenShown = true;
            return;
        }
        double total = OutputSplit.ActualHeight, width = ClassicOutputSampleScreenHost.ActualWidth;
        if (total <= 0 || width <= 0) return;
        double chrome = ClassicOutputSlidePane.ActualHeight - ClassicOutputSampleScreenHost.ActualHeight;
        double lyrics = FittedOutputLyricsHeight(total, 4, chrome, width, _viewModel.SampleScreenHeight, 180);
        double most = total - 4 - OutputBottomScreenRow.MinHeight;
        if (most < OutputTopControlRow.MinHeight) return;
        lyrics = Math.Clamp(lyrics, OutputTopControlRow.MinHeight, most);
        OutputTopControlRow.Height = new GridLength(lyrics, GridUnitType.Star);
        OutputBottomScreenRow.Height = new GridLength(total - 4 - lyrics, GridUnitType.Star);
    }

    /// <summary>The live lyrics list's height that leaves the live picture its full width: the picture (90 % of the
    /// width, at the sample screen's aspect), 15 under it, the pane's other rows (chrome) and the splitter; not under least.</summary>
    internal static double FittedOutputLyricsHeight(double height, double splitter, double chrome, double width, double sampleScreenHeight, double least)
    {
        double pictureWidth = Math.Floor(width * 18 / 20);
        double picture = Math.Floor(pictureWidth * (sampleScreenHeight > 0 ? sampleScreenHeight : 720) / 960);
        return Math.Max(least, height - splitter - chrome - (picture + 15));
    }

    // Ctrl+K goes to the unified search unless a text entry has the keyboard: typing there keeps its own Ctrl+K.
    internal bool TryFocusUnifiedSearch(Key key, ModifierKeys modifiers)
    {
        if (key != Key.K || modifiers != ModifierKeys.Control) return false;
        if (KeepsCtrlK(Keyboard.FocusedElement) && !Main_UnifiedSearch.IsKeyboardFocusWithin) return false;
        Main_UnifiedSearch.Focus();
        Main_UnifiedSearch.SelectAll();
        return true;
    }

    internal static bool KeepsCtrlK(IInputElement? focused)
        => focused is TextBoxBase { IsReadOnly: false } or ComboBox { IsEditable: true };

    private async void UnifiedSearch_TextChanged(object sender, TextChangedEventArgs e)
        => await RefreshUnifiedSearchAsync().ConfigureAwait(true);

    private async Task RefreshUnifiedSearchAsync()
    {
        int request = ++_unifiedSearchRequest;
        var hits = await _viewModel.FindUnifiedSearchHitsAsync(Main_UnifiedSearch.Text).ConfigureAwait(true);
        if (request != _unifiedSearchRequest) return;
        UnifiedSearchResults.ItemsSource = hits;
        UnifiedSearchResults.SelectedIndex = hits.Count > 0 ? 0 : -1;
        UnifiedSearchPopup.IsOpen = hits.Count > 0 && Main_UnifiedSearch.IsKeyboardFocusWithin;
    }

    private async void UnifiedSearch_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Down or Key.Up:
                int count = UnifiedSearchResults.Items.Count;
                if (count == 0) return;
                int index = UnifiedSearchResults.SelectedIndex + (e.Key == Key.Down ? 1 : -1);
                UnifiedSearchResults.SelectedIndex = Math.Clamp(index, 0, count - 1);
                UnifiedSearchResults.ScrollIntoView(UnifiedSearchResults.SelectedItem);
                e.Handled = true;
                break;
            case Key.Enter:
                e.Handled = true;
                if (UnifiedSearchResults.SelectedItem is UnifiedSearchHit hit)
                    await OpenUnifiedSearchHitAsync(hit, Keyboard.Modifiers.HasFlag(ModifierKeys.Control)).ConfigureAwait(true);
                break;
            case Key.Escape:
                e.Handled = true;
                CloseUnifiedSearch();
                break;
        }
    }

    private async void UnifiedSearch_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        _viewModel.ForgetUnifiedSearchSongs(); // the song database may have changed since the last search
        await EnsureBibleLoadedOnceAsync().ConfigureAwait(true);
        if (Main_UnifiedSearch.Text.Length > 0) await RefreshUnifiedSearchAsync().ConfigureAwait(true);
    }

    private void UnifiedSearch_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        UnifiedSearchPopup.IsOpen = false; // a click on a hit acts on mouse down, before the box loses the keyboard
    }

    private async void UnifiedSearchResults_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as DependencyObject) is not { } source
            || ItemsControl.ContainerFromElement(UnifiedSearchResults, source) is not ListBoxItem { DataContext: UnifiedSearchHit hit })
            return;
        e.Handled = true;
        await OpenUnifiedSearchHitAsync(hit, Keyboard.Modifiers.HasFlag(ModifierKeys.Control)).ConfigureAwait(true);
    }

    // a066: a whole Bible chapter goes to the preview only and the keyboard stays where it is: the worship order taking
    // it would load its selected row over the chapter.
    private async Task OpenUnifiedSearchHitAsync(UnifiedSearchHit hit, bool send)
    {
        CloseUnifiedSearch(focusOrder: !hit.IsChapterOnly);
        await _viewModel.OpenUnifiedSearchHitAsync(hit, send).ConfigureAwait(true);
    }

    // Esc and an opened hit both leave the box empty with the worship order in front, its list holding the keyboard
    // (not after a chapter).
    private void CloseUnifiedSearch(bool focusOrder = true)
    {
        UnifiedSearchPopup.IsOpen = false;
        _unifiedSearchRequest++;
        Main_UnifiedSearch.Clear();
        UnifiedSearchResults.ItemsSource = null;
        ShowWorshipListTab();
        if (focusOrder) WorshipListPanel?.FocusQueue();
    }
}
