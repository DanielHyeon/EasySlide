using System.Drawing;
using Xunit;

namespace Axicultus.Tests;

public class OutputScreenStateTests
{
    [Theory]
    [InlineData(1920, 1080, 1920, 1080)]
    [InlineData(1024, 768, 1024, 768)]
    [InlineData(960, 540, 1365, 768)]
    [InlineData(800, 600, 1024, 768)]
    public void SlidesAreDrawnAtTheOutputSizeOrAtLeast768High(int width, int height, int bufferWidth, int bufferHeight)
    {
        var screen = new OutputScreenState();
        screen.Apply(new Rectangle(1920, 0, width, height), dual: true, "Dual", lyricsMonitorWidth: 1280);
        Assert.Equal((bufferWidth, bufferHeight), (screen.BufferWidth, screen.BufferHeight));
        Assert.Equal(new Rectangle(1920, 0, width, height), screen.Bounds);
        Assert.Equal((int)(bufferHeight * Gf.TopBorderFactor), screen.TopBorderSize);
        Assert.Equal(Gf.TextLayout.OutlineFontSizeThreshold * bufferWidth / 960, screen.OutlineThreshold);
        Assert.Equal(1280, screen.LyricsMonitorWidth);
    }
}
