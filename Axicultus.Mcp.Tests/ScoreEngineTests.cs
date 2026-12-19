using System.Security.Cryptography;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The melody of <see cref="ScoreToolsTests.Melody"/> drawn by MuseScore, once for the class.</summary>
public sealed class RenderedMelody : IDisposable
{
    public TempFolder Folder { get; } = new();
    public string MusicXml { get; }
    public string? Picture { get; }

    public RenderedMelody()
    {
        // Two full lines of four bars: homr 1.0.0 dropped the short second line of MuseScore's default layout.
        MusicXml = Folder.File("melody.musicxml", Scores.Xml("4/4", ScoreToolsTests.Melody.Select((bar, i) => i == 4 ? "|" + bar : bar).ToArray()));
        if (Scores.MuseScore() is not null) Picture = Scores.Render(MusicXml, Path.Combine(Folder.Path, "melody.png"));
    }

    public void Dispose() => Folder.Dispose();
}

/// <summary>homr (AXICULTUS_HOMR) reading a score MuseScore drew; skipped without either engine.</summary>
public class ScoreReadEngineTests(RenderedMelody melody) : IClassFixture<RenderedMelody>
{
    private ScoreTools Tools(TempFolder folder) => new(new DataRoot(folder.Path), Scores.Jobs(new DataRoot(folder.Path))) { HomrFolder = Scores.Homr(), FindMuseScore = () => null };

    private async Task<ScoreComparison> CompareWith(string[] bars)
    {
        using var folder = new TempFolder();
        string xml = folder.File("agent.musicxml", Scores.Xml("4/4", bars));
        return await Tools(folder).ScoreCompare(xml, melody.Picture!, default);
    }

    [HomrFact]
    public async Task HomrReadsTheDrawnMelodyAsWritten()
    {
        using var folder = new TempFolder();
        var reading = await Tools(folder).ScoreRead(melody.Picture!, default);
        Assert.Null(reading.Problem);
        Assert.Equal(8, reading.MeasureCount);
        Assert.Empty(reading.Flagged);
        Assert.Empty(Directory.GetFileSystemEntries(folder.Path)); // reading writes nothing
        var comparison = await Tools(folder).ScoreCompare(melody.MusicXml, melody.Picture!, default);
        Assert.Equal("no difference", comparison.Status);
        Assert.Equal(Path.Combine(folder.Path, @"Admin\Mcp\scores\checks", ScoreCheck.Sha(File.ReadAllBytes(melody.MusicXml)) + ".json"), comparison.Record);
        Assert.Contains("\"picture\": \"melody", File.ReadAllText(comparison.Record!).Replace("\":\"", "\": \""));
    }

    [HomrFact]
    public async Task ALineAThirdTooLowIsReportedWithBothPitches()
    {
        var result = await CompareWith(ScoreToolsTests.ThirdTooLow);
        Assert.Equal("3 measures differ", result.Status);
        Assert.Equal([4, 5, 6], result.Differences.Select(d => d.Measure!.Value));
        Assert.Contains("note 1 pitch B3 vs D4", result.Differences[0].Reason);
        Assert.Contains("B3 quarter", result.Differences[0].Agent);
        Assert.Contains("D4 quarter", result.Differences[0].Reading);
    }

    [HomrFact]
    public async Task AMissingTieIsReported()
    {
        string[] untied = [.. ScoreToolsTests.Melody];
        untied[2] = "E4:h. D4:q";
        var result = await CompareWith(untied);
        var bar = Assert.Single(result.Differences);
        Assert.Equal(3, bar.Measure);
        Assert.Contains("tied in homr's reading only", bar.Reason);
    }

    [HomrFact]
    public async Task AMissingMeasureIsAMeasureCountDifference()
    {
        var result = await CompareWith(ScoreToolsTests.Melody.Where((_, i) => i != 4).ToArray());
        Assert.Equal("the agent's score has 7 bars, homr's reading 8", result.MeasureCount);
        Assert.Equal(5, Assert.Single(result.Differences).ReadingMeasure);
    }

    [HomrFact]
    public async Task TheSamePictureIsReadOnce()
    {
        using var folder = new TempFolder();
        string copy = Path.Combine(folder.Path, "same.png");
        File.Copy(melody.Picture!, copy);
        await Tools(folder).ScoreRead(melody.Picture!, default);
        var again = await Tools(folder).ScoreRead(copy, default);
        Assert.True(again.Cached);
        Assert.Equal(copy, again.Image);
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MuseScoreAloneCollection
{
    // Alone: the tests count the temp folders and MuseScore processes a call leaves.
    public const string Name = "MuseScore runs alone";
}

/// <summary>What score_deck_create says about its slides is what MuseScore drew, and a call leaves no temp folder or
/// MuseScore process behind, whether it made a deck, refused or MuseScore failed. Skipped without MuseScore.</summary>
[Collection(MuseScoreAloneCollection.Name)]
public class ScoreDeckDrawnTests
{
    /// <summary>The staves drawn on a slide picture: rows of dark pixels across more than half its width, five to a staff.</summary>
    internal static int Systems(string png)
    {
        var frame = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(png))), PixelFormats.Bgra32, null, 0);
        int width = frame.PixelWidth, height = frame.PixelHeight;
        var pixels = new byte[width * height * 4];
        frame.CopyPixels(pixels, width * 4, 0);
        int lines = 0;
        bool previous = false;
        for (int y = 0; y < height; y++)
        {
            int dark = 0;
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                if (pixels[i + 3] > 128 && pixels[i] + pixels[i + 1] + pixels[i + 2] < 3 * 128) dark++;
            }
            bool line = dark > width / 2;
            if (line && !previous) lines++;
            previous = line;
        }
        return lines / 5;
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct BasicInformation
    {
        public IntPtr ExitStatus, PebBaseAddress, AffinityMask, BasePriority, UniqueProcessId, InheritedFromUniqueProcessId;
    }

    [System.Runtime.InteropServices.DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int informationClass, ref BasicInformation information, int length, out int returned);

    /// <summary>The MuseScore processes this test process started that are still running (other programs on this PC, other
    /// test runs included, may run MuseScore too: they are not counted).</summary>
    private static List<int> OurMuseScores() => System.Diagnostics.Process.GetProcessesByName("MuseScore4").Where(p =>
    {
        try
        {
            var information = new BasicInformation();
            return NtQueryInformationProcess(p.Handle, 0, ref information, System.Runtime.InteropServices.Marshal.SizeOf(information), out _) == 0
                && information.InheritedFromUniqueProcessId == Environment.ProcessId;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
    }).Select(p => p.Id).ToList();

    private static async Task<ScoreDeckResult> Create(DataRoot root, string xml, ScoreTools? tools = null)
    {
        var answer = await (tools ?? new ScoreTools(root, Scores.Jobs(root))).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx", look: ScoreLook.PlainName); // staves counted by their dark rows
        return JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;
    }

    // The two-verse hymn of four tall lines: two lines a slide fit up to 23 points; at 24 MuseScore puts the second line of
    // one slide on a page of its own (from 25 of every slide): that slide, and only it, then holds one line, named in a warning.
    [MuseScoreTheory]
    [InlineData(17, true)]
    [InlineData(23, true)]
    [InlineData(24, false)]
    [InlineData(30, false)]
    public async Task TheSlidesTheAnswerNamesAreTheSlidesMuseScoreDrew(int size, bool twoLinesEverywhere)
    {
        using var folder = new TempFolder();
        string xml = folder.File("hymn.musicxml", Scores.Words(ScoreLyricsTests.Hymn(), "아버지 사랑이/ 우리를 덮으니/ 그 은혜 크도다/ 영원히 찬양해//", 2));
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        folder.File(@"root\Admin\Mcp\service-prep.json", $$"""{ "scoreLyricSize": {{size}} }""");
        var deck = await Create(root, xml);

        int slides = deck.Lines.Count;
        Assert.Equal(slides, deck.Slides.Count);
        Assert.Equal(Enumerable.Range(1, slides), deck.Lines.Select(l => l.Slide));
        if (twoLinesEverywhere)
        {
            Assert.Equal(4, slides);
            Assert.All(deck.Lines, l => Assert.Equal(2, l.Lines.Count));
        }
        else
            // A slide of one line is named, unless it is the last of its verse (an odd count of lines).
            foreach (var single in deck.Lines.Where(l => l.Lines.Count == 1 && deck.Lines.Any(n => n.Slide == l.Slide + 1 && n.Verse == l.Verse)))
                Assert.Contains(deck.Warnings, w => w.Contains($"slide {single.Slide} holds one line") && w.Contains(single.Lines[0].Text));
        // Each slide shows as many staves as the answer gives it lines, and verse 2 starts where the answer says.
        Assert.Equal(deck.Lines.Select(l => l.Lines.Count), deck.Slides.Select(Systems));
        int verse2 = deck.Lines.First(l => l.Verse == 2).Slide;
        Assert.Equal([new VerseSlide(1, 1), new VerseSlide(2, verse2)], deck.Verses);
        Assert.StartsWith("아버지", deck.Lines[verse2 - 1].Lines[0].Text);
        Assert.DoesNotContain(deck.Warnings, w => w.Contains("one line a slide"));
        var kept = JsonDocument.Parse(File.ReadAllText(Path.Combine(deck.Folder, "deck.json"))).RootElement;
        Assert.Equal(slides, kept.GetProperty("slides").GetInt32());
        Assert.Equal(deck.Verses.Select(v => v.Slide), kept.GetProperty("verses").EnumerateArray().Select(v => v.GetProperty("slide").GetInt32()));
    }

    [MuseScoreFact]
    public async Task ACallLeavesNoTempFolderOrMuseScoreBehindWhetherItMadeADeckRefusedOrMuseScoreFailed()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        string work = Directory.CreateDirectory(Path.Combine(folder.Path, "work")).FullName;
        void NothingLeft()
        {
            Assert.Empty(Directory.GetFileSystemEntries(work));
            Assert.Empty(OurMuseScores());
        }

        // A deck, from the bytes read when the call began: the file changed while MuseScore was looked for is not what is kept.
        string xml = folder.File("melody.musicxml", Scores.Xml("4/4", ScoreToolsTests.Melody));
        byte[] read = File.ReadAllBytes(xml);
        var tools = new ScoreTools(root, Scores.Jobs(root)) { WorkFolder = work, FindMuseScore = () =>
        {
            File.AppendAllText(xml, "<!-- changed -->");
            return Axicultus.ScoreEditor.MuseScoreEngine.Find();
        } };
        var deck = await Create(root, xml, tools);
        Assert.Equal(read, File.ReadAllBytes(deck.MusicXml));
        Assert.Equal(ScoreCheck.Sha(read), JsonDocument.Parse(File.ReadAllText(Path.Combine(deck.Folder, "deck.json"))).RootElement.GetProperty("sourceSha256").GetString());
        Assert.Equal((ScoreDeck.OrderFromMarks, null), (deck.OrderFrom, deck.NeverSung));
        NothingLeft();

        // An order given by the caller, leaving bars out: the answer and deck.json say so and name them.
        var ordered = JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)(await new ScoreTools(root, Scores.Jobs(root)) { WorkFolder = work }
            .ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx", order: [new OrderPass("1-4"), new OrderPass("7-8")])).Content[0]).Text, ReadTools.Json)!;
        Assert.Equal((ScoreDeck.OrderFromCaller, "bars 5-6"), (ordered.OrderFrom, ordered.NeverSung));
        var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(ordered.Folder, "deck.json"))).RootElement;
        Assert.Equal((ScoreDeck.OrderFromCaller, "bars 5-6"), (manifest.GetProperty("orderFrom").GetString(), manifest.GetProperty("neverSung").GetString()));
        NothingLeft();

        // Refused after drawing: one word over sixteen bars has nowhere to break, and MuseScore breaks it.
        string word = folder.File("word.musicxml", Scores.Words(Scores.Xml("4/4", Enumerable.Repeat("C4:q D4:q E4:q F4:q", 16).ToArray()),
            string.Concat(Enumerable.Repeat("가나다라", 16))));
        var refused = await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => Create(root, word, new ScoreTools(root, Scores.Jobs(root)) { WorkFolder = work }));
        Assert.Contains("Nothing was made", refused.Message);
        Assert.Contains("scoreLyricSize", refused.Message);
        Assert.Equal(2, Directory.GetDirectories(ScoreDeck.ScoresFolder(root)).Length);
        NothingLeft();

        // MuseScore fails (a program that exits with an error in its place).
        var failing = new ScoreTools(root, Scores.Jobs(root)) { WorkFolder = work, FindMuseScore =() => new Axicultus.ScoreEditor.MuseScoreEngine(Path.Combine(Environment.SystemDirectory, "where.exe")) };
        await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() => Create(root, xml, failing));
        Assert.Equal(2, Directory.GetDirectories(ScoreDeck.ScoresFolder(root)).Length);
        NothingLeft();
        var log = File.ReadAllLines(Path.Combine(root.Path, "Admin", "Mcp", "log", $"{DateTime.Now:yyyy-MM-dd}.log")).Select(l => l.Split('\t')[4]).ToList();
        Assert.Equal(["ok", "ok", "refused: McpException", "refused: InvalidDataException"], log);
    }

    // A failure after the deck's folder was made (here a file name longer than the file system allows, met only when the
    // pptx is copied in) removes that folder before the error goes out: the scores folder is as before, an earlier deck
    // untouched, and the error is the file system's.
    [MuseScoreFact]
    public async Task ADeckThatFailsWhileItIsKeptLeavesNoFolderBehind()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        string work = Directory.CreateDirectory(Path.Combine(folder.Path, "work")).FullName;
        string earlier = Directory.CreateDirectory(Path.Combine(ScoreDeck.ScoresFolder(root), "20261215-093000-abcdef")).FullName;
        File.WriteAllText(Path.Combine(earlier, "deck.json"), """{ "id": "20261215-093000-abcdef" }""");
        string xml = folder.File("melody.musicxml", Scores.Xml("4/4", ScoreToolsTests.Melody));
        string name = new string('가', 300) + ".pptx";

        var failed = await Assert.ThrowsAsync<ModelContextProtocol.McpException>(() =>
            new ScoreTools(root, Scores.Jobs(root)) { WorkFolder = work }.ScoreDeckCreate(xml, name));
        Assert.DoesNotContain("Nothing was made", failed.Message);
        Assert.Equal([earlier], Directory.GetFileSystemEntries(ScoreDeck.ScoresFolder(root)));
        Assert.Equal([Path.Combine(earlier, "deck.json")], Directory.GetFileSystemEntries(earlier));
        Assert.Empty(Directory.GetFileSystemEntries(work));
        Assert.Empty(OurMuseScores());
    }

    // A verse pass with nothing to draw (a caller's pass over an empty pickup bar) has no slide; the verses after it keep
    // their own numbers in the answer and in deck.json.
    [MuseScoreFact]
    public async Task AVersePassWithNothingToDrawDoesNotShiftTheVerseNumbers()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        string xml = folder.File("melody.musicxml", Scores.Xml("4/4", ["*", .. ScoreToolsTests.Melody.Take(2)]));
        var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx",
            order: [new OrderPass("1-3"), new OrderPass("1-1"), new OrderPass("1-3")]);
        var deck = JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;
        Assert.Equal(2, deck.Slides.Count);
        Assert.Equal([new VerseSlide(1, 1), new VerseSlide(3, 2)], deck.Verses);
        Assert.Equal([1, 3], deck.Lines.Select(l => l.Verse));
        Assert.Contains(deck.Warnings, w => w.Contains("Verse pass 2") && w.Contains("nothing to draw"));
        var kept = JsonDocument.Parse(File.ReadAllText(Path.Combine(deck.Folder, "deck.json"))).RootElement.GetProperty("verses").EnumerateArray()
            .Select(v => new VerseSlide(v.GetProperty("verse").GetInt32(), v.GetProperty("slide").GetInt32()));
        Assert.Equal(deck.Verses, kept);
    }
}

/// <summary>Decks drawn by MuseScore; skipped without it.</summary>
public class ScoreDeckEngineTests
{
    [MuseScoreFact]
    public async Task EveryCallMakesANewIdAndNothingIsOverwritten()
    {
        using var folder = new TempFolder();
        string xml = folder.File("melody.musicxml", Scores.Xml("4/4", ScoreToolsTests.Melody));
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        var tools = new ScoreTools(root, Scores.Jobs(root));
        var first = await tools.ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx");
        var deck = JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)first.Content[0]).Text, ReadTools.Json)!;
        var before = Directory.GetFiles(deck.Folder).ToDictionary(f => f, f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
        var second = JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)(await tools.ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx")).Content[0]).Text, ReadTools.Json)!;

        Assert.NotEqual(deck.Id, second.Id);
        Assert.Equal(before, Directory.GetFiles(deck.Folder).ToDictionary(f => f, f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f)))));
        Assert.Equal(2, Directory.GetDirectories(ScoreDeck.ScoresFolder(root)).Length);
        Assert.Equal(Path.Combine(ScoreDeck.ScoresFolder(root), deck.Id), deck.Folder);
        Assert.True(File.Exists(deck.Pptx));
        Assert.Equal(8, deck.Measures);
        Assert.Equal([4, 3, 2, 3, 3, 2, 4, 1], deck.NotesPerMeasure);
        Assert.Equal(deck.Slides.Count, first.Content.OfType<ImageContentBlock>().Count());
        // Only Admin\Mcp\scores and the log were made in the data root.
        Assert.Equal([Path.Combine(root.Path, "Admin")], Directory.GetFileSystemEntries(root.Path));
        Assert.Equal(["log", "scores"], Directory.GetFileSystemEntries(Path.Combine(root.Path, "Admin", "Mcp")).Select(Path.GetFileName).Order());
        // Without a background folder the slides are plain white, as the template's master has it.
        Assert.Null(deck.Background);
        Assert.StartsWith("no background found", deck.BackgroundNote);
        Assert.Contains("<p:bgRef", Part(deck.Pptx, "ppt/slideMasters/slideMaster1.xml"));
    }

    private static string Part(string pptx, string name)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(pptx);
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    [MuseScoreFact]
    public async Task ARepeatedScoreIsDrawnUnfoldedAndTransparentOverItsBackground()
    {
        using var folder = new TempFolder();
        string xml = folder.File("melody.musicxml", Scores.Mark(Scores.Xml("4/4", ScoreToolsTests.Melody), 4, Scores.BackwardRepeat(), atEnd: true));
        var root = new DataRoot(Directory.CreateDirectory(Path.Combine(folder.Path, "root")).FullName);
        File.WriteAllBytes(folder.File(@"root\Admin\Mcp\backgrounds\bg-01.png"), ScoreDeckStoreTests.Png(64, 48, 90));
        var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckCreate(xml, "시험 곡 (C) 콘티.pptx");
        var deck = JsonSerializer.Deserialize<ScoreDeckResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;

        Assert.Equal(8, deck.FoldedMeasures);
        Assert.Equal(12, deck.Measures);
        Assert.Equal(["1", "2", "3", "4", "1", "2", "3", "4", "5", "6", "7", "8"], deck.FoldedBars);
        Assert.Equal([new OrderPass("1-4"), new OrderPass("1-8")], deck.Order);
        string unfolded = File.ReadAllText(deck.UnfoldedMusicXml);
        Assert.DoesNotContain("<repeat", unfolded);
        Assert.Equal(12, System.Xml.Linq.XDocument.Parse(unfolded).Descendants("measure").Count());
        Assert.Contains("<repeat", File.ReadAllText(deck.MusicXml));

        Assert.EndsWith("bg-01.png", deck.Background);
        string master = Part(deck.Pptx, "ppt/slideMasters/slideMaster1.xml");
        Assert.Contains("<a:blip r:embed=\"rIdAxicultusBackground\"", master);
        Assert.DoesNotContain("<p:bgRef", master);
        Assert.Equal(0, ScoreDeckStoreTests.Pixel(File.ReadAllBytes(deck.Slides[0]), 2, 2)[3]);
        // Washed 50% toward white by default: 90 + (255 - 90) / 2, in the preview, the pptx and the deck's copy alike.
        Assert.Equal(50, deck.BackgroundWash);
        var washed = new byte[] { 173, 173, 173, 255 };
        Assert.Equal(washed, ScoreDeckStoreTests.Pixel(((ImageContentBlock)answer.Content[1]).DecodedData.ToArray(), 2, 2));
        using (var zip = System.IO.Compression.ZipFile.OpenRead(deck.Pptx))
        using (var media = new MemoryStream())
        {
            zip.GetEntry("ppt/media/axicultus-background.png")!.Open().CopyTo(media);
            Assert.Equal(washed, ScoreDeckStoreTests.Pixel(media.ToArray(), 2, 2));
        }
        Assert.Equal(washed, ScoreDeckStoreTests.Pixel(File.ReadAllBytes(Path.Combine(deck.Folder, "background.png")), 2, 2));
        Assert.Equal(50, JsonDocument.Parse(File.ReadAllText(Path.Combine(deck.Folder, "deck.json"))).RootElement.GetProperty("backgroundWash").GetInt32());
        Assert.Equal(new byte[] { 90, 90, 90, 255 }, ScoreDeckStoreTests.Pixel(File.ReadAllBytes(folder.File(@"root\Admin\Mcp\backgrounds\bg-01.png")), 2, 2));
    }

    [Fact]
    public void APictureForTheAnswerIsAtMost1568PixelsLong()
    {
        // The size of a slide MuseScore draws at 144 dpi.
        var slide = BitmapSource.Create(2267, 1275, 96, 96, PixelFormats.Gray8, null, new byte[2267 * 1275], 2267);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(slide));
        using var png = new MemoryStream();
        encoder.Save(png);
        var preview = BitmapFrame.Create(new MemoryStream(ScoreDeck.Preview(png.ToArray())));
        Assert.Equal((1568, 882), (preview.PixelWidth, preview.PixelHeight));
    }
}
