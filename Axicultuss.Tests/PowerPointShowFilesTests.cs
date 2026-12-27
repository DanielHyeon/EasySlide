using Axicultus.Global;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a135: which files of the worship list are opened for the show, and in which order.</summary>
public sealed class PowerPointShowFilesTests
{
    private static WorshipItemList List(params string[] ids)
    {
        var list = new WorshipItemList();
        for (int i = 0; i < ids.Length; i++)
        {
            list[i].IdString = ids[i];
            list[i].Type = ids[i].Length > 0 ? ids[i][..1] : "";
        }
        return list;
    }

    [Fact]
    public void TheListsPowerPointFiles_OnceEach_InItsOrder()
    {
        var list = List("", @"PC:\decks\b.pptx", "D12", @"PC:\decks\a.pptx", @"PC:\DECKS\B.pptx", @"TC:\decks\c.txt");
        Assert.Equal([@"C:\decks\b.pptx", @"C:\decks\a.pptx"], gfFileHelpers.PowerpointFilesOf(list, 5));
    }

    [Fact]
    public void TheItemSentFromOutsideTheList_ComesFirst_AndRowsPastTheListsEnd_DoNotCount()
    {
        var list = List(@"PC:\other.pptx", "B0;x", @"PC:\a.pptx", @"PC:\left from a longer list.pptx");
        Assert.Equal([@"C:\other.pptx", @"C:\a.pptx"], gfFileHelpers.PowerpointFilesOf(list, 2));
    }

    [Fact]
    public void ANewShowOrAStop_LeavesNothingToOpen()
    {
        gfFileHelpers.ForgetPowerpointFiles();
        Assert.False(gfFileHelpers.HasPowerpointFilesToOpen);
        gfFileHelpers.OpenNextPowerpointFile(); // makes no PowerPoint call then
    }
}
