using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Localization;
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

    // (Windows' player lets go of a closed file a moment later, on a thread of its own.)
    public void Dispose()
    {
        for (int i = 0; ; i++)
        {
            try { _folder.Delete(recursive: true); return; }
            catch (IOException) when (i < 50) { Thread.Sleep(100); }
        }
    }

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
                // (a real one: a player that is told to let go of rubbish while it opens it can end the whole test run)
                if (name.EndsWith(".avi")) File.WriteAllBytes(file, WhiteClip(64, 48, 150)); else File.WriteAllText(file, "placeholder");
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
        public bool ClipIsSeen => PlayerIsDone() && (Window.Scene.OutputMediaElement.Source is not null && Seen(Window.Scene.OutputMediaElement)) || (Window.Scene.OutputCameraImage.Source is not null && Seen(Window.Scene.OutputCameraImage));

        // As if the player had just opened or refused the file that was given up: these tests let no time pass.
        public bool PlayerIsDone()
        {
            typeof(WpfMediaElementPlaybackBackend).GetMethod("LetGo", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Backend, null);
            return true;
        }

        public void IsStillOpening() => typeof(WpfMediaElementPlaybackBackend).GetField("_opening", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Backend, true);

        private object Backend => typeof(OutputWindow).GetField("_backend", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Window)!;

        private bool Seen(FrameworkElement part)
        {
            for (FrameworkElement? at = part; at is not null && at != Window; at = at.Parent as FrameworkElement)
                if (at.Visibility != Visibility.Visible) return false;
            return true;
        }

        public void Dispose()
        {
            Playback.Unload();
            PlayerIsDone();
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
        s.Window.Scene.OutputMediaElement.Source.Should().BeSameAs(loaded, "it is the selected clip");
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
    public void AClipSentLive_PlaysOnTheScreenAtOnce() => Run(s =>
    {
        s.GoLive(s.Song);
        s.GoLive(s.Clip);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        s.ClipIsSeen.Should().BeTrue("the row was sent: its player is on the screen, not its title");
    });

    // The live item is a media row itself, and what it left on the screen: nothing of another clip that is only selected.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASoundRowLive_ItsTitleIsNotCoveredByASelectedClip(bool ended) => Run(s =>
    {
        s.GoLive(s.Mp3);
        if (ended) s.Playback.ReportFileEnded(s.Mp3.ContentPath!); else s.Vm.Media.StopCommand.Execute(null);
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
        TakeDown(s);
        s.Vm.SelectedItem = s.Clip;
        s.ClipIsSeen.Should().BeFalse("its own row is only selected again");
        s.Vm.SelectedItem = s.Clip2;
        s.ClipIsSeen.Should().BeFalse();

        s.GoLive(s.Clip2);
        s.ClipIsSeen.Should().BeTrue("now it is sent");
    });

    // The one player goes to another clip, played over the live row and stopped; that clip's row stays selected.
    private static void TakeDown(Screen s)
    {
        s.Vm.Media.StopCommand.Execute(null);
        s.Vm.SelectedItem = s.Clip2;
        s.Vm.Media.PagePlayCommand.Execute(null);
        s.Playback.Current.Source.Should().Be(s.Clip2.ContentPath);
        s.Vm.Media.StopCommand.Execute(null);
        s.ClipIsSeen.Should().BeFalse();
    }

    // The user, 2026-12-26: a row that is only selected takes nothing from the audience's screen, and a row that was left comes back.
    [Theory]
    [InlineData(MediaPlaybackState.Playing)]
    [InlineData(MediaPlaybackState.Stopped)]
    [InlineData(MediaPlaybackState.Paused)]
    public void ASentVideo_StaysOnTheScreen_WhateverIsSelected(MediaPlaybackState state) => Run(s =>
    {
        string deck = Path.Combine(_folder.FullName, "deck.pptx");
        File.WriteAllText(deck, "deck");
        SendIn(s, state);
        var open = s.Window.Scene.OutputMediaElement.Source;
        void Stays(string what)
        {
            s.ClipIsSeen.Should().BeTrue(what);
            s.Window.Scene.OutputMediaElement.Source.Should().BeSameAs(open, what);
            s.Playback.Current.Source.Should().Be(s.Clip.ContentPath, what);
            s.Playback.Current.State.Should().Be(state, what);
        }

        foreach (var row in new[] { s.Song2, new LiveQueueItem("deck", "Deck", LiveItemKinds.PowerPoint) { ContentPath = deck }, s.Clip2, s.Mp3, s.ClipAgain, s.Clip, null })
        {
            s.Vm.SelectedItem = row;
            Stays(row?.Title ?? "nothing");
        }
        s.Vm.PreviewMediaSource(s.Clip2.ContentPath!);
        Stays("a file of the media list");
    });

    private static void SendIn(Screen s, MediaPlaybackState state)
    {
        s.GoLive(s.Clip);
        if (state == MediaPlaybackState.Stopped) s.Vm.Media.StopCommand.Execute(null);
        if (state == MediaPlaybackState.Paused) s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Playback.Current.State.Should().Be(state);
    }

    // The media page is about the selected clip while the live one keeps the player, and its play button plays that one.
    [Theory]
    [InlineData(MediaPlaybackState.Stopped, "video")]
    [InlineData(MediaPlaybackState.Stopped, "video, from its start")]
    [InlineData(MediaPlaybackState.Stopped, "sound")]
    [InlineData(MediaPlaybackState.Stopped, "file of the media list")]
    public void TheSelectedClip_IsPlayedByThePage_InPlaceOfTheLiveOneThatStandsStill(MediaPlaybackState state, string what) => Run(s =>
    {
        SendIn(s, state);
        s.Playback.ReportFilePosition(s.Clip.ContentPath!, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(9));
        s.Vm.Media.PageDurationText.Should().Be("00:09");
        var row = what == "sound" ? s.Mp3 : s.Clip2;
        if (what == "file of the media list") s.Vm.PreviewMediaSource(row.ContentPath!); else s.Vm.SelectedItem = row;

        s.Vm.Media.PageSource.Should().Be(row.ContentPath);
        s.Vm.Media.PageStatusText.Should().Be(UiText.Get(nameof(MediaPlaybackViewModel), "Ready"));
        (s.Vm.Media.PagePositionText, s.Vm.Media.PageDurationText).Should().Be(("00:00", "00:00"), "its length is not read yet");
        s.Vm.Media.FastForwardCommand.CanExecute(null).Should().BeFalse("the live video's picture would move");
        s.Vm.Media.FastReverseCommand.CanExecute(null).Should().BeFalse();

        (what.EndsWith("start", StringComparison.Ordinal) ? s.Vm.Media.PageRestartCommand : s.Vm.Media.PagePlayCommand).Execute(null);

        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        s.Playback.Current.Source.Should().Be(row.ContentPath);
        s.Vm.Media.PageSource.Should().Be(row.ContentPath);
        s.ClipIsSeen.Should().Be(what != "sound");
        s.Vm.Media.FastForwardCommand.CanExecute(null).Should().BeTrue();
    });

    [Fact]
    public void WhileAnotherClipIsSelected_SpaceIsTheLiveVideos() => Run(s =>
    {
        SendIn(s, MediaPlaybackState.Stopped);
        s.Vm.SelectedItem = s.Clip2;
        s.Vm.TryHandleMediaKey(System.Windows.Input.Key.Space, false, false, false).Should().BeTrue();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        s.Playback.Current.Source.Should().Be(s.Clip.ContentPath);
        s.Vm.Media.PageSource.Should().Be(s.Clip2.ContentPath, "the page is the selected row's");
        s.Vm.Media.StopCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
        s.Vm.SelectedItem = s.Clip2;
        s.Vm.SelectedItem = s.Song;
        s.Vm.Media.PageSource.Should().Be(s.Clip.ContentPath, "a song has no clip");
        s.Vm.Media.PagePlayCommand.Execute(null);
        s.Playback.Current.Source.Should().Be(s.Clip.ContentPath);
    });

    // The everyday way: another row and back by the list, for a stopped video as for a paused one, also over a third row.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void AnotherRowSentFromTheListAndBack_ItGoesOnInTheSameFile(bool paused, bool third) => Run(s =>
    {
        RealClip(s);
        s.Vm.LoadQueue([s.Song, s.Clip, s.Song2]);
        var (player, place) = PlayAndPause(s);
        if (!paused) { s.Vm.Media.StopCommand.Execute(null); Frame(); }
        var open = player.Source;
        foreach (var other in third ? new[] { s.Song, s.Song2 } : new[] { s.Song })
        {
            s.Vm.SelectedItem = other;
            s.Vm.GoLiveCommand.Execute(null);
            Frame();
            s.ClipIsSeen.Should().BeFalse();
            s.Vm.IsVideoOnScreen.Should().BeFalse();
        }

        s.Vm.SelectedItem = s.Clip;
        s.ClipIsSeen.Should().BeFalse();
        var back = System.Diagnostics.Stopwatch.StartNew();
        s.Vm.GoLiveCommand.Execute(null);
        Frame();
        s.ClipIsSeen.Should().BeTrue();
        player.Source.Should().BeSameAs(open, "a file opened again is black");
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing, "a sent video plays at once");
        WentOnFrom(s, player, paused ? place : TimeSpan.Zero, back);
    });

    // Paused just after its return, the clip stands where it was left and no further than the time since then. Played on, it moves.
    private static void WentOnFrom(Screen s, MediaElement player, TimeSpan place, System.Diagnostics.Stopwatch back)
    {
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Paused);
        var frame = TimeSpan.FromSeconds(0.1);
        var most = place + back.Elapsed + frame;
        for (var end = DateTime.UtcNow.AddMilliseconds(400); DateTime.UtcNow < end;) Frame(); // (the player's place settles)
        player.Position.Should().BeGreaterThanOrEqualTo(place - frame).And.BeLessThan(most);

        s.Vm.Media.PlayPauseCommand.Execute(null);
        Until(() => player.Position > most).Should().BeTrue("it plays: the player's own clock moves, not only the app's word");
        s.Vm.Media.PlayPauseCommand.Execute(null);
        for (var end = DateTime.UtcNow.AddMilliseconds(400); DateTime.UtcNow < end;) Frame();
    }

    // Join review J8: the video and its mark went on after the show, and nothing would have come back for them.
    [Theory]
    [InlineData(MediaPlaybackState.Playing, "live", "end")]
    [InlineData(MediaPlaybackState.Paused, "live", "end")]
    [InlineData(MediaPlaybackState.Stopped, "song", "end")]
    [InlineData(MediaPlaybackState.Paused, "song", "end")]
    [InlineData(MediaPlaybackState.Stopped, "song", "close")]
    [InlineData(MediaPlaybackState.Paused, "song", "close")]
    [InlineData(MediaPlaybackState.Stopped, "failed", "end")]
    public void AfterTheShow_TheSentVideoIsLetGo_AndASelectionLoadsAsBefore(MediaPlaybackState state, string at, string by) => Run(s =>
    {
        SendIn(s, state);
        if (at == "song") s.GoLive(s.Song);
        if (at == "failed") s.Playback.ReportFileFailure(s.Clip.ContentPath!, new InvalidOperationException("broken"));

        (by == "end" ? s.Vm.StopLiveCommand : s.Vm.CloseOutputCommand).Execute(null);
        Until(() => !s.Vm.IsShowRunning).Should().BeTrue();

        s.Playback.Current.SentFor.Should().BeNull();
        if (at != "failed") s.Playback.Current.State.Should().Be(at == "song" ? MediaPlaybackState.Empty : MediaPlaybackState.Ready, "the selected row's own clip is loaded");
        foreach (var clip in new[] { s.Clip2, s.Clip })
        {
            s.Vm.SelectedItem = clip;
            s.Playback.Current.Source.Should().Be(clip.ContentPath);
            s.Playback.Current.State.Should().Be(MediaPlaybackState.Ready);
            s.Vm.Media.PageSource.Should().Be(clip.ContentPath);
        }
        s.Vm.SelectedItem = s.Song;
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Empty);
    });

    // J8: the row a video waits for is gone.
    [Theory]
    [InlineData("its row removed", false)]
    [InlineData("another row removed", true)]
    [InlineData("its row moved", true)]
    [InlineData("a new list", false)]
    [InlineData("the same list again", true)]
    public void AClipSetAside_WaitsOnlyWhileItsRowIsInTheList(string change, bool waits) => Run(s =>
    {
        SendIn(s, MediaPlaybackState.Stopped);
        s.GoLive(s.Song);
        switch (change)
        {
            case "its row removed": s.Vm.Queue.Remove(s.Clip); break;
            case "another row removed": s.Vm.Queue.Remove(s.Clip2); break;
            case "its row moved": s.Vm.Queue.Move(1, 3); break;
            case "a new list": s.Vm.LoadQueue([s.Song2]); break;
            default: s.Vm.LoadQueue([s.Song, s.Clip]); break;
        }
        s.Vm.IsShowRunning.Should().BeTrue();
        s.Playback.Current.State.Should().Be(waits ? MediaPlaybackState.Stopped : MediaPlaybackState.Empty);
        s.Playback.Current.SentFor.Should().Be(waits ? s.Clip.Id : null);
    });

    [Theory]
    [InlineData("its row removed")]
    [InlineData("a new list")]
    public void ALiveClipWhoseRowIsGone_StaysOnTheScreen_AndIsLetGoWithTheNextItem(string change) => Run(s =>
    {
        SendIn(s, MediaPlaybackState.Paused);
        if (change == "a new list") s.Vm.LoadQueue([s.Song]); else s.Vm.Queue.Remove(s.Clip);
        s.ClipIsSeen.Should().BeTrue("it is live");
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Paused);
        s.GoLive(s.Song);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Empty);
    });

    // Join review J2: paused over the item it plays on over, the video vanished, and Space did not bring it back.
    [Theory]
    [InlineData("a notice")]
    [InlineData("a song of its file")]
    public void AVideoThatPlaysOnOverAnotherLiveItem_StandsStillThere_WhenItIsPaused(string over) => Run(s =>
    {
        s.Vm.LoadQueue([s.Song with { ContentPath = s.Clip.ContentPath }, s.Clip]);
        s.GoLive(s.Clip);
        if (over == "a notice") s.Vm.PublishNotice("Please stand").Should().BeTrue();
        else s.Vm.PreviousOutputItemCommand.Execute(null);
        s.Session.Current.CurrentItemId.Should().NotBe(s.Clip.Id);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);

        foreach (var state in new[] { MediaPlaybackState.Paused, MediaPlaybackState.Playing })
        {
            s.Vm.IsVideoOnScreen.Should().BeTrue();
            s.Vm.TryHandleMediaKey(System.Windows.Input.Key.Space, false, false, false).Should().BeTrue();
            s.Playback.Current.State.Should().Be(state);
            s.ClipIsSeen.Should().BeTrue();
        }

        if (over != "a notice") s.Vm.NextOutputItemCommand.Execute(null); else s.GoLive(s.Clip);
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Vm.PublishNotice("Again").Should().BeTrue();
        s.ClipIsSeen.Should().BeFalse("back on its row it was its row's again, and a video that stands still is set aside");
    });

    // Join review J3: the page and its play button are the selected clip's, not those of the one that was set aside.
    [Theory]
    [InlineData(MediaPlaybackState.Stopped, "row", "song")]
    [InlineData(MediaPlaybackState.Paused, "row", "song")]
    [InlineData(MediaPlaybackState.Paused, "file", "song")]
    [InlineData(MediaPlaybackState.Paused, "row", "notice")]
    public void AClipSelectedBeforeTheLiveOneWasSetAside_IsPlayedByThePage(MediaPlaybackState state, string selected, string sent) => Run(s =>
    {
        SendIn(s, state);
        if (selected == "file") s.Vm.PreviewMediaSource(s.Clip2.ContentPath!); else s.Vm.SelectedItem = s.Clip2;
        s.Vm.Media.PageSource.Should().Be(s.Clip2.ContentPath);

        if (sent == "notice") s.Vm.PublishNotice("Please stand"); else s.Vm.PreviousOutputItemCommand.Execute(null);
        s.ClipIsSeen.Should().BeFalse();
        s.Playback.Current.Source.Should().Be(s.Clip.ContentPath, "it waits for its row until the other one is played");
        s.Vm.Media.PageSource.Should().Be(s.Clip2.ContentPath);
        s.Vm.Media.PageStatusText.Should().Be(UiText.Get(nameof(MediaPlaybackViewModel), "Ready"));

        s.Vm.Media.PagePlayCommand.Execute(null);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        s.Playback.Current.Source.Should().Be(s.Clip2.ContentPath);
    });

    [Fact]
    public void ASongSelected_WhileAClipIsSetAside_NothingWaits() => Run(s =>
    {
        SendIn(s, MediaPlaybackState.Paused);
        s.Vm.PreviousOutputItemCommand.Execute(null);
        s.Vm.Media.Waiting.Should().BeNull("its own row is the selected one");
        s.Vm.SelectedItem = s.Song2;
        s.Vm.SendToOutputAndNextCommand.Execute(null);
        s.Vm.Media.Waiting.Should().BeNull();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Paused);
    });

    // The clip that waits is another one than the player's: its own rows never wait, and it does not once it is loaded.
    [Fact]
    public void TheLoadedClipItself_DoesNotWait() => Run(s =>
    {
        SendIn(s, MediaPlaybackState.Stopped);
        s.Vm.SelectedItem = s.ClipAgain;
        s.Vm.Media.Waiting.Should().BeNull();
        s.Vm.SelectedItem = s.Clip2;
        s.Vm.Media.Waiting.Should().NotBeNull();
        s.Vm.GoLiveCommand.Execute(null);
        s.Playback.Current.Source.Should().Be(s.Clip2.ContentPath);
        s.Vm.Media.Waiting.Should().BeNull("it was sent");
        s.Playback.ReportFilePosition(s.Clip2.ContentPath!, TimeSpan.Zero, TimeSpan.FromSeconds(9));
        s.Vm.Media.PageDurationText.Should().Be("00:09");
    });

    // Played from the output panel with no show: a selection takes the player as before.
    [Fact]
    public void AClipStoppedWithNoShow_GivesThePlayerToTheNextSelection() => Run(s =>
    {
        s.Vm.SelectedItem = s.Clip;
        s.Vm.CopyPreviewToOutputCommand.Execute(null);
        s.Vm.PlayOutputMediaCommand.Execute(null);
        s.Vm.Media.StopCommand.Execute(null);
        s.Vm.IsShowRunning.Should().BeFalse();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Stopped);
        s.Vm.CloseOutputCommand.Execute(null);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Stopped, "no show ended");
        s.Vm.SelectedItem = s.Clip2;
        s.Playback.Current.Source.Should().Be(s.Clip2.ContentPath);
        s.Vm.Media.Waiting.Should().BeNull();
    });

    // The page's stop button is no way to keep it: a stopped clip over another live item is taken down (a116).
    [Fact]
    public void APausedClipSetAside_ThatIsStopped_IsLetGo() => Run(s =>
    {
        SendIn(s, MediaPlaybackState.Paused);
        s.GoLive(s.Song);
        s.Vm.Media.StopCommand.Execute(null);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Empty);
    });

    // a143: the page is the selected video's, also while the live one plays or is paused; that one has the output's strip, which leaves the
    // page alone.
    [Theory]
    [InlineData(MediaPlaybackState.Playing)]
    [InlineData(MediaPlaybackState.Paused)]
    public void AnotherVideoSelected_HasThePageAtOnce_WhileTheLiveOnePlaysOrIsPaused(MediaPlaybackState state) => Run(s =>
    {
        SendIn(s, state);
        s.Vm.SelectedItem = s.Clip2;
        s.Vm.Media.PageSource.Should().Be(s.Clip2.ContentPath);
        s.Vm.Media.PagePlayPauseSymbol.Should().Be(Axicultus.Wpf.Theme.EsIcons.MediaPlay, "it would start that one, not pause the live one");
        (s.Playback.Current.Source, s.Playback.Current.State).Should().Be((s.Clip.ContentPath, state));
        s.ClipIsSeen.Should().BeTrue();

        foreach (var next in new[] { MediaPlaybackState.Paused, MediaPlaybackState.Playing }.OrderBy(other => other == state)) // (the other state first)
        {
            s.Vm.PlayOutputMediaCommand.Execute(null);
            (s.Playback.Current.Source, s.Playback.Current.State).Should().Be((s.Clip.ContentPath, next));
            s.Vm.Media.PageSource.Should().Be(s.Clip2.ContentPath);
        }

        s.Vm.SelectedItem = s.Clip;
        s.Vm.Media.PageSource.Should().Be(s.Clip.ContentPath);
        s.Vm.SelectedItem = s.Clip2;
        s.Vm.Media.PagePlayCommand.Execute(null);
        (s.Playback.Current.Source, s.Playback.Current.State).Should().Be((s.Clip2.ContentPath, MediaPlaybackState.Playing));
        s.Vm.Media.PageSource.Should().Be(s.Clip2.ContentPath);
    });

    // a140: the clip that waits shows its length, read apart from the one player, which keeps the live video as it is.
    [Fact]
    public void AClipThatWaits_ShowsItsLength_AndTouchesNothing() => Run(s =>
    {
        RealClip(s);
        File.Copy(s.Clip.ContentPath!, s.Clip2.ContentPath!, overwrite: true);
        SendIn(s, MediaPlaybackState.Stopped);
        var (loaded, open) = (s.Playback.Current, s.Window.Scene.OutputMediaElement.Source);

        s.Vm.SelectedItem = s.Clip2;

        Until(() => s.Vm.Media.PageDurationText == "00:05").Should().BeTrue();
        s.Vm.Media.PagePositionText.Should().Be("00:00");
        s.Playback.Current.Source.Should().Be(loaded.Source);
        s.Playback.Current.State.Should().Be(loaded.State);
        s.Window.Scene.OutputMediaElement.Source.Should().BeSameAs(open);
        (s.Vm.Media.CanSeekPage, s.Vm.Media.CanSetPageVolume, s.Vm.Media.FastForwardCommand.CanExecute(null)).Should().Be((false, false, false));
        using (File.Open(s.Clip2.ContentPath!, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { } // (let go)
    });

    // The file of a video that waits for its row stays open: known, not a wish.
    [Fact]
    public void AVideoSetAside_HoldsItsFile_UntilItIsLetGo() => Run(s =>
    {
        RealClip(s);
        s.Vm.LoadQueue([s.Song, s.Clip, s.Clip2]);
        PlayAndPause(s);
        s.GoLive(s.Song);
        bool Replaced()
        {
            try { File.WriteAllBytes(s.Clip.ContentPath!, [1]); return true; }
            catch (IOException) { return false; }
        }
        Replaced().Should().BeFalse();
        s.Vm.SelectedItem = s.Clip2;
        Until(Replaced).Should().BeTrue();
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
        TakeDown(s);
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
        TakeDown(s);
        s.Vm.SelectedItem = s.Clip;
        s.ClipIsSeen.Should().BeFalse();
        s.GoLive(s.Clip);
        s.ClipIsSeen.Should().BeTrue();
    });

    [Fact]
    public void TheLiveRowSentAgainUnderBlackAfterItWasTakenDown_ShowsItsClip() => Run(s =>
    {
        s.GoLive(s.Clip);
        TakeDown(s);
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
        TakeDown(s);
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

    // (the case of a129: the clip's row in the output panel, no show yet; a deck or a song starts the show)
    [Theory]
    [InlineData(LiveItemKinds.PowerPoint, false)]
    [InlineData(LiveItemKinds.PowerPoint, true)]
    [InlineData(LiveItemKinds.Song, false)]
    [InlineData(LiveItemKinds.Song, true)]
    public void AStoppedClipOfTheOutputPanel_DoesNotCoverTheRowThatStartsTheShow(string kind, bool closeOutput) => Run(s =>
    {
        string deck = Path.Combine(_folder.FullName, "deck.pptx");
        File.WriteAllText(deck, "deck");
        s.Vm.LoadQueue([s.Clip, kind == LiveItemKinds.Song ? s.Song : new LiveQueueItem("deck", "Deck", kind) { ContentPath = deck }]);
        s.Vm.SelectedItem = s.Vm.Queue[0];
        s.Vm.CopyPreviewToOutputCommand.Execute(null);
        s.Vm.SelectedItem = s.Vm.Queue[1];
        s.Vm.PlayOutputMediaCommand.Execute(null);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        s.Vm.Media.StopCommand.Execute(null);
        if (closeOutput) s.Vm.CloseOutputCommand.Execute(null);

        s.Vm.GoLiveCommand.Execute(null);

        s.Session.Current.CurrentItemId.Should().Be(s.Vm.Queue[1].Id);
        s.ClipIsSeen.Should().BeFalse();
        s.Window.Scene.MediaHost.Visibility.Should().Be(Visibility.Hidden);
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
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void ASongThatNamesTheClipsFile_IsNotCoveredByIt() => Run(s =>
    {
        s.Vm.LoadQueue([s.Clip, s.Song with { ContentPath = s.Clip.ContentPath }]);
        s.GoLive(s.Clip);
        s.Vm.Media.StopCommand.Execute(null);
        s.Vm.NextOutputItemCommand.Execute(null);
        s.Session.Current.CurrentItemId.Should().Be(s.Song.Id);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Stopped);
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
        if (!s.Vm.Media.IsPlayingOrPaused) s.Vm.Media.PlayPauseCommand.Execute(null); // (a sent clip plays already)
        s.Vm.Media.StopCommand.Execute(null);
    }

    [Fact]
    public void AClipLiveAndStopped_StaysOnTheScreen() => Run(s =>
    {
        s.GoLive(s.Clip);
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

    // Second review, finding A: a loaded player that nobody sees sometimes failed at its first play. It holds no file.
    [Fact]
    public void ASelectedClip_IsOpenOnlyUntilItsLengthIsRead_AndPlaysFromTheChosenPlace() => Run(s =>
    {
        RealClip(s);
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;
        var player = s.Window.Scene.OutputMediaElement;
        Until(() => s.Vm.Media.Duration > TimeSpan.Zero).Should().BeTrue("the media page shows the clip's length");

        player.Source.Should().BeNull();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Ready);
        s.Vm.Media.Duration.Should().Be(TimeSpan.FromSeconds(5));

        s.Playback.Seek(TimeSpan.FromSeconds(3));
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
        Until(() => player.Position > TimeSpan.FromSeconds(3)).Should().BeTrue();
        player.Position.Should().BeLessThan(TimeSpan.FromSeconds(4.9));
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
    });

    [Fact]
    public void ASelectedClipWhoseLengthIsRead_IsOpenedAgainWhenItsRowIsSent() => Run(s =>
    {
        RealClip(s);
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;
        var player = s.Window.Scene.OutputMediaElement;
        Until(() => s.Vm.Media.Duration > TimeSpan.Zero).Should().BeTrue();
        player.Source.Should().BeNull();
        int opened = 0;
        player.MediaOpened += (_, _) => opened++;

        s.GoLive(s.Clip);

        Until(() => opened > 0).Should().BeTrue("it plays there");
        s.ClipIsSeen.Should().BeTrue();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
    });

    // a141: the place set on the bar was lost when its row was sent: the file is opened again then, or for the first time in a window
    // that opens with the send.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARowSentAfterItsBarWasMoved_PlaysFromThatPlace(bool windowOpen) => Run(s =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        File.WriteAllBytes(s.Clip.ContentPath!, WhiteClip(320, 176, 150));
        if (windowOpen) { RealClip(s); s.GoLive(s.Song); }
        s.Vm.SelectedItem = s.Clip;
        Until(() => s.Vm.Media.CanSeekPage).Should().BeTrue();
        s.Vm.Media.Duration.Should().Be(TimeSpan.FromSeconds(5));
        s.Vm.Media.PagePositionSeconds = 3;
        if (!windowOpen) { s.Open(); Arrange(s); }
        var player = s.Window.Scene.OutputMediaElement;
        int opened = 0;
        player.MediaOpened += (_, _) => opened++;
        s.Vm.Media.PagePositionSeconds.Should().Be(3, "the bar stands there while the row waits");

        var sent = System.Diagnostics.Stopwatch.StartNew();
        s.GoLive(s.Clip);

        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        Until(() => opened > 0).Should().BeTrue();
        FirstPlace(player).Should().BeGreaterThan(TimeSpan.FromSeconds(2.9));
        WentOnFrom(s, player, TimeSpan.FromSeconds(3), sent);
        Until(() => Math.Abs(s.Vm.Media.PagePositionSeconds - player.Position.TotalSeconds) < 0.1).Should().BeTrue("the bar stands there (it reads the place twice a second)");

        s.Vm.Media.StopCommand.Execute(null);
        s.Vm.Media.PagePositionSeconds.Should().Be(0);
        s.GoLive(s.Clip);
        FirstPlace(player).Should().BeLessThan(TimeSpan.FromSeconds(2.9), "the place was used once");
    }, attach: windowOpen);

    // Where a player that was started is first seen to be. (No upper limit of time: a loaded PC is slow.)
    private static TimeSpan FirstPlace(MediaElement player)
    {
        var first = TimeSpan.Zero;
        Until(() => player.HasVideo && (first = player.Position) > TimeSpan.FromSeconds(0.05)).Should().BeTrue();
        return first;
    }

    // A clip that was played goes on from where it was paused, not from the place the bar was moved to before.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APausedClipSetAside_GoesOnFromItsPlace_AlsoAfterTheBarWasMoved(bool sentBack) => Run(s =>
    {
        RealClip(s);
        s.GoLive(s.Clip);
        var player = s.Window.Scene.OutputMediaElement;
        FirstPlace(player);
        s.Vm.Media.PagePositionSeconds = 1;
        Until(() => player.Position > TimeSpan.FromSeconds(2)).Should().BeTrue();
        s.Vm.Media.PlayPauseCommand.Execute(null);
        for (int i = 0; i < 20; i++) Until(() => true); // (a pause is not at once)
        var paused = player.Position;
        s.GoLive(s.Song);
        s.ClipIsSeen.Should().BeFalse();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Paused, "set aside it does not play");

        if (sentBack) s.GoLive(s.Clip);
        else
        {
            s.Vm.SelectedItem = s.Clip;
            s.Playback.Current.State.Should().Be(MediaPlaybackState.Paused, "nor when it is chosen");
            s.Vm.Media.PlayPauseCommand.Execute(null);
        }

        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        // (A player that goes on answers for a moment with the place it was sent to last.)
        var first = TimeSpan.Zero;
        Until(() => (first = player.Position) > TimeSpan.FromSeconds(0.05) && first != TimeSpan.FromSeconds(1)).Should().BeTrue();
        first.Should().BeGreaterThan(paused - TimeSpan.FromSeconds(0.1));
        Until(() => player.Position > paused + TimeSpan.FromSeconds(0.2)).Should().BeTrue();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APlayedClipThatIsOpenedAgain_GoesOnFromWhereItWas(bool playedAgain) => StaHelper.RunOnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string file = Path.Combine(_folder.FullName, "clip.avi");
        File.WriteAllBytes(file, WhiteClip(320, 176, 150));
        var player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        var backend = new WpfMediaElementPlaybackBackend(player);
        int opened = 0;
        player.MediaOpened += (_, _) => { opened++; backend.GoToPlace(); };
        try
        {
            backend.Load(new(MediaPlaybackState.Ready, file, MediaSourceKind.File, TimeSpan.Zero, TimeSpan.Zero, "Video", 0, 0, true, false, false, null, null));
            Until(() => opened == 1).Should().BeTrue();
            backend.SetSeen(false);
            backend.Seek(TimeSpan.FromSeconds(1));
            backend.SetSeen(true);
            backend.Play();
            if (playedAgain)
            {
                Until(() => player.Position > TimeSpan.FromSeconds(1.1) && player.Position < TimeSpan.FromSeconds(1.9)).Should().BeTrue();
                backend.PlayAgain().Should().BeTrue("its clock may run already when its first play fails");
            }
            Until(() => player.Position > TimeSpan.FromSeconds(2)).Should().BeTrue();
            backend.Pause();
            for (int i = 0; i < 20; i++) Until(() => true);
            var paused = player.Position;
            int before = opened;

            backend.SetSeen(false); // (hidden, it stays open and paused)
            backend.SetSeen(true);
            for (int i = 0; i < 20; i++) Until(() => true);
            opened.Should().Be(before);
            player.Position.Should().BeCloseTo(paused, TimeSpan.FromSeconds(0.05));
            backend.SetSeen(false);
            backend.Play();

            Until(() => opened == before + 1).Should().BeTrue();
            FirstPlace(player).Should().BeGreaterThan(paused - TimeSpan.FromSeconds(0.1));
        }
        finally { backend.Unload(); }
    });

    // A failure at the start is told, or the DirectShow way plays the file: never silence that is said to play. (The failure is raised
    // by hand: no sound device was taken away.)
    [Theory]
    [InlineData("sound", false)]
    [InlineData("sound", true)]
    [InlineData("video", false)]
    [InlineData("video", true)]
    public void AFileThatFailsAtItsStart_IsPlayedAnotherWayOrTold(string kind, bool placed) => StaHelper.RunOnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string file = Path.Combine(_folder.FullName, kind == "sound" ? "silence.wav" : "clip.avi");
        if (kind == "video") File.WriteAllBytes(file, WhiteClip(320, 176, 150));
        else using (var b = new BinaryWriter(File.Create(file)))
        {
            b.Write("RIFF"u8); b.Write(36 + 80000); b.Write("WAVEfmt "u8); b.Write(16); b.Write((short)1); b.Write((short)1);
            b.Write(8000); b.Write(16000); b.Write((short)2); b.Write((short)16); b.Write("data"u8); b.Write(80000); b.Write(new byte[80000]);
        }
        using var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        var backend = WpfMediaElementPlaybackBackend.CreateSoundOnly(playback);
        bridge.Attach(backend);
        var element = (MediaElement)typeof(WpfMediaElementPlaybackBackend).GetField("_element", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(backend)!;
        void Fails() => element.RaiseEvent((ExceptionRoutedEventArgs)typeof(ExceptionRoutedEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0]
            .Invoke([MediaElement.MediaFailedEvent, element, new InvalidOperationException("device gone")]));
        playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, kind == "sound" ? "Audio" : "Video", Volume: 0));
        try
        {
            Until(() => playback.Current.Duration > TimeSpan.Zero).Should().BeTrue();
            if (placed) playback.Seek(TimeSpan.FromSeconds(3));
            playback.Play();

            Fails();
            if (kind == "video") // (measured in a128f: the first play of an H.264 clip that was just opened fails now and then)
            {
                playback.Current.State.Should().Be(MediaPlaybackState.Playing);
                (element.Source, backend.FileGraph).Should().Be((new Uri(file), null), "it is played once more, from its place");
                element.Position.Should().Be(TimeSpan.FromSeconds(placed ? 3 : 0));
                Fails();
            }

            (backend.FileGraph != null || playback.Current.State == MediaPlaybackState.Failed).Should().BeTrue($"{playback.Current.State}, source {element.Source?.ToString() ?? "none"}");
        }
        finally
        {
            playback.Unload();
            Until(() => element.Source is null); // (the file is let go)
        }
    });

    // On a loaded PC the second opening fails now and then too. The clip then plays through DirectShow: the audience sees it move and
    // the bar runs, while the element stays at 0 for good (a128j read that as a clip that stands still).
    [Fact]
    public void AVideoThatFailsTwice_MovesThroughDirectShow_AlsoStoppedAndPlayedAgain() => StaHelper.RunOnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string file = Path.Combine(_folder.FullName, "clip.avi");
        File.WriteAllBytes(file, WhiteClip(320, 176, 150, black: 45));
        var player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        var picture = new Image();
        var backend = new WpfMediaElementPlaybackBackend(player, picture);
        using var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        bridge.Attach(backend);
        using var events = new FilePlaybackEvents(player, backend, playback, standalone: false);
        void Fails() => player.RaiseEvent((ExceptionRoutedEventArgs)typeof(ExceptionRoutedEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0]
            .Invoke([MediaElement.MediaFailedEvent, player, new InvalidOperationException("no video memory")]));
        bool White()
        {
            if (picture.Source is not WriteableBitmap shown) return false;
            var pixels = new byte[shown.PixelWidth * shown.PixelHeight * 4];
            shown.CopyPixels(pixels, shown.PixelWidth * 4, 0);
            return pixels[0] > 200;
        }
        playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, "Video", Volume: 0));
        try
        {
            Until(() => playback.Current.Duration > TimeSpan.Zero).Should().BeTrue();
            playback.Play();
            Fails();
            Fails();

            backend.FileGraph.Should().NotBeNull();
            for (int play = 0; play < 2; play++)
            {
                Until(() => picture.Source is not null && !White()).Should().BeTrue("it begins with its black second");
                Until(White).Should().BeTrue("the picture moves on");
                playback.Current.State.Should().Be(MediaPlaybackState.Playing);
                Until(() => playback.Current.Position > TimeSpan.FromSeconds(1.4)).Should().BeTrue("the bar runs");
                player.Position.Should().Be(TimeSpan.Zero, "the element has no file: its place says nothing");
                playback.Stop();
                playback.Seek(TimeSpan.Zero);
                playback.Play();
            }
        }
        finally { playback.Unload(); }
    });

    // Let go while Windows' player still opened it, a file that is no video ended the whole program now and then (measured outside the
    // tests). So the player keeps such a file, silent and hidden, until it has opened or failed, and only then has the next one.
    [Theory]
    [InlineData("text")]
    [InlineData("clip")]
    [InlineData("tells nothing")]
    public void AFileThatIsStillOpening_IsLetGoOnlyOnceThePlayerIsDoneWithIt(string first) => StaHelper.RunOnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string one = Path.Combine(_folder.FullName, "one.avi"), two = Path.Combine(_folder.FullName, "two.avi");
        if (first == "text") File.WriteAllText(one, "placeholder"); else File.WriteAllBytes(one, WhiteClip(320, 176, 60));
        File.WriteAllBytes(two, WhiteClip(320, 176, 150));
        var player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        var backend = new WpfMediaElementPlaybackBackend(player, new Image());
        using var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        bridge.Attach(backend);
        using var events = new FilePlaybackEvents(player, backend, playback, standalone: false);
        int told = 0;
        player.MediaOpened += (_, _) => told++;
        player.MediaFailed += (_, _) => told++;
        var gone = new List<(string? File, int Told)>();
        var source = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(MediaElement.SourceProperty, typeof(MediaElement));
        void Changed(object? _, EventArgs e) => gone.Add((player.Source is { } now ? Path.GetFileName(now.LocalPath) : null, told));
        source.AddValueChanged(player, Changed);
        void Load(string file) => playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.FromSeconds(5), "Video", Volume: 70));
        var failures = new List<string?>();
        playback.PlaybackChanged += (_, e) => { if (e.Snapshot.State == MediaPlaybackState.Failed) failures.Add(e.Snapshot.Source); };
        try
        {
            Load(one);
            playback.Play();
            if (first == "tells nothing") player.Close();
            var since = System.Diagnostics.Stopwatch.StartNew();

            Load(two);
            playback.Seek(TimeSpan.FromSeconds(2));
            playback.Play();
            playback.SetVolume(40);
            gone.Should().Equal([("one.avi", 0)], "the player is still opening it");
            (player.Visibility, player.IsMuted).Should().Be((Visibility.Collapsed, true), "nobody sees or hears it");

            Until(() => player.Source is { } now && now.LocalPath == two).Should().BeTrue();
            gone.Should().Equal([("one.avi", 0), (null, first == "tells nothing" ? 0 : 1), ("two.avi", first == "tells nothing" ? 0 : 1)]);
            if (first == "tells nothing") since.Elapsed.Should().BeCloseTo(WpfMediaElementPlaybackBackend.LetGoLimit, TimeSpan.FromSeconds(0.5));
            else since.Elapsed.Should().BeLessThan(WpfMediaElementPlaybackBackend.LetGoLimit);
            player.Visibility.Should().Be(Visibility.Visible);
            Until(() => !player.IsMuted && player.Volume == 0.4).Should().BeTrue("what was asked meanwhile is done, when it ran in");
            FirstPlace(player).Should().BeGreaterThan(TimeSpan.FromSeconds(1.9));
            Until(() => playback.Current.Position > TimeSpan.FromSeconds(2.5)).Should().BeTrue("the second plays");
            playback.Current.State.Should().Be(MediaPlaybackState.Playing);
            failures.Should().BeEmpty("the first is nobody's any more");

            Load(one);
            playback.Unload();
            Load(two);
            playback.Unload();
            Until(() => player.Source is null).Should().BeTrue();
            for (int i = 0; i < 30; i++) Until(() => true);
            player.Source.Should().BeNull("both were let go");
            player.Visibility.Should().Be(Visibility.Visible);
        }
        finally
        {
            source.RemoveValueChanged(player, Changed);
            playback.Unload();
        }
    });

    // A clip that goes on through DirectShow answers the media page like Windows' player: each point is asked of both.
    // (The clip: 2.5 s black, 2.5 s white.)
    [Theory]
    [InlineData("length", false)]
    [InlineData("length", true)]
    [InlineData("pause", false)]
    [InlineData("pause", true)]
    [InlineData("moved while it plays", false)]
    [InlineData("moved while it plays", true)]
    [InlineData("moved while it is paused", false)]
    [InlineData("moved while it is paused", true)]
    [InlineData("stop", false)]
    [InlineData("stop", true)]
    [InlineData("moved while it is stopped", false)]
    [InlineData("moved while it is stopped", true)]
    [InlineData("end", false)]
    [InlineData("end", true)]
    [InlineData("repeat", false)]
    [InlineData("repeat", true)]
    [InlineData("placed start", false)]
    [InlineData("placed start", true)]
    public void TheMediaPagesControls_AreTheSameThroughDirectShow(string point, bool directShow) => StaHelper.RunOnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string file = Path.Combine(_folder.FullName, "halves.avi");
        File.WriteAllBytes(file, WhiteClip(320, 176, 150, black: 75));
        var player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        var picture = new Image();
        var both = new Grid { Background = Brushes.Red, Children = { player, picture } };
        var window = new Window { Content = both, Left = -6000, Top = -6000, Width = 320, Height = 176, WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false };
        var backend = new WpfMediaElementPlaybackBackend(player, picture);
        using var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        bridge.Attach(backend);
        using var events = new FilePlaybackEvents(player, backend, playback, standalone: false);
        string Picture()
        {
            var shot = new RenderTargetBitmap(320, 176, 96, 96, PixelFormats.Pbgra32);
            shot.Render(both);
            var pixel = new byte[4];
            shot.CopyPixels(new Int32Rect(160, 88, 1, 1), pixel, 4, 0);
            return pixel[0] > 200 ? "white" : pixel[2] > 200 ? "nothing" : "black";
        }
        void Fails() => player.RaiseEvent((ExceptionRoutedEventArgs)typeof(ExceptionRoutedEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0]
            .Invoke([MediaElement.MediaFailedEvent, player, new InvalidOperationException("no video memory")]));
        TimeSpan At() => playback.Current.Position;
        static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
        void Stands(double place, string shown, string because)
        {
            Until(() => Picture() == shown).Should().BeTrue($"{because}: the picture there is {shown}, not {Picture()}");
            for (var end = DateTime.UtcNow.AddSeconds(1.2); DateTime.UtcNow < end;) Until(() => true);
            At().Should().BeCloseTo(S(place), S(0.15), because);
            Picture().Should().Be(shown, because);
        }
        void GoesOn(double from, string because)
        {
            Until(() => At() > S(from + 0.3)).Should().BeTrue(because);
            At().Should().BeLessThan(S(from + 1.3), because);
        }
        window.Show();
        playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, "Video", Volume: 0));
        try
        {
            Until(() => playback.Current.Duration > TimeSpan.Zero).Should().BeTrue();
            if (point == "placed start") playback.Seek(S(3));
            if (point == "repeat") playback.SetRepeatEnabled(true);
            playback.Play();
            if (directShow) { Fails(); Fails(); }
            (backend.FileGraph != null).Should().Be(directShow);
            GoesOn(point == "placed start" ? 3 : 0, "it plays");
            switch (point)
            {
                case "length":
                    playback.Current.Duration.Should().BeCloseTo(S(5), S(0.1));
                    break;
                case "pause":
                    playback.Pause();
                    for (var end = DateTime.UtcNow.AddSeconds(0.7); DateTime.UtcNow < end;) Until(() => true);
                    double at = At().TotalSeconds;
                    Stands(at, "black", "paused");
                    playback.Play();
                    GoesOn(at, "played on");
                    break;
                case "moved while it plays":
                    playback.Seek(S(3));
                    GoesOn(3, "moved");
                    Picture().Should().Be("white");
                    playback.Seek(S(0.5));
                    GoesOn(0.5, "moved back");
                    Picture().Should().Be("black");
                    break;
                case "moved while it is paused":
                    playback.Pause();
                    playback.Seek(S(3.5));
                    Stands(3.5, "white", "moved");
                    playback.Seek(S(1));
                    Stands(1, "black", "moved back");
                    playback.Play();
                    GoesOn(1, "played on");
                    break;
                case "stop":
                    Until(() => At() > S(3)).Should().BeTrue();
                    playback.Stop();
                    Stands(0, "black", "stopped, it stands on its first picture");
                    playback.Play();
                    GoesOn(0, "played again");
                    break;
                case "moved while it is stopped":
                    playback.Stop();
                    playback.Seek(S(3));
                    Stands(3, "white", "moved");
                    playback.Play();
                    GoesOn(3, "played from there");
                    break;
                case "end":
                    var late = new List<double>();
                    foreach (double place in new[] { 4, 3.83, 3.67 }) // (the clock asks each half second: its end falls between two of them)
                    {
                        playback.Play();
                        playback.Seek(S(place));
                        var toEnd = System.Diagnostics.Stopwatch.StartNew();
                        Until(() => playback.Current.State == MediaPlaybackState.Stopped).Should().BeTrue();
                        late.Add(toEnd.Elapsed.TotalSeconds - 5 + place);
                    }
                    late.Max().Should().BeLessThan(0.3, $"its end is seen when it comes, not {string.Join(", ", late.Select(l => l.ToString("F2")))} s later");
                    Stands(0, "black", "ended, it stands on its first picture");
                    break;
                case "repeat":
                    playback.Seek(S(4));
                    Until(() => At() > S(4.1)).Should().BeTrue();
                    Until(() => At() < S(2)).Should().BeTrue("it begins again");
                    playback.Current.State.Should().Be(MediaPlaybackState.Playing);
                    GoesOn(0.3, "it goes on");
                    break;
            }
        }
        finally
        {
            playback.Unload();
            window.Close();
        }
    });

    [Fact]
    public void ThePageVolumeAndMute_ReachASoundThatPlaysThroughDirectShow() => StaHelper.RunOnSta(() =>
    {
        string file = Path.Combine(_folder.FullName, "silence.wav");
        using (var b = new BinaryWriter(File.Create(file)))
        {
            b.Write("RIFF"u8); b.Write(36 + 80000); b.Write("WAVEfmt "u8); b.Write(16); b.Write((short)1); b.Write((short)1);
            b.Write(8000); b.Write(16000); b.Write((short)2); b.Write((short)16); b.Write("data"u8); b.Write(80000); b.Write(new byte[80000]);
        }
        using var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        var backend = WpfMediaElementPlaybackBackend.CreateSoundOnly(playback);
        bridge.Attach(backend);
        playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, "Audio", Volume: 80));
        try
        {
            playback.Play();
            backend.TryFileFallback(playback.Current, TimeSpan.Zero, out string? error).Should().BeTrue(error);
            var graph = (DirectShowLib.IBasicAudio)typeof(DirectShowVideo).GetField("_graph", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(backend.FileGraph)!;
            int Volume() { graph.get_Volume(out int volume).Should().Be(0); return volume; }
            Volume().Should().BeCloseTo(-193, 2, "80 % at its start");
            playback.SetVolume(50);
            Volume().Should().BeCloseTo(-602, 2);
            playback.SetMuted(true);
            Volume().Should().Be(-10000);
            playback.SetMuted(false);
            Volume().Should().BeCloseTo(-602, 2);
            playback.SetVolume(0);
            Volume().Should().Be(-10000);
        }
        finally { playback.Unload(); }
    });

    [Fact]
    public void ThePlaceOfAClipThatIsOnlyChosen_IsUsedOnce_AndByThatClipAlone() => Run(s =>
    {
        RealClip(s);
        File.WriteAllBytes(s.Clip2.ContentPath!, WhiteClip(320, 176, 150));
        s.GoLive(s.Song);
        var player = s.Window.Scene.OutputMediaElement;
        void ChooseAndSet()
        {
            s.Vm.SelectedItem = s.Clip;
            Until(() => s.Vm.Media.CanSeekPage && s.Vm.Media.Duration > TimeSpan.Zero).Should().BeTrue();
            s.Vm.Media.PagePositionSeconds = 3;
        }
        void PlaysFrom(double from, string because)
        {
            s.Vm.Media.PlayPauseCommand.Execute(null);
            var first = FirstPlace(player);
            if (from > 0) first.Should().BeGreaterThan(TimeSpan.FromSeconds(from - 0.1), because);
            else first.Should().BeLessThan(TimeSpan.FromSeconds(2.9), because); // (3: the place that was set)
            Until(() => player.Position > first + TimeSpan.FromSeconds(0.4)).Should().BeTrue(because);
            s.Vm.Media.StopCommand.Execute(null);
        }

        ChooseAndSet();
        PlaysFrom(3, "the place that was set");
        ChooseAndSet();
        PlaysFrom(3, "set again");
        s.Vm.SelectedItem = s.Clip;
        PlaysFrom(0, "it was used");
        ChooseAndSet();
        s.Vm.SelectedItem = s.Clip2;
        Until(() => s.Vm.Media.Source == s.Clip2.ContentPath && s.Vm.Media.CanSeekPage).Should().BeTrue();
        PlaysFrom(0, "it was the other clip's");
    });

    // Right after it is played on, Windows' player answers for a moment with the place it was last given (here 1 s).
    [Fact]
    public void APausedClipPlayedOn_DoesNotTellAnEarlierPlace() => StaHelper.RunOnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string file = Path.Combine(_folder.FullName, "clip.avi");
        File.WriteAllBytes(file, WhiteClip(320, 176, 150));
        var player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        var backend = new WpfMediaElementPlaybackBackend(player);
        using var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        bridge.Attach(backend);
        using var events = new FilePlaybackEvents(player, backend, playback, standalone: false);
        var tick = typeof(FilePlaybackEvents).GetMethod("Tick", BindingFlags.Instance | BindingFlags.NonPublic)!;
        TimeSpan Shown() { tick.Invoke(events, [null, EventArgs.Empty]); return playback.Current.Position; }
        var frame = TimeSpan.FromSeconds(0.1);
        playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, "Video", Volume: 0));
        try
        {
            Until(() => playback.Current.Duration > TimeSpan.Zero).Should().BeTrue();
            playback.Seek(TimeSpan.FromSeconds(1));
            playback.Play();
            Until(() => player.Position > TimeSpan.FromSeconds(1.8)).Should().BeTrue();
            playback.Pause();
            for (int i = 0; i < 20; i++) Until(() => true);
            var paused = Shown();
            paused.Should().BeCloseTo(player.Position, frame);

            playback.Play();
            playback.Pause();
            Shown().Should().BeGreaterThan(paused - frame, "paused again at once");
            playback.Play();
            var least = TimeSpan.MaxValue;
            Until(() => { var now = Shown(); if (now < least) least = now; return now > paused + TimeSpan.FromSeconds(0.5); }).Should().BeTrue();
            least.Should().BeGreaterThan(paused - frame);

            // A player that really goes on from an earlier place is shown there, not where it was paused.
            playback.Pause();
            player.Position = TimeSpan.Zero;
            playback.Play();
            Until(() => Shown() < paused - frame || playback.Current.State != MediaPlaybackState.Playing);
            playback.Current.State.Should().Be(MediaPlaybackState.Playing, "the bar tells where the clip is before the clip ends");

            playback.Pause();
            playback.Seek(TimeSpan.FromSeconds(0.5));
            Shown().Should().BeLessThan(TimeSpan.FromSeconds(0.7), "the operator moved it back");
            playback.Play();
            playback.Pause();
            playback.Stop();
            Shown().Should().Be(TimeSpan.Zero);
        }
        finally { playback.Unload(); }
    });

    // Measured with a128f: opened like this no H.264 clip started black (0 of 100), without it 18 of 100 did.
    [Theory]
    [InlineData("Video", true)]
    [InlineData("Audio", false)]
    public void AVideoIsOpened_SoThatItDrawsThePictureItStandsOn(string type, bool draws) => StaHelper.RunOnSta(() =>
    {
        string file = Path.Combine(_folder.FullName, "clip.avi");
        File.WriteAllBytes(file, WhiteClip(320, 176, 15));
        var player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        var backend = new WpfMediaElementPlaybackBackend(player);
        backend.Load(new(MediaPlaybackState.Ready, file, MediaSourceKind.File, TimeSpan.Zero, TimeSpan.Zero, type, 0, 0, true, false, false, null, null));
        player.ScrubbingEnabled.Should().Be(draws);
        backend.Unload();
        Until(() => !player.ScrubbingEnabled).Should().BeTrue();
    });

    // On a screen (here a window beside it) the player draws the place it stands on only when told to, and starts its first play at 0.
    [Fact]
    public void AClipThatStandsAtItsPlace_ShowsThatPicture_AndPlaysFromThere() => StaHelper.RunOnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string file = Path.Combine(_folder.FullName, "halves.avi");
        File.WriteAllBytes(file, WhiteClip(320, 176, 150, black: 75));
        var player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        var window = new Window { Content = player, Left = -6000, Top = -6000, Width = 320, Height = 176, WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false };
        var backend = new WpfMediaElementPlaybackBackend(player);
        int opened = 0;
        player.MediaOpened += (_, _) => { opened++; backend.GoToPlace(); };
        bool White()
        {
            var picture = new RenderTargetBitmap(320, 176, 96, 96, PixelFormats.Pbgra32);
            picture.Render(player);
            var pixel = new byte[4];
            picture.CopyPixels(new Int32Rect(160, 88, 1, 1), pixel, 4, 0);
            return pixel[1] > 200;
        }
        MediaPlaybackSnapshot Halves() => new(MediaPlaybackState.Ready, file, MediaSourceKind.File, TimeSpan.Zero, TimeSpan.Zero, "Video", 0, 0, true, false, false, null, null);
        window.Show();
        try
        {
            backend.Load(Halves());
            Until(() => opened == 1).Should().BeTrue();
            backend.SetSeen(false);
            backend.Seek(TimeSpan.FromSeconds(3));

            backend.SetSeen(true); // (sent)
            Until(() => opened == 2 && White()).Should().BeTrue("it stands on the picture of its place");
            backend.Play();
            Until(() => player.Position > TimeSpan.FromSeconds(0.3) && player.Position != TimeSpan.FromSeconds(3)).Should().BeTrue();
            player.Position.Should().BeGreaterThan(TimeSpan.FromSeconds(3));
            Until(() => player.Position > TimeSpan.FromSeconds(4.05)).Should().BeTrue();
            backend.PlayAgain().Should().BeFalse("it went on: a failure from now on is the file's");

            backend.Stop();
            Until(() => !White()).Should().BeTrue("it was stopped");
            backend.Seek(TimeSpan.FromSeconds(4));
            Until(White).Should().BeTrue("the place was set again");

            backend.Load(Halves());
            Until(() => opened == 3).Should().BeTrue();
            backend.SetSeen(false);
            backend.Seek(TimeSpan.FromSeconds(4));
            backend.Stop();
            backend.SetSeen(true);
            Until(() => opened == 4).Should().BeTrue();
            player.Position.Should().BeLessThan(TimeSpan.FromSeconds(0.05), "it was stopped before it was sent"); // (a player at rest reads 1 or 2 ms at times)
            backend.Seek(TimeSpan.FromSeconds(4));
            backend.PlayAgain().Should().BeFalse("it was not played");
            backend.Play();
            backend.PlayAgain().Should().BeTrue("(as when its first play failed)");
            Until(() => opened == 5).Should().BeTrue();
            FirstPlace(player).Should().BeGreaterThan(TimeSpan.FromSeconds(3.9));
            backend.Stop();
            backend.PlayAgain().Should().BeFalse("once only");
            backend.Unload();
            player.ScrubbingEnabled.Should().BeFalse("the next clip is opened as ever");
        }
        finally
        {
            backend.Unload();
            window.Close();
        }
    });

    // a141: an opened clip's player first runs for a moment that nobody hears, and then the clip starts at its place: without that an H.264
    // clip stood still to its next key frame. Whether the picture moves is seen only on a screen (harness: a128f, onekey).
    [Theory]
    [InlineData("from its beginning", 5, 0)]
    [InlineData("from the place set", 5, 2)]
    [InlineData("paused meanwhile", 5, 2)]
    [InlineData("set muted meanwhile", 5, 0)]
    [InlineData("shorter than that", 0.2, 0)]
    [InlineData("set near its end", 5, 4.9)]
    public void AnOpenedClip_RunsInUnheard_AndThenStartsAtItsPlace_Once(string way, double length, double from) => StaHelper.RunOnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string file = Path.Combine(_folder.FullName, "clip.avi");
        File.WriteAllBytes(file, WhiteClip(320, 176, (int)(length * 30)));
        var player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        var cover = new Image();
        var backend = new WpfMediaElementPlaybackBackend(player, cover);
        using var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        bridge.Attach(backend);
        using var events = new FilePlaybackEvents(player, backend, playback, standalone: false);
        var place = TimeSpan.FromSeconds(from);
        try
        {
            playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, "Video"));
            Until(() => playback.Current.Duration > TimeSpan.Zero).Should().BeTrue();
            playback.Seek(place);
            playback.Play();
            if (way == "paused meanwhile")
            {
                Until(() => player.Position > place + TimeSpan.FromSeconds(0.05)).Should().BeTrue();
                playback.Pause();
                player.IsMuted.Should().BeFalse();
                Until(() => player.Position == place).Should().BeTrue("nothing of it was heard yet");
                playback.Play();
            }
            player.IsMuted.Should().BeTrue();
            cover.Source.Should().BeNull("it stood open: its picture stays");
            if (way == "set muted meanwhile") playback.SetMuted(true);
            playback.SetVolume(40);

            var furthest = TimeSpan.Zero;
            Until(() =>
            {
                var now = player.Position;
                if (now < furthest - TimeSpan.FromSeconds(0.02)) return true; // (set back; a player at rest answers a millisecond up and down)
                furthest = now;
                backend.Position.Should().Be(place, "the bar does not run yet");
                player.Volume.Should().Be(0);
                return false;
            }).Should().BeTrue();
            if (way is not ("shorter than that" or "set near its end")) furthest.Should().BeGreaterThan(place + TimeSpan.FromSeconds(0.25));
            Until(() => player.Volume == 0.4 && player.IsMuted == (way == "set muted meanwhile")).Should().BeTrue();
            player.Position.Should().BeCloseTo(place, TimeSpan.FromSeconds(0.15));
            Until(() => player.Position > place + TimeSpan.FromSeconds(0.05)).Should().BeTrue("it plays");
            playback.Current.State.Should().Be(MediaPlaybackState.Playing);
            if (way is "shorter than that" or "set near its end") Until(() => playback.Current.State != MediaPlaybackState.Playing).Should().BeTrue("then it ends");

            playback.SetMuted(false);
            playback.Stop();
            playback.Play();
            player.IsMuted.Should().BeFalse("it was not opened anew");

            if (way != "from its beginning") return;
            playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, "Video", IsWidescreen: true));
            playback.Play();
            playback.SetVolume(40);
            cover.Stretch.Should().Be(Stretch.Fill, "it opens now: black over all of it");
            cover.Source.Should().NotBeNull();
            int open = 0, given = 0;
            player.MediaOpened += (_, _) => open++;
            var mute = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(MediaElement.IsMutedProperty, typeof(MediaElement));
            void Given(object? _, EventArgs e) { if (open > 0 && player.IsMuted && player.Volume == 0) given++; }
            mute.AddValueChanged(player, Given);
            Until(() => player.Volume > 0).Should().BeTrue();
            mute.RemoveValueChanged(player, Given);
            given.Should().BePositive("a player that has opened is told again to be silent: the first time it can miss it");
            player.IsMuted.Should().BeFalse();
            cover.Source.Should().BeNull();

            playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, "Video"));
            playback.Play();
            player.Pause(); // (behind the backend's back: its clock stands)
            Until(() => player.Volume > 0).Should().BeTrue("it is not kept silent and black for ever");
            (player.IsMuted, cover.Source).Should().Be((false, null));
            Until(() => player.Position > TimeSpan.FromSeconds(0.5)).Should().BeTrue("and it is played once more");
        }
        finally { playback.Unload(); }
    });

    [Fact]
    public void AClipPlayedBeforeItsLengthIsRead_PlaysOn() => Run(s =>
    {
        RealClip(s);
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;
        s.Vm.Media.PlayPauseCommand.Execute(null);
        var player = s.Window.Scene.OutputMediaElement;
        Until(() => player.Position > TimeSpan.FromSeconds(1)).Should().BeTrue();
        s.ClipIsSeen.Should().BeTrue();
        s.Vm.Media.Duration.Should().Be(TimeSpan.FromSeconds(5));

        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Vm.Media.PlayPauseCommand.Execute(null);
        // (for a moment the player answers with the place it was last given; opened again it would need more than a second to come there)
        var since = System.Diagnostics.Stopwatch.StartNew();
        Until(() => player.Position > TimeSpan.FromSeconds(1)).Should().BeTrue();
        since.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(0.9), "after a pause it goes on, it is not opened again");
        player.HasVideo.Should().BeTrue();
    });

    [Fact]
    public void ASoundFileThatIsOnlySelected_StaysOpen() => Run(s =>
    {
        RealClip(s);
        string file = Path.Combine(_folder.FullName, "silence.wav");
        using (var b = new BinaryWriter(File.Create(file)))
        {
            b.Write("RIFF"u8); b.Write(36 + 16000); b.Write("WAVEfmt "u8); b.Write(16); b.Write((short)1); b.Write((short)1);
            b.Write(8000); b.Write(16000); b.Write((short)2); b.Write((short)16); b.Write("data"u8); b.Write(16000); b.Write(new byte[16000]);
        }
        s.Vm.LoadQueue([s.Song, s.Mp3 with { ContentPath = file }]);
        s.GoLive(s.Vm.Queue[0]);
        s.Vm.PreviewMediaSource(s.Clip.ContentPath!); // (a video was in the player before)
        s.Vm.SelectedItem = s.Vm.Queue[1];
        s.Playback.Current.MediaType.Should().Be("Audio");
        Until(() => s.Vm.Media.Duration > TimeSpan.Zero).Should().BeTrue();
        s.Window.Scene.OutputMediaElement.Source.Should().NotBeNull("it covers nothing and starts at once");
        s.Vm.Media.PlayPauseCommand.Execute(null);
        Until(() => s.Window.Scene.OutputMediaElement.Position > TimeSpan.Zero).Should().BeTrue();
    });

    // Third review, finding D: a stopped clip was closed when the output moved away, and was black when it came back.
    [Fact]
    public void AStoppedClipTheOutputMovedAwayFrom_StaysOpen_AndPlaysAgainWithNoBlack() => Run(s =>
    {
        RealClip(s);
        s.GoLive(s.Clip);
        var player = s.Window.Scene.OutputMediaElement;
        Until(() => player.Position > TimeSpan.FromSeconds(1)).Should().BeTrue();
        s.Vm.Media.StopCommand.Execute(null);
        int changes = 0;
        var source = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(MediaElement.SourceProperty, typeof(MediaElement));
        void Count(object? sender, EventArgs e) => changes++;
        source.AddValueChanged(player, Count);

        s.Vm.PreviousOutputItemCommand.Execute(null);
        s.ClipIsSeen.Should().BeFalse("the song is live");
        var back = System.Diagnostics.Stopwatch.StartNew();
        s.Vm.NextOutputItemCommand.Execute(null);
        source.RemoveValueChanged(player, Count);

        s.Session.Current.CurrentItemId.Should().Be(s.Clip.Id);
        s.ClipIsSeen.Should().BeTrue();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        changes.Should().Be(0, "a file opened again is black until it plays");
        player.Source.Should().NotBeNull();
        WentOnFrom(s, player, TimeSpan.Zero, back);
    });

    [Fact]
    public void AClipStoppedBeforeItsFileWasOpen_IsClosedWhileItIsHidden_AndOpensAgain() => Run(s =>
    {
        RealClip(s);
        s.GoLive(s.Clip);
        var player = s.Window.Scene.OutputMediaElement;
        s.Vm.Media.StopCommand.Execute(null);
        s.Vm.PreviousOutputItemCommand.Execute(null);
        Until(() => s.Vm.Media.Duration > TimeSpan.Zero).Should().BeTrue();
        player.Source.Should().BeNull("it has no still picture to keep");

        s.Vm.NextOutputItemCommand.Execute(null);
        player.Source.Should().NotBeNull();
        s.ClipIsSeen.Should().BeTrue();
    });

    // Join review J5: paused and set aside before its file was open, it was closed, and came back black while the state said paused.
    [Fact]
    public void AClipPausedBeforeItsFileWasOpen_StaysOpenWhileItIsSetAside() => Run(s =>
    {
        RealClip(s);
        s.GoLive(s.Clip);
        var player = s.Window.Scene.OutputMediaElement;
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Vm.PreviousOutputItemCommand.Execute(null);
        var open = player.Source;
        Until(() => s.Vm.Media.Duration > TimeSpan.Zero).Should().BeTrue();
        player.Source.Should().NotBeNull().And.BeSameAs(open);

        s.Vm.NextOutputItemCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        Until(() => player.Position > TimeSpan.Zero).Should().BeTrue();
    });

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void AStoppedClipTheOutputMovedAwayFrom_PlaysFromItsPlace(int seconds) => Run(s =>
    {
        RealClip(s);
        s.GoLive(s.Clip);
        var player = s.Window.Scene.OutputMediaElement;
        Until(() => player.Position > TimeSpan.FromSeconds(1)).Should().BeTrue();
        s.Playback.Seek(TimeSpan.FromSeconds(2));
        s.Vm.Media.StopCommand.Execute(null);
        player.Source.Should().NotBeNull("its still picture stands");

        s.Vm.PreviousOutputItemCommand.Execute(null);
        if (seconds > 0) s.Playback.Seek(TimeSpan.FromSeconds(seconds));
        int opened = 0;
        player.MediaOpened += (_, _) => opened++;

        s.Vm.Media.PlayPauseCommand.Execute(null);
        Until(() => opened > 0 && player.Position > TimeSpan.FromSeconds(seconds)).Should().BeTrue("a hidden player does not play: the file is opened again");
        player.Position.Should().BeLessThan(TimeSpan.FromSeconds(seconds + 1.5));
    });

    // Second review, finding B: the still picture of the live row's stopped clip stays when its file is loaded again.
    [Theory]
    [InlineData("twin row")]
    [InlineData("refresh")]
    [InlineData("refresh twice")]
    public void AStoppedLiveClipLoadedAgain_KeepsItsStillPicture(string again) => Run(s =>
    {
        s.GoLive(s.Clip);
        PlayAndStop(s);
        var open = s.Window.Scene.OutputMediaElement.Source;
        s.Playback.ReportFilePosition(s.Clip.ContentPath!, TimeSpan.Zero, TimeSpan.FromSeconds(9));
        int emptied = 0;
        var source = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(MediaElement.SourceProperty, typeof(MediaElement));
        void Count(object? sender, EventArgs e) => emptied++;
        source.AddValueChanged(s.Window.Scene.OutputMediaElement, Count);

        switch (again)
        {
            case "twin row": s.Vm.SelectedItem = s.ClipAgain; break;
            case "refresh": s.Vm.RefreshOutputCommand.Execute(null); break;
            case "refresh twice": s.Vm.RefreshOutputCommand.Execute(null); s.Vm.RefreshOutputCommand.Execute(null); break;
        }
        source.RemoveValueChanged(s.Window.Scene.OutputMediaElement, Count);

        emptied.Should().Be(0, "a file opened again is black until it plays");
        s.Window.Scene.OutputMediaElement.Source.Should().BeSameAs(open);
        s.ClipIsSeen.Should().BeTrue();
        s.Vm.Media.Duration.Should().Be(TimeSpan.FromSeconds(9));
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
    });

    [Fact]
    public void ALiveClipThatFailed_IsOpenedAgainByARefresh() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Playback.ReportFileFailure(s.Clip.ContentPath!, new InvalidOperationException("broken"));
        int changes = 0;
        var source = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(MediaElement.SourceProperty, typeof(MediaElement));
        void Count(object? sender, EventArgs e) => changes++;
        source.AddValueChanged(s.Window.Scene.OutputMediaElement, Count);
        s.Vm.RefreshOutputCommand.Execute(null);
        s.PlayerIsDone();
        source.RemoveValueChanged(s.Window.Scene.OutputMediaElement, Count);
        changes.Should().BeGreaterThan(0);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Ready);
    });

    // Such a clip is open and not played: it has no still picture to keep, so it is closed while it is hidden.
    [Fact]
    public void ALiveClipLoadedAgainAfterItsFailure_IsClosedWhenTheOutputMovesAway_AndPlaysWhenItComesBack() => Run(s =>
    {
        RealClip(s);
        s.GoLive(s.Clip);
        var player = s.Window.Scene.OutputMediaElement;
        s.Playback.ReportFileFailure(s.Clip.ContentPath!, new InvalidOperationException("broken"));
        s.Vm.RefreshOutputCommand.Execute(null);
        s.PlayerIsDone();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Ready);
        Until(() => player.NaturalDuration.HasTimeSpan).Should().BeTrue();
        player.Source.Should().NotBeNull();
        s.IsStillOpening(); // (the length is known a moment before the player tells that it opened: then the clip never played)

        s.Vm.PreviousOutputItemCommand.Execute(null);
        player.Source.Should().BeNull("a player that is open and not seen can fail at its first play");

        s.Vm.NextOutputItemCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
        Until(() => player.Position > TimeSpan.FromSeconds(0.3)).Should().BeTrue("it plays");
    });

    // The player of a clip that the operator holds fails: nothing starts by itself. A failure after a good start is told, not played over.
    [Theory]
    [InlineData("paused")]
    [InlineData("stopped")]
    [InlineData("played, sought back")]
    public void AFailedPlayer_StartsNothingAgain_ThatWasHeldOrHadStarted(string what) => StaHelper.RunOnSta(() =>
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        string file = Path.Combine(_folder.FullName, "clip.avi");
        File.WriteAllBytes(file, WhiteClip(320, 176, 150));
        using var bridge = new AttachableMediaPlaybackBackend();
        using var playback = new MediaPlaybackService(bridge);
        var player = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        var backend = new WpfMediaElementPlaybackBackend(player); // (no DirectShow way: a failure is told)
        bridge.Attach(backend);
        using var events = new FilePlaybackEvents(player, backend, playback, standalone: false);
        playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, "Video", Volume: 0));
        try
        {
            Until(() => playback.Current.Duration > TimeSpan.Zero).Should().BeTrue();
            playback.Play();
            if (what == "paused") playback.Pause();
            else if (what == "stopped") playback.Stop();
            else
            {
                Until(() => playback.Current.Position > TimeSpan.FromSeconds(2)).Should().BeTrue();
                playback.Seek(TimeSpan.Zero);
                Until(() => player.Position < TimeSpan.FromSeconds(0.9)).Should().BeTrue();
            }

            player.RaiseEvent((ExceptionRoutedEventArgs)typeof(ExceptionRoutedEventArgs).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)[0]
                .Invoke([MediaElement.MediaFailedEvent, player, new InvalidOperationException("device gone")]));

            playback.Current.State.Should().Be(MediaPlaybackState.Failed);
        }
        finally { playback.Unload(); }
    });

    // Second review, finding C: a clip tried over the song and stopped was gone, and its row sent then had none.
    [Fact]
    public void AClipTriedOverTheSongAndStopped_IsReadyAgain_AndItsRowCanBeSent() => Run(s =>
    {
        s.GoLive(s.Song);
        s.Vm.SelectedItem = s.Clip;
        PlayAndStop(s);
        s.ClipIsSeen.Should().BeFalse("the song is live");
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Ready);

        s.GoLive(s.Clip);
        s.ClipIsSeen.Should().BeTrue();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
    });

    // The rule for a paused video (the user, 2026-12-26): it stands still on its live row, is set aside while another row is live,
    // and goes on from its place when the output comes back.
    [Theory]
    [InlineData("keys")]
    [InlineData("rows")]
    [InlineData("a deck's row")]
    public void APausedClip_IsSetAsideWhileAnotherRowIsLive_AndGoesOnFromItsPlace(string by) => Run(s =>
    {
        RealClip(s);
        string file = Path.Combine(_folder.FullName, "deck.pptx");
        File.WriteAllText(file, "deck");
        var other = by == "a deck's row" ? new LiveQueueItem("deck", "Deck", LiveItemKinds.PowerPoint) { ContentPath = file } : s.Song;
        s.Vm.LoadQueue([other, s.Clip]);
        var (player, place) = PlayAndPause(s);
        int changes = 0;
        var source = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(MediaElement.SourceProperty, typeof(MediaElement));
        void Count(object? sender, EventArgs e) => changes++;
        source.AddValueChanged(player, Count);
        s.Vm.IsVideoOnScreen.Should().BeTrue();

        if (by == "keys") s.Vm.PreviousOutputItemCommand.Execute(null);
        else
        {
            s.Vm.SelectedItem = other;
            s.ClipIsSeen.Should().BeTrue("a row that is only selected leaves it on the screen");
            s.Vm.GoLiveCommand.Execute(null);
        }
        Frame();
        s.Session.Current.CurrentItemId.Should().Be(other.Id);
        s.ClipIsSeen.Should().BeFalse();
        s.Vm.IsVideoOnScreen.Should().BeFalse("the keys are the live row's");
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Paused);

        if (by != "keys") s.Vm.SelectedItem = s.Clip;
        var back = System.Diagnostics.Stopwatch.StartNew();
        if (by == "keys") s.Vm.NextOutputItemCommand.Execute(null); else s.Vm.GoLiveCommand.Execute(null);
        Frame();
        source.RemoveValueChanged(player, Count);
        s.Session.Current.CurrentItemId.Should().Be(s.Clip.Id);
        s.ClipIsSeen.Should().BeTrue();
        changes.Should().Be(0, "a file opened again is black until it plays");
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        WentOnFrom(s, player, place, back);
    });

    // Paused and stopped alike, whatever happens while the clip is set aside.
    [Theory]
    [InlineData(true, "other rows sent", true)]
    [InlineData(false, "other rows sent", true)]
    [InlineData(true, "a song selected", true)]
    [InlineData(false, "a song selected", true)]
    [InlineData(true, "F11", true)]
    [InlineData(false, "F11", true)]
    [InlineData(true, "F11 before a video row", false)]
    [InlineData(false, "F11 before a video row", false)]
    [InlineData(true, "a deck saved since its preview", true)]
    [InlineData(false, "a deck saved since its preview", true)]
    [InlineData(true, "a sound selected", false)]
    [InlineData(false, "a sound selected", false)]
    [InlineData(true, "another video selected", false)]
    [InlineData(false, "another video selected", false)]
    [InlineData(true, "a sound row sent", false)]
    [InlineData(false, "a sound row sent", false)]
    public void AClipSetAside_IsKeptOrDropped(bool paused, string by, bool kept) => Run(s =>
    {
        string file = Path.Combine(_folder.FullName, "deck.pptx");
        File.WriteAllText(file, "deck");
        var deck = new LiveQueueItem("deck", "Deck", LiveItemKinds.PowerPoint) { ContentPath = file };
        s.Vm.LoadQueue(by == "F11 before a video row" ? [s.Song2, s.Clip, s.Song, s.Clip2] : [s.Song2, s.Song, s.Clip, s.Mp3, s.Clip2, deck]);
        s.GoLive(s.Clip);
        s.Playback.ReportFilePosition(s.Clip.ContentPath!, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60));
        if (paused) s.Vm.Media.PlayPauseCommand.Execute(null); else s.Vm.Media.StopCommand.Execute(null);
        var open = s.Window.Scene.OutputMediaElement.Source;
        var output = (Back: s.Vm.PreviousOutputItemCommand, On: s.Vm.NextOutputItemCommand);
        if (by == "a sound row sent") (output.Back, output.On) = (output.On, output.Back);
        output.Back.Execute(null);
        s.ClipIsSeen.Should().BeFalse();

        switch (by)
        {
            case "other rows sent": output.Back.Execute(null); s.ClipIsSeen.Should().BeFalse(); output.On.Execute(null); break;
            case "a song selected": s.Vm.SelectedItem = s.Song2; break;
            case "a sound selected": s.Vm.SelectedItem = s.Mp3; break;
            case "F11":
            case "F11 before a video row":
                s.Vm.SelectedItem = by == "F11" ? s.Song2 : s.Song;
                s.Vm.SendToOutputAndNextCommand.Execute(null);
                s.Vm.SelectedItem!.Id.Should().Be(by == "F11" ? s.Song.Id : s.Clip2.Id);
                if (by == "F11") output.On.Execute(null); else output.On = output.Back;
                break;
            case "a deck saved since its preview":
                s.Vm.SelectedItem = deck;
                int drawn = 0;
                s.Vm.PowerPoint.PropertyChanged += (_, e) => { if (e.PropertyName == "State") drawn++; };
                File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
                s.Vm.GoLiveCommand.Execute(null);
                drawn.Should().BePositive("the deck is drawn again");
                s.Session.Current.CurrentItemId.Should().Be(deck.Id);
                s.GoLive(s.Song);
                break;
            case "another video selected": s.Vm.SelectedItem = s.Clip2; break;
            default: s.Playback.Current.Source.Should().Be(s.Mp3.ContentPath, "its own sound is ready to play"); break;
        }
        s.ClipIsSeen.Should().BeFalse();
        output.On.Execute(null);
        s.PlayerIsDone();

        s.Session.Current.CurrentItemId.Should().Be(s.Clip.Id);
        ReferenceEquals(s.Window.Scene.OutputMediaElement.Source, open).Should().Be(kept, "a file opened again is black at first");
        (s.Playback.Current.State, s.ClipIsSeen).Should().Be((MediaPlaybackState.Playing, true));
        s.Playback.Current.Position.Should().Be(TimeSpan.FromSeconds(kept && paused ? 7 : 0));
    });

    // Only a video that stands still waits for its row.
    [Theory]
    [InlineData("a video that plays")]
    [InlineData("a sound that is paused")]
    public void OtherMedia_IsNotSetAside(string what) => Run(s =>
    {
        s.Vm.LoadQueue([s.Song, s.Clip, s.Song2, s.Mp3]);
        s.GoLive(what == "a video that plays" ? s.Clip : s.Mp3);
        if (what == "a sound that is paused") s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Vm.Media.IsPlayingOrPaused.Should().BeTrue();

        s.Vm.PreviousOutputItemCommand.Execute(null);

        s.Vm.Media.IsPlayingOrPaused.Should().BeFalse();
        s.ClipIsSeen.Should().BeFalse();
    });

    // The keys follow the screen: what plays is seen, whatever the session shows.
    [Fact]
    public void AVideoThatPlays_IsSeenAndHasTheKeys_AlsoWhenTheSessionHasMovedOn() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Session.GoLive(s.Song, "Display 2");
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        s.ClipIsSeen.Should().BeTrue();
        s.Vm.IsVideoOnScreen.Should().BeTrue();
    });

    [Fact]
    public void AClipSetAside_GivesThePlayerToAFileThatIsPreviewed() => Run(s =>
    {
        s.Vm.LoadQueue([s.Song, s.Clip]);
        s.GoLive(s.Clip);
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Vm.PreviewMediaSource(s.Clip2.ContentPath!);
        s.Playback.Current.Source.Should().Be(s.Clip.ContentPath, "it stands on the screen");

        s.Vm.PreviousOutputItemCommand.Execute(null);
        s.Vm.PreviewMediaSource(s.Clip2.ContentPath!);

        s.Playback.Current.Source.Should().Be(s.Clip2.ContentPath);
        s.ClipIsSeen.Should().BeFalse();
    });

    [Fact]
    public void AClipSetAside_ThatIsPlayedOverTheLiveSong_GoesOnFromItsPlace_AndIsThatMomentsClipThen() => Run(s =>
    {
        RealClip(s);
        var (player, place) = PlayAndPause(s);
        s.Vm.PreviousOutputItemCommand.Execute(null);
        s.ClipIsSeen.Should().BeFalse();

        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Until(() => player.Position > place).Should().BeTrue();
        watch.Elapsed.Should().BeLessThan(place, "it does not start again");
        player.Position.Should().BeLessThan(place + TimeSpan.FromSeconds(1));
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.ClipIsSeen.Should().BeTrue("a video that is paused stands still where it is");

        s.GoLive(s.Song2);
        s.ClipIsSeen.Should().BeFalse();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Empty);
    });

    [Theory]
    [InlineData("refresh")]
    [InlineData("black")]
    [InlineData("clear")]
    public void APausedLiveClip_StandsStillThrough(string what) => Run(s =>
    {
        RealClip(s);
        var (player, place) = PlayAndPause(s);
        var open = player.Source;
        var command = what == "refresh" ? s.Vm.RefreshOutputCommand : what == "black" ? s.Vm.ToggleOutputBlackCommand : s.Vm.ToggleOutputClearCommand;
        command.Execute(null);
        command.Execute(null);

        player.Source.Should().BeSameAs(open);
        s.ClipIsSeen.Should().BeTrue();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Paused);
        s.Playback.Current.Position.Should().BeGreaterThan(TimeSpan.Zero);
        player.Position.Should().Be(place);
    });

    [Fact]
    public void APausedClipWithNoShow_StandsStill_AndANoticeThenIsNotCovered() => Run(s =>
    {
        s.Vm.SelectedItem = s.Clip;
        s.Vm.CopyPreviewToOutputCommand.Execute(null);
        s.Vm.PlayOutputMediaCommand.Execute(null);
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Paused);
        s.ClipIsSeen.Should().BeTrue();

        s.Session.GoLive(new LiveQueueItem(LiveItemKinds.NoticeLiveId, "Notice", LiveItemKinds.Notice) { Lyrics = "words" }, "Display 2");
        s.ClipIsSeen.Should().BeFalse();
    });

    private static (MediaElement Player, TimeSpan Place) PlayAndPause(Screen s)
    {
        s.GoLive(s.Clip);
        var player = s.Window.Scene.OutputMediaElement;
        Until(() => player.Position > TimeSpan.FromSeconds(1.2)).Should().BeTrue();
        s.Vm.Media.PlayPauseCommand.Execute(null);
        for (var end = DateTime.UtcNow.AddMilliseconds(400); DateTime.UtcNow < end;) Frame(); // (the player's place settles)
        s.ClipIsSeen.Should().BeTrue();
        Until(() => s.Playback.Current.Position == player.Position).Should().BeTrue("the app's clock reads the place");
        return (player, player.Position);
    }

    private static void RealClip(Screen s)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        Arrange(s);
        File.WriteAllBytes(s.Clip.ContentPath!, WhiteClip(320, 176, 150));
    }

    private static void Arrange(Screen s)
    {
        var root = (FrameworkElement)s.Window.Content;
        root.Measure(new Size(640, 360));
        root.Arrange(new Rect(0, 0, 640, 360));
    }

    private static bool Until(Func<bool> done)
    {
        for (var end = DateTime.UtcNow.AddSeconds(10); !done();) // (asked once a turn: a player's place can be another one a moment later)
        {
            if (DateTime.UtcNow >= end) return false;
            Frame();
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background); // (the app's clock, which frames alone keep waiting)
        }
        return true;
    }

    // (a real clip that runs, and frames let through: a124 knows from the frames what was on the screen)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ACrossTransition_KeepsTheOldPicture_UnlessAClipIsOnTheScreen(bool plays) => Run(s =>
    {
        RealClip(s);
        s.GoLive(s.Song);
        s.Scene.ContentTransitionKind = LyricsTransitionKind.Cross;
        s.Scene.ContentFadeDuration = TimeSpan.FromSeconds(1);
        s.Vm.SelectedItem = s.Clip;
        if (plays)
        {
            // (HasVideo is true a moment before the event, and the window looks at the frame after the event)
            bool open = false;
            s.Window.Scene.OutputMediaElement.MediaOpened += (_, _) => open = true;
            s.Vm.Media.PlayPauseCommand.Execute(null);
            Until(() => open && s.Window.Scene.OutputMediaElement.HasVideo).Should().BeTrue("the clip is open");
        }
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
    private static byte[] WhiteClip(int w, int h, int n, int black = 0) // black: so many frames at its beginning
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
        for (int i = 0; i < n; i++) { Text("00db"); Numbers(size); b.Write(i < black ? new byte[size] : white); }
        Text("idx1"); Numbers(16 * n);
        for (int i = 0; i < n; i++) { Text("00db"); Numbers(0x10, 4 + i * (8 + size), size); }
        b.Flush();
        return file.ToArray();
    }

    private static BitmapSource Pixel() => BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgr24, null, new byte[4], 4);

    // Second join review. The media page is drawn from change notices only: what a control shows is what it last read when told.
    private static void ThroughAShow(Screen s, Action<string> afterEach)
    {
        void Step(string name, Action act) { act(); afterEach(name); }
        Step("sent", () => s.GoLive(s.Clip));
        Step("muted", () => s.Vm.Media.ToggleMuteCommand.Execute(null));
        Step("to the left", () => s.Playback.SetBalance(-40));
        Step("repeated", () => s.Vm.Media.ToggleRepeatCommand.Execute(null));
        Step("its place", () => s.Playback.ReportFilePosition(s.Clip.ContentPath!, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(9)));
        Step("paused", () => s.Vm.Media.PlayPauseCommand.Execute(null));
        Step("stopped", () => s.Vm.Media.StopCommand.Execute(null));
        Step("moved", () => s.Playback.Seek(TimeSpan.FromSeconds(2)));
        Step("another waits", () => s.Vm.SelectedItem = s.Clip2);
        Step("the live row selected", () => s.Vm.SelectedItem = s.Clip);
        Step("another waits again", () => s.Vm.SelectedItem = s.Clip2);
        Step("the live clip failed", () => s.Playback.ReportFileFailure(s.Clip.ContentPath!, new InvalidOperationException("broken")));
        Step("the other played", () => s.Vm.Media.PagePlayCommand.Execute(null));
        Step("taken down, and loaded for its row", () => s.Vm.Media.Unload());
    }

    [Theory]
    [InlineData("PageSource")]
    [InlineData("PageStatusText")]
    [InlineData("PagePositionText")]
    [InlineData("PageDurationText")]
    [InlineData("PagePositionSeconds")]
    [InlineData("PageDurationSeconds")]
    [InlineData("CanSeekPage")]
    [InlineData("PageVolume")]
    [InlineData("PageVolumeText")]
    [InlineData("CanSetPageVolume")]
    [InlineData("PageBalance")]
    [InlineData("PageBalanceText")]
    [InlineData("PageIsMuted")]
    [InlineData("PageMuteSymbol")]
    [InlineData("PageIsRepeatEnabled")]
    public void WhatTheMediaPageShows_FollowsThePlayer(string name) => Run(s =>
    {
        var property = typeof(MediaPlaybackViewModel).GetProperty(name)!;
        object? shown = property.GetValue(s.Vm.Media);
        s.Vm.Media.PropertyChanged += (_, e) => { if (e.PropertyName == name) shown = property.GetValue(s.Vm.Media); };
        var values = new HashSet<object?>();
        ThroughAShow(s, step =>
        {
            values.Add(shown);
            shown.Should().Be(property.GetValue(s.Vm.Media), step);
        });
        values.Count.Should().BeGreaterThan(1);
    });

    [Theory]
    [InlineData("PagePlayCommand")]
    [InlineData("PageRestartCommand")]
    [InlineData("PageStopCommand")]
    [InlineData("FastForwardCommand")]
    [InlineData("FastReverseCommand")]
    [InlineData("PageToggleMuteCommand")]
    [InlineData("PageToggleRepeatCommand")]
    public void TheMediaPagesButtons_FollowThePlayer(string name) => Run(s =>
    {
        var button = (System.Windows.Input.ICommand)typeof(MediaPlaybackViewModel).GetProperty(name)!.GetValue(s.Vm.Media)!;
        bool on = button.CanExecute(null);
        on.Should().BeFalse("nothing is loaded");
        button.CanExecuteChanged += (_, _) => on = button.CanExecute(null);
        bool plays = name is "PagePlayCommand" or "PageRestartCommand";
        ThroughAShow(s, step =>
        {
            on.Should().Be(button.CanExecute(null), step);
            // (stop: only what plays or is paused; on a clip that stands still it did nothing the operator could see)
            on.Should().Be(name == "PageStopCommand" ? step is "sent" or "muted" or "to the left" or "repeated" or "its place" or "paused" or "the other played"
                : plays || !(step.StartsWith("another", StringComparison.Ordinal) || step == "the live clip failed"), step);
        });
    });

    // The page's switches and its stop button changed the live video while the page named another clip.
    [Fact]
    public void WhileAClipWaits_ThePageLeavesTheLiveVideoAlone_AndTheKeysAreThatVideos() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Vm.Media.PageBalance = -30;
        s.Vm.Media.StopCommand.Execute(null);
        s.Vm.TryHandleMediaKey(System.Windows.Input.Key.M, false, false, false).Should().BeTrue();
        s.Vm.Media.PageIsMuted.Should().BeTrue();
        s.Vm.SelectedItem = s.Clip2;

        s.Vm.Media.PageSource.Should().Be(s.Clip2.ContentPath);
        s.Vm.Media.PageIsMuted.Should().BeNull("it is not the waiting clip's");
        s.Vm.Media.PageIsRepeatEnabled.Should().BeNull();
        s.Vm.Media.PageMuteSymbol.Should().Be(Axicultus.Wpf.Theme.EsIcons.MediaUnmute);
        s.Vm.Media.PageToggleMuteCommand.CanExecute(null).Should().BeFalse();
        s.Vm.Media.PageToggleRepeatCommand.CanExecute(null).Should().BeFalse();
        s.Vm.Media.PageStopCommand.CanExecute(null).Should().BeFalse();
        int loud = s.Playback.Current.Volume;
        (s.Vm.Media.CanSetPageVolume, s.Vm.Media.PageVolumeText).Should().Be((false, ""));
        s.Vm.Media.PageVolume = 10;
        s.Playback.Current.Volume.Should().Be(loud, "it is the live video's");
        (s.Vm.Media.PageBalance, s.Vm.Media.PageBalanceText).Should().Be((0d, ""));
        s.Vm.Media.PageBalance = 100;
        s.Playback.Current.Balance.Should().Be(-30);

        s.Vm.TryHandleMediaKey(System.Windows.Input.Key.M, false, false, false).Should().BeTrue();
        s.Playback.Current.Source.Should().Be(s.Clip.ContentPath);
        s.Playback.Current.IsMuted.Should().BeFalse("M is the live video's key");

        s.Vm.Media.PagePlayCommand.Execute(null);
        s.Playback.Current.Source.Should().Be(s.Clip2.ContentPath);
        s.Vm.Media.PageVolume = 10;
        s.Playback.Current.Volume.Should().Be(10);
        s.Vm.Media.PageBalance = 100;
        s.Playback.Current.Balance.Should().Be(100);
        s.Vm.Media.PageToggleMuteCommand.Execute(null);
        s.Vm.Media.PageToggleRepeatCommand.Execute(null);
        s.Playback.Current.Should().Match<MediaPlaybackSnapshot>(now => now.IsMuted && now.IsRepeatEnabled);
        (s.Vm.Media.PageIsMuted, s.Vm.Media.PageIsRepeatEnabled).Should().Be((true, true));
        s.Vm.Media.PageStopCommand.Execute(null);
        s.Playback.Current.State.Should().NotBe(MediaPlaybackState.Playing);
    });

    // A clip set aside in its pause was put back to its start by the page's stop button.
    [Fact]
    public void WhileAClipWaits_ThePageDoesNotStopTheVideoSetAside() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Vm.Media.PlayPauseCommand.Execute(null);
        s.Vm.SelectedItem = s.Clip2;
        s.Vm.PreviousOutputItemCommand.Execute(null);
        s.Vm.Media.PageSource.Should().Be(s.Clip2.ContentPath);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Paused);
        s.Vm.Media.PageStopCommand.CanExecute(null).Should().BeFalse();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLiveVideoFailsWhileAnotherClipWaits_ThePagePlaysTheOther(bool restart) => Run(s =>
    {
        SendIn(s, MediaPlaybackState.Stopped);
        s.Vm.SelectedItem = s.Clip2;
        s.Playback.ReportFileFailure(s.Clip.ContentPath!, new InvalidOperationException("broken"));

        s.Vm.Media.PageStatusText.Should().Be(UiText.Get(nameof(MediaPlaybackViewModel), "Ready"));
        var button = restart ? s.Vm.Media.PageRestartCommand : s.Vm.Media.PagePlayCommand;
        button.CanExecute(null).Should().BeTrue("the page says that the clip is ready");
        button.Execute(null);
        s.Playback.Current.Source.Should().Be(s.Clip2.ContentPath);
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
    });

    // The live row's media options, changed while its video stands on the screen, are used when it is played next.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheLiveRowsOptionsChanged_HoldAtTheNextPlay_AndThePictureStays(bool moved) => Run(s =>
    {
        s.GoLive(s.Clip);
        PlayAndStop(s);
        s.Playback.ReportFilePosition(s.Clip.ContentPath!, TimeSpan.Zero, TimeSpan.FromSeconds(9));
        if (moved) s.Playback.Seek(TimeSpan.FromSeconds(3));
        var (state, place, open) = (s.Playback.Current.State, s.Playback.Current.Position, s.Window.Scene.OutputMediaElement.Source);
        int changes = 0;
        var source = System.ComponentModel.DependencyPropertyDescriptor.FromProperty(MediaElement.SourceProperty, typeof(MediaElement));
        void Count(object? sender, EventArgs e) => changes++;
        source.AddValueChanged(s.Window.Scene.OutputMediaElement, Count);

        s.Vm.Queue[1] = Muted(s.Clip);
        s.Vm.SelectedItem = s.Vm.Queue[1];
        source.RemoveValueChanged(s.Window.Scene.OutputMediaElement, Count);

        changes.Should().Be(0, "a file opened again is black until it plays");
        s.Window.Scene.OutputMediaElement.Source.Should().NotBeNull().And.BeSameAs(open);
        s.ClipIsSeen.Should().BeTrue();
        s.Playback.Current.State.Should().Be(state);
        s.Playback.Current.Position.Should().Be(place).And.Be(TimeSpan.FromSeconds(moved ? 3 : 0));
        s.Playback.Current.Duration.Should().Be(TimeSpan.FromSeconds(9));
        s.Vm.Media.PageIsMuted.Should().BeTrue();
        s.Vm.Media.PagePlayCommand.Execute(null);
        s.Playback.Current.IsMuted.Should().BeTrue();
        s.Window.Scene.OutputMediaElement.IsMuted.Should().BeTrue();
    });

    [Fact]
    public void AnotherRowOfTheLiveClipsFile_DoesNotGiveItItsOptions() => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Vm.Queue[5] = Muted(s.ClipAgain);
        s.Vm.SelectedItem = s.Vm.Queue[5];
        s.Playback.Current.SentFor.Should().Be(s.Clip.Id);
        s.Playback.Current.IsMuted.Should().BeFalse();
    });

    [Fact]
    public void AnotherFilePutInTheLiveRow_Waits() => Run(s =>
    {
        SendIn(s, MediaPlaybackState.Stopped);
        s.Vm.Queue[1] = s.Clip with { ContentPath = s.Clip2.ContentPath };
        s.Vm.SelectedItem = s.Vm.Queue[1];
        s.Playback.Current.Source.Should().Be(s.Clip.ContentPath);
        s.ClipIsSeen.Should().BeTrue();
        s.Vm.Media.PageSource.Should().Be(s.Clip2.ContentPath);
        s.Vm.Media.PagePlayCommand.Execute(null);
        s.Playback.Current.Source.Should().Be(s.Clip2.ContentPath);
    });

    private static LiveQueueItem Muted(LiveQueueItem row) => row with { UseIndividualFormatting = true, FormatData = new ItemMediaOptions(Flags: 1 | 4).ApplyTo("") };

    // A file shown from the media tab during the show was forgotten when the show ended.
    [Theory]
    [InlineData("show ended", true)]
    [InlineData("output closed", true)]
    [InlineData("show ended", false)]
    public void TheClipThatWaits_IsLoadedAfterTheShow(string how, bool previewed) => Run(s =>
    {
        SendIn(s, MediaPlaybackState.Stopped);
        if (previewed) s.Vm.PreviewMediaSource(s.Clip2.ContentPath!); else s.Vm.SelectedItem = s.Clip2;
        (how == "show ended" ? s.Vm.StopLiveCommand : s.Vm.CloseOutputCommand).Execute(null);

        s.Vm.IsShowRunning.Should().BeFalse();
        s.Vm.Media.PageSource.Should().Be(s.Clip2.ContentPath);
        s.Playback.Current.Should().Match<MediaPlaybackSnapshot>(now => now.State == MediaPlaybackState.Ready && now.SentFor == null && now.Source == s.Clip2.ContentPath);
        s.ClipIsSeen.Should().BeFalse();
    });

    [Theory]
    [InlineData("row removed")]
    [InlineData("list replaced")]
    public void AClipWhoseRowIsGone_DoesNotWait(string how) => Run(s =>
    {
        SendIn(s, MediaPlaybackState.Stopped);
        s.Vm.SelectedItem = s.Clip2;
        s.Vm.Media.Waiting.Should().NotBeNull();
        if (how == "row removed") s.Vm.RemoveSelectedItemCommand.Execute(null); else s.Vm.LoadQueue([s.Song]);
        (s.Vm.Media.Waiting?.Source).Should().NotBe(s.Clip2.ContentPath);
        s.Vm.Media.PageSource.Should().NotBe(s.Clip2.ContentPath);
    });

    // As before a128: a live video that has come to its end is stopped at its start, and the keys play it again.
    [Theory]
    [InlineData(System.Windows.Input.Key.Space)]
    [InlineData(System.Windows.Input.Key.Enter)]
    public void ALiveVideoThatCameToItsEnd_IsPlayedAgainByTheKeys(System.Windows.Input.Key key) => Run(s =>
    {
        s.GoLive(s.Clip);
        s.Playback.ReportFilePosition(s.Clip.ContentPath!, TimeSpan.FromSeconds(9), TimeSpan.FromSeconds(9));
        s.Playback.ReportFileEnded(s.Clip.ContentPath!);

        s.Playback.Current.State.Should().Be(MediaPlaybackState.Stopped);
        s.Playback.Current.Position.Should().Be(TimeSpan.Zero);
        s.ClipIsSeen.Should().BeTrue();
        s.Vm.TryHandleMediaKey(key, false, false, false).Should().BeTrue();
        s.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        s.Session.Current.CurrentItemId.Should().Be(s.Clip.Id);
    });
}
