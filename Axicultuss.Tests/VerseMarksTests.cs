using Axicultus.Core;
using Xunit;

namespace Axicultus.Tests;

// a073 D5: the verse marks on the next slides' thumbnails, the same in both apps.
public class VerseMarksTests
{
    [Theory]
    [InlineData(1, "1")]
    [InlineData(12, "12")]
    [InlineData(0, "C")]
    [InlineData(100, "B")]
    [InlineData(101, "E")]
    [InlineData(102, "T")]
    [InlineData(103, "W")]
    [InlineData(111, "P")]
    [InlineData(112, "Q")]
    [InlineData(-1, "")]
    [InlineData(150, "")]
    public void ACodeIsNamedByItsKey(int code, string mark) => Assert.Equal(mark, VerseMarks.ForCode(code));

    [Theory]
    [InlineData("1", "1")]
    [InlineData("chorus", "C")]
    [InlineData("Chorus 2", "T")]
    [InlineData("bridge 2", "W")]
    [InlineData("prechorus", "P")]
    [InlineData("prechorus 2", "Q")]
    [InlineData("ending", "E")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("01", "")]
    [InlineData("x2", "")]
    public void AHeadingHasTheSameMarkAsItsCode(string? heading, string mark) => Assert.Equal(mark, VerseMarks.ForHeading(heading));

    [Fact]
    public void ASongsThumbnailsAreMarkedAtEachSectionsFirstSlide()
    {
        // BuildSlides: a section's first slide has its code, its others -1 (1 on two slides, the chorus, 2, the chorus again).
        int[,] slide = new int[8, 8];
        int[] codes = [0, 1, -1, 0, -1, 2, 0, 5]; // (row 0 unused; row 7 past the item's 6 slides)
        for (int n = 0; n < codes.Length; n++) slide[n, 0] = codes[n];
        Assert.Equal(["1", "", "C", "", "2", "C"], FrmMain.NextSlideMarks("D", slide, 6));
        Assert.Equal(["", "", "", "", "", ""], FrmMain.NextSlideMarks("P", slide, 6)); // a deck's slides have no sections
        Assert.Equal(["1", "", "C", "", "2", "C", "5", ""], FrmMain.NextSlideMarks("B", slide, 8)); // (past the array: none)
    }
}
