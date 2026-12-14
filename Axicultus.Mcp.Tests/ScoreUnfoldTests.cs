using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>Unfolding into singing order and the slide plan: pure, no engine.</summary>
public class ScoreUnfoldTests
{
    // Bars of one whole note each, C4 D4 E4 ... so a drawn bar tells which folded bar it is.
    private static string Song(int bars) => Scores.Xml("4/4", Enumerable.Range(0, bars).Select(i => $"{"CDEFGAB"[i % 7]}{4 + i / 7}:w").ToArray());

    private static UnfoldedScore Unfold(string xml, IReadOnlyList<OrderPass>? order = null) => ScoreUnfold.Unfold(Scores.Parse(xml), order);

    private static string Bars(UnfoldedScore unfolded) => string.Join(" ", unfolded.FoldedBars);

    private static List<string?> LyricsOf(UnfoldedScore unfolded) => unfolded.Document.Descendants("measure")
        .Select(m => m.Descendants("lyric").Select(l => l.Element("text")!.Value).Distinct().SingleOrDefault()).ToList();

    [Fact]
    public void ASimpleRepeatGoesBackToTheBeginning()
    {
        var unfolded = Unfold(Scores.Mark(Song(4), 2, Scores.BackwardRepeat(), atEnd: true));
        Assert.Equal("1 2 1 2 3 4", Bars(unfolded));
        Assert.Equal([new OrderPass("1-2"), new OrderPass("1-4")], unfolded.Order);
        Assert.Empty(unfolded.Document.Descendants("repeat"));
        Assert.Equal("light-heavy", Assert.Single(unfolded.Document.Descendants("barline")).Element("bar-style")!.Value);
        Assert.Equal(Enumerable.Range(1, 6).Select(n => n.ToString()), unfolded.Document.Descendants("measure").Select(m => (string?)m.Attribute("number")));
    }

    [Fact]
    public void FirstAndSecondEndingsAreTakenByPass()
    {
        string xml = Scores.Mark(Song(5), 2, Scores.ForwardRepeat);
        xml = Scores.Mark(xml, 3, Scores.Ending("1", "start", "left"));
        xml = Scores.Mark(xml, 3, "<barline location=\"right\"><ending number=\"1\" type=\"stop\"/><repeat direction=\"backward\"/></barline>", atEnd: true);
        xml = Scores.Mark(xml, 4, Scores.Ending("2", "start", "left"));
        xml = Scores.Mark(xml, 4, Scores.Ending("2", "discontinue", "right"), atEnd: true);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 3 2 4 5", Bars(unfolded));
        Assert.Empty(unfolded.Document.Descendants("ending"));
        Assert.Empty(unfolded.Warnings);
    }

    [Fact]
    public void ARepeatPlayedThreeTimesTakesEndingsOneTwoThenThree()
    {
        string xml = Scores.Mark(Song(3), 2, Scores.Ending("1, 2", "start", "left"));
        xml = Scores.Mark(xml, 2, "<barline location=\"right\"><ending number=\"1, 2\" type=\"stop\"/><repeat direction=\"backward\"/></barline>", atEnd: true);
        xml = Scores.Mark(xml, 3, Scores.Ending("3", "start", "left"));
        Assert.Equal("1 2 1 2 1 3", Bars(Unfold(xml)));
    }

    [Fact]
    public void DaCapoAlFineStopsAtFine()
    {
        string xml = Scores.Mark(Song(4), 2, Scores.Words("Fine"), atEnd: true);
        xml = Scores.Mark(xml, 4, Scores.Words("D.C. al Fine"), atEnd: true);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 3 4 1 2", Bars(unfolded));
        Assert.Empty(unfolded.Document.Descendants("words"));
        Assert.Empty(unfolded.Warnings);
    }

    [Fact]
    public void DalSegnoAlCodaJumpsAtToCoda()
    {
        string xml = Scores.Mark(Song(5), 2, "<direction><direction-type><segno/></direction-type><sound segno=\"s\"/></direction>");
        xml = Scores.Mark(xml, 3, Scores.Words("To Coda"), atEnd: true);
        xml = Scores.Mark(xml, 4, Scores.Words("D.S. al Coda"), atEnd: true);
        xml = Scores.Mark(xml, 5, "<direction><direction-type><coda/></direction-type><sound coda=\"c\"/></direction>");
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 3 4 2 3 5", Bars(unfolded));
        Assert.Empty(unfolded.Document.Descendants("segno"));
        Assert.Empty(unfolded.Document.Descendants("coda"));
        Assert.Empty(unfolded.Document.Descendants("sound"));
    }

    [Fact]
    public void ARepeatedSectionWithALineForEachPassShowsLineKInPassK()
    {
        string xml = Scores.Mark(Song(3), 2, Scores.BackwardRepeat(), atEnd: true);
        xml = Scores.Sing(Scores.Sing(Scores.Sing(xml, 1, 1, 2), 2, 1, 2), 3, 1);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 1 2 3", Bars(unfolded));
        Assert.Equal(["1-1", "1-2", "2-1", "2-2", "1-3"], LyricsOf(unfolded));
        // Bar 3 has one line: as an order, "1-3" with line 2 shows it too.
        Assert.Equal([new OrderPass("1-2", 1), new OrderPass("1-3", 2)], unfolded.Order);
        Assert.All(unfolded.Document.Descendants("lyric"), l => Assert.Equal("1", (string?)l.Attribute("number")));
        Assert.Equal([0], unfolded.VerseStarts);
    }

    [Fact]
    public void ThreeVersesWithoutMarksAreThreePassesAndTheRefrainIsInEach()
    {
        string xml = Song(3);
        xml = Scores.Sing(Scores.Sing(Scores.Sing(xml, 1, 1, 2, 3), 2, 1, 2, 3), 3, 1);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 3 1 2 3 1 2 3", Bars(unfolded));
        Assert.Equal([0, 3, 6], unfolded.VerseStarts);
        Assert.Equal(["1-1", "1-2", "1-3", "2-1", "2-2", "1-3", "3-1", "3-2", "1-3"], LyricsOf(unfolded));
        Assert.Equal([new OrderPass("1-3", 1), new OrderPass("1-3", 2), new OrderPass("1-3", 3)], unfolded.Order);
        Assert.Empty(unfolded.Warnings);
    }

    [Fact]
    public void ClosingBarsWithOnlyALaterLineAreSungAfterThatVerseOnly()
    {
        // Three verses; bars 3-4 (an Amen) carry only line 3.
        string xml = Song(4);
        xml = Scores.Sing(Scores.Sing(Scores.Sing(Scores.Sing(xml, 1, 1, 2, 3), 2, 1, 2, 3), 3, 3), 4, 3);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 1 2 1 2 3 4", Bars(unfolded));
        Assert.Equal([0, 2, 4], unfolded.VerseStarts);
        Assert.Equal([new OrderPass("1-2", 1), new OrderPass("1-2", 2), new OrderPass("1-4", 3)], unfolded.Order);
        Assert.Equal(["3-3", "3-4"], LyricsOf(unfolded).Skip(6));
        Assert.Contains(unfolded.Warnings, w => w.StartsWith("bars 3-4 at the end have only lyric line 3") && w.Contains("give order"));
        // An order brings them back.
        Assert.Equal("1 2 3 4", Bars(Unfold(xml, [new OrderPass("1-4", 1)])));
    }

    [Fact]
    public void AMiddleBarWithOnlyALaterLineIsDrawnWithoutWordsInTheOtherVerses()
    {
        string xml = Song(3);
        xml = Scores.Sing(Scores.Sing(Scores.Sing(xml, 1, 1, 2), 2, 2), 3, 1, 2);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 3 1 2 3", Bars(unfolded));
        Assert.Equal(["1-1", null, "1-3", "2-1", "2-2", "2-3"], LyricsOf(unfolded));
        Assert.Contains(unfolded.Warnings, w => w.StartsWith("bar 2 has only lyric line 2") && w.Contains("without words"));
    }

    [Fact]
    public void ARepeatedSectionWithTwoLinesInAFourVerseSongIsDrawnAsVersesWithAWarning()
    {
        string xml = Scores.Mark(Song(4), 4, Scores.ForwardRepeat);
        xml = Scores.Mark(xml, 4, Scores.BackwardRepeat(), atEnd: true);
        foreach (int bar in new[] { 1, 2, 3 }) xml = Scores.Sing(xml, bar, 1, 2, 3, 4);
        xml = Scores.Sing(xml, 4, 1, 2);
        var unfolded = Unfold(xml);
        Assert.Equal(4, unfolded.VerseStarts.Count);
        Assert.Contains(unfolded.Warnings, w => w.StartsWith("bars 4-4 are repeated 2 times and have 2 lyric lines") && w.Contains("4 verses"));
        // Verse 2: bar 4 twice with line 2.
        Assert.Equal(["2-4", "2-4"], LyricsOf(unfolded).Skip(5 + 3).Take(2));
    }

    [Fact]
    public void AnExplicitOrderReplacesTheMarks()
    {
        string xml = Scores.Mark(Song(5), 2, Scores.BackwardRepeat(), atEnd: true);
        xml = Scores.Sing(Scores.Sing(xml, 1, 1, 2), 5, 1);
        var unfolded = Unfold(xml, [new OrderPass("1-3", 2), new OrderPass("5"), new OrderPass("1-2", 1)]);
        Assert.Equal("1 2 3 5 1 2", Bars(unfolded));
        Assert.Equal([0, 4], unfolded.VerseStarts);
        Assert.Equal(["2-1", null, null, "1-5", "1-1", null], LyricsOf(unfolded));
        Assert.Throws<McpException>(() => Unfold(xml, [new OrderPass("7-9")]));
    }

    [Fact]
    public void AnEndingThatBelongsToNoRepeatIsRefusedAndAsksForAnOrder()
    {
        string xml = Scores.Mark(Song(4), 2, Scores.Ending("1", "start", "left"));
        xml = Scores.Mark(xml, 2, Scores.Ending("1", "discontinue", "right"), atEnd: true);
        xml = Scores.Mark(xml, 3, Scores.Ending("2", "start", "left"));
        var error = Assert.Throws<McpException>(() => Unfold(xml));
        Assert.Contains("ending 1 at bar 2 belongs to no repeat", error.Message);
        Assert.Contains("give order", error.Message);
        Assert.Equal("1 2 3 1 4", Bars(Unfold(xml, [new OrderPass("1-3"), new OrderPass("1"), new OrderPass("4")])));
        // A repeat sign further on does not take in endings that are not next to it.
        xml = Scores.Mark(Song(5), 2, Scores.Ending("1", "start", "left"));
        xml = Scores.Mark(xml, 2, Scores.Ending("1", "discontinue", "right"), atEnd: true);
        xml = Scores.Mark(xml, 3, Scores.Ending("2", "start", "left"));
        xml = Scores.Mark(xml, 3, Scores.Ending("2", "discontinue", "right"), atEnd: true);
        error = Assert.Throws<McpException>(() => Unfold(Scores.Mark(xml, 5, Scores.BackwardRepeat(), atEnd: true)));
        Assert.Contains("ending 1 at bar 2 belongs to no repeat", error.Message);
    }

    [Fact]
    public void AStructureThatRunsPastTheCapIsRefused()
    {
        var error = Assert.Throws<McpException>(() => Unfold(Scores.Mark(Song(2), 2, Scores.BackwardRepeat(2000), atEnd: true)));
        Assert.Contains($"past {ScoreUnfold.MaxBars} bars", error.Message);
    }

    [Fact]
    public void AJumpToABarWithAnotherTimeSignatureWritesItAgain()
    {
        // Bars 2-3 repeated; bar 3 is in 2/4, so the jump back to bar 2 must say 4/4 again.
        string xml = Scores.Mark(Scores.Xml("4/4", "C4:w", "D4:w", "E4:h"), 3, "<attributes><time><beats>2</beats><beat-type>4</beat-type></time></attributes>");
        xml = Scores.Mark(Scores.Mark(xml, 2, Scores.ForwardRepeat), 3, Scores.BackwardRepeat(), atEnd: true);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 3 2 3", Bars(unfolded));
        var fourth = unfolded.Document.Descendants("measure").ElementAt(3);
        Assert.Equal("4", fourth.Element("attributes")!.Element("time")!.Element("beats")!.Value);
        Assert.Null(unfolded.Document.Descendants("measure").ElementAt(1).Element("attributes"));
    }

    [Fact]
    public void AJumpBackToTheFirstBarDoesNotWriteItsKeyTimeAndClefAgain()
    {
        // Otherwise the line before the jump ends with a courtesy clef and time signature.
        var unfolded = Unfold(Scores.Mark(Song(3), 3, Scores.BackwardRepeat(), atEnd: true));
        Assert.Equal("1 2 3 1 2 3", Bars(unfolded));
        var measures = unfolded.Document.Descendants("measure").ToList();
        Assert.NotNull(measures[0].Element("attributes")!.Element("clef"));
        Assert.Null(measures[3].Element("attributes"));
    }
}

public class ScoreLayoutTests
{
    private static IReadOnlyList<ScoreMeasure> Bars(int count, string time = "4/4") =>
        Scores.Parse(Scores.Xml(time, Enumerable.Repeat("C4:w", count).Select(b => time == "4/4" ? b : "C4:h.").ToArray())).Measures;

    [Fact]
    public void TheLastLineNeverHoldsOneBarWhenANeighbourCanGiveOne()
    {
        var plan = ScoreLayout.Plan(Bars(5), [0], compact: false);
        Assert.Equal(3, plan.LineStarts.Count);
        Assert.True(5 - plan.LineStarts[^1] >= 2);
        Assert.Equal([0, plan.LineStarts[2]], plan.SlideStarts);
    }

    [Fact]
    public void ACompactPlanSavesASlideWithOneLine()
    {
        var plan = ScoreLayout.Plan(Bars(5), [0], compact: true);
        Assert.Equal(2, plan.LineStarts.Count);
        Assert.Single(plan.SlideStarts);
    }

    [Fact]
    public void EachVerseStartsOnANewSlide()
    {
        var measures = Bars(9);
        var plan = ScoreLayout.Plan(measures, [0, 3, 6], compact: false);
        Assert.Equal([0, 3, 6], plan.SlideStarts);
        Assert.Equal([1, 2, 3], plan.VerseSlides);
        var copy = ScoreDeck.ProjectionCopy(Scores.Parse(Scores.Xml("4/4", Enumerable.Repeat("C4:w", 9).ToArray())).Document, plan);
        var prints = copy.Descendants("measure").Select(m => m.Element("print")?.Attributes().Single().Name.LocalName ?? "").ToList();
        Assert.Equal(["", "new-system", "", "new-page", "new-system", "", "new-page", "new-system", ""], prints);
        Assert.Equal("22", copy.Root!.Element("defaults")!.Element("scaling")!.Element("millimeters")!.Value);
    }

    [Fact]
    public void APickupStaysOnTheLineOfTheBarAfterIt()
    {
        var measures = Scores.Parse(Scores.Xml("4/4", "*C4:q", "C4:w", "C4:w", "C4:w", "*C4:h.")).Measures;
        var plan = ScoreLayout.Plan(measures, [0], compact: false);
        Assert.DoesNotContain(1, plan.LineStarts);
        Assert.DoesNotContain(4, plan.LineStarts);
    }
}
