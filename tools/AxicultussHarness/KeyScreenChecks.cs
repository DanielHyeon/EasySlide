// The key screen's checks in the captiontab phase (a053): off in the copy (no key screen choice saved), the destination
// row, the settings window's section, and, only on a monitor that is neither the main form's nor the output screen's, the
// key screen itself for about a second (it covers that whole monitor), put back off in any case. a064: the key screen on a
// monitor made spare in the copy, through the settings window's list and the tab's check box (KeyScreenOnASpareMonitor).
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Util;
using Axicultus.Wpf.Captions;
using Microsoft.Win32;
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
                context.DrawRectangle(new Sw.Media.VisualBrush(element) { Stretch = Sw.Media.Stretch.None, AlignmentX = Sw.Media.AlignmentX.Left, AlignmentY = Sw.Media.AlignmentY.Top }, null, area);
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

    // a077: the "ATEM captions" card is in the ATEM settings window (in the caption settings window when the app has no ATEM switch).
    private static async Task<Sw.Window?> OpenKeySettings(FrmMain form, CaptionConsole console)
    {
        if (Field<Axicultus.Atem.AtemCameraSwitch>(form, "_atem") is { } atem)
        {
            atem.OpenSettings();
            return await Until(() => atem.SettingsWindow is { IsVisible: true }, 5000) ? atem.SettingsWindow : null;
        }
        Click(console.SettingsButton);
        return await Until(() => console.Settings.IsVisible, 5000) ? console.Settings : null;
    }

    private static async Task KeyScreenChecks(FrmMain form, CaptionConsole console, CaptionSession session)
    {
        Stage("captiontab key screen");
        var key = form.KeyScreen;
        Check(key != null && key.Window == null && session.Style is { Key: false, KeyMonitor: null } && console.ToKey.Visibility == Sw.Visibility.Visible
                && !console.ToKey.IsEnabled && console.KeyChip.State == ChipState.Unused,
            $"the key screen is offered and off in the copy (no monitor chosen): window {(key?.Window == null ? "none" : "SHOWN")}, " +
            $"style key={session.Style.Key} monitor={session.Style.KeyMonitor ?? "none"}, check box enabled={console.ToKey.IsEnabled} tip='{console.ToKey.ToolTip}'");
        if (key == null) return;
        var row = (Sw.FrameworkElement)console.ToKey.Parent;
        PictureElement(row, "key-row");
        var edges = new[] { console.ToCamera, console.ToObs, console.ToKey }.Select(box => (box.Name, Right: box.TranslatePoint(new Sw.Point(box.ActualWidth, 0), console.Column).X)).ToList();
        Check(edges.All(edge => edge.Right <= console.Column.ActualWidth + 0.5),
            $"the destination row's boxes are in the column ({console.Column.ActualWidth:0.#} DIP): {string.Join(", ", edges.Select(edge => $"{edge.Name} ends at {edge.Right:0.#}"))}");

        // The "ATEM captions" card's section (a077: in the ATEM settings window), opened and closed again (nothing chosen).
        var settings = await OpenKeySettings(form, console);
        if (settings == null) { Check(false, "the settings window with the \"ATEM captions\" card opens"); return; }
        await Settle(800);
        var card = console.AtemCard;
        var items = card.KeyMonitors.Items.Cast<Sw.Controls.ComboBoxItem>().ToList();
        Check(items.Count >= 2 && items[0].Tag == null && ReferenceEquals(card.KeyMonitors.SelectedItem, items[0]) && card.KeyGreen.IsChecked == true,
            $"the settings window's key screen section ({settings.Title}) lists 'not used' (chosen) and the monitors: {string.Join(" | ", items.Select(item => $"{item.Content}{(item.IsEnabled ? "" : " [cannot be chosen]")}"))}; green");
        PictureWindow(new Sw.Interop.WindowInteropHelper(settings).Handle, "key-settings");
        PictureElement(card.KeyScreenCard, "key-settings-section");
        settings.Close(); // (the caption settings window: hidden)
        await Settle(500);
        Check(session.Style is { Key: false, KeyMonitor: null } && key.Window == null, "after the settings window, still off and no key window");

        // The key screen on a spare monitor, if this PC has one: chosen by the harness itself (not by the product's rule),
        // a monitor no part of the main form and no output area (show, Gf.LS_*) is on.
        var screens = CaptionWindowPlacement.Screens();
        Axicultus.Interop.DesktopWindows.GetWindowRect(form.Handle, out var formAt);
        var taken = new[] { formAt, Axicultus.Util.DisplayInfo.Output.Bounds, Gf.OutputScreen.Bounds }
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

    // a064: the key screen on a real monitor through the real controls, as the operator tried it at the church PC. One monitor
    // is made spare in the copy (output "None", the main form maximized on another monitor), picked in the settings window's
    // list and turned on with the tab's check box through their automation peers (their own handlers run), captured and
    // checked to be all key colour, the tab's reason line recorded. a060: then the same with the removed lyrics monitor's old
    // settings saved in the copy as that monitor (as a PC that used it keeps them): they change nothing. All put back in any case.
    private static async Task KeyScreenOnASpareMonitor(FrmMain form, CaptionConsole console, CaptionSession session)
    {
        Stage("captiontab key screen on a spare monitor");
        if (form.KeyScreen is not { } key) return;
        var screens = CaptionWindowPlacement.Screens();
        if (screens.Count == 0)
        {
            Note("no monitor listed: the key screen on a spare monitor was not tried");
            return;
        }
        // (not the primary when there is another: the old lyrics monitor could not be the primary)
        var target = screens.FirstOrDefault(screen => !screen.Primary) ?? screens[0];
        if (screens.FirstOrDefault(screen => screen != target) is not { } home)
        {
            Note("one monitor only: the key screen on a spare monitor was not tried");
            return;
        }
        var monitors = Gf.Monitors;
        var keptMonitors = (monitors.OutputName, monitors.OutputOption);
        var (keptBounds, keptState) = (form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds, form.WindowState);
        var keptStyle = session.Style;
        bool shown = session.Visible;
        // The removed lyrics monitor's settings as the copy has them, put back afterwards (a value it did not have is deleted).
        var oldSettings = new (string Section, string Name, object Value)[]
        {
            ("options", "LyricsMonitorName", target.Name), ("monitors", "AlwaysTrySecondaryLyricsMonitor", 1), ("monitors", "LyricsMonitorOption", 0),
        };
        var keptOld = oldSettings.Select(setting => RegUtil.Settings.TryReadValue(setting.Section, setting.Name, out object value) ? value : null).ToArray();
        // The kind each read type comes from (the store gives an int for a DWord, a long for a QWord and so on).
        static RegistryValueKind KindOf(object value) => value switch
        {
            int => RegistryValueKind.DWord, long => RegistryValueKind.QWord, string[] => RegistryValueKind.MultiString,
            byte[] => RegistryValueKind.Binary, _ => RegistryValueKind.String,
        };
        try
        {
            if (shown) session.SetVisible(false); // (no caption: the whole monitor is the key colour)
            (monitors.OutputName, monitors.OutputOption) = (MonitorLayout.None, 0);
            DisplayInfo.SizeLaunchDisplay();
            form.WindowState = FormWindowState.Normal;
            form.Bounds = new Rectangle((int)home.WorkArea.X + 40, (int)home.WorkArea.Y + 40, 800, 600);
            form.WindowState = FormWindowState.Maximized;
            await Settle(1000);
            Note($"the copy made {target.Name} {target.Bounds} spare: output {DisplayInfo.Output}, main form maximized on {home.Name} at {form.Bounds}");
            await KeyScreenThroughTheControls(form, console, session, key, target, "spare");

            foreach (var (section, name, value) in oldSettings)
                Check(RegUtil.Settings.TryWriteValue(section, name, value, KindOf(value)),
                    $"old-lyrics-setting: the copy saves the removed lyrics monitor's {section}\\{name} = {value}");
            DisplayInfo.SizeLaunchDisplay();
            Note($"the removed lyrics monitor's old settings saved as {target.Name}: output {DisplayInfo.Output}, show running {Gf.Show.Running}");
            await KeyScreenThroughTheControls(form, console, session, key, target, "old-lyrics-setting");
        }
        finally
        {
            session.SetStyle(keptStyle);
            if (shown) session.SetVisible(true);
            if (console.Settings.IsVisible) console.Settings.Close();
            Field<Axicultus.Atem.AtemCameraSwitch>(form, "_atem")?.SettingsWindow?.Close();
            for (int i = 0; i < oldSettings.Length; i++)
            {
                var (section, name, _) = oldSettings[i];
                bool back = keptOld[i] is { } value
                    ? RegUtil.Settings.TryWriteValue(section, name, value, KindOf(value))
                    : RegUtil.Settings.TryDeleteValue(section, name);
                Check(back, $"old-lyrics-setting: the copy's {section}\\{name} is put back ({keptOld[i] ?? "none"})");
            }
            (monitors.OutputName, monitors.OutputOption) = keptMonitors;
            DisplayInfo.SizeLaunchDisplay();
            form.WindowState = FormWindowState.Normal;
            form.Bounds = keptBounds;
            form.WindowState = keptState;
            await Settle(500);
            Check(key.Window == null, "after the spare monitor's tries the key screen is off and its window gone");
        }
    }

    // The monitor picked in the settings window's list, the key screen turned on with the tab's check box, the monitor captured,
    // then turned off with the check box; the app's decision log lines of the try recorded.
    private static async Task KeyScreenThroughTheControls(FrmMain form, CaptionConsole console, CaptionSession session, CaptionKeyScreen key, CaptionScreen target, string name)
    {
        long logAt = AppLogLength();
        var settings = await OpenKeySettings(form, console);
        if (settings == null) { Check(false, $"{name}: the settings window with the \"ATEM captions\" card opens"); return; }
        await Settle(500);
        var list = console.AtemCard.KeyMonitors;
        var items = list.Items.Cast<Sw.Controls.ComboBoxItem>().ToList();
        var item = items.FirstOrDefault(each => string.Equals(each.Tag as string, target.Name, StringComparison.OrdinalIgnoreCase));
        string picked;
        try
        {
            // (opened first, as the operator does: a closed list's peer has no item peers)
            var peer = (Sw.Automation.Peers.ItemsControlAutomationPeer)Sw.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(list);
            ((Sw.Automation.Provider.IExpandCollapseProvider)peer.GetPattern(Sw.Automation.Peers.PatternInterface.ExpandCollapse)).Expand();
            await Settle(300);
            var itemPeer = peer.GetChildren().OfType<Sw.Automation.Peers.ItemAutomationPeer>().First(each => ReferenceEquals(each.Item, item));
            ((Sw.Automation.Provider.ISelectionItemProvider)itemPeer.GetPattern(Sw.Automation.Peers.PatternInterface.SelectionItem)).Select();
            picked = "picked through its automation peer";
        }
        catch (Exception ex) { picked = $"not picked: {ex.GetType().Name}: {ex.Message}"; } // (a disabled item: ElementNotEnabledException)
        list.IsDropDownOpen = false;
        Check(item is { IsEnabled: true } && ReferenceEquals(list.SelectedItem, item) && session.Style.KeyMonitor == target.Name,
            $"{name}: {target.Name} can be chosen in the settings window's list ({picked}; chosen {session.Style.KeyMonitor ?? "none"}): " +
            string.Join(" | ", items.Select(each => $"{each.Content}{(each.IsEnabled ? "" : " [cannot be chosen]")}")));
        PictureWindow(new Sw.Interop.WindowInteropHelper(settings).Handle, $"key-{name}-settings");
        settings.Close(); // (the caption settings window: hidden)
        await Settle(300);

        var box = new Sw.Automation.Peers.CheckBoxAutomationPeer(console.ToKey);
        try { ((Sw.Automation.Provider.IToggleProvider)box).Toggle(); }
        catch (Exception ex) { Note($"{name}: the check box was not toggled: {ex.GetType().Name}: {ex.Message}"); }
        await Settle(600);
        string state = $"check box enabled={console.ToKey.IsEnabled} checked={console.ToKey.IsChecked}, key chip {console.KeyChip.State} " +
            $"'{console.KeyChip.Text}' ({console.KeyChip.Detail}), problem '{key.Problem}'";
        var window = key.Window;
        Axicultus.Interop.DesktopWindows.GetWindowRect(window?.Handle ?? 0, out var at);
        var area = new Rectangle((int)target.Bounds.X, (int)target.Bounds.Y, (int)target.Bounds.Width, (int)target.Bounds.Height);
        int wanted = ColorTranslator.FromHtml(session.Style.KeyColor).ToArgb(), other = -1;
        try
        {
            using var shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
            string path = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + $"-key-{name}-screen.png");
            shot.Save(path, ImageFormat.Png);
            Log("PICTURE", path);
            var data = shot.LockBits(new Rectangle(Point.Empty, shot.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var pixels = new int[data.Width * data.Height]; // (32 bpp: no row padding)
            Marshal.Copy(data.Scan0, pixels, 0, pixels.Length);
            shot.UnlockBits(data);
            other = pixels.Count(pixel => (pixel | unchecked((int)0xFF000000)) != wanted);
        }
        catch (Exception ex) { HarnessError("capturing the key screen's monitor", ex); }
        Check(window != null && new Sw.Rect(at.X, at.Y, at.Width, at.Height) == target.Bounds && Native.IsWindowVisible(window.Handle) && other == 0,
            $"{name}: the key screen covers {target.Name} {target.Bounds} all in {session.Style.KeyColor}: window {(window == null ? "none" : $"at {at}")}, " +
            $"{other} of {area.Width * area.Height} pixels another colour; {state}");

        if (console.ToKey.IsChecked == true)
            try { ((Sw.Automation.Provider.IToggleProvider)box).Toggle(); }
            catch (Exception ex) { Note($"{name}: the check box was not toggled off: {ex.GetType().Name}: {ex.Message}"); }
        await Settle(400);
        Check(key.Window == null && console.ToKey.IsChecked != true, $"{name}: off with the check box, no key window");
        await Settle(600); // (polls that change nothing write nothing)
        var lines = AppLogSince(logAt).Split('\n').Where(line => line.Contains("captions: key screen", StringComparison.Ordinal)).Select(line => line.TrimEnd()).ToList();
        Check(lines.Count is > 0 and <= 8, $"{name}: the decision log wrote {lines.Count} line(s) for this try (one per change, none per poll)");
        foreach (var line in lines) Note($"{name}: log: {line}");
    }
}