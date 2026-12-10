#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a060 review: the removed lyrics monitor's text refresh also kept the live item's slide and folder in range
/// before the show drew it. The show keeps doing that without the lyrics monitor.</summary>
public sealed class LiveSlideRangeTests
{
    [Theory]
    [InlineData(0, 3, 0, 1, 1)]
    [InlineData(-2, 3, -1, 1, 1)]
    [InlineData(9, 3, 2, 3, 2)]
    [InlineData(2, 3, 4, 2, 4)]
    [InlineData(1, 0, 1, 0, 1)]
    public void TheSlideAndFolderAreKeptInRange(int slide, int total, int folder, int expectedSlide, int expectedFolder)
    {
        var item = new SongSettings { CurSlide = slide, TotalSlides = total, FolderNo = folder };

        Gf.KeepSlideInRange(item);

        Assert.Equal((expectedSlide, expectedFolder), (item.CurSlide, item.FolderNo));
    }

    // The show formats the live item's slides, then keeps the slide in range before it shows one: on a new item, on a
    // font refresh and on a text file's repagination.
    [Fact]
    public void TheShowKeepsTheSlideInRangeAfterFormattingIt()
    {
        string forms = Path.Combine(RepoRoot(), "Axicultuss", "Forms");
        string main = File.ReadAllText(Path.Combine(forms, "FrmLaunchShow.cs"));
        var formats = Regex.Matches(main, @"Gf\.FormatDisplayLyrics\(InItem, PrepareSlides: true, UseStoredSequence: true\);\s*Gf\.KeepSlideInRange\(InItem\);");
        Assert.Equal(Regex.Matches(main, @"Gf\.FormatDisplayLyrics\(").Count, formats.Count);
        Assert.Equal(2, formats.Count);

        string remote = File.ReadAllText(Path.Combine(forms, "FrmLaunchShow.Remote.cs"));
        Assert.Matches(@"if \(!Gf\.RepaginateTextFile\(Gf\.LiveItem\)\)\s*return;\s*Gf\.KeepSlideInRange\(Gf\.LiveItem\);", remote);
    }

    // a071: slides as BuildSlides keeps them: [slide, 1..2] region 1 rows, [slide, 3..4] region 2 rows, -1 for none.
    private static int[,] Slides(params (int Start, int End, int Start2, int End2)[] slides)
    {
        var table = new int[slides.Length + 2, 8];
        for (int slide = 1; slide <= slides.Length; slide++)
            (table[slide, 1], table[slide, 2], table[slide, 3], table[slide, 4]) = slides[slide - 1];
        return table;
    }

    // A verse of rows 0-5 and a chorus of rows 6-9 sung twice (1 C 1 C): three rows a slide without chords, two with.
    private static readonly int[,] Plain = Slides((0, 2, -1, -1), (3, 5, -1, -1), (6, 8, -1, -1), (9, 9, -1, -1),
        (0, 2, -1, -1), (3, 5, -1, -1), (6, 8, -1, -1), (9, 9, -1, -1));
    private static readonly int[,] Chords = Slides((0, 1, -1, -1), (2, 3, -1, -1), (4, 5, -1, -1), (6, 7, -1, -1), (8, 9, -1, -1),
        (0, 1, -1, -1), (2, 3, -1, -1), (4, 5, -1, -1), (6, 7, -1, -1), (8, 9, -1, -1));

    [Theory]
    [InlineData(1, 1)] // row 0
    [InlineData(2, 2)] // row 3: the second slide with chords holds rows 2-3
    [InlineData(3, 4)] // the chorus, row 6
    [InlineData(4, 5)] // row 9
    [InlineData(7, 9)] // the chorus sung again stays the second one
    [InlineData(8, 10)] // the last slide
    public void ChordsShown_TheSlideHoldingTheFirstLineShownIsShown(int plainSlide, int chordSlide)
    {
        Assert.Equal(chordSlide, Gf.SlideAtSameLine(Plain, 8, plainSlide, Chords, 10));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 1)] // row 2 is on the first slide without chords (rows 0-2)
    [InlineData(3, 2)] // row 4
    [InlineData(5, 3)] // row 8
    [InlineData(8, 6)] // row 4 of the verse sung again
    [InlineData(9, 7)] // the chorus sung again
    [InlineData(10, 7)] // the last slide: row 8
    public void ChordsHidden_TheSlideHoldingTheFirstLineShownIsShown(int chordSlide, int plainSlide)
    {
        Assert.Equal(plainSlide, Gf.SlideAtSameLine(Chords, 10, chordSlide, Plain, 8));
    }

    [Fact]
    public void SecondRegionOnlySlides_AreFollowedByTheirRows()
    {
        var before = Slides((-1, -1, 0, 2), (-1, -1, 3, 5));
        var after = Slides((-1, -1, 0, 1), (-1, -1, 2, 3), (-1, -1, 4, 5));
        Assert.Equal(2, Gf.SlideAtSameLine(before, 2, 2, after, 3));
    }

    [Theory]
    [InlineData(1, 1)] // a slide without lines (a title slide): its number
    [InlineData(2, 2)]
    [InlineData(0, 1)] // no slide shown
    [InlineData(3, 1)] // the last slide: its row 0
    [InlineData(5, 2)] // past the slides cut before: kept within the new slides
    public void TitleAndLastSlides_AreKeptWithinTheNewSlides(int slide, int expected)
    {
        var before = Slides((-1, -1, -1, -1), (-1, -1, -1, -1), (0, 1, -1, -1));
        var after = Slides((0, 1, -1, -1), (2, 2, -1, -1));
        Assert.Equal(expected, Gf.SlideAtSameLine(before, 3, slide, after, 2));
        Assert.Equal(1, Gf.SlideAtSameLine(before, 3, slide, after, 0));
    }

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Axicultus.sln")))
                return dir.FullName;
        throw new InvalidOperationException($"Axicultus.sln is not above {AppContext.BaseDirectory}: run the tests from the repo's own bin.");
    }
}
