// The sharedlist phases (a067): both apps read and write the same list files (<working folder>\Admin\WorshipLists\Json
// and Admin\PraiseBooks\Json). Run with the WinForms harness's sharedlist phases, both apps on one copied working
// folder, in this order: WinForms "shareda", WPF "shareda", WinForms "sharedb", WPF "sharedb".
// shareda (here): the one-time move of the profile's own lists happened; the list "99.a067" that Axicultuss made and
// reordered opens in its order; then a row moved, two typed notices with the same title, a switched-off format and notes,
// saved; and a praise book "99.a067book" saved.
// sharedb (here): no second move after the restart; the list opens in the order Axicultuss saved, with the typed texts;
// the praise book opens with Axicultuss's titles and numbers; a save over a list changed elsewhere goes to "(WPF)".
// Results are [SHARED] PASS/FAIL lines.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private const string SharedList = "99.a067";
    private const string SharedBook = "99.a067book";

    private static async Task SharedListPhase(bool second)
    {
        Ctx(second ? "sharedb" : "shareda");
        void Check(bool pass, string what) => Log("SHARED", $"{(pass ? "PASS" : "FAIL")} {what}");
        var settings = _sp.GetRequiredService<ISettingsService>();
        string work = settings.Current.General.WorkingFolder;
        string lists = Path.Combine(work, "Admin", "WorshipLists", "Json");
        string listPath = Path.Combine(lists, SharedList + ".json");
        string profile = Environment.GetCommandLineArgs()[1];
        string own = Path.Combine(profile, "WorshipLists");
        string migrated = Path.Combine(own, "Migrated");
        string countsFile = Path.Combine(profile, "a067-move.txt");
        ServiceListDocument Read() => ServiceListDocument.ReadJson(File.ReadAllText(listPath));
        string Names(IEnumerable<string> names) => string.Join(" | ", names);

        // The one-time move: no list of the app's own folder left beside Migrated\, one receipt per moved file.
        string Move()
        {
            int ownLeft = Directory.Exists(own) ? Directory.GetFiles(own, "*.json").Length : -1;
            int moved = Directory.Exists(migrated) ? Directory.GetFiles(migrated, "*.json").Length : 0;
            int receipts = Directory.Exists(Path.Combine(migrated, ".receipts")) ? Directory.GetFiles(Path.Combine(migrated, ".receipts")).Length : 0;
            int wpfCopies = Directory.GetFiles(lists, "*(WPF)*.json").Length;
            return $"own left={ownLeft} moved={moved} receipts={receipts} (WPF) copies in the shared folder={wpfCopies} shared lists={Directory.GetFiles(lists, "*.json").Length}";
        }
        string move = Move();
        Log("SHARED", "move: " + move + "; (WPF) copies: " + Names(Directory.GetFiles(lists, "*(WPF)*.json").Select(Path.GetFileName)!));
        if (!second)
        {
            Check(!Directory.Exists(own) || Directory.GetFiles(own, "*.json").Length == 0, $"the profile's own lists moved out of {own}: {move}");
            File.WriteAllText(countsFile, move);
        }
        else
        {
            string before = File.Exists(countsFile) ? File.ReadAllText(countsFile) : "(none)";
            Check(move == before, $"no second move after the restart: before=[{before}] now=[{move}]");
        }

        if (!File.Exists(listPath)) { Check(false, $"{listPath} exists (the WinForms shareda phase makes it)"); return; }
        var file = Read();
        await _vm.LoadWorshipListAsync(SharedList);
        await Settle(800);
        Check(_vm.CurrentWorshipListName == SharedList && _vm.Queue.Select(i => i.Title).SequenceEqual(file.Items.Select(e => e.Title)),
            $"the list opens in the file's order: queue=[{Names(_vm.Queue.Select(i => i.Title))}] file=[{Names(file.Items.Select(e => e.Title))}]");
        Check(!File.Exists(Path.Combine(lists, SharedList + " (WPF).json")), "no copy of our own beside it");
        var store = _sp.GetRequiredService<IPraiseBookStore>();

        if (!second)
        {
            // Edits: the last row to the top, two typed notices with the same title after it, the format of a song
            // switched off, notes.
            _vm.Queue.Move(_vm.Queue.Count - 1, 0);
            _vm.SelectedItem = _vm.Queue[0];
            _vm.AddTextItem("공지\n첫 번째 공지 글");
            _vm.AddTextItem("공지\n두 번째 공지 글");
            int song = _vm.Queue.ToList().FindIndex(i => i.Kind == LiveItemKinds.Song);
            if (song >= 0) _vm.Queue[song] = _vm.Queue[song] with { FormatData = "47=40>", UseIndividualFormatting = false };
            _vm.SessionNotesEditor.SetNotes(SharedList, "a067 메모: 첫째 20분");
            bool saved = await _vm.SavePendingWorshipListChangesAsync();
            await Settle(800);
            var after = Read();
            var typed = after.Items.Where(e => e.Text != null).ToList();
            Check(saved && after.Items.Count == _vm.Queue.Count && after.Items[0].Title == _vm.Queue[0].Title,
                $"saved (saved={saved}): file=[{Names(after.Items.Select(e => $"{e.ItemId}:{e.Title}"))}]");
            Check(typed.Count == 2 && typed.All(e => e.Title == "공지") && typed[0].Text != typed[1].Text,
                $"two typed notices titled 공지 with their own texts: [{Names(typed.Select(e => $"{e.Title}={e.Text?.Replace("\n", "/")}"))}]");
            Check(song < 0 || after.Items.Any(e => e.DisabledFormatData == "47=40>"), $"the switched-off format is kept as disabledFormatData (song row {song})");
            Check(after.Notes == "a067 메모: 첫째 20분", $"the notes are in the file: '{after.Notes}'");

            // A praise book of the list's songs, numbered.
            var songs = _vm.Queue.Where(i => i.Kind == LiveItemKinds.Song).Take(3).ToList();
            var entries = songs.Select((s, n) => new PraiseBookIndexEntry(s.Title, 101 + n, s.Id.StartsWith("song:") && int.TryParse(s.Id[5..], out int id) ? id : 0)).ToList();
            await store.SaveAsync(SharedBook, entries);
            string bookPath = Path.Combine(work, "Admin", "PraiseBooks", "Json", SharedBook + ".json");
            Check(File.Exists(bookPath), $"the praise book is in the shared folder: {bookPath} ({entries.Count} songs: {Names(entries.Select(e => $"{e.Number} {e.Title}"))})");
            return;
        }

        // sharedb: what Axicultuss saved (it moved the last row to the top again).
        var typedRows = file.Items.Select((e, n) => (e, n)).Where(p => p.e.Text != null).ToList();
        Check(typedRows.Count == 2 && typedRows.All(p => _vm.Queue[p.n].Lyrics?.Replace("\r\n", "\n") == p.e.Text?.Replace("\r\n", "\n")),
            $"the typed notices show their own texts here: [{Names(typedRows.Select(p => $"{_vm.Queue[p.n].Title}={_vm.Queue[p.n].Lyrics?.Replace("\n", "/")}"))}]");
        var book = await store.LoadAsync(SharedBook);
        var bookFile = ServiceListDocument.ReadJson(File.ReadAllText(Path.Combine(work, "Admin", "PraiseBooks", "Json", SharedBook + ".json")));
        Check(book.Select(e => e.Title).SequenceEqual(bookFile.Items.Select(e => e.Title)) && book.Select(e => e.Number.ToString()).SequenceEqual(bookFile.Items.Select(e => e.FormatData)),
            $"the praise book Axicultuss saved opens with its titles and numbers: [{Names(book.Select(e => $"{e.Number} {e.Title}"))}] file=[{Names(bookFile.Items.Select(e => $"{e.FormatData} {e.Title}"))}]");

        // A list changed elsewhere after it was opened here is not saved over.
        (Read() with { Notes = "changed by the other app" }).Save(listPath);
        string changed = File.ReadAllText(listPath);
        _vm.SelectedItem = _vm.Queue[^1];
        _vm.AddTextItem("충돌 공지");
        bool savedOver = await _vm.SavePendingWorshipListChangesAsync();
        await Settle(800);
        Check(File.ReadAllText(listPath) == changed && _vm.CurrentWorshipListName == SharedList + " (WPF)" && _vm.StatusText.Contains(SharedList + " (WPF)"),
            $"a save over a list changed elsewhere goes to a copy (saved={savedOver}): current='{_vm.CurrentWorshipListName}' status='{_vm.StatusText}' file unchanged={File.ReadAllText(listPath) == changed}");
    }
}
