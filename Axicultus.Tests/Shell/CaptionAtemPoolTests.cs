using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Axicultus.Atem;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Tests.Atem;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>
/// a068: the caption's ATEM destination by the media pool: the picture (the key screen's drawing on a clear background,
/// premultiplied, at the ATEM's size), what the session hands the media pool output (the page, the deck's neighbours, on air
/// with the caption), the kept choices, and the caption tab and settings window. The ATEM is AtemStillOutputTests' fake.
/// </summary>
[Collection("WPF Application")] // loads caption XAML the caption tab tests load too (see WpfApplicationCollection)
public sealed class CaptionAtemPoolTests
{
    private const int Width = 1920, Height = 1080;
    private static readonly AtemKeyerState OperatorsDownstream = new(1, 2, false, false);

    private static Task Idle() => Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    private static byte Alpha(byte[] pixels, int x, int y) => pixels[(y * Width + x) * 4 + 3];

    // ---- the picture ----

    [Fact]
    public Task ThePictureIsTheCaptionOnAClearBackgroundInsideTheSafeArea() => StaHelper.RunOnStaAsync(async () =>
    {
        var pixels = await CaptionStillPicture.RenderAsync("주님의 크신 은혜", null, new CaptionStyle(), Width, Height);
        Assert.Equal(Width * Height * 4, pixels.Length);
        int drawn = 0, opaque = 0;
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                int at = (y * Width + x) * 4;
                byte a = pixels[at + 3];
                // premultiplied: no colour brighter than its own opacity
                Assert.True(pixels[at] <= a && pixels[at + 1] <= a && pixels[at + 2] <= a, $"not premultiplied at {x},{y}");
                if (a == 0) continue;
                drawn++;
                if (a == 255) opaque++;
                // the key screen's place: 88% of the width in the middle, 5% above the foot, in the lower part
                Assert.InRange(x, (int)(Width * .06) - 1, (int)Math.Ceiling(Width * .94));
                Assert.InRange(y, Height / 2, (int)(Height * .95));
            }
        Assert.True(drawn > 0);
        Assert.True(opaque > drawn * .98, $"{opaque} of {drawn} opaque"); // the box opaque (as on the key screen; its round corners soft)
        Assert.Equal(0, Alpha(pixels, 0, 0));
        Assert.Equal(0, Alpha(pixels, Width / 2, Height - 1));
    });

    [Fact]
    public Task WithoutTheBoxTheTextAloneIsDrawnWithSoftEdges() => StaHelper.RunOnStaAsync(async () =>
    {
        var pixels = await CaptionStillPicture.RenderAsync("주님의 크신 은혜", null, new CaptionStyle(Box: false), Width, Height);
        var alphas = Enumerable.Range(0, Width * Height).Select(i => pixels[i * 4 + 3]).ToArray();
        Assert.Contains(alphas, a => a == 255);
        Assert.Contains(alphas, a => a is > 0 and < 255); // (the key's edge: premultiplied, part clear)
        Assert.True(alphas.Count(a => a > 0) < Width * Height / 50); // the letters only, no box
        int white = Enumerable.Range(0, Width * Height).First(i => alphas[i] == 255) * 4;
        Assert.Equal((255, 255, 255), (pixels[white], pixels[white + 1], pixels[white + 2]));
    });

    [Fact]
    public Task AScoreIsDrawnAboveTheText() => StaHelper.RunOnStaAsync(async () =>
    {
        var red = BitmapSource.Create(400, 100, 96, 96, PixelFormats.Bgra32, null,
            Enumerable.Range(0, 400 * 100).SelectMany(_ => new byte[] { 0, 0, 255, 255 }).ToArray(), 400 * 4);
        red.Freeze();
        var pixels = await CaptionStillPicture.RenderAsync("", red, new CaptionStyle(), Width, Height);
        int reds = Enumerable.Range(0, Width * Height).Count(i => pixels[i * 4 + 2] == 255 && pixels[i * 4 + 1] == 0 && pixels[i * 4 + 3] == 255);
        Assert.True(reds > 400 * 100, $"{reds} red pixels"); // (scaled up to the score row's height)
    });

    [Fact]
    public Task PagesAreDrawnOnThePictureThreadAsTheyWouldBeHere() => StaHelper.RunOnStaAsync(async () =>
    {
        var red = BitmapSource.Create(400, 100, 96, 96, PixelFormats.Bgra32, null,
            Enumerable.Range(0, 400 * 100).SelectMany(_ => new byte[] { 0, 0, 255, 255 }).ToArray(), 400 * 4);
        red.Freeze();
        var pixels = await CaptionStillPicture.RenderAsync("주님의 크신 은혜", red, new CaptionStyle(), Width, Height);
        Assert.NotSame(Dispatcher.CurrentDispatcher, CaptionStillPicture.PictureDispatcher);
        Assert.False(CaptionStillPicture.PictureDispatcher.CheckAccess());
        // the view used again draws each page as a new one would: the same page after another is the same picture
        await CaptionStillPicture.RenderAsync("다른 페이지, 더 긴 다른 자막의 줄", null, new CaptionStyle(Box: false, Lines: 2), 1280, 720);
        Assert.Equal(pixels, await CaptionStillPicture.RenderAsync("주님의 크신 은혜", red, new CaptionStyle(), Width, Height));
    });

    // ---- the destination ----

    private sealed class Rig : IDisposable
    {
        public readonly CaptionSession Session = new(new FakeCaptionHost.FakeLive(), null, null);
        public readonly AtemStillOutputTests.FakePool Atem = new();
        public readonly AtemStillOutput Output = new((_, _) => { }) { RetryAfter = TimeSpan.FromMilliseconds(100) };
        public readonly CaptionAtemPool Pool;
        public int Told;

        public Rig()
        {
            Output.Use(Atem);
            Pool = new CaptionAtemPool(Session, (action, error) => throw new Xunit.Sdk.XunitException($"{action}: {error}")) { Output = Output };
            Pool.Changed += (_, _) => Told++;
        }

        public void Choose(int first = 11, int last = 20, string keyer = CaptionStyle.DownstreamKeyer, bool on = true) =>
            Session.SetStyle(Session.Style with { Key = on, KeyMethod = CaptionStyle.PoolMethod, PoolFirst = first, PoolLast = last, PoolKeyer = keyer });

        public void Dispose()
        {
            Pool.Dispose();
            Output.Dispose();
            Session.Dispose();
        }
    }

    private static Task OnSta(Func<Rig, Task> exercise) => StaHelper.RunOnStaAsync(async () =>
    {
        using var rig = new Rig();
        await exercise(rig);
    });

    private static CaptionDeck Deck(int slides) =>
        new("deck.pptx", [.. Enumerable.Range(1, slides).Select(n => new CaptionSlide([new(CaptionDeck.AllTextKey, "all", $"slide {n}")]))]);

    private static Task Until(Func<bool> done, string what) => AtemStillOutputTests.Until(done, what);

    [Fact]
    public Task TheDecksPageGoesUpFirstThenItsNeighboursAndTheKeyerFollowsTheCaption() => OnSta(async rig =>
    {
        rig.Session.Prepare(Deck(6));
        rig.Session.Follow(3, CaptionDeck.AllTextKey);
        rig.Choose(first: 11, last: 13);
        await Until(() => rig.Atem.Uploads().Length == 3, "three pages up");
        var uploads = rig.Atem.Uploads();
        Assert.StartsWith("upload 11 AX ", uploads[0]); // the current page first, into the range only
        Assert.All(uploads, call => Assert.Matches("^upload 1[1-3] ", call));
        await Until(() => rig.Atem.Player.Index == 10, "media player 1 on the current page's still");
        Assert.False(rig.Atem.Keyers[AtemKeyer.Downstream1].OnAir); // nothing on air yet
        Assert.Equal(new AtemKeyerState(3010, 3011, true, false), rig.Atem.Keyers[AtemKeyer.Downstream1]);

        rig.Session.SetVisible(true); // F6, the switch
        await Until(() => rig.Atem.Keyers[AtemKeyer.Downstream1].OnAir, "on air");
        rig.Session.MoveToSlide(4); // a neighbour: up already, only switched to (and slide 5 rolled in for slide 2)
        await Until(() => rig.Atem.Player.Index != 10 && rig.Atem.Uploads().Length == 4, "the next page");
        var names = rig.Atem.Uploads().Select(call => call.Split(' ', 3)[2]).ToArray();
        Assert.Equal(names.Length, names.Distinct().Count()); // no page went up twice
        rig.Session.SetVisible(false);
        await Until(() => !rig.Atem.Keyers[AtemKeyer.Downstream1].OnAir, "off air");

        rig.Session.KeyEnabled = false; // the destination off: the keyer as it was
        await Until(() => rig.Atem.Keyers[AtemKeyer.Downstream1] == OperatorsDownstream, "the operator's keyer back");
        Assert.Equal(AtemStillState.Off, rig.Pool.Status.State);
    });

    [Fact]
    public Task TheSameCaptionIsTheSameStillAndANewLookIsANewOne() => OnSta(async rig =>
    {
        rig.Choose(first: 11, last: 11);
        rig.Session.Publish("하나", show: false);
        await Until(() => rig.Atem.Uploads().Length == 1, "the caption up");
        rig.Session.Publish("둘", show: false);
        await Until(() => rig.Atem.Uploads().Length == 2, "the second caption up");
        rig.Session.Publish("하나", show: false);
        await Until(() => rig.Atem.Uploads().Length == 3, "the captions up again (one slot)");
        var uploads = rig.Atem.Uploads();
        Assert.Equal(uploads[0], uploads[2]); // the same content, the same name
        rig.Session.SetStyle(rig.Session.Style with { Color = "#FFE14D" });
        await Until(() => rig.Atem.Uploads().Length == 4, "the new look up");
        Assert.NotEqual(uploads[0], rig.Atem.Uploads()[3]);
        rig.Session.CaptionSize = 150; // a094
        await Until(() => rig.Atem.Uploads().Length == 5, "the new size up");
        rig.Session.SetStyle(rig.Session.Style with { BackColor = "#12284C" });
        await Until(() => rig.Atem.Uploads().Length == 6, "the new box colour up");
    });

    [Fact]
    public Task WithoutTheMethodOrTheDestinationNothingGoesToTheAtem() => OnSta(async rig =>
    {
        rig.Session.Publish("하나");
        rig.Session.SetStyle(rig.Session.Style with { Key = true, KeyMonitor = @"\\.\DISPLAY9" }); // the key screen's
        await Task.Delay(300);
        rig.Choose(on: false);
        await Task.Delay(300);
        Assert.Empty(rig.Atem.Calls());
        Assert.Equal("", rig.Pool.Problem);
    });

    [Fact]
    public Task WithoutAnAtemItSaysNotConnected() => StaHelper.RunOnStaAsync(async () =>
    {
        using var session = new CaptionSession(new FakeCaptionHost.FakeLive(), null, null);
        using var pool = new CaptionAtemPool(session);
        int told = 0;
        pool.Changed += (_, _) => told++;
        Assert.Equal("", pool.Problem);
        session.SetStyle(session.Style with { Key = true, KeyMethod = CaptionStyle.PoolMethod });
        Assert.True(session.KeyEnabled); // (on without a key screen monitor)
        Assert.Equal(CaptionText.Get("CaptionConsole", "PoolNotConnected"), pool.Problem);
        Assert.True(told > 0);
        await Task.CompletedTask;
    });

    [Fact]
    public Task EndedItLeavesTheAtemAsItWas() => OnSta(async rig =>
    {
        rig.Choose();
        rig.Session.Publish("하나");
        await Until(() => rig.Atem.Keyers[AtemKeyer.Downstream1].OnAir, "on air");
        rig.Pool.Dispose();
        await Until(() => rig.Atem.Keyers[AtemKeyer.Downstream1] == OperatorsDownstream, "the operator's keyer back");
        rig.Session.Publish("둘");
        await Task.Delay(200);
        Assert.Single(rig.Atem.Uploads());
    });

    // ---- the kept choices ----

    [Theory]
    [InlineData("""{"Color":"#FFFFFF"}""", false, "screen", "dsk", 11, 20, false)] // an earlier file
    [InlineData("""{"Key":true,"KeyMethod":"pool"}""", true, "pool", "dsk", 11, 20, false)] // on without a monitor
    [InlineData("""{"Key":true,"KeyMethod":"other"}""", false, "screen", "dsk", 11, 20, false)]
    [InlineData("""{"KeyMethod":"pool","PoolKeyer":"usk","PoolFirst":3,"PoolLast":8,"PoolAuto":true}""", false, "pool", "usk", 3, 8, true)]
    [InlineData("""{"PoolKeyer":"x","PoolFirst":0,"PoolLast":99}""", false, "screen", "dsk", 1, 20, false)]
    [InlineData("""{"PoolFirst":15,"PoolLast":3}""", false, "screen", "dsk", 15, 15, false)]
    [InlineData("""{"PoolFirst":"x","PoolLast":12}""", false, "screen", "dsk", 11, 12, false)]
    public void ThePoolChoicesAreReadInRange(string saved, bool key, string method, string keyer, int first, int last, bool auto)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "caption-style.json");
            File.WriteAllText(path, saved);
            using var session = new CaptionSession(new FakeCaptionHost.FakeLive(), null, path);
            var style = session.Style;
            Assert.Equal((key, method, keyer, first, last, auto), (style.Key, style.KeyMethod, style.PoolKeyer, style.PoolFirst, style.PoolLast, style.PoolAuto));
        }
        finally { directory.Delete(true); }
    }

    // ---- the caption tab and the settings window ----

    private static Task WithPoolConsole(Func<CaptionConsole, CaptionSession, AtemStillOutputTests.FakePool, Task> exercise)
    {
        var atem = new AtemStillOutputTests.FakePool();
        AtemStillOutput? output = null;
        return FakeCaptionHost.WithConsole(async (console, session, _, _) =>
            {
                try { await exercise(console, session, atem); }
                finally { output?.Dispose(); }
            },
            keyScreen: session => new CaptionKeyScreen(session, () => null, () => [], null, () => [CaptionKeyScreenTests.Operator, CaptionKeyScreenTests.Spare], _ => new Nothing()),
            atemPool: session =>
            {
                output = new AtemStillOutput((_, _) => { });
                output.Use(atem);
                return new CaptionAtemPool(session) { Output = output };
            });
    }

    private sealed class Nothing : IDisposable
    {
        public void Dispose() { }
    }

    [Fact]
    public Task TheTabsCheckBoxIsTheMediaPoolAndSaysWhileTheCurrentPageGoesUp() => WithPoolConsole(async (console, session, atem) =>
    {
        Assert.Equal(CaptionText.Get("CaptionConsole", "ToKey"), console.ToKey.Content);
        Assert.False(console.ToKey.IsEnabled); // the key screen, no monitor
        session.SetStyle(session.Style with { KeyMethod = CaptionStyle.PoolMethod });
        await Idle();
        Assert.Equal(CaptionText.Get("CaptionConsole", "ToPool"), console.ToKey.Content);
        Assert.True(console.ToKey.IsEnabled); // no monitor needed
        Assert.Equal(CaptionText.Get("CaptionConsole", "ToPoolTip"), console.ToKey.ToolTip);
        atem.HoldUploads = true;
        session.Publish("하나", show: false);
        console.ToKey.IsChecked = true;
        Assert.True(session.KeyEnabled);
        await Until(() => console.KeyChip.Detail == CaptionText.Get("CaptionConsole", "PoolUploading"), "uploading told");
        Assert.Equal(ChipState.Ok, console.KeyChip.State); // (a077: on its chip; uploading is no problem)
        atem.HoldUploads = false;
        atem.Released.Release();
        await Until(() => console.KeyChip.Detail == CaptionText.Get("CaptionConsole", "ChipOk"), "told no more");
    });

    [Fact]
    public Task TheSettingsWindowChoosesTheMethodKeyerStillsAndTransition() => WithPoolConsole(async (console, session, _) =>
    {
        await CaptionConsoleTests.ClickAsync(console.SettingsButton);
        // (a077: the card is the ATEM settings window's; a host without an ATEM switch keeps it in this window)
        Assert.Same(console.AtemCard, console.Settings.AtemSection.Content);
        var settings = console.AtemCard;
        Assert.Equal(Visibility.Visible, settings.KeyMethods.Visibility);
        Assert.True(settings.KeyMethodScreen.IsChecked);
        Assert.Equal(Visibility.Collapsed, settings.PoolPanel.Visibility);
        settings.KeyMethodPool.IsChecked = true;
        Assert.Equal(CaptionStyle.PoolMethod, session.Style.KeyMethod);
        Assert.Equal((Visibility.Visible, Visibility.Collapsed), (settings.PoolPanel.Visibility, settings.KeyScreenPanel.Visibility));
        Assert.True(settings.PoolDsk.IsChecked);
        Assert.True(settings.PoolCut.IsChecked);
        Assert.Equal((11, 20), ((int)settings.PoolFirst.SelectedItem, (int)settings.PoolLast.SelectedItem));
        Assert.Equal(CaptionText.Format("CaptionSettingsWindow", "PoolStatus", CaptionText.Get("CaptionSettingsWindow", "PoolOff")), settings.PoolStatus.Text);
        settings.PoolAuto.IsChecked = true;
        settings.PoolUsk.IsChecked = true; // USK 1 by CUT only: AUTO shown off and not to be chosen, kept for DSK 1
        Assert.Equal((false, true, true), (settings.PoolAuto.IsEnabled, settings.PoolCut.IsChecked == true, session.Style.PoolAuto));
        Assert.Equal(CaptionText.Get("CaptionSettingsWindow", "PoolAutoUskTip"), settings.PoolAuto.ToolTip);
        settings.PoolDsk.IsChecked = true;
        Assert.Equal((true, true), (settings.PoolAuto.IsEnabled, settings.PoolAuto.IsChecked == true));
        settings.PoolUsk.IsChecked = true;
        settings.PoolFirst.SelectedItem = 15;
        Assert.Equal((CaptionStyle.UpstreamKeyer, true, 15, 20), (session.Style.PoolKeyer, session.Style.PoolAuto, session.Style.PoolFirst, session.Style.PoolLast));
        settings.PoolLast.SelectedItem = 12; // before the first: the first
        Assert.Equal((15, 15), (session.Style.PoolFirst, session.Style.PoolLast));
        Assert.Equal(15, (int)settings.PoolLast.SelectedItem);
        settings.PoolLast.SelectedItem = 12; // again, the style as it was: the list still shows it
        Assert.Equal(15, (int)settings.PoolLast.SelectedItem);
        settings.PoolFirst.SelectedItem = 18; // after the last: the last moves with it
        Assert.Equal((18, 18), (session.Style.PoolFirst, session.Style.PoolLast));
        settings.KeyMethodScreen.IsChecked = true;
        Assert.Equal((CaptionStyle.ScreenMethod, Visibility.Collapsed), (session.Style.KeyMethod, settings.PoolPanel.Visibility));
        Assert.Equal(CaptionText.Get("CaptionConsole", "ToKey"), console.ToKey.Content);
    });

    [Fact]
    public Task TheWheelOverAClosedStillsListDoesNotPick() => WithPoolConsole(async (console, session, _) =>
    {
        session.SetStyle(session.Style with { KeyMethod = CaptionStyle.PoolMethod });
        await CaptionConsoleTests.ClickAsync(console.SettingsButton);
        var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, -120)
            { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent };
        console.AtemCard.PoolFirst.RaiseEvent(wheel);
        Assert.True(wheel.Handled);
        Assert.Equal(11, session.Style.PoolFirst);
    });

    // A media pool kept from a host that had one, in a host that has only the key screen: the key screen again (else nothing
    // would choose it back).
    [Fact]
    public Task AHostWithoutTheMediaPoolTakesTheKeyScreen() => FakeCaptionHost.WithConsole(async (console, session, _, _) =>
        {
            Assert.Equal(CaptionStyle.ScreenMethod, session.Style.KeyMethod);
            Assert.Equal(Visibility.Collapsed, console.AtemCard.KeyMethods.Visibility);
            Assert.Equal(CaptionText.Get("CaptionConsole", "ToKey"), console.ToKey.Content);
            await Task.CompletedTask;
        },
        keyScreen: session =>
        {
            session.SetStyle(session.Style with { KeyMethod = CaptionStyle.PoolMethod });
            return new CaptionKeyScreen(session, () => null, () => [], null, () => [CaptionKeyScreenTests.Operator], _ => new Nothing());
        });
}
