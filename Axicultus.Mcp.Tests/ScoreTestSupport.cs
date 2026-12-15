using System.Diagnostics;
using System.Text;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>Hand-written MusicXML for the score tests. A bar is a string of notes "C4:q D4:e. F#4:h~ r:q": pitch or r,
/// value w h q e s with dots, ~ ties to the next note. A bar starting with "|" begins a new line, with "*" is implicit.</summary>
public static class Scores
{
    private static readonly Dictionary<char, (int Divisions, string Type)> Values = new()
    {
        ['w'] = (16, "whole"), ['h'] = (8, "half"), ['q'] = (4, "quarter"), ['e'] = (2, "eighth"), ['s'] = (1, "16th")
    };

    public const string DocType = "<!DOCTYPE score-partwise PUBLIC \"-//Recordare//DTD MusicXML 3.1 Partwise//EN\" \"http://www.musicxml.org/dtds/partwise.dtd\">";

    public static string Xml(string time, params string[] bars)
    {
        const string title = "시험 곡";
        var (beats, beatType) = (time.Split('/')[0], time.Split('/')[1]);
        var xml = new StringBuilder($"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n{DocType}\n<score-partwise version=\"3.1\"><work><work-title>{title}</work-title></work>" +
            "<part-list><score-part id=\"P1\"><part-name>Voice</part-name></score-part></part-list><part id=\"P1\">");
        for (int i = 0; i < bars.Length; i++)
        {
            string bar = bars[i];
            bool newLine = bar.StartsWith('|'), isImplicit = bar.StartsWith('*');
            bar = bar.TrimStart('|', '*');
            xml.Append($"<measure number=\"{i + 1}\"{(isImplicit ? " implicit=\"yes\"" : "")}>");
            if (newLine) xml.Append("<print new-system=\"yes\"/>");
            if (i == 0) xml.Append($"<attributes><divisions>4</divisions><key><fifths>0</fifths></key><time><beats>{beats}</beats><beat-type>{beatType}</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>");
            bool tiedFromBefore = i > 0 && bars[i - 1].TrimEnd().EndsWith('~');
            foreach (string token in bar.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                bool tie = token.EndsWith('~');
                string[] parts = token.TrimEnd('~').Split(':');
                int dots = parts[1].Count(c => c == '.');
                var (divisions, type) = Values[parts[1][0]];
                int duration = divisions + (dots > 0 ? divisions / 2 : 0);
                xml.Append("<note>");
                if (parts[0] == "r") xml.Append("<rest/>");
                else
                {
                    string step = parts[0][..1], octave = parts[0][^1..];
                    int alter = parts[0].Count(c => c == '#') - parts[0].Count(c => c == 'b');
                    xml.Append($"<pitch><step>{step}</step>{(alter != 0 ? $"<alter>{alter}</alter>" : "")}<octave>{octave}</octave></pitch>");
                }
                xml.Append($"<duration>{duration}</duration>");
                if (tiedFromBefore) xml.Append("<tie type=\"stop\"/>");
                if (tie) xml.Append("<tie type=\"start\"/>");
                xml.Append($"<voice>1</voice><type>{type}</type>{string.Concat(Enumerable.Repeat("<dot/>", dots))}");
                var tied = (tiedFromBefore ? "<tied type=\"stop\"/>" : "") + (tie ? "<tied type=\"start\"/>" : "");
                if (tied.Length > 0) xml.Append($"<notations>{tied}</notations>");
                xml.Append("</note>");
                tiedFromBefore = tie;
            }
            xml.Append("</measure>");
        }
        return xml.Append("</part></score-partwise>").ToString();
    }

    public static MusicXmlScore Parse(string xml) => MusicXmlScore.Parse(System.Xml.Linq.XDocument.Parse(xml.Replace(DocType, "")));

    /// <summary>Adds MusicXML to measure <paramref name="bar"/> (its number), at its start or its end: a barline, a direction.</summary>
    public static string Mark(string xml, int bar, string fragment, bool atEnd = false)
    {
        var document = System.Xml.Linq.XDocument.Parse(xml.Replace(DocType, ""));
        var measure = document.Descendants("measure").Single(m => (string?)m.Attribute("number") == bar.ToString());
        var element = System.Xml.Linq.XElement.Parse(fragment);
        if (atEnd) measure.Add(element); else measure.AddFirst(element);
        return document.ToString();
    }

    public const string ForwardRepeat = "<barline location=\"left\"><repeat direction=\"forward\"/></barline>";
    public static string BackwardRepeat(int? times = null) =>
        $"<barline location=\"right\"><bar-style>light-heavy</bar-style><repeat direction=\"backward\"{(times is { } t ? $" times=\"{t}\"" : "")}/></barline>";
    public static string Ending(string numbers, string type, string location) =>
        $"<barline location=\"{location}\"><ending number=\"{numbers}\" type=\"{type}\"/></barline>";
    public static string Words(string text) => $"<direction><direction-type><words>{text}</words></direction-type></direction>";

    /// <summary>Gives every note of measure <paramref name="bar"/> one syllable per lyric line: line k of bar 3 sings "k3".</summary>
    public static string Sing(string xml, int bar, params int[] lines)
    {
        var document = System.Xml.Linq.XDocument.Parse(xml.Replace(DocType, ""));
        var measure = document.Descendants("measure").Single(m => (string?)m.Attribute("number") == bar.ToString());
        foreach (var note in measure.Elements("note").Where(n => n.Element("rest") is null))
            foreach (int line in lines)
                note.Add(new System.Xml.Linq.XElement("lyric", new System.Xml.Linq.XAttribute("number", line),
                    new System.Xml.Linq.XElement("syllabic", "single"), new System.Xml.Linq.XElement("text", $"{line}-{bar}")));
        return document.ToString();
    }

    /// <summary>Sings <paramref name="text"/> on lyric line <paramref name="line"/>, one character per note in order (rests,
    /// chord notes and notes tied from before skipped; "_" is a note without a syllable): words split by spaces (syllabic
    /// begin, middle, end, single), "/" ends a phrase (end-line), "//" a paragraph (end-paragraph).</summary>
    public static string Words(string xml, string text, int line = 1)
    {
        var document = System.Xml.Linq.XDocument.Parse(xml.Replace(DocType, ""));
        var notes = document.Descendants("note").Where(n => n.Element("rest") is null && n.Element("chord") is null
            && !n.Elements("tie").Any(t => (string?)t.Attribute("type") == "stop")).ToList();
        int k = 0;
        bool wordStart = true;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is ' ' or '/') continue;
            var note = notes[k++];
            if (c == '_') continue;
            int j = i + 1;
            while (j < text.Length && text[j] == '_') j++;
            string gap = "";
            while (j < text.Length && text[j] is ' ' or '/' or '_') gap += text[j++];
            bool wordEnd = gap.Trim('_').Length > 0 || j >= text.Length;
            var lyric = new System.Xml.Linq.XElement("lyric", new System.Xml.Linq.XAttribute("number", line),
                new System.Xml.Linq.XElement("syllabic", (wordStart, wordEnd) switch { (true, true) => "single", (true, false) => "begin", (false, true) => "end", _ => "middle" }),
                new System.Xml.Linq.XElement("text", c.ToString()));
            if (gap.Contains("//")) lyric.Add(new System.Xml.Linq.XElement("end-paragraph"));
            else if (gap.Contains('/')) lyric.Add(new System.Xml.Linq.XElement("end-line"));
            note.Add(lyric);
            wordStart = wordEnd;
        }
        return document.ToString();
    }

    /// <summary>The JobStore the score tools take, with an on-air mark of the test's own name (never a real app's).</summary>
    public static JobStore Jobs(DataRoot root, string? markName = null)
    {
        string mark = markName ?? @"Local\Axicultus.ShowOnAir.test-" + Guid.NewGuid().ToString("N");
        return new JobStore(root, () => Axicultus.Module.OnAirMark.Exists(mark));
    }

    public static ScoreReading Reading(string xml) =>
        new(@"C:\x\score.png", "sha", "engine", 1, false, 0, [], [], null) { Score = Parse(xml) };

    /// <summary>MuseScore Studio 4 as MuseScoreEngine.Find looks for it, or null.</summary>
    public static string? MuseScore() =>
        new[] { Environment.GetEnvironmentVariable("AXICULTUS_MUSESCORE_EXE"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Axicultus", "Engines", "MuseScore-4.6.5", "bin", "MuseScore4.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "MuseScore 4", "bin", "MuseScore4.exe") }.FirstOrDefault(File.Exists);

    /// <summary>The homr engine folder of AXICULTUS_HOMR, or null when it is not set or holds no Python.</summary>
    public static string? Homr() => Environment.GetEnvironmentVariable("AXICULTUS_HOMR") is { Length: > 0 } folder
        && File.Exists(Path.Combine(folder, "python", "python.exe")) ? folder : null;

    /// <summary>Draws a MusicXML file as a PNG with MuseScore (A4 page, 150 dpi, margins trimmed): the picture homr reads.</summary>
    public static string Render(string musicXml, string png)
    {
        var start = new ProcessStartInfo(MuseScore()!) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true,
            WorkingDirectory = Path.GetDirectoryName(png)! };
        foreach (string a in new[] { "-r", "150", "-T", "16", "-o", png, musicXml }) start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000)) { process.Kill(true); throw new TimeoutException("MuseScore did not finish."); }
        Assert.True(process.ExitCode == 0, error.Result);
        string page = Path.Combine(Path.GetDirectoryName(png)!, Path.GetFileNameWithoutExtension(png) + "-1.png");
        return File.Exists(page) ? page : png;
    }
}

public sealed class MuseScoreFactAttribute : FactAttribute
{
    public MuseScoreFactAttribute() { if (Scores.MuseScore() is null) Skip = "MuseScore Studio 4 is not on this PC."; }
}

public sealed class MuseScoreTheoryAttribute : TheoryAttribute
{
    public MuseScoreTheoryAttribute() { if (Scores.MuseScore() is null) Skip = "MuseScore Studio 4 is not on this PC."; }
}

public sealed class HomrFactAttribute : FactAttribute
{
    public HomrFactAttribute()
    {
        if (Scores.Homr() is null) Skip = "AXICULTUS_HOMR does not name a homr engine folder.";
        else if (Scores.MuseScore() is null) Skip = "MuseScore Studio 4 is not on this PC (it draws the test pictures).";
    }
}
