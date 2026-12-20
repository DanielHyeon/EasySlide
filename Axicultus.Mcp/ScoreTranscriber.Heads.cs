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
        var places = notes.Select(n =>
        {
            double x = n.Is.X!.Value, y = bottom - ("CDEFGAB".IndexOf(n.Is.Step) + 7 * n.Is.Octave - 30) * space / 2;
            var found = new List<(double X, double Cost)> { (x, 1.5) };
            var like = Enumerable.Range((int)(x - reach), (int)(2 * reach) + 1).Select(at => (X: at, Like: Like(page, at, y, space, hollow: n.Is.Type is "half" or "whole"))).ToList();
            for (int i = 1; i < like.Count - 1; i++)
                if (like[i].Like > 0.6 && like[i].Like >= like[i - 1].Like && like[i].Like > like[i + 1].Like) found.Add((like[i].X, 2 * (1 - like[i].Like) + Math.Abs(like[i].X - x) / reach));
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

    // How much the picture around a point looks like a note head, 0 to 1 (the best within a third of a space up or down).
    private static double Like(ScorePage page, int x, double y, double space, bool hollow)
    {
        double best = 0;
        for (double dy = -space / 3; dy <= space / 3; dy++)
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
