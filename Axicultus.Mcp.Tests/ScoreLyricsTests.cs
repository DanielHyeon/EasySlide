using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The lyrics in Malgun Gothic Bold at the size of setting scoreLyricSize, and the plan that makes room for them.</summary>
public class ScoreLyricsTests
{
    [Theory]
    [InlineData("6", 6)]
    [InlineData("30", 30)]
    [InlineData("20", 20)]
    [InlineData("\"13\"", 13)]
    public void TheLyricSizeComesFromTheSettingsFile(string value, int expected)
    {
        using var folder = new TempFolder();
        folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreLyricSize": {{value}} }""");
        Assert.Equal(expected, ScoreLyrics.SizeSetting(new DataRoot(folder.Path)));
    }

    [Theory]
    [InlineData("5")]
    [InlineData("31")]
    [InlineData("-15")]
    [InlineData("15.5")]
    [InlineData("\"large\"")]
    [InlineData("true")]
    [InlineData("null")]
    [InlineData("[17]")]
    public void ALyricSizeOutOfRangeOrUnreadableGivesTheDefault(string value)
    {
        using var folder = new TempFolder();
        folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreLyricSize": {{value}} }""");
        Assert.Equal(ScoreLyrics.DefaultSize, ScoreLyrics.SizeSetting(new DataRoot(folder.Path)));
    }

    [Fact]
    public void WithoutTheSettingTheLyricSizeIs17()
    {
        Assert.Equal(17, ScoreLyrics.DefaultSize);
        using var folder = new TempFolder();
        Assert.Equal(ScoreLyrics.DefaultSize, ScoreLyrics.SizeSetting(new DataRoot(folder.Path)));
        folder.File(@"Admin\Mcp\service-prep.json", """{ "scoreBackgroundWash": 40 }""");
        Assert.Equal(ScoreLyrics.DefaultSize, ScoreLyrics.SizeSetting(new DataRoot(folder.Path)));
    }

    [Fact]
    public void TheBoldFaceIsMalgunGothicsOwnBoldFile()
    {
        // Not the regular face thickened by WPF: the bold font file, without simulation.
        Assert.Equal("malgunbd.ttf", Path.GetFileName(ScoreLyrics.BoldFace())?.ToLowerInvariant());
        Assert.True(ScoreLyrics.Width("가") > 0.8 && ScoreLyrics.Width("가") < 1);
    }

    [Fact]
    public void TheMusicXmlHandedToMuseScoreAsksForBoldLyricsAtTheSizeWithRoomBetweenTheLines()
    {
        var unfolded = Scores.Parse(Scores.Xml("4/4", "C4:w", "C4:w")).Document;
        var plan = ScoreLayout.Plan(MusicXmlScore.Parse(unfolded).Measures, [0], 17);
        var defaults = ScoreDeck.ProjectionCopy(unfolded, plan, 17).Root!.Element("defaults")!;
        var lyric = defaults.Element("lyric-font")!;
        Assert.Equal(("Malgun Gothic", "17", "bold"), ((string?)lyric.Attribute("font-family"), (string?)lyric.Attribute("font-size"), (string?)lyric.Attribute("font-weight")));
        // The word font (tempo words, chord symbols) is as before.
        Assert.Equal("9", (string?)defaults.Element("word-font")!.Attribute("font-size"));
        Assert.Equal("102", defaults.Element("system-layout")!.Element("system-distance")!.Value);
        Assert.Equal(90, ScoreDeck.SystemDistance(11));
        Assert.Equal(128, ScoreDeck.SystemDistance(30));
    }

    [Theory]
    [InlineData(true, "255")]
    [InlineData(false, "0")]
    public void TheStyleInsideTheMsczAsksForBoldLyricsAtTheSize(bool white, string color)
    {
        using var folder = new TempFolder();
        string mscz = folder.File("score.mscz");
        using (var zip = ZipFile.Open(mscz, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("score_style.mss").Open()))
            writer.Write("""<museScore version="4.60"><Style><lyricsOddFontSize>11</lyricsOddFontSize><lyricsOddFontStyle>0</lyricsOddFontStyle><showHeader>1</showHeader></Style></museScore>""");
        ScoreDeck.SetStyle(mscz, 17, white);

        XElement style;
        using (var zip = ZipFile.OpenRead(mscz))
        using (var stream = zip.GetEntry("score_style.mss")!.Open())
            style = XDocument.Load(stream).Root!.Element("Style")!;
        foreach (string side in new[] { "Odd", "Even" })
        {
            Assert.Equal("17", Assert.Single(style.Elements($"lyrics{side}FontSize")).Value);
            Assert.Equal("1", Assert.Single(style.Elements($"lyrics{side}FontStyle")).Value);
            var c = Assert.Single(style.Elements($"lyrics{side}Color"));
            Assert.Equal((color, color, color, "255"), ((string?)c.Attribute("r"), (string?)c.Attribute("g"), (string?)c.Attribute("b"), (string?)c.Attribute("a")));
        }
        Assert.Equal("1.02", style.Element("lyricsMinDistance")!.Value);
        Assert.Equal("0", Assert.Single(style.Elements("enableIndentationOnFirstSystem")).Value); // the first line is not indented
        Assert.Equal(("1.2", "0.8", "1"), (Assert.Single(style.Elements("measureSpacing")).Value, Assert.Single(style.Elements("barNoteDistance")).Value,
            Assert.Single(style.Elements("noteBarDistance")).Value));
        Assert.Equal("0", Assert.Single(style.Elements("showHeader")).Value);
    }

    [Fact]
    public void TheSyllablesOfAWordArePulledTowardItsCentreByAtMostTheLimit()
    {
        // em 10: a three-syllable word with gaps of 5 em, a one-syllable word, a two-syllable word with gaps of 0.3 em.
        (double, double)[] boxes = [(0, 10), (60, 70), (120, 130), (140, 150), (160, 170), (173, 183)];
        bool[] starts = [true, false, false, true, true, false];
        var moves = ScoreLyrics.Pull(boxes, starts, 10);
        Assert.All(moves, m => Assert.True(Math.Abs(m) <= ScoreLyrics.PullEm * 10 + 1e-9));
        Assert.Equal(ScoreLyrics.PullEm * 10, moves[0], 9); // toward the centre (65), as far as allowed
        Assert.Equal(0, moves[1], 9);                       // the middle syllable is at the centre
        Assert.Equal(-ScoreLyrics.PullEm * 10, moves[2], 9);
        Assert.Equal(0.0, moves[3]);                          // a one-syllable word does not move
        // Gap 0.3 em closes to 0.1 em: each moves 1 toward the other (centre 171.5).
        Assert.Equal((1.0, -1.0), (Math.Round(moves[4], 9), Math.Round(moves[5], 9)));
        // Gaps between words only grow; gaps inside a word stay at least 0.1 em.
        var after = boxes.Select((b, i) => (Left: b.Item1 + moves[i], Right: b.Item2 + moves[i])).ToArray();
        for (int i = 1; i < boxes.Length; i++)
        {
            double before = boxes[i].Item1 - boxes[i - 1].Item2, now = after[i].Left - after[i - 1].Right;
            if (starts[i]) Assert.True(now >= before - 1e-9, $"gap {i} between words shrank");
            else Assert.True(now >= Math.Min(before, ScoreLyrics.WordSpacingEm * 10) - 1e-9, $"gap {i} inside a word below 0.1 em");
        }
    }

    [Fact]
    public void APullNeverClosesAGapInsideAWordBelowWhatItWasOrPushesSyllablesOutward()
    {
        // Syllables already closer than 0.1 em do not move apart or together; a smaller limit moves less.
        Assert.Equal(new double[] { 0, 0 }, ScoreLyrics.Pull([(0, 10), (10.5, 20.5)], [true, false], 10));
        var small = ScoreLyrics.Pull([(0, 10), (60, 70)], [true, false], 10, pull: 0.25);
        Assert.Equal((2.5, -2.5), (small[0], small[1]));
        // An uneven word: the far syllable moves the most, never past its neighbour.
        var moves = ScoreLyrics.Pull([(0, 10), (11, 21), (60, 70)], [true, false, false], 10);
        Assert.True(moves[0] >= 0 && moves[1] >= 0 && moves[2] <= 0);
        Assert.True(11 + moves[1] - (10 + moves[0]) >= 1 - 1e-9);
    }

    [Fact]
    public void AnExtenderFollowsItsSyllableAndIsShortenedOrDropped()
    {
        // The syllable moved 3 to the right: the line starts 3 later and is kept clear of the next syllable.
        var line = Assert.Single(ScoreLyrics.Extender(12, 40, 3, [(36, 50)], 2.5));
        Assert.Equal((15.0, 36.0), line);
        // Too short after the move: not drawn.
        Assert.Empty(ScoreLyrics.Extender(12, 20, 4, [(18, 30)], 2.5));
        Assert.All(ScoreLyrics.Extender(12, 40, -2, [], 2.5), piece => Assert.True(piece.To > piece.From));
    }

    /// <summary>Bars of eight eighth notes, each note with a one-syllable word.</summary>
    private static IReadOnlyList<ScoreMeasure> SungEighths(int bars)
    {
        var document = Scores.Parse(Scores.Xml("4/4", Enumerable.Repeat("C4:e D4:e E4:e F4:e G4:e F4:e E4:e D4:e", bars).ToArray())).Document;
        foreach (var note in document.Descendants("note"))
            note.Add(new XElement("lyric", new XAttribute("number", 1), new XElement("syllabic", "single"), new XElement("text", "가")));
        return MusicXmlScore.Parse(document).Measures;
    }

    [Fact]
    public void LargerLyricsPutFewerBarsOnALine()
    {
        var measures = SungEighths(6);
        var lines = Enumerable.Range(ScoreLyrics.MinSize, ScoreLyrics.MaxSize - ScoreLyrics.MinSize + 1)
            .Select(size => ScoreLayout.Plan(measures, [0], size).LineStarts.Count).ToList();
        Assert.True(lines[0] < lines[^1], $"{lines[0]} lines at 6 points, {lines[^1]} at 30");
        for (int i = 1; i < lines.Count; i++) Assert.True(lines[i] >= lines[i - 1], $"size {i + ScoreLyrics.MinSize}: {lines[i]} lines, fewer than {lines[i - 1]}");
        // Bars without lyrics do not depend on the size.
        var bare = Scores.Parse(Scores.Xml("4/4", Enumerable.Repeat("C4:e D4:e E4:e F4:e G4:e F4:e E4:e D4:e", 6).ToArray())).Measures;
        Assert.Equal(ScoreLayout.Plan(bare, [0], 6).LineStarts, ScoreLayout.Plan(bare, [0], 30).LineStarts);
        Assert.Equal(3, ScoreLayout.Plan(bare, [0], 30).LineStarts.Count);
    }

    [Fact]
    public void AVerseStillStartsOnANewSlide()
    {
        var plan = ScoreLayout.Plan(SungEighths(9), [0, 5], 11);
        var verse2 = new Spot(5, Rational.Zero);
        Assert.Contains(verse2, plan.SlideStarts);
        Assert.Equal([1, plan.SlideStarts.ToList().IndexOf(verse2) + 1], plan.VerseSlides);
    }

    [MuseScoreFact]
    public async Task TheLyricsAreDrawnInTheBoldFaceWhereMuseScorePutThem()
    {
        using var folder = new TempFolder();
        // Words and phrases marked: no warning about either. 21 syllables (the tied note sings none).
        string xml = folder.File("melody.musicxml", Scores.Words(Scores.Xml("4/4", ScoreToolsTests.Melody), "주님의 크신 은혜/ 우리 모두 구원받아/ 영원토록 찬양"));
        int k = 21;
        // No settings file: the default size, 17.
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx");
        var deck = JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;

        Assert.Equal("Malgun Gothic Bold (MALGUNBD.TTF)", deck.LyricDrawing.Face, ignoreCase: true);
        Assert.Equal((17, k), (deck.LyricDrawing.Size, deck.LyricDrawing.Syllables));
        Assert.Empty(deck.LyricDrawing.Problems);
        Assert.True(deck.LyricDrawing.SmallestGapEm > 0);
        Assert.True(deck.LyricDrawing.SmallestGapInWordEm >= ScoreLyrics.WordSpacingEm - 0.01, $"{deck.LyricDrawing.SmallestGapInWordEm}");
        Assert.True(deck.LyricDrawing.SmallestGapBetweenWordsEm > deck.LyricDrawing.SmallestGapInWordEm);
        Assert.Empty(deck.Warnings);
        var lyric = XDocument.Load(deck.UnfoldedMusicXml).Root!.Element("defaults")!.Element("lyric-font")!;
        Assert.Equal(("17", "bold"), ((string?)lyric.Attribute("font-size"), (string?)lyric.Attribute("font-weight")));
        Assert.Equal(17, JsonDocument.Parse(File.ReadAllText(Path.Combine(deck.Folder, "deck.json"))).RootElement.GetProperty("lyricDrawing").GetProperty("size").GetInt32());
    }
}
