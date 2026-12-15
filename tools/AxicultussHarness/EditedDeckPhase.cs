// The editeddeck phase (a089 task 2.5): decks changed by the service preparation server's own code open in the app as an
// operator uses them. New-EditedDecks.ps1 makes them before the run (pptx_edit's set_text with Korean text, duplicate_slide,
// move_slide, delete_slide; a box refitted by PowerPoint; a deck drawn by score_deck_create) with manifest.json
// (AXI_EDITEDDECKS, else %LOCALAPPDATA%\AxicultussHarness\editeddecks\manifest.json). Here each deck is copied into this
// run's work folder (iso\work\editeddeck), checked against its SHA-256, put in a worship list of its own (99.editeddeck),
// picked, sent to the output column (its slide pictures exported, one thumbnail per slide), read by the caption tab (the
// marker texts on the slides the manifest names), taken live (dual-monitor output only), stepped through every slide (the
// app's slide and the slide show's own), and stopped (OnAirPowerPointStop: [ONAIR] lines, the on-air mark waits for the
// PowerPoint clean-up). A dialog of PowerPoint (a "repair" prompt) is watched for the whole
// phase; a modal dialog of the app ends the run (ModalWatch, exit 6). Results are [EDITEDDECK] PASS/FAIL lines. No OS input.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;
using Axicultus.Wpf.Captions;

namespace Harness;

internal static partial class Program
{
    private sealed record EditedDeck(string Name, string Path, int Slides, Dictionary<string, int[]> Markers, string How);

    private static void EditedCheck(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("EDITEDDECK", (pass ? "PASS " : "FAIL ") + what);
    }

    private static string EditedManifestPath() => Environment.GetEnvironmentVariable("AXI_EDITEDDECKS") is { Length: > 0 } given ? given
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxicultussHarness", "editeddecks", "manifest.json");

    // The manifest's decks, copied into the work folder and checked byte for byte; null (with a FAIL line) when they cannot be.
    private static List<EditedDeck>? CopyEditedDecks(string workRoot)
    {
        string manifest = EditedManifestPath();
        if (!File.Exists(manifest)) { EditedCheck(false, $"the decks are made (no {manifest}: run New-EditedDecks.ps1 first)"); return null; }
        var root = JsonNode.Parse(File.ReadAllText(manifest))!;
        Log("EDITEDDECK", $"NOTE manifest {manifest}, made {root["made"]}, source {root["source"]} ({root["sourceSlides"]} slides); notes: {string.Join("; ", root["notes"]!.AsArray().Select(n => n!.ToString()))}");
        string folder = Directory.CreateDirectory(Path.Combine(workRoot, "editeddeck")).FullName;
        var decks = new List<EditedDeck>();
        foreach (var node in root["decks"]!.AsArray())
        {
            string name = node!["name"]!.GetValue<string>(), from = node["path"]!.GetValue<string>();
            string copy = Path.Combine(folder, $"편집 확인 {name}.pptx");
            File.Copy(from, copy, true);
            string sha = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(copy)));
            var markers = node["markers"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.AsArray().Select(n => n!.GetValue<int>()).ToArray());
            var deck = new EditedDeck(name, copy, node["slides"]!.GetValue<int>(), markers, node["how"]!.GetValue<string>());
            EditedCheck(sha == node["sha256"]!.GetValue<string>() && PathText.Within(copy, workRoot),
                $"{name}: the deck made by the server's code ({deck.How}; {deck.Slides} slides) is copied into the run's work folder unchanged: {copy}");
            decks.Add(deck);
        }
        return decks;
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
            Native.EnumWindows((window, _) =>
            {
                Native.GetWindowThreadProcessId(window, out uint process);
                if (ids.Contains(process) && Native.IsWindowVisible(window))
                {
                    string cls = Native.ClassOf(window), text = Native.TextOf(window);
                    lock (_seen)
                    {
                        if (_seen.Add($"{cls} '{text}'") && cls is "#32770" or "NUIDialog" or "bosa_sdm_msword" or "bosa_sdm_Microsoft Office PowerPoint")
                            _dialogs.Add($"{cls} '{text}' {Native.ChildTexts(window)}");
                    }
                }
                return true;
            }, IntPtr.Zero);
        }

        internal string Seen { get { lock (_seen) return _seen.Count == 0 ? "none" : string.Join(" | ", _seen); } }
        internal string[] Dialogs { get { lock (_seen) return [.. _dialogs]; } }

        public void Dispose() => _timer.Dispose();
    }

    private static async Task EditedDeckPhase(FrmMain form)
    {
        Stage("editeddeck");
        int unhandledAtStart = _unhandled;
        using var dialogs = new PowerPointDialogWatch();
        try
        {
            if (CopyEditedDecks(Gf.Paths.Root) is not { Count: > 0 } decks) return;
            const string name = "99.editeddeck";
            var list = Field<ListView>(form, "WorshipListItems")!;
            if (!await OpenOwnList(form, name, [.. decks.Select(d => new ServiceListEntry("P1", d.Path, "", ""))]))
            {
                EditedCheck(false, $"the list '{name}' of {decks.Count} decks is open (now '{Gf.OpenLists.WorshipList}', {list.Items.Count} row(s))");
                return;
            }
            for (int row = 0; row < decks.Count; row++) await EditedDeckRow(form, list, row, decks[row]);
        }
        catch (Exception ex) { HarnessError("the editeddeck phase", ex); }
        finally
        {
            if (Gf.Show.Running) await OnAirShowStop(form);
            if (form.CaptionTabShown) form.ShowCaptionTab(false);
            await Settle(1000);
            Log("EDITEDDECK", $"NOTE PowerPoint's visible windows during the phase: {dialogs.Seen}");
            EditedCheck(dialogs.Dialogs.Length == 0, "no PowerPoint dialog (a repair or error prompt) appeared: " + (dialogs.Dialogs.Length == 0 ? "none" : string.Join(" | ", dialogs.Dialogs)));
            EditedCheck(_unhandled == unhandledAtStart, $"no unhandled exception in the phase ({_unhandled - unhandledAtStart})");
        }
    }

    private static bool SamePath(string? a, string b) => a is { Length: > 0 } && PathText.Normal(a).Equals(PathText.Normal(b), StringComparison.OrdinalIgnoreCase);

    private static async Task EditedDeckRow(FrmMain form, ListView list, int row, EditedDeck deck)
    {
        Step($"editeddeck {deck.Name} pick");
        list.SelectedItems.Clear();
        list.Items[row].Selected = list.Items[row].Focused = true;
        Call(form, "WorshipListIndexChanged");
        bool previewed = await Until(() => SamePath(Gf.PreviewItem.Path, deck.Path) && Gf.PreviewItem.TotalSlides > 0, 120_000);
        EditedCheck(previewed && Gf.PreviewItem.TotalSlides == deck.Slides,
            $"{deck.Name}: picked in the worship list, the preview has the deck with {Gf.PreviewItem.TotalSlides} slides (the edited deck has {deck.Slides})");

        Step($"editeddeck {deck.Name} output");
        form.CopyPreviewToOutput();
        var thumbs = Field<PowerPointThumbnailPanel>(form, "flowLayoutOutputPowerPoint")!;
        string? Prefix() => Field<string>(thumbs, "imagePrefix");
        int[] Missing() => Prefix() is { } prefix
            ? [.. Enumerable.Range(1, deck.Slides).Where(n => new FileInfo(OfficeLib.SlideImageManifest.ImagePath(prefix, n)) is not { Exists: true, Length: > 0 })]
            : [.. Enumerable.Range(1, deck.Slides)];
        bool drawn = await Until(() => SamePath(Gf.OutputItem.Path, deck.Path) && thumbs.Controls.Count == deck.Slides && Missing().Length == 0, 120_000);
        EditedCheck(drawn && Gf.OutputItem.TotalSlides == deck.Slides && thumbs.Controls.Count == deck.Slides,
            $"{deck.Name}: in the output column, {Gf.OutputItem.TotalSlides} slides and {thumbs.Controls.Count} thumbnails (the edited deck has {deck.Slides})");
        int[] missing = Missing();
        EditedCheck(drawn && missing.Length == 0, $"{deck.Name}: every slide has its thumbnail picture ({(missing.Length == 0 ? "all " + deck.Slides : "missing: " + string.Join(",", missing))}; prefix {Prefix()})");

        Step($"editeddeck {deck.Name} caption");
        form.ShowCaptionTab(true);
        var session = Field<CaptionSession>(form, "_captionSession")!;
        if (form.CaptionTab is { } console) console.ScreenMode.IsChecked = true;
        bool read = await Until(() => session.Deck is { } d && SamePath(d.Path, deck.Path) && d.Slides.Length > 0, 60_000);
        var slides = session.Deck?.Slides ?? [];
        EditedCheck(read && slides.Length == deck.Slides, $"{deck.Name}: the caption tab reads the output's deck: {slides.Length} slides (the edited deck has {deck.Slides})");
        foreach (var (marker, at) in deck.Markers)
        {
            int[] found = [.. Enumerable.Range(1, slides.Length).Where(n => slides[n - 1].Boxes.Any(box => box.Text.Contains(marker)))];
            EditedCheck(read && found.SequenceEqual(at),
                $"{deck.Name}: the caption tab reads the changed text '{marker}' on slide(s) {string.Join(",", found)} (the edit put it on {string.Join(",", at)})");
        }
        form.ShowCaptionTab(false);
        await Settle(1000);

        var output = DisplayInfo.ResolveLaunchDisplays();
        if (!output.Enabled || !output.IsDual)
        {
            Log("EDITEDDECK", $"NOTE SKIPPED the show part of {deck.Name}: no dual-monitor output in the copy ({output})");
            return;
        }
        try
        {
            Step($"editeddeck {deck.Name} go live");
            GoLiveMethod().Invoke(form, [true]);
            bool live = await Until(() => Gf.Show.Running && SamePath(Gf.LiveItem.Path, deck.Path) && Gf.LivePP.ReadRunSlideNumber() == 1, 60_000);
            EditedCheck(live, $"{deck.Name}: taken live, the slide show runs on slide 1 (app slide {Gf.LiveItem.CurSlide}/{Gf.LiveItem.TotalSlides}, show slide {Gf.LivePP.ReadRunSlideNumber()?.ToString() ?? "none"})");
            if (!live) return;
            var wrong = new List<string>();
            for (int slide = 2; slide <= deck.Slides; slide++)
            {
                Step($"editeddeck {deck.Name} slide {slide}");
                form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
                int expected = slide;
                if (!await Until(() => Gf.LiveItem.CurSlide == expected && Gf.LivePP.ReadRunSlideNumber() == expected, 10_000))
                    wrong.Add($"{slide}: app {Gf.LiveItem.CurSlide}, show {Gf.LivePP.ReadRunSlideNumber()?.ToString() ?? "none"}");
            }
            EditedCheck(wrong.Count == 0, $"{deck.Name}: stepped through every slide to {deck.Slides}, the app and the slide show on the same slide each time" +
                (wrong.Count == 0 ? "" : ": " + string.Join("; ", wrong)));
        }
        finally
        {
            Step($"editeddeck {deck.Name} stop");
            await OnAirPowerPointStop(form, $"editeddeck {deck.Name}"); // [ONAIR] lines: the mark waits for the PowerPoint clean-up
            await OnAirShowStop(form);
            EditedCheck(!Gf.Show.Running, $"{deck.Name}: the show stopped");
        }
    }
}
