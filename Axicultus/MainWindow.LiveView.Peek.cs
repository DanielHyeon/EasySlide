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

// a066 peek (a065 mirror): the collapsed item settings panel opened from its rail over the live area, the live
// lyrics list and the live picture left where they are. It closes on Esc (before the media's Esc), on a press outside it
// (swallowed, with its release and the second press of a double click, so the closing click picks or sends nothing; on
// the title bar it only closes), on its rail's title again, and on its pin, which pins it open (saved). The keyboard goes back
// where it was. Ctrl+] and the View menu pin and collapse; they close a peek first (a073: no preview column, Ctrl+[ does
// nothing). The state is the view model's (IsItemSettingsPeekOpen); this file lays it out.
public partial class MainWindow
{
    private const int WM_NCLBUTTONDOWN = 0xA1, WM_NCRBUTTONDOWN = 0xA4;
    private IInputElement? _peekReturnFocus;
    private bool _swallowMouseUp;
    private long _swallowDoubleUntil;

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
        if (property != nameof(Shell.MainViewModel.IsItemSettingsPeekOpen)) return;
        ApplyItemSettingsPeek(_viewModel.IsItemSettingsPeekOpen);
        SetPeekToggleIcons();
    }

    // The panel's pages out of the panel (collapsed to its rail) into the frame over the live area, right of the rail.
    private void ApplyItemSettingsPeek(bool open)
    {
        if (open == (ItemSettingsBody.Parent == ItemSettingsPeekHost)) return;
        if (open)
        {
            RememberPeekFocus();
            ItemSettingsPanelHost.Children.Remove(ItemSettingsBody);
            ItemSettingsPeekHost.Child = ItemSettingsBody;
            // (a079: the next strip stays free)
            ItemSettingsPeekHost.Margin = new Thickness(0, 0, 0, ClassicRightConsole.ActualHeight - nextStrip.TranslatePoint(default, ClassicRightConsole).Y);
            ItemSettingsPeekHost.Visibility = Visibility.Visible;
            return;
        }
        // a079: unless a send from the strip gave the keyboard to the live list meanwhile. The window's own focus, so also while a
        // menu has the keyboard or the window is not the active one.
        bool keyboardIn = FocusManager.GetFocusedElement(this) is not Visual focused || !focused.IsDescendantOf(this) || ItemSettingsPeekHost.IsAncestorOf(focused);
        ItemSettingsPeekHost.Child = null;
        ItemSettingsPeekHost.Visibility = Visibility.Collapsed;
        ItemSettingsPanelHost.Children.Add(ItemSettingsBody);
        if (keyboardIn) RestorePeekFocus();
        else _peekReturnFocus = null;
    }

    private void RememberPeekFocus() => _peekReturnFocus ??= Keyboard.FocusedElement;

    private void RestorePeekFocus()
    {
        var returnTo = _peekReturnFocus;
        _peekReturnFocus = null;
        if (returnTo is UIElement { IsVisible: true, IsEnabled: true } element) element.Focus();
    }

    // The header's icon: collapse when pinned, a pin in the peek.
    private void SetPeekToggleIcons()
    {
        bool settings = _viewModel.IsItemSettingsPeekOpen;
        ((SymbolIcon)itemSettingsToggle.Content).Symbol = settings ? SymbolRegular.Pin20 : SymbolRegular.PanelLeftContract20;
        SetTip(itemSettingsToggle, settings ? "PeekPinTip" : "ItemSettingsToggleTip");

        static void SetTip(FrameworkElement element, string key)
        {
            string text = UiText.Get("MainWindow", key);
            element.ToolTip = text;
            AutomationProperties.SetName(element, text);
        }
    }

    /// <summary>Esc closes an open peek (before the media's Esc), unless the focused control uses it (the unified search,
    /// an open drop-down list); Ctrl+] collapses or pins the panel, also from a text box. Ctrl+[ is taken and does nothing.</summary>
    internal bool TryHandlePeekKey(Key key, ModifierKeys modifiers)
    {
        if (modifiers == ModifierKeys.Control && key is Key.OemOpenBrackets or Key.OemCloseBrackets)
        {
            if (key == Key.OemCloseBrackets) _viewModel.ToggleItemSettingsPanel();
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

    /// <summary>For a press: outside the open peek and its rail (true), inside (false; a079: the next strip too, its buttons
    /// send with the peek open as F11 does), or no peek open or not in this window (a drop-down list, another window: null).</summary>
    internal bool? PeekOutside(DependencyObject? source)
    {
        if (!_viewModel.IsPeekOpen) return null;
        while (source is not null and not Visual) source = LogicalTreeHelper.GetParent(source); // a Run: its text block
        if (source is not Visual visual || PresentationSource.FromVisual(visual)?.RootVisual != this) return null;
        return !Within(ItemSettingsPeekHost) && !Within(itemSettingsRail) && !Within(nextStrip);

        bool Within(FrameworkElement root) => ReferenceEquals(root, visual) || root.IsAncestorOf(visual);
    }

    // A press on the title bar closes the peek and still moves the window.
    private IntPtr PeekWindowHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg is WM_NCLBUTTONDOWN or WM_NCRBUTTONDOWN && _viewModel.IsPeekOpen) _viewModel.ClosePeek();
        return IntPtr.Zero;
    }
}
