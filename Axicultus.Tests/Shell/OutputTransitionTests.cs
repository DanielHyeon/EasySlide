using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Axicultus.Wpf.Tests.Rendering;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>a124: a transition named "None" cuts, a Fade is a cross-fade without the background between two pictures.</summary>
[Collection("WPF Application")]
public sealed class OutputTransitionTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("Axicultus_a124_");
    private readonly SettingsService _settings;

    public OutputTransitionTests() => _settings = OpenSettings();

    public void Dispose() => _folder.Delete(recursive: true);

    private SettingsService OpenSettings()
        => new(new SettingsServiceOptions(Path.Combine(_folder.FullName, "settings.json"), Path.Combine(_folder.FullName, "Backups")));

    private OutputWindowViewModel CreateOutput()
        => new(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), _settings);

    private static LiveSessionSnapshot Slide(string item, ImageSource? picture, LiveState state = LiveState.Active, bool black = false)
        => new(state, item, "Display 2", black, LiveItemKinds.PowerPoint, picture,
            CurrentItemPreviewPixelWidth: 320, CurrentItemPreviewPixelHeight: 180, CurrentItemId: item);

    // ---- which transition a change gets ----

    [Fact]
    public void ADefaultProfileFadesBothChangesIn250Ms()
    {
        using var output = CreateOutput();
        output.ApplySession(Slide("a", null));
        Assert.Equal((LyricsTransitionKind.Fade, 250d), (output.ContentTransitionKind, output.ContentFadeDuration.TotalMilliseconds));
        output.ApplySession(Slide("a", null));
        Assert.Equal((LyricsTransitionKind.Fade, 250d), (output.ContentTransitionKind, output.ContentFadeDuration.TotalMilliseconds));
    }

    // The settings file of the report: name "None", kind Fade, fade on.
    [Fact]
    public void AStoredNameNoneCutsAlthoughTheStoredKindIsFade_ItemAndSlideSeparately()
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, "None");
        using var output = CreateOutput();
        output.ApplySession(Slide("a", null));
        Assert.Equal(250, output.ContentFadeDuration.TotalMilliseconds);
        output.ApplySession(Slide("a", null));
        Assert.Equal(TimeSpan.Zero, output.ContentFadeDuration);
        output.ApplySession(Slide("b", null));
        Assert.Equal(250, output.ContentFadeDuration.TotalMilliseconds);

        _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, "Fade");
        _settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "None");
        output.ApplySession(Slide("c", null));
        Assert.Equal(TimeSpan.Zero, output.ContentFadeDuration);
        output.ApplySession(Slide("c", null));
        Assert.Equal(250, output.ContentFadeDuration.TotalMilliseconds);
    }

    [Fact]
    public void AStoredNameWinsOverAStoredKindThatDiffers()
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "Doors Open");
        _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, "Zoom Out");
        using var output = CreateOutput();
        output.ApplySession(Slide("a", null));
        Assert.Equal(LyricsTransitionKind.DoorsOpen, output.ContentTransitionKind);
        output.ApplySession(Slide("a", null));
        Assert.Equal(LyricsTransitionKind.ZoomOut, output.ContentTransitionKind);
    }

    // ---- what the lists store and show ----

    [Fact]
    public void NoneInTheMainWindowsListsStoresANameAndAKindThatAgree_AlsoAfterARestart()
    {
        using (var shell = MainViewModelTests.CreateSut(settings: _settings, seedSampleQueue: false))
        {
            shell.DefaultItemTransitionKindInput = TransitionEffectKind.None;
            shell.DefaultSlideTransitionKindInput = TransitionEffectKind.None;
        }
        var saved = OpenSettings();
        Assert.Equal(("None", "None"), (saved.Get(AxicultusSettingKeys.LyricsMonitorItemTransitionName), saved.Get(AxicultusSettingKeys.LyricsMonitorTransitionKind).ToString()));
        Assert.Equal(("None", "None"), (saved.Get(AxicultusSettingKeys.LyricsMonitorSlideTransitionName), saved.Get(AxicultusSettingKeys.LyricsMonitorSlideTransitionKind).ToString()));
    }

    [Fact]
    public void AServiceListWhoseTransitionsAreNoneStoresANameAndAKindThatAgree()
    {
        SessionFormatTemplate.Transfer(_settings, "72=None>73=None>", load: true);
        Assert.Equal("None", _settings.Get(AxicultusSettingKeys.LyricsMonitorTransitionKind).ToString());
        Assert.Equal("None", _settings.Get(AxicultusSettingKeys.LyricsMonitorSlideTransitionKind).ToString());
    }

    [Fact]
    public void TheOutputFormatWindowShowsNoneForTheReportedSettings()
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "None");
        _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, "None");
        using var shell = MainViewModelTests.CreateSut(settings: _settings, seedSampleQueue: false);
        Assert.Equal("None", shell.ActiveTransitionKind.ToString());
        Assert.Equal("None", shell.SlideTransitionKindInput.ToString());
        Assert.Equal("None", shell.TransitionKindOptions[0].Value.ToString());
        Assert.Equal(shell.LegacyTransitionOptions[0].Label, shell.TransitionKindOptions[0].Key);
    }

    [Fact]
    public void EveryChoiceInTheOutputFormatWindowIsShownAndPlayedAsChosen()
    {
        using var shell = MainViewModelTests.CreateSut(settings: _settings, seedSampleQueue: false);
        foreach (var kind in Enum.GetValues<LyricsTransitionKind>().Reverse())
        {
            shell.ApplyTransitionKindCommand.Execute(kind);
            shell.SlideTransitionKindInput = kind;
            Assert.Equal((kind, kind), (shell.ActiveTransitionKind, shell.SlideTransitionKindInput));
            var saved = OpenSettings();
            Assert.Equal((kind, kind), (saved.Get(AxicultusSettingKeys.LyricsMonitorTransitionKind), saved.Get(AxicultusSettingKeys.LyricsMonitorSlideTransitionKind)));
            using var output = CreateOutput();
            output.ApplySession(Slide("a", null));
            Assert.Equal(kind, output.ContentTransitionKind);
            output.ApplySession(Slide("a", null));
            Assert.Equal(kind, output.ContentTransitionKind);
        }
    }

    [Fact]
    public void ResettingTheOutputLookResetsTheNamesWithTheKinds()
    {
        using var shell = MainViewModelTests.CreateSut(settings: _settings, seedSampleQueue: false);
        shell.SetDefaultItemTransition(TransitionEffectKind.None);
        shell.SetDefaultSlideTransition(TransitionEffectKind.DoorsOpen);
        shell.ResetOutputAppearanceCommand.Execute(null);
        Assert.Equal(TransitionEffectKind.Fade, shell.DefaultItemTransitionKind);
        Assert.Equal(TransitionEffectKind.Fade, shell.DefaultSlideTransitionKind);
        Assert.Equal((LyricsTransitionKind.Fade, LyricsTransitionKind.Fade), (shell.ActiveTransitionKind, shell.SlideTransitionKindInput));
    }

    // ---- the output window's picture ----

    // Red and blue slides that fill a green screen: green in a picture is the background.
    internal sealed class Screen : IDisposable
    {
        public static readonly ImageSource Red = Fill(Colors.Red), Blue = Fill(Colors.Blue), White = Fill(Colors.White);
        private readonly OutputWindow _window = new();
        private readonly Grid _root;
        private readonly HwndSource _source;
        private readonly int _width, _height;
        public OutputWindowViewModel Output { get; }

        public Screen(OutputWindowViewModel output, int width, int height)
        {
            Output = output;
            (_width, _height) = (width, height);
            output.ApplyOutput(new(true, null, new(0, 0, width, height, false)));
            _window.Bind(output);
            _root = (Grid)_window.Content;
            _window.Content = null; // in a hidden native window, never on the screen
            _root.DataContext = output;
            _source = new HwndSource(new HwndSourceParameters("a124", width, height) { WindowStyle = unchecked((int)0x80000000) }) { SizeToContent = SizeToContent.Manual, RootVisual = _root };
            Pixel();
            Wait(20);
        }

        private static BitmapSource Fill(Color color)
        {
            // As the app gets a slide's picture (PowerPointPreviewViewModel.DecodePng): a frame decoded on another thread.
            return System.Threading.Tasks.Task.Run(() =>
            {
                var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new[] { color.B, color.G, color.R, color.A }, 4)) } };
                using var file = new MemoryStream();
                encoder.Save(file);
                file.Position = 0;
                var frame = BitmapDecoder.Create(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
                frame.Freeze();
                return frame;
            }).GetAwaiter().GetResult();
        }

        public T Part<T>(string name) where T : class => (_root.FindName(name) as T)!;
        public double Opacity => Part<Grid>("ContentArea").Opacity;
        public Decorator FadeLayer => Part<Decorator>("FadeLayer");
        public void AttachMedia(AttachableMediaPlaybackBackend bridge, MediaPlaybackService playback) => _window.AttachMedia(bridge, playback);
        public bool OldFrameIsEmpty => Part<Image>("PreviousLayer").Source is null && Part<Decorator>("FadeLayer")?.Child is null;

        // A RenderTargetBitmap can draw an Image as it was before the last frame: one frame is let through first.
        public static void NextFrame()
        {
            var frame = new DispatcherFrame();
            EventHandler rendered = (_, _) => frame.Continue = false;
            CompositionTarget.Rendering += rendered;
            Dispatcher.PushFrame(frame);
            CompositionTarget.Rendering -= rendered;
        }

        public Color Pixel(int x = 160, int y = 90)
        {
            var p = Pixels();
            int i = (y * _width + x) * 4;
            return Color.FromRgb(p[i + 2], p[i + 1], p[i]);
        }

        public byte[] Pixels()
        {
            NextFrame();
            NextFrame();
            var p = new byte[_width * _height * 4];
            VisualRenderHarness.RenderToBitmap(_root, _width, _height).CopyPixels(p, _width * 4, 0);
            return p;
        }

        public static void Wait(int ms)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(ms), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }

        public void WaitForTheEnd()
        {
            Wait(50); // the animations start with the next frame
            for (int i = 0; i < 100 && !(OldFrameIsEmpty && Opacity == 1); i++) Wait(50);
            Pixel();
        }

        public void Dispose()
        {
            _source.Dispose();
            _window.Close();
        }
    }

    private void OnScreen(int fadeMs, Action<Screen> test, string? item = null, string? slide = null, bool panel = false, int width = 320, int height = 180) => StaHelper.RunOnSta(() =>
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, unchecked((int)0xFF00FF00));
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, false);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, panel); // without it the slides fill the screen
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, fadeMs);
        if (item != null) _settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, item);
        if (slide != null) _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, slide);
        using var output = CreateOutput();
        using var screen = new Screen(output, width, height);
        test(screen);
    });

    [Fact]
    public void AFadeBetweenTwoFullSlidesNeverShowsTheBackground() => OnScreen(400, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        Assert.Equal(Colors.Red, screen.Pixel());

        screen.Output.ApplySession(Slide("a", Screen.Blue));
        int mixed = 0;
        for (int i = 0; i < 100; i++)
        {
            var c = screen.Pixel();
            Assert.True(c.G <= 2, $"picture {i}: the background shows ({c})");
            Assert.InRange(c.R + c.B, 250, 258);
            if (c is { R: > 20, B: > 20 }) mixed++;
            if (c == Colors.Blue) break;
            Screen.Wait(15);
        }
        Assert.True(mixed > 0, "the two slides are mixed during the fade");
        screen.WaitForTheEnd();
        Assert.Equal(Colors.Blue, screen.Pixel());
        Assert.True(screen.OldFrameIsEmpty);
        Assert.Equal(1, screen.Opacity);
    });

    // The old picture goes away wholly before it is taken off: no jump at the end.
    [Fact]
    public void TheOldPictureOfAFadeGetsFullyTransparent() => OnScreen(1500, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        double lowest = 1;
        for (var time = System.Diagnostics.Stopwatch.StartNew(); time.ElapsedMilliseconds < 10000 && screen.FadeLayer.Child is not null;) { lowest = Math.Min(lowest, screen.FadeLayer.Opacity); Screen.NextFrame(); }
        Assert.InRange(lowest, 0, 0.15);
    });

    // A held key: the old frame is not made again and again, and the screen follows the operator.
    [Fact]
    public void AStepDuringAFadeCutsAtOnce_AndTheStepAfterItFadesAgain() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.NotNull(screen.FadeLayer.Child);
        screen.Pixel();
        screen.Output.ApplySession(Slide("a", Screen.White));
        screen.Output.ApplySession(Slide("a", Screen.White)); // (published twice, as the app can)
        Assert.True(screen.OldFrameIsEmpty);
        Assert.Equal(1, screen.Opacity);
        Assert.Equal(Colors.White, screen.Pixel());

        screen.Output.ApplySession(Slide("a", Screen.Red));
        Assert.NotNull(screen.FadeLayer.Child);
        var c = screen.Pixel();
        Assert.True(c is { G: > 150, B: > 150 }, $"{c}"); // from the slide on the screen
        screen.WaitForTheEnd();
        Assert.Equal(Colors.Red, screen.Pixel());
    });

    // The fade that a cut has ended does not take away the old picture of the fade after it.
    [Fact]
    public void AnEndedFadeLeavesTheNextFadeAlone() => OnScreen(500, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Screen.NextFrame();
        screen.Output.ApplySession(Slide("a", Screen.White));
        Screen.NextFrame();
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, 2000);
        screen.Output.ApplySession(Slide("a", Screen.Red));
        var old = screen.FadeLayer.Child;
        Assert.NotNull(old);
        Screen.Wait(800);
        Assert.Same(old, screen.FadeLayer.Child);
    });

    // The same slide sent again (its picture comes after it, the next item's title changes) is no step.
    [Fact]
    public void TheSameSlideSentAgainDuringAFadeLeavesTheFadeRunning() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red) with { PptSlideNumber = 1 });
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", null) with { PptSlideNumber = 2 });
        var old = screen.FadeLayer.Child;
        Assert.NotNull(old);
        screen.Pixel();
        screen.Output.ApplySession(Slide("a", Screen.Blue) with { PptSlideNumber = 2, CurrentItemNextTitle = "next" });
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTextColorArgb, unchecked((int)0xFFFFFF00));
        Assert.Same(old, screen.FadeLayer.Child);
        screen.WaitForTheEnd();
        Assert.Equal(Colors.Blue, screen.Pixel());
    });

    // Every kind of step ends a running fade.
    [Theory]
    [InlineData("a song's page")]
    [InlineData("a song's text")]
    [InlineData("a slide's number")]
    public void AStepOfEachKindDuringAFadeCuts(string what) => OnScreen(2000, screen =>
    {
        var live = what == "a slide's number" ? Slide("a", Screen.Blue) with { PptSlideNumber = 1 } : Song("one");
        screen.Output.ApplySession(Slide("before", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(live);
        Assert.NotNull(screen.FadeLayer.Child);
        Screen.NextFrame();
        screen.Output.ApplySession(what switch
        {
            "a song's page" => live with { CurrentLyricsPageIndex = 1 },
            "a song's text" => live with { CurrentItemBodyText = "two" },
            _ => live with { PptSlideNumber = 2 },
        });
        Assert.True(screen.OldFrameIsEmpty);
        Assert.Equal(1, screen.Opacity);
    });

    // A setting is no step, and the transition chosen during a fade counts for the change after it.
    [Fact]
    public void SettingsChangedDuringAFadeLeaveItRunning_TheNewTransitionCountsFromTheNextChange() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("b", Screen.Blue));
        var old = screen.FadeLayer.Child;
        Assert.NotNull(old);
        Screen.NextFrame();
        _settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "None");
        Screen.NextFrame();
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTextColorArgb, unchecked((int)0xFFFFFF00));
        Assert.Same(old, screen.FadeLayer.Child);
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("c", Screen.Red));
        Assert.True(screen.OldFrameIsEmpty);
        Assert.Equal(Colors.Red, screen.Pixel());
    });

    // The gap screen is a picture too: it fades in over the old slide, and Clear, which changes nothing on it, leaves the fade running.
    [Fact]
    public void TheGapScreenFadesInOverTheOldSlide_AlsoUnderClear()
    {
        _settings.Set(AxicultusSettingKeys.GapItemUseFade, true);
        OnScreen(2000, screen =>
        {
            screen.Output.ApplySession(Slide("a", Screen.Red));
            screen.WaitForTheEnd();
            var gap = new LiveSessionSnapshot(LiveState.Active, "", "Display 2", false, LiveItemKinds.Gap, CurrentItemId: "gap");
            screen.Output.ApplySession(gap);
            var old = screen.FadeLayer.Child;
            Assert.NotNull(old);
            Screen.NextFrame();
            screen.Output.ApplySession(gap with { State = LiveState.Hidden, IsCleared = true });
            Assert.Same(old, screen.FadeLayer.Child);
        });
    }

    private static LiveSessionSnapshot Song(string text) => new(LiveState.Active, "Song title", "Display 2", false, LiveItemKinds.Song, CurrentItemId: "song", CurrentItemBodyText: text);

    private static IEnumerable<DependencyObject> Tree(DependencyObject part)
        => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(part)).SelectMany(i => Tree(VisualTreeHelper.GetChild(part, i))).Prepend(part);

    // What lay on the screen, each part at its place: a slide smaller than the screen with the panel's text over it, a song with
    // a shadow or an outline, a background picture. And never a copy of the screen's pixels, which holds the app for 60 to 230 ms.
    [Theory]
    [InlineData("slide")]
    [InlineData("slide higher than its room")]
    [InlineData("song")]
    [InlineData("shadow")]
    [InlineData("outline")]
    [InlineData("background picture")]
    public void TheOldFrameLooksAsTheScreenDid_WithoutACopyOfThePixels(string what)
    {
        var background = Path.Combine(_folder.FullName, "background.png");
        var bitmap = BitmapSource.Create(2, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 200, 0, 90, 255, 30, 120, 0, 255 }, 8);
        using (var file = File.Create(background)) { var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } }; png.Save(file); }
        if (what == "background picture") _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, background);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorShadow, what == "shadow");
        _settings.Set(AxicultusSettingKeys.LyricsMonitorOutline, what == "outline");
        _settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleHeading, true);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, true);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorShowVerseHeading, true);
        OnScreen(0, screen =>
        {
            screen.Output.ApplySession(Song("text of an item before, hidden now") with { CurrentSectionLabel = "Verse 9" });
            screen.Pixels();
            screen.Output.ApplySession(what.StartsWith("slide", StringComparison.Ordinal)
                ? Slide("a", Screen.Red) with { CurrentItemPreviewPixelWidth = 400, CurrentItemPreviewPixelHeight = 300, CurrentItemPreviewFillMode = what == "slide" ? ImageFillMode.Fit : ImageFillMode.Fill }
                : Song("one\ntwo") with { CurrentSectionLabel = "Verse 1" });
            var before = screen.Pixels();
            _settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, 2000);
            screen.Output.ApplySession(Slide("b", Screen.White));
            Assert.NotNull(screen.FadeLayer.Child);
            screen.FadeLayer.BeginAnimation(UIElement.OpacityProperty, null); // held at its first moment
            var after = screen.Pixels();
            int differ = Enumerable.Range(0, before.Length).Count(i => Math.Abs(before[i] - after[i]) > 3);
            Assert.True(differ == 0, $"{differ} values differ");
            Assert.True(before.Chunk(4).Select(p => (p[0], p[1], p[2])).Distinct().Count() > 20, "text is on the screen");
            Assert.DoesNotContain(Tree(screen.FadeLayer), part => part is Image { Source: RenderTargetBitmap });
        }, panel: true, width: 1280, height: 720);
    }

    // The scene cannot be made: the old picture does not stay over what is there.
    [Fact]
    public void AnErrorWhileTheNewSceneIsMadeLeavesNoOldPicture() => OnScreen(300, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        System.ComponentModel.PropertyChangedEventHandler fail = (_, e) => { if (e.PropertyName == "Scene") throw new InvalidOperationException("test"); };
        screen.Output.PropertyChanged += fail;
        Assert.Throws<InvalidOperationException>(() => screen.Output.ApplySession(Slide("a", Screen.Blue)));
        screen.Output.PropertyChanged -= fail;
        screen.WaitForTheEnd();
        Assert.True(screen.OldFrameIsEmpty);
        Assert.Equal(Colors.Blue, screen.Pixel());
    });

    [Fact]
    public void APictureSetAloneFadesFromTheOneOnTheScreen() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.SetContentAsset(Screen.Blue, 320, 180);
        Assert.NotNull(screen.FadeLayer.Child);
        Assert.True(screen.Pixel() is { R: > 200, G: 0 });
    });

    [Fact]
    public void ANameChosenForItemChangesCountsAtOnce()
    {
        using var output = CreateOutput();
        Assert.Equal(250, output.ContentFadeDuration.TotalMilliseconds);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "None");
        Assert.Equal(TimeSpan.Zero, output.ContentFadeDuration);
    }

    // The app can publish a slide twice before the next frame (the picture, then its list state).
    [Fact]
    public void TwoChangesBeforeTheNextFrameStillFadeFromTheSlideOnTheScreen() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        var old = screen.FadeLayer.Child;
        screen.Output.ApplySession(Slide("a", Screen.White));
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.Same(old, screen.FadeLayer.Child);
        var c = screen.Pixel();
        Assert.True(c is { R: > 200, G: 0 }, $"{c}");
        screen.WaitForTheEnd();
        Assert.Equal(Colors.Blue, screen.Pixel());
    });

    [Fact]
    public void ATransitionNamedNoneChangesThePictureAtOnce() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        Assert.Equal(Colors.Red, screen.Pixel());
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.Equal(Colors.Blue, screen.Pixel());
        Assert.Equal(1, screen.Opacity);
        Assert.False(screen.Part<Grid>("ContentArea").HasAnimatedProperties);
        Assert.True(screen.OldFrameIsEmpty);
    }, item: "None", slide: "None");

    [Fact]
    public void ACutDuringAFadeEndsTheFade() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        Screen.Wait(50);
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.Equal(Colors.Blue, screen.Pixel());
        Assert.True(screen.OldFrameIsEmpty);
    }, item: "Fade", slide: "None");

    [Theory]
    [InlineData("black", true)]
    [InlineData("hidden", true)]
    [InlineData("cleared", true)]
    [InlineData("off", true)]
    [InlineData("black", false)]
    [InlineData("off", false)]
    public void HidingTheScreenOrEndingTheShowLeavesNoOldPicture(string how, bool duringAFade) => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        if (duringAFade) Screen.Wait(100); else screen.WaitForTheEnd();
        screen.Output.ApplySession(how switch
        {
            "black" => Slide("a", null, LiveState.Hidden, black: true),
            "hidden" => Slide("a", null, LiveState.Hidden),
            "cleared" => Slide("a", null, LiveState.Hidden) with { IsCleared = true },
            _ => LiveSessionSnapshot.Off,
        });
        Assert.True(screen.OldFrameIsEmpty);
        var c = screen.Pixel(20, 20);
        Assert.Equal(0, c.R);
        if (how is "black" or "hidden") Assert.Equal(Colors.Black, c);
    });

    // The slide itself stays the same: it is the state that ends the fade.
    [Theory]
    [InlineData(LiveState.Hidden, false)]
    [InlineData(LiveState.Hidden, true)]
    [InlineData(LiveState.Off, false)]
    public void HidingClearingOrStoppingTheSameSlideDuringItsFadeEndsTheFade(LiveState state, bool cleared) => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.NotNull(screen.FadeLayer.Child);
        Screen.NextFrame();
        screen.Output.ApplySession(Slide("a", Screen.Blue, state) with { IsCleared = cleared });
        Assert.True(screen.OldFrameIsEmpty);
    });

    [Fact]
    public void TheScreenComesBackFromBlackWithoutTheSlideThatWasHidden() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Red, LiveState.Hidden, black: true));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        var c = screen.Pixel();
        Assert.True(c is { R: 0, G: 0 }, $"{c}");
    });

    // A video or a camera picture is not frozen into an old frame: the content fades in alone, as before.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AfterALiveCameraNoOldFrameIsKept(bool takenOffFirst) => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        // The camera comes with its item: the slide was on the screen, and is the old picture.
        screen.Part<Image>("OutputCameraImage").Source = Screen.White;
        screen.Output.ApplySession(Slide("camera", null));
        Assert.NotNull(screen.FadeLayer.Child);
        screen.Pixel();
        // The camera was on the screen, also when it is taken off just before the next item is sent.
        if (takenOffFirst) screen.Part<Image>("OutputCameraImage").Source = null;
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.True(screen.OldFrameIsEmpty);
        Screen.Wait(50);
        Assert.True(screen.Opacity < 1);
    });

    // The app's own commands. A clip that plays is unloaded before the next item is sent; one that is paused or stopped is set
    // aside, which hides it (a128). What lay under it the audience has never seen.
    [Theory]
    [InlineData("playing", "Fade")]
    [InlineData("paused", "Fade")]
    [InlineData("stopped", "Fade")]
    [InlineData("playing", "Cross")]
    [InlineData("paused", "Cross")]
    [InlineData("stopped", "Cross")]
    public void AfterAVideoItsItemsTitleIsNotTheOldPicture_AndTheChangeAfterThatKeepsTheOldFrame(string state, string item) => OnScreen(2000, screen =>
    {
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        screen.AttachMedia(bridge, playback);
        var clip = Path.Combine(_folder.FullName, "clip.avi");
        File.WriteAllBytes(clip, WhiteClip(320, 176, 150));
        var session = new LiveSessionService();
        session.SessionChanged += (_, e) => screen.Output.ApplySession(e.Snapshot);
        using var shell = MainViewModelTests.CreateSut(liveSession: session, playback: playback, seedSampleQueue: false);
        shell.LoadQueue([new LiveQueueItem("v", "HOLIDAY", LiveItemKinds.Media) { ContentPath = clip }, new LiveQueueItem("n", "next", LiveItemKinds.Notice) { Lyrics = "x" }]);
        shell.SelectedItem = shell.Queue[0];
        Screen.Wait(300);
        shell.OpenOutputCommand.Execute(null);
        Screen.Wait(200);
        shell.GoLiveCommand.Execute(null);
        Screen.Wait(300);
        if (playback.Current.State == MediaPlaybackState.Empty) playback.Load(new(clip, MediaSourceKind.File, TimeSpan.FromSeconds(5), "Video"));
        playback.Play();
        var player = (MediaElement)screen.Part<Border>("MediaHost").Child;
        for (int i = 0; i < 100 && !player.HasVideo; i++) Screen.Wait(50);
        Assert.True(player.HasVideo, "the clip runs");
        if (state == "paused") playback.Pause(); else if (state == "stopped") playback.Stop();
        screen.WaitForTheEnd();
        var host = screen.Part<Border>("MediaHost");
        Assert.Equal(Visibility.Visible, host.Visibility);
        // (unloaded, the selected row's clip is loaded again at once, and hidden: it is not looked at by the player's source)
        bool unloaded = false, unloadedFirst = false;
        playback.PlaybackChanged += (_, e) => unloaded |= e.Snapshot.State == MediaPlaybackState.Empty;
        screen.Output.SceneChanging += (_, _) => unloadedFirst |= unloaded;
        shell.NextOutputItemCommand.Execute(null);
        Assert.Equal("next", session.Current.CurrentItemTitle);
        Assert.Equal(state == "playing", unloadedFirst);
        Assert.Equal(Visibility.Hidden, host.Visibility);
        Assert.True(screen.OldFrameIsEmpty);

        // The clip has gone: what is on the screen now is the next change's old frame again.
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("deck", Screen.Red));
        Assert.False(screen.OldFrameIsEmpty);

        // Back on the clip's row: the old frame is what was on the screen last.
        screen.WaitForTheEnd();
        shell.PreviousOutputItemCommand.Execute(null);
        Assert.Equal("v", session.Current.CurrentItemId);
        Assert.Equal(Visibility.Visible, host.Visibility);
        Assert.False(screen.OldFrameIsEmpty);
        var old = screen.Pixel(3, 3);
        Assert.True(old is { R: > 150, G: < 90, B: < 60 }, $"{old}");
    }, item: item);

    // From a slide to a clip the slide is what was on the screen; a sound without a picture hides no slide.
    [Theory]
    [InlineData("clip.avi")]
    [InlineData("sound.wav")]
    public void ALoadedClipThatIsNotOnTheScreenYetAndASoundKeepTheOldSlide(string name) => OnScreen(2000, screen =>
    {
        var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        screen.AttachMedia(bridge, playback);
        var file = Path.Combine(_folder.FullName, name);
        File.WriteAllBytes(file, name == "clip.avi" ? WhiteClip(320, 176, 30) : Silence());
        // (A busy PC can let a frame through between the play and the next slide: then the clip's black is on the screen. Once more.)
        bool drawn = false;
        EventHandler frame = (_, _) => drawn = true;
        for (int i = 0; i < 10; i++)
        {
            playback.Unload();
            screen.Output.ApplySession(Slide("a", Screen.Red));
            screen.WaitForTheEnd();
            drawn = false;
            CompositionTarget.Rendering += frame;
            playback.Load(new(file, MediaSourceKind.File, TimeSpan.FromSeconds(1), "Media"));
            playback.Play();
            if (name == "sound.wav") Screen.Wait(500);
            screen.Output.ApplySession(Slide("b", null));
            CompositionTarget.Rendering -= frame;
            if (name == "sound.wav" || !drawn) break;
        }
        Assert.NotNull(screen.FadeLayer.Child);
        Assert.True(screen.Pixel() is { R: > 200, G: < 60 });
    });

    // An uncompressed AVI: every Windows plays it.
    private static byte[] WhiteClip(int w, int h, int n)
    {
        int size = w * h * 3;
        using var file = new MemoryStream();
        using var b = new BinaryWriter(file);
        void Text(string text) => b.Write(System.Text.Encoding.ASCII.GetBytes(text));
        void Numbers(params int[] numbers) { foreach (int number in numbers) b.Write(number); }
        int movi = 4 + n * (8 + size), hdrl = 4 + 8 + 56 + 8 + 4 + 8 + 56 + 8 + 40;
        Text("RIFF"); Numbers(4 + 8 + hdrl + 8 + movi + 8 + 16 * n); Text("AVI LIST"); Numbers(hdrl);
        Text("hdrlavih"); Numbers(56, 33333, size * 30, 0, 0x10, n, 0, 1, size, w, h, 0, 0, 0, 0);
        Text("LIST"); Numbers(4 + 8 + 56 + 8 + 40); Text("strlstrh"); Numbers(56); Text("vidsDIB "); Numbers(0, 0, 0, 1, 30, 0, n, size, -1, size, 0, w | h << 16);
        Text("strf"); Numbers(40, 40, w, h, 1 | 24 << 16, 0, size, 0, 0, 0, 0);
        Text("LIST"); Numbers(movi); Text("movi");
        var white = new byte[size];
        Array.Fill(white, (byte)255);
        for (int i = 0; i < n; i++) { Text("00db"); Numbers(size); b.Write(white); }
        Text("idx1"); Numbers(16 * n);
        for (int i = 0; i < n; i++) { Text("00db"); Numbers(0x10, 4 + i * (8 + size), size); }
        b.Flush();
        return file.ToArray();
    }

    private static byte[] Silence()
    {
        const int Bytes = 16000;
        using var file = new MemoryStream();
        using var b = new BinaryWriter(file);
        void Text(string text) => b.Write(System.Text.Encoding.ASCII.GetBytes(text));
        Text("RIFF"); b.Write(36 + Bytes); Text("WAVEfmt "); b.Write(16); b.Write((short)1); b.Write((short)1); b.Write(8000); b.Write(16000); b.Write((short)2); b.Write((short)16);
        Text("data"); b.Write(Bytes); b.Write(new byte[Bytes]);
        b.Flush();
        return file.ToArray();
    }

    [Theory]
    [InlineData("Cross")]
    [InlineData("BowTie")]
    [InlineData("Heart")]
    public void TheConcaveShapesKeepTheOldSlideBehindTheNewOne(string name) => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.Equal(Colors.Red, screen.Pixel(3, 3)); // the old slide, not the new one
        Assert.NotNull(screen.Part<Image>("PreviousLayer").Source);
        screen.WaitForTheEnd();
        Assert.Equal(Colors.Blue, screen.Pixel(3, 3));
        Assert.True(screen.OldFrameIsEmpty);
    }, item: "None", slide: name == "BowTie" ? BowTieName : name);

    private static readonly string BowTieName = new TransitionEffectService().GetDisplayName(TransitionEffectKind.BowTie);
}
