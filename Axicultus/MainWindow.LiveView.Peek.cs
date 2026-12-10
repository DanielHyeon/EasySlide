using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Axicultus.Wpf.Localization;
using Wpf.Ui.Controls;

namespace Axicultus.Wpf;

// a066 peek (a065 mirror): a collapsed preview or item settings panel opened from its rail over the live area, the live
// lyrics list and the live picture left where they are. It closes on Esc (before the media's Esc), on a press outside it
// (swallowed, with its release and the second press of a double click, so the closing click picks or sends nothing; on
// the title bar it only closes), on its rail again, and on its pin, which pins it open (saved). The keyboard goes back
// where it was. Ctrl+[, Ctrl+] and the View menu pin and collapse; they close a peek first. The state is the view
// model's (IsPreviewPeekOpen, IsItemSettingsPeekOpen); this file lays it out.
public partial class MainWindow
{
    private const int WM_NCLBUTTONDOWN = 0xA1, WM_NCRBUTTONDOWN = 0xA4;
    private IInputElement? _peekReturnFocus;
    private bool _swallowMouseUp;
    private long _swallowDoubleUntil;
    private double _collapsedPreviewWidth = double.NaN;

    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    private void Peek_Loaded()
    {
        AddHandler(PreviewMouseDownEvent, new MouseButtonEventHandler(Peek_PreviewMouseDown), handledEventsToo: true);
        AddHandler(PreviewMouseUpEvent, new MouseButtonEventHandler(Peek_PreviewMouseUp), handledEventsToo: true);
        // A new size of the window or of the live area (its splitter): the peek's bounds are no longer right.
        SizeChanged += (_, _) => _viewModel.ClosePeek();
        StateChanged += (_, _) => _viewModel.ClosePeek();
        ClassicRightConsole.SizeChanged += (_, _) => _viewModel.ClosePeek();
        if (PresentationSource.FromVisual(this) is HwndSource source) source.AddHook(PeekWindowHook);
        SetPeekToggleIcons();
    }

    // From OnViewModelPropertyChanged.
    private void ApplyPeek(string? property)
    {
        if (!IsLoaded) return;
        if (property == nameof(Shell.MainViewModel.IsItemSettingsPeekOpen)) ApplyItemSettingsPeek(_viewModel.IsItemSettingsPeekOpen);
        else if (property == nameof(Shell.MainViewModel.IsPreviewPeekOpen)) ApplyPreviewPeek(_viewModel.IsPreviewPeekOpen);
        else return;
        SetPeekToggleIcons();
    }

    // The panel's pages out of the panel (collapsed to its rail) into the frame over the live area, left of the rail.
    private void ApplyItemSettingsPeek(bool open)
    {
        if (open == (ItemSettingsBody.Parent == ItemSettingsPeekHost)) return;
        if (open)
        {
            RememberPeekFocus();
            ItemSettingsPanelHost.Children.Remove(ItemSettingsBody);
            ItemSettingsPeekHost.Child = ItemSettingsBody;
            ItemSettingsPeekHost.Visibility = Visibility.Visible;
            return;
        }
        ItemSettingsPeekHost.Child = null;
        ItemSettingsPeekHost.Visibility = Visibility.Collapsed;
        ItemSettingsPanelHost.Children.Add(ItemSettingsBody);
        RestorePeekFocus();
    }

    // The preview column's content (laid out under the rail while collapsed) over the live column right of the rail, at
    // the width it had pinned, not wider than the room there.
    private void ApplyPreviewPeek(bool open)
    {
        if (open == (Grid.GetColumnSpan(PreviewSplit) > 1)) return;
        if (open)
        {
            RememberPeekFocus();
            _collapsedPreviewWidth = PreviewSplit.Width;
            double room = Math.Max(120, ClassicRightConsole.ActualWidth - PreviewRailWidth);
            double width = Math.Min(double.IsNaN(_collapsedPreviewWidth) ? 480 : Math.Max(120, _collapsedPreviewWidth), room);
            var margin = new Thickness(PreviewRailWidth, 0, 0, 0);
            PreviewSplit.Width = width;
            PreviewSplit.Margin = margin;
            Grid.SetColumnSpan(PreviewSplit, 3);
            Panel.SetZIndex(PreviewSplit, 5);
            PreviewSplit.Background = SystemColors.ControlBrush;
            PreviewSplit.IsEnabled = true;
            previewPeekFrame.Margin = margin;
            previewPeekFrame.Width = width;
            previewPeekFrame.Visibility = Visibility.Visible;
            return;
        }
        previewPeekFrame.Visibility = Visibility.Collapsed;
        Grid.SetColumnSpan(PreviewSplit, 1);
        PreviewSplit.ClearValue(Panel.ZIndexProperty);
        PreviewSplit.ClearValue(MarginProperty);
        PreviewSplit.ClearValue(Panel.BackgroundProperty);
        if (!double.IsNaN(_collapsedPreviewWidth)) PreviewSplit.Width = _collapsedPreviewWidth;
        PreviewSplit.IsEnabled = false; // under the rail again (an expand that follows enables it)
        RestorePeekFocus();
    }

    // The first peek's keyboard (a peek that takes another's place keeps it).
    private void RememberPeekFocus() => _peekReturnFocus ??= Keyboard.FocusedElement;

    private void RestorePeekFocus()
    {
        if (_viewModel.IsPeekOpen) return; // the other peek took its place
        var returnTo = _peekReturnFocus;
        _peekReturnFocus = null;
        if (returnTo is UIElement { IsVisible: true, IsEnabled: true } element) element.Focus();
    }

    // The headers' icons: collapse when pinned, a pin in the peek.
    private void SetPeekToggleIcons()
    {
        bool preview = _viewModel.IsPreviewPeekOpen, settings = _viewModel.IsItemSettingsPeekOpen;
        ((SymbolIcon)previewToggle.Content).Symbol = preview ? SymbolRegular.Pin20 : SymbolRegular.ChevronLeft20;
        SetTip(previewToggle, preview ? "PeekPinTip" : "PreviewToggleTip");
        ((SymbolIcon)itemSettingsToggle.Content).Symbol = settings ? SymbolRegular.Pin20 : SymbolRegular.PanelRightContract20;
        SetTip(itemSettingsToggle, settings ? "PeekPinTip" : "ItemSettingsToggleTip");

        static void SetTip(FrameworkElement element, string key)
        {
            string text = UiText.Get("MainWindow", key);
            element.ToolTip = text;
            AutomationProperties.SetName(element, text);
        }
    }

    /// <summary>Esc closes an open peek (before the media's Esc), unless the focused control uses it (the unified search,
    /// an open drop-down list); Ctrl+[ and Ctrl+] collapse or pin the preview and the panel, also from a text box.</summary>
    internal bool TryHandlePeekKey(Key key, ModifierKeys modifiers)
    {
        if (modifiers == ModifierKeys.Control && key is Key.OemOpenBrackets or Key.OemCloseBrackets)
        {
            if (key == Key.OemOpenBrackets) _viewModel.TogglePreviewPane();
            else _viewModel.ToggleItemSettingsPanel();
            return true;
        }
        if (key != Key.Escape || modifiers != ModifierKeys.None || !_viewModel.IsPeekOpen) return false;
        if (Main_UnifiedSearch.IsKeyboardFocusWithin || Keyboard.FocusedElement is ComboBoxItem or ComboBox { IsDropDownOpen: true }) return false;
        _viewModel.ClosePeek();
        return true;
    }

    private void Peek_PreviewMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount > 1 && Environment.TickCount64 < _swallowDoubleUntil)
        {
            e.Handled = true; // the second press of the double click that closed it
            _swallowMouseUp = true;
            return;
        }
        _swallowMouseUp = false;
        if (PeekOutside(e.OriginalSource as DependencyObject) != true) return;
        _viewModel.ClosePeek();
        e.Handled = true;
        _swallowMouseUp = true;
        _swallowDoubleUntil = Environment.TickCount64 + GetDoubleClickTime();
    }

    private void Peek_PreviewMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_swallowMouseUp) return;
        _swallowMouseUp = false;
        e.Handled = true;
    }

    /// <summary>For a press: outside the open peek and its rail (true), inside (false), or no peek open or not in this
    /// window (a drop-down list, another window: null).</summary>
    internal bool? PeekOutside(DependencyObject? source)
    {
        if (!_viewModel.IsPeekOpen) return null;
        while (source is not null and not Visual) source = LogicalTreeHelper.GetParent(source); // a Run: its text block
        if (source is not Visual visual || PresentationSource.FromVisual(visual)?.RootVisual != this) return null;
        bool settings = _viewModel.IsItemSettingsPeekOpen;
        FrameworkElement surface = settings ? ItemSettingsPeekHost : PreviewSplit, rail = settings ? itemSettingsRail : previewRail;
        return !Within(surface) && !Within(rail);

        bool Within(FrameworkElement root) => ReferenceEquals(root, visual) || root.IsAncestorOf(visual);
    }

    // A press on the title bar closes the peek and still moves the window.
    private IntPtr PeekWindowHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg is WM_NCLBUTTONDOWN or WM_NCRBUTTONDOWN && _viewModel.IsPeekOpen) _viewModel.ClosePeek();
        return IntPtr.Zero;
    }
}
