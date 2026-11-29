// The key screen's checks in the captiontab phase (a053): off in the copy (no key screen choice saved), the destination
// row, the settings window's section, and, only on a monitor that is neither the main form's nor the output screen's, the
// key screen itself for about a second (it covers that whole monitor), put back off in any case.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Wpf.Captions;
using Sw = System.Windows;
using SwInput = System.Windows.Input;

namespace Harness;

internal static partial class Program
{
    // An element as WPF draws it, wherever it sits in its parent (a picture of the element itself keeps its offset).
    private static void PictureElement(Sw.FrameworkElement element, string name)
    {
        try
        {
            var dpi = Sw.Media.VisualTreeHelper.GetDpi(element);
            var drawing = new Sw.Media.DrawingVisual();
            using (var context = drawing.RenderOpen())
            {
                var area = new Sw.Rect(0, 0, element.ActualWidth, element.ActualHeight);
                context.DrawRectangle(Sw.Media.Brushes.White, null, area);
                context.DrawRectangle(new Sw.Media.VisualBrush(element), null, area);
            }
            var bitmap = new Sw.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(element.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, Sw.Media.PixelFormats.Pbgra32);
            bitmap.Render(drawing);
            var encoder = new Sw.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(Sw.Media.Imaging.BitmapFrame.Create(bitmap));
            string path = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-" + name + ".png");
            using (var file = File.Create(path)) encoder.Save(file);
            Log("PICTURE", $"{path} ({element.ActualWidth:0.#}x{element.ActualHeight:0.#} DIP)");
        }
        catch (Exception ex) { HarnessError("saving the picture " + name, ex); }
    }

    private static async Task KeyScreenChecks(FrmMain form, CaptionConsole console, CaptionSession session)
    {
        Stage("captiontab key screen");
        var key = form.KeyScreen;
        Check(key != null && key.Window == null && session.Style is { Key: false, KeyMonitor: null } && console.ToKey.Visibility == Sw.Visibility.Visible
                && !console.ToKey.IsEnabled && console.KeyStatus.Visibility == Sw.Visibility.Collapsed,
            $"the key screen is offered and off in the copy (no monitor chosen): window {(key?.Window == null ? "none" : "SHOWN")}, " +
            $"style key={session.Style.Key} monitor={session.Style.KeyMonitor ?? "none"}, check box enabled={console.ToKey.IsEnabled} tip='{console.ToKey.ToolTip}'");
        if (key == null) return;
        var row = (Sw.FrameworkElement)console.ToKey.Parent;
        PictureElement(row, "key-row");
        var edges = new[] { console.ToCamera, console.ToObs, console.ToKey }.Select(box => (box.Name, Right: box.TranslatePoint(new Sw.Point(box.ActualWidth, 0), console.Column).X)).ToList();
        Check(edges.All(edge => edge.Right <= console.Column.ActualWidth + 0.5),
            $"the destination row's boxes are in the column ({console.Column.ActualWidth:0.#} DIP): {string.Join(", ", edges.Select(edge => $"{edge.Name} ends at {edge.Right:0.#}"))}");

        // The settings window's section, opened from the tab's button and hidden again (nothing chosen).
        Click(console.SettingsButton);
        if (!await Until(() => console.Settings.IsVisible, 5000)) { Check(false, "the caption settings window opens"); return; }
        await Settle(800);
        var items = console.Settings.KeyMonitors.Items.Cast<Sw.Controls.ComboBoxItem>().ToList();
        Check(items.Count >= 2 && items[0].Tag == null && ReferenceEquals(console.Settings.KeyMonitors.SelectedItem, items[0]) && console.Settings.KeyGreen.IsChecked == true,
            $"the settings window's key screen section lists 'not used' (chosen) and the monitors: {string.Join(" | ", items.Select(item => $"{item.Content}{(item.IsEnabled ? "" : " [cannot be chosen]")}"))}; green");
        PictureWindow(new Sw.Interop.WindowInteropHelper(console.Settings).Handle, "key-settings");
        PictureElement(console.Settings.KeyScreenCard, "key-settings-section");
        console.Settings.Close(); // (hidden)
        await Settle(500);
        Check(session.Style is { Key: false, KeyMonitor: null } && key.Window == null, "after the settings window, still off and no key window");

        // The key screen on a spare monitor, if this PC has one: chosen by the harness itself (not by the product's rule),
        // a monitor no part of the main form and no output area (show, lyrics monitor, Gf.LS_*) is on.
        var screens = CaptionWindowPlacement.Screens();
        Axicultus.Interop.DesktopWindows.GetWindowRect(form.Handle, out var formAt);
        var taken = new[] { formAt, Axicultus.Util.DisplayInfo.Output.Bounds, Axicultus.Util.DisplayInfo.Lyrics.Bounds, new Rectangle(Gf.LS_Left, Gf.LS_Top, Gf.LS_Width, Gf.LS_Height) }
            .Where(area => area.Width > 0 && area.Height > 0).Select(area => new Sw.Rect(area.X, area.Y, area.Width, area.Height)).ToList();
        bool Free(CaptionScreen screen) => !taken.Any(area => Sw.Rect.Intersect(area, screen.Bounds) is { IsEmpty: false, Width: > 0, Height: > 0 });
        string Describe(CaptionScreen screen) => $"{screen.Name} {screen.Bounds} {(Free(screen) ? "free" : "taken")} (product: {key.Refusal(screen, screens) ?? "free"})";
        var spare = screens.FirstOrDefault(Free);
        if (spare == null)
        {
            Note($"no spare monitor (each holds the main form or an output area: {string.Join(", ", taken)}): {string.Join("; ", screens.Select(Describe))}; the key screen on a monitor was not shown");
            return;
        }        var kept = session.Style;
        bool shown = session.Visible;
        IntPtr foreground = GetForegroundWindow(), focus = GetFocus();
        object? keyboard = SwInput.Keyboard.FocusedElement;
        try
        {
            session.SetVisible(true); // (the caption on air on it, for the picture)
            session.SetStyle(kept with { KeyMonitor = spare.Name, Key = true });
            await Settle(600); // (shown for about a second in all)
            var window = key.Window;
            Axicultus.Interop.DesktopWindows.GetWindowRect(window?.Handle ?? 0, out var at);
            Check(window != null && new Sw.Rect(at.X, at.Y, at.Width, at.Height) == spare.Bounds && Native.IsWindowVisible(window.Handle),
                $"the key screen covers the spare monitor {Describe(spare)}: window at {at}");
            Check(GetForegroundWindow() == foreground && GetFocus() == focus && ReferenceEquals(SwInput.Keyboard.FocusedElement, keyboard),
                $"the keyboard stays where it was: foreground {foreground}->{GetForegroundWindow()}, focus {focus}->{GetFocus()}");
            var area = new Rectangle((int)spare.Bounds.X, (int)spare.Bounds.Y, (int)spare.Bounds.Width, (int)spare.Bounds.Height);
            using var shot = new Bitmap(area.Width, area.Height);
            using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
            string path = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-key-screen.png");
            shot.Save(path, ImageFormat.Png);
            Log("PICTURE", path);
        }
        finally
        {
            session.SetStyle(kept);
            if (!shown) session.SetVisible(false);
            await Settle(300);
            Check(key.Window == null, "the key screen is off again and its window gone");
        }
    }
}
