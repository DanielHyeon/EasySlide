using Xunit;
using Axicultus.Module;

namespace Axicultus.Tests;

// a062 Live view: the rules the main window's live view runs on.
public class LiveViewTests
{
    private static SongSettings Item(ItemSource source, int row, string type, string id) =>
        new() { Source = source, CurItemNo = row, Type = type, ItemID = id };

    [Fact]
    public void ThePreviewItemIsLiveOnlyWhenItIsTheOutputsRowOrSourceItem()
    {
        var output = Item(ItemSource.WorshipList, 2, "D", "17");

        Assert.True(FrmMain.IsOutputItem(Item(ItemSource.WorshipList, 2, "D", "17"), output));
        // The same song on another row of the list has a format of its own.
        Assert.False(FrmMain.IsOutputItem(Item(ItemSource.WorshipList, 3, "D", "17"), output));
        // Another item on the row (after a reorder).
        Assert.False(FrmMain.IsOutputItem(Item(ItemSource.WorshipList, 2, "D", "18"), output));
        // The same song from the songs list: its format is the database's, not the list row's.
        Assert.False(FrmMain.IsOutputItem(Item(ItemSource.SongsList, 0, "D", "17"), output));
        Assert.True(FrmMain.IsOutputItem(Item(ItemSource.SongsList, 0, "D", "17"), Item(ItemSource.SongsList, 0, "D", "17")));
        // Nothing in the output.
        Assert.False(FrmMain.IsOutputItem(Item(ItemSource.WorshipList, 2, "", ""), Item(ItemSource.WorshipList, 2, "", "")));
    }
}
