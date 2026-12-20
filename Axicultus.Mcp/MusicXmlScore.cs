using System.Text.Json.Serialization;
using System.Xml;
using System.Xml.Linq;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>An exact length in quarter notes (triplets stay exact).</summary>
public readonly record struct Rational : IComparable<Rational>
{
    public int CompareTo(Rational other) => (N * other.D).CompareTo(other.N * D);
    public long N { get; }
    public long D { get; }

    public Rational(long n, long d)
    {
        if (d == 0) throw new InvalidDataException("A duration has divisions 0.");
        if (d < 0) (n, d) = (-n, -d);
        long g = Gcd(Math.Abs(n), d);
        (N, D) = g > 1 ? (n / g, d / g) : (n, d);
    }

    public static readonly Rational Zero = new(0, 1);
    public static Rational operator +(Rational a, Rational b) => new(a.N * b.D + b.N * a.D, a.D * b.D);
    public static Rational operator -(Rational a, Rational b) => new(a.N * b.D - b.N * a.D, a.D * b.D);
    public static Rational operator *(Rational a, Rational b) => new(a.N * b.N, a.D * b.D);
    public static bool operator <(Rational a, Rational b) => a.N * b.D < b.N * a.D;
    public static bool operator >(Rational a, Rational b) => a.N * b.D > b.N * a.D;
    public override string ToString() => D == 1 ? N.ToString() : $"{N}/{D}";
    private static long Gcd(long a, long b) => b == 0 ? Math.Max(a, 1) : Gcd(b, a % b);
}

/// <summary>A note or rest as read: Pitch "F#4" or "rest"; Duration in quarter notes ("1/2" is an eighth); Type the written
/// value ("eighth.", "eighth 3:2" in a triplet); Tie set when the note is tied to the next one.</summary>
public sealed record ScoreNote(string Pitch, string Duration, string Type, bool? Tie)
{
    [JsonIgnore] public Rational Length { get; init; }
    [JsonIgnore] public int? Midi { get; init; }
    [JsonIgnore] public bool IsRest => Midi is null;
    [JsonIgnore] public bool Chord { get; init; }
    [JsonIgnore] public bool TieStop { get; init; }
    /// <summary>Where the note starts in its bar (quarter notes; a chord note where its chord starts) and its voice.</summary>
    [JsonIgnore] public Rational Onset { get; init; }
    [JsonIgnore] public string Voice { get; init; } = "1";
    /// <summary>Slurs this note starts and ends (a note inside a slur is sung on the syllable before it).</summary>
    [JsonIgnore] public int SlurStarts { get; init; }
    [JsonIgnore] public int SlurStops { get; init; }
    /// <summary>Extend: the syllable is held over the notes after it (a melisma line). EndLine and EndParagraph: the
    /// syllable ends a phrase (a line of the slides), or a paragraph (the slide too).</summary>
    [JsonIgnore] public IReadOnlyList<(string Verse, string Syllabic, string Text, bool Extend, bool EndLine, bool EndParagraph)> Lyrics { get; init; } = [];

    public override string ToString() => IsRest ? $"rest {Type}" : $"{Pitch} {Type}{(Tie == true ? "~" : "")}";
}

/// <summary>One bar as written. Index counts the bars from 1; Number is the MusicXML measure number (two bars joined
/// for a comparison: "7+8", Index then the first one's). Length is the sum of its durations in quarter notes, Time the
/// time signature. BeatsDiffer is set when the length does not fit the time signature (a pickup, the bar that completes
/// it and a short bar marked implicit are not counted); Note says why a short bar was accepted or what it may be.</summary>
public sealed record ScoreMeasure(int Index, string Number, string? Time, string Length, bool? BeatsDiffer, string? Note, IReadOnlyList<ScoreNote> Notes)
{
    [JsonIgnore] public Rational Actual { get; init; }
    [JsonIgnore] public Rational? Expected { get; init; }
    /// <summary>The measure has implicit="yes": a part of a bar (pickup, the bar completing it, a bar split at a repeat).</summary>
    [JsonIgnore] public bool Implicit { get; init; }
    /// <summary>The measure elements of the document (one, or two joined).</summary>
    [JsonIgnore] public IReadOnlyList<XElement> Elements { get; init; } = [];
}

/// <summary>A MusicXML (score-partwise) file read safely: no DTD, no external resource, first part only, grace notes,
/// dynamics, words and volta numbers left out.</summary>
public sealed class MusicXmlScore
{
    public const long MaxBytes = 5L * 1024 * 1024;

    public required XDocument Document { get; init; }
    public required IReadOnlyList<ScoreMeasure> Measures { get; init; }
    public string? Title { get; init; }
    /// <summary>The file's bytes as read (null when parsed from a document): what was checked is what is hashed and kept.</summary>
    public byte[]? Bytes { get; init; }
    /// <summary>What the reading left out or MuseScore will fill in: the parts after the first, a voice ending before its bar.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
    /// <summary>Notes and rests whose written value (type, dots, tuplet) is not their duration, each with its bar and place.</summary>
    public IReadOnlyList<string> ValueProblems { get; init; } = [];

    /// <summary>The file's bytes, at most <see cref="MaxBytes"/> (read once: the size is checked on what is read).</summary>
    public static byte[] ReadBytes(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        string TooBig(long length) => $"'{path}' is {length / 1024} KB; a MusicXML file may be at most {MaxBytes / (1024 * 1024)} MB.";
        if (stream.Length > MaxBytes) throw new McpException(TooBig(stream.Length));
        var bytes = new byte[MaxBytes + 1];
        int count = 0, read;
        while (count < bytes.Length && (read = stream.Read(bytes, count, bytes.Length - count)) > 0) count += read;
        if (count > MaxBytes) throw new McpException(TooBig(count));
        return bytes[..count];
    }

    /// <summary>Opens without processing the DOCTYPE (MusicXML files have one) and without any resolver, so an entity
    /// or a DTD URL is never fetched; an entity reference then makes the file invalid.</summary>
    public static XDocument Load(byte[] bytes, bool comments = false)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null, MaxCharactersFromEntities = 1024, IgnoreComments = !comments };
        using var reader = XmlReader.Create(new MemoryStream(bytes, writable: false), settings);
        return XDocument.Load(reader, LoadOptions.None);
    }

    public static MusicXmlScore Read(string path)
    {
        byte[] bytes = ReadBytes(path);
        return Parse(Load(bytes), bytes);
    }

    public static MusicXmlScore Parse(XDocument document) => Parse(document, null);

    private static MusicXmlScore Parse(XDocument document, byte[]? bytes)
    {
        var root = document.Root;
        if (root?.Name.LocalName == "score-timewise") throw new McpException("This is a score-timewise MusicXML; only score-partwise is read.");
        if (root?.Name.LocalName != "score-partwise") throw new McpException($"This is not a MusicXML score (root element <{root?.Name.LocalName}>).");
        var part = root.Elements("part").FirstOrDefault() ?? throw new McpException("The MusicXML has no <part>.");
        var warnings = new List<string>();
        int parts = root.Elements("part").Count();
        if (parts > 1)
            warnings.Add($"the MusicXML has {parts} parts: only the first, {PartName(root, part)}, is read and drawn.");
        var raw = new List<RawMeasure>();
        var problems = new List<string>();
        int divisions = 0;
        Rational? expected = null;
        string? time = null;
        foreach (var measure in part.Elements("measure"))
        {
            var notes = new List<ScoreNote>();
            Rational cursor = Rational.Zero, end = Rational.Zero, onset = Rational.Zero;
            string voice = "1";
            var voiceEnds = new Dictionary<string, Rational>();
            foreach (var element in measure.Elements())
            {
                switch (element.Name.LocalName)
                {
                    case "attributes":
                        if (element.Element("divisions") is { } div)
                            divisions = int.TryParse(div.Value, out int d) && d > 0 ? d : throw new McpException($"Measure {measure.Attribute("number")?.Value}: divisions '{div.Value}' is not a positive number.");
                        if (element.Element("time") is { } t) (expected, time) = TimeSignature(t);
                        break;
                    case "backup":
                        cursor -= Length(element, divisions, measure);
                        break;
                    case "forward":
                        cursor += Length(element, divisions, measure);
                        if (cursor > end) end = cursor;
                        voice = element.Element("voice")?.Value.Trim() is { Length: > 0 } v ? v : voice;
                        if (voiceEnds.TryGetValue(voice, out var reached) && cursor > reached) voiceEnds[voice] = cursor;
                        break;
                    case "note":
                        if (element.Element("grace") is not null || element.Element("cue") is not null) break;
                        bool chord = element.Element("chord") is not null;
                        if (!chord) onset = cursor;
                        voice = element.Element("voice")?.Value.Trim() is { Length: > 0 } nv ? nv : "1";
                        var note = Note(element, divisions, measure) with { Onset = onset, Voice = voice };
                        notes.Add(note);
                        if (!note.Chord) cursor += note.Length;
                        if (cursor > end) end = cursor;
                        if (!voiceEnds.TryGetValue(voice, out var before) || cursor > before) voiceEnds[voice] = cursor;
                        if (ValueProblem(element, note, expected) is { } problem)
                            problems.Add($"bar {raw.Count + 1} (measure number {measure.Attribute("number")?.Value}), note {notes.Count} at {onset} quarter notes: {problem}");
                        break;
                }
            }
            if (voiceEnds.Count > 1)
                foreach (var (v, reached) in voiceEnds.Where(e => e.Value < end).OrderBy(e => e.Key, StringComparer.Ordinal))
                    warnings.Add($"bar {raw.Count + 1} (measure number {measure.Attribute("number")?.Value}): voice {v} ends at {reached} quarter notes, " +
                        $"before the bar's end at {end}, without <forward>: MuseScore fills it with rests.");
            raw.Add(new RawMeasure(raw.Count + 1, measure, notes, end, expected, time, (string?)measure.Attribute("implicit") == "yes"));
        }
        if (raw.Count == 0) throw new McpException("The MusicXML has no measures.");
        string? title = (root.Element("work")?.Element("work-title")?.Value ?? root.Element("movement-title")?.Value)?.Trim();
        return new MusicXmlScore { Document = document, raw = raw, Measures = Check(raw.Select(m => new List<RawMeasure> { m }).ToList()),
            Title = string.IsNullOrEmpty(title) ? null : title, Bytes = bytes, Warnings = warnings, ValueProblems = problems };
    }

    private static string PartName(XElement root, XElement part)
    {
        string id = (string?)part.Attribute("id") ?? "";
        string? name = root.Element("part-list")?.Elements("score-part").FirstOrDefault(p => (string?)p.Attribute("id") == id)?.Element("part-name")?.Value.Trim();
        return string.IsNullOrEmpty(name) ? $"id {id}" : $"\"{name}\" (id {id})";
    }

    /// <summary>The checks of the agent's own MusicXML before it is drawn or compared (homr's reading is not held to them):
    /// every bar has a time signature, and every note's written value is its duration. Throws with every bar named.</summary>
    public void CheckWritten(string refused)
    {
        var untimed = Measures.Where(m => m.Expected is null).Select(m => m.Number).ToList();
        if (untimed.Count > 0)
            throw new McpException($"{refused}: no time signature: add <time> (beats and beat-type) to the <attributes> of the first measure " +
                $"(a senza misura time is not read either). Bars without one: {string.Join(", ", untimed.Take(10))}{(untimed.Count > 10 ? ", ..." : "")}.");
        if (ValueProblems.Count > 0)
            throw new McpException($"{refused}: the written value of these notes (<type>, <dot/>, <time-modification>, as MuseScore draws them) is not " +
                $"their <duration>: {string.Join("; ", ValueProblems.Take(20))}{(ValueProblems.Count > 20 ? $"; and {ValueProblems.Count - 20} more" : "")}. " +
                "Write each note's duration and its type, dots and tuplet so that they agree, as the picture shows the note.");
    }

    private static readonly Dictionary<string, Rational> NoteValues = new()
    {
        ["maxima"] = new(32, 1), ["long"] = new(16, 1), ["breve"] = new(8, 1), ["whole"] = new(4, 1), ["half"] = new(2, 1), ["quarter"] = new(1, 1),
        ["eighth"] = new(1, 2), ["16th"] = new(1, 4), ["32nd"] = new(1, 8), ["64th"] = new(1, 16), ["128th"] = new(1, 32), ["256th"] = new(1, 64),
        ["512th"] = new(1, 128), ["1024th"] = new(1, 256)
    };

    /// <summary>Why a note's written value is not its duration, or null. Not checked: a note without &lt;type&gt; (MuseScore
    /// then draws it from its duration), a chord note without duration (it takes its chord's), a whole-bar rest (measure="yes",
    /// or a whole rest as long as its bar: a whole rest means "the whole bar" in any time); grace and cue notes are not read.</summary>
    private static string? ValueProblem(XElement element, ScoreNote note, Rational? bar)
    {
        if (element.Element("type")?.Value.Trim() is not { Length: > 0 } type) return null;
        if (note.Chord && element.Element("duration") is null) return null;
        if (element.Element("rest") is { } rest && ((string?)rest.Attribute("measure") == "yes"
            || (type == "whole" && !element.Elements("dot").Any() && bar is { } full && note.Length == full))) return null;
        if (!NoteValues.TryGetValue(type, out var value)) return $"<type>{type}</type> is not a note value";
        int dots = element.Elements("dot").Count();
        if (dots > 4) return $"{dots} dots are not read";
        var written = value * new Rational((1L << (dots + 1)) - 1, 1L << dots);
        if (element.Element("time-modification") is { } tm)
        {
            if (!long.TryParse(tm.Element("actual-notes")?.Value, out long actual) || !long.TryParse(tm.Element("normal-notes")?.Value, out long normal) || actual <= 0 || normal <= 0)
                return "its <time-modification> needs whole numbers in actual-notes and normal-notes";
            written *= new Rational(normal, actual);
        }
        return written == note.Length ? null : $"written {note.Type} ({written} quarter notes), duration {note.Length}";
    }

    private List<RawMeasure> raw = [];

    private sealed record RawMeasure(int Position, XElement Element, List<ScoreNote> Notes, Rational Actual, Rational? Expected, string? Time, bool Implicit);

    private static bool Short(RawMeasure m) => m.Expected is { } full && m.Actual < full && m.Actual > Rational.Zero;

    /// <summary>The bars for a comparison: two short bars in a row that make one full bar are joined (homr reads a bar
    /// split at a line end as two bars; a transcription may split a bar at a repeat). A short first bar and the short last
    /// bar that completes it stay as they are. Joined lists each join, e.g. "bars 5+6 joined".</summary>
    public (IReadOnlyList<ScoreMeasure> Measures, IReadOnlyList<string> Joined) JoinSplitBars()
    {
        var groups = new List<List<RawMeasure>>();
        var joined = new List<string>();
        bool pickup = Short(raw[0]);
        for (int i = 0; i < raw.Count; i++)
        {
            var a = raw[i];
            if (i > 0 && i + 1 < raw.Count && raw[i + 1] is var b && Short(a) && Short(b) && b.Expected == a.Expected && a.Actual + b.Actual == a.Expected
                && !(pickup && i + 1 == raw.Count - 1 && raw[0].Actual + b.Actual == b.Expected))
            {
                groups.Add([a, b]);
                joined.Add($"bars {a.Position}+{b.Position} joined");
                i++;
            }
            else groups.Add([a]);
        }
        return (Check(groups), joined);
    }

    private static List<ScoreMeasure> Check(List<List<RawMeasure>> groups)
    {
        var result = new List<ScoreMeasure>();
        Rational? pickup = null;
        for (int i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            var first = group[0];
            Rational actual = group.Aggregate(Rational.Zero, (sum, m) => sum + m.Actual);
            bool? differ = null;
            string? note = null;
            if (first.Expected is not { } full) note = "no time signature: not checked";
            else if (actual == full) { }
            else if (actual < full && i == 0 && groups.Count > 1) { note = "pickup"; pickup = actual; }
            else if (actual < full && i == groups.Count - 1 && pickup is { } p && p + actual == full) note = "completes the pickup";
            else if (actual < full && group.Count == 1 && first.Implicit) note = "marked implicit (part of a bar)";
            else
            {
                differ = true;
                if (group.Count == 1 && i + 1 < groups.Count && groups[i + 1] is [var next] && next.Expected == full && actual + next.Actual == full)
                    note = $"with bar {next.Position} it makes one full bar (a bar split at a line end?)";
            }
            var notes = MergeRests(group.SelectMany(m => m.Notes));
            result.Add(new ScoreMeasure(first.Position, string.Join("+", group.Select(m => (string?)m.Element.Attribute("number") ?? "?")), first.Time,
                actual.ToString(), differ, note, notes)
            { Actual = actual, Expected = first.Expected, Implicit = group.All(m => m.Implicit), Elements = group.Select(m => m.Element).ToList() });
        }
        return result;
    }

    // Rests in a row are one rest of their total length, so a whole rest and two half rests read the same.
    private static List<ScoreNote> MergeRests(IEnumerable<ScoreNote> notes)
    {
        var result = new List<ScoreNote>();
        foreach (var note in notes)
        {
            if (note.IsRest && result.Count > 0 && result[^1].IsRest)
            {
                var previous = result[^1];
                var length = previous.Length + note.Length;
                result[^1] = previous with { Duration = length.ToString(), Type = previous.Type + "+" + note.Type, Length = length };
            }
            else result.Add(note);
        }
        return result;
    }

    // Senza misura has no bar length: such bars are not checked (and the agent's score is refused, see CheckWritten).
    private static (Rational?, string) TimeSignature(XElement time)
    {
        if (time.Element("senza-misura") is not null) return (null, "senza misura");
        var beats = time.Elements("beats").ToList();
        var types = time.Elements("beat-type").ToList();
        if (beats.Count == 0 || beats.Count != types.Count) throw new McpException("A <time> element needs beats and beat-type.");
        Rational total = Rational.Zero;
        for (int i = 0; i < beats.Count; i++)
        {
            long count = beats[i].Value.Split('+').Sum(b => long.TryParse(b.Trim(), out long n) && n > 0 ? n : throw new McpException($"Time signature beats '{beats[i].Value}' is not read."));
            long type = long.TryParse(types[i].Value, out long t) && t > 0 ? t : throw new McpException($"Time signature beat-type '{types[i].Value}' is not read.");
            total += new Rational(count * 4, type);
        }
        return (total, string.Join("+", beats.Select((b, i) => $"{b.Value}/{types[i].Value}")));
    }

    private static Rational Length(XElement element, int divisions, XElement measure)
    {
        if (divisions <= 0) throw new McpException($"Measure {measure.Attribute("number")?.Value}: a duration comes before <divisions>.");
        string? text = element.Element("duration")?.Value;
        return long.TryParse(text, out long value) && value >= 0 ? new Rational(value, divisions)
            : throw new McpException($"Measure {measure.Attribute("number")?.Value}: duration '{text}' is not a whole number.");
    }

    private static readonly Dictionary<string, int> Steps = new() { ["C"] = 0, ["D"] = 2, ["E"] = 4, ["F"] = 5, ["G"] = 7, ["A"] = 9, ["B"] = 11 };

    private static ScoreNote Note(XElement note, int divisions, XElement measure)
    {
        bool chord = note.Element("chord") is not null;
        Rational length = chord && note.Element("duration") is null ? Rational.Zero : Length(note, divisions, measure);
        string type = (note.Element("type")?.Value ?? (note.Element("rest")?.Attribute("measure")?.Value == "yes" ? "measure" : "?"))
            + new string('.', note.Elements("dot").Count());
        if (note.Element("time-modification") is { } tm) type += $" {tm.Element("actual-notes")?.Value}:{tm.Element("normal-notes")?.Value}";
        bool tie = note.Elements("tie").Any(t => (string?)t.Attribute("type") == "start")
                   || note.Element("notations")?.Elements("tied").Any(t => (string?)t.Attribute("type") == "start") == true;
        bool tieStop = note.Elements("tie").Any(t => (string?)t.Attribute("type") == "stop")
                       || note.Element("notations")?.Elements("tied").Any(t => (string?)t.Attribute("type") == "stop") == true;
        var lyrics = note.Elements("lyric").Select(l => ((string?)l.Attribute("number") ?? "1", l.Element("syllabic")?.Value ?? "single",
            string.Concat(l.Elements("text").Select(t => t.Value)), l.Element("extend") is { } e && (string?)e.Attribute("type") is null or "start",
            l.Element("end-line") is not null, l.Element("end-paragraph") is not null)).ToList();
        var slurs = note.Elements("notations").Elements("slur").ToList();
        int slurStarts = slurs.Count(s => (string?)s.Attribute("type") == "start"), slurStops = slurs.Count(s => (string?)s.Attribute("type") == "stop");
        if (note.Element("pitch") is not { } pitch)
        {
            string what = note.Element("rest") is not null ? "rest" : "unpitched";
            return new ScoreNote(what, length.ToString(), type, null)
            { Length = length, Midi = what == "rest" ? null : -1, Chord = chord, Lyrics = lyrics, SlurStarts = slurStarts, SlurStops = slurStops };
        }
        string step = pitch.Element("step")?.Value.Trim().ToUpperInvariant() ?? "";
        if (!Steps.TryGetValue(step, out int semitone) || !int.TryParse(pitch.Element("octave")?.Value, out int octave))
            throw new McpException($"Measure {measure.Attribute("number")?.Value}: a pitch without a valid step and octave.");
        int alter = (int)Math.Round(double.TryParse(pitch.Element("alter")?.Value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double a) ? a : 0);
        string accidental = alter switch { > 0 => new string('#', alter), < 0 => new string('b', -alter), _ => "" };
        return new ScoreNote($"{step}{accidental}{octave}", length.ToString(), type, tie ? true : null)
        { Length = length, Midi = (octave + 1) * 12 + semitone + alter, Chord = chord, TieStop = tieStop, Lyrics = lyrics, SlurStarts = slurStarts, SlurStops = slurStops };
    }
}
