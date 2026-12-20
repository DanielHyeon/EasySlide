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
    public void ADoubleBarlineBetweenTwoPartsStaysAndOneAtTheEndOrAtARepeatDoesNot()
    {
        const string Double = "<barline location=\"right\"><bar-style>light-light</bar-style></barline>";
        string xml = Scores.Mark(Scores.Mark(Song(4), 1, Double, atEnd: true), 4, Double, atEnd: true);
        xml = Scores.Mark(xml, 2, Scores.BackwardRepeat().Replace("<repeat", "<bar-style>light-light</bar-style><repeat"), atEnd: true);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 1 2 3 4", Bars(unfolded));
        Assert.Equal(["1 light-light", "3 light-light", "6 light-heavy"], unfolded.Document.Descendants("barline")
            .Select(b => $"{(string?)b.Parent!.Attribute("number")} {Assert.Single(b.Elements()).Value}"));
    }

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

    /// <summary>Adds endings: each (first bar, last bar, numbers, whether it ends with a repeat sign).</summary>
    private static string WithEndings(string xml, params (int First, int Last, string Numbers, bool Repeat)[] endings)
    {
        foreach (var (first, last, numbers, repeat) in endings)
        {
            xml = Scores.Mark(xml, first, Scores.Ending(numbers, "start", "left"));
            xml = Scores.Mark(xml, last, repeat
                ? $"<barline location=\"right\"><ending number=\"{numbers}\" type=\"stop\"/><repeat direction=\"backward\"/></barline>"
                : Scores.Ending(numbers, "discontinue", "right"), atEnd: true);
        }
        return xml;
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void NEndingsEachWithItsOwnRepeatSignAreSungOnePassEach(int n)
    {
        // A hymn of n verses engraved with n endings: bar 1 the body with n lines, bar k+1 ending k with line k and a
        // repeat sign (the last ending without), bar n+2 after them with line 1.
        string xml = WithEndings(Song(n + 2), [.. Enumerable.Range(1, n).Select(k => (k + 1, k + 1, k.ToString(), k < n))]);
        xml = Scores.Sing(xml, 1, [.. Enumerable.Range(1, n)]);
        for (int k = 1; k <= n; k++) xml = Scores.Sing(xml, k + 1, k);
        xml = Scores.Sing(xml, n + 2, 1);
        var unfolded = Unfold(xml);
        Assert.Equal(string.Join(" ", Enumerable.Range(1, n).SelectMany(k => new[] { 1, k + 1 }).Append(n + 2)), Bars(unfolded));
        Assert.Equal([.. Enumerable.Range(1, n).SelectMany(k => new[] { $"{k}-1", $"{k}-{k + 1}" }), "1-" + (n + 2)], LyricsOf(unfolded));
        Assert.Empty(unfolded.Warnings);
    }

    [Fact]
    public void EndingsTwoBarsLongEachWithItsOwnRepeatSign()
    {
        // Body bars 1-2, ending 1 bars 3-4, ending 2 bars 5-6 (each with a repeat sign), ending 3 bars 7-8, bar 9 after.
        string xml = WithEndings(Song(9), (3, 4, "1", true), (5, 6, "2", true), (7, 8, "3", false));
        foreach (int bar in new[] { 1, 2 }) xml = Scores.Sing(xml, bar, 1, 2, 3);
        xml = Scores.Sing(Scores.Sing(Scores.Sing(Scores.Sing(xml, 3, 1), 4, 1), 5, 2), 6, 2);
        xml = Scores.Sing(Scores.Sing(Scores.Sing(xml, 7, 3), 8, 3), 9, 1);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 3 4 1 2 5 6 1 2 7 8 9", Bars(unfolded));
        Assert.Equal(["1-1", "1-2", "1-3", "1-4", "2-1", "2-2", "2-5", "2-6", "3-1", "3-2", "3-7", "3-8", "1-9"], LyricsOf(unfolded));
        // Two passes, ending 1 two bars long.
        Assert.Equal("1 2 3 4 1 2 5 6", Bars(Unfold(WithEndings(Song(6), (3, 4, "1", true), (5, 5, "2", false)))));
    }

    [Fact]
    public void EndingsOneTwoThenThreeShowLineKInPassK()
    {
        string xml = WithEndings(Song(3), (2, 2, "1, 2", true), (3, 3, "3", false));
        xml = Scores.Sing(Scores.Sing(Scores.Sing(xml, 1, 1, 2, 3), 2, 1, 2), 3, 3);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 1 2 1 3", Bars(unfolded));
        Assert.Equal(["1-1", "1-2", "2-1", "2-2", "3-1", "3-3"], LyricsOf(unfolded));
    }

    [Fact]
    public void EndingsOneThenTwoAndThreeTakeTheSecondEndingTwice()
    {
        // The "2, 3" ending needs its repeat sign for pass 2; pass 3, the last, goes on past it.
        string xml = WithEndings(Song(4), (2, 2, "1", true), (3, 3, "2, 3", true));
        xml = Scores.Sing(Scores.Sing(Scores.Sing(Scores.Sing(xml, 1, 1, 2, 3), 2, 1), 3, 2, 3), 4, 1);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 1 3 1 3 4", Bars(unfolded));
        Assert.Equal(["1-1", "1-2", "2-1", "2-3", "3-1", "3-3", "1-4"], LyricsOf(unfolded));
        Assert.Empty(unfolded.Warnings);
    }

    [Fact]
    public void APickupBeforeARepeatWithThreeEndingsIsSungOnce()
    {
        string xml = Scores.Xml("4/4", "*C4:q", "D4:w", "E4:w", "F4:w", "G4:w", "*A4:h.");
        xml = WithEndings(Scores.Mark(xml, 2, Scores.ForwardRepeat), (3, 3, "1", true), (4, 4, "2", true), (5, 5, "3", false));
        xml = Scores.Sing(Scores.Sing(Scores.Sing(Scores.Sing(Scores.Sing(xml, 1, 1), 2, 1, 2, 3), 3, 1), 4, 2), 5, 3);
        var unfolded = Unfold(xml);
        Assert.Equal("1 2 3 2 4 2 5 6", Bars(unfolded));
        Assert.Equal(["1-1", "1-2", "1-3", "2-2", "2-4", "3-2", "3-5", null], LyricsOf(unfolded));
        // Without the forward repeat sign the repeats go back to the beginning, pickup included.
        Assert.Equal("1 2 3 1 2 3 4", Bars(Unfold(Scores.Mark(Scores.Xml("4/4", "*C4:q", "D4:w", "E4:w", "*F4:h."), 3, Scores.BackwardRepeat(), atEnd: true))));
    }

    [Fact]
    public void ARepeatWithTimesIsSungThatManyTimes()
    {
        Assert.Equal("1 2 1 2 1 2 3", Bars(Unfold(Scores.Mark(Song(3), 2, Scores.BackwardRepeat(3), atEnd: true))));
        // Times that agree with the endings change nothing.
        string xml = Scores.Mark(WithEndings(Song(4), (3, 3, "3", false)), 2, Scores.Ending("1, 2", "start", "left"));
        xml = Scores.Mark(xml, 2, "<barline location=\"right\"><ending number=\"1, 2\" type=\"stop\"/><repeat direction=\"backward\" times=\"3\"/></barline>", atEnd: true);
        Assert.Equal("1 2 1 2 1 3 4", Bars(Unfold(xml)));
    }

    [Theory]
    [InlineData("1|3", "no ending for pass 2")]
    [InlineData("1|1", "ending 1 is written twice")]
    [InlineData("1|2|3R", "the last pass")]
    [InlineData("1|2N|3", "pass 2 has no repeat sign")]
    [InlineData("1T2|2|3", "says 2 times")]
    public void EndingsThatDoNotSaySurelyHowToSingAreRefusedAndAskForAnOrder(string endings, string why)
    {
        // Endings on bars 2, 3, ...: "R" forces a repeat sign on the last one, "N" leaves it off another, "T2" says times="2".
        var marks = endings.Split('|');
        string xml = Song(marks.Length + 2);
        for (int k = 0; k < marks.Length; k++)
        {
            string numbers = marks[k].TrimEnd('R', 'N').Split('T')[0];
            bool repeat = marks[k].EndsWith('R') || (k < marks.Length - 1 && !marks[k].EndsWith('N'));
            string times = marks[k].Contains('T') ? $" times=\"{marks[k].Split('T')[1]}\"" : "";
            xml = Scores.Mark(xml, k + 2, Scores.Ending(numbers, "start", "left"));
            xml = Scores.Mark(xml, k + 2, repeat
                ? $"<barline location=\"right\"><ending number=\"{numbers}\" type=\"stop\"/><repeat direction=\"backward\"{times}/></barline>"
                : Scores.Ending(numbers, "discontinue", "right"), atEnd: true);
        }
        var error = Assert.Throws<McpException>(() => Unfold(xml));
        Assert.StartsWith("The singing order cannot be worked out", error.Message);
        Assert.Contains(why, error.Message);
        Assert.Contains("give order", error.Message);
    }

    [Fact]
    public void DaCapoAlFineFromAfterARepeatTakesTheLastEnding()
    {
        // |: 1 2 |1. 3 :|2. 4 Fine| 5 D.C. al Fine
        string xml = WithEndings(Song(5), (3, 3, "1", true), (4, 4, "2", false));
        xml = Scores.Mark(Scores.Mark(xml, 4, Scores.Words("Fine"), atEnd: true), 5, Scores.Words("D.C. al Fine"), atEnd: true);
        Assert.Equal("1 2 3 1 2 4 5 1 2 4", Bars(Unfold(xml)));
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
    public void ARefrainUpToTheFineIsSungFirstAndOnceAfterEachVerse()
    {
        // Hymns 106 and 466: refrain (1-2, Fine), verses (3-4, D.C.).
        string xml = Scores.Mark(Scores.Mark(Song(4), 2, Scores.Words("Fine"), atEnd: true), 4, Scores.Words("D.C."), atEnd: true);
        var unfolded = Unfold(Scores.Sing(Scores.Sing(Scores.Sing(Scores.Sing(xml, 1, 1), 2, 1), 3, 1, 2), 4, 1, 2));
        Assert.Equal("1 2 3 4 1 2 3 4 1 2", Bars(unfolded));
        Assert.Equal(["1-1", "1-2", "1-3", "1-4", "1-1", "1-2", "2-3", "2-4", "1-1", "1-2"], LyricsOf(unfolded));
        Assert.Equal([0, 2, 6], unfolded.VerseStarts);
        Assert.Equal(["", "1", "2"], ScoreDeck.TakeVerseNumbers(unfolded));
        Assert.Contains(unfolded.Warnings, w => w.Contains("sung first") && w.Contains("after each verse"));
    }

    [Fact]
    public void DalSegnoWithoutFineOrCodaGoesBackForTheNextVerse()
    {
        // Hymns 163 and 166: "Alleluia" (1), verses (2-3) between the segno and the D.S., Amen (4) in verse 2's line.
        string xml = Scores.Mark(Scores.Mark(Song(4), 2, "<direction><direction-type><segno/></direction-type></direction>"), 3, Scores.Words("D.S."), atEnd: true);
        var unfolded = Unfold(Scores.Sing(Scores.Sing(Scores.Sing(Scores.Sing(xml, 1, 1), 2, 1, 2), 3, 1, 2), 4, 2));
        Assert.Equal("1 2 3 2 3 4", Bars(unfolded));
        Assert.Equal(["1-1", "1-2", "1-3", "2-2", "2-3", "2-4"], LyricsOf(unfolded));
        Assert.Equal([0, 1, 3], unfolded.VerseStarts);
        Assert.Equal(["", "1", "2"], ScoreDeck.TakeVerseNumbers(unfolded));
        // One verse: the jump is a repeat, as before.
        Assert.Equal("1 2 3 2 3 4", Bars(Unfold(xml)));
        // Verses that are whole up to the Fine are sung whole, as before.
        string whole = Scores.Mark(Scores.Mark(Song(2), 1, Scores.Words("Fine"), atEnd: true), 2, Scores.Words("D.C. al Fine"), atEnd: true);
        Assert.Equal("1 2 1 1 2 1", Bars(Unfold(Scores.Sing(Scores.Sing(whole, 1, 1, 2), 2, 1, 2))));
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
        // Bar 3 has line 1 only: the answer says so, it does not fold it into the pass of line 2 (rehearsal r1).
        Assert.Equal([new OrderPass("1-2", 1), new OrderPass("1-2", 2), new OrderPass("3", 1)], unfolded.Order);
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
        // The refrain (bar 3, line 1 only) is its own pass in verses 2 and 3: each pass answers the line it shows.
        Assert.Equal([new OrderPass("1-3", 1), new OrderPass("1-2", 2), new OrderPass("3", 1), new OrderPass("1-2", 3), new OrderPass("3", 1)], unfolded.Order);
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
    public void TheRefrainsPickupAtTheEndOfAVerseBarIsSungInEveryVerse()
    {
        // Bar 2 ends with the refrain's first syllable, written in line 1 only (as in hymn 122's "엎드려"), after a phrase
        // end in line 1: verse 2 sings it too. Without the phrase mark the note stays unsung in verse 2, as before.
        static List<string> Sung(bool marked)
        {
            var document = Scores.Parse(Scores.Xml("4/4", "C4:w", "C4:h D4:h", "E4:w")).Document;
            var notes = document.Descendants("note").ToList();
            string[][] texts = [["가", "나"], ["다", "라"], ["엎"], ["드"]];
            for (int i = 0; i < notes.Count; i++)
                for (int line = 0; line < texts[i].Length; line++)
                    notes[i].Add(new System.Xml.Linq.XElement("lyric", new System.Xml.Linq.XAttribute("number", line + 1),
                        new System.Xml.Linq.XElement("syllabic", "single"), new System.Xml.Linq.XElement("text", texts[i][line]),
                        marked && i == 1 && line == 0 ? new System.Xml.Linq.XElement("end-paragraph") : null));
            var unfolded = ScoreUnfold.Unfold(Scores.Parse(document.ToString()));
            Assert.Equal("1 2 3 1 2 3", Bars(unfolded));
            return unfolded.Document.Descendants("lyric").Select(l => l.Element("text")!.Value).ToList();
        }
        Assert.Equal(["가", "다", "엎", "드", "나", "라", "엎", "드"], Sung(marked: true));
        Assert.Equal(["가", "다", "엎", "드", "나", "라", "드"], Sung(marked: false));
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
    public void AnOrderThatLeavesBarsOutSaysSoAndNamesThem()
    {
        var given = Unfold(Song(8), [new OrderPass("1-2"), new OrderPass("4"), new OrderPass("4"), new OrderPass("7")]);
        Assert.True(given.OrderGiven);
        Assert.Equal("bars 3, 5-6, 8", given.NeverSung);
        var marks = Unfold(Scores.Mark(Song(4), 2, Scores.BackwardRepeat(), atEnd: true));
        Assert.False(marks.OrderGiven);
        Assert.Null(marks.NeverSung);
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
    public void BarsWithoutLyricsAreBrokenAtBarlinesIntoLinesOfEvenWidth()
    {
        // A whole note takes 34 tenths, a barline 20, the first line 90 more and the last 60: 12 bars do not fit a line
        // of 720, so two lines of 6; 10 bars fit.
        var plan = ScoreLayout.Plan(Bars(12), [0]);
        Assert.Equal([new Spot(0, Rational.Zero), new Spot(6, Rational.Zero)], plan.LineStarts);
        Assert.All(plan.Lines, l => Assert.True(l.Width <= ScoreLyrics.LineTenths));
        Assert.Single(plan.SlideStarts);
        Assert.Empty(plan.Warnings);
        Assert.Single(ScoreLayout.Plan(Bars(10), [0]).Lines);
    }

    [Fact]
    public void EachVerseStartsOnANewSlide()
    {
        var measures = Bars(9);
        var plan = ScoreLayout.Plan(measures, [0, 3, 6]);
        Assert.Equal([0, 3, 6], plan.SlideStarts.Select(s => s.Bar));
        Assert.Equal([new VerseSlide(1, 1), new VerseSlide(2, 2), new VerseSlide(3, 3)], plan.VerseSlides);
        var copy = ScoreDeck.ProjectionCopy(Scores.Parse(Scores.Xml("4/4", Enumerable.Repeat("C4:w", 9).ToArray())).Document, plan);
        var prints = copy.Descendants("measure").Select(m => m.Element("print")?.Attributes().Single().Name.LocalName ?? "").ToList();
        Assert.Equal(["", "", "", "new-page", "", "", "new-page", "", ""], prints);
        Assert.Equal("22", copy.Root!.Element("defaults")!.Element("scaling")!.Element("millimeters")!.Value);
    }

    // A verse pass with nothing to draw gets past the checks: an empty implicit bar is a legal short bar, and the
    // caller's order may sing it alone as a pass from the first bar. It has no slide; the other verses keep their numbers.
    [Fact]
    public void AVersePassWithNothingToDrawHasNoSlideAndTheOthersKeepTheirNumbers()
    {
        using var folder = new TempFolder();
        string xml = folder.File("song.musicxml", Scores.Xml("4/4", ["*", .. ScoreToolsTests.Melody.Take(4)]));
        var unfolded = ScoreUnfold.Unfold(ScoreDeck.CheckScore(xml), [new OrderPass("1-5"), new OrderPass("1-1"), new OrderPass("1-5")]);
        Assert.Equal([0, 5, 6], unfolded.VerseStarts);
        var plan = ScoreLayout.Plan(MusicXmlScore.Parse(unfolded.Document).Measures, unfolded.VerseStarts);
        Assert.Equal([new VerseSlide(1, 1), new VerseSlide(3, 2)], plan.VerseSlides);
        Assert.Contains(plan.Warnings, w => w.Contains("Verse pass 2") && w.Contains("nothing to draw"));
    }

    [Fact]
    public void APickupBarIsNotALineOfItsOwn()
    {
        var measures = Scores.Parse(Scores.Xml("4/4", ["*C4:q", .. Enumerable.Repeat("C4:w", 20), "*C4:h."])).Measures;
        var plan = ScoreLayout.Plan(measures, [0]);
        Assert.Equal(2, plan.Lines.Count);
        Assert.DoesNotContain(new Spot(1, Rational.Zero), plan.LineStarts);
        Assert.DoesNotContain(new Spot(21, Rational.Zero), plan.LineStarts);
    }
}
