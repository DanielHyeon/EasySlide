using System.IO.Compression;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The big title and the big verse numbers (a089, operator 2026-12-16: "제목을 더 크게 하고 절 번호를 첫 줄 왼쪽에
/// 크게"): the room for a number is made by narrowing the first line of each verse's first slide, the same in every look.</summary>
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
    public void TheRoomIsAFrameBeforeTheFirstBarOfEachNumberedSlide()
    {
        using var folder = new TempFolder();
        string mscz = folder.File("score.mscz");
        using (var zip = ZipFile.Open(mscz, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(zip.CreateEntry("score.mscx").Open()))
            writer.Write("""
                <museScore version="4.60"><Score><Part><Staff id="1"/></Part><Staff id="1"><VBox/><Measure n="1"/>
                <Measure n="2"><LayoutBreak><subtype>page</subtype></LayoutBreak></Measure><Measure n="3"><LayoutBreak><subtype>line</subtype></LayoutBreak></Measure>
                <Measure n="4"/><Measure n="5"><LayoutBreak><subtype>page</subtype></LayoutBreak></Measure><Measure n="6"/></Staff></Score></museScore>
                """);
        Assert.True(ScoreDeck.NumberRoom(mscz, [1, 3]));
        XElement staff;
        using (var zip = ZipFile.OpenRead(mscz))
        using (var stream = zip.GetEntry("score.mscx")!.Open())
            staff = XDocument.Load(stream).Descendants("Staff").Last();
        var order = staff.Elements().Select(e => e.Name.LocalName == "Measure" ? "M" + (string?)e.Attribute("n") : e.Name.LocalName).ToList();
        Assert.Equal(["VBox", "HBox", "M1", "M2", "M3", "M4", "M5", "HBox", "M6"], order);
        Assert.All(staff.Elements("HBox"), h => Assert.Equal("6", h.Element("width")!.Value));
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

    // The room: the first line of each numbered slide starts NumberRoomSpaces staff spaces later, its second line does not
    // move, the slides hold the same lines; the number is drawn in that room and nowhere else.
    [MuseScoreFact]
    public async Task TheNumberIsDrawnInTheRoomMadeByNarrowingTheFirstLine()
    {
        using var folder = new TempFolder();
        var engine = Axicultus.ScoreEditor.MuseScoreEngine.Find()!;
        var unfolded = ScoreUnfold.Unfold(Scores.Parse(TwoVerses()));
        var numbers = ScoreDeck.TakeVerseNumbers(unfolded)!;
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        var plan = ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts, numbered: true);
        Assert.Equal([new VerseSlide(1, 1), new VerseSlide(2, 2)], plan.VerseSlides);
        var bare = await ScoreDeck.LayoutAsync(engine, unfolded.Document, plan, 17, drawn, Path.Combine(folder.Path, "bare"), default);
        var room = await ScoreDeck.LayoutAsync(engine, unfolded.Document, plan, 17, drawn, Path.Combine(folder.Path, "room"), default, numberSlides: [1, 2]);
        Assert.Equal(bare.Systems, room.Systems);
        Assert.Equal([2, 2], room.Systems);
        double spatium = 22.0 / 4 / 25.4 * 360; // SVG units are 1/360 inch
        for (int p = 0; p < 2; p++)
        {
            Assert.Equal(ScoreDeck.NumberRoomSpaces * spatium, StaffLeft(room.Svgs[p], true) - StaffLeft(bare.Svgs[p], true), 2.0);
            Assert.Equal(StaffLeft(bare.Svgs[p], false), StaffLeft(room.Svgs[p], false), 0.5);
        }
        var verseNumbers = plan.VerseSlides.Select(v => new VerseNumber(v.Verse, v.Slide, numbers[v.Verse - 1])).ToList();
        foreach (var look in new[] { null, ScoreLook.Hymn.Resolve() })
        {
            var (without, _, _) = await ScoreDeck.PicturesAsync(engine, room, 17, 0, drawn, default, look);
            // Kept outside the pages folder: MuseScore's pages are found there by name.
            string keep = Directory.CreateDirectory(Path.Combine(folder.Path, "without-" + (look?.Look.Name ?? "plain"))).FullName;
            var kept = without.Select(page => Path.Combine(keep, Path.GetFileName(page))).ToList();
            foreach (var (page, copy) in without.Zip(kept)) File.Copy(page, copy, true);
            var (with, _, _) = await ScoreDeck.PicturesAsync(engine, room, 17, 0, drawn, default, look, verseNumbers);
            for (int p = 0; p < 2; p++)
            {
                var a = Pixels(kept[p]);
                var b = Pixels(with[p]);
                double scale = a.Width / double.Parse(((string)XDocument.Load(room.Svgs[p]).Root!.Attribute("viewBox")!).Split(' ')[2], System.Globalization.CultureInfo.InvariantCulture);
                double left = StaffLeft(room.Svgs[p], true) * scale;
                // A look's transparent pages differ by a level here and there each time they are saved: those are not drawn.
                int changed = 0, outside = 0;
                for (int i = 0; i < a.Data.Length; i += 4)
                {
                    int most = 0;
                    for (int c = 0; c < 4; c++) most = Math.Max(most, Math.Abs(a.Data[i + c] - b.Data[i + c]));
                    if (most <= 8) continue;
                    changed++;
                    if ((i / 4) % a.Width >= left) outside++;
                }
                Assert.True(changed > 500, $"slide {p + 1} ({look?.Look.Name ?? "plain"}): {changed} pixels of the number");
                Assert.True(outside == 0, $"slide {p + 1} ({look?.Look.Name ?? "plain"}): {outside} pixels changed right of the staff's start ({left:0})");
            }
        }
    }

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
            Assert.Contains(deck.Look!.Faces, f => f.StartsWith("verse number:") && f.Contains("left of the first line"));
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
