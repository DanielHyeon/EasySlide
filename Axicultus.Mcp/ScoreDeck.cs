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

/// <summary>Verse pass k starts on this slide.</summary>
public sealed record VerseSlide(int Verse, int Slide);

/// <summary>A drawn score: Id (a new one for every call), the folder under Admin\Mcp\scores, the pptx, the folded MusicXML
/// as given and the unfolded one that was drawn, one picture per slide; the singing order drawn and its warnings; the
/// summary of the drawn (unfolded) score with the folded bar number of each drawn bar; how the lyrics were drawn.</summary>
public sealed record ScoreDeckResult(string Id, string Folder, string Pptx, string MusicXml, string UnfoldedMusicXml, IReadOnlyList<string> Slides,
    string FileName, string? Job, string? Title, string? Background, string BackgroundNote, int? BackgroundWash, LyricDrawing LyricDrawing, int FoldedMeasures, int Measures, IReadOnlyList<string> FoldedBars, IReadOnlyList<int> NotesPerMeasure,
    IReadOnlyList<OrderPass> Order, IReadOnlyList<VerseSlide> Verses, IReadOnlyList<VerseLyrics> Lyrics, IReadOnlyList<string> Warnings, string? PicturesNote);

/// <summary>A stored deck: its manifest (deck.json) and which slide pictures this answer carries.</summary>
public sealed record ScoreDeckView(string Id, string Folder, JsonElement Manifest, int SlideCount, IReadOnlyList<int> Pictures, string? PicturesNote);

/// <summary>score_deck_create: the agent's folded MusicXML checked, unfolded into singing order, drawn by MuseScore in
/// the projection look (16:9 page, large staff and lyrics, two lines per slide, no page or bar numbers) and made into a
/// pptx of pictures. The source picture is never used.</summary>
public static class ScoreDeck
{
    public const int MaxPictures = 8, MaxPictureEdge = 1568;

    public static string ScoresFolder(DataRoot root) => Path.Combine(root.Path, "Admin", "Mcp", "scores");

    public static string CheckFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || !Path.GetExtension(fileName).Equals(".pptx", StringComparison.OrdinalIgnoreCase) || fileName.Trim() != fileName || fileName.TrimEnd('.') != fileName)
            throw new McpException($"'{fileName}' is not a plain .pptx file name (no folder), e.g. \"예수 우리 왕이여 (G) 콘티.pptx\".");
        return fileName;
    }

    /// <summary>The checks before anything is drawn: the file, its size, the XML, and every bar's length. A bar must fill
    /// its time signature exactly unless it is marked implicit, and an implicit bar may only be shorter.</summary>
    public static MusicXmlScore CheckScore(string musicXmlPath)
    {
        DataRoot.CheckFile(musicXmlPath, ".musicxml", ".xml");
        var score = MusicXmlScore.Read(musicXmlPath);
        var wrong = score.Measures.Where(m => m.Expected is { } full && (m.Actual > full || (m.Actual < full && !m.Implicit))).ToList();
        if (wrong.Count > 0)
            throw new McpException("The score is not drawn: the durations of these bars do not add up to the time signature: " +
                string.Join("; ", wrong.Select(m => $"bar {m.Index} (measure number {m.Number}) has {m.Length} quarter notes in {m.Time}{(m.Implicit ? " (implicit bars may only be shorter)" : "")}")) +
                ". Write a bar that the picture splits at a line end as one bar. Mark a pickup, the short last bar that completes it and the two parts of " +
                "a bar split at a repeat or double barline with implicit=\"yes\" on their <measure>; an implicit bar may be shorter than the time signature, never longer.");
        return score;
    }

    public static async Task<(ScoreDeckResult Result, IReadOnlyList<byte[]> Pictures)> CreateAsync(DataRoot root, string musicXmlPath, string fileName,
        string? job, IReadOnlyList<OrderPass>? order, string? backgroundName, Func<int, int> random, Func<MuseScoreEngine?> findEngine, CancellationToken token)
    {
        CheckFileName(fileName);
        var score = CheckScore(musicXmlPath);
        var unfolded = ScoreUnfold.Unfold(score, order);
        var warnings = unfolded.Warnings.ToList();
        int wash = ScoreBackground.WashSetting(root);
        var background = ScoreBackground.Choose(root, backgroundName, random, warnings).Washed(wash);
        int lyricSize = ScoreLyrics.SizeSetting(root);
        if (findEngine() is not { } engine)
            throw new McpException("MuseScore Studio 4 is needed to draw the score and is not on this PC (looked for AXICULTUS_MUSESCORE_EXE, " +
                @"%LOCALAPPDATA%\Axicultus\Engines\MuseScore-4.6.5\bin\MuseScore4.exe and Program Files\MuseScore 4). Nothing was made.");
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        var work = Directory.CreateTempSubdirectory("axicultus-scoredeck-");
        try
        {
            // A compact plan saves a slide with one line; if MuseScore had to break a line it planned, the even plan is drawn.
            var even = ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts, compact: false, lyricSize);
            var plan = ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts, compact: true, lyricSize);
            var texts = ScoreLyrics.Texts(drawn);
            var (pages, render, lyrics) = await DrawAsync(engine, unfolded.Document, plan, lyricSize, texts, Path.Combine(work.FullName, "a"), token).ConfigureAwait(false);
            if (pages.Length != plan.SlideStarts.Count && !plan.LineStarts.SequenceEqual(even.LineStarts))
            {
                plan = even;
                (pages, render, lyrics) = await DrawAsync(engine, unfolded.Document, plan, lyricSize, texts, Path.Combine(work.FullName, "b"), token).ConfigureAwait(false);
            }
            if (pages.Length != plan.SlideStarts.Count)
                warnings.Add($"MuseScore drew {pages.Length} slides where {plan.SlideStarts.Count} were planned (a line was too wide): the verse start slides may be off.");
            warnings.AddRange(lyrics.Problems);
            foreach (string page in pages) ScoreBackground.MakeTransparent(page);
            string pptx = Path.Combine(work.FullName, "deck.pptx");
            ScoreSlides.ExportPages(pages, pptx, token);
            background.ApplyTo(pptx);

            // Only now, with everything made, does the data root get its folder; File.Copy never overwrites.
            var (id, folder) = NewFolder(root);
            string pptxOut = Path.Combine(folder, fileName);
            File.Copy(pptx, pptxOut, overwrite: false);
            string xmlOut = Path.Combine(folder, "score" + Path.GetExtension(musicXmlPath).ToLowerInvariant());
            File.Copy(musicXmlPath, xmlOut, overwrite: false);
            string unfoldedOut = Path.Combine(folder, "score-unfolded.musicxml");
            File.Copy(render, unfoldedOut, overwrite: false);
            var slides = new List<string>();
            for (int i = 0; i < pages.Length; i++)
            {
                string slide = Path.Combine(folder, $"slide-{i + 1}.png");
                File.Copy(pages[i], slide, overwrite: false);
                slides.Add(slide);
            }
            // The deck keeps a copy of its background, so score_deck_get can show the slides as they look.
            if (background.Bytes is { } bytes) File.WriteAllBytes(Path.Combine(folder, "background" + background.Extension), bytes);
            var verses = plan.VerseSlides.Select((slide, k) => new VerseSlide(k + 1, slide)).ToList();
            var result = new ScoreDeckResult(id, folder, pptxOut, xmlOut, unfoldedOut, slides, fileName, job, score.Title, background.Picture, background.Note, background.Picture is null ? null : background.Wash, lyrics,
                score.Measures.Count, drawn.Measures.Count, unfolded.FoldedBars, drawn.Measures.Select(m => m.Notes.Count(n => !n.IsRest && !n.Chord)).ToList(),
                unfolded.Order, verses, Lyrics(drawn, unfolded.VerseStarts, unfolded.FoldedBars), warnings, MorePictures(id, slides.Count, MaxPictures));
            var manifest = new
            {
                result.Id, Created = DateTimeOffset.Now, result.Job, result.FileName, result.Title, Source = Path.GetFullPath(musicXmlPath),
                SourceSha256 = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(xmlOut))), Unfolded = Path.GetFileName(unfoldedOut),
                result.Background, result.BackgroundNote, result.BackgroundWash, result.LyricDrawing, result.FoldedMeasures, result.Measures, Slides = slides.Count, result.Order, result.Verses, result.Warnings
            };
            using (var stream = new FileStream(Path.Combine(folder, "deck.json"), FileMode.CreateNew))
                JsonSerializer.Serialize(stream, manifest, ReadTools.Json);
            return (result, slides.Take(MaxPictures).Select(s => Preview(File.ReadAllBytes(s), background)).ToList());
        }
        finally { HomrReader.DeleteFolder(work.FullName); }
    }

    private static string? MorePictures(string id, int count, int last) => count > last
        ? $"Pictures of slides 1-{last} of {count} are given; score_deck_get with id \"{id}\" and slides (at most {MaxPictures}, e.g. [{last + 1}]) gives the others."
        : null;

    /// <summary>The render copy drawn: MusicXML, then MuseScore's own format with page and bar numbers turned off and the
    /// lyric style set, then one PNG per page with the lyrics drawn again in Malgun Gothic Bold (see <see cref="ScoreLyrics"/>).
    /// Should that fail, the pages are drawn again with MuseScore's own (regular) lyrics. Returns the pages, the MusicXML
    /// drawn and how the lyrics were drawn.</summary>
    private static async Task<(string[] Pages, string MusicXml, LyricDrawing Lyrics)> DrawAsync(MuseScoreEngine engine, XDocument unfolded, SlidePlan plan,
        int lyricSize, IReadOnlyList<string> texts, string folder, CancellationToken token)
    {
        Directory.CreateDirectory(folder);
        string xml = Path.Combine(folder, "render.musicxml");
        ProjectionCopy(unfolded, plan, lyricSize).Save(xml);
        string mscz = Path.Combine(folder, "render.mscz");
        await engine.ConvertAsync(xml, mscz, token).ConfigureAwait(false);
        string why;
        if (ScoreLyrics.BoldFace() is { } boldFile)
        {
            SetStyle(mscz, lyricSize, whiteLyrics: true);
            var pages = await engine.RenderAsync(mscz, Directory.CreateDirectory(Path.Combine(folder, "pages")).FullName, token).ConfigureAwait(false);
            var svgs = await engine.ExportSvgAsync(mscz, Directory.CreateDirectory(Path.Combine(folder, "svg")).FullName, token).ConfigureAwait(false);
            if (ScoreLyrics.Draw(pages, svgs, texts, lyricSize, $"{ScoreLyrics.Family} Bold ({Path.GetFileName(boldFile)})") is { } drawing)
                return (pages, xml, drawing);
            why = "the syllables MuseScore placed could not be matched to the lyrics";
        }
        else why = $"this PC has no {ScoreLyrics.Family} Bold font";
        SetStyle(mscz, lyricSize, whiteLyrics: false);
        var regular = await engine.RenderAsync(mscz, Directory.CreateDirectory(Path.Combine(folder, "pages-regular")).FullName, token).ConfigureAwait(false);
        return (regular, xml, new LyricDrawing($"{ScoreLyrics.Family} regular, drawn by MuseScore", lyricSize, 0, null,
            [$"The lyrics are in the regular face, not bold: {why}."]));
    }

    // MusicXML cannot switch off MuseScore's page number header or its bar numbers, and -S was not applied by the 4.6.5
    // converter; the style inside the .mscz is.
    private static readonly string[] Hidden = ["showHeader", "showFooter", "showPageNumber", "showPageNumberOne", "showMeasureNumber", "showMeasureNumberOne"];

    /// <summary>The style inside the .mscz: page and bar numbers off, the lyric style of <see cref="ScoreLyrics.Style"/>.</summary>
    internal static void SetStyle(string mscz, int lyricSize, bool whiteLyrics)
    {
        using var zip = ZipFile.Open(mscz, ZipArchiveMode.Update);
        var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".mss", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("MuseScore wrote no style into the converted score.");
        XDocument style;
        using (var stream = entry.Open()) style = XDocument.Load(stream);
        var settings = style.Root?.Element("Style") ?? throw new InvalidDataException("The converted score's style has no <Style>.");
        foreach (var value in Hidden.Select(name => new XElement(name, "0")).Concat(ScoreLyrics.Style(lyricSize, whiteLyrics)))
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
    /// credits and the score's own line and page breaks replaced by the plan's.</summary>
    public static XDocument ProjectionCopy(XDocument unfolded, SlidePlan plan, int lyricSize = ScoreLyrics.DefaultSize)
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
        var slides = plan.SlideStarts.ToHashSet();
        foreach (int start in plan.LineStarts.Where(s => s > 0))
            measures[start].AddFirst(new XElement("print", new XAttribute(slides.Contains(start) ? "new-page" : "new-system", "yes")));
        return document;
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
                foreach (var note in drawn.Measures[i].Notes.Where(n => !n.Chord))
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

    /// <summary>score_deck_get: the manifest of a stored deck and the chosen slide pictures (at most <see cref="MaxPictures"/>).</summary>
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
        var wanted = slides is { Count: > 0 } ? slides.ToList() : Enumerable.Range(1, Math.Min(MaxPictures, count)).ToList();
        if (wanted.Count > MaxPictures) throw new McpException($"Ask for at most {MaxPictures} slides per call; the deck has {count}.");
        foreach (int k in wanted.Where(k => k < 1 || k > count))
            throw new McpException($"The deck has slides 1-{count}; slide {k} is not one of them.");
        var copy = ScoreBackground.Extensions.Select(e => Path.Combine(folder, "background" + e)).FirstOrDefault(File.Exists);
        var background = copy is null ? null : new ScoreBackground(copy, File.ReadAllBytes(copy), "");
        var pictures = wanted.Select(k => Preview(File.ReadAllBytes(Path.Combine(folder, $"slide-{k}.png")), background)).ToList();
        string? note = slides is { Count: > 0 } ? null : MorePictures(id!, count, wanted.Count);
        return (new ScoreDeckView(id!, folder, manifest, count, wanted, note), pictures);
    }

    /// <summary>A slide picture for the MCP answer as the slide looks (over its background, else white): its long edge at
    /// most <see cref="MaxPictureEdge"/> pixels.</summary>
    public static byte[] Preview(byte[] png, ScoreBackground? background = null) =>
        (background ?? new ScoreBackground(null, null, "")).Composite(png, MaxPictureEdge);
}
