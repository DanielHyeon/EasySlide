using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a141: the media rules that differed between Axicultus and Axicultuss. A sound file the operator started plays on, whatever button
// started it; a video needs no output window; the output strip is there without a show; a place set on the bar is where a send starts.
public partial class MainViewModelTests
{
    // Every other way to start a sound file than its row's own (those: MainViewModelTests.HandSound).
    private static void StartSound(HandRig rig, string how)
    {
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        (how switch
        {
            "page" => rig.Vm.Media.PagePlayCommand,
            "page restart" => rig.Vm.Media.PageRestartCommand,
            "tool row" => rig.Vm.Media.PlayPauseCommand,
            _ => rig.Vm.PlaySelectedWorshipMediaOnOutputCommand,
        }).Execute(null);
        rig.Rows.Playback.Current.State.Should().Be(MediaPlaybackState.Playing);
        rig.Rows.Playback.ReportFilePosition(rig.Sound, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60));
    }

    [Theory]
    [InlineData("page", "stop")]
    [InlineData("page", "esc")]
    [InlineData("page", "close")]
    [InlineData("page", "x")]
    [InlineData("page restart", "stop")]
    [InlineData("tool row", "esc")]
    [InlineData("output", "stop")]
    [InlineData("output", "esc")]
    [InlineData("output", "close")]
    [InlineData("output", "x")]
    public async Task ASoundTheOperatorStarted_PlaysOn_FromBeforeTheShowToAfterIt(string how, string end)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        StartSound(rig, how);
        int loads = rig.Listener.Loads;

        foreach (string row in new[] { "song", "bible", "deck", "text" })
        {
            await rig.SendAsync(row);
            rig.Plays.Should().BeTrue($"'{row}' has no medium");
        }
        await rig.Vm.ToggleOutputBlackCommand.ExecuteAsync(null);
        rig.Plays.Should().BeTrue("Black hides pictures");
        await rig.Vm.ToggleOutputBlackCommand.ExecuteAsync(null);
        await EndAsync(rig, end);

        rig.Vm.IsShowRunning.Should().BeFalse();
        rig.Plays.Should().BeTrue();
        (rig.Listener.Loads, rows.Playback.Current.Position).Should().Be((loads, TimeSpan.FromSeconds(7)), "it was not started again");
        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue("with no show Esc ends the sound");
        rig.Listener.Sounding.Should().BeFalse();
        rig.Vm.AudienceOutputOn.Should().Be(rows.Output.Current.IsOpen);
    }

    private static async Task EndAsync(HandRig rig, string end)
    {
        if (end == "esc") rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        else if (end == "stop") await rig.Vm.StopLiveCommand.ExecuteAsync(null);
        else if (end == "close") await rig.Vm.CloseOutputCommand.ExecuteAsync(null);
        else rig.Rows.Output.Close();
        await Task.Delay(100);
    }

    // The output window is open when it starts: the sound is not that window's.
    [Theory]
    [InlineData("page", "stop", false)]
    [InlineData("page", "x", false)]
    [InlineData("page", "close", true)]
    [InlineData("tool row", "x", false)]
    [InlineData("output", "stop", false)]
    [InlineData("output", "x", true)]
    public async Task ASoundTheOperatorStartedInAShow_PlaysOn_OverSendsAndTheShowsEnd(string how, string end, bool paused)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("song");
        StartSound(rig, how);
        if (paused) rig.Vm.Media.PagePlayCommand.Execute(null);

        await rig.SendAsync("song 2");
        await EndAsync(rig, end);
        if (paused) rig.Vm.Media.PagePlayCommand.Execute(null);

        rig.Plays.Should().BeTrue();
        rows.Playback.Current.Position.Should().Be(TimeSpan.FromSeconds(7));
    }

    [Theory]
    [InlineData("page", "video")]
    [InlineData("page", "song with a sound")]
    [InlineData("output", "video")]
    [InlineData("output", "other sound")]
    public async Task ASoundTheOperatorStarted_Stops_WhenARowWithItsOwnMediumIsSent(string how, string row)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("song");
        StartSound(rig, how);

        await rig.SendAsync(row);

        bool plays = !row.StartsWith("song", StringComparison.Ordinal); // (a media row plays at the send; a song's sound waits for the play button)
        (rig.Listener.Sounding || rig.Window.Sounding, rig.Vm.Media.IsPlayingOrPaused).Should().Be((plays, plays));
        if (!plays) rig.Vm.PlayOutputMediaCommand.Execute(null);
        rows.Playback.Current.Source.Should().Be(row == "video" ? rows.Clip : rig.Linked);
    }

    // The sound of the sent row keeps its rule, whichever button starts it.
    [Theory]
    [InlineData("page", false)]
    [InlineData("output", false)]
    [InlineData("page", true)]
    [InlineData("output", true)]
    public async Task TheSentRowsOwnSound_EndsWithItsRow(string how, bool startedBefore)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        if (startedBefore) StartSound(rig, how);
        await rig.SendAsync("sound");
        if (!startedBefore)
        {
            rig.Vm.Media.StopCommand.Execute(null); // (the send played it)
            StartSound(rig, how);
        }
        (rig.Plays, rig.Vm.Media.IsByHand).Should().Be((true, false));

        await rig.SendAsync("text");

        (rig.Listener.Sounding || rig.Window.Sounding).Should().BeFalse();
    }

    // a116: Ctrl+Shift+M and Ctrl+M are the sound's in a show, whatever row is chosen; it stays theirs after its own end too.
    [Theory]
    [InlineData("other sound", false)]
    [InlineData("other sound", true)]
    [InlineData("video", false)]
    [InlineData("video", true)]
    public async Task TheOperatorsSoundThatIsOverInAShow_StartsAgainByCtrlM(string chosen, bool endsByItself)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("song");
        StartSound(rig, "page");
        rig.Vm.SelectedItem = rig.Vm.Queue.Single(item => item.Id == chosen);

        if (endsByItself) rows.Playback.ReportFileEnded(rig.Sound); else rig.Keys.TryInvoke(MainCommandIds.SoundStop).Should().BeTrue();
        rig.Listener.Sounding.Should().BeFalse();
        rig.Keys.TryInvoke(MainCommandIds.SoundPlayPause).Should().BeTrue();

        rig.Plays.Should().BeTrue();
        rig.Vm.Media.IsByHand.Should().BeTrue();
    }

    [Fact]
    public async Task ASoundThatWaits_IsPlayedByCtrlM_WhileAPausedVideoIsSetAside()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("video");
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Vm.SelectedItem = rig.Vm.Queue.Single(item => item.Id == "other sound");
        rig.Keys.TryInvoke(MainCommandIds.SoundPlayPause).Should().BeFalse("the video is on the output");
        rig.Vm.PublishNotice("come in").Should().BeTrue();

        rig.Keys.TryInvoke(MainCommandIds.SoundPlayPause).Should().BeTrue();

        (rows.Playback.Current.Source, rows.Playback.Current.State).Should().Be((rig.Linked, MediaPlaybackState.Playing));
    }

    // Pause and play are not a start: under a notice too it is the sent row's sound, and ends with it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSentRowsSound_PausedAndPlayed_IsNotTheOperators(bool notice)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("sound");
        if (notice) rig.Vm.PublishNotice("come in").Should().BeTrue();
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        (rig.Plays, rig.Vm.Media.IsByHand).Should().Be((true, false));

        await rig.SendAsync("song");

        rig.Listener.Sounding.Should().BeFalse();
    }

    // The scenario "직접 재생한 소리가 나고 있다" (media-row-options).
    [Theory]
    [InlineData("double click", false)]
    [InlineData("page", false)]
    [InlineData("page", true)]
    public async Task ARowWhoseFileIsMissing_TakesNothingOver_TheOperatorsSoundPlaysOn(string how, bool black)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        await rig.SendAsync("song");
        if (how == "page") StartSound(rig, how); else await StartByHandAsync(rig);
        if (black) await rig.Vm.ToggleOutputBlackCommand.ExecuteAsync(null);
        File.Delete(rows.Clip);

        rig.Vm.SelectedItem = rig.Vm.Queue.Single(item => item.Id == "video");
        if (black) rig.Vm.CopyPreviewToOutputCommand.Execute(null); else await rig.Vm.GoLiveCommand.ExecuteAsync(null);

        rig.Vm.Session.Current.CurrentItemId.Should().Be("video");
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "OutputMediaNotFound", rows.Clip));
        (rig.Plays, rig.Vm.Media.IsByHand).Should().Be((true, true));
        await rig.SendAsync("song");
        rig.Plays.Should().BeTrue();
    }

    // ── A video with no output window ─────────────────────────────────────────────────────────────

    private static SoundRig VideoRig(TempSettingsFolder folder, out LiveQueueItem clip, ISettingsService? settings = null)
    {
        var rig = CreateSoundRig(folder, settings: settings);
        rig.Vm.Media.ReadLength = _ => TimeSpan.FromSeconds(60);
        clip = AddClip(rig, folder);
        return rig;
    }

    private static void PressPlay(SoundRig rig, LiveQueueItem clip, string how)
    {
        rig.Vm.SelectedItem = clip;
        if (how == "strip") rig.Vm.OutputItem = clip;
        (how switch
        {
            "page" => rig.Vm.Media.PagePlayCommand,
            "page restart" => rig.Vm.Media.PageRestartCommand,
            "tool row" => rig.Vm.Media.PlayPauseCommand,
            "strip" => rig.Vm.PlayOutputMediaCommand,
            _ => rig.Vm.PlaySelectedWorshipMediaOnOutputCommand,
        }).Execute(null);
    }

    [Theory]
    [InlineData("page")]
    [InlineData("page restart")]
    [InlineData("tool row")]
    [InlineData("strip")]
    [InlineData("output")]
    public void AVideoPlayedWithNoOutputWindow_OpensItsOwn_AndStartsNoShow(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);

        PressPlay(rig, clip, how);

        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
        (how == "output" ? rig.Player : rig.Window).Sounding.Should().BeTrue();
        rig.Output.Current.IsOpen.Should().Be(how != "output", "'play on output' has a window of its own");
        if (how != "output") rig.Output.Current.Placement.IsWindowed.Should().BeFalse("it covers the output monitor");
        rig.Vm.IsShowRunning.Should().BeFalse();
        rig.Vm.OutputItem.Should().Be(how == "strip" ? clip : null);
        rig.Vm.OutputLyricsText.Should().BeEmpty();
        rig.Vm.IsVideoOnScreen.Should().BeTrue("Space and Esc are the video's");
    }

    [Theory]
    [InlineData("page", "stop")]
    [InlineData("page", "esc")]
    [InlineData("page", "end")]
    [InlineData("page", "failure")]
    [InlineData("page", "esc while paused")]
    [InlineData("tool row", "stop")]
    [InlineData("strip", "stop")]
    [InlineData("strip", "end")]
    [InlineData("output", "stop")]
    [InlineData("output", "esc")]
    [InlineData("output", "end")]
    public void TheVideosWindow_ClosesWithIt_AndTheStripGoes(string how, string end)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        PressPlay(rig, clip, how);
        rig.Vm.IsOutputMediaContext.Should().BeTrue();

        if (end == "esc while paused") rig.Vm.Media.PlayPauseCommand.Execute(null);
        if (end == "stop") rig.Vm.Media.PageStopCommand.Execute(null);
        else if (end == "end") rig.Playback.ReportFileEnded(clip.ContentPath!);
        else if (end == "failure") rig.Playback.ReportFileFailure(clip.ContentPath!, new MediaPlaybackException("broken"));
        else rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();

        rig.Output.Current.IsOpen.Should().BeFalse("no black window stays on the output monitor");
        (rig.Window.Holds, rig.Player.Sounding).Should().Be((false, false));
        rig.Vm.OutputItem.Should().Be(how == "strip" ? clip : null);
        rig.Vm.IsOutputMediaContext.Should().Be(how == "strip", "only the output area's own item has a strip now");
        rig.Vm.AudienceOutputOn.Should().BeFalse();
        if (end == "failure") return;

        rig.Vm.Media.PagePlayCommand.CanExecute(null).Should().BeTrue();
        PressPlay(rig, clip, "page");
        (rig.Output.Current.IsOpen, rig.Window.Sounding, rig.Window.At).Should().Be((true, true, TimeSpan.Zero), "it plays again, from its beginning");
    }

    [Fact]
    public void AVideoThatRepeats_KeepsItsWindow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        PressPlay(rig, clip, "page");
        rig.Vm.Media.PageToggleRepeatCommand.Execute(null);

        rig.Playback.ReportFileEnded(clip.ContentPath!);

        (rig.Output.Current.IsOpen, rig.Window.Sounding, rig.Vm.Media.State).Should().Be((true, true, MediaPlaybackState.Playing));
    }

    [Theory]
    [InlineData("page")]
    [InlineData("strip")]
    public void AVideoThatCannotBeOpened_LeavesNoWindow(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Window.Broken = true;

        PressPlay(rig, clip, how);

        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Failed);
        rig.Output.Current.IsOpen.Should().BeFalse();
    }

    // A notice starts a show too, by a way of its own.
    [Theory]
    [InlineData("page")]
    [InlineData("output")]
    public void ANoticeThatStartsTheShow_EndsTheVideo_AndHasTheMonitor(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        PressPlay(rig, clip, how);

        rig.Vm.PublishNotice("come in").Should().BeTrue();

        AnySound(rig).Should().BeFalse();
        (rig.Vm.IsShowRunning, rig.Output.Current.IsOpen).Should().Be((true, true));
        PressPlay(rig, clip, "page");
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Output.Current.IsOpen.Should().BeTrue();
    }

    // In a show a notice leaves the video of the player over the slides alone.
    [Fact]
    public async Task ANoticeInAShow_LeavesTheVideoPlaying()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await GoLiveAsync(rig, rig.Song);
        PressPlay(rig, clip, "output");

        rig.Vm.PublishNotice("come in").Should().BeTrue();

        (rig.Player.Sounding, rig.Vm.Media.State).Should().Be((true, MediaPlaybackState.Playing));
    }

    // The window is gone with its video: what is played after it is not ended for it.
    [Fact]
    public async Task ASoundStartedAfterSuchAVideo_PlaysOnOverTheNextSend()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        PressPlay(rig, clip, "page");
        rig.Vm.Media.StopCommand.Execute(null);
        PressPlay(rig, rig.Mp3, "page");

        await GoLiveAsync(rig, rig.Song);

        (rig.Listener.Sounding, rig.Vm.Media.Source).Should().Be((true, rig.Mp3.ContentPath));
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("end")]
    public void AfterTheVideosWindow_TheLiveBarNamesNoMonitor(string end)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        PressPlay(rig, clip, "page");
        rig.Vm.LiveBar.OutputMonitorName.Should().NotBeEmpty();

        if (end == "stop") rig.Vm.Media.StopCommand.Execute(null); else rig.Playback.ReportFileEnded(clip.ContentPath!);

        rig.Vm.LiveBar.OutputMonitorName.Should().BeEmpty();
    }

    // There is one player, so a file that is played turns the camera off: the window the camera opened goes with the file then.
    // (The page and the tool row are the camera's while it is on.)
    [Theory]
    [InlineData("stop")]
    [InlineData("end")]
    public void AVideoPlayedOverTheLiveCamera_LeavesNoBlackWindow(string end)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        rig.Output.Current.IsOpen.Should().BeTrue();
        PressPlay(rig, clip, "output");
        (rig.Vm.Media.Source, rig.Vm.Media.State).Should().Be((clip.ContentPath, MediaPlaybackState.Playing));

        if (end == "stop") rig.Vm.Media.StopCommand.Execute(null); else rig.Playback.ReportFileEnded(clip.ContentPath!);

        rig.Output.Current.IsOpen.Should().BeFalse("no black window stays");
        rig.Vm.IsOutputCameraOn.Should().BeFalse();
    }

    // (The camera's own window goes with its switch, not with its stop, as before.)
    [Fact]
    public void TheLiveCameraStopped_KeepsItsWindow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out _);
        rig.Vm.ToggleOutputCameraCommand.Execute(null);

        rig.Vm.Media.StopCommand.Execute(null);

        (rig.Vm.Media.State, rig.Output.Current.IsOpen).Should().Be((MediaPlaybackState.Stopped, true));
        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        rig.Output.Current.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void ASoundPlayedOverTheLiveCamera_LeavesNoBlackWindow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out _);
        rig.Vm.ToggleOutputCameraCommand.Execute(null);

        PressPlay(rig, rig.Mp3, "output");

        (rig.Listener.Sounding, rig.Output.Current.IsOpen).Should().Be((true, false));
    }

    // What was sent to the camera's window meanwhile keeps it (a083).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AVideoPlayedOverTheCamera_LeavesTheWindow_ThatIsNotTheCamerasAlone(bool show)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        if (!show) rig.Vm.OpenOutputCommand.Execute(null);
        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        if (show) await GoLiveAsync(rig, rig.Song);
        PressPlay(rig, clip, "output");
        rig.Vm.Media.Source.Should().Be(clip.ContentPath);

        rig.Vm.Media.StopCommand.Execute(null);

        rig.Output.Current.IsOpen.Should().BeTrue();
    }

    // The window the operator opened over the live camera, or after closing the camera's, is his: no file and no camera closes it.
    [Theory]
    [InlineData("over the camera", "mp3")]
    [InlineData("closed and opened", "mp3")]
    [InlineData("over the camera", "video")]
    [InlineData("closed and opened", "video")]
    [InlineData("over the camera", "camera off")]
    [InlineData("closed and opened", "camera off")]
    public void TheOperatorsWindow_OpenedWhileTheLiveCameraIsOn_StaysOpen(string how, string then)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        if (how == "closed and opened") rig.Output.Close();
        rig.Vm.OpenOutputCommand.Execute(null);
        rig.Output.Current.IsOpen.Should().BeTrue();

        if (then == "camera off") rig.Vm.ToggleOutputCameraCommand.Execute(null);
        else PressPlay(rig, then == "mp3" ? rig.Mp3 : clip, "output");
        if (then == "video") rig.Vm.Media.StopCommand.Execute(null);

        rig.Output.Current.IsOpen.Should().BeTrue("the operator opened it");
    }

    // The camera's window was closed and something else opened one: it is not the camera's.
    [Fact]
    public void AWindowOpenedAfterTheCamerasWasClosed_IsNotTheCameras()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        rig.Output.Close();
        rig.Output.Open(rig.Vm.OutputDisplays[0], windowed: true);

        PressPlay(rig, clip, "output");
        rig.Vm.Media.StopCommand.Execute(null);

        rig.Output.Current.IsOpen.Should().BeTrue();
    }

    [Fact]
    public void TheCamerasWindow_WithAnotherItemPreparedMeanwhile_StaysOpen()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        rig.Vm.SelectedItem = rig.Song;
        rig.Vm.CopyPreviewToOutputCommand.Execute(null);
        rig.Vm.OutputItem!.Id.Should().Be(rig.Song.Id);
        rig.Vm.IsShowRunning.Should().BeFalse();

        PressPlay(rig, clip, "output");
        rig.Vm.Media.StopCommand.Execute(null);

        rig.Output.Current.IsOpen.Should().BeTrue("the song waits in it");
    }

    // The monitor is set to "None" while a video plays in its own window: the strip's button does nothing but say so.
    [Fact]
    public void TheStripsButton_WithTheMonitorSetToNone_IsRefused()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        var rig = VideoRig(folder, out var clip, settings);
        PressPlay(rig, clip, "page");
        settings.Set(AxicultusSettingKeys.DefaultOutputMonitorId, "None").Succeeded.Should().BeTrue();
        rig.Vm.IsOutputDisabled.Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);

        rig.Vm.PlayOutputMediaCommand.Execute(null);

        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
        rig.Vm.StatusText.Should().Be(UiText.Get("MainViewModel", "OutputDisabled"));
    }

    // A window the operator opened is the operator's.
    [Fact]
    public void TheVideosWindow_OpenedByTheOperatorMeanwhile_StaysOpen()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        PressPlay(rig, clip, "page");

        rig.Vm.OpenOutputCommand.Execute(null);
        rig.Vm.Media.StopCommand.Execute(null);

        rig.Output.Current.IsOpen.Should().BeTrue();
    }

    [Fact]
    public void AVideoPlayedInAWindowThatWasOpen_LeavesItOpen()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.OpenOutputCommand.Execute(null);
        rig.Vm.SelectedItem = clip;
        bool can = false;
        rig.Vm.PlayOutputMediaCommand.CanExecuteChanged += (_, _) => can = rig.Vm.PlayOutputMediaCommand.CanExecute(null);
        rig.Vm.Media.PagePlayCommand.Execute(null);
        can.Should().BeTrue("the strip's button is told, no other change of the output tells it");

        rig.Vm.Media.PageStopCommand.Execute(null);

        rig.Output.Current.IsOpen.Should().BeTrue();
        can.Should().BeFalse();
    }

    [Theory]
    [InlineData("page", false)]
    [InlineData("page", true)]
    [InlineData("strip", false)]
    [InlineData("output", false)]
    public async Task AShowThatStarts_EndsTheVideo_AndHasTheMonitor(string how, bool paused)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        PressPlay(rig, clip, how);
        rig.Playback.ReportFilePosition(clip.ContentPath!, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60));
        if (paused) rig.Vm.Media.PlayPauseCommand.Execute(null);

        await GoLiveAsync(rig, rig.Song);

        AnySound(rig).Should().BeFalse();
        rig.Vm.Media.IsPlayingOrPaused.Should().BeFalse();
        rig.Player.Holds.Should().BeFalse();
        rig.Output.Current.IsOpen.Should().BeTrue("the show's");

        PressPlay(rig, clip, "page");
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Output.Current.IsOpen.Should().BeTrue("in the show a video's stop leaves the show's window");
    }

    [Theory]
    [InlineData("page")]
    [InlineData("page restart")]
    [InlineData("strip")]
    [InlineData("output")]
    public void OutputMonitorNone_NoVideoPlays_AndTheStatusLineSaysWhy(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.DefaultOutputMonitorId, "None").Succeeded.Should().BeTrue();
        var rig = VideoRig(folder, out var clip, settings);

        for (int press = 0; press < 2; press++)
        {
            rig.Vm.StatusText = "";
            PressPlay(rig, clip, how);
            rig.Vm.StatusText.Should().Be(UiText.Get("MainViewModel", "OutputDisabled"), "each press is answered");
        }

        AnySound(rig).Should().BeFalse();
        rig.Output.Current.IsOpen.Should().BeFalse();
        rig.Vm.Media.IsPlayingOrPaused.Should().BeFalse();
    }

    // ── a143: a second video while the first one plays ────────────────────────────────────────────

    private static LiveQueueItem AddSecondClip(SoundRig rig, LiveQueueItem clip)
    {
        string path = Path.Combine(Path.GetDirectoryName(clip.ContentPath)!, "second.mp4");
        File.Copy(clip.ContentPath!, path);
        var second = clip with { Id = "second", Title = "second", ContentPath = path };
        rig.Vm.LoadQueue([.. rig.Vm.Queue, second]);
        return second;
    }

    [Fact]
    public void AnotherVideoPlayedByThePage_KeepsTheWindowOpen()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        var second = AddSecondClip(rig, clip);
        PressPlay(rig, clip, "page");
        int closed = 0;
        rig.Output.OutputChanged += (_, e) => { if (!e.State.IsOpen) closed++; };

        PressPlay(rig, second, "page");

        (rig.Vm.Media.Source, rig.Vm.Media.State, closed).Should().Be((second.ContentPath!, MediaPlaybackState.Playing, 0));
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Output.Current.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void AnotherVideoWhoseFileIsGone_LeavesTheOneThatPlaysAlone()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        var second = AddSecondClip(rig, clip);
        PressPlay(rig, clip, "page");
        File.Delete(second.ContentPath!);

        PressPlay(rig, second, "page");

        (rig.Vm.Media.Source, rig.Vm.Media.State).Should().Be((clip.ContentPath!, MediaPlaybackState.Playing));
        rig.Vm.StatusText.Should().Be(UiText.Format("MainViewModel", "MediaFileNotFound", second.ContentPath!));
    }

    [Theory]
    [InlineData("page", false)]
    [InlineData("page", true)]
    [InlineData("output", false)]
    public async Task AFileOfTheMediaTabChosenMeanwhile_HasThePage_AlsoOnceTheVideoIsOver(string how, bool show)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        string file = AddSecondClip(rig, clip).ContentPath!;
        rig.Vm.LoadQueue([.. rig.Vm.Queue.SkipLast(1)]);
        if (show) await GoLiveAsync(rig, rig.Song);
        PressPlay(rig, clip, how);

        rig.Vm.PreviewMediaSource(file);
        (rig.Vm.Media.PageSource, rig.Vm.Media.Source, rig.Vm.Media.State).Should().Be((file, clip.ContentPath!, MediaPlaybackState.Playing));

        rig.Vm.Media.StopCommand.Execute(null);
        rig.Vm.Media.PageSource.Should().Be(file);
        rig.Vm.Media.PagePlayCommand.Execute(null);
        (rig.Vm.Media.Source, rig.Vm.Media.State).Should().Be((file, MediaPlaybackState.Playing));
    }

    // The window a video opened is taken over by what is put in it next.
    [Fact]
    public void TheLiveCameraTurnedOnOverSuchAVideo_HasTheWindow_AndClosesIt()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        PressPlay(rig, clip, "page");

        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        (rig.Output.Current.IsOpen, rig.Vm.IsOutputCameraOn, rig.Window.Sounding).Should().Be((true, true, true));

        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        rig.Output.Current.IsOpen.Should().BeFalse();
    }

    [Fact]
    public void ACameraRowPlayedOnTheOutputOverSuchAVideo_HasTheWindow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue([.. rig.Vm.Queue, CameraRow(1) with { Id = "camera" }]);
        PressPlay(rig, clip, "page");

        PressPlay(rig, rig.Vm.Queue[^1], "output");

        (rig.Output.Current.IsOpen, rig.Window.Sounding, rig.Vm.Media.HasCamera).Should().Be((true, true, true));
    }

    // Its row names a monitor: there, as the strip's button always did.
    [Theory]
    [InlineData("page")]
    [InlineData("strip")]
    public async Task AVideoWhoseRowHasAMonitor_OpensItsWindowThere(string how)
    {
        using var folder = TempSettingsFolder.Create();
        SoundRecorder window = new();
        var bridge = new AttachableMediaPlaybackBackend(() => new SoundRecorder(), () => new SoundRecorder());
        using var rig = await OpenMediaListAsync(folder, bridge, "", $"56={ThirdScreen}>");
        rig.Output.OutputChanged += (_, e) => { if (e.State.IsOpen && !bridge.IsAttached) bridge.Attach(window); else if (!e.State.IsOpen) bridge.Detach(); };
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        if (how == "strip") rig.Vm.OutputItem = rig.Vm.Queue[0];

        (how == "strip" ? rig.Vm.PlayOutputMediaCommand : rig.Vm.Media.PagePlayCommand).Execute(null);

        window.Sounding.Should().BeTrue();
        rig.Output.Current.Display!.Id.Should().Be(ThirdScreen);
        rig.Output.Current.Placement.IsWindowed.Should().BeFalse("it covers that monitor");
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Output.Current.IsOpen.Should().BeFalse();
    }

    // ── The output strip ──────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("page")]
    [InlineData("output")]
    public void AVideoOnTheOutputMonitor_HasTheStrip_WithNoShowAndNoOutputItem(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        var vm = rig.Vm;
        vm.SelectedItem = clip;
        vm.IsOutputMediaContext.Should().BeFalse("it is only chosen");
        bool shown = false;
        string title = "", source = "", status = "";
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(vm.IsOutputMediaContext)) shown = vm.IsOutputMediaContext;
            if (e.PropertyName == nameof(vm.OutputMediaTitle)) title = vm.OutputMediaTitle;
            if (e.PropertyName == nameof(vm.OutputMediaSourceText)) source = vm.OutputMediaSourceText;
            if (e.PropertyName == nameof(vm.OutputMediaStatusText)) status = vm.OutputMediaStatusText;
        };
        int asked = 0;
        vm.PlayOutputMediaCommand.CanExecuteChanged += (_, _) => asked++;

        PressPlay(rig, clip, how);
        rig.Playback.ReportFilePosition(clip.ContentPath!, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60));

        (shown, title, source).Should().Be((true, clip.Title, clip.ContentPath));
        status.Should().Be(UiText.Get("MediaPlaybackViewModel", "Playing") + " 00:07/01:00 | welcome.mp4");
        vm.OutputMediaPlayPauseSymbol.Should().Be(Axicultus.Wpf.Theme.EsIcons.MediaPause);
        asked.Should().BeGreaterThan(0);

        vm.PlayOutputMediaCommand.CanExecute(null).Should().BeTrue();
        vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused);
        status.Should().StartWith(UiText.Get("MediaPlaybackViewModel", "Paused"));
        shown.Should().BeTrue("paused, it is still there");
        vm.PlayOutputMediaCommand.Execute(null);
        (rig.Vm.Media.State, rig.Vm.Media.Position).Should().Be((MediaPlaybackState.Playing, TimeSpan.FromSeconds(7)));
        vm.OutputItem.Should().BeNull();

        rig.Vm.Media.StopCommand.Execute(null);
        shown.Should().BeFalse();
        vm.PlayOutputMediaCommand.CanExecute(null).Should().BeFalse();
    }

    // With no show the clip on the monitor has the strip, whatever item stands in the output area; without a clip the item has it.
    [Theory]
    [InlineData("page")]
    [InlineData("output")]
    public void TheStrip_IsTheClipsOnTheMonitor_BeforeTheOutputItems(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.OutputItem = rig.Mp3;
        rig.Vm.OutputMediaTitle.Should().Be(rig.Mp3.Title);

        PressPlay(rig, clip, how);
        rig.Vm.OutputMediaTitle.Should().Be(clip.Title);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        (rig.Vm.Media.Source, rig.Vm.Media.State).Should().Be((clip.ContentPath, MediaPlaybackState.Paused));
        rig.Vm.OutputItem.Should().BeSameAs(rig.Mp3);

        rig.Vm.Media.StopCommand.Execute(null);
        rig.Vm.OutputMediaTitle.Should().Be(rig.Mp3.Title);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        (rig.Vm.Media.Source, rig.Vm.Media.State).Should().Be((rig.Mp3.ContentPath, MediaPlaybackState.Playing));
    }

    // In a show too, over an item without a medium. A sound file is on no monitor.
    [Theory]
    [InlineData("page")]
    [InlineData("output")]
    public async Task AVideoOverALiveSong_HasTheStrip_ASoundDoesNot(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await GoLiveAsync(rig, rig.Song);
        PressPlay(rig, rig.Mp3, how);
        rig.Vm.IsOutputMediaContext.Should().BeFalse();
        rig.Vm.Media.StopCommand.Execute(null);

        PressPlay(rig, clip, how);

        rig.Vm.OutputMediaTitle.Should().Be(clip.Title);
        rig.Vm.PlayOutputMediaCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused);
        rig.Vm.Session.Current.CurrentItemId.Should().Be("song");
        rig.Vm.OutputItem!.Id.Should().Be("song");
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
    }

    // The live item's own medium has its strip in a show, also while another clip plays over it.
    [Theory]
    [InlineData("page")]
    [InlineData("output")]
    public async Task ALiveItemWithItsOwnVideo_KeepsItsStrip(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        string other = Path.Combine(folder.Root, "other.mp4");
        File.WriteAllText(other, "clip");
        rig.Vm.LoadQueue([.. rig.Vm.Queue, new("other", "Other", LiveItemKinds.Media) { ContentPath = other }]);
        await GoLiveAsync(rig, rig.Vm.Queue[^1]);
        rig.Vm.Media.StopCommand.Execute(null);

        PressPlay(rig, clip, how);

        rig.Vm.Media.Source.Should().Be(clip.ContentPath);
        rig.Vm.OutputMediaTitle.Should().Be("Other");
        rig.Vm.OutputMediaStatusText.Should().StartWith(UiText.Get("MainViewModel", "MediaReady"));
    }

    // Paused and set aside it is not on the monitor.
    [Fact]
    public async Task ASentVideoSetAside_HasNoStripOverTheNextSong()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await GoLiveAsync(rig, clip);
        PressMediaKey(rig, Key.Space).Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused);

        await GoLiveAsync(rig, rig.Song);

        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused, "it waits for its row");
        rig.Vm.IsOutputMediaContext.Should().BeFalse();
    }

    // The output item's own clip: the item's title, and in the player over the slides the button pauses it, it does not start it again.
    [Theory]
    [InlineData("strip")]
    [InlineData("output")]
    public void TheOutputItemsOwnVideo_HasTheItemsTitle_AndTheButtonPausesIt(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        var named = clip with { Id = "named", Title = "The item's title" };
        rig.Vm.OutputItem = named;
        if (how == "strip") rig.Vm.PlayOutputMediaCommand.Execute(null); else PressPlay(rig, clip, how);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
        rig.Playback.ReportFilePosition(clip.ContentPath!, TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60));
        rig.Vm.OutputMediaTitle.Should().Be(named.Title);

        rig.Vm.PlayOutputMediaCommand.Execute(null);

        (rig.Vm.Media.State, rig.Vm.Media.Position).Should().Be((MediaPlaybackState.Paused, TimeSpan.FromSeconds(7)));
    }

    [Fact]
    public void TheLiveCamera_HasTheStrip_WithNoShow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out _);
        rig.Vm.Cameras = [new("usb-1", "USB Capture HDMI", 1)];

        rig.Vm.ToggleOutputCameraCommand.Execute(null);

        (rig.Vm.IsOutputMediaContext, rig.Vm.OutputMediaTitle, rig.Vm.OutputMediaSourceText).Should().Be((true, "USB Capture HDMI", "USB Capture HDMI"));
        rig.Vm.ToggleOutputCameraCommand.Execute(null);
        rig.Vm.IsOutputMediaContext.Should().BeFalse();
    }

    // ── The place set on the bar ──────────────────────────────────────────────────────────────────

    private static async Task SetPlaceAsync(SoundRig rig, LiveQueueItem row, int seconds)
    {
        rig.Vm.SelectedItem = row;
        for (int i = 0; i < 100 && rig.Vm.Media.PageDurationText != "01:00"; i++) await Task.Delay(50);
        await Task.Delay(50); // (a test has no UI thread: the length is told on another one)
        rig.Vm.Media.CanSeekPage.Should().BeTrue("the bar of a chosen video is on with no output window");
        rig.Vm.Media.PageDurationText.Should().Be("01:00");
        rig.Vm.Media.PagePositionSeconds = seconds;
        rig.Vm.Media.PagePositionText.Should().Be($"00:{seconds:00}");
    }

    [Fact]
    public async Task AVideoRowSentAfterItsBarWasMoved_PlaysFromThatPlace_Once()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await SetPlaceAsync(rig, clip, 40);

        await GoLiveAsync(rig, clip);

        (rig.Window.Sounding, rig.Window.At, rig.Vm.Media.Position).Should().Be((true, TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(40)));

        foreach (bool paused in new[] { false, true })
        {
            rig.Playback.ReportFilePosition(clip.ContentPath!, TimeSpan.FromSeconds(43), TimeSpan.FromSeconds(60));
            if (paused) PressMediaKey(rig, Key.Space).Should().BeTrue();
            await GoLiveAsync(rig, clip);
            (rig.Vm.Media.State, rig.Vm.Media.Position).Should().Be((paused ? MediaPlaybackState.Paused : MediaPlaybackState.Playing, TimeSpan.FromSeconds(43)), "sent again it keeps its place");
        }

        rig.Vm.Media.StopCommand.Execute(null);
        await GoLiveAsync(rig, clip);
        (rig.Window.At, rig.Vm.Media.Position).Should().Be((TimeSpan.Zero, TimeSpan.Zero), "the place was used once");
    }

    [Theory]
    [InlineData("page")]
    [InlineData("tool row")]
    [InlineData("strip")]
    public async Task AVideoPlayedAfterItsBarWasMoved_StartsAtThatPlace_InItsOwnWindow(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await SetPlaceAsync(rig, clip, 40);

        PressPlay(rig, clip, how);
        (rig.Window.Sounding, rig.Window.At, rig.Vm.Media.Position).Should().Be((true, TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(40)));

        rig.Vm.Media.StopCommand.Execute(null);
        await GoLiveAsync(rig, clip);
        rig.Window.At.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public async Task APlaceSet_IsDroppedWhenAnotherRowIsChosen()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        await SetPlaceAsync(rig, clip, 40);
        rig.Vm.SelectedItem = rig.Song;

        await GoLiveAsync(rig, clip);

        (rig.Window.At, rig.Vm.Media.Position).Should().Be((TimeSpan.Zero, TimeSpan.Zero));
    }

    // With the window open its player tells the length: the file is not opened a second time.
    [Fact]
    public async Task ALoadedVideosLength_IsReadApart_OnlyWithNoOutputWindow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        int read = 0;
        rig.Vm.Media.ReadLength = _ => { read++; return TimeSpan.FromSeconds(60); };
        rig.Vm.OpenOutputCommand.Execute(null);

        rig.Vm.SelectedItem = clip;
        await Task.Delay(500);

        read.Should().Be(0);
        rig.Vm.Media.Source.Should().Be(clip.ContentPath);
    }

    // Another row of the file is the file loaded again: its length is read again, there is no window to tell it.
    [Fact]
    public async Task TheFilesOtherRow_HasItsBarToo()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.LoadQueue([.. rig.Vm.Queue, clip with { Id = "clip again" }]);
        await SetPlaceAsync(rig, rig.Vm.Queue.Single(row => row.Id == "clip"), 40);

        await SetPlaceAsync(rig, rig.Vm.Queue[^1], 20);
    }

    // Closed and opened again, the window has the clip where the bar stands.
    [Fact]
    public async Task APlaceSetWhileTheWindowWasOpen_IsStillThereInTheNextWindow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = VideoRig(folder, out var clip);
        rig.Vm.OpenOutputCommand.Execute(null);
        rig.Vm.SelectedItem = clip;
        rig.Playback.ReportFilePosition(clip.ContentPath!, TimeSpan.Zero, TimeSpan.FromSeconds(60));
        rig.Vm.Media.PagePositionSeconds = 40;
        rig.Output.Close();

        await GoLiveAsync(rig, clip);

        (rig.Window.At, rig.Vm.Media.Position).Should().Be((TimeSpan.FromSeconds(40), TimeSpan.FromSeconds(40)));
    }

    [Theory]
    [InlineData("double click", 0)]
    [InlineData("menu", 0)]
    [InlineData("page", 40)]
    [InlineData("send", 40)]
    public async Task ASoundRowWhoseBarWasMoved_StartsThere_ButNotByItsDoubleClickOrMenu(string how, int from)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = await OpenHandRigAsync(folder);
        using var rows = rig.Rows;
        rig.Vm.SelectedItem = rig.Vm.Queue[0];
        rows.Playback.ReportFilePosition(rig.Sound, TimeSpan.Zero, TimeSpan.FromSeconds(60));
        rig.Vm.Media.PagePositionSeconds = 40;

        if (how == "send") await rig.SendAsync("sound");
        else if (how == "page") rig.Vm.Media.PagePlayCommand.Execute(null);
        else await PlayRowAsync(rows, rig.Vm.Queue[0], how);

        rig.Plays.Should().BeTrue();
        (rig.Listener.At, rows.Playback.Current.Position).Should().Be((TimeSpan.FromSeconds(from), TimeSpan.FromSeconds(from)));
    }
}
