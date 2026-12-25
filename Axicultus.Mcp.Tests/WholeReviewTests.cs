using System.Text;
using System.Text.Json;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The review of the whole of a122: damaged UTF-8 text, pictures through a link, the font of a caption, null entries.</summary>
public sealed class WholeReviewTests : IDisposable
{
    static WholeReviewTests() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    private const string Words = "하늘색 연필 세 자루\r\n둘째 줄은 조금 더 길게 쓴다\r\n끝";
    private readonly WriteRoot root = new();

    public void Dispose() => root.Dispose();

    private static byte[] Damage(string how)
    {
        byte[] good = Encoding.UTF8.GetBytes(Words);
        switch (how)
        {
            case "a wrong byte": good[4] = 0xFF; return good; // the middle letter's first two bytes stay without their end
            case "cut inside the last letter": return good[..^1];
            case "cut after the last letter's first byte": return good[..^2];
            case "cp949 pasted": return [.. good, 0xC7, 0xD1];
            case "one byte too many at the end": return [.. good, 0xFF];
            case "with a mark": return [0xEF, 0xBB, 0xBF, .. good, 0xFF];
            case "with a mark and hardly a letter": return [0xEF, 0xBB, 0xBF, (byte)'a', 0xFF, 0xFF];
            default: throw new ArgumentException(how);
        }
    }

    // One wrong byte made a UTF-8 file cp949: read as other letters, and written back in cp949.
    [Theory]
    [InlineData("a wrong byte", 3)]
    [InlineData("cut inside the last letter", 2)]
    [InlineData("cut after the last letter's first byte", 1)]
    [InlineData("cp949 pasted", 2)]
    [InlineData("one byte too many at the end", 1)]
    [InlineData("with a mark", 1)]
    [InlineData("with a mark and hardly a letter", 2)]
    public void DamagedUtf8IsReadAsUtf8AndToldAndNeverWritten(string how, int damaged)
    {
        byte[] bytes = Damage(how);
        string path = root.Folder.File("안내.txt");
        File.WriteAllBytes(path, bytes);
        root.Recipe(path);

        var read = root.Reader.TextRead(path);
        Assert.Equal((bytes[0] == 0xEF ? "utf-8-bom" : "utf-8", (int?)damaged), (read.Encoding, read.DamagedBytes));
        if (!how.EndsWith("a letter")) Assert.Contains("둘째 줄은 조금 더 길게 쓴다", read.Text);
        Assert.Contains('�', read.Text);
        Assert.Contains($"{damaged} damaged byte{(damaged == 1 ? "" : "s")}", read.Note);

        string refused = Assert.Throws<McpException>(() => root.Tools.TextWrite(path, "새 글")).Message;
        Assert.Contains(path, refused);
        Assert.Contains($"{damaged} damaged byte{(damaged == 1 ? "" : "s")}", refused);
        Assert.Contains("editor", refused);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.False(Directory.Exists(root.Mcp + @"\backup"));

        File.WriteAllBytes(root.Folder.File(@"Admin\Mcp\recipes\01.주일예배.md"), bytes);
        var recipe = root.Reader.RecipeGet("01.주일예배");
        Assert.Equal(read.Text, recipe.Markdown);
        Assert.Contains($"{damaged} damaged byte", recipe.Note);
        Assert.Contains("01.주일예배.md", recipe.Note);
        File.WriteAllBytes(root.Folder.File(@"Admin\Mcp\recipes\일반예배.md"), bytes);
        root.Folder.File(@"Admin\WorshipLists\Json\새 예배.json", "{}");
        Assert.Contains($"{damaged} damaged byte", root.Reader.RecipeGet("새 예배").Note);
    }

    // Not damaged, or not UTF-8: read and written as before, without a word.
    [Theory]
    [InlineData("cp949", Words)]
    [InlineData("cp949", "가")]
    [InlineData("cp949", "각")]
    [InlineData("cp949", "한글이 하나도 UTF-8로 읽히지 않는 글")]
    [InlineData("utf-8", "")]
    [InlineData("utf-8", "plain")]
    [InlineData("utf-8", "바뀐 자리 � 는 글자다")]
    [InlineData("utf-8-bom", Words)]
    [InlineData("utf-8-bom", "")]
    public void OtherTextIsAsBefore(string encoding, string words)
    {
        Encoding of = encoding == "cp949" ? Encoding.GetEncoding(949) : new UTF8Encoding(false);
        byte[] mark = encoding == "utf-8-bom" ? [0xEF, 0xBB, 0xBF] : [];
        string path = root.Folder.File("안내.txt");
        File.WriteAllBytes(path, [.. mark, .. of.GetBytes(words)]);
        root.Recipe(path);
        var read = root.Reader.TextRead(path);
        Assert.Equal((encoding, words, (int?)null, (string?)null), (read.Encoding, read.Text, read.DamagedBytes, read.Note));
        Assert.Equal(encoding, root.Tools.TextWrite(path, "새 글").Encoding);
        Assert.Equal([.. mark, .. of.GetBytes("새 글")], File.ReadAllBytes(path));
    }

    // As many Hangul letters as damaged places is not more: C1 EA B0 A1 is two letters of cp949, and by UTF-8 one damaged byte and 가.
    [Fact]
    public void AsManyHangulLettersAsDamagedPlacesIsCp949()
    {
        string path = root.Folder.File("짧은 글.txt");
        File.WriteAllBytes(path, [0xC1, 0xEA, 0xB0, 0xA1]);
        Assert.Equal(("cp949", Encoding.GetEncoding(949).GetString([0xC1, 0xEA, 0xB0, 0xA1])), (root.Reader.TextRead(path).Encoding, root.Reader.TextRead(path).Text));
        File.WriteAllBytes(path, [0xC1, 0xEA, 0xB0, 0xA1, 0xEA, 0xB0, 0xA1]);
        Assert.Equal(("utf-8", 1), (root.Reader.TextRead(path).Encoding, root.Reader.TextRead(path).DamagedBytes));
    }

    // No Korean text in cp949 is taken for damaged UTF-8.
    [Fact]
    public void RandomKoreanTextInCp949StaysCp949()
    {
        var cp949 = Encoding.GetEncoding(949);
        var random = new Random(122);
        for (int i = 0; i < 20_000; i++)
        {
            string text = string.Concat(Enumerable.Range(0, random.Next(1, 30)).Select(_ => random.Next(6) == 0 ? ' ' : (char)random.Next('가', '힣' + 1)));
            byte[] bytes = cp949.GetBytes(text);
            try { new UTF8Encoding(false, true).GetCharCount(bytes); continue; } // (a very short text can be both: UTF-8 wins, as ever)
            catch (DecoderFallbackException) { }
            Assert.Equal("cp949", ReadTools.DetectEncoding(bytes).Name);
        }
    }

    [Fact]
    public void APictureIsNotTakenThroughALinkIntoTheServersFolder()
    {
        string deck = TestDecks.Sermon(root.Folder), sha = Bytes.Sha(deck);
        root.Recipe(deck);
        string down = root.Folder.File(@"Admin\Mcp\downloads\20261225-100000-aaaaaa\a.jpg"), link = Path.Combine(root.Path, "링크");
        TestPictures.Write(down, 400, 200);
        ServiceFileEditTests.Junction(link, Path.GetDirectoryName(down)!);
        string scores = Path.GetDirectoryName(root.Folder.File(@"Admin\Mcp\scores\20261225-100000-aaaaaa\slide-001.png"))!, drawn = Path.Combine(root.Path, "악보 링크");
        TestPictures.Write(Path.Combine(scores, "slide-001.png"), 400, 200, jpeg: false);
        ServiceFileEditTests.Junction(drawn, scores);
        string plain = Directory.CreateDirectory(Path.Combine(root.Path, "사진")).FullName, other = Path.Combine(root.Path, "사진 링크");
        TestPictures.Write(Path.Combine(plain, "a.jpg"), 400, 200);
        ServiceFileEditTests.Junction(other, plain);
        try
        {
            string refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: Path.Combine(link, "a.jpg"))])).Message;
            Assert.Contains("goes through a link into a server's own folder", refused);
            Assert.Equal(sha, Bytes.Sha(deck));
            Assert.Equal(0, DeckLimits.PictureBytes([Path.Combine(link, "a.jpg")])); // not even looked at
            // A drawn score is taken by any way, and a link to another folder of this PC is fine.
            Assert.Single(root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: Path.Combine(drawn, "slide-001.png"))]).Slides[0].Pictures!);
            Assert.Equal(2, root.Tools.PptxEdit(deck, [new("insert_picture", 1, Picture: Path.Combine(other, "a.jpg"))]).Slides[0].Pictures!.Count);
        }
        finally { foreach (string made in new[] { link, drawn, other }) Directory.Delete(made); }
    }

    // The slide before may be a photo without a caption: the typeface is then the one of the nearest slide that has one.
    [Fact]
    public void EveryCaptionHasTheDecksTypeface()
    {
        string deck = TestDecks.Sermon(root.Folder), photo = TestPictures.Write(root.Folder.File(@"사진\a.jpg"), 400, 200);
        root.Recipe(deck);
        root.Tools.PptxEdit(deck, [new("picture_slide", After: 2, Picture: photo), new("picture_slide", After: 3, Picture: photo), new("picture_slide", After: 4, Picture: photo, Caption: "셋째 사진"),
            new("picture_slide", After: 0, Picture: photo), new("picture_slide", After: 1, Picture: photo, Caption: "앞 사진")]);
        var captions = PptxReader.Read(deck).Slides.SelectMany(s => s.Shapes).Where(s => s.Name.StartsWith("Caption ")).ToList();
        Assert.Equal(["앞 사진", "셋째 사진"], captions.Select(s => s.Paragraphs[0].Text));
        Assert.All(captions, s => Assert.Equal(("다음_SemiBold", "다음_SemiBold"), (s.Paragraphs[0].Format!.Latin, s.Paragraphs[0].Format!.EastAsian)));
    }

    [Fact]
    public void ANullEntryIsRefusedInWords()
    {
        const string List = "04.성탄예배";
        string service = Directory.CreateDirectory(Path.Combine(root.Path, "성탄")).FullName, deck = TestDecks.Sermon(root.Folder), sha = Bytes.Sha(deck);
        root.Recipe(deck);
        root.Folder.File($@"Admin\Mcp\recipes\{List}.json", JsonSerializer.Serialize(new { serviceFolder = service }));
        root.Jobs.Now = () => new(2026, 12, 25);
        string made = Assert.Throws<McpException>(() => new WebTools(root.Root, root.Jobs).PictureDeckCreate(List, [null!], @"2026\a.pptx", true)).Message;
        Assert.Contains("Picture 1 is empty", made);
        Assert.Contains("Nothing was added", made);
        Assert.Empty(Directory.GetFileSystemEntries(service));
        string edited = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("delete_slide", 1), null!])).Message;
        Assert.Contains("Operation 2 is empty", edited);
        Assert.Contains("No operations", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, null!)).Message);
        Assert.Equal(sha, Bytes.Sha(deck));
    }
}
