// The slidesahead phase (a093, as the one of tools\AxicultussHarness): the worship list's presentations are rendered ahead
// while nothing is pressed. The decks of New-EditedDecks.ps1 (copied into this run's work folder, see CopyEditedDecks) in a
// list of their own (99.slidesahead). The app's timer is off for the whole run (Program.cs): with the copy's own list open
// it would open the real decks that list names. Only this phase starts it, after its own list is open, and stops it again.
// Results are [SLIDESAHEAD] PASS/FAIL lines. No OS input, no show.
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf;

namespace Harness;

internal static partial class Program
{
    private static async Task SlidesAheadPhase()
    {
        Ctx("slidesahead");
        static void Check(bool pass, string what) => Log("SLIDESAHEAD", $"{(pass ? "PASS" : "FAIL")} {what}");
        try
        {
            if (CopyEditedDecks() is not { Count: > 1 } decks) return;
            const string name = "99.slidesahead";
            _vm.LoadQueue([.. decks.Select((d, i) => new LiveQueueItem($"ppt:slidesahead-{i + 1}", Path.GetFileNameWithoutExtension(d.Path), LiveItemKinds.PowerPoint) { ContentPath = d.Path })]);
            await _vm.SaveWorshipListAsync(name);
            var rows = _vm.Queue.ToList();
            if (!rows.Zip(decks).All(p => EditedSamePath(p.First.ContentPath, p.Second.Path)) || rows.Count != decks.Count)
            {
                Check(false, $"the list '{name}' holds only the {decks.Count} copied decks ({rows.Count} row(s))");
                return;
            }
            var store = new DirectoryInfo(Path.Combine(Path.GetDirectoryName(_work)!, "profile", "Cache", "PowerPoint"));
            string[] Stored() => store.Exists ? [.. store.GetFiles("*.slide").Select(f => f.Name)] : [];
            bool Shown(EditedDeck deck) => EditedSamePath(_vm.PowerPoint.LoadedContentPath, deck.Path) && _vm.PowerPoint.Thumbnails.Count == deck.Slides && !_vm.PowerPoint.IsLoading;
            async Task<long> Pick(int row)
            {
                var clock = Stopwatch.StartNew();
                _vm.SelectedItem = rows[row];
                while (!Shown(decks[row]) && clock.ElapsedMilliseconds < 60_000) await Idle(5);
                return Shown(decks[row]) ? clock.ElapsedMilliseconds : -1;
            }

            Ctx("slidesahead without");
            long cold = await Pick(0);
            Log("SLIDESAHEAD", $"NOTE {decks[0].Name} ({decks[0].Slides} slides) picked with nothing made ahead: {cold} ms");
            var before = Stored();
            int expected = decks.Skip(1).Sum(d => d.Slides);

            Ctx("slidesahead render");
            _main.Activate();
            await Settle(500);
            Check(_main.IsActive, "the main window is the active one (else nothing is rendered ahead; leave the PC alone and run again)");
            var made = Stopwatch.StartNew();
            _main.SlidesAheadTimer.Start();
            while (Stored().Except(before).Count() < expected && made.ElapsedMilliseconds < 60_000) await Idle(100);
            long took = made.ElapsedMilliseconds;
            await Settle(3000); // (some more turns: nothing is made twice)
            _main.SlidesAheadTimer.Stop();
            var after = Stored();
            Check(after.Except(before).Count() == expected, $"nothing pressed: {after.Except(before).Count()} of {expected} slides of the other {decks.Count - 1} decks are there after {took} ms");

            for (int row = 1; row < decks.Count; row++)
            {
                Ctx($"slidesahead pick {decks[row].Name}");
                long picked = await Pick(row);
                Check(picked >= 0 && Stored().Except(after).Count() == 0,
                    $"{decks[row].Name}: picked, the preview has its {_vm.PowerPoint.Thumbnails.Count} slides after {picked} ms (none rendered again)");
            }
        }
        catch (Exception ex) { Log("HARNESS-ERROR", "the slidesahead phase failed: " + ex); }
        finally { _main.SlidesAheadTimer.Stop(); }
    }
}
