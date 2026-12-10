using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Shell;

namespace Axicultus.Wpf;

// a065 (a062 live view stage 1): the item settings panel and preview pane toggles, the unified search box and Ctrl+K.
// a066: the 32 DIP rails, the live picture refitted on a collapse or an expand (the peek: MainWindow.LiveView.Peek.cs).
public partial class MainWindow
{
    private const double PreviewRailWidth = 32;
    private const double DefaultMinWidth = 780; // MainWindow.xaml MinWidth
    private GridLength _expandedPreviewWidth = new(50, GridUnitType.Star);
    private int _unifiedSearchRequest;

    private void LiveView_Loaded(object sender, RoutedEventArgs e)
    {
        ApplyPreviewShown(_viewModel.IsPreviewPaneShown, refit: false);
        NextSlides_Loaded(); // the saved split between the live list and the picture is kept at the start
        // A popup does not follow its window: the results close when the window moves, resizes or loses the keyboard.
        LocationChanged += (_, _) => UnifiedSearchPopup.IsOpen = false;
        SizeChanged += (_, _) => UnifiedSearchPopup.IsOpen = false;
        Deactivated += (_, _) => UnifiedSearchPopup.IsOpen = false;
        ItemSettingsPanel.SizeChanged += (_, _) => FitMinWidthToItemSettingsPanel();
        FitMinWidthToItemSettingsPanel();
        Peek_Loaded();
        // a066: the picked preview slide's light colour is not used in high contrast.
        System.ComponentModel.PropertyChangedEventHandler contrast = (_, e) =>
        {
            if (e.PropertyName == nameof(SystemParameters.HighContrast)) Dispatcher.BeginInvoke(_viewModel.RefreshPickedColours);
        };
        SystemParameters.StaticPropertyChanged += contrast;
        Closed += (_, _) => SystemParameters.StaticPropertyChanged -= contrast;
    }

    // The window is never narrower than the console's least widths plus the item settings panel (or its rail), so the
    // open panel does not push the live column off the window (as FrmMain widens its MinimumSize).
    private void FitMinWidthToItemSettingsPanel()
    {
        if (ClassicFrmMainConsole.ActualWidth <= 0) return;
        double console = ClassicFrmMainConsole.ColumnDefinitions.Take(3).Sum(column => column.Width.IsAbsolute ? column.Width.Value : column.MinWidth)
            + ItemSettingsPanel.ActualWidth;
        double around = ActualWidth - ClassicFrmMainConsole.ActualWidth; // the window frame
        MinWidth = Math.Max(DefaultMinWidth, Math.Ceiling(console + around));
    }

    // a073 D1: the strip's other ways to send, under its button.
    private void NextSendWays_Click(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        button.ContextMenu.PlacementTarget = button;
        button.ContextMenu.Placement = PlacementMode.Bottom;
        button.ContextMenu.IsOpen = true;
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

    private void PreviewToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.IsPreviewPeekOpen) _viewModel.PinPeek();
        else _viewModel.TogglePreviewPane();
    }

    // The rails' icon and title open the peek, or close it again.
    private void PreviewRail_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.IsPreviewPeekOpen) _viewModel.ClosePeek();
        else _viewModel.OpenPreviewPeek();
    }

    private void ItemSettingsRail_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.IsItemSettingsPeekOpen) _viewModel.ClosePeek();
        else _viewModel.OpenItemSettingsPeek();
    }

    // The rail's Text, Set and Info buttons: the peek on that page (or moved there).
    private void ItemSettingsRailTab_Click(object sender, RoutedEventArgs e)
    {
        if (e.OriginalSource is FrameworkElement { Tag: string tag } && Enum.TryParse<PreviewPanelMode>(tag, out var page))
            _viewModel.OpenItemSettingsPeek(page);
    }

    // a066: a collapse or an expand gives the live picture the output column's new width (it was fitted at the start
    // only): the picture as wide as the converter draws it (LegacySampleScreenSizeConverter: 90 % of its host and 15 DIP
    // under it), the live lyrics list keeping at least 180 DIP. After the layout has taken the change.
    private void RefitOutputPictureSoon()
    {
        if (!IsLoaded) return;
        Dispatcher.BeginInvoke(RefitOutputPicture, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void RefitOutputPicture()
    {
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

    // The one place that collapses the preview column (a066 will swap the rail). The pane keeps its laid-out width
    // under the rail, clipped by the narrow column, so the next strip's thumbnail still draws the preview picture.
    private void ApplyPreviewShown(bool shown, bool refit = true)
    {
        var splitter = ClassicRightConsole.ColumnDefinitions[1];
        if (shown)
        {
            if (previewRail.Visibility != Visibility.Visible) return;
            if (refit) RefitOutputPictureSoon();
            PreviewSplit.ClearValue(WidthProperty);
            PreviewSplit.ClearValue(HorizontalAlignmentProperty);
            PreviewSplit.IsEnabled = true;
            ClassicPreviewColumn.MinWidth = 220;
            ClassicPreviewColumn.Width = _expandedPreviewWidth;
            splitter.Width = new GridLength(4);
            previewRail.Visibility = Visibility.Collapsed;
            return;
        }
        if (previewRail.Visibility == Visibility.Visible) return;
        _expandedPreviewWidth = ClassicPreviewColumn.Width;
        // Before the first layout there is no width yet; 480 still gives the thumbnail a readable picture.
        PreviewSplit.Width = PreviewSplit.ActualWidth > PreviewRailWidth ? PreviewSplit.ActualWidth : 480;
        PreviewSplit.HorizontalAlignment = HorizontalAlignment.Left;
        PreviewSplit.IsEnabled = false; // under the rail: nothing in it takes the keyboard or a click
        ClassicPreviewColumn.MinWidth = PreviewRailWidth;
        ClassicPreviewColumn.Width = new GridLength(PreviewRailWidth);
        splitter.Width = new GridLength(0);
        previewRail.Visibility = Visibility.Visible;
        if (refit) RefitOutputPictureSoon();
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
