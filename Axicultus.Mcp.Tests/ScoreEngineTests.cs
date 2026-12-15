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
