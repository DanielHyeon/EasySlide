using System.Linq;
using Xunit;

namespace Axicultus.Tests;

// PowerPoint ids ("P" + path) have their path as title, so these need no database; Load and Save are not used,
// as they read and write the settings file.
public class EditHistoryTests
{
    [Fact]
    public void AnAddedItemComesFirstOnceAndTheListKeepsTheSize()
    {
        int previous = EditHistory.MaxItems;
        try
        {
            EditHistory.ChangeMaxItems(3);
            var history = new EditHistory("test");
            Assert.True(history.Add("Pa.pptx"));
            Assert.True(history.Add("Pb.pptx"));
            Assert.False(history.Add("Pb.pptx"));
            Assert.False(history.Add(""));
            Assert.True(history.Add("Pa.pptx"));
            Assert.Equal(["Pa.pptx", "Pb.pptx"], Ids(history));
            Assert.True(history.Add("Pc.pptx"));
            Assert.True(history.Add("Pd.pptx"));
            Assert.Equal(["Pd.pptx", "Pc.pptx", "Pa.pptx"], Ids(history));

            history.Refresh();
            Assert.Equal("d.pptx", history.Items[1].Title);
            Assert.Equal("", history.Items[4].Id);
        }
        finally
        {
            EditHistory.ChangeMaxItems(previous);
        }
    }

    [Fact]
    public void ChangingTheSizeIsCountedSoEditorsApplyItOnce()
    {
        int previous = EditHistory.MaxItems;
        int changes = EditHistory.MaxItemsChanges;
        EditHistory.ChangeMaxItems(50);
        Assert.Equal(EditHistory.Capacity, EditHistory.MaxItems);
        Assert.Equal(changes + 1, EditHistory.MaxItemsChanges);
        EditHistory.ChangeMaxItems(previous);
    }

    private static string[] Ids(EditHistory history) =>
        [.. System.Linq.Enumerable.Range(1, history.Count).Select(i => history.Items[i].Id)];
}
