// The a137 case for an edited list (A134_CASE=decks=6,change=1,listkeys=3): a row is live, another list is chosen and that list is
// edited by the app's own commands. What the output monitor shows is judged: the live row stays and its keys go on. Then the same
// edits in the live row's own list; the NOTE lines there are compared with a run of the code before. The two lists are painted as for
// listkeys=2, and rows 1 and 2 of the other one change places, so that its row 1 is not the live song. No OS input.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private static int[] A137Shot()
    {
        var area = Gf.OutputScreen.Bounds;
        using var shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
        return A134Read(shot, area);
    }

    private static async Task A137ListEdited(FrmMain form)
    {
        string folder = Path.Combine(Gf.Paths.Root, "a134");
        A135MakeDeck(Path.Combine(folder, "a134 deck 01.pptx"), Path.Combine(folder, "a135 clip.mp4"));
        var sessions = Field<ComboBox>(form, "SessionList")!;
        var list = Field<ListView>(form, "WorshipListItems")!;
        string[] files = [.. new[] { "", "b" }.Select(l => Path.Combine(Gf.Paths.Root, "Admin", "WorshipLists", "Json", A134List + l + ".json"))];
        byte[][] first = [.. files.Select(File.ReadAllBytes)];
        void Key(KeyDirection key) => form.MoveToSlide(Gf.OutputItem, key);
        string Rows() => $"output row {Gf.OutputItem.CurItemNo} [{Gf.OutputItem.Type}] '{Gf.OutputItem.Title}', live row {Gf.LiveItem.CurItemNo} [{Gf.LiveItem.Type}] '{Gf.LiveItem.Title}', start row {Gf.Show.StartPresAt}, marked {string.Join(",", list.Items.Cast<ListViewItem>().Where(i => i.SubItems[6].Text == "O").Select(i => i.Index + 1))} of {list.Items.Count}";
        // Both lists as they were at the start, nothing live, the row of the first list sent, then the list wanted.
        async Task Live(int row, string open)
        {
            if (Gf.Show.Running) { GoLiveMethod().Invoke(form, [false]); await Settle(4000); }
            foreach (string l in new[] { "b", "", "b", "" })
            {
                for (int i = 0; i < files.Length; i++) File.WriteAllBytes(files[i], first[i]);
                sessions.SelectedItem = A134List + l;
                await Settle(400);
            }
            await A134Select(form, row);
            Call(form, "PreviewItemToLive");
            await Settle(2000);
            foreach (string l in open.Split(',')) if (Gf.OpenLists.WorshipList != A134List + l) { sessions.SelectedItem = A134List + l; await Settle(1500); }
        }
        // The command, and the save that its button does after it.
        void Do(string command, params object[] more)
        {
            Call(form, command, more);
            if (!command.StartsWith("Add", StringComparison.Ordinal)) Call(form, "SaveWorshipList");
        }
        async Task Edit(string command, int row, params object[] more)
        {
            await A134Select(form, row);
            Do(command, more);
        }
        string Ids() => string.Join("|", list.Items.Cast<ListViewItem>().Select(i => i.SubItems[1].Text));
        if (A134Number("listkeys", 0) == 4) { await Lists(); return; }
        (string What, string Command, int Row, object[] More)[] edits =
        [
            ("row 3 moved down", "MoveSongDown", 2, []), ("row 4 moved up", "MoveSongUp", 3, []), ("row 8 removed", "RemoveWorshipListSong", 7, []),
            ("the row of the live number removed", "RemoveWorshipListSong", 4, []), ("row 1 removed", "RemoveWorshipListSong", 0, []), ("a song added after row 1", "AddSongToWorshipList", 0, ["10245"]),
        ];

        foreach (var (what, command, row, more) in edits)
        {
            Step("a137 edited: a deck, another list, " + what);
            await Live(4, "b");
            await A134Select(form, row);
            string ids = Ids();
            await A137See(what, "red", () => Do(command, more), whole: true);
            A137Check(Ids() != ids, "the list is edited; " + Rows());
            await A137See("then the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
            await A137See("then 'first'", "red", () => Key(KeyDirection.FirstOne));
            Log("A137", "NOTE " + Rows());
        }

        Step("a137 edited: a deck, another list and back, row 3 moved down");
        await Live(4, "b,");
        await A134Select(form, 2);
        await A137See("row 3 of its own list, opened again, moved down", "red", () => Do("MoveSongDown"), whole: true);
        await A137See("then the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
        Log("A137", "NOTE " + Rows());

        Step("a137 edited: a deck, its row number moved, then another list");
        await Live(4, "");
        await Edit("RemoveWorshipListSong", 2);
        sessions.SelectedItem = A134List + "b";
        await Settle(1500);
        await A137See("the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
        Log("A137", "NOTE " + Rows());

        foreach (var (row, other, what) in new[] { (0, 1, "a song"), (1, 0, "a Bible row") })
        {
            Step("a137 edited: a default format button, " + what);
            await Live(other, "b");
            int[] otherRow = A137Shot();
            await Live(row, "b");
            string title = Gf.LiveItem.Title;
            int[] before = A137Shot();
            Call(form, "ApplyDefaultData", false);
            await Settle(2500);
            int[] after = A137Shot();
            A137Check(Gf.LiveItem.Title == title && A134Alike(before, after) > 0.99, $"SEEN {what}, another list, a default format button: {A134Alike(before, after):0.000} of the picture is as before (the other row: {A134Alike(before, otherRow):0.000}); live '{title}' -> '{Gf.LiveItem.Title}'; {Rows()}");
            await Edit("MoveSongDown", 2);
            Key(KeyDirection.LastOne);
            await Settle(1500);
            A137Check(Gf.LiveItem.Title == title && Gf.OutputItem.Title == title, "the key 'last' stays in the live item: " + Rows());
            await Edit("RemoveWorshipListSong", row);
            await Settle(1500);
            A137Check(Gf.LiveItem.Title == title && Gf.OutputItem.Title == title, "the row of its number removed: " + Rows());
        }

        // The live row's own list: as before the change. NOTE lines, for the comparison.
        foreach (var (what, command, row, more) in edits)
        {
            Step("a137 edited: a deck, its own list, " + what);
            await Live(4, "");
            await Edit(command, row, more);
            await Settle(2500);
            Log("A137", $"SAME a deck, {what}: {A137Screen()} is seen; {Rows()}");
            Key(KeyDirection.LastOne);
            await Settle(2500);
            Log("A137", $"SAME then the key 'last': {A137Screen()} is seen; {A137Now()}; {Rows()}");
            form.ManualMoveToItem(Gf.OutputItem, KeyDirection.PrevOne);
            await Settle(2500);
            Log("A137", $"SAME then the previous item: {A137Screen()} is seen; {Rows()}");
        }
        foreach (int row in new[] { 0, 1 })
        {
            Step("a137 edited: its own list, row " + (row + 1));
            await Live(row, "");
            int[] before = A137Shot();
            Call(form, "ApplyDefaultData", false);
            await Settle(2500);
            Log("A137", $"SAME a default format button: {A134Alike(before, A137Shot()):0.00} of the picture is as before; {Rows()}");
            await Edit("RemoveWorshipListSong", row);
            await Settle(2500);
            Log("A137", $"SAME the live row removed: {A137Screen()} is seen; {Rows()}");
        }
        Step("a137 edited: nothing live");
        await Live(4, "");
        GoLiveMethod().Invoke(form, [false]);
        await Settle(4000);
        sessions.SelectedItem = A134List + "b";
        await Settle(1000);
        await Edit("MoveSongDown", 2);
        Log("A137", "SAME another list, row 3 moved down: " + Rows());
        await Edit("RemoveWorshipListSong", 4);
        Log("A137", "SAME row 5 removed: " + Rows());
        A137Check(!Gf.Show.Running && Gf.PowerpointList.Count == 0, $"after the stop {Gf.PowerpointList.Count} copies listed");

        // listkeys=4: a list that is emptied, a copied list, and files put in before the live row.
        async Task Lists()
        {
            var (a, b) = (ServiceListDocument.ReadJson(File.ReadAllText(files[0])), ServiceListDocument.ReadJson(File.ReadAllText(files[1])));
            byte[] Bytes(ServiceListDocument document) { document.Save(files[1]); return File.ReadAllBytes(files[1]); }
            var (firstA, firstB, deck) = (first[0], first[1], a.Items[4]);
            string file = Path.Combine(folder, "a134 other 03.pptx"), file2 = Path.Combine(folder, "a134 other 04.pptx");
            void Remove(params int[] rows)
            {
                list.SelectedItems.Clear();
                foreach (int r in rows) list.Items[r].Selected = true;
                Do("RemoveWorshipListSong", true);
            }
            void RemoveAll() => Remove([.. Enumerable.Range(0, list.Items.Count)]);
            void Item(KeyDirection to) => form.ManualMoveToItem(Gf.OutputItem, to);
            void On(string what, int row)
            {
                string marked = string.Join(",", list.Items.Cast<ListViewItem>().Where(i => i.SubItems[6].Text == "O").Select(i => i.Index + 1));
                A137Check(Gf.Show.Running && Gf.OutputItem.CurItemNo == row && marked == row.ToString() && list.Items[row - 1].SubItems[1].Text == Gf.LiveItem.Type + Gf.LiveItem.ItemID, $"{what}: row {row} wanted; {Rows()}");
            }

            // (first: no deck was sent from elsewhere yet, whose file would be opened with the list's)
            Step("a137 lists: the show has ended, another list, Go Live");
            async Task Again(string open, Action? more = null)
            {
                GoLiveMethod().Invoke(form, [false]);
                await Settle(4000);
                if (open != Gf.OpenLists.WorshipList) { sessions.SelectedItem = open; await Settle(1500); }
                more?.Invoke();
                GoLiveMethod().Invoke(form, [true]);
                await Settle(3000);
            }
            void Pane(string what, string title) => A137Check(Gf.Show.Running && Gf.OutputItem.Title == title && Gf.LiveItem.Title == title && Gf.LiveItem.Type == Gf.OutputItem.Type, $"{what}: '{title}' wanted on the pane and live; {Rows()}");
            await Live(4, "");
            await Again(A134List + "b");
            Pane("a deck", "a134 deck 01");
            await A137See("the show starts with the pane's deck", "red", () => { });
            await A137See("the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
            await A137See("the new list emptied", "magenta", RemoveAll, whole: true);
            first[1] = Bytes(b with { Items = [.. b.Items.Take(3)] });
            await Live(4, "");
            await Again(A134List + "b", () => { RemoveAll(); Do("AddSongToWorshipList", "10245"); }); // (a list of three rows: the pane keeps row 5's deck)
            Pane("the new list emptied and filled before", "a134 deck 01");
            await A137See("its key 'last'", "magenta", () => Key(KeyDirection.LastOne));
            first[1] = firstB;
            await Live(4, "");
            await Again(A134List);
            On("in its own list", 5);
            await A137See("its own list: the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
            await Live(0, "");
            string song = Gf.LiveItem.Title;
            await Again(A134List + "b");
            Pane("a song", song);
            Key(KeyDirection.LastOne);
            await Settle(1500);
            Pane("the key 'last'", song);

            Step("a137 lists: a deck, another list emptied at once");
            await Live(4, "b");
            await A137See("all rows removed", "red", RemoveAll, whole: true);
            A137Check(Gf.Show.Running && list.Items.Count == 0, "the show goes on, the list is empty; " + Rows());
            await A137See("the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
            await A137See("'next item' in the empty list", "magenta", () => Item(KeyDirection.NextOne), whole: true);
            await A137See("Black", "dark", () => form.LiveBlack(true));
            await A137See("Black off", "magenta", () => form.LiveBlack(false));
            await A137See("a song put in", "magenta", () => Do("AddSongToWorshipList", "10245"), whole: true);
            await A137See("the key 'first'", "red", () => Key(KeyDirection.FirstOne));
            Item(KeyDirection.NextOne);
            await Settle(2000);
            On("'next item'", 1);

            Step("a137 lists: a deck, the last row of another list, its own list again");
            first[1] = Bytes(b with { Items = [b.Items[1]] });
            await Live(4, "b");
            await A137See("the only row removed", "red", () => Remove(0), whole: true);
            sessions.SelectedItem = A134List;
            await Settle(1500);
            await A137See("its own list, row 1 moved down", "red", () => { list.SelectedItems.Clear(); list.Items[0].Selected = true; Do("MoveSongDown"); }, whole: true);
            On("the mark is back", 5);
            await A137See("the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
            RemoveAll();
            await Settle(3000);
            A137Check(!Gf.Show.Running, "its own list emptied: the show stops; " + Rows());
            first[1] = firstB;

            Step("a137 lists: its own list emptied");
            await Live(4, "");
            RemoveAll();
            await Settle(3000);
            A137Check(!Gf.Show.Running, "SAME at once: the show stops; " + Rows());
            await Live(4, "");
            for (int r = list.Items.Count - 1; r >= 0; r--) if (r != 4) Remove(r);
            await A137See("only the live row is left", "red", () => { });
            On("SAME only the live row is left", 1);
            Remove(0);
            await Settle(3000);
            A137Check(!Gf.Show.Running, "SAME the last one removed: the show stops; " + Rows());

            foreach (string praise in new[] { "", "praise book " })
            {
                Step($"a137 lists: a {praise}song that is not from the list, the open list emptied");
                await Live(4, "");
                if (praise == "")
                {
                    await A134Select(form, 0);
                    (Gf.PreviewItem.CurItemNo, Gf.PreviewItem.Source) = (0, ItemSource.SongsList);
                }
                else
                {
                    var book = Field<ListView>(form, "PraiseBookItems")!;
                    _ = book.Handle; // (its tab was not shown yet: no row can be selected)
                    book.Items.Clear();
                    for (int i = 0; i < 5; i++) book.Items.Add(new ListViewItem(["song", "", "song", list.Items[0].SubItems[1].Text, "", ""]));
                    book.Items[3].Selected = true;
                    Call(form, "PraiseBookListIndexChanged");
                }
                string title = Gf.PreviewItem.Title;
                Call(form, "PreviewItemToLive");
                await Settle(2500);
                int[] before = A137Shot();
                void Same(string what) => A137Check(Gf.Show.Running && Gf.LiveItem.Title == title && Gf.OutputItem.Title == title && A134Alike(before, A137Shot()) > 0.99, $"SEEN {what}: {A134Alike(before, A137Shot()):0.000} of the picture is as before; {Rows()}");
                A137Check(Gf.PreviewItem.Source != ItemSource.WorshipList && Gf.LiveItem.Type == "D", $"'{title}' is sent from {Gf.OutputItem.Source}; {Rows()}");
                var icons = new HashSet<int>();
                for (int i = 0; i < 12; i++) { icons.UnionWith(list.Items.Cast<ListViewItem>().Select(r => r.ImageIndex)); await Settle(150); }
                A137Check(!icons.Any(i => i is 1 or 3 or 5 or 7 or 9 or 11 or 29), $"no row of the list blinks as live (icons {string.Join(",", icons.Order())})");
                Remove(3);
                await Settle(2000);
                Same("row 4 removed");
                RemoveAll();
                await Settle(2500);
                Same("all rows removed");
                Key(KeyDirection.LastOne);
                await Settle(1500);
                A137Check(Gf.LiveItem.Title == title && Gf.LiveItem.CurSlide == Gf.LiveItem.TotalSlides, "the key 'last': " + Rows());
            }

            Step("a137 lists: its own list cleared by the menu, then used again");
            await Live(4, "");
            await A137See("cleared", "red", () => { list.Items.Clear(); Call(form, "WorshipListIndexChanged"); }, whole: true); // (the menu's own steps; it asks first)
            await A137See("three songs put in", "red", () => { for (int i = 0; i < 3; i++) Do("AddSongToWorshipList", "10245"); }, whole: true);
            await A137See("row 1 moved down", "red", () => { list.SelectedItems.Clear(); list.Items[0].Selected = true; Do("MoveSongDown"); }, whole: true);
            await A137See("row 1 moved down again", "red", () => { list.SelectedItems.Clear(); list.Items[0].Selected = true; Do("MoveSongDown"); }, whole: true);
            await A137See("row 2 removed", "red", () => Remove(1), whole: true);
            await A137See("row 1 removed", "red", () => Remove(0), whole: true);

            Step("a137 lists: a copy of the live row's list");
            first[1] = firstA;
            await Live(4, "b");
            await A137See("row 1 moved down", "red", () => { list.SelectedItems.Clear(); list.Items[0].Selected = true; Do("MoveSongDown"); }, whole: true);
            await A137See("the same deck in the same row removed", "red", () => Remove(4), whole: true);
            await A137See("the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
            await A137See("all rows removed", "magenta", RemoveAll, whole: true);
            first[0] = first[1] = Bytes(a with { Items = [deck] });
            await Live(0, "b");
            await A137See("a copy of one row, emptied", "red", () => Remove(0), whole: true);
            await A137See("the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
            (first[0], first[1]) = (firstA, firstB);

            string listFile = Path.Combine(folder, "a137 insert.json"), clip = Path.Combine(folder, "a135 clip.mp4");
            (b with { Items = [b.Items[0], b.Items[1]] }).Save(listFile);
            foreach (var (what, path, count) in new[] { ("a deck", file, 1), ("a clip", clip, 1), ("a list file", listFile, 2) })
            {
                Step($"a137 lists: {what} put in before the live row");
                await Live(4, "");
                await A137See("put in at row 1", "red", () => Do("AddExternalFileToWorshipList", path, 0), whole: true);
                On("the live row's number", 5 + count);
                int loads = Gf.PowerPointRuns.LiveLoadSerial;
                await A137See("the first key after it", "magenta", () => Key(KeyDirection.LastOne));
                A137Check(Gf.PowerPointRuns.LiveLoadSerial == loads, $"the live item is not loaded again for it ({Gf.PowerPointRuns.LiveLoadSerial - loads} loads); " + Rows());
                Item(KeyDirection.PrevOne);
                await Settle(2000);
                On("'previous item'", 4 + count);
                await Live(4, "");
                Do("AddExternalFileToWorshipList", path, 0);
                Item(KeyDirection.NextOne);
                await Settle(2000);
                On("'next item'", 6 + count);
            }

            foreach (int row in new[] { 4, 1, 0 })
                foreach (var (what, edit) in new (string, Action)[] { ("a song put in after row 1", () => { list.SelectedItems.Clear(); list.Items[0].Selected = true; Do("AddSongToWorshipList", "10245"); }), ("a row before it removed", () => Remove(0)), ("moved up", () => { list.SelectedItems.Clear(); list.Items[row].Selected = true; Do("MoveSongUp"); }) })
                {
                    if (row == 0 && what != "a song put in after row 1") continue;
                    Step($"a137 lists: row {row + 1} live, {what}, the first key");
                    await Live(row, "");
                    string title = Gf.LiveItem.Title;
                    edit();
                    await Settle(500);
                    int loads = Gf.PowerPointRuns.LiveLoadSerial;
                    Key(KeyDirection.LastOne);
                    await Settle(1500);
                    A137Check(Gf.PowerPointRuns.LiveLoadSerial == loads && Gf.LiveItem.CurItemNo == Gf.OutputItem.CurItemNo && Gf.LiveItem.Title == title && Gf.OutputItem.Title == title && Gf.LiveItem.CurSlide == Gf.LiveItem.TotalSlides,
                        $"the live item is on its last slide and was not loaded again ({Gf.PowerPointRuns.LiveLoadSerial - loads} loads); {A137Screen()} is seen; {Rows()}");
                }

            Step("a137 lists: a gap item of another list, that list emptied");
            var gap = Gf.Flow.GapItemOption;
            Gf.Flow.GapItemOption = GapType.Default;
            await Live(4, "b");
            Gf.Show.StartPresAt = 2; // (as if rows 1 and 2 changed by themselves: the gap is then row 2's; with no such row it is before row 1 and has no number)
            form.GotoNextNonRotateItem(Gf.OutputItem);
            await Settle(2000);
            A137Check(Gf.OutputItem.Type == "G" && Gf.OutputItem.CurItemNo == 2, "a gap item is live; " + Rows());
            RemoveAll();
            await Settle(3000);
            A137Check(!Gf.Show.Running, "the list whose gap was live is emptied: the show stops; " + Rows());
            Gf.Flow.GapItemOption = gap;

            // The user's rule (2026-12-28): with an item from elsewhere live and another list open, "previous item" sends row 1, as "next item" does.
            foreach (var to in new[] { KeyDirection.PrevOne, KeyDirection.NextOne })
            {
                string what = to == KeyDirection.PrevOne ? "'previous item'" : "'next item'";
                Step("a137 lists: an item from elsewhere, another list, " + what);
                await Live(4, "");
                await A134Select(form, 0);
                (Gf.PreviewItem.CurItemNo, Gf.PreviewItem.Source) = (0, ItemSource.SongsList);
                Call(form, "PreviewItemToLive");
                await Settle(2000);
                sessions.SelectedItem = A134List + "b";
                await Settle(1500);
                int[] sent = A137Shot();
                Item(to);
                await Settle(2000);
                int[] row1 = A137Shot();
                On(what, 1);
                A137Check(A134Alike(sent, row1) < 0.99, $"SEEN the audience's picture has changed ({A134Alike(sent, row1):0.000} alike)");
                Key(KeyDirection.LastOne);
                await Settle(2000);
                On("then the key 'last'", 1);
                A137Check(Gf.LiveItem.TotalSlides > 1 && Gf.LiveItem.CurSlide == Gf.LiveItem.TotalSlides && Gf.OutputItem.CurSlide == Gf.LiveItem.CurSlide && A134Alike(row1, A137Shot()) < 0.9999, $"SEEN it moves that row's slide ({A137Now()}; {A134Alike(row1, A137Shot()):0.0000} alike)");
            }

            Step("a137 lists: files put in at the live row's place, the first removed");
            foreach (string[] more in new string[][] { [file], [file, file2] })
            {
                await Live(4, "");
                await A137See("the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
                for (int i = 0; i < more.Length; i++) Do("AddExternalFileToWorshipList", more[i], 4 + i);
                await A137See($"{more.Length} put in, the first removed", "magenta", () => Remove(4), whole: true);
                On("the live row's number", 4 + more.Length);
            }

            Step("a137 lists: its own list opened again, a row less before the live one");
            first[1] = firstB;
            await Live(4, "b");
            (a with { Items = [.. a.Items.Skip(1)] }).Save(files[0]);
            sessions.SelectedItem = A134List;
            await Settle(1500);
            await A137See("row 7 moved up", "red", () => { list.SelectedItems.Clear(); list.Items[6].Selected = true; Do("MoveSongUp"); }, whole: true);
            await A137See("the key 'last'", "magenta", () => Key(KeyDirection.LastOne));
            Log("A137", "NOTE " + Rows());
            await A137See("the live deck's row (4) removed", "magenta", () => Remove(3), whole: true);
            Log("A137", "NOTE " + Rows());
            Item(KeyDirection.NextOne);
            await Settle(2000);
            On("'next item'", 1);
            GoLiveMethod().Invoke(form, [false]);
            await Settle(4000);
            A137Check(!Gf.Show.Running && Gf.PowerpointList.Count == 0, $"after the stop {Gf.PowerpointList.Count} copies listed");
            // (told to quit while the preview holds it, it closes the next show's copy some seconds later: seen in the step above in 4 of 5 runs)
            A137Check(Gf.LivePP.prePowerPointApp != null, "PowerPoint was not told to quit at the show's end");
        }
    }
}
