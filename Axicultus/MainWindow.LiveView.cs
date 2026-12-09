using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Axicultus.Wpf.Shell;

namespace Axicultus.Wpf;

// a065 (a062 live view stage 1): the item settings panel and preview pane toggles, the unified search box and Ctrl+K.
public partial class MainWindow
{
    private const double PreviewRailWidth = 28;
    private const double DefaultMinWidth = 780; // MainWindow.xaml MinWidth
    private GridLength _expandedPreviewWidth = new(50, GridUnitType.Star);
    private int _unifiedSearchRequest;

    private void LiveView_Loaded(object sender, RoutedEventArgs e)
    {
        ApplyPreviewShown(_viewModel.IsPreviewPaneShown);
        // A popup does not follow its window: the results close when the window moves, resizes or loses the keyboard.
        LocationChanged += (_, _) => UnifiedSearchPopup.IsOpen = false;
        SizeChanged += (_, _) => UnifiedSearchPopup.IsOpen = false;
        Deactivated += (_, _) => UnifiedSearchPopup.IsOpen = false;
        ItemSettingsPanel.SizeChanged += (_, _) => FitMinWidthToItemSettingsPanel();
        FitMinWidthToItemSettingsPanel();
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

    private void ItemSettingsToggle_Click(object sender, RoutedEventArgs e)
        => _viewModel.IsItemSettingsPanelShown = !_viewModel.IsItemSettingsPanelShown;

    private void PreviewToggle_Click(object sender, RoutedEventArgs e)
        => _viewModel.IsPreviewPaneShown = !_viewModel.IsPreviewPaneShown;

    // The one place that collapses the preview column (a066 will swap the rail). The pane keeps its laid-out width
    // under the rail, clipped by the narrow column, so the next strip's thumbnail still draws the preview picture.
    private void ApplyPreviewShown(bool shown)
    {
        var splitter = ClassicRightConsole.ColumnDefinitions[1];
        if (shown)
        {
            if (previewRail.Visibility != Visibility.Visible) return;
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

    private async Task OpenUnifiedSearchHitAsync(UnifiedSearchHit hit, bool send)
    {
        CloseUnifiedSearch();
        await _viewModel.OpenUnifiedSearchHitAsync(hit, send).ConfigureAwait(true);
    }

    // Esc and an opened hit both leave the box empty with the worship order in front, its list holding the keyboard.
    private void CloseUnifiedSearch()
    {
        UnifiedSearchPopup.IsOpen = false;
        _unifiedSearchRequest++;
        Main_UnifiedSearch.Clear();
        UnifiedSearchResults.ItemsSource = null;
        ShowWorshipListTab();
        WorshipListPanel?.FocusQueue();
    }
}
