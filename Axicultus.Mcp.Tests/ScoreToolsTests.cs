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
        var tools = new ScoreTools(root, Scores.Jobs(root)) { FindMuseScore = () => throw new InvalidOperationException("MuseScore must not be looked for") };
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

    /// <summary>One bar of MusicXML with divisions 12 (a triplet eighth is 4) and the notes given.</summary>
    private static string OneBar(string notes, string time = "4/4") =>
        Scores.Xml(time, "C4:w").Replace("<divisions>4</divisions>", "<divisions>12</divisions>")
            .Replace(System.Text.RegularExpressions.Regex.Match(Scores.Xml(time, "C4:w"), "<note>.*</note>").Value, notes);

    private static string Note(string type, int duration, string more = "", string pitch = "<pitch><step>C</step><octave>4</octave></pitch>") =>
        $"<note>{pitch}<duration>{duration}</duration><voice>1</voice>{(type.Length > 0 ? $"<type>{type}</type>" : "")}{more}</note>";

    private const string Triplet = "<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>";

    // MuseScore draws a note by its <type>, dots and tuplet, the bar check counts <duration>: they must agree.
    // Each bar adds up by duration, so the bar check alone passes it.
    [Theory]
    [InlineData("wrong type", "note 1 at 0 quarter notes: written half (2 quarter notes), duration 1")]
    [InlineData("missing dot", "note 1 at 0 quarter notes: written half (2 quarter notes), duration 3")]
    [InlineData("triplet without time-modification", "note 1 at 0 quarter notes: written eighth (1/2 quarter notes), duration 1/3; " +
        "bar 1 (measure number 1), note 2 at 1/3 quarter notes")]
    public void ANoteWhoseWrittenValueIsNotItsDurationIsRefused(string what, string expected)
    {
        string notes = what switch
        {
            "wrong type" => Note("half", 12) + Note("quarter", 12) + Note("half", 24),
            "missing dot" => Note("half", 36) + Note("quarter", 12),
            _ => Note("eighth", 4) + Note("eighth", 4) + Note("eighth", 4) + Note("quarter", 12) + Note("half", 24),
        };
        using var folder = new TempFolder();
        string xml = folder.File("song.musicxml", OneBar(notes));
        var error = Assert.Throws<McpException>(() => ScoreDeck.CheckScore(xml));
        Assert.Contains("bar 1 (measure number 1), " + expected, error.Message);
        Assert.Contains("<type>", error.Message);
    }

    [Fact]
    public void ADottedNoteATripletAndAWholeBarRestAreAccepted()
    {
        using var folder = new TempFolder();
        string notes = Note("half", 36, "<dot/>") + Note("eighth", 4, Triplet) + Note("eighth", 4, Triplet) + Note("eighth", 4, Triplet);
        Assert.Single(ScoreDeck.CheckScore(folder.File("a.musicxml", OneBar(notes))).Measures);
        // A whole-bar rest in 3/4: MuseScore's measure="yes", or a whole rest that fills the bar, or a rest without <type>.
        foreach (string rest in new[] { "<note><rest measure=\"yes\"/><duration>36</duration><voice>1</voice></note>",
                     "<note><rest measure=\"yes\"/><duration>36</duration><voice>1</voice><type>whole</type></note>",
                     "<note><rest/><duration>36</duration><voice>1</voice><type>whole</type></note>",
                     Note("", 36, pitch: "<rest/>") })
            Assert.Single(ScoreDeck.CheckScore(folder.File("b.musicxml", OneBar(rest, "3/4"))).Measures);
    }

    [Fact]
    public async Task AScoreWithoutATimeSignatureIsRefused()
    {
        using var folder = new TempFolder();
        string xml = folder.File("song.musicxml", System.Text.RegularExpressions.Regex.Replace(Scores.Xml("4/4", "C4:q D4:q E4:q", "C4:w C4:q"), "<time>.*?</time>", ""));
        var error = Assert.Throws<McpException>(() => ScoreDeck.CheckScore(xml));
        Assert.Contains("no time signature", error.Message);
        Assert.Contains("<time>", error.Message);
        // score_compare refuses it too, before homr is asked.
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        var tools = new ScoreTools(root, Scores.Jobs(root)) { HomrFolder = Path.Combine(folder.Path, "no-engine") };
        Assert.Contains("no time signature", (await Assert.ThrowsAsync<McpException>(() => tools.ScoreCompare(xml, folder.File("p.png", "x"), default))).Message);
        string wrong = folder.File("wrong.musicxml", OneBar(Note("half", 12) + Note("half", 24) + Note("quarter", 12)));
        Assert.Contains("written half", (await Assert.ThrowsAsync<McpException>(() => tools.ScoreCompare(wrong, folder.File("p.png", "x"), default))).Message);
    }

    // A second voice that stops before the bar's end is drawn (MuseScore fills it with rests) and named; one that goes on
    // with <forward> is not.
    [Fact]
    public void AVoiceThatEndsBeforeItsBarIsAWarningNotARefusal()
    {
        static string WithVoice2(string after) => Scores.Xml("4/4", "C4:w", "D4:w").Replace("</note></measure><measure number=\"2\">",
            "</note><backup><duration>16</duration></backup><note><pitch><step>E</step><octave>4</octave></pitch><duration>4</duration><voice>2</voice><type>quarter</type></note>"
            + after + "</measure><measure number=\"2\">");
        using var folder = new TempFolder();
        var score = ScoreDeck.CheckScore(folder.File("short.musicxml", WithVoice2("")));
        Assert.Equal(["bar 1 (measure number 1): voice 2 ends at 1 quarter notes, before the bar's end at 4, without <forward>: MuseScore fills it with rests."], score.Warnings);
        Assert.Empty(ScoreDeck.CheckScore(folder.File("forward.musicxml", WithVoice2("<forward><duration>12</duration><voice>2</voice></forward>"))).Warnings);
    }

    [Fact]
    public void OnlyTheFirstOfSeveralPartsIsReadAndTheScoreSaysSo()
    {
        string xml = Scores.Xml("4/4", "C4:w");
        string part = System.Text.RegularExpressions.Regex.Match(xml, "<part id=\"P1\">.*</part>").Value;
        xml = xml.Replace("</part-list>", "<score-part id=\"P2\"><part-name>Alto</part-name></score-part></part-list>")
            .Replace("</part></score-partwise>", "</part>" + part.Replace("id=\"P1\"", "id=\"P2\"") + "</score-partwise>");
        using var folder = new TempFolder();
        var score = ScoreDeck.CheckScore(folder.File("parts.musicxml", xml));
        Assert.Equal(["the MusicXML has 2 parts: only the first, \"Voice\" (id P1), is read and drawn."], score.Warnings);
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
        var tools = new ScoreTools(root, Scores.Jobs(root)) { FindMuseScore = () => null };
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
        var tools = new ScoreTools(new DataRoot(folder.Path), Scores.Jobs(new DataRoot(folder.Path))) { FindMuseScore = () => null };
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
        var tools = new ScoreTools(root, Scores.Jobs(root)) { FindMuseScore = () => null, HomrFolder = Path.Combine(folder.Path, "no-engine") };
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
        var tools = new ScoreTools(new DataRoot(folder.Path), Scores.Jobs(new DataRoot(folder.Path))) { FindMuseScore = () => null };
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
        var tools = new ScoreTools(root, Scores.Jobs(root)) { HomrFolder = Path.Combine(folder.Path, "homr-1.0.0") };
        var reading = await tools.ScoreRead(png, default);
        Assert.StartsWith("homr is not installed: there is no ", reading.Problem);
        Assert.Contains("Install-HomrEngine.ps1", reading.Problem);
        Assert.Empty(reading.Measures);
        var comparison = await tools.ScoreCompare(xml, png, default);
        Assert.Equal("no independent reading", comparison.Status);
        Assert.StartsWith("homr is not installed", comparison.Problem);
        Assert.Equal("not recorded: homr gave no reading", comparison.Record);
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

public class ScoreToolsOnAirTests
{
    // The mark has the test's own name, so the test never meets (or makes) a real app's mark on this PC.
    [Fact]
    public async Task TheScoreToolsAreRefusedWhileAShowIsOnAirButAStoredDeckCanBeSeen()
    {
        using var folder = new TempFolder();
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", ScoreToolsTests.Melody));
        string png = folder.File("score.png", "a picture");
        var root = new DataRoot(folder.Path);
        string deck = Directory.CreateDirectory(Path.Combine(ScoreDeck.ScoresFolder(root), "20261215-093000-abcdef")).FullName;
        File.WriteAllText(Path.Combine(deck, "deck.json"), """{ "id": "20261215-093000-abcdef" }""");
        File.WriteAllBytes(Path.Combine(deck, "slide-1.png"), ScoreDeckStoreTests.Png(40, 20, 0, 255));
        string mark = @"Local\Axicultus.ShowOnAir.test-" + Guid.NewGuid().ToString("N");
        var tools = new ScoreTools(root, Scores.Jobs(root, mark)) { FindMuseScore = () => null, HomrFolder = folder.Path };
        using (Axicultus.Module.OnAirMark.Hold(mark))
        {
            Assert.Contains("on air", (await Assert.ThrowsAsync<McpException>(() => tools.ScoreRead(png, default))).Message);
            Assert.Contains("on air", (await Assert.ThrowsAsync<McpException>(() => tools.ScoreCompare(xml, png, default))).Message);
            Assert.Contains("on air", (await Assert.ThrowsAsync<McpException>(() => tools.ScoreDeckCreate(xml, "곡 (C) 콘티.pptx"))).Message);
            Assert.Single((await tools.ScoreDeckGet("20261215-093000-abcdef")).Content.OfType<ModelContextProtocol.Protocol.ImageContentBlock>());
        }
        Assert.Equal("no independent reading", (await tools.ScoreCompare(xml, png, default)).Status);
    }
}

/// <summary>score_compare's record (Admin\Mcp\scores\checks) and the check a deck gets from it. homr's reading is put in
/// its cache, so no engine is needed but for the drawn deck (MuseScore).</summary>
public class ScoreCheckTests
{
    private static readonly string[] Melody = ScoreToolsTests.Melody;

    // A picture whose reading homr "already made": the reader finds it in its cache for this engine folder.
    private static string Picture(TempFolder folder, string name, string engine, string[] readBars)
    {
        string png = folder.File(name, "a picture " + Guid.NewGuid());
        string sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(png)));
        HomrReader.Cache[sha + "|" + Path.GetFullPath(engine)] = new ScoreReading(png, sha, "test", 1, false, readBars.Length, [], [], null)
            { Score = Scores.Parse(Scores.Xml("4/4", readBars)) };
        return png;
    }

    private static string Sha(string path) => ScoreCheck.Sha(File.ReadAllBytes(path));

    [Fact]
    public async Task ACompareIsRecordedForTheMusicXmlBytesAndTheNewestReplacesAnOlderOne()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        string engine = Path.Combine(folder.Path, "engine");
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", Melody));
        var tools = new ScoreTools(root, Scores.Jobs(root)) { HomrFolder = engine };

        var first = await tools.ScoreCompare(xml, Picture(folder, "first.png", engine, Melody), default);
        Assert.Equal("no difference", first.Status);
        string record = Path.Combine(ScoreCheck.Folder(root), Sha(xml) + ".json");
        Assert.Equal(record, first.Record);
        var kept = System.Text.Json.JsonSerializer.Deserialize<ScoreCheckRecord>(File.ReadAllText(record), ReadTools.Json)!;
        Assert.Equal(("no difference", "first.png", Sha(xml), Path.GetFullPath(xml)), (kept.Status, kept.Picture, kept.MusicXmlSha256, kept.MusicXml));
        Assert.Equal(Sha(Path.Combine(folder.Path, "first.png")).ToLowerInvariant(), kept.PictureSha256);
        Assert.StartsWith("no difference (score_compare with the picture first.png, ", ScoreCheck.Describe(root, Sha(xml)));

        string second = Picture(folder, "second.png", engine, ScoreToolsTests.ThirdTooLow);
        Assert.Equal("3 measures differ", (await tools.ScoreCompare(xml, second, default)).Status);
        Assert.Equal([record], Directory.GetFiles(ScoreCheck.Folder(root)));
        Assert.StartsWith("3 measures differ (score_compare with the picture second.png, ", ScoreCheck.Describe(root, Sha(xml)));

        // Other bytes, no check; nothing but the record was written (no log, no deck).
        File.AppendAllText(xml, "\n");
        Assert.Null(ScoreCheck.Describe(root, Sha(xml)));
        Assert.Equal([record], Directory.GetFiles(root.Path, "*", SearchOption.AllDirectories));
    }

    // The annotations say what the tools do: each score tool that can run without MuseScore is called, and one that wrote
    // into the data root must not be declared read-only (nor one that wrote nothing declared otherwise). score_deck_create
    // always makes a new folder. score_compare called again with the same input leaves the same one record, but for its time.
    [Fact]
    public async Task AScoreToolThatWritesIntoTheDataRootIsNotDeclaredReadOnly()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        string engine = Path.Combine(folder.Path, "engine");
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", Melody));
        string png = Picture(folder, "score.png", engine, Melody);
        string deck = Directory.CreateDirectory(Path.Combine(ScoreDeck.ScoresFolder(root), "20261215-093000-abcdef")).FullName;
        File.WriteAllText(Path.Combine(deck, "deck.json"), """{ "id": "20261215-093000-abcdef" }""");
        File.WriteAllBytes(Path.Combine(deck, "slide-1.png"), ScoreDeckStoreTests.Png(40, 20, 0, 255));
        var tools = new ScoreTools(root, Scores.Jobs(root)) { HomrFolder = engine, FindMuseScore = () => null };
        var declared = typeof(ScoreTools).GetMethods()
            .Select(m => System.Reflection.CustomAttributeExtensions.GetCustomAttribute<ModelContextProtocol.Server.McpServerToolAttribute>(m))
            .OfType<ModelContextProtocol.Server.McpServerToolAttribute>().ToDictionary(a => a.Name!);
        string Files() => string.Join("\n", Directory.GetFiles(root.Path, "*", SearchOption.AllDirectories).Order().Select(f => f + " " + Sha(f)));

        var calls = new Dictionary<string, Func<Task>>
        {
            ["score_read"] = () => tools.ScoreRead(png, default),
            ["score_compare"] = () => tools.ScoreCompare(xml, png, default),
            ["score_deck_get"] = () => tools.ScoreDeckGet("20261215-093000-abcdef"),
        };
        Assert.Equal(declared.Keys.Order(), calls.Keys.Append("score_deck_create").Append("score_transcribe").Order());
        foreach (var (name, call) in calls)
        {
            string before = Files();
            await call();
            Assert.Equal((name, before == Files()), (name, declared[name].ReadOnly));
        }
        Assert.False(declared["score_deck_create"].ReadOnly);
        Assert.False(declared["score_transcribe"].ReadOnly);

        string record = Path.Combine(ScoreCheck.Folder(root), Sha(xml) + ".json");
        ScoreCheckRecord Kept() => System.Text.Json.JsonSerializer.Deserialize<ScoreCheckRecord>(File.ReadAllText(record), ReadTools.Json)! with { Checked = default };
        var first = Kept();
        await tools.ScoreCompare(xml, png, default);
        Assert.Equal(first, Kept());
        Assert.Equal([record], Directory.GetFiles(ScoreCheck.Folder(root)));
        Assert.True(declared["score_compare"].Idempotent);
    }

    [Fact]
    public async Task WithNoDataRootToWriteToTheCompareSaysItWasNotRecorded()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(Path.Combine(folder.Path, "missing"));
        string engine = Path.Combine(folder.Path, "engine");
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", Melody));
        var result = await new ScoreTools(root, Scores.Jobs(root)) { HomrFolder = engine }.ScoreCompare(xml, Picture(folder, "score.png", engine, Melody), default);
        Assert.Equal("no difference", result.Status);
        Assert.Equal($"not recorded: the data root {root.Path} does not exist", result.Record);
        Assert.False(Directory.Exists(root.Path));
    }

    [Fact]
    public void ACorruptOrMissingRecordIsNoCheck()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(folder.Path);
        string sha = new('a', 64);
        Assert.Null(ScoreCheck.Describe(root, sha));
        folder.File(Path.Combine(@"Admin\Mcp\scores\checks", sha + ".json"), "{ not json");
        Assert.Null(ScoreCheck.Describe(root, sha));
        Assert.Null(ScoreCheck.Describe(root, @"..\..\x"));
        Assert.Null(ScoreCheck.Describe(root, null));
    }

    // From score_compare to the song folder with a real deck: the deck's check, deck.json, the log and library_add.
    [MuseScoreFact]
    public async Task ADrawnDeckCarriesTheCheckOfItsExactMusicXmlIntoLibraryAdd()
    {
        using var write = new WriteRoot();
        string songs = Directory.CreateDirectory(Path.Combine(write.Path, @"lib\복음성가-wide")).FullName;
        File.WriteAllText(write.Folder.File(@"Admin\Mcp\service-prep.json"), System.Text.Json.JsonSerializer.Serialize(new { songFolder = songs }));
        string engine = Path.Combine(write.Path, "engine");
        var tools = new ScoreTools(write.Root, write.Jobs) { HomrFolder = engine };
        var web = new WebTools(write.Root, write.Jobs);
        string xml = write.Folder.File(@"work\song.musicxml", Scores.Xml("4/4", Melody));
        const string name = "시험 곡 (C) 콘티.pptx";

        async Task<(ScoreDeckResult Deck, ModelContextProtocol.Protocol.CallToolResult Answer)> Draw()
        {
            var answer = await tools.ScoreDeckCreate(xml, name);
            return (System.Text.Json.JsonSerializer.Deserialize<ScoreDeckResult>(((ModelContextProtocol.Protocol.TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!, answer);
        }
        string DeckCheck(ScoreDeckResult deck) =>
            System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(deck.Folder, "deck.json"))).RootElement.GetProperty("check").GetString()!;

        var (before, firstAnswer) = await Draw();
        Assert.Equal(ScoreCheck.None, before.Check);
        Assert.Equal(ScoreCheck.None, DeckCheck(before));
        // The pictures come as PictureAnswer gives them: at most 8, long edge at most 1568.
        var images = firstAnswer.Content.OfType<ModelContextProtocol.Protocol.ImageContentBlock>().ToList();
        Assert.Equal(Math.Min(8, before.Slides.Count), images.Count);
        Assert.All(images, i => Assert.True(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(i.DecodedData.ToArray())).PixelWidth <= PictureAnswer.MaxEdge));

        await tools.ScoreCompare(xml, Picture(write.Folder, "score.png", engine, Melody), default);
        var (after, _) = await Draw();
        Assert.StartsWith("no difference (score_compare with the picture score.png, ", after.Check);
        Assert.Equal(after.Check, DeckCheck(after));

        File.AppendAllText(xml, "\n");
        var (changed, _) = await Draw();
        Assert.Equal(ScoreCheck.None, changed.Check);

        var added = web.LibraryAdd(after.Id, name, true);
        Assert.Equal($"drawn from the score {after.Id}", added.Source);
        Assert.Equal(after.Check, added.Check);
        Assert.Equal(Bytes.Sha(after.Pptx), Bytes.Sha(added.Path));
        Assert.Contains(after.Check, File.ReadAllText(added.Record));
        // A deck drawn before the compare, from the same bytes, is reported with the check recorded since.
        Assert.Equal(after.Check, web.LibraryAdd(before.Id, "먼저 (C) 콘티.pptx", true, added.Job).Check);
        Assert.Equal(ScoreCheck.None, web.LibraryAdd(changed.Id, "바뀐 (C) 콘티.pptx", true, added.Job).Check);

        // One log line per deck: time, tool, deck id, the file name asked for, the result.
        var log = File.ReadAllLines(Path.Combine(write.Mcp, "log", $"{DateTime.Now:yyyy-MM-dd}.log")).Select(l => l.Split('\t')).ToList();
        Assert.Equal([before.Id, after.Id, changed.Id], log.Where(l => l[1] == "score_deck_create").Select(l => l[2]));
        Assert.All(log.Where(l => l[1] == "score_deck_create"), l => Assert.Equal((name, "ok"), (l[3], l[4])));
        Assert.Equal(3, log.Count(l => l[1] == "library_add"));
        // No job for a deck: nothing to restore.
        var job = Assert.Single(write.Jobs.List());
        Assert.Empty(job.Files);
        Assert.Equal(new[] { name, "먼저 (C) 콘티.pptx", "바뀐 (C) 콘티.pptx" }.Order(), job.Added!.Select(Path.GetFileName).Order());
    }
}
