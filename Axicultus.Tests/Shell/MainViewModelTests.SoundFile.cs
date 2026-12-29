using System;
using System.IO;
using System.Threading.Tasks;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Platform;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a116: a sound file opens no window. These tests hold it to the rules that media on the audience output keeps:
// Esc, the show's end, the window closing, a failure, the song's own end.
public partial class MainViewModelTests
{
    private sealed class SoundRecorder : IMediaPlaybackBackend
    {
        public bool Sounding;
        public bool Holds; // a clip it holds is seen where it is drawn, stopped too
        public int Loads;
        public void Load(MediaPlaybackSnapshot snapshot) { Sounding = false; Holds = true; Loads++; }
        public void Play() => Sounding = true;
        public void Pause() => Sounding = false;
        public void Stop() => Sounding = false;
        public void Seek(TimeSpan position) { }
        public void ApplySettings(MediaPlaybackSnapshot snapshot) { }
        public void Unload() => Sounding = Holds = false;
    }

    private sealed record SoundRig(MainViewModel Vm, MediaPlaybackService Playback, SoundRecorder Window, SoundRecorder Player,
        SoundRecorder Listener, OutputWindowService Output, ShortcutRegistry Keys, LiveQueueItem Song, LiveQueueItem Mp3);

    // The real view model, playback service and bridge. The three backends record; the window's one is attached and
    // detached as the real audience window does it.
    private static SoundRig CreateSoundRig(TempSettingsFolder folder, HeldPowerPointShow? show = null)
    {
        var file = Path.Combine(folder.Root, "carol.mp3");
        File.WriteAllText(file, "test media placeholder");
        SoundRecorder window = new(), player = new(), listener = new();
        var bridge = new AttachableMediaPlaybackBackend(() => player, () => listener);
        var playback = new MediaPlaybackService(bridge);
        var output = new OutputWindowService();
        bool open = false;
        output.OutputChanged += (_, e) =>
        {
            if (e.State.IsOpen == open) return;
            open = e.State.IsOpen;
            if (open) bridge.Attach(window); else bridge.Detach();
        };
        var renderer = new FixedSlideCountPowerPointRenderService(3);
        var vm = show == null
            ? CreateSut(output: output, seedSampleQueue: false, playback: playback)
            : CreateSut(output: output, seedSampleQueue: false, playback: playback, powerPointSlideShow: show,
                powerPoint: new PowerPointPreviewViewModel(renderer, _ => Frozen()),
                outputPowerPoint: new PowerPointPreviewViewModel(renderer, _ => Frozen()));
        var keys = new ShortcutRegistry();
        vm.BindShortcuts(keys);
        var song = new LiveQueueItem("song", "Song", LiveItemKinds.Song) { Lyrics = "one\n\ntwo\n\nthree" };
        var mp3 = new LiveQueueItem("mp3", "carol", LiveItemKinds.Media) { ContentPath = file };
        vm.LoadQueue([song, mp3]);
        return new(vm, playback, window, player, listener, output, keys, song, mp3);
    }

    private static async Task EndShowAndCloseAsync(SoundRig rig)
    {
        await rig.Vm.StopLiveCommand.ExecuteAsync(null);
        if (rig.Output.Current.IsOpen) await rig.Vm.CloseOutputCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task SoundFileOnOutput_PlaysInThePlayer_AndTheShowsEndStopsIt()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Vm.SelectedItem = rig.Song;
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.SelectedItem = rig.Mp3;

        rig.Vm.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);

        rig.Player.Sounding.Should().BeTrue("the player plays it (its window stays hidden for a sound file)");
        rig.Window.Sounding.Should().BeFalse();
        rig.Listener.Sounding.Should().BeFalse();
        rig.Vm.Media.IsOutputPlayerVisible.Should().BeTrue("the rules of output media hold for it");
        rig.Vm.Media.IsOutputPlayerOverSlides.Should().BeFalse("nothing is over the slide show");

        await EndShowAndCloseAsync(rig);

        rig.Player.Sounding.Should().BeFalse();
        rig.Vm.Media.IsPlayingOrPaused.Should().BeFalse();
        rig.Vm.AudienceOutputOn.Should().BeFalse("nothing plays: the mark must not stay held");
    }

    [Fact]
    public async Task SoundFileOnOutput_Esc_EndsTheShow_AndTheMusicWithIt()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Vm.SelectedItem = rig.Song;
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.SelectedItem = rig.Mp3;
        rig.Vm.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);

        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        await Task.Delay(200);

        rig.Vm.IsShowRunning.Should().BeFalse("Esc is the show's; the music has Ctrl+Shift+M");
        rig.Player.Sounding.Should().BeFalse("nothing plays on after the show");
        rig.Vm.AudienceOutputOn.Should().BeFalse();
    }

    [Fact]
    public async Task SoundFileOnOutput_ThatEndsByItself_LeavesNoTransportBehind()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Vm.SelectedItem = rig.Song;
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.SelectedItem = rig.Mp3;
        rig.Vm.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);

        rig.Playback.ReportFileEnded(rig.Mp3.ContentPath!);

        rig.Vm.Media.PlayerDisplay.Should().BeNull();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Ready, "the selected row can be played again");
        rig.Keys.TryInvoke(MainCommandIds.OutputSpace).Should().BeTrue();
        rig.Vm.Session.Current.CurrentLyricsPageIndex.Should().Be(1, "Space stays with the lyrics");
    }

    [Fact]
    public void SoundFileOnOutput_ThatCannotBeOpened_SaysSoInTheStatusLine()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Vm.SelectedItem = rig.Mp3;
        rig.Vm.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);

        rig.Playback.ReportFileFailure(rig.Mp3.ContentPath!, new InvalidOperationException("no codec"));

        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Failed);
        rig.Vm.StatusText.Should().Be(rig.Vm.Media.StatusText, "the operator hears nothing: the status line must not say it plays");
    }

    [Fact]
    public async Task SoundFilePlayedWithNoWindow_EndsWhenTheAudienceWindowCloses_AndPlaysAgain()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Vm.SelectedItem = rig.Mp3;
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Listener.Sounding.Should().BeTrue("no window is open: the sound file plays in its own backend");
        rig.Vm.AudienceOutputOn.Should().BeTrue("the audience hears it");

        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Output.Current.IsOpen.Should().BeTrue();
        if (rig.Vm.Media.State != MediaPlaybackState.Playing) rig.Vm.Media.PlayPauseCommand.Execute(null);
        (rig.Listener.Sounding || rig.Window.Sounding).Should().BeTrue();
        await EndShowAndCloseAsync(rig);

        rig.Listener.Sounding.Should().BeFalse("the audience output closing ends the sound, wherever it was loaded");
        rig.Window.Sounding.Should().BeFalse();
        rig.Vm.Media.State.Should().NotBe(MediaPlaybackState.Playing);
        rig.Vm.AudienceOutputOn.Should().BeFalse();

        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Listener.Sounding.Should().BeTrue("the preview's play button works again after a show");
    }

    [Fact]
    public async Task SoundFileLoadedIntoTheOpenWindow_StopsWhenItCloses_AndPlaysAgainWithNoWindow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Vm.SelectedItem = rig.Song;
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.SelectedItem = rig.Mp3; // (loaded while the window is open: it goes to the window's backend)
        rig.Vm.Media.Source.Should().Be(rig.Mp3.ContentPath);
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Window.Sounding.Should().BeTrue();

        await EndShowAndCloseAsync(rig);

        rig.Window.Sounding.Should().BeFalse();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Stopped, "a state that says playing with no sound would hold the mark and the play button");
        rig.Vm.AudienceOutputOn.Should().BeFalse();

        rig.Vm.Media.PlayPauseCommand.Execute(null);

        rig.Listener.Sounding.Should().BeTrue("with the window gone the file plays in the sound-only backend");
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
    }

    [Fact]
    public void SoundFilePlayedWithNoWindow_GoesOnWhileTheWindowOpensAndMoves_AndEndsWhenItCloses()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Vm.SelectedItem = rig.Mp3;
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        var first = OutputDisplay.PrimaryFallback;
        var second = new OutputDisplay("d2", "2", 1920, 0, 1920, 1080, 1);

        rig.Output.Open(first, true);
        rig.Output.MoveTo(second, true);
        rig.Output.Open(second, false);

        rig.Listener.Sounding.Should().BeTrue("only the window closing ends the sound, no other change of the output");
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);

        rig.Output.Close();

        rig.Listener.Sounding.Should().BeFalse();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Stopped);
    }

    private sealed class ExternalKeys : IGlobalKeySource
    {
        public event EventHandler<GlobalKeyEventArgs>? ShortcutPressed;
        public void Start() { }
        public void Stop() { }
        public bool Press(System.Windows.Forms.Keys key, System.Windows.Forms.Keys modifiers = System.Windows.Forms.Keys.None, nint window = 77)
        {
            var args = new GlobalKeyEventArgs(key, modifiers, externalWindow: true, window);
            ShortcutPressed?.Invoke(this, args);
            return args.Handled;
        }
    }

    private sealed class DirectDispatch : IGlobalInputDispatcher
    {
        public void Post(Action action) => action();
    }

    [Fact]
    public async Task SoundFileOnOutput_OverALiveDeck_LeavesTheKeysAndTheStepsToTheSlideShow()
    {
        using var folder = TempSettingsFolder.Create();
        var mp3 = Path.Combine(folder.Root, "carol.mp3");
        var deck = Path.Combine(folder.Root, "deck.pptx");
        File.WriteAllText(mp3, "test media placeholder");
        File.WriteAllText(deck, "test deck placeholder");
        var player = new SoundRecorder();
        var playback = new MediaPlaybackService(new AttachableMediaPlaybackBackend(() => player, () => new SoundRecorder()));
        var show = new RecordingPowerPointSlideShowControl { ActualSlide = 1 };
        var renderer = new FixedSlideCountPowerPointRenderService(3);
        using var vm = CreateSut(seedSampleQueue: false, powerPointSlideShow: show, playback: playback,
            powerPoint: new PowerPointPreviewViewModel(renderer, _ => Frozen()), outputPowerPoint: new PowerPointPreviewViewModel(renderer, _ => Frozen()));
        var keys = new ShortcutRegistry();
        vm.BindShortcuts(keys);
        var slides = new LiveQueueItem("deck", "Deck", LiveItemKinds.PowerPoint) { ContentPath = deck };
        var song = new LiveQueueItem("mp3", "carol", LiveItemKinds.Media) { ContentPath = mp3 };
        vm.LoadQueue([slides, song]);
        vm.SelectedItem = slides;
        await vm.GoLiveCommand.ExecuteAsync(null);
        vm.SelectedItem = song;
        vm.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
        player.Sounding.Should().BeTrue();

        show.ActualSlide = 2;
        await vm.LiveNextShortcutCommand.ExecuteAsync(null);
        show.AdvanceCount.Should().Be(1, "nothing is over the slide show: it is stepped natively, with its animations");

        // Keys pressed in the slide show window (another program's): they belong to the deck, not to the music.
        var external = new ExternalKeys();
        using var input = new GlobalInputService(keys, external, new DirectDispatch());
        input.Start();
        foreach (var key in new[] { System.Windows.Forms.Keys.Enter, System.Windows.Forms.Keys.M, System.Windows.Forms.Keys.S })
            external.Press(key);
        vm.Media.State.Should().Be(MediaPlaybackState.Playing, "Enter is the deck's next slide: it must not start the song again or stop it");
        vm.Media.IsMuted.Should().BeFalse();

        show.ActualSlide = 3;
        keys.TryInvoke(MainCommandIds.OutputSpace).Should().BeTrue();
        await Task.Delay(200);
        show.AdvanceCount.Should().Be(2, "Space in the slide show moves the deck");
        player.Sounding.Should().BeTrue();

        keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        await Task.Delay(200);
        vm.IsShowRunning.Should().BeFalse("no video is on screen: Esc ends the show");
        player.Sounding.Should().BeFalse("and the music with it");
    }

    private sealed class RevealCounter : IPowerPointSlideShowControl
    {
        public int Reveals;
        public Task StartAsync(PowerPointSlideShowRequest request, string mode, System.Threading.CancellationToken ct = default) => Task.CompletedTask;
        public Task TriggerNextAsync(PowerPointSlideShowRequest request, System.Threading.CancellationToken ct = default) => Task.CompletedTask;
        public Task StopAsync(System.Threading.CancellationToken ct = default) => Task.CompletedTask;
        public void RevealOutputAfterMedia(OutputWindowPlacement bounds, bool playerHadFocus) => Reveals++;
    }

    // The real player with a real (muted) sound file: its window must never come up, and the sound must run.
    [Fact]
    public void SoundFileInTheRealPlayer_IsPlayed_WithItsWindowHidden()
    {
        var file = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm01.wav");
        if (!File.Exists(file)) return;
        StaHelper.RunOnSta(() =>
        {
            MediaPlaybackService? playback = null;
            OutputMonitorMediaPlayer? player = null;
            var slides = new RevealCounter();
            using var bridge = new AttachableMediaPlaybackBackend(() => player = new OutputMonitorMediaPlayer(playback!, new WindowPlacementService(), new ShortcutRegistry(), slides));
            playback = new MediaPlaybackService(bridge);
            playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, "Audio", IsMuted: true) { PlayerDisplay = OutputDisplay.PrimaryFallback });
            playback.Play();
            var window = (System.Windows.Window)typeof(OutputMonitorMediaPlayer)
                .GetField("_window", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(player)!;
            var frame = new System.Windows.Threading.DispatcherFrame();
            var until = DateTime.UtcNow.AddSeconds(8);
            bool seen = false;
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            timer.Tick += (_, _) =>
            {
                seen |= window.IsVisible;
                if (playback.Current.Position > TimeSpan.FromMilliseconds(500) || playback.Current.State == MediaPlaybackState.Failed || DateTime.UtcNow > until) frame.Continue = false;
            };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            timer.Stop();

            seen.Should().BeFalse("a sound file has nothing to show: an empty window on the audience screen was the bug");
            if (playback.Current.State != MediaPlaybackState.Failed) // (a PC with no sound device cannot play it)
                playback.Current.Position.Should().BeGreaterThan(TimeSpan.Zero, "the hidden player really plays");
            playback.Stop();
            window.IsVisible.Should().BeFalse();
            slides.Reveals.Should().Be(0, "a hidden window covered no slide show");
        });
    }
}
