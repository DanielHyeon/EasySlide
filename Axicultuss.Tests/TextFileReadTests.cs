using System;
using System.IO;
using System.Text;
using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

// a125: a text file row shows its file as it is now; both the preview and the output load it with LoadIndividualData.
public sealed class TextFileReadTests : IDisposable
{
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"a125-{Guid.NewGuid():N}.txt");

    public void Dispose() => File.Delete(_file);

    private string Load()
    {
        var item = new SongSettings();
        item.Initialise();
        Gf.LoadIndividualData(item, "T" + _file, "", 1);
        return item.CompleteLyrics;
    }

    [Fact]
    public void EachLoadReadsTheFileAgain()
    {
        File.WriteAllText(_file, "old");
        Assert.Equal("old", Load());
        File.WriteAllText(_file, "new\r\nsecond\vthird");
        Assert.Equal("new\nsecond\nthird", Load());
    }

    // Notepad and Axicultus show such a file as it is; here every syllable was a replacement character.
    [Fact]
    public void AFileInTheOldKoreanCodePageIsReadAsItIs()
    {
        File.WriteAllBytes(_file, CodePagesEncodingProvider.Instance.GetEncoding(949)!.GetBytes("광고\r\n말씀"));
        Assert.Equal("광고\n말씀", Load());
    }

    [Fact]
    public void AFileWithAMarkIsReadByItsMark()
    {
        File.WriteAllText(_file, "광고 \uFFFD", Encoding.Unicode);
        Assert.Equal("광고 \uFFFD", Load());
    }
}
