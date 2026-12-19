using System.Xml.Linq;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>What the code review of package 3 found in the score code, on synthetic scores: a word that goes on across a
/// jump, a line split into more pieces than the greedy cut allowed, and the beats of a bar that starts inside a beat.</summary>
public class ScoreReviewTests
{
    // One syllable per note in document order: "아-" begins a word, "-자" ends it, "-라-" is inside it, "가" is a word.
    private static string Syllables(string xml, params string[] syllables)
    {
        var document = XDocument.Parse(xml.Replace(Scores.DocType, ""));
        var notes = document.Descendants("note").ToList();
        for (int i = 0; i < syllables.Length; i++)
        {
            string s = syllables[i];
            string syllabic = (s.StartsWith('-'), s.EndsWith('-')) switch { (false, false) => "single", (false, true) => "begin", (true, false) => "end", _ => "middle" };
            notes[i].Add(new XElement("lyric", new XAttribute("number", 1), new XElement("syllabic", syllabic), new XElement("text", s.Trim('-'))));
        }
        return document.ToString();
    }

    private const string Bar = "C4:q D4:q E4:q F4:q";

    // The word the bar before the endings begins ends in each ending ("아자" in the first, "아파" in the second).
    private static readonly string[] Endings = ["가", "나", "다", "라", "마", "바", "사", "아-", "-자", "차", "카", "타", "-파", "하", "거", "너"];

    private static List<string> Drawn(UnfoldedScore unfolded) =>
        unfolded.Document.Descendants("lyric").Select(l => $"{l.Element("syllabic")!.Value}:{l.Element("text")!.Value}").ToList();

    // Review finding 1: on the second pass the order goes from bar 2 to the second ending inside the word; the word goes on
    // there, so it is neither closed at bar 2 nor opened again at bar 4, and no warning asks to check the order.
    [Fact]
    public void AWordThatEndsInEachEndingIsNotCutAtTheJumpToTheSecond()
    {
        string xml = Scores.Xml("4/4", Bar, Bar, Bar, Bar);
        xml = Scores.Mark(xml, 3, Scores.Ending("1", "start", "left"));
        xml = Scores.Mark(xml, 3, "<barline location=\"right\"><ending number=\"1\" type=\"stop\"/><repeat direction=\"backward\"/></barline>", atEnd: true);
        xml = Scores.Mark(xml, 4, Scores.Ending("2", "start", "left"));
        xml = Scores.Mark(xml, 4, Scores.Ending("2", "discontinue", "right"), atEnd: true);
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(Syllables(xml, Endings)));
        Assert.Equal(["1", "2", "3", "1", "2", "4"], unfolded.FoldedBars);
        Assert.DoesNotContain(unfolded.Warnings, w => w.Contains("word"));
        var drawn = Drawn(unfolded);
        Assert.Equal(["begin:아", "end:자"], drawn.Skip(7).Take(2));
        Assert.Equal(["begin:아", "end:파"], drawn.Skip(19).Take(2));
        Assert.Equal("가 나 다 라 마 바 사 아자 차 카 타 가 나 다 라 마 바 사 아파 하 거 너",
            Assert.Single(ScoreDeck.Lyrics(MusicXmlScore.Parse(unfolded.Document), unfolded.VerseStarts, unfolded.FoldedBars)).Text);
    }

    // The same at a To Coda jump: bar 2 says To Coda and ends with "아", which "자" ends in bar 3 and "파" in the Coda.
    [Fact]
    public void AWordThatEndsInTheCodaIsNotCutAtTheToCodaJump()
    {
        string xml = Scores.Xml("4/4", Bar, Bar, Bar, Bar);
        xml = Scores.Mark(xml, 2, Scores.Words("To Coda"), atEnd: true);
        xml = Scores.Mark(xml, 3, Scores.Words("D.C. al Coda"), atEnd: true);
        xml = Scores.Mark(xml, 4, "<direction><direction-type><coda/></direction-type></direction>");
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(Syllables(xml, Endings)));
        Assert.Equal(["1", "2", "3", "1", "2", "4"], unfolded.FoldedBars);
        Assert.DoesNotContain(unfolded.Warnings, w => w.Contains("word"));
        Assert.Equal(["begin:아", "end:파"], Drawn(unfolded).Skip(19).Take(2));
    }

    // A word the order really leaves (it lands on a word's start) is still closed and named, as before.
    [Fact]
    public void AWordLeftAtAJumpThatLandsOnANewWordIsStillClosedAndNamed()
    {
        string xml = Scores.Xml("4/4", Bar, Bar, Bar, Bar);
        string[] syllables = [.. Endings[..12], "파", .. Endings[13..]];
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(Syllables(xml, syllables)), [new OrderPass("1-2"), new OrderPass("4")]);
        Assert.Contains(unfolded.Warnings, w => w.Contains("leaves a word unfinished in bar 2") && w.Contains("bar 4"));
        Assert.Equal(["single:아", "single:파"], Drawn(unfolded).Skip(7).Take(2));
    }

    // Review finding 2: a line MuseScore drew too wide, to be drawn in three pieces, with word boundaries at about 16% and
    // 48% of its width. The first cut, nearest a third, took 48% and left nothing for the second: the line was Unsplit
    // although the two boundaries make three pieces.
    [Fact]
    public void ALineToBeDrawnInThreePiecesUsesTheOnlyTwoBoundariesItHas()
    {
        string eighths = string.Join(" ", Enumerable.Repeat("C4:e", 8));
        string xml = Scores.Words(Scores.Xml("4/4", eighths, eighths), "가나 다라마바사아 자차카타파하가나");
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
        var measures = MusicXmlScore.Parse(unfolded.Document).Measures;
        var whole = ScoreLayout.Plan(measures, unfolded.VerseStarts, lineTenths: 2000);
        Assert.Single(whole.Lines);
        var fixes = new PlanFixes(new Dictionary<Spot, int> { [whole.Lines[0].Start] = 3 }, new HashSet<Spot>());
        var plan = ScoreLayout.Plan(measures, unfolded.VerseStarts, lineTenths: 2000, fixes: fixes);
        Assert.Empty(plan.Unsplit);
        Assert.Equal([new Spot(0, Rational.Zero), new Spot(0, new Rational(1, 1)), new Spot(1, Rational.Zero)], plan.LineStarts);
    }

    // Each drawn bar's notes as "begin", "continue", "end" or "-" (no beam), by bar.
    private static List<string> DrawnBeams(XDocument copy) => copy.Descendants("measure")
        .Select(m => string.Join(" ", m.Elements("note").Where(n => n.Element("chord") is null).Select(n => n.Element("beam")?.Value ?? "-"))).ToList();

    // Review finding 3: a 4/4 song without beams whose pickup is three eighths (the and of 3, 4, the and of 4), with a line
    // that starts inside bar 2, so the tool beams every bar. The pickup's beats are counted from where it starts in a whole
    // bar: the first eighth alone, the last two beamed. The bar completing the pickup starts on the beat (D-E beamed, F alone).
    [Fact]
    public void APickupIsBeamedByTheBeatsItHasInAWholeBar()
    {
        string xml = Scores.Words(Scores.Xml("4/4", "*C4:e D4:e E4:e", "F4:q G4:q A4:e B4:e C5:q", "*C4:q D4:e E4:e F4:e"), "가나다 라마/ 바사아 자차카타");
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
        var plan = ScoreLayout.Plan(MusicXmlScore.Parse(unfolded.Document).Measures, unfolded.VerseStarts);
        Assert.Contains(new Spot(1, new Rational(2, 1)), plan.LineStarts);
        Assert.Equal(["- begin end", "- -", "begin end -", "- begin end -"], DrawnBeams(ScoreDeck.ProjectionCopy(unfolded.Document, plan)));
    }

    // Coordinator's review of finding 3: two bars written as split bars in a row (2.5 + 1.5, then 2 + 2). The second part of
    // the first (three eighths) is paired with its first part, never tried as a first part with the next bar's first part:
    // it starts at 2.5 and is beamed as the whole bar would be (the and of 3 alone, 4 and its and beamed).
    [Fact]
    public void TwoSplitBarsInARowArePairedFromTheLeft()
    {
        string xml = Scores.Xml("4/4", "C4:q D4:q E4:q F4:q", "*C4:q D4:q E4:e", "*F4:e G4:e A4:e", "*C4:q D4:q", "*E4:e F4:e G4:q", "C4:q D4:q E4:q F4:q");
        xml = Scores.Words(xml, "가나/ 다라 마바사 아자차 카타 파하거 너더러머");
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
        var plan = ScoreLayout.Plan(MusicXmlScore.Parse(unfolded.Document).Measures, unfolded.VerseStarts);
        Assert.Contains(new Spot(0, new Rational(2, 1)), plan.LineStarts);
        var beams = DrawnBeams(ScoreDeck.ProjectionCopy(unfolded.Document, plan));
        Assert.Equal(["- - -", "- begin end", "- -", "begin end -"], beams.Skip(2).Take(4));
    }

    // Where each bar's first note is in a whole bar: pairs from the left (first part on the beat, second part ending at the
    // barline), the first bar a pickup, the last bar on the beat, a short bar without a partner in the middle a pickup.
    [Theory]
    [InlineData("*C4:q|C4:w|*C4:h C4:q", "3 0 0")]                   // pickup, completing bar at the end
    [InlineData("C4:w|*C4:h C4:e|*C4:e C4:q|*C4:h|*C4:h|C4:w", "0 0 2.5 0 2 0")] // two split bars in a row
    [InlineData("*C4:q|C4:w|*C4:h C4:q|*C4:q|*C4:h|*C4:h", "3 0 0 3 0 2")]      // completing bar, next verse's pickup, a split bar
    [InlineData("C4:w|*C4:q.|*C4:q.|C4:w", "0 0 2.5 0")]              // two parts that make less than a bar
    [InlineData("C4:w|*C4:q|C4:w", "0 3 0")]                          // a pickup sung again after a full bar
    public void ShortImplicitBarsStartWhereTheyLieInAWholeBar(string bars, string starts)
    {
        var document = XDocument.Parse(Scores.Xml("4/4", bars.Split('|')).Replace(Scores.DocType, ""));
        var measures = document.Descendants("measure").ToList();
        var within = ScoreDeck.Starts(measures, measures.Select(_ => 4).ToList(), measures.Select(_ => (4, 4)).ToList());
        Assert.Equal(starts, string.Join(" ", within.Select(s => s.ToString(System.Globalization.CultureInfo.InvariantCulture))));
    }

    // A bar split at a repeat: its first part starts on the beat, its second part where the first one ends.
    [Fact]
    public void TheSecondPartOfABarSplitAtARepeatIsBeamedFromWhereTheFirstEnds()
    {
        // Bar 2 is the first part (two and a half beats: q q e), bar 3 the second part (e e e): the and of 3, 4, the and of 4.
        string xml = Scores.Xml("4/4", "C4:q D4:q A4:e B4:e C5:q", "*C4:q D4:q E4:e", "*F4:e G4:e A4:e", "C4:q D4:q E4:q F4:q");
        xml = Scores.Words(xml, "가나/ 다라마 바사아 자차카 타파하거");
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
        var plan = ScoreLayout.Plan(MusicXmlScore.Parse(unfolded.Document).Measures, unfolded.VerseStarts);
        Assert.Contains(plan.LineStarts, s => s.InsideBar);
        var beams = DrawnBeams(ScoreDeck.ProjectionCopy(unfolded.Document, plan));
        Assert.Equal(["- - -", "- begin end"], beams.Skip(beams.Count - 3).Take(2));
    }
}
