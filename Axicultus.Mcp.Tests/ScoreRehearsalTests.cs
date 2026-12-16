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

    // The beams of the drawn bars: each bar's notes as "begin", "continue", "end" or "-" (none), by bar.
    private static List<string> DrawnBeams(XDocument copy) => copy.Descendants("measure")
        .Select(m => string.Join(" ", m.Elements("note").Where(n => n.Element("chord") is null).Select(n => n.Element("beam")?.Value ?? "-"))).ToList();

    // A bar without the caller's beams that a line starts inside (its last sixteenth is the next phrase's pickup) is beamed
    // as the whole bar would be, a beat (a quarter in 4/4) a group: the piece keeps 4+4+4+3, not what MuseScore makes of a
    // bar of fifteen sixteenths. MuseScore beams no note without a <beam> once the file has any: the score has none of the
    // caller's, so the bar that is not split is beamed by the same rule. Every level is written: sixteenths have two beams,
    // a sixteenth beside a dotted eighth a hook.
    [Fact]
    public void ABarALineStartsInsideIsBeamedByTheBeatsOfTheWholeBar()
    {
        string xml = Scores.Words(Scores.Xml("4/4", string.Join(" ", Enumerable.Repeat("C4:s", 16)), "C4:e. D4:s E4:s F4:e. G4:h"),
            "가나다라마바사아자차카타파하가/ 나다라마바사/");
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
        var plan = ScoreLayout.Plan(MusicXmlScore.Parse(unfolded.Document).Measures, unfolded.VerseStarts);
        Assert.Contains(new Spot(0, new Rational(15, 4)), plan.LineStarts);
        var copy = ScoreDeck.ProjectionCopy(unfolded.Document, plan);
        Assert.Equal(["begin continue continue end begin continue continue end begin continue continue end begin continue end", "-",
            "begin end begin end -"], DrawnBeams(copy));
        var levels = copy.Descendants("measure").Select(m => m.Elements("note").Select(n => string.Join("+", n.Elements("beam").Select(b => b.Value)))).ToList();
        Assert.All(levels[0], level => Assert.Matches("^(begin|continue|end)\\+\\1$", level));
        Assert.Equal(["begin", "end+backward hook", "begin+forward hook", "end", ""], levels[2]);
    }

    // In 6/8 a group is a dotted quarter (three eighths), in 9/8 and 12/8 too; a rest ends a group.
    [Fact]
    public void ACompoundBarIsBeamedByDottedQuarters()
    {
        string xml = Scores.Words(Scores.Xml("6/8", "C4:e D4:e E4:e F4:e r:e G4:e", "C4:q. D4:q."), "가나다라/ 마바사//");
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
        var plan = ScoreLayout.Plan(MusicXmlScore.Parse(unfolded.Document).Measures, unfolded.VerseStarts);
        Assert.Contains(new Spot(0, new Rational(5, 2)), plan.LineStarts);
        Assert.Equal(["begin continue end - -", "-", "- -"], DrawnBeams(ScoreDeck.ProjectionCopy(unfolded.Document, plan)));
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

    // Rehearsal 2 (hymn 122): a three-verse song whose refrain is written once, in line 1, and starts with a pickup at the
    // end of the last verse bar. The refrain's line starts inside that bar, which shows verse k's words before the pickup;
    // its lyricLine is that of the words it shows: 1 after every verse, not the verse's line.
    [Fact]
    public void ARefrainLineStartingAtItsPickupInsideALaterVersesBarSaysLyricLine1()
    {
        var document = Scores.Parse(Scores.Xml("4/4", "C4:w", "C4:h D4:h", "E4:w")).Document;
        var notes = document.Descendants("note").ToList();
        string[][] texts = [["가", "나", "다"], ["라", "마", "바"], ["엎"], ["드"]];
        for (int i = 0; i < notes.Count; i++)
            for (int line = 0; line < texts[i].Length; line++)
                notes[i].Add(new XElement("lyric", new XAttribute("number", line + 1), new XElement("syllabic", "single"),
                    new XElement("text", texts[i][line]), i == 1 && line == 0 ? new XElement("end-paragraph") : null));
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(document.ToString()));
        Assert.Equal([0, 3, 6], unfolded.VerseStarts);
        Assert.Equal([1, 1, 1, 2, 2, 1, 3, 3, 1], unfolded.LyricLines);
        Assert.Equal([null, null, null, null, 1, null, null, 1, null], unfolded.Line1From);
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        var plan = ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts);
        var lines = ScoreDeck.Lines(plan, unfolded.FoldedBars, unfolded.LyricLines, ScoreDeck.Line1Onsets(unfolded, drawn))
            .SelectMany(s => s.Lines.Select(l => (s.Verse, l.Text, l.LyricLine))).ToList();
        Assert.Equal([(1, "가 라", 1), (1, "엎 드", 1), (2, "나 마", 2), (2, "엎 드", 1), (3, "다 바", 3), (3, "엎 드", 1)], lines);
        // Without where the pickup starts, the refrain's line after verse 2 took the bar's line: what rehearsal 2 saw.
        Assert.Equal(2, ScoreDeck.Lines(plan, unfolded.FoldedBars, unfolded.LyricLines).SelectMany(s => s.Lines).ElementAt(3).LyricLine);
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

    // What the title frame's texts touch on a page, from the outlines' boxes: a chord symbol under the title is named, one
    // beside it is not; the staff lines and notes far below are not.
    [Theory]
    [InlineData(280, 700, "Harmony")]
    [InlineData(320, 700, null)]
    [InlineData(320, 290, "Text (the title and a credit)")]
    public void WhatTheTitleTouchesIsNamed(int chordLeft, int creditLeft, string? touched)
    {
        using var folder = new TempFolder();
        string svg = folder.File("page-1.svg", $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1000 600" width="100mm" height="60mm">
            <path class="Text" d="M100,100 L300,100 L300,150 L100,150 Z"/>
            <path class="Text" d="M{creditLeft},100 L900,100 L900,120 Z"/>
            <path class="Harmony" d="M{chordLeft},140 L400,140 L400,190 Z"/>
            <path class="Note" transform="matrix(1,0,0,1,200,380)" d="M0,0 L10,10"/>
            <polyline class="StaffLines" points="0,400 1000,400"/>
            </svg>
            """);
        Assert.Equal(touched, ScoreLyrics.TitleClash(svg));
    }
}

/// <summary>Rehearsal findings that need MuseScore: a slide too tall or a line too wide is handled by itself, and a line
/// that cannot be drawn is named. Skipped without MuseScore.</summary>
[Collection(MuseScoreAloneCollection.Name)]
public class ScoreRehearsalDrawnTests
{
    private static async Task<ScoreDeckResult> Create(DataRoot root, string xml)
    {
        var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx", look: ScoreLook.PlainName);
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

    /// <summary>A slide picture's dark pixels (as <see cref="ScoreDeckDrawnTests.Systems"/> counts them) a row.</summary>
    private static (int Width, int[][] Dark) DarkRows(string png)
    {
        var frame = new System.Windows.Media.Imaging.FormatConvertedBitmap(System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(png))),
            System.Windows.Media.PixelFormats.Bgra32, null, 0);
        int width = frame.PixelWidth, height = frame.PixelHeight;
        var pixels = new byte[width * height * 4];
        frame.CopyPixels(pixels, width * 4, 0);
        return (width, Enumerable.Range(0, height).Select(y => Enumerable.Range(0, width).Where(x =>
        {
            int i = (y * width + x) * 4;
            return pixels[i + 3] > 128 && pixels[i] + pixels[i + 1] + pixels[i + 2] < 3 * 128;
        }).ToArray()).ToArray());
    }

    // The row of a slide's top staff line.
    private static int FirstStaffRow(string png)
    {
        var (width, dark) = DarkRows(png);
        return Array.FindIndex(dark, row => row.Length > width / 2);
    }

    // The title and its credit on slide 1 take no more room than the top of every other slide: slide 1's first staff is
    // where slide 2's is, the title is drawn above it in the middle and the composer on the right.
    [MuseScoreFact]
    public async Task TheTitleOnTheFirstSlideTakesNoRoomFromItsLines()
    {
        using var folder = new TempFolder();
        string score = Scores.Words(Scores.Xml("4/4", Enumerable.Range(0, 4).SelectMany(_ => new[] { "E4:q F4:q G4:q E4:q", "D4:h C4:h" }).ToArray()),
            "주님의 은혜로/ 우리를 살리신/ 주님께 영광을/ 영원히 드리세//")
            .Replace("</work>", "</work><identification><creator type=\"composer\">시험 작곡</creator></identification>");
        string xml = folder.File("credit.musicxml", score);
        var deck = await Create(Root(folder), xml);
        Assert.Equal([2, 2], deck.Lines.Select(l => l.Lines.Count));
        int first = FirstStaffRow(deck.Slides[0]), second = FirstStaffRow(deck.Slides[1]);
        Assert.InRange(first, second - 2, second + 2);
        var (width, dark) = DarkRows(deck.Slides[0]);
        var above = dark.Take(first - 10).SelectMany(row => row).ToList();
        Assert.Contains(above, x => x > width * 2 / 5 && x < width * 3 / 5);
        Assert.Contains(above, x => x > width * 4 / 5);
        Assert.DoesNotContain(deck.Warnings, w => w.Contains("title"));
    }

    // A title and a credit too long for one line together: the title is drawn in its own frame above the first line,
    // MuseScore's way, the warning says so, and nothing on slide 1 touches anything else.
    [MuseScoreFact]
    public async Task ATitleAndACreditTooLongForOneLineAreDrawnAsMuseScoreDrawsThem()
    {
        using var folder = new TempFolder();
        string credit = string.Concat(Enumerable.Repeat("Words and Music by Someone Long ", 6));
        string score = Scores.Words(Scores.Xml("4/4", Enumerable.Range(0, 4).SelectMany(_ => new[] { "E4:q F4:q G4:q E4:q", "D4:h C4:h" }).ToArray()),
            "주님의 은혜로/ 우리를 살리신/ 주님께 영광을/ 영원히 드리세//")
            .Replace("<work-title>시험 곡</work-title>", $"<work-title>{string.Concat(Enumerable.Repeat("아주 긴 제목의 시험 곡 ", 4))}</work-title>")
            .Replace("</work>", $"</work><identification><creator type=\"composer\">{credit}</creator></identification>");
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(score));
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        var engine = Axicultus.ScoreEditor.MuseScoreEngine.Find()!;
        var (_, layout, _, warnings) = await ScoreDeck.FitAsync(engine, unfolded, drawn, 17, 13, Directory.CreateDirectory(Path.Combine(folder.Path, "work")).FullName, default);
        Assert.Contains(warnings, w => w.Contains("frame of its own") && w.Contains("the title and a credit"));
        Assert.Null(ScoreLyrics.TitleClash(layout.Svgs[0]));
    }

    // The piece of a split bar is drawn with the beams of the whole bar: of its fifteen sixteenths none has a flag (MuseScore
    // reads a beam's "end" as no mode of its own and would count the short bar's beats from its end); only the pickup
    // sixteenth, alone on the next line, has one. The unsplit bars, beamed by the same rule, have none either.
    [MuseScoreFact]
    public async Task ThePiecesOfASplitBarAreDrawnWithTheBeamsOfTheWholeBar()
    {
        using var folder = new TempFolder();
        string xml = Scores.Words(Scores.Xml("4/4", string.Join(" ", Enumerable.Repeat("C4:s", 16)), "C4:s D4:s E4:s F4:s G4:e A4:e B4:h"),
            "가나다라마바사아자차카타파하가/ 나다라마바사아자/");
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        var plan = ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts);
        Assert.Contains(new Spot(0, new Rational(15, 4)), plan.LineStarts);
        var engine = Axicultus.ScoreEditor.MuseScoreEngine.Find()!;
        var layout = await ScoreDeck.LayoutAsync(engine, unfolded.Document, plan, 17, drawn, Path.Combine(folder.Path, "layout"), default);
        Assert.Equal(1, layout.Svgs.Sum(svg => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(svg), "class=\"Hook\"").Count));
    }

    // A first line with chord symbols over high notes (the hymn's C6, or C7 under two chords all along the line): the title
    // on slide 1 touches nothing of the first line and stays on one line with the credit (MuseScore 4.6.5 keeps the first
    // system clear of the frame's texts); were it to touch, it would be drawn in a frame of its own with a warning.
    [MuseScoreTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheTitleNeverTouchesChordSymbolsOverHighNotes(bool allC7)
    {
        using var folder = new TempFolder();
        string hymn = ScoreLyricsTests.Hymn().Replace("</work>", "</work><identification><creator type=\"composer\">시험 작곡</creator></identification>");
        foreach (var (bar, chord) in new[] { (1, "A"), (2, "E") })
            hymn = Scores.Mark(hymn, bar, $"<harmony><root><root-step>{chord}</root-step></root><kind>dominant</kind><bass><bass-step>G</bass-step><bass-alter>1</bass-alter></bass></harmony>");
        // Bars 1 and 2 also take a chord over their C6 on beat 3; or every note of the first line is a C7 under two chords.
        var document = XDocument.Parse(hymn);
        var notes = document.Descendants("measure").Take(2).SelectMany(m => m.Elements("note"));
        foreach (var note in (allC7 ? notes : notes.Where(n => (string?)n.Element("pitch")?.Element("octave") == "6")).ToList())
        {
            if (allC7) note.Element("pitch")!.ReplaceNodes(new XElement("step", "C"), new XElement("octave", 7));
            foreach (int _ in Enumerable.Range(0, allC7 ? 2 : 1))
                note.AddBeforeSelf(XElement.Parse("<harmony><root><root-step>F</root-step><root-alter>1</root-alter></root><kind>minor-seventh</kind></harmony>"));
        }
        hymn = document.ToString();
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(hymn));
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        var engine = Axicultus.ScoreEditor.MuseScoreEngine.Find()!;
        var (_, layout, _, warnings) = await ScoreDeck.FitAsync(engine, unfolded, drawn, 17, 13, Directory.CreateDirectory(Path.Combine(folder.Path, "work")).FullName, default);
        Assert.Contains("class=\"Harmony\"", File.ReadAllText(layout.Svgs[0]));
        Assert.Null(ScoreLyrics.TitleClash(layout.Svgs[0]));
        using var zip = System.IO.Compression.ZipFile.OpenRead(layout.Mscz);
        using var reader = new StreamReader(zip.Entries.First(e => e.FullName.EndsWith(".mscx")).Open());
        Assert.Contains("<boxAutoSize>0</boxAutoSize>", reader.ReadToEnd());
        Assert.DoesNotContain(warnings, w => w.Contains("frame of its own"));
    }

    // Chord symbols on every beat of a bar's rest (rehearsal 5, song 4: A E7 D/F# E/G#): MuseScore's own least space
    // between neighbours, 0.5 staff spaces, ran D/F# and E/G# together; they keep half an em of their face apart.
    [MuseScoreFact]
    public async Task NeighbouringChordSymbolsKeepHalfAnEmApart()
    {
        using var folder = new TempFolder();
        string xml = Scores.Words(Scores.Xml("4/4", "r:w", "C5:q C5:q C5:q C5:q"), "우 리 에 게");
        static string Chord(string root, string kind, string? bass, int offset) => $"<harmony><root><root-step>{root}</root-step></root><kind>{kind}</kind>" +
            (bass is null ? "" : $"<bass><bass-step>{bass}</bass-step><bass-alter>1</bass-alter></bass>") + $"<offset>{offset}</offset></harmony>";
        // After the bar's attributes (the divisions the offsets count in), before its rest.
        var document = XDocument.Parse(xml.Replace(Scores.DocType, ""));
        document.Descendants("measure").First().Element("note")!.AddBeforeSelf(
            new[] { Chord("A", "major", null, 0), Chord("E", "dominant", null, 4), Chord("D", "major", "F", 8), Chord("E", "major", "G", 12) }.Select(XElement.Parse));
        var unfolded = ScoreUnfold.Unfold(MusicXmlScore.Parse(document));
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        var engine = Axicultus.ScoreEditor.MuseScoreEngine.Find()!;
        var (_, layout, _, _) = await ScoreDeck.FitAsync(engine, unfolded, drawn, 17, 13, Directory.CreateDirectory(Path.Combine(folder.Path, "work")).FullName, default);

        var svg = XDocument.Load(layout.Svgs[0]).Root!;
        var staff = svg.Descendants().Where(e => (string?)e.Attribute("class") == "StaffLines").Select(ScoreLyrics.Box).OfType<System.Windows.Rect>()
            .Select(r => Math.Round(r.Top, 3)).Distinct().Order().Take(2).ToList();
        double space = staff[1] - staff[0];
        Assert.InRange(space, 1, 100);
        double chordPoints;
        using (var zip = System.IO.Compression.ZipFile.OpenRead(layout.Mscz))
        using (var reader = new StreamReader(zip.Entries.First(e => e.FullName.EndsWith(".mss")).Open()))
            chordPoints = double.Parse(XDocument.Load(reader).Root!.Element("Style")!.Element("chordSymbolAFontSize")!.Value, System.Globalization.CultureInfo.InvariantCulture);
        double em = chordPoints / 5 * space;
        // Each glyph is a path of its own: A (1), E7 (2), D/F# (4), E/G# (4).
        var glyphs = svg.Descendants().Where(e => (string?)e.Attribute("class") == "Harmony").Select(ScoreLyrics.Box).OfType<System.Windows.Rect>().OrderBy(r => r.Left).ToList();
        Assert.Equal(11, glyphs.Count);
        int[] ends = [0, 2, 6, 10];
        for (int i = 0; i + 1 < ends.Length; i++)
        {
            double gap = glyphs[ends[i] + 1].Left - glyphs[ends[i]].Right;
            Assert.True(gap >= 0.45 * em, $"chord symbols {i + 1} and {i + 2}: {gap / em:0.00} em apart (em {em:0.0}; {string.Join(" ", glyphs.Select(g => $"{g.Left:0}-{g.Right:0}/{g.Top:0}"))})");
        }
    }
}
