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

// a130: a live media row's title (a file's name) is on no output, in any state of the player; the operator's side names it.
public partial class MainViewModelTests
{
    private static void NamesNothing(MainViewModel sut, LiveQueueItem row, ISettingsService settings, string when)
    {
        using var window = new OutputWindowViewModel(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), settings);
        window.ApplySession(sut.Session.Current);
        window.DisplayTitle.Should().BeEmpty(when);
        window.TitleOnPanelVisibility.Should().Be(Visibility.Collapsed, when);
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
    public async Task LiveMediaRow_ItsNameIsOnNoOutput_WhateverThePlayerDoes(string what)
    {
        using var folder = TempSettingsFolder.Create();
        var settings = PanelWithTitles(folder);
        var rig = CreateSoundRig(folder);
        var row = what == "video" ? AddClip(rig, folder) : rig.Mp3;
        await GoLiveAsync(rig, row);
        NamesNothing(rig.Vm, row, settings, "not played");

        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Playing);
        NamesNothing(rig.Vm, row, settings, "playing");
        rig.Vm.Media.PlayPauseCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Paused);
        NamesNothing(rig.Vm, row, settings, "paused");
        rig.Vm.Media.StopCommand.Execute(null);
        rig.Vm.Media.State.Should().Be(MediaPlaybackState.Stopped);
        NamesNothing(rig.Vm, row, settings, "stopped");

        rig.Vm.OutputMediaTitle.Should().Be(row.Title);
        rig.Vm.Queue.Should().Contain(r => r.Id == row.Id && r.Title == row.Title);
    }

    [Fact]
    public async Task LiveCameraRow_ItsNameIsOnNoOutput()
    {
        using var folder = TempSettingsFolder.Create();
        using var sut = CreateSut(seedSampleQueue: false);
        var row = new LiveQueueItem("camera", "Camera at the door", LiveItemKinds.Media) { ContentPath = MediaPlaybackService.CreateLiveCameraSource(1) };
        sut.LoadQueue([row]);

        await sut.GoLiveCommand.ExecuteAsync(null);

        NamesNothing(sut, row, PanelWithTitles(folder), "live");
    }

    // Every name a row's kind can have for media, and the other kinds, whose titles are left as they were.
    [Theory]
    [InlineData("Media", "")]
    [InlineData("media", "")]
    [InlineData("M", "")]
    [InlineData("Video", "")]
    [InlineData("Audio", "")]
    [InlineData("LiveCamera", "")]
    [InlineData("Live Camera", "")]
    [InlineData("CaptureDevice", "")]
    [InlineData("Song", "a name")]
    [InlineData("Bible", "a name")]
    [InlineData("Notice", "a name")]
    [InlineData("Item", "a name")]
    public void LiveMediaRow_TheOutputsTitle_IsEmptyForMediaAlone(string kind, string title)
    {
        using var folder = TempSettingsFolder.Create();
        using var window = new OutputWindowViewModel(new OutputRenderer(new ImageAssetService(), new TransitionEffectService()), PanelWithTitles(folder));
        var session = new LiveSessionService();

        session.GoLive(new LiveQueueItem("1", "a name", kind) { ContentPath = @"C:\a name.mp4" }, "");
        window.ApplySession(session.Current);

        window.DisplayTitle.Should().Be(title);
        window.TitleOnPanelVisibility.Should().Be(title.Length > 0 ? Visibility.Visible : Visibility.Collapsed);
        window.StatusLabel.Should().Be("LIVE");
    }
}
