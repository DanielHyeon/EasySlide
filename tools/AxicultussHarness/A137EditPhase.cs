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
            if (command != "AddSongToWorshipList") Call(form, "SaveWorshipList");
        }
        async Task Edit(string command, int row, params object[] more)
        {
            await A134Select(form, row);
            Do(command, more);
        }
        string Ids() => string.Join("|", list.Items.Cast<ListViewItem>().Select(i => i.SubItems[1].Text));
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
    }
}
