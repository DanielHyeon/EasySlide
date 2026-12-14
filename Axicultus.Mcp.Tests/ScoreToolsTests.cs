using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The score tools without any engine: hand-written MusicXML for both sides.</summary>
public class ScoreToolsTests
{
    // Eight distinct bars of 4/4; bar 3 ties its last note into bar 4.
    internal static readonly string[] Melody =
    [
        "C4:q D4:q E4:q F4:q", "G4:h A4:q G4:q", "E4:h. D4:q~", "D4:q E4:q C4:h",
        "A4:h B4:q A4:q", "D5:h C5:h", "B4:q A4:q G4:q F4:q", "E4:w"
    ];

    // Bars 4 to 6 a third lower, as when a whole staff line is read one line off.
    internal static readonly string[] ThirdTooLow =
    [
        Melody[0], Melody[1], Melody[2], "B3:q C4:q A3:h", "F4:h G4:q F4:q", "B4:h A4:h", Melody[6], Melody[7]
    ];

    [Fact]
    public void ABarAThirdTooLowIsReportedWithBothPitches()
    {
        var result = ScoreCompare.Compare("agent.musicxml", Scores.Parse(Scores.Xml("4/4", ThirdTooLow)), Scores.Reading(Scores.Xml("4/4", Melody)));
        Assert.Equal("3 measures differ", result.Status);
        Assert.Equal([4, 5, 6], result.Differences.Select(d => d.Measure!.Value));
        var bar5 = result.Differences[1];
        Assert.Contains("note 1 pitch F4 vs A4", bar5.Reason);
        Assert.Contains("F4 half", bar5.Agent);
        Assert.Contains("A4 half", bar5.Reading);
        Assert.Null(result.MeasureCount);
    }

    [Fact]
    public void AMissingTieIsReported()
    {
        string[] untied = [.. Melody];
        untied[2] = "E4:h. D4:q";
        var result = ScoreCompare.Compare("agent.musicxml", Scores.Parse(Scores.Xml("4/4", untied)), Scores.Reading(Scores.Xml("4/4", Melody)));
        Assert.Equal("1 measure differs", result.Status);
        var bar = Assert.Single(result.Differences);
        Assert.Equal(3, bar.Measure);
        Assert.Contains("note 2 tied in homr's reading only", bar.Reason);
        Assert.Contains("D4 quarter~", bar.Reading);
    }

    [Fact]
    public void AMissingBarIsAMeasureCountDifference()
    {
        var shorter = Melody.Where((_, i) => i != 4).ToArray();
        var result = ScoreCompare.Compare("agent.musicxml", Scores.Parse(Scores.Xml("4/4", shorter)), Scores.Reading(Scores.Xml("4/4", Melody)));
        Assert.Equal(7, result.AgentMeasures);
        Assert.Equal(8, result.ReadingMeasures);
        Assert.Equal("the agent's score has 7 bars, homr's reading 8", result.MeasureCount);
        var missing = Assert.Single(result.Differences);
        Assert.Null(missing.Measure);
        Assert.Equal(5, missing.ReadingMeasure);
        Assert.Equal("bar only in homr's reading", missing.Reason);
        Assert.Equal("1 measure differs", result.Status);
    }

    [Fact]
    public void TheSameScoreHasNoDifference()
    {
        var result = ScoreCompare.Compare("agent.musicxml", Scores.Parse(Scores.Xml("4/4", Melody)), Scores.Reading(Scores.Xml("4/4", Melody)));
        Assert.Equal("no difference", result.Status);
        Assert.Empty(result.Differences);
    }

    [Fact]
    public void RestSpellingsOfTheSameLengthAreNoDifference()
    {
        var result = ScoreCompare.Compare("agent.musicxml", Scores.Parse(Scores.Xml("4/4", "C4:w", "r:w", "E4:h r:q. r:e")),
            Scores.Reading(Scores.Xml("4/4", "C4:w", "r:h r:h", "E4:h r:h")));
        Assert.Equal("no difference", result.Status);
    }

    // homr writes a bar split at a line end as two short bars; the comparison joins them and says so.
    [Fact]
    public void ABarSplitAtALineEndIsJoinedBeforeComparingAndTheJoinIsListed()
    {
        var reading = Scores.Parse(Scores.Xml("4/4", "C4:w", "D4:q E4:q", "|F4:h", "G4:w"));
        Assert.Equal(4, reading.Measures.Count);
        Assert.True(reading.Measures[1].BeatsDiffer);
        Assert.Equal("with bar 3 it makes one full bar (a bar split at a line end?)", reading.Measures[1].Note);
        var result = ScoreCompare.Compare("agent.musicxml", Scores.Parse(Scores.Xml("4/4", "C4:w", "D4:q E4:q F4:h", "G4:w")),
            new ScoreReading("p.png", "s", "e", 1, false, 4, [2, 3], reading.Measures, null) { Score = reading });
        Assert.Equal("no difference", result.Status);
        Assert.Equal(["homr bars 2+3 joined"], result.Joined);
    }

    [Fact]
    public void BothSidesAreJoinedButAPickupAndTheBarCompletingItAreNot()
    {
        var agent = Scores.Parse(Scores.Xml("4/4", "*G4:q", "C4:w", "*D4:q E4:q", "*F4:h", "G4:w", "*A4:h."));
        var (measures, joined) = agent.JoinSplitBars();
        Assert.Equal(["1", "2", "3+4", "5", "6"], measures.Select(m => m.Number));
        Assert.Equal(["bars 3+4 joined"], joined);
        Assert.Equal("pickup", measures[0].Note);
        Assert.Equal("completes the pickup", measures[^1].Note);
    }

    // homr wrote 4.5 beats into a 4/4 bar (a triplet read as plain eighths) and finished without an error.
    [Fact]
    public void AFourFourBarWithFourAndAHalfBeatsIsFlagged()
    {
        var score = Scores.Parse(Scores.Xml("4/4", "C4:q D4:q E4:q F4:q", "A4:e A4:e A4:e B4:e A4:e A4:q r:s E4:e E4:s", "G4:w"));
        var bar = score.Measures[1];
        Assert.True(bar.BeatsDiffer);
        Assert.Equal("9/2", bar.Length);
        Assert.Null(score.Measures[0].BeatsDiffer);
        Assert.Null(score.Measures[2].BeatsDiffer);
    }

    [Fact]
    public void APickupAndTheBarThatCompletesItAreNotFlagged()
    {
        var score = Scores.Parse(Scores.Xml("3/4", "G4:q", "C5:h. ", "B4:q A4:q G4:q", "C5:h"));
        Assert.Equal("pickup", score.Measures[0].Note);
        Assert.Equal("completes the pickup", score.Measures[3].Note);
        Assert.All(score.Measures, m => Assert.Null(m.BeatsDiffer));
    }

    [Fact]
    public async Task ABarWhoseDurationsDoNotAddUpIsRefusedWithItsNumber()
    {
        using var folder = new TempFolder();
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", "C4:w", "D4:w", "E4:h F4:q", "G4:w"));
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        var tools = new ScoreTools(root) { FindMuseScore = () => throw new InvalidOperationException("MuseScore must not be looked for") };
        var error = await Assert.ThrowsAsync<McpException>(() => tools.ScoreDeckCreate(xml, "곡 (C) 콘티.pptx"));
        Assert.Contains("bar 3 (measure number 3) has 3 quarter notes in 4/4", error.Message);
        Assert.False(Directory.Exists(Path.Combine(root.Path, "Admin")));
    }

    // The deck takes the agent's file as written: an unmarked split, an unmarked pickup and a too long implicit bar are refused.
    [Theory]
    [InlineData(new[] { "C4:w", "D4:h E4:q", "F4:q", "G4:w" }, "bar 2 (measure number 2) has 3 quarter notes in 4/4; bar 3 (measure number 3) has 1 quarter notes")]
    [InlineData(new[] { "G4:q", "C4:w", "D4:w" }, "bar 1 (measure number 1) has 1 quarter notes in 4/4")]
    [InlineData(new[] { "*C4:w D4:q", "C4:w" }, "bar 1 (measure number 1) has 5 quarter notes in 4/4 (implicit bars may only be shorter)")]
    public void TheDeckRefusesABarThatIsNotMarkedAsPartOfABar(string[] bars, string expected)
    {
        using var folder = new TempFolder();
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", bars));
        var error = Assert.Throws<McpException>(() => ScoreDeck.CheckScore(xml));
        Assert.Contains(expected, error.Message);
        Assert.Contains("Write a bar that the picture splits at a line end as one bar", error.Message);
        Assert.Contains("implicit=\"yes\"", error.Message);
    }

    [Fact]
    public void MarkedPartsOfABarAreAccepted()
    {
        using var folder = new TempFolder();
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", "*G4:q", "C4:w", "*D4:h", "*E4:h", "*F4:h."));
        Assert.Equal(5, ScoreDeck.CheckScore(xml).Measures.Count);
    }

    [Fact]
    public async Task WithoutMuseScoreTheAnswerSaysSoAndNothingIsMade()
    {
        using var folder = new TempFolder();
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", Melody));
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        var tools = new ScoreTools(root) { FindMuseScore = () => null };
        var error = await Assert.ThrowsAsync<McpException>(() => tools.ScoreDeckCreate(xml, "곡 (C) 콘티.pptx"));
        Assert.Contains("MuseScore Studio 4 is needed", error.Message);
        Assert.Contains("Nothing was made", error.Message);
        Assert.False(Directory.Exists(Path.Combine(root.Path, "Admin")));
        Assert.Equal(["song.musicxml"], Directory.GetFiles(folder.Path).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData(@"..\x.pptx")]
    [InlineData(@"C:\x.pptx")]
    [InlineData("x.ppt")]
    [InlineData("x.pptx ")]
    [InlineData("")]
    public async Task TheFileNameIsAPlainPptxName(string fileName)
    {
        using var folder = new TempFolder();
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", Melody));
        var tools = new ScoreTools(new DataRoot(folder.Path)) { FindMuseScore = () => null };
        var error = await Assert.ThrowsAsync<McpException>(() => tools.ScoreDeckCreate(xml, fileName));
        Assert.Contains("plain .pptx file name", error.Message);
    }

    // MusicXML files carry a DOCTYPE; it is not processed, so an entity declared in it is never read.
    [Fact]
    public async Task AMusicXmlWithAnExternalEntityIsNotResolved()
    {
        using var folder = new TempFolder();
        string secret = folder.File("secret.txt", "TOP-SECRET-CONTENT");
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", Melody)
            .Replace(Scores.DocType, $"<!DOCTYPE score-partwise [ <!ENTITY xxe SYSTEM \"file:///{secret.Replace('\\', '/')}\"> ]>")
            .Replace("<work-title>시험 곡</work-title>", "<work-title>&xxe;</work-title>"));
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        var tools = new ScoreTools(root) { FindMuseScore = () => null, HomrFolder = Path.Combine(folder.Path, "no-engine") };
        var deck = await Assert.ThrowsAsync<McpException>(() => tools.ScoreDeckCreate(xml, "곡 (C) 콘티.pptx"));
        Assert.Contains("xxe", deck.Message);
        Assert.DoesNotContain("TOP-SECRET", deck.Message);
        string png = folder.File("score.png", "not a picture");
        var compare = await Assert.ThrowsAsync<McpException>(() => tools.ScoreCompare(xml, png, default));
        Assert.DoesNotContain("TOP-SECRET", compare.Message);
        Assert.False(Directory.Exists(Path.Combine(root.Path, "Admin")));
    }

    [Fact]
    public async Task AMusicXmlOverFiveMegabytesIsRefused()
    {
        using var folder = new TempFolder();
        string xml = folder.File("big.musicxml", Scores.Xml("4/4", Melody).Replace("</score-partwise>", "<!--" + new string('x', 5 * 1024 * 1024) + "--></score-partwise>"));
        var tools = new ScoreTools(new DataRoot(folder.Path)) { FindMuseScore = () => null };
        var error = await Assert.ThrowsAsync<McpException>(() => tools.ScoreDeckCreate(xml, "곡 (C) 콘티.pptx"));
        Assert.Contains("at most 5 MB", error.Message);
    }

    [Fact]
    public async Task WithoutTheHomrEngineTheAnswerSaysSo()
    {
        using var folder = new TempFolder();
        string png = folder.File("score.png", "a picture");
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", Melody));
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        var tools = new ScoreTools(root) { HomrFolder = Path.Combine(folder.Path, "homr-1.0.0") };
        var reading = await tools.ScoreRead(png, default);
        Assert.StartsWith("homr is not installed: there is no ", reading.Problem);
        Assert.Contains("Install-HomrEngine.ps1", reading.Problem);
        Assert.Empty(reading.Measures);
        var comparison = await tools.ScoreCompare(xml, png, default);
        Assert.Equal("no independent reading", comparison.Status);
        Assert.StartsWith("homr is not installed", comparison.Problem);
        Assert.False(Directory.Exists(Path.Combine(root.Path, "Admin")));
    }

    [Fact]
    public void TheHomrFolderComesFromTheSettingsFile()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(folder.Path);
        Assert.EndsWith(@"Axicultus\Engines\homr-1.0.0", HomrReader.EngineFolder(root));
        folder.File(@"Admin\Mcp\service-prep.json", """{ "HomrFolder": "D:\\engines\\homr", "backupDays": 30 }""");
        Assert.Equal(@"D:\engines\homr", HomrReader.EngineFolder(root));
    }

    [Fact]
    public void TheSummaryGivesTheLyricsPerVerseAndNamesBarsWhereNotesAndSyllablesDoNotMatch()
    {
        // Two verses; in verse 2 the half note of bar 2 has no syllable and is not held by a slur, tie or extend line.
        string xml = Scores.Sing(Scores.Sing(Scores.Xml("4/4", "C4:q D4:q E4:h", "F4:h G4:h", "C4:w"), 1, 1, 2), 3, 1);
        xml = Scores.Sing(xml, 2, 1);
        var doc = System.Xml.Linq.XDocument.Parse(xml);
        var second = doc.Descendants("measure").Single(m => (string?)m.Attribute("number") == "2").Elements("note").First();
        second.Add(new System.Xml.Linq.XElement("lyric", new System.Xml.Linq.XAttribute("number", 2),
            new System.Xml.Linq.XElement("syllabic", "single"), new System.Xml.Linq.XElement("text", "2-2")));
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(doc.ToString()));
        var lyrics = ScoreDeck.Lyrics(MusicXmlScore.Parse(unfolded.Document), unfolded.VerseStarts, unfolded.FoldedBars);
        Assert.Equal(["1", "2"], lyrics.Select(l => l.Verse));
        Assert.Equal("1-1 1-1 1-1 1-2 1-2 1-3", lyrics[0].Text);
        Assert.Null(lyrics[0].Unmatched);
        Assert.Equal(["bar 5 (folded bar 2): 2 notes to sing, 1 syllables"], lyrics[1].Unmatched);
    }

    [Fact]
    public void ASyllableHeldOverASlurIsNoMismatch()
    {
        string xml = Scores.Sing(Scores.Xml("4/4", "C4:h D4:h"), 1, 1);
        var doc = System.Xml.Linq.XDocument.Parse(xml);
        var notes = doc.Descendants("note").ToList();
        notes[1].Element("lyric")!.Remove();
        notes[0].Add(new System.Xml.Linq.XElement("notations", new System.Xml.Linq.XElement("slur", new System.Xml.Linq.XAttribute("type", "start"))));
        notes[1].Add(new System.Xml.Linq.XElement("notations", new System.Xml.Linq.XElement("slur", new System.Xml.Linq.XAttribute("type", "stop"))));
        var score = Scores.Parse(doc.ToString());
        Assert.Null(Assert.Single(ScoreDeck.Lyrics(score, [0], ["1"])).Unmatched);
    }
}

/// <summary>The on-air mark is process-wide; this test runs alone.</summary>
[Collection(ProcessEnvironmentCollection.Name)]
public class ScoreToolsOnAirTests
{
    [Fact]
    public async Task TheScoreToolsAreRefusedWhileAShowIsOnAir()
    {
        using var folder = new TempFolder();
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", ScoreToolsTests.Melody));
        string png = folder.File("score.png", "a picture");
        var tools = new ScoreTools(new DataRoot(folder.Path)) { FindMuseScore = () => null, HomrFolder = folder.Path };
        using (new Mutex(false, @"Local\Axicultus.ShowOnAir"))
        {
            Assert.Contains("on air", (await Assert.ThrowsAsync<McpException>(() => tools.ScoreRead(png, default))).Message);
            Assert.Contains("on air", (await Assert.ThrowsAsync<McpException>(() => tools.ScoreCompare(xml, png, default))).Message);
            Assert.Contains("on air", (await Assert.ThrowsAsync<McpException>(() => tools.ScoreDeckCreate(xml, "곡 (C) 콘티.pptx"))).Message);
        }
        Assert.Equal("no independent reading", (await tools.ScoreCompare(xml, png, default)).Status);
    }
}
