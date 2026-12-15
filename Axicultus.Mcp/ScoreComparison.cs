namespace Axicultus.Mcp;

/// <summary>One bar where the agent's score and homr's reading differ. Measure/AgentNumber are the agent's bar (null when
/// the bar is only in the reading), ReadingMeasure/ReadingNumber homr's. Agent and Reading list each side's notes.</summary>
public sealed record MeasureDifference(int? Measure, string? AgentNumber, int? ReadingMeasure, string? ReadingNumber, string Reason, string Agent, string Reading);

/// <summary>Status, to quote as it is: "no independent reading", "n measures differ" or "no difference". Joined lists
/// every pair of short bars that was joined into one bar before comparing, per side. Record: the check record written
/// (its path), or why there is none. NotCompared: what the comparison leaves out, so "no difference" says nothing about it.</summary>
public sealed record ScoreComparison(string Status, string MusicXml, string Image, int AgentMeasures, int? ReadingMeasures, string? MeasureCount,
    IReadOnlyList<string> Joined, IReadOnlyList<MeasureDifference> Differences, IReadOnlyList<int>? ReadingFlagged, string? Problem)
{
    public string? Record { get; init; }
    public string NotCompared { get; init; } = ScoreCompare.NotCompared;
}

/// <summary>A score_compare result kept for the MusicXML it compared (by the SHA-256 of its bytes): the status, the
/// picture compared with (its SHA-256 and name) and when.</summary>
public sealed record ScoreCheckRecord(string MusicXmlSha256, string MusicXml, string Status, string PictureSha256, string Picture, DateTimeOffset Checked);

/// <summary>The independent checks of scores, one file per MusicXML in Admin\Mcp\scores\checks (the newest replaces an
/// older one; never purged). score_deck_create and library_add give a deck the check of the exact bytes it was drawn from.</summary>
public static class ScoreCheck
{
    public const string None = "no independent check";

    public static string Folder(DataRoot root) => Path.Combine(ScoreDeck.ScoresFolder(root), "checks");

    public static string Sha(byte[] musicXml) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(musicXml));

    /// <summary>Keeps <paramref name="check"/>; returns the record's path, or "not recorded: why".</summary>
    public static string Record(DataRoot root, ScoreCheckRecord check)
    {
        if (!Directory.Exists(root.Path)) return $"not recorded: the data root {root.Path} does not exist";
        try
        {
            Directory.CreateDirectory(Folder(root));
            string path = Path.Combine(Folder(root), check.MusicXmlSha256 + ".json");
            JobStore.Replace(path, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(check, ReadTools.Json), createNew: !File.Exists(path));
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return $"not recorded: {ex.Message}"; }
    }

    /// <summary>The recorded check of the MusicXML with this SHA-256 as the deck states it, or null when there is none.</summary>
    public static string? Describe(DataRoot root, string? musicXmlSha256)
    {
        if (musicXmlSha256 is null || !System.Text.RegularExpressions.Regex.IsMatch(musicXmlSha256, "^[0-9a-f]{64}$")) return null;
        string path = Path.Combine(Folder(root), musicXmlSha256 + ".json");
        if (!File.Exists(path)) return null;
        try
        {
            var check = System.Text.Json.JsonSerializer.Deserialize<ScoreCheckRecord>(DataRoot.ReadJson(path), ReadTools.Json);
            return check is null ? null : $"{check.Status} (score_compare with the picture {check.Picture}, {check.Checked.LocalDateTime:yyyy-MM-dd HH:mm})";
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException or UnauthorizedAccessException) { return null; }
    }
}

/// <summary>The agent's MusicXML against homr's reading of the picture, bar by bar: bar count, note count, pitch (by sound,
/// so F#4 and Gb4 are equal), duration, ties. On both sides two short bars that make one full bar are joined first (a short
/// first bar and the short last bar completing it are not), each join listed; rests in a row are one rest.</summary>
public static class ScoreCompare
{
    public const string NoReading = "no independent reading", NoDifference = "no difference";

    /// <summary>What <see cref="Compare"/> does not compare: only bars, notes, rests, pitches, durations and ties are.</summary>
    public const string NotCompared = "Not compared, so check them against the picture yourself: lyrics (syllables, syllabic marks, verse lines), " +
        "slurs, chord symbols, repeats and endings (barlines, voltas, segno, coda, D.C./D.S., Fine), line and paragraph marks (end-line, end-paragraph), " +
        "beams, key and time signatures and clefs as written (only their effect on pitches and bar lengths is compared), dynamics and other directions.";

    public static ScoreComparison Compare(string musicXml, MusicXmlScore agent, ScoreReading reading)
    {
        if (reading.Score is not { } read)
            return new(NoReading, musicXml, reading.Image, agent.Measures.Count, null, null, [], [], null, reading.Problem ?? "homr gave no reading.");
        var (a, agentJoined) = agent.JoinSplitBars();
        var (b, readingJoined) = read.JoinSplitBars();
        var joined = agentJoined.Select(j => "agent " + j).Concat(readingJoined.Select(j => "homr " + j)).ToList();
        var differences = new List<MeasureDifference>();
        foreach (var (i, j) in Align(a, b))
        {
            if (i is { } x && j is { } y)
            {
                if (Difference(a[x], b[y]) is { } reason)
                    differences.Add(new(a[x].Index, a[x].Number, b[y].Index, b[y].Number, reason, Text(a[x]), Text(b[y])));
            }
            else if (i is { } only)
                differences.Add(new(a[only].Index, a[only].Number, null, null, "bar only in the agent's score", Text(a[only]), ""));
            else
                differences.Add(new(null, null, b[j!.Value].Index, b[j.Value].Number, "bar only in homr's reading", "", Text(b[j.Value])));
        }
        string status = differences.Count switch { 0 => NoDifference, 1 => "1 measure differs", var n => $"{n} measures differ" };
        string? count = a.Count == b.Count ? null : $"the agent's score has {a.Count} bars, homr's reading {b.Count}";
        return new(status, musicXml, reading.Image, a.Count, b.Count, count, joined, differences, reading.Flagged, null);
    }

    /// <summary>Why two bars differ, or null when they are the same.</summary>
    public static string? Difference(ScoreMeasure a, ScoreMeasure b)
    {
        var x = a.Notes;
        var y = b.Notes;
        int notesA = x.Count(n => !n.IsRest), notesB = y.Count(n => !n.IsRest);
        if (x.Count != y.Count)
        {
            string reason = notesA != notesB ? $"note count {notesA} vs {notesB}" : $"rest count {x.Count - notesA} vs {y.Count - notesB}";
            return a.Actual == b.Actual ? reason : $"{reason}; length {a.Length} vs {b.Length} quarter notes";
        }
        var reasons = new List<string>();
        for (int k = 0; k < x.Count; k++)
        {
            var (n, m) = (x[k], y[k]);
            if (n.IsRest != m.IsRest || n.Midi != m.Midi) reasons.Add($"note {k + 1} pitch {n.Pitch} vs {m.Pitch}");
            if (n.Length != m.Length) reasons.Add($"note {k + 1} duration {n.Type} vs {m.Type}");
            if (!n.IsRest && !m.IsRest && (n.Tie == true) != (m.Tie == true)) reasons.Add($"note {k + 1} {(n.Tie == true ? "tied in the agent's score only" : "tied in homr's reading only")}");
        }
        return reasons.Count == 0 ? null : string.Join("; ", reasons);
    }

    private static string Text(ScoreMeasure measure) => string.Join(", ", measure.Notes);

    // Edit-distance alignment of the bars: a changed bar costs less than a bar missing on one side and one extra on the
    // other, so bars are only left unmatched where the counts differ.
    private static List<(int?, int?)> Align(IReadOnlyList<ScoreMeasure> a, IReadOnlyList<ScoreMeasure> b)
    {
        const double gap = 1.0;
        double Cost(int i, int j) => Difference(a[i], b[j]) is null ? 0 : a[i].Notes.Count == b[j].Notes.Count ? 0.6 : 0.9;
        var d = new double[a.Count + 1, b.Count + 1];
        for (int i = 1; i <= a.Count; i++) d[i, 0] = i * gap;
        for (int j = 1; j <= b.Count; j++) d[0, j] = j * gap;
        for (int i = 1; i <= a.Count; i++)
            for (int j = 1; j <= b.Count; j++)
                d[i, j] = Math.Min(d[i - 1, j - 1] + Cost(i - 1, j - 1), Math.Min(d[i - 1, j] + gap, d[i, j - 1] + gap));
        var path = new List<(int?, int?)>();
        for (int i = a.Count, j = b.Count; i > 0 || j > 0;)
        {
            if (i > 0 && j > 0 && Math.Abs(d[i, j] - (d[i - 1, j - 1] + Cost(i - 1, j - 1))) < 1e-9) { path.Add((--i, --j)); }
            else if (i > 0 && Math.Abs(d[i, j] - (d[i - 1, j] + gap)) < 1e-9) { path.Add((--i, null)); }
            else { path.Add((null, --j)); }
        }
        path.Reverse();
        return path;
    }
}
