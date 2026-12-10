// The chordswitch phase (a071): chords switched while a song is live cut its slides again (shown chords take room on
// every line); the show, the output and the preview stay on the line they showed first. A song with chords is sent
// live on its third page from a worship list made in the copy; the show's own switch (key N) and the chord button of
// the format panel are each switched there and back. Dual-monitor output only; the show is stopped in a finally on
// every path. No OS input.
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private static async Task ChordSwitchPhase(FrmMain form)
    {
        Stage("chordswitch");
        void Ok(bool pass, string what)
        {
            if (!pass) _failed++;
            Log("CHORDSWITCH", (pass ? "PASS " : "FAIL ") + what);
        }
        var output = DisplayInfo.ResolveLaunchDisplays();
        if (!output.Enabled || !output.IsDual)
        {
            Log("CHORDSWITCH", $"NOTE SKIPPED: no dual-monitor output in the copy ({output})");
            return;
        }
        var list = Field<ListView>(form, "WorshipListItems")!;
        // Songs with chords from folders in use (a song of an unused folder is "not found" at show start: a modal dialog).
        using var withChords = Axicultus.SQLite.DbController.GetDataTable(Gf.Paths.MainDbConnection,
            "select songid, title_1, folderno from SONG where folderno > 0 and msc is not null and msc <> '' order by songid");
        var candidates = withChords?.Rows.Cast<System.Data.DataRow>()
            .Where(r => DataUtil.ObjToInt(r["folderno"]) is int folder && folder < Gf.Folders.Length && Gf.Folders[folder].Use > 0)
            .Take(12).Select(r => new ServiceListEntry("D" + r["songid"], r["title_1"].ToString()!, "", "")).ToList() ?? [];
        if (candidates.Count == 0) { Ok(false, "the copy has a song with chords in a folder in use"); return; }
        if (!await OpenOwnList(form, "99.chordswitch-pick", candidates)) { Ok(false, "the list of songs with chords is open"); return; }
        // The song with the most pages, so the third page is not the last.
        int best = -1, bestPages = 0;
        for (int row = 0; row < list.Items.Count; row++)
        {
            list.SelectedItems.Clear();
            list.Items[row].Selected = true;
            Call(form, "WorshipListIndexChanged");
            await Settle(400);
            if (Gf.PreviewItem.TotalSlides > bestPages) (best, bestPages) = (row, Gf.PreviewItem.TotalSlides);
        }
        Log("CHORDSWITCH", $"NOTE {candidates.Count} song(s) with chords; most pages: '{(best < 0 ? "" : candidates[best].Title)}' with {bestPages}; " +
            $"text overflow {Gf.TextLayout.AutoTextOverflow}, notation factor {Gf.TextLayout.NotationFontFactor}, list shows chords {Gf.ListFormat.ShowNotations}");
        if (bestPages < 4) { Ok(false, $"a song with chords of four pages or more (most: {bestPages})"); return; }
        const string name = "99.chordswitch";
        if (!await OpenOwnList(form, name, [candidates[best]])) { Ok(false, $"the list '{name}' is open"); return; }
        list.SelectedItems.Clear();
        list.Items[0].Selected = true;
        Call(form, "WorshipListIndexChanged");
        form.CopyPreviewToOutput();
        await Settle(1000);

        var goLive = typeof(FrmMain).GetMethod("GoLive", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(bool)])!;
        var show = Field<FrmLaunchShow>(form, "LiveShow")!;
        static int Column(SongSettings item) => item.Slide[item.CurSlide, 1] >= 0 ? 1 : 3;
        static int FirstRow(SongSettings item) => item.Slide[item.CurSlide, Column(item)];
        static bool Holds(SongSettings item, int row, int column) =>
            item.CurSlide >= 1 && item.CurSlide <= item.TotalSlides && item.Slide[item.CurSlide, column] >= 0
            && item.Slide[item.CurSlide, column] <= row && row <= item.Slide[item.CurSlide, column + 1];
        static string Text(SongSettings item, int row) => row >= 0 && row < item.LyricsAndNotationsList.Items.Count ? item.LyricsAndNotationsList.Items[row].SubItems[2].Text : "?";
        static string Where(string label, SongSettings item) =>
            $"{label} page {item.CurSlide} of {item.TotalSlides} from '{Text(item, item.CurSlide >= 1 && item.CurSlide <= item.TotalSlides ? FirstRow(item) : -1)}'";
        try
        {
            Step("chordswitch go live");
            goLive.Invoke(form, [true]);
            if (!await Until(() => Gf.Show.Running && show.Visible, 10_000)) { Ok(false, "the show started within 10 s"); return; }
            await Settle(1500);
            form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
            await Settle(600);
            form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
            await Settle(800);
            form.MoveToSlide(Gf.PreviewItem, KeyDirection.NextOne); // (the preview on a page of its own: page 2)
            await Settle(600);
            Ok(Gf.LiveItem.CurSlide == 3 && Gf.OutputItem.CurSlide == 3 && Gf.PreviewItem.CurSlide == 2,
                $"the song is live on its third page and in the preview on its second ({Where("live", Gf.LiveItem)}; {Where("output", Gf.OutputItem)}; {Where("preview", Gf.PreviewItem)})");
            int column = Column(Gf.LiveItem), row = FirstRow(Gf.LiveItem), previewColumn = Column(Gf.PreviewItem), previewRow = FirstRow(Gf.PreviewItem);
            string line = Text(Gf.LiveItem, row);

            // The show's own switch (key N on a single-monitor show).
            var toggle = typeof(FrmLaunchShow).GetMethod("ToggleShowNotations", BindingFlags.Instance | BindingFlags.NonPublic)!;
            foreach (string way in new[] { "switched", "switched back" })
            {
                Step($"chordswitch show key {way}");
                int pages = Gf.LiveItem.TotalSlides;
                toggle.Invoke(show, null);
                await Settle(800);
                Ok(Holds(Gf.LiveItem, row, column) && (way == "switched" || Gf.LiveItem.CurSlide == 3),
                    $"show key, chords {way}: the show stays on '{line}' ({pages} -> {Where("live", Gf.LiveItem)}, toggled {Gf.Show.NotationsToggled})");
            }

            // The chord button of the format panel: the list's format, or the item's own.
            bool listFormat = Gf.OutputItem.UseDefaultFormat;
            string buttonName = listFormat ? "Def_Notations" : "Ind_Notations";
            var button = Field<ToolStripButton>(form, buttonName)!;
            var handler = typeof(FrmMain).GetMethod(listFormat ? "Def_Items_MouseUp" : "Ind_Items_MouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!;
            foreach (string way in new[] { "switched", "switched back" })
            {
                Step($"chordswitch {buttonName} {way}");
                int pages = Gf.OutputItem.TotalSlides;
                button.Checked = !button.Checked; // (CheckOnClick: the click checks it before MouseUp)
                handler.Invoke(form, [button, new MouseEventArgs(MouseButtons.Left, 1, 1, 1, 0)]);
                await Settle(1500);
                bool back = way == "switched back";
                Ok(Holds(Gf.OutputItem, row, column) && (!back || Gf.OutputItem.CurSlide == 3),
                    $"{buttonName}, chords {way}: the output stays on '{line}' ({pages} -> {Where("output", Gf.OutputItem)})");
                Ok(Holds(Gf.LiveItem, row, column) && Gf.LiveItem.CurSlide == Gf.OutputItem.CurSlide && Gf.LiveItem.TotalSlides == Gf.OutputItem.TotalSlides,
                    $"{buttonName}, chords {way}: the show stays on '{line}' with the output ({Where("live", Gf.LiveItem)})");
                Ok(Holds(Gf.PreviewItem, previewRow, previewColumn) && (!back || Gf.PreviewItem.CurSlide == 2),
                    $"{buttonName}, chords {way}: the preview stays on '{Text(Gf.PreviewItem, previewRow)}' ({Where("preview", Gf.PreviewItem)})");
            }
            Ok(Gf.Show.NotationsToggled == 0, "the show's switch is back as it was");
        }
        catch (Exception ex) { HarnessError("the chordswitch phase", ex); }
        finally
        {
            Step("chordswitch stop");
            if (Gf.Show.Running)
            {
                goLive.Invoke(form, [false]);
                await Until(() => !Gf.Show.Running, 10_000);
                await Settle(1000);
            }
            Ok(!Gf.Show.Running, "the show is stopped at the end of the phase");
        }
    }
}
