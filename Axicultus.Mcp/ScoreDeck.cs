using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Axicultus.ScoreEditor;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>The lyrics of one verse pass as drawn (syllables of a word joined, words split by a space). Unmatched names
/// the bars where the notes to sing and the syllables do not match (a slur, a tie or an extend line lets a syllable
/// hold over several notes).</summary>
public sealed record VerseLyrics(string Verse, int Syllables, string Text, IReadOnlyList<string>? Unmatched);

/// <summary>Verse pass Verse starts on this slide; a pass with nothing to draw has no entry (and a warning).</summary>
public sealed record VerseSlide(int Verse, int Slide);

/// <summary>A line of a slide: its lyrics and where it starts, e.g. "bar 7 (folded 7), 3/2 quarter notes in" for a line
/// that starts inside the bar.</summary>
public sealed record ScoreLine(string Text, string Starts);

/// <summary>The lines of one slide, with the verse pass it belongs to.</summary>
public sealed record SlideLines(int Slide, int Verse, IReadOnlyList<ScoreLine> Lines);

/// <summary>A drawn score: Id (a new one for every call), the folder under Admin\Mcp\scores, the pptx, the folded MusicXML
/// as given and the unfolded one (real bars), one picture per slide; the singing order drawn and its warnings; the
/// summary of the drawn (unfolded) score with the folded bar number of each drawn bar; how the lyrics were drawn; the
/// lines of each slide and the phrases that were too wide for one line. Check: score_compare's recorded result for the
/// exact MusicXML drawn, or "no independent check".</summary>
public sealed record ScoreDeckResult(string Id, string Folder, string Pptx, string MusicXml, string UnfoldedMusicXml, IReadOnlyList<string> Slides,
    string FileName, string? Job, string? Title, string? Background, string BackgroundNote, int? BackgroundWash, LyricDrawing LyricDrawing, int FoldedMeasures, int Measures, IReadOnlyList<string> FoldedBars, IReadOnlyList<int> NotesPerMeasure,
    IReadOnlyList<OrderPass> Order, IReadOnlyList<VerseSlide> Verses, IReadOnlyList<VerseLyrics> Lyrics, IReadOnlyList<SlideLines> Lines, IReadOnlyList<PhraseSplit> PhraseSplits,
    IReadOnlyList<string> Warnings, string Check, string? PicturesNote)
{
    /// <summary>Where the singing order came from (<see cref="ScoreDeck.OrderFromMarks"/> or <see cref="ScoreDeck.OrderFromCaller"/>)
    /// and the folded bars it never sings, or null. Check is about the notes of the MusicXML, not about the order.</summary>
    public string OrderFrom { get; init; } = ScoreDeck.OrderFromMarks;
    public string? NeverSung { get; init; }
}

/// <summary>A stored deck: its manifest (deck.json) and which slide pictures this answer carries.</summary>
public sealed record ScoreDeckView(string Id, string Folder, JsonElement Manifest, int SlideCount, IReadOnlyList<int> Pictures, string? PicturesNote);

/// <summary>score_deck_create: the agent's folded MusicXML checked, unfolded into singing order, drawn by MuseScore in
/// the projection look (16:9 page, large staff and lyrics, two lines per slide or one when two do not fit, no page or bar
/// numbers; the answer's slides are always the ones MuseScore drew) and made into a
/// pptx of pictures. The source picture is never used.</summary>
public static class ScoreDeck
{
    public static string ScoresFolder(DataRoot root) => Path.Combine(root.Path, "Admin", "Mcp", "scores");

    public const string OrderFromMarks = "read from the marks of the score";
    public const string OrderFromCaller = "given by the caller (order), not read from the marks: the check does not cover it";

    public static string CheckFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || !Path.GetExtension(fileName).Equals(".pptx", StringComparison.OrdinalIgnoreCase) || fileName.Trim() != fileName || fileName.TrimEnd('.') != fileName)
            throw new McpException($"'{fileName}' is not a plain .pptx file name (no folder), e.g. \"예수 우리 왕이여 (G) 콘티.pptx\".");
        return fileName;
    }

    /// <summary>The checks before anything is drawn: the file, its size, the XML, a time signature, every note's written value
    /// against its duration (<see cref="MusicXmlScore.CheckWritten"/>) and every bar's length. A bar must fill its time
    /// signature exactly unless it is marked implicit, and an implicit bar may only be shorter. The score keeps the bytes read.</summary>
    public static MusicXmlScore CheckScore(string musicXmlPath)
    {
        DataRoot.CheckFile(musicXmlPath, ".musicxml", ".xml");
        var score = MusicXmlScore.Read(musicXmlPath);
        score.CheckWritten("The score is not drawn");
        var wrong = score.Measures.Where(m => m.Expected is { } full && (m.Actual > full || (m.Actual < full && !m.Implicit))).ToList();
        if (wrong.Count > 0)
            throw new McpException("The score is not drawn: the durations of these bars do not add up to the time signature: " +
                string.Join("; ", wrong.Select(m => $"bar {m.Index} (measure number {m.Number}) has {m.Length} quarter notes in {m.Time}{(m.Implicit ? " (implicit bars may only be shorter)" : "")}")) +
                ". Write a bar that the picture splits at a line end as one bar. Mark a pickup, the short last bar that completes it and the two parts of " +
                "a bar split at a repeat or double barline with implicit=\"yes\" on their <measure>; an implicit bar may be shorter than the time signature, never longer.");
        return score;
    }

    public static async Task<(ScoreDeckResult Result, IReadOnlyList<byte[]> Pictures)> CreateAsync(DataRoot root, string musicXmlPath, string fileName,
        string? job, IReadOnlyList<OrderPass>? order, string? backgroundName, Func<int, int> random, Func<MuseScoreEngine?> findEngine, CancellationToken token,
        string? workParent = null)
    {
        CheckFileName(fileName);
        var score = CheckScore(musicXmlPath);
        var unfolded = ScoreUnfold.Unfold(score, order);
        var warnings = score.Warnings.Concat(unfolded.Warnings).ToList();
        int wash = ScoreBackground.WashSetting(root);
        var background = ScoreBackground.Choose(root, backgroundName, random, warnings).Washed(wash);
        int lyricSize = ScoreLyrics.SizeSetting(root), wordPull = ScoreLyrics.WordPullSetting(root);
        if (findEngine() is not { } engine)
            throw new McpException("MuseScore Studio 4 is needed to draw the score and is not on this PC (looked for AXICULTUS_MUSESCORE_EXE, " +
                @"%LOCALAPPDATA%\Axicultus\Engines\MuseScore-4.6.5\bin\MuseScore4.exe and Program Files\MuseScore 4). Nothing was made.");
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        // The work folder (in %TEMP%, or where a test says) goes in the finally below, whatever happens.
        var work = workParent is null ? Directory.CreateTempSubdirectory("axicultus-scoredeck-")
            : Directory.CreateDirectory(Path.Combine(workParent, "axicultus-scoredeck-" + RandomNumberGenerator.GetHexString(8, lowercase: true)));
        try
        {
            // The answer names the slides as drawn: MuseScore must draw each planned slide on one page with its planned lines.
            // If it broke a line, the lines are planned narrower; if two lines were too tall for a slide, one line a slide;
            // if it still draws otherwise, nothing is made.
            SlidePlan plan = null!; // set by the first try, which is never skipped
            string[] pages = [];
            LyricDrawing? lyrics = null;
            int[] systems = [];
            bool oneLine = false;
            var tried = new List<SlidePlan>();
            foreach (var (lineTenths, linesPerSlide) in new[] { (ScoreLyrics.LineTenths, ScoreLayout.LinesPerSlide), (ScoreLyrics.LineTenths * TightLine, ScoreLayout.LinesPerSlide),
                         (ScoreLyrics.LineTenths, 1), (ScoreLyrics.LineTenths * TightLine, 1) })
            {
                var next = ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts, lyricSize, lineTenths, linesPerSlide);
                if (tried.Any(t => t.LineStarts.SequenceEqual(next.LineStarts) && t.SlideStarts.SequenceEqual(next.SlideStarts))) continue;
                tried.Add(next);
                plan = next;
                oneLine = linesPerSlide == 1 && tried[0].Lines.Count > tried[0].Slides;
                (pages, lyrics, systems) = await DrawAsync(engine, unfolded.Document, plan, lyricSize, wordPull, drawn,
                    Path.Combine(work.FullName, ((char)('a' + tried.Count - 1)).ToString()), token).ConfigureAwait(false);
                if (Agrees(plan, systems)) break;
            }
            if (!Agrees(plan, systems))
                throw new McpException($"MuseScore drew {pages.Length} slides with {string.Join(", ", systems)} staves where {plan.Slides} slides with " +
                    $"{string.Join(", ", plan.Lines.GroupBy(l => l.Slide).Select(g => g.Count()))} lines were planned, also with narrower lines and with one line " +
                    $"a slide, at scoreLyricSize {lyricSize}: a line is too wide or too tall for a slide{(plan.Warnings.Count > 0 ? $" ({string.Join(" ", plan.Warnings)})" : "")}. " +
                    $"Lower scoreLyricSize (now {lyricSize}) in Admin\\Mcp\\service-prep.json, or mark phrase ends where the lines may break. Nothing was made.");
            if (oneLine)
                warnings.Add($"two lines did not fit one slide at scoreLyricSize {lyricSize}: the deck has one line a slide (a smaller scoreLyricSize in " +
                    @"Admin\Mcp\service-prep.json gives two).");
            warnings.AddRange(plan.Warnings);
            warnings.AddRange(lyrics!.Problems);
            // The unfolded MusicXML kept has the real bars: a line that starts inside a bar is split only in the drawn copy.
            string real = Path.Combine(work.FullName, "score-unfolded.musicxml");
            ProjectionCopy(unfolded.Document, plan, lyricSize, drawn: false).Save(real);
            foreach (string page in pages) ScoreBackground.MakeTransparent(page);
            string pptx = Path.Combine(work.FullName, "deck.pptx");
            ScoreSlides.ExportPages(pages, pptx, token);
            background.ApplyTo(pptx);

            // Only now, with everything made, does the data root get its folder; File.Copy never overwrites. A folder left
            // without its deck.json is removed again (the original error goes out; a failed delete is only logged).
            var (id, folder) = NewFolder(root);
            bool kept = false;
            try
            {
                string pptxOut = Path.Combine(folder, fileName);
                File.Copy(pptx, pptxOut, overwrite: false);
                string xmlOut = Path.Combine(folder, "score" + Path.GetExtension(musicXmlPath).ToLowerInvariant());
                // The bytes checked, unfolded and drawn are the bytes kept and hashed (the file may change meanwhile).
                using (var stream = new FileStream(xmlOut, FileMode.CreateNew)) stream.Write(score.Bytes!);
                string unfoldedOut = Path.Combine(folder, "score-unfolded.musicxml");
                File.Copy(real, unfoldedOut, overwrite: false);
                var slides = new List<string>();
                for (int i = 0; i < pages.Length; i++)
                {
                    string slide = Path.Combine(folder, $"slide-{i + 1}.png");
                    File.Copy(pages[i], slide, overwrite: false);
                    slides.Add(slide);
                }
                // The deck keeps a copy of its background, so score_deck_get can show the slides as they look.
                if (background.Bytes is { } bytes) File.WriteAllBytes(Path.Combine(folder, "background" + background.Extension), bytes);
                var verses = plan.VerseSlides;
                string sourceSha = ScoreCheck.Sha(score.Bytes!);
                var result = new ScoreDeckResult(id, folder, pptxOut, xmlOut, unfoldedOut, slides, fileName, job, score.Title, background.Picture, background.Note, background.Picture is null ? null : background.Wash, lyrics,
                    score.Measures.Count, drawn.Measures.Count, unfolded.FoldedBars, drawn.Measures.Select(m => m.Notes.Count(n => !n.IsRest && !n.Chord)).ToList(),
                    unfolded.Order, verses, Lyrics(drawn, unfolded.VerseStarts, unfolded.FoldedBars), Lines(plan, unfolded.FoldedBars), plan.Splits,
                    warnings, ScoreCheck.Describe(root, sourceSha) ?? ScoreCheck.None, MorePictures(id, slides.Count))
                { OrderFrom = unfolded.OrderGiven ? OrderFromCaller : OrderFromMarks, NeverSung = unfolded.NeverSung };
                var manifest = new
                {
                    result.Id, Created = DateTimeOffset.Now, result.Job, result.FileName, result.Title, Source = Path.GetFullPath(musicXmlPath),
                    SourceSha256 = sourceSha, result.Check, Unfolded = Path.GetFileName(unfoldedOut),
                    result.Background, result.BackgroundNote, result.BackgroundWash, result.LyricDrawing, result.FoldedMeasures, result.Measures, Slides = slides.Count,
                    result.OrderFrom, result.NeverSung, result.Order, result.Verses,
                    result.Lines, result.PhraseSplits, result.Warnings
                };
                using (var stream = new FileStream(Path.Combine(folder, "deck.json"), FileMode.CreateNew))
                    JsonSerializer.Serialize(stream, manifest, ReadTools.Json);
                kept = true;
                return (result, slides.Take(PictureAnswer.MaxPictures).Select(s => Preview(File.ReadAllBytes(s), background)).ToList());
            }
            finally { if (!kept) HomrReader.DeleteFolder(folder); }
        }
        finally { HomrReader.DeleteFolder(work.FullName); }
    }

    /// <summary>Lines are planned this much narrower when MuseScore broke a line of the first plan.</summary>
    public const double TightLine = 0.9;

    /// <summary>The lines of each slide, with where each starts (drawn bar, folded bar, inside the bar).</summary>
    public static IReadOnlyList<SlideLines> Lines(SlidePlan plan, IReadOnlyList<string> foldedBars) =>
        plan.Lines.GroupBy(l => l.Slide).Select(g => new SlideLines(g.Key, g.First().Verse, g.Select(l => new ScoreLine(l.Text,
            $"bar {l.Start.Bar + 1} (folded {(l.Start.Bar < foldedBars.Count ? foldedBars[l.Start.Bar] : "?")}){(l.Start.InsideBar ? $", {l.Start.Offset} quarter notes in" : "")}")).ToList())).ToList();

    private static string? MorePictures(string id, int count) => PictureAnswer.Note(count,
        $"Call score_deck_get with id \"{id}\" and slides (at most {PictureAnswer.MaxPictures}, e.g. [{PictureAnswer.MaxPictures + 1}]) to see the others.");

    /// <summary>The render copy drawn: MusicXML, then MuseScore's own format with page and bar numbers turned off and the
    /// lyric style set, then one PNG per page with the lyrics drawn again in Malgun Gothic Bold (see <see cref="ScoreLyrics"/>).
    /// Should that fail, the pages are drawn again with MuseScore's own (regular) lyrics. Returns the pages, how the
    /// lyrics were drawn and the systems (lines of the score) MuseScore drew on each page.</summary>
    internal static async Task<(string[] Pages, LyricDrawing Lyrics, int[] Systems)> DrawAsync(MuseScoreEngine engine, XDocument unfolded, SlidePlan plan,
        int lyricSize, int wordPull, MusicXmlScore drawn, string folder, CancellationToken token)
    {
        Directory.CreateDirectory(folder);
        string xml = Path.Combine(folder, "render.musicxml");
        ProjectionCopy(unfolded, plan, lyricSize).Save(xml);
        string mscz = Path.Combine(folder, "render.mscz");
        await engine.ConvertAsync(xml, mscz, token).ConfigureAwait(false);
        int staves = unfolded.Root!.Elements("part").First().Descendants("staves").Select(s => int.TryParse(s.Value, out int n) ? n : 1).DefaultIfEmpty(1).Max();
        string why;
        string[]? svgs = null;
        var texts = ScoreLyrics.Texts(drawn);
        if (ScoreLyrics.Unpaired(drawn) is { } unpaired) why = $"which syllable is under which note is not certain: {unpaired}";
        else if (ScoreLyrics.BoldFace() is { } boldFile)
        {
            SetStyle(mscz, lyricSize, whiteLyrics: true);
            var pages = await engine.RenderAsync(mscz, Directory.CreateDirectory(Path.Combine(folder, "pages")).FullName, token).ConfigureAwait(false);
            svgs = await engine.ExportSvgAsync(mscz, Directory.CreateDirectory(Path.Combine(folder, "svg")).FullName, token).ConfigureAwait(false);
            if (ScoreLyrics.Draw(pages, svgs, texts, lyricSize, $"{ScoreLyrics.Family} Bold ({Path.GetFileName(boldFile)})", wordPull) is { } drawing)
                return (pages, drawing, ScoreLyrics.Systems(svgs, staves));
            why = "the syllables MuseScore placed could not be matched to the lyrics";
        }
        else why = $"this PC has no {ScoreLyrics.Family} Bold font";
        SetStyle(mscz, lyricSize, whiteLyrics: false);
        var regular = await engine.RenderAsync(mscz, Directory.CreateDirectory(Path.Combine(folder, "pages-regular")).FullName, token).ConfigureAwait(false);
        // The colour of the lyrics changes nothing of the layout: the SVG of the white ones serves when there is one.
        svgs ??= await engine.ExportSvgAsync(mscz, Directory.CreateDirectory(Path.Combine(folder, "svg-regular")).FullName, token).ConfigureAwait(false);
        return (regular, new LyricDrawing($"{ScoreLyrics.Family} regular, drawn by MuseScore", lyricSize, 0, null, null, null,
            ScoreLyrics.UnderTheirNotes, 0, [$"The lyrics are in the regular face, not bold: {why}."]), ScoreLyrics.Systems(svgs, staves));
    }

    /// <summary>MuseScore drew every planned slide on one page, with as many systems as the slide has lines.</summary>
    private static bool Agrees(SlidePlan plan, int[] systems) =>
        systems.SequenceEqual(plan.Lines.GroupBy(l => l.Slide).OrderBy(g => g.Key).Select(g => g.Count()));

    // MusicXML cannot switch off MuseScore's page number header or its bar numbers, and -S was not applied by the 4.6.5
    // converter; the style inside the .mscz is.
    private static readonly string[] Hidden = ["showHeader", "showFooter", "showPageNumber", "showPageNumberOne", "showMeasureNumber", "showMeasureNumberOne"];

    /// <summary>The note spacing of the drawn score, in staff spaces: measureSpacing 1.2 (MuseScore's default 1.5), the
    /// space after a barline 0.8 (1.25) and before one 1.0 (1.5). Measured on the four test songs at 17 points, each phrase
    /// alone on a line: 51 of 80 phrases fit with MuseScore's defaults, 61 with measureSpacing 1.2, 69 with the barline
    /// spaces too (a line of a hymn in 4/4 holds four bars and its pickup only so); 1.0 or a smaller least note distance
    /// gave nothing more. The first system is not indented (MuseScore indents it 5 staff spaces): the song's first line
    /// is as long as the others, and the first phrase of song 2 fits whole then.</summary>
    public static readonly IReadOnlyList<(string Name, string Value)> Spacing =
        [("measureSpacing", "1.2"), ("barNoteDistance", "0.8"), ("noteBarDistance", "1"), ("enableIndentationOnFirstSystem", "0")];

    /// <summary>The style inside the .mscz: page and bar numbers off, the <see cref="Spacing"/>, the lyric style of
    /// <see cref="ScoreLyrics.Style"/>.</summary>
    internal static void SetStyle(string mscz, int lyricSize, bool whiteLyrics)
    {
        using var zip = ZipFile.Open(mscz, ZipArchiveMode.Update);
        var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".mss", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("MuseScore wrote no style into the converted score.");
        XDocument style;
        using (var stream = entry.Open()) style = XDocument.Load(stream);
        var settings = style.Root?.Element("Style") ?? throw new InvalidDataException("The converted score's style has no <Style>.");
        foreach (var value in Hidden.Select(name => new XElement(name, "0")).Concat(Spacing.Select(s => new XElement(s.Name, s.Value)))
                     .Concat(ScoreLyrics.Style(lyricSize, whiteLyrics)))
        {
            settings.Elements(value.Name).Remove();
            settings.Add(value);
        }
        string name0 = entry.FullName;
        entry.Delete();
        using var output = zip.CreateEntry(name0).Open();
        style.Save(output);
    }

    private static (string Id, string Folder) NewFolder(DataRoot root)
    {
        string scores = ScoresFolder(root);
        Directory.CreateDirectory(scores);
        for (int attempt = 0; ; attempt++)
        {
            string id = $"{DateTime.Now:yyyyMMdd-HHmmss}-{RandomNumberGenerator.GetHexString(6, lowercase: true)}";
            string folder = Path.Combine(scores, id);
            if (Directory.Exists(folder) || File.Exists(folder)) { if (attempt < 10) continue; throw new IOException($"No new folder could be made in {scores}."); }
            Directory.CreateDirectory(folder);
            return (id, folder);
        }
    }

    /// <summary>The render copy: the projection page (16:9, staff 22 mm, Malgun Gothic Bold lyrics at lyricSize points),
    /// credits and the score's own line and page breaks replaced by the plan's. The drawn copy splits a bar where a line
    /// starts inside it (see <see cref="SplitBar"/>) and writes Hangul syllables as single (Korean words are drawn
    /// without hyphens); drawn false leaves the bars and syllables as they are and breaks only the lines that start at a
    /// barline (the copy kept with the deck).</summary>
    public static XDocument ProjectionCopy(XDocument unfolded, SlidePlan plan, int lyricSize = ScoreLyrics.DefaultSize, bool drawn = true)
    {
        var document = new XDocument(unfolded);
        var root = document.Root!;
        root.Elements("defaults").Remove();
        root.Elements("credit").Remove();
        var anchor = root.Elements().LastOrDefault(e => e.Name.LocalName is "work" or "movement-number" or "movement-title" or "identification");
        var defaults = ProjectionDefaults(lyricSize);
        if (anchor is null) root.AddFirst(defaults); else anchor.AddAfterSelf(defaults);
        var measures = root.Elements("part").First().Elements("measure").ToList();
        foreach (var measure in measures) measure.Elements("print").Remove();
        if (drawn)
            foreach (var lyric in measures.Elements("note").Elements("lyric").Where(l => l.Elements("text").Any(t => t.Value.Any(IsHangul))))
                foreach (var syllabic in lyric.Elements("syllabic")) syllabic.Value = "single";
        var divisions = new int[measures.Count];
        for (int i = 0, d = 0; i < measures.Count; i++)
        {
            divisions[i] = d;
            foreach (var value in measures[i].Elements("attributes").Elements("divisions"))
                if (int.TryParse(value.Value, out int n) && n > 0) d = n;
        }
        var slides = plan.SlideStarts.ToHashSet();
        foreach (var bar in plan.LineStarts.Where(s => (s.Bar > 0 || s.InsideBar) && s.Bar < measures.Count).GroupBy(s => s.Bar))
        {
            var inside = bar.Where(s => s.InsideBar).Select(s => s.Offset).Distinct().OrderBy(o => (double)o.N / o.D).ToList();
            var parts = drawn && inside.Count > 0 ? SplitBar(measures[bar.Key], inside, divisions[bar.Key]) : [measures[bar.Key]];
            if (parts.Count > 1) measures[bar.Key].ReplaceWith(parts);
            foreach (var spot in bar)
            {
                int part = !spot.InsideBar ? 0 : parts.Count > 1 ? inside.IndexOf(spot.Offset) + 1 : -1;
                if (part >= 0) parts[part].AddFirst(new XElement("print", new XAttribute(slides.Contains(spot) ? "new-page" : "new-system", "yes")));
            }
        }
        return document;
    }

    /// <summary>A bar split before the notes at the given offsets (quarter notes, ascending) into measures of their real
    /// lengths: the later ones implicit (not counted), without time signature. Notes keep their order, ties, slurs and
    /// lyrics; directions, harmonies and grace notes go with the note after them; a beam across a split ends before it
    /// and starts again after it. A bar with more than one voice (backup or forward) is not split.</summary>
    internal static List<XElement> SplitBar(XElement measure, IReadOnlyList<Rational> offsets, int divisions)
    {
        if (measure.Elements().Any(e => e.Name.LocalName is "backup" or "forward")) return [measure];
        string number = (string?)measure.Attribute("number") ?? "";
        var parts = new List<XElement> { new("measure", measure.Attributes().Where(a => a.Name.LocalName != "width").Select(a => new XAttribute(a))) };
        for (int k = 1; k <= offsets.Count; k++)
            parts.Add(new XElement("measure", new XAttribute("number", number + (char)('a' + k - 1)), new XAttribute("implicit", "yes")));
        int At(Rational position) => offsets.Count(o => !(position < o));
        var cursor = Rational.Zero;
        int last = 0;
        foreach (var element in measure.Elements())
        {
            int part;
            switch (element.Name.LocalName)
            {
                case "note" when element.Element("chord") is not null:
                    part = last;
                    break;
                case "note" when element.Element("grace") is null:
                    part = last = At(cursor);
                    if (divisions > 0 && long.TryParse(element.Element("duration")?.Value, out long ticks)) cursor += new Rational(ticks, divisions);
                    break;
                case "attributes":
                    if (element.Element("divisions") is { } d && int.TryParse(d.Value, out int n) && n > 0) divisions = n;
                    part = At(cursor);
                    break;
                case "print":
                    part = 0;
                    break;
                case "barline":
                    part = (string?)element.Attribute("location") switch { "left" => 0, "middle" => At(cursor), _ => parts.Count - 1 };
                    break;
                default:
                    part = At(cursor);
                    break;
            }
            parts[part].Add(new XElement(element));
        }
        for (int k = 0; k + 1 < parts.Count; k++)
        {
            foreach (var beam in Chord(parts[k], last: true).SelectMany(n => n.Elements("beam")).ToList())
                if (beam.Value.Trim() == "begin") beam.Remove(); else if (beam.Value.Trim() == "continue") beam.Value = "end";
            foreach (var beam in Chord(parts[k + 1], last: false).SelectMany(n => n.Elements("beam")).ToList())
                if (beam.Value.Trim() == "end") beam.Remove(); else if (beam.Value.Trim() == "continue") beam.Value = "begin";
        }
        return parts;
    }

    private static bool IsHangul(char c) => c is >= '가' and <= '힣' or >= 'ᄀ' and <= 'ᇿ' or >= '㄰' and <= '㆏';

    // The first or last note of a measure (not a grace note) with the notes of its chord.
    private static List<XElement> Chord(XElement measure, bool last)
    {
        var notes = measure.Elements("note").Where(n => n.Element("grace") is null).ToList();
        int i = last ? notes.FindLastIndex(n => n.Element("chord") is null) : notes.FindIndex(n => n.Element("chord") is null);
        if (i < 0) return [];
        int j = i + 1;
        while (j < notes.Count && notes[j].Element("chord") is not null) j++;
        return notes.GetRange(i, j - i);
    }

    // 727 x 409 tenths is a 16:9 page; with 22 mm per 40 tenths it is drawn at 144 dpi as about 2267 x 1275 pixels.
    private static XElement ProjectionDefaults(int lyricSize) => XElement.Parse($"""
        <defaults>
          <scaling><millimeters>22</millimeters><tenths>40</tenths></scaling>
          <page-layout><page-height>409</page-height><page-width>727</page-width>
            <page-margins type="both"><left-margin>30</left-margin><right-margin>30</right-margin><top-margin>20</top-margin><bottom-margin>20</bottom-margin></page-margins>
          </page-layout>
          <system-layout><system-margins><left-margin>0</left-margin><right-margin>0</right-margin></system-margins><system-distance>{SystemDistance(lyricSize)}</system-distance><top-system-distance>40</top-system-distance></system-layout>
          <word-font font-family="Malgun Gothic" font-size="9"/>
          <lyric-font font-family="{ScoreLyrics.Family}" font-size="{lyricSize}" font-weight="bold"/>
        </defaults>
        """);

    /// <summary>The distance between the two lines of a slide in tenths: 90 for 11 point lyrics (as first set), more by
    /// the growth of the lyrics' height.</summary>
    public static int SystemDistance(int lyricSize) => 90 + (int)Math.Ceiling(Math.Max(0, lyricSize - 11) * ScoreLyrics.TenthsPerPoint);

    /// <summary>The lyrics of each verse pass of the drawn score, and the bars where notes and syllables do not match.</summary>
    public static IReadOnlyList<VerseLyrics> Lyrics(MusicXmlScore drawn, IReadOnlyList<int> verseStarts, IReadOnlyList<string> foldedBars)
    {
        var result = new List<VerseLyrics>();
        for (int v = 0; v < verseStarts.Count; v++)
        {
            int from = verseStarts[v], to = v + 1 < verseStarts.Count ? verseStarts[v + 1] : drawn.Measures.Count;
            var syllables = new List<(string Syllabic, string Text)>();
            var counts = new List<(int Bar, int Notes, int Syllables)>();
            int slur = 0;
            bool held = false;
            for (int i = from; i < to; i++)
            {
                int notes = 0, sung = 0;
                foreach (var note in drawn.Measures[i].Notes.Where(n => !n.Chord).OrderBy(n => n.Onset))
                {
                    if (note.IsRest) { held = false; continue; }
                    var lyric = note.Lyrics.FirstOrDefault(l => l.Text.Length > 0);
                    bool needs = slur == 0 && !note.TieStop && !held;
                    if (lyric.Text is { Length: > 0 })
                    {
                        syllables.Add((lyric.Syllabic, lyric.Text));
                        sung++;
                        held = lyric.Extend;
                        needs = slur == 0 && !note.TieStop;
                    }
                    if (needs) notes++;
                    slur = Math.Max(0, slur + note.SlurStarts - note.SlurStops);
                }
                counts.Add((i, notes, sung));
            }
            if (syllables.Count == 0) continue;
            // Only bars between the verse's first and last syllable are checked: bars before or after it are not sung to it.
            int first = counts.FindIndex(c => c.Syllables > 0), last = counts.FindLastIndex(c => c.Syllables > 0);
            var unmatched = counts.Skip(first).Take(last - first + 1).Where(c => c.Notes != c.Syllables)
                .Select(c => $"bar {c.Bar + 1} (folded bar {foldedBars[c.Bar]}): {c.Notes} notes to sing, {c.Syllables} syllables").ToList();
            result.Add(new VerseLyrics((v + 1).ToString(), syllables.Count,
                string.Concat(syllables.Select(s => s.Text + (s.Syllabic is "begin" or "middle" ? "" : " "))).TrimEnd(), unmatched.Count > 0 ? unmatched : null));
        }
        return result;
    }

    /// <summary>score_deck_get: the manifest of a stored deck and the chosen slide pictures (at most <see cref="PictureAnswer.MaxPictures"/>).</summary>
    public static (ScoreDeckView View, IReadOnlyList<byte[]> Pictures) Get(DataRoot root, string id, IReadOnlyList<int>? slides)
    {
        if (!Regex.IsMatch(id ?? "", @"^\d{8}-\d{6}-[0-9a-f]{6}$"))
            throw new McpException($"'{id}' is not a deck id (as score_deck_create gives it, e.g. \"20261215-093000-1a2b3c\").");
        string folder = Path.Combine(ScoresFolder(root), id!);
        string manifestFile = Path.Combine(folder, "deck.json");
        if (!File.Exists(manifestFile)) throw new McpException($"There is no deck {id} in {ScoresFolder(root)}.");
        var manifest = JsonDocument.Parse(DataRoot.ReadJson(manifestFile)).RootElement.Clone();
        int count = 0;
        while (File.Exists(Path.Combine(folder, $"slide-{count + 1}.png"))) count++;
        var wanted = slides is { Count: > 0 } ? slides.ToList() : Enumerable.Range(1, Math.Min(PictureAnswer.MaxPictures, count)).ToList();
        if (wanted.Count > PictureAnswer.MaxPictures) throw new McpException($"Ask for at most {PictureAnswer.MaxPictures} slides per call; the deck has {count}.");
        foreach (int k in wanted.Where(k => k < 1 || k > count))
            throw new McpException($"The deck has slides 1-{count}; slide {k} is not one of them.");
        var copy = ScoreBackground.Extensions.Select(e => Path.Combine(folder, "background" + e)).FirstOrDefault(File.Exists);
        var background = copy is null ? null : new ScoreBackground(copy, File.ReadAllBytes(copy), "");
        var pictures = wanted.Select(k => Preview(File.ReadAllBytes(Path.Combine(folder, $"slide-{k}.png")), background)).ToList();
        string? note = slides is { Count: > 0 } ? null : MorePictures(id!, count);
        return (new ScoreDeckView(id!, folder, manifest, count, wanted, note), pictures);
    }

    /// <summary>A slide picture for the MCP answer as the slide looks (over its background, else white): its long edge at
    /// most <see cref="PictureAnswer.MaxEdge"/> pixels (composed at that size, so PictureAnswer has nothing left to shrink).</summary>
    public static byte[] Preview(byte[] png, ScoreBackground? background = null) =>
        (background ?? new ScoreBackground(null, null, "")).Composite(png, PictureAnswer.MaxEdge);
}
