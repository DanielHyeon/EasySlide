using System;
using System.IO;
using System.Threading.Tasks;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Media;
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
        public int Loads;
        public void Load(MediaPlaybackSnapshot snapshot) { Sounding = false; Loads++; }
        public void Play() => Sounding = true;
        public void Pause() => Sounding = false;
        public void Stop() => Sounding = false;
        public void Seek(TimeSpan position) { }
        public void ApplySettings(MediaPlaybackSnapshot snapshot) { }
        public void Unload() => Sounding = false;
    }

    private sealed record SoundRig(MainViewModel Vm, MediaPlaybackService Playback, SoundRecorder Window, SoundRecorder Player,
        SoundRecorder Listener, OutputWindowService Output, ShortcutRegistry Keys, LiveQueueItem Song, LiveQueueItem Mp3);

    // The real view model, playback service and bridge. The three backends record; the window's one is attached and
    // detached as the real audience window does it.
    private static SoundRig CreateSoundRig(TempSettingsFolder folder)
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
        var vm = CreateSut(output: output, seedSampleQueue: false, playback: playback);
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
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Empty);
        rig.Vm.AudienceOutputOn.Should().BeFalse("nothing plays: the mark must not stay held");
    }

    [Fact]
    public async Task SoundFileOnOutput_Esc_StopsTheMusic_NotTheShow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Vm.SelectedItem = rig.Song;
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.SelectedItem = rig.Mp3;
        rig.Vm.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);

        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        await Task.Delay(200);

        rig.Vm.IsShowRunning.Should().BeTrue("the first Esc belongs to the music");
        rig.Player.Sounding.Should().BeFalse();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Empty, "the keys go back to the live item (Space = next verse)");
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

        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Empty, "a stopped transport would take Space from the lyrics");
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

        if (rig.Vm.Media.PlayPauseCommand.CanExecute(null))
        {
            rig.Vm.Media.PlayPauseCommand.Execute(null);
            rig.Listener.Sounding.Should().BeTrue("the preview's play button works again after a show");
        }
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
    public void SoundFilePlayedWithNoWindow_IsNotEndedByAnOutputChangeThatClosesNothing()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Vm.SelectedItem = rig.Mp3;
        rig.Vm.Media.PlayPauseCommand.Execute(null);

        rig.Output.Close(); // (no window was open)

        rig.Listener.Sounding.Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
    }
}
