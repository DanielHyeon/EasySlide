namespace Axicultus.Mcp;

/// <summary>Where a line starts: at the barline before Bar (0-based drawn bar, Offset 0) or inside Bar, just before the
/// note that starts Offset quarter notes into it.</summary>
public readonly record struct Spot(int Bar, Rational Offset)
{
    public bool InsideBar => Offset > Rational.Zero;
    public override string ToString() => InsideBar ? $"bar {Bar + 1}, {Offset} quarter notes in" : $"bar {Bar + 1}";
}

/// <summary>A line of the drawn score: where it starts, the slide and verse pass it is on (both 1-based), its syllables
/// (words split by a space), the phrase of the pass it belongs to (0-based) and its width in tenths
/// (<see cref="ScoreLayout.Tenths"/>, at most <see cref="ScoreLyrics.LineTenths"/>).</summary>
public sealed record PlanLine(Spot Start, int Slide, int Verse, string Text, int Phrase, double Width);

/// <summary>A phrase too wide for one line: the verse pass, the phrase, and the phrase with " | " where it was split.</summary>
public sealed record PhraseSplit(int Verse, string Phrase, string Split);

/// <summary>The lines of the drawn score in order, the slide (1-based) each verse pass starts on (a pass with nothing to
/// draw has none, so each entry names its pass), the phrases that had to be split, and warnings about the marks.</summary>
public sealed record SlidePlan(IReadOnlyList<PlanLine> Lines, IReadOnlyList<VerseSlide> VerseSlides)
{
    public IReadOnlyList<PhraseSplit> Splits { get; init; } = [];
    public IReadOnlyList<string> Warnings { get; init; } = [];
    /// <summary>The lines <see cref="PlanFixes.Pieces"/> asked to split that have too few places to break at (their starts).</summary>
    public IReadOnlyList<Spot> Unsplit { get; init; } = [];
    public int Slides => Lines.Count == 0 ? 0 : Lines[^1].Slide;
    public IReadOnlyList<Spot> LineStarts => Lines.Select(l => l.Start).ToList();
    public IReadOnlyList<Spot> SlideStarts => Lines.Where((l, i) => i == 0 || l.Slide != Lines[i - 1].Slide).Select(l => l.Start).ToList();
}

/// <summary>What a drawing showed the plan must change, by where a line starts: Pieces, a line MuseScore drew wider than
/// one line, to be drawn in that many lines (split at word boundaries, or at barlines between rests, nearest even
/// widths); NewSlide, a line that must start a slide (the slide before it was too tall with it).</summary>
public sealed record PlanFixes(IReadOnlyDictionary<Spot, int> Pieces, IReadOnlySet<Spot> NewSlide)
{
    public static readonly PlanFixes None = new(new Dictionary<Spot, int>(), new HashSet<Spot>());
}

/// <summary>Line and slide breaks for the projection look: a line is a lyric phrase, two lines a slide.</summary>
/// <remarks>
/// Phrases are marked in the MusicXML: &lt;end-line/&gt; in the &lt;lyric&gt; of a phrase's last syllable,
/// &lt;end-paragraph/&gt; where the slide ends too. The next line starts just before the note of the next phrase's first
/// syllable: notes without a syllable after the last one (a melisma, a tie) and rests stay with the line that ends; when
/// the notes after a barline up to the next syllable are all rests, the line breaks at that barline. A break inside a bar
/// splits the bar in the drawn copy only (<see cref="ScoreDeck.ProjectionCopy"/>). A phrase wider than a line is split at
/// the word boundary nearest its middle (by width), again while a part is too wide, never inside a word. A pass without
/// marks is broken by width at word boundaries, preferring a barline, then a place after a rest, then after a long note.
/// Each verse pass starts on a new slide, and so does the line after an end-paragraph; the lines in between are paired,
/// with the fewest slides and, among those, the fewest split phrases torn over two slides.
/// </remarks>
public static class ScoreLayout
{
    public const int LinesPerSlide = 2;

    /// <summary>The width model of a line, in tenths: each note or rest <see cref="NoteTenths"/>, plus
    /// <see cref="DurationTenths"/> for each doubling of its length over a sixteenth, plus <see cref="LyricShare"/> of its
    /// syllable's <see cref="ScoreLyrics.Room"/>, <see cref="BarlineTenths"/> for each barline inside the line,
    /// <see cref="FirstLineTenths"/> on the score's first line (its time signature) and <see cref="LastLineTenths"/> on its
    /// last (the final barline); a line holds <see cref="ScoreLyrics.LineTenths"/>. Measured with MuseScore 4.6.5 in the
    /// style of <see cref="ScoreDeck.SetStyle"/> (first system not indented) on 431 lines of the four test songs at 13, 15
    /// and 17 points, each drawn alone on a page: no line it had to break is within the width (the nearest is 1 tenth
    /// over), and 16 of the 341 it kept are over. At 17 points a line of four bars holds about 14 sung quarter or eighth notes.</summary>
    public const double NoteTenths = 30, DurationTenths = 1, LyricShare = 0.35, BarlineTenths = 20, FirstLineTenths = 50, LastLineTenths = 60;

    /// <summary>The room for a big verse number before the first line of each verse pass (when numbered): at most
    /// <see cref="ScoreDeck.NumberRoomSpaces"/> staff spaces (60 tenths) before its first syllable, 60 of the 667 tenths a
    /// line of the page has, which is this much of <see cref="ScoreLyrics.LineTenths"/>. shortcut: the plan takes the most
    /// in every key (<see cref="ScoreDeck.NumberRooms"/> gives less with a key signature), count it by key when lines break early.</summary>
    public const double NumberRoomTenths = 65;

    /// <summary>The width of a note or rest of <paramref name="length"/> quarter notes with syllable <paramref name="text"/>.</summary>
    public static double Tenths(Rational length, string? text, int lyricSize) =>
        NoteTenths + DurationTenths * Math.Log2(4.0 * length.N / length.D) + (text is null ? 0 : LyricShare * ScoreLyrics.Room(text, lyricSize));

    private sealed record Token(int Bar, Rational Offset, ScoreNote Note, string? Text, string Syllabic, bool EndLine, bool EndParagraph)
    {
        public Spot Spot => new(Bar, Offset);
    }

    /// <summary>The plan for the drawn (unfolded) bars; verseStarts the first bar of each verse pass; lineTenths the
    /// width of a line (<see cref="ScoreLyrics.LineTenths"/>, less to draw tighter); numbered: each pass's first line
    /// leaves <see cref="NumberRoomTenths"/> for its big verse number; room: tenths drawn before the note that starts at a
    /// spot (the room a word is given from the word before it), counted only where that note does not start a line.</summary>
    public static SlidePlan Plan(IReadOnlyList<ScoreMeasure> measures, IReadOnlyList<int> verseStarts, int lyricSize = ScoreLyrics.DefaultSize,
        double lineTenths = ScoreLyrics.LineTenths, int linesPerSlide = LinesPerSlide, PlanFixes? fixes = null, bool numbered = false,
        IReadOnlyDictionary<Spot, double>? room = null)
    {
        fixes ??= PlanFixes.None;
        var unsplit = new List<Spot>();
        var lines = new List<PlanLine>();
        var verseSlides = new List<VerseSlide>();
        var splits = new List<PhraseSplit>();
        var warnings = new List<string>();
        var unmarked = new List<int>();
        var splittable = measures.Select(m => !m.Elements.Any(e => e.Elements("backup").Any() || e.Elements("forward").Any())).ToArray();
        int slide = 0;
        for (int v = 0; v < verseStarts.Count; v++)
        {
            int from = verseStarts[v], to = v + 1 < verseStarts.Count ? verseStarts[v + 1] : measures.Count;
            var tokens = from < to ? Tokens(measures, from, to) : [];
            if (tokens.Count == 0)
            {
                warnings.Add($"Verse pass {v + 1} has nothing to draw (no note or rest): it has no slide.");
                continue;
            }
            var sung = Enumerable.Range(0, tokens.Count).Where(i => tokens[i].Text is not null).ToList();
            var prefix = new double[tokens.Count + 1];
            double Room(int i) => room is not null && i < tokens.Count && room.TryGetValue(tokens[i].Spot, out double r) ? r : 0;
            for (int i = 0; i < tokens.Count; i++)
                prefix[i + 1] = prefix[i] + Tenths(tokens[i].Note.Length, tokens[i].Text, lyricSize)
                    + (i > 0 && tokens[i].Bar != tokens[i - 1].Bar ? BarlineTenths : 0) + Room(i);
            bool first = from == 0, last = to == measures.Count;
            double W(int a, int b) => prefix[b] - prefix[a] - (a < tokens.Count && a > 0 && tokens[a].Bar != tokens[a - 1].Bar ? BarlineTenths : 0) - Room(a)
                + (first && a == 0 ? FirstLineTenths : 0) + (numbered && a == 0 ? NumberRoomTenths : 0) + (last && b == tokens.Count ? LastLineTenths : 0);

            // The place a line starts after syllable s (sung[k]) when the next one is sung[k + 1]; -1 when there is none.
            var moved = new Dictionary<int, string>();
            int After(int k)
            {
                int s = sung[k], n = sung[k + 1], start = n;
                for (int t = s + 1; t <= n; t++)
                    if (tokens[t].Offset == Rational.Zero && Enumerable.Range(t, n - t).All(i => tokens[i].Note.IsRest)) { start = t; break; }
                // Never inside a tuplet: a split there starts at the end of the tuplet (an offset of whole binary parts).
                while (start < tokens.Count && (tokens[start].Offset.D & (tokens[start].Offset.D - 1)) != 0) start++;
                if (start == tokens.Count) return -1;
                if (tokens[start].Offset > Rational.Zero && !splittable[tokens[start].Bar])
                {
                    int bar = tokens[start].Bar;
                    while (start < tokens.Count && tokens[start].Bar == bar) start++;
                    if (start == tokens.Count) return -1;
                    moved[start] = $"Bar {bar + 1} has more than one voice and is not split: the line after \"{tokens[s].Text}\" starts at the barline after it.";
                }
                return start;
            }

            // Phrases: the token each starts at, and whether it starts a slide (after an end-paragraph).
            var phraseStarts = new List<int> { 0 };
            var slideAfter = new HashSet<int>();
            bool marked = sung.Any(i => tokens[i].EndLine || tokens[i].EndParagraph);
            if (marked)
                for (int k = 0; k + 1 < sung.Count; k++)
                {
                    var end = tokens[sung[k]];
                    if (!end.EndLine && !end.EndParagraph) continue;
                    if (end.Syllabic is "begin" or "middle")
                        warnings.Add($"Verse pass {v + 1}: a phrase is marked to end inside a word, after \"{end.Text}\" in bar {end.Bar + 1}; the line breaks there.");
                    int start = After(k);
                    if (start <= phraseStarts[^1]) continue;
                    phraseStarts.Add(start);
                    if (end.EndParagraph) slideAfter.Add(phraseStarts.Count - 1);
                }
            else if (sung.Count > 0) unmarked.Add(v + 1);

            // Word boundaries inside [a, b): where a line may start, with the syllable before it.
            // (Bars without lyrics break at their barlines.)
            List<(int Start, int Syllable)> Boundaries(int a, int b) => sung.Count == 0
                ? Enumerable.Range(a + 1, Math.Max(0, b - a - 1)).Where(t => tokens[t].Offset == Rational.Zero).Select(t => (t, t - 1)).ToList()
                : Enumerable.Range(0, Math.Max(0, sung.Count - 1))
                    .Where(k => sung[k] >= a && sung[k + 1] < b && tokens[sung[k]].Syllabic is not ("begin" or "middle"))
                    .Select(k => (After(k), sung[k])).Where(c => c.Item1 > a && c.Item1 < b).Distinct().ToList();

            string Text(int a, int b, ICollection<int>? cuts = null) => string.Concat(Enumerable.Range(a, b - a)
                .Select(i => (cuts is not null && cuts.Contains(i) ? "| " : "") + (tokens[i].Text is { } t ? t + (tokens[i].Syllabic is "begin" or "middle" ? "" : " ") : ""))).Trim();

            // A phrase too wide: split at the boundary nearest its middle, again while a part is too wide.
            List<int> Fit(int a, int b)
            {
                double width = W(a, b);
                if (width <= lineTenths + 1e-9) return [a];
                var candidates = Boundaries(a, b);
                if (candidates.Count == 0)
                {
                    warnings.Add($"Verse pass {v + 1}: \"{Text(a, b)}\" is wider than a line ({width:0} of {lineTenths:0} tenths) and has no word boundary to split at.");
                    return [a];
                }
                int cut = candidates.MinBy(c => Math.Abs(W(a, c.Start) - width / 2)).Start;
                return [.. Fit(a, cut), .. Fit(cut, b)];
            }

            // A pass without marks: lines as even as the width allows, each ending at the best kind of boundary near
            // its share: a barline, then after a rest, then after a long note.
            var held = sung.Select(s => tokens[s].Note.Length).Select(l => (double)l.N / l.D).Order().ToList();
            double longNote = held.Count == 0 ? double.MaxValue : 2 * held[held.Count / 2];
            int Kind((int Start, int Syllable) c)
            {
                if (tokens[c.Start].Offset == Rational.Zero) return 3;
                if (tokens[c.Start - 1].Note.IsRest) return 2;
                double length = Enumerable.Range(c.Syllable, c.Start - c.Syllable).Where(i => !tokens[i].Note.IsRest)
                    .Sum(i => (double)tokens[i].Note.Length.N / tokens[i].Note.Length.D);
                return length >= longNote ? 1 : 0;
            }
            List<int> Fill(int a, int b)
            {
                var result = new List<int> { a };
                for (int start = a; W(start, b) > lineTenths + 1e-9;)
                {
                    var candidates = Boundaries(start, b);
                    if (candidates.Count == 0)
                    {
                        warnings.Add($"Verse pass {v + 1}: \"{Text(start, b)}\" is wider than a line and has no word boundary to break at.");
                        break;
                    }
                    double target = W(start, b) / Math.Ceiling(W(start, b) / lineTenths);
                    var fitting = candidates.Where(c => W(start, c.Start) <= lineTenths + 1e-9).ToList();
                    var near = fitting.Where(c => W(start, c.Start) >= 0.6 * target).ToList();
                    int next = near.Count > 0 ? near.OrderByDescending(Kind).ThenBy(c => Math.Abs(W(start, c.Start) - target)).First().Start
                        : fitting.Count > 0 ? fitting.MinBy(c => Math.Abs(W(start, c.Start) - target)).Start
                        : candidates[0].Start;
                    result.Add(next);
                    start = next;
                }
                return result;
            }

            Spot SpotOf(int token) => token == 0 ? new Spot(from, Rational.Zero) : tokens[token].Spot;

            // A line MuseScore drew wider than one line (fixes.Pieces): split into that many lines nearest even widths, at
            // word boundaries or at barlines between rests (never inside a word), preferring a barline or a place after a
            // rest near each target. Too few places: the line is kept whole and named in Unsplit.
            List<int> Force(List<int> starts, int end)
            {
                var result = new List<int>();
                for (int l = 0; l < starts.Count; l++)
                {
                    int a = starts[l], b = l + 1 < starts.Count ? starts[l + 1] : end;
                    result.Add(a);
                    if (!fixes.Pieces.TryGetValue(SpotOf(a), out int pieces) || pieces < 2) continue;
                    var candidates = Boundaries(a, b).Concat(RestBarlines(a, b)).DistinctBy(c => c.Start).OrderBy(c => c.Start).ToList();
                    var cuts = new List<int>();
                    // Cut k is chosen among the places after cut k - 1 that leave one for each cut after it, so an early
                    // cut never takes the place a later one needs.
                    for (int k = 1, last = -1; k < pieces; k++)
                    {
                        double target = W(a, b) * k / pieces;
                        var open = candidates.Select((c, index) => (c, index)).Where(o => o.index > last && o.index <= candidates.Count - (pieces - k)).ToList();
                        if (open.Count == 0) break;
                        var calm = open.Where(o => Kind(o.c) >= 2 && Math.Abs(W(a, o.c.Start) - target) <= 0.15 * W(a, b)).ToList();
                        var chosen = (calm.Count > 0 ? calm : open).MinBy(o => Math.Abs(W(a, o.c.Start) - target));
                        cuts.Add(chosen.c.Start);
                        last = chosen.index;
                    }
                    if (cuts.Count < pieces - 1) { unsplit.Add(SpotOf(a)); continue; }
                    splits.Add(new PhraseSplit(v + 1, Text(a, b), Text(a, b, cuts.ToHashSet())));
                    result.AddRange(cuts);
                }
                return result;
            }

            // Barlines inside [a, b) with only rests from the word before them (or the line's start) up to them: a line may
            // start there without cutting a word.
            IEnumerable<(int Start, int Syllable)> RestBarlines(int a, int b) =>
                Enumerable.Range(a + 1, Math.Max(0, b - a - 1)).Where(t => tokens[t].Offset == Rational.Zero && tokens[t - 1].Note.IsRest
                    && sung.LastOrDefault(s => s < t, -1) is var before && (before < a || tokens[before].Syllabic is not ("begin" or "middle")))
                    .Select(t => (t, t - 1));

            // The lines of the pass with their phrase; a section ends at an end-paragraph or where a drawing showed that a
            // line must start a slide (fixes.NewSlide).
            var passLines = new List<(int Start, int End, int Phrase, bool NewSlide)>();
            for (int p = 0; p < phraseStarts.Count; p++)
            {
                int a = phraseStarts[p], b = p + 1 < phraseStarts.Count ? phraseStarts[p + 1] : tokens.Count;
                var starts = marked ? Fit(a, b) : Fill(a, b);
                if (marked && starts.Count > 1)
                    splits.Add(new PhraseSplit(v + 1, Text(a, b), Text(a, b, starts.Skip(1).ToHashSet())));
                starts = Force(starts, b);
                for (int l = 0; l < starts.Count; l++)
                    passLines.Add((starts[l], l + 1 < starts.Count ? starts[l + 1] : b, marked ? p : passLines.Count,
                        (l == 0 && (p == 0 || slideAfter.Contains(p))) || fixes.NewSlide.Contains(SpotOf(starts[l]))));
            }

            verseSlides.Add(new VerseSlide(v + 1, slide + 1));
            for (int s0 = 0; s0 < passLines.Count;)
            {
                int s1 = s0 + 1;
                while (s1 < passLines.Count && !passLines[s1].NewSlide) s1++;
                var section = passLines.GetRange(s0, s1 - s0);
                foreach (int size in Pair(section.Select(l => l.Phrase).ToList(), linesPerSlide))
                {
                    slide++;
                    foreach (var line in passLines.GetRange(s0, size))
                    {
                        if (moved.TryGetValue(line.Start, out string? why)) warnings.Add(why);
                        lines.Add(new PlanLine(line.Start == 0 ? new Spot(from, Rational.Zero) : tokens[line.Start].Spot, slide, v + 1, Text(line.Start, line.End), line.Phrase, W(line.Start, line.End)));
                    }
                    s0 += size;
                }
            }
        }
        if (unmarked.Count > 0)
            warnings.Add($"No phrase ends are marked in verse pass{(unmarked.Count > 1 ? "es" : "")} {string.Join(", ", unmarked)}: the lines were broken by width, " +
                "at a barline first, then after a rest, then after a long note. Mark the last syllable of each phrase with <end-line/> in its <lyric> " +
                "(<end-paragraph/> where the slide ends too, as before a refrain).");
        int syllables = measures.Sum(m => m.Notes.Count(n => !n.Chord && n.Lyrics.Any(l => l.Text.Length > 0)));
        if (measures.Count >= 4 && syllables > 1 && !MarksWords(measures))
            warnings.Add("Every syllable is syllabic single: the words are not marked, so a phrase split for width may fall inside a word. " +
                "Mark a word's syllables begin, middle and end (single only for a one-syllable word).");
        return new SlidePlan(lines, verseSlides) { Splits = splits, Warnings = warnings.Distinct().ToList(), Unsplit = unsplit };
    }

    /// <summary>The lines of a section paired into slides of one or two lines: the fewest slides, then the fewest slide
    /// breaks between two lines of the same phrase, then the earlier slides full. Returns the line count of each slide.</summary>
    internal static List<int> Pair(IReadOnlyList<int> phrases, int linesPerSlide = LinesPerSlide)
    {
        int m = phrases.Count;
        var best = new (int Slides, int Torn, int Take)[m + 1];
        for (int i = m - 1; i >= 0; i--)
        {
            best[i] = (int.MaxValue, int.MaxValue, 0);
            for (int take = linesPerSlide; take >= 1; take--)
            {
                int j = i + take;
                if (j > m) continue;
                var c = (best[j].Slides + 1, best[j].Torn + (j < m && phrases[j - 1] == phrases[j] ? 1 : 0));
                if (c.CompareTo((best[i].Slides, best[i].Torn)) < 0) best[i] = (c.Item1, c.Item2, take);
            }
        }
        var sizes = new List<int>();
        for (int i = 0; i < m; i += best[i].Take) sizes.Add(best[i].Take);
        return sizes;
    }

    private static List<Token> Tokens(IReadOnlyList<ScoreMeasure> measures, int from, int to)
    {
        var tokens = new List<Token>();
        for (int i = from; i < to; i++)
        {
            // In the order the notes start (a second voice's notes among the first's), as they are sung and drawn.
            foreach (var note in measures[i].Notes.Where(n => !n.Chord).OrderBy(n => n.Onset))
            {
                var lyric = note.Lyrics.FirstOrDefault(l => l.Text.Length > 0);
                tokens.Add(new Token(i, note.Onset, note, lyric.Text is { Length: > 0 } ? lyric.Text : null, lyric.Syllabic ?? "single", lyric.EndLine, lyric.EndParagraph));
            }
        }
        return tokens;
    }

    /// <summary>The line of the plan (index into its Lines) of each syllable of the drawn score, in the order of
    /// <see cref="ScoreLyrics.Texts"/> (bars in order, a bar's notes by onset).</summary>
    internal static int[] SyllableLines(SlidePlan plan, IReadOnlyList<ScoreMeasure> measures)
    {
        var starts = plan.LineStarts;
        static bool Before(Spot a, Spot b) => a.Bar < b.Bar || (a.Bar == b.Bar && a.Offset < b.Offset);
        var result = new List<int>();
        for (int bar = 0; bar < measures.Count; bar++)
            foreach (var note in measures[bar].Notes.Where(n => !n.Chord).OrderBy(n => n.Onset))
            {
                if (!note.Lyrics.Any(l => l.Text.Length > 0)) continue;
                var spot = new Spot(bar, note.Onset);
                int line = -1;
                for (int l = 0; l < starts.Count && !Before(spot, starts[l]); l++) line = l;
                result.Add(line);
            }
        return [.. result];
    }

    /// <summary>Where the note of each syllable of the drawn score starts, in the order of <see cref="ScoreLyrics.Texts"/>.</summary>
    internal static List<Spot> SyllableSpots(IReadOnlyList<ScoreMeasure> measures) =>
        [.. measures.SelectMany((m, bar) => m.Notes.Where(n => !n.Chord && n.Lyrics.Any(l => l.Text.Length > 0)).OrderBy(n => n.Onset).Select(n => new Spot(bar, n.Onset)))];

    /// <summary>True when some syllable of the bars is syllabic begin, middle or end: the words are marked.</summary>
    internal static bool MarksWords(IEnumerable<ScoreMeasure> measures) =>
        measures.SelectMany(m => m.Notes).SelectMany(n => n.Lyrics).Any(l => l.Text.Length > 0 && l.Syllabic is "begin" or "middle" or "end");
}
