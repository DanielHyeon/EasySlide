using System;
using Axicultus.Wpf.Media;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Media;

/// <summary>미디어 백엔드 생명주기 브리지 검증 (실제 미디어 백엔드 트랙 1단계).</summary>
public class AttachableMediaPlaybackBackendTests
{
    [Fact]
    public void BeforeAttach_CommandsAreNoOp_AndNotAttached()
    {
        var sut = new AttachableMediaPlaybackBackend();

        sut.IsAttached.Should().BeFalse();
        var act = () =>
        {
            sut.Load(MediaPlaybackSnapshot.Empty);
            sut.Play();
            sut.Pause();
            sut.Stop();
            sut.Seek(TimeSpan.Zero);
            sut.ApplySettings(MediaPlaybackSnapshot.Empty);
        };

        act.Should().NotThrow("부착 전엔 모든 호출이 안전하게 흡수돼야 함");
    }

    [Fact]
    public void StandaloneFile_KeepsItsPlayerWhenTheSlideWindowOpensOrCloses()
    {
        var player = new RecordingBackend();
        var slides = new RecordingBackend();
        int windowsCreated = 0;
        using var bridge = new AttachableMediaPlaybackBackend(() => { windowsCreated++; return player; });
        var clip = ReadyMedia("welcome.avi") with { PlayerDisplay = Axicultus.Wpf.Shell.OutputDisplay.PrimaryFallback };

        bridge.Load(clip);
        bridge.Play();
        bridge.Attach(slides);
        bridge.Detach();
        bridge.Load(clip);
        bridge.Play();

        windowsCreated.Should().Be(1);
        player.LoadCount.Should().Be(2);
        player.PlayCount.Should().Be(2);
        slides.LoadCount.Should().Be(0);
        slides.PlayCount.Should().Be(0);

        bridge.Attach(slides);
        bridge.Load(ReadyMedia("background.avi"));
        bridge.Play();
        player.UnloadCount.Should().Be(1);
        slides.LastLoaded!.Source.Should().Be("background.avi");
        slides.PlayCount.Should().Be(1);
    }

    [Fact]
    public void StoppingStandalonePlaybackDoesNotReattachTheFinishedClipToTheSlides()
    {
        var player = new RecordingBackend();
        using var bridge = new AttachableMediaPlaybackBackend(() => player);
        bridge.Load(ReadyMedia("welcome.mp4") with { PlayerDisplay = Axicultus.Wpf.Shell.OutputDisplay.PrimaryFallback });
        bridge.Play();
        bridge.Stop();

        var slides = new RecordingBackend();
        bridge.Attach(slides);
        player.StopCount.Should().Be(1);
        slides.LoadCount.Should().Be(0);
    }

    [Fact]
    public void SoundFileWithNoOutputWindow_PlaysInItsOwnBackend_AndStaysThereWhenTheWindowOpens()
    {
        var listener = new RecordingBackend();
        var slides = new RecordingBackend();
        using var bridge = new AttachableMediaPlaybackBackend(() => new RecordingBackend(), () => listener);
        var song = ReadyMedia("carol.mp3") with { MediaType = "Audio" };

        bridge.Load(song);
        bridge.Play();
        listener.LoadCount.Should().Be(1);
        listener.PlayCount.Should().Be(1);

        bridge.Attach(slides);
        slides.LoadCount.Should().Be(0, "handed over to the window, the song would start again from the beginning");
        bridge.Stop();
        listener.StopCount.Should().Be(1);

        bridge.Load(song);
        listener.UnloadCount.Should().Be(1);
        slides.LoadCount.Should().Be(1, "loaded with the window open, the song plays in the window's own player");
    }

    [Fact]
    public void SoundFileLoadedIntoTheWindow_PlaysInItsOwnBackend_OnceTheWindowIsGone()
    {
        var listener = new RecordingBackend();
        var slides = new RecordingBackend();
        using var bridge = new AttachableMediaPlaybackBackend(() => new RecordingBackend(), () => listener);
        bridge.Attach(slides);
        bridge.Load(ReadyMedia("carol.mp3") with { MediaType = "Audio" });
        bridge.Play();
        slides.PlayCount.Should().Be(1);

        bridge.Detach();
        bridge.Stop();
        bridge.Play();

        listener.LoadCount.Should().Be(1, "with no backend at all the play button would do nothing");
        listener.PlayCount.Should().Be(1);

        bridge.Attach(slides);
        slides.LoadCount.Should().Be(1, "it stays in the sound-only backend when a window opens again");
    }

    [Fact]
    public void VideoWithNoOutputWindow_IsNotPlayedWithoutItsPicture()
    {
        var listener = new RecordingBackend();
        using var bridge = new AttachableMediaPlaybackBackend(() => new RecordingBackend(), () => listener);

        bridge.Load(ReadyMedia("intro.mp4") with { MediaType = "Video" });
        bridge.Play();

        listener.LoadCount.Should().Be(0);
        listener.PlayCount.Should().Be(0);
    }

    [Fact]
    public void SoundFileWithNoOutputWindow_IsReallyPlayed_AndItsClockReachesTheService()
    {
        string file = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Alarm01.wav");
        if (!System.IO.File.Exists(file)) return; // (a Windows without its sounds: nothing to play)
        TimeSpan duration = TimeSpan.Zero, position = TimeSpan.Zero;
        string? error = null;

        StaHelper.RunOnSta(() =>
        {
            MediaPlaybackService? playback = null;
            using var bridge = new AttachableMediaPlaybackBackend(() => new RecordingBackend(), () => WpfMediaElementPlaybackBackend.CreateSoundOnly(playback!));
            playback = new MediaPlaybackService(bridge);
            playback.Load(new MediaPlaybackRequest(file, MediaSourceKind.File, TimeSpan.Zero, "Audio", IsMuted: true));
            playback.Play();

            var frame = new System.Windows.Threading.DispatcherFrame();
            var until = DateTime.UtcNow.AddSeconds(10);
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            timer.Tick += (_, _) =>
            {
                if (playback.Current.Position > TimeSpan.Zero || playback.Current.State == MediaPlaybackState.Failed || DateTime.UtcNow > until)
                    frame.Continue = false;
            };
            timer.Start();
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            timer.Stop();
            (duration, position, error) = (playback.Current.Duration, playback.Current.Position, playback.Current.ErrorMessage);
            playback.Unload();
        });

        error.Should().BeNull();
        duration.Should().BeGreaterThan(TimeSpan.Zero);
        position.Should().BeGreaterThan(TimeSpan.Zero);
    }

    [Fact]
    public void AfterAttach_ForwardsCommandsToInner()
    {
        var inner = new RecordingBackend();
        var sut = new AttachableMediaPlaybackBackend();

        sut.Attach(inner);

        sut.IsAttached.Should().BeTrue();
        sut.Play();
        sut.Stop();
        inner.PlayCount.Should().Be(1);
        inner.StopCount.Should().Be(1);
    }

    [Fact]
    public void Attach_ReplaysLastLoadedMedia()
    {
        var sut = new AttachableMediaPlaybackBackend();
        var snapshot = MediaPlaybackSnapshot.Empty with { Source = "intro.mp4" };
        sut.Load(snapshot); // 부착 전 로드(출력 창이 아직 안 열림)

        var inner = new RecordingBackend();
        sut.Attach(inner);

        inner.LoadCount.Should().Be(1, "부착 시점에 진행 중 미디어를 새 백엔드에 재적재");
        inner.LastLoaded!.Source.Should().Be("intro.mp4");
    }

    [Fact]
    public void Detach_StopsForwarding()
    {
        var inner = new RecordingBackend();
        var sut = new AttachableMediaPlaybackBackend();
        sut.Attach(inner);

        sut.Detach();

        sut.IsAttached.Should().BeFalse();
        sut.Play();
        inner.PlayCount.Should().Be(0, "분리 후엔 위임하지 않음");
    }

    [Fact]
    public void Attach_RestoresPlayingIntent()
    {
        // 부착 전 Load→Play(둘 다 흡수) 후 부착 시, 미디어 재적재 + 재생 의도(Play)까지 복원.
        var sut = new AttachableMediaPlaybackBackend();
        sut.Load(MediaPlaybackSnapshot.Empty with { Source = "intro.mp4" });
        sut.Play();

        var inner = new RecordingBackend();
        sut.Attach(inner);

        inner.LoadCount.Should().Be(1);
        inner.PlayCount.Should().Be(1, "부착 시 재생 의도 복원");
    }

    [Fact]
    public void Attach_AfterStop_DoesNotReplayPlay()
    {
        // 정지된 미디어는 재적재(처음 프레임)는 하되 자동 재생하지 않음(서비스 Stopped 상태와 일치).
        var sut = new AttachableMediaPlaybackBackend();
        sut.Load(MediaPlaybackSnapshot.Empty with { Source = "intro.mp4" });
        sut.Stop();

        var inner = new RecordingBackend();
        sut.Attach(inner);

        inner.LoadCount.Should().Be(1);
        inner.PlayCount.Should().Be(0, "정지 상태는 자동 재생하지 않음");
    }

    [Fact]
    public void ReAttach_AfterDetach_ReplaysToNewBackend()
    {
        // 출력 창 재오픈 시나리오: Attach→Detach→Attach(new) 면 새 백엔드에 재적재.
        var sut = new AttachableMediaPlaybackBackend();
        sut.Load(MediaPlaybackSnapshot.Empty with { Source = "intro.mp4" });
        sut.Attach(new RecordingBackend());
        sut.Detach();

        var second = new RecordingBackend();
        sut.Attach(second);

        second.LoadCount.Should().Be(1, "재부착 시 새 백엔드에 현재 미디어 재적재");
    }

    [Fact]
    public void Attach_WithNoPriorLoad_DoesNotCallLoad()
    {
        var sut = new AttachableMediaPlaybackBackend();
        var inner = new RecordingBackend();

        sut.Attach(inner);

        inner.LoadCount.Should().Be(0, "로드된 미디어가 없으면 재적재하지 않음");
    }

    [Fact]
    public void Attach_Null_Throws()
    {
        var sut = new AttachableMediaPlaybackBackend();

        var act = () => sut.Attach(null!);

        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Detach_WhenNotAttached_IsSafeNoOp()
    {
        var sut = new AttachableMediaPlaybackBackend();

        var act = () => sut.Detach();

        act.Should().NotThrow();
        sut.IsAttached.Should().BeFalse();
    }

    [Fact]
    public void Unload_ForwardsToInner_WhenAttached()
    {
        var inner = new RecordingBackend();
        var sut = new AttachableMediaPlaybackBackend();
        sut.Attach(inner);

        sut.Unload();

        inner.UnloadCount.Should().Be(1, "부착 상태에선 Unload 를 실제 백엔드로 위임");
    }

    [Fact]
    public void Unload_ClearsPendingMedia_SoReAttachDoesNotReplay()
    {
        // 미디어 항목 → 다른 종류 항목 전환 시나리오: 부착 전 로드 후 Unload 하면
        // 이후 출력 창이 열려 Attach 돼도 내려간 미디어를 재적재하지 않아야 한다(가사 화면 유지).
        var sut = new AttachableMediaPlaybackBackend();
        sut.Load(ReadyMedia("intro.mp4"));

        sut.Unload();

        var inner = new RecordingBackend();
        sut.Attach(inner);
        inner.LoadCount.Should().Be(0, "내려간 미디어는 재부착 시 재적재하지 않음");
    }

    [Fact]
    public void Unload_WhileAttached_PreventsReplayOnReAttach()
    {
        // 부착 상태에서 Unload → 출력 창을 닫았다(Detach) 다시 열어도(Attach) 미디어가 되살아나지 않아야 한다.
        // (Unload 가 _lastLoad 를 비웠으므로 — Stop/Detach 와 달리 재적재 대상이 없음.)
        var sut = new AttachableMediaPlaybackBackend();
        sut.Load(ReadyMedia("intro.mp4"));
        sut.Attach(new RecordingBackend());

        sut.Unload();
        sut.Detach();

        var reopened = new RecordingBackend();
        sut.Attach(reopened);
        reopened.LoadCount.Should().Be(0, "Unload 후엔 출력 창 재오픈(재부착) 시에도 재적재하지 않음");
    }

    [Fact]
    public void Unload_BeforeAttach_IsSafeNoOp()
    {
        var sut = new AttachableMediaPlaybackBackend();

        var act = () => sut.Unload();

        act.Should().NotThrow("부착 전 Unload 도 안전하게 흡수돼야 함");
        sut.IsAttached.Should().BeFalse();
    }

    // 실제 서비스(MediaPlaybackService.Load)가 브리지에 넘기는 스냅샷은 항상 State=Ready 다.
    // 테스트도 같은 형태로 만들어 실제 흐름과 일치시킨다.
    private static MediaPlaybackSnapshot ReadyMedia(string source)
        => MediaPlaybackSnapshot.Empty with { State = MediaPlaybackState.Ready, Source = source };

    private sealed class RecordingBackend : IMediaPlaybackBackend
    {
        public int LoadCount { get; private set; }
        public int PlayCount { get; private set; }
        public int StopCount { get; private set; }
        public int UnloadCount { get; private set; }
        public MediaPlaybackSnapshot? LastLoaded { get; private set; }

        public void Load(MediaPlaybackSnapshot snapshot)
        {
            LoadCount++;
            LastLoaded = snapshot;
        }

        public void Play() => PlayCount++;

        public void Pause()
        {
        }

        public void Stop() => StopCount++;

        public void Seek(TimeSpan position)
        {
        }

        public void ApplySettings(MediaPlaybackSnapshot snapshot)
        {
        }

        public void Unload() => UnloadCount++;
    }
}
