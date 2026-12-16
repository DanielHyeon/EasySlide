using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;

namespace Axicultus.Mcp;

/// <summary>A font face of a look: the family as WPF names it and the OpenType weight (400 regular, 700 bold, 800 extra
/// bold, 900 black).</summary>
public sealed record LookFace(string Family, int Weight)
{
    internal Typeface Typeface => new(new FontFamily(Family), FontStyles.Normal, FontWeight.FromOpenTypeWeight(Weight), FontStretches.Normal);

    /// <summary>The font file of this very face, or null when this PC has none: no such family, or only another weight that
    /// WPF would thicken (simulated bold) or take instead.</summary>
    public string? File() => Typeface.TryGetGlyphTypeface(out var face) && face.StyleSimulations == StyleSimulations.None
        && face.Weight.ToOpenTypeWeight() == Weight && face.FamilyNames.Values.Any(n => string.Equals(n, Family, StringComparison.OrdinalIgnoreCase))
        ? face.FontUri.LocalPath : null;

    public override string ToString() => $"{Family} {Weight switch { 400 => "Regular", 500 => "Medium", 600 => "SemiBold", 700 => "Bold", 800 => "ExtraBold", 900 => "Black", _ => Weight.ToString(CultureInfo.InvariantCulture) }}";
}

/// <summary>A named look of a drawn score (a089, operator 2026-12-16: could the song fonts vary more, look at the hymn decks):
/// the faces and colours of the lyrics (with a halo around them), the title, the verse number, the chord symbols and the
/// credits. A look changes letters only: MuseScore lays the score out with the lyric style of plain whatever the look,
/// so notes, lines, slides and the places of the syllables are those of plain. Colours are "#RRGGBB"; a fill of two or
/// more colours is a gradient from top to bottom.</summary>
public sealed record ScoreLook(string Name, LookFace Lyrics, string LyricColor, double HaloEm, LookFace Title, string[] TitleFill, string? TitleEdge,
    LookFace Number, string[] NumberFill, string? NumberEdge, string Chords, string Credits)
{
    public bool IsPlain => Name == PlainName;

    public const string PlainName = "plain", RandomName = "random", Halo = "#FFFFFF";

    /// <summary>The faces of plain: the lyrics in Malgun Gothic Bold (drawn here), the title in Malgun Gothic as MuseScore
    /// draws it. A look's face this PC lacks falls back to these.</summary>
    public static readonly LookFace PlainLyrics = new(ScoreLyrics.Family, 700), PlainTitle = new(ScoreLyrics.Family, 400);

    /// <summary>Black lyrics and big verse numbers in Malgun Gothic Bold, everything else as MuseScore draws it.</summary>
    public static readonly ScoreLook Plain = new(PlainName, PlainLyrics, "#000000", 0, PlainTitle, ["#000000"], null, PlainLyrics, ["#000000"], null, "#000000", "#000000");

    /// <summary>After the church's hymn decks (hymns 115, 309 and 621 of the hymnal: their slide XML has the lyrics in HYGothic-Extra, the title
    /// and the verse number heavy serif letters in a red-brown to gold gradient with a dark edge; colours read from their
    /// pictures): lyrics HYGothic-Extra in navy with a white halo, title and verse number HYMyeongJo-Extra.</summary>
    public static readonly ScoreLook Hymn = new("hymn", new("HYGothic-Extra", 400), "#10224A", 0.035,
        new("HYMyeongJo-Extra", 400), ["#A93526", "#D1773A", "#F8D739"], "#540E08",
        new("HYMyeongJo-Extra", 400), ["#824E10", "#C3976A", "#E6BB9A"], "#540F0A", "#6B3A12", "#5A2E0E");

    /// <summary>Plain sans-serif: Pretendard ExtraBold lyrics, near black with a white halo; Pretendard Black title; the verse
    /// number and the chord symbols in one blue.</summary>
    public static readonly ScoreLook Modern = new("modern", new("Pretendard", 800), "#111111", 0.04,
        new("Pretendard", 900), ["#111111"], null, new("Pretendard", 900), ["#1D4ED8"], null, "#1D4ED8", "#4B5563");

    public static readonly IReadOnlyList<ScoreLook> All = [Plain, Hymn, Modern];

    /// <summary>The lyric faces measured as <see cref="ScoreLyrics"/> measured Malgun Gothic Bold: the most a Hangul syllable's
    /// ink (all 11172) is wider than Malgun Gothic regular's, which MuseScore lays out, in em (WPF, 2026-12-16: Malgun Gothic
    /// Bold 0.1079, HYGothic-Extra 0.1924, Pretendard ExtraBold 0.0576, rounded up). A face not listed is never used for lyrics.</summary>
    public static readonly IReadOnlyDictionary<LookFace, double> MeasuredExtraEm = new Dictionary<LookFace, double>
    {
        [PlainLyrics] = 0.108, [new("HYGothic-Extra", 400)] = 0.193, [new("Pretendard", 800)] = 0.058,
    };

    /// <summary>The space left between two neighbouring syllables' halos (em): less, and the deck's lyrics are drawn in
    /// Malgun Gothic Bold instead. MuseScore keeps the regular face's syllables <see cref="ScoreLyrics.GapEm"/> +
    /// <see cref="ScoreLyrics.BoldExtraEm"/> apart; a look's halo and measured extra must leave this much of it.</summary>
    public const double MinVisibleGapEm = 0.03;

    /// <summary>Setting scoreLook in Admin\Mcp\service-prep.json, or the argument look of score_deck_create for one song
    /// (it wins): plain, hymn, modern or random. Without either, or with random, one of the three is picked at random
    /// (operator 2026-12-16), never the previous random pick of <paramref name="memory"/>; From then says so and where it
    /// came from. An unknown name draws plain, with a warning.</summary>
    public static (ScoreLook Look, string From) Choose(DataRoot root, string? argument, List<string> warnings, Func<int, int> random, LookMemory memory)
    {
        string? name = string.IsNullOrWhiteSpace(argument) ? HomrReader.Setting(root, "scoreLook") : argument;
        string from = string.IsNullOrWhiteSpace(argument) ? name is null ? "default" : "setting scoreLook" : "argument look";
        if (name is null || string.Equals(name.Trim(), RandomName, StringComparison.OrdinalIgnoreCase)) return (memory.Pick(random), $"picked at random ({from})");
        var look = All.FirstOrDefault(l => string.Equals(l.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        if (look is not null) return (look, from);
        warnings.Add($"The look \"{name}\" ({from}) is not one of {string.Join(", ", All.Select(l => l.Name).Append(RandomName))}: the deck is drawn plain.");
        return (Plain, from + " (unknown name, drawn plain)");
    }

    /// <summary>The faces this PC has for the look: a face it lacks falls back to plain's for that role (the lyrics to Malgun
    /// Gothic Bold, the title to Malgun Gothic, the verse number to the lyrics' face), and Missing names it.</summary>
    internal LookPaint Resolve()
    {
        var missing = new List<string>();
        LookFace Have(LookFace face, LookFace fallback, string role)
        {
            if (face.File() is not null) return face;
            missing.Add($"{face} ({role}): not on this PC");
            return fallback;
        }
        var lyrics = Have(Lyrics, PlainLyrics, "lyrics");
        if (!MeasuredExtraEm.ContainsKey(lyrics))
        {
            missing.Add($"{lyrics} (lyrics): not measured for lyrics");
            lyrics = PlainLyrics;
        }
        var title = Have(Title, PlainTitle, "title");
        var number = Have(Number, lyrics, "verse number");
        return new LookPaint(this, lyrics, title, number, missing);
    }

    /// <summary>What the answer says of the look: each role's face and colours.</summary>
    internal static IReadOnlyList<string> Describe(ScoreLook look, LookFace lyrics, LookFace title, LookFace number)
    {
        static string Fill(string[] fill) => fill.Distinct().Count() == 1 ? fill[0] : $"gradient {string.Join(" to ", fill)} (top to bottom)";
        static string File(LookFace face) => face.File() is { } file ? $" ({Path.GetFileName(file)})" : "";
        const string Big = "big, left of the first line of each verse's first slide";
        if (look.IsPlain)
            return [$"lyrics: {lyrics}{File(lyrics)}, black", "title, credits, chord symbols: as MuseScore draws them (Malgun Gothic, black)",
                $"verse number: {PlainLyrics}{File(PlainLyrics)}, black, {Big}"];
        return
        [
            $"lyrics: {lyrics}{File(lyrics)}, {look.LyricColor}, white halo {look.HaloEm:0.000} em",
            $"title: {title}{File(title)}, {Fill(look.TitleFill)}{(look.TitleEdge is { } e ? $", edge {e}" : "")}, in the place MuseScore gave the title",
            $"verse number: {number}{File(number)}, {Fill(look.NumberFill)}{(look.NumberEdge is { } n ? $", edge {n}" : "")}, {Big}",
            $"chord symbols: Malgun Gothic as MuseScore places them, {look.Chords}",
            $"credits: Malgun Gothic as MuseScore places them, {look.Credits}",
        ];
    }

    // MuseScore draws the title, the credits and the chord symbols of a look in these near-white colours: they all but vanish
    // when the page is made transparent (alpha 1 to 3 of 255), and its SVG names each by its fill, to be drawn again here.
    internal const string TitleMarker = "#fefefe", CreditMarker = "#fdfdfd", ChordMarker = "#fcfcfc";

    /// <summary>The MuseScore style keys for the markers (score_style.mss of 4.6.5); with reset, black again.</summary>
    internal static IEnumerable<XElement> MarkerStyle(bool reset)
    {
        static XElement Color(string key, int value) => new(key, new XAttribute("r", value), new XAttribute("g", value), new XAttribute("b", value), new XAttribute("a", 255));
        yield return Color("titleColor", reset ? 0 : 254);
        foreach (string key in new[] { "subtitleColor", "composerColor", "lyricistColor" }) yield return Color(key, reset ? 0 : 253);
        foreach (string key in new[] { "chordSymbolAColor", "chordSymbolBColor" }) yield return Color(key, reset ? 0 : 252);
    }

    internal static Brush Brush(string[] fill)
    {
        var colors = fill.Select(c => (Color)ColorConverter.ConvertFromString(c)).ToArray();
        Brush brush = colors.Length == 1 ? new SolidColorBrush(colors[0])
            : new LinearGradientBrush(new GradientStopCollection(colors.Select((c, i) => new GradientStop(c, (double)i / (colors.Length - 1)))), 90);
        brush.Freeze();
        return brush;
    }

    internal static Brush Brush(string color) => Brush([color]);

    /// <summary>The title of the score as MuseScore draws it (the first frame's text of style title; the compact frame has
    /// the subtitle joined to it), or null.</summary>
    internal static string? TitleText(string mscz)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(mscz);
        var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".mscx", StringComparison.OrdinalIgnoreCase));
        if (entry is null) return null;
        using var stream = entry.Open();
        var title = XDocument.Load(stream).Descendants("VBox").FirstOrDefault()?.Elements("Text")
            .FirstOrDefault(t => (string?)t.Element("style") == "title")?.Element("text")?.Value;
        return string.IsNullOrWhiteSpace(title) ? null : Regex.Replace(title, @"\s+", " ").Trim();
    }

    /// <summary>Draws a page's title, credits and chord symbols again in the look (the page made transparent first, see
    /// <see cref="ScoreBackground.MakeTransparent"/>): the chord symbols and credits in their outlines as MuseScore drew
    /// them, in the look's colour; the title in the look's face and fill with its edge, as tall as MuseScore's title and in
    /// its place, narrowed when it would come nearer than 0.2 of its height to anything else drawn beside it. Returns what
    /// the answer says when the title was narrowed, else null.</summary>
    internal static string? Paint(string png, string svg, string? title, LookPaint paint)
    {
        var root = XDocument.Load(svg).Root ?? throw new InvalidDataException($"{svg} is empty.");
        double viewWidth = double.Parse(((string?)root.Attribute("viewBox") ?? "0 0 0 0").Split(' ', StringSplitOptions.RemoveEmptyEntries)[2], CultureInfo.InvariantCulture);
        var source = BitmapFrame.Create(new MemoryStream(System.IO.File.ReadAllBytes(png)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        int width = source.PixelWidth, height = source.PixelHeight;
        double scale = width / viewWidth;
        var marked = new List<(string Fill, Geometry Shape)>();
        var others = new List<Rect>();
        foreach (var element in root.Descendants())
        {
            string kind = (string?)element.Attribute("class") ?? "";
            if (kind.Length == 0) continue;
            string fill = ((string?)element.Attribute("fill") ?? "").ToLowerInvariant();
            if (kind is "Text" or "Harmony" && fill is TitleMarker or CreditMarker or ChordMarker && (string?)element.Attribute("d") is { Length: > 0 } d)
            {
                var shape = Geometry.Parse("F1 " + d).Clone(); // (parsed frozen)
                var transform = new TransformGroup();
                if (Regex.Match((string?)element.Attribute("transform") ?? "", @"^matrix\(([^)]*)\)$") is { Success: true } matrix
                    && matrix.Groups[1].Value.Split(',').Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray() is [var a, var b, var c, var e, var f, var g])
                    transform.Children.Add(new MatrixTransform(a, b, c, e, f, g));
                transform.Children.Add(new ScaleTransform(scale, scale));
                shape.Transform = transform;
                marked.Add((fill, shape));
            }
            else if (ScoreLyrics.Box(element) is { } box) others.Add(new Rect(box.X * scale, box.Y * scale, box.Width * scale, box.Height * scale));
        }
        if (marked.Count == 0) return null;

        string? note = null;
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawImage(source, new Rect(0, 0, width, height));
            var chords = Brush(paint.Look.Chords);
            var credits = Brush(paint.Look.Credits);
            foreach (var (fill, shape) in marked.Where(m => m.Fill != TitleMarker))
                context.DrawGeometry(fill == ChordMarker ? chords : credits, null, shape);
            var titles = marked.Where(m => m.Fill == TitleMarker).Select(m => m.Shape.Bounds).Where(b => !b.IsEmpty).ToList();
            if (title is not null && titles.Count > 0)
            {
                var box = titles.Aggregate(Rect.Union);
                var credit = marked.Where(m => m.Fill != TitleMarker).Select(m => m.Shape.Bounds);
                double drawnAt = DrawTitle(context, title, box, others.Concat(credit).ToList(), width, paint);
                if (drawnAt < 0.995)
                    note = $"The title is drawn in the look's face at {Math.Round(100 * drawnAt)}% of the height of MuseScore's title: as tall, it would " +
                        "come too near what is drawn beside it.";
            }
        }
        ScoreLyrics.Save(visual, width, height, png);
        return note;
    }

    // The title as tall as MuseScore's, made smaller when too wide; returns the height drawn over MuseScore's (1: as tall).
    private static double DrawTitle(DrawingContext context, string title, Rect box, List<Rect> others, int width, LookPaint paint)
    {
        var text = new FormattedText(title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, paint.Title.Typeface, 100, Brushes.Black, 1.0);
        var shape = text.BuildGeometry(new Point(0, 0));
        var ink = shape.Bounds;
        if (ink.IsEmpty) return 1;
        // As tall as MuseScore's title; no wider than the room beside it on its band, kept 0.2 of its height clear.
        double size = box.Height / ink.Height, gap = 0.2 * box.Height, centre = (box.Left + box.Right) / 2;
        double tall = size;
        double left = others.Where(o => o.Bottom > box.Top && o.Top < box.Bottom && o.Right <= centre).Select(o => o.Right + gap).DefaultIfEmpty(gap).Max();
        double right = others.Where(o => o.Bottom > box.Top && o.Top < box.Bottom && o.Left >= centre).Select(o => o.Left - gap).DefaultIfEmpty(width - gap).Min();
        double room = Math.Max(box.Width, 2 * Math.Min(centre - left, right - centre));
        if (ink.Width * size > room) size = room / ink.Width;
        var transform = new TransformGroup();
        transform.Children.Add(new TranslateTransform(-(ink.Left + ink.Right) / 2, -(ink.Top + ink.Bottom) / 2));
        transform.Children.Add(new ScaleTransform(size, size));
        transform.Children.Add(new TranslateTransform(centre, (box.Top + box.Bottom) / 2));
        shape.Transform = transform;
        // The edge: a pen twice as wide under the fill, so as much of it shows outside the letters.
        if (paint.Look.TitleEdge is { } edge)
            context.DrawGeometry(null, new Pen(Brush(edge), 0.06 * box.Height) { LineJoin = PenLineJoin.Round }, shape);
        context.DrawGeometry(Brush(paint.Look.TitleFill), null, shape);
        return size / tall;
    }

    /// <summary>Draws the big verse numbers on the pages (rewritten) of their slides, in the room MuseScore left before the
    /// slide's first line (<see cref="ScoreDeck.NumberRoomSpaces"/>): as tall as that line's staff (in the hymn decks the
    /// number is 1.25 staff heights with its edge, about one without), its foot on the line's first row of syllables (as
    /// there, where it stands in the row of lyrics), centred in the room and made smaller should it be wider than 0.8 of it.
    /// In the look's verse-number face, fill and edge; without a look in plain's Malgun Gothic Bold, black.</summary>
    internal static void DrawNumbers(IReadOnlyList<string> pngs, IReadOnlyList<string> svgs, IReadOnlyList<VerseNumber> numbers, LookPaint? paint)
    {
        var face = paint?.Number.Typeface ?? ScoreLyrics.Bold;
        var fill = paint is null ? Brushes.Black : Brush(paint.Look.NumberFill);
        string? edge = paint?.Look.NumberEdge;
        foreach (var page in numbers.GroupBy(n => n.Slide - 1).Where(g => g.Key >= 0 && g.Key < pngs.Count && g.Key < svgs.Count))
        {
            var root = XDocument.Load(svgs[page.Key]).Root ?? throw new InvalidDataException($"{svgs[page.Key]} is empty.");
            double[] view = ((string?)root.Attribute("viewBox") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            string millimetres = (string?)root.Attribute("width") ?? "";
            if (view.Length != 4 || !millimetres.EndsWith("mm", StringComparison.Ordinal)) continue;
            double unitsPerMillimetre = view[2] / double.Parse(millimetres[..^2], CultureInfo.InvariantCulture);
            Rect[] Boxes(string kind) => root.Descendants().Where(e => (string?)e.Attribute("class") == kind).Select(ScoreLyrics.Box).OfType<Rect>().ToArray();
            var lines = Boxes("StaffLines").OrderBy(b => b.Top).Take(5).ToList();
            if (lines.Count == 0) continue;
            double staffLeft = lines.Min(b => b.Left), staffTop = lines.Min(b => b.Top), staffBottom = lines.Max(b => b.Bottom), staff = staffBottom - staffTop;
            double roomLeft = Math.Max(0, staffLeft - ScoreDeck.NumberRoomSpaces * ScoreLyrics.MillimetersPerTenth * 10 * unitsPerMillimetre);
            // The line's first row of syllables: those below its staff, nearest it.
            var below = Boxes("Lyrics").Where(b => b.Top > staffBottom - staff / 2 && b.Top < staffBottom + 3 * staff).ToList();
            double? foot = below.Count == 0 ? null : below.Where(b => b.Top < below.Min(c => c.Top) + staff / 2).Max(b => b.Bottom);

            var source = BitmapFrame.Create(new MemoryStream(System.IO.File.ReadAllBytes(pngs[page.Key])), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            int width = source.PixelWidth, height = source.PixelHeight;
            double scale = width / view[2];
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                context.DrawImage(source, new Rect(0, 0, width, height));
                foreach (var number in page)
                {
                    var text = new FormattedText(number.Number, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, 100, Brushes.Black, 1.0);
                    var shape = text.BuildGeometry(new Point(0, 0));
                    var ink = shape.Bounds;
                    if (ink.IsEmpty) continue;
                    double room = (staffLeft - roomLeft) * scale, size = Math.Min(staff * scale / ink.Height, 0.8 * room / ink.Width);
                    // Without syllables below the staff, centred on the staff.
                    double bottom = foot is { } f ? f * scale : (staffTop + staffBottom) / 2 * scale + ink.Height * size / 2;
                    var transform = new TransformGroup();
                    transform.Children.Add(new TranslateTransform(-(ink.Left + ink.Right) / 2, -ink.Bottom));
                    transform.Children.Add(new ScaleTransform(size, size));
                    transform.Children.Add(new TranslateTransform((roomLeft + staffLeft) / 2 * scale, bottom));
                    shape.Transform = transform;
                    // The edge as the title's: a pen twice as wide under the fill.
                    if (edge is not null)
                        context.DrawGeometry(null, new Pen(Brush(edge), 0.06 * ink.Height * size) { LineJoin = PenLineJoin.Round }, shape);
                    context.DrawGeometry(fill, null, shape);
                }
            }
            ScoreLyrics.Save(visual, width, height, pngs[page.Key]);
        }
    }
}

/// <summary>The previous random pick of a look, so that the next one differs (a service's songs one after another do not
/// come out in the same look). The server keeps one for its life (a singleton service: the MCP SDK makes a ScoreTools for
/// each call); a ScoreTools made without one has its own. A look named outright does not touch it.</summary>
public sealed class LookMemory
{
    private readonly Lock _gate = new();
    private string? _previous;

    /// <summary>One of <see cref="ScoreLook.All"/> but the previous pick, by <paramref name="random"/> (a number from 0 up
    /// to, not including, its argument).</summary>
    internal ScoreLook Pick(Func<int, int> random)
    {
        lock (_gate)
        {
            var choices = ScoreLook.All.Where(l => l.Name != _previous).ToList();
            var look = choices[((random(choices.Count) % choices.Count) + choices.Count) % choices.Count];
            _previous = look.Name;
            return look;
        }
    }
}

/// <summary>A look with the faces this PC has (see <see cref="ScoreLook.Resolve"/>).</summary>
internal sealed record LookPaint(ScoreLook Look, LookFace Lyrics, LookFace Title, LookFace Number, IReadOnlyList<string> Missing)
{
    public double MaxExtraEm => ScoreLook.MeasuredExtraEm[Lyrics];
}

/// <summary>The look a deck was drawn in: its name, where it came from (default, setting scoreLook, argument look), each
/// role's face and colours, the faces of the look this PC lacks (drawn in plain's face instead) and a note when the
/// lyrics could not be drawn in the look's face.</summary>
public sealed record LookUsed(string Name, string From, IReadOnlyList<string> Faces, IReadOnlyList<string>? MissingFaces, string? Note);
