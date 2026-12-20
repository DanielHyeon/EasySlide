using System.Xml.Linq;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The trial's own drawing engine (a095) without MuseScore: what it draws, read back from its SVG.</summary>
public class OwnScoreTests
{
    // Draws with a new line at each bar of lineStarts (0-based), all on one slide.
    private static OwnPages Draw(TempFolder folder, string xml, params int[] lineStarts)
    {
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
        var plan = new SlidePlan([.. lineStarts.Select(b => new PlanLine(new Spot(b, Rational.Zero), 1, 1, "", 0, 0))], []);
        return OwnScore.Draw(unfolded, MusicXmlScore.Parse(unfolded.Document), plan, 17, numbered: false, ScoreLyrics.DefaultWordGap, look: false, folder.Path);
    }

    private static List<System.Windows.Rect> Boxes(string svg, string kind) =>
        [.. XDocument.Load(svg).Descendants().Where(e => (string?)e.Attribute("class") == kind).Select(e => ScoreLyrics.Box(e)!.Value)];

    [Fact]
    public void NotesStandOnTheirPlacesWithTheSyllablesUnderTheirHeads()
    {
        using var folder = new TempFolder();
        var pages = Draw(folder, Scores.Words(Scores.Xml("4/4", "C4:q E4:q G4:q B4:q", "F5:q F#5:q F5:h"), "주를찬양합니다"), 0);
        Assert.Equal(["-2 0 2 4 8 8 8"], OwnScoreTrial.Notes(pages.Svgs[0]));
        Assert.Equal(2, Boxes(pages.Svgs[0], "Accidental").Count); // the sharp, and the natural after it in the same bar
        var (heads, syllables) = (Boxes(pages.Svgs[0], "Note"), Boxes(pages.Svgs[0], "Lyrics"));
        Assert.Equal(7, syllables.Count);
        foreach (var (head, syllable) in heads.Zip(syllables)) Assert.InRange((head.Left + head.Right - syllable.Left - syllable.Right) / 2, -2, 2);
        Assert.Empty(pages.TooWide);
        Assert.Empty(pages.TooTall);
    }

    [Fact]
    public void AKeyAndTimeChangeAtALineStartIsShownAtTheEndOfTheLineBefore()
    {
        using var folder = new TempFolder();
        string xml = Scores.Mark(Scores.Xml("4/4", "C4:w", "D4:h"), 2, "<attributes><key><fifths>2</fifths></key><time><beats>2</beats><beat-type>4</beat-type></time></attributes>");
        string svg = Draw(folder, xml, 0, 1).Svgs[0];
        Assert.Equal(4, Boxes(svg, "KeySig").Count);
        Assert.Equal(6, Boxes(svg, "TimeSig").Count);
    }

    [Fact]
    public void ChordSymbolsOverAWholeBarRestKeepTheirOrderAndDoNotTouch()
    {
        using var folder = new TempFolder();
        string xml = Scores.Xml("4/4", "C4:w", "r:w", "D4:w");
        foreach (var (step, offset) in new[] { ("E", 8), ("B", 4), ("A", 0) })
            xml = Scores.Mark(xml, 2, $"<harmony><root><root-step>{step}</root-step></root><kind>major</kind><offset>{offset}</offset></harmony>");
        var chords = Boxes(Draw(folder, xml, 0).Svgs[0], "Harmony");
        Assert.Equal(3, chords.Count);
        foreach (var (a, b) in chords.Zip(chords.Skip(1))) Assert.True(a.Right < b.Left, $"{a} {b}");
    }

    // Fits with no plan given; the words are marked, the phrase ends as written in text ("/").
    private static (SlidePlan Plan, OwnPages Pages, int Size, List<string> Warnings) Fit(TempFolder folder, string xml, int size, int minSize)
    {
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
        return OwnScore.Fit(unfolded, MusicXmlScore.Parse(unfolded.Document), size, minSize, numbered: false, ScoreLyrics.DefaultWordGap, look: false, folder.Path);
    }

    [Fact]
    public void TheLinesAndSlidesArePlannedWithoutAPlanGiven()
    {
        using var folder = new TempFolder();
        string[] bars = [.. Enumerable.Repeat("C4:q E4:q G4:q B4:q", 6)];
        var fit = Fit(folder, Scores.Words(Scores.Xml("4/4", bars), "주를찬양 합니다요/ 주를찬양 합니다요/ 주를찬양 합니다요"), 17, 13);
        Assert.Equal([0, 2, 4], fit.Plan.LineStarts.Select(s => s.Bar));
        Assert.Equal([1, 1, 2], fit.Plan.Lines.Select(l => l.Slide));
        Assert.Equal(2, fit.Pages.Svgs.Length);
        Assert.Equal(17, fit.Size);
        Assert.Empty(fit.Warnings);
    }

    [Fact]
    public void ALineTooWideIsSplitBetweenWordsAndOneWordTooWideLowersTheSize()
    {
        using var folder = new TempFolder();
        string bar = string.Join(" ", Enumerable.Repeat("C4:e", 10));
        // At 30 points ten syllables are wider than the staff, though not by the plan's own estimate.
        var split = Fit(folder, Scores.Words(Scores.Xml("5/4", bar, bar), "주를찬양해 우리다함께/ 주를찬양해 우리다함께"), 30, 30);
        Assert.Equal(["주를찬양해", "우리다함께", "주를찬양해", "우리다함께"], split.Plan.Lines.Select(l => l.Text));
        Assert.Contains(split.Warnings, w => w.Contains("wider than one line"));
        Assert.Empty(split.Pages.TooWide);

        string word = Scores.Words(Scores.Xml("5/4", bar, bar), "주를찬양해우리다함께/ 주를찬양해 우리다함께");
        var smaller = Fit(folder, word, 30, 13);
        Assert.InRange(smaller.Size, 13, 29);
        Assert.Empty(smaller.Pages.TooWide);
        Assert.Contains(smaller.Warnings, w => w.Contains("not at scoreLyricSize 30"));
        var refused = Assert.Throws<ModelContextProtocol.McpException>(() => Fit(folder, word, 30, smaller.Size + 1));
        Assert.Contains("주를찬양해우리다함께", refused.Message);
    }

    [Fact]
    public void OfTwoLinesTooTallForASlideTheSecondStartsTheNext()
    {
        using var folder = new TempFolder();
        string xml = Scores.Words(Scores.Xml("4/4", "C3:q E7:q C3:q E7:q", "C3:q E7:q C3:q E7:q"), "주를찬양/ 주를찬양");
        var fit = Fit(folder, xml, 17, 17);
        Assert.Equal([1, 2], fit.Plan.Lines.Select(l => l.Slide));
        Assert.Contains(fit.Warnings, w => w.Contains("taller than a page"));
    }

    [Fact]
    public void ALineTooFullIsNamedAndWhatItCannotDrawIsRefused()
    {
        using var folder = new TempFolder();
        string bar = string.Join(" ", Enumerable.Repeat("C4:s", 16));
        Assert.Equal([1], Draw(folder, Scores.Words(Scores.Xml("4/4", bar, bar), new string('가', 32)), 0, 1).TooWide.Take(1));
        string two = Scores.Xml("4/4", "C4:w").Replace("</measure>", "<backup><duration>16</duration></backup></measure>");
        Assert.Throws<NotSupportedException>(() => Draw(folder, two, 0));
    }
}
