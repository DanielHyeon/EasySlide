using System.Text.Json;
using System.Text;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

public class TextWriteTests
{
    static TextWriteTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private static Encoding Of(string name) => name switch
    {
        "utf-8-bom" or "utf-8" => new UTF8Encoding(false),
        "utf-16le-bom" => new UnicodeEncoding(false, false),
        "utf-16be-bom" => new UnicodeEncoding(true, false),
        _ => Encoding.GetEncoding(949),
    };

    private static byte[] Bom(string name) => name switch { "utf-8-bom" => [0xEF, 0xBB, 0xBF], "utf-16le-bom" => [0xFF, 0xFE], "utf-16be-bom" => [0xFE, 0xFF], _ => [] };

    // The heading files as they are on the dev PC are UTF-8 with a BOM and CRLF; the other encodings are what older files
    // may be. The new text comes with "\n" and is written in the file's own encoding, mark and line breaks.
    [Theory]
    [InlineData("utf-8-bom", "\r\n")]
    [InlineData("utf-8", "\r\n")]
    [InlineData("utf-16le-bom", "\r\n")]
    [InlineData("cp949", "\r\n")]
    [InlineData("utf-8-bom", "\n")]
    [InlineData("cp949", "\n")]
    [InlineData("utf-16be-bom", "\r\n")]
    [InlineData("utf-16le-bom", "\n")]
    [InlineData("utf-16be-bom", "\n")]
    public void TheFileKeepsItsEncodingBomAndLineBreaks(string encoding, string newline)
    {
        using var root = new WriteRoot();
        string path = root.Folder.File(@"주일예배\■성경봉독.txt");
        File.WriteAllBytes(path, [.. Bom(encoding), .. Of(encoding).GetBytes($"[오늘의 말씀]{newline}데살로니가전서 5:16-24{newline}(신약 333면)")]);
        root.Recipe(path);

        var result = root.Tools.TextWrite(path, "[오늘의 말씀]\n시편 2:1-12\n(구약 805면)");
        Assert.Equal((encoding, newline == "\r\n" ? "crlf" : "lf", true), (result.Encoding, result.LineEnding, result.Changed));
        Assert.Equal([.. Bom(encoding), .. Of(encoding).GetBytes($"[오늘의 말씀]{newline}시편 2:1-12{newline}(구약 805면)")], File.ReadAllBytes(path));
        Assert.Equal("[오늘의 말씀]\n시편 2:1-12\n(구약 805면)", root.Reader.TextRead(path).Text.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData("cp949", "✿ 교회소식")]
    [InlineData("cp949", "찬양 😀")]
    [InlineData("utf-8-bom", "lone surrogate")]
    public void TextTheEncodingCannotHoldIsRefusedNotReplaced(string encoding, string text)
    {
        using var root = new WriteRoot();
        string path = root.Folder.File("■설교말씀.txt");
        File.WriteAllBytes(path, [.. Bom(encoding), .. Of(encoding).GetBytes("『설교말씀』")]);
        root.Recipe(path);
        string sha = Bytes.Sha(path);
        if (text == "lone surrogate") text = new string((char)0xD800, 1) + " broken"; // a lone surrogate does not survive InlineData
        Assert.Contains("cannot hold the character", Assert.Throws<McpException>(() => root.Tools.TextWrite(path, text)).Message);
        Assert.Equal(sha, Bytes.Sha(path));
        Assert.False(Directory.Exists(root.Mcp + @"\backup"));
    }

    [Fact]
    public void OnlyFilesARecipeListsAreWritten()
    {
        using var root = new WriteRoot();
        string listed = root.Folder.File(@"주일예배\■예배찬송.txt", "『찬송』");
        string other = root.Folder.File(@"주일예배\■영광송.txt", "『영광송』");
        string hymnText = root.Folder.File(@"lib\새찬송가-wide\가사.txt", "x");
        root.Recipe(listed.ToUpperInvariant(), hymnText, @"주일예배\상대.txt", root.Path + @"\Admin\Mcp\x.txt");

        Assert.True(root.Tools.TextWrite(listed, "『찬송』\n새찬송가 309장").Changed); // the recipe's spelling of the path differs only in case
        Assert.Contains("not in the editableFiles", Assert.Throws<McpException>(() => root.Tools.TextWrite(other, "x")).Message);
        Assert.Contains("library", Assert.Throws<McpException>(() => root.Tools.TextWrite(hymnText, "x")).Message);
        Assert.Contains("own folder", Assert.Throws<McpException>(() => root.Tools.TextWrite(root.Path + @"\Admin\Mcp\x.txt", "x")).Message);
        Assert.Contains("not a full path", Assert.Throws<McpException>(() => root.Tools.TextWrite(@"주일예배\상대.txt", "x")).Message);
        Assert.Equal("『영광송』", File.ReadAllText(other));
        Assert.Equal("x", File.ReadAllText(hymnText));

        // A file the recipe lists but that does not exist is not created.
        string missing = root.Path + @"\주일예배\없는.txt";
        root.Recipe(missing);
        Assert.Throws<McpException>(() => root.Tools.TextWrite(missing, "x"));
        Assert.False(File.Exists(missing));
    }

    [Fact]
    public void AFileOpenInAnotherProgramIsRefusedAndLeftAlone()
    {
        using var root = new WriteRoot();
        string path = root.Folder.File("■파송찬양.txt", "『파송』");
        root.Recipe(path);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Contains("open in another program", Assert.Throws<McpException>(() => root.Tools.TextWrite(path, "새 글")).Message);
        Assert.Equal("『파송』", File.ReadAllText(path));
    }

    [Fact]
    public void TheSameTextChangesNothingAndStartsNoJob()
    {
        using var root = new WriteRoot();
        string path = root.Folder.File("■제직회.txt");
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("제직회")]);
        root.Recipe(path);
        var result = root.Tools.TextWrite(path, "제직회");
        Assert.Equal((false, (string?)null), (result.Changed, result.Job));
        Assert.Equal(["recipes"], Directory.GetDirectories(root.Mcp).Select(Path.GetFileName));
    }

    // Copies of the real heading files: each is UTF-8 with a BOM and CRLF, and a rewrite keeps both.
    [RealFilesFact(nameof(Real.SundayDecks))]
    [Trait("Category", "RealChurchFiles")]
    public void TheRealHeadingFilesKeepTheirForm()
    {
        using var root = new WriteRoot();
        var copies = Directory.GetFiles(Real.SundayDecks, "■*.txt").Select(real =>
        {
            string copy = root.Folder.File(@"주일예배\" + Path.GetFileName(real));
            File.Copy(real, copy);
            return copy;
        }).ToList();
        Assert.NotEmpty(copies);
        root.Recipe([.. copies]);
        foreach (string copy in copies)
        {
            byte[] before = File.ReadAllBytes(copy);
            var result = root.Tools.TextWrite(copy, "첫 줄\n둘째 줄");
            Assert.Equal(("utf-8-bom", "crlf"), (result.Encoding, result.LineEnding));
            Assert.Equal([0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes("첫 줄\r\n둘째 줄")], File.ReadAllBytes(copy));
            Assert.Equal(before[..3], File.ReadAllBytes(copy)[..3]);
        }
    }

    // One entry nobody can read as a path hid every entry after it, in its recipe and in the next ones.
    [Theory]
    [InlineData("\0")]
    [InlineData("C:\\주일예배\\\0상대.txt")]
    [InlineData("주일예배\\상대.txt")]
    [InlineData("")]
    public void ABadEntryDoesNotBlockTheOthersAndIsNamed(string bad)
    {
        using var root = new WriteRoot();
        string listed = root.Folder.File(@"주일예배\1.txt", "가"), other = root.Folder.File(@"주일예배\2.txt", "나");
        root.Recipe(bad, listed);
        Assert.True(root.Tools.TextWrite(listed, "다").Changed);
        string message = Assert.Throws<McpException>(() => root.Tools.TextWrite(other, "x")).Message;
        Assert.Contains("not in the editableFiles", message);
        Assert.Contains($"01.주일예배.json: {JsonSerializer.Serialize(bad)} is no full path of this PC", message);
        Assert.Equal("나", File.ReadAllText(other));
    }
}
