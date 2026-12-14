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
        var plan = ScoreLayout.Plan(MusicXmlScore.Parse(unfolded).Measures, [0], compact: false, 17);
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
        Assert.Equal("0", Assert.Single(style.Elements("showHeader")).Value);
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
            .Select(size => ScoreLayout.Plan(measures, [0], compact: false, size).LineStarts.Count).ToList();
        Assert.Equal(3, lines[11 - ScoreLyrics.MinSize]);
        Assert.Equal(6, lines[17 - ScoreLyrics.MinSize]);
        for (int i = 1; i < lines.Count; i++) Assert.True(lines[i] >= lines[i - 1], $"size {i + ScoreLyrics.MinSize}: {lines[i]} lines, fewer than {lines[i - 1]}");
        // Bars without lyrics are planned as before.
        Assert.Equal(3, ScoreLayout.Plan(Scores.Parse(Scores.Xml("4/4", Enumerable.Repeat("C4:e D4:e E4:e F4:e G4:e F4:e E4:e D4:e", 6).ToArray())).Measures, [0], compact: false, 30).LineStarts.Count);
    }

    [Fact]
    public void AVerseStillStartsOnANewSlideAndTheLastLineIsNotOneBarAlone()
    {
        // At 11 points two of these bars fit a line: verse 1 has five bars, verse 2 four.
        var plan = ScoreLayout.Plan(SungEighths(9), [0, 5], compact: false, 11);
        Assert.Contains(5, plan.SlideStarts);
        Assert.Equal([1, plan.SlideStarts.ToList().IndexOf(5) + 1], plan.VerseSlides);
        Assert.Equal(3, plan.LineStarts.Count(s => s < 5));
        Assert.True(5 - plan.LineStarts.Last(s => s < 5) >= 2);
    }

    [MuseScoreFact]
    public async Task TheLyricsAreDrawnInTheBoldFaceWhereMuseScorePutThem()
    {
        using var folder = new TempFolder();
        var document = Scores.Parse(Scores.Xml("4/4", ScoreToolsTests.Melody)).Document;
        string syllables = "주님의크신은혜로우리모두구원받아영원토록찬양하리";
        int k = 0;
        foreach (var note in document.Descendants("note"))
            note.Add(new XElement("lyric", new XAttribute("number", 1), new XElement("syllabic", "single"), new XElement("text", syllables[k++ % syllables.Length].ToString())));
        string xml = folder.File("melody.musicxml", document.ToString());
        // No settings file: the default size, 17.
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        var answer = await new ScoreTools(root).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx");
        var deck = JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;

        Assert.Equal("Malgun Gothic Bold (MALGUNBD.TTF)", deck.LyricDrawing.Face, ignoreCase: true);
        Assert.Equal((17, k), (deck.LyricDrawing.Size, deck.LyricDrawing.Syllables));
        Assert.Empty(deck.LyricDrawing.Problems);
        Assert.True(deck.LyricDrawing.SmallestGapEm > 0);
        Assert.Empty(deck.Warnings);
        var lyric = XDocument.Load(deck.UnfoldedMusicXml).Root!.Element("defaults")!.Element("lyric-font")!;
        Assert.Equal(("17", "bold"), ((string?)lyric.Attribute("font-size"), (string?)lyric.Attribute("font-weight")));
        Assert.Equal(17, JsonDocument.Parse(File.ReadAllText(Path.Combine(deck.Folder, "deck.json"))).RootElement.GetProperty("lyricDrawing").GetProperty("size").GetInt32());
    }
}
