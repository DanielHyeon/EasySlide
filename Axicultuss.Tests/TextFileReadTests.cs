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

    // One bad byte costs one character, not the whole file's Korean. The same cases as Axicultus.Tests TextFileBytes.
    [Theory]
    [MemberData(nameof(TextFileBytes))]
    public void AFileIsReadInItsEncoding(string name, byte[] bytes, string expected)
    {
        File.WriteAllBytes(_file, bytes);
        Assert.Equal((name, expected), (name, gfFileHelpers.LoadTextFile(_file)));
    }

    public static TheoryData<string, byte[], string> TextFileBytes()
    {
        var korean = CodePagesEncodingProvider.Instance.GetEncoding(949)!;
        var utf8 = new UTF8Encoding(false);
        const string Text = "\uC8FC\uB2D8\uC758 \uC740\uD61C\uAC00 \uD568\uAED8";
        return new()
        {
            { "UTF-8", utf8.GetBytes(Text), Text },
            { "UTF-8 cut in its last character", utf8.GetBytes(Text)[..^1], Text[..^1] + "\uFFFD" },
            { "UTF-8 cut so that 949 can read it without a fault", utf8.GetBytes("\uCC2C\uC591")[..^2], "\uCC2C\uFFFD" },
            { "UTF-8 with one bad byte", [.. utf8.GetBytes(Text), 0xA0, .. utf8.GetBytes(Text)], Text + "\uFFFD" + Text },
            { "UTF-8 with a real replacement character", utf8.GetBytes(Text + "\uFFFD"), Text + "\uFFFD" },
            { "949", korean.GetBytes(Text), Text },
            { "949 with a bad last byte", [.. korean.GetBytes(Text), 0xB1], Text + "?" },
            { "UTF-16 with its mark", [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Text + "\uFFFD")], Text + "\uFFFD" },
            { "empty", [], "" },
        };
    }
}
