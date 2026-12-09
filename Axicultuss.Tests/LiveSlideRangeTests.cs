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

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Axicultus.sln")))
                return dir.FullName;
        throw new InvalidOperationException($"Axicultus.sln is not above {AppContext.BaseDirectory}: run the tests from the repo's own bin.");
    }
}
