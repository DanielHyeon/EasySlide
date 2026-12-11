// The ATEM camera row's checks in the captiontab phase (a052 Phase 2 review: H1 the keyboard after a click on a camera,
// H2 the settings window). ATEM is not used in the copy: no connection exists, so a camera cannot send anything; the
// settings window is closed with Cancel (OK is never pressed, nothing is saved).
using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using Axicultus.Atem;
using Axicultus.Wpf.Composites;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Theme;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);

    // Which program has the foreground: when it is another one, WPF has no focused element (as a077 found in Axicultuss).
    private static string Foreground()
    {
        IntPtr window = GetForegroundWindow();
        if (window == new WindowInteropHelper(_main).Handle) return "the main window";
        GetWindowThreadProcessId(window, out uint id);
        if (id == Environment.ProcessId) return "a window of the app";
        try { return $"another program: {System.Diagnostics.Process.GetProcessById((int)id).ProcessName}"; }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException) { return $"window {window}, no process"; }
    }

    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr window, ref NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private static IntPtr MakeLong(int low, int high) => (IntPtr)((high << 16) | (low & 0xFFFF));

    // A left click's messages as Windows gives them for a real one, sent to the window under the element: the mouse
    // activation, then the button down and up at the element's centre.
    private static void ClickWithMessages(FrameworkElement element)
    {
        var window = ((HwndSource)PresentationSource.FromVisual(element)!).Handle;
        var centre = element.PointToScreen(new Point(element.ActualWidth / 2, element.ActualHeight / 2));
        var client = new NativePoint { X = (int)centre.X, Y = (int)centre.Y };
        ScreenToClient(window, ref client);
        SendMessage(window, 0x0021, window, MakeLong(1, 0x0201)); // WM_MOUSEACTIVATE (HTCLIENT, WM_LBUTTONDOWN)
        SendMessage(window, 0x0201, 1, MakeLong(client.X, client.Y)); // WM_LBUTTONDOWN (MK_LBUTTON)
        SendMessage(window, 0x0202, 0, MakeLong(client.X, client.Y)); // WM_LBUTTONUP
    }

    // A whole WPF window as WPF draws it (its own background too), next to the log.
    private static void SaveVisualPicture(FrameworkElement element, string name)
    {
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(element);
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(element.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(element);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(Path.Combine(_logDirectory, name))) encoder.Save(file);
        Log("PICTURE", $"{Path.Combine(_logDirectory, name)} ({element.ActualWidth:0.#}x{element.ActualHeight:0.#} DIP)");
    }

    private static async Task AtemChecks(Action<bool, string> check)
    {
        var row = _main.Atem?.Row;
        if (row == null) { check(false, "no ATEM camera row"); return; }
        var queue = ((WorshipListPanel)_main.FindName("WorshipListPanel")).QueueList;
        var search = (ComboBox)_main.FindName("Main_QuickFind");
        var lyrics = (ScrollViewer)_main.FindName("ClassicOutputLyricsScrollViewer");
        string Output() => $"{_vm.OutputItem?.Id} {_vm.OutputItem?.Title} live {_vm.Session.Current.State} scroll {lyrics.VerticalOffset:0.#}";
        string Keyboard_() => $"{(Keyboard.FocusedElement as FrameworkElement)?.Name}:{Keyboard.FocusedElement?.GetType().Name}";

        // H1: a click on a camera leaves the keyboard where it was, and the live output and its scroll as they were.
        Ctx("captiontab atem keyboard");
        foreach (var (target, where) in new (FrameworkElement, string)[] { (queue, "the worship list"), (search, "the search box") })
        {
            target.Focus();
            await Settle(300, 3000);
            var before = Keyboard.FocusedElement;
            bool had = target.IsKeyboardFocusWithin;
            string output = Output(), keyboard = Keyboard_();
            ClickWithMessages(row.Camera(2));
            await Settle(600, 3000);
            check(had && ReferenceEquals(Keyboard.FocusedElement, before) && Output() == output,
                $"a click on a camera with the keyboard in {where} leaves it there ({keyboard} -> {Keyboard_()}) and the live output as it was ({output} -> {Output()})");
        }

        // H2: the settings window, from its button: owned by the main window, on its screen; Cancel closes it, nothing saved.
        Ctx("captiontab atem settings");
        queue.Focus();
        await Settle(300, 3000);
        var atem = _main.Atem!;
        string folder = Path.GetDirectoryName(Path.GetFullPath(_sp.GetRequiredService<SettingsServiceOptions>().SettingsFilePath))!;
        var theme = _sp.GetRequiredService<IThemeService>();
        var original = theme.CurrentTheme;
        foreach (var look in new[] { original, original == ColorTheme.Dark ? ColorTheme.Light : ColorTheme.Dark })
        {
            if (look != theme.CurrentTheme) theme.ApplyTheme(look); // (the look only: nothing is saved)
            ((IInvokeProvider)new ButtonAutomationPeer(row.SettingsButton)).Invoke();
            // (kept from the harness's closing of new windows while it is checked: no Settle, which waits for it to close)
            for (int i = 0; i < 50 && atem.SettingsWindow is not { IsVisible: true }; i++) await Idle(100);
            if (atem.SettingsWindow is not AtemSettingsWindow settings) { check(false, $"the ATEM settings window opens from its button ({look})"); break; }
            Keep.Add(settings);
            await Idle(500);
            var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(settings).Handle).DeviceName;
            var mainScreen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(_main).Handle).DeviceName;
            check(settings.IsVisible && ReferenceEquals(settings.Owner, _main) && screen == mainScreen,
                $"the ATEM settings window ({look}) opens from its button, owned by the main window, on its screen ({screen}, main window {mainScreen})");
            SaveVisualPicture(settings, $"captiontab-atem-settings-{look}.png");
            SaveWindowPicture(_main, $"captiontab-atem-{look}.png");
            settings.NetworkChoice.IsChecked = true; // (the address box is for Ethernet only)
            settings.AddressBox.Focus();
            await Idle(300);
            string output = Output();
            TextCompositionManager.StartComposition(new TextComposition(InputManager.Current, settings.AddressBox, "192"));
            await Idle(300);
            check(settings.AddressBox.Text.Contains("192", StringComparison.Ordinal) && Output() == output,
                $"digits typed in the address box ('{settings.AddressBox.Text}', keyboard {Keyboard_()}) leave the live output as it was ({output} -> {Output()})");
            string foreground = Foreground();
            ((IInvokeProvider)new ButtonAutomationPeer(settings.CancelButton)).Invoke();
            await Idle(600);
            Keep.Remove(settings);
            check(atem.SettingsWindow == null && !settings.IsVisible && !File.Exists(Path.Combine(folder, AtemSettings.FileName))
                    // (with another program in the foreground WPF has no keyboard at all: then the window's own focus)
                    && (queue.IsKeyboardFocusWithin || !_main.IsActive && FocusManager.GetFocusedElement(_main) is DependencyObject kept && queue.IsAncestorOf(kept)),
                $"Cancel closes the ATEM settings window ({look}), nothing is saved (no atem.json in the copy) and the keyboard is back on the worship list ({Keyboard_()}; foreground before Cancel {foreground}, after {Foreground()}, main window active {_main.IsActive})");
        }
        if (theme.CurrentTheme != original) theme.ApplyTheme(original);
        await Settle(500, 3000);
    }
}
