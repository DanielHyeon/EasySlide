using System.Text;
using System.Text.Json;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using Xunit;
using A = DocumentFormat.OpenXml.Drawing;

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

    // Text too short for that count: what is no cp949 either is damaged. Hangul letters are counted against places, not bytes, and single letters count too
    // (the last two are valid cp949, so only the count tells).
    [Theory]
    [InlineData("광고", 1, 2)]
    [InlineData("‘Silent Night’", 1, 2)]
    [InlineData("恩惠", 1, 2)]
    [InlineData("각각각", 1, 2)]
    [InlineData("각ㄱ각", 1, 2)]
    public void AShortDamagedFileIsToldAndNeverWritten(string words, int cut, int damaged)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(words)[..^cut];
        AssertDamaged(bytes, "utf-8", damaged, words[..^1] + "\uFFFD");
    }

    // Neither sound UTF-8 nor sound cp949: the reading with fewer damaged places is shown, and the file is not written.
    [Fact]
    public void ACutCp949FileIsReadAsCp949AndNotWritten()
    {
        byte[] sound = Encoding.GetEncoding(949).GetBytes("하늘색 연필 세 자루"), bytes = [.. sound, 0xC7];
        AssertDamaged(bytes, "cp949", 1, "하늘색 연필 세 자루\uFFFD");
        AssertDamaged([.. sound, 0xC7, .. "\r\n"u8, .. sound, 0xC7], "cp949", null, "하늘색 연필 세 자루\uFFFD\n하늘색 연필 세 자루\uFFFD", places: 2); // (the half letter takes the next byte with it)
    }

    // One place in each reading (cp949: 愿묎 and a mark).
    [Fact]
    public void AsManyDamagedPlacesInBothReadingsIsShownAsUtf8()
    {
        byte[] bytes = Encoding.UTF8.GetBytes("광고")[..^1];
        Assert.Equal(1, Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, new DecoderReplacementFallback("\uFFFD")).GetString(bytes).Count(c => c == '\uFFFD'));
        AssertDamaged(bytes, "utf-8", 2, "광\uFFFD");
    }

    // More Hangul letters than damaged places say UTF-8, also where cp949 would give fewer marks between its wrong letters.
    [Fact]
    public void DamagedUtf8WithHangulIsShownAsUtf8WhateverCp949Gives()
    {
        int fewer = 0;
        var random = new Random(949);
        var cp949 = Encoding.GetEncoding(949, EncoderFallback.ExceptionFallback, new DecoderReplacementFallback("\uFFFD"));
        for (int i = 0; i < 2_000; i++)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Range(0, 10).Select(_ => (char)random.Next('가', '힣' + 1))));
            bytes[random.Next(bytes.Length)] = 0xFF;
            string utf8 = Encoding.UTF8.GetString(bytes);
            Assert.Equal("utf-8", ReadTools.DetectEncoding(bytes).Name);
            if (cp949.GetString(bytes).Count(c => c == '\uFFFD') is > 0 and var marks && marks < utf8.Count(c => c == '\uFFFD')) fewer++;
        }
        Assert.True(fewer > 0);
    }

    [Theory]
    [InlineData("utf-16le-bom", "an odd byte", 1)]
    [InlineData("utf-16be-bom", "an odd byte", 1)]
    [InlineData("utf-16le-bom", "a first half", 2)]
    [InlineData("utf-16be-bom", "a first half", 2)]
    [InlineData("utf-16le-bom", "a second half", 2)]
    [InlineData("utf-16be-bom", "a second half", 2)]
    [InlineData("utf-16le-bom", "a first half before a letter", 2)]
    [InlineData("utf-16le-bom", "a first half at the end", 2)]
    [InlineData("utf-16le-bom", "two first halves", 2)]
    [InlineData("utf-16le-bom", "half a letter pair", 3)]
    public void DamagedUtf16IsToldAndNeverWritten(string encoding, string how, int damaged)
    {
        const string start = "하늘색 연필", end = "😀 끝";
        Encoding of = encoding == "utf-16le-bom" ? Encoding.Unicode : Encoding.BigEndianUnicode;
        byte[] Unit(ushort u) => encoding == "utf-16le-bom" ? [(byte)u, (byte)(u >> 8)] : [(byte)(u >> 8), (byte)u];
        byte[] head = [.. of.GetPreamble(), .. of.GetBytes(start)], tail = of.GetBytes(end);
        var (bytes, text) = how switch
        {
            "an odd byte" => ((byte[])[.. head, .. tail, 0x41], start + end + "\uFFFD"),
            "a first half" => ([.. head, .. Unit(0xD83D), .. tail], start + "\uFFFD" + end),
            "a second half" => ([.. head, .. Unit(0xDE00), .. tail], start + "\uFFFD" + end),
            "a first half before a letter" => ([.. head, .. Unit(0xD83D), .. of.GetBytes("끝")], start + "\uFFFD끝"),
            "a first half at the end" => ([.. head, .. Unit(0xD83D)], start + "\uFFFD"),
            "two first halves" => ([.. head, .. Unit(0xD83D), .. Unit(0xD83D), .. Unit(0xDE00)], start + "\uFFFD😀"),
            _ => ([.. head, .. Unit(0xD83D), 0x00], start + "\uFFFD") // (the decoder gives one or two marks for the last three bytes)
        };
        AssertDamaged(bytes, encoding, damaged, how == "half a letter pair" ? null : text);
    }

    private void AssertDamaged(byte[] bytes, string encoding, int? damaged, string? text, int places = 1)
    {
        string path = root.Folder.File("안내.txt");
        File.WriteAllBytes(path, bytes);
        root.Recipe(path);
        var read = root.Reader.TextRead(path);
        Assert.Equal(encoding, read.Encoding);
        if (damaged is not null) Assert.Equal(damaged, read.DamagedBytes);
        if (text is not null) Assert.Equal(text, read.Text);
        Assert.Contains('\uFFFD', read.Text);
        string kind = encoding.StartsWith("utf-16") ? "UTF-16" : encoding == "cp949" ? "cp949 (Korean ANSI)" : "UTF-8", said = $"is {kind} text with {read.DamagedBytes} damaged byte";
        if (text is not null) Assert.Contains($" in {places} place{(places == 1 ? "" : "s")}.", read.Note);
        Assert.Contains($"shown as {kind}", read.Note);
        Assert.Contains(said, read.Note);
        Assert.Contains($"encoding set to {kind} by hand", read.Note);
        string refused = Assert.Throws<McpException>(() => root.Tools.TextWrite(path, read.Text)).Message;
        Assert.Contains(said, refused);
        Assert.Contains($"encoding set to {kind} by hand", refused);
        Assert.Contains("backup", refused);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.False(Directory.Exists(root.Mcp + @"\backup"));
    }

    // Letters of two halves, a letter that is the damage mark itself, line ends: not damaged, and the same bytes again.
    [Theory]
    [InlineData("utf-16le-bom")]
    [InlineData("utf-16be-bom")]
    public void SoundUtf16ComesBackByteForByte(string encoding)
    {
        Encoding of = encoding == "utf-16le-bom" ? Encoding.Unicode : Encoding.BigEndianUnicode;
        string path = root.Folder.File("안내.txt"), words = "😀하늘색 연필 \uFFFD 𝄞\r\n둘째 줄😀";
        byte[] bytes = [.. of.GetPreamble(), .. of.GetBytes(words)];
        File.WriteAllBytes(path, bytes);
        root.Recipe(path);
        var read = root.Reader.TextRead(path);
        Assert.Equal((encoding, words, (int?)null, (string?)null), (read.Encoding, read.Text, read.DamagedBytes, read.Note));
        Assert.False(root.Tools.TextWrite(path, read.Text).Changed);
        Assert.True(root.Tools.TextWrite(path, read.Text + "끝").Changed);
        Assert.Equal([.. bytes, .. of.GetBytes("끝")], File.ReadAllBytes(path));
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

    // The first slide has another typeface than the slide right before the photo.
    [Fact]
    public void ACaptionTakesTheTypefaceOfTheNearestSlide()
    {
        string deck = TestDecks.Sermon(root.Folder), photo = TestPictures.Write(root.Folder.File(@"사진\a.jpg"), 400, 200);
        using (var d = PresentationDocument.Open(deck, true))
            foreach (var face in d.Slide(1).Slide!.Descendants<A.TextFontType>()) face.Typeface = "맑은 고딕";
        root.Recipe(deck);
        root.Tools.PptxEdit(deck, [new("picture_slide", After: 2, Picture: photo, Caption: "사진")]);
        var caption = PptxReader.Read(deck).Slides[2].Shapes.Single(s => s.Name.StartsWith("Caption "));
        Assert.Equal("다음_SemiBold", caption.Paragraphs[0].Format!.Latin);
    }

    // The box of a caption is as high as the lines picture_slide made it for; set_text puts no more lines into it.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void ACaptionTakesNoMoreLinesThanItsBoxWasMadeFor(int made)
    {
        string deck = TestDecks.Sermon(root.Folder), photo = TestPictures.Write(root.Folder.File(@"사진\a.jpg"), 400, 200);
        string line = string.Concat(Enumerable.Repeat("긴 설명 ", 6)).Trim(), two = string.Concat(Enumerable.Repeat("긴 설명 ", 12)).Trim(), three = string.Concat(Enumerable.Repeat("긴 설명 ", 30)).Trim();
        root.Recipe(deck);
        root.Tools.PptxEdit(deck, [new("picture_slide", After: 0, Picture: photo, Caption: made == 1 ? "사진" : two)]);
        uint id = PptxReader.Read(deck).Slides[0].Shapes.Single().Id;
        PptxOperation Say(params string[] lines) => new("set_text", 1, id, [.. lines.Select(l => JsonSerializer.SerializeToElement(l))]);
        string sha = Bytes.Sha(deck);
        foreach (string[] lines in made == 1 ? [[two], [three], ["하나", "둘"], ["하나\n둘"]] : new string[][] { [three], ["하나", "둘", "셋"], ["하나\n둘\n셋"], [two, "둘"] })
        {
            string message = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [Say(lines)])).Message;
            Assert.Contains($"was made for {(made == 1 ? "one line" : "two lines")}", message);
            Assert.Contains("Delete the slide and make it again with picture_slide and the new caption", message);
        }
        Assert.Contains("more than two lines", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [new("picture_slide", After: 0, Picture: photo, Caption: three)])).Message);
        Assert.Equal(sha, Bytes.Sha(deck));
        root.Tools.PptxEdit(deck, [Say(line)]);
        if (made == 2) foreach (string[] lines in new string[][] { [two], ["하나", "둘"] }) root.Tools.PptxEdit(deck, [Say(lines)]);
        // A box made higher by hand has room for two; a box of another name, and the caption once the picture is gone, keep no limit.
        void Change(Action<DocumentFormat.OpenXml.Presentation.Shape> change) { using var d = PresentationDocument.Open(deck, true); change(DesignDecks.Shape(d.Slide(1), id)); }
        Change(s => s.ShapeProperties!.Transform2D!.Extents!.Cy = 3_000_000);
        root.Tools.PptxEdit(deck, [Say("하나", "둘")]);
        Assert.Contains("was made for two lines", Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [Say("하나", "둘", "셋")])).Message);
        Change(s => s.NonVisualShapeProperties!.NonVisualDrawingProperties!.Name = "내 글");
        root.Tools.PptxEdit(deck, [Say("하나", "둘", "셋")]);
        Change(s => s.NonVisualShapeProperties!.NonVisualDrawingProperties!.Name = $"Caption {id}");
        root.Tools.PptxEdit(deck, [new("remove_picture", 1, PptxReader.Read(deck).Slides[0].Pictures![0].ShapeId), Say("하나", "둘", "셋")]);
    }

    // A box no wider than its margins (228600 EMU on this slide) holds one letter in a line; the measuring once never ended there.
    [Theory]
    [InlineData(-5)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(228600)]
    [InlineData(228601)]
    [InlineData(240000)]
    [InlineData(300000)]
    public void ACaptionInAVeryNarrowBoxIsMeasuredInTime(int width)
    {
        string deck = TestDecks.Sermon(root.Folder), photo = TestPictures.Write(root.Folder.File(@"사진\a.jpg"), 400, 200);
        root.Recipe(deck);
        string Edit(params PptxOperation[] operations)
        {
            string? answer = null;
            var thread = new Thread(() =>
            {
                try { root.Tools.PptxEdit(deck, operations); answer = "taken"; }
                catch (Exception e) { answer = e is McpException ? e.Message : e.ToString(); }
            }) { IsBackground = true };
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "No answer in 20 s.");
            return answer!;
        }

        Assert.Equal("taken", Edit(new PptxOperation("picture_slide", After: 0, Picture: photo, Caption: "설명")));
        uint id = PptxReader.Read(deck).Slides[0].Shapes.Single().Id;
        using (var d = PresentationDocument.Open(deck, true)) DesignDecks.Shape(d.Slide(1), id).ShapeProperties!.Transform2D!.Extents!.Cx = width;
        Assert.Contains("about 1 Korean letters fit", Edit(new PptxOperation("set_text", 1, id, [JsonSerializer.SerializeToElement("가나")])));
        Assert.Equal("taken", Edit(new PptxOperation("set_text", 1, id, [JsonSerializer.SerializeToElement("가")])));

        // picture_slide's own box: the slide less its margins, on a slide that leaves this width.
        using (var d = PresentationDocument.Open(deck, true))
        {
            var size = d.PresentationPart!.Presentation!.SlideSize!;
            size.Cx = width + 2 * (size.Cy! / 20);
        }
        string sha = Bytes.Sha(deck);
        PptxOperation Slide(string caption) => new("picture_slide", After: 0, Picture: photo, Caption: caption);
        Assert.Contains(width > 0 ? "about 2 Korean letters fit" : "no room for a picture", Edit(Slide("설명글")));
        Assert.Equal(sha, Bytes.Sha(deck));
        if (width > 0) Assert.Equal("taken", Edit(Slide("설명")));
        else Assert.Contains("no room for a picture", Edit(Slide("설명")));
    }

    [Fact]
    public void AListWithoutRowsIsRefusedInWords()
    {
        string file = root.Folder.File("글.txt", "글"), list = root.List(new Axicultus.Module.ServiceListEntry("T1", file, "", ""));
        root.Folder.File(@"Admin\Mcp\recipes\01.주일예배.json", "{}");
        string sha = Bytes.Sha(list), stamp = root.Reader.ServiceListGet("01.주일예배").Stamp;
        foreach (ListRowInput[]? rows in new ListRowInput[]?[] { null, [] })
            Assert.Contains("No rows given", Assert.Throws<McpException>(() => root.Tools.ServiceListSave("01.주일예배", stamp, rows!)).Message);
        Assert.Equal(sha, Bytes.Sha(list));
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
