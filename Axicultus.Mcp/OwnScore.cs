using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;

namespace Axicultus.Mcp;

/// <summary>What <see cref="OwnScore.Draw"/> made: an SVG and a PNG per slide (named as MuseScore's, so the code that draws
/// the bold lyrics, the looks and the verse numbers reads them as it reads MuseScore's), the title's points, the lines
/// wider than the staff, the slides too tall, and the marks of the MusicXML it does not draw.</summary>
internal sealed record OwnPages(string[] Svgs, string[] Pngs, int? TitleSize, IReadOnlyList<int> TooWide, IReadOnlyList<int> TooTall, IReadOnlyList<string> NotDrawn)
{
    /// <summary>How loosely each line is spaced: the width a quarter note takes at least, in tenths (a note head is 12).</summary>
    public IReadOnlyList<double> Spacing { get; init; } = [];
    public string? Title { get; init; }
}

/// <summary>The projection pages drawn without MuseScore, one melody line with lyrics and chord symbols, from
/// the plan of <see cref="ScoreLayout"/>, fitted by itself (<see cref="Fit"/>) or given (<see cref="Draw"/>). Used with setting
/// scoreEngine axicultus (<see cref="ScoreDeck.OwnEngine"/>). Written from the usual engraving rules and the
/// SMuFL font Bravura (OFL); no code of MuseScore (GPL) is used.</summary>
/// <remarks>
/// Lengths are tenths of the projection page (727 x 409, 10 to a staff space). Every syllable is centred under its note's
/// head. A line fills the staff: each note takes a width that grows with its length, times one factor for the line, but
/// never less than its signs, its syllable and its chord symbol need; the factor is found by halving.
/// shortcut: one voice, treble clef, no chords, grace notes, articulations or hyphens: <see cref="Fit"/> refuses what it
/// would leave out or draw wrong, and MuseScore draws that score; add them when songs often need them.
/// Dynamics and hairpins are drawn above the staff, where no words are, also when the score has them under it.
/// </remarks>
internal static class OwnScore
{
    private const double PageWidth = 727, PageHeight = 409, Left = 30, Right = 697, StaffWidth = Right - Left;
    private const double StaffLine = 1.1, Stem = 1.1, Ledger = 1.6, Bar = 1.8, Beam = 5, BeamStep = 7.5, Head = 11.8;
    private const double ChordEm = 18, TenthsPerTextPoint = 25.4 / 72 / ScoreLyrics.MillimetersPerTenth;
    private const string CommonTime = "\uE08A", CutTime = "\uE08B";
    private const int PixelWidth = 2267, PixelHeight = 1275;

    /// <summary>How much wider a note twice as long is.</summary>
    private const double LengthGrowth = 1.25;

    /// <summary>The least width of a quarter note (tenths) in a line that can be split instead: narrower, the notes and the
    /// words crowd. The narrowest line MuseScore kept whole in the eight songs of the trial has 35.</summary>
    private const double MinSpacing = 34;
    /// <summary>A last line that takes less than this part of the page at <see cref="MinSpacing"/> is drawn at ShortSpacing,
    /// about that of the other lines, and its staff ends with it.</summary>
    private const double ShortLine = 0.4, ShortSpacing = 70;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Lazy<GlyphTypeface> Music = new(() => new(new Uri(Path.Combine(AppContext.BaseDirectory, "Bravura.otf"))));
    private static readonly Typeface TextFace = new(ScoreLyrics.Family);
    private static readonly string[] Types = ["whole", "half", "quarter", "eighth", "16th", "32nd"];

    /// <summary>One drawn thing: an outline (Fill) or a straight line, its kind as MuseScore's SVG names it.</summary>
    private sealed record Shape(string Kind, Geometry? Fill, Point A = default, Point B = default, double Thickness = 0)
    {
        public Rect Box => Fill?.Bounds ?? new Rect(new Point(Math.Min(A.X, B.X) - Thickness / 2, Math.Min(A.Y, B.Y) - Thickness / 2),
            new Point(Math.Max(A.X, B.X) + Thickness / 2, Math.Max(A.Y, B.Y) + Thickness / 2));
    }

    /// <summary>A note or rest. Pos counts lines and spaces up from the bottom line (0), so the middle line is 4.</summary>
    private sealed class Note
    {
        public double At, Length;
        public bool? Fermata; // true above the staff, false under it
        public bool Rest, Up, TieStart, TieStop, Extend, StartsWord, TupletStart, TupletStop;
        public int Pos, Dots, Level, SlurStarts, SlurStops, TupletNumber;
        public int? Sign;
        public string? Lyric;
        public List<string> Loud = [];   // dynamics (mf) and words (cresc.) at the note
        public string? Wedge;            // the hairpin that starts at it
        public bool WedgeStop;
        public string[] Beams = [];
        public double X, StemEnd;
        public double HeadWidth => Level == 0 ? 16.9 : Head;
        public double Centre => X + (Rest ? 5 : HeadWidth / 2);
        public double Y => 40 - Pos * 5;
        public double StemX => Up ? X + Head - Stem / 2 : X + Stem / 2;
    }

    /// <summary>A place in a bar where a note starts or a chord symbol stands.</summary>
    private sealed class Column
    {
        public double At, X, Room;
        /// <summary>How much of the line's free width it takes (<see cref="LengthGrowth"/>).</summary>
        public double Weight;
        public Note? Note;
        public string? Chord;
        public double ToLeft => Note is { Rest: false } n ? (n.Sign is null ? 0 : 12) + (n.Pos is < -1 or > 9 ? 4 : 0) : 0;
        public double ToRight => Note switch
        {
            null => 0,
            { Rest: true } r => 10 + r.Dots * 5,
            { } n => n.HeadWidth + (n.Dots > 0 ? 3 + n.Dots * 6 : 0) + (n.Level >= 3 && n.Beams.Length == 0 && n.Up ? 9 : 0) + (n.Pos is < -1 or > 9 ? 4 : 0)
        };
        /// <summary>The place in time: a whole-bar rest is moved to the middle of its bar, its chord symbol is not.</summary>
        public double Centre => X + Half;
        /// <summary>From X to the centre.</summary>
        public double Half => Note is { Rest: true } ? 5 : (Note?.HeadWidth ?? Head) / 2;
    }

    private sealed class Measure
    {
        public int? Key;
        public (string Beats, string Type)? Time;
        public string End = "regular";
        public List<Column> Columns = [];
        public double EndX, SignsX;
    }

    private sealed class Line
    {
        public required int Index;
        public int Slide, Key;
        /// <summary>The length of the staff: shorter than the page for a short last line.</summary>
        public double Width = StaffWidth;
        public bool Last;
        public bool TieIn, SlurIn, ExtendIn;
        public string? WedgeIn;
        /// <summary>The key and time signature the next line starts with, when they change there: shown at this line's end too.</summary>
        public int? NextKey;
        public (string, string)? NextTime;
        public double EndSigns => NextKey is null && NextTime is null ? 0 : 6 + SignsWidth(NextKey ?? 0, NextTime);
        public List<Measure> Bars = [];
        public List<Shape> Shapes = [];
        public bool TooWide, WordGapGivenUp;
        /// <summary>The factor the line was spaced with (0: every note as near the next as it can be).</summary>
        public double Factor;
        public double Top => Shapes.Min(s => s.Box.Top);
        public double Bottom => Shapes.Max(s => s.Box.Bottom);
    }

    /// <summary>Draws the score as planned into folder. numbered: room for the big verse number before each pass's first
    /// syllable (<see cref="ScoreDeck.NumberRooms"/>). With a look the title, credits and chord symbols are left out of the
    /// PNG and marked in the SVG for <see cref="ScoreLook.Paint"/>. The lyrics are only in the SVG (in the regular face) for
    /// <see cref="ScoreLyrics.Draw"/>.</summary>
    public static OwnPages Draw(UnfoldedScore unfolded, MusicXmlScore drawn, SlidePlan plan, int lyricSize, bool numbered, int wordGap, bool look, string folder) =>
        ScoreLyrics.OnSta(() => Write(LayOut(unfolded, drawn, plan, lyricSize, numbered, wordGap, plan.LineStarts.ToHashSet()), look, folder));

    /// <summary>Plans the lines and slides without MuseScore and draws them. The plan is <see cref="ScoreLayout.Plan"/>'s;
    /// it is laid out, measured, and only what does not fit is changed, as <see cref="ScoreDeck.FitAsync"/> does: a line
    /// wider than the staff, or crowded (<see cref="MinSpacing"/>), is split where no word is cut; of a slide too tall for
    /// its two lines the second starts the next slide; only where neither can be done is the lyric size lowered, a point at
    /// a time down to minSize, and the plan made anew at that size. Below minSize nothing is drawn and the refusal names the
    /// line. A line that cannot be split may be crowded; as the last thing before a smaller size it gives up the room
    /// between words (wordGap), and is named. A score with anything this engine does not draw is refused
    /// (NotSupportedException naming it): no page ever lacks a mark of the score without a word.</summary>
    public static (SlidePlan Plan, OwnPages Pages, int Size, List<string> Warnings) Fit(UnfoldedScore unfolded, MusicXmlScore drawn, int lyricSize, int minSize,
        bool numbered, int wordGap, bool look, string folder) => ScoreLyrics.OnSta(() =>
    {
        var lowered = new List<string>();
        for (int size = lyricSize; ; size--)
        {
            var pieces = new Dictionary<Spot, int>();
            var newSlide = new HashSet<Spot>();
            var tight = new HashSet<Spot>();
            var splitFrom = new Dictionary<Spot, (string Named, Spot? End)>();
            SlidePlan Plan() => ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts, size, fixes: new PlanFixes(pieces, newSlide), numbered: numbered);
            (string Problem, string Remedy)? stuck = null;
            // Each round splits a line, moves one to a new slide or lets a line be crowded, so the rounds end.
            while (stuck is null)
            {
                var plan = Plan();
                var laid = LayOut(unfolded, drawn, plan, size, numbered, wordGap, tight);
                if (laid.NotDrawn.Count > 0) throw new NotSupportedException($"it does not draw {string.Join(", ", laid.NotDrawn)}");
                if (laid.Lines.Count != plan.Lines.Count)
                    throw new NotSupportedException($"the plan has {plan.Lines.Count} lines and the drawn copy {laid.Lines.Count} (a score that starts with a pass without notes)");
                string Where(int l) => $"slide {plan.Lines[l].Slide}, {ScoreDeck.Named(plan, l, unfolded.FoldedBars)}";
                var wide = laid.Lines.Where(l => l.TooWide).Select(l => l.Index - 1).ToList();
                foreach (int l in wide)
                {
                    var start = plan.Lines[l].Start;
                    // A piece of a line split before is split again from where that line starts.
                    var key = splitFrom.Keys.FirstOrDefault(k => ScoreDeck.Compare(k, start) <= 0 && (splitFrom[k].End is not { } end || ScoreDeck.Compare(start, end) < 0), start);
                    int before = pieces.GetValueOrDefault(key, 1);
                    pieces[key] = before + 1;
                    if (!Plan().Unsplit.Contains(key))
                    {
                        splitFrom.TryAdd(key, (ScoreDeck.Named(plan, l, unfolded.FoldedBars), l + 1 < plan.Lines.Count ? plan.Lines[l + 1].Start : null));
                        continue;
                    }
                    if (before > 1) pieces[key] = before; else pieces.Remove(key);
                    if (tight.Add(start)) continue;
                    stuck ??= ($"the line on {Where(l)} is wider than the staff, and it has no word boundary left to split at", ScoreDeck.WideRemedy);
                }
                if (wide.Count > 0) continue; // a line too wide has no places yet to tell its slide's height from
                foreach (var slide in laid.Slides.Where(s => s.TooTall))
                {
                    var lines = Enumerable.Range(0, plan.Lines.Count).Where(l => plan.Lines[l].Slide == slide.Number).ToList();
                    if (lines.Count > 1) newSlide.Add(plan.Lines[lines[1]].Start);
                    else stuck ??= ($"{Where(lines[0])} is taller than a slide, even as the slide's only line", ScoreDeck.TallRemedy);
                }
                if (stuck is not null || laid.Slides.Any(s => s.TooTall)) continue;

                var root = unfolded.Document.Root!;
                var warnings = new List<string>();
                if (laid.TitleSize < ScoreDeck.TitlePoints)
                    warnings.Add($"The song's title is drawn at {laid.TitleSize} points, not {ScoreDeck.TitlePoints}: larger, it would touch the credits or slide 1 would not hold its lines.");
                warnings.AddRange(ScoreDeck.Changes(plan, splitFrom, newSlide, unfolded.FoldedBars,
                    laid.TitleSize is not null || root.Element("identification")?.Element("creator") is not null, size, lyricSize, minSize, lowered, "Axicultus"));
                foreach (int l in laid.Lines.Where(l => l.WordGapGivenUp).Select(l => l.Index - 1))
                    warnings.Add($"Between words on {Where(l)} the space is under scoreWordGap {wordGap}: the line cannot be split and does not fit with that room.");
                return (plan, Write(laid, look, folder), size, warnings);
            }
            if (size <= minSize)
                throw new ModelContextProtocol.McpException($"At lyric size {size}{(size < lyricSize ? $" (lowered from scoreLyricSize {lyricSize}: {string.Join("; ", lowered)})" : "")}, " +
                    $"{stuck.Value.Problem}; scoreLyricSizeMin is {minSize}. What the caller can do: {stuck.Value.Remedy} Nothing was made.");
            lowered.Add($"at size {size}, {stuck.Value.Problem}");
        }
    });

    /// <summary>A plan laid out but not drawn: its lines, each slide's title and credits and where its staves stand.</summary>
    private sealed record Laid(List<Line> Lines, List<(int Number, List<Line> Lines, List<Shape> Head, double[] Tops, bool TooTall)> Slides, string? Title, int? TitleSize, IReadOnlyCollection<string> NotDrawn);

    // tight: the lines (by their starts) that may be crowded.
    private static Laid LayOut(UnfoldedScore unfolded, MusicXmlScore drawn, SlidePlan plan, int lyricSize, bool numbered, int wordGap, IReadOnlySet<Spot> tight)
    {
        var notDrawn = new SortedSet<string>();
        var lines = Read(ScoreDeck.ProjectionCopy(unfolded.Document, plan, lyricSize), notDrawn);
        var rooms = numbered ? ScoreDeck.NumberRooms(unfolded, plan, drawn.Measures) : [];
        // Where words start is taken from the score before its copy: the copy writes Hangul syllables as single.
        var syllables = ScoreLyrics.Texts(drawn);
        int syllable = 0;
        foreach (var column in lines.SelectMany(l => l.Bars).SelectMany(b => b.Columns).Where(c => c.Note?.Lyric is not null))
        {
            column.Note!.StartsWord = syllables[syllable].StartsWord;
            column.Room = rooms.GetValueOrDefault(syllable++) * 10;
        }
        double em = lyricSize * ScoreLyrics.TenthsPerPoint;
        for (int i = 0; i < lines.Count; i++)
        {
            Space(lines[i], em, wordGap / 100.0, i < plan.Lines.Count && tight.Contains(plan.Lines[i].Start));
            Engrave(lines[i], em);
        }
        var root = unfolded.Document.Root!;
        string? title = (root.Element("work")?.Element("work-title") ?? root.Element("movement-title"))?.Value.Trim();
        var credits = root.Elements("identification").Elements("creator").Select(c => ((string?)c.Attribute("type") ?? "", c.Value.Trim())).ToList();
        int? titleSize = null;
        var slides = new List<(int, List<Line>, List<Shape>, double[], bool)>();
        foreach (var slide in lines.GroupBy(l => l.Slide))
        {
            var onSlide = slide.ToList();
            var head = new List<Shape>();
            double[]? tops;
            if (slide.Key == 1 && (!string.IsNullOrEmpty(title) || credits.Count > 0))
                for (int size = ScoreDeck.TitlePoints; ; size = Math.Max(ScoreDeck.MuseScoreTitlePoints, size - ScoreDeck.TitleStep))
                {
                    head = Title(title, credits, size);
                    tops = Place(onSlide, head);
                    titleSize = size;
                    var texts = head.Where(h => h.Kind == "Text").Select(h => Rect.Inflate(h.Box, 8, 2)).ToList();
                    bool beside = head.Any(h => h.Kind == "Title" && (h.Box.Width > StaffWidth || texts.Any(t => t.IntersectsWith(h.Box))));
                    if (size == ScoreDeck.MuseScoreTitlePoints && beside) notDrawn.Add("a title too long to stand beside the credits");
                    if ((tops is not null && !beside) || size == ScoreDeck.MuseScoreTitlePoints) break;
                }
            else tops = Place(onSlide, head);
            slides.Add((slide.Key, onSlide, head, tops ?? [.. onSlide.Select((_, i) => FirstTop + i * NextTop)], tops is null));
        }
        return new Laid(lines, slides, title, string.IsNullOrEmpty(title) ? null : titleSize, notDrawn);
    }

    private static OwnPages Write(Laid laid, bool look, string folder)
    {
        Directory.CreateDirectory(folder);
        var svgs = new List<string>();
        var pngs = new List<string>();
        foreach (var (number, lines, head, tops, _) in laid.Slides)
        {
            var shapes = head.Select(s => (s, 0.0)).Concat(lines.SelectMany((l, i) => l.Shapes.Select(s => (s, tops[i])))).ToList();
            string name = Path.Combine(folder, $"slide-{number}");
            Svg(shapes, name + ".svg", look);
            Png(shapes, name + ".png", look);
            svgs.Add(name + ".svg");
            pngs.Add(name + ".png");
        }
        return new OwnPages([.. svgs], [.. pngs], laid.TitleSize, [.. laid.Lines.Where(l => l.TooWide).Select(l => l.Index)],
            [.. laid.Slides.Where(s => s.TooTall).Select(s => s.Number)], [.. laid.NotDrawn]) { Spacing = [.. laid.Lines.Select(l => l.Factor)], Title = laid.Title };
    }

    // ---- The drawn copy of the score read into lines.

    private static List<Line> Read(XDocument copy, SortedSet<string> notDrawn)
    {
        var root = copy.Root!;
        var measures = root.Elements("part").First().Elements("measure").ToList();
        BeamAll(copy, measures);
        foreach (string kind in new[] { "backup", "forward", "grace", "cue", "chord", "staves", "unpitched", "measure-style", "staff-details", "key-step", "frame", "degree" })
            if (measures.Descendants(kind).Any()) throw new NotSupportedException($"it does not draw <{kind}>");
        foreach (var clef in measures.Descendants("clef"))
            if (clef.Element("sign")?.Value != "G" || clef.Element("clef-octave-change") is not null) throw new NotSupportedException("it draws no clef but the treble clef");
        foreach (var mark in measures.Elements("direction").Elements("direction-type").Elements().Where(d => Loudness(d) is null).Concat(
                     measures.Elements("note").Elements("notations").Elements().Where(n => n.Name.LocalName is not ("tied" or "slur" or "tuplet" or "fermata")
                         || (n.Name.LocalName == "fermata" && n.Value.Trim() is not ("" or "normal")))).Concat(measures.Elements("barline").Elements("fermata")))
            notDrawn.Add($"<{mark.Name.LocalName}>");
        if (measures.Elements("note").Any(n => (string?)n.Attribute("print-object") == "no")) notDrawn.Add("a hidden note or rest");
        foreach (var sung in measures.Elements("note").Select(n => n.Elements("lyric").Where(l => l.Elements("text").Any(t => t.Value.Length > 0)).ToList()))
        {
            if (sung.Count > 1) notDrawn.Add("two lyric lines under one note");
            // (The copy writes Hangul syllables as single: those have no hyphens.)
            if (sung.Any(l => l.Element("syllabic")?.Value.Trim() is "begin" or "middle")) notDrawn.Add("the hyphens of a word");
        }
        if (root.Element("work")?.Element("work-title") is { } work && root.Element("movement-title") is { } movement && movement.Value.Trim() != work.Value.Trim())
            notDrawn.Add("a title with a subtitle");

        var lines = new List<Line>();
        int key = 0, divisions = 1, slide = 1;
        bool tieIn = false, extendIn = false, inTuplet = false;
        int slurs = 0;
        string? wedge = null;
        var loud = new List<string>();
        Note? last = null;
        foreach (var element in measures)
        {
            var print = element.Element("print");
            if (lines.Count == 0 || print is not null)
            {
                if (lines.Count > 0 && (string?)print!.Attribute("new-page") == "yes") slide++;
                lines.Add(new Line { Index = lines.Count + 1, Slide = slide, Key = key, TieIn = tieIn, SlurIn = slurs > 0, ExtendIn = extendIn, WedgeIn = wedge });
            }
            var bar = new Measure();
            var signs = KeySigns(key);
            var held = new Dictionary<int, int>();
            var chords = new List<(double At, string Text)>();
            var notes = new List<Note>();
            double at = 0;
            foreach (var e in element.Elements())
                switch (e.Name.LocalName)
                {
                    case "attributes":
                        if (int.TryParse(e.Element("divisions")?.Value, out int d)) divisions = d;
                        if (int.TryParse(e.Element("key")?.Element("fifths")?.Value, out int fifths))
                        {
                            signs = KeySigns(fifths);
                            if (fifths == 0 && key != 0) notDrawn.Add("the naturals of a key change to no sharps or flats");
                            if (lines[^1].Bars.Count == 0)
                            {
                                lines[^1].Key = fifths;
                                if (lines.Count > 1 && fifths != key) (lines[^2].NextKey, lines[^2].Bars[^1].End) = (fifths, "light-light");
                            }
                            else if (fifths != key) bar.Key = fifths;
                            key = fifths;
                        }
                        if (e.Element("time") is { } time)
                        {
                            bar.Time = (string?)time.Attribute("symbol") switch
                            {
                                "common" => (CommonTime, ""), "cut" => (CutTime, ""),
                                _ => (time.Element("beats")?.Value.Trim() ?? "", time.Element("beat-type")?.Value.Trim() ?? "")
                            };
                            if (bar.Time.Value.Beats is not (CommonTime or CutTime)
                                && new[] { bar.Time.Value.Beats, bar.Time.Value.Type }.Any(n => n.Length == 0 || !n.All(char.IsAsciiDigit)))
                                throw new NotSupportedException("it does not draw this time signature");
                            if (lines.Count > 1 && lines[^1].Bars.Count == 0) lines[^2].NextTime = bar.Time;
                        }
                        break;
                    case "harmony":
                        chords.Add((at + (double.TryParse(e.Element("offset")?.Value, NumberStyles.Float, Invariant, out double offset) ? offset / divisions : 0), Chord(e, notDrawn)));
                        break;
                    case "direction":
                        foreach (string mark in e.Elements("direction-type").Elements().Select(Loudness).OfType<string>())
                            if (mark != "stop") loud.Add(mark);
                            else if (wedge is not null && last is not null) (wedge, last.WedgeStop) = (null, true);
                        break;
                    case "barline" when (string?)e.Attribute("location") is null or "right":
                        bar.End = e.Element("bar-style")?.Value ?? bar.End;
                        break;
                    case "note":
                        var note = ReadNote(e, at, divisions, tieIn, signs, held);
                        if (note is { Rest: false, Sign: null } && e.Element("accidental") is not null) notDrawn.Add("a courtesy accidental in brackets or of an unknown kind");
                        inTuplet |= note.TupletStart;
                        if (note.TupletNumber > 0 && !inTuplet) notDrawn.Add("a tuplet without <tuplet>");
                        inTuplet &= !note.TupletStop;
                        notes.Add(note);
                        // (a hairpin whose end is not sung, after a jump, is not drawn)
                        note.Wedge = loud.Find(l => l is "<" or ">") is { } opens && Stops(e) ? opens : null;
                        note.Loud = [.. loud.Where(l => l is not ("<" or ">"))];
                        loud.Clear();
                        wedge = note.Wedge ?? wedge;
                        last = note;
                        at += note.Length;
                        tieIn = note.TieStart;
                        slurs = Math.Max(0, slurs + note.SlurStarts - note.SlurStops);
                        extendIn = !note.Rest && (note.Lyric is null ? extendIn : note.Extend);
                        break;
                }
            foreach (double place in notes.Select(n => n.At).Concat(chords.Select(c => c.At)).Select(p => Math.Round(p, 6)).Distinct().Order())
                bar.Columns.Add(new Column
                {
                    At = place,
                    Note = notes.FirstOrDefault(n => Math.Abs(n.At - place) < 1e-5),
                    Chord = string.Join(" ", chords.Where(c => Math.Abs(c.At - place) < 1e-5).Select(c => c.Text)) is { Length: > 0 } text ? text : null
                });
            // Chord symbols over one note or rest share the width its length gives it.
            for (int i = 0; i < bar.Columns.Count;)
            {
                int j = i + 1;
                while (j < bar.Columns.Count && bar.Columns[j].Note is null) j++;
                double from = bar.Columns[i].At, length = (j < bar.Columns.Count ? bar.Columns[j].At : at) - from;
                double weight = Math.Pow(LengthGrowth, Math.Log2(Math.Max(length, 1.0 / 16)));
                for (int k = i; k < j; k++) bar.Columns[k].Weight = length <= 0 ? weight : weight * ((k + 1 < j ? bar.Columns[k + 1].At : from + length) - bar.Columns[k].At) / length;
                i = j;
            }
            lines[^1].Bars.Add(bar);
        }
        lines[^1].Last = true;
        return lines;
    }

    // A dynamic, "cresc." or "dim.", a hairpin ("<", ">") or its end ("stop"); null for what this engine does not draw.
    private static string? Loudness(XElement type) => type.Name.LocalName switch
    {
        "dynamics" when type.Elements().All(d => d.Name.LocalName.All("pmfrszn".Contains)) => string.Concat(type.Elements().Select(d => d.Name.LocalName)),
        "words" when type.Value.Trim().ToLowerInvariant() is "cresc." or "decresc." or "dim." => type.Value.Trim(),
        "wedge" => (string?)type.Attribute("type") switch { "crescendo" => "<", "diminuendo" => ">", "stop" => "stop", _ => null },
        _ => null
    };

    // Whether the hairpin that starts before a note ends before another starts.
    private static bool Stops(XElement note) => note.ElementsAfterSelf().Concat(note.Parent!.ElementsAfterSelf("measure").Elements())
        .Where(e => e.Name.LocalName == "direction").Elements("direction-type").Elements("wedge").Select(w => (string?)w.Attribute("type")).FirstOrDefault() == "stop";

    // A score without any <beam> is beamed by the plain rule, as the bars ProjectionCopy splits are.
    private static void BeamAll(XDocument copy, List<XElement> measures)
    {
        if (copy.Descendants("beam").Any()) return;
        var divisions = new int[measures.Count];
        var times = new (int, int)[measures.Count];
        int d = 0;
        var time = (4, 4);
        for (int i = 0; i < measures.Count; i++)
        {
            (divisions[i], times[i]) = (d, time);
            if (int.TryParse(measures[i].Elements("attributes").Elements("divisions").LastOrDefault()?.Value, out int n)) d = n;
            if (measures[i].Elements("attributes").Elements("time").LastOrDefault() is { } t && int.TryParse(t.Element("beats")?.Value, out int beats)
                && int.TryParse(t.Element("beat-type")?.Value, out int type)) time = (beats, type);
        }
        var starts = ScoreDeck.Starts(measures, divisions, times);
        for (int i = 0; i < measures.Count; i++) ScoreDeck.BeamByBeats(measures[i], divisions[i], times[i], starts[i]);
    }

    private static Note ReadNote(XElement e, double at, int divisions, bool tied, int[] signs, Dictionary<int, int> held)
    {
        var tuplet = e.Elements("notations").Elements("tuplet").ToList();
        string type = e.Element("type")?.Value.Trim() ?? (e.Element("rest") is not null ? "whole" : throw new NotSupportedException("it does not draw a note without <type>"));
        var note = new Note
        {
            At = at, Length = double.Parse(e.Element("duration")!.Value, Invariant) / divisions, Rest = e.Element("rest") is not null, Dots = e.Elements("dot").Count(),
            Level = Array.IndexOf(Types, type) is >= 0 and var level ? level : throw new NotSupportedException($"it does not draw a {type} note or rest"),
            TieStart = e.Elements("tie").Concat(e.Elements("notations").Elements("tied")).Any(t => (string?)t.Attribute("type") == "start"), TieStop = tied,
            SlurStarts = e.Elements("notations").Elements("slur").Count(s => (string?)s.Attribute("type") == "start"),
            SlurStops = e.Elements("notations").Elements("slur").Count(s => (string?)s.Attribute("type") == "stop"),
            TupletStart = tuplet.Any(t => (string?)t.Attribute("type") == "start"), TupletStop = tuplet.Any(t => (string?)t.Attribute("type") == "stop"),
            TupletNumber = int.TryParse(e.Element("time-modification")?.Element("actual-notes")?.Value, out int actual) ? actual : 0,
            Fermata = e.Elements("notations").Elements("fermata").FirstOrDefault() is { } fermata ? (string?)fermata.Attribute("type") != "inverted" : null,
            Beams = [.. e.Elements("beam").OrderBy(b => (int?)b.Attribute("number") ?? 1).Select(b => b.Value.Trim())]
        };
        if (note.Rest) return note;
        var pitch = e.Element("pitch")!;
        int step = "CDEFGAB".IndexOf(pitch.Element("step")!.Value.Trim()[0]);
        note.Pos = int.Parse(pitch.Element("octave")!.Value, Invariant) * 7 + step - 30;
        int alter = (int)double.Parse(pitch.Element("alter")?.Value ?? "0", Invariant);
        // A sign only where the pitch differs from the key or the sign before it in the bar, not on a note tied to; or where
        // the score writes one all the same (a courtesy accidental, as a natural in the bar after a sharp).
        if ((alter != held.GetValueOrDefault(note.Pos, signs[step]) && !tied) || Courtesy(e.Element("accidental")) == alter)
        {
            note.Sign = alter switch { 0 => 0xe261, 1 => 0xe262, -1 => 0xe260, 2 => 0xe263, _ => 0xe264 };
            held[note.Pos] = alter;
        }
        if (e.Elements("lyric").FirstOrDefault(l => l.Elements("text").Any(t => t.Value.Length > 0)) is { } lyric)
        {
            note.Lyric = string.Concat(lyric.Elements("text").Select(t => t.Value));
            note.Extend = lyric.Element("extend") is not null;
        }
        return note;
    }

    // The alteration a plain written accidental stands for; null for none, one in brackets and one this engine does not know.
    private static int? Courtesy(XElement? accidental) =>
        new[] { "parentheses", "bracket" }.Any(a => (string?)accidental?.Attribute(a) == "yes") ? null : accidental?.Value.Trim() switch
        {
            "natural" => 0, "sharp" => 1, "flat" => -1, "double-sharp" or "sharp-sharp" => 2, "flat-flat" => -2, _ => null
        };

    private static int[] KeySigns(int fifths)
    {
        var signs = new int[7];
        int[] sharps = [3, 0, 4, 1, 5, 2, 6];
        for (int i = 0; i < Math.Abs(fifths) && i < 7; i++) signs[fifths > 0 ? sharps[i] : sharps[6 - i]] = Math.Sign(fifths);
        return signs;
    }

    private static string Chord(XElement harmony, SortedSet<string> notDrawn)
    {
        string Sign(string? alter)
        {
            switch (alter?.Trim())
            {
                case "1": return "♯";
                case "-1": return "♭";
                case null or "0": return "";
                default: notDrawn.Add("a chord symbol on a double sharp or flat"); return "";
            }
        }
        var root = harmony.Element("root");
        var kind = harmony.Element("kind");
        if (root is null) notDrawn.Add("a chord symbol without <root>");
        string Unknown() { notDrawn.Add($"the chord kind {kind?.Value.Trim()} without text"); return ""; }
        string quality = (string?)kind?.Attribute("text") is { Length: > 0 } text ? text : kind?.Value.Trim() switch
        {
            null or "" or "major" => "",
            "minor" => "m", "dominant" => "7", "major-seventh" => "M7", "minor-seventh" => "m7", "diminished" => "dim", "augmented" => "aug",
            "suspended-fourth" => "sus4", "suspended-second" => "sus2", "major-sixth" => "6", "minor-sixth" => "m6", "dominant-ninth" => "9", "major-ninth" => "M9", "minor-ninth" => "m9", _ => Unknown()
        };
        var bass = harmony.Element("bass");
        return root?.Element("root-step")?.Value + Sign(root?.Element("root-alter")?.Value) + quality
            + (bass is null ? "" : "/" + bass.Element("bass-step")?.Value + Sign(bass.Element("bass-alter")?.Value));
    }

    // ---- Where each note stands on its line.

    private static double SignsWidth(int key, (string, string)? time) => (key == 0 ? 0 : Math.Abs(key) * 10 + 4) + (time is null ? 0 : TimeWidth(time.Value) + 4);

    // The room of a time signature: 20, or more when a number has two digits (12/8).
    private static double TimeWidth((string Beats, string Type) time) => time.Beats is CommonTime or CutTime ? 20 : Math.Max(20, Math.Max(Digits(time.Beats), Digits(time.Type)));
    private static double Digits(string number) => number.Sum(c => Advance(0xe080 + c - '0'));

    private static double EndWidth(string style) => style switch { "light-heavy" => 11, "light-light" => 6, _ => Bar };

    private static void Space(Line line, double em, double wordGap, bool tight)
    {
        var columns = line.Bars.SelectMany(b => b.Columns).ToList();
        var first = line.Bars[0];
        double start = 40 + SignsWidth(line.Key, first.Time) + 14;

        // The room two neighbouring syllables, or chord symbols, need between their centres.
        ILookup<Column, (Column From, Column To, double Least)> Rods(double wordGap)
        {
            var rods = new List<(Column From, Column To, double Least)>();
            Column? before = null;
            foreach (var column in columns.Where(c => c.Note?.Lyric is not null))
            {
                if (before is not null)
                    rods.Add((before, column, (ScoreLyrics.Width(before.Note!.Lyric!) + ScoreLyrics.Width(column.Note!.Lyric!)) / 2 * em
                        + (column.Note.StartsWord ? Math.Max(wordGap + 0.02, ScoreLyrics.GapEm) : ScoreLyrics.GapEm) * em));
                before = column;
            }
            before = null;
            foreach (var column in columns.Where(c => c.Chord is not null))
            {
                if (before is not null) rods.Add((before, column, (ChordWidth(before.Chord!) + ChordWidth(column.Chord!)) / 2 + ScoreDeck.ChordGapEm * ChordEm));
                before = column;
            }
            return rods.ToLookup(r => r.To);
        }
        var into = Rods(wordGap);

        double Lay(double factor)
        {
            double at = start, least = 0;
            foreach (var bar in line.Bars)
            {
                if (bar != first)
                {
                    bar.SignsX = at + 8;
                    at += 8 + (bar.Key is null && bar.Time is null ? 0 : SignsWidth(bar.Key ?? 0, bar.Time) + 4);
                }
                for (int i = 0; i < bar.Columns.Count; i++)
                {
                    var column = bar.Columns[i];
                    double x = at + (i == 0 ? column.ToLeft : 0) + column.Room;
                    foreach (var rod in into[column]) x = Math.Max(x, rod.From.Centre + rod.Least + column.Room - column.Half);
                    // The first syllable and chord symbol do not stand left of the staff.
                    if (column.Note?.Lyric is { } text) x = Math.Max(x, ScoreLyrics.Width(text) * em / 2 - column.Half);
                    column.X = x;
                    if (column.Note is { } note) note.X = x;
                    double next = i + 1 < bar.Columns.Count ? bar.Columns[i + 1].ToLeft + 3 : 8;
                    at = x + Math.Max(column.ToRight + next, factor * column.Weight);
                    double half = Math.Max(column.Note?.Lyric is { } t ? ScoreLyrics.Width(t) * em / 2 : 0, column.Chord is { } c ? ChordWidth(c) / 2 : 0);
                    least = Math.Max(least, column.Centre + half);
                }
                bar.EndX = at;
                at += EndWidth(bar.End);
            }
            // What stands last must not reach over the end of the staff.
            if (least > at) { line.Bars[^1].EndX += least - at; at = least; }
            return at;
        }
        // A last line with little on it ("Amen") is not spread over the whole page: it ends where its music does.
        if (line.Last && Lay(MinSpacing) < ShortLine * StaffWidth) line.Width = Lay(ShortSpacing);
        double width = line.Width - line.EndSigns;
        bool Fits() => Lay(tight ? 0 : MinSpacing) <= width + 0.01;
        if (!Fits())
        {
            if (tight) into = Rods(0);
            line.WordGapGivenUp = tight && Fits();
            line.TooWide = !line.WordGapGivenUp;
            if (line.TooWide) return;
        }
        double low = 0, high = StaffWidth;
        for (int i = 0; i < 40; i++)
            if (Lay((low + high) / 2) > width) high = (low + high) / 2; else low = (low + high) / 2;
        Lay(line.Factor = low);
        line.Bars[^1].EndX = width - EndWidth(line.Bars[^1].End);
    }

    // ---- The signs of a line, with the staff's top line at y 0 and its left end at x 0.

    private static void Engrave(Line line, double em)
    {
        var shapes = line.Shapes;
        for (int i = 0; i < 5; i++) shapes.Add(new("StaffLines", null, new(0, i * 10), new(line.Width, i * 10), StaffLine));
        shapes.Add(Glyph("Clef", 0xe050, 7, 30));
        Signs(shapes, 40, line.Key, line.Bars[0].Time);
        foreach (var bar in line.Bars)
        {
            if (bar != line.Bars[0] && (bar.Key is not null || bar.Time is not null)) Signs(shapes, bar.SignsX, bar.Key ?? 0, bar.Time);
            double x = bar.EndX;
            if (bar.End is "light-heavy" or "light-light") shapes.Add(new("BarLine", null, new(x + Bar / 2, 0), new(x + Bar / 2, 40), Bar));
            if (bar.End == "light-heavy") shapes.Add(new("BarLine", null, new(x + 8.5, 0), new(x + 8.5, 40), 5));
            else x = bar.End == "light-light" ? x + 4.2 : x;
            if (bar.End != "light-heavy") shapes.Add(new("BarLine", null, new(x + Bar / 2, 0), new(x + Bar / 2, 40), Bar));
            // A rest that is all of its bar stands in the middle of it.
            if (bar.Columns.Select(c => c.Note).OfType<Note>().ToList() is [{ Rest: true, Level: 0 } rest])
                rest.X = ((bar == line.Bars[0] ? rest.X : line.Bars[line.Bars.IndexOf(bar) - 1].EndX) + bar.EndX) / 2 - 5;
        }
        if (line.EndSigns > 0) Signs(shapes, line.Width - line.EndSigns + 4, line.NextKey ?? 0, line.NextTime);
        var notes = line.Bars.SelectMany(b => b.Columns).Select(c => c.Note).OfType<Note>().ToList();
        Stems(notes, shapes);
        foreach (var note in notes) Draw(note, shapes);
        Ties(line, notes, shapes);
        Slurs(line, notes, shapes);
        Tuplets(notes, shapes);
        foreach (var note in notes)
            if (note.Fermata is { } above)
            {
                var (high, low) = Over(shapes, note.Centre - 14, note.Centre + 14);
                var sign = Glyph("Fermata", above ? 0xe4c0 : 0xe4c1, 0, 0);
                sign.Fill!.Transform = new TranslateTransform(note.Centre - (sign.Box.Left + sign.Box.Right) / 2, above ? high - 5 : low + 5);
                shapes.Add(sign);
            }

        Dynamics(line, notes, shapes);

        // The chord symbols on one height, clear of what is under them.
        var chords = line.Bars.SelectMany(b => b.Columns).Where(c => c.Chord is not null).ToList();
        if (chords.Count > 0)
        {
            double foot = chords.Min(c => Math.Min(-24, Over(shapes, c.Centre - ChordWidth(c.Chord!) / 2 - 2, c.Centre + ChordWidth(c.Chord!) / 2 + 2).Top - 6));
            foreach (var column in chords) shapes.AddRange(ChordShapes(column.Chord!, column.Centre - ChordWidth(column.Chord!) / 2, foot));
        }

        // The syllables on one height too, each centred under its note.
        var sung = notes.Where(n => n.Lyric is not null).ToList();
        var letter = Text("가", em).Bounds;
        double top = 63;
        foreach (var note in sung)
        {
            double half = ScoreLyrics.Width(note.Lyric!) * em / 2;
            top = Math.Max(top, Over(shapes.Where(s => s.Kind != "Harmony"), note.Centre - half, note.Centre + half).Bottom + 5);
        }
        double baseline = top - letter.Top;
        Shape Syllable(Note note)
        {
            var text = Text(note.Lyric!, em);
            return new Shape("Lyrics", Moved(text, note.Centre - (text.Bounds.Left + text.Bounds.Right) / 2, baseline));
        }
        // A syllable held over the notes after it (a melisma or a tie): a line to the last of them.
        void Hold(double from, int firstHeld)
        {
            int last = firstHeld;
            while (last + 1 < notes.Count && notes[last + 1] is { Rest: false, Lyric: null }) last++;
            if (firstHeld < notes.Count && notes[firstHeld] is { Rest: false, Lyric: null })
                shapes.Add(new("LyricsLineSegment", null, new(from, baseline), new(notes[last].X + Head, baseline), 1));
        }
        var syllables = sung.Select(Syllable).ToList();
        for (int i = 0; i < sung.Count; i++)
            if (sung[i].Extend) Hold(syllables[i].Box.Right + 3, notes.IndexOf(sung[i]) + 1);
        if (line.ExtendIn && notes.Count > 0) Hold(notes[0].X, 0);
        shapes.AddRange(syllables);
    }

    private static void Signs(List<Shape> shapes, double x, int key, (string Beats, string Type)? time)
    {
        int[] sharps = [8, 5, 9, 6, 3, 7, 4], flats = [4, 7, 3, 6, 2, 5, 1];
        for (int i = 0; i < Math.Abs(key) && i < 7; i++, x += 10)
            shapes.Add(Glyph("KeySig", key > 0 ? 0xe262 : 0xe260, x, 40 - 5 * (key > 0 ? sharps : flats)[i]));
        if (time is null) return;
        if (key != 0) x += 4;
        if (time.Value.Beats is CommonTime or CutTime)
        {
            shapes.Add(Glyph("TimeSig", time.Value.Beats[0], x + 10 - Advance(time.Value.Beats[0]) / 2, 20));
            return;
        }
        foreach (var (digits, y) in new[] { (time.Value.Beats, 10.0), (time.Value.Type, 30.0) })
        {
            double at = x + (TimeWidth(time.Value) - Digits(digits)) / 2;
            foreach (char c in digits) { shapes.Add(Glyph("TimeSig", 0xe080 + c - '0', at, y)); at += Advance(0xe080 + c - '0'); }
        }
    }

    private static void Draw(Note note, List<Shape> shapes)
    {
        if (note.Rest)
        {
            double y = note.Level == 0 ? 10 : 20;
            shapes.Add(Glyph("Rest", 0xe4e3 + note.Level, note.X, y));
            for (int d = 0; d < note.Dots; d++) shapes.Add(Glyph("NoteDot", 0xe1e7, note.X + 13 + d * 6, 15));
            return;
        }
        for (int p = -2; p >= note.Pos; p -= 2) Line(p);
        for (int p = 10; p <= note.Pos; p += 2) Line(p);
        void Line(int p) => shapes.Add(new("LedgerLine", null, new(note.X - 4, 40 - p * 5), new(note.X + note.HeadWidth + 4, 40 - p * 5), Ledger));
        if (note.Sign is { } sign) shapes.Add(Glyph("Accidental", sign, note.X - 12, note.Y));
        shapes.Add(Glyph("Note", note.Level == 0 ? 0xe0a2 : note.Level == 1 ? 0xe0a3 : 0xe0a4, note.X, note.Y));
        for (int d = 0; d < note.Dots; d++) shapes.Add(Glyph("NoteDot", 0xe1e7, note.X + note.HeadWidth + 4 + d * 6, note.Pos % 2 == 0 ? note.Y - 5 : note.Y));
        if (note.Level == 0) return;
        shapes.Add(new("Stem", null, new(note.StemX, note.Y + (note.Up ? -1.7 : 1.7)), new(note.StemX, note.StemEnd), Stem));
        if (note.Level >= 3 && note.Beams.Length == 0)
            shapes.Add(Glyph("Hook", 0xe240 + (note.Level - 3) * 2 + (note.Up ? 0 : 1), note.StemX - Stem / 2, note.StemEnd));
    }

    private static void Stems(List<Note> notes, List<Shape> shapes)
    {
        for (int i = 0; i < notes.Count; i++)
        {
            var note = notes[i];
            if (note.Rest) continue;
            int end = i;
            if (note.Beams is ["begin", ..])
                while (end + 1 < notes.Count && !notes[end + 1].Rest && notes[end + 1].Beams is ["continue" or "end", ..] && notes[end].Beams[0] != "end") end++;
            if (end > i)
            {
                Beams(notes.GetRange(i, end - i + 1), shapes);
                i = end;
                continue;
            }
            note.Beams = []; // a beam cut off by the line's end: a flag
            note.Up = note.Pos < 4;
            double length = 35 + Math.Max(0, note.Level - 4) * 7.5;
            note.StemEnd = note.Up ? Math.Min(note.Y - length, 20) : Math.Max(note.Y + length, 20);
        }
    }

    private static void Beams(List<Note> group, List<Shape> shapes)
    {
        bool up = group.Max(n => n.Pos) - 4 + (group.Min(n => n.Pos) - 4) < 0;
        foreach (var note in group) note.Up = up;
        // A note by itself on an inner beam (its neighbour is on the next line, or the score gives only the outer beam) has a hook.
        for (int i = 0; i < group.Count; i++)
            group[i].Beams = [.. group[i].Beams, .. Enumerable.Repeat(i == 0 ? "forward hook" : "backward hook", Math.Max(0, group[i].Level - 2 - group[i].Beams.Length))];
        int levels = group.Max(n => n.Beams.Length);
        // Everything is measured from the beam: out is away from the heads, up or down.
        double sign = up ? 1 : -1, x0 = group[0].StemX, x1 = group[^1].StemX;
        double H(Note n) => n.Y * sign; // grows toward the heads' side
        double rise = H(group[^1]) - H(group[0]);
        bool flat = rise == 0 || group.Skip(1).SkipLast(1).Any(n => H(n) < Math.Min(H(group[0]), H(group[^1])) || (n.Y == group[0].Y && n.Y == group[^1].Y));
        double slope = flat ? 0 : Math.Sign(rise) * Math.Min(Math.Min(Math.Abs(rise) * 0.5, 10), 0.12 * (x1 - x0)) / (x1 - x0);
        double least = 30 + Math.Max(0, levels - 1) * 5;
        // The outer edge at x0: every stem long enough, and the beam not short of the middle line.
        double at = group.Min(n => Math.Min(H(n) - least, 20 * sign + Math.Max(0, levels - 2) * -BeamStep) - slope * (n.StemX - x0));
        double a = Snap(at), b = slope == 0 ? a : Snap(at + slope * (x1 - x0));
        slope = (b - a) / (x1 - x0);
        double Edge(double x) => (a + slope * (x - x0)) * sign;
        foreach (var note in group) note.StemEnd = Edge(note.StemX);
        for (int level = 0; level < levels; level++)
            for (int i = 0; i < group.Count; i++)
            {
                if (group[i].Beams.Length <= level) continue;
                double from = group[i].StemX, to = from;
                switch (group[i].Beams[level])
                {
                    case "begin":
                        int j = i;
                        while (j + 1 < group.Count && group[j + 1].Beams.Length > level && group[j].Beams[level] != "end") j++;
                        to = group[j].StemX;
                        break;
                    case "forward hook": to = from + 11; break;
                    case "backward hook": from = to - 11; break;
                    default: continue;
                }
                from -= Stem / 2;
                to += Stem / 2;
                double inner = level * BeamStep * sign;
                var corners = new[] { new Point(from, Edge(from) + inner), new Point(to, Edge(to) + inner), new Point(to, Edge(to) + inner + Beam * sign), new Point(from, Edge(from) + inner + Beam * sign) };
                var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
                using (var pen = shape.Open()) { pen.BeginFigure(corners[0], true, true); pen.PolyLineTo(corners[1..], true, false); }
                shapes.Add(new("Beam", shape));
            }
        // Out to a place where the beam hangs from, sits on or straddles a staff line, so no thin gap is left beside one.
        static double Snap(double edge)
        {
            double q = Math.Floor(edge / 2.5 + 1e-6);
            while (((q % 4) + 4) % 4 == 1) q--;
            return q * 2.5;
        }
    }

    // Right of the flag of a single note with its stem up, where a curve over it starts (null without a flag there).
    private static double? AfterFlag(Note n) => n is { Up: true, Level: >= 3, Beams.Length: 0 } ? n.StemX + Advance(0xe240) + 1 : null;

    // The place of a curve's end at a note: outside its head, or its stem when the curve is on the stem's side.
    private static double Outside(Note n, bool above) => above ? (n.Up && n.Level > 0 ? n.StemEnd - 3 : n.Y - 8) : (n.Up || n.Level == 0 ? n.Y + 8 : n.StemEnd + 3);

    private static void Ties(Line line, List<Note> notes, List<Shape> shapes)
    {
        for (int i = 0; i < notes.Count; i++)
        {
            var note = notes[i];
            if (i == 0 && line.TieIn) Curve("TieSegment", shapes, note.X - 16, note.Centre - 2, note.Y + (note.Up ? 8 : -8), note.Y + (note.Up ? 8 : -8), !note.Up, []);
            if (!note.TieStart) continue;
            var to = i + 1 < notes.Count ? notes[i + 1] : null;
            bool above = !note.Up || to is { Up: false };
            double y = note.Y + (above ? -8 : 8);
            Curve("TieSegment", shapes, above && note.Up ? AfterFlag(note) ?? note.X + Head + 2 : note.Centre + 2, to?.Centre - 2 ?? line.Width, y, y, above, []);
        }
    }

    private static void Slurs(Line line, List<Note> notes, List<Shape> shapes)
    {
        var open = new Stack<int>();
        if (line.SlurIn) open.Push(-1);
        void One(int from, int to)
        {
            int a = Math.Max(from, 0), b = Math.Min(to, notes.Count - 1);
            var under = notes.GetRange(a, b - a + 1).Where(n => !n.Rest).ToList();
            if (under.Count == 0) return;
            bool above = under.Any(n => !n.Up);
            // Above a first note whose stem is up it starts right of the stem, by the head; right of a flag, by the stem's end;
            // and it ends left of such a stem, by the head. Where a beam runs on that side, or the slur goes on from or into
            // another line, it stands above the stem.
            bool besideStem = above && from >= 0 && under[0] is { Up: true, Beams: [] or ["end", ..] } && under.Count > 1;
            bool beforeStem = above && to < notes.Count && under[^1] is { Up: true, Beams: [] or ["begin", ..] } && under.Count > 1;
            double? flag = besideStem ? AfterFlag(under[0]) : null;
            double y0 = flag is not null ? under[0].StemEnd + 6 : besideStem ? under[0].Y - 8 : Outside(under[0], above), y1 = beforeStem ? under[^1].Y - 8 : Outside(under[^1], above);
            double x0 = from < 0 ? under[0].X - 16 : besideStem ? flag ?? under[0].X + Head + 2 : under[0].Centre, x1 = to >= notes.Count ? line.Width : under[^1].Centre;
            // It runs outside the ties between its notes, also where it starts or ends at the same note as one.
            var ties = shapes.Where(s => s.Kind == "TieSegment" && s.Box.Right > x0 + 3 && s.Box.Left < x1 - 3 && (above ? s.Box.Bottom <= Math.Max(y0, y1) + 4 : s.Box.Top >= Math.Min(y0, y1) - 4))
                .Select(s => s.Box).ToList();
            double side = above ? -1 : 1;
            if (ties.Any(t => t.Left < x0 + 5)) y0 += 4 * side;
            if (ties.Any(t => t.Right > x1 - 5)) y1 += 4 * side;
            // And outside the accidentals on its way.
            var signs = shapes.Where(s => s.Kind == "Accidental" && s.Box.Left > x0 && s.Box.Right < x1).Select(s => s.Box).ToList();
            Curve("SlurSegment", shapes, x0, x1, y0, y1, above,
                [.. under.Skip(1).SkipLast(1).Select(n => new Point(n.Centre, Outside(n, above))), .. signs.Select(t => new Point((t.Left + t.Right) / 2, above ? t.Top - 3 : t.Bottom + 3)), .. ties.Select(t => new Point((t.Left + t.Right) / 2, above ? t.Top - 4 : t.Bottom + 4))]);
        }
        for (int i = 0; i < notes.Count; i++)
        {
            for (int k = 0; k < notes[i].SlurStops && open.Count > 0; k++) One(open.Pop(), i);
            for (int k = 0; k < notes[i].SlurStarts; k++) open.Push(i);
        }
        foreach (int from in open) One(from, notes.Count);
    }

    // A curve thicker in its middle, high enough to clear the points under it.
    private static void Curve(string kind, List<Shape> shapes, double x0, double x1, double y0, double y1, bool above, Point[] clear)
    {
        double side = above ? -1 : 1, length = x1 - x0;
        if (length < 4) (x0, x1, length) = (x0 - 4, x1 + 4, length + 8);
        double height = Math.Clamp(length * 0.14, 4, 13);
        foreach (var p in clear)
        {
            double t = Math.Clamp((p.X - x0) / length, 0.1, 0.9), chord = y0 + (y1 - y0) * t;
            height = Math.Max(height, (p.Y - chord) * side / (4 * t * (1 - t)));
        }
        var shape = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var pen = shape.Open())
        {
            Point P(double t, double h) => new(x0 + length * t, y0 + (y1 - y0) * t + side * h * 4 / 3);
            pen.BeginFigure(new(x0, y0), true, true);
            pen.BezierTo(P(0.25, height - 1), P(0.75, height - 1), new(x1, y1), true, false);
            pen.BezierTo(P(0.75, height + 1.3), P(0.25, height + 1.3), new(x0, y0), true, false);
        }
        shapes.Add(new(kind, shape));
    }

    private static void Tuplets(List<Note> notes, List<Shape> shapes)
    {
        for (int i = 0; i < notes.Count; i++)
        {
            if (!notes[i].TupletStart) continue;
            int j = i;
            while (j + 1 < notes.Count && !notes[j].TupletStop) j++;
            var group = notes.GetRange(i, j - i + 1);
            bool above = group.Where(n => !n.Rest).All(n => n.Up), beamed = group[0].Beams is ["begin", ..] && group[^1].Beams is ["end", ..];
            double x0 = group[0].X - 1, x1 = group[^1].X + Head + 1, middle = (x0 + x1) / 2;
            double y = above ? Math.Min(-3, Over(shapes.Where(s => s.Kind != "StaffLines"), x0, x1).Top) - 7 : Math.Max(43, Over(shapes.Where(s => s.Kind != "StaffLines"), x0, x1).Bottom) + 7;
            string number = group[0].TupletNumber.ToString(Invariant);
            const double small = 0.75;
            double width = number.Sum(c => Advance(0xe880 + c - '0')) * small, at = middle - width / 2;
            foreach (char c in number)
            {
                var digit = Outline(0xe880 + c - '0').Clone();
                digit.Transform = new MatrixTransform(small, 0, 0, small, at, y + 5);
                shapes.Add(new("Tuplet", digit));
                at += Advance(0xe880 + c - '0') * small;
            }
            if (beamed) continue;
            double hook = above ? 6 : -6;
            foreach (var (a, b) in new[] { (new Point(x0, y + hook), new Point(x0, y)), (new(x0, y), new(middle - width / 2 - 3, y)),
                         (new(middle + width / 2 + 3, y), new(x1, y)), (new(x1, y), new(x1, y + hook)) })
                shapes.Add(new("Tuplet", null, a, b, 1));
        }
    }

    private static readonly Typeface Slanted = new(new FontFamily("Times New Roman"), FontStyles.Italic, FontWeights.Normal, FontStretches.Normal);

    // Dynamics over their notes, then the hairpins between them.
    private static void Dynamics(Line line, List<Note> notes, List<Shape> shapes)
    {
        foreach (var note in notes)
            foreach (string mark in note.Loud)
            {
                var sign = new GeometryGroup { FillRule = FillRule.Nonzero };
                double at = 0;
                if (mark.EndsWith('.')) sign.Children.Add(Text(mark, 17, Slanted));
                else foreach (char letter in mark)
                {
                    int code = 0xe520 + "pmfrszn".IndexOf(letter);
                    sign.Children.Add(Moved(Outline(code), at, 0));
                    at += Advance(code);
                }
                var box = sign.Bounds;
                double x = mark.EndsWith('.') ? note.X : note.Centre - box.Width / 2;   // (a word begins at its note: the key stands before the first)
                var shape = PathGeometry.CreateFromGeometry(sign);
                shape.Transform = new TranslateTransform(x - box.Left, Over(shapes, x - 2, x + box.Width + 2).Top - 4 - box.Bottom);
                shapes.Add(new("Dynamic", shape));
            }
        string? open = line.WedgeIn;
        int from = -1;
        for (int i = 0; i < notes.Count; i++)
        {
            if (notes[i].Wedge is { } starts) (open, from) = (starts, i);
            if (open is null || !(notes[i].WedgeStop || i == notes.Count - 1)) continue;
            // (one that goes on from the line before, or into the next, does not close or open fully there)
            double x0 = from < 0 ? notes[0].X - 10 : notes[from].Loud.Count > 0 ? shapes.Where(s => s.Kind == "Dynamic" && s.Box.Left < notes[from].Centre && s.Box.Right > notes[from].Centre).Max(s => s.Box.Right) + 4 : notes[from].X;
            double x1 = Math.Max(x0 + 20, notes[i].WedgeStop ? notes[i].X + Head : line.Width), y = Over(shapes, x0, x1).Top - 10;
            double a = from < 0 ? 2.5 : 0, b = notes[i].WedgeStop ? 5 : 3.5;
            if (open == ">") (a, b) = (from < 0 ? 3.5 : 5, notes[i].WedgeStop ? 0 : 2.5);
            foreach (int side in new[] { -1, 1 }) shapes.Add(new("HairpinSegment", null, new(x0, y + side * a), new(x1, y + side * b), 1.2));
            open = null;
        }
    }

    /// <summary>The top and bottom of what stands between two places of a line (the staff itself when nothing does).</summary>
    private static (double Top, double Bottom) Over(IEnumerable<Shape> shapes, double from, double to)
    {
        double top = 0, bottom = 40;
        foreach (var shape in shapes)
        {
            var box = shape.Box;
            if (box.Right <= from || box.Left >= to) continue;
            (top, bottom) = (Math.Min(top, box.Top), Math.Max(bottom, box.Bottom));
        }
        return (top, bottom);
    }

    // ---- Letters and signs.

    private static Geometry Moved(Geometry shape, double x, double y)
    {
        var moved = shape.CloneCurrentValue();
        moved.Transform = new TranslateTransform(x, y);
        return moved;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, Geometry> Glyphs = new();

    /// <summary>A sign of the music font, 10 to a staff space.</summary>
    internal static Geometry Outline(int code) => Glyphs.GetOrAdd(code, c =>
    {
        var outline = PathGeometry.CreateFromGeometry(Music.Value.GetGlyphOutline(Music.Value.CharacterToGlyphMap[c], 40, 40));
        outline.Freeze();
        return outline;
    });

    private static double Advance(int code) => Music.Value.AdvanceWidths[Music.Value.CharacterToGlyphMap[code]] * 40;

    private static Shape Glyph(string kind, int code, double x, double y) => new(kind, Moved(Outline(code), x, y));

    // A text's outline with its baseline at 0.
    private static Geometry Text(string text, double em, Typeface? face = null)
    {
        var formatted = new FormattedText(text, Invariant, FlowDirection.LeftToRight, face ?? TextFace, em, Brushes.Black, 1.0);
        return PathGeometry.CreateFromGeometry(formatted.BuildGeometry(new Point(0, -formatted.Baseline)));
    }

    private static double ChordWidth(string chord) => ChordShapes(chord, 0, 0).Max(s => s.Box.Right);

    // A chord symbol: letters in Malgun Gothic, its sharps and flats from the music font, smaller than on the staff.
    private static List<Shape> ChordShapes(string chord, double x, double y)
    {
        var shapes = new List<Shape>();
        foreach (string part in System.Text.RegularExpressions.Regex.Split(chord, "([♯♭])").Where(p => p.Length > 0))
        {
            if (part is "♯" or "♭")
            {
                int code = part == "♯" ? 0xe262 : 0xe260;
                var sign = Outline(code).Clone();
                var transform = new TransformGroup { Children = [new ScaleTransform(0.62, 0.62), new TranslateTransform(x + 0.5, y - (part == "♯" ? 6.5 : 4))] };
                sign.Transform = new MatrixTransform(transform.Value);
                shapes.Add(new("Harmony", sign));
                x += Advance(code) * 0.62 + 1;
                continue;
            }
            var formatted = new FormattedText(part, Invariant, FlowDirection.LeftToRight, TextFace, ChordEm, Brushes.Black, 1.0);
            shapes.Add(new("Harmony", Moved(Text(part, ChordEm), x, y)));
            x += formatted.WidthIncludingTrailingWhitespace;
        }
        return shapes;
    }

    private const double FirstTop = 90, NextTop = 179, TopMargin = 18, BottomMargin = 394;

    private static List<Shape> Title(string? title, List<(string Type, string Name)> credits, int points)
    {
        var shapes = new List<Shape>();
        double size = points * TenthsPerTextPoint;
        if (!string.IsNullOrEmpty(title))
        {
            var text = Text(title, size);
            shapes.Add(new("Title", Moved(text, PageWidth / 2 - Left - (text.Bounds.Left + text.Bounds.Right) / 2, TopMargin - text.Bounds.Top)));
        }
        foreach (var side in credits.GroupBy(c => c.Type is "lyricist" or "poet"))
        {
            double y = TopMargin + 1;
            foreach (var (_, name) in side.Where(c => c.Name.Length > 0))
            {
                var text = Text(name, 10 * TenthsPerTextPoint);
                shapes.Add(new("Text", Moved(text, side.Key ? -text.Bounds.Left : StaffWidth - text.Bounds.Right, y - text.Bounds.Top)));
                y += 9;
            }
        }
        return shapes;
    }

    /// <summary>The top of the staff of each line of a slide, the same on every slide unless something is in the way; null
    /// when the lines do not fit.</summary>
    private static double[]? Place(List<Line> lines, List<Shape> head)
    {
        var tops = new double[lines.Count];
        for (int i = 0; i < lines.Count; i++)
        {
            tops[i] = Math.Max(FirstTop + i * NextTop, i == 0 ? TopMargin - lines[0].Top : tops[i - 1] + lines[i - 1].Bottom + 5 - lines[i].Top);
            if (i > 0) continue;
            var boxes = head.Select(h => Rect.Inflate(h.Box, 2, 4)).ToList();
            for (; tops[0] < PageHeight && lines[0].Shapes.Any(s => boxes.Any(b => b.IntersectsWith(Rect.Offset(s.Box, 0, tops[0])))); tops[0]++) { }
        }
        // Too low: up from the bottom, as far as there is room.
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            double lowest = (i + 1 < lines.Count ? tops[i + 1] + lines[i + 1].Top - 5 : BottomMargin) - lines[i].Bottom;
            if (tops[i] <= lowest + 0.01) return tops;
            tops[i] = lowest;
            double above = i == 0 ? TopMargin : tops[i - 1] + lines[i - 1].Bottom + 5;
            if (i == 0 && (tops[0] + lines[0].Top < above - 0.01
                           || head.Any(h => lines[0].Shapes.Any(s => Rect.Inflate(h.Box, 2, 4).IntersectsWith(Rect.Offset(s.Box, 0, tops[0])))))) return null;
        }
        return tops;
    }

    // ---- The two files of a slide.

    private static string N(double value) => Math.Round(value, 3).ToString(Invariant);

    private static void Svg(List<(Shape Shape, double Top)> shapes, string path, bool look)
    {
        XNamespace ns = "http://www.w3.org/2000/svg";
        var svg = new XElement(ns + "svg", new XAttribute("width", N(PageWidth * ScoreLyrics.MillimetersPerTenth) + "mm"),
            new XAttribute("height", N(PageHeight * ScoreLyrics.MillimetersPerTenth) + "mm"), new XAttribute("viewBox", $"0 0 {N(PageWidth)} {N(PageHeight)}"));
        foreach (var (shape, top) in shapes)
        {
            string kind = shape.Kind == "Title" ? "Text" : shape.Kind;
            if (shape.Fill is null)
            {
                svg.Add(new XElement(ns + "polyline", new XAttribute("class", kind), new XAttribute("stroke", "#000000"), new XAttribute("stroke-width", N(shape.Thickness)),
                    new XAttribute("points", $"{N(shape.A.X + Left)},{N(shape.A.Y + top)} {N(shape.B.X + Left)},{N(shape.B.Y + top)}")));
                continue;
            }
            var m = shape.Fill.Transform.Value;
            string d = System.Text.RegularExpressions.Regex.Replace(Untransformed(shape.Fill).ToString(Invariant), @"F\d\s*", "");
            string fill = !look ? "#000000" : shape.Kind switch { "Title" => ScoreLook.TitleMarker, "Text" => ScoreLook.CreditMarker, "Harmony" => ScoreLook.ChordMarker, _ => "#000000" };
            svg.Add(new XElement(ns + "path", new XAttribute("class", kind), new XAttribute("fill", fill),
                new XAttribute("transform", $"matrix({N(m.M11)},{N(m.M12)},{N(m.M21)},{N(m.M22)},{N(m.OffsetX + Left)},{N(m.OffsetY + top)})"), new XAttribute("d", d)));
        }
        new XDocument(svg).Save(path);
    }

    private static PathGeometry Untransformed(Geometry shape)
    {
        var plain = shape.CloneCurrentValue();
        plain.Transform = Transform.Identity;
        return PathGeometry.CreateFromGeometry(plain);
    }

    private static void Png(List<(Shape Shape, double Top)> shapes, string path, bool look)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushTransform(new ScaleTransform(PixelWidth / PageWidth, PixelWidth / PageWidth));
            foreach (var (shape, top) in shapes)
            {
                if (shape.Kind is "Lyrics" or "LyricsLineSegment" || (look && shape.Kind is "Title" or "Text" or "Harmony")) continue;
                context.PushTransform(new TranslateTransform(Left, top));
                if (shape.Fill is not null) context.DrawGeometry(Brushes.Black, null, shape.Fill);
                else context.DrawLine(new Pen(Brushes.Black, shape.Thickness), shape.A, shape.B);
                context.Pop();
            }
        }
        ScoreLyrics.Save(visual, PixelWidth, PixelHeight, path);
    }
}
