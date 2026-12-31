using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a130: a live media row's title (a file's name) is in the middle of no output, in any state of the player; "Show title on panel"
// writes it in the corner, as for any row. The operator's side names it.
public partial class MainViewModelTests
{
    private static void NamesItInTheCornerAlone(MainViewModel sut, LiveQueueItem row, ISettingsService settings, string when)
    {
        using var window = new OutputWindowViewModel(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), settings);
        window.ApplySession(sut.Session.Current);
        window.DisplayTitleVisibility.Should().Be(Visibility.Collapsed, when);
        window.TitleHeadingVisibility.Should().Be(Visibility.Collapsed, when);
        bool corner = settings.Get(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel);
        window.TitleOnPanelVisibility.Should().Be(corner ? Visibility.Visible : Visibility.Collapsed, when);
        window.DisplayTitle.Should().Be(row.Title, when);
        if (corner)
        {
            settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, false);
            NamesItInTheCornerAlone(sut, row, settings, when + ", the option off");
            settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, true);
        }
        window.BodyText.Should().BeEmpty(when);
        window.PanelOverlayVisibility.Should().Be(Visibility.Visible, "the panel's own band stays");
        sut.Session.Current.CurrentItemId.Should().Be(row.Id, when);
        sut.Session.Current.CurrentItemTitle.Should().Be(row.Title, when);
        sut.LiveBar.CurrentItemTitle.Should().Be(row.Title, when);
    }

    private static ISettingsService PanelWithTitles(TempSettingsFolder folder)
    {
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleHeading, true);
        return settings;
    }

    [Theory]
    [InlineData("video")]
    [InlineData("sound file")]
    public async Task LiveMediaRow_ItsNameIsInTheMiddleOfNoOutput_WhateverThePlayerDoes(string what)
    {
        using var folder = TempSettingsFolder.Create();
        var settings = PanelWithTitles(folder);
        var rig = CreateSoundRig(folder);
        var row = what == "video" ? AddClip(rig, folder) : rig.Mp3;
        await GoLiveAsync(rig, row);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
        NamesItInTheCornerAlone(rig.Vm, row, settings, "playing");
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused);
        NamesItInTheCornerAlone(rig.Vm, row, settings, "paused");
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Stopped);
        NamesItInTheCornerAlone(rig.Vm, row, settings, "stopped");
        await GoLiveAsync(rig, row);
        rig.Playback.ReportFileFailure(row.ContentPath!, new MediaPlaybackException("broken"));
        NamesItInTheCornerAlone(rig.Vm, row, settings, "failed");
        rig.Vm.RefreshOutputCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Ready);
        NamesItInTheCornerAlone(rig.Vm, row, settings, "not played");

        rig.Vm.OutputMediaTitle.Should().Be(row.Title);
        rig.Vm.Queue.Should().Contain(r => r.Id == row.Id && r.Title == row.Title);
    }

    [Fact]
    public async Task LiveCameraRow_ItsNameIsInTheMiddleOfNoOutput()
    {
        using var folder = TempSettingsFolder.Create();
        using var sut = CreateSut(seedSampleQueue: false);
        var row = new LiveQueueItem("camera", "Camera at the door", LiveItemKinds.Media) { ContentPath = MediaPlaybackService.CreateLiveCameraSource(1) };
        sut.LoadQueue([row]);

        await sut.GoLiveCommand.ExecuteAsync(null);

        NamesItInTheCornerAlone(sut, row, PanelWithTitles(folder), "live");
    }

    // Every name a row's kind can have for media, and the other kinds: what stands in the middle, which has no words.
    [Theory]
    [InlineData("Media", false)]
    [InlineData("media", false)]
    [InlineData("M", false)]
    [InlineData("Video", false)]
    [InlineData("Audio", false)]
    [InlineData("LiveCamera", false)]
    [InlineData("Live Camera", false)]
    [InlineData("CaptureDevice", false)]
    [InlineData("Song", false)]
    [InlineData("Notice", false)]
    [InlineData("Item", true)]
    public void LiveMediaRow_TheMiddleOfTheOutput_HasNoTitle(string kind, bool middle)
    {
        using var folder = TempSettingsFolder.Create();
        using var window = new OutputWindowViewModel(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), PanelWithTitles(folder));
        var session = new LiveSessionService();

        session.GoLive(new LiveQueueItem("1", "a name", kind) { ContentPath = @"C:\a name.mp4" }, "");
        window.ApplySession(session.Current);

        window.DisplayTitleVisibility.Should().Be(middle ? Visibility.Visible : Visibility.Collapsed);
        window.TitleOnPanelVisibility.Should().Be(Visibility.Visible);
        window.DisplayTitle.Should().Be("a name");
        window.StatusLabel.Should().Be("LIVE");
    }
}
