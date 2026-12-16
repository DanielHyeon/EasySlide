using System.Text.Json;
using System.Xml.Linq;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>A line of the drawn score is a lyric phrase (end-line), a slide two lines (end-paragraph ends it); a line that
/// starts inside a bar splits the bar in the drawn copy only.</summary>
public class ScorePhraseTests
{
    private static SlidePlan Plan(string xml, int size = 17) => Plan(xml, out _, size);

    private static SlidePlan Plan(string xml, out UnfoldedScore unfolded, int size = 17)
    {
        unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
        return ScoreLayout.Plan(MusicXmlScore.Parse(unfolded.Document).Measures, unfolded.VerseStarts, size);
    }

    private static Spot At(int bar, long quarters = 0, long d = 1) => new(bar, new Rational(quarters, d));

    [Fact]
    public void ALineIsAPhraseAndTheNextStartsAtItsPickupInsideTheBar()
    {
        var plan = Plan(Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:h", "F4:h. G4:q", "A4:w"), "가나다 라/ 마바"));
        Assert.Equal([At(0), At(1, 3)], plan.LineStarts);
        Assert.Equal(["가나다 라", "마바"], plan.Lines.Select(l => l.Text));
        Assert.Equal(1, plan.Slides);
        Assert.Empty(plan.Warnings);
    }

    [Fact]
    public void RestsStayWithTheEndingLineUnlessTheyStartABar()
    {
        var plan = Plan(Scores.Words(Scores.Xml("4/4", "C4:h r:q D4:q", "E4:w", "r:q F4:q G4:h", "A4:w"), "가/ 나다/ 라마 바"));
        // After 가 the rest stays on its line; after 다 the bar starts with a rest, so the line breaks at the barline.
        Assert.Equal([At(0), At(0, 3), At(2)], plan.LineStarts);
        Assert.Equal(["가", "나다", "라마 바"], plan.Lines.Select(l => l.Text));
    }

    [Fact]
    public void NotesWithoutASyllableAndTiedNotesStayWithTheEndingPhrase()
    {
        var melisma = Plan(Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:q F4:q", "G4:w"), "가나/ _다라"));
        Assert.Equal([At(0), At(0, 3)], melisma.LineStarts);
        var tie = Plan(Scores.Words(Scores.Xml("4/4", "C4:h D4:h~", "D4:q E4:h."), "가나/ 다"));
        Assert.Equal([At(0), At(1, 1)], tie.LineStarts);
    }

    [Fact]
    public void AnEndParagraphEndsTheSlideAndASlideMayHaveOneLine()
    {
        var plan = Plan(Scores.Words(Scores.Xml("4/4", "C4:w", "D4:w", "E4:w", "F4:w"), "가// 나/ 다/ 라"));
        Assert.Equal([1, 2, 2, 3], plan.Lines.Select(l => l.Slide));
        Assert.Equal([At(0), At(1), At(3)], plan.SlideStarts);
    }

    [Fact]
    public void EachVerseStartsOnANewSlideAndAVerseWithoutMarksTakesVerse1sPlaces()
    {
        // Two lyric lines and no repeat sign: two verses.
        string xml = Scores.Xml("4/4", "C4:h. D4:q", "E4:w");
        var plan = Plan(Scores.Words(Scores.Words(xml, "가/ 나다"), "라 마바", 2));
        Assert.Equal([At(0), At(0, 3), At(2), At(2, 3)], plan.LineStarts);
        Assert.Equal(["가", "나다", "라", "마바"], plan.Lines.Select(l => l.Text));
        Assert.Equal([new VerseSlide(1, 1), new VerseSlide(2, 2)], plan.VerseSlides);
        Assert.Equal([At(0), At(2)], plan.SlideStarts);

        // Verse 2 sings nothing on the note verse 1 ends on: its phrase ends with its last syllable before it.
        string held = Scores.Xml("4/4", "C4:q D4:q E4:h", "F4:w");
        var heldPlan = Plan(Scores.Words(Scores.Words(held, "가나/ 다라"), "마_ 바사", 2));
        Assert.Equal([At(0), At(0, 2), At(2), At(2, 2)], heldPlan.LineStarts);
        Assert.Equal(["가나", "다라", "마", "바사"], heldPlan.Lines.Select(l => l.Text));
    }

    [Fact]
    public void APhraseTooWideIsSplitAtTheWordBoundaryNearestItsMiddleNeverInsideAWord()
    {
        string eighths = "C4:e D4:e E4:e F4:e G4:e F4:e E4:e D4:e";
        string words = "가나다 라마바 사아자 차카타 파하가 나다라 마바사 아자차/";
        var plan = Plan(Scores.Words(Scores.Xml("4/4", eighths, eighths, eighths), words), 30);
        var split = Assert.Single(plan.Splits);
        Assert.Equal(words.TrimEnd('/'), split.Phrase);
        Assert.True(plan.Lines.Count >= 3);
        Assert.All(plan.Lines, l => Assert.True(l.Width <= ScoreLyrics.LineTenths, $"{l.Text}: {l.Width}"));
        Assert.All(plan.Lines, l => Assert.All(l.Text.Split(' '), w => Assert.Equal(3, w.Length)));
        Assert.Equal(string.Join(" ", plan.Lines.Select(l => l.Text)), split.Split.Replace(" | ", " "));
        // Split at the boundary nearest the middle (four words either side), then each half again.
        Assert.Equal("가나다 라마바 | 사아자 차카타 | 파하가 나다라 | 마바사 아자차", split.Split);
        Assert.Empty(plan.Warnings);
    }

    [Fact]
    public void AWordWiderThanALineIsNotCut()
    {
        string eighths = "C4:e D4:e E4:e F4:e G4:e F4:e E4:e D4:e";
        var plan = Plan(Scores.Words(Scores.Xml("4/4", eighths, eighths), "가나다라마바사아자차카타파하가나/"), 30);
        Assert.Single(plan.Lines);
        Assert.Contains(plan.Warnings, w => w.Contains("no word boundary"));
    }

    [Fact]
    public void WithoutMarksTheLinesBreakByWidthPreferringABarlineAndTheAnswerSaysSo()
    {
        string eighths = "C4:e D4:e E4:e F4:e G4:e F4:e E4:e D4:e";
        // Two of these bars are wider than a line at 17 points; one fits.
        var plan = Plan(Scores.Words(Scores.Xml("4/4", eighths, eighths, eighths, eighths), "가 나 다 라 마 바 사 아 자 차 카 타 파 하 가 나 다 라 마 바 사 아 자 차 카 타 파 하 가 나 다 라"));
        Assert.Equal([At(0), At(1), At(2), At(3)], plan.LineStarts);
        Assert.Contains(plan.Warnings, w => w.StartsWith("No phrase ends are marked"));
        Assert.Contains(plan.Warnings, w => w.Contains("the words are not marked"));
        // With a rest inside the second bar and none at the barline, the line breaks after the rest.
        var rest = Plan(Scores.Words(Scores.Xml("4/4", "C4:e D4:e E4:e F4:e G4:e F4:e E4:e D4:e", "C4:e D4:e E4:e r:e G4:e F4:e E4:e D4:e", "C4:w"),
            "가나다 라마바사아자차카 타파하가나"));
        Assert.Equal([At(0), At(1, 2)], rest.LineStarts);
    }

    [Fact]
    public void ALineNeverStartsInsideATuplet()
    {
        // 2/4 with divisions 6: a triplet of eighths on beat 1; the phrase ends on its first note.
        string triplet = "<note><pitch><step>{0}</step><octave>4</octave></pitch><duration>2</duration><voice>1</voice><type>eighth</type><time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification><lyric number=\"1\"><syllabic>single</syllabic><text>{1}</text>{2}</lyric></note>";
        string xml = "<score-partwise version=\"3.1\"><part-list><score-part id=\"P1\"><part-name>V</part-name></score-part></part-list><part id=\"P1\">" +
            "<measure number=\"1\"><attributes><divisions>6</divisions><time><beats>2</beats><beat-type>4</beat-type></time></attributes>" +
            string.Format(triplet, "C", "가", "<end-line/>") + string.Format(triplet, "D", "나", "") + string.Format(triplet, "E", "다", "") +
            "<note><pitch><step>F</step><octave>4</octave></pitch><duration>6</duration><voice>1</voice><type>quarter</type><lyric number=\"1\"><syllabic>single</syllabic><text>라</text></lyric></note>" +
            "</measure><measure number=\"2\"><note><pitch><step>G</step><octave>4</octave></pitch><duration>12</duration><voice>1</voice><type>half</type><lyric number=\"1\"><syllabic>single</syllabic><text>마</text></lyric></note></measure></part></score-partwise>";
        Assert.Equal([At(0), At(0, 1)], Plan(xml).LineStarts);
    }

    [Fact]
    public void SplitPhrasesAreKeptOnOneSlideWhenThatCostsNoSlide()
    {
        Assert.Equal([1, 2], ScoreLayout.Pair([0, 1, 1]));
        Assert.Equal([2, 1], ScoreLayout.Pair([0, 1, 2]));
        Assert.Equal([2, 2], ScoreLayout.Pair([0, 0, 1, 2]));
        Assert.Equal([1, 2, 2], ScoreLayout.Pair([0, 1, 1, 2, 3]));
    }

    [Fact]
    public void TheDrawnCopySplitsTheBarAndTheStoredCopyKeepsTheRealBars()
    {
        string xml = Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:h", "F4:h. G4:q", "A4:w"), "가나다 라/ 마바");
        var plan = Plan(xml, out var unfolded);
        string before = unfolded.Document.ToString();

        var drawn = ScoreDeck.ProjectionCopy(unfolded.Document, plan);
        var measures = drawn.Descendants("measure").ToList();
        Assert.Equal(["1", "2", "2a", "3"], measures.Select(m => (string?)m.Attribute("number")));
        Assert.Equal("yes", (string?)measures[2].Attribute("implicit"));
        Assert.Null(measures[1].Attribute("implicit"));
        Assert.Equal("new-system", measures[2].Element("print")!.Attributes().Single().Name.LocalName);
        Assert.Equal([12, 4], measures.Skip(1).Take(2).Select(m => m.Elements("note").Sum(n => int.Parse(n.Element("duration")!.Value))));
        Assert.Empty(measures.Skip(1).Elements("attributes"));
        // Hangul syllables are drawn without hyphens.
        Assert.All(drawn.Descendants("syllabic"), s => Assert.Equal("single", s.Value));

        var stored = ScoreDeck.ProjectionCopy(unfolded.Document, plan, drawn: false);
        Assert.Equal(3, stored.Descendants("measure").Count());
        Assert.Empty(stored.Descendants("print"));
        Assert.Contains(stored.Descendants("syllabic"), s => s.Value == "begin");
        Assert.Equal(before, unfolded.Document.ToString());
    }

    [Fact]
    public void ASplitKeepsTiesAndSlursAndEndsABeamOnEachSide()
    {
        var measure = XElement.Parse("""
            <measure number="5">
              <attributes><divisions>2</divisions></attributes>
              <direction><direction-type><words>a</words></direction-type></direction>
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><tie type="start"/><voice>1</voice><type>eighth</type><beam number="1">begin</beam><notations><tied type="start"/><slur type="start" number="1"/></notations></note>
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><tie type="stop"/><voice>1</voice><type>eighth</type><beam number="1">continue</beam><notations><tied type="stop"/></notations></note>
              <harmony><root><root-step>G</root-step></root><kind>major</kind></harmony>
              <note><pitch><step>D</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>eighth</type><beam number="1">continue</beam></note>
              <note><pitch><step>E</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>eighth</type><beam number="1">end</beam><notations><slur type="stop" number="1"/></notations></note>
              <note><pitch><step>F</step><octave>4</octave></pitch><duration>4</duration><voice>1</voice><type>half</type></note>
              <barline location="right"><bar-style>light-heavy</bar-style></barline>
            </measure>
            """);
        var parts = ScoreDeck.SplitBar(measure, [new Rational(1, 1)], 2);
        Assert.Equal(2, parts.Count);
        Assert.Equal(["C", "C"], parts[0].Elements("note").Select(n => n.Element("pitch")!.Element("step")!.Value));
        Assert.Equal(["D", "E", "F"], parts[1].Elements("note").Select(n => n.Element("pitch")!.Element("step")!.Value));
        Assert.Equal(["begin", "end"], parts[0].Elements("note").SelectMany(n => n.Elements("beam")).Select(b => b.Value));
        Assert.Equal(["begin", "end"], parts[1].Elements("note").SelectMany(n => n.Elements("beam")).Select(b => b.Value));
        Assert.Single(parts[0].Descendants("slur"));
        Assert.Single(parts[1].Descendants("slur"));
        Assert.NotNull(parts[0].Element("direction"));
        Assert.NotNull(parts[1].Element("harmony"));
        Assert.NotNull(parts[1].Element("barline"));
        Assert.Equal(("5a", "yes"), ((string?)parts[1].Attribute("number"), (string?)parts[1].Attribute("implicit")));
        // A bar with a second voice is not split.
        measure.Add(new XElement("backup", new XElement("duration", 8)));
        Assert.Single(ScoreDeck.SplitBar(measure, [new Rational(1, 1)], 2));
    }

    [Fact]
    public void TheAnswerListsTheLinesOfEachSlideWithWhereTheyStart()
    {
        var plan = Plan(Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:h", "F4:h. G4:q", "A4:w"), "가나다 라/ 마바"));
        var slide = Assert.Single(ScoreDeck.Lines(plan, ["1", "2", "3"]));
        Assert.Equal(new SlideLines(1, 1, slide.Lines), slide);
        Assert.Equal([new ScoreLine("가나다 라", "bar 1 (folded 1)"), new ScoreLine("마바", "bar 2 (folded 2), 3 quarter notes in")], slide.Lines);
    }

    [MuseScoreFact]
    public async Task MuseScoreDrawsTheSplitBarsAsPlannedWithTheirRealLengths()
    {
        using var folder = new TempFolder();
        string xml = folder.File("phrases.musicxml", Scores.Words(Scores.Xml("4/4", ScoreToolsTests.Melody), "주님의 크신 은혜/ 우리 모두 구원받아// 영원토록 찬양"));
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx", look: ScoreLook.PlainName);
        var deck = JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;

        Assert.Equal(new[] { new[] { "주님의 크신 은혜", "우리 모두 구원받아" }, new[] { "영원토록 찬양" } }, deck.Lines.Select(s => s.Lines.Select(l => l.Text).ToArray()).ToArray());
        Assert.Equal("bar 3 (folded 3)", deck.Lines[0].Lines[1].Starts);
        Assert.Equal("bar 6 (folded 6), 2 quarter notes in", deck.Lines[1].Lines[0].Starts);
        Assert.Equal(2, deck.Slides.Count);
        Assert.Empty(deck.Warnings);
        Assert.Empty(deck.LyricDrawing.Problems);
        Assert.Equal(8, deck.Measures);
        Assert.Equal(8, XDocument.Load(deck.UnfoldedMusicXml).Descendants("measure").Count());
        var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(deck.Folder, "deck.json"))).RootElement;
        Assert.Equal("영원토록 찬양", manifest.GetProperty("lines")[1].GetProperty("lines")[0].GetProperty("text").GetString());
    }
}
