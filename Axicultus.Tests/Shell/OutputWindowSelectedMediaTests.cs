using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
        public LiveQueueItem ClipAgain { get; } // another row of the clip's file, its path written in capitals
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
            ClipAgain = Clip with { Id = "again", Title = "again", ContentPath = Clip.ContentPath!.ToUpperInvariant() };
            Playback = new MediaPlaybackService(_bridge);
            Session.SessionChanged += (_, e) => Scene.ApplySession(e.Snapshot);
            if (attach) Open();
            Vm = MainViewModelTests.CreateSut(liveSession: Session, playback: Playback, seedSampleQueue: false);
            Vm.LoadQueue([Song, Clip, Mp3, Clip2, Song2, ClipAgain]);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClipLiveAndNotPlayed_OrStopped_GivesWayToItsTitleWhenAnotherClipIsSelected(bool played) => Run(s =>
    {
        s.GoLive(s.Clip);
        if (played) PlayAndStop(s);
        s.Vm.SelectedItem = s.Clip2;
        s.ClipIsSeen.Should().BeFalse("the one player holds the selected clip now, and that is nobody's to see");
    });

    // Review finding 1: the live clip was taken down, and its row, or another row of its file, is only selected again.
    [Theory]
    [InlineData("black", false)]
    [InlineData("clear", false)]
    [InlineData("refresh", false)]
    [InlineData("refresh command", false)]
    [InlineData("lyrics alert", false)]
    [InlineData("reference alert", false)]
    [InlineData("output move", false)]
    [InlineData("black", true)]
    [InlineData("lyrics alert", true)]
    public void AClipTakenDownAndOnlySelectedAgain_StaysHiddenAtEverySceneChange(string change, bool otherRow) => Run(s =>
    {
        s.GoLive(s.Clip);
        if (!otherRow) PlayAndStop(s);
        s.Vm.SelectedItem = s.Song;
        s.Vm.SelectedItem = otherRow ? s.ClipAgain : s.Clip;
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Ready);
        s.ClipIsSeen.Should().BeFalse();
        var seen = new List<bool>();
        s.Scene.SceneChanged += (_, _) => seen.Add(s.ClipIsSeen);
        switch (change)
        {
            case "black": s.Vm.ToggleOutputBlackCommand.Execute(null); s.Vm.ToggleOutputBlackCommand.Execute(null); break;
            case "clear": s.Vm.ToggleOutputClearCommand.Execute(null); s.Vm.ToggleOutputClearCommand.Execute(null); break;
            case "refresh": s.Session.Refresh(); break;
            case "refresh command": s.Vm.RefreshOutputCommand.Execute(null); break;
            case "lyrics alert": s.Session.SetLyricsAlertMessage("car 1234"); break;
            case "reference alert": s.Session.SetReferenceAlert(true, "x"); break;
            case "output move": s.Scene.ApplyOutput(s.Scene.Output); break;
        }
        seen.Should().NotBeEmpty().And.NotContain(true);
        s.ClipIsSeen.Should().BeFalse();
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
    });

    [Fact]
    public void TheLiveRowSentAgainAfterItWasTakenDown_ShowsItsClip() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Vm.SelectedItem = s.Song;
        s.Vm.SelectedItem = s.Clip;
        s.ClipIsSeen.Should().BeFalse();
        s.GoLive(s.Clip);
        s.ClipIsSeen.Should().BeTrue();
    });

    [Fact]
    public void TheLiveRowSentAgainUnderBlackAfterItWasTakenDown_ShowsItsClip() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Vm.SelectedItem = s.Song;
        s.Vm.SelectedItem = s.Clip;
        s.Vm.ToggleOutputBlackCommand.Execute(null);
        s.Vm.CopyPreviewToOutputCommand.Execute(null);
        s.Vm.ToggleOutputBlackCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
    });

    [Fact]
    public void TheLiveRowPlayedAgainAfterItWasTakenDown_KeepsItsStillPicture() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Vm.SelectedItem = s.Song;
        s.Vm.SelectedItem = s.Clip;
        PlayAndStop(s);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Stopped);
        s.ClipIsSeen.Should().BeTrue();
    });

    // Review finding 2: the output moves on with its own keys, and the clip's row stays selected.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheOutputMovesToAnotherItem_TheClipThatStoppedOrNeverPlayedGoes(bool played) => Run(s =>
    {
        s.GoLive(s.Clip);
        if (played) PlayAndStop(s);
        s.ClipIsSeen.Should().BeTrue();

        s.Vm.PreviousOutputItemCommand.Execute(null);
        s.Session.Current.CurrentItemId.Should().Be(s.Song.Id);
        s.Vm.SelectedItem.Should().Be(s.Clip);
        s.ClipIsSeen.Should().BeFalse("the song is live");

        s.Vm.NextOutputItemCommand.Execute(null);
        s.Session.Current.CurrentItemId.Should().Be(s.Clip.Id);
        s.ClipIsSeen.Should().BeTrue("its row is live again");

        s.Vm.NextOutputItemCommand.Execute(null);
        s.Session.Current.CurrentItemId.Should().Be(s.Mp3.Id);
        s.ClipIsSeen.Should().BeFalse("the sound row's title stands there");
    });

    [Fact]
    public void AClipTriedAndStoppedWithNoShow_DoesNotCoverTheSongSentThen() => Run(s =>
    {
        s.Vm.SelectedItem = s.Clip;
        PlayAndStop(s);
        s.Session.GoLive(s.Song2, "Display 2");
        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void AClipThatPlaysAndIsSentThen_KeepsItsStillPicture() => Run(s =>
    {
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.GoLive(s.Clip);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        s.Vm.Media.StopCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
    });

    [Fact]
    public void AnotherRowOfTheLiveClipsFile_ChangesNothingWhenSelected_AndShowsItWhenSent() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Vm.SelectedItem = s.ClipAgain;
        s.ClipIsSeen.Should().BeTrue("the same file is loaded again");
        s.GoLive(s.ClipAgain);
        s.ClipIsSeen.Should().BeTrue();
    });

    // Review finding 4: a sound row is live, its title is the picture.
    [Fact]
    public void ASoundRowLive_AFailedClipDoesNotCoverItsTitle() => Run(s =>
    {
        s.GoLive(s.Mp3);
        s.Vm.SelectedItem = s.Clip;
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Playback.ReportFileFailure(s.Clip.ContentPath!, new InvalidOperationException("broken"));
        s.ClipIsSeen.Should().BeFalse();
        s.Vm.SelectedItem = s.Clip2;
        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void ASoundFileThatOpensTheDirectShowWay_HasNoPictureOverItsTitle() => Run(s =>
    {
        s.GoLive(s.Mp3);
        s.Window.Scene.OutputCameraImage.Source = Pixel();
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void ASongThatNamesTheClipsFile_IsNotCoveredByIt() => Run(s =>
    {
        s.Vm.LoadQueue([s.Clip, s.Song with { ContentPath = s.Clip.ContentPath }]);
        s.GoLive(s.Clip);
        s.Vm.NextOutputItemCommand.Execute(null);
        s.Session.Current.CurrentItemId.Should().Be(s.Song.Id);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Ready);
        s.ClipIsSeen.Should().BeFalse("its words are live");
    });

    [Fact]
    public void AHiddenClipKeepsItsRoom() => Run(s =>
    {
        s.Vm.SelectedItem = s.Clip;
        (s.Window.Scene.MediaHost.Visibility, s.Window.Scene.OutputCameraImage.Visibility).Should().Be((Visibility.Hidden, Visibility.Hidden),
            "a collapsed player would be laid out only when play is pressed");
    });

    private static void PlayAndStop(Screen s)
    {
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Vm.Media.StopCommand.Execute(null);
    }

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

    // (a real clip that runs, and frames let through: a124 knows from the frames what was on the screen)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACrossTransition_KeepsTheOldPicture_UnlessAClipIsOnTheScreen(bool plays) => Run(s =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        s.GoLive(s.Song);
        s.Scene.ContentTransitionKind = LyricsTransitionKind.Cross;
        s.Scene.ContentFadeDuration = TimeSpan.FromSeconds(1);
        var root = (FrameworkElement)s.Window.Content;
        root.Measure(new Size(640, 360));
        root.Arrange(new Rect(0, 0, 640, 360));
        File.WriteAllBytes(s.Clip.ContentPath!, WhiteClip(320, 176, 150));
        s.Vm.SelectedItem = s.Clip;
        var player = s.Window.Scene.OutputMediaElement;
        for (var end = DateTime.UtcNow.AddSeconds(10); !player.HasVideo && DateTime.UtcNow < end;) Frame();
        player.HasVideo.Should().BeTrue("the clip is open");
        if (plays) s.Vm.Media.PlayPauseCommand.Execute(null);
        Frame();
        Frame();

        s.Session.GoLive(s.Song2, "Display 2");

        (s.Window.Scene.PreviousLayer.Source is not null).Should().Be(!plays);
    });

    private static void Frame()
    {
        var frame = new DispatcherFrame();
        void Drawn(object? sender, EventArgs e) => frame.Continue = false;
        CompositionTarget.Rendering += Drawn;
        Dispatcher.PushFrame(frame);
        CompositionTarget.Rendering -= Drawn;
    }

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

    private static BitmapSource Pixel() => BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr24, null, new byte[4], 4);
}
