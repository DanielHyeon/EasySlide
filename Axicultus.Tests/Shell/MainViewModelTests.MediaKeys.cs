using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Input;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;
using LegacyKeys = System.Windows.Forms.Keys;

namespace Axicultus.Wpf.Tests.Shell;

// a116: the keys of a show with media, the same in Axicultus and Axicultuss. Space, Enter, S and M belong to a video on
// the audience screen, and to a sound file only while no show runs; Ctrl+M and Ctrl+Shift+M are the sound file's in both
// cases; Esc closes the video, then ends the show, then stops the sound file.
public partial class MainViewModelTests
{
    private const nint SlideShowWindow = 77;
    private static readonly LegacyKeys[] VideoKeys = [LegacyKeys.Space, LegacyKeys.Enter, LegacyKeys.S, LegacyKeys.M, LegacyKeys.Escape];

    private static LiveQueueItem AddClip(SoundRig rig, TempSettingsFolder folder)
    {
        var file = Path.Combine(folder.Root, "welcome.mp4");
        File.WriteAllText(file, "test media placeholder");
        var clip = new LiveQueueItem("clip", "Welcome", LiveItemKinds.Media) { ContentPath = file };
        rig.Vm.LoadQueue([rig.Song, rig.Mp3, clip]);
        return clip;
    }

    private static async Task GoLiveAsync(SoundRig rig, LiveQueueItem item)
    {
        rig.Vm.SelectedItem = item;
        await rig.Vm.GoLiveCommand.ExecuteAsync(null);
        rig.Vm.IsShowRunning.Should().BeTrue();
    }

    // where: "player" (play on the output monitor) or "preview" (the media page: the open window, or no window).
    private static void Play(SoundRig rig, LiveQueueItem item, string where)
    {
        rig.Vm.SelectedItem = item;
        if (where == "player") rig.Vm.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
        else rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
    }

    private static bool AnySound(SoundRig rig) => rig.Player.Sounding || rig.Window.Sounding || rig.Listener.Sounding;

    [Theory]
    [InlineData("player")]
    [InlineData("preview")]
    public async Task LyricsWithASoundFile_SpaceIsTheNextVerse_AndNoVideoKeyTouchesTheSound(string where)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        await GoLiveAsync(rig, rig.Song);
        Play(rig, rig.Mp3, where);

        rig.Keys.TryInvoke(MainCommandIds.OutputSpace).Should().BeTrue();

        rig.Vm.Session.Current.CurrentLyricsPageIndex.Should().Be(1);
        foreach (var key in VideoKeys) rig.Keys.TryResolveMedia(key, LegacyKeys.None, out _).Should().BeFalse($"{key} is no key of a sound file");
        foreach (var key in new[] { Key.Space, Key.Enter, Key.S, Key.M }) PressMediaKey(rig, key).Should().BeFalse($"{key} is the show's");
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
        AnySound(rig).Should().BeTrue();
    }

    // A key in the main window or the audience window, with the focus in no text box and on no button.
    private static bool PressMediaKey(SoundRig rig, Key key) => rig.Vm.TryHandleMediaKey(key, hasModifiers: false, isTextInputFocused: false, isButtonFocused: false);

    [Theory]
    [InlineData("player")]
    [InlineData("preview")]
    public void ASoundFileAlone_HasTheKeysOfAVideo(string where)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        PressMediaKey(rig, Key.Space).Should().BeFalse("no sound file is loaded");
        Play(rig, rig.Mp3, where);

        foreach (var key in new[] { Key.Space, Key.Enter })
        {
            PressMediaKey(rig, key).Should().BeTrue();
            rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused, $"{key} is play/pause");
            PressMediaKey(rig, key).Should().BeTrue();
            rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
        }
        bool muted = rig.Vm.Media.IsMuted;
        PressMediaKey(rig, Key.M).Should().BeTrue();
        rig.Vm.Media.IsMuted.Should().Be(!muted);
        PressMediaKey(rig, Key.S).Should().BeTrue();
        AnySound(rig).Should().BeFalse();

        PressMediaKey(rig, Key.Space).Should().BeTrue("it can be played again at once");
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
        rig.Vm.StatusText.Should().EndWith(Path.GetFileName(rig.Mp3.ContentPath));
    }

    [Theory]
    [InlineData(Key.Space)]
    [InlineData(Key.Enter)]
    public async Task AVideoOverTheLyrics_SpaceAndEnterArePlayPause(Key key)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        var clip = AddClip(rig, folder);
        await GoLiveAsync(rig, rig.Song);
        Play(rig, clip, "player");

        PressMediaKey(rig, key).Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused);
        PressMediaKey(rig, key).Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
    }

    [Fact]
    public async Task ASlideShowThatPowerPointEndedItself_StopsTheSound_Once()
    {
        using var folder = TempSettingsFolder.Create();
        var show = new HeldPowerPointShow();
        var rig = CreateSoundRig(folder, show);
        var deck = new LiveQueueItem("deck", "Deck", LiveItemKinds.PowerPoint) { ContentPath = Path.Combine(folder.Root, "deck.pptx") };
        File.WriteAllText(deck.ContentPath, "test deck placeholder");
        rig.Vm.LoadQueue([rig.Song, rig.Mp3, deck]);
        await GoLiveAsync(rig, deck);
        show.Shown.Should().BeTrue();
        Play(rig, rig.Mp3, "player");

        show.Poll = () => null; // PowerPoint is busy, or black: it says nothing about the show's end
        await rig.Vm.SyncNativePowerPointPositionAsync();
        rig.Player.Sounding.Should().BeTrue();

        show.Poll = () => Axicultus.Wpf.Rendering.PowerPointOutputPosition.ShowGone;
        await rig.Vm.SyncNativePowerPointPositionAsync();
        AnySound(rig).Should().BeFalse();
        rig.Vm.Media.State.Should().NotBe(MediaPlaybackState.Playing);

        Play(rig, rig.Mp3, "player");
        await rig.Vm.SyncNativePowerPointPositionAsync();
        rig.Player.Sounding.Should().BeTrue("the operator started it after the show was gone");
    }

    [Fact]
    public async Task LyricsWithAVideoThatIsOnlySelected_SpaceIsTheNextVerse()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        var clip = AddClip(rig, folder);
        await GoLiveAsync(rig, rig.Song);
        rig.Vm.SelectedItem = clip;

        rig.Keys.TryInvoke(MainCommandIds.OutputSpace).Should().BeTrue();

        rig.Vm.Session.Current.CurrentLyricsPageIndex.Should().Be(1);
        rig.Window.Sounding.Should().BeFalse("the clip must not start over the lyrics");
    }

    [Theory]
    [InlineData("player", true)]
    [InlineData("preview", true)]
    [InlineData("player", false)]
    [InlineData("preview", false)]
    public async Task TheMusicKeys_PauseResumeAndStopASoundFile_InTheMainWindow(string where, bool show)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        if (show) await GoLiveAsync(rig, rig.Song);
        rig.Keys.TryHandle(Key.M, ModifierKeys.Control | ModifierKeys.Shift).Should().BeFalse("nothing plays");
        Play(rig, rig.Mp3, where);

        rig.Keys.TryHandle(Key.M, ModifierKeys.Control).Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused);
        rig.Keys.TryHandle(Key.M, ModifierKeys.Control).Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
        rig.Keys.TryHandle(Key.M, ModifierKeys.Control | ModifierKeys.Shift).Should().BeTrue();

        AnySound(rig).Should().BeFalse();
        rig.Vm.AudienceOutputOn.Should().Be(show);
        rig.Vm.IsShowRunning.Should().Be(show);
    }

    [Fact]
    public void TheMusicKeys_LeaveAVideoAlone()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        Play(rig, AddClip(rig, folder), "player");

        rig.Keys.TryHandle(Key.M, ModifierKeys.Control).Should().BeFalse();
        rig.Keys.TryHandle(Key.M, ModifierKeys.Control | ModifierKeys.Shift).Should().BeFalse();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
    }

    [Fact]
    public void TheMusicKeys_WorkInTheSlideShowWindow_AndInNoOtherProgram()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Keys.IsPowerPointOutputWindow = window => window == SlideShowWindow;
        var external = new ExternalKeys();
        using var input = new GlobalInputService(rig.Keys, external, new DirectDispatch());
        input.Start();
        external.Press(LegacyKeys.M, LegacyKeys.Control, SlideShowWindow).Should().BeFalse("no sound file: PowerPoint keeps its own Ctrl+M");
        Play(rig, rig.Mp3, "player");

        external.Press(LegacyKeys.M, LegacyKeys.Control, 5).Should().BeFalse("Ctrl+M is New Slide in the PowerPoint editor");
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
        external.Press(LegacyKeys.M, LegacyKeys.Control, SlideShowWindow).Should().BeTrue("taken: PowerPoint must not get it too");
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused);
        external.Press(LegacyKeys.M, LegacyKeys.Control | LegacyKeys.Shift, SlideShowWindow).Should().BeTrue();
        rig.Vm.AudienceOutputOn.Should().BeFalse();
    }

    [Theory]
    [InlineData("player")]
    [InlineData("preview")]
    public async Task Esc_WithAVideoOverTheLyrics_ClosesTheVideoFirst_ThenEndsTheShow(string where)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        var clip = AddClip(rig, folder);
        await GoLiveAsync(rig, rig.Song);
        Play(rig, clip, where);
        rig.Keys.TryInvoke(MainCommandIds.OutputSpace).Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused, "Space belongs to the video on screen");
        rig.Vm.Session.Current.CurrentLyricsPageIndex.Should().Be(0, "nothing behind the video moves");

        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        await Task.Delay(100);
        rig.Vm.IsShowRunning.Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Ready, "it was taken down, and the selected row is ready again (a128: not on the screen)");
        rig.Playback.Current.SentFor.Should().BeNull();
        rig.Keys.TryInvoke(MainCommandIds.OutputSpace).Should().BeTrue();
        rig.Vm.Session.Current.CurrentLyricsPageIndex.Should().Be(1);

        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        await Task.Delay(100);
        rig.Vm.IsShowRunning.Should().BeFalse();
    }

    [Fact]
    public async Task ALiveVideo_KeepsItsKeys_AndEscStopsItBeforeTheShow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        var clip = AddClip(rig, folder);
        await GoLiveAsync(rig, clip);

        rig.Keys.TryInvoke(MainCommandIds.OutputSpace).Should().BeTrue();
        rig.Window.Sounding.Should().BeTrue("Space starts the live clip");
        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        await Task.Delay(100);
        rig.Window.Sounding.Should().BeFalse();
        rig.Vm.IsShowRunning.Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Stopped, "it is the live item: Space plays it again");

        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        await Task.Delay(100);
        rig.Vm.IsShowRunning.Should().BeFalse();
    }

    [Fact]
    public async Task ABlackScreenHidesTheVideo_SoEscEndsTheShow()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        var clip = AddClip(rig, folder);
        await GoLiveAsync(rig, rig.Song);
        Play(rig, clip, "preview");
        await rig.Vm.ToggleOutputBlackCommand.ExecuteAsync(null);

        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        await Task.Delay(100);

        rig.Vm.IsShowRunning.Should().BeFalse();
        AnySound(rig).Should().BeFalse();
    }

    [Theory]
    [InlineData("player", false)]
    [InlineData("player", true)]
    [InlineData("preview", false)]
    [InlineData("preview", true)]
    public void Esc_WithASoundFileAndNoShow_StopsTheSound(string where, bool paused)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        Play(rig, rig.Mp3, where);
        if (paused) rig.Vm.Media.PlayPauseCommand.Execute(null);

        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();

        AnySound(rig).Should().BeFalse();
        rig.Vm.AudienceOutputOn.Should().BeFalse();
        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeFalse("nothing is left for Esc");
    }

    [Theory]
    [InlineData("esc", "player", false)]
    [InlineData("esc", "preview", false)]
    [InlineData("esc", "preview", true)]
    [InlineData("stop", "player", false)]
    [InlineData("stop", "preview", false)]
    [InlineData("stop", "preview", true)]
    [InlineData("stop", "player", true)]
    [InlineData("close", "player", false)]
    [InlineData("close", "preview", false)]
    [InlineData("close", "preview", true)]
    [InlineData("close", "player", true)]
    [InlineData("x", "player", false)]
    [InlineData("x", "preview", false)]
    [InlineData("x", "preview", true)]
    [InlineData("x", "player", true)]
    public async Task HoweverTheShowEnds_NothingPlaysOn(string end, string where, bool video)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        var clip = AddClip(rig, folder);
        await GoLiveAsync(rig, rig.Song);
        Play(rig, video ? clip : rig.Mp3, where);
        if (end == "esc" && video) rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue(); // (the video's own Esc)

        if (end == "esc") rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        else if (end == "stop") await rig.Vm.StopLiveCommand.ExecuteAsync(null);
        else if (end == "close") await rig.Vm.CloseOutputCommand.ExecuteAsync(null);
        else rig.Output.Close();
        await Task.Delay(100);

        rig.Vm.IsShowRunning.Should().BeFalse();
        AnySound(rig).Should().BeFalse();
        rig.Vm.Media.State.Should().NotBe(MediaPlaybackState.Playing).And.NotBe(MediaPlaybackState.Paused);
    }

    [Fact]
    public async Task ASoundStartedBeforeTheShowInNoWindow_EndsWithTheShow_AlsoWhenTheWindowStays()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        Play(rig, rig.Mp3, "preview");
        rig.Vm.OpenOutputCommand.Execute(null); // windowed: a show's end leaves it open
        await GoLiveAsync(rig, rig.Mp3);
        rig.Listener.Sounding.Should().BeTrue();

        rig.Keys.TryInvoke(MainCommandIds.EndShow).Should().BeTrue();
        await Task.Delay(100);

        rig.Vm.IsShowRunning.Should().BeFalse("one Esc ends the show and its sound");
        rig.Listener.Sounding.Should().BeFalse();
        rig.Vm.Media.State.Should().NotBe(MediaPlaybackState.Playing);
    }

    [Fact]
    public async Task EscInAnotherProgram_DoesNotEndTheShow_InTheSlideShowWindowItDoes()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        var external = new ExternalKeys();
        using var input = new GlobalInputService(rig.Keys, external, new DirectDispatch());
        input.Start();
        await GoLiveAsync(rig, rig.Song);
        Play(rig, rig.Mp3, "player");

        external.Press(LegacyKeys.Escape, LegacyKeys.None, 5).Should().BeFalse("it is the other program's key");
        await Task.Delay(100);
        rig.Vm.IsShowRunning.Should().BeTrue();
        rig.Player.Sounding.Should().BeTrue();

        rig.Keys.IsPowerPointOutputWindow = window => window == SlideShowWindow;
        external.Press(LegacyKeys.Escape, LegacyKeys.None, SlideShowWindow).Should().BeTrue("PowerPoint must not act on it too");
        await Task.Delay(100);
        rig.Vm.IsShowRunning.Should().BeFalse();
        rig.Player.Sounding.Should().BeFalse();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task AfterASoundFileOnTheOutput_ThePreviewsPlayButtonWorksAtOnce(bool show, bool endsByItself)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        if (show) await GoLiveAsync(rig, rig.Song);
        Play(rig, rig.Mp3, "player");

        if (endsByItself) rig.Playback.ReportFileEnded(rig.Mp3.ContentPath!);
        else rig.Vm.Media.StopCommand.Execute(null);

        AnySound(rig).Should().BeFalse();
        rig.Vm.Media.Source.Should().Be(rig.Mp3.ContentPath, "the media page shows the selected row again");
        rig.Vm.Media.PlayPauseCommand.CanExecute(null).Should().BeTrue();
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        (show ? rig.Window : rig.Listener).Sounding.Should().BeTrue();
    }

    [Theory]
    [InlineData("black")]
    [InlineData("clear")]
    public async Task BlackAndClear_PutNothingOnTheAudienceScreen(string screen)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        var clip = AddClip(rig, folder);
        await GoLiveAsync(rig, rig.Song);
        Play(rig, clip, "player");

        await (screen == "black" ? rig.Vm.ToggleOutputBlackCommand : rig.Vm.ToggleOutputClearCommand).ExecuteAsync(null);

        AnySound(rig).Should().BeFalse();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Ready, "the selected row is ready again (a128: OutputWindow does not show it)");
        rig.Playback.Current.SentFor.Should().BeNull();
        rig.Vm.IsShowRunning.Should().BeTrue();
    }

    [Fact]
    public async Task ARowSelectedWhileAnotherPlayed_IsWhatThePageHoldsAfterTheStop()
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        var clip = AddClip(rig, folder);
        rig.Vm.OpenOutputCommand.Execute(null);
        Play(rig, rig.Mp3, "preview");
        rig.Vm.SelectedItem = clip;
        await Task.Yield();

        rig.Vm.Media.StopCommand.Execute(null);

        rig.Vm.Media.Source.Should().Be(clip.ContentPath);
        rig.Vm.Media.MediaType.Should().Be("Video");
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Ready);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AVideoPlayedWithNoOutputWindow_IsNotReportedAsPlaying_AndTheStatusLineSaysWhy(bool restart)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        rig.Vm.SelectedItem = AddClip(rig, folder);
        var button = restart ? rig.Vm.Media.RestartCommand : rig.Vm.Media.PlayPauseCommand;

        button.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Ready);
        rig.Vm.StatusText.Should().Be(UiText.Get("MainViewModel", "OpenOutputFirst"));
        rig.Vm.StatusText = "";
        button.Execute(null);
        rig.Vm.StatusText.Should().Be(UiText.Get("MainViewModel", "OpenOutputFirst"), "each press is answered");

        rig.Vm.OpenOutputCommand.Execute(null);
        rig.Window.Loads.Should().Be(1, "a clip loaded before the window opened is in it");
        rig.Window.Sounding.Should().BeFalse("the refused press is not kept for later");
        button.Execute(null);
        rig.Window.Sounding.Should().BeTrue();
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
    }

    private static LiveQueueItem CameraRow(int number) => new("song", "Song", LiveItemKinds.Song)
    {
        Lyrics = "one", UseIndividualFormatting = true, FormatData = $"50=3>55={number}>",
    };

    // a140: the device's own name; "Live camera N" only while no device of that number is connected.
    [Theory]
    [InlineData(1, "USB Capture HDMI")]
    [InlineData(2, "Door")]
    [InlineData(3, null)]
    public void ACamera_IsNamedInTheOperatorsTexts_NotByItsToken(int number, string? device)
    {
        using var sut = CreateSut(seedSampleQueue: false);
        sut.LoadQueue([CameraRow(number)]);
        sut.Cameras = [new("usb-1", "USB Capture HDMI", 1), new("usb-2", "Door", 2)];
        string camera = device ?? UiText.Get("MainWindow", "LiveCamera") + " 3";

        sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
        sut.StatusText.Should().EndWith(camera);
        sut.OutputMediaStatusText.Should().EndWith(camera);
        sut.OutputMediaSourceText.Should().Be(camera);
        sut.PlayOutputMediaCommand.Execute(null);
        sut.StatusText.Should().EndWith(camera).And.NotContain("<<");
        sut.RefreshOutputCommand.Execute(null);
        sut.StatusText.Should().Contain(camera).And.NotContain("<<");
    }

    [Fact]
    public void ACameraPluggedInLater_IsNamedOnTheStripAndThePage_AndUnpluggedItKeepsItsNameWhileItIsLoaded()
    {
        var backend = new CameraBackend();
        using var playback = new MediaPlaybackService(backend);
        using var sut = CreateSut(seedSampleQueue: false, playback: playback);
        sut.LoadQueue([CameraRow(1)]);
        sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
        string unknown = UiText.Get("MainWindow", "LiveCamera") + " 1";
        sut.OutputMediaSourceText.Should().Be(unknown);
        sut.LiveCameraName.Should().Be("1", "the page's line has the words before it");
        var told = new System.Collections.Generic.List<string?>();
        sut.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        sut.Cameras = [new("usb-1", "USB Capture HDMI", 1)];

        told.Should().Contain([nameof(sut.OutputMediaSourceText), nameof(sut.OutputMediaStatusText), nameof(sut.LiveCameraName)]);
        sut.OutputMediaSourceText.Should().Be("USB Capture HDMI");
        sut.OutputMediaStatusText.Should().EndWith("USB Capture HDMI");
        sut.LiveCameraName.Should().Be("USB Capture HDMI");

        backend.CurrentCameraPath = "USB-1"; // (the player found it)
        sut.Cameras = [];
        sut.OutputMediaSourceText.Should().Be("USB Capture HDMI", "the status line names it too");
        sut.LiveCameraName.Should().Be("USB Capture HDMI");

        backend.CurrentCameraPath = null;
        told.Clear();
        sut.Media.Unload();
        told.Should().Contain([nameof(sut.OutputMediaSourceText), nameof(sut.LiveCameraName)]);
        sut.OutputMediaSourceText.Should().Be(unknown, "it is not loaded any more");
        sut.LiveCameraName.Should().Be("1");
    }

    // The strip and the media page said "playing" while the player waited for its camera.
    [Fact]
    public void ACameraThatIsNotThere_IsNotCalledPlaying_OnTheStripOrThePage()
    {
        var backend = new CameraBackend { CameraStatus = new("WaitingToReconnect", "not found") };
        using var playback = new MediaPlaybackService(backend);
        using var sut = CreateSut(seedSampleQueue: false, playback: playback);
        sut.LoadQueue([CameraRow(3)]);
        string playing = UiText.Get("MediaPlaybackViewModel", "Playing");

        sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
        string waiting = UiText.Format("DirectShowVideo", "WaitingToReconnect", UiText.Get("MainWindow", "LiveCamera") + " 3", "not found");
        sut.OutputMediaStatusText.Should().Be(waiting);
        sut.Media.PageStatusText.Should().Be(waiting);
        string strip = "", page = "";
        sut.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(sut.OutputMediaStatusText)) strip = sut.OutputMediaStatusText; };
        sut.Media.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(sut.Media.PageStatusText)) page = sut.Media.PageStatusText; };
        backend.CameraStatus = new("CameraConnected");
        sut.Media.CameraStatusChanged();
        strip.Should().StartWith(playing);
        page.Should().Be(playing);
        backend.CameraStatus = new("CameraDisconnected");
        sut.Media.CameraStatusChanged();
        string unplugged = backend.CameraStatus.Text(UiText.Get("MainWindow", "LiveCamera") + " 3");
        (strip, page).Should().Be((unplugged, unplugged));
        sut.Media.PlayPauseCommand.Execute(null);
        sut.OutputMediaStatusText.Should().StartWith(UiText.Get("MediaPlaybackViewModel", "Paused"), "the player tells no news of a camera then");
        sut.Media.PageStatusText.Should().Be(UiText.Get("MediaPlaybackViewModel", "Paused"));
    }

    // The live camera chosen earlier plays by its saved path, whatever its number is now (a069).
    [Fact]
    public void TheLiveCamerasSavedDevice_IsTheOneNamed_NotTheDeviceOfItsNumber()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.LiveCameraPath, "USB-2").Succeeded.Should().BeTrue();
        using var playback = new MediaPlaybackService(new NoOpMediaPlaybackBackend(), settings);
        using var sut = CreateSut(seedSampleQueue: false, settings: settings, playback: playback);
        sut.LoadQueue([CameraRow(1)]);
        sut.Cameras = [new("usb-1", "USB Capture HDMI", 1), new("usb-2", "Door", 2)];
        sut.LiveCameraName.Should().Be("Door");

        sut.OutputItem = sut.Queue[0];
        sut.OutputMediaSourceText.Should().Be("USB Capture HDMI", "the row's own camera is not loaded: it will be the first device");
        sut.ToggleOutputCameraCommand.Execute(null);
        sut.StatusText.Should().EndWith("Door");
        sut.OutputMediaSourceText.Should().Be("Door", "the player holds this device for the same number");

        sut.Cameras = [new("usb-1", "USB Capture HDMI", 1)];
        sut.OutputMediaSourceText.Should().Be("Door", "it is still the loaded one; another device does not play in its place");
        sut.LiveCameraName.Should().Be("Door");
        var told = new System.Collections.Generic.List<string?>();
        sut.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        settings.Set(AxicultusSettingKeys.LiveCameraPath, "").Succeeded.Should().BeTrue();
        sut.LiveCameraName.Should().Be("USB Capture HDMI");
        told.Should().Contain(nameof(sut.LiveCameraName));
    }

    // A camera keeps its device while another one that is plugged in takes its number.
    [Fact]
    public void APlayingCamera_KeepsItsName_WhenAnotherDeviceTakesItsNumber()
    {
        var backend = new CameraBackend();
        using var playback = new MediaPlaybackService(backend);
        using var sut = CreateSut(seedSampleQueue: false, playback: playback);
        sut.LoadQueue([CameraRow(1)]);
        sut.Cameras = [new("usb-1", "USB Capture HDMI", 1)];
        sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
        backend.CurrentCameraPath = "usb-1";

        sut.Cameras = [new("usb-2", "Door", 1), new("usb-1", "USB Capture HDMI", 2)];

        sut.OutputMediaSourceText.Should().Be("USB Capture HDMI");
        sut.OutputMediaStatusText.Should().EndWith("USB Capture HDMI");
    }

    // Two cameras of one name change their numbers when one of them comes or goes: every text has the number of now.
    [Fact]
    public void TwoCamerasOfOneName_HaveTheSameNumberInEveryText()
    {
        var backend = new CameraBackend();
        using var playback = new MediaPlaybackService(backend);
        using var sut = CreateSut(seedSampleQueue: false, playback: playback);
        sut.LoadQueue([CameraRow(2)]);
        sut.Cameras = [new("a", "USB Video (1)", 1), new("b", "USB Video (2)", 2)];
        sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
        (backend.CurrentCameraPath, backend.CameraStatus) = ("b", new("CameraConnected"));
        sut.ShowCameraStatus("");
        string page = "";
        sut.Media.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(sut.Media.PageStatusText)) page = sut.Media.PageStatusText; };
        void Named(string name)
        {
            sut.OutputMediaSourceText.Should().Be(name);
            sut.StatusText.Should().Be(backend.CameraStatus!.Text(name));
            if (!backend.CameraStatus.IsProblem) sut.OutputMediaStatusText.Should().EndWith("| " + name);
            else (sut.OutputMediaStatusText, page).Should().Be((sut.StatusText, sut.StatusText));
        }
        Named("USB Video (2)");
        sut.Cameras = [new("b", "USB Video", 1)];
        Named("USB Video");
        sut.Cameras = [new("b", "USB Video (1)", 1), new("a", "USB Video (2)", 2)];
        Named("USB Video (1)");

        backend.CameraStatus = new("CameraDisconnected");
        sut.ShowCameraStatus("");
        Named("USB Video (1)");
        sut.Cameras = [new("a", "USB Video", 1)];
        Named("USB Video (1)");
        sut.Cameras = [new("a", "USB Video (1)", 1), new("b", "USB Video (2)", 2)]; // (it is back, the player has not connected it yet)
        Named("USB Video (2)");

        sut.StatusText = "saved";
        sut.Cameras = [new("b", "USB Video", 1)];
        sut.StatusText.Should().Be("saved", "it says nothing of the camera");
    }

    // The settings window shows the ownership's text: the player's words have the name from the moment of connecting.
    [Fact]
    public void TheCamerasNews_ReachTheStatusLine_AndTheSettingsWindow_ByTheNameOfNow()
    {
        var backend = new CameraBackend();
        using var playback = new MediaPlaybackService(backend);
        using var sut = CreateSut(seedSampleQueue: false, playback: playback);
        var ownership = new CameraOwnership();
        sut.WatchCamera(ownership);
        ownership.Status = "not of a camera that is loaded";
        sut.StatusText.Should().NotBe(ownership.Status);
        sut.LoadQueue([CameraRow(2)]);
        sut.Cameras = [new("a", "USB Video (1)", 1), new("b", "USB Video (2)", 2)];
        sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);

        (backend.CurrentCameraPath, backend.CameraStatus) = ("b", new("CameraConnected"));
        ownership.Status = backend.CameraStatus.Text("USB Video (2)");
        sut.StatusText.Should().Be(ownership.Status);
        sut.StatusText = "saved";
        sut.Cameras = [new("b", "USB Video", 1)];
        ownership.Status.Should().Be(backend.CameraStatus.Text("USB Video"));
        sut.StatusText.Should().Be("saved", "a new name is no news");

        // The names changed before the player told that it is gone: that is still told.
        backend.CameraStatus = new("CameraDisconnected");
        sut.Cameras = [new("b", "USB Video (1)", 1), new("a", "USB Video (2)", 2)];
        ownership.Status = backend.CameraStatus.Text("USB Video (1)");
        sut.StatusText.Should().Be(ownership.Status);
        backend.CameraStatus = new("WaitingToReconnect", "gone");
        ownership.Status = backend.CameraStatus.Text("USB Video (2)"); // (the name it was connected by)
        ownership.Status.Should().Be(backend.CameraStatus.Text("USB Video (1)"));
        sut.StatusText.Should().Be(ownership.Status);
    }

    // Every text with a camera's name, in both languages: the name alone changes, not a part of a longer name or of the words around it.
    [Theory]
    [InlineData("en", "USB Video", "USB Video (2)", "USB Video (2)")]
    [InlineData("ko", "USB Video", "USB Video (2)", "USB Video (2)")]
    [InlineData("en", "Camera", "Camera", "Camera (2)")]
    [InlineData("ko", "카메라", "카메라", "카메라 (2)")]
    [InlineData("en", "USB Video (1)", "USB Video (1)", "USB Video $1")]
    [InlineData("ko", "USB Video (1)", "USB Video (1)", "USB Video $1")]
    public void ARenamedCamera_ChangesOnlyTheNameInItsNews(string language, string listed, string told, string now)
    {
        var culture = System.Globalization.CultureInfo.CurrentUICulture;
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo(language);
        try
        {
            foreach (var text in new Func<string, string>[]
            {
                name => UiText.Format("WpfMediaElementPlaybackBackend", "Receiving", name),
                name => new CameraStatus("CameraConnected").Text(name),
                name => new CameraStatus("CameraDisconnected").Text(name),
                name => new CameraStatus("WaitingToReconnect", "gone").Text(name),
            })
            {
                var backend = new CameraBackend { CurrentCameraPath = "b" };
                using var playback = new MediaPlaybackService(backend);
                using var sut = CreateSut(seedSampleQueue: false, playback: playback);
                var ownership = new CameraOwnership();
                sut.WatchCamera(ownership);
                sut.LoadQueue([CameraRow(2)]);
                sut.Cameras = [new("b", listed, 2)];
                sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
                ownership.Status = text(told);

                sut.Cameras = [new("b", now, 2)];

                ownership.Status.Should().Be(text(now));
            }
        }
        finally { System.Globalization.CultureInfo.CurrentUICulture = culture; }
    }

    // The name that is kept is the loaded camera's only.
    [Fact]
    public void AnUnpluggedCamerasName_IsNotGivenToAnotherNumberOrDevice()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        var backend = new CameraBackend();
        using var playback = new MediaPlaybackService(backend, settings);
        using var sut = CreateSut(seedSampleQueue: false, settings: settings, playback: playback);
        sut.LoadQueue([CameraRow(1), CameraRow(2)]);
        sut.Cameras = [new("a", "Door", 1)];
        sut.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
        backend.CurrentCameraPath = "a";
        sut.Cameras = [];
        sut.OutputMediaSourceText.Should().Be("Door");

        sut.OutputItem = sut.Queue[1];
        sut.OutputMediaSourceText.Should().Be(UiText.Get("MainWindow", "LiveCamera") + " 2", "camera 1 is the loaded one");
        settings.Set(AxicultusSettingKeys.LiveCameraPath, "b").Succeeded.Should().BeTrue();
        sut.LiveCameraName.Should().Be("1", "the settings' camera is another device");
        settings.Set(AxicultusSettingKeys.LiveCameraPath, "A").Succeeded.Should().BeTrue();
        sut.LiveCameraName.Should().Be("Door");
    }

    private sealed class CameraBackend : IMediaPlaybackBackend
    {
        public string? CurrentCameraPath { get; set; }
        public CameraStatus? CameraStatus { get; set; }
        public void Load(MediaPlaybackSnapshot snapshot) { }
        public void Play() { }
        public void Pause() { }
        public void Stop() { }
        public void Seek(TimeSpan position) { }
        public void ApplySettings(MediaPlaybackSnapshot snapshot) { }
        public void Unload() { }
    }

    // A list file can hold the token as a media row's path (no app writes one): neither the row nor what is said of it shows it.
    [Fact]
    public async Task ARowOfTheCameraToken_ShowsTheTokenNowhere()
    {
        using var folder = TempSettingsFolder.Create();
        using var sut = CreateSut(seedSampleQueue: false);
        string token = MediaPlaybackService.CreateLiveCameraSource(2), camera = UiText.Get("MainWindow", "LiveCamera") + " 2";
        var row = WorshipListEntries.FromEntry(new("M1", token, "", ""));
        row.Title.Should().Be(camera);
        row.ContentPath.Should().Be(token);
        WorshipListEntries.ToEntry(row).Title.Should().Be(token, "the file keeps what it had");

        sut.LoadQueue([row]);
        sut.PreviewItemInfoText.Should().Contain(camera).And.NotContain("<<");
        sut.EditSelectedExternalWorshipItem().Should().BeFalse();
        sut.StatusText.Should().Contain(camera).And.NotContain("<<");
        new WorshipListValidator(_ => false).Validate([row]).Should().BeEmpty("a camera is no file");
        WorshipListRtfExporter.BuildRtf("list", [row]).Should().NotContain("<<");

        var file = Path.Combine(folder.Root, "camera.json");
        await File.WriteAllTextAsync(file, """{"version":2,"items":[{"itemId":"M1","title":"<<Capture>>2","folder":"","formatData":""}]}""");
        sut.LoadQueue([]);
        sut.AddExternalFilesRelativeTo([file], null);
        sut.Queue.Should().ContainSingle().Which.Title.Should().Be(camera);
    }

    [Fact]
    public void AHeldEsc_IsOnePress_InTheKeyHook()
    {
        var source = new HookManagerGlobalKeySource();
        int pressed = 0;
        source.ShortcutPressed += (_, _) => pressed++;
        void Raise(string handler, LegacyKeys key) => typeof(HookManagerGlobalKeySource)
            .GetMethod(handler, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(source, [null, new System.Windows.Forms.KeyEventArgs(key)]);

        // (the window in front is another program's here, or none: then the first press is not passed on either)
        Raise("OnHookKeyDown", LegacyKeys.Escape);
        int first = pressed;
        Raise("OnHookKeyDown", LegacyKeys.Escape);
        pressed.Should().Be(first, "the video's Esc, held, must not end the show too");
        Raise("OnHookKeyUp", LegacyKeys.Escape);
        Raise("OnHookKeyDown", LegacyKeys.Escape);
        pressed.Should().Be(first * 2, "a new press counts");
    }

    [Theory]
    [InlineData(LegacyKeys.Escape)]
    [InlineData(LegacyKeys.Space)]
    [InlineData(LegacyKeys.M)]
    [InlineData(LegacyKeys.M | LegacyKeys.Control)]
    [InlineData(LegacyKeys.M | LegacyKeys.Control | LegacyKeys.Shift)]
    public void AKeyThatTheHookTook_IsReleasedForWindowsToo_AndItsNextPressCounts(LegacyKeys key)
    {
        var source = new HookManagerGlobalKeySource();
        int pressed = 0;
        source.ShortcutPressed += (_, e) => { pressed++; e.Handled = true; };
        bool Raise(string handler)
        {
            var args = new System.Windows.Forms.KeyEventArgs(key);
            typeof(HookManagerGlobalKeySource).GetMethod(handler, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(source, [null, args]);
            return args.Handled;
        }

        for (int press = 1; press <= 3; press++)
        {
            int before = pressed;
            bool taken = Raise("OnHookKeyDown");
            taken.Should().Be(pressed > before);
            if (press > 1) pressed.Should().Be(before * press / (press - 1), "each press counts as the first did");
            Raise("OnHookKeyUp").Should().BeFalse("a release kept from Windows leaves the key down");
        }
    }

    // a116: typing Esc to leave a box must not end the show. A read-only page of text (the Bible passage) is no entry.
    [Fact]
    public void ATextEntry_AMenuAndAnOpenList_KeepTheirEsc() => StaHelper.RunOnSta(() =>
    {
        MainWindow.KeepsItsEscape(new System.Windows.Controls.TextBox()).Should().BeTrue();
        MainWindow.KeepsItsEscape(new System.Windows.Controls.RichTextBox()).Should().BeTrue();
        MainWindow.KeepsItsEscape(new System.Windows.Controls.ComboBox { IsEditable = true }).Should().BeTrue();
        MainWindow.KeepsItsEscape(new System.Windows.Controls.ComboBoxItem()).Should().BeTrue();
        MainWindow.KeepsItsEscape(new System.Windows.Controls.MenuItem()).Should().BeTrue();

        MainWindow.KeepsItsEscape(new System.Windows.Controls.TextBox { IsReadOnly = true }).Should().BeFalse();
        MainWindow.KeepsItsEscape(new System.Windows.Controls.ListBoxItem()).Should().BeFalse();
        MainWindow.KeepsItsEscape(new System.Windows.Controls.Button()).Should().BeFalse();
        MainWindow.KeepsItsEscape(null).Should().BeFalse();
    });

    // Join review J1: loaded again while it was paused in the output monitor's player, the live clip kept the player, and nobody took
    // the player's window down: its picture lay over the next song or deck.
    [Theory]
    [InlineData("nothing", LiveItemKinds.Song)]
    [InlineData("go live again", LiveItemKinds.Song)]
    [InlineData("go live again", LiveItemKinds.PowerPoint)]
    [InlineData("refresh output", LiveItemKinds.Song)]
    [InlineData("refresh output", LiveItemKinds.PowerPoint)]
    [InlineData("output play button", LiveItemKinds.Song)]
    [InlineData("output play button", LiveItemKinds.PowerPoint)]
    public async Task ALiveClipPausedInTheOutputPlayer_LoadedAgain_ThePlayerIsDownForTheNextItem(string by, string nextKind)
    {
        using var folder = TempSettingsFolder.Create();
        var rig = CreateSoundRig(folder);
        var clip = AddClip(rig, folder);
        var next = rig.Song;
        if (nextKind == LiveItemKinds.PowerPoint)
        {
            string deck = Path.Combine(folder.Root, "deck.pptx");
            File.WriteAllText(deck, "deck");
            next = new LiveQueueItem("deck", "Deck", LiveItemKinds.PowerPoint) { ContentPath = deck };
        }
        rig.Vm.LoadQueue([next, clip]);
        await GoLiveAsync(rig, clip);
        Play(rig, clip, "player");
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused);
        rig.Player.Holds.Should().BeTrue();

        switch (by)
        {
            case "go live again": await rig.Vm.GoLiveCommand.ExecuteAsync(null); break;
            case "refresh output": rig.Vm.RefreshOutputCommand.Execute(null); break;
            case "output play button":
                rig.Vm.PlayOutputMediaCommand.Execute(null);
                rig.Vm.PlayOutputMediaCommand.Execute(null);
                break;
        }
        rig.Player.Holds.Should().Be(rig.Vm.Media.PlayerDisplay is not null, "the app knows where the clip is");

        await rig.Vm.PreviousOutputItemCommand.ExecuteAsync(null);
        rig.Vm.Session.Current.CurrentItemId.Should().Be(next.Id);
        rig.Player.Holds.Should().BeFalse("its topmost window hides only when it is unloaded");
        rig.Vm.IsVideoOnScreen.Should().BeFalse();
    }
}
