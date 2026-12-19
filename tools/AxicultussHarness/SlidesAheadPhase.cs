// The slidesahead phase (a092): the worship list's presentations are exported ahead while nothing is pressed. The decks of
// New-EditedDecks.ps1 (copied into this run's work folder, see CopyEditedDecks) in a list of their own (99.slidesahead).
// The app's timer is off for the whole run (Program.cs): with the copy's own list open it would open the real decks that
// list names, under D:\예배자료. Only this phase starts it, after its own list is open, and stops it again.
// Results are [SLIDESAHEAD] PASS/FAIL lines. No OS input, no show.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Harness;

internal static partial class Program
{
    private static void AheadCheck(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("SLIDESAHEAD", (pass ? "PASS " : "FAIL ") + what);
    }

    private static async Task SlidesAheadPhase(FrmMain form)
    {
        Stage("slidesahead");
        var timer = Field<Timer>(form, "_slidesAheadTimer")!;
        try
        {
            if (CopyEditedDecks(Gf.Paths.Root) is not { Count: > 0 } decks) return;
            const string name = "99.slidesahead";
            var list = Field<ListView>(form, "WorshipListItems")!;
            if (!await OpenOwnList(form, name, [.. decks.Select(d => new ServiceListEntry("P1", d.Path, "", ""))])
                || !list.Items.Cast<ListViewItem>().All(row => PathText.Within(DataUtil.Mid(row.SubItems[1].Text, 1), Gf.Paths.Root)))
            {
                AheadCheck(false, $"the list '{name}' of {decks.Count} copied decks is open (now '{Gf.OpenLists.WorshipList}', {list.Items.Count} row(s))");
                return;
            }
            string Prefix(string path)
            {
                string file = path;
                return Gf.PowerpointImagePrefix(new SongSettingsBase { Path = path, Title = Gf.GetDisplayNameOnly(ref file, UpdateByRef: false) }, Gf.PreviewSlideImages.Prefix);
            }
            bool Made(EditedDeck deck) => SlideImageManifest.TryMatch(Prefix(deck.Path), deck.Path, out int slides) && slides == deck.Slides;
            // The deck the preview shows is left alone; the others are to be made.
            var waiting = decks.Where(d => !SamePath(Gf.PreviewItem.Path, d.Path)).ToList();
            Log("SLIDESAHEAD", $"NOTE preview '{Gf.PreviewItem.Title}'; to be made: {string.Join(", ", waiting.Select(d => $"{d.Name} ({d.Slides})"))}; made already: {waiting.Count(Made)}");

            Step("slidesahead export");
            form.Activate();
            await Settle(500);
            AheadCheck(Form.ActiveForm == form, "the main window is the active one (else nothing is exported ahead; leave the PC alone and run again)");
            var clock = Stopwatch.StartNew();
            timer.Start();
            bool made = await Until(() => waiting.All(Made), 60_000);
            AheadCheck(made, $"nothing pressed: {waiting.Count(Made)} of {waiting.Count} decks have all their pictures after {clock.ElapsedMilliseconds} ms");
            await Settle(3000); // (some more turns: nothing is made twice, no deck stays open)
            timer.Stop();
            using (var open = Gf.PreviewPPT.prePowerPointApp.Presentations)
                AheadCheck(open.Count == 0, $"no presentation stays open in PowerPoint ({open.Count})");
            if (!made) return;

            foreach (var deck in waiting)
            {
                Step($"slidesahead pick {deck.Name}");
                DateTime[] Written(string prefix) => [.. Enumerable.Range(1, deck.Slides).Select(n => File.GetLastWriteTimeUtc(SlideImageManifest.ImagePath(prefix, n)))];
                var before = Written(Prefix(deck.Path));
                list.SelectedItems.Clear();
                ListViewItem row = list.Items[decks.IndexOf(deck)];
                clock.Restart();
                row.Selected = row.Focused = true;
                Call(form, "WorshipListIndexChanged");
                bool shown = await Until(() => SamePath(Gf.PreviewItem.Path, deck.Path) && Gf.PreviewItem.TotalSlides == deck.Slides, 30_000);
                long picked = clock.ElapsedMilliseconds;
                AheadCheck(shown && Gf.PreviewSlideImages.FullPath == Prefix(deck.Path) && Written(Prefix(deck.Path)).SequenceEqual(before),
                    $"{deck.Name}: picked, the preview has its {Gf.PreviewItem.TotalSlides} slides after {picked} ms from the pictures made ahead (none made again)");
            }
        }
        catch (Exception ex) { HarnessError("the slidesahead phase", ex); }
        finally { timer.Stop(); }
    }
}
