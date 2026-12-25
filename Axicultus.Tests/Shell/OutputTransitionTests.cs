using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Axicultus.Wpf.Controls;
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
    private sealed class Screen : IDisposable
    {
        public static readonly ImageSource Red = Fill(Colors.Red), Blue = Fill(Colors.Blue), White = Fill(Colors.White);
        private readonly OutputWindow _window = new();
        private readonly Grid _root;
        private readonly HwndSource _source;
        public OutputWindowViewModel Output { get; }

        public Screen(OutputWindowViewModel output)
        {
            Output = output;
            output.ApplyOutput(new(true, null, new(0, 0, 320, 180, false)));
            _window.Bind(output);
            _root = (Grid)_window.Content;
            _window.Content = null; // in a hidden native window, never on the screen
            _root.DataContext = output;
            _source = new HwndSource(new HwndSourceParameters("a124", 320, 180) { WindowStyle = unchecked((int)0x80000000) }) { SizeToContent = SizeToContent.Manual, RootVisual = _root };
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
        public bool OldFrameIsEmpty => Part<Image>("PreviousLayer").Source is null && Part<Decorator>("FadeLayer")?.Child is null;

        // A RenderTargetBitmap can draw an Image as it was before the last frame: one frame is let through first.
        private void NextFrame()
        {
            var frame = new DispatcherFrame();
            EventHandler rendered = (_, _) => frame.Continue = false;
            CompositionTarget.Rendering += rendered;
            Dispatcher.PushFrame(frame);
            CompositionTarget.Rendering -= rendered;
        }

        public Color Pixel(int x = 160, int y = 90)
        {
            NextFrame();
            NextFrame();
            var picture = VisualRenderHarness.RenderToBitmap(_root, 320, 180);
            var p = new byte[4];
            picture.CopyPixels(new Int32Rect(x, y, 1, 1), p, 4, 0);
            return Color.FromRgb(p[2], p[1], p[0]);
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

    private void OnScreen(int fadeMs, Action<Screen> test, string? item = null, string? slide = null) => StaHelper.RunOnSta(() =>
    {
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, unchecked((int)0xFF00FF00));
        _settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, false);
        _settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, false); // the slides fill the screen
        _settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, fadeMs);
        if (item != null) _settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, item);
        if (slide != null) _settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, slide);
        using var output = CreateOutput();
        using var screen = new Screen(output);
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

    [Fact]
    public void AnotherStepDuringAFadeGoesOnFromWhatIsOnTheScreenAndEndsAtTheLastSlide() => OnScreen(1000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Color before = default;
        for (int i = 0; i < 60 && before.B < 60; i++) { Screen.Wait(20); before = screen.Pixel(); }
        before = screen.Pixel();
        Assert.InRange(before.B, 60, 250);

        screen.Output.ApplySession(Slide("a", Screen.White));
        var after = screen.Pixel();
        Assert.InRange(after.R - before.R, -25, 25); // no jump: the fade starts at the mixed picture
        Assert.InRange(after.B - before.B, -25, 25);
        screen.WaitForTheEnd();
        Assert.Equal(Colors.White, screen.Pixel());
        Assert.True(screen.OldFrameIsEmpty);
    });

    // Copying the screen blocks the app for over 100 ms at 2560x1440: a slide alone is not copied, text over it is.
    [Fact]
    public void TheOldFrameOfASlideIsItsOwnPicture_NotACopyOfTheScreen() => OnScreen(2000, screen =>
    {
        // (the text of an item before it is hidden, and is no reason to copy)
        screen.Output.ApplySession(new LiveSessionSnapshot(LiveState.Active, "song", "Display 2", false, LiveItemKinds.Song, CurrentItemId: "song", CurrentItemBodyText: "text"));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.IsType<Grid>(screen.Part<Decorator>("FadeLayer").Child);
        Assert.True(screen.Pixel() is { R: > 200, G: 0 });
        screen.Output.ApplySession(Slide("a", Screen.White)); // during the fade: what is mixed on the screen
        Assert.IsType<Image>(screen.Part<Decorator>("FadeLayer").Child);
    });

    [Fact]
    public void AFadeFromATextKeepsTheText() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(new LiveSessionSnapshot(LiveState.Active, "song", "Display 2", false, LiveItemKinds.Song, CurrentItemId: "song", CurrentItemBodyText: "text"));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Red));
        Assert.IsType<Image>(screen.Part<Decorator>("FadeLayer").Child);
        screen.WaitForTheEnd();
        Assert.Equal(Colors.Red, screen.Pixel());
    });

    // The app can publish a slide twice before the next frame (the picture, then its list state).
    [Fact]
    public void TwoChangesBeforeTheNextFrameStillFadeFromTheSlideOnTheScreen() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        var old = screen.Part<Decorator>("FadeLayer").Child;
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.Same(old, screen.Part<Decorator>("FadeLayer").Child);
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
    public void ACutDuringAFadeEndsTheFade() => OnScreen(3000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        Screen.Wait(50);
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.Equal(Colors.Blue, screen.Pixel());
        Assert.True(screen.OldFrameIsEmpty);
    }, item: "Fade", slide: "None");

    [Theory]
    [InlineData("black")]
    [InlineData("hidden")]
    [InlineData("cleared")]
    [InlineData("off")]
    public void HidingTheScreenOrEndingTheShowLeavesNoOldPicture(string how) => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        Screen.Wait(100);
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
    [Fact]
    public void AFadeWithALiveCameraKeepsNoOldFrame() => OnScreen(2000, screen =>
    {
        screen.Output.ApplySession(Slide("a", Screen.Red));
        screen.WaitForTheEnd();
        screen.Part<Image>("OutputCameraImage").Source = Screen.White;
        screen.Output.ApplySession(Slide("a", Screen.Blue));
        Assert.True(screen.OldFrameIsEmpty);
        Screen.Wait(50);
        Assert.True(screen.Opacity < 1);
    });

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
