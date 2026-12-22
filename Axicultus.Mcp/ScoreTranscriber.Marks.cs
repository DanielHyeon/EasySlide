using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Axicultus.Mcp;

/// <summary>A sign or word beside a staff that says how the song is sung, and where in the page it stands. Name: segno,
/// coda, the letters of a dynamic (mf), cresc. or dim., a hairpin as &lt; or &gt;, or the words of a jump (D.C. al Fine).</summary>
internal sealed record ScoreMark(string Name, int Line, double Left, double Right, double Top, double Bottom)
{
    public double Centre => (Left + Right) / 2;
    /// <summary>It stands at the end of what is sung before it, not at the start of what comes.</summary>
    public bool AtEnd => Name is "Fine" or "To Coda" || Name.StartsWith("D.", StringComparison.Ordinal);
    public bool Loudness => !AtEnd && Name is not ("segno" or "coda" or "Coda");
}

/// <summary>The marks of the singing order and the dynamics (a100): the signs by their shape, the words by the OCR.</summary>
internal static partial class ScoreTranscriber
{
    // Their SMuFL glyphs in Bravura.
    private static readonly (string Name, int Code)[] SignCodes = [("segno", 0xe047), ("coda", 0xe048), ("p", 0xe520), ("pp", 0xe52b), ("ppp", 0xe52a), ("mp", 0xe52c), ("mf", 0xe52d),
        ("f", 0xe522), ("ff", 0xe52f), ("fff", 0xe530), ("sf", 0xe536), ("sfz", 0xe539), ("fp", 0xe534)];

    private const int Cells = 24, Samples = 3;

    private static readonly Lazy<List<(string Name, double Shape, double Height, double[] Grid)>> KnownSigns = new(() => [.. SignCodes.Select(s =>
    {
        var outline = OwnScore.Outline(s.Code);
        var box = outline.Bounds;
        return (s.Name, box.Width / box.Height, box.Height / 10, Grid((x, y) => outline.FillContains(new System.Windows.Point(box.Left + x * box.Width, box.Top + y * box.Height))));
    })]);

    // How much ink is where in a sign's box, whatever its size, a little blurred; made so that the product of two is 1 for the same sign.
    private static double[] Grid(Func<double, double, bool> ink)
    {
        const int n = Cells * Samples;
        var cells = new double[Cells, Cells];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) if (ink((x + 0.5) / n, (y + 0.5) / n)) cells[y / Samples, x / Samples]++;
        double[] weights = [1, 4, 6, 4, 1];
        for (int way = 0; way < 2; way++)
        {
            var soft = new double[Cells, Cells];
            for (int y = 0; y < Cells; y++) for (int x = 0; x < Cells; x++) for (int k = -2; k <= 2; k++)
                soft[x, y] += weights[k + 2] * cells[y, Math.Clamp(x + k, 0, Cells - 1)];   // (turned: the second time goes the other way)
            cells = soft;
        }
        var grid = cells.Cast<double>().ToArray();
        double mean = grid.Average(), size = Math.Sqrt(grid.Sum(g => (g - mean) * (g - mean)));
        return [.. grid.Select(g => (g - mean) / Math.Max(size, 1e-9))];
    }

    /// <summary>The segnos, codas, dynamics and hairpins between two heights. Measured on all 645 hymns (2026-12-21): what is
    /// a sign is at least 0.8 like it, and nothing else more than 0.625 (a segno: 0.5, a coda: 0.723). With <paramref name="onStaff"/> the
    /// lower height is the top line of a staff, and a dynamic may stand on it (a real sheet: 0.78 and more; else up to 0.65).</summary>
    internal static List<ScoreMark> Signs(ScorePage page, int line, double top, double bottom, double space, bool onStaff = false)
    {
        int up = Math.Max(0, (int)top), high = Math.Min(page.Height, (int)bottom) - up;
        if (high < space) return [];
        var dark = new bool[page.Width, high];
        for (int x = 0; x < page.Width; x++) for (int y = 0; y < high; y++) dark[x, y] = page.Pixels[(up + y) * page.Width + x] < 190;   // (thin strokes of small signs are grey)
        var all = ScorePage.Parts(dark).Where(p => p.Points.Count >= 4 && p.Top > 0 && p.Bottom - p.Top < 5 * space).ToList();
        var parts = all.Where(p => p.Bottom < high).ToList();
        var found = parts.Select(p => (Name: Hairpin(p, space), p)).Where(h => h.Name is not null).Select(h => new ScoreMark(h.Name!, line, h.p.Left, h.p.Right, up + h.p.Top, up + h.p.Bottom)).ToList();

        // The parts of one sign: they overlap (a segno: a chord symbol may stand close to it), or stand side by side on one line (mf; one digit alone looks like a coda).
        var groups = parts.Where(p => p.Right - p.Left < 8 * space).ToList();
        foreach (var (reach, touching) in new[] { (0, false), (0.3 * space, false), (0.3 * space, true) })
        {
            if (touching && !onStaff) break;
            // (a syllable of the line above may stand right over such a dynamic: no part of it)
            if (touching) groups = [.. all.Where(p => p.Right - p.Left < 8 * space && !found.Any(f => p.Left < f.Right && f.Left < p.Right && up + p.Top < f.Bottom && f.Top < up + p.Bottom))];
            for (int i = 0; i < groups.Count; i++)
                for (int j = 0; j < groups.Count; j++)
                {
                    var (a, b) = (groups[i], groups[j]);
                    int apart = Math.Max(a.Left, b.Left) - Math.Min(a.Right, b.Right), over = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
                    if (i == j || apart >= reach || over <= (touching ? 0 : -0.1 * space) || (apart >= 0 && over <= 0.5 * Math.Min(a.Bottom - a.Top, b.Bottom - b.Top))) continue;
                    groups[i] = (Math.Min(a.Left, b.Left), Math.Max(a.Right, b.Right), Math.Min(a.Top, b.Top), Math.Max(a.Bottom, b.Bottom), [.. a.Points, .. b.Points]);
                    groups.RemoveAt(j);
                    i = -1;
                    break;
                }
            foreach (var group in groups.ToList())
            {
                double wide = group.Right - group.Left, tall = group.Bottom - group.Top;
                if (tall < 0.9 * space || wide < 0.5 * space || (touching && group.Bottom < high)) continue;
                var points = group.Points.ToHashSet();
                (string Name, double Like) Best(double tall)
                {
                    double[]? grid = null;
                    return KnownSigns.Value.Where(s => wide / tall / s.Shape is > 0.72 and < 1.39 && tall / space / s.Height < 1.5 && tall / space / s.Height > (s.Name is "segno" or "coda" ? 0.3 : 0.55))
                        .Select(s => (s.Name, Like: s.Grid.Zip(grid ??= Grid((x, y) => points.Contains((group.Left + (int)(x * wide), group.Top + (int)(y * tall)))), (a, b) => a * b).Sum())).DefaultIfEmpty().MaxBy(s => s.Like);
                }
                // (the foot of one that stands on the staff is cut off: up to 0.3 spaces)
                var (name, like) = new[] { 0, 0.15, 0.3 }.Take(touching ? 3 : 1).Select(cut => Best(tall + cut * space)).MaxBy(b => b.Like);
                if (like <= (name switch { "segno" => 0.65, "coda" => 0.76, _ => 0.7 }) || (reach == 0 && name != "segno") || (touching && name is "segno" or "coda")) continue;
                found.Add(new(name, line, group.Left, group.Right, up + group.Top, up + group.Bottom));
                groups.Remove(group);
            }
        }
        return found;
    }

    // "<" or ">": two thin straight lines that meet at one end.
    private static string? Hairpin((int Left, int Right, int Top, int Bottom, List<(int X, int Y)> Points) part, double space)
    {
        int wide = part.Right - part.Left;
        if (wide < 3 * space || part.Bottom - part.Top > 2.5 * space) return null;
        var columns = part.Points.GroupBy(p => p.X).OrderBy(g => g.Key).Select(g => (High: g.Max(p => p.Y) - g.Min(p => p.Y) + 1.0, Ink: g.Count())).ToList();
        double first = columns.Take(wide / 10).Average(c => c.High), last = columns.TakeLast(wide / 10).Average(c => c.High);
        if (Math.Min(first, last) > 0.5 * space || Math.Max(first, last) < 0.5 * space + Math.Min(first, last)) return null;
        double At(int x) => first + (last - first) * (x - wide / 20.0) / (0.9 * wide);
        return columns.Select((c, x) => c.Ink <= 0.5 * space && Math.Abs(c.High - At(x)) < 0.25 * space).Count(ok => ok) < 0.9 * wide ? null : last > first ? "<" : ">";
    }

    // (the OCR reads the S of D.S. also as 5 or $; after D.S. or D.C. no word but "al ..." may stand: D.S. Bortniansky is a name)
    [GeneratedRegex(@"(?<![A-Za-z.])(?:D\s?[.,]?\s?([CS5$])\s?[.,]?|[Dd]a\s*([Cc])apo|[Dd]al?\s*([Ss])egno)\s*[aA][lL1I]\.?\s*(?:(F)(?:ine|INE)|(?:C)(?:oda|ODA))")] private static partial Regex JumpAl();
    [GeneratedRegex(@"(?<![A-Za-z.])(?:D\s?[.,]\s?([CS5$])\s?[.,]?|[Dd]a\s*([Cc])apo|[Dd]al?\s*([Ss])egno)(?![a-z])(?!\s*(?:\p{L}\p{Ll}{2}|[\d(.]))")] private static partial Regex Jump();
    [GeneratedRegex(@"(?<![A-Za-z])F(?:[iIl1][nm]e|INE)(?![A-Za-z])")] private static partial Regex FineWord();
    [GeneratedRegex(@"(?<![A-Za-z])T[oO0]\s*C(?:[oO0]da|ODA)")] private static partial Regex ToCodaWord();
    [GeneratedRegex(@"(?<![A-Za-z])T[oO](?![A-Za-z])")] private static partial Regex ToWord();
    [GeneratedRegex(@"(?<![A-Za-z])C(?:[oO0]da|ODA)(?![a-z])")] private static partial Regex CodaWord();
    [GeneratedRegex(@"(?<![A-Za-z])cresc")] private static partial Regex Louder();
    [GeneratedRegex(@"(?<![A-Za-z#♯♭])(?:dim(?![0-9a-hj-z])|decresc)")] private static partial Regex Softer();

    /// <summary>The marks among the words the OCR read in one strip beside a staff; heights are counted from the strip's top.</summary>
    internal static List<ScoreMark> Words(IEnumerable<TextBox> read, int line, double space)
    {
        var found = new List<ScoreMark>();
        foreach (var text in Joined(read, space))
        {
            string left = text.Text;
            double wide = text.Width / Math.Max(1, text.Text.Length);
            void Take(Regex regex, Func<Match, string> name)
            {
                foreach (Match m in regex.Matches(left))
                {
                    found.Add(new(name(m), line, text.X + m.Index * wide, text.X + (m.Index + m.Length) * wide, text.Y, text.Y + text.Height));
                    left = left.Remove(m.Index, m.Length).Insert(m.Index, new string('_', m.Length));
                }
            }
            static string Back(Match m) => (m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value) is "C" or "c" ? "D.C." : "D.S.";
            Take(JumpAl(), m => Back(m) + (m.Groups[4].Success ? " al Fine" : " al Coda"));
            Take(Jump(), Back);
            Take(ToCodaWord(), _ => "To Coda");
            Take(FineWord(), _ => "Fine");
            Take(CodaWord(), _ => "Coda");
            Take(ToWord(), _ => "To");
            Take(Louder(), _ => "cresc.");
            Take(Softer(), _ => "dim.");
        }
        return found;
    }

    // What the OCR read apart but stands close together is one text.
    private static List<TextBox> Joined(IEnumerable<TextBox> read, double space)
    {
        var all = new List<TextBox>();
        foreach (var t in read.OrderBy(t => t.X))
        {
            int at = all.FindIndex(a => t.X - a.X - a.Width < space && Math.Min(t.Y + t.Height, a.Y + a.Height) - Math.Max(t.Y, a.Y) > 0.5 * Math.Min(t.Height, a.Height));
            if (at < 0) all.Add(t);
            else
            {
                var a = all[at];
                double top = Math.Min(a.Y, t.Y);
                all[at] = new($"{a.Text} {t.Text}", a.X, top, Math.Max(a.X + a.Width, t.X + t.Width) - a.X, Math.Max(a.Y + a.Height, t.Y + t.Height) - top);
            }
        }
        return all;
    }

    /// <summary>The marks that stand for themselves: one found beside two staffs belongs to the nearer, and a coda sign beside
    /// "To", "To Coda", "al Coda" or "Coda" is part of it. Without a To Coda the first of two coda signs is one; without a
    /// D.S. the last of two segnos is.</summary>
    internal static List<ScoreMark> Settled(IEnumerable<ScoreMark> found, Func<ScoreMark, double> far, double space)
    {
        var marks = new List<ScoreMark>();
        foreach (var mark in found.OrderBy(far))
            if (!marks.Any(m => m.Line != mark.Line && m.Left < mark.Right && mark.Left < m.Right && m.Top < mark.Bottom && mark.Top < m.Bottom)) marks.Add(mark);
        foreach (var word in marks.Where(m => m.Name is "To" or "Coda" || m.Name.EndsWith(" Coda", StringComparison.Ordinal)).ToList())
        {
            var sign = marks.Where(m => m.Name == "coda" && m.Line == word.Line && m.Left - word.Right < 3 * space && word.Left - m.Right < 3 * space).MinBy(m => Math.Abs(m.Centre - word.Centre));
            if (word.Name == "Coda" ? sign is not null : word.Name == "To") marks.Remove(word);
            if (sign is null || word.Name == "Coda") continue;
            marks.Remove(sign);
            if (word.Name == "To") marks.Add(word with { Name = "To Coda", Left = Math.Min(word.Left, sign.Left), Right = Math.Max(word.Right, sign.Right) });
        }
        marks = [.. marks.OrderBy(m => m.Line).ThenBy(m => m.Left)];
        var codas = marks.Where(m => m.Name is "coda" or "Coda").ToList();
        if (codas.Count > 1 && marks.All(m => m.Name != "To Coda")) marks[marks.IndexOf(codas[0])] = codas[0] with { Name = "To Coda" };
        var segnos = marks.Where(m => m.Name == "segno").ToList();
        if (segnos.Count > 1 && !marks.Any(m => m.Name.StartsWith("D.S.", StringComparison.Ordinal))) marks[marks.IndexOf(segnos[^1])] = segnos[^1] with { Name = "D.S." };
        return marks;
    }

    /// <summary>The marks of the MusicXML, before and after the notes they stand at, and the notes before which a bar is cut in two: where
    /// one printed half in one line and half in the next goes on at a jump.</summary>
    internal sealed class PlacedMarks
    {
        public Dictionary<(int Bar, int Note), List<XElement>> Before { get; } = [];
        public Dictionary<(int Bar, int Note), List<XElement>> After { get; } = [];
        public HashSet<(int Bar, int Note)> Cuts { get; } = [];
    }

    // (not the number of a verse read with its first words)
    [GeneratedRegex(@"^[12]\.(?!\d|\s*[가-힣])")] private static partial Regex EndingNumber();

    // The 1. and 2. endings by the numbers the OCR read over the staffs: homr misses most of them. A 1. is an ending only when a
    // 2. follows it in another bar (else it numbers a verse), and the song goes back from its end, unless a D.C. or D.S. there does it.
    private static void PutEndings(List<ReadBar> bars, List<(string Number, int Line, double X)> numbers, PlacedMarks marks, double space, List<string> doubts)
    {
        var at = numbers.Select(n => (n.Number, Bar: Enumerable.Range(0, bars.Count).Where(b => bars[b].Notes.Where((note, i) => note.X >= n.X - space && LineOf(bars, b, i) == n.Line).Any()).DefaultIfEmpty(-1).First()))
            .Where(n => n.Bar >= 0).OrderBy(n => n.Bar).ThenBy(n => n.Number).ToList();
        foreach (var ((number, first), (next, second)) in at.Zip(at.Skip(1)))
        {
            if (number != "1" || next != "2" || second <= first || second - first > 8) continue;
            if (marks.After.Any(a => a.Key.Bar >= first && a.Key.Bar < second && a.Value.Any(d => d.Value.StartsWith("D.", StringComparison.Ordinal)))) continue;
            for (int b = first; b <= second; b++) (bars[b].EndingStart, bars[b].EndingStop) = (null, null);
            (bars[first].EndingStart, bars[second - 1].EndingStop, bars[second - 1].RepeatEnd) = ("1", ("1", "stop"), true);
            (bars[second].EndingStart, bars[second].EndingStop) = ("2", ("2", "discontinue"));
            doubts.Add($"a 1. ending from bar {Number(bars, first)} with a repeat at its end and a 2. ending from bar {Number(bars, second)} were read: look where the song goes back to, and how long the 2. ending is");
        }
    }

    private static PlacedMarks PutAtNotes(ScorePage page, List<ReadBar> bars, List<ScoreMark> marks, IReadOnlyList<(double Top, double Bottom)?> staffOf, double space, List<string> doubts)
    {
        var placed = new PlacedMarks();
        static void Add(Dictionary<(int, int), List<XElement>> to, (int, int) at, XElement type)
        {
            if (!to.TryGetValue(at, out var all)) to[at] = all = [];
            all.Add(new("direction", new XAttribute("placement", "above"), new XElement("direction-type", type)));
        }
        var (order, loud) = (new List<string>(), new List<string>());
        foreach (var group in marks.GroupBy(m => m.Line))
        {
            var notes = bars.SelectMany((b, i) => b.Notes.Select((note, n) => (Bar: i, Note: n, note.X))).Where(n => n.X is not null && LineOf(bars, n.Bar, n.Note) == group.Key).ToList();
            if (notes.Count == 0 || staffOf[group.Key] is not { } staff) continue;
            // The bars of the line, each with its first and last note there and the bar line after it.
            var here = notes.GroupBy(n => n.Bar).Select(g => (Bar: g.Key, First: g.First(), Last: g.Last())).ToList();
            var lines = here.Select((h, i) => BarLine(page, staff, h.Last.X!.Value + 0.8 * space, i + 1 < here.Count ? here[i + 1].First.X!.Value - 0.8 * space : page.Width)).ToList();
            foreach (var mark in group)
            {
                if (mark.Name is "<" or ">")
                {
                    var (from, to) = (notes.FindIndex(n => n.X > mark.Left - space), notes.FindLastIndex(n => n.X < mark.Right));
                    if (from < 0 || to <= from) continue;
                    XElement Wedge(string type) => new("wedge", new XAttribute("type", type), new XAttribute("number", 1));
                    Add(placed.Before, (notes[from].Bar, notes[from].Note), Wedge(mark.Name == "<" ? "crescendo" : "diminuendo"));
                    Add(placed.After, (notes[to].Bar, notes[to].Note), Wedge("stop"));
                    loud.Add($"{mark.Name} from bar {Number(bars, notes[from].Bar)}");
                }
                else if (mark.Loudness)
                {
                    var note = notes.MinBy(n => Math.Abs(n.X!.Value - mark.Centre));
                    Add(placed.Before, (note.Bar, note.Note), mark.Name.EndsWith('.') ? new("words", new XAttribute("font-style", "italic"), mark.Name) : new("dynamics", new XElement(mark.Name)));
                    loud.Add($"{mark.Name} in bar {Number(bars, note.Bar)}");
                }
                else if (mark.AtEnd)
                {
                    // At the last bar line it touches; else at the end of the bar it stands over.
                    int at = lines.FindLastIndex(x => x > mark.Left - 1.5 * space && x < mark.Right + 1.5 * space);
                    if (at < 0) at = lines.FindIndex(x => x > mark.Centre);
                    var (bar, last) = (here[at < 0 ? ^1 : at].Bar, here[at < 0 ? ^1 : at].Last.Note);
                    Add(placed.After, (bar, last), new("words", mark.Name));
                    if (last + 1 < bars[bar].Notes.Count) placed.Cuts.Add((bar, last + 1));
                    order.Add($"{mark.Name} at the end of bar {Number(bars, bar)}");
                }
                else
                {
                    // Over the bar line before its bar, the first note, or between them.
                    int at = Enumerable.Range(0, here.Count).MinBy(i => Math.Max(Math.Max(0, (i == 0 ? 0 : lines[i - 1]) - mark.Centre), mark.Centre - here[i].First.X!.Value));
                    var (bar, first) = (here[at].Bar, here[at].First.Note);
                    Add(placed.Before, (bar, first), mark.Name == "Coda" ? new("words", mark.Name) : new(mark.Name));
                    if (first > 0) placed.Cuts.Add((bar, first));
                    order.Add($"{mark.Name} at {(first > 0 ? "the new line inside" : "the start of")} bar {Number(bars, bar)}");
                }
            }
        }
        if (order.Count > 0) doubts.Add($"marks of the singing order were read: {string.Join(", ", order)}: look whether these and no others are printed, and there");
        if (loud.Count > 0) doubts.Add($"dynamics were read: {string.Join(", ", loud)}: look whether they are printed so");
        return placed;
    }

    // The column between two places that is darkest over the whole height of the staff (the last of them).
    private static double BarLine(ScorePage page, (double Top, double Bottom) staff, double from, double to)
    {
        int Dark(int x) => Enumerable.Range((int)staff.Top, (int)(staff.Bottom - staff.Top)).Count(y => page.Pixels[y * page.Width + x] < 170);
        int left = Math.Clamp((int)from, 0, page.Width - 1);
        return Enumerable.Range(left, Math.Max(1, Math.Min(page.Width, (int)to) - left)).Reverse().MaxBy(Dark);
    }
}
