// a068 4.2: the caption's ATEM media pool destination in the app, with no ATEM (shared by both harnesses; each passes its own
// check, note, settle and picture helpers). In the isolated copy only: the caption style and atem.json written here are the
// copy's. 1 the settings window's "ATEM 자막" card (method, keyer, AUTO off for USK 1); 2 the choices saved and shown again;
// 3 USB with no ATEM, 4 network at a documentation address (192.0.2.10: nothing answers) — the status told, the UI thread
// free; 5 the caption on and off air (F6's session call) with no ATEM; 7 a page drawn on the picture thread with the app's
// resources loaded, the UI thread free meanwhile. 6 (the app closing with the destination on) is left to the phase's end:
// the destination stays on, in network mode, and the harness closes the app as usual.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Axicultus.Atem;
using Axicultus.Wpf.Captions;

namespace Harness;

internal static class MediaPoolChecks
{
    internal sealed record Helpers(Action<bool, string> Check, Action<string> Note, Func<int, Task> Settle, Action<FrameworkElement, string> Picture, string PictureFolder, string PicturePrefix);

    private const string NoOneThere = "192.0.2.10"; // (TEST-NET-1: no host answers)

    internal static async Task Run(Helpers h, CaptionConsole console, CaptionSession session, CaptionAtemPool? pool, AtemCameraSwitch? atem)
    {
        h.Check(pool != null && atem != null && ReferenceEquals(pool.Output, atem.Stills),
            $"the app made the media pool destination and gave it the camera switch's output (pool {(pool == null ? "none" : "made")}, camera switch {(atem == null ? "none" : "made")})");
        if (pool == null || atem == null) return;
        var settings = console.Settings;

        // 1: the settings window's card
        await OpenSettings(h, console);
        var card = settings.KeyScreenCard;
        string title = (card.Child as Panel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "";
        h.Check(title is "ATEM 자막" or "ATEM captions" && settings.KeyMethods.IsVisible && settings.KeyMethodScreen.IsChecked == true
                && settings.PoolPanel.Visibility == Visibility.Collapsed && settings.KeyScreenPanel.IsVisible,
            $"1 the card '{title}' offers the two methods, the key screen chosen and its rows shown");
        settings.KeyMethodPool.IsChecked = true;
        await h.Settle(400);
        h.Check(session.Style.KeyMethod == CaptionStyle.PoolMethod && settings.PoolPanel.IsVisible && settings.KeyScreenPanel.Visibility == Visibility.Collapsed
                && settings.PoolDsk.IsChecked == true && settings.PoolCut.IsChecked == true && settings.PoolAuto.IsEnabled
                && settings.PoolFirst.SelectedItem is 11 && settings.PoolLast.SelectedItem is 20,
            $"1 the media pool chosen: its rows shown (DSK 1, CUT, stills {settings.PoolFirst.SelectedItem}-{settings.PoolLast.SelectedItem}), the key screen's hidden; status '{settings.PoolStatus.Text}'");
        settings.PoolAuto.IsChecked = true;
        settings.PoolUsk.IsChecked = true;
        await h.Settle(300);
        h.Check(!settings.PoolAuto.IsEnabled && settings.PoolCut.IsChecked == true && session.Style is { PoolKeyer: CaptionStyle.UpstreamKeyer, PoolAuto: true }
                && settings.PoolAuto.ToolTip is string tip && tip.Length > 0,
            $"1 USK 1: AUTO not to be chosen (CUT shown, AUTO kept for DSK 1), tip '{settings.PoolAuto.ToolTip}'");
        h.Picture(card, "mediapool-card-usk");
        settings.PoolDsk.IsChecked = true;
        await h.Settle(300);
        h.Check(settings.PoolAuto.IsEnabled && settings.PoolAuto.IsChecked == true, "1 back to DSK 1: AUTO chosen again");
        settings.PoolCut.IsChecked = true;
        settings.PoolFirst.SelectedItem = 12;
        settings.PoolLast.SelectedItem = 18;
        await h.Settle(300);
        h.Picture(card, "mediapool-card");

        // 2: kept, and shown again when the window opens again; the tab's check box is the media pool's
        settings.Close();
        await h.Settle(500);
        await OpenSettings(h, console);
        string? path = typeof(CaptionSession).GetField("_stylePath", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(session) as string;
        string saved = path != null && File.Exists(path) ? File.ReadAllText(path) : "";
        h.Check(settings.KeyMethodPool.IsChecked == true && settings.PoolDsk.IsChecked == true && settings.PoolCut.IsChecked == true
                && settings.PoolFirst.SelectedItem is 12 && settings.PoolLast.SelectedItem is 18
                && saved.Contains("\"KeyMethod\":\"pool\"") && saved.Contains("\"PoolFirst\":12") && saved.Contains("\"PoolLast\":18"),
            $"2 the choices are kept in the copy's {path} and shown again: {Trim(saved, 400)}");
        settings.Close();
        await h.Settle(500);
        console.ToKey.IsChecked = true; // (the check box, as a click sets it)
        await h.Settle(500);
        h.Check(session.KeyEnabled && Equals(console.ToKey.Content, CaptionText.Get("CaptionConsole", "ToPool")) && console.ToKey.IsEnabled,
            $"2 the tab's check box is '{console.ToKey.Content}', on; status '{console.KeyStatus.Text}' ({pool.Status})");

        // The ATEM settings are written to the camera switch's folder: the copy's, never the real one.
        string folder = typeof(AtemCameraSwitch).GetField("_folder", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(atem) as string ?? "";
        bool real = folder.Length == 0 || RealPlaces().Any(place => (Path.GetFullPath(folder).TrimEnd('\\') + "\\").StartsWith(place + "\\", StringComparison.OrdinalIgnoreCase));
        h.Check(!real, $"the ATEM settings folder is the copy's: {folder}");
        if (real) return;

        // 3: USB, no ATEM on this PC
        await Use(h, atem, new AtemSettings(AtemMode.Usb));
        var (usb, usbWorst) = await Watch(h, () => pool.Status.State is AtemStillState.NotConnected or AtemStillState.SdkMissing or AtemStillState.SdkIncompatible
            && console.KeyStatus.Visibility == Visibility.Visible && console.KeyStatus.Text == pool.Problem && pool.Problem.Length > 0, 15000);
        h.Check(usb && usbWorst < 250,
            $"3 USB, no ATEM: '{console.KeyStatus.Text}' ({pool.Status}; camera connection {ConnectionStatus(atem)}); the UI thread's longest wait {usbWorst:0} ms");
        h.Picture((FrameworkElement)console.ToKey.Parent, "mediapool-usb-row");

        // 4: network at an address where nothing answers: the camera buttons' UDP connection and the media pool's SDK one
        await Use(h, atem, new AtemSettings(AtemMode.Network, NoOneThere));
        var (net, netWorst) = await Watch(h, () => false, 12000); // (the SDK's connect has 10 s)
        bool told = pool.Status.State is AtemStillState.NotConnected or AtemStillState.SdkMissing or AtemStillState.SdkIncompatible
            && console.KeyStatus.Visibility == Visibility.Visible && console.KeyStatus.Text == pool.Problem;
        h.Check(told && netWorst < 250,
            $"4 network {NoOneThere}: '{console.KeyStatus.Text}' ({pool.Status}; camera connection {ConnectionStatus(atem)}); the UI thread's longest wait {netWorst:0} ms");
        h.Picture((FrameworkElement)console.ToKey.Parent, "mediapool-network-row");

        // 5: on and off air (what F6 and the switch call) with no ATEM
        var clock = Stopwatch.StartNew();
        double longest = 0;
        for (int i = 0; i < 4; i++)
        {
            var one = Stopwatch.StartNew();
            session.SetVisible(i % 2 == 0);
            longest = Math.Max(longest, one.Elapsed.TotalMilliseconds);
            await h.Settle(300);
        }
        h.Check(!session.Visible && longest < 100 && pool.Status.State is not AtemStillState.Ready and not AtemStillState.Uploading,
            $"5 on and off air twice with no ATEM: each call {longest:0.#} ms at most, status {pool.Status}");

        // 7: a page drawn on the picture thread, with the app's resources loaded
        var text = "주님의 크신 은혜 영원히 찬양합니다";
        var drawing = CaptionStillPicture.RenderAsync(text, null, session.Style, 1920, 1080);
        var (drawn, drawWorst) = await Watch(h, () => drawing.IsCompleted, 10000);
        byte[] pixels = drawing.IsCompletedSuccessfully ? drawing.Result : [];
        int clear = 0, solid = 0;
        for (int i = 3; i < pixels.Length; i += 4) { if (pixels[i] == 0) clear++; else if (pixels[i] == 255) solid++; }
        bool lowerThird = pixels.Length > 0 && Enumerable.Range(0, 1080 / 2).All(y => pixels[(y * 1920 + 960) * 4 + 3] == 0);
        h.Check(drawn && drawing.IsCompletedSuccessfully && pixels.Length == 1920 * 1080 * 4 && solid > 1000 && clear > 1920 * 1080 / 2 && lowerThird && drawWorst < 250,
            $"7 a page drawn on the picture thread ({(drawing.Exception?.GetBaseException().Message ?? "drawn")}): {solid} opaque, {clear} clear pixels, the top half clear: {lowerThird}; the UI thread's longest wait {drawWorst:0} ms");
        if (pixels.Length == 1920 * 1080 * 4) SavePicture(h, pixels, "mediapool-page");

        // 6: left on, in network mode, for the app's close
        h.Note($"6 the destination stays on (network {NoOneThere}) for the app's close: {pool.Status}");
    }

    private static async Task OpenSettings(Helpers h, CaptionConsole console)
    {
        ((IInvokeProvider)new ButtonAutomationPeer(console.SettingsButton)).Invoke();
        var clock = Stopwatch.StartNew();
        while (!console.Settings.IsVisible && clock.ElapsedMilliseconds < 5000) await h.Settle(100);
        await h.Settle(600);
    }

    // The camera switch's settings as its window's OK saves them (in the copy's folder), the connection made again.
    private static async Task Use(Helpers h, AtemCameraSwitch atem, AtemSettings settings)
    {
        var save = typeof(AtemCameraSwitch).GetMethod("Save", BindingFlags.Instance | BindingFlags.NonPublic)!;
        bool saved = (bool)save.Invoke(atem, [settings])!;
        h.Note($"ATEM settings {settings.Mode} {settings.Address} saved: {saved}");
        await h.Settle(300);
    }

    private static string ConnectionStatus(AtemCameraSwitch atem) =>
        typeof(AtemCameraSwitch).GetProperty("Connection", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(atem) is IAtemConnection connection
            ? connection.Status.ToString() : "none";

    // Waits until done or the time is up, measuring how late a 20 ms wait on the UI thread comes back (its longest stall).
    private static async Task<(bool Done, double Worst)> Watch(Helpers h, Func<bool> done, int milliseconds)
    {
        var clock = Stopwatch.StartNew();
        double worst = 0;
        long kept = 0;
        while (!done() && clock.ElapsedMilliseconds < milliseconds)
        {
            var wait = Stopwatch.StartNew();
            await Task.Delay(20);
            worst = Math.Max(worst, wait.Elapsed.TotalMilliseconds - 20);
            if (clock.ElapsedMilliseconds - kept > 1000)
            {
                kept = clock.ElapsedMilliseconds;
                await h.Settle(1); // (the harness's sign of progress; not measured)
            }
        }
        return (done(), worst);
    }

    private static void SavePicture(Helpers h, byte[] pixels, string name)
    {
        var bitmap = BitmapSource.Create(1920, 1080, 96, 96, PixelFormats.Pbgra32, null, pixels, 1920 * 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string path = Path.Combine(h.PictureFolder, h.PicturePrefix + name + ".png");
        using (var file = File.Create(path)) encoder.Save(file);
        h.Note($"PICTURE {path} (the media pool's page, clear where it is not drawn)");
    }

    private static IEnumerable<string> RealPlaces()
    {
        string data = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return [@"C:\EasiSlides", @"D:\예배자료", @"C:\Axicultuss", @"C:\Axicultus", Path.Combine(data, "Axicultus"), Path.Combine(data, "Axicultuss")];
    }

    private static string Trim(string text, int length) => text.Length <= length ? text : text[..length] + "...";
}
