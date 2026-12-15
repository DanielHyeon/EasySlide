using System.Text.Json;
using System.Xml.Linq;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>What the first rehearsal (r1) found in the score tools, on synthetic scores: the order answered as given,
/// a jump inside a word, notes another verse sings, what score_compare does not compare, the caller's beams.</summary>
public class ScoreRehearsalTests
{
    // Bars 1-4 sing lines 1 and 2, bars 5-6 (a refrain written once) line 1 only.
    private static string VerseAndRefrain() =>
        Enumerable.Range(1, 6).Aggregate(Scores.Xml("4/4", Enumerable.Repeat("C4:h D4:h", 6).ToArray()),
            (xml, bar) => bar <= 4 ? Scores.Sing(xml, bar, 1, 2) : Scores.Sing(xml, bar, 1));

    // The caller's passes come back as given: a refrain sung on line 1 after verse 2 is not relabelled line 2.
    [Fact]
    public void TheCallersOrderIsAnsweredAsGiven()
    {
        OrderPass[] order = [new("1-4", 1), new("5-6", 1), new("1-4", 2), new("5-6", 1)];
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(VerseAndRefrain()), order);
        Assert.Equal(order, unfolded.Order);
    }

    // A pass that asks for a lyric line its bars do not have: the answer keeps the pass as given and says what the bars show.
    [Fact]
    public void APassThatAsksForALineItsBarsDoNotHaveIsNamed()
    {
        OrderPass[] order = [new("1-4", 2), new("5-6", 2)];
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(VerseAndRefrain()), order);
        Assert.Equal(order, unfolded.Order);
        Assert.Contains(unfolded.Warnings, w => w.Contains("\"5-6\"") && w.Contains("lyric line 2") && w.Contains("bars 5-6") && w.Contains("only line 1"));
    }

    // Read from the marks, verse 2 goes on into the refrain written once: the refrain's pass keeps line 1.
    [Fact]
    public void AVerseThatGoesOnIntoARefrainWrittenOnceIsAnsweredWithTheRefrainsLine()
    {
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(VerseAndRefrain()));
        Assert.Equal([new OrderPass("1-6", 1), new OrderPass("1-4", 2), new OrderPass("5-6", 1)], unfolded.Order);
    }

    // The order leaves bar 1 inside the word 다라마 (다 begin, 라 middle; 마 ends it in bar 2) and goes on at bar 3: the
    // answer names the bars and the syllables, and the unfinished word is not joined to the next one.
    [Fact]
    public void AJumpInsideAWordIsNamedAndThePiecesAreNotJoined()
    {
        string xml = Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:q F4:q", "C4:q D4:q E4:q F4:q", "C4:q D4:q E4:q F4:q"), "가나 다라마 바사아 자차카타");
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml), [new OrderPass("1"), new OrderPass("3")]);
        var warning = Assert.Single(unfolded.Warnings, w => w.Contains("word"));
        Assert.Contains("bar 1", warning);
        Assert.Contains("bar 3", warning);
        Assert.Contains("다라", warning);
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        Assert.Equal("가나 다라 자차카타", Assert.Single(ScoreDeck.Lyrics(drawn, unfolded.VerseStarts, unfolded.FoldedBars)).Text);
        Assert.DoesNotContain(ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts).Lines, l => l.Text.Contains("라자"));
    }

    // Verse 1 holds a syllable over two slurred notes, verse 2 sings a syllable on each: both bars are right.
    [Fact]
    public void ASlurredNoteThatThisVerseSingsIsCountedAsSung()
    {
        string xml = Scores.Words(Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:q F4:q"), "가나_다"), "가나다라", 2);
        var document = XDocument.Parse(xml);
        var notes = document.Descendants("note").ToList();
        notes[1].Add(new XElement("notations", new XElement("slur", new XAttribute("type", "start"))));
        notes[2].Add(new XElement("notations", new XElement("slur", new XAttribute("type", "stop"))));
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(document.ToString()));
        var lyrics = ScoreDeck.Lyrics(MusicXmlScore.Parse(unfolded.Document), unfolded.VerseStarts, unfolded.FoldedBars);
        Assert.Equal(["1", "2"], lyrics.Select(l => l.Verse));
        Assert.All(lyrics, l => Assert.Null(l.Unmatched));
    }

    // score_compare compares notes and ties only: its answer says what it left out.
    [Fact]
    public void TheComparisonSaysWhatItDidNotCompare()
    {
        var melody = Scores.Xml("4/4", ScoreToolsTests.Melody);
        var result = ScoreCompare.Compare("agent.musicxml", Scores.Parse(melody), Scores.Reading(melody));
        string json = JsonSerializer.Serialize(result, ReadTools.Json);
        var notCompared = JsonDocument.Parse(json).RootElement.GetProperty("notCompared").GetString()!;
        foreach (string left in new[] { "lyrics", "slurs", "chord symbols", "repeats", "endings", "line and paragraph marks", "beams" })
            Assert.Contains(left, notCompared);
    }

    // The caller's <beam> elements reach the drawn copy; where a line starts inside a bar, the beam across the split
    // ends before it and starts again after it.
    [Fact]
    public void TheCallersBeamsAreKeptInTheDrawnCopyAlsoWhereALineStartsInsideABar()
    {
        string xml = Scores.Words(Scores.Xml("4/4", "C4:e D4:e E4:e F4:e G4:e A4:e B4:e C5:e", "C5:w"), "가나다라/ 마바사아자");
        var document = XDocument.Parse(xml);
        var bar = document.Descendants("measure").First().Elements("note").ToList();
        string[] beams = ["begin", "continue", "continue", "continue", "continue", "continue", "continue", "end"];
        for (int i = 0; i < 8; i++) bar[i].Add(new XElement("beam", new XAttribute("number", 1), beams[i]));
        var score = Scores.Parse(document.ToString());
        var unfolded = ScoreUnfold.Unfold(score);
        var plan = ScoreLayout.Plan(MusicXmlScore.Parse(unfolded.Document).Measures, unfolded.VerseStarts);
        Assert.Contains(new Spot(0, new Rational(2, 1)), plan.LineStarts);
        var copy = ScoreDeck.ProjectionCopy(unfolded.Document, plan);
        var drawnBeams = copy.Descendants("measure").Take(2).Select(m => string.Join(" ", m.Elements("note").Select(n => n.Element("beam")?.Value ?? "-"))).ToList();
        Assert.Equal(["begin continue continue end", "begin continue continue end"], drawnBeams);
    }

    // Each drawn bar says which lyric line it shows, and so does each line of a slide: the refrain after verse 2 shows line 1.
    [Fact]
    public void EachLineSaysWhichLyricLineItShows()
    {
        OrderPass[] order = [new("1-4", 1), new("5-6", 1), new("1-4", 2), new("5-6", 1)];
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(VerseAndRefrain()), order);
        Assert.Equal([1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 1, 1], unfolded.LyricLines);
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        var plan = ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts);
        var lines = ScoreDeck.Lines(plan, unfolded.FoldedBars, unfolded.LyricLines);
        Assert.Equal(2, lines.First(s => s.Verse == 2).Lines[0].LyricLine);
        Assert.All(lines.Where(s => s.Verse == 1).SelectMany(s => s.Lines), l => Assert.Equal(1, l.LyricLine));
    }

    // Verse 2 sings a pickup on the bar's last note, verse 1 does not: that note is not one verse 1 has to sing.
    [Fact]
    public void ANoteOnlyAnotherVerseSingsIsNotCountedForThisOne()
    {
        var score = Scores.Parse(Scores.Words(Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:q F4:q"), "가나다"), "가나다라", 2));
        var unfolded = ScoreUnfold.Unfold(score);
        var lyrics = ScoreDeck.Lyrics(MusicXmlScore.Parse(unfolded.Document), unfolded.VerseStarts, unfolded.FoldedBars, score, unfolded.Played);
        Assert.Equal(["1", "2"], lyrics.Select(l => l.Verse));
        Assert.All(lyrics, l => Assert.Null(l.Unmatched));
    }

    // A note no verse sings, not slurred, tied or held, is still a mismatch, in every verse.
    [Fact]
    public void ANoteNoVerseSingsIsStillUnmatched()
    {
        var score = Scores.Parse(Scores.Words(Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:q F4:q"), "가나다"), "라마바", 2));
        var unfolded = ScoreUnfold.Unfold(score);
        var lyrics = ScoreDeck.Lyrics(MusicXmlScore.Parse(unfolded.Document), unfolded.VerseStarts, unfolded.FoldedBars, score, unfolded.Played);
        Assert.Equal(2, lyrics.Count);
        Assert.All(lyrics, l => Assert.Contains("4 notes to sing, 3 syllables", Assert.Single(l.Unmatched!)));
    }

    // A line a drawing showed too wide is split at the word boundary nearest its middle (here the barline), never in a word.
    [Fact]
    public void ALineToSplitIsSplitAtTheWordBoundaryNearestItsMiddle()
    {
        var drawn = Scores.Parse(Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:q F4:q", "C4:q D4:q E4:q F4:q"), "가나 다라 마바 사아/"));
        var whole = ScoreLayout.Plan(drawn.Measures, [0]);
        Assert.Equal(["가나 다라 마바 사아"], whole.Lines.Select(l => l.Text));
        var split = ScoreLayout.Plan(drawn.Measures, [0], fixes: new PlanFixes(new Dictionary<Spot, int> { [new Spot(0, Rational.Zero)] = 2 }, new HashSet<Spot>()));
        Assert.Equal(["가나 다라", "마바 사아"], split.Lines.Select(l => l.Text));
        Assert.Equal([new Spot(0, Rational.Zero), new Spot(1, Rational.Zero)], split.LineStarts);
        Assert.Empty(split.Unsplit);
    }

    // A line that is one word has no place to split: it stays whole and is named in Unsplit.
    [Fact]
    public void ALineOfOneWordIsNotSplit()
    {
        var drawn = Scores.Parse(Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:q F4:q", "C4:q D4:q E4:q F4:q"), "가나다라마바사아/"));
        var split = ScoreLayout.Plan(drawn.Measures, [0], fixes: new PlanFixes(new Dictionary<Spot, int> { [new Spot(0, Rational.Zero)] = 2 }, new HashSet<Spot>()));
        Assert.Equal(["가나다라마바사아"], split.Lines.Select(l => l.Text));
        Assert.Equal([new Spot(0, Rational.Zero)], split.Unsplit);
    }

    // A line a drawing showed too tall to share its slide with the line before starts a slide: only that slide holds one line.
    [Fact]
    public void ALineThatMustStartASlideLeavesOneLineOnTheSlideBefore()
    {
        var drawn = Scores.Parse(Scores.Words(Scores.Xml("4/4", "C4:w", "D4:w", "E4:w", "F4:w", "G4:w", "A4:w"), "가/ 나/ 다/ 라/ 마/ 바/"));
        var plan = ScoreLayout.Plan(drawn.Measures, [0]);
        Assert.Equal([2, 2, 2], plan.Lines.GroupBy(l => l.Slide).Select(g => g.Count()));
        var fixedPlan = ScoreLayout.Plan(drawn.Measures, [0], fixes: new PlanFixes(new Dictionary<Spot, int>(), new HashSet<Spot> { new(1, Rational.Zero) }));
        Assert.Equal([1, 2, 2, 1], fixedPlan.Lines.GroupBy(l => l.Slide).Select(g => g.Count()));
    }
}

/// <summary>Rehearsal findings that need MuseScore: a slide too tall or a line too wide is handled by itself, and a line
/// that cannot be drawn is named. Skipped without MuseScore.</summary>
[Collection(MuseScoreAloneCollection.Name)]
public class ScoreRehearsalDrawnTests
{
    private static async Task<ScoreDeckResult> Create(DataRoot root, string xml)
    {
        var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx");
        return JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;
    }

    private static DataRoot Root(TempFolder folder, int? size = null)
    {
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        if (size is { } s) folder.File(@"root\Admin\Mcp\service-prep.json", $$"""{ "scoreLyricSize": {{s}} }""");
        return root;
    }

    // At 24 points MuseScore puts the second line of one slide of the two-verse hymn on a page of its own. Only that slide
    // gets one line (and the verse's last line, left without a partner, one too); every other slide keeps two, and the
    // warning names the slide, its bars and its words.
    [MuseScoreFact]
    public async Task ASlideTooTallForTwoLinesHoldsOneAndTheOthersKeepTwo()
    {
        using var folder = new TempFolder();
        string xml = folder.File("hymn.musicxml", Scores.Words(ScoreLyricsTests.Hymn(), "아버지 사랑이/ 우리를 덮으니/ 그 은혜 크도다/ 영원히 찬양해//", 2));
        var deck = await Create(Root(folder, 24), xml);
        Assert.Equal(deck.Lines.Select(l => l.Lines.Count), deck.Slides.Select(ScoreDeckDrawnTests.Systems));
        var named = deck.Lines.Where(l => l.Lines.Count == 1 && deck.Lines.Any(n => n.Slide == l.Slide + 1 && n.Verse == l.Verse)).ToList();
        Assert.Single(named);
        Assert.Contains(deck.Warnings, w => w.Contains($"slide {named[0].Slide} holds one line") && w.Contains(named[0].Lines[0].Text)
            && System.Text.RegularExpressions.Regex.IsMatch(w, @"bars? \d+(-\d+)? \(folded "));
        Assert.InRange(deck.Lines.Count(l => l.Lines.Count == 1), 1, 2);
        Assert.DoesNotContain(deck.Warnings, w => w.Contains("one line a slide"));
    }

    // A phrase that starts with eight bars of rest is drawn by MuseScore much wider than planned (a bar of rest takes
    // more room than the plan gives it): that line alone is split, and the deck keeps two lines a slide.
    [MuseScoreFact]
    public async Task ALineMuseScoreDrawsWiderThanPlannedIsSplitAndTheSlidesKeepTwoLines()
    {
        using var folder = new TempFolder();
        string[] bars = ["C4:q D4:q E4:q F4:q", "G4:w", .. Enumerable.Repeat("r:w", 8), "C4:q D4:q E4:q F4:q", "G4:w", "C4:q D4:q E4:q F4:q", "G4:w"];
        string xml = folder.File("rests.musicxml", Scores.Words(Scores.Xml("4/4", bars), "가나다라 마/ 바사 아자 차/ 카타파하 가//"));
        var deck = await Create(Root(folder), xml);
        Assert.All(deck.Lines, l => Assert.Equal(2, l.Lines.Count));
        Assert.Equal(deck.Lines.Select(l => l.Lines.Count), deck.Slides.Select(ScoreDeckDrawnTests.Systems));
        Assert.Contains(deck.Warnings, w => w.Contains("바사 아자 차") && w.Contains("split") && w.Contains("bars 3-12 (folded 3-12)"));
    }

    // One word over sixteen bars has no place to break, even at the smallest lyric size: the refusal names the line (slide,
    // bars as drawn and folded, words) and says what the caller can do; the lyric size setting is the operator's.
    [MuseScoreFact]
    public async Task ALineThatCannotBeDrawnIsNamedWithWhatTheCallerCanDo()
    {
        using var folder = new TempFolder();
        string word = folder.File("word.musicxml", Scores.Words(Scores.Xml("4/4", Enumerable.Repeat("C4:q D4:q E4:q F4:q", 16).ToArray()),
            string.Concat(Enumerable.Repeat("가나다라", 16))));
        var refused = await Assert.ThrowsAsync<McpException>(() => Create(Root(folder), word));
        Assert.Contains("Nothing was made", refused.Message);
        Assert.Contains("slide 1", refused.Message);
        Assert.Contains("bars 1-16 (folded 1-16)", refused.Message);
        Assert.Contains("가나다라가나다라", refused.Message);
        Assert.Contains("<end-line/>", refused.Message);
        Assert.Contains("operator", refused.Message);
        Assert.DoesNotContain(", 1, 1, 1", refused.Message);
    }
}
