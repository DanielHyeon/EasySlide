#nullable enable
using System;
using System.IO;
using System.Reflection;
using Axicultus.Module;
using Axicultus.Util;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a137: the show window loads the live item again when the camera is switched off and when a default format button is
/// pressed. The list open then can be another one, whose row of the live item's number is another item, or is not there.</summary>
[Collection("Image rendering globals")]
public sealed class LiveItemOfAnotherListTests
{
    private const string ItemFormat = "21=0>", RowFormat = "21=1>";

    [Theory]
    [InlineData("ReloadLiveItem", "other.txt", 5, ItemFormat)] // another list: its row 1 is another item
    [InlineData("ReloadLiveItem", "own.txt", 0, ItemFormat)] // the new list has no such row (its rows' last ids are still there)
    [InlineData("ReloadLiveItem", "own.txt", 5, RowFormat)] // the item's own list: from the row, with the format changed there
    [InlineData("Remote_SongChanged", "other.txt", 5, ItemFormat)]
    [InlineData("Remote_SongChanged", "own.txt", 0, ItemFormat)]
    [InlineData("Remote_SongChanged", "own.txt", 5, RowFormat)]
    public void TheItemThatWasSentIsLoadedAgain(string method, string rowFile, int rows, string format) => MonitorPresentationTests.RunOnSta(() =>
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        string folder = Directory.CreateTempSubdirectory("a137").FullName;
        string File1(string name) => Path.Combine(folder, name);
        foreach (string name in new[] { "own.txt", "other.txt" }) File.WriteAllText(File1(name), name);
        var row = Gf.WorshipSongs[1];
        var (total, id, rowFormat, title, dual, start, adHoc, shown) = (Gf.TotalWorshipListItems, row.IdString, row.FormatString, row.Title, Gf.OutputScreen.Dual, Gf.Show.StartPresAt, Gf.Show.AdHocItemPresent, Gf.Show.SongChangeShown);
        try
        {
            Gf.InitializeVerseHeadings();
            (Gf.TotalWorshipListItems, Gf.OutputScreen.Dual, Gf.Show.AdHocItemPresent) = (rows, true, false);
            (row.IdString, row.FormatString, row.Title) = ("T" + File1(rowFile), RowFormat, rowFile);
            foreach (var item in new[] { Gf.OutputItem, Gf.LiveItem })
            {
                item.Initialise();
                (item.Type, item.CurItemNo, item.CurSlide) = ("T", 1, 1);
            }
            // (sent while the camera was on: the show window still has the item before)
            Gf.LiveItem.ItemID = "stale";
            (Gf.OutputItem.ItemID, Gf.OutputItem.Format.FormatString) = (File1("own.txt"), ItemFormat);
            using var show = new FrmLaunchShow();

            // (its drawing at the end needs a window that is shown)
            var drawing = Record.Exception(() => typeof(FrmLaunchShow).GetMethod(method, any)!.Invoke(show, method == "ReloadLiveItem" ? null : [false]));

            Assert.True(Gf.LiveItem.ItemID == File1("own.txt"), Gf.LiveItem.ItemID + " " + drawing);
            Assert.Equal(format, Gf.LiveItem.Format.FormatString);
        }
        finally
        {
            (Gf.TotalWorshipListItems, Gf.OutputScreen.Dual, Gf.Show.StartPresAt, Gf.Show.AdHocItemPresent, Gf.Show.SongChangeShown) = (total, dual, start, adHoc, shown);
            (row.IdString, row.FormatString, row.Title) = (id, rowFormat, title);
            Gf.LiveItem.Initialise();
            Gf.OutputItem.Initialise();
            Directory.Delete(folder, true);
        }
    });

    [Theory]
    [InlineData(2, "Pdeck", true)]
    [InlineData(2, "Pother", false)]
    [InlineData(2, "Tdeck", false)]
    [InlineData(0, "Pdeck", false)] // not from the list
    [InlineData(4, "Pdeck", false)] // past the end: no row is asked for
    public void TheRowOfTheOpenListIsTheItem(int number, string rowId, bool wanted)
    {
        var item = new SongSettings { CurItemNo = number, Type = "P", ItemID = "deck" };
        using var lines = item.LyricsAndNotationsList;
        Assert.Equal(wanted, Gf.IsRowOfOpenList(item, 3, row => row == 2 ? rowId : throw new ArgumentOutOfRangeException(nameof(row))));
    }
}
