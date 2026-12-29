#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Axicultus.Module;
using Xunit;
using Xunit.Abstractions;

namespace Axicultus.Tests;

// a140: the media page and strip of the main window.
[Collection("Global presentation hooks")]
public class MediaPageTests(ITestOutputHelper output)
{
    private const BindingFlags Part = BindingFlags.Instance | BindingFlags.NonPublic;

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern nint GetFocus();

    // A slider of 0-100 on a window off the screens, pressed by the messages a mouse sends. Its thumb goes from Half to Width - Half.
    private static void WithSlider(double value, Action<MediaSlider, Action<int, int>, List<string>, int> exercise) => MonitorPresentationTests.RunOnSta(() =>
    {
        using var host = new Form { StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None };
        var slider = new MediaSlider { Maximum = 100, Value = value };
        int thumb = slider.LogicalToDeviceUnits(12);
        slider.Size = new Size(200 + thumb, 24);
        var other = new TextBox { Top = 60 };
        host.Controls.AddRange([slider, other]);
        host.Show();
        other.Focus();
        nint focus = GetFocus();
        var told = new List<string>();
        slider.Dragged += to => told.Add($"drag {to:0}");
        slider.Released += to => told.Add($"release {to:0}");
        exercise(slider, (message, at) => SendMessage(slider.Handle, message, message == Up ? 0 : 1, thumb / 2 + at * 2 | 12 << 16), told, thumb);
        Assert.Equal(focus, GetFocus()); // (the keyboard stays where it was)
    });

    private const int Move = 0x200, Down = 0x201, Up = 0x202;

    [Fact]
    public void ADragFollowsTheHandAndAsksOnceAtItsEnd() => WithSlider(20, (slider, send, told, _) =>
    {
        send(Down, 20);
        send(Move, 40);
        slider.Value = 21; // (the clip goes on playing: the thumb stays under the hand)
        Assert.Equal(40, slider.Value);
        send(Move, 60);
        send(Up, 60);
        Assert.Equal(["drag 40", "drag 60", "release 60"], told);
        slider.Value = 61;
        Assert.Equal(61, slider.Value);
        send(Move, 80);
        Assert.Equal(3, told.Count);
    });

    [Fact]
    public void APressOnTheThumbWithoutAMoveAsksNothing() => WithSlider(20, (slider, send, told, _) =>
    {
        send(Down, 22); // (on the thumb, beside its middle)
        send(Move, 22);
        send(Up, 22);
        Assert.Empty(told);
        Assert.Equal(20, slider.Value);
    });

    [Fact]
    public void APressOnTheTrackGoesThere() => WithSlider(20, (slider, send, told, _) =>
    {
        send(Down, 75);
        send(Up, 75);
        Assert.Equal(["drag 75", "release 75"], told);
    });

    [Fact]
    public void ADragThatIsCancelledOrOnASliderThatIsOffAsksNothing() => WithSlider(20, (slider, send, told, _) =>
    {
        send(Down, 20);
        send(Move, 50);
        slider.CancelDrag(); // (another clip)
        slider.Value = 0;
        send(Up, 50);
        Assert.Equal(["drag 50"], told);
        Assert.Equal(0, slider.Value);
        send(Down, 50);
        slider.Capture = false; // (another window takes the mouse)
        send(Up, 50);
        Assert.DoesNotContain("release 50", told);
        told.Clear();
        slider.Maximum = 0; // (no length known)
        send(Down, 50);
        send(Up, 50);
        Assert.Empty(told);
    });

    // ---- which clip the page is of ----

    private (string File, FrmLaunchMediaPlayer? Player, bool Live, bool Waits) ClipOfPage(FrmMain form)
    {
        object clip = typeof(FrmMain).GetMethod("ClipOfPage", Part)!.Invoke(form, null)!;
        object? Of(string name) => clip.GetType().GetProperty(name)!.GetValue(clip);
        return ((string)Of("File")!, (FrmLaunchMediaPlayer?)Of("Player"), (bool)Of("Live")!, (bool)Of("Waits")!);
    }

    private static void Set(object of, string field, object? value) => of.GetType().GetField(field, Part)!.SetValue(of, value);

    [Fact]
    public void ThePageIsThePlayingClipsElseTheChosenRows() => MediaClipTests.WithPlayer((player, file) =>
    {
        var form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));
        GC.SuppressFinalize(form);
        var show = (FrmLaunchShow)RuntimeHelpers.GetUninitializedObject(typeof(FrmLaunchShow));
        GC.SuppressFinalize(show);
        Set(form, "_mediaPlayerWindow", player);
        Set(form, "LiveShow", show);
        var row = Gf.PreviewItem;
        var kept = (row.Type, row.ItemID, Gf.LiveItem.Type, Gf.LiveItem.ItemID, Gf.LiveItem.Format, Gf.Show.Running, Gf.Show.MediaLocation);
        string liveFile = file + ".live.wav";
        File.Copy(file, liveFile);
        using var live = new FrmLaunchMediaPlayer();
        try
        {
            (row.Type, row.ItemID) = ("M", @"C:\media\other.mp3");
            Assert.Equal((row.ItemID, null, false, false), ClipOfPage(form)); // (nothing is loaded)

            if (player.PlayStandaloneFile(file, unseen: true) == 0) { output.WriteLine("No sound device here: not checked."); return; }
            Assert.Equal((file, player, false, false), ClipOfPage(form)); // (it plays: another row does not take the controls)
            player.Remote_PausePlayItem();
            Assert.Equal((file, player, false, false), ClipOfPage(form));

            // The show's clip plays too: the chosen row says which of the two; for a third row the app's own player, as the media button.
            (Gf.LiveItem.Type, Gf.LiveItem.ItemID) = ("M", liveFile);
            Gf.LiveItem.Format = new SongFormat { MediaOption = 2, MediaLocation = liveFile };
            live.PreparePlayer();
            Assert.NotEqual(0, live.Remote_PlayItem());
            Set(show, "liveMediaWindow", live);
            Gf.Show.MediaLocation = liveFile;
            Assert.Equal(file, ClipOfPage(form).File); // (no show runs)
            Gf.Show.Running = true;
            Assert.Equal((file, player, false, false), ClipOfPage(form));
            row.ItemID = liveFile.ToUpperInvariant();
            Assert.Equal((liveFile, live, true, false), ClipOfPage(form));

            // Nothing plays: the page is the chosen row's. One still loaded makes another row wait: no switch acts on it.
            player.Remote_StopItem();
            live.Remote_StopItem();
            Assert.Equal((liveFile, live, true, false), ClipOfPage(form));
            row.ItemID = @"C:\media\other.mp3";
            Assert.Equal((row.ItemID, null, false, true), ClipOfPage(form));
        }
        finally
        {
            Gf.Show.Running = kept.Running;
            (row.Type, row.ItemID, Gf.LiveItem.Type, Gf.LiveItem.ItemID, Gf.LiveItem.Format, _, Gf.Show.MediaLocation) = kept;
            live.Remote_StopItem();
            File.Delete(liveFile);
        }
    });

    [Theory]
    [InlineData("재생 중", 12, 273, "a.mp4", "재생 중 00:12/04:33 | a.mp4")]
    [InlineData("재생 중", 12, 3723, "a.mp4", "재생 중 00:12/1:02:03 | a.mp4")]
    [InlineData("재생 중", 12, 0, "USB Capture HDMI", "재생 중 | USB Capture HDMI")] // (a camera has no length)
    public void TheStripsStatusHasTheTimeOnlyOfAKnownLength(string status, int position, int length, string name, string text) =>
        Assert.Equal(text, FrmMain.StripStatus(status, position, length, name));

    // ---- the cameras' names ----

    [Fact]
    public void TwoCamerasOfOneNameHaveTheirPlaceAfterIt()
    {
        CaptureDevice[] present = [new("HD Webcam", "a"), new("USB Capture HDMI", "b"), new("HD Webcam", "c")];
        Assert.Equal("HD Webcam (1)", CaptureDevices.DisplayName(present, "A"));
        Assert.Equal("USB Capture HDMI", CaptureDevices.DisplayName(present, "b"));
        Assert.Equal("HD Webcam (3)", CaptureDevices.DisplayName(present, "c"));
        Assert.Equal("", CaptureDevices.DisplayName(present, "d"));
        Assert.Equal("", CaptureDevices.DisplayName(present, ""));
    }

    [Fact]
    public void ACapturesNameIsItsDevicesAndStaysAfterItWentAndNoTokenIsShown()
    {
        var form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));
        GC.SuppressFinalize(form);
        var paths = Gf.MediaOutput.CaptureSlotPaths;
        var kept = (string[])paths.Clone();
        string Name(int slot) => (string)typeof(FrmMain).GetMethod("SlotCameraName", Part)!.Invoke(form, ["<<Capture>>" + slot])!;
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["b"] = "USB Capture HDMI", ["gone"] = "Old Camera" };
        Set(form, "_cameraNames", names);
        Set(form, "_cameras", new CaptureDevice[] { new("USB Capture HDMI", "b") });
        Set(form, "_camerasRead", true);
        try
        {
            (paths[0], paths[1], paths[2], paths[3], paths[4]) = ("never", "B", "gone", "", "");
            Assert.Equal(CaptureDevices.UnknownName(1), Name(1)); // (bound to one whose name was never seen)
            Assert.Equal("USB Capture HDMI", Name(2));
            Assert.Equal("Old Camera", Name(3));
            Assert.Equal(CaptureDevices.UnknownName(4), Name(4));
            Assert.Equal(["never", "B", "gone", "", ""], paths); // (naming binds nothing)
            Assert.EndsWith(" 1", CaptureDevices.UnknownName(1));
        }
        finally { kept.CopyTo(paths, 0); }
    }

    // ---- one way for a button and its key ----

    [Fact]
    public void ThePagesButtonsUseTheKeysAndTheMediaButtonsWays()
    {
        string play = LicenceWiringTests.Method("FrmMain.MediaPage", "PlayOrPause(PageClip clip)"), stop = LicenceWiringTests.Method("FrmMain.MediaPage", "StopClip(PageClip clip)");
        Assert.Contains("RemoteControlLiveShow(LiveShowAction.Remote_MediaItemPausePlay);", play);
        Assert.Contains("PausePlayMedia();", play);
        Assert.Contains("RunMediaKey(VideoOnScreen ? MediaKeyAction.StopPlaying : MediaKeyAction.StopSound);", stop);
        Assert.Contains("LiveShow.StopLiveVideo();", stop);
        Assert.Contains("RemoteControlLiveShow(LiveShowAction.Remote_SoundStop);", stop);
        Assert.Contains("OutputBtnMedia_Click(s, e)", LicenceWiringTests.Method("FrmMain.MediaPage", "BuildMediaStrip()"));
        Assert.Single(Regex.Matches(LicenceWiringTests.Method("FrmMain.MediaPage", "BuildMediaPage()"), @"\.Seek\(|MoveClip\(clip, seconds\)"));
    }
}
