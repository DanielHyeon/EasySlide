#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Axicultus.Module;
using Axicultus.Util;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a137: the show window loads the live item again when the camera is switched off and when a default format button is
/// pressed. The list open then can be another one, whose row of the live item's number is another item, or is not there.</summary>
[Collection("Image rendering globals")]
public sealed class LiveItemOfAnotherListTests
{
    private const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private const string ItemFormat = "21=0>", RowFormat = "21=1>";

    [Theory]
    [InlineData("ReloadLiveItem", "other.txt", 5, ItemFormat)] // another list: its row 1 is another item
    [InlineData("ReloadLiveItem", "own.txt", 0, ItemFormat)] // the new list has no such row (its rows' last ids are still there)
    [InlineData("ReloadLiveItem", "own.txt", 5, RowFormat)] // the item's own list: from the row, with the format changed there
    [InlineData("Remote_SongChanged", "other.txt", 5, ItemFormat)]
    [InlineData("Remote_SongChanged", "own.txt", 0, ItemFormat)]
    [InlineData("Remote_SongChanged", "own.txt", 5, RowFormat)]
    [InlineData("Remote_SlideChanged", "other.txt", 5, ItemFormat)] // the show window is on another row than the output
    [InlineData("Remote_SlideChanged", "own.txt", 5, RowFormat)]
    public void TheItemThatWasSentIsLoadedAgain(string method, string rowFile, int rows, string format) => MonitorPresentationTests.RunOnSta(() =>
    {
        string folder = Directory.CreateTempSubdirectory("a137").FullName;
        string File1(string name) => Path.Combine(folder, name);
        foreach (string name in new[] { "own.txt", "other.txt" }) File.WriteAllText(File1(name), name);
        var row = Gf.WorshipSongs[1];
        var (total, id, rowFormat, title, dual, start, adHoc, shown) = (Gf.TotalWorshipListItems, row.IdString, row.FormatString, row.Title, Gf.OutputScreen.Dual, Gf.Show.StartPresAt, Gf.Show.AdHocItemPresent, Gf.Show.SongChangeShown);
        var names = (Gf.Show.OutputList, Gf.OpenLists.WorshipList);
        try
        {
            Gf.InitializeVerseHeadings();
            (Gf.Show.OutputList, Gf.OpenLists.WorshipList) = ("Sunday", "Sunday");
            (Gf.TotalWorshipListItems, Gf.OutputScreen.Dual, Gf.Show.AdHocItemPresent) = (rows, true, false);
            (row.IdString, row.FormatString, row.Title) = ("T" + File1(rowFile), RowFormat, rowFile);
            foreach (var item in new[] { Gf.OutputItem, Gf.LiveItem })
            {
                item.Initialise();
                (item.Type, item.CurItemNo, item.CurSlide) = ("T", 1, 1);
            }
            if (method == "Remote_SlideChanged") Gf.LiveItem.CurItemNo = 2;
            // (sent while the camera was on: the show window still has the item before)
            Gf.LiveItem.ItemID = "stale";
            (Gf.OutputItem.ItemID, Gf.OutputItem.Format.FormatString) = (File1("own.txt"), ItemFormat);
            using var show = new FrmLaunchShow();

            // (its drawing at the end needs a window that is shown)
            var drawing = Record.Exception(() => typeof(FrmLaunchShow).GetMethod(method, any)!.Invoke(show, method switch { "ReloadLiveItem" => null, "Remote_SlideChanged" => [0], _ => [false] }));

            Assert.True(Gf.LiveItem.ItemID == File1("own.txt"), Gf.LiveItem.ItemID + " " + drawing);
            Assert.Equal(format, Gf.LiveItem.Format.FormatString);
        }
        finally
        {
            (Gf.TotalWorshipListItems, Gf.OutputScreen.Dual, Gf.Show.StartPresAt, Gf.Show.AdHocItemPresent, Gf.Show.SongChangeShown) = (total, dual, start, adHoc, shown);
            (row.IdString, row.FormatString, row.Title) = (id, rowFormat, title);
            (Gf.Show.OutputList, Gf.OpenLists.WorshipList) = names;
            Gf.LiveItem.Initialise();
            Gf.OutputItem.Initialise();
            Directory.Delete(folder, true);
        }
    });

    /// <summary>"Previous item" on the audience's screen. An item from elsewhere is live (adHoc) or a row or gap of the open list.</summary>
    [Theory]
    [InlineData(true, 0, 3, "T", 1, false)] // another list was opened: its row 1, as "next item" (the user's rule)
    [InlineData(true, 2, 3, "T", 2, false)] // the same list: the row sent before it
    [InlineData(true, 0, 0, "T", 0, true)] // an empty list has no row 1: the item stays
    [InlineData(false, 3, 3, "T", 2, false)]
    [InlineData(false, 1, 3, "T", 1, false)]
    [InlineData(false, 2, 3, "G", 2, false)] // the gap after row 2
    public void ThePreviousItemOfTheShow(bool adHoc, int start, int rows, string type, int wanted, bool stays) => MonitorPresentationTests.RunOnSta(() =>
    {
        string folder = Directory.CreateTempSubdirectory("a137").FullName;
        var before = (Gf.TotalWorshipListItems, Gf.OutputScreen.Dual, Gf.Show.StartPresAt, Gf.Show.LaunchStartPresAt, Gf.Show.AdHocItemPresent);
        var songs = Enumerable.Range(0, 4).Select(i => (Row: Gf.WorshipSongs[i], Gf.WorshipSongs[i].IdString, Gf.WorshipSongs[i].FormatString, Gf.WorshipSongs[i].Title)).ToList();
        try
        {
            Gf.InitializeVerseHeadings();
            for (int i = 0; i < 4; i++)
            {
                string file = Path.Combine(folder, i + ".txt");
                File.WriteAllText(file, "row " + i);
                (songs[i].Row.IdString, songs[i].Row.FormatString, songs[i].Row.Title) = ("T" + file, RowFormat, "row " + i);
            }
            (Gf.TotalWorshipListItems, Gf.OutputScreen.Dual, Gf.Show.StartPresAt, Gf.Show.LaunchStartPresAt, Gf.Show.AdHocItemPresent) = (rows, true, start, start, adHoc);
            Gf.LiveItem.Initialise();
            (Gf.LiveItem.Type, Gf.LiveItem.CurItemNo) = (type, adHoc ? 0 : start);
            using var show = new FrmLaunchShow();

            // (its drawing at the end needs a window that is shown)
            var drawing = Record.Exception(() => typeof(FrmLaunchShow).GetMethod("MoveToLiveItem", any, [typeof(SongSettings), typeof(KeyDirection)])!.Invoke(show, [Gf.LiveItem, KeyDirection.PrevOne]));

            Assert.True(Gf.LiveItem.ItemID == Path.Combine(folder, wanted + ".txt"), Gf.LiveItem.ItemID + " " + drawing);
            Assert.Equal((wanted, stays), (Gf.LiveItem.CurItemNo, Gf.Show.AdHocItemPresent));
        }
        finally
        {
            (Gf.TotalWorshipListItems, Gf.OutputScreen.Dual, Gf.Show.StartPresAt, Gf.Show.LaunchStartPresAt, Gf.Show.AdHocItemPresent) = before;
            foreach (var s in songs) (s.Row.IdString, s.Row.FormatString, s.Row.Title) = (s.IdString, s.FormatString, s.Title);
            Gf.LiveItem.Initialise();
            Directory.Delete(folder, true);
        }
    });

    [Theory]
    [InlineData("Sunday", 2, "Pdeck", true)]
    [InlineData("Sunday", 2, "Pother", false)]
    [InlineData("Sunday", 2, "Tdeck", false)]
    [InlineData("Sunday", 0, "Pdeck", false)] // not from the list
    [InlineData("Sunday", 4, "Pdeck", false)] // past the end: no row is asked for
    [InlineData("a copy", 2, "Pdeck", false)] // the same deck in the same row of another list
    public void TheRowOfTheOpenListIsTheItem(string open, int number, string rowId, bool wanted)
    {
        var names = (Gf.Show.OutputList, Gf.OpenLists.WorshipList);
        var item = new SongSettings { CurItemNo = number, Type = "P", ItemID = "deck" };
        using var lines = item.LyricsAndNotationsList;
        try
        {
            (Gf.Show.OutputList, Gf.OpenLists.WorshipList) = ("Sunday", open);
            Assert.Equal(wanted, Gf.IsRowOfOpenList(item, 3, row => row == 2 ? rowId : throw new ArgumentOutOfRangeException(nameof(row))));
        }
        finally { (Gf.Show.OutputList, Gf.OpenLists.WorshipList) = names; }
    }

    /// <summary>What an edit of the open list does to the show, with the item sent from row 2 of "Sunday" (or not from a list).</summary>
    [Theory]
    [InlineData("Sunday", ItemSource.WorshipList, "", 0, true, "")] // its own list is emptied: the show stops
    [InlineData("another", ItemSource.WorshipList, "", 0, false, "")] // another list is: it goes on
    [InlineData("Sunday", ItemSource.SongsList, "", 3, false, "")] // (and "next item" starts at row 1 of what is put in then)
    [InlineData("Sunday", ItemSource.PraiseBook, "", 0, false, "")] // (its number is its row in the book)
    [InlineData("Sunday", ItemSource.WorshipList, "x,own,x", 0, false, "2")] // its own list opened again: the mark comes back
    [InlineData("another", ItemSource.WorshipList, "x,own,x", 0, false, "")] // a copy of it
    [InlineData("Sunday", ItemSource.WorshipList, "x,x,x", 3, false, "")] // cleared by the menu and filled again
    public void AnEditOfTheOpenList(string open, ItemSource source, string rows, int start, bool stops, string marked) => MonitorPresentationTests.RunOnSta(() =>
    {
        var before = (Gf.Show.OutputList, Gf.OpenLists.WorshipList, Gf.Show.StartPresAt, Gf.Show.AdHocItemPresent, Gf.Show.PowerPointShowMayBeUp, Gf.TotalWorshipListItems);
        using var list = new ListView();
        foreach (string row in rows.Split(',', StringSplitOptions.RemoveEmptyEntries)) list.Items.Add(new ListViewItem([row, "T" + row, "", "", "", "", "", ""]));
        // (the main form cannot be made in a test: one without its constructor)
        var form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));
        GC.SuppressFinalize(form);
        typeof(FrmMain).GetField("WorshipListItems", any)!.SetValue(form, list);
        try
        {
            Gf.OutputItem.Initialise();
            Gf.OpenLists.WorshipList = "Sunday";
            typeof(FrmMain).GetMethod("SetOutputRow", any)!.Invoke(null, [source == ItemSource.SongsList ? 0 : 2, source]);
            (Gf.OutputItem.Type, Gf.OutputItem.ItemID) = ("T", "own");
            (Gf.OpenLists.WorshipList, Gf.Show.StartPresAt, Gf.Show.Running) = (open, start, true);

            var stopping = Record.Exception(() => typeof(FrmMain).GetMethod("UpdateOutputCurItemNo", any)!.Invoke(form, [false]));

            // (such a form has no Go Live button to switch off)
            Assert.True(stops == (stopping?.ToString().Contains("GoLive", StringComparison.Ordinal) ?? false), stopping?.ToString() ?? "it does not stop");
            Assert.Equal(marked, string.Join(",", list.Items.Cast<ListViewItem>().Where(i => i.SubItems[6].Text == "O").Select(i => i.Index + 1)));
            if (!stops) Assert.Equal((marked == "" ? 0 : 2, source == ItemSource.SongsList ? 0 : 2), (Gf.Show.StartPresAt, Gf.OutputItem.CurItemNo));
        }
        finally
        {
            Gf.Show.Running = false;
            (Gf.Show.OutputList, Gf.OpenLists.WorshipList, Gf.Show.StartPresAt, Gf.Show.AdHocItemPresent, Gf.Show.PowerPointShowMayBeUp, Gf.TotalWorshipListItems) = before;
            Gf.OutputItem.Initialise();
        }
    });

    /// <summary>A row put in before the live one, or taken away: the show window's number goes with the output's, when both have the same
    /// item. With two numbers the next slide key loads the live item again.</summary>
    [Theory]
    [InlineData(2, 3)]
    [InlineData(7, 7)] // the show window has another item: its number stays
    public void TheShowWindowsRowMovesWithTheOutputs(int live, int wanted) => WithAList("x,x,own,x", (form, list) =>
    {
        list.Items[2].SubItems[6].Text = "O";
        Gf.LiveItem.CurItemNo = Gf.Show.MediaRow = live;
        typeof(FrmMain).GetMethod("UpdateOutputCurItemNo", any)!.Invoke(form, [false]);
        Assert.Equal((3, 3, wanted, wanted), (Gf.Show.StartPresAt, Gf.OutputItem.CurItemNo, Gf.LiveItem.CurItemNo, Gf.Show.MediaRow)); // (a clip that plays on keeps its place at a second send: a141)
    });

    /// <summary>What is sent tells the start row, but an item from elsewhere keeps the last one.</summary>
    [Fact]
    public void TheSentRowIsTheStartRow() => WithAList("", (_, _) =>
    {
        Assert.Equal((2, 2, "Sunday"), (Gf.Show.StartPresAt, Gf.OutputItem.CurItemNo, Gf.Show.OutputList));
        typeof(FrmMain).GetMethod("SetOutputRow", any)!.Invoke(null, [0, ItemSource.SongsList]);
        Assert.Equal((2, 0, ""), (Gf.Show.StartPresAt, Gf.OutputItem.CurItemNo, Gf.Show.OutputList));
    });

    // The item of row 2 of "Sunday" is on the output and live, that list is open with these rows.
    private static void WithAList(string rows, Action<FrmMain, ListView> check) => MonitorPresentationTests.RunOnSta(() =>
    {
        var before = (Gf.Show.OutputList, Gf.OpenLists.WorshipList, Gf.Show.StartPresAt, Gf.Show.AdHocItemPresent, Gf.Show.PowerPointShowMayBeUp, Gf.TotalWorshipListItems);
        using var list = new ListView();
        foreach (string row in rows.Split(',', StringSplitOptions.RemoveEmptyEntries)) list.Items.Add(new ListViewItem([row, "T" + row, "", "", "", "", "", ""]));
        var form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));
        GC.SuppressFinalize(form);
        typeof(FrmMain).GetField("WorshipListItems", any)!.SetValue(form, list);
        try
        {
            Gf.OutputItem.Initialise();
            Gf.LiveItem.Initialise();
            (Gf.OpenLists.WorshipList, Gf.Show.StartPresAt) = ("Sunday", 0);
            typeof(FrmMain).GetMethod("SetOutputRow", any)!.Invoke(null, [2, ItemSource.WorshipList]);
            (Gf.OutputItem.Type, Gf.OutputItem.ItemID, Gf.Show.Running) = ("T", "own", true);
            check(form, list);
        }
        finally
        {
            Gf.Show.Running = false;
            (Gf.Show.OutputList, Gf.OpenLists.WorshipList, Gf.Show.StartPresAt, Gf.Show.AdHocItemPresent, Gf.Show.PowerPointShowMayBeUp, Gf.TotalWorshipListItems) = before;
            Gf.OutputItem.Initialise();
            Gf.LiveItem.Initialise();
        }
    });

    /// <summary>The list manager's rename, in a folder of its own: the live item's list keeps being its list, another list's rename changes nothing.</summary>
    [Theory]
    [InlineData("Sunday", "Easter")]
    [InlineData("another", "Sunday")]
    public void ARenamedListIsStillTheLiveItemsList(string renamed, string wanted) => MonitorPresentationTests.RunOnSta(() =>
    {
        string folder = Directory.CreateTempSubdirectory("a137").FullName + Path.DirectorySeparatorChar;
        var before = (Gf.Paths.WorshipDir, Gf.OpenLists.Mode, Gf.OpenLists.WorshipList, Gf.Show.OutputList);
        try
        {
            File.WriteAllText(folder + renamed + ".json", "{}");
            (Gf.Paths.WorshipDir, Gf.OpenLists.Mode, Gf.OpenLists.WorshipList, Gf.Show.OutputList) = (folder, UsageMode.Worship, "Sunday", "Sunday");
            using var manager = new FrmManageItemLists();
            var lists = (ListView)typeof(FrmManageItemLists).GetField("ItemList", any)!.GetValue(manager)!;
            typeof(FrmManageItemLists).GetField("CurFile", any)!.SetValue(manager, "Sunday");
            _ = lists.Handle;
            lists.Items.Clear();
            lists.Items.Add(renamed).Selected = true;
            using var answer = new Timer { Interval = 50 };
            answer.Tick += (_, _) =>
            {
                if (Application.OpenForms.OfType<FrmUpdateFileName>().FirstOrDefault() is not { } dialog) return;
                answer.Stop();
                ((TextBox)typeof(FrmUpdateFileName).GetField("tbFileName", any)!.GetValue(dialog)!).Text = "Easter";
                typeof(FrmUpdateFileName).GetMethod("BtnOK_Click", any)!.Invoke(dialog, [null, EventArgs.Empty]);
            };
            answer.Start();

            // (the list of files it fills after that is not made in a test)
            var filling = Record.Exception(() => typeof(FrmManageItemLists).GetMethod("RenameBtn_Click", any)!.Invoke(manager, [null, EventArgs.Empty]));

            Assert.True(File.Exists(folder + "Easter.json"), filling?.ToString() ?? "the file has its old name");
            Assert.Equal(wanted, Gf.Show.OutputList);
        }
        finally
        {
            (Gf.Paths.WorshipDir, Gf.OpenLists.Mode, Gf.OpenLists.WorshipList, Gf.Show.OutputList) = before;
            Directory.Delete(folder, true);
        }
    });

    /// <summary>The requests a list change leaves out are made again after it, also when its loading failed.</summary>
    [Fact]
    public void AfterAListIsLoadedPowerPointIsAskedAgain() => MonitorPresentationTests.RunOnSta(() =>
    {
        var form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));
        GC.SuppressFinalize(form);
        try
        {
            Assert.NotNull(Record.Exception(() => typeof(FrmMain).GetMethod("LoadIndexFilePostAction", any)!.Invoke(form, [UsageMode.Worship])));
            Assert.False(Gf.Show.ListLoading);
        }
        finally { Gf.Show.ListLoading = false; }
    });
}
