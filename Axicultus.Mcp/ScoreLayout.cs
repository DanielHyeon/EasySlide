namespace Axicultus.Mcp;

/// <summary>Where the drawn score breaks: the bars (0-based) that start a line and those that start a slide, and the slide
/// (1-based) each verse pass starts on.</summary>
public sealed record SlidePlan(IReadOnlyList<int> LineStarts, IReadOnlyList<int> SlideStarts, IReadOnlyList<int> VerseSlides);

/// <summary>Line and slide breaks for the projection look: two lines per slide, each verse pass from a new slide, the
/// bars of a verse spread evenly over its lines (no line with one bar left over at the end when a neighbour can give one).</summary>
public static class ScoreLayout
{
    /// <summary>A line holds about this many quarter notes (two bars of 4/4) and this many notes and rests with their
    /// syllables (measured: two bars of sixteenths with 19-20 notes fit a line of the projection page, 22 do not). A bar's
    /// width is the larger of the two shares; a compact line may be half as wide again.</summary>
    public const double QuartersPerLine = 8, NotesPerLine = 20, CompactLine = 1.5;
    public const int LinesPerSlide = 2;

    /// <summary>compact: when a verse would end on a slide with one line, try one line fewer with lines up to
    /// <see cref="CompactLine"/> wide (the caller checks that MuseScore kept it).</summary>
    public static SlidePlan Plan(IReadOnlyList<ScoreMeasure> measures, IReadOnlyList<int> verseStarts, bool compact)
    {
        var lineStarts = new List<int>();
        var slideStarts = new List<int>();
        var verseSlides = new List<int>();
        for (int v = 0; v < verseStarts.Count; v++)
        {
            int from = verseStarts[v], to = v + 1 < verseStarts.Count ? verseStarts[v + 1] : measures.Count;
            if (from >= to) continue;
            // A part of a bar (implicit and short) stays on the line of the bar before it; a pickup with the bar after it.
            var units = new List<(int Start, double Length)>();
            for (int i = from; i < to; i++)
            {
                double length = Math.Max((double)measures[i].Actual.N / measures[i].Actual.D / QuartersPerLine,
                    measures[i].Notes.Count(n => !n.Chord) / NotesPerLine);
                bool glue = units.Count > 0 && (IsPart(measures[i]) || (units.Count == 1 && i == from + 1 && IsPart(measures[from])));
                if (glue) units[^1] = (units[^1].Start, units[^1].Length + length);
                else units.Add((i, length));
            }
            var lengths = units.Select(u => u.Length).ToArray();
            int lines = Greedy(lengths, 1);
            int[]? breaks = compact && lines % LinesPerSlide == 1 && lines > 1 ? Balance(lengths, lines - 1, CompactLine) : null;
            breaks ??= Balance(lengths, lines, 1)!;
            verseSlides.Add(slideStarts.Count + 1);
            for (int l = 0; l < breaks.Length; l++)
            {
                lineStarts.Add(units[breaks[l]].Start);
                if (l % LinesPerSlide == 0) slideStarts.Add(units[breaks[l]].Start);
            }
        }
        return new(lineStarts, slideStarts, verseSlides);
    }

    private static bool IsPart(ScoreMeasure m) => m.Implicit && m.Expected is { } full && m.Actual < full;

    private static int Greedy(double[] lengths, double cap)
    {
        cap = Math.Max(cap, lengths.Max());
        int lines = 1;
        double line = 0;
        foreach (double length in lengths)
        {
            if (line > 0 && line + length > cap + 1e-9) { lines++; line = 0; }
            line += length;
        }
        return lines;
    }

    /// <summary>The first unit of each of <paramref name="lines"/> lines: the longest line as short as possible, then as
    /// few one-bar lines as possible (the last line above all), then lines of even length; null when a line would pass
    /// the cap.</summary>
    internal static int[]? Balance(double[] lengths, int lines, double cap)
    {
        int n = lengths.Length;
        if (lines > n) return null;
        var prefix = new double[n + 1];
        for (int i = 0; i < n; i++) prefix[i + 1] = prefix[i] + lengths[i];
        double Sum(int a, int b) => prefix[b] - prefix[a];

        // g[k, i]: the shortest longest line for the first i units in k lines.
        var g = new double[lines + 1, n + 1];
        for (int k = 0; k <= lines; k++) for (int i = 0; i <= n; i++) g[k, i] = double.PositiveInfinity;
        g[0, 0] = 0;
        for (int k = 1; k <= lines; k++)
            for (int i = k; i <= n; i++)
                for (int j = k - 1; j < i; j++)
                    g[k, i] = Math.Min(g[k, i], Math.Max(g[k - 1, j], Sum(j, i)));
        double longest = g[lines, n];
        if (longest > Math.Max(cap, lengths.Max()) + 1e-9) return null;

        // f[k, i]: (one-bar lines, sum of squares) for the first i units in k lines no longer than the longest.
        var f = new (int Singles, double Squares)[lines + 1, n + 1];
        var from = new int[lines + 1, n + 1];
        for (int k = 0; k <= lines; k++) for (int i = 0; i <= n; i++) f[k, i] = (int.MaxValue, double.PositiveInfinity);
        f[0, 0] = (0, 0);
        for (int k = 1; k <= lines; k++)
            for (int i = k; i <= n; i++)
                for (int j = k - 1; j < i; j++)
                {
                    double s = Sum(j, i);
                    if (s > longest + 1e-9 || f[k - 1, j].Singles == int.MaxValue) continue;
                    (int, double) candidate = (f[k - 1, j].Singles + (i - j == 1 ? 1 : 0), f[k - 1, j].Squares + s * s);
                    bool lastLine = k == lines && i == n;
                    if (lastLine ? Better(candidate, i - j == 1, f[k, i], from[k, i], i) : Less(candidate, f[k, i]))
                    {
                        f[k, i] = candidate;
                        from[k, i] = j;
                    }
                }
        var starts = new int[lines];
        for (int k = lines, i = n; k > 0; k--)
        {
            int j = from[k, i];
            starts[k - 1] = j;
            i = j;
        }
        return starts;
    }

    private static bool Less((int Singles, double Squares) a, (int Singles, double Squares) b) =>
        a.Singles < b.Singles || (a.Singles == b.Singles && a.Squares < b.Squares - 1e-9);

    // The last line: one bar alone there is worse than anything else.
    private static bool Better((int Singles, double Squares) candidate, bool candidateAlone, (int Singles, double Squares) best, int bestFrom, int n)
    {
        if (best.Singles == int.MaxValue) return true;
        bool bestAlone = n - bestFrom == 1;
        if (candidateAlone != bestAlone) return !candidateAlone;
        return Less(candidate, best);
    }
}
