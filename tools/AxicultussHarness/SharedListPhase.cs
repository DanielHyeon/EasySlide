// The sharedlist phases (a067): both apps read and write the same list files (<working folder>\Admin\WorshipLists\Json
// and Admin\PraiseBooks\Json). With the WPF harness's sharedlist phases, both apps on one copied working folder, in
// this order: WinForms "shareda", WPF "shareda", WinForms "sharedb", WPF "sharedb".
// shareda (here): the list "99.a067" of three songs, its first row moved to the end and saved.
// sharedb (here): the list as Axicultus (WPF) saved it opens in its order with its notes; each typed notice (two with the
// same title) shows its own text; a save here keeps the typed texts and the switched-off format; the praise book
// Axicultus saved opens with its titles and numbers and keeps its fields when saved here.
// (The question before writing over a list changed elsewhere is a modal dialog, which ends a harness run: unit tests
// cover it.) Results are [SHARED] PASS/FAIL lines. No OS input.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;

namespace Harness;

internal static partial class Program
{
    private static async Task SharedListPhase(FrmMain form, bool second)
    {
        Stage(second ? "sharedb" : "shareda");
        void Ok(bool pass, string what)
        {
            if (!pass) _failed++;
            Log("SHARED", (pass ? "PASS " : "FAIL ") + what);
        }
        const string name = "99.a067", book = "99.a067book";
        var list = Field<ListView>(form, "WorshipListItems")!;
        string path = Gf.Paths.WorshipDir + name + ".json";
        ServiceListDocument Read() => ServiceListDocument.ReadJson(File.ReadAllText(path));
        string Names(IEnumerable<string> names) => string.Join(" | ", names);
        void MoveLastToTop()
        {
            var moved = (ListViewItem)list.Items[^1].Clone(); // the drag-move of FrmMain.WorshipList
            list.Items.RemoveAt(list.Items.Count - 1);
            list.Items.Insert(0, moved);
        }

        if (!second)
        {
            var songs = Field<ListView>(form, "SongsList")!;
            if (!await ShowSongFolder(form, 3)) { Ok(false, "a songs folder with three songs or more"); return; }
            var rows = songs.Items.Cast<ListViewItem>().Where(i => i.SubItems.Count > 1 && i.SubItems[1].Text.StartsWith('D'))
                .Select(i => new ServiceListEntry(i.SubItems[1].Text, i.Text, "", "")).DistinctBy(e => e.ItemId).Take(3).ToList();
            if (!await OpenOwnList(form, name, rows)) { Ok(false, $"the list '{name}' of three songs is open"); return; }
            var first = list.Items[0];
            list.Items.RemoveAt(0);
            list.Items.Add(first);
            Call(form, "SaveWorshipList");
            await Settle(500);
            var saved = Read();
            Ok(saved.Items.Select(e => e.ItemId).SequenceEqual(rows.Skip(1).Append(rows[0]).Select(e => e.ItemId)),
                $"the moved order is saved: [{Names(saved.Items.Select(e => $"{e.ItemId}:{e.Title}"))}]");
            return;
        }

        if (!File.Exists(path)) { Ok(false, $"{path} exists (the WPF shareda phase saved it)"); return; }
        var file = Read();
        Call(form, "PopulateWorshipList");
        Field<ComboBox>(form, "SessionList")!.SelectedItem = name;
        await Until(() => Gf.OpenLists.WorshipList == name && list.Items.Count == file.Items.Count, 15_000);
        await Settle(2000);
        var tags = list.Items.Cast<ListViewItem>().Select(i => i.Tag as ServiceListEntry).ToList();
        Ok(Gf.OpenLists.WorshipList == name && tags.Select(e => e?.ItemId + ":" + e?.Title).SequenceEqual(file.Items.Select(e => e.ItemId + ":" + e.Title)),
            $"the list Axicultus saved opens in its order: [{Names(list.Items.Cast<ListViewItem>().Select(i => i.Text))}] file=[{Names(file.Items.Select(e => $"{e.ItemId}:{e.Title}"))}]");
        string notes = (string)typeof(FrmMain).GetField("CurSessionNotes", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        string shownNotes = Field<Control>(form, "PreviewNotes")?.Text ?? "(no PreviewNotes)";
        Ok(notes == file.Notes && shownNotes == file.Notes, $"its notes: '{notes}', shown '{shownNotes}', file '{file.Notes}'");

        var typed = Enumerable.Range(0, list.Items.Count).Where(n => tags[n]?.Text != null).ToList();
        foreach (int n in typed)
        {
            list.SelectedItems.Clear();
            list.Items[n].Selected = true;
            Call(form, "WorshipListIndexChanged");
            await Settle(800);
            string text = tags[n]!.Text!.Replace("\r\n", "\n");
            string shown = (Gf.PreviewItem.CompleteLyrics ?? "").Replace("\r\n", "\n");
            string line = text.Split('\n').Last();
            Ok(shown.Contains(line), $"row {n + 1} '{list.Items[n].Text}' (id {list.Items[n].SubItems[1].Text}) shows its own text '{line}': preview '{Trim(shown, 60)}'");
        }
        Ok(typed.Count == 2, $"two typed rows ({typed.Count})");

        MoveLastToTop();
        Call(form, "SaveWorshipList");
        await Settle(500);
        var saved2 = Read();
        Ok(saved2.Items.Count == file.Items.Count && saved2.Items[0].ItemId == file.Items[^1].ItemId,
            $"the move here is saved: [{Names(saved2.Items.Select(e => $"{e.ItemId}:{e.Title}"))}]");
        Ok(saved2.Items.Where(e => e.Text != null).Select(e => e.Text).OrderBy(t => t).SequenceEqual(file.Items.Where(e => e.Text != null).Select(e => e.Text).OrderBy(t => t)),
            "the typed texts are kept by the save here");
        Ok(saved2.Items.Select(e => e.DisabledFormatData).Where(d => d != null).SequenceEqual(file.Items.Select(e => e.DisabledFormatData).Where(d => d != null))
            && file.Items.Any(e => e.DisabledFormatData != null), $"the switched-off format is kept: [{Names(saved2.Items.Select(e => e.DisabledFormatData ?? "-"))}]");
        Ok(saved2.Notes == file.Notes, $"the notes are kept: '{saved2.Notes}'");

        // The praise book Axicultus saved.
        string bookPath = Gf.Paths.PraiseBookDir + book + ".json";
        if (!File.Exists(bookPath)) { Ok(false, $"{bookPath} exists (the WPF shareda phase saved it)"); return; }
        var bookFile = ServiceListDocument.ReadJson(File.ReadAllText(bookPath));
        var items = Field<ListView>(form, "PraiseBookItems")!;
        Call(form, "PopulatePraiseBooksList");
        Field<ComboBox>(form, "PraiseBook")!.SelectedItem = book;
        await Until(() => Gf.OpenLists.PraiseBook == book && items.Items.Count == bookFile.Items.Count, 15_000);
        await Settle(1000);
        var shownBook = items.Items.Cast<ListViewItem>().Select(i => (Title: Gf.RemoveMusicSym(i.SubItems[2].Text).Trim(), Number: i.SubItems[5].Text)).ToList();
        Ok(shownBook.Select(b => b.Number).OrderBy(x => x).SequenceEqual(bookFile.Items.Select(e => e.FormatData).OrderBy(x => x))
            && shownBook.Select(b => b.Title).OrderBy(x => x).SequenceEqual(bookFile.Items.Select(e => e.Title).OrderBy(x => x)),
            $"the praise book Axicultus saved shows its titles and numbers: [{Names(shownBook.Select(b => $"{b.Number} {b.Title}"))}] file=[{Names(bookFile.Items.Select(e => $"{e.FormatData} {e.Title}"))}]");
        Call(form, "SavePraiseBook", true);
        await Settle(500);
        var bookSaved = ServiceListDocument.ReadJson(File.ReadAllText(bookPath));
        Ok(bookSaved.Items.Count == bookFile.Items.Count && bookSaved.Items.All(e => !e.Title.Contains("Error")),
            $"saved here: [{Names(bookSaved.Items.Select(e => $"{e.FormatData} {e.Title} ({e.Folder})"))}]");
        Log("SHARED", "praise book file after the save here: " + File.ReadAllText(bookPath).Replace("\r", "").Replace("\n", " "));
    }
}
