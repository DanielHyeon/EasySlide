// a068 4.2: the caption's ATEM media pool destination in the app, with no ATEM (shared by both harnesses; each passes its own
// check, note, settle and picture helpers). In the isolated copy only: the caption style and atem.json written here are the
// copy's. 1 the ATEM settings window's "ATEM captions" card (a077: moved there from
// the caption settings window; method, keyer, AUTO off for USK 1); 2 the choices saved and shown again;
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
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Axicultus.Atem;
using Axicultus.Wpf.Captions;

namespace Harness;

internal static class MediaPoolChecks
{
    // Hold: a window the harness must not close meanwhile (the WPF harness's watchdog closes other windows), or let go.
    internal sealed record Helpers(Action<bool, string> Check, Action<string> Note, Func<int, Task> Settle, Action<FrameworkElement, string> Picture, string PictureFolder, string PicturePrefix,
        Action<Window, bool>? Hold = null);

    private const string NoOneThere = "192.0.2.10"; // (TEST-NET-1: no host answers)

    internal static async Task Run(Helpers h, CaptionConsole console, CaptionSession session, CaptionAtemPool? pool, AtemCameraSwitch? atem)
    {
        h.Check(pool != null && atem != null && ReferenceEquals(pool.Output, atem.Stills),
            $"the app made the media pool destination and gave it the camera switch's output (pool {(pool == null ? "none" : "made")}, camera switch {(atem == null ? "none" : "made")})");
        if (pool == null || atem == null) return;
        var card = console.AtemCard;

        // 1: the ATEM settings window's card, under its connection settings
        await OpenSettings(h, atem);
        // a078: one problem on one chip: with the ATEM not connected only its chip is red, the pool's waits for it and says
        // under that what else it needs (the SDK)
        bool Told() => pool.Problem.Length > 0 && console.KeyChip.IsVisible && console.KeyChip.State == ChipState.Unused
            && console.KeyChip.Detail == CaptionText.Get("CaptionConsole", "PoolWaits") + (pool.Status.State == AtemStillState.NotConnected ? "" : Environment.NewLine + pool.Problem);
        string Chips() => $"ATEM chip {console.AtemChip.State} '{console.AtemChip.Text}' ({console.AtemChip.Detail.ReplaceLineEndings(" / ")}), key chip {console.KeyChip.State} '{console.KeyChip.Text}' ({console.KeyChip.Detail.ReplaceLineEndings(" / ")})";
        string title = (card.KeyScreenCard.Child as Panel)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text ?? "";
        h.Check(atem.SettingsWindow is { IsVisible: true } window && Window.GetWindow(card) == window && !console.Settings.AtemSection.HasContent,
            $"1 the card is in the ATEM settings window ('{atem.SettingsWindow?.Title}'), not in the caption settings window");
        h.Check(title is "ATEM 자막" or "ATEM captions" && card.KeyMethods.IsVisible && card.KeyMethodScreen.IsChecked == true
                && card.PoolPanel.Visibility == Visibility.Collapsed && card.KeyScreenPanel.IsVisible,
            $"1 the card '{title}' offers the two methods, the key screen chosen and its rows shown");
        card.KeyMethodPool.IsChecked = true;
        await h.Settle(400);
        h.Check(session.Style.KeyMethod == CaptionStyle.PoolMethod && card.PoolPanel.IsVisible && card.KeyScreenPanel.Visibility == Visibility.Collapsed
                && card.PoolDsk.IsChecked == true && card.PoolCut.IsChecked == true && card.PoolAuto.IsEnabled
                && card.PoolFirst.SelectedItem is 11 && card.PoolLast.SelectedItem is 20,
            $"1 the media pool chosen: its rows shown (DSK 1, CUT, stills {card.PoolFirst.SelectedItem}-{card.PoolLast.SelectedItem}), the key screen's hidden; status '{card.PoolStatus.Text}'");
        card.PoolAuto.IsChecked = true;
        card.PoolUsk.IsChecked = true;
        await h.Settle(300);
        h.Check(!card.PoolAuto.IsEnabled && card.PoolCut.IsChecked == true && session.Style is { PoolKeyer: CaptionStyle.UpstreamKeyer, PoolAuto: true }
                && card.PoolAuto.ToolTip is string tip && tip.Length > 0,
            $"1 USK 1: AUTO not to be chosen (CUT shown, AUTO kept for DSK 1), tip '{card.PoolAuto.ToolTip}'");
        h.Picture(card.KeyScreenCard, "mediapool-card-usk");
        card.PoolDsk.IsChecked = true;
        await h.Settle(300);
        h.Check(card.PoolAuto.IsEnabled && card.PoolAuto.IsChecked == true, "1 back to DSK 1: AUTO chosen again");
        card.PoolCut.IsChecked = true;
        card.PoolFirst.SelectedItem = 12;
        card.PoolLast.SelectedItem = 18;
        await h.Settle(300);
        h.Picture(card.KeyScreenCard, "mediapool-card");
        if (atem.SettingsWindow?.Content is FrameworkElement whole) h.Picture(whole, "atem-settings-window");

        // 2: kept, and shown again when the window opens again; the tab's check box is the media pool's
        await CloseSettings(h, atem);
        await OpenSettings(h, atem);
        string? path = typeof(CaptionSession).GetField("_stylePath", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(session) as string;
        string saved = path != null && File.Exists(path) ? File.ReadAllText(path) : "";
        h.Check(card.KeyMethodPool.IsChecked == true && card.PoolDsk.IsChecked == true && card.PoolCut.IsChecked == true
                && card.PoolFirst.SelectedItem is 12 && card.PoolLast.SelectedItem is 18
                && saved.Contains("\"KeyMethod\":\"pool\"") && saved.Contains("\"PoolFirst\":12") && saved.Contains("\"PoolLast\":18"),
            $"2 the choices are kept in the copy's {path} and shown again: {Trim(saved, 400)}");
        await CloseSettings(h, atem);
        console.ToKey.IsChecked = true; // (the check box, as a click sets it)
        await h.Settle(500);
        h.Check(session.KeyEnabled && Equals(console.ToKey.Content, CaptionText.Get("CaptionConsole", "ToPool")) && console.ToKey.IsEnabled,
            $"2 the tab's check box is '{console.ToKey.Content}', on; {Chips()} ({pool.Status})");

        // The ATEM settings are written to the camera switch's folder: the copy's, never the real one.
        string folder = typeof(AtemCameraSwitch).GetField("_folder", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(atem) as string ?? "";
        bool real = folder.Length == 0 || RealPlaces().Any(place => (Path.GetFullPath(folder).TrimEnd('\\') + "\\").StartsWith(place + "\\", StringComparison.OrdinalIgnoreCase));
        h.Check(!real, $"the ATEM settings folder is the copy's: {folder}");
        if (real) return;

        // a078: the pool on with the ATEM "not used": red on the pool's chip alone, with the ATEM settings as its fix
        await Use(h, atem, new AtemSettings());
        await h.Settle(500);
        h.Check(console.AtemChip.State == ChipState.Unused && console.KeyChip.State == ChipState.Problem && console.KeyChip.Detail == CaptionText.Get("CaptionConsole", "PoolNoAtem")
                && console.KeyChip.Fixes.Any(fix => fix.Name == CaptionText.Get("CaptionConsole", "ChipAtemSettings")),
            $"the pool on with no ATEM set up: {Chips()}");
        h.Picture(console.ChipsArea, "a078-chips-no-atem-set-up");

        // 3: USB, no ATEM on this PC
        await Use(h, atem, new AtemSettings(AtemMode.Usb));
        var (usb, usbWorst) = await Watch(h, () => pool.Status.State is AtemStillState.NotConnected or AtemStillState.SdkMissing or AtemStillState.SdkIncompatible
            && Told() && console.AtemChip.State == ChipState.Problem, 15000);
        h.Check(usb && usbWorst < 250,
            $"3 USB, no ATEM: {Chips()} ({pool.Status}; camera connection {ConnectionStatus(atem)}); the UI thread's longest wait {usbWorst:0} ms");
        h.Picture(console.ChipsArea, "mediapool-usb-row");

        // 4: network at an address where nothing answers: the camera buttons' UDP connection and the media pool's SDK one
        await Use(h, atem, new AtemSettings(AtemMode.Network, NoOneThere));
        var (net, netWorst) = await Watch(h, () => false, 12000); // (the SDK's connect has 10 s)
        bool told = pool.Status.State is AtemStillState.NotConnected or AtemStillState.SdkMissing or AtemStillState.SdkIncompatible
            && Told() && console.AtemChip is { IsVisible: true, State: ChipState.Problem };
        h.Check(told && netWorst < 250,
            $"4 network {NoOneThere}: {Chips()} ({pool.Status}; camera connection {ConnectionStatus(atem)}); the UI thread's longest wait {netWorst:0} ms");
        h.Picture(console.ChipsArea, "mediapool-network-row");
        console.OpenChip(console.KeyChip);
        await h.Settle(500);
        if (console.ChipDetail is { IsOpen: true, Child: FrameworkElement open }) h.Picture(open, "a078-pool-chip-detail");
        console.ChipDetail.IsOpen = false;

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

    private static async Task OpenSettings(Helpers h, AtemCameraSwitch atem)
    {
        atem.OpenSettings(); // (the gear's and the chips' own call)
        var clock = Stopwatch.StartNew();
        while (atem.SettingsWindow is not { IsVisible: true } && clock.ElapsedMilliseconds < 5000) await h.Settle(100);
        if (atem.SettingsWindow is { } window) h.Hold?.Invoke(window, true);
        await h.Settle(600);
    }

    // Closed without OK: nothing saved by it (the card's choices apply at once).
    internal static async Task CloseSettings(Helpers h, AtemCameraSwitch atem)
    {
        if (atem.SettingsWindow is not { } window) return;
        h.Hold?.Invoke(window, false);
        window.Close();
        await h.Settle(500);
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
