#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Axicultus.Module;
using DirectShowLib;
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
    public void ThePageIsTheChosenRows_AlsoWhileAnotherClipPlays() => MediaClipTests.WithPlayer((player, file) =>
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
            Assert.Equal((row.ItemID, null, false, true), ClipOfPage(form)); // (another clip plays: the chosen row keeps the page, and waits)
            player.Remote_PausePlayItem();
            Assert.Equal((row.ItemID, null, false, true), ClipOfPage(form));
            row.ItemID = file;
            Assert.Equal((file, player, false, false), ClipOfPage(form));

            // The show's clip plays too: the chosen row says which of the two; a third row waits.
            (Gf.LiveItem.Type, Gf.LiveItem.ItemID) = ("M", liveFile);
            Gf.LiveItem.Format = new SongFormat { MediaOption = 2, MediaLocation = liveFile };
            live.PreparePlayer();
            Assert.NotEqual(0, live.Remote_PlayItem());
            Set(show, "liveMediaWindow", live);
            Gf.Show.MediaLocation = liveFile;
            Assert.Equal(file, ClipOfPage(form).File); // (no show runs)
            Gf.Show.Running = true;
            Assert.Equal((file, player, false, false), ClipOfPage(form));
            row.ItemID = @"C:\media\other.mp3";
            Assert.Equal((row.ItemID, null, false, true), ClipOfPage(form));
            row.ItemID = liveFile.ToUpperInvariant();
            Assert.Equal((liveFile, live, true, false), ClipOfPage(form));

            // Nothing plays, one is still loaded: it makes another row wait, and no switch acts on it.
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

    // ---- the length before the clip plays ----

    private static bool Until(Func<bool> done)
    {
        for (var end = DateTime.Now.AddSeconds(10); DateTime.Now < end; Thread.Sleep(5))
        {
            if (done()) return true;
            Application.DoEvents();
        }
        return done();
    }

    [Fact]
    public void AFilesLengthIsReadWithoutAPlayerAndAFileThatCannotBeOpenedSaysWhy()
    {
        string file = Path.Combine(Path.GetTempPath(), $"axicultuss-length-{Guid.NewGuid():N}.wav");
        UnseenAudioTests.WriteSilence(file, halfSeconds: 121);
        try
        {
            Assert.Equal(new MediaLength(60.5, ""), MediaLength.Read(file));
            File.WriteAllText(file, "no sound");
            var broken = MediaLength.Read(file);
            Assert.Equal(0, broken.Seconds);
            Assert.NotEqual("", broken.Problem);
            File.Delete(file); // (the graph has let it go)
            var missing = MediaLength.Read(file);
            Assert.Equal(0, missing.Seconds);
            Assert.Contains(Path.GetFileName(file), missing.Problem);
        }
        finally { File.Delete(file); }
    }

    // The answers of a reader come back to this thread, as in the app: DoEvents alone takes WinForms' context away again, and
    // they came on another thread.
    internal static void KeepContext()
    {
        WindowsFormsSynchronizationContext.AutoInstall = false;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
    }

    // Stepping through the list opens nothing; a share that does not answer keeps no other file's length away, and no more
    // than four are read at once.
    [Fact]
    public void AFilesLengthIsReadOnceItStaysTheOneAskedForAndWaitsForNoOther() => MonitorPresentationTests.RunOnSta(() =>
    {
        KeepContext();
        using var gate = new ManualResetEventSlim();
        var read = new List<string>();
        int answers = 0, readers = 0, most = 0, ui = Environment.CurrentManagedThreadId;
        bool offUi = true, answeredOnUi = true;
        var lengths = new MediaLengthReader(file =>
        {
            offUi &= Environment.CurrentManagedThreadId != ui;
            lock (read) { read.Add(file); most = Math.Max(most, ++readers); }
            if (file.StartsWith("dead")) gate.Wait(20000);
            lock (read) readers--;
            return new(file.Length, "");
        }, () => { answers++; answeredOnUi &= Environment.CurrentManagedThreadId == ui; }, settle: 200);
        void Wait(int ms) { for (var end = DateTime.Now.AddMilliseconds(ms); DateTime.Now < end; Thread.Sleep(5)) Application.DoEvents(); }
        string[] Read() { lock (read) return [.. read]; }

        foreach (string file in new[] { "a", "bb", "a", "ccc" })
        {
            lengths.Ask(file);
            Wait(60);
        }
        Assert.Empty(Read());
        Assert.True(Until(() => lengths.Length?.Seconds == 3));
        lengths.Ask("ccc"); // (known)
        Wait(300);
        Assert.Equal(["ccc"], Read());

        foreach (string file in new[] { "dead 1", "dead 2", "dead 3" })
        {
            lengths.Ask(file);
            Assert.True(Until(() => Read()[^1] == file));
        }
        lengths.Ask("local");
        Assert.True(Until(() => lengths.Length?.Seconds == 5)); // (beside the three)
        lengths.Ask("dead 1");
        Wait(300);
        Assert.Single(Read(), file => file == "dead 1"); // (it is being read already)
        lengths.Ask("dead 4");
        Assert.True(Until(() => Read()[^1] == "dead 4"));
        lengths.Ask("seventh");
        Wait(300);
        Assert.Equal(("dead 4", null, 2), (Read()[^1], lengths.Length, answers)); // (four are read: it waits)
        gate.Set();
        Assert.True(Until(() => lengths.Length?.Seconds == 7)); // (none of the late answers is taken for it)
        Assert.Equal((3, 4, true, true), (answers, most, offUi, answeredOnUi));

        // The page is hidden before the read or while it runs: no answer is kept.
        gate.Reset();
        lengths.Ask("x");
        lengths.Ask(null);
        lengths.Ask("dead 5");
        Assert.True(Until(() => Read()[^1] == "dead 5"));
        lengths.Ask(null);
        gate.Set();
        Wait(150);
        Assert.Equal((3, null, false), (answers, lengths.Length, Read().Contains("x")));
    });

    // The bar of a row that is only chosen: its length is known, the place set is where its next play starts, and neither
    // player is opened, moved or stopped for it.
    [Fact]
    public void AChosenRowHasItsLengthAndItsStartPlaceAndNoPlayerIsTouched() => MediaClipTests.WithPlayer((player, file) =>
    {
        KeepContext();
        var form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));
        GC.SuppressFinalize(form);
        var show = (FrmLaunchShow)RuntimeHelpers.GetUninitializedObject(typeof(FrmLaunchShow));
        GC.SuppressFinalize(show);
        Set(form, "_mediaPlayerWindow", player);
        Set(form, "LiveShow", show);
        var row = Gf.PreviewItem;
        var kept = (row.Type, row.ItemID, Gf.LiveItem.Type, Gf.LiveItem.ItemID, Gf.LiveItem.Format, Gf.Show.Running, Gf.Show.MediaLocation);
        string rowFile = file + ".row.wav", liveFile = file + ".live.wav";
        UnseenAudioTests.WriteSilence(rowFile, halfSeconds: 80);
        File.Copy(file, liveFile);
        using var live = new FrmLaunchMediaPlayer();
        object Clip() => typeof(FrmMain).GetMethod("ClipOfPage", Part)!.Invoke(form, null)!;
        (int Length, double Position) Place() => ((int, double))typeof(FrmMain).GetMethod("PlaceOf", Part)!.Invoke(form, [Clip()])!;
        void MoveTo(double seconds) => typeof(FrmMain).GetMethod("MoveClip", Part)!.Invoke(form, [Clip(), seconds]);
        try
        {
            if (player.PlayStandaloneFile(file, unseen: true) == 0) { output.WriteLine("No sound device here: not checked."); return; }
            player.Remote_PausePlayItem();
            player.Seek(10);
            (Gf.LiveItem.Type, Gf.LiveItem.ItemID) = ("M", liveFile);
            Gf.LiveItem.Format = new SongFormat { MediaOption = 2, MediaLocation = liveFile };
            live.PreparePlayer();
            live.Remote_PlayItem();
            live.Remote_PausePlayItem();
            live.Seek(20);
            Set(show, "liveMediaWindow", live);
            (Gf.Show.MediaLocation, Gf.Show.Running) = (liveFile, true);
            (row.Type, row.ItemID) = ("M", file);

            // Two clips are paused: each one's own row has its player's place, and nothing is read.
            Assert.Equal((60, 10.0), Place());
            row.ItemID = liveFile;
            Assert.Equal((60, 20.0), Place());
            Assert.Null(typeof(FrmMain).GetField("_lengths", Part)!.GetValue(form));
            row.ItemID = rowFile;

            // Both stopped, and the live clip's player gone (while it is loaded the row waits: ARowBesideAVideoThatStandsStillShowsOnlyItsLength).
            Set(show, "liveMediaWindow", null);
            player.Remote_StopItem();
            live.Remote_StopItem();
            var before = (player.ClipFile, player.ClipState, player.InUse, live.ClipFile, live.ClipState, live.InUse);
            Assert.True(Until(() => Place().Length == 40), "the row's length");
            Assert.Equal(0, Place().Position);
            MoveTo(25);
            Assert.Equal((40, 25.0), Place());
            MoveTo(99);
            Assert.Equal((40, 40.0), Place());
            MoveTo(-3);
            Assert.Equal((40, 0.0), Place());
            Assert.Equal(before, (player.ClipFile, player.ClipState, player.InUse, live.ClipFile, live.ClipState, live.InUse));

            // The stopped live clip's own row: its length too, and its next play starts at the place.
            Set(show, "liveMediaWindow", live);
            row.ItemID = liveFile;
            Assert.True(Until(() => Place().Length == 60));
            MoveTo(30);
            Assert.Equal((60, 30.0), Place());
            Assert.Equal((PlayState.Stopped, 0.0), (live.ClipState, player.NextStart));
            row.ItemID = "<<Capture>>1";
            Assert.Equal((0, 0.0), Place());
        }
        finally
        {
            Gf.Show.Running = kept.Running;
            (row.Type, row.ItemID, Gf.LiveItem.Type, Gf.LiveItem.ItemID, Gf.LiveItem.Format, _, Gf.Show.MediaLocation) = kept;
            live.Remote_StopItem();
            File.Delete(liveFile);
            File.Delete(rowFile);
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
        var paths = Gf.MediaOutput.CaptureSlotPaths;
        var kept = (string[])paths.Clone();
        static string Name(int slot) => CaptureDevices.SlotName("<<Capture>>" + slot);
        static void Connected(params CaptureDevice[] present)
        {
            CaptureDevices.Lister = () => present;
            CaptureDevices.DevicesChanged();
            CaptureDevices.Present();
        }
        Connected(new CaptureDevice("Old Camera", "gone"));
        Connected(new CaptureDevice("USB Capture HDMI", "b"));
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
        finally
        {
            kept.CopyTo(paths, 0);
            CaptureDevices.Lister = CaptureDevices.List;
            CaptureDevices.DevicesChanged();
        }
    }

    // ---- one way for a button and its key ----

    [Fact]
    public void ThePagesButtonsUseTheKeysAndTheMediaButtonsWays()
    {
        string play = LicenceWiringTests.Method("FrmMain.MediaPage", "PlayOrPause(PageClip clip)"), stop = LicenceWiringTests.Method("FrmMain.MediaPage", "StopClip(PageClip clip)");
        Assert.Contains("RemoteControlLiveShow(LiveShowAction.Remote_MediaItemPausePlay);", play);
        Assert.Contains("clip.Player.PausePlayOrRestart();", play);
        Assert.Contains("RunMediaKey(VideoOnScreen ? MediaKeyAction.StopPlaying : MediaKeyAction.StopSound);", stop);
        Assert.Contains("LiveShow.StopLiveVideo();", stop);
        Assert.Contains("RemoteControlLiveShow(LiveShowAction.Remote_SoundStop);", stop);
        Assert.Single(Regex.Matches(LicenceWiringTests.Method("FrmMain.MediaPage", "BuildMediaPage()"), @"\.Seek\(|MoveClip\(clip, seconds\)"));
    }
}
