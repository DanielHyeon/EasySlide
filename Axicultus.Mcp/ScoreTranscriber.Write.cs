using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Axicultus.Mcp;

/// <summary>A chord symbol and where in the page it starts.</summary>
internal sealed record ReadChord(string Root, string Kind, string? Bass, int Line, double X, double Width = 0);

/// <summary>The chord symbols, the title and the names read beside the staffs, and the MusicXML written from it all.</summary>
internal static partial class ScoreTranscriber
{
    [GeneratedRegex(@"([A-G])([#b]?)(maj7|maj9|M7|m7|m9|dim7|dim|aug|7sus4|sus4|sus2|sus|add2|add9|m6|m|7|6|9|4|2)?(?:/([A-G][#b]?))?")] private static partial Regex ChordText();
    [GeneratedRegex(@"(?<=[A-G])([l1IiLhH♭|]|[56](?=[7m]))")] private static partial Regex Stroke();
    // (other letters the OCR takes for those of a chord: 8 for B, P for F, rn for m, T for 7; the 3 of a triplet beside a name)
    [GeneratedRegex(@"(?<![0-69])8(?![0-69])")] private static partial Regex Eight();
    [GeneratedRegex(@"P(?=[#*‡♯m7P]|$)")] private static partial Regex LetterP();
    [GeneratedRegex(@"(?<=[A-G][#b]?)(rn|rm|mn)")] private static partial Regex LetterM();
    // (a small sharp between a letter and the m or 7 read as another letter: C47, Cfm, Fam; or as a capital: FAm, CFm)
    [GeneratedRegex(@"(?<=[A-G])(?:4(?=[7m])|[fat&](?=m(?!aj))|f?a(?=[ny]))")] private static partial Regex SignRead();
    [GeneratedRegex(@"(?<=F)A(?=m)|(?<=C)F(?=m)")] private static partial Regex SignReadCapital();
    [GeneratedRegex(@"(?<=[A-G]#)(?:n|(y))")] private static partial Regex MinorRead();
    // (between two letters, in a key without flats, a stroke is that of a bass note; in any key after a C or F, which take no
    // flat, and before a sharp. Not before the chord's own letter: that is the next copy, read without a space, after an F7)
    [GeneratedRegex(@"(?<=([A-G])[#b]?m?[7T]?)[Il](?!\1)(?=[A-G])")] private static partial Regex BassStroke();
    [GeneratedRegex(@"(?<=([CF])#?m?[7T]?)[Il](?!\1)(?=[A-G])|(?<=([A-G])[#b]?m?[7T]?)[Il](?!\2)(?=[A-G]#)")] private static partial Regex SureBassStroke();
    [GeneratedRegex(@"(?<=[A-G][#b]?m?)T")] private static partial Regex LetterT();
    [GeneratedRegex(@"(?<=[A-G][#b]?m?7?)3")] private static partial Regex Triplet();

    // (a small 7 beside the letters is read as an apostrophe, a question mark or, after an m, as a stroke or bracket)
    [GeneratedRegex(@"(?<=[A-G][#b]?m?)['′’?]|(?<=[A-G][#b]?m)[1\]J]")] private static partial Regex Seven();
    // (signs printed one above another are laid side by side, not always in the order they are said: Cm#7, Dma7j)
    [GeneratedRegex(@"(?<=[A-G])m([#b])")] private static partial Regex SignAfterMinor();
    [GeneratedRegex(@"m(?:aj?([79g])j?|([79])aj?)")] private static partial Regex Major();

    // (the stroke before a bass note is often read as a letter, or not at all)
    [GeneratedRegex(@"(?<=[A-G][#b]?m?7?)[IlV](?=[A-Gc][#b]?( |$))|(?<=(^| )[A-G][#b]?m?7?)(?=[A-Gc][#b]?( |$))")] private static partial Regex Slash();

    /// <summary>The chord symbols (mostly one) the OCR read, three times over (<paramref name="copies"/>: twice, where the
    /// page all symbols share had no room for three), as <paramref name="text"/>; none when it is something else. It
    /// often reads a flat as a stroke or not at all: <paramref name="letter"/> says whether the symbol is only one letter
    /// wide, <paramref name="key"/> is the key signature (a minus: flats). A root the key signature alters and the OCR
    /// read without its sign gets it: from a copy that has it, from a symbol wider than its letters, or, in a key with
    /// flats, from the key alone; that last one is added to <paramref name="guessed"/>. <paramref name="raised"/>: a small
    /// raised sign that was not read stands beside the letter, and makes the symbol wide.</summary>
    internal static List<ReadChord> Chords(string text, bool letter, int key, int line, double x, double width, List<ReadChord>? guessed = null, int copies = 3, bool raised = false)
    {
        bool flats = key < 0;
        // (the number of an ending before the symbol, as 1.A, is none of its letters)
        text = Seven().Replace(Regex.Replace(text, @"[12]\.\s*(?=[A-G])", "").Replace("sus∗", "sus4"), "7");
        if (text.Contains("m7", StringComparison.Ordinal)) text = text.Replace("m,", "m7");
        if (key >= 0) text = BassStroke().Replace(Regex.Replace(text, "(?<=[A-G])(?::|H(?!m))", key > 0 ? "#" : "$0"), "/");
        text = Slash().Replace(SureBassStroke().Replace(text, "/"), "/");
        string clean = string.Concat(text.Where(c => char.IsLetterOrDigit(c) || c is '&' or '#' or '♯' or '*' or '‡' or '♭' or '/' or '|')).Replace('♯', '#').Replace('*', '#').Replace('‡', '#').Replace('Z', '7').Replace('c', 'C');
        clean = Regex.Replace(clean, clean.StartsWith('T') ? "[rΓㄱ그T]+(?=[A-G])" : "[rΓㄱ그]+(?=[A-G])", "");   // (the corner of a bracket)
        // (among flats it is a flat, a guess that is said: no sheet measured has one there, 2026-12-22; only before an m or
        // 7 as read, an n or y being an m after a sharp alone. A capital only in a key with sharps: elsewhere FAm is an F
        // and an Am in one picture)
        string unsigned = clean;
        clean = SignRead().Replace(clean, m => !flats ? "#" : unsigned[m.Index + m.Length] is 'm' or '7' ? "b" : m.Value);
        bool flatGuessed = flats && clean != unsigned;
        if (key > 0) clean = SignReadCapital().Replace(clean, "#");
        clean = MinorRead().Replace(clean, m => m.Groups[1].Success ? "m7" : "m");
        clean = Regex.Replace(clean, "(?<=[A-G][#b]?)dl?m", "dim");
        clean = Regex.Replace(clean, "(?<=[A-G][#b]?)[l1iI]a(dd2)?", "add2");   // (the bracket of a C(add2))
        clean = Triplet().Replace(LetterT().Replace(LetterM().Replace(LetterP().Replace(Eight().Replace(clean, "B"), "F"), "m"), "7"), "");
        // (an H is a sharp in a key with sharps)
        // (a C or F takes no flat: a stroke after it is the 7 of a C7 or F7 read small; in 25 hymns 5 more right, 5 fewer wrong, 2026-12-21)
        clean = Stroke().Replace(clean, m => m.Value == "H" && key > 0 ? "#" : clean[m.Index - 1] is not ('C' or 'F') && (flats || m.Value == "♭") ? "b"
            : clean[m.Index - 1] is 'C' or 'F' && m.Value is "l" or "1" or "I" or "i" || key > 0 && m.Value == "1" && clean.Count(c => c == '1') >= 3 ? "7" : "");
        clean = Major().Replace(SignAfterMinor().Replace(clean, "$1m"), m => "maj" + (m.Groups[1].Value + m.Groups[2].Value).Replace('g', '9'));
        // (an m read n in one copy and m in another)
        if (Regex.IsMatch(clean, "[A-G][#b]?m")) clean = Regex.Replace(clean, "(?<=[A-G][#b]?)n(?![a-z])", "m");
        var found = ChordText().Matches(clean).ToList();
        // (of three copies of a symbol at least two are read: one letter alone is found in other words too, as the 8 of a tempo)
        if (found.Count < 2 || found.Sum(m => m.Length) < 0.6 * clean.Length) return [];
        // (no chord is read as E#, B#, Fb or Cb: the sign stands for the next letter, as the F# of a B/F#)
        found.RemoveAll(m => m.Groups[1].Value + m.Groups[2].Value is "E#" or "B#" or "Fb" or "Cb");
        if (found.Count == 0) return [];
        var alike = found.GroupBy(f => f.Value).OrderByDescending(g => g.Count()).ThenByDescending(g => g.Key.Length).ToList();
        var chords = alike.Where(g => g.Count() > 1 && g.Count() == alike[0].Count()).DefaultIfEmpty(alike[0]).Select(g => g.First()).OrderBy(m => m.Index).ToList();
        if (found.Count == 3 && chords.Count == 1)
        {
            // Three copies of one symbol, each read otherwise: the copy with the letter two of them have and the kind two of them have.
            static string? Most(IEnumerable<string> said) => said.GroupBy(s => s).Where(g => g.Count() > 1).Select(g => g.Key).FirstOrDefault();
            if (alike[0].Count() == 1 && Most(found.Select(f => f.Groups[1].Value)) is { } letterSaid && Most(found.Select(f => f.Groups[3].Value)) is { } kindSaid
                && found.Find(f => f.Groups[1].Value == letterSaid && f.Groups[3].Value == kindSaid) is { } both) chords = [both];
            // Two read the letter alone and one its m too, in a symbol wider than a letter: a small m is left out sooner than read where there is none.
            else if (!letter && alike[0].Count() == 2 && alike[0].Key.Length == 1 && found.Find(f => f.Value == alike[0].Key + "m") is { } minor) chords = [minor];
        }
        // (where a chord stands in its copy: a copy is as long as from a chord to itself in the next one, read or not. Read
        // twice of three copies, with two thirds of the text from the one to the other, they are the first copy and the
        // third, the middle one misread; two copies alone have half of the text there, so the line is drawn between: 7/12.
        // shortcut: of three copies, one that gave no text and another read a third shorter are taken for that too; read
        // each copy by where the OCR found it when a sheet shows it)
        var apart = found.Where(f => f.Value == chords[0].Value).Skip(1).Select(f => (double)(f.Index - chords[0].Index)).ToList();
        double copy = copies == 3 && apart is [var third] && third > clean.Length * 7 / 12.0 ? third / 2 : apart.DefaultIfEmpty(clean.Length).First();
        return [.. chords.Select((m, i) =>
        {
            string root = m.Groups[1].Value + m.Groups[2].Value, kind = m.Groups[3].Value;
            if (flats && kind == "6" && root.Length == 1) (root, kind) = (root + "b", "");
            // (a wide letter among flats has its flat; where an unread raised sign makes it wide, only if a copy was read with it)
            if (flats && !letter && chords.Count == 1 && kind == "" && !m.Groups[4].Success && root is "A" or "B" or "D" or "E" or "G"
                && (!raised || found.Any(f => f.Groups[1].Value == root && f.Groups[2].Value == "b"))) root += "b";
            // (the chords on the leading note of a minor key are diminished: no sign of the key for them)
            string sign = key < 0 && "BEADGCF"[..Math.Min(7, -key)].Contains(root[0]) ? "b" : key > 0 && "FCGDAEB"[..Math.Min(7, key)].Contains(root[0]) ? "#" : "";
            if (root.Length == 1 && sign != "" && !kind.StartsWith("dim", StringComparison.Ordinal))
            {
                if (found.Any(f => f.Groups[1].Value == root && f.Groups[2].Value == sign) || (flats && !letter && chords.Count == 1)
                    // (in a key with sharps a symbol wider than the one letter read: the raised sharp was not read, as of an F# read F)
                    || (key > 0 && !letter && chords.Count == 1 && kind == "" && text.Where(c => c != ' ').All(c => c == root[0]))
                    // (nor is a minor chord on a note the key raises sung there: in A the Fm of an F#m)
                    || (key > 0 && kind.StartsWith('m') && !kind.StartsWith("maj", StringComparison.Ordinal))) root += sign;
                else if (flats) { root += sign; guessed?.Add(new(root, kind, null, line, x)); }
            }
            else if (flatGuessed && root.EndsWith('b')) guessed?.Add(new(root, kind, null, line, x));
            string bass = m.Groups[4].Value;
            // (the third of a major chord in the bass: the OCR lost its small sharp)
            if (!kind.StartsWith('m') && root + bass is "AC" or "BD" or "DF" or "EG") bass += "#";
            return new ReadChord(root, kind, bass.Length > 0 && bass[0] != root[0] ? bass : null, line, x + width * Math.Min(1, (m.Index - chords[0].Index) / copy), width / chords.Count);   // (Ab/A: the copies read as one)
        })];
    }

    /// <summary>The title of a song of the database without its number, with the spaces its words have in the lyrics.</summary>
    internal static string Spaced(string title, string lyrics)
    {
        title = TitleNumber().Replace(title, "").Trim();
        if (title.Contains(' ')) return title;
        string words = string.Join(' ', lyrics.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var letters = words.Select((c, i) => (Letter: c, At: i)).Where(l => l.Letter != ' ').ToList();
        int at = string.Concat(letters.Select(l => l.Letter)).IndexOf(title, StringComparison.Ordinal);
        return at < 0 || title.Length == 0 ? title : words[letters[at].At..(letters[at + title.Length - 1].At + 1)];
    }

    [GeneratedRegex(@"\d+\s*(\(.*\))?\s*$")] private static partial Regex TitleNumber();

    // The highest words over the first staff, with those beside them on their line: the OCR often gives them one by one.
    internal static string Heading(IReadOnlyList<TextBox> header)
    {
        var words = header.Where(t => t.Text.Any(IsHangul)).ToList();
        if (words.Where(t => t.Text.Count(IsHangul) >= 2).MaxBy(t => t.Height) is not { } first) return "제목 없음";
        var title = new List<TextBox> { first };
        bool Beside(TextBox t) => !title.Contains(t) && Math.Min(t.Y + t.Height, first.Y + first.Height) - Math.Max(t.Y, first.Y) > 0.6 * Math.Min(t.Height, first.Height)
            && title.Any(o => Math.Max(t.X - o.X - o.Width, o.X - t.X - t.Width) < 0.8 * first.Height);
        while (words.Find(Beside) is { } next) title.Add(next);
        return string.Join(' ', title.OrderBy(t => t.X).Select(t => t.Text.Trim()));
    }

    // The names beside the title, each with its year: left who wrote the words, right who wrote the music.
    private static (string? Words, string? Music) Credits(IReadOnlyList<TextBox> header, double width)
    {
        string? Name(Func<double, bool> side) => header.Where(t => side(t.X + t.Width / 2)).OrderByDescending(t => t.Y).Select(t => Credit().Match(t.Text.Trim()))
            .Where(m => m.Success).Select(m => Initial().Replace(m.Groups[1].Value.Trim(), ". ")).FirstOrDefault();
        return (Name(x => x < width * 0.4), Name(x => x > width * 0.6));
    }

    [GeneratedRegex(@"^([\p{L}. ]{2,40}?)\s*[,.(]\s*(?:c\.?\s*)?1\d{3}")] private static partial Regex Credit();
    [GeneratedRegex(@"\.(?=\p{L})")] private static partial Regex Initial();

    private const int Divisions = 48;

    private static XElement Mark(string name, string type) => new(name, new XAttribute("type", type));

    private static XDocument Write(List<ReadBar> bars, Dictionary<(int Bar, int Note), List<(int Verse, Syllable Syllable)>> words,
        List<ReadChord> chords, PlacedMarks marks, double space, string title, string? music, string? text)
    {
        // A verse's number goes before its first syllable, as it is printed.
        int verses = words.Values.SelectMany(w => w).Select(w => w.Verse).DefaultIfEmpty(1).Max();
        for (int verse = 1; verses > 1 && verse <= verses; verse++)
        {
            (int Bar, int Note) First(int v) => words.Where(w => w.Value.Any(x => x.Verse == v)).Select(w => w.Key).DefaultIfEmpty((-1, 0)).Min();
            // (what only line 1 has, bars before the other verses begin, is sung before verse 1)
            var from = verse == 1 && First(2).Bar > First(1).Bar + 1 ? First(2) : First(verse);
            var first = words.GetValueOrDefault(from);
            if (first?.FindIndex(x => x.Verse == verse) is { } i) first[i] = (verse, first[i].Syllable with { Text = $"{verse}. {first[i].Syllable.Text}" });
        }
        var part = new XElement("part", new XAttribute("id", "P1"));
        var signs = new int[7];   // of the key, by step from A
        var (starts, stops) = Slurs(bars);
        bool tied = false;
        for (int b = 0; b < bars.Count; b++)
        {
            var bar = bars[b];
            var measure = new XElement("measure", new XAttribute("number", Number(bars, b)), bar.Fits ? null : new XAttribute("implicit", "yes"));
            if (b == 0 || bar.Key is not null || bar.Time is not null)
            {
                var attributes = new XElement("attributes", b == 0 ? new XElement("divisions", Divisions) : null);
                if (b == 0 || bar.Key is not null)
                {
                    int fifths = int.TryParse(bar.Key, out int k) ? k : 0;
                    for (int i = 0; i < 7; i++) signs[i] = MelodyReading.KeyAlter(fifths, (char)('A' + i));
                    attributes.Add(new XElement("key", new XElement("fifths", fifths)));
                }
                if (b == 0 || bar.Time is not null)
                {
                    var (beats, type) = bar.Time ?? ("4", "4");
                    attributes.Add(new XElement("time", new XElement("beats", beats), new XElement("beat-type", type)));
                }
                if (b == 0) attributes.Add(new XElement("clef", new XElement("sign", "G"), new XElement("line", 2)));
                measure.Add(attributes);
            }
            static XElement Ending(string type, string number) => new("ending", new XAttribute("type", type), new XAttribute("number", number));
            if (bar.RepeatStart || bar.EndingStart is not null)
                measure.Add(new XElement("barline", new XAttribute("location", "left"), bar.RepeatStart ? new XElement("bar-style", "heavy-light") : null,
                    bar.EndingStart is { } opens ? Ending("start", opens) : null, bar.RepeatStart ? new XElement("repeat", new XAttribute("direction", "forward")) : null));

            var seen = new Dictionary<(char, int), int>();
            var tuplet = Rational.Zero;
            for (int n = 0; n < bar.Notes.Count; n++)
            {
                var note = bar.Notes[n];
                if (marks.Cuts.Contains((b, n)))
                {
                    part.Add(measure);
                    measure.SetAttributeValue("implicit", "yes");
                    measure = new("measure", new XAttribute("number", $"{Number(bars, b)}a"), new XAttribute("implicit", "yes"));
                }
                measure.Add(marks.Before.GetValueOrDefault((b, n)));
                var following = n + 1 < bar.Notes.Count ? (Bar: b, Note: n + 1) : (Bar: b + 1, Note: 0);
                var next = following.Bar < bars.Count ? bars[following.Bar].Notes.ElementAtOrDefault(following.Note) : null;
                foreach (var (chord, offset) in ChordsOver(bars, b, n, chords, space)) measure.Add(Harmony(chord, offset));

                bool tie = note is { Rest: false, Tie: true } && next?.Height == note.Height && !words.ContainsKey(following);
                var duration = note.Length * new Rational(Divisions, 1);
                var e = new XElement("note", note.Rest ? new XElement("rest") : new XElement("pitch", new XElement("step", note.Step.ToString()),
                    note.Alter == 0 ? null : new XElement("alter", note.Alter), new XElement("octave", note.Octave)),
                    new XElement("duration", duration.N / duration.D), tied ? Mark("tie", "stop") : null, tie ? Mark("tie", "start") : null,
                    new XElement("voice", 1), new XElement("type", note.Type), Enumerable.Range(0, note.Dots).Select(_ => new XElement("dot")));
                if (!note.Rest)
                {
                    int now = seen.GetValueOrDefault((note.Step, note.Octave), signs[note.Step - 'A']);
                    if (now != note.Alter && !tied)
                        e.Add(new XElement("accidental", note.Alter switch { 0 => "natural", 1 => "sharp", -1 => "flat", 2 => "double-sharp", _ => "flat-flat" }));
                    seen[(note.Step, note.Octave)] = note.Alter;
                }
                var notations = new XElement("notations", tied ? Mark("tied", "stop") : null, tie ? Mark("tied", "start") : null,
                    stops.Contains((b, n)) ? new XElement(Mark("slur", "stop")) : null, starts.Contains((b, n)) ? Mark("slur", "start") : null);
                foreach (var slur in notations.Elements("slur")) slur.SetAttributeValue("number", 1);
                if (note.Tuplet != (1, 1))
                {
                    e.Add(new XElement("time-modification", new XElement("actual-notes", note.Tuplet.Actual), new XElement("normal-notes", note.Tuplet.Normal)));
                    if (tuplet == Rational.Zero) notations.Add(Mark("tuplet", "start"));
                    tuplet += note.Length;
                    // A group ends where it lasts as long as the plain notes it stands for (two of its shortest, in a triplet).
                    var plain = bar.Notes.Where(x => x.Tuplet == note.Tuplet).Select(x => x.Base).Min() * new Rational(note.Tuplet.Normal, 1);
                    if (n + 1 == bar.Notes.Count || bar.Notes[n + 1].Tuplet != note.Tuplet || !(tuplet < plain))
                    {
                        notations.Add(Mark("tuplet", "stop"));
                        tuplet = Rational.Zero;
                    }
                }
                if (note.Fermata) notations.Add(Mark("fermata", "upright"));
                if (notations.HasElements) e.Add(notations);
                bool held = next is { Rest: false } && !tie && !starts.Contains((b, n)) && !words.ContainsKey(following);
                foreach (var (verse, syllable) in (words.GetValueOrDefault((b, n)) ?? []).OrderBy(w => w.Verse))
                    e.Add(new XElement("lyric", new XAttribute("number", verse),
                        new XElement("syllabic", (syllable.Begins, syllable.Ends) switch { (true, true) => "single", (true, _) => "begin", (_, true) => "end", _ => "middle" }),
                        new XElement("text", syllable.Text), held ? new XElement("extend") : null, syllable.Line ? new XElement("end-line") : null));
                tied = tie;
                measure.Add(e, marks.After.GetValueOrDefault((b, n)));
            }
            string end = b == bars.Count - 1 || bar.RepeatEnd ? "light-heavy" : bar.End == "light-light" ? bar.End : "";
            if (end.Length > 0 || bar.EndingStop is not null)
                measure.Add(new XElement("barline", new XAttribute("location", "right"), end.Length > 0 ? new XElement("bar-style", end) : null,
                    bar.EndingStop is { } closes ? Ending(closes.Type, closes.Number) : null, bar.RepeatEnd ? new XElement("repeat", new XAttribute("direction", "backward")) : null));
            part.Add(measure);
        }
        XElement? Creator(string type, string? name) => name is null ? null : new("creator", new XAttribute("type", type), name);
        return new(new XElement("score-partwise", new XAttribute("version", "3.1"), new XElement("work", new XElement("work-title", title)),
            new XElement("identification", Creator("composer", music), Creator("lyricist", text)),
            new XElement("part-list", new XElement("score-part", new XAttribute("id", "P1"), new XElement("part-name", new XAttribute("print-object", "no"), "Voice"))), part));
    }

    // The chords that stand over a note: from its place to the next note's; over a long note also later, with an offset.
    private static IEnumerable<(ReadChord Chord, int Offset)> ChordsOver(List<ReadBar> bars, int bar, int index, List<ReadChord> chords, double space)
    {
        var notes = bars[bar].Notes;
        int line = LineOf(bars, bar, index);
        if (notes[index].X is not { } x) yield break;
        var line_ = bars.SelectMany((b, i) => b.Notes.Select((note, n) => (At: (i, n), note.X))).Where(n => n.X is not null && LineOf(bars, n.At.i, n.At.n) == line).ToList();
        int here = line_.FindIndex(n => n.At == (bar, index));
        // A symbol starts up to 3.5 spaces left of its note, a wide one about half its width more (a Bbm, Dm7 or Adim went to the
        // note before the bar line, measured 2026-12-22), but not past the first note right of where it starts (in close eighths
        // the reach got to the next one, as in hymn 395 bar 1). In 25 hymns 23 chords more on their beat, one fewer (in hymn 134).
        double At(ReadChord c) => Math.Min(c.X + 3.5 * space + Math.Max(0, c.Width / 2 - 0.75 * space), line_.FirstOrDefault(n => n.X >= c.X).X ?? double.MaxValue);
        double from = here == 0 ? double.MinValue : x, to = here + 1 < line_.Count ? line_[here + 1].X!.Value : double.MaxValue;
        bool more = here + 1 < line_.Count && line_[here + 1].At.i == bar;
        double beats = (double)notes[index].Length.N / notes[index].Length.D;
        foreach (var chord in chords.Where(c => c.Line == line && At(c) >= from && At(c) < to))
        {
            // (the space after a note to the bar line and over it to the next note is about a quarter more than to a note)
            double late = beats > 1 && to < double.MaxValue ? (chord.X + 8 - x) / ((to - x) * (more ? 1 : 0.8)) : 0;
            double offset = late < 0.3 ? 0 : Math.Round(late * beats);
            yield return (chord, offset >= beats ? 0 : (int)(offset * Divisions));
        }
    }

    // The slurs whose two ends were both read, one at a time and at most eight notes long.
    private static (HashSet<(int, int)> Starts, HashSet<(int, int)> Stops) Slurs(List<ReadBar> bars)
    {
        var (starts, stops) = (new HashSet<(int, int)>(), new HashSet<(int, int)>());
        (int, int)? open = null;
        int since = 0;
        for (int b = 0; b < bars.Count; b++)
            for (int n = 0; n < bars[b].Notes.Count; n++)
            {
                var note = bars[b].Notes[n];
                since++;
                if (note.SlurStop && open is { } from && since <= 8)
                {
                    starts.Add(from);
                    stops.Add((b, n));
                    open = null;
                }
                if (note.SlurStart) (open, since) = ((b, n), 1);
            }
        return (starts, stops);
    }

    private static XElement Harmony(ReadChord chord, int offset)
    {
        static XElement Pitch(string name, string pitch) =>
            new(name, new XElement(name + "-step", pitch[..1]), pitch.Length == 1 ? null : new XElement(name + "-alter", pitch[1] == '#' ? 1 : -1));
        string kind = chord.Kind switch
        {
            "" or "M" => "major", "m" or "min" => "minor", "7" => "dominant", "maj7" or "M7" => "major-seventh", "m7" => "minor-seventh", "maj9" => "major-ninth", "m9" => "minor-ninth",
            "dim" => "diminished", "dim7" => "diminished-seventh", "aug" => "augmented", "sus" or "sus4" or "4" or "7sus4" => "suspended-fourth", "add2" or "add9" => "major", "sus2" or "2" => "suspended-second",
            "6" => "major-sixth", "m6" => "minor-sixth", _ => "dominant-ninth"
        };
        // (as printed where the kind alone does not say it, or says it otherwise)
        string? text = chord.Kind switch { "add2" or "add9" => $"({chord.Kind})", "7sus4" or "dim7" or "2" or "4" => chord.Kind, _ => null };
        return new("harmony", Pitch("root", chord.Root), new XElement("kind", text is null ? null : new XAttribute("text", text), kind), chord.Bass is null ? null : Pitch("bass", chord.Bass),
            offset == 0 ? null : new XElement("offset", offset));
    }
}
