using System.Text.RegularExpressions;

namespace Axicultus.Mcp;

/// <summary>A lyric row under one line of the melody: the middle of each syllable and the letter the OCR read there ('\0':
/// none), and all it read in the row.</summary>
internal sealed record LyricRow(int Line, int Number, IReadOnlyList<double> Centres, IReadOnlyList<char> Letters, string Read);

/// <summary>Where the words go: the song they are from, and the note each syllable stands under.</summary>
internal static partial class ScoreTranscriber
{
    /// <summary>The song whose words share the most pairs of neighbouring syllables with what the OCR read, when that is
    /// more than half of them.</summary>
    internal static (SongLyrics Lyrics, string Title, string Text)? FindSong(IReadOnlyList<LyricRow> rows, IReadOnlyList<(string Title, string Lyrics)> songs)
    {
        var read = rows.SelectMany(r => r.Read.Zip(r.Read.Skip(1))).ToList();
        if (read.Count < 6) return null;
        int length = rows.Sum(r => r.Read.Length);
        (SongLyrics, string, string)? best = null;
        double most = 0.5;
        foreach (var (title, lyrics) in songs)
        {
            var text = lyrics.Where(IsHangul).ToList();
            var pairs = text.Zip(text.Skip(1)).ToHashSet();
            // (of two songs with the same words, the one as long as what was read)
            double share = read.Count(pairs.Contains) / (double)read.Count - 0.0001 * Math.Abs(text.Count - length);
            if (share > most && SongLyrics.Parse(title, lyrics) is { } parsed) (most, best) = (share, (parsed, title, lyrics));
        }
        return best;
    }

    /// <summary>The song's verses with the words printed where they differ from the song database's (another edition, as
    /// 내 for 나의 in hymn 178): a stretch of up to 4 letters between two or more the same on both sides, where the OCR read
    /// one letter more, each in a cell of its own, or two syllables printed contracted (향기론 for 향기로운). A letter read for
    /// another of the same count is taken for a misreading (in 25 hymns 25 of 29 were), and so is a letter the OCR did not read.</summary>
    internal static SongLyrics Printed(SongLyrics lyrics, IReadOnlyList<LyricRow> rows, List<string> doubts)
    {
        int verses = rows.Count == 0 ? 0 : rows.GroupBy(r => r.Line).Max(g => g.Count());
        var lines = rows.GroupBy(r => r.Line).Where(g => g.Count() > 1 || verses == 1).Select(g => g.Key).ToHashSet();
        var result = new List<IReadOnlyList<Syllable>>();
        for (int v = 0; v < lyrics.Verses.Count; v++)
        {
            var song = lyrics.Verses[v];
            // The letters read in the verse's rows, each with its row and cell.
            var read = rows.Where(r => r.Number == v && lines.Contains(r.Line)).OrderBy(r => r.Line)
                .SelectMany(r => r.Letters.Select((c, k) => (Letter: c, Row: r.Line, Cell: k)).Where(c => c.Letter != '\0')).ToList();
            string d = string.Concat(song.Select(s => s.Text)), o = new([.. read.Select(c => c.Letter)]);
            var blocks = Blocks(d, o);
            var verse = new List<Syllable>();
            var changes = new List<string>();
            for (int n = 0; n < blocks.Count; n++)
            {
                var (equal, i, j, x, y) = blocks[n];
                bool between = n > 0 && blocks[n - 1] is { Equal: true } b && b.To - b.From >= 2 && n + 1 < blocks.Count && blocks[n + 1] is { Equal: true } a && a.To - a.From >= 2;
                if (equal || !between || j - i > 4 || y - x > 4 || j - i == y - x) { verse.AddRange(song.Skip(i).Take(j - i)); continue; }
                var piece = new List<Syllable>();
                int contracted = 0, other = 0;
                foreach (var (same, p, q, r, s) in Ops(d[i..j], o[x..y]))
                {
                    string ours = d[(i + p)..(i + q)], printed = o[(x + r)..(x + s)];
                    var cells = read.GetRange(x + r, s - r);
                    bool apart = cells.Any(c => c.Row != cells[0].Row || c.Cell != cells[0].Cell + cells.IndexOf(c));
                    // (a letter added that repeats the song's around it is a repeat written out; fewer letters only where
                    // no cell between the letters around them is empty: else the OCR read two syllables as one)
                    bool repeat = ours.Length == 0 && (d.AsSpan(i + p).StartsWith(printed) || d[..(i + p)].EndsWith(printed, StringComparison.Ordinal));
                    bool tight = printed.Length > ours.Length || (x + r > 0 && x + s < read.Count && read[x + r - 1].Row == read[x + s].Row && read[x + s].Cell - read[x + r - 1].Cell - 1 == printed.Length);
                    if (same || printed.Length == 0 || printed.Length == ours.Length || apart || repeat || !tight) { piece.AddRange(song.Skip(i + p).Take(q - p)); continue; }
                    if (Contracted(ours, printed)) contracted++; else other++;
                    if (ours.Length > 0)
                        piece.AddRange(printed.Select((c, k) => new Syllable(c.ToString(), k == 0 && song[i + p].Begins, k == printed.Length - 1 && song[i + q - 1].Ends, k == printed.Length - 1 && song[i + q - 1].Line)));
                    else if (printed.Length == 1 && (piece.Count > 0 || verse.Count > 0))
                    {
                        // (one letter added is a particle of the word before, as 도 in 죽음도)
                        var list = piece.Count > 0 ? piece : verse;
                        var before = list[^1];
                        list[^1] = before with { Ends = false, Line = false };
                        piece.Add(new(printed, false, before.Ends, before.Line));
                    }
                    else piece.AddRange(printed.Select((c, k) => new Syllable(c.ToString(), k == 0, k == printed.Length - 1)));
                }
                // (one letter more in all, or words contracted as printed: other letters fewer can be two syllables printed close
                // together and read as one, as 겨워 read 위)
                if (piece.Count != j - i + 1 && !(other == 0 && piece.Count == j - i - contracted)) piece = [.. song.Skip(i).Take(j - i)];
                else if (piece.Count != j - i || !piece.Select(s => s.Text).SequenceEqual(song.Skip(i).Take(j - i).Select(s => s.Text)))
                    changes.Add(i == j ? $"{string.Concat(piece.Select(s => s.Text))} added after {d[(i - 2)..i]}" : $"{string.Concat(piece.Select(s => s.Text))} for {d[i..j]}");
                verse.AddRange(piece);
            }
            if (changes.Count > 0) doubts.Add($"verse {v + 1}: the words printed differ from the song database's and are written: {string.Join(", ", changes)}");
            result.Add(verse);
        }
        return lyrics with { Verses = result };

        // (stretches apart by fewer than 2 equal letters are one)
        static List<(bool Equal, int From, int To, int ReadFrom, int ReadTo)> Blocks(string d, string o)
        {
            var blocks = new List<(bool Equal, int From, int To, int ReadFrom, int ReadTo)>();
            foreach (var op in Ops(d, o))
            {
                if (blocks.Count > 0 && !blocks[^1].Equal && (!op.Same || op.To - op.From < 2)) blocks[^1] = (false, blocks[^1].From, op.To, blocks[^1].ReadFrom, op.ReadTo);
                else if (!op.Same && blocks.Count >= 2 && blocks[^1] is { Equal: true } e && e.To - e.From < 2 && !blocks[^2].Equal)
                {
                    blocks.RemoveAt(blocks.Count - 1);
                    blocks[^1] = (false, blocks[^1].From, op.To, blocks[^1].ReadFrom, op.ReadTo);
                }
                else blocks.Add(op);
            }
            return blocks;
        }
    }

    // Two syllables printed as one, as 향기로운 as 향기론 or 마음 as 맘: the first's sounds with the second's last, the
    // second beginning with the silent ㅇ.
    private static bool Contracted(string ours, string printed)
    {
        if (ours.Length != 2 || printed.Length != 1 || !ours.All(IsSyllable) || !IsSyllable(printed[0])) return false;
        int first = ours[0] - 0xAC00, second = ours[1] - 0xAC00, one = printed[0] - 0xAC00;
        return first % 28 == 0 && second / 588 == 11 && second % 28 != 0 && one == first + second % 28;
        static bool IsSyllable(char c) => c is >= '\uAC00' and <= '\uD7A3';
    }

    // The two texts matched letter by letter, most letters in common (longest common subsequence): runs the same and runs not.
    private static List<(bool Same, int From, int To, int ReadFrom, int ReadTo)> Ops(string a, string b)
    {
        var common = new int[a.Length + 1, b.Length + 1];
        for (int i = a.Length - 1; i >= 0; i--)
            for (int j = b.Length - 1; j >= 0; j--)
                common[i, j] = a[i] == b[j] ? common[i + 1, j + 1] + 1 : Math.Max(common[i + 1, j], common[i, j + 1]);
        var ops = new List<(bool Same, int From, int To, int ReadFrom, int ReadTo)>();
        void Add(bool same, int i, int j)
        {
            if (ops.Count > 0 && ops[^1].Same == same) ops[^1] = (same, ops[^1].From, i, ops[^1].ReadFrom, j);
            else ops.Add((same, ops.Count == 0 ? 0 : ops[^1].To, i, ops.Count == 0 ? 0 : ops[^1].ReadTo, j));
        }
        for (int i = 0, j = 0; i < a.Length || j < b.Length;)
        {
            if (i < a.Length && j < b.Length && a[i] == b[j]) Add(true, ++i, ++j);
            else if (j < b.Length && (i == a.Length || common[i, j + 1] >= common[i + 1, j])) Add(false, i, ++j);
            else Add(false, ++i, j);
        }
        return ops;
    }

    /// <summary>The words as the OCR read them: row 1 of every line is verse 1, and so on; a line with one row in a song
    /// of several is the refrain.</summary>
    private static SongLyrics FromRows(IReadOnlyList<LyricRow> rows)
    {
        int verses = rows.Count == 0 ? 1 : rows.GroupBy(r => r.Line).Max(g => g.Count());
        var alone = rows.GroupBy(r => r.Line).Where(g => g.Count() == 1 && verses > 1).Select(g => g.Key).ToHashSet();
        static List<Syllable> Read(IEnumerable<LyricRow> of) => [.. of.OrderBy(r => r.Line).SelectMany(r => r.Read.Select((c, i) =>
            new Syllable(c.ToString(), i == 0, i == r.Read.Length - 1, i == r.Read.Length - 1)))];
        return new("", [.. Enumerable.Range(0, verses).Select(v => Read(rows.Where(r => r.Number == v && !alone.Contains(r.Line)))).Where(v => v.Count > 0)],
            Read(rows.Where(r => alone.Contains(r.Line))));
    }

    /// <summary>For each lyric row the note of the melody (bar, note) each of its syllables stands under, with its letter.</summary>
    internal static List<(LyricRow Row, List<((int Bar, int Note) At, char Letter)> Under)> Under(List<ReadBar> bars, IReadOnlyList<LyricRow> rows, double rowHeight)
    {
        var result = new List<(LyricRow, List<((int, int), char)>)>();
        var struck = Struck(bars).ToHashSet();
        foreach (var line in rows.GroupBy(r => r.Line))
        {
            // (Away and Skip: what it costs, in letters, to put a syllable on a note that is tied or slurred to the one before,
            // and to put none on another)
            var notes = new List<((int Bar, int Note) At, double X, double Away, double Skip)>();
            for (int b = 0; b < bars.Count; b++)
                for (int n = 0; n < bars[b].Notes.Count; n++)
                    if (bars[b].Notes[n] is { Rest: false, X: { } x } && LineOf(bars, b, n) == line.Key)
                        notes.Add(((b, n), x, struck.Contains((b, n)) ? 0 : 0.5, struck.Contains((b, n)) ? 0.5 : 0));
            result.AddRange(line.Select(row => (row, Best(row, notes).Under)));
        }
        return result;

        // The letters the OCR read are fewer than the cells when something else stands in the row, mostly at an end: the way
        // that puts them nearest to the notes is taken.
        (double Cost, List<((int Bar, int Note) At, char Letter)> Under) Best(LyricRow row, List<((int Bar, int Note) At, double X, double Away, double Skip)> notes)
        {
            var ways = new List<(double X, char Letter)[]> { row.Centres.Zip(row.Letters).Where(c => c.Second != '\0').ToArray() };
            if (ways[0].Length < row.Centres.Count && row.Read.Length <= row.Centres.Count)
                ways.AddRange([row.Centres.Zip(row.Read).ToArray(), row.Centres.Skip(row.Centres.Count - row.Read.Length).Zip(row.Read).ToArray()]);
            return ways.Select((w, i) => (Matched(w, notes, rowHeight), Cost: i == 0 ? 0 : 1)).Select(w => (Cost: w.Item1.Cost + w.Cost, w.Item1.Under)).MinBy(w => w.Cost);
        }
    }

    // Syllables and notes matched in order, as near as can be; a syllable left without a note costs 1.5 letters.
    private static (double Cost, List<((int Bar, int Note) At, char Letter)> Under) Matched((double X, char Letter)[] row,
        List<((int Bar, int Note) At, double X, double Away, double Skip)> notes, double letter)
    {
        double Far(int i, int j) => Math.Abs(row[i - 1].X - notes[j - 1].X) / letter + notes[j - 1].Away;
        int s = row.Length, m = notes.Count;
        var cost = new double[s + 1, m + 1];
        for (int i = 1; i <= s; i++) cost[i, 0] = i * 1.5;
        for (int j = 1; j <= m; j++) cost[0, j] = cost[0, j - 1] + notes[j - 1].Skip;
        for (int i = 1; i <= s; i++)
            for (int j = 1; j <= m; j++)
                cost[i, j] = Math.Min(Math.Min(cost[i, j - 1] + notes[j - 1].Skip, cost[i - 1, j] + 1.5), cost[i - 1, j - 1] + Far(i, j));
        var under = new List<((int, int), char)>();
        for (int i = s, j = m; i > 0 && j > 0;)
        {
            if (cost[i, j] == cost[i, j - 1] + notes[j - 1].Skip) j--;
            else if (cost[i, j] == cost[i - 1, j - 1] + Far(i, j)) { under.Insert(0, (notes[j - 1].At, row[i - 1].Letter)); i--; j--; }
            else i--;
        }
        return (cost[s, m], under);
    }

    // A bar printed in two at a line end is one bar here: its later notes stand on the next line, far left of the ones before.
    private static int LineOf(List<ReadBar> bars, int bar, int note)
    {
        var notes = bars[bar].Notes;
        for (int n = 1; n <= note; n++) if (notes[n].X < notes[n - 1].X - 300) return bars[bar].Line + 1;
        return bars[bar].Line;
    }

    /// <summary>The syllables under each note, each with its verse (from 1; the refrain is in line 1 too).</summary>
    private static Dictionary<(int Bar, int Note), List<(int Verse, Syllable Syllable)>> Place(List<ReadBar> bars,
        List<(LyricRow Row, List<((int Bar, int Note) At, char Letter)> Under)> under, SongLyrics lyrics, List<string> doubts)
    {
        var placed = new Dictionary<(int Bar, int Note), List<(int, Syllable)>>();
        void Put((int, int) at, int verse, Syllable syllable)
        {
            if (!placed.TryGetValue(at, out var all)) placed[at] = all = [];
            if (all.All(a => a.Item1 != verse)) all.Add((verse, syllable));
        }

        // Amen: the last two notes, when the OCR read it at the end or two notes are sung after the last double bar.
        var struck = Struck(bars);
        int line = under.Count == 0 ? 0 : under.Max(u => u.Row.Line), bar = bars.FindLastIndex(b => b.End == "light-light");
        var end = (Bar: bars.Count, Note: 0);
        if (struck.Count > 2 && (under.Any(u => u.Row.Line == line && u.Row.Read.EndsWith("아멘", StringComparison.Ordinal)) || bar >= 0 && struck.Count(at => at.Bar > bar) == 2))
        {
            int verse = under.Count(u => u.Row.Line == line) == 1 ? 1 : lyrics.Verses.Count;
            end = struck[^2];
            Put(end, verse, new("아", true, false));
            Put(struck[^1], verse, new("멘", false, true, true));
        }

        // What speaks for a syllable on a note: the rows with a letter there (which letters), and no tie or slur into it.
        var notes = new List<((int Bar, int Note) At, double Sung, HashSet<char> Letters)>();
        for (int b = 0; b < bars.Count; b++)
            for (int n = 0; n < bars[b].Notes.Count; n++)
            {
                if (bars[b].Notes[n].Rest || (b, n).CompareTo(end) >= 0) continue;
                var rows = under.Where(u => u.Row.Line == LineOf(bars, b, n)).ToList();
                var here = rows.SelectMany(r => r.Under.Where(u => u.At == (b, n))).ToList();
                notes.Add(((b, n), (struck.Contains((b, n)) ? 1 : 0) + (rows.Count == 0 ? 0 : 2.0 * here.Count / rows.Count), [.. here.Select(h => h.Letter)]));
            }

        for (int v = 0; v < lyrics.Verses.Count; v++)
        {
            // Every syllable gets a note, in order, where the most speaks for it. (A refrain printed twice is in the song
            // database once.)
            // A syllable without a note costs 10, each one more after it 1: a repeat's words are written twice in many songs
            // of the database. A note held from the one before, with nothing printed under it, is none for a syllable.
            const double left = -10, more = -1;
            double Here(Syllable syllable, int j) => (notes[j].Sung == 0 ? -2 : notes[j].Sung) + (notes[j].Letters.Contains(syllable.Text[0]) ? 3 : 0);
            (List<Syllable> Verse, double[,] Gain, double[,] Leaving) Way(List<Syllable> verse)
            {
                var (gain, leaving) = (new double[verse.Count + 1, notes.Count + 1], new double[verse.Count + 1, notes.Count + 1]);
                for (int i = verse.Count - 1; i >= 0; i--)
                    for (int j = notes.Count; j >= 0; j--)
                    {
                        gain[i, j] = leaving[i + 1, j] + left;
                        if (j < notes.Count) gain[i, j] = Math.Max(Math.Max(gain[i, j + 1], gain[i, j]), gain[i + 1, j + 1] + Here(verse[i], j));
                        leaving[i, j] = Math.Max(gain[i, j], leaving[i + 1, j] + more);
                    }
                return (verse, gain, leaving);
            }
            var (verse, gain, leaving) = new[] { Way([.. lyrics.Verses[v], .. lyrics.Refrain]), Way([.. lyrics.Verses[v], .. lyrics.Refrain, .. lyrics.Refrain]) }.MaxBy(w => w.Gain[0, 0]);
            int lost = 0;
            bool leave = false;
            for (int i = 0, j = 0; i < verse.Count;)
            {
                if (leave && leaving[i, j] != gain[i, j]) { (i, lost) = (i + 1, lost + 1); continue; }
                leave = false;
                if (j < notes.Count && gain[i, j] == gain[i + 1, j + 1] + Here(verse[i], j))
                {
                    if (i < lyrics.Verses[v].Count || v == 0) Put(notes[j].At, v + 1, verse[i]);
                    (i, j) = (i + 1, j + 1);
                }
                else if (j < notes.Count && gain[i, j] == gain[i, j + 1]) j++;
                else (i, lost, leave) = (i + 1, lost + 1, true);
            }
            if (lost > 0) doubts.Add($"verse {v + 1}: the song has {verse.Count} syllables, {lost} of them have no place in the picture and are left out (words of a repeat are printed once)");
        }
        return placed;
    }

    // The notes that begin a syllable when every slur and tie holds one.
    private static List<(int Bar, int Note)> Struck(List<ReadBar> bars)
    {
        var (starts, stops) = Slurs(bars);
        var struck = new List<(int Bar, int Note)>();
        bool tied = false, slurred = false;
        ReadNote? before = null;
        for (int b = 0; b < bars.Count; b++)
            for (int n = 0; n < bars[b].Notes.Count; n++)
            {
                var note = bars[b].Notes[n];
                if (!note.Rest && !slurred && !(tied && before?.Height == note.Height)) struck.Add((b, n));
                if (stops.Contains((b, n))) slurred = false;
                if (starts.Contains((b, n))) slurred = true;
                (tied, before) = (note.Tie, note);
            }
        return struck;
    }
}
