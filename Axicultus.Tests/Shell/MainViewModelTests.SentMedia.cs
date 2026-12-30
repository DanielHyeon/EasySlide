using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Axicultus.Licensing;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a141, 3.5: a media row that is sent plays at once, as in Axicultuss; Space and the play button then pause it and play it on.
public partial class MainViewModelTests
{
    private static (MediaPlaybackState, string?, TimeSpan) Clip(SoundRig rig) => (rig.Vm.Media.State, rig.Vm.Media.Source, rig.Vm.Media.Position);

    private static void At(SoundRig rig, int seconds) => rig.Playback.ReportFilePosition(rig.Vm.Media.Source, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(60));

    // Each way to send the row "clip", from a running show or as the show's start.
    private static async Task SendClipAsync(SoundRig rig, LiveQueueItem clip, string how)
    {
        var vm = rig.Vm;
        if (how is "next" or "last" or "next, not rotating") vm.SelectedItem = rig.Song; else vm.SelectedItem = clip;
        await Task.Delay(50);
        await (how switch
        {
            "live" => vm.GoLiveCommand.ExecuteAsync(null),
            "live and next" => vm.SendToOutputAndNextCommand.ExecuteAsync(null),
            "next" => vm.NextOutputItemCommand.ExecuteAsync(null),
            "copy" => Run(vm.CopyPreviewToOutputCommand),
            "copy and next" => Run(vm.CopyPreviewToOutputAndNextCommand),
            "copy, black off" => Run(vm.CopyPreviewToOutputAndClearBlackCommand),
            "preview to live" => vm.PreviewToLiveCommand.ExecuteAsync(null),
            "last" => vm.LastOutputItemCommand.ExecuteAsync(null),
            "next, not rotating" => vm.JumpToNextNonRotateOutputItemCommand.ExecuteAsync(null),
            "output start" => StartFromOutputAsync(vm, clip),
            _ => throw new ArgumentException(how),
        });
        await Task.Delay(50);

        static Task Run(ICommand command) { command.Execute(null); return Task.CompletedTask; }
        static Task StartFromOutputAsync(MainViewModel vm, LiveQueueItem clip) { vm.OutputItem = clip; return vm.ToggleOutputLiveCommand.ExecuteAsync(null); }
    }

    [Theory]
    [InlineData("live", false)]
    [InlineData("live and next", false)]
    [InlineData("output start", false)]
    [InlineData("live", true)]
    [InlineData("live and next", true)]
    [InlineData("next", true)]
    [InlineData("copy", true)]
    [InlineData("copy and next", true)]
    public async Task ASentVideoRow_PlaysAtOnce_AndSpacePausesIt(string how, bool showRuns)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue([rig.Song, clip, rig.Mp3]);
        if (showRuns) await GoLiveAsync(rig, rig.Song);

        await SendClipAsync(rig, clip, how);

        rig.Vm.Session.Current.CurrentItemId.Should().Be("clip");
        (rig.Window.Sounding, rig.Player.Sounding, rig.Playback.Current.SentFor).Should().Be((true, false, "clip"));
        Clip(rig).Should().Be((MediaPlaybackState.Playing, clip.ContentPath, TimeSpan.Zero));
        rig.Vm.OutputMediaStatusText.Should().StartWith(UiText.Get("MediaPlaybackViewModel", "Playing"));
        if (how.EndsWith("and next", StringComparison.Ordinal)) rig.Vm.SelectedItem!.Id.Should().Be("mp3");

        PressMediaKey(rig, Key.Space).Should().BeTrue();
        (rig.Vm.Media.State, rig.Window.Sounding).Should().Be((MediaPlaybackState.Paused, false));
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        (rig.Vm.Media.State, rig.Window.Sounding).Should().Be((MediaPlaybackState.Playing, true));
    }

    // At the send, not when the audience sees the output again.
    [Theory]
    [InlineData("black", "live and next")]
    [InlineData("black", "copy")]
    [InlineData("black", "next")]
    [InlineData("clear", "copy")]
    [InlineData("clear", "next")]
    [InlineData("hide", "next")]
    public async Task AVideoRowSentWhileTheOutputIsCovered_PlaysAtTheSend(string cover, string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue([rig.Song, clip, rig.Mp3]);
        await GoLiveAsync(rig, rig.Song);
        var toggle = cover switch { "black" => rig.Vm.ToggleOutputBlackCommand, "clear" => rig.Vm.ToggleOutputClearCommand, _ => rig.Vm.HideOutputCommand };
        await toggle.ExecuteAsync(null);

        await SendClipAsync(rig, clip, how);

        rig.Vm.Session.Current.CurrentItemId.Should().Be("clip");
        (rig.Vm.Media.State, rig.Window.Sounding).Should().Be((MediaPlaybackState.Playing, true));
        if (how == "live and next") return; // (the send itself uncovers the output)
        rig.Vm.Session.Current.State.Should().Be(LiveState.Hidden);
        int loads = rig.Window.Loads;
        At(rig, 7);
        await toggle.ExecuteAsync(null);
        Clip(rig).Should().Be((MediaPlaybackState.Playing, clip.ContentPath, TimeSpan.FromSeconds(7)), "uncovered it goes on");
        rig.Window.Loads.Should().Be(loads);
    }

    [Theory]
    [InlineData("playing", MediaPlaybackState.Playing, 7)]
    [InlineData("paused", MediaPlaybackState.Paused, 7)]
    [InlineData("stopped", MediaPlaybackState.Playing, 0)]
    [InlineData("ended", MediaPlaybackState.Playing, 0)]
    [InlineData("ended, new place", MediaPlaybackState.Playing, 40)]
    [InlineData("failed", MediaPlaybackState.Playing, 0)]
    public async Task AVideoRowSentAgain(string state, MediaPlaybackState then, int at)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await GoLiveAsync(rig, clip);
        At(rig, 7);
        int loads = rig.Window.Loads;
        if (state == "paused") PressMediaKey(rig, Key.Space).Should().BeTrue();
        else if (state == "stopped") rig.Vm.Media.StopCommand.Execute(null);
        else if (state == "failed") rig.Playback.ReportFileFailure(clip.ContentPath!, new MediaPlaybackException("broken"));
        else if (state.StartsWith("ended", StringComparison.Ordinal)) rig.Playback.ReportFileEnded(clip.ContentPath!);
        if (state == "ended, new place") rig.Vm.Media.PagePositionSeconds = 40;

        await GoLiveAsync(rig, clip);

        Clip(rig).Should().Be((then, clip.ContentPath, TimeSpan.FromSeconds(at)));
        rig.Window.Sounding.Should().Be(then == MediaPlaybackState.Playing);
        rig.Window.Loads.Should().Be(state == "failed" ? loads + 1 : loads, "an open file is not opened again");
    }

    // Another item was live meanwhile, or another row of the same file is sent: the clip goes on where it stands.
    [Theory]
    [InlineData("paused", 7)]
    [InlineData("stopped", 0)]
    public async Task AVideoRowThatComesBack_PlaysAtOnce(string state, int at)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await GoLiveAsync(rig, clip);
        At(rig, 7);
        if (state == "paused") PressMediaKey(rig, Key.Space).Should().BeTrue(); else rig.Vm.Media.StopCommand.Execute(null);
        await GoLiveAsync(rig, rig.Song);
        rig.Window.Sounding.Should().BeFalse();

        await GoLiveAsync(rig, clip);

        (Clip(rig), rig.Window.Sounding).Should().Be(((MediaPlaybackState.Playing, clip.ContentPath, TimeSpan.FromSeconds(at)), true));
    }

    [Fact]
    public async Task TheFilesOtherRow_SentWhileTheClipIsPaused_Plays()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue([.. rig.Vm.Queue, clip with { Id = "clip again" }]);
        await GoLiveAsync(rig, rig.Vm.Queue.Single(row => row.Id == "clip"));
        PressMediaKey(rig, Key.Space).Should().BeTrue();

        await GoLiveAsync(rig, rig.Vm.Queue[^1]);

        (rig.Vm.Media.State, rig.Window.Sounding, rig.Playback.Current.SentFor).Should().Be((MediaPlaybackState.Playing, true, "clip again"));
    }

    // The gap screen was on the output meanwhile: the row was the last one sent, but it was not live.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APausedVideoRow_ThatComesBackFromTheGapScreen_Plays(bool black)
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.GapItemOption, GapItemMode.Default).Succeeded.Should().BeTrue();
        var rig = VideoRig(folder, out var clip, settings);
        await GoLiveAsync(rig, clip);
        At(rig, 7);
        PressMediaKey(rig, Key.Space).Should().BeTrue();
        if (black) await rig.Vm.ToggleOutputBlackCommand.ExecuteAsync(null);
        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);
        rig.Vm.IsGapItemOnDisplay.Should().BeTrue();

        await rig.Vm.PreviousOutputItemCommand.ExecuteAsync(null);

        rig.Vm.Session.Current.CurrentItemId.Should().Be("clip");
        (Clip(rig), rig.Window.Sounding).Should().Be(((MediaPlaybackState.Playing, clip.ContentPath, TimeSpan.FromSeconds(7)), true));
    }

    [Fact]
    public async Task APausedLiveVideoRow_WhoseOptionsWereEdited_StaysPausedAtItsSend()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await GoLiveAsync(rig, clip);
        At(rig, 7);
        PressMediaKey(rig, Key.Space).Should().BeTrue();
        int at = rig.Vm.Queue.IndexOf(clip);
        rig.Vm.Queue[at] = clip with { UseIndividualFormatting = true, FormatData = new ItemMediaOptions(Flags: 1 | 4).ApplyTo("") };

        await GoLiveAsync(rig, rig.Vm.Queue[at]);

        (Clip(rig), rig.Playback.Current.IsMuted).Should().Be(((MediaPlaybackState.Paused, clip.ContentPath, TimeSpan.FromSeconds(7)), true));
    }

    // The show ended and the operator paused the row's video in a window of its own: the next show plays it.
    [Fact]
    public async Task ANewShowWithTheLastShowsRow_PlaysItsPausedVideo()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await GoLiveAsync(rig, clip);
        await rig.Vm.ToggleOutputLiveCommand.ExecuteAsync(null);
        rig.Vm.IsShowRunning.Should().BeFalse();
        PressPlay(rig, clip, "page");
        At(rig, 7);
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused);

        await GoLiveAsync(rig, clip);

        (Clip(rig), rig.Window.Sounding).Should().Be(((MediaPlaybackState.Playing, clip.ContentPath, TimeSpan.FromSeconds(7)), true));
    }

    // With the show off a copy sends nothing: it only prepares the output area.
    [Fact]
    public void AMissingFile_CopiedWithTheShowOff_IsNoSend()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        File.Delete(clip.ContentPath!);
        rig.Vm.SelectedItem = clip;

        rig.Vm.CopyPreviewToOutputCommand.Execute(null);

        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "OutputReady", clip.Title));
    }

    [Fact]
    public async Task ASentVideoThatRepeats_BeginsAgainAtItsEnd()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.SelectedItem = clip;
        rig.Vm.Media.PageToggleRepeatCommand.Execute(null);
        await SetPlaceAsync(rig, clip, 40);
        await GoLiveAsync(rig, clip);

        rig.Playback.ReportFileEnded(clip.ContentPath!);

        Clip(rig).Should().Be((MediaPlaybackState.Playing, clip.ContentPath, TimeSpan.Zero));
        rig.Vm.Media.IsRepeatEnabled.Should().BeTrue();
    }

    // The show starts with the row whose video plays, or is paused, with no show: it is the show's from where it is.
    [Theory]
    [InlineData("page", false)]
    [InlineData("page", true)]
    [InlineData("strip", false)]
    [InlineData("output", false)]
    [InlineData("output", true)]
    public async Task AShowThatStartsWithTheRowOfTheVideoThatPlays_GoesOnWithIt(string how, bool paused)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        PressPlay(rig, clip, how);
        At(rig, 7);
        if (paused) rig.Vm.Media.PlayPauseCommand.Execute(null);
        int loads = rig.Window.Loads;

        await GoLiveAsync(rig, clip);

        Clip(rig).Should().Be((MediaPlaybackState.Playing, clip.ContentPath, TimeSpan.FromSeconds(7)));
        (rig.Window.Sounding, rig.Player.Holds, rig.Playback.Current.SentFor).Should().Be((true, false, "clip"));
        if (how != "output") rig.Window.Loads.Should().Be(loads, "its picture does not go away");
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Output.Current.IsOpen.Should().BeTrue("the window is the show's now");
    }

    [Theory]
    [InlineData("live", false)]
    [InlineData("live", true)]
    [InlineData("next", true)]
    public async Task AVideoRowWhoseFileIsMissing_PlaysNothing_AndNamesIt(string how, bool showRuns)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue([rig.Song, clip, rig.Mp3]);
        if (showRuns) await GoLiveAsync(rig, rig.Song);
        File.Delete(clip.ContentPath!);

        await SendClipAsync(rig, clip, how);

        AnySound(rig).Should().BeFalse();
        rig.Vm.Media.IsPlayingOrPaused.Should().BeFalse();
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "OutputMediaNotFound", clip.ContentPath!));
    }

    // The operator hears of it at each send, not only when the audience sees the output (as in Axicultuss under Black or Clear).
    [Theory]
    [InlineData("none", "live and next")]
    [InlineData("none", "copy")]
    [InlineData("none", "copy and next")]
    [InlineData("black", "live and next")]
    [InlineData("black", "copy")]
    [InlineData("black", "copy and next")]
    [InlineData("black", "copy, black off")]
    [InlineData("black and clear", "copy, black off")]
    [InlineData("black", "preview to live")]
    [InlineData("black", "next")]
    [InlineData("black", "last")]
    [InlineData("black", "next, not rotating")]
    [InlineData("clear", "copy")]
    [InlineData("clear", "next")]
    [InlineData("hide", "next")]
    public async Task AMissingFile_IsNamedAtEachSend_AlsoWhileTheOutputIsCovered(string cover, string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue(how == "last" ? [rig.Song, clip] : [rig.Song, clip, rig.Mp3]);
        await GoLiveAsync(rig, rig.Song);
        if (cover is "clear" or "black and clear") await rig.Vm.ToggleOutputClearCommand.ExecuteAsync(null);
        if (cover.StartsWith("black", StringComparison.Ordinal)) await rig.Vm.ToggleOutputBlackCommand.ExecuteAsync(null);
        if (cover == "hide") await rig.Vm.HideOutputCommand.ExecuteAsync(null);
        File.Delete(clip.ContentPath!);

        await SendClipAsync(rig, clip, how);

        rig.Vm.Session.Current.CurrentItemId.Should().Be("clip");
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "OutputMediaNotFound", clip.ContentPath!));
        (AnySound(rig), rig.Vm.Media.IsPlayingOrPaused).Should().Be((false, false));
    }

    [Theory]
    [InlineData("live")]
    [InlineData("live and next")]
    [InlineData("output start")]
    public async Task OutputMonitorNone_ASentVideoRowDoesNotPlay(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.DefaultOutputMonitorId, "None").Succeeded.Should().BeTrue();
        var rig = VideoRig(folder, out var clip, settings);

        await SendClipAsync(rig, clip, how);

        (AnySound(rig), rig.Vm.Media.IsPlayingOrPaused, rig.Vm.IsShowRunning).Should().Be((false, false, false));
        rig.Vm.StatusText.Should().Be(UiText.Get("MainViewModel", "OutputDisabled"));
    }

    [Theory]
    [InlineData("order")]
    [InlineData("outside")]
    public async Task ALicenceThatRefusesTheSend_PlaysNothing(string row)
    {
        using var folder = TempSettingsFolder.Create();
        string file = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(file, "clip");
        var playback = new MediaPlaybackService(new AttachableMediaPlaybackBackend(() => new SoundRecorder(), () => new SoundRecorder()));
        using var sut = CreateSut(seedSampleQueue: false, playback: playback, licence: LicenceOf(row == "order" ? LicenceGateKind.Locked : LicenceGateKind.Grace));
        LiveQueueItem clip = new("clip", "Clip", LiveItemKinds.Media) { ContentPath = file };
        if (row == "order")
        {
            sut.LoadQueue([clip]);
            sut.SelectedItem = sut.Queue[0];
        }
        else sut.PreviewMediaSource(file);

        await sut.GoLiveCommand.ExecuteAsync(null);
        await sut.SendToOutputAndNextCommand.ExecuteAsync(null);

        (sut.IsShowRunning, sut.Media.IsPlayingOrPaused).Should().Be((false, false));
        sut.LicenceRefusalText.Should().NotBeEmpty();
    }

    // The show starts from the output area with another video than the one that plays in its own window, a song chosen.
    [Fact]
    public async Task AShowThatStartsWithAnotherVideoRow_NotChosen_PlaysThatOne()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        string other = Path.Combine(folder.Root, "other.mp4");
        File.WriteAllText(other, "clip");
        rig.Vm.LoadQueue([.. rig.Vm.Queue, new("other", "Other", LiveItemKinds.Media) { ContentPath = other }]);
        PressPlay(rig, clip, "page");
        rig.Vm.SelectedItem = rig.Song;
        rig.Vm.OutputItem = rig.Vm.Queue[^1];

        await rig.Vm.ToggleOutputLiveCommand.ExecuteAsync(null);

        (rig.Vm.IsShowRunning, rig.Vm.Session.Current.CurrentItemId).Should().Be((true, "other"));
        (rig.Vm.Media.Source, rig.Vm.Media.State, rig.Window.Sounding, rig.Playback.Current.SentFor).Should().Be((other, MediaPlaybackState.Playing, true, "other"));
    }

    // The live camera keeps the output: it has its own switch.
    [Fact]
    public async Task AVideoRowSentUnderTheLiveCamera_DoesNotTakeItDown()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await GoLiveAsync(rig, rig.Song);
        rig.Vm.ToggleOutputCameraCommand.Execute(null);

        await GoLiveAsync(rig, clip);

        (rig.Vm.IsOutputCameraOn, rig.Window.Sounding).Should().Be((true, true));
        (rig.Vm.Session.Current.CurrentItemId, rig.Vm.LiveRow!.Id, rig.Vm.Media.HasCamera).Should().Be(("clip", "clip", true));
    }

    // A camera that shows nothing any more keeps nothing.
    [Theory]
    [InlineData("off", "live")]
    [InlineData("stopped", "live")]
    [InlineData("failed", "live")]
    [InlineData("off", "next")]
    [InlineData("stopped", "next")] // (the row was not chosen before: the camera is still what is loaded)
    [InlineData("failed", "next")]
    public async Task AVideoRowSentAfterTheLiveCamera_PlaysAtOnce(string camera, string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue([rig.Song, clip, rig.Mp3]);
        await GoLiveAsync(rig, rig.Song);
        if (camera == "failed") rig.Window.Broken = true;
        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        rig.Window.Broken = false;
        if (camera == "off") rig.Vm.ToggleOutputCameraCommand.Execute(null);
        else if (camera == "stopped") rig.Vm.Media.StopCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(camera switch { "off" => MediaPlaybackState.Empty, "stopped" => MediaPlaybackState.Stopped, _ => MediaPlaybackState.Failed });

        await SendClipAsync(rig, clip, how);

        (Clip(rig), rig.Window.Sounding).Should().Be(((MediaPlaybackState.Playing, clip.ContentPath, TimeSpan.Zero), true));
    }

    // The camera of a ROW ends like any other row's medium when a media row is sent; it is not the live camera's switch.
    [Theory]
    [InlineData("strip", "clip", "next")]
    [InlineData("strip", "clip", "live")]
    [InlineData("strip", "mp3", "next")]
    [InlineData("strip", "mp3", "live")]
    [InlineData("output", "clip", "next")]
    [InlineData("output", "clip", "copy")]
    public async Task AMediaRowSentAfterACameraRow_PlaysAtOnce(string cameraBy, string row, string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        var sent = row == "clip" ? clip : rig.Mp3;
        rig.Vm.LoadQueue([CameraRow(1) with { Id = "camera" }, sent]);
        await GoLiveAsync(rig, rig.Vm.Queue[0]);
        (cameraBy == "strip" ? rig.Vm.PlayOutputMediaCommand : rig.Vm.PlaySelectedWorshipMediaOnOutputCommand).Execute(null);
        rig.Vm.IsOutputCameraOn.Should().BeTrue();

        if (how == "next") await rig.Vm.NextOutputItemCommand.ExecuteAsync(null); else await SendClipAsync(rig, sent, how);

        rig.Vm.Session.Current.CurrentItemId.Should().Be(sent.Id);
        (rig.Vm.Media.Source, rig.Vm.Media.State, rig.Vm.IsOutputCameraOn).Should().Be((sent.ContentPath, MediaPlaybackState.Playing, false));
        (row == "clip" ? rig.Window : rig.Listener).Sounding.Should().BeTrue();
    }

    // The camera of a row, and then the live camera's own switch: it is the switch's camera.
    [Fact]
    public async Task TheLiveCameraSwitchedOnAfterACameraRow_KeepsTheOutput()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue([CameraRow(1) with { Id = "camera" }, clip]);
        await GoLiveAsync(rig, rig.Vm.Queue[0]);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        rig.Vm.IsOutputCameraOn.Should().BeFalse();
        rig.Vm.ToggleOutputCameraCommand.Execute(null);

        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);

        (rig.Vm.Session.Current.CurrentItemId, rig.Vm.IsOutputCameraOn).Should().Be(("clip", true));
    }

    // The live camera chosen in the camera button's menu: the switch's camera too, also the one a row had before.
    [Theory]
    [InlineData("the row's camera is on")]
    [InlineData("the row's camera was switched off")]
    public async Task TheRowsCameraChosenInTheCameraMenu_KeepsTheOutput(string before)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue([CameraRow(1) with { Id = "camera" }, clip]);
        await GoLiveAsync(rig, rig.Vm.Queue[0]);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        if (before != "the row's camera is on") rig.Vm.ToggleOutputCameraCommand.Execute(null);

        await rig.Playback.SwitchLiveCameraAsync(new("camera", "camera", 1), rig.Vm.EnsureCameraOutputDisplay().Id, default);
        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);

        (rig.Vm.Session.Current.CurrentItemId, rig.Vm.IsOutputCameraOn, rig.Vm.Media.HasCamera).Should().Be(("clip", true, true));
    }

    // What Axicultus does today: a song has no medium that would take the player, so a row's camera stays on until its switch or a medium.
    [Fact]
    public async Task ASongSentAfterACameraRow_LeavesTheCameraOn()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out _);
        rig.Vm.LoadQueue([CameraRow(1) with { Id = "camera" }, rig.Song]);
        await GoLiveAsync(rig, rig.Vm.Queue[0]);
        rig.Vm.PlayOutputMediaCommand.Execute(null);

        await rig.Vm.NextOutputItemCommand.ExecuteAsync(null);

        (rig.Vm.Session.Current.CurrentItemId, rig.Vm.IsOutputCameraOn, rig.Window.Sounding).Should().Be((rig.Song.Id, true, true));
    }

    // The same file stands in two rows. Which one was sent last is known by the list, also when its row was edited or the list loaded again.
    [Theory]
    [InlineData("nothing", "other", true)]
    [InlineData("first row edited", "other", true)]
    [InlineData("list loaded again", "other", true)]
    [InlineData("first row deleted", "other", true)]
    [InlineData("nothing", "same", false)]
    [InlineData("first row edited", "same", false)]
    [InlineData("list loaded again", "same", false)]
    [InlineData("list loaded again", "the second, again", false)]
    public async Task TheClipIsPaused_AndARowOfItsFileIsSent(string before, string row, bool plays)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue([.. rig.Vm.Queue, clip with { Title = "second" }]);
        int first = rig.Vm.Queue.Count - 2;
        await GoLiveAsync(rig, rig.Vm.Queue[row == "the second, again" ? first + 1 : first]);
        At(rig, 7);
        PressMediaKey(rig, Key.Space).Should().BeTrue();
        if (before == "first row edited") rig.Vm.Queue[first] = rig.Vm.Queue[first] with { UseIndividualFormatting = true };
        else if (before == "list loaded again") rig.Vm.LoadQueue([.. rig.Vm.Queue.Select(r => r with { })]);
        else if (before == "first row deleted") rig.Vm.Queue.RemoveAt(first);

        await GoLiveAsync(rig, row == "same" ? rig.Vm.Queue[first] : rig.Vm.Queue[^1]);

        Clip(rig).Should().Be((plays ? MediaPlaybackState.Playing : MediaPlaybackState.Paused, clip.ContentPath, TimeSpan.FromSeconds(7)));
    }

    // The rotation's tick is a send like any other: a clip that ended or was stopped begins again. The one live row that is paused
    // stays paused, as at any send of the same row.
    [Theory]
    [InlineData("ended", 1, true, 0)]
    [InlineData("stopped", 1, true, 0)]
    [InlineData("paused", 1, false, 7)]
    [InlineData("paused", 2, true, 7)]
    [InlineData("stopped", 2, true, 0)]
    public async Task TheRotationsTick_IsASend(string state, int rows, bool plays, int at)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue(rows == 1 ? [clip] : [clip, rig.Song with { Lyrics = "one" }]);
        await GoLiveAsync(rig, rig.Vm.Queue[0]);
        rig.Vm.ActiveAutoRotateMode = AutoRotateMode.GroupRepeat;
        rig.Vm.IsAutoRotating = true;
        At(rig, 7);
        if (state == "paused") rig.Vm.Media.PlayPauseCommand.Execute(null);
        else if (state == "stopped") rig.Vm.Media.StopCommand.Execute(null);
        else rig.Playback.ReportFileEnded(clip.ContentPath!);

        for (int i = 0; i < rows; i++)
        {
            rig.Vm.AdvanceAutoRotation();
            await Task.Delay(50);
            if (i < rows - 1) (rig.Vm.Session.Current.CurrentItemId, rig.Window.Sounding).Should().Be((rig.Song.Id, false));
        }

        rig.Vm.Session.Current.CurrentItemId.Should().Be("clip");
        (Clip(rig), rig.Window.Sounding).Should().Be(((plays ? MediaPlaybackState.Playing : MediaPlaybackState.Paused, clip.ContentPath, TimeSpan.FromSeconds(at)), plays));
    }

    // The monitor is set to "None" while the show runs: a send is refused, covered or not.
    [Theory]
    [InlineData("", "copy")]
    [InlineData("black", "copy")]
    [InlineData("clear", "copy")]
    [InlineData("hide", "copy")]
    [InlineData("black", "next")]
    [InlineData("clear", "next")]
    [InlineData("hide", "next")]
    [InlineData("black", "live and next")]
    public async Task TheMonitorSetToNoneInAShow_ASentVideoRowDoesNotPlay(string cover, string how)
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        var rig = VideoRig(folder, out var clip, settings);
        rig.Vm.LoadQueue([rig.Song, clip, rig.Mp3]);
        await GoLiveAsync(rig, rig.Song);
        if (cover == "black") await rig.Vm.ToggleOutputBlackCommand.ExecuteAsync(null);
        else if (cover == "clear") await rig.Vm.ToggleOutputClearCommand.ExecuteAsync(null);
        else if (cover == "hide") await rig.Vm.HideOutputCommand.ExecuteAsync(null);
        settings.Set(AxicultusSettingKeys.DefaultOutputMonitorId, "None").Succeeded.Should().BeTrue();
        rig.Vm.IsOutputDisabled.Should().BeTrue();

        await SendClipAsync(rig, clip, how);

        (AnySound(rig), rig.Vm.Media.IsPlayingOrPaused).Should().Be((false, false));
        rig.Vm.StatusText.Should().Be(UiText.Get("MainViewModel", "OutputDisabled"));
    }

    // What is no send starts nothing: the row is only chosen, or the live item is drawn again.
    [Theory]
    [InlineData("chosen")]
    [InlineData("refresh")]
    [InlineData("black")]
    [InlineData("clear")]
    [InlineData("prepared")]
    public async Task WithoutASend_NoVideoStarts(string what)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        if (what == "prepared") // (the output is off: the row only waits in the output area)
        {
            rig.Vm.SelectedItem = clip;
            rig.Vm.CopyPreviewToOutputCommand.Execute(null);
        }
        else if (what == "chosen")
        {
            await GoLiveAsync(rig, rig.Song);
            rig.Vm.SelectedItem = clip;
        }
        else
        {
            await GoLiveAsync(rig, clip);
            rig.Vm.Media.StopCommand.Execute(null);
            if (what == "refresh") rig.Vm.RefreshOutputVisualCommand.Execute(null);
            else for (int i = 0; i < 2; i++) await (what == "black" ? rig.Vm.ToggleOutputBlackCommand : rig.Vm.ToggleOutputClearCommand).ExecuteAsync(null);
        }
        await Task.Delay(50);

        (AnySound(rig), rig.Vm.Media.IsPlayingOrPaused).Should().Be((false, false));
    }

    // A sound row the same.
    [Theory]
    [InlineData("none", MediaPlaybackState.Playing, 0)]
    [InlineData("paused", MediaPlaybackState.Paused, 7)]
    [InlineData("stopped", MediaPlaybackState.Playing, 0)]
    public async Task ASentSoundRow_PlaysAtOnce(string sentBefore, MediaPlaybackState then, int at)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        if (sentBefore != "none")
        {
            await GoLiveAsync(rig, rig.Mp3);
            At(rig, 7);
            (sentBefore == "paused" ? rig.Vm.Media.PlayPauseCommand : rig.Vm.Media.StopCommand).Execute(null);
        }

        await GoLiveAsync(rig, rig.Mp3);

        Clip(rig).Should().Be((then, rig.Mp3.ContentPath, TimeSpan.FromSeconds(at)));
        (rig.Listener.Sounding, rig.Window.Sounding, rig.Vm.Media.IsByHand).Should().Be((then == MediaPlaybackState.Playing, false, false));
    }

    // A camera row waits as before, in both states of the show.
    [Fact]
    public async Task ASentCameraRow_IsNotTurnedOn()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out _);
        rig.Vm.LoadQueue([rig.Song, CameraRow(1) with { Id = "camera" }]);

        await GoLiveAsync(rig, rig.Vm.Queue[^1]);

        AnySound(rig).Should().BeFalse();
    }
}
