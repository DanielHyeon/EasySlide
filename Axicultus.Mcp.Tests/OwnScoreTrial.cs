using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using Axicultus.ScoreEditor;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>Draws real songs with MuseScore and with OwnScore from the same plan, page by page, for a look by
/// eye (a095). Only when AXICULTUS_SCORE_TRIAL names a folder: its subfolders under songs\ each hold a deck kept by
/// score_deck_create (score.musicxml, deck.json); everything is written under out\.</summary>
[Collection(MuseScoreAloneCollection.Name)]
public class OwnScoreTrial
{
    public sealed class TrialFactAttribute : FactAttribute
    {
        public TrialFactAttribute()
        {
            if (Environment.GetEnvironmentVariable("AXICULTUS_SCORE_TRIAL") is null) Skip = "AXICULTUS_SCORE_TRIAL is not set.";
            else if (Scores.MuseScore() is null) Skip = "MuseScore Studio 4 is not on this PC.";
        }
    }

    internal sealed record Song(string Name, UnfoldedScore Unfolded, MusicXmlScore Drawn, IReadOnlyList<string>? Numbers);

    internal static Song Load(string folder)
    {
        var score = ScoreDeck.CheckScore(Path.Combine(folder, "score.musicxml"));
        using var deck = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "deck.json")));
        var order = deck.RootElement.GetProperty("orderFrom").GetString() == ScoreDeck.OrderFromMarks ? null
            : deck.RootElement.GetProperty("order").Deserialize<List<OrderPass>>(ReadTools.Json);
        var unfolded = ScoreUnfold.Unfold(score, order);
        var numbers = ScoreDeck.TakeVerseNumbers(unfolded);
        return new Song(Path.GetFileName(folder), unfolded, MusicXmlScore.Parse(unfolded.Document), numbers);
    }

    [TrialFact]
    public async Task DrawTheSongsWithMuseScore()
    {
        string root = Environment.GetEnvironmentVariable("AXICULTUS_SCORE_TRIAL")!;
        var engine = MuseScoreEngine.Find()!;
        foreach (string folder in Directory.GetDirectories(Path.Combine(root, "songs")))
        {
            var song = Load(folder);
            string output = Path.Combine(root, "out", song.Name, "musescore");
            if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
            string work = Directory.CreateDirectory(Path.Combine(output, "work")).FullName;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var (plan, layout, size, warnings) = await ScoreDeck.FitAsync(engine, song.Unfolded, song.Drawn, 17, 13, work, default,
                numbered: song.Numbers is not null, wordGap: ScoreLyrics.DefaultWordGap);
            var numbers = song.Numbers is null ? [] : plan.VerseSlides.Select(v => new VerseNumber(v.Verse, v.Slide, song.Numbers[v.Verse - 1])).ToList();
            var (pages, _, _) = await ScoreDeck.PicturesAsync(engine, layout, size, ScoreLyrics.DefaultWordPull, song.Drawn, default, null, numbers);
            double seconds = watch.Elapsed.TotalSeconds;
            for (int i = 0; i < pages.Length; i++)
            {
                File.Copy(pages[i], Path.Combine(output, $"slide-{i + 1}.png"));
                File.Copy(layout.Svgs[i], Path.Combine(output, $"slide-{i + 1}.svg"));
            }
            // The plan MuseScore settled on: OwnScore draws the same lines on the same slides.
            File.WriteAllText(Path.Combine(output, "plan.json"), JsonSerializer.Serialize(new { seconds, size, layout.TitleSize, warnings,
                lines = plan.Lines.Select(l => new { bar = l.Start.Bar, n = l.Start.Offset.N, d = l.Start.Offset.D, l.Slide, l.Verse, l.Text, l.Phrase, l.Width }),
                verses = plan.VerseSlides.Select(v => new { v.Verse, v.Slide }) }));
        }
    }

    private static (SlidePlan Plan, int Size, double Seconds) KeptPlan(string file)
    {
        using var json = JsonDocument.Parse(File.ReadAllText(file));
        var root = json.RootElement;
        var lines = root.GetProperty("lines").EnumerateArray().Select(l => new PlanLine(new Spot(l.GetProperty("bar").GetInt32(), new Rational(l.GetProperty("n").GetInt64(), l.GetProperty("d").GetInt64())),
            l.GetProperty("Slide").GetInt32(), l.GetProperty("Verse").GetInt32(), l.GetProperty("Text").GetString()!, l.GetProperty("Phrase").GetInt32(), l.GetProperty("Width").GetDouble())).ToList();
        var verses = root.GetProperty("verses").EnumerateArray().Select(v => new VerseSlide(v.GetProperty("Verse").GetInt32(), v.GetProperty("Slide").GetInt32())).ToList();
        return (new SlidePlan(lines, verses), root.GetProperty("size").GetInt32(), root.GetProperty("seconds").GetDouble());
    }

    // The notes of each line of a page as places on the staff (0 the bottom line), from the left.
    internal static List<string> Notes(string svg)
    {
        var elements = XDocument.Load(svg).Descendants().ToList();
        List<Rect> Boxes(string kind) => elements.Where(e => (string?)e.Attribute("class") == kind).Select(ScoreLyrics.Box).OfType<Rect>().ToList();
        var staves = Boxes("StaffLines").Select(b => b.Top).Order().Chunk(5).ToList();
        var notes = Boxes("Note");
        return staves.Select((staff, i) =>
        {
            double half = (staff[4] - staff[0]) / 8;
            double Distance(Rect n, double[] s) => Math.Abs((n.Top + n.Bottom) / 2 - (s[0] + s[4]) / 2);
            return string.Join(" ", notes.Where(n => staves.All(other => Distance(n, staff) <= Distance(n, other))).OrderBy(n => n.Left)
                .Select(n => (int)Math.Round((staff[4] - (n.Top + n.Bottom) / 2) / half)));
        }).ToList();
    }

    private static Dictionary<string, int> Counts(string svg) => XDocument.Load(svg).Descendants().Select(e => (string?)e.Attribute("class")).OfType<string>()
        .Where(k => k.Length > 0 && k is not ("Harmony" or "Text" or "Tuplet" or "BarLine" or "LyricsLineSegment")).GroupBy(k => k).ToDictionary(g => g.Key, g => g.Count());

    [TrialFact]
    public void DrawTheSongsWithOurOwnEngine()
    {
        string root = Environment.GetEnvironmentVariable("AXICULTUS_SCORE_TRIAL")!;
        var report = new List<string>();
        foreach (string folder in Directory.GetDirectories(Path.Combine(root, "songs")))
        {
            var song = Load(folder);
            string muse = Path.Combine(root, "out", song.Name, "musescore"), own = Path.Combine(root, "out", song.Name, "own");
            if (Directory.Exists(own)) Directory.Delete(own, recursive: true);
            var (plan, size, seconds) = KeptPlan(Path.Combine(muse, "plan.json"));
            foreach (var look in ScoreLook.All)
            {
                var paint = look.IsPlain ? null : look.Resolve();
                var watch = System.Diagnostics.Stopwatch.StartNew();
                string output = look.IsPlain ? own : Path.Combine(own, look.Name);
                var pages = OwnScore.Draw(song.Unfolded, song.Drawn, plan, size, song.Numbers is not null, ScoreLyrics.DefaultWordGap, look: paint is not null, output);
                double drawn = watch.Elapsed.TotalSeconds;
                string? title = song.Unfolded.Document.Root!.Element("work")?.Element("work-title")?.Value;
                if (paint is not null)
                    ScoreLyrics.OnSta(() => { for (int i = 0; i < pages.Pngs.Length; i++) ScoreLook.Paint(pages.Pngs[i], pages.Svgs[i], title, paint); return 0; });
                var lyrics = ScoreLyrics.Draw(pages.Pngs, pages.Svgs, ScoreLyrics.Texts(song.Drawn), size, "", ScoreLyrics.DefaultWordPull, paint);
                Assert.NotNull(lyrics);
                var numbers = song.Numbers is null ? [] : plan.VerseSlides.Select(v => new VerseNumber(v.Verse, v.Slide, song.Numbers[v.Verse - 1])).ToList();
                ScoreLyrics.OnSta(() => { ScoreLook.DrawNumbers(pages.Pngs, pages.Svgs, numbers, paint); return 0; });
                if (!look.IsPlain) { report.Add($"{song.Name} {look.Name}: {lyrics.Note}"); continue; }
                report.Add($"{song.Name}: {pages.Pngs.Length} slides, {drawn:0.00} s (with lyrics {watch.Elapsed.TotalSeconds:0.00} s), MuseScore {seconds:0.0} s; title {pages.TitleSize}; too wide [{string.Join(",", pages.TooWide)}], " +
                    $"too tall [{string.Join(",", pages.TooTall)}], not drawn [{string.Join(",", pages.NotDrawn)}]; gaps in word {lyrics.SmallestGapInWordEm}, between words {lyrics.SmallestGapBetweenWordsEm}; {string.Join("; ", lyrics.Problems)}");
                for (int i = 0; i < pages.Svgs.Length; i++)
                {
                    string other = Path.Combine(muse, $"slide-{i + 1}.svg");
                    if (!Notes(pages.Svgs[i]).SequenceEqual(Notes(other))) report.Add($"  slide {i + 1} NOTES DIFFER: own {string.Join(" | ", Notes(pages.Svgs[i]))}  musescore {string.Join(" | ", Notes(other))}");
                    var (a, b) = (Counts(pages.Svgs[i]), Counts(other));
                    var differ = a.Keys.Union(b.Keys).Where(k => a.GetValueOrDefault(k) != b.GetValueOrDefault(k)).Select(k => $"{k} {a.GetValueOrDefault(k)}/{b.GetValueOrDefault(k)}").ToList();
                    if (differ.Count > 0) report.Add($"  slide {i + 1} counts own/musescore: {string.Join(", ", differ)}");
                    var chords = XDocument.Load(pages.Svgs[i]).Descendants().Where(e => (string?)e.Attribute("class") == "Harmony").Select(ScoreLyrics.Box).OfType<Rect>().ToList();
                    if (chords.Where((c, n) => chords.Skip(n + 1).Any(o => Rect.Intersect(c, o) is { IsEmpty: false, Width: > 1, Height: > 1 })).Any()) report.Add($"  slide {i + 1} CHORD SYMBOLS TOUCH");
                    if (ScoreLyrics.TitleClash(pages.Svgs[i]) is { } clash) report.Add($"  slide {i + 1} title touches {clash}");
                }
                Sheets(muse, own, pages.Pngs.Length, Path.Combine(root, "out", song.Name));
            }
        }
        File.WriteAllLines(Path.Combine(root, "out", "report.txt"), report);
    }

    /// <summary>The lines and slides OwnScore plans by itself against those MuseScore settled on; pages under own-plan\.</summary>
    [TrialFact]
    public void PlanTheSongsByOurselves()
    {
        string root = Environment.GetEnvironmentVariable("AXICULTUS_SCORE_TRIAL")!;
        var report = new List<string>();
        foreach (string folder in Directory.GetDirectories(Path.Combine(root, "songs")))
        {
            var song = Load(folder);
            string songOut = Path.Combine(root, "out", song.Name), output = Path.Combine(songOut, "own-plan");
            if (Directory.Exists(output)) Directory.Delete(output, recursive: true);
            var (muse, museSize, seconds) = KeptPlan(Path.Combine(songOut, "musescore", "plan.json"));
            foreach (int size in new[] { 17, 22, 26 })
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                string to = size == 17 ? output : Path.Combine(output, $"size-{size}");
                var (plan, pages, used, warnings) = OwnScore.Fit(song.Unfolded, song.Drawn, size, 13, song.Numbers is not null, ScoreLyrics.DefaultWordGap, look: false, to);
                double fitted = watch.Elapsed.TotalSeconds;
                var lyrics = ScoreLyrics.Draw(pages.Pngs, pages.Svgs, ScoreLyrics.Texts(song.Drawn), used, "", ScoreLyrics.DefaultWordPull, null);
                Assert.NotNull(lyrics);
                Assert.Empty(pages.TooWide);
                Assert.Empty(pages.TooTall);
                string spacing = string.Join(" ", pages.Spacing.Order().Take(4).Select(f => f.ToString("0")));
                report.Add($"{song.Name} at {size}: drawn at {used}, {plan.Lines.Count} lines on {plan.Slides} slides, {fitted:0.00} s; tightest lines {spacing}; {string.Join(" / ", warnings)}");
                if (size != 17) continue;
                report.Add($"  MuseScore: size {museSize}, {muse.Lines.Count} lines on {muse.Slides} slides, {seconds:0.0} s");
                foreach (var l in plan.Lines.Where(l => !muse.Lines.Any(m => m.Start == l.Start && m.Slide == l.Slide))) report.Add($"  only ours: slide {l.Slide} {l.Start}: {l.Text}");
                foreach (var l in muse.Lines.Where(l => !plan.Lines.Any(m => m.Start == l.Start && m.Slide == l.Slide))) report.Add($"  only MuseScore: slide {l.Slide} {l.Start}: {l.Text}");
            }
        }
        File.WriteAllLines(Path.Combine(root, "out", "report-plan.txt"), report);
    }

    /// <summary>score_deck_create with setting scoreEngine axicultus on the songs, without MuseScore, in each look.</summary>
    [TrialFact]
    public async Task MakeTheDecksWithOurOwnEngine()
    {
        string root = Environment.GetEnvironmentVariable("AXICULTUS_SCORE_TRIAL")!;
        string data = Path.Combine(root, "out", "decks");
        if (Directory.Exists(data)) Directory.Delete(data, recursive: true);
        Directory.CreateDirectory(Path.Combine(data, "Admin", "Mcp"));
        File.WriteAllText(Path.Combine(data, "Admin", "Mcp", "service-prep.json"), """{ "scoreEngine": "axicultus" }""");
        var report = new List<string>();
        foreach (string folder in Directory.GetDirectories(Path.Combine(root, "songs")))
        {
            using var kept = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder, "deck.json")));
            var order = kept.RootElement.GetProperty("orderFrom").GetString() == ScoreDeck.OrderFromMarks ? null
                : kept.RootElement.GetProperty("order").Deserialize<List<OrderPass>>(ReadTools.Json);
            foreach (var look in ScoreLook.All)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var (deck, _) = await ScoreDeck.CreateAsync(new DataRoot(data), Path.Combine(folder, "score.musicxml"), "a.pptx", null, order, null, _ => 0, () => null, default, null, look.Name);
                report.Add($"{Path.GetFileName(folder)} {look.Name}: {deck.DrawnBy}, {deck.Slides.Count} slides, {watch.Elapsed.TotalSeconds:0.0} s, {deck.Folder}; {string.Join(" / ", deck.Warnings)}");
            }
        }
        File.WriteAllLines(Path.Combine(root, "out", "report-decks.txt"), report);
    }

    /// <summary>Which scores our own engine draws and why it hands the others to MuseScore: every .musicxml under scores\,
    /// in the order of its marks. Slides of those drawn are kept under out\count\.</summary>
    [TrialFact]
    public async Task CountTheScoresOurOwnEngineDraws()
    {
        string root = Environment.GetEnvironmentVariable("AXICULTUS_SCORE_TRIAL")!;
        string data = Path.Combine(root, "out", "count");
        if (Directory.Exists(data)) Directory.Delete(data, recursive: true);
        Directory.CreateDirectory(Path.Combine(data, "Admin", "Mcp"));
        File.WriteAllText(Path.Combine(data, "Admin", "Mcp", "service-prep.json"), """{ "scoreEngine": "axicultus" }""");
        var report = new List<string>();
        foreach (string file in Directory.GetFiles(Path.Combine(root, "scores"), "*.musicxml", SearchOption.AllDirectories).Order())
        {
            string name = Path.GetRelativePath(Path.Combine(root, "scores"), file);
            try
            {
                var (deck, _) = await ScoreDeck.CreateAsync(new DataRoot(data), file, "a.pptx", null, null, null, _ => 0, () => null, default, null, "plain");
                report.Add($"DRAWN {name}: {deck.Slides.Count} slides, size {deck.LyricDrawing.Size}, {deck.Folder}; {string.Join(" / ", deck.Warnings)}");
            }
            catch (ModelContextProtocol.McpException ex) { report.Add($"NOT DRAWN {name}: {ex.Message}"); }
        }
        File.WriteAllLines(Path.Combine(root, "out", "report-count.txt"), report);
    }

    // Four slides a sheet: MuseScore's on the left, ours on the right.
    private static void Sheets(string muse, string own, int slides, string folder) => ScoreLyrics.OnSta(() =>
    {
        const int width = 900, height = 506, gap = 12;
        for (int sheet = 0; sheet * 3 < slides; sheet++)
        {
            int rows = Math.Min(3, slides - sheet * 3);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                context.DrawRectangle(Brushes.SteelBlue, null, new Rect(0, 0, 2 * width + gap, rows * (height + gap)));
                for (int r = 0; r < rows; r++)
                    foreach (var (from, x) in new[] { (muse, 0), (own, width + gap) })
                    {
                        var area = new Rect(x, r * (height + gap), width, height);
                        context.DrawRectangle(Brushes.White, null, area);
                        context.DrawImage(BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(Path.Combine(from, $"slide-{sheet * 3 + r + 1}.png")))), area);
                    }
            }
            ScoreLyrics.Save(visual, 2 * width + gap, rows * (height + gap), Path.Combine(folder, $"sheet-{sheet + 1}.png"));
        }
        return 0;
    });
}
