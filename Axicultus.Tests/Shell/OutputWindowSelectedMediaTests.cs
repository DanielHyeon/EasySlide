using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a128: a media row that is only selected is loaded for a fast start, and the audience's screen does not show it. The real
// view model, playback service, bridge and output window (never shown); the files are placeholders and nothing is pumped, so
// no player opens them.
[Collection("WPF Application")]
public sealed class OutputWindowSelectedMediaTests : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("a128");

    public void Dispose() => _folder.Delete(recursive: true);

    private sealed class Screen : IDisposable
    {
        private readonly AttachableMediaPlaybackBackend _bridge = new();
        public MediaPlaybackService Playback { get; }
        public LiveSessionService Session { get; } = new();
        public OutputWindowViewModel Scene { get; } = new();
        public OutputWindow Window { get; private set; } = null!;
        public MainViewModel Vm { get; }
        public LiveQueueItem Song { get; } = new("song", "Song", LiveItemKinds.Song) { Lyrics = "one" };
        public LiveQueueItem Song2 { get; } = new("song2", "Second", LiveItemKinds.Song) { Lyrics = "two" };
        public LiveQueueItem Clip { get; }
        public LiveQueueItem Clip2 { get; }
        public LiveQueueItem Mp3 { get; }

        public Screen(string folder, bool attach = true)
        {
            LiveQueueItem Media(string name)
            {
                string file = Path.Combine(folder, name);
                File.WriteAllText(file, "placeholder");
                return new(name, name, LiveItemKinds.Media) { ContentPath = file };
            }
            (Clip, Clip2, Mp3) = (Media("clip.avi"), Media("clip2.avi"), Media("sound.mp3"));
            Playback = new MediaPlaybackService(_bridge);
            Session.SessionChanged += (_, e) => Scene.ApplySession(e.Snapshot);
            if (attach) Open();
            Vm = MainViewModelTests.CreateSut(liveSession: Session, playback: Playback, seedSampleQueue: false);
            Vm.LoadQueue([Song, Clip, Mp3, Clip2, Song2]);
            Vm.OpenOutputCommand.Execute(null);
        }

        public void Open()
        {
            Window = new OutputWindow(); // (in the order of the app: the factory, then OutputWindowHost)
            Window.AttachMedia(_bridge, Playback);
            Window.Bind(Scene);
        }

        public void GoLive(LiveQueueItem row)
        {
            Vm.SelectedItem = row;
            Vm.GoLiveCommand.Execute(null);
            Session.Current.CurrentItemId.Should().Be(row.Id);
        }

        // The media player (or the picture of its DirectShow way) lies over the content.
        public bool ClipIsSeen => (Window.Scene.OutputMediaElement.Source is not null && Seen(Window.Scene.OutputMediaElement)) || (Window.Scene.OutputCameraImage.Source is not null && Seen(Window.Scene.OutputCameraImage));

        private bool Seen(FrameworkElement part)
        {
            for (FrameworkElement? at = part; at is not null && at != Window; at = at.Parent as FrameworkElement)
                if (at.Visibility != Visibility.Visible) return false;
            return true;
        }

        public void Dispose()
        {
            Playback.Unload();
            Window.Close();
            Vm.Dispose();
            Playback.Dispose();
        }
    }

    private void Run(Action<Screen> test, bool attach = true) => StaHelper.RunOnSta(() =>
    {
        using var screen = new Screen(_folder.FullName, attach);
        test(screen);
    });

    [Theory]
    [InlineData("video")]
    [InlineData("mp3")]
    public void ARowOnlySelected_IsLoadedAndNotSeen(string kind) => Run(s =>
    {
        s.GoLive(s.Song);

        s.Vm.SelectedItem = kind == "mp3" ? s.Mp3 : s.Clip;

        s.Playback.Current.State.Should().Be(MediaPlaybackState.Ready, "the clip is ready for the play button");
        s.Window.Scene.OutputMediaElement.Source.Should().NotBeNull();
        s.ClipIsSeen.Should().BeFalse("the song stays on the audience's screen");
    });

    [Fact]
    public void PlayingTheSelectedClip_ShowsItAtOnce() => Run(s =>
    {
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;
        var loaded = s.Window.Scene.OutputMediaElement.Source;

        s.Vm.Media.PlayPauseCommand.Execute(null);

        s.ClipIsSeen.Should().BeTrue();
        s.Window.Scene.OutputMediaElement.Source.Should().BeSameAs(loaded, "the clip loaded at the selection plays, it is not loaded again");
    });

    [Fact]
    public void AClipSelectedAndLeftAgain_IsNeverSeen() => Run(s =>
    {
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;
        s.Vm.SelectedItem = s.Clip2;
        s.ClipIsSeen.Should().BeFalse();
        s.Vm.SelectedItem = s.Song2;
        s.ClipIsSeen.Should().BeFalse();
        s.Window.Scene.OutputMediaElement.Source.Should().BeNull();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UnderBlackAndClear_AndAfterThem_TheSelectedClipIsNotSeen(bool black) => Run(s =>
    {
        s.GoLive(s.Song);
        var command = black ? s.Vm.ToggleOutputBlackCommand : s.Vm.ToggleOutputClearCommand;
        command.Execute(null);
        s.Session.Current.State.Should().Be(LiveState.Hidden);

        s.Vm.SelectedItem = s.Clip;
        s.ClipIsSeen.Should().BeFalse();

        command.Execute(null);
        s.Session.Current.State.Should().Be(LiveState.Active);
        s.ClipIsSeen.Should().BeFalse("the song comes back, not the clip");
    });

    [Fact]
    public void TheNextLiveItem_IsNotCoveredByTheSelectedClip() => Run(s =>
    {
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;

        s.Session.GoLive(s.Song2, "Display 2");

        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void WithNoShow_TheSelectedClipIsNotSeen() => Run(s =>
    {
        s.Vm.SelectedItem = s.Clip;
        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void AWindowThatOpensAfterTheSelection_DoesNotShowTheClip() => Run(s =>
    {
        s.Vm.SelectedItem = s.Clip;
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Ready);

        s.Open();

        s.Window.Scene.OutputMediaElement.Source.Should().NotBeNull();
        s.ClipIsSeen.Should().BeFalse();
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
    }, attach: false);

    [Fact]
    public void ASelectedClipThatCannotBeOpened_IsNotSeen() => Run(s =>
    {
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;
        s.Playback.ReportFileFailure(s.Clip.ContentPath!, new InvalidOperationException("no codec"));
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Failed);
        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void AClipThatFailsWhilePlaying_GivesTheLiveItemBack() => Run(s =>
    {
        s.Session.GoLive(s.Song2 with { ContentPath = "words.txt" }, "Display 2");
        s.Vm.SelectedItem = s.Clip;
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
        s.Playback.ReportFileFailure(s.Clip.ContentPath!, new InvalidOperationException("broken"));
        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void AFileThatOpensTheDirectShowWay_IsNotSeenBeforePlayEither() => Run(s =>
    {
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;
        // DirectShowVideo puts its (black) picture there when the file opens, which is after the selection.
        s.Window.Scene.OutputCameraImage.Source = Pixel();
        s.ClipIsSeen.Should().BeFalse();
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AClipThatPlaysOrIsPaused_StaysWhenAnotherRowIsSelected(bool paused) => Run(s =>
    {
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;
        s.Vm.Media.PlayPauseCommand.Execute(null);
        if (paused) s.Vm.Media.PlayPauseCommand.Execute(null);
        var loaded = s.Window.Scene.OutputMediaElement.Source;

        foreach (var row in new[] { s.Clip2, s.Mp3, s.Song2 })
        {
            s.Vm.SelectedItem = row;
            s.Playback.Current.State.Should().Be(paused ? MediaPlaybackState.Paused : MediaPlaybackState.Playing);
            s.Window.Scene.OutputMediaElement.Source.Should().BeSameAs(loaded);
            s.ClipIsSeen.Should().BeTrue();
        }
    });

    [Fact]
    public void AClipSentLive_IsOnTheScreenBeforePlay_AsBefore() => Run(s =>
    {
        s.GoLive(s.Song);
        s.GoLive(s.Clip);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Ready);
        s.ClipIsSeen.Should().BeTrue("the row was sent: its player is on the screen, not its title");
    });

    // The live item is a media row itself, and what it left on the screen: nothing of another clip that is only selected.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASoundRowLive_ItsTitleIsNotCoveredByASelectedClip(bool played) => Run(s =>
    {
        s.GoLive(s.Mp3);
        if (played)
        {
            s.Vm.Media.PlayPauseCommand.Execute(null);
            s.Vm.Media.StopCommand.Execute(null);
        }
        s.Vm.SelectedItem = s.Clip;
        s.Playback.Current.Source.Should().Be(s.Clip.ContentPath);
        s.ClipIsSeen.Should().BeFalse();
        s.Vm.ToggleOutputBlackCommand.Execute(null);
        s.Vm.ToggleOutputBlackCommand.Execute(null);
        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void AClipLiveAndTakenDown_ANewSelectionDoesNotCoverItsTitle() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Vm.SelectedItem = s.Song;
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Empty);
        s.Vm.SelectedItem = s.Clip;
        s.ClipIsSeen.Should().BeFalse("its own row is only selected again");
        s.Vm.SelectedItem = s.Clip2;
        s.ClipIsSeen.Should().BeFalse();

        s.GoLive(s.Clip2);
        s.ClipIsSeen.Should().BeTrue("now it is sent");
    });

    [Fact]
    public void AClipLiveAndNotPlayed_StaysBlackWhenAnotherClipIsSelected() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Vm.SelectedItem = s.Clip2;
        s.ClipIsSeen.Should().BeTrue("the screen was black and stays black");
        s.Session.GoLive(s.Song, "Display 2");
        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void AClipLiveAndStopped_StaysOnTheScreen() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Vm.Media.StopCommand.Execute(null);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Stopped);
        s.ClipIsSeen.Should().BeTrue();
    });

    [Fact]
    public void StopOnASelectedClipThatNeverPlayed_DoesNotShowIt() => Run(s =>
    {
        s.Vm.SelectedItem = s.Clip;
        s.Vm.Media.StopCommand.Execute(null);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Stopped);
        s.ClipIsSeen.Should().BeFalse();

        s.GoLive(s.Clip);
        s.ClipIsSeen.Should().BeTrue("now it is sent");
    });

    [Fact]
    public void AWindowThatOpensOnALiveClip_ShowsIt() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Open();
        s.ClipIsSeen.Should().BeFalse("the window has no scene yet");
        s.Session.Refresh();
        s.ClipIsSeen.Should().BeTrue();
    }, attach: false);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACrossTransition_KeepsTheOldPicture_UnlessAClipIsOnTheScreen(bool plays) => Run(s =>
    {
        s.GoLive(s.Song);
        s.Scene.ContentTransitionKind = LyricsTransitionKind.Cross;
        s.Scene.ContentFadeDuration = TimeSpan.FromSeconds(1);
        var root = (FrameworkElement)s.Window.Content;
        root.Measure(new Size(640, 360));
        root.Arrange(new Rect(0, 0, 640, 360));
        s.Vm.SelectedItem = s.Clip;
        if (plays) s.Vm.Media.PlayPauseCommand.Execute(null);

        s.Session.GoLive(s.Song2, "Display 2");

        (s.Window.Scene.PreviousLayer.Source is not null).Should().Be(!plays);
    });

    private static BitmapSource Pixel() => BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr24, null, new byte[4], 4);
}
