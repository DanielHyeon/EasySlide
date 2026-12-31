#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Axicultus.Captions;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using DirectShowLib;
using Xunit;
using static Axicultus.Tests.LicenceRefusalTests;

namespace Axicultus.Tests;

// a141, round 7: a camera played on the output, over a deck and after its stop, its monitor, the camera menu's mark, and the words of
// "send and next" in a show. As Axicultus.
public sealed partial class MediaPageRulesTests
{
    // The show window with a size: its drawing works then, and its picture can be looked at.
    private static void Draws(FrmLaunchShow show)
    {
        show.Size = new Size(160, 90);
        _ = show.Handle;
        var screen = Get<ImageTransitionControl>(show, "LiveScreen");
        _ = screen.Handle;
        screen.Size = new Size(160, 90);
        Gf.SetDefaultBackScreen(ref screen); // (FrmLaunchShow.InitForm)
    }

    private static int PixelOf(Image picture)
    {
        using var copy = new Bitmap(picture);
        return copy.GetPixel(0, 0).ToArgb();
    }

    // Whether the show window lets what is under it through (a camera, a slide show, else the desktop): its corner in the key colour.
    private static bool IsClear(FrmLaunchShow show)
    {
        var screen = Get<ImageTransitionControl>(show, "LiveScreen");
        bool clear = PixelOf(screen.NewBackgroundPicture) == Gf.TransparentColour.ToArgb();
        Assert.True(clear == (PixelOf(screen.NewCombinedImage) == Gf.TransparentColour.ToArgb()), $"background {PixelOf(screen.NewBackgroundPicture):X8}, composed {PixelOf(screen.NewCombinedImage):X8}, text {PixelOf(screen.NewTextImage):X8}, panel {PixelOf(screen.NewPanelImage):X8}");
        return clear;
    }

    // MainViewModel.OnMediaPropertyChanged, Media.Unload: whatever ends a camera or a song's video on the output, the live item is there on
    // its own background, not in a hole over the desktop. One case for each way.
    [Theory]
    [InlineData("a camera", "its switch")]
    [InlineData("a camera, its own row", "its switch")]
    [InlineData("a camera, a row whose file is gone", "its switch")]
    [InlineData("a camera", "OBS takes it")]
    [InlineData("a camera", "a sound played on the output")]
    [InlineData("a camera", "a sound's double click")]
    [InlineData("a camera, its own row", "a sound's double click")]
    [InlineData("a camera", "a video played on the output, stopped")]
    [InlineData("a song's video", "a sound played on the output")]
    [InlineData("a video row", "a sound played on the output")]
    [InlineData("a camera", "a file that cannot be opened")]
    [InlineData("a camera", "stopped, another row chosen")]
    [InlineData("a camera, its own row", "stopped, another row chosen")]
    [InlineData("a camera", "stopped by the page")]
    [InlineData("a camera", "the live camera, on and off")]
    [InlineData("a camera, a song with a sound", "the strip's play")]
    [InlineData("a song's video", "stopped by the page")]
    [InlineData("a song's video", "stopped by its key")]
    [InlineData("a song's video", "its end")]
    [InlineData("a song's video", "it breaks off")]
    [InlineData("a song's video", "a file that cannot be opened")]
    [InlineData("a song's video", "the live camera, on and off")]
    [InlineData("a song's video", "an error of its pause")]
    [InlineData("a video row", "an error of its pause")]
    [InlineData("a video row", "it breaks off")]
    [InlineData("a video row", "stopped, another row chosen")]
    [InlineData("a video row", "a song is sent")]
    [InlineData("a camera", "a sound row is sent")]
    public void WhateverEndsWhatWasOnTheOutputTheLiveItemHasItsOwnBackground(string on, string by) => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        Draws(show);
        string broken = page.OwnFile + ".broken.mp4";
        File.WriteAllText(broken, "nothing to play");
        try
        {
            send("T" + song, 2);
            Assert.False(IsClear(show));
            if (on.StartsWith("a camera"))
            {
                PlayCameraRow(page, show, send);
                if (on.EndsWith("with a sound")) _songMedium = $"50=2>51={page.LiveFile}>";
                if (!on.EndsWith("own row")) send(on.EndsWith("gone") ? "M" + film + ".gone.avi" : "T" + song, 3);
            }
            else
            {
                if (on == "a song's video") _songMedium = $"50=2>51={film}>";
                page.Choose(film, 3);
                send((on == "a song's video" ? "T" + song : "M" + film), 3);
                if (on == "a song's video") page.Press("_stripPlay");
                page.Refresh();
            }
            Assert.True(IsClear(show));
            var player = show.MediaPlayer;
            switch (by)
            {
                case "its switch": page.Form.ToggleLiveCamera(); break;
                case "OBS takes it": ((ICaptionCommands)page.Form).StopLiveCamera(); break;
                case "a sound played on the output": PlayOnOutput(page, page.OwnFile); break;
                case "a sound's double click": // (a stopped camera does not hold the player)
                    page.Choose("<<Capture>>5", 1);
                    page.Press("_mediaStop");
                    Assert.Equal(true, typeof(FrmMain).GetMethod("PlaySoundRow", Hidden)!.Invoke(page.Form, [page.OwnFile]));
                    page.Refresh();
                    Assert.Equal((page.OwnFile, false), (page.Own.UnseenFile, CameraLit(page)));
                    break;
                case "a video played on the output, stopped": PlayOnOutput(page, film); Assert.True(page.Own.InUse); page.Key(MediaKeyAction.StopPlaying); Assert.False(page.Own.InUse); break;
                case "a file that cannot be opened": PlayOnOutput(page, broken); break;
                case "stopped, another row chosen":
                    page.Choose(on == "a video row" ? film : "<<Capture>>5", on == "a video row" ? 3 : 1);
                    page.Press("_mediaStop");
                    page.Choose(page.OwnFile, 4);
                    if (on == "a video row") page.Press("_mediaPlay"); // (it stands there until another clip plays)
                    break;
                case "stopped by the page":
                    page.Choose(on == "a camera" ? "<<Capture>>5" : film, 1);
                    if (on == "a camera") page.Press("_mediaStop");
                    else show.StopLiveVideo();
                    break;
                case "stopped by its key": page.Key(MediaKeyAction.StopPlaying); break;
                case "its end": Seek(player, 59); Assert.True(Until(() => show.MediaPlayer == null)); break;
                case "it breaks off": BreakOff(player); break;
                case "an error of its pause":
                    bool thrown = false;
                    Get<DShowLib>(player, "DShowPlayer").ForeColorChanged += (_, _) => { if (!thrown) { thrown = true; throw new InvalidOperationException("no pause"); } };
                    show.Remote_MediaItemPausePlay();
                    Assert.Equal((true, null), (thrown, show.MediaPlayer));
                    break;
                case "the live camera, on and off":
                    SwitchCamera(show, true);
                    Assert.True(IsClear(show));
                    SwitchCamera(show, false);
                    break;
                case "the strip's play": page.Press("_stripPlay"); break;
                case "a song is sent": send("T" + song, 5); break;
                case "a sound row is sent": send("M" + page.LiveFile, 5); break;
            }
            Assert.False(IsClear(show));
        }
        finally { File.Delete(broken); }
    }));

    // Black covers all of it, also when the camera goes meanwhile; then the item is there.
    [Fact]
    public void ACameraSwitchedOffUnderBlackLeavesItBlack() => WithFilm((page, show, send, film, song) =>
    {
        Draws(show);
        PlayCameraRow(page, show, send);
        send("T" + song, 2);
        try
        {
            page.Form.LiveBlack(true);
            page.Form.ToggleLiveCamera();
            Assert.Equal(Gf.BlackScreenColour.ToArgb(), PixelOf(Get<ImageTransitionControl>(show, "LiveScreen").NewCombinedImage));
            page.Form.LiveBlack(false);
            Assert.False(IsClear(show));
        }
        finally { Gf.Show.Black = false; }
    });

    // MediaPlaybackViewModel.StatusText, MainViewModel.OnMediaPropertyChanged: the live item's own file that cannot be opened is told, at its
    // send and at each play of it; the item is seen, not a hole.
    [Theory]
    [InlineData("a video row")]
    [InlineData("a sound row")]
    [InlineData("a song's video")]
    public void TheLiveItemsOwnFileThatCannotBeOpenedIsTold(string item) => WithFilm((page, show, send, film, song) =>
    {
        Draws(show);
        string broken = page.OwnFile + (item == "a sound row" ? ".broken.wav" : ".broken.avi");
        File.WriteAllText(broken, "nothing to play");
        try
        {
            if (item == "a song's video") _songMedium = $"50=2>51={broken}>";
            var told = Told(() => send(item == "a song's video" ? "T" + song : "M" + broken, 2));
            if (item != "a song's video") Assert.Contains(broken, Assert.Single(told));
            page.Refresh();
            if (item != "a song's video") Assert.StartsWith(UiTextStart("MediaStateFailed"), page.Text("_stripStatus"));
            told = Told(() => page.Press("_stripPlay"));
            Assert.Contains(broken, Assert.Single(told));
            Assert.StartsWith(UiTextStart("MediaStateFailed"), told[0]);
            page.Refresh();
            Assert.StartsWith(UiTextStart("MediaStateFailed"), page.Text("_stripStatus"));
            Assert.False(IsClear(show));
        }
        finally { File.Delete(broken); }
    });

    [Fact]
    public void TheLiveClipThatCannotBeOpenedAfterItsStopIsTold() => WithFilm((page, show, send, film, song) =>
    {
        string file = page.OwnFile + ".stopped.avi";
        File.Copy(film, file);
        try
        {
            send("M" + file, 2);
            page.Choose(file, 2);
            page.Press("_mediaStop");
            show.MediaPlayer.Remote_ClearScreen(); // (its graph is lost: with it, the stopped clip would play on whatever the file is now)
            File.WriteAllText(file, "nothing to play");
            page.Refresh();
            Assert.Equal([NotOpened(file)], Told(() => page.Press("_mediaPlay")));
        }
        finally { File.Delete(file); }
    });
    // A graph is stopped before it is released. (Only under load does the other way crash, 15 of 48 test hosts beside each other, so the
    // source is looked at.)
    [Fact]
    public void AClipIsStoppedBeforeItsGraphIsReleased() =>
        Assert.Matches(@"mediaControl\?\.Stop\(\);[\s\S]*ReleaseComObject\(graphBuilder\)", LicenceWiringTests.Method("DShowLib", "CloseInterfaces("));

    // The same for the page's own clip, whose file went bad while its player had it.
    [Theory]
    [InlineData("stopped")]
    [InlineData("broke off")]
    public void ThePagesOwnClipThatCannotBeOpenedAgainIsTold(string how) => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1);
        page.Press("_mediaPlay");
        Assert.Equal(PlayState.Running, page.Own.ClipState);
        if (how == "stopped") page.Press("_mediaStop");
        else BreakOff(page.Own);
        Assert.True(Until(() => { try { File.WriteAllText(page.OwnFile, "no sound"); return true; } catch (IOException) { return false; } }));
        page.Refresh();
        Assert.Equal([NotOpened(page.OwnFile)], Told(() => page.Press("_mediaPlay")));
        Assert.False(page.Own.InUse);
    });

    // The camera over a media row whose file is gone keeps the strip when the item is loaded again, which is no send.
    [Fact]
    public void AReloadOverARowWhoseFileIsGoneLeavesTheCameraTheStrip() => WithFilm((page, show, send, film, _) =>
    {
        PlayCameraRow(page, show, send);
        send("M" + film + ".gone.avi", 2);
        Assert.NotNull(show.CameraOverItem);
        ChangeAFormat(page);
        Assert.Same(show.MediaPlayer, show.CameraOverItem);
        Assert.NotNull(show.MediaPlayer);
    });

    // A camera that connects late has no part in the clock of the item that is live by then.
    [Theory]
    [InlineData(PlayState.Running)]
    [InlineData(PlayState.Stopped)]
    public void ACameraThatConnectsLateLeavesTheItemsClock(PlayState state) => WithFilm((page, show, send, _, song) =>
    {
        PlayCameraRow(page, show, send);
        send("T" + song, 2);
        var (start, played) = (DateTime.Now.AddSeconds(-20), TimeSpan.FromSeconds(7));
        (Gf.Show.MediaStartTime, Gf.Show.MediaPlayedTime, Gf.Show.MediaDoRotate) = (start, played, true);
        var graph = Get<DShowLib>(show.MediaPlayer, "DShowPlayer");
        (graph.currentState, var was) = (state, graph.currentState);
        Call(show.MediaPlayer, "DShowPlayer_ForeColorChanged", graph, EventArgs.Empty);
        graph.currentState = was;
        Assert.Equal((start, played, true), (Gf.Show.MediaStartTime, Gf.Show.MediaPlayedTime, Gf.Show.MediaDoRotate));
    });

    // MainWindow.LiveDevices.cs OutputDevice_Click: with no show, also after one with the switch still lit, the camera picked opens on the
    // output; an output that is "None" refuses it, and nothing starts.
    [Theory]
    [InlineData("the switch is lit")]
    [InlineData("the switch is off")]
    [InlineData("the output is None")]
    [InlineData("the switch, the output is None")]
    public void ACameraPickedWithNoShowOpensTheOutputOnly(string how) => WithFilm((page, show, send, film, song) =>
    {
        bool none = how.EndsWith("None");
        if (!none && Screen.AllScreens.Length < 2) return; // (a single monitor's show would start)
        Gf.Show.Running = false;
        var (path, name) = (Gf.MediaOutput.CamDevicePath, Gf.MediaOutput.CamDeviceName);
        void Pick() => ((ToolStripMenuItem)typeof(FrmMain).GetMethod("LiveCameraChoice", Hidden)!.Invoke(page.Form, ["Picked", "usb-picked", ""])!).PerformClick();
        try
        {
            if (none)
            {
                var told = Told(how.StartsWith("the switch") ? page.Form.ToggleLiveCamera : Pick);
                Assert.Equal(Word("ConfigureOutputMonitor"), Assert.Single(told));
                Assert.Equal((false, false, null, path), (Gf.ShowLiveCam, Gf.Show.Running, page.Form.CameraWindow, Gf.MediaOutput.CamDevicePath));
                return;
            }
            WithOutput(() =>
            {
                Gf.ShowLiveCam = how.EndsWith("lit");
                Pick();
                Assert.Equal((true, false, true), (Gf.ShowLiveCam, Gf.Show.Running, page.Form.CameraWindow?.Visible));
                Assert.Equal("usb-picked", Get<DShowLib>(page.Form.CameraWindow!, "DShowPlayer").CaptureDevicePath);
                var first = page.Form.CameraWindow!;
                Pick();
                Assert.Equal((true, true), (first.IsDisposed, page.Form.CameraWindow?.Visible)); // (one window has the camera)
            });
        }
        finally
        {
            Call(page.Form, "CloseCameraWindow");
            (Gf.MediaOutput.CamDevicePath, Gf.MediaOutput.CamDeviceName) = (path, name);
            foreach (string value in new[] { "LiveCamDevicePath", "LiveCamDeviceName" }) RegUtil.Profile.DeleteValue("monitors", value); // (the tests' own settings file)
        }
    });

    // MainViewModel.PlaySentMedia at the show's start: the media row that is sent has the player; the camera kept from the show before is not
    // opened to be closed again.
    [Theory]
    [InlineData("a video", false)]
    [InlineData("a sound", false)]
    [InlineData("a video whose file is gone", true)]
    [InlineData("a song", true)]
    public void AShowThatStartsWithAClipDoesNotOpenTheKeptCamera(string first, bool opened) => WithFilm((page, show, send, film, song) =>
    {
        PlayCameraRow(page, show, send);
        EndShow(page, show);
        SetOutputItem(first switch { "a video" => film, "a sound" => page.OwnFile, "a song" => song, _ => film + ".gone.avi" }, 2);
        if (first == "a song") Gf.OutputItem.Type = "T";
        Gf.Show.Running = true;
        Call(show, "OpenKeptCamera");
        Assert.Equal((opened, false), (show.MediaPlayer != null, show.KeepsCamera));
    });

    // Black is over the page's video from before its window is seen: the window is put under the show's while it is off the output.
    [Fact]
    public void ThePagesVideoIsNeverOverTheBlackScreen() => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        send("T" + song, 2);
        page.Choose(film, 1);
        _ = show.Handle;
        show.TopMost = true;
        var player = page.Own;
        player.TopMost = true; // (over the show's, as a play before leaves it)
        var area = DisplayInfo.ResolveLaunchDisplays().Bounds;
        List<string> seen = [];
        void Look(object? sender, EventArgs e)
        {
            if (player.Visible && player.Bounds.IntersectsWith(area)) seen.Add(IsOver(show, player) ? "covered" : "over the black screen");
        }
        player.VisibleChanged += Look;
        player.LocationChanged += Look;
        player.Activated += Look;
        try
        {
            Gf.Show.Black = true;
            page.Press("_mediaPlay");
            AssertPlays(player, film, 0);
            Assert.Equal((area, true), (player.Bounds, IsOver(show, player)));
            Assert.NotEmpty(seen);
            Assert.All(seen, at => Assert.Equal("covered", at));
        }
        finally { Gf.Show.Black = false; }
    }));

    // OutputWindow.UpdateClipShown: a camera that plays or is paused is over whatever is live, a deck too; a stopped one is not seen.
    // Its switch gives the deck back at once. (The deck's file is not there: no PowerPoint is asked. With one: the harness, a134.)
    [Theory]
    [InlineData("plays")]
    [InlineData("paused")]
    [InlineData("stopped")]
    public void ADeckSentUnderARowsCameraIsSeenWhenTheCameraGoes(string camera) => WithFilm((page, show, send, _, song) =>
    {
        PlayCameraRow(page, show, send);
        var player = show.MediaPlayer;
        Draws(show);
        page.Choose("<<Capture>>5", 1);
        if (camera != "plays") page.Press(camera == "paused" ? "_mediaPlay" : "_mediaStop");
        var state = player.ClipState;
        bool seen = camera != "stopped";
        send("P" + song + ".pptx", 2);
        Assert.Equal((player, state, seen, seen), (show.MediaPlayer, player.ClipState, player.Visible, IsClear(show)));
        Assert.True(CameraLit(page));
        if (seen) Assert.True(IsOver(show, player)); // (captions, alerts and Black are in the show window)
        Gf.KeepWindowTopMost(player.Handle);
        Call(show, "RaiseRowsCamera"); // (the slide show ran again, FrmLaunchShow.KeepAboveSlideShow)
        send("T" + song, 3);
        Assert.Equal((player, state, seen, seen), (show.MediaPlayer, player.ClipState, player.Visible, Gf.LiveItem.Format.MediaTransparent));
        send("P" + song + ".pptx", 4);
        page.Form.ToggleLiveCamera();
        Assert.Equal((null, false, false), (show.MediaPlayer, CameraLit(page), IsClear(show)));
        SwitchCamera(show, true); // (pressed again: over the deck)
        Assert.True(IsClear(show));
        SwitchCamera(show, false);
        Assert.False(IsClear(show));
        EndShow(page, show);
        Assert.False(show.KeepsCamera);
    });

    // A deck that runs is under the show window already: a camera that was over it leaves it as it is, also when a video was live before it.
    [Fact]
    public void ACameraOverARunningDeckLeavesItsSlideAlone() => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        send("M" + film, 2);
        send("P" + song + ".pptx", 3);
        Gf.PowerPointRuns.LiveRun = Gf.LivePowerPointRun.None; // (a deck this window cannot move: the test has no PowerPoint)
        try
        {
            Gf.LiveItem.CurSlide = -1; // (its end; a slide that is shown again gets a number)
            ChooseCameraRow(page, "a song");
            _ = Record.Exception(() => Call(page.Form, "WorshipListPlayOnOutputMonitor"));
            Assert.True(show.MediaPlayer?.HasCamera);
            page.Form.ToggleLiveCamera();
            Assert.Equal((null, -1), (show.MediaPlayer, Gf.LiveItem.CurSlide));
        }
        finally { Gf.PowerPointRuns.LiveRun = Gf.LivePowerPointRun.None; }
    }));

    // The same for the switch's own camera.
    [Fact]
    public void ADeckSentUnderTheLiveCameraIsSeenWhenTheCameraGoes() => WithFilm((page, show, send, _, song) =>
    {
        Draws(show);
        send("T" + song, 1);
        SwitchCamera(show, true);
        foreach (string item in new[] { "P" + song + ".pptx", "T" + song })
        {
            send(item, 2);
            Assert.Equal((true, true), (CameraLit(page), IsClear(show)));
            SwitchCamera(show, false);
            page.Refresh();
            Assert.Equal((false, false), (CameraLit(page), IsClear(show)));
            SwitchCamera(show, true);
            page.Refresh();
            Assert.Equal((true, true), (CameraLit(page), IsClear(show)));
        }
        SwitchCamera(show, false);
        Assert.False(IsClear(show));
    });

    // (What it is for is seen with PowerPoint and the taskbar only: the harness, a134, "the lower edge of the output".)
    [Fact]
    public void ADeckUnderACameraKeepsTheSizeOfItsSlideShowOnTheOutputsOwnMonitor() =>
        Assert.Matches(@"if \(!OutputScreen\.Dual\) InPPT\.ResSetAllShowWindows\(", File.ReadAllText(Path.Combine(CompactScaleTests.RepoRoot(), "Axicultuss", "Global", "gfPowerPoint.cs")));

    // Black, captions and alerts are in the show window: it is over the camera or the clip also while another program has the keyboard
    // (Windows then refuses HWND_TOP, which is all BringToFront asks for). The test host is such a program in the background.
    [Fact]
    public void TheShowWindowIsOverItsMediaWindowWhoeverIsInFront() => WithShow((page, show, send) =>
    {
        _ = show.Handle;
        show.TopMost = true;
        using var media = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new(-31000, -31000), Size = new(20, 20), TopMost = true };
        media.Show();
        Call(show, "RaiseOverMedia");
        bool over = IsOver(show, media);
        page.Other.Focus();
        Assert.True(over);
        foreach (string opens in new[] { "internal void Remote_LiveCamStartStop()", "internal void RefreshLiveMediaMonitor()", "private void ShowLiveMediaWindow()" })
            Assert.Contains("RaiseOverMedia();", LicenceWiringTests.Method("FrmLaunchShow.Media", opens));
    });

    // KeepAboveSlideShow is also asked for when the main form ran the deck's slide show once more, over everything.
    [Fact]
    public void TheCameraIsPutOverTheSlideShowWithTheShowWindow()
    {
        string raise = LicenceWiringTests.Method("FrmLaunchShow", "KeepAboveSlideShow()");
        Assert.InRange(raise.IndexOf("RaiseRowsCamera();", StringComparison.Ordinal), 1, raise.IndexOf("Gf.KeepWindowTopMost(Handle);", StringComparison.Ordinal));
        string load = LicenceWiringTests.Method("FrmLaunchShow", "private void LoadItem(");
        Assert.InRange(load.IndexOf("RaiseRowsCamera();", StringComparison.Ordinal), load.IndexOf("Gf.RunPowerpointSong(", StringComparison.Ordinal), load.IndexOf("SetScreenOnTop(StartTimer: true);", StringComparison.Ordinal));
    }

    private static void ChooseCameraRow(Page page, string row)
    {
        CaptureDevices.Lister = () => [];
        CaptureDevices.DevicesChanged();
        Gf.MediaOutput.CaptureSlotPaths[4] = "usb-5";
        var list = page.Part<ListView>("WorshipListItems");
        list.Items.Clear();
        list.Items.Add(Row("<<Capture>>5"));
        _ = list.Handle;
        list.Items[0].Selected = true;
        page.Choose("<<Capture>>5", 1, new SongFormat { MediaVolume = 30, MediaOption = 3, MediaCaptureDeviceNumber = 5 });
        if (row != "a song") return;
        list.Items[0].SubItems[1].Text = "Tsong";
        (Gf.PreviewItem.Type, Gf.PreviewItem.ItemID, Gf.PreviewItem.UseDefaultFormat) = ("T", "song", false);
        page.Refresh();
    }

    // MainViewModel.PlaySelectedWorshipMediaOnOutput: the row's or the song's camera plays on the output over whatever is live.
    [Theory]
    [InlineData("a camera row", "a song")]
    [InlineData("a song", "a song")]
    [InlineData("a song", "a video")]
    [InlineData("a song", "a deck")]
    [InlineData("a song", "the live camera")]
    [InlineData("a song", "the operator's sound")]
    public void PlayOnOutputOpensACameraInTheShow(string row, string live) => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        Draws(show);
        send(live switch { "a video" => "M" + film, "a deck" => "P" + song + ".pptx", _ => "T" + song }, 2);
        if (live == "the live camera") SwitchCamera(show, true);
        if (live == "the operator's sound") PlayOnOutput(page, page.OwnFile);
        ChooseCameraRow(page, row);
        Assert.Empty(Told(() => _ = Record.Exception(() => Call(page.Form, "WorshipListPlayOnOutputMonitor"))));
        page.Refresh();
        var camera = show.MediaPlayer;
        Assert.Equal(("<<Capture>>5", PlayState.Running, 30, true), (camera?.ClipFile, camera?.ClipState, camera?.ClipVolume, camera?.Visible));
        Assert.Equal((true, false, false, true), (CameraLit(page), Gf.ShowLiveCam, page.Own.InUse, IsClear(show)));
        Assert.Equal("", show.Remote_GetMediaTimings());
        Assert.Equal(live == "a video" ? film : live == "a deck" ? song + ".pptx" : song, Gf.LiveItem.ItemID); // (it stays the live item)
        page.Form.ToggleLiveCamera();
        Assert.Equal((null, false, false), (show.MediaPlayer, CameraLit(page), IsClear(show)));
    }));

    // With no show it has the output monitor to itself, as the switch's camera: no show starts, and the next one takes it over.
    [Theory]
    [InlineData("its switch")]
    [InlineData("a video")]
    [InlineData("the live camera")]
    [InlineData("the next show")]
    [InlineData("another output monitor")]
    public void PlayOnOutputOpensACameraWithNoShow(string end) => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        if (Screen.AllScreens.Length < 2) return; // (a single monitor's show would start)
        Gf.Show.Running = false;
        ChooseCameraRow(page, "a song");
        string path = Gf.MediaOutput.CamDevicePath;
        Gf.MediaOutput.CamDevicePath = "no-such-device"; // (with none chosen a camera of this PC would be opened and saved)
        try
        {
            var problem = Record.Exception(() => Call(page.Form, "WorshipListPlayOnOutputMonitor"));
            page.Refresh();
            var camera = page.Form.CameraWindow;
            Assert.True(camera != null, problem?.ToString());
            Assert.Equal(("<<Capture>>5", PlayState.Running, 30, true), (camera?.ClipFile, camera?.ClipState, camera?.ClipVolume, camera?.Visible));
            Assert.Equal((true, false, false), (CameraLit(page), Gf.Show.Running, Gf.ShowLiveCam));
            Assert.Equal("usb-5", show.RowsCameraPath); // (the one the camera menu marks)
            if (end == "its switch") page.Form.ToggleLiveCamera();
            else if (end == "a video") PlayOnOutput(page, film);
            else if (end == "the live camera")
            {
                Gf.WMP_Present = true;
                page.Form.SetLiveCamera(true);
                Assert.True(Gf.ShowLiveCam && page.Form.CameraWindow?.ClipFile != "<<Capture>>5");
                page.Form.SetLiveCamera(false);
            }
            else if (end == "another output monitor")
            {
                Gf.Monitors.OutputCustomTop += 20;
                Call(page.Form, "RefreshMonitorLayout");
                Assert.Equal(("<<Capture>>5", DisplayInfo.Output.Bounds.Top), (page.Form.CameraWindow?.ClipFile, page.Form.CameraWindow?.Top));
                Assert.True(CameraLit(page));
                return;
            }
            else
            {
                Call(page.Form, "CloseCameraWindow"); // (FrmMain.GoLive)
                Gf.Show.Running = true;
                Call(show, "OpenKeptCamera");
                Assert.Equal(("<<Capture>>5", PlayState.Running, 30), (show.MediaPlayer?.ClipFile, show.MediaPlayer?.ClipState, show.MediaPlayer?.ClipVolume));
                return;
            }
            page.Refresh();
            Assert.Equal((null, false, false), (page.Form.CameraWindow, show.KeepsCamera, CameraLit(page)));
        }
        finally
        {
            Call(page.Form, "CloseCameraWindow");
            Gf.MediaOutput.CamDevicePath = path;
        }
    }));

    // MainViewModel.PlaySelectedWorshipMediaOnOutput and PlaySelectedWorshipMedia: SelectItemToPlayInOutput, SelectItemToPlay, OutputMediaNotFound
    // with the title, MediaOpenFailed.
    [Fact]
    public void PlayOnOutputAndPlayMediaTellTheirProblemsInTheStatusLine() => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        foreach (string key in new[] { "SelectOneWorshipItemToPlay", "SelectItemToPlay", "MediaFileNotOpened", "MediaOpenFailed", "NoMediaForSong", "OutputMediaNotFound", "MediaPlayError" }) AssertNoBoxFor(key);
        var list = page.Part<ListView>("WorshipListItems");
        string TellOf(string command) => Assert.Single(Told(() => Call(page.Form, command)));
        list.SelectedItems.Clear();
        Assert.Equal("송출 화면에서 재생할 예배 순서 항목을 선택하세요.", TellOf("WorshipListPlayOnOutputMonitor"));
        Assert.Equal("재생할 예배 순서 항목을 선택하세요.", TellOf("WorshipListPlay"));
        list.Items[0].SubItems[1].Text = "Tsong";
        list.Items[0].Text = "our song";
        list.Items[0].Selected = true;
        page.Choose("song", 1);
        Gf.PreviewItem.Type = "T";
        Assert.Equal("송출 미디어 파일을 찾을 수 없습니다: our song", TellOf("WorshipListPlayOnOutputMonitor"));
        // (several: the one in the preview, else the first)
        while (list.Items.Count < 3) list.Items.Add(new ListViewItem(["another", "Tanother"]));
        foreach (ListViewItem row in list.Items) row.Selected = true;
        list.Items[2].Text = "the third";
        foreach (var (previewed, played) in new[] { (3, "the third"), (9, "our song") })
        {
            Gf.PreviewItem.CurItemNo = previewed;
            Assert.EndsWith(played, TellOf("WorshipListPlayOnOutputMonitor"));
        }
        Assert.Contains("\"MediaOpenFailed\", idValue", LicenceWiringTests.Method("FrmMain.MediaPlayer", "WorshipListPlay()"));
    }));

    // MainWindow.OutputDevice_Click: the camera that is on the output is marked, whatever put it there; with none on, none.
    [Fact]
    public void TheCameraMenuMarksTheCameraThatIsOnTheOutput() => WithFilm((page, show, send, film, song) =>
    {
        string Marked()
        {
            using var menu = new ContextMenuStrip();
            Call(page.Form, "FillCameraDevices", menu.Items);
            return string.Join(",", menu.Items.Cast<ToolStripMenuItem>().Where(item => item.Checked).Select(item => item.Text));
        }
        var (path, name) = (Gf.MediaOutput.CamDevicePath, Gf.MediaOutput.CamDeviceName);
        (Gf.MediaOutput.CamDevicePath, Gf.MediaOutput.CamDeviceName) = ("usb-switch", "Switch");
        try
        {
            PlayCameraRow(page, show, send);
            CaptureDevices.Lister = () => [new("Switch", "usb-switch"), new("Row", "usb-5")];
            CaptureDevices.DevicesChanged();
            Assert.Equal("Row", Marked());
            show.StopLiveVideo();
            Assert.Equal("Row", Marked());
            EndShow(page, show);
            Assert.Equal("Row", Marked());
            page.Form.ToggleLiveCamera();
            Assert.Equal("", Marked());
            Gf.ShowLiveCam = true;
            Assert.Equal("Switch", Marked());
        }
        finally { (Gf.MediaOutput.CamDevicePath, Gf.MediaOutput.CamDeviceName) = (path, name); }
    });

    // MainViewModel.EnsureLiveOutputDisplay and RefreshDisplays: each send, and a change of the monitors, puts the window the camera is in on
    // the chosen output monitor.
    [Theory]
    [InlineData("a song", true)]
    [InlineData("a deck", true)]
    [InlineData("its own row", true)]
    [InlineData("the monitors change", true)]
    [InlineData("a format changed", false)]
    public void ARowsCameraGoesToTheOutputMonitor(string by, bool moves) => WithFilm((page, show, send, film, song) =>
    {
        PlayCameraRow(page, show, send);
        var camera = show.MediaPlayer;
        var other = new MonitorPlacement("its own monitor", new(-31000, -31000, 20, 20), Enabled: true);
        Field(show, "liveMediaPlacement").SetValue(show, other);
        camera.ApplyOutputMonitor(other);
        var list = Gf.ListFormat.MediaOutputMonitorName;
        try
        {
            Gf.ListFormat.MediaOutputMonitorName = DisplayInfo.GetDisplays().First().Name; // (a clip's monitor, not a camera's)
            if (by == "a song") send("T" + song, 2);
            else if (by == "a deck") send("P" + song + ".pptx", 2);
            else if (by == "its own row") send("M<<Capture>>5", 1);
            else if (by == "a format changed") ChangeAFormat(page);
            else _ = Record.Exception(show.RefreshLiveMediaMonitor);
        }
        finally
        {
            Gf.ListFormat.MediaOutputMonitorName = list;
        }
        Assert.Equal(moves ? DisplayInfo.Output : other, Field(show, "liveMediaPlacement").GetValue(show));
        Assert.Equal((camera, PlayState.Running, moves ? -32000 : -31000), (show.MediaPlayer, camera.ClipState, camera.Left));
    });

    // MainViewModel.CopyPreviewToOutputAndNext: in a show too; a single send tells nothing there, nor does a row whose file is missing.
    [Theory]
    [InlineData("성찬", "송출 준비: 주의 기도 / 미리보기 다음: 성찬")]
    [InlineData("", "송출 준비: 주의 기도")]
    [InlineData("a missing file", null)]
    [InlineData("a single send", null)]
    public void ASendThatMovesOnTellsTheNextInAShowToo(string next, string? text) => WithPage(page =>
    {
        Gf.Show.Running = true;
        (Gf.OutputItem.ItemID, Gf.OutputItem.Type, Gf.OutputItem.Title) = (page.OwnFile + ".gone", next == "a missing file" ? "M" : "D", "주의 기도");
        var pane = page.Part<StatusStrip>("statusStripMain").Items[2];
        Call(page.Form, "TellReady", next, next != "a single send");
        if (text == null) Assert.DoesNotContain("송출 준비", pane.Text ?? "");
        else Assert.Equal(text, pane.Text);
        Call(page.Form, "SetStatusBarMediaTimings"); // (it stays until the pane has something newer)
        if (text != null) Assert.Equal(text, pane.Text);
    });

    [Fact]
    public void TheSendThatMovesOnAsksForIt() =>
        Assert.Matches(@"TellReady\(.*andNext: true\);", LicenceWiringTests.Method("FrmMain.Show", "btnToOutputMoveNext_Click("));

    // A video runs only when its first picture is ready, from the place it was asked for: started at once, the decoder loses all that
    // comes before the clip's next key picture (measured in the harness).
    [Theory]
    [InlineData("sent", 0)]
    [InlineData("sent from a place", 30)]
    [InlineData("played from a place", 20)]
    public void AVideoRunsWithItsFirstPictureReady(string how, int place) => WithFilm((page, show, send, film, _) =>
    {
        page.Choose(film, 1);
        if (how == "sent from a place") SetPlace(page, film, 1); // (its middle)
        send("M" + film, 1);
        var player = Get<DShowLib>(show.MediaPlayer, "DShowPlayer");
        if (how == "played from a place")
        {
            typeof(DShowLib).GetProperty(nameof(DShowLib.StartedReady), Hidden)!.SetValue(player, false);
            show.MediaPlayer.PlayFrom(place);
        }
        Assert.True(player.StartedReady);
        AssertPlays(show.MediaPlayer, film, place);
    });

    // The player is seen, its video window too, by the time its clip runs: one that was shown afterwards lost the clip's first
    // pictures, ready or not. (These windows are beside the screens, where nothing is lost: the harness counts the pictures drawn.)
    [Fact]
    public void AVideosWindowIsSeenBeforeItRuns() => WithFilm((page, show, send, film, _) =>
    {
        var seen = new List<(bool, bool)>();
        void Runs(object? sender, EventArgs e)
        {
            if (sender is not DShowLib { currentState: PlayState.Running } player) return;
            ((IVideoWindow)Get<object>(player, "videoWindow")).get_Visible(out OABool video);
            seen.Add((player.Visible, video == OABool.True));
        }
        send("M" + page.OwnFile, 2); // (a sound: the player is hidden)
        Assert.False(show.MediaPlayer.Visible);
        var clip = Get<DShowLib>(show.MediaPlayer, "DShowPlayer");
        clip.ForeColorChanged += Runs;
        send("M" + film, 1);
        Assert.Equal((true, true), Assert.Single(seen));
    });

    // A repeat runs on at once: no wait on the UI's thread, and nothing told, at each of them.
    [Theory]
    [InlineData("a video")]
    [InlineData("a sound")]
    public void ARepeatedVideoDoesNotWaitForItsPicture(string clip) => WithFilm((page, show, send, film, _) =>
    {
        send("M" + (clip == "a video" ? film : page.OwnFile), clip == "a video" ? 1 : 2);
        var player = Get<DShowLib>(show.MediaPlayer, "DShowPlayer");
        player.LoopClip = true;
        int end = show.MediaPlayer.ClipSeconds - 3;
        DShowLib.ReadyWithin = -1; // (a wait would be told)
        try
        {
            Assert.Empty(Told(() =>
            {
                for (int round = 1; round <= 2; round++)
                {
                    Seek(show.MediaPlayer, end);
                    Assert.True(Until(() => player.GetExactPosition() < end - 1));
                    Assert.True(Until(() => player.GetExactPosition() is > 0.5 and < 5)); // (it runs on)
                }
            }));
        }
        finally { DShowLib.ReadyWithin = 1500; }
        Assert.Equal(PlayState.Running, show.MediaPlayer.ClipState);
    });

    // A repeat goes back to the start in the running graph: after a Stop the picture stood until the clip's next key picture. (Only
    // the pixels of an output monitor tell it, harness way "loop", so the source is looked at.)
    [Fact]
    public void ARepeatDoesNotStopTheGraph() =>
        Assert.Matches(@"SetPositions\([^;]*;\s*(//.*\s*)*if \(LoopClip && hr >= 0\) continue;\s*hr = mediaControl\.Stop\(\);", LicenceWiringTests.Method("DShowLib", "HandleGraphEvent_MediaFile("));

    // It does not hold the program: after its time it runs as it is, and the operator is told.
    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    public void AVideoThatIsNotReadyInTimeRunsAndIsTold(int place) => WithFilm((page, show, send, film, _) =>
    {
        page.Choose(film, 1);
        send("M" + film, 1);
        var player = Get<DShowLib>(show.MediaPlayer, "DShowPlayer");
        DShowLib.ReadyWithin = -1;
        try { Assert.Equal([UiText.Format(nameof(FrmMain), "MediaStartedUnready", Path.GetFileName(film))], Told(() => show.MediaPlayer.PlayFrom(place))); }
        finally { DShowLib.ReadyWithin = 1500; }
        Assert.False(player.StartedReady);
        AssertPlays(show.MediaPlayer, film, place);
    });
}
