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
    [InlineData("Sunday", ItemSource.SongsList, "", 0, false, "")]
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
