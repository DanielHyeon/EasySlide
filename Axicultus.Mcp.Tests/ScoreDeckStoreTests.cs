using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>score_deck_get, the background folder and the homr time limit: no engine needed.</summary>
public class ScoreDeckStoreTests
{
    internal static byte[] Png(int width, int height, byte gray, byte alpha = 255)
    {
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (gray, gray, gray, alpha);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    internal static byte[] Pixel(byte[] png, int x, int y)
    {
        var frame = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(png)), PixelFormats.Bgra32, null, 0);
        var pixel = new byte[4];
        frame.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return pixel;
    }

    private const string Id = "20261215-093000-abcdef";

    private static DataRoot Deck(TempFolder folder, int slides)
    {
        var root = new DataRoot(folder.Path);
        string deck = Path.Combine(ScoreDeck.ScoresFolder(root), Id);
        Directory.CreateDirectory(deck);
        File.WriteAllText(Path.Combine(deck, "deck.json"), $$"""{ "id": "{{Id}}", "slides": {{slides}} }""");
        for (int i = 1; i <= slides; i++) File.WriteAllBytes(Path.Combine(deck, $"slide-{i}.png"), Png(40, 20, (byte)i, (byte)(i * 20)));
        return root;
    }

    // Review of package 3: the note's example ("9-16") was refused for a deck of 9 to 15 slides. The example is what the
    // next call can ask for, and that call works; an empty list is the same as none (the first eight and the note).
    [Theory]
    [InlineData(9, "\"9\"")]
    [InlineData(10, "\"9-10\"")]
    [InlineData(20, "\"9-16\"")]
    public async Task TheNotesExampleIsTheNextSlidesTheDeckHas(int slides, string example)
    {
        using var folder = new TempFolder();
        var root = Deck(folder, slides);
        var (view, _) = ScoreDeck.Get(root, Id, null);
        Assert.Contains($"e.g. {example}", view.PicturesNote);
        var tools = new ScoreTools(root, Scores.Jobs(root));
        var next = System.Text.Json.JsonDocument.Parse(example).RootElement.Clone();
        var answer = await tools.ScoreDeckGet(Id, next);
        Assert.Equal(Math.Min(8, slides - 8), answer.Content.OfType<ModelContextProtocol.Protocol.ImageContentBlock>().Count());
        var empty = await tools.ScoreDeckGet(Id, System.Text.Json.JsonDocument.Parse("[]").RootElement.Clone());
        Assert.Equal(8, empty.Content.OfType<ModelContextProtocol.Protocol.ImageContentBlock>().Count());
    }

    [Fact]
    public void AStoredDeckGivesItsManifestAndTheSlidesAsked()
    {
        using var folder = new TempFolder();
        var root = Deck(folder, 10);
        var (view, pictures) = ScoreDeck.Get(root, Id, null);
        Assert.Equal(10, view.SlideCount);
        Assert.Equal(Enumerable.Range(1, 8), view.Pictures);
        Assert.Equal(8, pictures.Count);
        Assert.Contains("score_deck_get", view.PicturesNote);
        Assert.Equal(Id, view.Manifest.GetProperty("id").GetString());
        var (more, rest) = ScoreDeck.Get(root, Id, [9, 10]);
        Assert.Equal([9, 10], more.Pictures);
        Assert.Equal(2, rest.Count);
        Assert.Null(more.PicturesNote);
        // The pictures are the slides as they look: over white when the deck has no background.
        Assert.Equal(255, Pixel(rest[0], 0, 0)[3]);
    }

    // score_deck_get answers through PictureAnswer, as pptx_render does: eight pictures, long edge at most 1568, a note.
    [Fact]
    public async Task ScoreDeckGetShowsEightPicturesAtMost1568LongWithANote()
    {
        using var folder = new TempFolder();
        var root = Deck(folder, 10);
        byte[] big = Png(2000, 1000, 0, 255);
        for (int i = 1; i <= 10; i++) File.WriteAllBytes(Path.Combine(ScoreDeck.ScoresFolder(root), Id, $"slide-{i}.png"), big);
        var answer = await new ScoreTools(root, Scores.Jobs(root)).ScoreDeckGet(Id);
        var images = answer.Content.OfType<ModelContextProtocol.Protocol.ImageContentBlock>().ToList();
        Assert.Equal(8, images.Count);
        Assert.All(images, i => Assert.Equal((1568, 784), (BitmapFrame.Create(new MemoryStream(i.DecodedData.ToArray())).PixelWidth, BitmapFrame.Create(new MemoryStream(i.DecodedData.ToArray())).PixelHeight)));
        string text = ((ModelContextProtocol.Protocol.TextContentBlock)answer.Content[0]).Text;
        Assert.Contains("10 pictures were made; this answer shows the first 8. Call score_deck_get with id", text);
    }

    [Theory]
    [InlineData(@"..\..\x", null)]
    [InlineData("20261215-093000-000000", null)]
    [InlineData(Id, new[] { 11 })]
    [InlineData(Id, new[] { 0 })]
    [InlineData(Id, new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 })]
    public void AWrongIdOrSlideIsRefused(string id, int[]? slides)
    {
        using var folder = new TempFolder();
        Assert.Throws<McpException>(() => ScoreDeck.Get(Deck(folder, 10), id, slides));
    }

    private static DataRoot Backgrounds(TempFolder folder, params string[] names)
    {
        var root = new DataRoot(folder.Path);
        foreach (string name in names) File.WriteAllBytes(folder.File(Path.Combine("Admin", "Mcp", "backgrounds", name)), Png(16, 12, 200));
        return root;
    }

    [Fact]
    public void TheRandomSourceChoosesOnePictureOfTheFolder()
    {
        using var folder = new TempFolder();
        var root = Backgrounds(folder, "c.jpg", "a.png", "b.jpeg");
        var warnings = new List<string>();
        var chosen = ScoreBackground.Choose(root, null, n => 1, warnings);
        Assert.Equal(Path.Combine(ScoreBackground.Folder(root), "b.jpeg"), chosen.Picture);
        Assert.Empty(warnings);
        Assert.Equal(Path.Combine(ScoreBackground.Folder(root), "c.jpg"), ScoreBackground.Choose(root, "c.jpg", _ => throw new InvalidOperationException(), warnings).Picture);
        Assert.Throws<McpException>(() => ScoreBackground.Choose(root, @"..\c.jpg", n => 0, warnings));
        Assert.Throws<McpException>(() => ScoreBackground.Choose(root, "d.png", n => 0, warnings));
    }

    [Fact]
    public void TheRealRandomSourceUsesMoreThanOnePicture()
    {
        using var folder = new TempFolder();
        var root = Backgrounds(folder, "a.png", "b.png", "c.png");
        var used = Enumerable.Range(0, 40).Select(_ => ScoreBackground.Choose(root, null, Random.Shared.Next, []).Picture).Distinct().Count();
        Assert.True(used > 1);
    }

    [Fact]
    public void NoFolderOrNoPictureIsPlainWhiteWithANote()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(folder.Path);
        var none = ScoreBackground.Choose(root, null, n => 0, []);
        Assert.Null(none.Picture);
        Assert.StartsWith("no background found", none.Note);
        Directory.CreateDirectory(ScoreBackground.Folder(root));
        Assert.StartsWith("no background found", ScoreBackground.Choose(root, null, n => 0, []).Note);
    }

    [Fact]
    public void AnUnreadablePictureIsSkippedWithAWarning()
    {
        using var folder = new TempFolder();
        var root = Backgrounds(folder, "b.png");
        folder.File(Path.Combine("Admin", "Mcp", "backgrounds", "a.png"), "not a picture");
        var warnings = new List<string>();
        var chosen = ScoreBackground.Choose(root, null, n => 0, warnings);
        Assert.EndsWith("b.png", chosen.Picture);
        Assert.Contains(warnings, w => w.Contains("a.png") && w.Contains("cannot be read"));
    }

    [Fact]
    public void TheBackgroundFolderComesFromTheSettingsFile()
    {
        using var folder = new TempFolder();
        var root = new DataRoot(folder.Path);
        folder.File(@"Admin\Mcp\service-prep.json", """{ "scoreBackgroundFolder": "D:\\pictures\\backgrounds" }""");
        Assert.Equal(@"D:\pictures\backgrounds", ScoreBackground.Folder(root));
    }

    [Fact]
    public void WhiteBecomesTransparentAndThePreviewShowsTheBackground()
    {
        using var folder = new TempFolder();
        string page = folder.File("page.png");
        File.WriteAllBytes(page, Png(20, 10, 255));
        ScoreBackground.MakeTransparent(page);
        Assert.Equal(0, Pixel(File.ReadAllBytes(page), 3, 3)[3]);
        var background = new ScoreBackground("bg.png", Png(8, 8, 100), "");
        Assert.Equal(new byte[] { 100, 100, 100, 255 }, Pixel(ScoreDeck.Preview(File.ReadAllBytes(page), background), 3, 3));
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(ScoreDeck.Preview(File.ReadAllBytes(page)), 3, 3));
        // A background with see-through parts lies on white, not on black.
        var seeThrough = new ScoreBackground("bg.png", Png(8, 8, 0, 0), "");
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(ScoreDeck.Preview(File.ReadAllBytes(page), seeThrough), 3, 3));
    }

    private static double MeanLuminance(byte[] png)
    {
        var frame = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(png)), PixelFormats.Bgra32, null, 0);
        var pixels = new byte[frame.PixelWidth * frame.PixelHeight * 4];
        frame.CopyPixels(pixels, frame.PixelWidth * 4, 0);
        return pixels.Chunk(4).Average(p => 0.0722 * p[0] + 0.7152 * p[1] + 0.2126 * p[2]);
    }

    [Fact]
    public void TheDefaultWashMakesTheBackgroundLighterWithoutChangingThePoolFile()
    {
        using var folder = new TempFolder();
        var root = Backgrounds(folder, "a.png");
        string pool = Path.Combine(ScoreBackground.Folder(root), "a.png");
        byte[] before = File.ReadAllBytes(pool);
        int wash = ScoreBackground.WashSetting(root);
        Assert.Equal(ScoreBackground.DefaultWash, wash);
        var source = ScoreBackground.Choose(root, null, n => 0, []);
        var washed = source.Washed(wash);
        Assert.True(MeanLuminance(washed.Bytes!) > MeanLuminance(source.Bytes!));
        Assert.Equal(new byte[] { 228, 228, 228, 255 }, Pixel(washed.Bytes!, 3, 3)); // 200 + (255 - 200) / 2, rounded
        Assert.Equal(50, washed.Wash);
        Assert.Contains("washed 50% toward white", washed.Note);
        Assert.Equal(before, File.ReadAllBytes(pool));
        // 0 keeps the picture's own bytes; 100 is white.
        Assert.Same(source.Bytes, source.Washed(0).Bytes);
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, Pixel(source.Washed(100).Bytes!, 3, 3));
    }

    [Theory]
    [InlineData("0", 0)]
    [InlineData("100", 100)]
    [InlineData("\"30\"", 30)]
    public void TheWashComesFromTheSettingsFile(string value, int expected)
    {
        using var folder = new TempFolder();
        folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreBackgroundWash": {{value}} }""");
        Assert.Equal(expected, ScoreBackground.WashSetting(new DataRoot(folder.Path)));
    }

    [Theory]
    [InlineData("101")]
    [InlineData("-1")]
    [InlineData("50.5")]
    [InlineData("\"half\"")]
    [InlineData("true")]
    public void AWashThatIsNotAWholeNumberFrom0To100IsRefused(string value)
    {
        using var folder = new TempFolder();
        folder.File(@"Admin\Mcp\service-prep.json", $$"""{ "scoreBackgroundWash": {{value}} }""");
        var error = Assert.Throws<McpException>(() => ScoreBackground.WashSetting(new DataRoot(folder.Path)));
        Assert.Contains("scoreBackgroundWash", error.Message);
        Assert.Contains("whole number from 0 to 100", error.Message);
    }

    /// <summary>An engine folder homr's check accepts, with a copy of cmd.exe as python.exe (a stand-in run with arguments
    /// the test gives).</summary>
    internal static string StandInEngine(TempFolder folder)
    {
        string engine = Path.Combine(folder.Path, "engine");
        string python = Path.Combine(engine, "python", "python.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(python)!);
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), python);
        foreach (string file in HomrReader.Models.Append(@"homr\main.py")) folder.File(Path.Combine("engine", "python", "Lib", "site-packages", file), "");
        return engine;
    }

    // homr finished but wrote a MusicXML that is not a score: no independent reading, with the reason, not an error.
    [Theory]
    [InlineData("<score-partwise><part-list/><part id=\"P1\"/></score-partwise>", "has no measures")]
    [InlineData("<score-partwise><part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions></attributes><note><pitch><step>C</step><octave>4</octave></pitch><voice>1</voice></note></measure></part></score-partwise>", "duration")]
    [InlineData("<score-partwise><part id=\"P1\"><measure", "")]
    public async Task AMalformedReadingIsNoIndependentReading(string written, string reason)
    {
        using var folder = new TempFolder();
        string engine = StandInEngine(folder);
        string output = folder.File("homr-output.musicxml", written);
        string png = folder.File("score.png", "a picture " + Guid.NewGuid());
        var reading = await HomrReader.ReadAsync(png, engine, default, TimeSpan.FromSeconds(30),
            image => ["/c", "copy", "/y", output, Path.ChangeExtension(image, ".musicxml")]);
        Assert.StartsWith("homr wrote a MusicXML that cannot be read: ", reading.Problem);
        Assert.Contains(reason, reading.Problem);
        Assert.Empty(reading.Measures);
        Assert.Equal(ScoreCompare.NoReading, ScoreCompare.Compare("agent.musicxml", Scores.Parse(Scores.Xml("4/4", "C4:w")), reading).Status);
    }

    // A stand-in for python.exe (a copy of cmd.exe) that starts a child (a copy of ping.exe) and never finishes in time.
    [Fact]
    public async Task HomrThatDoesNotFinishIsStoppedWithItsProcessTreeAndItsTempFolder()
    {
        using var folder = new TempFolder();
        string engine = Path.Combine(folder.Path, "engine");
        string python = Path.Combine(engine, "python", "python.exe"), wait = Path.Combine(engine, "python", "wait.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(python)!);
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), python);
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), wait);
        foreach (string file in HomrReader.Models.Append(@"homr\main.py")) folder.File(Path.Combine("engine", "python", "Lib", "site-packages", file), "");
        string png = folder.File("score.png", "a picture " + Guid.NewGuid());
        string? copy = null;
        var reading = await HomrReader.ReadAsync(png, engine, default, TimeSpan.FromSeconds(2), image =>
        {
            copy = image;
            return ["/c", python, "/c", wait, "-n", "120", "127.0.0.1"];
        });
        Assert.StartsWith("homr did not finish within 2 seconds; it was stopped.", reading.Problem);
        Assert.False(Directory.Exists(Path.GetDirectoryName(copy!)));
        bool Running() => Process.GetProcessesByName("python").Concat(Process.GetProcessesByName("wait")).Any(p =>
        {
            try { return p.MainModule?.FileName.StartsWith(engine, StringComparison.OrdinalIgnoreCase) == true; }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
        });
        for (int i = 0; i < 50 && Running(); i++) await Task.Delay(100);
        Assert.False(Running());
    }
}

/// <summary>homr's reader when its temp folder cannot be made (TMP set to a path under a file): it runs alone.</summary>
[Collection(ProcessEnvironmentCollection.Name)]
public class HomrReaderTempFolderTests
{
    [Fact]
    public async Task WhenItsTempFolderCannotBeMadeTheNextReadingIsNotLockedOut()
    {
        using var folder = new TempFolder();
        string engine = ScoreDeckStoreTests.StandInEngine(folder);
        string png = folder.File("score.png", "a picture " + Guid.NewGuid());
        string notAFolder = folder.File("not-a-folder.txt", "x");
        string? tmp = Environment.GetEnvironmentVariable("TMP");
        Environment.SetEnvironmentVariable("TMP", Path.Combine(notAFolder, "temp"));
        try
        {
            await Assert.ThrowsAnyAsync<IOException>(() => HomrReader.ReadAsync(png, engine, default));
            // The second call fails the same way at once; it does not wait for the first one's turn for ever.
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await Assert.ThrowsAnyAsync<IOException>(() => HomrReader.ReadAsync(png, engine, limit.Token));
        }
        finally { Environment.SetEnvironmentVariable("TMP", tmp); }
    }
}
