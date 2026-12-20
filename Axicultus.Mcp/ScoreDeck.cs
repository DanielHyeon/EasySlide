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

/// <summary>A big verse number drawn before the first syllable of the slide where verse pass Verse starts.</summary>
public sealed record VerseNumber(int Verse, int Slide, string Number);

/// <summary>A line of a slide: its lyrics and where it starts, e.g. "bar 7 (folded 7), 3/2 quarter notes in" for a line
/// that starts inside the bar. LyricLine: the lyric line of the folded score it shows (a refrain written once shows line
/// 1 in every verse pass); null when its bars show none.</summary>
public sealed record ScoreLine(string Text, string Starts)
{
    public int? LyricLine { get; init; }
}

/// <summary>The lines of one slide, with the verse pass it belongs to: passes are counted each time the song starts again
/// from its first bar, so a pass is not a lyric line (see <see cref="ScoreLine.LyricLine"/>).</summary>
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

    /// <summary>The look the deck was drawn in (see <see cref="ScoreLook"/>).</summary>
    public LookUsed? Look { get; init; }

    /// <summary>The size (points) the song's title was drawn at, null without a title (see <see cref="ScoreDeck.TitlePoints"/>);
    /// the big verse numbers drawn, empty for a song of one verse pass.</summary>
    public int? TitleSize { get; init; }
    public IReadOnlyList<VerseNumber> VerseNumbers { get; init; } = [];

    /// <summary>Setting scoreWordGap as used (0: off) and how many lines it changed (see <see cref="ScoreDeck.FitAsync"/>).</summary>
    public WordGapUsed? WordGap { get; init; }

    /// <summary>What drew the notes: MuseScore, or Axicultus (its own engine, setting scoreEngine).</summary>
    public string DrawnBy { get; init; } = "";
}

/// <summary>The least space between words asked for (hundredths of an em, setting scoreWordGap; 0: off) and the lines of the
/// deck that rule changed: spread at a word start, or broken otherwise than they would be without it (null: not counted, Axicultus's own engine keeps that space as it lays a line out).</summary>
public sealed record WordGapUsed(int Setting, int? LinesChanged);

/// <summary>A stored deck: its manifest (deck.json) and which slide pictures this answer carries.</summary>
public sealed record ScoreDeckView(string Id, string Folder, JsonElement Manifest, int SlideCount, IReadOnlyList<int> Pictures, string? PicturesNote);

/// <summary>score_deck_create: the agent's folded MusicXML checked, unfolded into singing order, drawn by MuseScore (or
/// <see cref="OwnScore"/>, setting scoreEngine) in the projection look (16:9 page, large staff and lyrics, two lines per slide, a line or slide MuseScore cannot draw so
/// changed by itself (see <see cref="FitAsync"/>), no page or bar numbers; the answer's slides are always the ones
/// MuseScore drew) and made into a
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
        string? workParent = null, string? lookName = null, LookMemory? looks = null)
    {
        CheckFileName(fileName);
        var score = CheckScore(musicXmlPath);
        var unfolded = ScoreUnfold.Unfold(score, order);
        var warnings = score.Warnings.Concat(unfolded.Warnings).ToList();
        int wash = ScoreBackground.WashSetting(root);
        var background = ScoreBackground.Choose(root, backgroundName, random, warnings).Washed(wash);
        int lyricSize = ScoreLyrics.SizeSetting(root), wordPull = ScoreLyrics.WordPullSetting(root), wordGap = ScoreLyrics.WordGapSetting(root);
        var (look, lookFrom) = ScoreLook.Choose(root, lookName, warnings, random, looks ?? new LookMemory());
        var paint = look.IsPlain ? null : look.Resolve();
        if (paint is { Missing.Count: > 0 })
            warnings.Add($"The look {look.Name}: {string.Join("; ", paint.Missing)}; drawn in plain's face instead.");
        bool own = OwnEngine(root, warnings);
        var engine = findEngine();
        if (engine is null && !own)
            throw new McpException("MuseScore Studio 4 is needed to draw the score and is not on this PC (looked for AXICULTUS_MUSESCORE_EXE, " +
                @"%LOCALAPPDATA%\Axicultus\Engines\MuseScore-4.6.5\bin\MuseScore4.exe and Program Files\MuseScore 4). Nothing was made.");
        var numbers = TakeVerseNumbers(unfolded);
        var drawn = MusicXmlScore.Parse(unfolded.Document);
        // The work folder (in %TEMP%, or where a test says) goes in the finally below, whatever happens.
        var work = workParent is null ? Directory.CreateTempSubdirectory("axicultus-scoredeck-")
            : Directory.CreateDirectory(Path.Combine(workParent, "axicultus-scoredeck-" + RandomNumberGenerator.GetHexString(8, lowercase: true)));
        try
        {
            int minSize = ScoreLyrics.MinSizeSetting(root, lyricSize);
            List<VerseNumber> Numbers(SlidePlan p) => numbers is null ? [] : p.VerseSlides.Where(v => numbers[v.Verse - 1].Length > 0).Select(v => new VerseNumber(v.Verse, v.Slide, numbers[v.Verse - 1])).ToList();
            Drawing? drawing = null;
            if (own)
                try { drawing = DrawOwn(unfolded, drawn, lyricSize, minSize, wordPull, wordGap, paint, Numbers, numbers is not null, Path.Combine(work.FullName, "own")); }
                catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
                {
                    // Whatever keeps the own engine from drawing this score, MuseScore draws it, and the answer says so.
                    if (engine is null)
                        throw new McpException($"Axicultus's own score engine (setting scoreEngine) cannot draw this score: {ex.Message.TrimEnd('.')}. MuseScore Studio 4, which " +
                            "would draw it instead, is not on this PC. Nothing was made.");
                    warnings.Add($"Drawn with MuseScore, not with Axicultus's own score engine (setting scoreEngine): {ex.Message.TrimEnd('.')}.");
                }
            token.ThrowIfCancellationRequested();
            if (drawing is null)
            {
                var (museScorePlan, layout, drawnSize, fixWarnings) = await FitAsync(engine!, unfolded, drawn, lyricSize, minSize,
                    work.FullName, token, numbered: numbers is not null, wordGap: wordGap).ConfigureAwait(false);
                var titleNotes = new List<string>();
                var (pictures, bold, clear) = await PicturesAsync(engine!, layout, drawnSize, wordPull, drawn, token, paint, Numbers(museScorePlan), titleNotes).ConfigureAwait(false);
                drawing = new(ByMuseScore, museScorePlan, drawnSize, layout.TitleSize, layout.WordGapLines, pictures, bold, clear, [.. fixWarnings, .. titleNotes]);
            }
            var (drawnBy, plan, size, titleSize, gapLines, pages, lyrics, transparent, drawWarnings) = drawing;
            var verseNumbers = Numbers(plan);
            warnings.AddRange(drawWarnings);
            warnings.AddRange(plan.Warnings);
            warnings.AddRange(lyrics.Problems);
            if (lyrics.Note is not null) warnings.Add(lyrics.Note);
            string? lookNote = paint is not null && !transparent ? $"The look {look.Name} was not applied: the lyrics are MuseScore's own (see LyricDrawing)." : lyrics.Note;
            var lookUsed = new LookUsed(look.Name, lookFrom, ScoreLook.Describe(look, paint is null || lyrics.Note is not null ? ScoreLook.PlainLyrics : paint.Lyrics,
                paint?.Title ?? ScoreLook.PlainTitle, paint?.Number ?? ScoreLook.PlainNumber), paint is { Missing.Count: > 0 } ? paint.Missing : null, lookNote);
            // The unfolded MusicXML kept has the real bars: a line that starts inside a bar is split only in the drawn copy.
            string real = Path.Combine(work.FullName, "score-unfolded.musicxml");
            ProjectionCopy(unfolded.Document, plan, size, drawn: false).Save(real);
            if (!transparent && verseNumbers.Count == 0) foreach (string page in pages) ScoreBackground.MakeTransparent(page); // (else made so already)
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
                    unfolded.Order, verses, Lyrics(drawn, unfolded.VerseStarts, unfolded.FoldedBars, score, unfolded.Played),
                    Lines(plan, unfolded.FoldedBars, unfolded.LyricLines, Line1Onsets(unfolded, drawn)), plan.Splits,
                    warnings, ScoreCheck.Describe(root, sourceSha) ?? ScoreCheck.None, MorePictures(id, slides.Count))
                { OrderFrom = unfolded.OrderGiven ? OrderFromCaller : OrderFromMarks, NeverSung = unfolded.NeverSung, Look = lookUsed, TitleSize = titleSize, VerseNumbers = verseNumbers,
                    WordGap = new WordGapUsed(wordGap, gapLines), DrawnBy = drawnBy };
                var manifest = new
                {
                    result.Id, Created = DateTimeOffset.Now, result.Job, result.FileName, result.Title, Source = Path.GetFullPath(musicXmlPath),
                    SourceSha256 = sourceSha, result.Check, Unfolded = Path.GetFileName(unfoldedOut),
                    result.Background, result.BackgroundNote, result.BackgroundWash, result.DrawnBy, result.Look, result.TitleSize, result.VerseNumbers, result.WordGap, result.LyricDrawing, result.FoldedMeasures, result.Measures, Slides = slides.Count,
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

    private const string ByMuseScore = "MuseScore", ByAxicultus = "Axicultus";

    /// <summary>A score drawn, by either engine: what the answer and the pptx are made from.</summary>
    private sealed record Drawing(string By, SlidePlan Plan, int Size, int? TitleSize, int? WordGapLines, string[] Pages, LyricDrawing Lyrics, bool Transparent, List<string> Warnings);

    /// <summary>Setting scoreEngine in Admin\Mcp\service-prep.json: musescore (also without it) or axicultus, Axicultus's own
    /// engine (<see cref="OwnScore"/>; true). A score that one cannot draw is drawn by MuseScore, with a warning. An unknown
    /// name is musescore, with a warning.</summary>
    internal static bool OwnEngine(DataRoot root, List<string> warnings)
    {
        string? name = HomrReader.Setting(root, "scoreEngine")?.Trim();
        if (string.Equals(name, ByAxicultus, StringComparison.OrdinalIgnoreCase)) return true;
        if (name is not null && !string.Equals(name, ByMuseScore, StringComparison.OrdinalIgnoreCase))
            warnings.Add($"The setting scoreEngine \"{name}\" is not musescore or axicultus: the deck is drawn with MuseScore.");
        return false;
    }

    // The score drawn by OwnScore, then the look, the bold lyrics and the verse numbers as on MuseScore's pages. Throws what
    // keeps it from drawing the score.
    private static Drawing DrawOwn(UnfoldedScore unfolded, MusicXmlScore drawn, int lyricSize, int minSize, int wordPull, int wordGap, LookPaint? paint,
        Func<SlidePlan, List<VerseNumber>> numbers, bool numbered, string folder)
    {
        if (ScoreLyrics.BoldFace() is not { } bold) throw new NotSupportedException($"this PC has no {ScoreLyrics.Family} Bold font");
        var (plan, pages, size, warnings) = OwnScore.Fit(unfolded, drawn, lyricSize, minSize, numbered, wordGap, paint is not null, folder);
        if (paint is not null && ScoreLyrics.OnSta(() =>
            {
                string? note = null;
                for (int i = 0; i < pages.Pngs.Length; i++) note ??= ScoreLook.Paint(pages.Pngs[i], pages.Svgs[i], pages.Title, paint);
                return note;
            }) is { } narrowed) warnings.Add(narrowed);
        var lyrics = ScoreLyrics.Draw(pages.Pngs, pages.Svgs, ScoreLyrics.Texts(drawn), size, $"{ScoreLyrics.Family} Bold ({Path.GetFileName(bold)})", wordPull, paint)
            ?? throw new NotSupportedException("the syllables it placed could not be matched to the lyrics");
        ScoreLyrics.OnSta(() => { ScoreLook.DrawNumbers(pages.Pngs, pages.Svgs, numbers(plan), paint); return 0; });
        return new(ByAxicultus, plan, size, pages.TitleSize, null, pages.Pngs, lyrics, Transparent: true, warnings);
    }

    /// <summary>The lines of each slide, with where each starts (drawn bar, folded bar, inside the bar) and the lyric line
    /// it shows (the first of its bars that shows one; lyricLines gives it for each drawn bar, line1From where a bar starts to
    /// show line 1 as a refrain's pickup: a line that starts there shows line 1, see <see cref="Line1Onsets"/>).</summary>
    public static IReadOnlyList<SlideLines> Lines(SlidePlan plan, IReadOnlyList<string> foldedBars, IReadOnlyList<int?>? lyricLines = null,
        IReadOnlyList<Rational?>? line1From = null) =>
        plan.Lines.Select((l, i) => (Line: l, Index: i)).GroupBy(x => x.Line.Slide).Select(g => new SlideLines(g.Key, g.First().Line.Verse, g.Select(x => new ScoreLine(x.Line.Text,
            $"bar {x.Line.Start.Bar + 1} (folded {(x.Line.Start.Bar < foldedBars.Count ? foldedBars[x.Line.Start.Bar] : "?")}){(x.Line.Start.InsideBar ? $", {x.Line.Start.Offset} quarter notes in" : "")}")
        {
            LyricLine = lyricLines is null ? null
                : Enumerable.Range(x.Line.Start.Bar, Math.Max(1, LastBar(plan, x.Index, lyricLines.Count) - x.Line.Start.Bar + 1))
                    .Where(b => b < lyricLines.Count)
                    .Select(b => line1From is not null && b < line1From.Count && line1From[b] is { } pickup
                        && !((b == x.Line.Start.Bar ? x.Line.Start.Offset : Rational.Zero) < pickup) ? 1 : lyricLines[b])
                    .FirstOrDefault(n => n is not null)
        }).ToList())).ToList();

    /// <summary>For each drawn bar, where (quarter notes into the bar) it starts to show lyric line 1 as a refrain's pickup
    /// (<see cref="UnfoldedScore.Line1From"/>), or null.</summary>
    public static IReadOnlyList<Rational?> Line1Onsets(UnfoldedScore unfolded, MusicXmlScore drawn) =>
        unfolded.Line1From.Select((note, b) => note is { } n && b < drawn.Measures.Count && n < drawn.Measures[b].Notes.Count
            ? drawn.Measures[b].Notes[n].Onset : (Rational?)null).ToList();

    /// <summary>The last drawn bar (0-based) of line l of the plan: the bar before the next line's start, or the bar it starts
    /// inside; the score's last bar for the last line.</summary>
    internal static int LastBar(SlidePlan plan, int l, int bars) =>
        l + 1 < plan.Lines.Count ? Math.Max(plan.Lines[l].Start.Bar, plan.Lines[l + 1].Start.InsideBar ? plan.Lines[l + 1].Start.Bar : plan.Lines[l + 1].Start.Bar - 1)
            : bars - 1;

    /// <summary>Line l of the plan named for a warning or a refusal: its words, its drawn bars and their folded numbers,
    /// e.g. "\"주 예수\" (bars 38-40 (folded 22-24))".</summary>
    internal static string Named(SlidePlan plan, int l, IReadOnlyList<string> foldedBars)
    {
        int a = plan.Lines[l].Start.Bar, b = LastBar(plan, l, foldedBars.Count);
        var parts = new List<string>();
        for (int i = a; i <= b && i < foldedBars.Count; i++)
        {
            int j = i;
            while (j + 1 <= b && j + 1 < foldedBars.Count && int.TryParse(foldedBars[j], out int n) && int.TryParse(foldedBars[j + 1], out int m) && m == n + 1) j++;
            parts.Add(i == j ? foldedBars[i] : $"{foldedBars[i]}-{foldedBars[j]}");
            i = j;
        }
        return $"\"{plan.Lines[l].Text}\" ({(a == b ? $"bar {a + 1}" : $"bars {a + 1}-{b + 1}")} (folded {string.Join(", ", parts)}))";
    }

    private static string? MorePictures(string id, int count) => PictureAnswer.Note(count,
        $"Call score_deck_get with id \"{id}\" and slides (at most {PictureAnswer.MaxPictures}, e.g. \"{PictureAnswer.Rest(Enumerable.Range(1, count))}\") to see the others.");

    /// <summary>The most layouts <see cref="FitAsync"/> makes before it gives up (one is about 4 s for a song of 40 bars).</summary>
    public const int MaxLayouts = 10;

    /// <summary>A line with no place to split whose model width at scoreLyricSizeMin is more than this many lines is not
    /// drawn smaller step by step: it is refused at once.</summary>
    public const double HopelessWidth = 1.25;

    /// <summary>A layout of a plan: the drawn copy converted (Folder\render.mscz) with the style set, its SVG pages and the
    /// systems on each. NotBold says why the lyrics cannot be drawn bold (null: they can, and are white in the mscz).
    /// TitleSize: the title's points (set by <see cref="FitAsync"/>, null without a title).</summary>
    internal sealed record Layout(string Folder, string Mscz, string[] Svgs, int[] Systems, string? NotBold)
    {
        public int? TitleSize { get; init; }
        /// <summary>The room before word starts asked for was written into the score (false when none was asked or the
        /// syllables did not pair, see <see cref="WordRoom"/>).</summary>
        public bool WordRoomPlaced { get; init; }
        /// <summary>The lines setting scoreWordGap changed (set by <see cref="FitAsync"/>): spread at a word start or broken
        /// otherwise than without it.</summary>
        public int WordGapLines { get; init; }
    }

    /// <summary>A line of the projection page in MuseScore's tenths (the model's line is <see cref="ScoreLyrics.LineTenths"/>).</summary>
    private const double PageLineTenths = 667;

    /// <summary>How much room past the setting a word start is given each time (em), so the layouts converge.</summary>
    private const double WordGapMarginEm = 0.02;

    internal const string WideRemedy = "mark a phrase end (<end-line/> in the <lyric> of a word's last syllable) inside this line where the picture " +
        "allows a break, so it is drawn as two lines; if the line is one long word, check its syllabic marks (begin, middle, end) against the picture.";
    internal const string TallRemedy = "check the line's notes (octaves, ledger lines) and chord symbols against the picture: a line that reaches far " +
        "above or below the staff is taller.";

    /// <summary>The plan MuseScore draws as planned, its layout, the lyric size and the warnings about what was changed.
    /// Each layout that differs from its plan is diagnosed from where MuseScore put the syllables (<see cref="Diagnose"/>)
    /// and only the line or slide at fault is changed: a line drawn wider than one line is split where no word is cut (the
    /// boundary nearest its middle, or a barline between rests); a slide too tall for its two lines keeps the first and the
    /// second starts the next slide. Only when a line has no place left to split (one word wider than a line) or a slide of
    /// one line is too tall is the lyric size lowered, a point at a time, down to minSize; beyond that, or after
    /// <see cref="MaxLayouts"/> layouts, nothing is made and the refusal names the line and what the caller can do.</summary>
    /// <remarks>The title is drawn at <see cref="TitlePoints"/>; it is made smaller, <see cref="TitleStep"/> points at a
    /// time down to MuseScore's own <see cref="MuseScoreTitlePoints"/>, while it touches what is drawn beside or below it,
    /// or while slide 1 cannot hold its lines with it, before anything else is changed. numbered: each verse pass's first
    /// syllable gets the room for its big number (<see cref="NumberRoomSpaces"/>).
    /// wordGap (setting scoreWordGap, hundredths of an em; 0: off): once a layout is as planned, the space between words is
    /// measured on it (<see cref="ScoreLyrics.WordGaps"/>; before the word pull, which only widens the space between words,
    /// and in plain's face, the same for every look); each word start nearer the word before it than that is given the
    /// room it lacks before its note (<see cref="WordRoom"/>; the plan counts it, so a line that no longer fits is split at
    /// a word boundary as any other), and the deck is laid out again, until every gap is wide enough. Syllables stay under
    /// their notes. Should the layouts run out, or the plan need a smaller lyric size, the last layout that was as planned is
    /// kept and the gaps still too narrow are named in a warning.</remarks>
    internal static async Task<(SlidePlan Plan, Layout Layout, int Size, List<string> Warnings)> FitAsync(MuseScoreEngine engine, UnfoldedScore unfolded,
        MusicXmlScore drawn, int lyricSize, int minSize, string work, CancellationToken token, bool numbered = false, int wordGap = 0)
    {
        // The room (em) given before the note at a spot, and the last layout as planned before more room was asked for.
        var room = new Dictionary<Spot, double>();
        var spots = ScoreLayout.SyllableSpots(drawn.Measures);
        var texts = ScoreLyrics.Texts(drawn);
        (SlidePlan, Layout, int, List<string>)? kept = null;
        string? roomProblem = null;
        var folded = unfolded.FoldedBars;
        var pieces = new Dictionary<Spot, int>();
        var newSlide = new HashSet<Spot>();
        var splitFrom = new Dictionary<Spot, (string Named, Spot? End)>();
        var lowered = new List<string>();
        int size = lyricSize, titleSize = TitlePoints;
        var titleLowered = new List<string>();
        bool compact = true;
        string? titleNote = null;
        var root = unfolded.Document.Root!;
        bool named = root.Element("work")?.Element("work-title") is not null || root.Element("movement-title") is not null;
        bool title = named || root.Element("identification")?.Element("creator") is not null;
        SlidePlan Plan(int at, bool withRoom = true) => ScoreLayout.Plan(drawn.Measures, unfolded.VerseStarts, at, fixes: new PlanFixes(pieces, newSlide), numbered: numbered,
            room: withRoom && room.Count > 0 ? room.ToDictionary(r => r.Key, r => r.Value * ScoreLyrics.TenthsPerPoint * at * ScoreLyrics.LineTenths / PageLineTenths) : null);
        // The room in staff spaces before each syllable's note that does not start a line, by the syllable's index.
        // Numbered: and before the first syllable of each verse pass, for its big number.
        Dictionary<int, double> Leading(SlidePlan p, int at)
        {
            var leading = room.Where(r => !p.LineStarts.Contains(r.Key) && spots.IndexOf(r.Key) >= 0)
                .ToDictionary(r => spots.IndexOf(r.Key), r => r.Value * ScoreLyrics.TenthsPerPoint * at / 10);
            if (numbered)
                foreach (var (syllable, spaces) in NumberRooms(unfolded, p, drawn.Measures)) leading[syllable] = leading.GetValueOrDefault(syllable) + spaces;
            return leading;
        }
        // The word starts nearer the word before them than wordGap, on a layout as planned.
        List<(int Syllable, double GapEm)> Narrow(Layout layout, int at)
        {
            if (wordGap == 0 || roomProblem is not null) return [];
            if (room.Count > 0 && !layout.WordRoomPlaced)
            {
                roomProblem = "the syllables of the score MuseScore made do not pair with the lyrics, so no room could be given";
                return [];
            }
            if (ScoreLyrics.WordGaps(layout.Svgs, texts, at) is not { } gaps)
            {
                roomProblem = "the syllables MuseScore drew do not pair with the lyrics, so the space between words could not be measured";
                return [];
            }
            return [.. gaps.Where(g => g.GapEm < wordGap / 100.0 - 0.005)];
        }
        // The word a syllable is in.
        string Word(int syllable)
        {
            int a = syllable, b = syllable;
            while (a > 0 && !texts[a].StartsWord) a--;
            while (b + 1 < texts.Count && !texts[b + 1].StartsWord) b++;
            return string.Concat(texts.Skip(a).Take(b - a + 1).Select(t => t.Text));
        }
        // The answer for a layout as planned: the warnings, the lines the room changed, the gaps left too narrow.
        (SlidePlan, Layout, int, List<string>) Finish(SlidePlan plan, Layout layout, List<(int Syllable, double GapEm)> narrow)
        {
            var warnings = new List<string>();
            if (titleLowered.Count > 0) warnings.Add($"The song's title is drawn at {titleSize} points, not {TitlePoints}: {string.Join("; ", titleLowered)}.");
            if (titleNote is not null) warnings.Add(titleNote);
            warnings.AddRange(Changes(plan, splitFrom, newSlide, folded, title, size, lyricSize, minSize, lowered));
            int changed = 0;
            if (room.Count > 0)
            {
                var bare = Plan(size, withRoom: false).Lines.Select(l => (l.Start, l.Text)).ToHashSet();
                var roomed = room.Keys.Where(s => !plan.LineStarts.Contains(s)).ToList();
                changed = plan.Lines.Where((l, i) => !bare.Contains((l.Start, l.Text))
                    || roomed.Any(s => Compare(l.Start, s) < 0 && (i + 1 == plan.Lines.Count || Compare(s, plan.Lines[i + 1].Start) < 0))).Count();
            }
            if (roomProblem is not null) warnings.Add($"scoreWordGap {wordGap} is not applied: {roomProblem}.");
            if (narrow.Count > 0)
            {
                var lineOf = ScoreLayout.SyllableLines(plan, drawn.Measures);
                warnings.Add($"Between {narrow.Count} pair{(narrow.Count == 1 ? "" : "s")} of words the space is still under scoreWordGap {wordGap} ({wordGap / 100.0:0.00} em), " +
                    $"the room could not be given within {MaxLayouts} layouts: " +
                    string.Join("; ", narrow.Select(n => $"slide {(lineOf[n.Syllable] >= 0 ? plan.Lines[lineOf[n.Syllable]].Slide : 0)}, \"{Word(n.Syllable - 1)}\" and \"{Word(n.Syllable)}\" {n.GapEm:0.00} em")) +
                    ". They are left as they are.");
            }
            return (plan, layout with { WordGapLines = changed }, size, warnings);
        }
        bool LowerTitle(string why)
        {
            if (!named || titleSize <= MuseScoreTitlePoints) return false;
            titleLowered.Add($"at {titleSize} points {why}");
            titleSize = Math.Max(MuseScoreTitlePoints, titleSize - TitleStep);
            return true;
        }
        string Where(SlidePlan p, int l) => $"slide {p.Lines[l].Slide}, {Named(p, l, folded)}";
        McpException Refusal(string problem, string remedy) => new($"{problem}, at lyric size {size}" +
            $"{(size < lyricSize ? $" (lowered from scoreLyricSize {lyricSize}: {string.Join("; ", lowered)})" : "")}; scoreLyricSizeMin is {minSize}. " +
            $"What the caller can do: {remedy} Lowering scoreLyricSize or scoreLyricSizeMin in Admin\\Mcp\\service-prep.json is the operator's option, " +
            "not the caller's. Nothing was made.");

        for (int attempt = 1; ; attempt++)
        {
            var plan = Plan(size);
            var layout = await LayoutAsync(engine, unfolded.Document, plan, size, drawn, Path.Combine(work, $"layout-{attempt}"), token, compact,
                titleSize, Leading(plan, size)).ConfigureAwait(false);
            layout = layout with { TitleSize = named ? titleSize : null };
            // The title on one line with the credits in the top of slide 1 must touch neither the first line (high notes,
            // chord symbols) nor the credits: else it is made smaller and, at MuseScore's own size, gets its own frame, as
            // MuseScore makes it, and that layout is made instead.
            if (compact && title && layout.Svgs.Length > 0 && ScoreLyrics.TitleClash(layout.Svgs[0]) is { } clash)
            {
                if (LowerTitle($"it would touch what is drawn beside or below it ({clash})"))
                {
                    if (attempt >= MaxLayouts) return kept ?? throw Refusal("MuseScore could not draw the deck as planned", WideRemedy);
                    continue;
                }
                compact = false;
                titleNote = $"The song's title is drawn in a frame of its own above slide 1's first line: on one line with the credits in the " +
                    $"top of the slide it would touch what is drawn there ({clash}).";
                if (attempt >= MaxLayouts) return kept ?? throw Refusal("MuseScore could not draw the deck as planned", WideRemedy);
                continue;
            }
            if (Agrees(plan, layout.Systems))
            {
                var narrow = Narrow(layout, size);
                if (narrow.Count == 0 || attempt >= MaxLayouts) return Finish(plan, layout, narrow);
                // Each word start too near the word before it gets the room it lacks, and the deck is laid out again; this
                // layout is kept should that fail.
                kept = Finish(plan, layout, narrow);
                foreach (var (syllable, gap) in narrow)
                    room[spots[syllable]] = room.GetValueOrDefault(spots[syllable]) + wordGap / 100.0 - gap + WordGapMarginEm;
                continue;
            }
            var faults = Diagnose(plan, drawn, layout, size);
            // Slide 1 too tall for its lines: a smaller title first ("the first slide holds two lines too").
            if (faults.Any(f => !f.Wide && plan.Lines[f.Line].Slide == 1)
                && LowerTitle($"slide 1 would not hold its {plan.Lines.Count(l => l.Slide == 1)} lines"))
            {
                if (attempt >= MaxLayouts) return kept ?? throw Refusal("MuseScore could not draw the deck as planned", TallRemedy);
                continue;
            }
            (int Line, string Problem, string Remedy, bool Wide)? stuck = null;
            foreach (var (wide, l) in faults)
            {
                var start = plan.Lines[l].Start;
                if (wide)
                {
                    // A piece of a line split before is split again from where that line starts.
                    var key = splitFrom.Keys.FirstOrDefault(k => Compare(k, start) <= 0 && (splitFrom[k].End is not { } end || Compare(start, end) < 0), start);
                    int before = pieces.GetValueOrDefault(key, 1);
                    pieces[key] = before + 1;
                    if (Plan(size).Unsplit.Contains(key))
                    {
                        if (before > 1) pieces[key] = before; else pieces.Remove(key);
                        stuck ??= (l, $"MuseScore draws the line on {Where(plan, l)} wider than one line, and it has no word boundary left to split at", WideRemedy, true);
                    }
                    else splitFrom.TryAdd(key, (Named(plan, l, folded), l + 1 < plan.Lines.Count ? plan.Lines[l + 1].Start : null));
                }
                else
                {
                    var onSlide = Enumerable.Range(0, plan.Lines.Count).Where(i => plan.Lines[i].Slide == plan.Lines[l].Slide).ToList();
                    if (onSlide.Count >= 2) newSlide.Add(plan.Lines[onSlide[1]].Start);
                    else stuck ??= (l, $"MuseScore draws {Where(plan, l)} taller than a slide, even as the slide's only line", TallRemedy, false);
                }
            }
            if (faults.Count == 0)
                stuck = (plan.Lines.Count - 1, $"MuseScore drew {layout.Systems.Length} pages with {string.Join(", ", layout.Systems)} lines of music where " +
                    $"{plan.Slides} slides with {string.Join(", ", plan.Lines.GroupBy(x => x.Slide).Select(g => g.Count()))} lines were planned, and where it " +
                    "differs is not known", WideRemedy, false);
            if (stuck is { } s)
            {
                // The room between words never costs a smaller lyric size: the layout as planned before it is kept.
                if (kept is { } before) return before;
                double? atFloor = s.Wide ? Plan(minSize).Lines
                    .FirstOrDefault(x => x.Start == plan.Lines[s.Line].Start)?.Width : null;
                if (size <= minSize || atFloor > HopelessWidth * ScoreLyrics.LineTenths) throw Refusal(s.Problem, s.Remedy);
                lowered.Add($"at size {size}, {s.Problem}");
                size--;
            }
            if (attempt >= MaxLayouts)
                return kept ?? throw Refusal($"MuseScore still draws {(faults.Count > 0 ? Where(plan, faults[0].Line) : "the deck")} otherwise than planned after {MaxLayouts} layouts",
                    faults.Count > 0 && !faults[0].Wide ? TallRemedy : WideRemedy);
        }
    }

    // What the answer says about the lines split, the slides left with one line and the size lowered; by: what drew them.
    internal static List<string> Changes(SlidePlan plan, IReadOnlyDictionary<Spot, (string Named, Spot? End)> splitFrom, IReadOnlySet<Spot> newSlide,
        IReadOnlyList<string> folded, bool title, int size, int lyricSize, int minSize, IReadOnlyList<string> lowered, string by = "MuseScore")
    {
        var result = new List<string>();
        foreach (var (key, (named, end)) in splitFrom.OrderBy(kv => kv.Key.Bar).ThenBy(kv => (double)kv.Key.Offset.N / kv.Key.Offset.D))
        {
            var parts = Enumerable.Range(0, plan.Lines.Count)
                .Where(i => Compare(plan.Lines[i].Start, key) >= 0 && (end is not { } e || Compare(plan.Lines[i].Start, e) < 0)).ToList();
            if (parts.Count < 2) continue;
            var slides = parts.Select(i => plan.Lines[i].Slide).Distinct().ToList();
            result.Add($"{by} drew the line {named} wider than one line: it is split where no word is cut (a word boundary or a barline " +
                $"between rests) into {string.Join(" | ", parts.Select(i => $"\"{plan.Lines[i].Text}\""))}, on slide{(slides.Count > 1 ? "s" : "")} {string.Join(", ", slides)}.");
        }
        foreach (var start in newSlide.OrderBy(s => s.Bar).ThenBy(s => (double)s.Offset.N / s.Offset.D))
        {
            int i = Enumerable.Range(0, plan.Lines.Count).FirstOrDefault(k => plan.Lines[k].Start == start, -1);
            if (i < 1 || plan.Lines.Count(x => x.Slide == plan.Lines[i - 1].Slide) != 1) continue;
            int slide = plan.Lines[i - 1].Slide;
            result.Add($"slide {slide} holds one line, {Named(plan, i - 1, folded)}: with the next line, {Named(plan, i, folded)}, {by} drew the " +
                $"slide taller than a page at lyric size {size}{(slide == 1 && title ? " (the first slide also holds the song's title)" : "")}.");
        }
        if (size < lyricSize)
            result.Add($"The lyrics are drawn at size {size}, not at scoreLyricSize {lyricSize} (scoreLyricSizeMin is {minSize}): {string.Join("; ", lowered)}.");
        return result;
    }

    internal static int Compare(Spot a, Spot b) => a.Bar != b.Bar ? a.Bar.CompareTo(b.Bar) : a.Offset < b.Offset ? -1 : b.Offset < a.Offset ? 1 : 0;

    /// <summary>Where a layout differs from its plan, from where MuseScore put the syllables of each line: a slide whose
    /// syllables lie on more than one page or that has more systems than lines. More systems: the lines whose syllables lie
    /// in more than one row are wide (Wide, the line's index; the widest by the model when none is); else the slide is too
    /// tall (the index of its first line). When the syllables cannot be told apart, the first slide whose page differs.</summary>
    internal static List<(bool Wide, int Line)> Diagnose(SlidePlan plan, MusicXmlScore drawn, Layout layout, int size)
    {
        var faults = new List<(bool, int)>();
        var lineOf = ScoreLayout.SyllableLines(plan, drawn.Measures);
        var placed = ScoreLyrics.Placement(layout.Svgs, size);
        var slides = Enumerable.Range(0, plan.Lines.Count).GroupBy(i => plan.Lines[i].Slide).OrderBy(g => g.Key).Select(g => g.ToList()).ToList();
        if (placed.Count == lineOf.Length)
            foreach (var lines in slides)
            {
                var syllables = Enumerable.Range(0, lineOf.Length).Where(k => lines.Contains(lineOf[k])).ToList();
                if (syllables.Count == 0) continue;
                var pages = syllables.Select(k => placed[k].Page).Distinct().ToList();
                int systems = pages.Sum(p => p < layout.Systems.Length ? layout.Systems[p] : 0);
                if (pages.Count == 1 && systems == lines.Count) continue;
                if (systems > lines.Count)
                {
                    var wide = lines.Where(l => syllables.Where(k => lineOf[k] == l).Select(k => placed[k]).Distinct().Count() > 1).ToList();
                    faults.AddRange((wide.Count > 0 ? wide : [lines.MaxBy(l => plan.Lines[l].Width)]).Select(l => (true, l)));
                }
                else faults.Add((false, lines[0]));
            }
        if (faults.Count > 0) return faults;
        // Without syllables to go by (lines without lyrics): the first page whose systems differ from its slide's lines, or,
        // when only pages are left over at the end, the line widest by the model (a page of a slide that ran over).
        for (int s = 0; s < slides.Count; s++)
        {
            int got = s < layout.Systems.Length ? layout.Systems[s] : 0;
            if (got == slides[s].Count) continue;
            faults.Add(got > slides[s].Count ? (true, slides[s].MaxBy(l => plan.Lines[l].Width)) : (false, slides[s][0]));
            return faults;
        }
        if (layout.Systems.Length > slides.Count && plan.Lines.Count > 0)
            faults.Add((true, Enumerable.Range(0, plan.Lines.Count).MaxBy(l => plan.Lines[l].Width)));
        return faults;
    }

    /// <summary>The layout of a plan: the render copy as MusicXML, converted to MuseScore's own format with page and bar
    /// numbers turned off and the lyric style set (white lyrics when they are to be drawn bold), the title at titleSize
    /// points and wordRoom before the syllables it names (<see cref="WordRoom"/>), and its pages as SVG.</summary>
    internal static async Task<Layout> LayoutAsync(MuseScoreEngine engine, XDocument unfolded, SlidePlan plan, int lyricSize, MusicXmlScore drawn,
        string folder, CancellationToken token, bool compactTitle = true, int titleSize = TitlePoints,
        IReadOnlyDictionary<int, double>? wordRoom = null)
    {
        Directory.CreateDirectory(folder);
        string xml = Path.Combine(folder, "render.musicxml");
        ProjectionCopy(unfolded, plan, lyricSize).Save(xml);
        string mscz = Path.Combine(folder, "render.mscz");
        await engine.ConvertAsync(xml, mscz, token).ConfigureAwait(false);
        EndBeams(mscz);
        bool roomed = wordRoom is { Count: > 0 } && WordRoom(mscz, ScoreLyrics.Texts(drawn), wordRoom);
        bool compact = compactTitle && CompactTitle(mscz);
        int staves = unfolded.Root!.Elements("part").First().Descendants("staves").Select(s => int.TryParse(s.Value, out int n) ? n : 1).DefaultIfEmpty(1).Max();
        string? notBold = ScoreLyrics.Unpaired(drawn) is { } unpaired ? $"which syllable is under which note is not certain: {unpaired}"
            : ScoreLyrics.BoldFace() is null ? $"this PC has no {ScoreLyrics.Family} Bold font" : null;
        // The colour of the lyrics changes nothing of the layout.
        SetStyle(mscz, lyricSize, whiteLyrics: notBold is null, titleSize: titleSize);
        Task<string[]> Export(string name) => engine.ExportSvgAsync(mscz, Directory.CreateDirectory(Path.Combine(folder, name)).FullName, token);
        var svgs = await Export("svg").ConfigureAwait(false);
        if (compact && plan.Lines.Count > 0)
        {
            // The compact title frame is made as tall as puts slide 1's first staff where the other slides' first staff is
            // (the top of a page), and the pages are drawn again. Should slide 1 then hold fewer lines than planned, a lower
            // frame is taken if slide 1 holds more lines with it, its lines then starting higher than the other slides':
            // first the frame of the first drawing (no export more), then a frame as low as it goes (MuseScore keeps the
            // first line clear of the title's text).
            int planned = plan.Lines.Count(l => l.Slide == plan.Lines[0].Slide);
            int Held(string[] pages) => ScoreLyrics.Systems(pages, staves) is [var held, ..] ? held : 0;
            double height = TitleFrameHeight;
            var initial = svgs;
            if (svgs.Length > 1 && ScoreLyrics.FirstStaffTop(svgs[0]) is { } first
                && svgs.Skip(1).Select(ScoreLyrics.FirstStaffTop).OfType<double>().DefaultIfEmpty(first).Min() is var top && Math.Abs(top - first) > 1)
            {
                height = Math.Max(0, height + (top - first) / TitleFrameUnit);
                CompactTitle(mscz, height);
                svgs = await Export("svg-title").ConfigureAwait(false);
                if (Held(svgs) < planned && height > TitleFrameHeight && Held(initial) > Held(svgs))
                {
                    height = TitleFrameHeight;
                    CompactTitle(mscz, height);
                    svgs = initial;
                }
            }
            if (height > 0 && Held(svgs) < planned)
            {
                CompactTitle(mscz, 0);
                var low = await Export("svg-title-low").ConfigureAwait(false);
                if (Held(low) > Held(svgs)) svgs = low;
                else CompactTitle(mscz, height);
            }
        }
        return new Layout(folder, mscz, svgs, ScoreLyrics.Systems(svgs, staves), notBold) { WordRoomPlaced = roomed };
    }

    /// <summary>The pictures of a layout: one PNG per page with the lyrics drawn again in Malgun Gothic Bold (see
    /// <see cref="ScoreLyrics"/>). Should that fail, the pages are drawn again with MuseScore's own (regular) lyrics. With a
    /// look, MuseScore draws the title, the credits and the chord symbols in marker colours (see <see cref="ScoreLook.MarkerStyle"/>);
    /// the pages are made transparent, then those and the lyrics are drawn again in the look (Transparent: true). Then the
    /// big verse numbers are drawn (<see cref="ScoreLook.DrawNumbers"/>); what the answer must say of the title (a look's
    /// title narrowed) goes to notes.</summary>
    internal static async Task<(string[] Pages, LyricDrawing Lyrics, bool Transparent)> PicturesAsync(MuseScoreEngine engine, Layout layout, int lyricSize, int wordPull,
        MusicXmlScore drawn, CancellationToken token, LookPaint? look = null, IReadOnlyList<VerseNumber>? numbers = null, List<string>? notes = null)
    {
        var (pages, lyrics, transparent) = await LyricPicturesAsync(engine, layout, lyricSize, wordPull, drawn, token, look, notes).ConfigureAwait(false);
        if (numbers is { Count: > 0 })
            ScoreLyrics.OnSta(() =>
            {
                // Making a page transparent takes its colours: before the numbers are drawn, not after.
                if (!transparent) foreach (string page in pages) ScoreBackground.MakeTransparent(page);
                ScoreLook.DrawNumbers(pages, layout.Svgs, numbers, transparent ? look : null);
                return 0;
            });
        return (pages, lyrics, transparent);
    }

    private static async Task<(string[] Pages, LyricDrawing Lyrics, bool Transparent)> LyricPicturesAsync(MuseScoreEngine engine, Layout layout, int lyricSize, int wordPull,
        MusicXmlScore drawn, CancellationToken token, LookPaint? look, List<string>? notes)
    {
        string why;
        if (layout.NotBold is null && look is not null && ScoreLyrics.BoldFace() is { } lookBold)
        {
            // The colours change nothing of the layout: the pages and SVG are those of the layout but for the colours.
            SetStyle(layout.Mscz, lyricSize, whiteLyrics: true, ScoreLook.MarkerStyle(reset: false));
            var looked = await engine.RenderAsync(layout.Mscz, Directory.CreateDirectory(Path.Combine(layout.Folder, "pages-look")).FullName, token).ConfigureAwait(false);
            var marked = await engine.ExportSvgAsync(layout.Mscz, Directory.CreateDirectory(Path.Combine(layout.Folder, "svg-look")).FullName, token).ConfigureAwait(false);
            if (looked.Length == layout.Svgs.Length && marked.Length == looked.Length)
            {
                string? title = ScoreLook.TitleText(layout.Mscz);
                var narrowed = ScoreLyrics.OnSta(() =>
                {
                    string? note = null;
                    for (int i = 0; i < looked.Length; i++)
                    {
                        ScoreBackground.MakeTransparent(looked[i]);
                        note ??= ScoreLook.Paint(looked[i], marked[i], title, look);
                    }
                    return note;
                });
                if (ScoreLyrics.Draw(looked, layout.Svgs, ScoreLyrics.Texts(drawn), lyricSize, $"{ScoreLyrics.Family} Bold ({Path.GetFileName(lookBold)})", wordPull, look) is { } drawing)
                {
                    if (narrowed is not null) notes?.Add(narrowed);
                    return (looked, drawing, true);
                }
            }
            SetStyle(layout.Mscz, lyricSize, whiteLyrics: true, ScoreLook.MarkerStyle(reset: true));
        }
        if (layout.NotBold is null && ScoreLyrics.BoldFace() is { } boldFile)
        {
            var pages = await engine.RenderAsync(layout.Mscz, Directory.CreateDirectory(Path.Combine(layout.Folder, "pages")).FullName, token).ConfigureAwait(false);
            if (ScoreLyrics.Draw(pages, layout.Svgs, ScoreLyrics.Texts(drawn), lyricSize, $"{ScoreLyrics.Family} Bold ({Path.GetFileName(boldFile)})", wordPull) is { } drawing)
                return (pages, drawing, false);
            why = "the syllables MuseScore placed could not be matched to the lyrics";
        }
        else why = layout.NotBold ?? $"this PC has no {ScoreLyrics.Family} Bold font";
        SetStyle(layout.Mscz, lyricSize, whiteLyrics: false);
        var regular = await engine.RenderAsync(layout.Mscz, Directory.CreateDirectory(Path.Combine(layout.Folder, "pages-regular")).FullName, token).ConfigureAwait(false);
        return (regular, new LyricDrawing($"{ScoreLyrics.Family} regular, drawn by MuseScore", lyricSize, 0, null, null, null,
            ScoreLyrics.UnderTheirNotes, 0, [$"The lyrics are in the regular face, not bold: {why}."]), false);
    }

    /// <summary>A plan drawn as it is (<see cref="LayoutAsync"/>, then <see cref="PicturesAsync"/>): the pages, how the
    /// lyrics were drawn and the systems (lines of the score) MuseScore drew on each page.</summary>
    internal static async Task<(string[] Pages, LyricDrawing Lyrics, int[] Systems)> DrawAsync(MuseScoreEngine engine, XDocument unfolded, SlidePlan plan,
        int lyricSize, int wordPull, MusicXmlScore drawn, string folder, CancellationToken token)
    {
        var layout = await LayoutAsync(engine, unfolded, plan, lyricSize, drawn, folder, token).ConfigureAwait(false);
        var (pages, lyrics, _) = await PicturesAsync(engine, layout, lyricSize, wordPull, drawn, token).ConfigureAwait(false);
        return (pages, lyrics, layout.Systems);
    }

    /// <summary>MuseScore drew every planned slide on one page, with as many systems as the slide has lines.</summary>
    private static bool Agrees(SlidePlan plan, int[] systems) =>
        systems.SequenceEqual(plan.Lines.GroupBy(l => l.Slide).OrderBy(g => g.Key).Select(g => g.Count()));

    /// <summary>The height the compact title frame is first drawn at (MuseScore frame units, auto-size off). With MuseScore
    /// 4.6.5 a frame unit moves the first system <see cref="TitleFrameUnit"/> SVG units; where the first system then starts
    /// depends on what it holds above its staff (chord symbols, high notes), so the height is set again from the first
    /// layout (<see cref="LayoutAsync"/>). 7.5 is what song 4 of the rehearsal needs.</summary>
    public const double TitleFrameHeight = 7.5;

    /// <summary>SVG units (1/360 inch) a frame unit of height moves the first system (measured: 1.75 mm).</summary>
    public const double TitleFrameUnit = 24.8;

    /// <summary>The title's size in points, as the hymn decks' title line (operator 2026-12-16, "제목을 더 크게"): in hymns
    /// 115, 309 and 621 a Hangul letter of the title is 35 of the slide's 720 pixels tall without its edge (51 with it),
    /// 0.049 of the slide; Malgun Gothic's Hangul is 0.93 em tall, so at 34 points (57.6 pixels of em on the 1080 pixel
    /// slide) it is 53.8 pixels, 0.050. MuseScore's own title is <see cref="MuseScoreTitlePoints"/>; the title is made
    /// smaller by <see cref="TitleStep"/> at a time down to that (see <see cref="FitAsync"/>).</summary>
    public const int TitlePoints = 34, MuseScoreTitlePoints = 22, TitleStep = 6;

    /// <summary>The most room (staff spaces) given before the first syllable of a verse for its big number, which stands in
    /// the row of lyrics between the clef and that syllable (<see cref="ScoreLook.DrawNumbers"/>).</summary>
    public const double NumberRoomSpaces = 6;

    /// <summary>The room (staff spaces) before the first syllable of the line each verse pass starts with, by the syllable's
    /// index: <see cref="NumberRoomSpaces"/> less the key signature, whose sharps or flats take a space each and stand over
    /// the number. The same in every look; the staff itself starts where the other lines' do, as in the hymn decks.</summary>
    internal static Dictionary<int, double> NumberRooms(UnfoldedScore unfolded, SlidePlan plan, IReadOnlyList<ScoreMeasure> measures)
    {
        var bars = unfolded.Document.Root!.Elements("part").First().Elements("measure").ToList();
        var lineOf = ScoreLayout.SyllableLines(plan, measures);
        var rooms = new Dictionary<int, double>();
        foreach (var verse in plan.VerseSlides.Where(v => !unfolded.Opening || v.Verse > 1))
        {
            int line = Enumerable.Range(0, plan.Lines.Count).First(l => plan.Lines[l].Slide == verse.Slide), syllable = Array.IndexOf(lineOf, line);
            string? fifths = bars.Take(plan.Lines[line].Start.Bar + 1).Elements("attributes").Elements("key").Elements("fifths").LastOrDefault()?.Value;
            double spaces = NumberRoomSpaces - (int.TryParse(fifths, out int f) ? Math.Abs(f) : 0);
            if (syllable >= 0 && spaces > 0) rooms[syllable] = spaces;
        }
        return rooms;
    }

    /// <summary>Gives the notes of the syllables named (index in <see cref="ScoreLyrics.Texts"/>' order, to staff spaces)
    /// that much room before them: a leading space of the chord's segment (measured: the chord and its syllable move right,
    /// the notes before them do not). MuseScore reads a <c>Segment</c> element as the properties of the segment it has just
    /// read, so it is written after the chord (before it, it goes to the chord or chord symbol before). False, with nothing
    /// changed, when the score's syllables do not pair with the texts in order.</summary>
    internal static bool WordRoom(string mscz, IReadOnlyList<LyricSyllable> texts, IReadOnlyDictionary<int, double> room) => room.Count > 0 && EditScore(mscz, score =>
    {
        var staff = score.Descendants("Staff").FirstOrDefault(s => s.Elements("Measure").Any());
        var chords = staff?.Descendants("Chord").Where(c => c.Elements("Lyrics").Elements("text").Any(t => t.Value.Length > 0)).ToList();
        if (chords is null || chords.Count != texts.Count) return false;
        string Text(XElement chord) => chord.Elements("Lyrics").Elements("text").First(t => t.Value.Length > 0).Value;
        if (room.Keys.Any(k => k < 0 || k >= chords.Count || Text(chords[k]) != texts[k].Text)) return false;
        foreach (var (k, spaces) in room)
            chords[k].AddAfterSelf(new XElement("Segment", new XElement("leadingSpace", Math.Round(spaces, 3).ToString(System.Globalization.CultureInfo.InvariantCulture))));
        return true;
    });

    private static readonly Regex VersePrefix = new(@"^\s*(\d+)\.\s*(\S.*)$", RegexOptions.CultureInvariant);

    /// <summary>The number of each verse pass of a song of more than one pass (null for one pass: no big number), and takes
    /// the small number written before a pass's first syllable ("1. 기") out of the unfolded score: it is drawn once, big
    /// (<see cref="ScoreLook.DrawNumbers"/>). A pass without one is numbered by its place;
    /// what is sung before verse 1 (<see cref="UnfoldedScore.Opening"/>) has none ("").</summary>
    internal static IReadOnlyList<string>? TakeVerseNumbers(UnfoldedScore unfolded)
    {
        if (unfolded.VerseStarts.Count < 2) return null;
        var measures = unfolded.Document.Root!.Elements("part").First().Elements("measure").ToList();
        var numbers = new List<string>();
        for (int v = 0; v < unfolded.VerseStarts.Count; v++)
        {
            int from = unfolded.VerseStarts[v], to = v + 1 < unfolded.VerseStarts.Count ? unfolded.VerseStarts[v + 1] : measures.Count;
            var texts = measures.Skip(from).Take(Math.Max(0, to - from)).Elements("note").Where(n => n.Element("chord") is null)
                .Select(n => n.Elements("lyric").Elements("text").FirstOrDefault(t => t.Value.Length > 0)).OfType<XElement>().ToList();
            string number = (unfolded.Opening ? v : v + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (texts.Count > 0 && VersePrefix.Match(texts[0].Value) is { Success: true } match)
            {
                number = match.Groups[1].Value;
                // (a D.C. al Fine comes to the first syllable again)
                foreach (var text in texts.Where(t => t.Value == match.Value).ToList()) text.Value = match.Groups[2].Value;
            }
            numbers.Add(unfolded.Opening && v == 0 ? "" : number);
        }
        return numbers;
    }

    /// <summary>Makes the title frame MuseScore made from the score's title and creators take no more height than the top
    /// of the page takes on the other slides: auto-size off, <paramref name="height"/>, the title and the credits on one
    /// line (composer right, lyricist left, top-aligned; a subtitle joined to the title). True when there was a frame.</summary>
    internal static bool CompactTitle(string mscz, double height = TitleFrameHeight) => EditScore(mscz, score =>
    {
        var frame = score.Descendants("VBox").FirstOrDefault();
        if (frame is null) return false;
        frame.Elements("height").Remove();
        frame.Elements("boxAutoSize").Remove();
        frame.AddFirst(new XElement("height", Math.Round(height, 2).ToString(System.Globalization.CultureInfo.InvariantCulture)), new XElement("boxAutoSize", "0"));
        var texts = frame.Elements("Text").ToList();
        var title = texts.FirstOrDefault(t => (string?)t.Element("style") == "title");
        foreach (var text in texts)
        {
            string style = (string?)text.Element("style") ?? "";
            if (style == "subtitle" && title?.Element("text") is { } titleText && text.Element("text") is { } subtitle)
            {
                titleText.Value = $"{titleText.Value} - {subtitle.Value}";
                text.Remove();
                continue;
            }
            string? align = style switch { "composer" => "right,top", "lyricist" or "poet" => "left,top", "title" => "center,top", _ => null };
            if (align is null) continue;
            text.Elements("align").Remove();
            text.Element("style")!.AddAfterSelf(new XElement("align", align));
        }
        return true;
    });

    // The elements that make a MuseScore chord a grace chord.
    private static readonly string[] GraceTags = ["acciaccatura", "appoggiatura", "grace4", "grace8after", "grace16", "grace16after", "grace32", "grace32after"];

    /// <summary>MuseScore 4.6.5 reads a MusicXML beam "end" as no beam mode of its own (auto), so the last note of a beamed
    /// group is joined or not by its own rule, which in a bar shorter than its time signature (a piece of a split bar)
    /// counts the beats from elsewhere and leaves that note with a flag. The chord after a "begin" or "mid" chord without a
    /// mode of its own is set to "mid", and a rest right after it to "no". True when a chord was changed.</summary>
    internal static bool EndBeams(string mscz) => EditScore(mscz, score =>
    {
        bool changed = false;
        foreach (var voice in score.Descendants("voice"))
        {
            bool open = false, ended = false;
            foreach (var element in voice.Elements().Where(e => e.Name.LocalName is "Chord" or "Rest"))
            {
                if (element.Elements().Any(e => GraceTags.Contains(e.Name.LocalName))) continue;
                string? mode = (string?)element.Element("BeamMode");
                if (element.Name.LocalName == "Rest")
                {
                    if (ended && mode is null) AddMode(element, "no");
                    open = ended = false;
                    continue;
                }
                ended = false;
                if (mode is null && open)
                {
                    AddMode(element, "mid");
                    changed = ended = true;
                    open = false;
                }
                else open = mode is "begin" or "mid";
            }
        }
        return changed;
    });

    private static void AddMode(XElement chordRest, string mode)
    {
        var beamMode = new XElement("BeamMode", mode);
        if (chordRest.Element("eid") is { } eid) eid.AddAfterSelf(beamMode); else chordRest.AddFirst(beamMode);
    }

    /// <summary>Edits the score (.mscx) inside an .mscz; it is written back only when the edit returns true.</summary>
    private static bool EditScore(string mscz, Func<XDocument, bool> edit)
    {
        using var zip = ZipFile.Open(mscz, ZipArchiveMode.Update);
        var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".mscx", StringComparison.OrdinalIgnoreCase));
        if (entry is null) return false;
        XDocument score;
        using (var stream = entry.Open()) score = XDocument.Load(stream, LoadOptions.PreserveWhitespace);
        if (!edit(score)) return false;
        string name = entry.FullName;
        entry.Delete();
        using var output = zip.CreateEntry(name).Open();
        score.Save(output, SaveOptions.DisableFormatting);
        return true;
    }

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

    /// <summary>The least space between two neighbouring chord symbols, in em of their face. MuseScore keeps 0.5 staff
    /// spaces (harmonyHarmonyDistance), about a quarter of an em at the size the converter writes (9 points, 1.8 staff
    /// spaces): D/F♯ and E/G♯ on neighbouring beats then read as one. MuseScore widens the bar for the space, over notes
    /// and over a bar's rest alike, and each symbol stays over its beat.</summary>
    public const double ChordGapEm = 0.5;

    // A staff space is 5 points at the size MuseScore scales the chord symbols from (they follow the staff space).
    private const double PointsPerStaffSpace = 5;

    /// <summary>The style inside the .mscz: page and bar numbers off, the <see cref="Spacing"/>, the space between chord
    /// symbols (<see cref="ChordGapEm"/>), the lyric style of <see cref="ScoreLyrics.Style"/>, and the title's size when
    /// given.</summary>
    internal static void SetStyle(string mscz, int lyricSize, bool whiteLyrics, IEnumerable<XElement>? colours = null, int? titleSize = null)
    {
        if (titleSize is { } points) colours = (colours ?? []).Append(new XElement("titleFontSize", points));
        using var zip = ZipFile.Open(mscz, ZipArchiveMode.Update);
        var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".mss", StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("MuseScore wrote no style into the converted score.");
        XDocument style;
        using (var stream = entry.Open()) style = XDocument.Load(stream);
        var settings = style.Root?.Element("Style") ?? throw new InvalidDataException("The converted score's style has no <Style>.");
        double chordPoints = double.TryParse(settings.Element("chordSymbolAFontSize")?.Value, System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double read) && read > 0 ? read : 9;
        var chordGap = new XElement("harmonyHarmonyDistance",
            Math.Round(ChordGapEm * chordPoints / PointsPerStaffSpace, 2).ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var value in Hidden.Select(name => new XElement(name, "0")).Concat(Spacing.Select(s => new XElement(s.Name, s.Value))).Append(chordGap)
                     .Concat(ScoreLyrics.Style(lyricSize, whiteLyrics)).Concat(colours ?? []))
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
        if (drawn) ExtendHeld(measures);
        var divisions = new int[measures.Count];
        var times = new (int Beats, int BeatType)[measures.Count];
        var time = (Beats: 4, BeatType: 4);
        for (int i = 0, d = 0; i < measures.Count; i++)
        {
            divisions[i] = d;
            times[i] = time;
            foreach (var value in measures[i].Elements("attributes").Elements("divisions"))
                if (int.TryParse(value.Value, out int n) && n > 0) d = n;
            foreach (var signature in measures[i].Elements("attributes").Elements("time"))
                if (int.TryParse(signature.Element("beats")?.Value, out int beats) && int.TryParse(signature.Element("beat-type")?.Value, out int beatType) && beats > 0 && beatType > 0)
                    time = (beats, beatType);
        }
        var slides = plan.SlideStarts.ToHashSet();
        var starts = plan.LineStarts.Where(s => (s.Bar > 0 || s.InsideBar) && s.Bar < measures.Count).GroupBy(s => s.Bar).ToList();
        // A bar split without the caller's beams is beamed first as the whole bar would be: MuseScore would beam each piece
        // by itself. MuseScore 4.6.5 beams no note without a <beam> in a file that has any, so a score with none of the
        // caller's has every bar beamed so once one is.
        var within = Starts(measures, divisions, times);
        if (drawn && !document.Descendants("beam").Any() && starts.Any(bar => bar.Any(s => s.InsideBar)))
            for (int i = 0; i < measures.Count; i++) BeamByBeats(measures[i], divisions[i], times[i], within[i]);
        foreach (var bar in starts)
        {
            var inside = bar.Where(s => s.InsideBar).Select(s => s.Offset).Distinct().OrderBy(o => (double)o.N / o.D).ToList();
            if (drawn && inside.Count > 0) BeamByBeats(measures[bar.Key], divisions[bar.Key], times[bar.Key], within[bar.Key]);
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

    // A syllable tied or slurred to notes without one is held over them: it gets the <extend> a reader may have left out,
    // so that its dashes are drawn (ScoreLyrics.Dashes).
    private static void ExtendHeld(List<XElement> measures)
    {
        foreach (var voice in measures.Elements("note").Where(n => n.Element("chord") is null && n.Element("grace") is null).GroupBy(n => n.Element("voice")?.Value))
        {
            XElement? syllable = null;
            bool tied = false;
            int slurs = 0;
            foreach (var note in voice)
            {
                var sung = note.Elements("lyric").FirstOrDefault(l => l.Elements("text").Any(t => t.Value.Length > 0));
                if (note.Element("rest") is not null || sung is not null) syllable = sung;
                else if (syllable is not null && (tied || slurs > 0) && syllable.Element("extend") is null)
                    syllable.Elements("text").Last().AddAfterSelf(new XElement("extend"));
                var marks = note.Elements("notations").Elements("slur").Select(s => (string?)s.Attribute("type")).ToList();
                slurs = Math.Max(0, slurs + marks.Count(t => t == "start") - marks.Count(t => t == "stop"));
                tied = note.Elements("tie").Concat(note.Elements("notations").Elements("tied")).Any(t => (string?)t.Attribute("type") == "start");
            }
        }
    }

    private static readonly string[] Beamable = ["eighth", "16th", "32nd", "64th", "128th", "256th"];

    // The divisions and time signature in force in a bar: those before it, or its own.
    private static (int Divisions, (int Beats, int BeatType) Time) InForce(XElement measure, int divisions, (int Beats, int BeatType) time)
    {
        foreach (var attributes in measure.Elements("attributes"))
        {
            if (int.TryParse(attributes.Element("divisions")?.Value, out int d) && d > 0) divisions = d;
            if (attributes.Element("time") is { } signature && int.TryParse(signature.Element("beats")?.Value, out int beats)
                && int.TryParse(signature.Element("beat-type")?.Value, out int beatType) && beats > 0 && beatType > 0)
                time = (beats, beatType);
        }
        return (divisions, time);
    }

    /// <summary>Where each bar's first note is in a whole bar (quarter notes), for <see cref="BeamByBeats"/>. A short bar
    /// marked implicit starts inside the whole bar (at its length less its own), unless it is the first part of a split
    /// bar. Short implicit bars are paired from the left: one followed by a short implicit bar that, with it, makes at most a
    /// whole bar is a first part (on the beat) and the next its second part (ending at the barline), even when the two
    /// make less than a whole bar; a bar taken as a second part is not paired again. The first bar, if short, is a pickup;
    /// the last one without a partner completes a pickup (on the beat); one without a partner in the middle is a pickup
    /// sung again (after a full last bar). The bars are those of the unfolded score, before the drawn copy splits any.</summary>
    internal static double[] Starts(IReadOnlyList<XElement> measures, IReadOnlyList<int> divisions, IReadOnlyList<(int Beats, int BeatType)> times)
    {
        var extent = measures.Select((m, i) =>
        {
            var (d, time) = InForce(m, divisions[i], times[i]);
            bool simple = d > 0 && !m.Elements().Any(e => e.Name.LocalName is "backup" or "forward");
            double length = !simple ? 0 : m.Elements("note").Where(n => n.Element("chord") is null && n.Element("grace") is null)
                .Sum(n => long.TryParse(n.Element("duration")?.Value, out long ticks) ? (double)ticks / d : 0);
            return (Short: simple && (string?)m.Attribute("implicit") == "yes" && length < 4.0 * time.Beats / time.BeatType - 1e-9,
                Length: length, Full: 4.0 * time.Beats / time.BeatType);
        }).ToList();
        // Paired from the left, so a bar taken as a second part is never tried as a first part with the bar after it.
        var starts = new double[measures.Count];
        for (int i = 0; i < measures.Count; i++)
        {
            if (!extent[i].Short) continue;
            if (i > 0 && i + 1 < measures.Count && extent[i + 1].Short && extent[i].Length + extent[i + 1].Length <= extent[i].Full + 1e-9)
            {
                // A first part starts on the beat, its second part ends at the barline (also when the two make less than
                // a whole bar).
                int second = i + 1;
                starts[second] = extent[second].Full - extent[second].Length;
                i = second;
                continue;
            }
            // Without a partner: the first bar or one in the middle is a pickup (ends at the barline); the last bar
            // completes a pickup (starts on the beat).
            if (i == 0 || i + 1 < measures.Count) starts[i] = extent[i].Full - extent[i].Length;
        }
        return starts;
    }

    // The elements a <beam> goes before in a <note> (MusicXML order).
    private static readonly string[] AfterBeam = ["notations", "lyric", "play", "listen"];

    /// <summary>The beat a group of beamed notes keeps to, in quarter notes: a dotted quarter in x/8 when x is a multiple of
    /// 3 (3/8, 6/8, 9/8, 12/8), a dotted eighth in such an x/16, an eighth in other x/16, else a quarter (x/4, x/2, 5/8, 7/8, ...).</summary>
    internal static double BeamBeat((int Beats, int BeatType) time) => (time.BeatType, time.Beats % 3 == 0) switch
    {
        (8, true) => 1.5,
        (16, true) => 0.75,
        (16, false) => 0.5,
        _ => 1.0,
    };

    /// <summary>Writes beams into a bar that has none of the caller's, as the plain rule groups it: notes shorter than a
    /// quarter (by their type) are beamed together within each beat (<see cref="BeamBeat"/>) of the bar's time signature;
    /// the notes of a tuplet bracket together; a rest, a quarter or longer, a grace note or a new beat ends a group; a group
    /// of one note is not beamed. Every beam level is written (two for sixteenths, ...). A bar with more than one voice, or
    /// with any &lt;beam&gt;, is left as it is.</summary>
    /// <param name="start">Where the bar's first note is in a whole bar, in quarter notes: 0, or for a short bar that starts
    /// inside it (a pickup, the second part of a bar split at a repeat) the part of the whole bar before it (see
    /// <see cref="Starts"/>), so its beats are counted as in the whole bar.</param>
    internal static void BeamByBeats(XElement measure, int divisions, (int Beats, int BeatType) time, double start = 0)
    {
        if (measure.Descendants("beam").Any() || measure.Elements().Any(e => e.Name.LocalName is "backup" or "forward")) return;
        (divisions, time) = InForce(measure, divisions, time);
        if (divisions <= 0) return;
        double beat = BeamBeat(time), cursor = start;
        var groups = new List<List<List<XElement>>>();
        List<List<XElement>>? group = null;
        object? key = null;
        int tuplet = 0;
        bool inTuplet = false;
        foreach (var note in measure.Elements("note"))
        {
            if (note.Element("chord") is not null)
            {
                group?.LastOrDefault()?.Add(note);
                continue;
            }
            if (note.Element("grace") is not null) { group = null; continue; }
            double onset = cursor;
            if (long.TryParse(note.Element("duration")?.Value, out long ticks)) cursor += (double)ticks / divisions;
            var tuplets = note.Elements("notations").Elements("tuplet").Select(t => (string?)t.Attribute("type")).ToList();
            if (tuplets.Contains("start")) { inTuplet = true; tuplet++; }
            object here = inTuplet ? $"tuplet {tuplet}" : (int)Math.Floor(onset / beat + 1e-9);
            if (tuplets.Contains("stop")) inTuplet = false;
            if (note.Element("rest") is not null || !Beamable.Contains(note.Element("type")?.Value.Trim()))
            {
                group = null;
                continue;
            }
            if (group is null || !Equals(key, here))
            {
                group = [];
                groups.Add(group);
                key = here;
            }
            group.Add([note]);
        }
        foreach (var beamed in groups.Where(g => g.Count >= 2))
        {
            // Beam k joins the runs of notes with k beams or more (an eighth has one, a sixteenth two, ...); a note alone in
            // its run gets a hook, forward at the group's start, else backward. MuseScore's importer needs every level:
            // with beam 1 only, it draws the last note of a group of sixteenths with a flag.
            var levels = beamed.Select(chord => Array.IndexOf(Beamable, chord[0].Element("type")!.Value.Trim()) + 1).ToArray();
            var values = beamed.Select(_ => new List<string>()).ToArray();
            for (int level = 1; level <= levels.Max(); level++)
                for (int i = 0; i < beamed.Count; i++)
                {
                    if (levels[i] < level) continue;
                    bool before = i > 0 && levels[i - 1] >= level, after = i + 1 < beamed.Count && levels[i + 1] >= level;
                    values[i].Add((before, after) switch
                    {
                        (false, true) => "begin",
                        (true, true) => "continue",
                        (true, false) => "end",
                        _ => i == 0 ? "forward hook" : "backward hook",
                    });
                }
            for (int i = 0; i < beamed.Count; i++)
                foreach (var note in beamed[i])
                {
                    var beams = values[i].Select((value, k) => new XElement("beam", new XAttribute("number", k + 1), value)).ToArray();
                    if (note.Elements().FirstOrDefault(e => AfterBeam.Contains(e.Name.LocalName)) is { } after) after.AddBeforeSelf(beams);
                    else note.Add(beams);
                }
        }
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

    /// <summary>The lyrics of each verse pass of the drawn score, and the bars where notes and syllables do not match. A note
    /// with a syllable of the pass is sung (also in a slur or after a tie); one without is not counted when a slur, a tie or
    /// an extend line holds the syllable before over it (a melisma of this pass) or, given the folded score and the folded
    /// bar of each drawn bar, when another lyric line of the folded bar has a syllable on it (a note only another verse sings).</summary>
    public static IReadOnlyList<VerseLyrics> Lyrics(MusicXmlScore drawn, IReadOnlyList<int> verseStarts, IReadOnlyList<string> foldedBars,
        MusicXmlScore? folded = null, IReadOnlyList<int>? played = null)
    {
        HashSet<Rational> OthersSing(int bar) => folded is not null && played is not null && bar < played.Count && played[bar] < folded.Measures.Count
            ? folded.Measures[played[bar]].Notes.Where(n => !n.Chord && n.Lyrics.Any(l => l.Text.Length > 0)).Select(n => n.Onset).ToHashSet()
            : [];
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
                var others = OthersSing(i);
                foreach (var note in drawn.Measures[i].Notes.Where(n => !n.Chord).OrderBy(n => n.Onset))
                {
                    if (note.IsRest) { held = false; continue; }
                    var lyric = note.Lyrics.FirstOrDefault(l => l.Text.Length > 0);
                    bool needs = slur == 0 && !note.TieStop && !held && !others.Contains(note.Onset);
                    if (lyric.Text is { Length: > 0 })
                    {
                        syllables.Add((lyric.Syllabic, lyric.Text));
                        sung++;
                        held = lyric.Extend;
                        needs = true;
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
