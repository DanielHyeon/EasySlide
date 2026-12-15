// The editeddeck phase (a089 task 2.5): decks changed by the service preparation server's own code open in the app as an
// operator uses them. tools\AxicultussHarness\New-EditedDecks.ps1 makes them before the run (pptx_edit's set_text with
// Korean text, duplicate_slide, move_slide, delete_slide; a box refitted by PowerPoint; a deck drawn by score_deck_create)
// with manifest.json (AXI_EDITEDDECKS, else %LOCALAPPDATA%\AxicultussHarness\editeddecks\manifest.json). Here each deck is
// copied into this run's work folder (iso\work\editeddeck) and checked against its SHA-256, saved as a worship list of its
// own (99.editeddeck) and opened, picked (the preview's slides and thumbnails), sent to the output (its slides and
// thumbnails), read by the caption tab (the marker texts on the slides the manifest names), taken live, stepped through
// every slide (the app's slide and the slide show's own) and stopped (OnAirPowerPointStop: [ONAIR] lines, the on-air mark
// waits for the slide show's stop). A dialog of PowerPoint (a "repair" prompt) or of the
// app is watched for the whole phase. Results are [EDITEDDECK] PASS/FAIL lines. No OS input.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Threading;
using Axicultus.Wpf;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private sealed record EditedDeck(string Name, string Path, int Slides, Dictionary<string, int[]> Markers, string How);

    private static void EditedCheck(bool pass, string what) => Log("EDITEDDECK", $"{(pass ? "PASS" : "FAIL")} {what}");

    private static string EditedManifestPath() => Environment.GetEnvironmentVariable("AXI_EDITEDDECKS") is { Length: > 0 } given ? given
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxicultussHarness", "editeddecks", "manifest.json");

    private static bool EditedSamePath(string? a, string b) =>
        a is { Length: > 0 } && Path.GetFullPath(a).Equals(Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static bool EditedWithin(string path, string root) =>
        Path.GetFullPath(path).StartsWith(Path.GetFullPath(root).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

    // The manifest's decks, copied into the work folder and checked byte for byte; null (with a FAIL line) when they cannot be.
    private static List<EditedDeck>? CopyEditedDecks()
    {
        string manifest = EditedManifestPath();
        if (!File.Exists(manifest)) { EditedCheck(false, $"the decks are made (no {manifest}: run tools\\AxicultussHarness\\New-EditedDecks.ps1 first)"); return null; }
        var root = JsonNode.Parse(File.ReadAllText(manifest))!;
        Log("EDITEDDECK", $"NOTE manifest {manifest}, made {root["made"]}, source {root["source"]} ({root["sourceSlides"]} slides); notes: {string.Join("; ", root["notes"]!.AsArray().Select(n => n!.ToString()))}");
        string folder = Directory.CreateDirectory(Path.Combine(_work, "editeddeck")).FullName;
        var decks = new List<EditedDeck>();
        foreach (var node in root["decks"]!.AsArray())
        {
            string name = node!["name"]!.GetValue<string>(), from = node["path"]!.GetValue<string>();
            string copy = Path.Combine(folder, $"편집 확인 {name}.pptx");
            File.Copy(from, copy, true);
            string sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(copy)));
            var markers = node["markers"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.AsArray().Select(n => n!.GetValue<int>()).ToArray());
            var deck = new EditedDeck(name, copy, node["slides"]!.GetValue<int>(), markers, node["how"]!.GetValue<string>());
            EditedCheck(sha == node["sha256"]!.GetValue<string>() && EditedWithin(copy, _work),
                $"{name}: the deck made by the server's code ({deck.How}; {deck.Slides} slides) is copied into the run's work folder unchanged: {copy}");
            decks.Add(deck);
        }
        return decks;
    }

    private static class EditedNative
    {
        internal delegate bool EnumProc(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumProc callback, IntPtr data);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetClassNameW(IntPtr window, StringBuilder name, int size);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowTextW(IntPtr window, StringBuilder text, int size);
    }

    // Every visible top-level window of a PowerPoint process: a dialog among them (a repair or error prompt) is a FAIL.
    private sealed class PowerPointDialogWatch : IDisposable
    {
        private readonly System.Threading.Timer _timer;
        private readonly HashSet<string> _seen = [];
        private readonly List<string> _dialogs = [];

        internal PowerPointDialogWatch() => _timer = new(_ => Look(), null, 0, 200);

        private void Look()
        {
            var ids = Process.GetProcessesByName("POWERPNT").Select(p => { using (p) return (uint)p.Id; }).ToHashSet();
            if (ids.Count == 0) return;
            EditedNative.EnumWindows((window, _) =>
            {
                EditedNative.GetWindowThreadProcessId(window, out uint process);
                if (ids.Contains(process) && EditedNative.IsWindowVisible(window))
                {
                    var cls = new StringBuilder(256);
                    var text = new StringBuilder(512);
                    EditedNative.GetClassNameW(window, cls, cls.Capacity);
                    EditedNative.GetWindowTextW(window, text, text.Capacity);
                    string key = $"{cls} '{text}'";
                    lock (_seen)
                    {
                        if (_seen.Add(key) && cls.ToString() is "#32770" or "NUIDialog" or "bosa_sdm_Microsoft Office PowerPoint") _dialogs.Add(key);
                    }
                }
                return true;
            }, IntPtr.Zero);
        }

        internal string Seen { get { lock (_seen) return _seen.Count == 0 ? "none" : string.Join(" | ", _seen); } }
        internal string[] Dialogs { get { lock (_seen) return [.. _dialogs]; } }

        public void Dispose() => _timer.Dispose();
    }

    private static async Task<bool> EditedUntil(Func<Task<bool>> done, int milliseconds)
    {
        var watch = Stopwatch.StartNew();
        while (!await done())
        {
            if (watch.ElapsedMilliseconds > milliseconds) return false;
            await Idle(200);
        }
        return true;
    }

    private static async Task EditedDeckPhase()
    {
        Ctx("editeddeck");
        int unhandled = 0;
        var appWindows = new HashSet<string>();
        void OnUnhandled(object? sender, DispatcherUnhandledExceptionEventArgs e) => unhandled++;
        _app.DispatcherUnhandledException += OnUnhandled;
        // Another window of the app (a modal form) or a native dialog of this thread, while the phase runs.
        var modal = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(200) };
        modal.Tick += (_, _) =>
        {
            foreach (var w in _app.Windows.Cast<System.Windows.Window>().Where(w => !Keep.Contains(w) && w.IsVisible
                && w.GetType().Name is not ("OutputWindow" or "PreviewWindow" or "AdornerWindow")))
                appWindows.Add($"{w.GetType().Name} '{w.Title}'");
            if (AnythingModalOpen() && appWindows.Count == 0) appWindows.Add("a native dialog (#32770)");
        };
        modal.Start();
        using var dialogs = new PowerPointDialogWatch();
        try
        {
            if (CopyEditedDecks() is not { Count: > 0 } decks) return;
            const string name = "99.editeddeck";
            Ctx("editeddeck list");
            LiveQueueItem[] items = [.. decks.Select((d, i) => new LiveQueueItem($"ppt:editeddeck-{i + 1}", Path.GetFileNameWithoutExtension(d.Path), LiveItemKinds.PowerPoint) { ContentPath = d.Path })];
            _vm.LoadQueue(items);
            await _vm.SaveWorshipListAsync(name);
            _vm.LoadQueue([]);
            await _vm.LoadWorshipListAsync(name);
            await Settle(1500);
            var rows = _vm.Queue.ToList();
            bool opened = _vm.CurrentWorshipListName == name && rows.Count == decks.Count
                && rows.Zip(decks).All(p => EditedSamePath(p.First.ContentPath, p.Second.Path));
            EditedCheck(opened, $"the worship list '{name}' saved with the {decks.Count} decks and opened again: '{_vm.CurrentWorshipListName}', " +
                string.Join(" | ", rows.Select(r => $"[{r.Kind}] {r.ContentPath}")));
            if (!opened) return;
            await Exec("OpenOutputCommand", null, 2000);
            for (int i = 0; i < decks.Count; i++) await EditedDeckRow(rows[i], decks[i]);
        }
        catch (Exception ex) { unhandled++; Log("HARNESS-ERROR", "the editeddeck phase failed: " + ex); }
        finally
        {
            Ctx("editeddeck end");
            if (_vm.IsShowRunning) await Exec("StopLiveCommand", null, 3000);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 2500);
            if (_main.CaptionTab is { IsVisible: true }) _main.ShowCaptionTab(false);
            await Settle(1000);
            modal.Stop();
            _app.DispatcherUnhandledException -= OnUnhandled;
            Log("EDITEDDECK", $"NOTE PowerPoint's visible windows during the phase: {dialogs.Seen}");
            EditedCheck(dialogs.Dialogs.Length == 0, "no PowerPoint dialog (a repair or error prompt) appeared: " + (dialogs.Dialogs.Length == 0 ? "none" : string.Join(" | ", dialogs.Dialogs)));
            EditedCheck(appWindows.Count == 0, "no dialog or other window of the app appeared: " + (appWindows.Count == 0 ? "none" : string.Join(" | ", appWindows)));
            EditedCheck(unhandled == 0, $"no unhandled exception in the phase ({unhandled})");
        }
    }

    private static async Task EditedDeckRow(LiveQueueItem item, EditedDeck deck)
    {
        var preview = _vm.PowerPoint;
        var output = _vm.OutputPowerPoint;
        static bool Complete(Axicultus.Wpf.Rendering.PowerPointPreviewViewModel strip, EditedDeck deck) =>
            EditedSamePath(strip.LoadedContentPath, deck.Path) && strip.SlideCount == deck.Slides && strip.Thumbnails.Count == deck.Slides
            && strip.Thumbnails.All(t => t.Image != null) && strip.Thumbnails.Select(t => t.SlideNumber).Order().SequenceEqual(Enumerable.Range(1, deck.Slides));
        string Strip(Axicultus.Wpf.Rendering.PowerPointPreviewViewModel strip) =>
            $"{strip.State}, {strip.SlideCount} slides, {strip.Thumbnails.Count} thumbnails ({strip.Thumbnails.Count(t => t.Image != null)} with a picture), file {Path.GetFileName(strip.LoadedContentPath ?? "")}";

        Ctx($"editeddeck {deck.Name} pick");
        _vm.SelectedItem = item;
        bool previewed = await EditedUntil(() => Task.FromResult(Complete(preview, deck)), 120_000);
        EditedCheck(previewed, $"{deck.Name}: picked in the worship list, the preview has the deck: {Strip(preview)} (the edited deck has {deck.Slides} slides)");

        Ctx($"editeddeck {deck.Name} output");
        await Exec("CopyPreviewToOutputCommand", null, 2000);
        bool sent = await EditedUntil(() => Task.FromResult(Complete(output, deck)), 120_000);
        EditedCheck(sent, $"{deck.Name}: in the output, every slide has its thumbnail: {Strip(output)} (the edited deck has {deck.Slides} slides)");

        Ctx($"editeddeck {deck.Name} caption");
        _main.ShowCaptionTab(true);
        var captions = _sp.GetRequiredService<Axicultus.Wpf.Captions.CaptionSession>();
        if (_main.CaptionTab is { } console) console.ScreenMode.IsChecked = true;
        bool read = await EditedUntil(() => Task.FromResult(captions.Deck is { } d && EditedSamePath(d.Path, deck.Path) && d.Slides.Length > 0), 60_000);
        var slides = captions.Deck?.Slides ?? [];
        EditedCheck(read && slides.Length == deck.Slides, $"{deck.Name}: the caption tab reads the output's deck: {slides.Length} slides (the edited deck has {deck.Slides})");
        foreach (var (marker, at) in deck.Markers)
        {
            int[] found = [.. Enumerable.Range(1, slides.Length).Where(n => slides[n - 1].Boxes.Any(box => box.Text.Contains(marker)))];
            EditedCheck(read && found.SequenceEqual(at),
                $"{deck.Name}: the caption tab reads the changed text '{marker}' on slide(s) {string.Join(",", found)} (the edit put it on {string.Join(",", at)})");
        }
        _main.ShowCaptionTab(false);
        await Settle(1000);

        var show = _sp.GetRequiredService<Axicultus.Wpf.Rendering.IPowerPointSlideShowControl>();
        int? native = null;
        async Task<bool> At(int slide)
        {
            native = await show.ReadOutputPositionAsync(deck.Path);
            return _vm.IsShowRunning && _vm.Session.Current.PptSlideNumber == slide && native == slide;
        }
        try
        {
            Ctx($"editeddeck {deck.Name} go live");
            _vm.SelectedItem = item;
            await Settle(1000);
            await Exec("GoLiveCommand", null, 3000);
            bool live = await EditedUntil(() => At(1), 60_000);
            EditedCheck(live, $"{deck.Name}: taken live, the slide show runs on slide 1 (app slide {_vm.Session.Current.PptSlideNumber}, show slide {native?.ToString() ?? "none"}, show running {_vm.IsShowRunning})");
            if (!live) return;
            var wrong = new List<string>();
            for (int slide = 2; slide <= deck.Slides; slide++)
            {
                Ctx($"editeddeck {deck.Name} slide {slide}");
                await Exec("NextOutputSlideCommand", null, 200);
                int expected = slide;
                if (!await EditedUntil(() => At(expected), 10_000)) wrong.Add($"{slide}: app {_vm.Session.Current.PptSlideNumber}, show {native?.ToString() ?? "none"}");
            }
            EditedCheck(wrong.Count == 0, $"{deck.Name}: stepped through every slide to {deck.Slides}, the app and the slide show on the same slide each time" +
                (wrong.Count == 0 ? "" : ": " + string.Join("; ", wrong)));
        }
        finally
        {
            Ctx($"editeddeck {deck.Name} stop");
            if (_vm.IsShowRunning) await OnAirPowerPointStop($"editeddeck {deck.Name}"); // [ONAIR] lines: the mark waits for the slide show's stop
            if (_vm.IsShowRunning) await Exec("StopLiveCommand", null, 3000);
            EditedCheck(!_vm.IsShowRunning, $"{deck.Name}: the show stopped");
        }
    }
}
