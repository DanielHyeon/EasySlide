using System;
using System.IO;
using System.Linq;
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

    // Most of the church's older files are 949, and many hold one short line.
    [Fact]
    public void AShortFileInTheOldKoreanCodePageIsNeverTakenForUtf8()
    {
        // The 200 most common syllables of this repository's Korean texts.
        const string Common = "이다로가지기시에을는목은서면라니정일사하한보를으드스어전자본리출경항제없곡배선의인주음고도문절글장트동색미아택상용만영나예모습더그역성송수비재순력대위화조있중저세표안거파오바찬않복설터과록줄검브해양작크내실레추요폴게렬우단공름치디코별입여소버회구른된식부되개후호야러현원마존태새혜적번명꼴할무메함와션반래운데체창패임집쪽계프같키처종딩결첫신합확슬환님유빈열테두백변째타값때막포불등직분외들생진준텍행교";
        var korean = CodePagesEncodingProvider.Instance.GetEncoding(949)!;
        // (all pairs but a syllable twice: "\uC9F8\uC9F8" has the bytes of two degree signs in UTF-8)
        var texts = Common.SelectMany(a => Common.Where(b => b != a).SelectMany(b => new[] { $"{a}{b}", $"{a} {b}", $"{a}\r\n{b}", $"{a}{b}\r\n{a}{b}" }))
            .Concat("■□※◎●○★☆◆▶①②③④⑤【『「《“‘·".SelectMany(mark => Common.SelectMany(a => new[] { $"{mark}{a}", $"{mark} {a}", $"{a}{mark}", $"1. {mark}{a}{a}" })));

        Assert.Equal(200, Common.Distinct().Count());
        Assert.DoesNotContain(texts, text => TextFileText.Decode(korean.GetBytes(text)) != text);
    }

    // 949 gives "?" for bytes it does not know, and that must not pass for a Korean reading of a good UTF-8 file.
    [Fact]
    public void AGoodUtf8CharacterNeverBecomesAQuestionMark()
    {
        var lost = Enumerable.Range(0x80, 0x800 - 0x80).Select(c => (char)c)
            .Where(c => TextFileText.Decode(Encoding.UTF8.GetBytes($"1 {c} 2")).Contains('?'));

        Assert.Empty(lost);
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
            { "UTF-8 of two syllables cut in the second: as likely a short 949 file, so it is read as one", utf8.GetBytes("\uCC2C\uC591")[..^2], korean.GetString(utf8.GetBytes("\uCC2C\uC591")[..^2]) },
            { "UTF-8 with one bad byte", [.. utf8.GetBytes(Text), 0xA0, .. utf8.GetBytes(Text)], Text + "\uFFFD" + Text },
            { "UTF-8 with a real replacement character", utf8.GetBytes(Text + "\uFFFD"), Text + "\uFFFD" },
            { "949", korean.GetBytes(Text), Text },
            { "949 with a bad last byte", [.. korean.GetBytes(Text), 0xB1], Text + "?" },
            { "UTF-16 with its mark", [.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes(Text + "\uFFFD")], Text + "\uFFFD" },
            { "UTF-16 big-endian with its mark", [.. Encoding.BigEndianUnicode.GetPreamble(), .. Encoding.BigEndianUnicode.GetBytes("caf\u00E9")], "caf\u00E9" },
            { "949 whose bytes form a UTF-8 character", korean.GetBytes("\uAE30\uB3C4"), "\uAE30\uB3C4" },
            { "949 whose bytes are all valid UTF-8", korean.GetBytes("\uD654\uD658"), "\uD654\uD658" },
            { "UTF-8 with accents only", utf8.GetBytes("caf\u00E9 25\u00B0"), "caf\u00E9 25\u00B0" },
            { "UTF-8 with a multiplication sign", utf8.GetBytes("3 \u00D7 4"), "3 \u00D7 4" },
            { "UTF-8 with a multiplication sign between digits", utf8.GetBytes("1920\u00D71080"), "1920\u00D71080" },
            { "UTF-8 of a Cyrillic word in capitals", utf8.GetBytes("\u041C\u0418\u0420"), "\u041C\u0418\u0420" },
            { "UTF-8 with an accented capital as a word", utf8.GetBytes("\u00C0 la carte"), "\u00C0 la carte" },
            { "empty", [], "" },
        };
    }
}
