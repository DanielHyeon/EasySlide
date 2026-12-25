// The key screen's checks in the captiontab phase (a053): off in the copy (no key screen choice saved), the destination
// row, the settings window's section, and, only on a monitor that is neither the main window's nor the output screen's,
// the key screen itself for about a second (it covers that whole monitor), put back off in any case.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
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
using Axicultus.Wpf.Captions;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();

    // An element as WPF draws it, wherever it sits in its parent (RenderTargetBitmap of the element itself keeps its offset).
    private static void SaveElementPicture(FrameworkElement element, string name)
    {
        if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
        {
            Log("PICTURE", $"NOTE no {name}: {(element.Name.Length > 0 ? element.Name : element.GetType().Name)} has no size ({element.ActualWidth:0.#}x{element.ActualHeight:0.#}); the phase goes on");
            return;
        }
        var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(element);
        var drawing = new System.Windows.Media.DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            var area = new Rect(0, 0, element.ActualWidth, element.ActualHeight);
            context.DrawRectangle(System.Windows.Media.Brushes.White, null, area);
            context.DrawRectangle(new System.Windows.Media.VisualBrush(element)
                { Stretch = System.Windows.Media.Stretch.None, AlignmentX = System.Windows.Media.AlignmentX.Left, AlignmentY = System.Windows.Media.AlignmentY.Top }, null, area);
        }
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * dpi.DpiScaleX),
            (int)Math.Ceiling(element.ActualHeight * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, System.Windows.Media.PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using (var file = File.Create(Path.Combine(_logDirectory, name))) encoder.Save(file);
        Log("PICTURE", $"{Path.Combine(_logDirectory, name)} ({element.ActualWidth:0.#}x{element.ActualHeight:0.#} DIP)");
    }

    private static async Task KeyScreenChecks(Action<bool, string> check, CaptionConsole console)
    {
        Ctx("captiontab key screen");
        _main.ShowCaptionTab(true); // (the row is laid out while the tab is shown)
        await Settle(800);
        var session = _sp.GetRequiredService<CaptionSession>();
        var key = _main.KeyScreen;
        check(key != null && key.Window == null && ReferenceEquals(console.HostApp.KeyScreen, key) && session.Style is { Key: false, KeyMonitor: null }
                && console.ToKey.IsVisible && !console.ToKey.IsEnabled && console.KeyChip.State == ChipState.Unused,
            $"the key screen is offered and off in the copy (no monitor chosen): window {(key?.Window == null ? "none" : "SHOWN")}, " +
            $"style key={session.Style.Key} monitor={session.Style.KeyMonitor ?? "none"}, check box enabled={console.ToKey.IsEnabled} tip='{console.ToKey.ToolTip}'");
        if (key == null) return;
        var row = (FrameworkElement)console.ToKey.Parent;
        SaveElementPicture(row, "captiontab-key-row.png");
        var edges = new[] { console.ToCamera, console.ToObs, console.ToKey }.Select(box => (box.Name, Right: box.TranslatePoint(new System.Windows.Point(box.ActualWidth, 0), console.Column).X)).ToList();
        check(edges.All(edge => edge.Right <= console.Column.ActualWidth + 0.5),
            $"the destination row's boxes are in the column ({console.Column.ActualWidth:0.#} DIP): {string.Join(", ", edges.Select(edge => $"{edge.Name} ends at {edge.Right:0.#}"))}");

        // The "ATEM captions" card's section (a077: in the ATEM settings window; in the caption settings window without an ATEM
        // switch), opened and closed again (nothing chosen).
        Window? settings = null;
        try
        {
            if (_main.Atem is { } atem)
            {
                atem.OpenSettings();
                for (int i = 0; i < 50 && atem.SettingsWindow is not { IsVisible: true }; i++) await Idle(100);
                settings = atem.SettingsWindow;
            }
            else
            {
                ((IInvokeProvider)new ButtonAutomationPeer(console.SettingsButton)).Invoke();
                for (int i = 0; i < 50 && !console.Settings.IsVisible; i++) await Idle(100);
                settings = console.Settings;
            }
            if (settings != null) Keep.Add(settings); // (the watchdog closes other windows after a while)
            await Idle(500);
            var card = console.AtemCard;
            var items = card.KeyMonitors.Items.Cast<ComboBoxItem>().ToList();
            check(settings is { IsVisible: true } && items.Count >= 2 && items[0].Tag == null && ReferenceEquals(card.KeyMonitors.SelectedItem, items[0])
                    && card.KeyGreen.IsChecked == true,
                $"the settings window's key screen section ({settings?.Title}) lists 'not used' (chosen) and the monitors: {string.Join(" | ", items.Select(item => $"{item.Content}{(item.IsEnabled ? "" : " [cannot be chosen]")}"))}; green");
            if (settings != null) SaveWindowPicture(settings, "captiontab-key-settings.png");
            SaveElementPicture(card.KeyScreenCard, "captiontab-key-settings-section.png");
        }
        finally
        {
            if (settings != null)
            {
                Keep.Remove(settings);
                settings.Close(); // (the caption settings window: hidden; the ATEM one: closed without OK)
            }
        }
        _main.Activate();
        await Settle(700);
        check(session.Style is { Key: false, KeyMonitor: null } && key.Window == null, "after the settings window, still off and no key window");

        // The key screen on a spare monitor, if this PC has one: chosen by the harness itself (not by the product's rule), a
        // monitor no part of the main window, of an output or stage window of the app, or of their chosen displays is on.
        var screens = CaptionWindowPlacement.Screens();
        var taken = new List<Rect>();
        foreach (Window shown in _app.Windows)
            if (shown == _main || shown.IsVisible && shown.GetType().Name is "OutputWindow" or "PreviewWindow")
                if (CaptionWindowPlacement.Bounds(shown) is { } at) taken.Add(at);
        foreach (var display in new[] { _vm.SelectedOutputDisplay, _vm.SelectedPreviewDisplay })
            if (display != null) taken.Add(new Rect(display.X, display.Y, display.Width, display.Height));
        bool Free(CaptionScreen screen) => !taken.Any(area => Rect.Intersect(area, screen.Bounds) is { IsEmpty: false, Width: > 0, Height: > 0 });
        string Describe(CaptionScreen screen) => $"{screen.Name} {screen.Bounds} {(Free(screen) ? "free" : "taken")} (product: {key.Refusal(screen, screens) ?? "free"})";
        var spare = screens.FirstOrDefault(Free);
        if (spare == null)
        {
            Log("CAPTIONTAB", $"NOTE no spare monitor (each holds the main window or an output: {string.Join(", ", taken)}): {string.Join("; ", screens.Select(Describe))}; the key screen on a monitor was not shown");
            return;
        }
        var kept = session.Style;
        bool onAir = session.Visible;
        IntPtr foreground = GetForegroundWindow();
        object? keyboard = Keyboard.FocusedElement;
        try
        {
            session.SetVisible(true); // (the caption on air on it, for the picture)
            session.SetStyle(kept with { KeyMonitor = spare.Name, Key = true });
            await Idle(600); // (shown for about a second in all)
            var window = key.Window;
            Axicultus.Interop.DesktopWindows.GetWindowRect(window?.Handle ?? 0, out var at);
            check(window != null && new Rect(at.X, at.Y, at.Width, at.Height) == spare.Bounds && IsWindowVisible(window.Handle),
                $"the key screen covers the spare monitor {Describe(spare)}: window at {at}");
            check(GetForegroundWindow() == foreground && ReferenceEquals(Keyboard.FocusedElement, keyboard),
                $"the keyboard stays where it was: foreground {foreground}->{GetForegroundWindow()}, keyboard {(keyboard as FrameworkElement)?.Name}->{(Keyboard.FocusedElement as FrameworkElement)?.Name}");
            var area = new Rectangle((int)spare.Bounds.X, (int)spare.Bounds.Y, (int)spare.Bounds.Width, (int)spare.Bounds.Height);
            using var shot = new Bitmap(area.Width, area.Height);
            using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);
            shot.Save(Path.Combine(_logDirectory, "captiontab-key-screen.png"), ImageFormat.Png);
            Log("PICTURE", Path.Combine(_logDirectory, "captiontab-key-screen.png") + $" (caption on air: '{Trim(session.PublicText.Replace("\n", "/"), 40)}')");
            Log("CAPTIONTAB", $"NOTE the screen's corner on the key monitor: {shot.GetPixel(2, 2)} (a sleeping display gives one colour for everything)");
        }
        finally
        {
            session.SetStyle(kept);
            if (!onAir) session.SetVisible(false);
            await Idle(300);
            check(key.Window == null, "the key screen is off again and its window gone");
        }    }
}
