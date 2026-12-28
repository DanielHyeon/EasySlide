using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Media.Imaging;
using Axicultus.Module;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>Tests that start PowerPoint run one at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PowerPointCollection
{
    public const string Name = "PowerPoint";
}

/// <summary>A test that drives PowerPoint on copies of this PC's real sermon deck; skipped where PowerPoint or the deck is
/// missing, and while a PowerPoint the test did not start or one of the apps runs (they are never touched).</summary>
public sealed class PowerPointFactAttribute : FactAttribute
{
    public PowerPointFactAttribute()
    {
        if (Type.GetTypeFromProgID("PowerPoint.Application") is null) Skip = "PowerPoint is not installed.";
        else if (!File.Exists(PowerPointTests.RealSermon)) Skip = "The real sermon deck is not on this PC: " + PowerPointTests.RealSermon;
        else if (PowerPointHost.Pids().Length > 0) Skip = "A PowerPoint runs that these tests did not start; it is not touched.";
        else if (PowerPointHost.AppRunning()) Skip = "Axicultuss, Axicultus or Easislides runs; its PowerPoint is not touched.";
    }

    /// <summary>Another deck of <see cref="Real.SundayDecks"/> the test needs (file name); skipped where it is not.</summary>
    public string? NeedsSundayDeck
    {
        get;
        set
        {
            field = value;
            if (Skip is null && value is not null && !File.Exists(Path.Combine(Real.SundayDecks, value))) Skip = "The real deck is not on this PC: " + Path.Combine(Real.SundayDecks, value);
        }
    }
}

[Collection(PowerPointCollection.Name)]
public class PowerPointTests
{
    // A kept copy of the sermon deck of 2026-11-22 (19 slides), outside the repo: the real one changes every week.
    public static readonly string RealSermon = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        @"AxicultusMcpTests\sermon-19-slides.pptx");
    internal const uint VerseBox = 34819; // "TextBox 2" of the verse slides, shrink on overflow (slide 17 stores 85000/20000)
    internal const uint TitleTag = 5;     // "TextBox 4" of slide 9, resize shape to fit text

    private static readonly string[] ShortVerse = ["■ 1절", "짧은 구절입니다"];
    internal static readonly string[] LongVerse = ["■ 16-24절", "항상 기뻐하라 쉬지 말고 기도하라 범사에 감사하라 이것이 그리스도 예수 안에서 너희를 향하신 하나님의 뜻이니라 " +
        "성령을 소멸하지 말며 예언을 멸시하지 말고 범사에 헤아려 좋은 것을 취하고 악은 어떤 모양이라도 버리라 평강의 하나님이 친히 너희를 온전히 거룩하게 하시고 " +
        "또 너희의 온 영과 혼과 몸이 우리 주 예수 그리스도께서 강림하실 때에 흠 없게 보전되기를 원하노라"];

    private static PptxOperation SetText(int slide, uint shape, params string[] paragraphs) =>
        new("set_text", slide, shape, paragraphs.Select(p => JsonSerializer.SerializeToElement(p)).ToArray());

    private static (WriteRoot Root, PowerPointHost Host, string Deck) Sermon(string source = "")
    {
        if (PowerPointHost.Pids().Length > 0) throw new Xunit.Sdk.XunitException("A PowerPoint that this test did not start is running; it is not touched.");
        var root = new WriteRoot();
        // The server's path: the helper on a private desktop (Control below runs in the test's own host).
        var host = new PowerPointHost(() => OnAirMark.Exists(root.MarkName), privateDesktop: () => true, onAirMark: root.MarkName);
        root.Refit = new PowerPointRefit(host);
        string deck = root.Folder.File(@"주일예배\설교-주일오전.pptx");
        File.Copy(source.Length > 0 ? source : RealSermon, deck);
        root.Recipe(deck);
        return (root, host, deck);
    }

    private static void NothingLeft(PowerPointHost host)
    {
        Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)), "PowerPoint did not end");
        var left = PowerPointHost.Pids();
        Assert.True(left.Length == 0, $"PowerPoint left running: [{string.Join(",", left)}]; the last call: {host.LastEnd}");
    }

    // The control: the same text set through PowerPoint's own object model in a presentation with a window, paragraph by
    // paragraph keeping each paragraph mark (as typing would), then saved. Returns what PowerPoint saved.
    internal static ShrinkFit Control(PowerPointHost host, string copy, int slide, uint shapeId, string autofit, string[] texts)
    {
        host.Run((app, session) =>
        {
            dynamic presentation = PowerPointHost.Open(app, session, copy, readOnly: false, withWindow: true);
            dynamic shapes = session.Hold(session.Hold(session.Hold(presentation.Slides).Item(slide)).Shapes);
            dynamic? shape = null;
            for (int i = 1; i <= (int)shapes.Count && shape is null; i++)
            {
                dynamic candidate = session.Hold(shapes.Item(i));
                if ((int)candidate.Id == (int)shapeId) shape = candidate;
            }
            dynamic range = session.Hold(session.Hold(shape!.TextFrame2).TextRange);
            int count = session.Hold(range.Paragraphs).Count;
            if (count > texts.Length)
            {
                session.Hold(range.Paragraphs(texts.Length + 1, count - texts.Length)).Delete();
                dynamic last = session.Hold(range.Characters((int)range.Length, 1));
                if ((string)last.Text == "\r") last.Delete();
                count = texts.Length;
            }
            for (int i = count; i >= 1; i--)
            {
                dynamic paragraph = session.Hold(range.Paragraphs(i));
                string text = ((string)paragraph.Text).TrimEnd('\r', '\v');
                session.Hold(paragraph.Characters(1, text.Length)).Text = texts[i - 1];
            }
            presentation.Save();
            return 0;
        });
        return PowerPointRefit.Read(copy, [new ShrinkTarget(slide, shapeId, autofit)]).Single();
    }

    private static DocumentFormat.OpenXml.Drawing.NormalAutoFit? NormAutofit(string deck, int slide, uint shapeId)
    {
        using var document = DocumentFormat.OpenXml.Packaging.PresentationDocument.Open(deck, false);
        var presentation = document.PresentationPart!;
        var part = (DocumentFormat.OpenXml.Packaging.SlidePart)presentation.GetPartById(presentation.Presentation!.SlideIdList!
            .Elements<DocumentFormat.OpenXml.Presentation.SlideId>().ElementAt(slide - 1).RelationshipId!.Value!);
        return part.Slide!.Descendants<DocumentFormat.OpenXml.Presentation.Shape>()
            .Single(s => s.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id!.Value == shapeId)
            .TextBody!.BodyProperties!.GetFirstChild<DocumentFormat.OpenXml.Drawing.NormalAutoFit>();
    }

    // Spec "긴 구절과 짧은 구절": the 85% box with a short verse is saved without any shrink, as PowerPoint gives it when the
    // same text is typed.
    [PowerPointFact]
    public void AShortVerseInThe85PercentBoxComesOutUnshrunk()
    {
        var (root, host, deck) = Sermon();
        using (root)
        {
            try
            {
                Assert.Equal(85000, NormAutofit(deck, 17, VerseBox)!.FontScale!.Value);
                var result = root.Tools.PptxEdit(deck, [SetText(17, VerseBox, ShortVerse)]);
                Assert.Equal(new ShrinkFit(17, VerseBox, null, null, PowerPoint: PowerPointHost.OnPrivateDesktopPath), Assert.Single(result.Refitted!));
                var fit = NormAutofit(deck, 17, VerseBox)!;
                Assert.Null(fit.FontScale);
                Assert.Null(fit.LineSpaceReduction);
                NothingLeft(host);
                string control = root.Folder.File("control.pptx");
                File.Copy(RealSermon, control);
                Assert.Equal(new ShrinkFit(17, VerseBox, null, null), Control(host, control, 17, VerseBox, "normAutofit", ShortVerse));
            }
            finally { NothingLeft(host); }
        }
    }

    [PowerPointFact]
    public void ALongVerseGetsPowerPointsOwnShrinkTheSameAsTyped()
    {
        var (root, host, deck) = Sermon();
        using (root)
        {
            try
            {
                var result = root.Tools.PptxEdit(deck, [SetText(17, VerseBox, LongVerse)]);
                var fit = Assert.Single(result.Refitted!);
                Assert.True(fit.FontScale is < 100000, $"fontScale {fit.FontScale}");
                Assert.Equal(fit.FontScale, NormAutofit(deck, 17, VerseBox)!.FontScale?.Value);
                Assert.Equal(fit.LineSpaceReduction, NormAutofit(deck, 17, VerseBox)!.LineSpaceReduction?.Value);
                NothingLeft(host);
                string control = root.Folder.File("control.pptx");
                File.Copy(RealSermon, control);
                Assert.Equal(PowerPointHost.OnPrivateDesktopPath, fit.PowerPoint);
                Assert.Equal(fit with { PowerPoint = null }, Control(host, control, 17, VerseBox, "normAutofit", LongVerse));
            }
            finally { NothingLeft(host); }
        }
    }

    [PowerPointFact]
    public void ABoxThatResizesToItsTextGetsTheSizeTypingGives()
    {
        var (root, host, deck) = Sermon();
        using (root)
        {
            try
            {
                string[] text = ["『말씀 제목이 훨씬 길어진 경우의 상자 크기 확인』"];
                var result = root.Tools.PptxEdit(deck, [SetText(9, TitleTag, text)]);
                var fit = Assert.Single(result.Refitted!);
                NothingLeft(host);
                string control = root.Folder.File("control.pptx");
                File.Copy(RealSermon, control);
                var typed = Control(host, control, 9, TitleTag, "spAutoFit", text);
                Assert.Equal(typed with { PowerPoint = PowerPointHost.OnPrivateDesktopPath }, fit);
                Assert.Equal(typed, PowerPointRefit.Read(deck, [new ShrinkTarget(9, TitleTag, "spAutoFit")]).Single());
                Assert.NotEqual(1015663, typed.Box!.Height); // the stored size was for the old text
            }
            finally { NothingLeft(host); }
        }
    }

    private static string[] ChoirCards()
    {
        using var list = JsonDocument.Parse(File.ReadAllBytes(Real.SundayList));
        return list.RootElement.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()!)
            .Where(t => Path.GetFileName(t) is "찬양대-2부.pptx" or "찬양대-3부.pptx").Distinct().Order().ToArray();
    }

    // Task 2.5 (the PowerPoint part): decks changed by every operation open in PowerPoint with the expected slides and text.
    [PowerPointFact]
    [Trait("Category", "RealChurchFiles")]
    public void EditedDecksOpenInPowerPointWithTheExpectedSlides()
    {
        var (root, host, deck) = Sermon();
        using (root)
        {
            try
            {
                var cards = ChoirCards();
                Assert.Equal(2, cards.Length);
                string second = root.Folder.File(@"주일예배\찬양대-2부.pptx"), third = root.Folder.File(@"주일예배\찬양대-3부.pptx");
                File.Copy(cards[0], second);
                File.Copy(cards[1], third);
                root.Recipe(deck, second, third);
                root.Tools.PptxEdit(deck, [
                    new PptxOperation("duplicate_slide", 12, After: 12),
                    SetText(13, VerseBox, "■ 19-20절", "성령을 소멸하지 말며 예언을 멸시하지 말고"),
                    new PptxOperation("delete_slide", 2),
                    new PptxOperation("move_slide", 5, To: 1)]);
                root.Tools.PptxEdit(second, [SetText(1, 7, "너희는 일어나")]);
                root.Tools.PptxEdit(third, [SetText(1, 6, "모든 이름 위에 뛰어난 이름")]);
                NothingLeft(host);

                foreach (var (file, slides, slide, shape, text) in new[]
                {
                    (deck, 19, 12, VerseBox, "■ 19-20절\r성령을 소멸하지 말며 예언을 멸시하지 말고"),
                    (second, 1, 1, 7u, "너희는 일어나"),
                    (third, 1, 1, 6u, "모든 이름 위에 뛰어난 이름"),
                })
                {
                    var (count, read) = host.Run((app, session) =>
                    {
                        dynamic presentation = PowerPointHost.Open(app, session, file, readOnly: true, withWindow: false);
                        dynamic all = session.Hold(presentation.Slides);
                        dynamic shapes = session.Hold(session.Hold(all.Item(slide)).Shapes);
                        string found = "";
                        for (int i = 1; i <= (int)shapes.Count; i++)
                        {
                            dynamic candidate = session.Hold(shapes.Item(i));
                            if ((int)candidate.Id == (int)shape) found = session.Hold(session.Hold(candidate.TextFrame2).TextRange).Text;
                        }
                        return ((int)all.Count, found);
                    });
                    Assert.Equal(slides, count);
                    Assert.Equal(text, read);
                }
            }
            finally { NothingLeft(host); }
        }
    }

    // A call that does not finish in time is refused, and the PowerPoint the server started for it is ended by its id.
    [PowerPointFact]
    public void ACallPastTheLimitIsRefusedAndOnlyItsOwnPowerPointIsEnded()
    {
        Assert.Empty(PowerPointHost.Pids());
        var host = new PowerPointHost(() => false, limit: TimeSpan.FromSeconds(5));
        try
        {
            var refused = Assert.Throws<PowerPointRefusedException>(() => host.Run((app, session) =>
            {
                Thread.Sleep(TimeSpan.FromSeconds(30));
                return 0;
            }));
            Assert.Contains("was ended", refused.Message);
        }
        finally { NothingLeft(host); }
    }

    [PowerPointFact]
    public void TheServersOwnPowerPointIsGoneAfterACall()
    {
        var host = new PowerPointHost(() => false);
        Assert.Empty(PowerPointHost.Pids());
        int version = host.Run((app, session) => (int)double.Parse((string)app.Version, System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(version >= 14);
        Assert.NotNull(host.LastStarted);
        NothingLeft(host);
        Assert.Contains($"got {host.LastStarted} from its window", host.LastEnd);
    }

    // --- pptx_render ---

    private static (TempFolder Folder, string Deck) RenderSource(string source)
    {
        var folder = new TempFolder();
        string deck = folder.File(Path.GetFileName(source));
        File.Copy(source, deck);
        return (folder, deck);
    }

    private static string Listing(string folder) =>
        Directory.GetLastWriteTimeUtc(folder).Ticks + "|" + string.Join("|", new DirectoryInfo(folder).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
            .OrderBy(f => f.FullName, StringComparer.Ordinal).Select(f => $"{f.FullName} {f.LastWriteTimeUtc.Ticks} {(f as FileInfo)?.Length}"));

    [PowerPointFact]
    public void RenderDrawsTheChosenSlidesFullWidthWithoutALockFileBesideTheDeck()
    {
        var (folder, deck) = RenderSource(RealSermon);
        using (folder)
        {
            var host = new PowerPointHost(() => false, privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
            try
            {
                string before = Listing(folder.Path), sha = Bytes.Sha(deck);
                var answer = new RenderTools(host).PptxRender(deck, "3,5-7");
                var result = JsonSerializer.Deserialize<PptxRenderResult>(((TextContentBlock)answer.Content[0]).Text, ReadTools.Json)!;
                Assert.Equal([3, 5, 6, 7], result.Slides.Select(s => s.Slide));
                Assert.Equal(19, result.SlideCount);
                Assert.Null(result.PicturesNote);
                Assert.Equal(PowerPointHost.OnPrivateDesktopPath, result.PowerPoint);
                foreach (var slide in result.Slides)
                {
                    var frame = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(slide.Png)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    Assert.Equal((1920, 1080), (frame.PixelWidth, frame.PixelHeight));
                    Assert.True(Drawn(frame), $"slide {slide.Slide} looks blank");
                    Assert.StartsWith(Path.Combine(RenderTools.RenderRoot, "render-"), slide.Png);
                }
                var images = answer.Content.Skip(1).Cast<ImageContentBlock>().ToList();
                Assert.Equal(4, images.Count);
                Assert.All(images, image =>
                {
                    var frame = BitmapFrame.Create(new MemoryStream(image.DecodedData.ToArray()), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                    Assert.Equal((1568, 882), (frame.PixelWidth, frame.PixelHeight));
                });
                Assert.False(Directory.Exists(Path.Combine(result.Folder, "deck")), "the deck's copy is removed");
                NothingLeft(host);
                Assert.Equal(before, Listing(folder.Path));
                Assert.Equal(sha, Bytes.Sha(deck));
                Directory.Delete(result.Folder, recursive: true);
            }
            finally { NothingLeft(host); }
        }
    }

    [PowerPointFact(NeedsSundayDeck = "설교-주일오전(원본).ppt")]
    [Trait("Category", "RealChurchFiles")]
    public void RenderDrawsAnOldPptToo()
    {
        var (folder, deck) = RenderSource(Path.Combine(Real.SundayDecks, "설교-주일오전(원본).ppt"));
        using (folder)
        {
            var host = new PowerPointHost(() => false, privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
            try
            {
                var (result, _) = RenderTools.Render(host, deck, "1");
                var frame = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(result.Slides.Single().Png)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                Assert.Equal(1920, frame.PixelWidth);
                Assert.True(Drawn(frame), "slide 1 looks blank");
                Directory.Delete(result.Folder, recursive: true);
            }
            finally { NothingLeft(host); }
        }
    }

    // Not blank: the commonest colour (the background) covers less than 99% of the picture. (Slides with flat colours have
    // few distinct colours, so counting them does not tell.)
    private static bool Drawn(BitmapSource frame)
    {
        var converted = new FormatConvertedBitmap(frame, System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var pixels = new int[converted.PixelWidth * converted.PixelHeight];
        converted.CopyPixels(pixels, converted.PixelWidth * 4, 0);
        int background = pixels.GroupBy(p => p).Max(g => g.Count());
        return background < pixels.Length * 0.99;
    }
}

/// <summary>Refusals and helpers that need no PowerPoint (they hold on any PC).</summary>
public class PowerPointRefusalTests
{
    private static PptxOperation SetText(int slide, uint shape, string text) => new("set_text", slide, shape, [JsonSerializer.SerializeToElement(text)]);

    // On both ways: in the server, and on the private desktop, where no helper is started.
    [Theory]
    [InlineData("onAir", "on air", false)]
    [InlineData("missing", "not installed", false)]
    [InlineData("slideShow", "slide show", false)]
    [InlineData("onAir", "on air", true)]
    [InlineData("missing", "not installed", true)]
    [InlineData("slideShow", "slide show", true)]
    public void AnEditThatNeedsPowerPointIsRefusedWholeWhenPowerPointMayNotBeUsed(string why, string message, bool privateDesktop)
    {
        using var root = new WriteRoot();
        string deck = TestDecks.Sermon(root.Folder);
        root.Recipe(deck);
        int started = 0;
        var host = new PowerPointHost(() => why == "onAir", installed: () => why != "missing", slideShowOpen: () => why == "slideShow",
            privateDesktop: privateDesktop ? () => true : null, onAirMark: PowerPointHelperReviewTests.NewMark());
        root.Refit = new CountingRefit(new PowerPointRefit(host), () => started++);
        string sha = Bytes.Sha(deck);
        var before = PowerPointHost.Pids();
        var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(1, 2, "짧은 구절")]));
        Assert.Contains(message, refused.Message);
        Assert.Contains("nothing was saved", refused.Message);
        Assert.Equal(1, started);
        Assert.Null(host.LastHelper);
        Assert.Equal(sha, Bytes.Sha(deck));
        Assert.Equal(before, PowerPointHost.Pids());
    }

    private sealed class CountingRefit(IShrinkRefit inner, Action called) : IShrinkRefit
    {
        public IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes)
        {
            called();
            return inner.Refit(deckCopy, shapes);
        }
    }

    // On both ways: in the server, and on the private desktop, where no helper is started.
    [Theory]
    [InlineData("onAir", "on air", false)]
    [InlineData("missing", "not installed", false)]
    [InlineData("slideShow", "slide show", false)]
    [InlineData("onAir", "on air", true)]
    [InlineData("missing", "not installed", true)]
    [InlineData("slideShow", "slide show", true)]
    public void RenderIsRefusedWhenPowerPointMayNotBeUsed(string why, string message, bool privateDesktop)
    {
        using var folder = new TempFolder();
        string deck = TestDecks.Sermon(folder);
        var host = new PowerPointHost(() => why == "onAir", installed: () => why != "missing", slideShowOpen: () => why == "slideShow",
            privateDesktop: privateDesktop ? () => true : null, onAirMark: PowerPointHelperReviewTests.NewMark());
        string listing = string.Join("|", Directory.EnumerateFileSystemEntries(folder.Path, "*", SearchOption.AllDirectories));
        var refused = Assert.Throws<McpException>(() => new RenderTools(host).PptxRender(deck));
        Assert.Contains(message, refused.Message);
        Assert.Null(host.LastHelper);
        Assert.Equal(listing, string.Join("|", Directory.EnumerateFileSystemEntries(folder.Path, "*", SearchOption.AllDirectories)));
    }

    [Theory]
    [InlineData("deck.pptm", "is not a .pptx or .ppt file")]
    [InlineData("deck.pptx", "not a list like")]
    public void RenderRefusesAMacroDeckAndABadSlideList(string name, string message)
    {
        using var folder = new TempFolder();
        string deck = folder.File(name, "x");
        var host = new PowerPointHost(() => false, installed: () => throw new InvalidOperationException("PowerPoint must not be asked"));
        Assert.Contains(message, Assert.Throws<McpException>(() => new RenderTools(host).PptxRender(deck, "3,x")).Message);
    }

    // A busy PowerPoint (call rejected, "retry later") is asked again every 100 ms for 30 s, then the call fails.
    [Theory]
    [InlineData(2, 0, 100)]
    [InlineData(1, 29_000, 100)]
    [InlineData(2, 30_000, -1)]
    [InlineData(0, 0, -1)]
    public void ABusyPowerPointIsAskedAgainForAWhile(int rejectType, int elapsedMs, int answer) =>
        Assert.Equal(answer, new PowerPointHost.RetryWhileBusy().RetryRejectedCall(IntPtr.Zero, elapsedMs, rejectType));

    [Theory]
    [InlineData(null, 5, new[] { 1, 2, 3, 4, 5 })]
    [InlineData("3,5-7", 9, new[] { 3, 5, 6, 7 })]
    [InlineData(" 7 , 2-3,3 ", 9, new[] { 2, 3, 7 })]
    public void TheSlideListIsReadInOrderOnce(string? slides, int count, int[] expected) =>
        Assert.Equal(expected, RenderTools.Choose(slides, count));

    [Theory]
    [InlineData("0")]
    [InlineData("4-2")]
    [InlineData("10")]
    [InlineData("1,,2")]
    [InlineData("-3")]
    [InlineData("1-2-3")]
    public void ASlideListOutsideTheDeckIsRefused(string slides) =>
        Assert.Throws<McpException>(() => RenderTools.Choose(slides, 9));

    private static byte[] Png(int width, int height)
    {
        var bitmap = BitmapSource.Create(width, height, 96, 96, System.Windows.Media.PixelFormats.Bgr24, null, new byte[width * height * 3], width * 3);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    [Fact]
    public void AnAnswerShowsAtMostEightPicturesWithTheLongEdgeAtMost1568()
    {
        var answer = PictureAnswer.Create(new { note = PictureAnswer.Note(9, "Ask for the rest.") }, Enumerable.Range(0, 9).Select(_ => Png(1920, 1080)));
        Assert.Equal(9, answer.Content.Count); // the text and eight pictures
        Assert.Contains("first 8", ((TextContentBlock)answer.Content[0]).Text);
        var frame = BitmapFrame.Create(new MemoryStream(((ImageContentBlock)answer.Content[1]).DecodedData.ToArray()));
        Assert.Equal((1568, 882), (frame.PixelWidth, frame.PixelHeight));
        Assert.Null(PictureAnswer.Note(8, "x"));
        byte[] small = Png(800, 1000);
        Assert.Same(small, PictureAnswer.Shrink(small));
        var tall = BitmapFrame.Create(new MemoryStream(PictureAnswer.Shrink(Png(1000, 2000))));
        Assert.Equal((784, 1568), (tall.PixelWidth, tall.PixelHeight));
    }

    // The detector finds a visible window of PowerPoint's slide show class in any process (here one of the test's own,
    // off screen and 1x1 pixel).
    [Fact]
    public void ASlideShowWindowOnScreenIsSeen()
    {
        using var window = new FakeSlideShowWindow();
        Assert.True(PowerPointHost.SlideShowWindowOpen());
        window.Dispose();
        if (PowerPointHost.Pids().Length == 0) Assert.False(PowerPointHost.SlideShowWindowOpen());
    }

    private sealed class FakeSlideShowWindow : IDisposable
    {
        private IntPtr handle;
        private readonly IntPtr module = GetModuleHandleW(null);

        public FakeSlideShowWindow()
        {
            var type = new WindowClass
            {
                Size = (uint)Marshal.SizeOf<WindowClass>(),
                Procedure = GetProcAddress(GetModuleHandleW("user32.dll"), "DefWindowProcW"),
                Instance = module,
                Name = "screenClass",
            };
            RegisterClassExW(ref type); // 0 when a test before registered it already: the class is still there
            handle = CreateWindowExW(0x80 | 0x08000000, "screenClass", "fake slide show", 0x80000000 | 0x10000000, -32000, -32000, 1, 1,
                IntPtr.Zero, IntPtr.Zero, module, IntPtr.Zero);
            Assert.NotEqual(IntPtr.Zero, handle);
        }

        public void Dispose()
        {
            if (handle == IntPtr.Zero) return;
            DestroyWindow(handle);
            handle = IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct WindowClass
        {
            public uint Size, Style;
            public IntPtr Procedure;
            public int ClassExtra, WindowExtra;
            public IntPtr Instance, Icon, Cursor, Background;
            public string? Menu;
            public string Name;
            public IntPtr SmallIcon;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern ushort RegisterClassExW(ref WindowClass type);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateWindowExW(int exStyle, string type, string title, uint style, int x, int y, int width, int height,
            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);

        [DllImport("user32.dll")]
        private static extern bool DestroyWindow(IntPtr handle);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr GetModuleHandleW(string? name);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetProcAddress(IntPtr module, string name);
    }
}
