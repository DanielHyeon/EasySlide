using System.Windows.Media.Imaging;
using Axicultus.Module;
using Xunit;
using Xunit.Abstractions;

namespace Axicultus.Mcp.Tests;

// The set_text options as PowerPoint draws them (a089, news slides lined up like the hand-made ones): the news box of
// TestDecks.News filled with a title and two body paragraphs, one longer than a line, through pptx_edit with PowerPoint's
// refit, then drawn by pptx_render and laid out by PowerPoint's own object model.
[Collection(PowerPointCollection.Name)]
public class PowerPointTextOptionsTests(ITestOutputHelper output)
{
    private const uint NewsBox = 3;
    // Where the title's letters start: the box's left inset plus the title's marL, in pixels of a 1920 px wide picture
    // (12192000 EMU wide slide).
    private const double TextStart = (360000 + 685800) / 6350.0;

    // Slide 1 has both options; slide 2 only bodyUnderFirst, so its paragraphs keep latinLnBrk="1" (the contrast).
    [PowerPointFact]
    public void TheBodyStartsUnderTheTitleLettersAndWrapsBetweenWords()
    {
        using var root = new WriteRoot();
        var host = new PowerPointHost(() => OnAirMark.Exists(root.MarkName), privateDesktop: () => true, onAirMark: root.MarkName);
        root.Refit = new PowerPointRefit(host);
        string deck = TestDecks.Build(root.Folder.File(@"주일예배\설교-주일오전.pptx"), [TestDecks.News, TestDecks.News]);
        root.Recipe(deck);
        string[] texts = [PptxTextOptionsTests.Title, PptxTextOptionsTests.When, PptxTextOptionsTests.Long];
        try
        {
            var result = root.Tools.PptxEdit(deck, [
                PptxTextOptionsTests.SetText(1, NewsBox, true, true, texts),
                PptxTextOptionsTests.SetText(2, NewsBox, true, null, texts)]);
            Assert.Equal(2, result.Refitted!.Count);

            var (rendered, _) = RenderTools.Render(host, deck, "1,2");
            var laid = Layout(host, root.Folder.File("layout.pptx"), deck);
            for (int slide = 1; slide <= 2; slide++)
            {
                var ink = Measure(rendered.Slides[slide - 1].Png);
                var (lines, titleLeft, bodyLefts) = laid[slide - 1];
                output.WriteLine($"slide {slide} picture: bullet x {ink.Bullet}, title x {ink.Title}, body lines x [{string.Join(", ", ink.Body)}] (text start {TextStart:0.0})");
                output.WriteLine($"slide {slide} PowerPoint: title letters at {titleLeft} pt, body lines at [{string.Join(", ", bodyLefts)}] pt");
                output.WriteLine($"slide {slide} lines of the long paragraph: [{string.Join(" | ", lines)}]");
                Assert.True(lines.Count >= 2, $"slide {slide}: the long paragraph is not longer than a line");

                // PowerPoint's own layout: every body line (paragraph 2's and each of paragraph 3's) starts where the title's
                // letters start (0.5 pt: rounding of the stored EMU).
                Assert.Equal(1 + lines.Count, bodyLefts.Count);
                Assert.All(bodyLefts, left => Assert.InRange(left, titleLeft - 0.5, titleLeft + 0.5));
                // The picture: one drawn line per body line, and each line's first ink, like the title's, at the text start
                // plus its first glyph's left side bearing. The window, -2 to +16 px, holds the bearings measured at 44 and
                // 48 pt (2 to 14 px; 16 px is 0.18 em of 88 px) and is far from the fault it catches: a body at the box's left
                // edge starts 108 px (the marL) further left.
                Assert.Equal(1 + lines.Count, ink.Body.Count);
                Assert.All(ink.Body.Append(ink.Title), x => Assert.InRange(x, TextStart - 2, TextStart + 16));
            }
            // keepWords: each wrap of slide 1 falls between words; without it (slide 2) PowerPoint breaks inside a word.
            Assert.All(Breaks(laid[0].Lines), at => Assert.True(Between(PptxTextOptionsTests.Long, at), $"slide 1 wraps inside a word at {at}"));
            Assert.Contains(Breaks(laid[1].Lines), at => !Between(PptxTextOptionsTests.Long, at));
            Directory.Delete(rendered.Folder, recursive: true);

            // Saved by PowerPoint (as when the operator later changes the deck there), the paragraphs keep what the options
            // wrote. (The object model has no property for latinLnBrk: ParagraphFormat.WordWrap of TextRange and TextRange2
            // reads msoTrue for latinLnBrk 0 and 1 alike, measured 2026-12-16.)
            string saved = root.Folder.File("saved.pptx");
            File.Copy(deck, saved);
            host.Run((app, session) =>
            {
                dynamic presentation = PowerPointHost.Open(app, session, saved, readOnly: false, withWindow: false);
                presentation.Saved = 0; // msoFalse: saved although nothing changed; PowerPoint writes every part anew
                presentation.Save();
                return 0;
            });
            var resaved = PptxTextOptionsTests.ParagraphsOf(saved, 1, NewsBox).Select(p => p.ParagraphProperties!).ToList();
            output.WriteLine($"saved by PowerPoint: {string.Join(" ", resaved.Select(p => p.OuterXml.Split('>')[0]))}");
            Assert.Equal([(685800, -685800, false), (685800, 0, false), (685800, 0, false)],
                resaved.Select(p => (p.LeftMargin!.Value, p.Indent!.Value, p.LatinLineBreak!.Value)));
        }
        finally
        {
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)), "PowerPoint did not end");
            Assert.Empty(PowerPointHost.Pids());
        }
    }

    // shrinkOnOverflow (a089, the closing slide's verse at 80 pt overflowed a box without autofit): the box gets "shrink
    // text on overflow" and PowerPoint, through the same refit as the other boxes, saves a shrink; the written 80 pt stays.
    [PowerPointFact]
    public void ABoxWithoutAutofitShrinksItsOverflowingTextWhenAsked()
    {
        using var root = new WriteRoot();
        var host = new PowerPointHost(() => OnAirMark.Exists(root.MarkName), privateDesktop: () => true, onAirMark: root.MarkName);
        root.Refit = new PowerPointRefit(host);
        string deck = TestDecks.Build(root.Folder.File(@"주일예배\설교-주일오전.pptx"),
            [TestDecks.Box(2, "TextBox 2", "<a:bodyPr wrap=\"square\" rtlCol=\"0\"/>", "<a:p><a:r><a:rPr lang=\"ko-KR\" altLang=\"en-US\" sz=\"8000\" b=\"1\"/><a:t>맺음</a:t></a:r></a:p>")]);
        root.Recipe(deck);
        try
        {
            var result = root.Tools.PptxEdit(deck, [PptxTextOptionsTests.SetText(1, 2, null, true,
                "새 노래로 여호와께 노래하며 온 땅이여 여호와께 노래할지어다 그의 이름을 송축하며 그의 구원을 날마다 전파할지어다") with { ShrinkOnOverflow = true }]);
            var fit = Assert.Single(result.Refitted!);
            output.WriteLine($"PowerPoint ({fit.PowerPoint}): fontScale {fit.FontScale}, lnSpcReduction {fit.LineSpaceReduction}, note {fit.Note}");
            Assert.InRange(fit.FontScale ?? 100000, 1, 99999);
            Assert.Null(fit.Note);
            var read = PptxReader.Read(deck).Slides[0].Shapes.Single(s => s.Id == 2);
            Assert.Equal(("normAutofit", fit.FontScale), (read.Autofit, read.FontScale));
            Assert.Equal(8000, read.Paragraphs.Single().Format!.Size);
        }
        finally
        {
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)), "PowerPoint did not end");
            Assert.Empty(PowerPointHost.Pids());
        }
    }

    private static IEnumerable<int> Breaks(List<string> lines)
    {
        int at = 0;
        foreach (string line in lines.SkipLast(1)) yield return at += line.Length;
    }

    private static bool Between(string text, int at) => text[at - 1] == ' ' || text[at] == ' ';

    private static dynamic Shape(PowerPointHost.Session session, dynamic presentation, int slide)
    {
        dynamic shapes = session.Hold(session.Hold(session.Hold(presentation.Slides).Item(slide)).Shapes);
        for (int i = 1; i <= (int)shapes.Count; i++)
        {
            dynamic candidate = session.Hold(shapes.Item(i));
            if ((int)candidate.Id == (int)NewsBox) return candidate;
        }
        throw new Xunit.Sdk.XunitException($"slide {slide} has no shape {NewsBox}");
    }

    // From a copy, per slide: the lines PowerPoint lays the long paragraph (paragraph 3) out in, the left of the title's
    // first letter, the left of each line of paragraphs 2 and 3 (points).
    private static List<(List<string> Lines, double TitleLeft, List<double> BodyLefts)> Layout(PowerPointHost host, string copy, string deck)
    {
        File.Copy(deck, copy);
        return host.Run((app, session) =>
        {
            dynamic presentation = PowerPointHost.Open(app, session, copy, readOnly: true, withWindow: false);
            var all = new List<(List<string>, double, List<double>)>();
            for (int slide = 1; slide <= 2; slide++)
            {
                dynamic range = session.Hold(session.Hold(Shape(session, presentation, slide).TextFrame2).TextRange);
                double titleLeft = (double)(float)session.Hold(session.Hold(range.Paragraphs(1)).Characters(1, 1)).BoundLeft;
                var texts = new List<string>();
                var lefts = new List<double>();
                for (int p = 2; p <= 3; p++)
                {
                    dynamic paragraph = session.Hold(range.Paragraphs(p));
                    dynamic lines = session.Hold(paragraph.Lines());
                    for (int j = 1; j <= (int)lines.Count; j++)
                    {
                        dynamic line = session.Hold(lines.Item(j));
                        lefts.Add((float)line.BoundLeft);
                        if (p == 3) texts.Add(((string)line.Text).TrimEnd('\r', '\v'));
                    }
                }
                all.Add((texts, titleLeft, lefts));
            }
            return all;
        });
    }

    private sealed record Ink(int Bullet, int Title, List<int> Body);

    // The leftmost column of the red bullet, of the blue title letters and, per drawn line, of the black body letters.
    // Only strong pixels count (the glyphs' cores, not their anti-aliased edges against the white slide).
    private static Ink Measure(string png)
    {
        var frame = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(png)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad),
            System.Windows.Media.PixelFormats.Bgra32, null, 0);
        int w = frame.PixelWidth, h = frame.PixelHeight;
        Assert.Equal(1920, w);
        var pixels = new byte[w * h * 4];
        frame.CopyPixels(pixels, w * 4, 0);
        (byte B, byte G, byte R) At(int x, int y) { int i = (y * w + x) * 4; return (pixels[i], pixels[i + 1], pixels[i + 2]); }
        bool Black(int x, int y) { var (b, g, r) = At(x, y); return r < 100 && g < 100 && b < 100; }
        bool Blue(int x, int y) { var (b, g, r) = At(x, y); return b > 100 && r < 100 && g < 100 && b - r > 60; }
        bool Red(int x, int y) { var (b, g, r) = At(x, y); return r > 150 && g < 100 && b < 100; }
        int Left(Func<int, int, bool> ink, int from, int to)
        {
            for (int x = 0; x < w; x++)
                for (int y = from; y <= to; y++)
                    if (ink(x, y)) return x;
            return -1;
        }
        // Rows holding black ink, grouped into drawn lines (a gap under 20 rows is inside one line; lines are 132 px apart).
        var bands = new List<(int From, int To)>();
        for (int y = 0; y < h; y++)
        {
            bool any = false;
            for (int x = 0; x < w && !any; x++) any = Black(x, y);
            if (!any) continue;
            if (bands.Count > 0 && y - bands[^1].To < 20) bands[^1] = (bands[^1].From, y);
            else bands.Add((y, y));
        }
        return new Ink(Left(Red, 0, h - 1), Left(Blue, 0, h - 1), [.. bands.Select(b => Left(Black, b.From, b.To))]);
    }
}
