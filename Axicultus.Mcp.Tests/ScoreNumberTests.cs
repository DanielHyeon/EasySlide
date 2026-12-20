using System.IO.Compression;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The big title and the big verse numbers (a089, operator 2026-12-16: "제목을 더 크게 하고 절 번호를 첫 줄 왼쪽에
/// 크게"; 2026-12-19: where and in the colour the hymn decks have them): a number stands in the row of lyrics between the clef and
/// the verse's first syllable, the same in every look.</summary>
public class ScoreNumberTests
{
    /// <summary>Two verse passes (four bars, lyric lines 1 and 2, no repeat marks), each a slide of two lines; numbered "1. ",
    /// "2. " before each verse's first syllable when <paramref name="numbers"/>.</summary>
    internal static string TwoVerses(bool numbers = true)
    {
        var bars = Enumerable.Range(0, 2).SelectMany(_ => new[] { "E4:q F4:q G4:q E4:q", "D4:h C4:h" }).ToArray();
        string xml = Scores.Words(Scores.Xml("4/4", bars), "주님의 은혜로/ 우리를 살리신//");
        xml = Scores.Words(xml, "날마다 찬양해/ 영원히 드리세//", 2);
        if (!numbers) return xml;
        var document = XDocument.Parse(xml);
        foreach (string line in new[] { "1", "2" })
        {
            var text = document.Descendants("lyric").First(l => (string?)l.Attribute("number") == line).Element("text")!;
            text.Value = $"{line}. {text.Value}";
        }
        return document.ToString();
    }

    [Fact]
    public void EachVersePassKeepsItsNumberAndTheSmallNumberLeavesItsSyllable()
    {
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(TwoVerses()));
        Assert.Equal([0, 4], unfolded.VerseStarts);
        Assert.Equal(["1", "2"], ScoreDeck.TakeVerseNumbers(unfolded));
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        Assert.DoesNotContain(ScoreLyrics.Texts(drawn), t => char.IsAsciiDigit(t.Text[0]));
        Assert.Equal(["주", "날"], unfolded.VerseStarts.Select(b => drawn.Measures[b].Notes.First().Lyrics.First(l => l.Text.Length > 0).Text));

        // A D.C. al Fine comes to the numbered syllable a second time.
        var again = ScoreUnfold.Unfold(Scores.Parse(Scores.Mark(Scores.Mark(TwoVerses(), 2, Scores.Words("Fine"), atEnd: true), 4, Scores.Words("D.C. al Fine"), atEnd: true)));
        Assert.Equal(["1", "2"], ScoreDeck.TakeVerseNumbers(again));
        Assert.Equal(4, ScoreLyrics.Texts(MusicXmlScore.Parse(again.Document)).Count(t => t.Text is "주" or "날"));
        Assert.DoesNotContain(ScoreLyrics.Texts(MusicXmlScore.Parse(again.Document)), t => char.IsAsciiDigit(t.Text[0]));

        // Without numbers written, each pass is numbered by its place; one pass has no number, and keeps what was written.
        Assert.Equal(["1", "2"], ScoreDeck.TakeVerseNumbers(ScoreUnfold.Unfold(Scores.Parse(TwoVerses(numbers: false)))));
        string one = ScoreLyricsTests.Hymn().Replace("<text>주</text>", "<text>1. 주</text>");
        var single = ScoreUnfold.Unfold(Scores.Parse(one));
        Assert.Null(ScoreDeck.TakeVerseNumbers(single));
        Assert.Equal("1. 주", ScoreLyrics.Texts(MusicXmlScore.Parse(single.Document))[0].Text);
    }

    [Fact]
    public void OnlyTheFirstLineOfEachVersePassLeavesTheRoomForItsNumber()
    {
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(TwoVerses()));
        ScoreDeck.TakeVerseNumbers(unfolded);
        var measures = MusicXmlScore.Parse(unfolded.Document).Measures;
        var plain = ScoreLayout.Plan(measures, unfolded.VerseStarts);
        var numbered = ScoreLayout.Plan(measures, unfolded.VerseStarts, numbered: true);
        Assert.Equal(plain.LineStarts, numbered.LineStarts);
        var passStarts = unfolded.VerseStarts.Select(b => new Spot(b, Rational.Zero)).ToHashSet();
        foreach (var (a, b) in plain.Lines.Zip(numbered.Lines))
            Assert.Equal(passStarts.Contains(a.Start) ? ScoreLayout.NumberRoomTenths : 0, b.Width - a.Width, 6);
    }

    [Fact]
    public void TheRoomIsBeforeTheFirstSyllableOfEachVerseLessTheKeySignature()
    {
        Dictionary<int, double> Rooms(string xml)
        {
            var unfolded = ScoreUnfold.Unfold(Scores.Parse(xml));
            ScoreDeck.TakeVerseNumbers(unfolded);
            var measures = MusicXmlScore.Parse(unfolded.Document).Measures;
            return ScoreDeck.NumberRooms(unfolded, ScoreLayout.Plan(measures, unfolded.VerseStarts, numbered: true), measures);
        }
        var document = XDocument.Parse(TwoVerses());
        int perVerse = document.Descendants("lyric").Count(l => (string?)l.Attribute("number") == "1");
        foreach (var (fifths, spaces) in new[] { (0, 6.0), (3, 3.0), (-2, 4.0) })
        {
            document.Descendants("key").Remove();
            // MusicXML's order: divisions, key, time.
            document.Descendants("attributes").First().Element("time")!.AddBeforeSelf(new XElement("key", new XElement("fifths", fifths)));
            Assert.Equal(new Dictionary<int, double> { [0] = spaces, [perVerse] = spaces }, Rooms(document.ToString()));
        }
        document.Descendants("fifths").Single().Value = "6";
        Assert.Empty(Rooms(document.ToString()));
    }

    [Fact]
    public void TheTitleSizeGoesIntoTheStyle()
    {
        using var folder = new TempFolder();
        string mscz = folder.File("score.mscz");
        using (var zip = ZipFile.Open(mscz, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("score_style.mss").Open()))
            writer.Write("""<museScore version="4.60"><Style><titleFontSize>22</titleFontSize></Style></museScore>""");
        ScoreDeck.SetStyle(mscz, 17, true, titleSize: ScoreDeck.TitlePoints);
        using (var zip = ZipFile.OpenRead(mscz))
        using (var stream = zip.GetEntry("score_style.mss")!.Open())
            Assert.Equal("34", Assert.Single(XDocument.Load(stream).Descendants("titleFontSize")).Value);
        // The title of the hymn decks: 35 of 720 pixels; Malgun Gothic's Hangul (0.93 em) at 34 points on the 1080 pixel slide.
        double em = ScoreDeck.TitlePoints / 72.0 * 25.4 * 1920 / 399.85;
        Assert.InRange(0.934 * em / 1080, 35.0 / 720 - 0.002, 35.0 / 720 + 0.002);
    }

    private static double StaffLeft(string svg, bool first)
    {
        var root = XDocument.Load(svg).Root!;
        var lines = root.Descendants().Where(e => (string?)e.Attribute("class") == "StaffLines").Select(ScoreLyrics.Box).OfType<System.Windows.Rect>()
            .OrderBy(b => b.Top).ToList();
        return (first ? lines.Take(5) : lines.Skip(5).Take(5)).Min(b => b.Left);
    }

    // The boxes of a kind on a page's first line, by its staff.
    private static (double Top, double Bottom, List<System.Windows.Rect> Boxes) FirstLine(string svg, string kind)
    {
        var elements = XDocument.Load(svg).Root!.Descendants().ToList();
        List<System.Windows.Rect> Of(string name) => elements.Where(e => (string?)e.Attribute("class") == name).Select(ScoreLyrics.Box).OfType<System.Windows.Rect>().ToList();
        var staff = Of("StaffLines").OrderBy(b => b.Top).Take(5).ToList();
        double top = staff.Min(b => b.Top), bottom = staff.Max(b => b.Bottom);
        return (top, bottom, Of(kind).Where(b => b.Bottom > top && b.Top < bottom + 2 * (bottom - top)).ToList());
    }

    // The staves do not move and the slides hold the same lines; the first syllable moves right by the room, and the number
    // is drawn below the staff between the clef and that syllable and nowhere else, in the hymn decks' brown.
    [MuseScoreFact]
    public async Task TheNumberIsDrawnInTheRowOfLyricsBeforeTheFirstSyllable()
    {
        using var folder = new TempFolder();
        var engine = Axicultus.ScoreEditor.MuseScoreEngine.Find()!;
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(TwoVerses()));
        var numbers = ScoreDeck.TakeVerseNumbers(unfolded)!;
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        var plan = ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts, numbered: true);
        Assert.Equal([new VerseSlide(1, 1), new VerseSlide(2, 2)], plan.VerseSlides);
        var bare = await ScoreDeck.LayoutAsync(engine, unfolded.Document, plan, 17, drawn, Path.Combine(folder.Path, "bare"), default);
        var room = await ScoreDeck.LayoutAsync(engine, unfolded.Document, plan, 17, drawn, Path.Combine(folder.Path, "room"), default,
            wordRoom: ScoreDeck.NumberRooms(unfolded, plan, drawn.Measures));
        Assert.Equal(bare.Systems, room.Systems);
        Assert.Equal([2, 2], room.Systems);
        double spatium = 22.0 / 4 / 25.4 * 360; // SVG units are 1/360 inch
        for (int p = 0; p < 2; p++)
        {
            double moved = FirstLine(room.Svgs[p], "Lyrics").Boxes.Min(b => b.Left) - FirstLine(bare.Svgs[p], "Lyrics").Boxes.Min(b => b.Left);
            Assert.InRange(moved, 0.8 * ScoreDeck.NumberRoomSpaces * spatium, 1.2 * ScoreDeck.NumberRoomSpaces * spatium);
            Assert.Equal(StaffLeft(bare.Svgs[p], true), StaffLeft(room.Svgs[p], true), 0.5);
            Assert.Equal(StaffLeft(bare.Svgs[p], false), StaffLeft(room.Svgs[p], false), 0.5);
        }
        var verseNumbers = plan.VerseSlides.Select(v => new VerseNumber(v.Verse, v.Slide, numbers[v.Verse - 1])).ToList();
        foreach (var look in new[] { null, ScoreLook.Hymn.Resolve() })
        {
            var (without, _, _) = await ScoreDeck.PicturesAsync(engine, room, 17, 0, drawn, default, look);
            // Kept outside the pages folder: MuseScore's pages are found there by name.
            string keep = Directory.CreateDirectory(Path.Combine(folder.Path, "without-" + (look?.Look.Name ?? "plain"))).FullName;
            var kept = without.Select(page => Path.Combine(keep, Path.GetFileName(page))).ToList();
            foreach (var (page, copy) in without.Zip(kept))
            {
                File.Copy(page, copy, true);
                if (look is null) ScoreBackground.MakeTransparent(copy); // (as the pages with numbers are)
            }
            var (with, _, _) = await ScoreDeck.PicturesAsync(engine, room, 17, 0, drawn, default, look, verseNumbers);
            for (int p = 0; p < 2; p++)
            {
                var a = Pixels(kept[p]);
                var b = Pixels(with[p]);
                double scale = a.Width / double.Parse(((string)XDocument.Load(room.Svgs[p]).Root!.Attribute("viewBox")!).Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture);
                double left = FirstLine(room.Svgs[p], "Clef").Boxes.Max(x => x.Right) * scale;
                var (_, staffBottom, syllables) = FirstLine(room.Svgs[p], "Lyrics");
                double right = syllables.Min(x => x.Left) * scale, top = staffBottom * scale;
                // A look's transparent pages differ by a level here and there each time they are saved: those are not drawn.
                int changed = 0, outside = 0, brown = 0;
                for (int i = 0; i < a.Data.Length; i += 4)
                {
                    int most = 0;
                    for (int c = 0; c < 4; c++) most = Math.Max(most, Math.Abs(a.Data[i + c] - b.Data[i + c]));
                    if (most <= 8) continue;
                    changed++;
                    if ((i / 4) % a.Width <= left || (i / 4) % a.Width >= right || i / 4 / a.Width <= top) outside++;
                    if (Brown(b.Data, i)) brown++;
                }
                Assert.True(changed > 500, $"slide {p + 1} ({look?.Look.Name ?? "plain"}): {changed} pixels of the number");
                Assert.True(outside == 0, $"slide {p + 1} ({look?.Look.Name ?? "plain"}): {outside} pixels changed outside the room ({left:0} to {right:0}, under {top:0})");
                Assert.True(brown > changed / 2, $"slide {p + 1} ({look?.Look.Name ?? "plain"}): {brown} of {changed} pixels are brown");
            }
        }
    }

    private static bool Brown(byte[] bgra, int i) => bgra[i + 3] > 200 && bgra[i + 2] > bgra[i + 1] + 20 && bgra[i + 1] > bgra[i];

    private static (int Width, byte[] Data) Pixels(string png)
    {
        var bitmap = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(png))), PixelFormats.Bgra32, null, 0);
        var data = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        bitmap.CopyPixels(data, bitmap.PixelWidth * 4, 0);
        return (bitmap.PixelWidth, data);
    }

    // Each look draws the same: the title at the same size, the numbers on the same slides, the same lines; the small
    // number is gone from every syllable; a song of one verse has none.
    [MuseScoreFact]
    public async Task EveryLookDrawsTheBigTitleAndTheNumbersOnTheSameSlidesAndLines()
    {
        using var folder = new TempFolder();
        string xml = folder.File("two.musicxml", TwoVerses());
        ScoreDeckResult? plain = null;
        foreach (string look in new[] { "plain", "hymn", "modern" })
        {
            var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, look)).FullName);
            var (deck, _) = await ScoreDeck.CreateAsync(root, xml, "시험 곡 (C) 콘티.pptx", null, null, null, _ => 0,
                Axicultus.ScoreEditor.MuseScoreEngine.Find, default, folder.Path, look);
            Assert.Equal(ScoreDeck.TitlePoints, deck.TitleSize);
            Assert.Equal([new VerseNumber(1, 1, "1"), new VerseNumber(2, 2, "2")], deck.VerseNumbers);
            Assert.DoesNotContain(deck.LyricDrawing.Placed, s => char.IsAsciiDigit(s.Text[0]));
            Assert.Contains("\"verseNumbers\"", File.ReadAllText(Path.Combine(deck.Folder, "deck.json")));
            Assert.Contains(deck.Look!.Faces, f => f.StartsWith("verse number:") && f.Contains("before the first syllable") && f.Contains("#824E10"));
            var slide = Pixels(deck.Slides[0]).Data;
            Assert.True(Enumerable.Range(0, slide.Length / 4).Count(i => Brown(slide, i * 4)) > 500, $"{look}: the number of the finished slide is not brown");
            plain ??= deck;
            Assert.Equal(System.Text.Json.JsonSerializer.Serialize(plain.Lines), System.Text.Json.JsonSerializer.Serialize(deck.Lines));
            Assert.Equal(plain.Warnings, deck.Warnings);
        }
        var one = folder.File("one.musicxml", ScoreLyricsTests.Hymn());
        var (single, _) = await ScoreDeck.CreateAsync(new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "one")).FullName), one, "시험 곡 (C) 콘티.pptx",
            null, null, null, _ => 0, Axicultus.ScoreEditor.MuseScoreEngine.Find, default, folder.Path, "plain");
        Assert.Empty(single.VerseNumbers);
    }
}
