// The editwindows phase (Gf refactoring, group 2): the find, song editor and info screen windows and the main window
// talk by direct calls and events, with no polling timer in between, so every effect is checked right after the call
// that causes it. In the copy only: a song of the worship list gets a new title and then another folder, each saved and
// put back, and an info screen file is saved unchanged. No OS input, no show.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private static async Task EditWindowsPhase(FrmMain form)
    {
        Stage("editwindows");
        void Ok(bool pass, string what)
        {
            if (!pass) _failed++;
            Log("EDITWIN", (pass ? "PASS " : "FAIL ") + what);
        }
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        object? Invoke(object owner, string name, Type[] types, params object?[] args) =>
            owner.GetType().GetMethod(name, Any, null, types, null)!.Invoke(owner, args);
        T? Open<T>() where T : Form => Application.OpenForms.OfType<T>().FirstOrDefault();
        var songs = Field<ListView>(form, "SongsList")!;
        var folders = Field<ComboBox>(form, "SongFolder")!;
        var worship = Field<ListView>(form, "WorshipListItems")!;

        // Find: opened once, brought back when asked again, and its search fills the main window's results at once.
        Step("editwindows:find");
        Invoke(form, "Find_Items", Type.EmptyTypes);
        var find = Open<FrmFind>();
        Ok(find != null, "Find opens the find window");
        if (find == null) return;
        Invoke(form, "Find_Items", Type.EmptyTypes);
        Ok(Application.OpenForms.OfType<FrmFind>().Count() == 1, "Find again keeps one find window (it is brought back)");
        string word = worship.Items.Cast<ListViewItem>().Select(i => i.Text).Concat(songs.Items.Cast<ListViewItem>().Select(i => i.Text))
            .SelectMany(t => t.Split(' ', StringSplitOptions.RemoveEmptyEntries)).FirstOrDefault(w => w.Length >= 2) ?? "";
        Field<TabControl>(find, "TabControl1")!.SelectedIndex = 0;
        Field<TextBox>(find, "txtName")!.Text = word;
        Invoke(find, "BtnOK_Click", [typeof(object), typeof(EventArgs)], null, EventArgs.Empty);
        string results = (string)typeof(FrmMain).GetProperty("SongSearchResultsFolder", Any)!.GetValue(null)!;
        Ok(folders.Text == results && songs.Items.Count > 0, $"the search for '{word}' shows {songs.Items.Count} song(s) in '{folders.Text}' right after OK");
        find.Close();
        await Settle(300);
        Ok(Open<FrmFind>() == null, "the find window closes");

        // The song editor: a song of the worship list, then a request for another song while it is open.
        Step("editwindows:editor");
        int SongId(ListViewItem item) => Regex.Match(item.SubItems.Count > 1 ? item.SubItems[1].Text : "", @"D(\d+)$") is { Success: true } m ? int.Parse(m.Groups[1].Value) : 0;
        // A list of one song made in the copy (an earlier phase may have left another list and search results open).
        if (!await ShowSongFolder(form, 2)) { Ok(false, "a songs folder with two songs or more"); return; }
        var first = songs.Items.Cast<ListViewItem>().First(i => SongId(i) > 0);
        if (!await OpenOwnList(form, "99.editwindows", [new ServiceListEntry(first.SubItems[1].Text, first.Text, "", "")])) { Ok(false, "the list 99.editwindows of one song is open"); return; }
        var row = worship.Items[0];
        int songId = SongId(row);
        string title = "";
        Invoke(form, "UseCorrectEditor", [typeof(string), typeof(string).MakeByRefType()], "D" + songId, title);
        var editor = Open<FrmEditItem>();
        Ok(editor != null && Field<int>(editor, "CurSongID") == songId, $"editing song {songId} opens the editor on it");
        if (editor == null) return;

        // A new title: the worship list row shows it (and the list is saved), then the old title again.
        var titleBox = Field<TextBox>(editor, "SongTitle")!;
        string original = titleBox.Text;
        int rowIndex = row.Index;
        string rowBefore = worship.Items[rowIndex].Text;
        string renamed = original + " (harness)";
        titleBox.Text = renamed;
        Invoke(editor, "SaveBtn_Click", Type.EmptyTypes);
        Ok(worship.Items[rowIndex].Text == renamed, $"after saving the title '{renamed}' the worship list row shows it (row: '{worship.Items[rowIndex].Text}')");
        string listFile = Directory.GetFiles(Gf.Paths.WorshipDir, Gf.OpenLists.WorshipList + ".*").FirstOrDefault() ?? "";
        Ok(listFile != "" && File.ReadAllText(listFile).Contains(renamed), $"the worship list file {Path.GetFileName(listFile)} has the new title");
        titleBox.Text = original;
        Invoke(editor, "SaveBtn_Click", Type.EmptyTypes);
        Ok(worship.Items[rowIndex].Text == original, $"after saving the old title the row shows '{original}' again (before the test: '{rowBefore}')");

        // Another folder: the main window's song list goes to it and selects the song; then back.
        var editorFolder = Field<ComboBox>(editor, "SongFolder")!;
        string folderBefore = editorFolder.Text;
        string? otherFolder = editorFolder.Items.Cast<object>().Select(o => o.ToString()!).FirstOrDefault(f => f != folderBefore && f != "");
        if (otherFolder == null) Log("EDITWIN", "NOTE no second folder: the folder change is not tried");
        else
        {
            editorFolder.Text = otherFolder;
            Invoke(editor, "SaveBtn_Click", Type.EmptyTypes);
            Ok(folders.Text == otherFolder && songs.SelectedItems.Cast<ListViewItem>().Any(i => SongId(i) == songId),
                $"after saving the song in '{otherFolder}' the main window shows that folder with the song selected (now '{folders.Text}')");
            editorFolder.Text = folderBefore;
            Invoke(editor, "SaveBtn_Click", Type.EmptyTypes);
            Ok(folders.Text == folderBefore && songs.SelectedItems.Cast<ListViewItem>().Any(i => SongId(i) == songId),
                $"after saving it back in '{folderBefore}' the main window shows that folder with the song selected");
        }
        // A request while the editor is open: another song of the list the main window shows now, then this song again.
        int otherId = worship.Items.Cast<ListViewItem>().Concat(songs.Items.Cast<ListViewItem>()).Select(SongId).FirstOrDefault(id => id > 0 && id != songId);
        if (otherId == 0) Log("EDITWIN", "NOTE no second song: the request while open is not tried");
        if (otherId > 0)
        {
            Invoke(form, "UseCorrectEditor", [typeof(string), typeof(string).MakeByRefType()], "D" + otherId, title);
            Ok(Application.OpenForms.OfType<FrmEditItem>().Count() == 1 && Field<int>(editor, "CurSongID") == otherId,
                $"editing song {otherId} while the editor is open loads it there at once");
            Invoke(form, "UseCorrectEditor", [typeof(string), typeof(string).MakeByRefType()], "D" + songId, title);
        }
        Ok(Field<int>(editor, "CurSongID") == songId, $"the editor is back on song {songId}");
        editor.Close();
        await Settle(300);
        Ok(Open<FrmEditItem>() == null, "the editor closes without asking (nothing unsaved)");

        // The info screen editor: two files made in the copy's info screen folder by the app's own writer; open one, ask
        // for the other while open, save unchanged: the main window's list selects it.
        Step("editwindows:infoscreen");
        string? infoFolder = Gf.InfoScreenGroups.Select(g => g.Path).FirstOrDefault(Directory.Exists);
        if (infoFolder == null || !Within(infoFolder, Gf.Paths.Root)) { Ok(false, $"the copy has an info screen folder in its root (found '{infoFolder}')"); return; }
        string[] files = [Path.Combine(infoFolder, "harness 1.esi"), Path.Combine(infoFolder, "harness 2.esi")];
        foreach (string file in files)
        {
            var item = new SongSettings();
            item.Initialise();
            item.Title = Path.GetFileNameWithoutExtension(file);
            item.CompleteLyrics = "harness line";
            Ok(Gf.SaveXMLInfoScreen(item, file, null, ReloadImageData: false, UseOriginalNotations: false) && File.Exists(file), $"made {file}");
        }
        Invoke(form, "BuildInfoScreenFolderList", Type.EmptyTypes);
        Invoke(form, "ShowInfoScreen", [typeof(string)], files[0]);
        var info = Open<FrmInfoScreen>();
        Ok(info != null && Field<string>(info, "CurFileName") == files[0], $"opening {Path.GetFileName(files[0])} opens the info screen editor on it");
        if (info == null) return;
        string last = files[^1];
        if (files.Length > 1)
        {
            Invoke(form, "ShowInfoScreen", [typeof(string)], last);
            Ok(Application.OpenForms.OfType<FrmInfoScreen>().Count() == 1 && Field<string>(info, "CurFileName") == last,
                $"opening {Path.GetFileName(last)} while it is open loads it there at once");
        }
        var infoList = Field<ListView>(form, "InfoScreenList")!;
        infoList.SelectedItems.Clear();
        Invoke(info, "SaveBtn_Click", [typeof(bool)], false);
        string shown = Path.GetFileNameWithoutExtension(last);
        Ok(infoList.SelectedItems.Cast<ListViewItem>().Any(i => i.Text == shown), $"after saving, the main window's info screen list selects '{shown}'");
        info.Close();
        await Settle(300);
        Ok(Open<FrmInfoScreen>() == null, "the info screen editor closes without asking");

        // The options window's Licence tab: OK keeps administrator 4's number in the settings and its name in the copy's
        // songs database (both were dropped before), then puts the old values back.
        Step("editwindows:licence");
        async Task SaveLicence(string name, string number)
        {
            using var options = new FrmOptions();
            options.Show();
            await Settle(300);
            Field<TextBox>(options, "AdminLic4")!.Text = name;
            Field<TextBox>(options, "AdminLicNo4")!.Text = number;
            Invoke(options, "BtnOK_Click", [typeof(object), typeof(EventArgs)], null, EventArgs.Empty);
            await Settle(300);
        }
        string name0 = Gf.LicenseAdministrators[4].Name, number0 = Gf.LicenseAdministrators[4].Number;
        await SaveLicence("Harness", "4321");
        Ok(Gf.LicenseAdministrators[4].DisplayText == "Harness" + Gf.Registration.LicenceNumberSymbol + "4321" && RegUtil.GetRegValue("config", "lic4_no", "") == "4321",
            $"after OK the licence line of administrator 4 is '{Gf.LicenseAdministrators[4].DisplayText}' and its number is in the settings");
        Gf.LoadLicAdminDetails();
        Ok(Gf.LicenseAdministrators[4].Name == "Harness", $"read again from the database, administrator 4 is '{Gf.LicenseAdministrators[4].Name}'");
        await SaveLicence(name0, number0);
        Gf.LoadLicAdminDetails();
        Ok(Gf.LicenseAdministrators[4].Name == name0 && Gf.LicenseAdministrators[4].Number == number0 && Open<FrmOptions>() == null,
            $"administrator 4 is back to '{name0}' / '{number0}' and the options window is closed");

        // a060: where the lyrics monitor's parts were (the options' Main Window and Monitors tabs, the alert window, the main
        // window's output area), the rest lies inside its container without overlapping; pictures for a person to look at.
        Step("editwindows:no lyrics monitor");
        string Overlaps(Control parent)
        {
            var boxes = parent.Controls.Cast<Control>().Where(c => c.Visible || !parent.Visible).ToList();
            var found = boxes.SelectMany((a, i) => boxes.Skip(i + 1).Where(b => a.Bounds.IntersectsWith(b.Bounds)).Select(b => $"{a.Name}/{b.Name}"))
                .Concat(boxes.Where(c => !parent.ClientRectangle.Contains(c.Bounds)).Select(c => $"{c.Name} {c.Bounds} outside {parent.ClientRectangle}"));
            return string.Join(", ", found);
        }
        using (var options = new FrmOptions())
        {
            options.Show();
            await Settle(300);
            var tabs = Field<TabControl>(options, "tabControl1")!;
            foreach (string page in new[] { "tabPageMainWindow", "tabPageMonitors" })
            {
                var tab = Field<TabPage>(options, page)!;
                tabs.SelectedTab = tab;
                await Settle(300);
                Picture(options, "options-" + page);
                string problems = Overlaps(tab);
                Ok(problems.Length == 0, $"the options' {tab.Text} tab: its groups lie inside it without overlapping ({string.Join(", ", tab.Controls.Cast<Control>().Select(c => $"{c.Name} {c.Bounds}"))}){(problems.Length > 0 ? ": " + problems : "")}");
            }
            options.Close();
        }
        using (var alert = new FrmShowAlert())
        {
            alert.Show();
            await Settle(300);
            Picture(alert, "alert");
            string problems = Overlaps(alert);
            var close = Field<Button>(alert, "BtnCancel")!;
            var parental = Field<GroupBox>(alert, "groupBox2")!;
            Ok(problems.Length == 0 && close.Top > parental.Bottom && alert.ClientSize.Height - close.Bottom < 40,
                $"the alert window: two alert groups and Close below them without a gap ({string.Join(", ", alert.Controls.Cast<Control>().Select(c => $"{c.Name} {c.Bounds}"))}, client {alert.ClientSize}){(problems.Length > 0 ? ": " + problems : "")}");
            alert.Close();
        }
        await Settle(300);
        var outputBottom = Field<Panel>(form, "panelOutputBottom")!;
        var holder = Field<Panel>(form, "OutputHolder")!;
        Picture(form, "output-area");
        int below = outputBottom.Height - holder.Bottom, above = holder.Top;
        Ok(outputBottom.Controls.Count == 2 && Math.Abs(below - above) <= holder.Height / 40 + 2,
            $"the output area holds the output picture only, centred top to bottom ({above} px above, {below} px below; {string.Join(", ", outputBottom.Controls.Cast<Control>().Select(c => c.Name))})");
        Ok(Open<FrmOptions>() == null && Open<FrmShowAlert>() == null, "the options and alert windows are closed again");
    }

    private static void ListFormatPhase()
    {
        void Check(bool pass, string what)
        {
            if (!pass) _failed++;
            Log("LISTFORMAT", (pass ? "PASS " : "FAIL ") + what);
        }
        // The list's default format (Gf refactoring 4b, ListDefaultFormat): what the new writer gives for the open list
        // against the header the old app wrote in the pristine copy (the app saves the list again at every start). It runs before every other phase, so no phase has changed the list yet.
        Step("listformat");
        string pristine = Gf.Paths.WorshipDir.Replace(@"\iso\", @"\iso.pristine\") + Gf.OpenLists.WorshipList + ".json";
        if (!File.Exists(pristine)) Log("LISTFORMAT", $"NOTE no pristine copy of the list at {pristine}: the list format is not compared");
        else
        {
            static System.Collections.Generic.Dictionary<string, string> Values(string format) => format.Split('>', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => part.Split('=', 2)).Where(kv => kv.Length == 2).GroupBy(kv => kv[0]).ToDictionary(g => g.Key, g => g.Last()[1]);
            var before = Values(ServiceListDocument.Read(File.ReadAllText(pristine)).FormatData ?? "");
            var now = Values(Gf.GetListFormat(""));
            // every value of the header: the default format (11-73), the praise book text styles and layout (4c: 101-180)
            string[] keys = [.. before.Keys.Union(now.Keys).OrderBy(k => int.TryParse(k, out int n) ? n : int.MaxValue)];
            string[] differ = [.. keys.Where(k => (before.GetValueOrDefault(k) ?? "") != (now.GetValueOrDefault(k) ?? "")).Select(k => $"{k}: '{before.GetValueOrDefault(k)}' -> '{now.GetValueOrDefault(k)}'")];
            Check(differ.Length == 0 && before.Count > 0, $"the list '{Gf.OpenLists.WorshipList}' default format written now is the one the old app wrote ({keys.Length} values; differing: {string.Join("; ", differ)})");
        }

        // The find options as loaded at start, against the copy's settings read by the rules the loader had before
        // FindOptions (Gf refactoring 4c).
        bool Flag(string key, int fallback) => DataUtil.ObjToInt(RegUtil.GetRegValue("options", key, fallback)) > 0;
        var find = Gf.Find;
        var findExpected = (Flag("FindItemInTitle", 1), Flag("FindItemInContents", 1), Flag("FindItemInSongNumber", 1), Flag("FindItemInBookRef", 1),
            Flag("FindItemInUserRef", 1), Flag("FindItemInLicAdmin", 1), Flag("FindItemInWriter", 1), Flag("FindItemInCopyright", 1), Flag("FindItemUseDates", 0));
        var findLoaded = (find.InTitle, find.InContents, find.InSongNumber, find.InBookRef, find.InUserRef, find.InLicAdmin, find.InWriter, find.InCopyright, find.UseDates);
        Check(findLoaded == findExpected && find.DateFrom <= find.DateTo, $"the find options as loaded {findLoaded} are what the copy's settings give {findExpected} (dates {find.DateFrom:yyyy-MM-dd} to {find.DateTo:yyyy-MM-dd})");

        // The monitor placement as loaded at start, against the copy's settings read by the old rules (Gf refactoring C).
        int Int(string section, string key, int fallback) => DataUtil.ObjToInt(RegUtil.GetRegValue(section, key, fallback));
        var mon = Gf.Monitors;
        int Clamp(int value, int low, int high, int fallback) => value < low || value > high ? fallback : value;
        int DualValue(string key, int fallback) => MonitorRegistrySettings.ReadDualMonitorValue(RegUtil.Settings, key, fallback);
        var monExpected = (RegUtil.GetRegValue("options", "OutputmonitorName", MonitorLayout.Auto),
            DualValue(RegUtil.Reg_DMAlwaysUse, 1) > 0, Int("monitors", "IsMonitorWide", 0) > 0, Clamp(DualValue(RegUtil.Reg_DMOption, 0), 0, 1, 0),
            Clamp(DualValue(RegUtil.Reg_DMOptionCusWidth, 1), 1, 9999, 100));
        var monLoaded = (mon.OutputName, mon.OutputUseSecondary, mon.Wide, mon.OutputOption, mon.OutputCustomWidth);
        Check(monLoaded == monExpected, $"the monitor placement as loaded {monLoaded} is what the copy's settings give {monExpected}");    }

    // A songs folder (not search results) with at least minSongs songs in the main window's songs list.
    private static async Task<bool> ShowSongFolder(FrmMain form, int minSongs)
    {
        var songs = Field<ListView>(form, "SongsList")!;
        var folders = Field<ComboBox>(form, "SongFolder")!;
        string results = (string)typeof(FrmMain).GetProperty("SongSearchResultsFolder", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        bool Enough() => folders.Text != results && songs.Items.Cast<ListViewItem>().Count(i => i.SubItems.Count > 1 && i.SubItems[1].Text.StartsWith('D')) >= minSongs;
        if (Enough()) return true;
        var implement = typeof(FrmMain).GetField("ImplementFolderChange", BindingFlags.Instance | BindingFlags.NonPublic)!;
        for (int i = 0; i < folders.Items.Count; i++)
        {
            if (folders.Items[i]?.ToString() == results) continue;
            implement.SetValue(form, true);
            folders.SelectedIndex = i;
            Call(form, "SongFolder_Change");
            await Settle(500);
            if (Enough()) return true;
        }
        return false;
    }

    // A worship list made in the copy (CheckIsolation: the root is in iso\work) for a phase, and opened.
    private static async Task<bool> OpenOwnList(FrmMain form, string name, IReadOnlyList<ServiceListEntry> rows)
    {
        var list = Field<ListView>(form, "WorshipListItems")!;
        new ServiceListDocument(ServiceListDocument.CurrentVersion, Gf.Registration.SystemId, Gf.GetListFormat(""), "", rows).Save(Gf.Paths.WorshipDir + name + ".json");
        Call(form, "PopulateWorshipList");
        Field<ComboBox>(form, "SessionList")!.SelectedItem = name;
        await Until(() => Gf.OpenLists.WorshipList == name && list.Items.Count == rows.Count, 15_000);
        await Settle(2000);
        return Gf.OpenLists.WorshipList == name && list.Items.Count == rows.Count;
    }
}