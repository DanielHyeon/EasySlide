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
/// smallest space between two neighbouring syllables (in em): of all, inside a word and between two words; the word pull
/// used (setting scoreWordPull) and the largest distance in em between a drawn syllable's centre and the place MuseScore
/// gave it (0: every syllable under its note); and the syllables that touch or leave the slide.</summary>
public sealed record LyricDrawing(string Face, int Size, int Syllables, double? SmallestGapEm, double? SmallestGapInWordEm,
    double? SmallestGapBetweenWordsEm, string WordPull, double LargestMoveEm, IReadOnlyList<string> Problems)
{
    /// <summary>Each syllable drawn in the bold face: its slide (from 1), text and ink centre in the picture's pixels.</summary>
    [System.Text.Json.Serialization.JsonIgnore] public IReadOnlyList<(int Slide, string Text, double Centre)> Placed { get; init; } = [];

    /// <summary>With a look: the white halo around each syllable (em), the smallest space left between two neighbouring
    /// halos (em; the gaps above are between the letters), and why the lyrics are not in the look's face, if they are not.</summary>
    public double? HaloEm { get; init; }
    public double? SmallestGapBetweenHalosEm { get; init; }
    public string? Note { get; init; }
}

/// <summary>A syllable of the drawn lyrics and whether it starts a word (syllabic single or begin, or none).</summary>
public readonly record struct LyricSyllable(string Text, bool StartsWord);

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

    /// <summary>The width of a line of the projection page for <see cref="ScoreLayout"/>'s width model, in tenths.</summary>
    public const double LineTenths = 720;

    /// <summary>MuseScore places every syllable under its note, as far from its neighbour inside a word as from the next
    /// word, and so do the church's printed scores. Setting scoreWordPull (hundredths of an em, 0 to 55, default 15) lets
    /// the syllables of a word be pulled toward the word's centre: toward the word set with <see cref="WordSpacingEm"/>
    /// between its syllables, each by at most the pull. A one-syllable word does not move, and every move is toward its own
    /// word's centre, so gaps between words only grow. With 0 every syllable stays under its note.</summary>
    public const int DefaultWordPull = 15, MaxWordPull = 55;
    public const double WordSpacingEm = 0.1;
    public const string UnderTheirNotes = "syllables under their notes";

    /// <summary>With a word pull, an extender line or hyphen shorter than this (em) after the syllables moved is not drawn.</summary>
    public const double MinLineEm = 0.25;

    internal static readonly Typeface Bold = new(new FontFamily(Family), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface Regular = new(new FontFamily(Family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    /// <summary>Setting scoreLyricSize in Admin\Mcp\service-prep.json: the lyric size in points, a whole number from 6 to 30;
    /// left out, out of range or not a whole number: <see cref="DefaultSize"/>.</summary>
    public static int SizeSetting(DataRoot root) => WholeNumber(root, "scoreLyricSize", MinSize, MaxSize, DefaultSize);

    /// <summary>The floor for the lyric size without setting scoreLyricSizeMin: 13 points, the smallest size the width model
    /// of <see cref="ScoreLayout"/> was measured at (13, 15 and 17 points).</summary>
    public const int DefaultMinSizeFloor = 13;

    /// <summary>Setting scoreLyricSizeMin in Admin\Mcp\service-prep.json: the smallest lyric size (points, 6 to 30) a deck is
    /// drawn at when a word is wider than a line at scoreLyricSize; never above scoreLyricSize. Left out, out of range or
    /// not a whole number: <see cref="DefaultMinSizeFloor"/>.</summary>
    public static int MinSizeSetting(DataRoot root, int size) =>
        Math.Min(size, WholeNumber(root, "scoreLyricSizeMin", MinSize, MaxSize, DefaultMinSizeFloor));

    /// <summary>Setting scoreWordPull: how far (hundredths of an em) a syllable may move toward its word's centre, a whole
    /// number from 0 to 55, 0 every syllable under its note; left out, out of range or not a whole number:
    /// <see cref="DefaultWordPull"/>.</summary>
    public static int WordPullSetting(DataRoot root) => WholeNumber(root, "scoreWordPull", 0, MaxWordPull, DefaultWordPull);

    /// <summary>Setting scoreWordGap: the least space between a word's last syllable and the next word's first on a line, in
    /// hundredths of an em of the lyrics (as drawn in Malgun Gothic Bold under MuseScore's boxes), a whole number from 0 to
    /// 100; 0 turns the rule off. Left out, out of range or not a whole number: <see cref="DefaultWordGap"/>.</summary>
    public static int WordGapSetting(DataRoot root) => WholeNumber(root, "scoreWordGap", 0, MaxWordGap, DefaultWordGap);

    public const int DefaultWordGap = 40, MaxWordGap = 100;

    private static int WholeNumber(DataRoot root, string name, int min, int max, int fallback)
    {
        var node = HomrReader.SettingNode(root, name);
        return node is JsonValue value && (value.TryGetValue(out int number)
                || (value.TryGetValue(out string? text) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number)))
            && number >= min && number <= max ? number : fallback;
    }

    /// <summary>The word pull as the answer gives it.</summary>
    public static string DescribePull(int wordPull) => wordPull == 0 ? UnderTheirNotes
        : $"syllables of a word pulled toward its centre by at most {wordPull / 100.0:0.00} em (scoreWordPull {wordPull})";

    /// <summary>The shortest extender line or hyphen piece drawn: without a pull as before the pull existed (twice the line's
    /// thickness), with one at least <see cref="MinLineEm"/>.</summary>
    internal static double ShortestLine(double pullEm, double thickness, double em) => pullEm > 0 ? Math.Max(2 * thickness, MinLineEm * em) : 2 * thickness;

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
    /// <remarks>MuseScore lays a bar's syllables out by where their notes start, whatever the voice: they are taken in that
    /// order (within a bar by onset, in document order where the onset is the same), not in document order.</remarks>
    public static IReadOnlyList<LyricSyllable> Texts(MusicXmlScore drawn) =>
        Sung(drawn).Select(s => new LyricSyllable(s.Lyric.Text, s.Lyric.Syllabic is not ("middle" or "end"))).ToList();

    /// <summary>Why the syllables cannot be paired for sure with the ones MuseScore placed (two syllables of a bar that start
    /// at the same time, in different voices: which box is whose is not known), or null.</summary>
    public static string? Unpaired(MusicXmlScore drawn) =>
        drawn.Measures.SelectMany(m => Sung(m).GroupBy(s => s.Note.Onset).Where(g => g.Count() > 1).Select(g => (Measure: m, Together: g.ToList())))
            .Select(x => $"bar {x.Measure.Index} (measure number {x.Measure.Number}): {string.Join(" and ", x.Together.Select(s => $"'{s.Lyric.Text}'"))} " +
                $"start together in voices {string.Join(" and ", x.Together.Select(s => s.Note.Voice))}")
            .FirstOrDefault();

    private static IEnumerable<(ScoreNote Note, (string Verse, string Syllabic, string Text, bool Extend, bool EndLine, bool EndParagraph) Lyric)> Sung(MusicXmlScore drawn) =>
        drawn.Measures.SelectMany(Sung);

    private static IEnumerable<(ScoreNote Note, (string Verse, string Syllabic, string Text, bool Extend, bool EndLine, bool EndParagraph) Lyric)> Sung(ScoreMeasure measure) =>
        measure.Notes.Where(n => !n.Chord).OrderBy(n => n.Onset).Select(n => (Note: n, Lyric: n.Lyrics.FirstOrDefault(l => l.Text.Length > 0)))
            .Where(s => s.Lyric.Text is { Length: > 0 });

    /// <summary>The moves (in the units of the boxes) that pull each word of a row of syllables together by at most
    /// <paramref name="pull"/> em each (see <see cref="WordPullSetting"/>): boxes the ink of the syllables from the left,
    /// startsWord whether each starts a word.</summary>
    internal static double[] Pull(IReadOnlyList<(double Left, double Right)> boxes, IReadOnlyList<bool> startsWord, double em, double pull, double spacingEm = WordSpacingEm)
    {
        var moves = new double[boxes.Count];
        if (pull <= 0) return moves;
        for (int a = 0; a < boxes.Count;)
        {
            int b = a + 1;
            while (b < boxes.Count && !startsWord[b]) b++;
            if (b - a > 1)
            {
                double centre = (boxes[a].Left + boxes[b - 1].Right) / 2;
                double width = Enumerable.Range(a, b - a).Sum(k => boxes[k].Right - boxes[k].Left) + spacingEm * em * (b - a - 1);
                double target = centre - width / 2;
                for (int k = a; k < b; k++)
                {
                    double d = target - boxes[k].Left, middle = (boxes[k].Left + boxes[k].Right) / 2;
                    moves[k] = middle < centre ? Math.Clamp(d, 0, pull * em) : middle > centre ? Math.Clamp(d, -pull * em, 0) : 0;
                    target += boxes[k].Right - boxes[k].Left + spacingEm * em;
                }
                // No gap inside the word may end smaller than WordSpacingEm or than it was: scale the word's moves down.
                double share = 1;
                for (int k = a; k + 1 < b; k++)
                {
                    double gap = boxes[k + 1].Left - boxes[k].Right, least = Math.Min(gap, spacingEm * em), closing = moves[k] - moves[k + 1];
                    if (closing > 0) share = Math.Min(share, Math.Max(0, (gap - least) / closing));
                }
                for (int k = a; k < b; k++) moves[k] *= share;
            }
            a = b;
        }
        return moves;
    }

    /// <summary>What is drawn of an extender line [from, to] when its syllable moved by shift: it starts as far after the
    /// syllable as before, its end stays, it is kept clear of the syllables where they are now, and pieces not longer than
    /// minimum are dropped.</summary>
    internal static IReadOnlyList<(double From, double To)> Extender(double from, double to, double shift, IEnumerable<(double Left, double Right)> clearOf, double minimum) =>
        Clear(from + shift, to, clearOf).Where(piece => piece.Item2 - piece.Item1 > minimum).ToList();

    /// <summary>A syllable held over the notes after it is drawn as the church's own decks have it: not the extender line
    /// but a thick dash (em) beside the syllables for every note held, its middle this far above the line.</summary>
    internal const double DashEm = 0.4, DashThicknessEm = 0.1, DashAboveLineEm = 0.37;

    /// <summary>The space (em) a dash keeps from the syllables beside it when there is room; with less, it stands in the middle.</summary>
    internal const double DashMarginEm = 0.25;

    /// <summary>The dashes of an extender line, each centred under its note (centres, from the left), inside the free
    /// pieces of the line and at least half a dash apart. One that does not fit is moved aside, or shortened when the
    /// piece has room for no whole one; it is left out when less than minimum is left.</summary>
    internal static IReadOnlyList<(double From, double To)> Dashes(IReadOnlyList<(double From, double To)> free, IEnumerable<double> centres, double em, double minimum)
    {
        var dashes = new List<(double From, double To)>();
        foreach (double centre in centres)
        {
            double after = dashes.Count > 0 ? dashes[^1].To + DashEm / 2 * em : double.NegativeInfinity;
            var places = free.Select(piece => (From: Math.Max(piece.From, after), piece.To)).Where(p => p.To - p.From > minimum)
                .Select(p =>
                {
                    double length = Math.Min(DashEm * em, p.To - p.From), margin = Math.Min(DashMarginEm * em, (p.To - p.From - length) / 2);
                    // Not Math.Clamp: in a piece just wide enough rounding can put the one end past the other.
                    double from = Math.Max(p.From == after ? p.From : p.From + margin, Math.Min(centre - length / 2, p.To - length - margin));
                    return (From: from, To: from + length);
                }).ToList();
            if (places.Count > 0) dashes.Add(places.MinBy(p => Math.Abs((p.From + p.To) / 2 - centre)));
        }
        return dashes;
    }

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
    private sealed record SvgPage(double Width, double UnitsPerMillimeter, List<Rect> Syllables, List<Line> Lines, List<Rect> Notes);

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
        var notes = new List<Rect>();
        foreach (var element in svg.Descendants())
        {
            string? kind = (string?)element.Attribute("class");
            if (kind is "Lyrics" or "Note" && Points(element, "d") is { Count: > 0 } outline)
                (kind == "Note" ? notes : syllables).Add(new Rect(new Point(outline.Min(p => p.X), outline.Min(p => p.Y)), new Point(outline.Max(p => p.X), outline.Max(p => p.Y))));
            else if (kind == "LyricsLineSegment" && Points(element, "points") is { Count: >= 2 } points)
                lines.Add(new Line(points[0], points[^1], Number((string?)element.Attribute("stroke-width") ?? "0")));
        }
        return new SvgPage(box[2], box[2] / Number(width[..^2]), syllables, lines, notes);
    }

    /// <summary>The systems (lines of the score) on each page: MuseScore draws each line of a staff as a StaffLines element.</summary>
    /// <remarks>shortcut: five-line staves assumed (a hymn's); a part of several staves counts each.</remarks>
    internal static int[] Systems(IReadOnlyList<string> svgs, int staves) =>
        svgs.Select(svg => XDocument.Load(svg).Descendants().Count(e => (string?)e.Attribute("class") == "StaffLines") / (5 * Math.Max(1, staves))).ToArray();

    /// <summary>The y (SVG units, from the top) of the highest staff line on a page, or null when it has none.</summary>
    internal static double? FirstStaffTop(string svgPath) => XDocument.Load(svgPath).Root?.Descendants()
        .Where(e => (string?)e.Attribute("class") == "StaffLines").SelectMany(e => Points(e, "points")).Select(p => (double?)p.Y).Min();

    /// <summary>What the title frame's texts (class Text: title, composer, lyricist) on a page touch, as "chord symbol"
    /// (Harmony), "note" and so on, or null when they touch nothing else drawn on the page; "Text (the title and a credit)"
    /// first when two of the texts touch each other. Boxes are those of the outlines' points, a little larger than the ink.</summary>
    /// <summary>The box of an SVG element's outline or polyline points, in page units, or null when it has none.</summary>
    internal static Rect? Box(XElement element)
    {
        var points = element.Name.LocalName == "polyline" ? Points(element, "points") : Points(element, "d");
        return points.Count == 0 ? null : new Rect(new Point(points.Min(p => p.X), points.Min(p => p.Y)), new Point(points.Max(p => p.X), points.Max(p => p.Y)));
    }

    internal static string? TitleClash(string svgPath)
    {
        var svg = XDocument.Load(svgPath).Root;
        if (svg is null) return null;
        var boxes = new List<(string Kind, Rect Box)>();
        foreach (var element in svg.Descendants())
        {
            string kind = (string?)element.Attribute("class") ?? "";
            if (kind.Length == 0) continue;
            var points = element.Name.LocalName == "polyline" ? Points(element, "points") : Points(element, "d");
            if (points.Count == 0) continue;
            boxes.Add((kind, new Rect(new Point(points.Min(p => p.X), points.Min(p => p.Y)), new Point(points.Max(p => p.X), points.Max(p => p.Y)))));
        }
        var titles = boxes.Where(b => b.Kind == "Text").Select(b => b.Box).ToList();
        var touched = boxes.Where(b => b.Kind != "Text" && titles.Any(t => t.IntersectsWith(b.Box))).Select(b => b.Kind).Distinct().ToList();
        // On one line a long title and a long credit can run into each other (each run of text is drawn apart).
        if (titles.Where((t, i) => titles.Skip(i + 1).Any(u => Rect.Intersect(t, u) is { IsEmpty: false, Width: > 0, Height: > 0 })).Any())
            touched.Insert(0, "Text (the title and a credit)");
        return touched.Count == 0 ? null : string.Join(", ", touched);
    }

    /// <summary>Where MuseScore put each syllable, in reading order (as <see cref="Draw"/> pairs them with the texts): the
    /// page (from 0) and the row of syllables on it (from 0, from the top; a row is a line of the score).</summary>
    internal static List<(int Page, int Row)> Placement(IReadOnlyList<string> svgs, int size)
    {
        var result = new List<(int, int)>();
        for (int p = 0; p < svgs.Count; p++)
        {
            var page = ReadSvg(svgs[p]);
            var rows = Rows(page.Syllables, Em(page, size, 1));
            for (int r = 0; r < rows.Count; r++) result.AddRange(rows[r].Select(_ => (p, r)));
        }
        return result;
    }

    /// <summary>The space between words as the lyrics are drawn without a look (Malgun Gothic Bold, each syllable's ink
    /// centred where MuseScore drew its own): for each syllable that starts a word and is not the first of its row, its
    /// index in <paramref name="texts"/> and the space (em) between its ink and that of the syllable before it. Null when
    /// the syllables MuseScore drew do not pair one to one with the texts. The same for every look: the layout is.</summary>
    internal static List<(int Syllable, double GapEm)>? WordGaps(IReadOnlyList<string> svgs, IReadOnlyList<LyricSyllable> texts, int size)
    {
        var pages = svgs.Select(ReadSvg).ToList();
        var rows = pages.Select(p => Rows(p.Syllables, Em(p, size, 1))).ToList();
        if (rows.Sum(r => r.Sum(row => row.Count)) != texts.Count) return null;
        var gaps = new List<(int, double)>();
        int next = 0;
        for (int p = 0; p < pages.Count; p++)
        {
            double em = Em(pages[p], size, 1);
            foreach (var row in rows[p])
            {
                double previousRight = 0;
                for (int i = 0; i < row.Count; i++, next++)
                {
                    double centre = (row[i].Left + row[i].Right) / 2, half = Width(texts[next].Text) * em / 2;
                    if (i > 0 && texts[next].StartsWord) gaps.Add((next, (centre - half - previousRight) / em));
                    previousRight = centre + half;
                }
            }
        }
        return gaps;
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
    /// nothing changed, when the syllables MuseScore drew do not pair one to one with the texts. With a look (pages made
    /// transparent first) the syllables are drawn in its face and colour with a halo, a verse number ("1. ") in its own
    /// face; should two neighbouring halos come nearer than <see cref="ScoreLook.MinVisibleGapEm"/>, the deck's lyrics are
    /// drawn in Malgun Gothic Bold instead (in the look's colour and halo) and Note says why.</summary>
    internal static LyricDrawing? Draw(IReadOnlyList<string> pngs, IReadOnlyList<string> svgs, IReadOnlyList<LyricSyllable> texts, int size, string face,
        int wordPull, LookPaint? look = null)
    {
        double pull = wordPull / 100.0;
        if (pngs.Count != svgs.Count) return null;
        var pages = svgs.Select(ReadSvg).ToList();
        var rows = pages.Select(p => Rows(p.Syllables, Em(p, size, 1))).ToList();
        if (rows.Sum(r => r.Sum(row => row.Count)) != texts.Count) return null;
        double halo = look?.Look.HaloEm ?? 0;
        return OnSta(() =>
        {
            var numbered = new HashSet<Geometry>(ReferenceEqualityComparer.Instance);
            // First every syllable is paired and checked: MuseScore's box must be as wide as the regular face's ink. Then
            // the words of each row are pulled together (Pull); Placed keeps where MuseScore put the bold ink, Centre the
            // middle of MuseScore's own box for the syllable. A look's syllables sit on the regular face's baseline.
            List<List<List<(LyricSyllable Syllable, Geometry Bold, Rect Placed, double Move, double Centre)>>>? Place(Typeface? lyricFace, Typeface? numberFace)
            {
                var placed = new List<List<List<(LyricSyllable Syllable, Geometry Bold, Rect Placed, double Move, double Centre)>>>();
                int next = 0;
                for (int p = 0; p < pages.Count; p++)
                {
                    double scale = Scale(pngs[p], pages[p]), em = Em(pages[p], size, scale);
                    var pageRows = new List<List<(LyricSyllable, Geometry, Rect, double, double)>>();
                    foreach (var row in rows[p])
                    {
                        var drawnRow = new List<(LyricSyllable Syllable, Geometry Bold, Rect Placed, double Move, double Centre)>();
                        foreach (var box in row)
                        {
                            var syllable = texts[next++];
                            var regular = Outline(syllable.Text, Regular, em).Bounds;
                            double ratio = box.Width * scale / regular.Width;
                            if (regular.IsEmpty || ratio is < 0.75 or > 1.33) return null;
                            Geometry bold;
                            if (lyricFace is null) bold = Outline(syllable.Text, Bold, em);
                            else
                            {
                                bold = Shape(syllable.Text, lyricFace, numberFace!, em, out bool hasNumber);
                                if (hasNumber) numbered.Add(bold);
                            }
                            var ink = bold.Bounds;
                            // The regular face's ink sits on MuseScore's box; the bold ink has the same centre and baseline.
                            double dx = box.Left * scale - regular.Left + (regular.Left + regular.Right) / 2 - (ink.Left + ink.Right) / 2;
                            double dy = box.Bottom * scale - regular.Bottom + (lyricFace is null ? 0 : Baseline(Regular, em));
                            bold.Transform = new TranslateTransform(dx, dy);
                            drawnRow.Add((syllable, bold, bold.Bounds, 0, (box.Left + box.Right) / 2 * scale));
                        }
                        // A word's first syllable starts it, also when the word began on the line before.
                        var moves = Pull(drawnRow.Select(s => (s.Placed.Left, s.Placed.Right)).ToList(),
                            drawnRow.Select((s, i) => i == 0 || s.Syllable.StartsWord).ToList(), em, pull, WordSpacingEm + 2 * halo);
                        for (int i = 0; i < drawnRow.Count; i++)
                        {
                            var (syllable, bold, at, _, centre) = drawnRow[i];
                            var shift = (TranslateTransform)bold.Transform;
                            bold.Transform = new TranslateTransform(shift.X + moves[i], shift.Y);
                            drawnRow[i] = (syllable, bold, at, moves[i], centre);
                        }
                        pageRows.Add([.. drawnRow]);
                    }
                    placed.Add(pageRows);
                }
                return placed;
            }

            string? note = null;
            string drawnFace = face;
            var placed0 = look is null ? Place(null, null) : Place(look.Lyrics.Typeface, look.Number.Typeface);
            if (placed0 is null) return null;
            var placed = placed0;
            if (look is not null && look.Lyrics != ScoreLook.PlainLyrics && Closest(placed) is { } closest && closest.Gap < ScoreLook.MinVisibleGapEm)
            {
                note = $"The lyrics are drawn in {ScoreLook.PlainLyrics}, not {look.Lyrics}: in it {closest.Pair} would leave {Math.Round(closest.Gap, 3)} em " +
                    $"between their halos, less than {ScoreLook.MinVisibleGapEm} em.";
                numbered.Clear();
                placed = Place(Bold, Bold) ?? placed0;
                drawnFace = $"{ScoreLook.PlainLyrics} ({Path.GetFileName(ScoreLook.PlainLyrics.File())})";
            }
            else if (look is not null) drawnFace = $"{look.Lyrics} ({Path.GetFileName(look.Lyrics.File())})";

            // The smallest space between two neighbouring halos in em, and the two syllables.
            (double Gap, string Pair)? Closest(List<List<List<(LyricSyllable Syllable, Geometry Bold, Rect Placed, double Move, double Centre)>>> all)
            {
                (double Gap, string Pair)? least = null;
                for (int p = 0; p < all.Count; p++)
                {
                    double em = Em(pages[p], size, Scale(pngs[p], pages[p]));
                    foreach (var row in all[p])
                        for (int i = 1; i < row.Count; i++)
                        {
                            double gap = (row[i].Bold.Bounds.Left - row[i - 1].Bold.Bounds.Right) / em - 2 * halo;
                            if (least is null || gap < least.Value.Gap) least = (gap, $"'{row[i - 1].Syllable.Text}' and '{row[i].Syllable.Text}' on slide {p + 1}");
                        }
                }
                return least;
            }

            var problems = new List<string>();
            double? inWord = null, betweenWords = null;
            double largestMove = 0;
            var drawnAt = new List<(int Slide, string Text, double Centre)>();
            Brush ink = look is null ? Brushes.Black : ScoreLook.Brush(look.Look.LyricColor);
            Brush haloBrush = ScoreLook.Brush(ScoreLook.Halo);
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
                            var bounds = row[i].Bold.Bounds;
                            boxes.Add(bounds);
                            drawnAt.Add((p + 1, row[i].Syllable.Text, (bounds.Left + bounds.Right) / 2));
                            largestMove = Math.Max(largestMove, Math.Abs((bounds.Left + bounds.Right) / 2 - row[i].Centre) / em);
                            if (look is null) context.DrawGeometry(Brushes.Black, null, row[i].Bold);
                            if (bounds.Left < 0 || bounds.Right > width || bounds.Top < 0 || bounds.Bottom > height)
                                problems.Add($"slide {p + 1}: '{row[i].Syllable.Text}' leaves the slide");
                            if (i == 0) continue;
                            double gap = (bounds.Left - row[i - 1].Bold.Bounds.Right) / em;
                            if (row[i].Syllable.StartsWord) betweenWords = Math.Min(betweenWords ?? gap, gap);
                            else inWord = Math.Min(inWord ?? gap, gap);
                            if (gap - 2 * halo <= 0) problems.Add($"slide {p + 1}: '{row[i - 1].Syllable.Text}' and '{row[i].Syllable.Text}' touch{(halo > 0 ? " (with their halos)" : "")}");
                        }
                    }
                    // Extender lines and hyphens follow their syllable and are kept clear of the bold syllables where they
                    // are now: an extender starts as far after its syllable as before; a hyphen moves with the middle of
                    // the two syllables around it.
                    var all = placed[p].SelectMany(row => row.Select((s, i) => (Row: row, Index: i, s.Placed, s.Move))).ToList();
                    var segments = new List<(Pen Pen, Point From, Point To)>();
                    foreach (var line in pages[p].Lines)
                    {
                        double y = line.From.Y * scale, from = Math.Min(line.From.X, line.To.X) * scale, to = Math.Max(line.From.X, line.To.X) * scale;
                        var pen = new Pen(ink, line.Thickness * scale);
                        var owner = all.Where(s => y > s.Placed.Top - 0.2 * em && y < s.Placed.Bottom + 0.2 * em && s.Placed.Right <= from + 0.25 * em)
                            .OrderByDescending(s => s.Placed.Right).FirstOrDefault();
                        double shift = 0;
                        bool hyphen = owner.Row is not null && y < owner.Placed.Top + 0.75 * owner.Placed.Height && owner.Index + 1 < owner.Row.Count;
                        if (owner.Row is not null)
                        {
                            shift = hyphen ? (owner.Move + owner.Row[owner.Index + 1].Move) / 2 : owner.Move;
                            if (hyphen) to += shift;
                        }
                        var held = new List<double>();
                        if (!hyphen)
                        {
                            // The notes held: after the one of the syllable, above this row of syllables and under the row before.
                            double above = rows[p].Select(r => r[0].Bottom * scale).Where(b => b < y - em).DefaultIfEmpty(0).Max();
                            double sung = owner.Row is null ? from - 0.2 * em : owner.Placed.Right - 0.2 * em, end = to + 0.1 * em;
                            held = [.. pages[p].Notes.Where(n => n.Bottom * scale < y && n.Top * scale > above).Select(n => (n.Left + n.Right) / 2 * scale)
                                .Where(c => c > sung && c < end).Order()];
                            if (held.Count > 0) to += DashEm * em;
                        }
                        double gap = (0.1 + halo) * em;
                        var pieces = Extender(from, to, shift, boxes.Where(r => y > r.Top - 0.2 * em && y < r.Bottom + 0.2 * em)
                            .Select(r => (r.Left - gap, r.Right + gap)), ShortestLine(pull, pen.Thickness, em));
                        if (held.Count > 0)
                        {
                            pieces = Dashes(pieces, held, em, DashEm / 2 * em);
                            y -= DashAboveLineEm * em;
                            pen = new Pen(ink, DashThicknessEm * em);
                        }
                        foreach (var (a, b) in pieces)
                        {
                            if (look is null) context.DrawLine(pen, new Point(a, y), new Point(b, y));
                            else segments.Add((pen, new Point(a, y), new Point(b, y)));
                        }
                    }
                    if (look is not null)
                    {
                        // Halos first (a halo never covers a neighbour's letters), then the lines, then the letters.
                        double width2 = 2 * halo * em;
                        var haloPen = new Pen(haloBrush, width2) { LineJoin = PenLineJoin.Round };
                        foreach (var syllable in placed[p].SelectMany(r => r)) context.DrawGeometry(null, haloPen, syllable.Bold);
                        foreach (var (pen, a, b) in segments)
                            context.DrawLine(new Pen(haloBrush, pen.Thickness + width2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, a, b);
                        foreach (var (pen, a, b) in segments) context.DrawLine(pen, a, b);
                        var numberFill = ScoreLook.Brush(ScoreLook.NumberFill);
                        var numberEdge = new Pen(ScoreLook.Brush(ScoreLook.NumberEdge), 0.04 * em) { LineJoin = PenLineJoin.Round };
                        foreach (var syllable in placed[p].SelectMany(r => r))
                        {
                            if (numbered.Contains(syllable.Bold) && syllable.Bold is GeometryGroup { Children: [var number, var rest] } group)
                            {
                                context.PushTransform(group.Transform);
                                if (numberEdge is not null) context.DrawGeometry(null, numberEdge, number);
                                context.DrawGeometry(numberFill, null, number);
                                context.DrawGeometry(ink, null, rest);
                                context.Pop();
                            }
                            else context.DrawGeometry(ink, null, syllable.Bold);
                        }
                    }
                }
                Save(visual, width, height, pngs[p]);
            }
            double? Round(double? gap) => gap is { } g ? Math.Round(g, 2) : null;
            double? smallest = inWord is null ? betweenWords : betweenWords is null ? inWord : Math.Min(inWord.Value, betweenWords.Value);
            return new LyricDrawing(drawnFace, size, texts.Count, Round(smallest), Round(inWord), Round(betweenWords), DescribePull(wordPull), Math.Round(largestMove, 2), problems)
            {
                Placed = drawnAt,
                HaloEm = look is null ? null : halo,
                SmallestGapBetweenHalosEm = look is null || smallest is null ? null : Math.Round(smallest.Value - 2 * halo, 3),
                Note = note,
            };
        });
    }

    /// <summary>Writes what was drawn as the PNG <paramref name="png"/>.</summary>
    internal static void Save(DrawingVisual visual, int width, int height, string png)
    {
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        if (!visual.ContentBounds.IsEmpty && Empty(bitmap))
            throw new ModelContextProtocol.McpException("The score's pictures came out empty: Windows draws nothing while this PC's desktop session is " +
                "disconnected (as after a remote desktop was closed). Sign in on the PC's screen, or connect to it by remote desktop, and draw again.");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        File.WriteAllBytes(png, output.ToArray());
    }

    /// <summary>Whether no pixel of <paramref name="bitmap"/> has any ink (measured 2026-12-21: so WPF renders while the
    /// desktop session is disconnected, and the drawn decks had blank slides).</summary>
    internal static bool Empty(BitmapSource bitmap)
    {
        var pixels = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4];
        new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, bitmap.PixelWidth * 4, 0);
        for (int i = 3; i < pixels.Length; i += 4) if (pixels[i] != 0) return false;
        return true;
    }

    private static double Baseline(Typeface face, double em) =>
        new FormattedText("\uAC00", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, em, Brushes.Black, 1.0).Baseline;

    private static readonly Regex VerseNumber = new(@"^(\d+\.\s*)(\S.*)$", RegexOptions.CultureInvariant);

    /// <summary>A syllable of a look with its baseline at 0: in the lyric face, or a verse number ("1. ") in the number face
    /// followed by the syllable (a group of the two). The number takes no more room than in Malgun Gothic regular, which
    /// MuseScore laid out: it ends where that one's ink ends (made smaller if its ink is wider), and the syllable starts
    /// where that one's would, so only the syllable can be wider (by the face's measured extra).</summary>
    internal static Geometry Shape(string text, Typeface lyricFace, Typeface numberFace, double em, out bool hasNumber)
    {
        hasNumber = false;
        FormattedText Text(string t, Typeface f) => new(t, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, f, em, Brushes.Black, 1.0);
        if (VerseNumber.Match(text) is not { Success: true } match)
        {
            var whole = Text(text, lyricFace);
            return whole.BuildGeometry(new Point(0, -whole.Baseline));
        }
        hasNumber = true;
        var regular = Text(match.Groups[1].Value, Regular);
        var room = regular.BuildGeometry(new Point(0, -regular.Baseline)).Bounds;
        var numberText = Text(match.Groups[1].Value, numberFace);
        var number = numberText.BuildGeometry(new Point(0, -numberText.Baseline));
        var ink = number.Bounds;
        double scale = ink.IsEmpty || room.IsEmpty ? 1 : Math.Min(1, room.Width / ink.Width);
        var fit = new TransformGroup();
        fit.Children.Add(new ScaleTransform(scale, scale));
        fit.Children.Add(new TranslateTransform(room.IsEmpty ? 0 : room.Right - ink.Right * scale, 0));
        number.Transform = fit;
        var rest = Text(match.Groups[2].Value, lyricFace);
        return new GeometryGroup
        {
            FillRule = FillRule.Nonzero,
            Children = [number, rest.BuildGeometry(new Point(regular.WidthIncludingTrailingWhitespace, -rest.Baseline))]
        };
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
    internal static T OnSta<T>(Func<T> work)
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
