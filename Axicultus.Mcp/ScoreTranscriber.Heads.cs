namespace Axicultus.Mcp;

/// <summary>Where the notes really stand: homr tells it only about.</summary>
internal static partial class ScoreTranscriber
{
    /// <summary>Puts every note of a line of the melody on the note head nearest to homr's place that is at the height of its
    /// pitch (clef G) and looks like it, filled or hollow, in order from left to right.</summary>
    internal static void PutOnHeads(ScorePage page, List<ReadBar> bars, int line, (double Top, double Bottom) staff, double reach)
    {
        var (top, space) = Lines(page, staff);
        double bottom = top + 4 * space;
        var notes = bars.SelectMany((b, i) => b.Notes.Select((note, n) => (Bar: i, Note: n, Is: note))).Where(n => n.Is is { Rest: false, X: not null } && LineOf(bars, n.Bar, n.Note) == line).ToList();
        // For each note the places it may have, each with a cost: its own, and the heads around it.
        // Notes homr put closer than 1.5 spaces apart may stand anywhere between the notes around them (in hymn 207 bar 11
        // homr put three quarters within 43 pixels, the last of them 200 pixels left of its head).
        var xs = notes.Select(n => n.Is.X!.Value).ToList();
        var places = notes.Select((n, k) =>
        {
            double x = xs[k], y = bottom - ("CDEFGAB".IndexOf(n.Is.Step) + 7 * n.Is.Octave - 30) * space / 2;
            int first = k, last = k;
            while (first > 0 && xs[first] - xs[first - 1] < 1.5 * space) first--;
            while (last < xs.Count - 1 && xs[last + 1] - xs[last] < 1.5 * space) last++;
            // (at a line start homr put such notes up to 6 spaces right of their heads, as in hymns 207 bar 13 and 223 bar 9)
            double from = Math.Min(x - reach, first == last ? x - reach : first == 0 ? x - 2 * reach : xs[first - 1] + space / 2),
                to = Math.Max(x + reach, first == last || last == xs.Count - 1 ? x + reach : xs[last + 1] - space / 2), far = Math.Max(reach, (to - from) / 2);
            var found = new List<(double X, double Cost)> { (x, 1.5) };
            var like = Enumerable.Range((int)from, (int)(to - from) + 1).Select(at => (X: at, Like: Like(page, at, y, space, hollow: n.Is.Type is "half" or "whole"))).ToList();
            for (int i = 1; i < like.Count - 1; i++)
                if (like[i].Like > 0.6 && like[i].Like >= like[i - 1].Like && like[i].Like > like[i + 1].Like) found.Add((like[i].X, 2 * (1 - like[i].Like) + Math.Abs(like[i].X - x) / far));
            return found;
        }).ToList();
        if (places.Count == 0) return;
        var cost = new List<double[]> { places[0].Select(p => p.Cost).ToArray() };
        var back = new List<int[]> { new int[places[0].Count] };
        for (int i = 1; i < places.Count; i++)
        {
            var best = places[i].Select(p => Enumerable.Range(0, places[i - 1].Count).Select(k => (K: k, Cost: cost[i - 1][k] + (p.X - places[i - 1][k].X < space ? 3 : 0))).MinBy(k => k.Cost)).ToArray();
            cost.Add([.. best.Select((b, k) => b.Cost + places[i][k].Cost)]);
            back.Add([.. best.Select(b => b.K)]);
        }
        for (int i = places.Count - 1, k = Array.IndexOf(cost[^1], cost[^1].Min()); i >= 0; k = back[i][k], i--)
            bars[notes[i].Bar].Notes[notes[i].Note] = notes[i].Is with { X = places[i][k].X };
    }

    /// <summary>A rest of a line with a syllable under it in most rows of words is a note homr took for a rest (hymns 207 and
    /// 244, 2026-12-22): it becomes the note whose head stands over those syllables, at the height of that head.</summary>
    internal static void SungRests(ScorePage page, List<ReadBar> bars, IReadOnlyList<LyricRow> rows, int line, (double Top, double Bottom) staff, List<string> doubts)
    {
        var (top, space) = Lines(page, staff);
        double bottom = top + 4 * space;
        var under = rows.Where(r => r.Line == line).ToList();
        var all = bars.SelectMany((b, i) => b.Notes.Select((note, n) => (Bar: i, Note: n, Is: note))).Where(n => n.Is.X is not null && LineOf(bars, n.Bar, n.Note) == line).ToList();
        foreach (var rest in all.Where(n => n.Is.Rest))
        {
            // (the letter of each row nearest to the rest, when no note is nearer to it)
            var centres = under.Select(r => r.Centres.Where((c, k) => r.Letters[k] != '\0').Select(c => (double?)c).MinBy(c => Math.Abs(c!.Value - rest.Is.X!.Value)))
                .Where(c => c is { } x && Math.Abs(x - rest.Is.X!.Value) < 3 * space && all.MinBy(n => Math.Abs(n.Is.X!.Value - x)) == rest).Select(c => c!.Value).Order().ToList();
            if (centres.Count < Math.Max(2, (under.Count + 1) / 2)) continue;
            // The highest note another voice has there, as homr read it; else the highest head over the middle of the
            // syllables (the melody's; the others are of the parts under it), from two spaces over the staff to two under it.
            double middle = centres[centres.Count / 2];
            var note = rest.Is.Others.Where(o => Math.Abs(o.X!.Value - middle) < space).MaxBy(o => o.Height) is { } other
                ? rest.Is with { Step = other.Step, Alter = other.Alter, Octave = other.Octave, Accidental = other.Accidental, X = other.X, Y = other.Y, Others = [] }
                : Head(rest.Is, middle);
            if (note is null) continue;
            bars[rest.Bar].Notes[rest.Note] = note;
            doubts.Add($"bar {Number(bars, rest.Bar)}: a rest with words under it was taken for the note {note.Step}{(note.Alter < 0 ? "b" : note.Alter > 0 ? "#" : "")}{note.Octave} printed there: look whether it is so");
        }

        ReadNote? Head(ReadNote rest, double middle)
        {
            double best = 0, at = 0, height = 0;
            bool hollow = rest.Type is "half" or "whole";
            for (double y = top - 2 * space; y <= bottom + 2 * space && (best <= 0.95 || y < height + space / 2); y++)
                for (int x = (int)(middle - space); x <= middle + space; x++)
                    if (Like(page, x, y, space, hollow, 0) is var like && like > best) (best, at, height) = (like, x, y);
            // (a filled head looks so by 1; in the small picture of hymn 134 a darkest place of 0.91 was a sixth too high)
            if (best <= 0.95) return null;
            int index = (int)Math.Round((bottom - height) / (space / 2)) + 30;   // (30: E4 on the bottom line)
            char step = "CDEFGAB"[index % 7];
            // shortcut: the key's sign only, not an accidental earlier in the bar; rare under a rest's place
            int.TryParse(bars[0].Key, out int fifths);
            return rest with { Step = step, Octave = index / 7, Alter = MelodyReading.KeyAlter(fifths, step), X = at, Y = height, Others = [] };
        }
    }

    // How much the picture around a point looks like a note head, 0 to 1 (the best within a third of a space up or down,
    // or within <paramref name="reach"/> spaces).
    private static double Like(ScorePage page, int x, double y, double space, bool hollow, double reach = 1.0 / 3)
    {
        double best = 0;
        for (double dy = -space * reach; dy <= space * reach; dy++)
        {
            int inside = 0, ink = 0, edge = 0, edgeInk = 0;
            for (int v = (int)(-0.45 * space); v <= 0.45 * space; v++)
                for (int u = (int)(-0.6 * space); u <= 0.6 * space; u++)
                {
                    // (a head is an oval that leans to the right)
                    double across = (u + 0.35 * v) / (0.6 * space), up = v / (0.45 * space), far = across * across + up * up;
                    if (far > 1) continue;
                    int px = x + u, py = (int)Math.Round(y + dy) + v;
                    bool dark = px >= 0 && px < page.Width && py >= 0 && py < page.Height && page.Pixels[py * page.Width + px] < 170;
                    if (hollow && far > 0.45) { edge++; if (dark) edgeInk++; }
                    else if (!hollow || far < 0.25) { inside++; if (dark) ink++; }
                }
            double like = inside == 0 ? 0 : hollow ? edgeInk / (double)edge * (1 - ink / (double)inside * 0.7) : ink / (double)inside;
            if (like > best) best = like;
        }
        return best;
    }

    // The top line and the space of a staff, where the five rows with the most ink are.
    private static (double Top, double Space) Lines(ScorePage page, (double Top, double Bottom) staff)
    {
        double about = (staff.Bottom - staff.Top) / 4;
        int from = Math.Max(0, (int)(staff.Top - about)), to = Math.Min(page.Height, (int)(staff.Bottom + about) + 1);
        var ink = Enumerable.Range(from, to - from).Select(y => (double)page.Pixels.AsSpan(y * page.Width, page.Width).ToArray().Count(p => p < 190)).ToArray();
        var best = (Sum: -1.0, Bottom: staff.Bottom, Space: about);
        for (double space = 0.92 * about; space <= 1.08 * about; space += 0.1)
            for (double bottom = staff.Bottom - 0.6 * about; bottom <= staff.Bottom + 0.6 * about; bottom += 0.5)
            {
                double sum = Enumerable.Range(0, 5).Sum(k => (int)Math.Round(bottom - k * space) - from is var row && row >= 0 && row < ink.Length ? ink[row] : 0);
                if (sum > best.Sum) best = (sum, bottom, space);
            }
        return (best.Bottom - 4 * best.Space, best.Space);
    }
}
