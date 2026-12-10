using System.Drawing;
using System.Linq;
using Axicultus.Module;
using Xunit;

namespace Axicultus.Tests;

// a069: the webcam's format, the device a capture number means, and the picture's place on the output.
public class CaptureDevicesTests
{
    private static CaptureFormat F(int width, int height, long min = 0, long max = 0) => new(width, height, min, max);

    [Fact]
    public void PickFormatTakesTheLargestFastSixteenNineUpTo1080()
    {
        var formats = new[] { F(640, 480, 333_333), F(1920, 1080, 666_667), F(1280, 720, 333_333), F(3840, 2160, 333_333), F(960, 540, 333_333) };
        Assert.Equal(2, CaptureDevices.PickFormat(formats));
    }

    [Fact]
    public void PickFormatFallsBackToTheLargestFastThenTheLargest()
    {
        Assert.Equal(2, CaptureDevices.PickFormat([F(640, 480, 333_333), F(1440, 1080, 666_667), F(800, 600, 400_000)]));
        Assert.Equal(1, CaptureDevices.PickFormat([F(640, 480, 666_667), F(1024, 768, 666_667)]));
    }

    [Fact]
    public void PickFormatKeepsTheDriversOrderOnTiesBeyondAThousandFormats()
    {
        var formats = Enumerable.Repeat(F(640, 480), 1100).Append(F(1440, 1080)).Append(F(1440, 1080)).ToArray();
        Assert.Equal(1100, CaptureDevices.PickFormat(formats));
        Assert.Equal(-1, CaptureDevices.PickFormat([F(0, 2000), F(640, 0)]));
        Assert.Equal(-1, CaptureDevices.PickFormat([]));
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(333_333, 666_667, 333_333)]
    [InlineData(416_667, 1_000_000, 416_667)]
    [InlineData(100_000, 200_000, 200_000)]
    [InlineData(0, 666_667, 333_333)]
    [InlineData(500_000, 0, 500_000)]
    public void FrameIntervalAsksThirtyFramesWithinTheFormatsRange(long min, long max, long expected) =>
        Assert.Equal(expected, CaptureDevices.FrameInterval(F(1280, 720, min, max)));

    private static readonly CaptureDevice A = new("Cam A", @"\\?\usb#a"), B = new("Cam B", @"\\?\usb#b"), C = new("Cam C", @"\\?\usb#c");

    [Fact]
    public void FindIsByPathOnlyNeverAnotherDevice()
    {
        Assert.Equal(B, CaptureDevices.Find([A, B], @"\\?\USB#B"));
        Assert.Null(CaptureDevices.Find([A, B], @"\\?\usb#x"));
        Assert.Null(CaptureDevices.Find([A, B], ""));
        Assert.Null(CaptureDevices.Find([A, B], null));
    }

    [Fact]
    public void ABoundNumberKeepsItsDeviceOrNoneAndTheOthersTakeTheFreeOnes()
    {
        var slots = CaptureDevices.SlotDevices([A, B, C], ["", @"\\?\usb#b", @"\\?\usb#gone", "", ""]);
        Assert.Equal(new CaptureDevice?[] { A, B, null, C, null }, slots);
        // A device unplugged and the others moved up: the bound number still means its own device.
        Assert.Equal(new CaptureDevice?[] { null, C, null, null, null }, CaptureDevices.SlotDevices([C], [@"\\?\usb#a", @"\\?\usb#c", "", "", ""]));
    }

    [Fact]
    public void FitVideoKeepsTheCamerasAspectOnTheOutput()
    {
        var output = new Rectangle(0, 0, 1920, 1080);
        // 4:3 webcam: pillarboxed, centred.
        Assert.Equal(new Rectangle(240, 0, 1440, 1080), DShowLib.FitVideo(output, 640, 480, 0, 0, forceWide: false, VAlign.Centre));
        // 16:9 webcam: the whole output.
        Assert.Equal(output, DShowLib.FitVideo(output, 1280, 720, 0, 0, forceWide: false, VAlign.Centre));
        // 16:9 on a 4:3 output: letterboxed, centred down.
        Assert.Equal(new Rectangle(0, 120, 1280, 720), DShowLib.FitVideo(new Rectangle(0, 0, 1280, 960), 1280, 720, 0, 0, forceWide: false, VAlign.Centre));
    }

    [Fact]
    public void TheCaptionTabsCameraStatusFollowsTheSameTextAgainAfterTheCameraWasLetGo()
    {
        var owner = new object();
        try
        {
            CaptureDevices.Report("Camera: test", lost: false);
            Assert.True(CaptureDevices.Ownership.TryAcquire(owner));
            CaptureDevices.Ownership.Release(owner); // (the status goes back to idle)
            Assert.NotEqual("Camera: test", CaptureDevices.Ownership.Status);
            CaptureDevices.Report("Camera: test", lost: false);
            Assert.Equal("Camera: test", CaptureDevices.Ownership.Status);
        }
        finally
        {
            CaptureDevices.Ownership.Release(owner);
            CaptureDevices.Report("", lost: false);
        }
    }

    [Fact]
    public void TheListsCopyOnCtrlCAloneSoCtrlShiftCIsOnlyTheLiveCamera()
    {
        Assert.True(FrmMain.IsCopyKey(new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.C)));
        Assert.False(FrmMain.IsCopyKey(new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Shift | System.Windows.Forms.Keys.C)));
        Assert.False(FrmMain.IsCopyKey(new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Alt | System.Windows.Forms.Keys.C)));
        Assert.False(FrmMain.IsCopyKey(new System.Windows.Forms.KeyEventArgs(System.Windows.Forms.Keys.C)));
    }
}
