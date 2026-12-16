using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>Setting scoreWordGap: the space between words on a line is at least the setting, made by room before a word's
/// first note (the syllables stay under their notes), the lines it no longer fits split between words.</summary>
public class ScoreWordGapTests
{
    private static int WordGap(string? value)
    {
        using var folder = new TempFolder();
        if (value is not null) folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreWordGap": {{value}} }""");
        return ScoreLyrics.WordGapSetting(new DataRoot(folder.Path));
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("100", 100)]
    [InlineData("\"30\"", 30)]
    [InlineData("101", ScoreLyrics.DefaultWordGap)]
    [InlineData("-1", ScoreLyrics.DefaultWordGap)]
    [InlineData("40.5", ScoreLyrics.DefaultWordGap)]
    [InlineData("\"wide\"", ScoreLyrics.DefaultWordGap)]
    [InlineData(null, ScoreLyrics.DefaultWordGap)]
    public void TheWordGapComesFromTheSettingsFile(string? value, int expected) => Assert.Equal(expected, WordGap(value));

    // Ten notes, eight of them eighths: a line of one phrase.
    private const string Dense = "엎드려 절하세 주 나셨네/";

    private static MusicXmlScore DenseScore() =>
        Scores.Parse(Scores.Words(Scores.Xml("4/4", "C4:e D4:e E4:e F4:e G4:e A4:e G4:e F4:e", "E4:e D4:e C4:h."), Dense));

    [Fact]
    public void RoomBeforeAWordStartWidensItsLineAndALineThatNoLongerFitsIsSplitBetweenWords()
    {
        var measures = DenseScore().Measures;
        var spots = ScoreLayout.SyllableSpots(measures);
        var texts = ScoreLyrics.Texts(DenseScore());
        Assert.Equal(10, spots.Count);
        var bare = ScoreLayout.Plan(measures, [0]);
        var line = Assert.Single(bare.Lines);

        // A little room before 절 (syllable 3) widens the line by that much; room before the line's first note costs nothing.
        var some = ScoreLayout.Plan(measures, [0], room: new Dictionary<Spot, double> { [spots[3]] = 40, [spots[0]] = 500 });
        Assert.Equal(line.Width + 40, Assert.Single(some.Lines).Width, 6);

        // Much room before every word start: the line is split, and every line starts at a word start.
        var wordStarts = Enumerable.Range(1, 9).Where(i => texts[i].StartsWord).ToList();
        Assert.Equal([3, 6, 7], wordStarts);
        var much = ScoreLayout.Plan(measures, [0], room: wordStarts.ToDictionary(i => spots[i], _ => 150.0));
        Assert.True(much.Lines.Count > 1);
        Assert.All(much.Lines, l => Assert.True(texts[spots.IndexOf(l.Start)].StartsWord, $"line \"{l.Text}\" starts inside a word"));
        Assert.Equal(Dense.TrimEnd('/'), string.Join(" ", much.Lines.Select(l => l.Text)));
    }

    [Fact]
    public void TheRoomIsALeadingSpaceOfTheSegmentOfTheSyllablesChord()
    {
        using var folder = new TempFolder();
        string mscz = folder.File("score.mscz");
        static string Chord(string text) => $"<Chord><durationType>eighth</durationType><Lyrics><text>{text}</text></Lyrics><Note><pitch>60</pitch></Note></Chord>";
        using (var zip = ZipFile.Open(mscz, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("score.mscx").Open()))
            writer.Write($"""
                <museScore version="4.60"><Score><Staff id="1"><Measure><voice>{Chord("가")}{Chord("나")}<Rest><durationType>eighth</durationType></Rest>{Chord("다")}</voice></Measure></Staff></Score></museScore>
                """);
        LyricSyllable S(string text, bool starts) => new(text, starts);
        Assert.False(ScoreDeck.WordRoom(mscz, [S("가", true), S("나", false), S("라", true)], new Dictionary<int, double> { [2] = 1.5 })); // not the same syllables
        Assert.False(ScoreDeck.WordRoom(mscz, [S("가", true), S("나", false)], new Dictionary<int, double> { [1] = 1.5 })); // not as many
        Assert.True(ScoreDeck.WordRoom(mscz, [S("가", true), S("나", false), S("다", true)], new Dictionary<int, double> { [2] = 1.23456 }));

        XElement voice;
        using (var zip = ZipFile.OpenRead(mscz))
        using (var stream = zip.GetEntry("score.mscx")!.Open())
            voice = XDocument.Load(stream).Descendants("voice").Single();
        Assert.Equal(["Chord", "Chord", "Rest", "Chord", "Segment"], voice.Elements().Select(e => e.Name.LocalName));
        Assert.Equal("1.235", voice.Element("Segment")!.Element("leadingSpace")!.Value);
    }

    // wordPull: scoreWordPull, 0 unless a test is about how the pull and the gap meet.
    private static async Task<ScoreDeckResult> Draw(TempFolder folder, string name, string xml, int wordGap, string look, int wordPull = 0)
    {
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, name)).FullName);
        folder.File(Path.Combine(name, @"Admin\Mcp\service-prep.json"), $$"""{ "scoreWordGap": {{wordGap}}, "scoreWordPull": {{wordPull}} }""");
        var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx", look: look);
        return JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;
    }

    private static string Lines(ScoreDeckResult deck) => string.Join(" | ", deck.Lines.Select(s => $"{s.Slide}: {string.Join(" / ", s.Lines.Select(l => l.Text))}"));

    // Lines of eighths broken by width (no phrase marks), so filled: MuseScore's least distance between all syllables. Words
    // nearer than the setting get apart, the syllables under their notes, a line that no longer fits split between words; the
    // line breaks are the same in the three looks.
    [MuseScoreFact]
    public async Task LinesWithWordsTooNearGetThemApartTheSameInEveryLook()
    {
        using var folder = new TempFolder();
        string xml = folder.File("dense.musicxml", Scores.Words(Scores.Xml("4/4", [.. Enumerable.Repeat("C4:e D4:e E4:e F4:e G4:e F4:e E4:e D4:e", 4)]),
            "엎드려 절하세 엎드려 절하세 엎드려 절하세 엎드려 절하세 엎드려 절하세 주여"));
        var off = await Draw(folder, "off", xml, 0, ScoreLook.PlainName);
        Assert.Equal(new WordGapUsed(0, 0), off.WordGap);
        Assert.True(off.LyricDrawing.SmallestGapBetweenWordsEm < 0.4, $"{off.LyricDrawing.SmallestGapBetweenWordsEm}");

        var on = await Draw(folder, "on", xml, 55, ScoreLook.PlainName);
        Assert.Equal(55, on.WordGap!.Setting);
        Assert.True(on.WordGap.LinesChanged > 0);
        Assert.True(on.LyricDrawing.SmallestGapBetweenWordsEm >= 0.55 - 0.02, $"{on.LyricDrawing.SmallestGapBetweenWordsEm}");
        Assert.Equal(0, on.LyricDrawing.LargestMoveEm);
        Assert.DoesNotContain(on.Warnings, w => w.Contains("scoreWordGap")); // (the lines broken by width are warned of, as always)
        // No line changes inside a word: each line's words are whole words of the phrase.
        Assert.All(on.Lines.SelectMany(s => s.Lines), l => Assert.All(l.Text.Split(' '), w => Assert.Contains(w, new[] { "엎드려", "절하세", "주여" })));
        Assert.All(on.Lines, s => Assert.InRange(s.Lines.Count, 1, 2));

        foreach (string look in new[] { "hymn", "modern" })
            Assert.Equal(Lines(on), Lines(await Draw(folder, "on-" + look, xml, 55, look)));

        // The default word pull leaves the rule as it is (it is measured before the pull, which only widens the space between
        // words): the same lines changed, the space drawn at least the setting.
        var pulled = await Draw(folder, "on-pulled", xml, 55, ScoreLook.PlainName, ScoreLyrics.DefaultWordPull);
        Assert.True(pulled.LyricDrawing.SmallestGapBetweenWordsEm >= 0.55 - 0.02, $"{pulled.LyricDrawing.SmallestGapBetweenWordsEm}");
        Assert.InRange(pulled.LyricDrawing.LargestMoveEm, 0, 0.15);
        Assert.Equal(on.WordGap, pulled.WordGap);
        Assert.Equal(Lines(on), Lines(pulled));
        Assert.DoesNotContain(pulled.Warnings, w => w.Contains("scoreWordGap"));
    }

    // A line whose words are already apart is left as it is.
    [MuseScoreFact]
    public async Task ASpreadLineIsLeftAsItIs()
    {
        using var folder = new TempFolder();
        string xml = folder.File("melody.musicxml", Scores.Words(Scores.Xml("4/4", ScoreToolsTests.Melody), "주님의 크신 은혜/ 우리 모두 구원받아/ 영원토록 찬양"));
        var off = await Draw(folder, "off", xml, 0, ScoreLook.PlainName);
        var on = await Draw(folder, "on", xml, 55, ScoreLook.PlainName);
        Assert.True(off.LyricDrawing.SmallestGapBetweenWordsEm >= 0.55, $"{off.LyricDrawing.SmallestGapBetweenWordsEm}");
        Assert.Equal(new WordGapUsed(55, 0), on.WordGap);
        Assert.Equal(Lines(off), Lines(on));
        Assert.Equal(off.LyricDrawing.SmallestGapBetweenWordsEm, on.LyricDrawing.SmallestGapBetweenWordsEm);
    }
}
