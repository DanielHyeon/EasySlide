using System;
using System.Collections.Generic;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using DataBinding = System.Windows.Data.Binding;
using Axicultus.Wpf.Media;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Media;

public class MediaPlaybackViewModelTests
{
    [Fact]
    public void Load_UpdatesDisplayPropertiesAndCommandState()
    {
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service);

        sut.Load(new MediaPlaybackRequest("intro.mp4", MediaSourceKind.File, TimeSpan.FromSeconds(125), "Video"));

        sut.Source.Should().Be("intro.mp4");
        sut.MediaType.Should().Be("Video");
        sut.DurationText.Should().Be("02:05");
        sut.StatusText.Should().Be(Axicultus.Wpf.Localization.UiText.Get("MediaPlaybackViewModel", "Ready"));
        sut.PlayPauseCommand.CanExecute(null).Should().BeTrue();
        sut.StopCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public void PlayPauseCommand_TogglesBetweenPlayingAndPaused()
    {
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service);
        sut.Load(DefaultRequest());

        sut.PlayPauseCommand.Execute(null);
        sut.State.Should().Be(MediaPlaybackState.Playing);
        sut.PlayPauseLabel.Should().Be("Pause");

        sut.PlayPauseCommand.Execute(null);
        sut.State.Should().Be(MediaPlaybackState.Paused);
        sut.PlayPauseLabel.Should().Be("Play");
    }

    [Fact]
    public void FastForwardAndReverseCommands_SeekByConfiguredIncrement()
    {
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service);
        sut.Load(DefaultRequest(duration: TimeSpan.FromSeconds(20)));

        sut.FastForwardCommand.Execute(null);
        sut.Position.Should().Be(TimeSpan.FromSeconds(5));
        sut.FastReverseCommand.Execute(null);
        sut.Position.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void ToggleCommands_UpdateMuteAndRepeat()
    {
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service);
        sut.Load(DefaultRequest());

        sut.ToggleMuteCommand.Execute(null);
        sut.ToggleRepeatCommand.Execute(null);

        sut.IsMuted.Should().BeTrue();
        sut.IsRepeatEnabled.Should().BeTrue();
    }

    [Fact]
    public void PlayPauseSymbol_TogglesWithPlaybackState()
    {
        // 재생/일시정지 버튼의 Fluent 아이콘이 상태에 따라 바뀐다(재생 중=일시정지 아이콘, 아니면 재생 아이콘).
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service);
        sut.PlayPauseSymbol.Should().Be(Axicultus.Wpf.Theme.EsIcons.MediaPlay, "미디어 없을 땐 재생 아이콘");

        sut.Load(DefaultRequest());
        sut.PlayPauseCommand.Execute(null); // 재생 시작.
        sut.PlayPauseSymbol.Should().Be(Axicultus.Wpf.Theme.EsIcons.MediaPause, "재생 중엔 일시정지 아이콘");

        sut.PlayPauseCommand.Execute(null); // 일시정지.
        sut.PlayPauseSymbol.Should().Be(Axicultus.Wpf.Theme.EsIcons.MediaPlay, "일시정지 상태엔 재생 아이콘");
    }

    [Fact]
    public void MuteSymbol_TogglesWithMuteState()
    {
        // 음소거 토글 아이콘이 상태를 정직하게 보여준다(음소거=×스피커, 아니면 소리나는 스피커).
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service);
        sut.MuteSymbol.Should().Be(Axicultus.Wpf.Theme.EsIcons.MediaUnmute, "기본은 소리 켜짐 아이콘");

        sut.Load(DefaultRequest());
        sut.ToggleMuteCommand.Execute(null); // 음소거 켜기.
        sut.IsMuted.Should().BeTrue();
        sut.MuteSymbol.Should().Be(Axicultus.Wpf.Theme.EsIcons.MediaMute, "음소거면 ×스피커 아이콘");

        sut.ToggleMuteCommand.Execute(null); // 음소거 끄기.
        sut.MuteSymbol.Should().Be(Axicultus.Wpf.Theme.EsIcons.MediaUnmute, "음소거 해제면 소리나는 스피커 아이콘");
    }

    [Fact]
    public void RestartCommand_SeeksToStartAndPlays()
    {
        // 레거시 미디어 Enter 키 = 처음부터 다시 재생: 위치를 0으로 되감고 재생 상태가 된다.
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service);
        sut.Load(DefaultRequest(duration: TimeSpan.FromSeconds(20)));
        sut.FastForwardCommand.Execute(null); // 위치 5초로 이동.
        sut.Position.Should().Be(TimeSpan.FromSeconds(5));

        sut.RestartCommand.Execute(null);

        sut.Position.Should().Be(TimeSpan.Zero, "처음으로 되감음");
        sut.State.Should().Be(MediaPlaybackState.Playing, "되감고 바로 재생");
    }

    [Fact]
    public void RestartCommand_DisabledWhenNoMedia()
    {
        // 미디어가 없으면(Empty) 다시재생도 비활성 — 다른 재생 컨트롤과 동일 게이팅.
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service);

        sut.RestartCommand.CanExecute(null).Should().BeFalse("미디어가 없으면 다시재생 비활성");
    }

    [Fact]
    public void Unload_ResetsStateToEmptyAndDisablesControls()
    {
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service);
        sut.Load(DefaultRequest());
        sut.PlayPauseCommand.Execute(null);

        sut.Unload();

        sut.State.Should().Be(MediaPlaybackState.Empty);
        sut.Source.Should().BeEmpty();
        // 미디어 키 4종(Space·Esc/S·Enter·M)이 모두 비활성이어야 "미디어 없으면 Space=다음 항목" 넘김 보장이 성립한다.
        sut.PlayPauseCommand.CanExecute(null).Should().BeFalse("미디어를 내리면 재생 컨트롤이 비활성");
        sut.StopCommand.CanExecute(null).Should().BeFalse();
        sut.RestartCommand.CanExecute(null).Should().BeFalse();
        sut.ToggleMuteCommand.CanExecute(null).Should().BeFalse();
    }

    // a140: the media page's bar.
    [Fact]
    public void ThePagesBar_FollowsThePlayer()
    {
        var (service, sut, _) = Playing(TimeSpan.FromMinutes(4));
        (sut.PagePositionSeconds, sut.PageDurationSeconds, sut.CanSeekPage).Should().Be((0d, 240d, true));
        service.ReportFilePosition(Clip, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(4));
        sut.PagePositionSeconds.Should().Be(60);
    }

    [Theory]
    [InlineData(false, 120, 120)]
    [InlineData(true, 21, 21)] // (put back by the bar: it is where the player is)
    public void DraggingThePagesBar_SeeksOnceAtItsRelease_AndThePlayerDoesNotPullItBack(bool canceled, double seconds, double shown) => StaHelper.RunOnSta(() =>
    {
        var (service, sut, backend) = Playing(TimeSpan.FromMinutes(4));
        var bar = Bar(sut);
        sut.BeginPageDrag();
        bar.SetCurrentValue(RangeBase.ValueProperty, 60d);
        service.ReportFilePosition(Clip, TimeSpan.FromSeconds(20), TimeSpan.FromMinutes(4));
        bar.Value.Should().Be(60, "the operator holds it");
        bar.SetCurrentValue(RangeBase.ValueProperty, 120d);
        service.ReportFilePosition(Clip, TimeSpan.FromSeconds(21), TimeSpan.FromMinutes(4));
        backend.Seeks.Should().BeEmpty();

        sut.EndPageDrag(canceled);

        backend.Seeks.Should().Equal(canceled ? [] : [TimeSpan.FromSeconds(seconds)]);
        bar.Value.Should().Be(shown);
        sut.State.Should().Be(MediaPlaybackState.Playing);
        service.ReportFilePosition(Clip, TimeSpan.FromSeconds(122), TimeSpan.FromMinutes(4));
        bar.Value.Should().Be(122, "it follows again");
    });

    // (a live video would jump back by the time the button was held)
    [Fact]
    public void APressOnTheBarsThumb_WithoutMovingIt_DoesNotSeek() => StaHelper.RunOnSta(() =>
    {
        var (service, sut, backend) = Playing(TimeSpan.FromMinutes(4));
        var bar = Bar(sut);
        service.ReportFilePosition(Clip, TimeSpan.FromSeconds(60), TimeSpan.FromMinutes(4));
        sut.BeginPageDrag();
        service.ReportFilePosition(Clip, TimeSpan.FromSeconds(65), TimeSpan.FromMinutes(4));

        sut.EndPageDrag(canceled: false);

        backend.Seeks.Should().BeEmpty();
        bar.Value.Should().Be(65);
    });

    [Fact]
    public void AClickOnThePagesBar_WhilePaused_MovesAndStaysPaused() => StaHelper.RunOnSta(() =>
    {
        var (_, sut, backend) = Playing(TimeSpan.FromMinutes(4));
        sut.PlayPauseCommand.Execute(null);

        Bar(sut).SetCurrentValue(RangeBase.ValueProperty, 180d);

        backend.Seeks.Should().Equal(TimeSpan.FromMinutes(3));
        (sut.State, sut.PagePositionText).Should().Be((MediaPlaybackState.Paused, "03:00"));
    });

    [Fact]
    public void ADragThatOutlivesItsClip_DoesNotMoveTheNextOne()
    {
        var (_, sut, backend) = Playing(TimeSpan.FromMinutes(4));
        sut.BeginPageDrag();
        sut.PagePositionSeconds = 100;
        sut.Load(new("next.mp4", MediaSourceKind.File, TimeSpan.FromMinutes(3), "Video"));
        sut.EndPageDrag(canceled: false);
        backend.Seeks.Should().BeEmpty();
        sut.PagePositionSeconds.Should().Be(0);
    }

    [Fact]
    public void ThePagesBar_IsOff_WithoutALength_AndWhileAClipWaits_AndNeverMovesTheClipByItself() => StaHelper.RunOnSta(() =>
    {
        var backend = new SeekBackend();
        var service = new MediaPlaybackService(backend);
        var sut = new MediaPlaybackViewModel(service);
        var bar = Bar(sut);
        sut.CanSeekPage.Should().BeFalse("nothing is loaded");
        sut.LoadLiveCamera("1");
        sut.PlayPauseCommand.Execute(null);
        sut.CanSeekPage.Should().BeFalse("a camera has no length");
        sut.Load(new(Clip, MediaSourceKind.File, TimeSpan.Zero, "Video"));
        sut.CanSeekPage.Should().BeFalse("its length is not read yet");
        service.ReportFilePosition(Clip, TimeSpan.FromSeconds(50), TimeSpan.FromMinutes(1));
        (sut.CanSeekPage, bar.Value).Should().Be((true, 50d));
        service.ReportFilePosition(Clip, TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(30));
        bar.Value.Should().Be(20);

        sut.Waiting = DefaultRequest();
        (sut.CanSeekPage, sut.FastForwardCommand.CanExecute(null), bar.Value).Should().Be((false, false, 0d));
        sut.PagePositionSeconds = 10;
        sut.Waiting = null;
        (sut.CanSeekPage, bar.Value).Should().Be((true, 20d));

        bar.IsEnabled.Should().BeTrue();
        service.ReportFileFailure(Clip, new InvalidOperationException("broken"));
        (sut.CanSeekPage, bar.IsEnabled).Should().Be((false, false));
        backend.Seeks.Should().BeEmpty();
    });

    // Read off the UI thread; an answer for a clip that waits no more is dropped, and rows that are stepped through are not opened.
    [Fact]
    public void TheWaitingClipsLength_LandsOnItsOwnPageOnly() => StaHelper.RunOnSta(() =>
    {
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var slow = new System.Threading.ManualResetEventSlim();
        var (read, answered, onUi) = (new System.Collections.Concurrent.ConcurrentQueue<string>(), 0, false);
        int ui = Environment.CurrentManagedThreadId;
        var sut = new MediaPlaybackViewModel(new MediaPlaybackService())
        {
            ReadLength = file =>
            {
                read.Enqueue(file);
                onUi |= Environment.CurrentManagedThreadId == ui;
                if (file == "slow.mp4") slow.Wait(5000);
                System.Threading.Interlocked.Increment(ref answered);
                return TimeSpan.FromSeconds(file == "slow.mp4" ? 99 : 3725);
            }
        };
        string shown = sut.PageDurationText; // (the page reads it only when it is told)
        sut.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(sut.PageDurationText)) shown = sut.PageDurationText; };
        void Wait(string source) => sut.Waiting = DefaultRequest() with { Source = source };
        void Pump(Func<bool> done)
        {
            for (var end = DateTime.UtcNow.AddSeconds(10); !done() && DateTime.UtcNow < end; System.Threading.Thread.Sleep(5))
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            done().Should().BeTrue();
        }

        Wait("passed.mp4");
        var soon = DateTime.UtcNow.AddMilliseconds(30);
        Pump(() => DateTime.UtcNow > soon);
        Wait("slow.mp4");
        sut.PageDurationText.Should().Be("00:00");
        Pump(() => !read.IsEmpty);
        Wait("long.mp4");
        sut.PageDurationText.Should().Be("00:00");
        Pump(() => shown == "1:02:05");
        slow.Set();
        Pump(() => answered == 2);
        var later = DateTime.UtcNow.AddMilliseconds(100);
        Pump(() => DateTime.UtcNow > later);

        sut.PageDurationText.Should().Be("1:02:05", "the late answer is of another file");
        read.Should().Equal("slow.mp4", "long.mp4");
        onUi.Should().BeFalse();
        Wait("next.mp4");
        shown.Should().Be("00:00", "its own length is not read yet");
        sut.Waiting = null;
        sut.PageDurationText.Should().Be("00:00", "the loaded clip's");
    });

    // A dead network share: four reads that hang, no more. The row chosen then gets its length when one of them ends.
    [Fact]
    public void ReadsThatHang_AreFourAtMost_AndTheChosenRowIsReadAfterThem() => StaHelper.RunOnSta(() =>
    {
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        using var dead = new System.Threading.SemaphoreSlim(0);
        var read = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var sut = new MediaPlaybackViewModel(new MediaPlaybackService())
        {
            ReadLength = file =>
            {
                read.Enqueue(file);
                if (file.StartsWith("dead", StringComparison.Ordinal)) dead.Wait(20000);
                return file.StartsWith("dead", StringComparison.Ordinal) ? TimeSpan.Zero : TimeSpan.FromSeconds(200);
            }
        };
        void Choose(string source) => sut.Waiting = DefaultRequest() with { Source = source };
        bool Pump(Func<bool> done, int milliseconds = 10000)
        {
            for (var end = DateTime.UtcNow.AddMilliseconds(milliseconds); !done() && DateTime.UtcNow < end; System.Threading.Thread.Sleep(5))
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            return done();
        }
        try
        {
            for (int n = 1; n <= 4; n++)
            {
                Choose($"dead{n}.mp4");
                Pump(() => read.Count == n).Should().BeTrue();
            }
            Choose("dead1.mp4"); // (still read: not a second time)
            Pump(() => false, 400);
            Choose("good.mp4");
            Pump(() => read.Count > 4, 600).Should().BeFalse();
            sut.PageDurationText.Should().Be("00:00");

            dead.Release();
            Pump(() => sut.PageDurationText == "03:20").Should().BeTrue("it is still the chosen row");
            read.Should().Equal("dead1.mp4", "dead2.mp4", "dead3.mp4", "dead4.mp4", "good.mp4");
        }
        finally { dead.Release(10); }
    });

    // The length that was read stays until the player tells its own: it went to 00:00 and back at the play.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheWaitingClipPlayed_KeepsItsLength(bool restart) => StaHelper.RunOnSta(() =>
    {
        System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service) { ReadLength = _ => TimeSpan.FromSeconds(200) };
        sut.Load(new("live.mp4", MediaSourceKind.File, TimeSpan.FromSeconds(9), "Video"));
        sut.Waiting = new(Clip, MediaSourceKind.File, TimeSpan.Zero, "Video");
        for (var end = DateTime.UtcNow.AddSeconds(10); sut.PageDurationText != "03:20" && DateTime.UtcNow < end; System.Threading.Thread.Sleep(5))
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
        var shown = new List<string>();
        sut.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(sut.PageDurationText)) shown.Add(sut.PageDurationText); };

        (restart ? sut.PageRestartCommand : sut.PagePlayCommand).Execute(null);

        sut.State.Should().Be(MediaPlaybackState.Playing);
        sut.PageDurationText.Should().Be("03:20");
        shown.Should().NotContain("00:00");
        service.ReportFilePosition(Clip, TimeSpan.Zero, TimeSpan.FromSeconds(201));
        sut.PageDurationText.Should().Be("03:21", "the player's own");
        sut.Load(new("next.mp4", MediaSourceKind.File, TimeSpan.Zero, "Video"));
        sut.PageDurationText.Should().Be("00:00", "another clip");
    });

    // A slider with no range draws its thumb at the right end: at 00:00 the clip looked as if it had ended.
    [Fact]
    public void ThePagesBar_StandsAtItsStart_WhileItHasNoLength() => StaHelper.RunOnSta(() =>
    {
        var service = new MediaPlaybackService();
        var sut = new MediaPlaybackViewModel(service);
        var bar = Bar(sut);
        void AtStart(string when) => (bar.Value, bar.Maximum > bar.Minimum).Should().Be((0d, true), when);
        AtStart("nothing is loaded");
        sut.LoadLiveCamera("1");
        AtStart("a camera");
        sut.Load(DefaultRequest() with { Duration = TimeSpan.FromSeconds(40) });
        sut.PagePositionSeconds = 20;
        bar.Maximum.Should().Be(40);
        sut.Waiting = DefaultRequest() with { Source = "other.mp4" };
        AtStart("a clip waits");
        sut.Waiting = null;
        (bar.Value, bar.Maximum).Should().Be((20d, 40d));
    });

    [Fact]
    public void ACamera_IsNotWound()
    {
        var sut = new MediaPlaybackViewModel(new MediaPlaybackService());
        sut.LoadLiveCamera("1");
        sut.PlayPauseCommand.Execute(null);
        (sut.FastForwardCommand.CanExecute(null), sut.FastReverseCommand.CanExecute(null)).Should().Be((false, false), "it has no place to go to");
        sut.PageStopCommand.CanExecute(null).Should().BeTrue();
        sut.Load(DefaultRequest());
        (sut.FastForwardCommand.CanExecute(null), sut.FastReverseCommand.CanExecute(null)).Should().Be((true, true));
    }

    private static readonly string Clip = System.IO.Path.GetFullPath("intro.mp4");

    private static (MediaPlaybackService, MediaPlaybackViewModel, SeekBackend) Playing(TimeSpan duration)
    {
        var backend = new SeekBackend();
        var service = new MediaPlaybackService(backend);
        var sut = new MediaPlaybackViewModel(service);
        sut.Load(new(Clip, MediaSourceKind.File, duration, "Video"));
        sut.PlayPauseCommand.Execute(null);
        return (service, sut, backend);
    }

    // The bar as the page binds it.
    private static Slider Bar(MediaPlaybackViewModel media)
    {
        var bar = new Slider { DataContext = media };
        bar.SetBinding(RangeBase.MaximumProperty, new DataBinding(nameof(media.PageDurationSeconds)) { Mode = BindingMode.OneWay });
        bar.SetBinding(System.Windows.UIElement.IsEnabledProperty, new DataBinding(nameof(media.CanSeekPage)));
        bar.SetBinding(RangeBase.ValueProperty, new DataBinding(nameof(media.PagePositionSeconds)));
        return bar;
    }

    private sealed class SeekBackend : IMediaPlaybackBackend
    {
        public List<TimeSpan> Seeks { get; } = [];
        public void Load(MediaPlaybackSnapshot snapshot) { }
        public void Play() { }
        public void Pause() { }
        public void Stop() { }
        public void Seek(TimeSpan position) => Seeks.Add(position);
        public void ApplySettings(MediaPlaybackSnapshot snapshot) { }
        public void Unload() { }
    }

    private static MediaPlaybackRequest DefaultRequest(TimeSpan? duration = null)
        => new("intro.mp4", MediaSourceKind.File, duration ?? TimeSpan.FromMinutes(3), "Video");
}
