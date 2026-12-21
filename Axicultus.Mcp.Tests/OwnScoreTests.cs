using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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

    // A picture is empty only when no pixel has ink: one dark pixel, or one faint one of a halo, is ink.
    [Theory]
    [InlineData(-1, 0, true)]
    [InlineData(5, 255, false)]
    [InlineData(37, 1, false)]
    public void APictureWithoutInkIsEmpty(int pixel, byte alpha, bool empty)
    {
        var pixels = new byte[8 * 8 * 4];
        if (pixel >= 0) pixels[pixel * 4 + 3] = alpha;
        Assert.Equal(empty, ScoreLyrics.Empty(System.Windows.Media.Imaging.BitmapSource.Create(8, 8, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, 32)));
    }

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

    [Fact]
    public void AFermataStandsOverItsNoteAndAnInvertedOneUnderItClearOfTheSyllable()
    {
        using var folder = new TempFolder();
        string xml = Scores.Words(Scores.Xml("4/4", "C4:q G5:q E4:h"), "주님께");
        var marks = new Queue<string>(["<fermata/>", "<fermata type=\"upright\"/>", "<fermata type=\"inverted\"/>"]);
        var document = XDocument.Parse(xml);
        foreach (var note in document.Descendants("note"))
            note.Elements("lyric").First().AddBeforeSelf(new XElement("notations", XElement.Parse(marks.Dequeue())));
        string svg = Draw(folder, document.ToString(), 0).Svgs[0];
        var (signs, heads, syllables, staff) = (Boxes(svg, "Fermata"), Boxes(svg, "Note"), Boxes(svg, "Lyrics"), Boxes(svg, "StaffLines"));
        Assert.Equal(3, signs.Count);
        foreach (var (sign, head) in signs.Zip(heads)) Assert.InRange((sign.Left + sign.Right - head.Left - head.Right) / 2, -1, 1);
        Assert.All(signs.Take(2), s => Assert.True(s.Bottom < staff.Min(l => l.Top)));
        Assert.True(signs[1].Bottom < heads[1].Top);
        Assert.True(signs[2].Top > staff.Max(l => l.Bottom) && signs[2].Bottom < syllables[2].Top, $"{signs[2]} {syllables[2]}");
    }

    [Fact]
    public void DynamicsAndHairpinsStandOverTheirNotesUnderTheChordSymbolsAlsoAcrossALineEnd()
    {
        using var folder = new TempFolder();
        static string Direction(string type) => $"<direction placement=\"below\"><direction-type>{type}</direction-type></direction>";
        string xml = Scores.Words(Scores.Xml("4/4", "C4:q G5:q E4:h", "C4:h E4:h"), "주님께가네");
        foreach (string mark in new[] { "<harmony><root><root-step>G</root-step></root><kind>major</kind></harmony>", Direction("<wedge type=\"crescendo\"/>"), Direction("<dynamics><mf/></dynamics>") })
            xml = Scores.Mark(xml, 1, mark);
        xml = Scores.Mark(Scores.Mark(xml, 2, Direction("<words>dim.</words>")), 2, Direction("<wedge type=\"stop\"/>"), atEnd: true);
        var pages = Draw(folder, xml, 0, 1);
        Assert.Empty(pages.NotDrawn);
        var (loud, hairpins, heads, chord) = (Boxes(pages.Svgs[0], "Dynamic"), Boxes(pages.Svgs[0], "HairpinSegment"), Boxes(pages.Svgs[0], "Note"), Boxes(pages.Svgs[0], "Harmony"));
        Assert.Equal((2, 4), (loud.Count, hairpins.Count));   // (two strokes in each line)
        Assert.InRange((loud[0].Left + loud[0].Right - heads[0].Left - heads[0].Right) / 2, -1, 1);
        Assert.True(chord[0].Bottom < loud[0].Top && loud[0].Bottom < Boxes(pages.Svgs[0], "StaffLines").Min(l => l.Top));
        Assert.True(hairpins[0].Left > loud[0].Right);
        Assert.InRange(loud[1].Left - heads[3].Left, -1, 1);   // (dim. begins at its note, clear of the key)
        // A hairpin whose end the singing order leaves out is not drawn; other words are named.
        var open = Draw(folder, Scores.Mark(Scores.Mark(Scores.Xml("4/4", "C4:w"), 1, Direction("<wedge type=\"crescendo\"/>")), 1, Direction("<words>dolce</words>")), 0);
        Assert.Empty(Boxes(open.Svgs[0], "HairpinSegment"));
        Assert.Equal(["<words>"], open.NotDrawn);
    }

    [Fact]
    public void ATimeSignatureOfTwoDigitsIsClearOfTheKeyAndTheFirstNote()
    {
        using var folder = new TempFolder();
        string svg = Draw(folder, Scores.Xml("12/8", "D4:h. D4:h.").Replace("<fifths>0</fifths>", "<fifths>2</fifths>"), 0).Svgs[0];
        var (key, time, notes) = (Boxes(svg, "KeySig"), Boxes(svg, "TimeSig"), Boxes(svg, "Note"));
        Assert.Equal((2, 3), (key.Count, time.Count));
        Assert.True(key.Max(b => b.Right) < time.Min(b => b.Left) && time.Max(b => b.Right) < notes.Min(b => b.Left), $"{key[1]} {time[0]} {notes[0]}");
    }

    [Fact]
    public void AShortLastLineIsNotSpreadOverThePage()
    {
        using var folder = new TempFolder();
        string svg = Draw(folder, Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:q F4:q", "C4:h C4:h"), "주님께서 아멘"), 0, 1).Svgs[0];
        var staves = Boxes(svg, "StaffLines").Select(b => b.Width).ToList();
        Assert.All(staves.Take(5), w => Assert.Equal(staves[0], w));
        Assert.All(staves.Skip(5), w => Assert.True(w < staves[0] * 0.6, $"{w} of {staves[0]}"));
        Assert.Equal(Boxes(svg, "StaffLines")[5].Right, Boxes(svg, "BarLine").Where(b => b.Top >= Boxes(svg, "StaffLines")[5].Top - 1).Max(b => b.Right), 3.0);
        // The same bar as the only line of a longer song's middle is as wide as the page.
        using var other = new TempFolder();
        var widths = Boxes(Draw(other, Scores.Xml("4/4", "C4:h C4:h", "C4:q D4:q E4:q F4:q", "C4:q D4:q E4:q F4:q", "C4:q D4:q E4:q F4:q"), 0, 1).Svgs[0], "StaffLines").Select(b => b.Width);
        Assert.Single(widths.Select(w => Math.Round(w, 3)).Distinct());
    }

    [Fact]
    public void ASixteenthLeftAloneOnItsBeamAtALineEndKeepsItsHook()
    {
        using var folder = new TempFolder();
        // e s s | split before the last 16th: the first two keep the outer beam, the 16th its hook.
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(Scores.Words(Scores.Xml("4/4", "C4:e D4:s E4:s F4:h."), "주님께서")));
        var plan = new SlidePlan([new PlanLine(new Spot(0, Rational.Zero), 1, 1, "", 0, 0), new PlanLine(new Spot(0, new Rational(3, 4)), 1, 1, "", 0, 0)], []);
        string svg = OwnScore.Draw(unfolded, MusicXmlScore.Parse(unfolded.Document), plan, 17, false, ScoreLyrics.DefaultWordGap, false, folder.Path).Svgs[0];
        var beams = Boxes(svg, "Beam").OrderByDescending(b => b.Width).ToList();
        Assert.Equal(2, beams.Count);
        Assert.InRange(beams[1].Width, 10, 13);
        Assert.Equal(beams[0].Right, beams[1].Right, 1.0); // back from the 16th's stem
    }

    [Fact]
    public void ASlurRunsOutsideTheTieThatStartsAtTheSameNote()
    {
        using var folder = new TempFolder();
        var document = XDocument.Parse(Scores.Xml("4/4", "B4:q B4:q A4:q A4:q"));
        var marks = new[] { "<n><tied type=\"start\"/><slur type=\"start\"/></n>", "<n><tied type=\"stop\"/></n>", "<n><slur type=\"stop\"/></n>" };
        foreach (var (note, mark) in document.Descendants("note").Zip(marks)) note.Add(new XElement("notations", XElement.Parse(mark).Elements()));
        // Stems up for the tie's notes: the curves are under them.
        string svg = Draw(folder, document.ToString().Replace("<step>B</step>", "<step>G</step>"), 0).Svgs[0];
        Assert.True(Assert.Single(Boxes(svg, "SlurSegment")).Bottom > Assert.Single(Boxes(svg, "TieSegment")).Bottom + 2);
    }

    [Theory]
    [InlineData("A4:e C5:q A4:e C5:h", "slur")]
    [InlineData("C4:e C5:q A4:e C5:h", "slur")]
    [InlineData("A4:s C5:q. E4:s G4:h", "slur")]
    [InlineData("r:e A4:e A4:e D5:e r:h", "tied")]
    public void ACurveFromANoteWithAFlagDoesNotCrossTheFlag(string bar, string kind)
    {
        using var folder = new TempFolder();
        var document = XDocument.Parse(Scores.Xml("4/4", bar));
        foreach (var (note, type) in document.Descendants("note").Where(n => n.Element("pitch") is not null).Zip(["start", "stop"]))
            note.Add(new XElement("notations", new XElement(kind, new XAttribute("type", type))));
        string svg = Draw(folder, document.ToString(), 0).Svgs[0];
        var (hook, curve) = (Boxes(svg, "Hook")[0], Assert.Single(Boxes(svg, kind == "slur" ? "SlurSegment" : "TieSegment")));
        Assert.True(curve.Left >= hook.Right, $"{curve} {hook}");
        Assert.True(curve.Right <= Boxes(svg, "Note")[1].Right);
    }

    [Theory]
    [InlineData("G4:e A4:e C5:q r:h")]
    [InlineData("G4:e. A4:s B4:q C5:h")]
    [InlineData("C5:q G4:e A4:e C5:h")]
    public void ASlurDoesNotCrossTheBeamOfItsNotes(string bar)
    {
        using var folder = new TempFolder();
        string svg = Draw(folder, Slurred(bar, 2), 0).Svgs[0];
        var shapes = XDocument.Load(svg).Descendants().ToLookup(e => (string?)e.Attribute("class"), e => System.Windows.Media.Geometry.Parse((string?)e.Attribute("d") ?? ""));
        var slur = Assert.Single(shapes["SlurSegment"]);
        Assert.NotEmpty(shapes["Beam"]);
        Assert.All(shapes["Beam"], beam => Assert.Equal(System.Windows.Media.IntersectionDetail.Empty, slur.FillContainsWithDetail(beam)));
    }

    [Theory]
    [InlineData("C5:q A4:q r:h")]
    [InlineData("C5:q. G4:e r:h")]
    public void ASlurEndsByTheHeadOfALastNoteWithItsStemUp(string bar)
    {
        using var folder = new TempFolder();
        string svg = Draw(folder, Slurred(bar, 1), 0).Svgs[0];
        var (slur, head, stem) = (Assert.Single(Boxes(svg, "SlurSegment")), Boxes(svg, "Note")[1], Boxes(svg, "Stem")[1]);
        Assert.True(slur.Right < stem.Left && slur.Bottom > head.Top - 8 && slur.Bottom < head.Top, $"{slur} {head} {stem}");
    }

    // A bar with a slur from its first note to the one at the place given.
    private static string Slurred(string bar, int to)
    {
        var document = XDocument.Parse(Scores.Xml("4/4", bar));
        var notes = document.Descendants("note").ToList();
        notes[0].Add(new XElement("notations", new XElement("slur", new XAttribute("type", "start"))));
        notes[to].Add(new XElement("notations", new XElement("slur", new XAttribute("type", "stop"))));
        return document.ToString();
    }

    [Theory]
    [InlineData("E4:q C#4:q C4:h", false)]
    [InlineData("E5:q C#5:q C5:h", true)]
    public void ASlurRunsOutsideAnAccidentalBeforeItsLastNote(string bar, bool above)
    {
        using var folder = new TempFolder();
        var document = XDocument.Parse(Scores.Xml("4/4", bar));
        foreach (var (note, type) in document.Descendants("note").Zip(["start", "stop"]))
            note.Add(new XElement("notations", new XElement("slur", new XAttribute("type", type))));
        string svg = Draw(folder, document.ToString(), 0).Svgs[0];
        var (slur, sign) = (Assert.Single(Boxes(svg, "SlurSegment")), Boxes(svg, "Accidental")[0]);
        Assert.True(above ? slur.Top < sign.Top - 1 : slur.Bottom > sign.Bottom + 1, $"{slur} {sign}");
    }

    [Fact]
    public void ACourtesyAccidentalOfTheScoreIsDrawnAndOneInBracketsIsNamed()
    {
        using var folder = new TempFolder();
        string xml = Scores.Xml("4/4", "C#4:w", "C4:h C4:h");
        OwnPages With(string? attribute)
        {
            var document = XDocument.Parse(xml);
            var accidental = new XElement("accidental", "natural");
            if (attribute is not null) accidental.SetAttributeValue(attribute, "yes");
            document.Descendants("note").ElementAt(1).Element("type")!.AddAfterSelf(accidental);
            return Draw(folder, document.ToString(), 0);
        }
        var plain = With(null);
        Assert.Equal(2, Boxes(plain.Svgs[0], "Accidental").Count);
        Assert.Empty(plain.NotDrawn);
        Assert.Contains("courtesy accidental", Assert.Single(With("parentheses").NotDrawn));
    }

    [Fact]
    public void ASyllableHeldByATieOrASlurIsDrawnWithADashForEachNoteAlsoWhenTheScoreHasNoExtend()
    {
        using var folder = new TempFolder();
        // The first syllable over a slur of three notes, the last one over a tie; no <extend> in the score.
        var document = XDocument.Parse(Scores.Words(Scores.Xml("4/4", "C4:q D4:q E4:q G4:q", "A4:h A4:h"), "주__님 께_"));
        document.Descendants("extend").Remove();
        var notes = document.Descendants("note").ToList();
        void Mark(int note, string mark) => notes[note].Element("type")!.AddAfterSelf(new XElement("notations", XElement.Parse(mark)));
        Mark(0, "<slur type=\"start\" number=\"1\"/>");
        Mark(2, "<slur type=\"stop\" number=\"1\"/>");
        Mark(4, "<tied type=\"start\"/>");
        Mark(5, "<tied type=\"stop\"/>");
        var pages = Draw(folder, document.ToString(), 0);
        Assert.Equal(2, Boxes(pages.Svgs[0], "LyricsLineSegment").Count);
        var texts = ScoreLyrics.Texts(Scores.Parse(document.ToString()));
        Assert.NotNull(ScoreLyrics.Draw(pages.Pngs, pages.Svgs, texts, 17, "", 0));
        // The dashes in the picture: runs of ink at their height, beside the syllables and under the held notes.
        var picture = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(pages.Pngs[0]))), PixelFormats.Bgra32, null, 0);
        var pixels = new uint[picture.PixelWidth * picture.PixelHeight];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        bool Dark(double x, double atY) => pixels[(int)atY * picture.PixelWidth + (int)x] is var p && p >> 24 > 128 && (p & 0xff) < 128;
        double scale = picture.PixelWidth / double.Parse(XDocument.Load(pages.Svgs[0]).Root!.Attribute("viewBox")!.Value.Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture);
        double em = 17 * ScoreLyrics.TenthsPerPoint * scale;
        var heads = Boxes(pages.Svgs[0], "Note");
        double y = Boxes(pages.Svgs[0], "LyricsLineSegment")[0].Top * scale - ScoreLyrics.DashAboveLineEm * em;
        foreach (int held in new[] { 1, 2, 5 })
        {
            double centre = (heads[held].Left + heads[held].Right) / 2 * scale;
            Assert.True(Dark(centre, y), $"note {held} has no dash");
            Assert.False(Dark(centre - 0.35 * em, y));
            Assert.False(Dark(centre, y + ScoreLyrics.DashAboveLineEm * em), "the line is still there");
        }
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
