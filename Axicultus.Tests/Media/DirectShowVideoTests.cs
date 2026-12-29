using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Axicultus.Wpf.Media;
using Xunit;

namespace Axicultus.Wpf.Tests.Media;

public class DirectShowVideoTests
{
    [Theory]
    [InlineData(true, System.Windows.Media.Stretch.Uniform)]
    [InlineData(false, System.Windows.Media.Stretch.Fill)]
    public void StandaloneVideoFillsBothRenderersWhileBackgroundVideoKeepsItsStretch(bool wide, System.Windows.Media.Stretch embedded)
        => StaHelper.RunOnSta(() =>
        {
            var element = new MediaElement();
            var image = new Image();
            var backend = new WpfMediaElementPlaybackBackend(element, image);
            var clip = MediaPlaybackSnapshot.Empty with { IsWidescreen = wide };

            backend.ApplySettings(clip with { PlayerDisplay = Axicultus.Wpf.Shell.OutputDisplay.PrimaryFallback });
            Assert.Equal(System.Windows.Media.Stretch.UniformToFill, element.Stretch);
            Assert.Equal(element.Stretch, image.Stretch);

            backend.ApplySettings(clip);
            Assert.Equal(embedded, element.Stretch);
            Assert.Equal(embedded, image.Stretch);
        });

    [Fact]
    public void ALiveCameraKeepsItsAspectEvenWhenNotWidescreen() => StaHelper.RunOnSta(() =>
    {
        var image = new Image();
        var backend = new WpfMediaElementPlaybackBackend(new MediaElement(), image);
        backend.ApplySettings(MediaPlaybackSnapshot.Empty with { SourceKind = MediaSourceKind.CaptureDevice, IsWidescreen = false });
        Assert.Equal(System.Windows.Media.Stretch.Uniform, image.Stretch); // (a069: black bars, not a stretched 4:3 webcam)
    });

    // a140: the status line gets this text a moment after the send's own.
    [Fact]
    public void ACameraThatIsNotConnected_IsNamedInItsStatus() => StaHelper.RunOnSta(() =>
    {
        string? said = null;
        using var video = new DirectShowVideo(new Image(), 99) { SignalChanged = text => said = text };
        video.Play();
        var waited = Stopwatch.StartNew();
        while (string.IsNullOrEmpty(said) && waited.Elapsed < TimeSpan.FromSeconds(10))
        {
            Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
            Thread.Sleep(20);
        }
        Assert.Contains(Axicultus.Wpf.Localization.UiText.Get("MainWindow", "LiveCamera") + " 99", said, StringComparison.Ordinal);
        Assert.True(video.CameraStatus.IsProblem);
        Assert.False(new CameraStatus("CameraConnected").IsProblem); // (a camera that came back is no problem any more)
        Assert.False(new CameraStatus().IsProblem);
    });

    // Without it "disconnected" stays over a good picture.
    [Fact]
    public void ACameraThatCameBack_IsConnected() => StaHelper.RunOnSta(() =>
    {
        int tries = 0;
        using var video = new DirectShowVideo(new Image(), 1, connect: () => Interlocked.Increment(ref tries) == 1
            ? throw new InvalidOperationException("gone") : (DirectShowLib.IFilterGraph2)new DirectShowLib.FilterGraph());
        Assert.True(SpinWait.SpinUntil(() => video.CameraStatus.IsProblem, TimeSpan.FromSeconds(5)));
        Assert.True(SpinWait.SpinUntil(() => video.CameraStatus == new CameraStatus("CameraConnected"), TimeSpan.FromSeconds(5)), video.CameraStatus.ToString());
        Assert.Equal(2, tries);
    });

    // a140: one law for both players: the quieter side has (100 - |balance|) % of the level.
    [Theory]
    [InlineData(-100, 0)]
    [InlineData(-50, 0.5)]
    [InlineData(-10, 0.9)]
    [InlineData(-5, 0.95)]
    [InlineData(0, 1)]
    [InlineData(10, 0.9)]
    [InlineData(50, 0.5)]
    [InlineData(100, 0)]
    public void TheBalance_ReachesBothPlayers_WithTheSameLawAndSide(int balance, double quieter) => StaHelper.RunOnSta(() =>
    {
        var clip = MediaPlaybackSnapshot.Empty with { Balance = balance, Volume = 80 };
        var element = new MediaElement();
        new WpfMediaElementPlaybackBackend(element).ApplySettings(clip);
        Assert.Equal(balance / 100d, element.Balance);

        var graph = new GraphAudio();
        DirectShowVideo.ApplyAudio(graph, clip);
        Assert.Equal(Math.Sign(balance), Math.Sign(graph.Balance)); // (minus: the right side is cut)
        Assert.Equal(quieter, Math.Pow(10, -Math.Abs(graph.Balance) / 2000d), 0.001);
        Assert.InRange(graph.Balance, -10000, 10000);
    });

    private sealed class GraphAudio : DirectShowLib.IBasicAudio
    {
        internal int Balance;
        public int put_Volume(int volume) => 0;
        public int get_Volume(out int volume) { volume = 0; return 0; }
        public int put_Balance(int balance) { Balance = balance; return 0; }
        public int get_Balance(out int balance) { balance = Balance; return 0; }
    }

    [Fact]
    public void CamerasOfOneName_AreToldApartByTheirNumbers()
    {
        string?[] names = ["USB Video", "Door", "USB Video", null, null];
        Assert.Equal(["USB Video (1)", "Door", "USB Video (3)", "", ""], names.Select((_, i) => DeviceCheckBackend.CameraName(names, i)));
    }

    // A device that came while a failing read was under way is read too.
    [Fact]
    public async System.Threading.Tasks.Task AFailedReadOfTheCameras_DoesNotLoseTheChangeThatCameDuringIt()
    {
        using var release = new ManualResetEventSlim();
        using var reading = new ManualResetEventSlim();
        int reads = 0;
        InputDevice[]? shown = null;
        var list = new CameraList(() =>
        {
            if (Interlocked.Increment(ref reads) > 1) return [new("usb-1", "Door", 1)];
            reading.Set();
            release.Wait();
            throw new InvalidOperationException("the device went away");
        }, devices => shown = devices);
        var first = list.ReadAsync();
        reading.Wait();
        await list.ReadAsync();
        release.Set();
        await first;
        Assert.Equal((2, "Door"), (reads, shown?.Single().Name));
        await list.ReadAsync();
        Assert.Equal(3, reads);
    }

    [Fact]
    public void LocalFileFallbackPresentsVideoFramesAndEndsOnTheGraphClock() => StaHelper.RunOnSta(() =>
    {
        var element = new MediaElement { LoadedBehavior = MediaState.Manual };
        var image = new Image();
        var backend = new WpfMediaElementPlaybackBackend(element, image);
        var clip = MediaPlaybackSnapshot.Empty with { State = MediaPlaybackState.Playing, IsMuted = true,
            Source = Path.Combine(AppContext.BaseDirectory, "Media", "color-bars.avi") };
        try
        {
            backend.Load(clip);
            Assert.False(backend.TryFileFallback(clip with { Source = "previous.avi" }, TimeSpan.Zero, out _));
            Assert.True(backend.TryFileFallback(clip, TimeSpan.Zero, out string? error), error);
            backend.SetSeen(false);
            backend.SetSeen(true);
            Assert.Null(element.Source); // (a128: the element does not take the file back)
            var graph = Assert.IsType<DirectShowVideo>(backend.FileGraph);
            var elapsed = Stopwatch.StartNew();
            var clock = graph.ReadClock();
            while (!clock.Ended && elapsed.Elapsed < TimeSpan.FromSeconds(6))
            {
                Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(() => { }));
                Thread.Sleep(20);
                clock = graph.ReadClock();
            }
            Assert.True(clock.Ended);
            Assert.InRange(clock.Duration.TotalSeconds, 0.9, 1.1);
            var bitmap = Assert.IsType<WriteableBitmap>(image.Source);
            Assert.Equal(16, bitmap.PixelWidth);
            int stride = bitmap.PixelWidth * 3;
            byte[] pixels = new byte[stride * bitmap.PixelHeight];
            bitmap.CopyPixels(pixels, stride, 0);
            Assert.True(pixels.Max() - pixels.Min() > 80);
        }
        finally { backend.Unload(); }
        Assert.Null(image.Source);
    });
}
