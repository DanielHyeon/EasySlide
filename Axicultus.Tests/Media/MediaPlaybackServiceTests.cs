using System;
using System.Collections.Generic;
using System.IO;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Media;

public class MediaPlaybackServiceTests
{
    [Fact]
    public void LegacyItemMediaOptionsSurviveEditingAndOverrideGlobalPlaybackDefaults()
    {
        const string format = "29=12>50=3>52=38>53=-20>54=7>55=4>56=Projector>999=future>";
        var options = ItemMediaOptions.Read(format);
        Assert.Equal(3, options.Mode);
        Assert.Equal(4, options.Camera);
        string saved = (options with { Mode = 2, FileName = "new.mp4" }).ApplyTo(format);
        Assert.Contains("999=future>", saved);
        Assert.Contains("29=12>", saved);
        Assert.Equal(options with { Mode = 2, FileName = "new.mp4" }, ItemMediaOptions.Read(saved));

        using var fixture = TempSettingsFolder.Create();
        var settings = fixture.CreateService();
        var playback = new MediaPlaybackService(new FakeMediaPlaybackBackend(), settings);
        playback.Load(DefaultRequest() with { ItemOptions = options });
        Assert.Equal(38, playback.Current.Volume);
        Assert.Equal(-20, playback.Current.Balance);
        Assert.True(playback.Current.IsMuted);
        Assert.True(playback.Current.IsRepeatEnabled);
        settings.Set(AxicultusSettingKeys.MediaVolume, 0.25);
        Assert.Equal(38, playback.Current.Volume);
    }

    [Fact]
    public void FileEventsIgnoreOldSourcesAndDriveDurationRepeatAndFailure()
    {
        var backend = new FakeMediaPlaybackBackend();
        var playback = new MediaPlaybackService(backend);
        string path = Path.GetFullPath("intro clip.mp4");
        playback.Load(DefaultRequest() with { Source = new Uri(path).AbsoluteUri, IsRepeatEnabled = true });
        playback.Play();
        playback.ReportFilePosition(Path.GetFullPath("old.mp4"), TimeSpan.FromSeconds(3), TimeSpan.FromMinutes(2));
        Assert.Equal(TimeSpan.Zero, playback.Current.Position);
        playback.ReportFilePosition(path, TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(6));
        Assert.Equal(TimeSpan.FromSeconds(3), playback.Current.Position);
        Assert.Equal(TimeSpan.FromSeconds(6), playback.Current.Duration);
        playback.ReportFileEnded(path);
        Assert.Equal(MediaPlaybackState.Playing, playback.Current.State);
        Assert.Equal(TimeSpan.Zero, playback.Current.Position);
        playback.ReportFileFailure(path, new InvalidOperationException("decoder"));
        Assert.Equal("decoder", playback.Current.ErrorMessage);
        Assert.Equal(MediaPlaybackState.Failed, playback.Current.State);
    }

    [Fact]
    public void AStoppedLiveClip_IsLoadedForTheOutputMonitorsPlayer_AndNotAgainForItsOwn()
    {
        var backend = new FakeMediaPlaybackBackend();
        var playback = new MediaPlaybackService(backend);
        playback.Load(DefaultRequest());
        playback.MarkSent("row");
        playback.Play();
        playback.Stop();
        backend.Commands.Clear();

        playback.Load(DefaultRequest());
        playback.Load(DefaultRequest()); // (it is still a stopped clip: the second time is as the first)
        Assert.DoesNotContain(backend.Commands, command => command.StartsWith("Load"));
        Assert.Equal(MediaPlaybackState.Stopped, playback.Current.State);

        playback.Play();
        playback.Stop();
        playback.Load(DefaultRequest() with { PlayerDisplay = Axicultus.Wpf.Shell.OutputDisplay.PrimaryFallback });
        Assert.Contains(backend.Commands, command => command.StartsWith("Load"));
    }

    // The output window hides what is set aside: a sound has nothing to hide, and a paused camera stays as it was.
    [Theory]
    [InlineData("Video", MediaSourceKind.File, true)]
    [InlineData("Audio", MediaSourceKind.File, false)]
    [InlineData("Live Camera", MediaSourceKind.CaptureDevice, false)]
    public void OnlyAVideoFile_IsSetAside(string type, MediaSourceKind kind, bool aside)
    {
        var playback = new MediaPlaybackService(new FakeMediaPlaybackBackend());
        playback.Load(DefaultRequest() with { MediaType = type, SourceKind = kind });
        playback.MarkSent("row");
        Assert.Equal(aside, playback.Current.IsSetAside("another row"));
        Assert.False(playback.Current.IsSetAside("row"));
    }

    [Theory]
    [InlineData("Video", true, true)]
    [InlineData("Video", false, false)]
    [InlineData("Audio", true, false)]
    public void APausedFileLoadedAgain_KeepsItsPlace_OnlyAsASentVideo(string type, bool sent, bool kept)
    {
        var backend = new FakeMediaPlaybackBackend();
        var playback = new MediaPlaybackService(backend);
        playback.Load(DefaultRequest() with { MediaType = type });
        if (sent) playback.MarkSent("row");
        playback.Play();
        playback.Pause();
        playback.Seek(TimeSpan.FromSeconds(7));
        backend.Commands.Clear();

        playback.Load(DefaultRequest() with { MediaType = type });

        Assert.Equal(!kept, backend.Commands.Exists(command => command.StartsWith("Load")));
        Assert.Equal(kept ? MediaPlaybackState.Paused : MediaPlaybackState.Ready, playback.Current.State);
        Assert.Equal(TimeSpan.FromSeconds(kept ? 7 : 0), playback.Current.Position);
    }

    [Fact]
    public void StandaloneFile_EndOfNonRepeatingClipReleasesTheAudiencePlayer()
    {
        using var playback = new MediaPlaybackService(new FakeMediaPlaybackBackend());
        var path = Path.GetFullPath("welcome.mp4");
        playback.Load(DefaultRequest() with { Source = path, IsRepeatEnabled = false, PlayerDisplay = Axicultus.Wpf.Shell.OutputDisplay.PrimaryFallback });
        playback.Play();

        playback.ReportFileEnded(path);

        playback.Current.Should().Be(MediaPlaybackSnapshot.Empty);
        playback.Play();
        playback.Current.State.Should().Be(MediaPlaybackState.Empty);
    }

    [Fact]
    public void Load_CreatesReadySnapshotAndClampsAudioSettings()
    {
        var sut = new MediaPlaybackService();
        var request = new MediaPlaybackRequest(
            "intro.mp4",
            MediaSourceKind.File,
            TimeSpan.FromMinutes(3),
            "Video",
            Volume: 150,
            Balance: -150,
            IsMuted: true,
            IsRepeatEnabled: true,
            IsWidescreen: true,
            OutputDisplayId: "secondary");

        sut.Load(request);

        sut.Current.State.Should().Be(MediaPlaybackState.Ready);
        sut.Current.Source.Should().Be("intro.mp4");
        sut.Current.Duration.Should().Be(TimeSpan.FromMinutes(3));
        sut.Current.Volume.Should().Be(100);
        sut.Current.Balance.Should().Be(-100);
        sut.Current.IsMuted.Should().BeTrue();
        sut.Current.IsRepeatEnabled.Should().BeTrue();
        sut.Current.OutputDisplayId.Should().Be("secondary");
    }

    [Fact]
    public void Load_WithSettingsService_UsesPersistedMediaDefaults()
    {
        using var fixture = TempSettingsFolder.Create();
        var settings = fixture.CreateService();
        settings.Set(AxicultusSettingKeys.MediaVolume, 0.35).Succeeded.Should().BeTrue();
        settings.Set(AxicultusSettingKeys.MediaBalance, -0.25).Succeeded.Should().BeTrue();
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend, settings);

        sut.Load(DefaultRequest());

        sut.Current.Volume.Should().Be(35);
        sut.Current.Balance.Should().Be(-25);
        sut.Current.IsMuted.Should().BeTrue();
        backend.LastLoaded!.Volume.Should().Be(35);
        backend.LastLoaded.Balance.Should().Be(-25);
        backend.LastLoaded.IsMuted.Should().BeTrue();
    }

    [Fact]
    public void LoadFromMediaDirectory_WithSettingsService_UsesConfiguredMediaDirectory()
    {
        using var fixture = TempSettingsFolder.Create();
        var settings = fixture.CreateService();
        var mediaDirectory = Path.Combine(fixture.Root, "Media Files");
        settings.Set(AxicultusSettingKeys.MediaDirectory, mediaDirectory).Succeeded.Should().BeTrue();
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend, settings);

        sut.LoadFromMediaDirectory("intro.mp4", TimeSpan.FromMinutes(2), "Video");

        sut.Current.Source.Should().Be(Path.Combine(mediaDirectory, "intro.mp4"));
        sut.Current.SourceKind.Should().Be(MediaSourceKind.File);
        backend.LastLoaded!.Source.Should().Be(Path.Combine(mediaDirectory, "intro.mp4"));
    }

    [Fact]
    public void LoadLiveCamera_WithSettingsService_UsesConfiguredCaptureDevice()
    {
        using var fixture = TempSettingsFolder.Create();
        var settings = fixture.CreateService();
        settings.Set(AxicultusSettingKeys.LiveCameraNumber, 3).Succeeded.Should().BeTrue();
        settings.Set(AxicultusSettingKeys.MediaVolume, 0.25).Succeeded.Should().BeTrue();
        settings.SetValues(new System.Collections.Generic.Dictionary<string, object> { ["operator.CameraVolume"] = 65 }).Succeeded.Should().BeTrue();
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend, settings);

        sut.LoadLiveCamera(TimeSpan.Zero);

        sut.Current.Source.Should().Be("<<Capture>>3");
        sut.Current.SourceKind.Should().Be(MediaSourceKind.CaptureDevice);
        sut.Current.MediaType.Should().Be("Live Camera");
        sut.Current.Volume.Should().Be(65);
        backend.LastLoaded!.Source.Should().Be("<<Capture>>3");
    }

    [Fact]
    public void SettingsChanged_WhenMediaLoaded_AppliesPersistedMediaDefaults()
    {
        using var fixture = TempSettingsFolder.Create();
        var settings = fixture.CreateService();
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend, settings);
        sut.Load(DefaultRequest());

        settings.Set(AxicultusSettingKeys.MediaVolume, 0.4).Succeeded.Should().BeTrue();
        settings.Set(AxicultusSettingKeys.MediaBalance, 0.25).Succeeded.Should().BeTrue();
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();

        sut.Current.State.Should().Be(MediaPlaybackState.Ready);
        sut.Current.Volume.Should().Be(40);
        sut.Current.Balance.Should().Be(25);
        sut.Current.IsMuted.Should().BeTrue();
        backend.LastSettings!.Volume.Should().Be(40);
        backend.LastSettings.Balance.Should().Be(25);
        backend.LastSettings.IsMuted.Should().BeTrue();
    }

    [Fact]
    public void SettingsChanged_WhenLiveCameraLoaded_UpdatesCaptureDeviceSource()
    {
        using var fixture = TempSettingsFolder.Create();
        var settings = fixture.CreateService();
        settings.Set(AxicultusSettingKeys.LiveCameraNumber, 2).Succeeded.Should().BeTrue();
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend, settings);
        sut.LoadLiveCamera(TimeSpan.Zero);

        settings.Set(AxicultusSettingKeys.LiveCameraNumber, 4).Succeeded.Should().BeTrue();

        sut.Current.Source.Should().Be("<<Capture>>4");
        sut.Current.SourceKind.Should().Be(MediaSourceKind.CaptureDevice);
        backend.LastLoaded!.Source.Should().Be("<<Capture>>4");
        backend.Commands.Should().ContainInOrder("Load:<<Capture>>2", "Load:<<Capture>>4");
    }

    [Fact]
    public void LiveCamera_ANumberChosenInTheSettingsForgetsTheRememberedPath()
    {
        using var fixture = TempSettingsFolder.Create();
        var settings = fixture.CreateService();
        settings.Set(AxicultusSettingKeys.LiveCameraPath, @"\\?\usb#cam").Succeeded.Should().BeTrue();
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend, settings);
        sut.LoadLiveCamera(TimeSpan.Zero);
        backend.LastLoaded!.CameraDevicePath.Should().Be(@"\\?\usb#cam");

        settings.Set(AxicultusSettingKeys.LiveCameraNumber, 2).Succeeded.Should().BeTrue();

        settings.Get(AxicultusSettingKeys.LiveCameraPath).Should().BeEmpty();
        backend.LastLoaded!.Source.Should().Be("<<Capture>>2");
        backend.LastLoaded.CameraDevicePath.Should().BeNull();
    }

    [Fact]
    public void PlayPauseStop_UpdatesStateAndResetsPositionOnStop()
    {
        var sut = new MediaPlaybackService();
        sut.Load(DefaultRequest());

        sut.Play();
        sut.Seek(TimeSpan.FromSeconds(30));
        sut.Pause();
        sut.Stop();

        sut.Current.State.Should().Be(MediaPlaybackState.Stopped);
        sut.Current.Position.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Unload_ResetsToEmptyAndCallsBackendUnload()
    {
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend);
        sut.Load(DefaultRequest());
        sut.Play();

        sut.Unload();

        sut.Current.State.Should().Be(MediaPlaybackState.Empty);
        sut.Current.Source.Should().BeEmpty();
        backend.Commands.Should().Equal("Load:intro.mp4", "Play", "Unload");
    }

    [Fact]
    public void Unload_WhenAlreadyEmpty_IsNoOp()
    {
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend);

        sut.Unload();

        sut.Current.State.Should().Be(MediaPlaybackState.Empty);
        backend.Commands.Should().BeEmpty("비어 있을 때 Unload 는 백엔드를 건드리지 않음");
    }

    [Fact]
    public void Unload_WhenBackendThrows_StillResetsToEmpty()
    {
        // Unload 는 "무조건 화면에서 내린다"가 본질 — 백엔드 정리가 실패해도 상태는 Empty 로 수렴해야 한다.
        // (Failed 로 남으면 HasLoadedMedia=false 가 되어 이후 복구가 막히고 영상이 잔류할 수 있음.)
        var backend = new FakeMediaPlaybackBackend { UnloadException = new MediaPlaybackException("Teardown failed") };
        var sut = new MediaPlaybackService(backend);
        sut.Load(DefaultRequest());

        sut.Unload();

        sut.Current.State.Should().Be(MediaPlaybackState.Empty, "백엔드 실패와 무관하게 미디어는 내려져야 함");
        sut.Current.ErrorMessage.Should().BeNull("Unload 는 Failed 가 아니라 Empty 로 수렴");
    }

    [Fact]
    public void Seek_ClampsBetweenZeroAndDuration()
    {
        var sut = new MediaPlaybackService();
        sut.Load(DefaultRequest(duration: TimeSpan.FromSeconds(60)));

        sut.Seek(TimeSpan.FromSeconds(90));
        sut.Current.Position.Should().Be(TimeSpan.FromSeconds(60));

        sut.Seek(TimeSpan.FromSeconds(-5));
        sut.Current.Position.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Settings_UpdateSnapshotWithoutChangingPlaybackState()
    {
        var sut = new MediaPlaybackService();
        sut.Load(DefaultRequest());
        sut.Play();

        sut.SetVolume(-10);
        sut.SetBalance(125);
        sut.SetMuted(true);
        sut.SetRepeatEnabled(true);

        sut.Current.State.Should().Be(MediaPlaybackState.Playing);
        sut.Current.Volume.Should().Be(0);
        sut.Current.Balance.Should().Be(100);
        sut.Current.IsMuted.Should().BeTrue();
        sut.Current.IsRepeatEnabled.Should().BeTrue();
    }

    [Fact]
    public void Commands_DelegateToBackendInOrder()
    {
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend);

        sut.Load(DefaultRequest(duration: TimeSpan.FromSeconds(60)));
        sut.Play();
        sut.Seek(TimeSpan.FromSeconds(30));
        sut.Pause();
        sut.Stop();

        backend.Commands.Should().Equal(
            "Load:intro.mp4",
            "Play",
            "Seek:00:00:30",
            "Pause",
            "Stop");
        sut.Current.State.Should().Be(MediaPlaybackState.Stopped);
        sut.Current.Position.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Settings_ApplyClampedSnapshotToBackend()
    {
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend);
        sut.Load(DefaultRequest());

        sut.SetVolume(150);
        sut.SetBalance(-150);
        sut.SetMuted(true);
        sut.SetRepeatEnabled(true);

        backend.LastSettings!.Volume.Should().Be(100);
        backend.LastSettings.Balance.Should().Be(-100);
        backend.LastSettings.IsMuted.Should().BeTrue();
        backend.LastSettings.IsRepeatEnabled.Should().BeTrue();
    }

    [Fact]
    public void Load_WhenBackendRejectsMedia_SetsFailedSnapshot()
    {
        var backend = new FakeMediaPlaybackBackend
        {
            LoadException = new MediaPlaybackException("Codec not supported")
        };
        var sut = new MediaPlaybackService(backend);

        sut.Load(DefaultRequest());

        sut.Current.State.Should().Be(MediaPlaybackState.Failed);
        sut.Current.Source.Should().Be("intro.mp4");
        sut.Current.ErrorMessage.Should().Be("Codec not supported");
    }

    [Fact]
    public void Play_WhenBackendFails_SetsFailedSnapshot()
    {
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend);
        sut.Load(DefaultRequest());
        backend.PlayException = new MediaPlaybackException("Renderer disconnected");

        sut.Play();

        sut.Current.State.Should().Be(MediaPlaybackState.Failed);
        sut.Current.ErrorMessage.Should().Be("Renderer disconnected");
    }

    [Fact]
    public void CommandFailures_SetFailedSnapshot()
    {
        AssertBackendFailure(
            (sut, backend) =>
            {
                sut.Play();
                backend.PauseException = new MediaPlaybackException("Pause failed");
                sut.Pause();
            },
            "Pause failed");
        AssertBackendFailure(
            (sut, backend) =>
            {
                backend.StopException = new MediaPlaybackException("Stop failed");
                sut.Stop();
            },
            "Stop failed");
        AssertBackendFailure(
            (sut, backend) =>
            {
                backend.SeekException = new MediaPlaybackException("Seek failed");
                sut.Seek(TimeSpan.FromSeconds(15));
            },
            "Seek failed");
        AssertBackendFailure(
            (sut, backend) =>
            {
                backend.SettingsException = new MediaPlaybackException("Settings failed");
                sut.SetMuted(true);
            },
            "Settings failed");
    }

    private static MediaPlaybackRequest DefaultRequest(TimeSpan? duration = null)
        => new("intro.mp4", MediaSourceKind.File, duration ?? TimeSpan.FromMinutes(3), "Video");

    private static void AssertBackendFailure(
        Action<MediaPlaybackService, FakeMediaPlaybackBackend> command,
        string expectedMessage)
    {
        var backend = new FakeMediaPlaybackBackend();
        var sut = new MediaPlaybackService(backend);
        sut.Load(DefaultRequest());

        command(sut, backend);

        sut.Current.State.Should().Be(MediaPlaybackState.Failed);
        sut.Current.ErrorMessage.Should().Be(expectedMessage);
    }

    private sealed class FakeMediaPlaybackBackend : IMediaPlaybackBackend
    {
        public List<string> Commands { get; } = [];
        public MediaPlaybackSnapshot? LastLoaded { get; private set; }
        public MediaPlaybackSnapshot? LastSettings { get; private set; }
        public Exception? LoadException { get; init; }
        public Exception? PlayException { get; set; }
        public Exception? PauseException { get; set; }
        public Exception? StopException { get; set; }
        public Exception? SeekException { get; set; }
        public Exception? SettingsException { get; set; }
        public Exception? UnloadException { get; set; }

        public void Load(MediaPlaybackSnapshot snapshot)
        {
            LastLoaded = snapshot;
            Commands.Add($"Load:{snapshot.Source}");
            if (LoadException is not null)
            {
                throw LoadException;
            }
        }

        public void Play()
        {
            Commands.Add("Play");
            if (PlayException is not null)
            {
                throw PlayException;
            }
        }

        public void Pause()
        {
            Commands.Add("Pause");
            if (PauseException is not null)
            {
                throw PauseException;
            }
        }

        public void Stop()
        {
            Commands.Add("Stop");
            if (StopException is not null)
            {
                throw StopException;
            }
        }

        public void Seek(TimeSpan position)
        {
            Commands.Add($"Seek:{position:c}");
            if (SeekException is not null)
            {
                throw SeekException;
            }
        }

        public void ApplySettings(MediaPlaybackSnapshot snapshot)
        {
            LastSettings = snapshot;
            Commands.Add($"Settings:{snapshot.Volume}:{snapshot.Balance}:{snapshot.IsMuted}:{snapshot.IsRepeatEnabled}");
            if (SettingsException is not null)
            {
                throw SettingsException;
            }
        }

        public void Unload()
        {
            Commands.Add("Unload");
            if (UnloadException is not null)
            {
                throw UnloadException;
            }
        }
    }

    private sealed class TempSettingsFolder : IDisposable
    {
        private TempSettingsFolder(string root)
        {
            Root = root;
            SettingsPath = Path.Combine(root, "settings.json");
            BackupRoot = Path.Combine(root, "Backups");
        }

        public string Root { get; }

        public string SettingsPath { get; }

        public string BackupRoot { get; }

        public static TempSettingsFolder Create()
            => new(Path.Combine(Path.GetTempPath(), $"Axicultus_MediaSettings_{Guid.NewGuid():N}"));

        public SettingsService CreateService()
            => new(new SettingsServiceOptions(SettingsPath, BackupRoot));

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch
            {
            }
        }
    }
}
