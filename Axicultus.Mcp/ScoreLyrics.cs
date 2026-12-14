using System.Globalization;
using System.Runtime.ExceptionServices;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace Axicultus.Mcp;

/// <summary>How the lyrics of a deck were drawn: the face, the size (points), the syllables drawn in the bold face, the
/// smallest space between two neighbouring syllables (in em) and the syllables that touch or leave the slide.</summary>
public sealed record LyricDrawing(string Face, int Size, int Syllables, double? SmallestGapEm, IReadOnlyList<string> Problems);

/// <summary>The lyrics of a drawn score in Malgun Gothic Bold, size from setting scoreLyricSize. MuseScore 4.6.5 draws
/// Malgun Gothic in its regular face only: bold asked for in its style (lyricsOddFontStyle 1) or in the MusicXML
/// (font-weight="bold", &lt;b&gt;) gives the same picture to the pixel, while Arial, Segoe UI and Yu Gothic do turn bold
/// (measured). So MuseScore lays the lyrics out (asked for in bold at the size, with room between syllables for the bold
/// face) and draws them in white; they are drawn again here in the bold face (malgunbd.ttf), each where MuseScore drew it.</summary>
public static class ScoreLyrics
{
    /// <summary>The lyric size without the setting: 17 points (on the four test songs it costs no slide over 15).</summary>
    public const int DefaultSize = 17, MinSize = 6, MaxSize = 30;
    public const string Family = "Malgun Gothic";

    /// <summary>Lyrics are sized with the staff: with 22 mm per 40 tenths one point is 2 tenths of em (measured: a 15 point
    /// Hangul syllable is 0.875 em of 30 tenths wide in MuseScore's SVG, as Malgun Gothic's own outline).</summary>
    public const double TenthsPerPoint = 2, MillimetersPerTenth = 22.0 / 40;

    /// <summary>The space kept between two syllables in em and the bold face's extra width over the regular one that
    /// MuseScore measures (about 0.04 em per syllable): MuseScore keeps the two together apart (lyricsMinDistance).</summary>
    public const double GapEm = 0.25, BoldExtraEm = 0.05;

    /// <summary>A line of the projection page holds notes and syllables as wide as <see cref="LineTenths"/>: each note
    /// <see cref="NoteTenths"/> and each syllable its <see cref="Room"/>. Measured with MuseScore on the 672 two-bar lines of
    /// the four test songs at 13, 15 and 17 points: every pair it had to break was at 737 tenths or more, and of the 611 it
    /// kept, 9 were above 720.</summary>
    public const double NoteTenths = 15, LineTenths = 720;

    internal static readonly Typeface Bold = new(new FontFamily(Family), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface Regular = new(new FontFamily(Family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    /// <summary>Setting scoreLyricSize in Admin\Mcp\service-prep.json: the lyric size in points, a whole number from 6 to 30;
    /// left out, out of range or not a whole number: <see cref="DefaultSize"/>.</summary>
    public static int SizeSetting(DataRoot root)
    {
        var node = HomrReader.SettingNode(root, "scoreLyricSize");
        return node is JsonValue value && (value.TryGetValue(out int size)
                || (value.TryGetValue(out string? text) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out size)))
            && size is >= MinSize and <= MaxSize ? size : DefaultSize;
    }

    /// <summary>The font file of the real Malgun Gothic Bold, or null when this PC has none (WPF would only thicken the
    /// regular face).</summary>
    public static string? BoldFace() =>
        Bold.TryGetGlyphTypeface(out var face) && face.StyleSimulations == StyleSimulations.None && face.Weight == FontWeights.Bold
            && face.FamilyNames.Values.Contains(Family) ? face.FontUri.LocalPath : null;

    /// <summary>The space a line gives a syllable, in tenths at <paramref name="size"/>: its width in the bold face and the gap.</summary>
    public static double Room(string text, int size) => (Width(text) + GapEm + BoldExtraEm) * TenthsPerPoint * size;

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, double> Widths = new();

    /// <summary>The width of the bold face's ink of <paramref name="text"/> in em.</summary>
    public static double Width(string text) => Widths.GetOrAdd(text, t =>
        string.IsNullOrWhiteSpace(t) ? 0 : Outline(t, Bold, 100).Bounds.Width / 100);

    private static Geometry Outline(string text, Typeface face, double em) =>
        new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, em, Brushes.Black, 1.0).BuildGeometry(new Point(0, 0));

    /// <summary>The syllables of the drawn score in order, as MuseScore draws them (one per note with a syllable).</summary>
    public static IReadOnlyList<string> Texts(MusicXmlScore drawn) =>
        drawn.Measures.SelectMany(m => m.Notes.Where(n => !n.Chord)).Select(n => n.Lyrics.FirstOrDefault(l => l.Text.Length > 0).Text)
            .OfType<string>().Where(t => t.Length > 0).ToList();

    /// <summary>The MuseScore style for the lyrics (keys as MuseScore 4.6.5 writes them in its score_style.mss): size, bold,
    /// the least distance between syllables (in staff spaces of 10 tenths) and, when they are drawn again here, white.</summary>
    internal static IEnumerable<XElement> Style(int size, bool white)
    {
        string distance = Math.Round((GapEm + BoldExtraEm) * TenthsPerPoint * size / 10, 2).ToString(CultureInfo.InvariantCulture);
        int color = white ? 255 : 0;
        foreach (string side in new[] { "Odd", "Even" })
        {
            yield return new XElement($"lyrics{side}FontSize", size);
            yield return new XElement($"lyrics{side}FontStyle", 1);
            yield return new XElement($"lyrics{side}Color", new XAttribute("r", color), new XAttribute("g", color), new XAttribute("b", color), new XAttribute("a", 255));
        }
        yield return new XElement("lyricsMinDistance", distance);
    }

    private sealed record Line(Point From, Point To, double Thickness);
    private sealed record SvgPage(double Width, double UnitsPerMillimeter, List<Rect> Syllables, List<Line> Lines);

    private static readonly Regex Pair = new(@"(-?\d+(?:\.\d+)?(?:[eE][-+]?\d+)?),(-?\d+(?:\.\d+)?(?:[eE][-+]?\d+)?)", RegexOptions.CultureInvariant);

    private static double Number(string text) => double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

    // The points of a path or polyline in page units: MuseScore writes lyrics in page units, other elements it may move
    // with transform="matrix(a,b,c,d,e,f)".
    private static List<Point> Points(XElement element, string attribute)
    {
        var points = Pair.Matches((string?)element.Attribute(attribute) ?? "").Select(m => new Point(Number(m.Groups[1].Value), Number(m.Groups[2].Value)));
        if (Regex.Match((string?)element.Attribute("transform") ?? "", @"^matrix\(([^)]*)\)$") is { Success: true } matrix
            && matrix.Groups[1].Value.Split(',').Select(Number).ToArray() is [var a, var b, var c, var d, var e, var f])
            points = points.Select(p => new Point(a * p.X + c * p.Y + e, b * p.X + d * p.Y + f));
        return points.ToList();
    }

    private static SvgPage ReadSvg(string path)
    {
        var svg = XDocument.Load(path).Root ?? throw new InvalidDataException($"{path} is empty.");
        var box = ((string?)svg.Attribute("viewBox") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Number).ToArray();
        string width = (string?)svg.Attribute("width") ?? "";
        if (box.Length != 4 || !width.EndsWith("mm", StringComparison.Ordinal))
            throw new InvalidDataException($"{path} has no viewBox and width in mm.");
        var syllables = new List<Rect>();
        var lines = new List<Line>();
        foreach (var element in svg.Descendants())
        {
            string? kind = (string?)element.Attribute("class");
            if (kind == "Lyrics" && Points(element, "d") is { Count: > 0 } outline)
                syllables.Add(new Rect(new Point(outline.Min(p => p.X), outline.Min(p => p.Y)), new Point(outline.Max(p => p.X), outline.Max(p => p.Y))));
            else if (kind == "LyricsLineSegment" && Points(element, "points") is { Count: >= 2 } points)
                lines.Add(new Line(points[0], points[^1], Number((string?)element.Attribute("stroke-width") ?? "0")));
        }
        return new SvgPage(box[2], box[2] / Number(width[..^2]), syllables, lines);
    }

    /// <summary>The syllables of a page in reading order: rows (lines of the score) from the top, each from the left.</summary>
    private static List<List<Rect>> Rows(List<Rect> syllables, double em)
    {
        var rows = new List<List<Rect>>();
        foreach (var box in syllables.OrderBy(b => (b.Top + b.Bottom) / 2))
        {
            if (rows.Count > 0 && Math.Abs((rows[^1][0].Top + rows[^1][0].Bottom) / 2 - (box.Top + box.Bottom) / 2) < 0.8 * em) rows[^1].Add(box);
            else rows.Add([box]);
        }
        foreach (var row in rows) row.Sort((a, b) => a.Left.CompareTo(b.Left));
        return rows;
    }

    /// <summary>Draws <paramref name="texts"/> in the bold face on the page pictures (rewritten) where MuseScore drew its
    /// (white) syllables, as the SVG of the same pages gives them, with the extender lines and hyphens in black. Null, with
    /// nothing changed, when the syllables MuseScore drew do not pair one to one with the texts.</summary>
    internal static LyricDrawing? Draw(IReadOnlyList<string> pngs, IReadOnlyList<string> svgs, IReadOnlyList<string> texts, int size, string face)
    {
        if (pngs.Count != svgs.Count) return null;
        var pages = svgs.Select(ReadSvg).ToList();
        var rows = pages.Select(p => Rows(p.Syllables, Em(p, size, 1))).ToList();
        if (rows.Sum(r => r.Sum(row => row.Count)) != texts.Count) return null;
        return OnSta(() =>
        {
            // First every syllable is paired and checked: MuseScore's box must be as wide as the regular face's ink.
            var placed = new List<List<List<(string Text, Geometry Bold)>>>();
            int next = 0;
            for (int p = 0; p < pages.Count; p++)
            {
                double scale = Scale(pngs[p], pages[p]), em = Em(pages[p], size, scale);
                var pageRows = new List<List<(string, Geometry)>>();
                foreach (var row in rows[p])
                {
                    var drawnRow = new List<(string, Geometry)>();
                    foreach (var box in row)
                    {
                        string text = texts[next++];
                        var regular = Outline(text, Regular, em).Bounds;
                        double ratio = box.Width * scale / regular.Width;
                        if (regular.IsEmpty || ratio is < 0.75 or > 1.33) return null;
                        var bold = Outline(text, Bold, em);
                        var ink = bold.Bounds;
                        // The regular face's ink sits on MuseScore's box; the bold ink has the same centre and baseline.
                        double dx = box.Left * scale - regular.Left + (regular.Left + regular.Right) / 2 - (ink.Left + ink.Right) / 2;
                        double dy = box.Bottom * scale - regular.Bottom;
                        bold.Transform = new TranslateTransform(dx, dy);
                        drawnRow.Add((text, bold));
                    }
                    pageRows.Add(drawnRow);
                }
                placed.Add(pageRows);
            }

            var problems = new List<string>();
            double? smallest = null;
            for (int p = 0; p < pages.Count; p++)
            {
                var source = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(pngs[p])), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                int width = source.PixelWidth, height = source.PixelHeight;
                double scale = Scale(pngs[p], pages[p]), em = Em(pages[p], size, scale);
                var visual = new DrawingVisual();
                using (var context = visual.RenderOpen())
                {
                    context.DrawImage(source, new Rect(0, 0, width, height));
                    var boxes = new List<Rect>();
                    foreach (var row in placed[p])
                    {
                        for (int i = 0; i < row.Count; i++)
                        {
                            var ink = row[i].Bold.Bounds;
                            boxes.Add(ink);
                            context.DrawGeometry(Brushes.Black, null, row[i].Bold);
                            if (ink.Left < 0 || ink.Right > width || ink.Top < 0 || ink.Bottom > height)
                                problems.Add($"slide {p + 1}: '{row[i].Text}' leaves the slide");
                            if (i == 0) continue;
                            double gap = (ink.Left - row[i - 1].Bold.Bounds.Right) / em;
                            smallest = Math.Min(smallest ?? gap, gap);
                            if (gap <= 0) problems.Add($"slide {p + 1}: '{row[i - 1].Text}' and '{row[i].Text}' touch");
                        }
                    }
                    // Extender lines and hyphens, kept clear of the wider bold syllables.
                    foreach (var line in pages[p].Lines)
                    {
                        double y = line.From.Y * scale, from = Math.Min(line.From.X, line.To.X) * scale, to = Math.Max(line.From.X, line.To.X) * scale;
                        var pen = new Pen(Brushes.Black, line.Thickness * scale);
                        foreach (var (a, b) in Clear(from, to, boxes.Where(r => y > r.Top - 0.2 * em && y < r.Bottom + 0.2 * em)
                                     .Select(r => (r.Left - 0.1 * em, r.Right + 0.1 * em))))
                            if (b - a > 2 * pen.Thickness) context.DrawLine(pen, new Point(a, y), new Point(b, y));
                    }
                }
                var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var output = new MemoryStream();
                encoder.Save(output);
                File.WriteAllBytes(pngs[p], output.ToArray());
            }
            return new LyricDrawing(face, size, texts.Count, smallest is { } s ? Math.Round(s, 2) : null, problems);
        });
    }

    /// <summary>What is left of [from, to] outside the blocked stretches.</summary>
    private static IEnumerable<(double, double)> Clear(double from, double to, IEnumerable<(double Left, double Right)> blocked)
    {
        var pieces = new List<(double, double)> { (from, to) };
        foreach (var (left, right) in blocked)
            pieces = pieces.SelectMany(piece => new[] { (piece.Item1, Math.Min(piece.Item2, left)), (Math.Max(piece.Item1, right), piece.Item2) })
                .Where(piece => piece.Item2 > piece.Item1).ToList();
        return pieces;
    }

    private static double Scale(string png, SvgPage page)
    {
        using var stream = File.OpenRead(png);
        return BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).PixelWidth / page.Width;
    }

    // The em of the lyrics in picture pixels (scale 1: in SVG units).
    private static double Em(SvgPage page, int size, double scale) => size * TenthsPerPoint * MillimetersPerTenth * page.UnitsPerMillimeter * scale;

    // WPF draws only on a single-threaded apartment thread.
    private static T OnSta<T>(Func<T> work)
    {
        T result = default!;
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try { result = work(); }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
        return result;
    }
}
