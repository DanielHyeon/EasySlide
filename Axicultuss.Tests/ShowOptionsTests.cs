using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

public class ShowOptionsTests
{
    [Theory]
    [InlineData(false, "Ps 23:1, Hymn 5", "Ps 23:1, Hymn 5")]
    [InlineData(true, "", "")]
    [InlineData(true, "Ps 23:1, Hymn 5", "No. 5")]
    [InlineData(true, "Ps 23:1, Hymn 5; x", "No. 5")]
    [InlineData(true, "Ps 23:1", "Ps 23:1")]
    [InlineData(true, "Ps 23:1, Hymn ", "No. ")]
    public void TheReferenceAlertKeepsThePickedPart(bool usePick, string text, string shown)
    {
        var pick = new ReferenceAlertPick { UsePick = usePick, PickName = "Hymn ", Substitute = "No. ", Separator = ",;" };
        Assert.Equal(shown, pick.Apply(text));
    }

    [Fact]
    public void WithoutASubstituteOrSeparatorThePickRunsToTheEnd()
    {
        var pick = new ReferenceAlertPick { UsePick = true, PickName = "Hymn ", Separator = "" };
        Assert.Equal("Hymn 5, 6", pick.Apply("Ps 23:1, Hymn 5, 6"));
        Assert.Equal("Ps 23:1", pick.Apply("Ps 23:1"));
        pick.BlankIfNotFound = true;
        Assert.Equal("", pick.Apply("Ps 23:1"));
    }

    [Fact]
    public void TheGKeyTurnsTheGapItemOffAndBackOn()
    {
        var flow = new ShowFlowOptions { GapItemOption = GapType.User };
        flow.ToggleGapItem();
        Assert.Equal(GapType.None, flow.GapItemOption);
        flow.ToggleGapItem();
        Assert.Equal(GapType.User, flow.GapItemOption);

        // Choosing a gap item in the options window forgets the one G turned off.
        flow.ToggleGapItem();
        flow.GapItemOption = GapType.None;
        flow.ToggleGapItem();
        Assert.Equal(GapType.None, flow.GapItemOption);
    }
}
