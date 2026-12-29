using System.Drawing;
using Axicultus.Global;
using Xunit;

namespace Axicultus.Tests;

public class ModernIconSourceTests
{
    [Theory]
    [InlineData("우리교회말씀", 0, 53)]
    [InlineData("★★★사도신경★★★", 6, 53)]
    [InlineData("주 기 도 문", 7, 54)]
    [InlineData("■봉헌찬양", 6, 55)]
    [InlineData("광고", 7, 56)]
    [InlineData("사도신경", 2, 2)]
    [InlineData("주기도문송", 0, 0)]
    public void WorshipRowDrawsTheServiceIconWithoutChangingItsSourceIndex(string title, int sourceIndex, int displayIndex)
    {
        var row = new System.Windows.Forms.ListViewItem(title, sourceIndex);
        Assert.Equal(displayIndex, FrmMain.ModernWorshipRowPictureIndex(row));
        Assert.Equal(sourceIndex, row.ImageIndex);
    }

    // a066: the collapse and expand buttons of the preview and the item settings panel, and the peek's pin.
    [Theory]
    [InlineData("chevron_left")]
    [InlineData("chevron_right")]
    [InlineData("panel_left_contract")]
    [InlineData("panel_left_expand")]
    [InlineData("pin")]
    [InlineData("previous")] // a079: the next strip's send buttons
    [InlineData("next")]
    [InlineData("arrow_repeat_all")]
    [InlineData("image")] // and the live picture's
    [InlineData("panel_bottom_contract")] // a080: the fold button over the live picture
    [InlineData("panel_bottom_expand")]
    [InlineData("play_circle")] // a140: the media page's and strip's
    [InlineData("pause_circle")]
    [InlineData("stop")]
    [InlineData("fast_forward")]
    [InlineData("rewind")]
    [InlineData("arrow_counterclockwise")]
    [InlineData("speaker_mute")]
    [InlineData("speaker_2")]
    public void TheLiveViewToggleIconsRenderAt16And20(string name)
    {
        foreach (int size in new[] { 16, 20 })
        {
            using var icon = ModernIcons.Render(name, ModernIconStyle.Regular, size, Color.Black);
            Assert.NotNull(icon);
            Assert.Equal(size, icon.Width);
            int inked = 0;
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    if (icon.GetPixel(x, y).A > 0) inked++;
            Assert.InRange(inked, size, size * size / 2);
        }
    }

    [Fact]
    public void SingleAndMultiplePathBibleIconsRenderAllLayers()
    {
        using var outline = ModernIcons.Render("bible", ModernIconStyle.Regular, 16, Color.Black);
        using var filled = ModernIcons.Render("bible", ModernIconStyle.Filled, 16, Color.Black);
        Assert.NotNull(outline);
        Assert.NotNull(filled);
        Assert.True(outline.GetPixel(3, 8).A > 0);  // Cover
        Assert.True(outline.GetPixel(6, 11).A > 0); // Page edge
        Assert.True(outline.GetPixel(8, 8).A > 0);  // Cross
        Assert.Equal(0, outline.GetPixel(10, 8).A);
        Assert.True(filled.GetPixel(10, 8).A > 0);
        Assert.Equal(0, filled.GetPixel(8, 8).A);
    }
}
