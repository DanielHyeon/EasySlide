#nullable enable
using System;
using System.IO;
using System.Windows.Forms;
using Axicultus.Module;
using Axicultus.Util;
using DirectShowLib;
using Xunit;
using static Axicultus.Tests.LicenceRefusalTests;

namespace Axicultus.Tests;

// a141, the third review: what the operator plays over the live camera, a song's video that is over, the live row's own sound
// played by its row, the keys under a black screen, and a camera row that is followed by something else. As Axicultus.
public sealed partial class MediaPageRulesTests
{
    // The live camera's switch without a camera of this PC: no camera window is made.
    private static void SwitchCamera(FrmLaunchShow show, bool on)
    {
        (Gf.ShowLiveCam, Gf.WMP_Present) = (on, !on);
        _ = Record.Exception(show.Remote_LiveCamStartStop);
        Gf.WMP_Present = true;
    }

    // A camera that is not connected: it is waited for, and is on for the operator (MediaPlaybackState.Playing there too).
    private static void PlayCameraRow(Page page, FrmLaunchShow show, Action<string, int> send)
    {
        CaptureDevices.Lister = () => [];
        CaptureDevices.DevicesChanged();
        Gf.MediaOutput.CaptureSlotPaths[4] = "usb-5";
        send("M<<Capture>>5", 1);
        page.Press("_stripPlay");
        page.Refresh();
        Assert.Equal(("<<Capture>>5", PlayState.Running), (show.MediaPlayer.ClipFile, show.MediaPlayer.ClipState));
    }

    // MediaPlaybackService.Load: a video of the operator replaces the camera in the one player, and plays.
    [Theory]
    [InlineData("play on the output monitor")]
    [InlineData("the page")]
    public void AVideoPlayedOverTheLiveCameraTakesItsPlace(string by) => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        send("T" + song, 2);
        page.Choose(film, 1);
        SwitchCamera(show, true);
        if (by == "the page") page.Press("_mediaPlay");
        else PlayOnOutput(page, film);
        Assert.Equal((false, true), (Gf.ShowLiveCam, page.Own.Visible));
        AssertPlays(page.Own, film, 0);
    }));

    // A reload of the live item is no send: what the operator plays on the output stays there.
    [Fact]
    public void AFormatChangedLeavesTheOperatorsVideoOnTheOutput() => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        send("T" + song, 2);
        PlayOnOutput(page, film);
        ChangeAFormat(page);
        Assert.True(page.Own.Visible);
        AssertPlays(page.Own, film, 0);
        send("T" + song, 3);
        Assert.False(page.Own.Visible);
    }));

    // MainViewModel.OnMediaPropertyChanged: a video that is over and is not the live media row's own is unloaded; Space is the next verse.
    [Theory]
    [InlineData("ended")]
    [InlineData("stopped")]
    [InlineData("stopped by its key")]
    public void ASongsVideoThatIsOverLeavesTheOutput(string clip) => WithFilm((page, show, send, film, song) =>
    {
        _songMedium = $"50=2>51={film}>";
        send("T" + song, 2);
        page.Press("_stripPlay");
        Assert.True(show.LiveVideoShown && Gf.LiveItem.Format.MediaTransparent);
        var player = show.MediaPlayer;
        Seek(player, clip == "ended" ? 59 : 20);
        if (clip == "stopped") show.StopLiveVideo();
        if (clip == "stopped by its key") page.Key(MediaKeyAction.StopPlaying);
        Assert.True(Until(() => show.MediaPlayer == null));
        page.Refresh();
        Assert.Equal((false, false, Ready(film)), (show.LiveVideoShown, Gf.LiveItem.Format.MediaTransparent, Strip(page)));
        Assert.True(player.IsDisposed);
        page.Press("_stripPlay");
        AssertPlays(show.MediaPlayer, film, 0);
    });

    // MainViewModel.PlaySelectedWorshipMedia (newStart, then Restart): from its start with the row's options, and it is the live item's.
    [Theory]
    [InlineData("stopped")]
    [InlineData("ended")]
    public void ADoubleClickOnTheLiveRowsSoundThatIsOverPlaysItAnew(string sound) => WithFilm((page, show, send, _, song) =>
    {
        page.Choose(page.LiveFile, 1);
        send("M" + page.LiveFile, 1);
        show.MediaPlayer.SetClipVolume(35); // (the page's slider)
        page.Refresh();
        if (sound == "stopped") show.Remote_SoundStop();
        else
        {
            Seek(show.MediaPlayer, 59);
            Assert.True(Until(() => !show.MediaPlayer.PlayingOrPaused));
        }
        page.Refresh();
        Assert.True(Until(() => page.On("_mediaBar")));
        page.Drag("_mediaBar", 0.5);
        DoubleClick(page, page.LiveFile);
        Assert.False(page.Own.InUse);
        AssertPlays(show.MediaPlayer, page.LiveFile, 0);
        Assert.Equal(Gf.PreviewItem.Format.MediaVolume, show.MediaPlayer.ClipVolume);
        send("T" + song, 2);
        Assert.Equal((null, false), (show.MediaPlayer, page.Own.InUse)); // (the live item's: it ends with it)
    });

    // Another row of the live row's file: its page plays the live one's clip from the place its bar shows.
    [Fact]
    public void ThePageOfAnotherRowOfTheLiveSoundPlaysFromItsBar() => WithFilm((page, show, send, _, _) =>
    {
        send("M" + page.LiveFile, 1);
        show.Remote_SoundStop();
        page.Choose(page.LiveFile, 4);
        Assert.True(Until(() => page.On("_mediaBar")));
        page.Drag("_mediaBar", 0.5);
        page.Press("_mediaPlay");
        Assert.False(page.Own.InUse);
        AssertPlays(show.MediaPlayer, page.LiveFile, 30);
    });

    // MainViewModel.IsVideoOnScreen: under a black screen the keys are the show's, whatever its video does; with the lyrics cleared they are not.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ABlackScreenGivesTheVideosKeysToTheShow(bool plays) => WithFilm((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        if (!plays) show.StopLiveVideo();
        try
        {
            Gf.Show.Black = true;
            Assert.False(show.LiveVideoShown || show.LiveVideoPlaying);
            (Gf.Show.Black, Gf.Show.Clear) = (false, true);
            Assert.Equal((true, plays), (show.LiveVideoShown, show.LiveVideoPlaying));
        }
        finally { (Gf.Show.Black, Gf.Show.Clear) = (false, false); }
    });

    // The chosen row has another number after a list edit above it: it is no other row (Ctrl+M still has the operator's sound).
    [Theory]
    [InlineData("a row above goes")]
    [InlineData("the row moves up")]
    [InlineData("another row")]
    public void ARowThatOnlyChangesItsNumberKeepsTheOperatorsSound(string edit) => WithFilm((page, show, send, film, song) =>
    {
        var list = page.Part<ListView>("WorshipListItems");
        list.Items.Add(Row(page.OwnFile));
        send("T" + song, 5);
        page.Choose(page.OwnFile, 2);
        DoubleClick(page, page.OwnFile);
        page.Key(MediaKeyAction.StopSound);
        Field(page.Form, "_soundOver").SetValue(page.Form, (page.OwnFile, new SongFormat(), 2));
        if (edit == "a row above goes") list.Items.RemoveAt(0);
        if (edit == "the row moves up")
        {
            Call(page.Form, "SwapMediaPlayerRow", list.Items[0], list.Items[1]);
            list.Items[0].SubItems[1].Text = "M" + page.OwnFile;
        }
        page.Choose(page.OwnFile, 1);
        Assert.Equal(edit != "another row", page.Form.HasSound);
    });

    // SentMedia.ASongSentAfterACameraRow_LeavesTheCameraOn, and ToggleOutputCamera, which ends a row's camera too.
    [Theory]
    [InlineData("song")]
    [InlineData("song with a video of its own")]
    [InlineData("gap")]
    [InlineData("a file that is missing")]
    public void ACameraRowsCameraStaysOnUntilItsSwitch(string next) => WithFilm((page, show, send, film, song) =>
    {
        var menu = page.Part<ToolStripMenuItem>("_liveCameraMenu");
        PlayCameraRow(page, show, send);
        var camera = show.MediaPlayer;
        Assert.True(menu.Checked);
        if (next == "gap")
        {
            Gf.OutputItem.Type = "G";
            _ = Record.Exception(show.Remote_SongJumpTo);
        }
        else if (next == "a file that is missing") send("M" + film + ".gone.avi", 2);
        else
        {
            if (next != "song") _songMedium = $"50=2>51={film}>";
            send("T" + song, 2);
        }
        ChangeAFormat(page);
        Assert.Equal((camera, true, PlayState.Running), (show.MediaPlayer, camera.Visible, camera.ClipState));
        Assert.True(Gf.LiveItem.Format.MediaTransparent && menu.Checked);
        Assert.False(show.LiveVideoShown || show.LiveVideoPlaying); // (HasFilePlayback: a camera has no media keys)
        page.Form.ToggleLiveCamera();
        Assert.Equal((null, false, false), (show.MediaPlayer, Gf.ShowLiveCam, Gf.LiveItem.Format.MediaTransparent));
        Assert.False(menu.Checked);
    });

    // SentMedia.AMediaRowSentAfterACameraRow_PlaysAtOnce, with a song between them.
    [Fact]
    public void AVideoRowEndsTheCameraThatStayedOn() => WithFilm((page, show, send, film, song) =>
    {
        PlayCameraRow(page, show, send);
        send("T" + song, 2);
        send("M" + film, 3);
        AssertPlays(show.MediaPlayer, film, 0);
    });
}