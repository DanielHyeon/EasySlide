using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Axicultus.Mcp;

/// <summary>A note (or rest, Step 0) of the melody as homr read it, and where in the page it is.</summary>
internal sealed record ReadNote(char Step, int Alter, int Octave, string Type, int Dots, (int Actual, int Normal) Tuplet,
    bool Tie, bool SlurStart, bool SlurStop, bool Fermata, double? X, double? Y)
{
    /// <summary>Its alteration is written (an accidental, also one earlier in the bar), not the key's.</summary>
    public bool Accidental { get; init; }
    /// <summary>Of a rest: the notes the other voices of the staff have in its bar (one of them is its note when words stand under it).</summary>
    public IReadOnlyList<ReadNote> Others { get; init; } = [];
    public static readonly string[] Types = ["whole", "half", "quarter", "eighth", "16th", "32nd"];
    public bool Rest => Step == '\0';
    public Rational Base => new(4, 1L << Array.IndexOf(Types, Type));
    public Rational Length => Base * (Dots switch { 0 => new Rational(1, 1), 1 => new(3, 2), _ => new(7, 4) }) * new Rational(Tuplet.Normal, Tuplet.Actual);
    public int Height => Rest ? -1 : "C D EF G A B".IndexOf(Step) + Alter + 12 * Octave;
}

internal sealed class ReadBar
{
    public required List<ReadNote> Notes { get; set; }
    public required Rational Full { get; init; }
    /// <summary>The line of the page it is on, from 0, and whether it is the first there.</summary>
    public required int Line { get; init; }
    public bool NewLine { get; init; }
    public string? Key { get; set; }
    /// <summary>Said of the first bar: homr read different keys.</summary>
    public bool KeyUnclear { get; set; }
    public (string Beats, string Type)? Time { get; init; }
    public string End { get; set; } = "";
    public bool RepeatStart { get; init; }
    public bool RepeatEnd { get; set; }
    /// <summary>The number of the ending (volta) that begins or ends with the bar, or null.</summary>
    public string? EndingStart { get; init; }
    public (string Number, string Type)? EndingStop { get; set; }
    /// <summary>Why the operator should look at the bar, or null.</summary>
    public string? Doubt { get; set; }
    public Rational Length => Sum(Notes);
    public bool Fits => Length == Full;
    public bool Same(ReadBar other) => Notes.Select(n => (n.Height, n.Length)).SequenceEqual(other.Notes.Select(n => (n.Height, n.Length)));
    public static Rational Sum(IEnumerable<ReadNote> notes) => notes.Aggregate(Rational.Zero, (sum, n) => sum + n.Length);
}

/// <summary>The melody of a page, chosen bar by bar from several readings of it by homr.</summary>
internal static partial class MelodyReading
{
    /// <summary>The melody of one reading: the first part's upper staff, its upper voice, the top note of a chord.
    /// <paramref name="shift"/> is how far right the page was put in the picture homr read.</summary>
    public static List<ReadBar> Read(XDocument document, double shift)
    {
        var bars = new List<ReadBar>();
        Rational full = new(4, 1);
        int line = -1, fifths = 0;
        foreach (var measure in document.Root?.Element("part")?.Elements("measure") ?? [])
        {
            var voices = new SortedDictionary<string, List<ReadNote>>(StringComparer.Ordinal);
            string? key = null;
            var altered = new HashSet<(char, int)>();
            (string, string)? time = null;
            foreach (var e in measure.Elements())
            {
                if (e.Name == "attributes")
                {
                    key = e.Element("key")?.Element("fifths")?.Value ?? key;
                    if (int.TryParse(key, out int read)) fifths = read;
                    if (e.Element("time") is { } t && int.TryParse(t.Element("beats")?.Value, out int beats) && int.TryParse(t.Element("beat-type")?.Value, out int type) && type > 0)
                        (time, full) = ((beats.ToString(), type.ToString()), new(4 * beats, type));
                }
                if (e.Name != "note" || e.Element("grace") is not null || (e.Element("staff")?.Value ?? "1") != "1" || Note(e, full, shift) is not { } note) continue;
                if (!note.Rest && (e.Element("accidental") is not null || note.Alter != KeyAlter(fifths, note.Step) || altered.Contains((note.Step, note.Octave))))
                {
                    altered.Add((note.Step, note.Octave));
                    note = note with { Accidental = true };
                }
                string voice = e.Element("voice")?.Value ?? "1";
                if (!voices.TryGetValue(voice, out var notes)) voices[voice] = notes = [];
                if (e.Element("chord") is null || notes.Count == 0) notes.Add(note);
                // (a slur or fermata homr gave to another note of the chord is the chord's; a tie is the note's own)
                else if (note.Height > notes[^1].Height)
                    notes[^1] = note with { SlurStart = note.SlurStart || notes[^1].SlurStart, SlurStop = note.SlurStop || notes[^1].SlurStop, Fermata = note.Fermata || notes[^1].Fermata };
            }
            var melody = Upper(voices.Values.FirstOrDefault() ?? [], voices.Values.Skip(1));
            var others =voices.Values.Skip(1).SelectMany(v => v).Where(n => !n.Rest && n.X is not null).ToList();
            if (others.Count > 0) melody = [.. melody.Select(n => n.Rest ? n with { Others = others } : n)];
            bool newLine = bars.Count == 0 || measure.Element("print") is not null;
            if (newLine) line++;
            bool Repeat(string direction) => measure.Elements("barline").Elements("repeat").Any(r => (string?)r.Attribute("direction") == direction);
            var endings = measure.Elements("barline").Elements("ending").Select(e => (Number: (string?)e.Attribute("number") ?? "", Type: (string?)e.Attribute("type"))).Where(e => e.Number.Length > 0).ToList();
            bars.Add(new ReadBar
            {
                Notes = melody, Full = full, Line = line, NewLine = newLine, Key = key, Time = time,
                End = measure.Elements("barline").LastOrDefault(b => (string?)b.Attribute("location") != "left")?.Element("bar-style")?.Value ?? "",
                RepeatStart = Repeat("forward"), RepeatEnd = Repeat("backward"),
                EndingStart = endings.Where(e => e.Type == "start").Select(e => e.Number).FirstOrDefault(),
                EndingStop = endings.Where(e => e.Type is "stop" or "discontinue").Select(e => ((string, string)?)(e.Number, e.Type!)).FirstOrDefault(),
            });
        }
        foreach (var group in bars.GroupBy(b => b.Line)) LeftToRight([.. group]);
        bars.ForEach(PlainTriplets);
        return bars;
    }

    // homr gives the upper of two notes on one beat to another voice at times (hymn 178 bar 6: B and D over two Gs, the D in
    // voice 2): a note of another voice that starts with a note of the first and is as long and higher is the melody's.
    private static List<ReadNote> Upper(List<ReadNote> melody, IEnumerable<List<ReadNote>> voices)
    {
        var at = voices.SelectMany(v => v.Select((n, i) => (Start: ReadBar.Sum(v.Take(i)), Note: n))).Where(o => !o.Note.Rest).ToList();
        if (at.Count == 0) return melody;
        var start = Rational.Zero;
        var upper = new List<ReadNote>();
        foreach (var n in melody)
        {
            var higher = n.Rest ? null : at.Where(o => o.Start == start && o.Note.Length == n.Length && o.Note.Height > n.Height).Select(o => o.Note).MaxBy(o => o.Height);
            upper.Add(higher is null ? n : higher with { SlurStart = higher.SlurStart || n.SlurStart, SlurStop = higher.SlurStop || n.SlurStop, Fermata = higher.Fermata || n.Fermata });
            start += n.Length;
        }
        return upper;
    }

    // homr's places are inexact, and some are far off: the notes of a line that do not stand left to right with most of the
    // others are put between their neighbours.
    private static void LeftToRight(List<ReadBar> line)
    {
        var at = line.SelectMany(b => b.Notes.Select((n, i) => (Bar: b, Index: i, n.X))).Where(n => n.X is not null).ToList();
        int count = at.Count;
        if (count == 0) return;
        var x = at.Select(n => n.X!.Value).ToArray();
        var (longest, before) = (new int[count], new int[count]);
        for (int i = 0; i < count; i++)
        {
            (longest[i], before[i]) = (1, -1);
            for (int j = 0; j < i; j++) if (x[j] < x[i] && longest[j] + 1 > longest[i]) (longest[i], before[i]) = (longest[j] + 1, j);
        }
        var right = new SortedSet<int>();
        for (int i = Array.IndexOf(longest, longest.Max()); i >= 0; i = before[i]) right.Add(i);
        double step = right.Count < 2 ? 90 : (x[right.Max] - x[right.Min]) / (right.Max - right.Min);
        for (int i = 0; i < count; i++)
        {
            if (right.Contains(i)) continue;
            int left = right.LastOrDefault(k => k < i, -1), next = right.FirstOrDefault(k => k > i, -1);
            double here = left < 0 ? x[next] - step * (next - i) : next < 0 ? x[left] + step * (i - left) : x[left] + (x[next] - x[left]) * (i - left) / (next - left);
            at[i].Bar.Notes[at[i].Index] = at[i].Bar.Notes[at[i].Index] with { X = here };
        }
    }

    private static ReadNote? Note(XElement e, Rational full, double shift)
    {
        var pitch = e.Element("pitch");
        if (pitch is null && e.Element("rest") is null) return null;
        string? type = e.Element("type")?.Value.Trim();
        int dots = e.Elements("dot").Count();
        // A rest of a whole bar, written as long as the bar.
        if (pitch is null && (type is null || (string?)e.Element("rest")!.Attribute("measure") == "yes"))
            (type, dots) = full == new Rational(3, 1) ? ("half", 1) : full == new Rational(2, 1) ? ("half", 0) : ("whole", 0);
        if (!ReadNote.Types.Contains(type)) return null;
        double? x = null, y = null;
        if (e.Nodes().OfType<XComment>().Select(c => Position().Match(c.Value)).FirstOrDefault(m => m.Success) is { } at)
            (x, y) = (int.Parse(at.Groups[1].Value) - shift, int.Parse(at.Groups[2].Value));
        var tuplet = e.Element("time-modification");
        bool Mark(string name, string kind) => e.Elements("notations").Elements(name).Any(m => (string?)m.Attribute("type") == kind);
        return new(pitch is null ? '\0' : pitch.Element("step")!.Value.Trim()[0], (int)Math.Round((double?)pitch?.Element("alter") ?? 0), (int?)pitch?.Element("octave") ?? 0,
            type!, Math.Min(dots, 2), tuplet is null ? (1, 1) : ((int)tuplet.Element("actual-notes")!, (int)tuplet.Element("normal-notes")!),
            Mark("tied", "start"), Mark("slur", "start"), Mark("slur", "stop"), e.Elements("notations").Elements("fermata").Any(), x, y);
    }

    [GeneratedRegex(@"imgpos:\s*(-?\d+),\s*(-?\d+)")] private static partial Regex Position();

    /// <summary>
    /// The bars of the best reading, each taken from the reading it is right in: one the time signature fits, then the one
    /// most readings agree on. A bar no reading fits, or without a majority, has a Doubt.
    /// </summary>
    public static List<ReadBar> Choose(IReadOnlyList<List<ReadBar>> readings)
    {
        var readable = readings.Where(r => r.Count > 0).ToList();
        if (readable.Count == 0) return [];
        OneKey(readable);
        int lines = readable.GroupBy(r => r[^1].Line).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key).First().Key;
        readable.RemoveAll(r => r[^1].Line != lines);
        var best = readable.OrderByDescending(r => r.Count(b => b.Fits) / (double)r.Count).ThenByDescending(r => readable.Count(o => o.Count == r.Count)).First();
        var chosen = new List<ReadBar>();
        foreach (var bar in best)
        {
            // The same bar of the page in every reading.
            var same = new List<ReadBar> { bar };
            foreach (var other in readable.Where(r => r != best))
                if (other.MaxBy(o => Overlap(bar, o)) is { } o && Overlap(bar, o) > 0.7) same.Add(o);
            int Votes(ReadBar b) => same.Count(b.Same);
            var pick = same.OrderByDescending(b => b.Fits).ThenByDescending(Votes).First();   // (a stable sort: the best reading's on a tie)
            chosen.Add(new ReadBar
            {
                Notes = pick.Notes, Full = bar.Full, Line = bar.Line, NewLine = bar.NewLine, Key = bar.Key, Time = bar.Time, End = bar.End,
                KeyUnclear = bar.KeyUnclear, RepeatStart = bar.RepeatStart, RepeatEnd = bar.RepeatEnd, EndingStart = bar.EndingStart, EndingStop = bar.EndingStop,
                Doubt = readable.Count > 1 && Votes(pick) * 2 <= same.Count ? "the readings of this bar differ" : null,
            });
        }
        return Join(chosen);
    }

    // homr reads the key of every line anew, and misreads small sharps. A key that changes after a double bar in every
    // reading is a change; else the song has one key, the one read most often.
    private static void OneKey(List<List<ReadBar>> readings)
    {
        var all = readings.Select(reading =>
        {
            string key = "0";
            return reading.Select(b => key = b.Key ?? key).ToList();
        }).ToList();
        bool changes = readings.Zip(all).All(r => r.First.Select((b, i) => i == 0 || r.Second[i] == r.Second[i - 1] || r.First[i - 1].End == "light-light").All(ok => ok))
            && all.Select(keys => string.Join(' ', keys.Where((k, i) => i == 0 || k != keys[i - 1]))).Distinct().Count() == 1;
        if (changes) return;
        var lines = readings.Zip(all).SelectMany(r => r.First.Zip(r.Second).Where(b => b.First.NewLine).Select(b => b.Second)).GroupBy(k => k).OrderByDescending(g => g.Count()).ToList();
        foreach (var reading in readings)
        {
            SetKey(reading, int.TryParse(lines[0].Key, out int fifths) ? fifths : 0);
            reading[0].KeyUnclear = lines[0].Count() < 0.8 * lines.Sum(g => g.Count());
        }
    }

    /// <summary>The whole song in one key: every note without an accidental of its own gets the key's.</summary>
    public static void SetKey(List<ReadBar> bars, int fifths)
    {
        foreach (var bar in bars)
        {
            bar.Key = bar == bars[0] ? fifths.ToString() : null;
            // (homr sees the sharps of the key it missed as accidentals, and then naturals: those are none)
            var key = bar.Notes.Where(n => n.Accidental).DistinctBy(n => (n.Step, n.Octave)).Where(n => n.Alter == KeyAlter(fifths, n.Step)).Select(n => (n.Step, n.Octave)).ToHashSet();
            bar.Notes = [.. bar.Notes.Select(n => n.Rest || n.Accidental && !key.Contains((n.Step, n.Octave)) ? n : n with { Alter = KeyAlter(fifths, n.Step) })];
        }
    }

    public static int KeyAlter(int fifths, char step)
    {
        int i = "FCGDAEB".IndexOf(step);
        return i < fifths ? 1 : i >= 7 + fifths ? -1 : 0;
    }

    public static int Fitting(List<ReadBar> reading) => reading.Count(b => b.Fits);

    private static double Overlap(ReadBar a, ReadBar b)
    {
        if (a.Line != b.Line) return 0;
        static (double From, double To)? Span(ReadBar bar) =>
            bar.Notes.Where(n => n.X is not null).Select(n => n.X!.Value).ToList() is { Count: > 0 } xs ? (xs.Min() - 15, xs.Max() + 15) : null;
        if (Span(a) is not { } one || Span(b) is not { } two) return 0;
        return Math.Max(0, Math.Min(one.To, two.To) - Math.Max(one.From, two.From)) / Math.Max(one.To - one.From, two.To - two.From);
    }

    // Three beamed eighths in 6/8 read as a triplet: the bar is too short with the triplet and right without it.
    private static void PlainTriplets(ReadBar bar)
    {
        if (bar.Fits || bar.Notes.All(n => n.Tuplet == (1, 1))) return;
        var plain = bar.Notes.Select(n => n with { Tuplet = (1, 1) }).ToList();
        if (ReadBar.Sum(plain) == bar.Full) bar.Notes = plain;
    }

    // A bar printed in two at a line end is one bar; a bar that is too long or too short gets the one changed note value
    // that makes it right, when there is one.
    private static List<ReadBar> Join(List<ReadBar> bars)
    {
        const string guessed = "a note value was changed so that the bar fits the time signature";
        var result = new List<ReadBar>();
        foreach (var bar in bars)
        {
            if (bar.NewLine && result.Count > 1 && bar.Length < bar.Full && result[^1] is var before && before.Full == bar.Full)
            {
                var rest = bar.Full - bar.Length;
                var left = before.Length == rest ? before.Notes : Fitted(before.Notes, rest);
                var right = bar.Notes;
                if (left is null && before.Length < before.Full) (left, right) = (before.Notes, Fitted(bar.Notes, bar.Full - before.Length));
                // (homr often misses the short end of a held note: a half note tied to an eighth)
                if (right is null && before.Length < rest && Held(before.Notes[^1], rest - before.Length) is { } end)
                    (left, right) = ([.. before.Notes[..^1], before.Notes[^1] with { Tie = true }, end], bar.Notes);
                if (left is not null && right is not null)
                {
                    before.Doubt = left != before.Notes || right != bar.Notes ? guessed : before.Doubt ?? bar.Doubt;
                    before.Notes = [.. left, .. right];
                    (before.End, before.RepeatEnd, before.EndingStop) = (bar.End, bar.RepeatEnd, bar.EndingStop);
                    continue;
                }
            }
            result.Add(bar);
        }
        var rhythms = result.Where(b => b.Fits && b.Doubt is null).Select(b => Rhythm(b.Notes)).ToHashSet();
        for (int i = 0; i < result.Count; i++)
        {
            var bar = result[i];
            // A pickup, the last bar and a bar before a double bar may be short.
            if (bar.Fits || bar.Length < bar.Full && (i == 0 || i == result.Count - 1 || bar.End is not ("" or "regular"))) continue;
            if (Fitted(bar.Notes, bar.Full, rhythms) is { } notes) (bar.Notes, bar.Doubt) = (notes, guessed);
            else bar.Doubt = "the note values do not add up to the time signature: correct them before score_deck_create";
        }
        return result;
    }

    private static string Rhythm(List<ReadNote> notes) => string.Join(' ', notes.Select(n => n.Type + n.Dots + n.Tuplet));

    private static ReadNote? Held(ReadNote note, Rational length) => note.Rest ? null :
        ReadNote.Types.SelectMany(t => new[] { 0, 1 }.Select(d => note with { Type = t, Dots = d, Tuplet = (1, 1), Tie = false, Fermata = false, SlurStart = false }))
            .FirstOrDefault(n => n.Length == length);

    /// <summary>The notes with one note's value changed (or every value halved or doubled) so that they last
    /// <paramref name="length"/>: the change that leaves the notes best on the beat; null when there is none, or no best one.
    /// With the <paramref name="rhythms"/> of the song's other bars, one that makes such a rhythm is better, then one that only
    /// adds or takes away a dot, and there is always a best one.</summary>
    internal static List<ReadNote>? Fitted(List<ReadNote> notes, Rational length, HashSet<string>? rhythms = null)
    {
        var ways = new List<List<ReadNote>>();
        for (int i = 0; i < notes.Count; i++)
            foreach (string type in ReadNote.Types)
                for (int dots = 0; dots < 2; dots++)
                {
                    var (old, changed) = (notes[i], notes[i] with { Type = type, Dots = dots });
                    var two = new Rational(2, 1);
                    if (old.Tuplet == (1, 1) && !(changed.Length > old.Length * two) && !(old.Length > changed.Length * two))
                        ways.Add([.. notes[..i], changed, .. notes[(i + 1)..]]);
                }
        foreach (int step in new[] { -1, 1 })
            if (notes.All(n => Array.IndexOf(ReadNote.Types, n.Type) + step is >= 0 and < 6))
                ways.Add([.. notes.Select(n => n with { Type = ReadNote.Types[Array.IndexOf(ReadNote.Types, n.Type) + step] })]);
        static int OffBeat(List<ReadNote> way)
        {
            int off = 0;
            var at = Rational.Zero;
            foreach (var note in way)
            {
                if (at.N * note.Base.D % (at.D * note.Base.N) != 0) off++;
                at += note.Length;
            }
            return off;
        }
        var fits = ways.Where(w => ReadBar.Sum(w) == length).DistinctBy(Rhythm).OrderBy(OffBeat).ToList();
        if (rhythms is not null)
            return fits.OrderBy(w => rhythms.Contains(Rhythm(w)) ? 0 : 1).ThenBy(OffBeat).ThenBy(w => w.Zip(notes).All(n => n.First.Type == n.Second.Type) ? 0 : 1).FirstOrDefault();
        return fits.Count == 0 || fits.Count > 1 && OffBeat(fits[0]) == OffBeat(fits[1]) ? null : fits[0];
    }
}
