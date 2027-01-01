#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Axicultus.Module;
using DirectShowLib;
using Xunit;
using static Axicultus.Tests.LicenceRefusalTests;

namespace Axicultus.Tests;

// a141, the fourth review: what a row's camera that stays on leaves behind or stands in the way of, the camera menu, the live clip
// played again by "play on the output monitor" and by another row, a dragged row, and a video over a deck. As Axicultus.
public sealed partial class MediaPageRulesTests
{
    // SentMedia.ASongSentAfterACameraRow_LeavesTheCameraOn: the stay itself (its switch is looked at elsewhere).
    [Theory]
    [InlineData("song")]
    [InlineData("gap")]
    [InlineData("a file that is missing")]
    public void ACameraRowsCameraIsStillSeenOverTheNextItem(string next) => WithFilm((page, show, send, film, song) =>
    {
        PlayCameraRow(page, show, send);
        var camera = show.MediaPlayer;
        if (next == "gap")
        {
            Gf.OutputItem.Type = "G";
            _ = Record.Exception(show.Remote_SongJumpTo);
        }
        else send(next == "song" ? "T" + song : "M" + film + ".gone.avi", 2);
        Assert.Equal((camera, true, true), (show.MediaPlayer, camera.Visible, Gf.LiveItem.Format.MediaTransparent));
    });

    // MediaPlaybackService.Load: the item's own medium takes the camera's place, and the lyrics have their own background again.
    [Theory]
    [InlineData("a sound")]
    [InlineData("a video that cannot be opened")]
    [InlineData("a video")]
    [InlineData("a video on another monitor")]
    [InlineData("no output")]
    public void AnItemsMediumPlayedOverARowsCameraLeavesNoHoleInTheLyrics(string medium) => WithFilm((page, show, send, film, song) =>
    {
        PlayCameraRow(page, show, send);
        string broken = film + ".broken.avi";
        if (medium.EndsWith("opened")) File.WriteAllText(broken, "nothing to play");
        _songMedium = $"50=2>51={(medium == "a sound" ? page.LiveFile : medium.EndsWith("opened") ? broken : film)}>";
        send("T" + song, 2);
        page.Refresh();
        Assert.True(Gf.LiveItem.Format.MediaTransparent && show.RowsCameraOn);
        var output = typeof(Util.DisplayInfo).GetProperty("Output", Hidden)!;
        object before = output.GetValue(null)!;
        try
        {
            if (medium == "no output") output.SetValue(null, new Util.MonitorPlacement("", new(-32000, -32000, 10, 10), Enabled: false));
            if (medium.EndsWith("another monitor")) output.SetValue(null, new Util.MonitorPlacement("", new(-32000, -32000, 0, 0), Enabled: true)); // (no area: nothing is on the audience's)
            page.Press("_stripPlay");
            Assert.False(show.RowsCameraOn);
            Assert.Equal((medium == "a video", medium.StartsWith("a video") && !medium.EndsWith("opened")), (Gf.LiveItem.Format.MediaTransparent, Get<bool>(show, "MediaCurrentItemIsVideo")));
        }
        finally
        {
            output.SetValue(null, before);
            show.MediaPlayer?.Remote_StopItem();
            File.Delete(broken);
        }
    });

    // MainViewModel.AdvanceAutoRotation does not look at the player: a camera over a timed item leaves the item its own clock.
    [Theory]
    [InlineData("1;60;0;", 0)]
    [InlineData("2;0;0;»5;", 15)]
    [InlineData("2;0;30;", 30)]
    public void ACameraThatStayedOnDoesNotHoldTheRotation(string rotation, int total) => WithRotation(rotation, (page, show, films, send, tick) =>
    {
        PlayCameraRow(page, show, (item, row) =>
        {
            SetOutputItem(item[1..], row);
            Gf.OutputItem.Type = item[..1];
            Gf.OutputItem.Format.FormatString = "21=0>";
            Gf.WorshipSongs[row].IdString = item;
            _ = Record.Exception(() => show.Remote_SongChanged(false));
            page.Refresh();
        });
        Gf.WorshipSongs[1].IdString = "I" + films[0] + ".1.esi";
        send(1);
        var camera = show.MediaPlayer;
        Assert.True(show.RowsCameraOn);
        Assert.Equal((false, total), (Gf.Show.MediaDoRotate, Gf.LiveItem.RotateTotal));
        tick();
        Assert.Equal((2, camera), (Gf.LiveItem.CurItemNo, show.MediaPlayer));
    });

    // MainViewModel.TryGetOutputStripMedia and IsClipOnOutput: a camera on the output has the strip, for whatever item without a medium of its own.
    [Theory]
    [InlineData("a song")]
    [InlineData("a deck")]
    [InlineData("a file that is missing")]
    [InlineData("a song whose file is missing")]
    public void ACameraThatStayedOnHasTheStripAndItsRowThePage(string item) => WithFilm((page, show, send, film, song) =>
    {
        page.Part<ListView>("WorshipListItems").Items.Add(new ListViewItem(["our camera", "M<<Capture>>5", ""]));
        PlayCameraRow(page, show, send);
        var camera = show.MediaPlayer;
        if (item == "a song whose file is missing") _songMedium = $"50=2>51={film}.gone.avi>";
        send(item == "a deck" ? "P" + song + ".pptx" : item == "a file that is missing" ? "M" + film + ".gone.avi" : "T" + song, 2);
        page.Choose(film, 3);
        Assert.Equal((true, "our camera"), (StripShown(page), page.Text("_stripTitle")));
        Assert.Equal((true, film, false), (ShowsPause(page, "_stripPlay"), page.Text("_mediaFile"), page.On("_mediaStop")));
        page.Press("_stripPlay");
        Assert.Equal((camera, PlayState.Paused, true), (show.MediaPlayer, camera.ClipState, CameraLit(page)));
        page.Press("_stripPlay");
        Assert.Equal(PlayState.Running, camera.ClipState);
        page.Choose("<<Capture>>5", 1);
        page.Press("_mediaPlay");
        Assert.Equal(PlayState.Paused, camera.ClipState);
    });

    // MediaPlaybackService.Stop, OutputWindow.UpdateClipShown and MainViewModel.IsOutputCameraOn: a camera that is stopped stands on its last
    // picture while its own row is live and leaves any other item seen; its switch stays lit; a play goes on with it.
    [Theory]
    [InlineData("its own row")]
    [InlineData("a song")]
    [InlineData("a file that is missing")]
    public void AStoppedCameraStandsUntilItsSwitchOrAPlay(string item) => WithFilm((page, show, send, film, song) =>
    {
        PlayCameraRow(page, show, send);
        var camera = show.MediaPlayer;
        if (item != "its own row") send(item == "a song" ? "T" + song : "M" + film + ".gone.avi", 2);
        page.Choose("<<Capture>>5", 1);
        page.Press("_mediaStop");
        bool own = item == "its own row";
        Assert.Equal((camera, own, PlayState.Stopped, true, own), (show.MediaPlayer, camera.Visible, camera.ClipState, CameraLit(page), Gf.LiveItem.Format.MediaTransparent));
        Assert.Equal((Word("MediaStateStopped"), false), (page.Text("_mediaStatus"), page.On("_mediaStop")));
        page.Press("_mediaPlay");
        Assert.Equal((PlayState.Running, true, true), (camera.ClipState, camera.Visible, Gf.LiveItem.Format.MediaTransparent));
        page.Refresh();
        page.Press("_mediaStop");
        send("M<<Capture>>5", 3);
        Assert.Equal((camera, PlayState.Stopped, true), (show.MediaPlayer, camera.ClipState, camera.Visible)); // (StartOfSentMedia: a send starts no camera)
        page.Refresh();
        page.Press("_mediaPlay");
        Assert.Equal((camera, PlayState.Running), (show.MediaPlayer, camera.ClipState));
        page.Press("_mediaStop");
        page.Form.ToggleLiveCamera();
        Assert.Equal((null, false, false), (show.MediaPlayer, CameraLit(page), Gf.LiveItem.Format.MediaTransparent));
    });

    // MainViewModel.LoadSelectedMediaAgain leaves a stopped camera the player in a show, LoadSelectedMedia gives it to a row chosen after
    // the stop; the show's end gives it to the media row that is chosen.
    [Theory]
    [InlineData("in the show")]
    [InlineData("after the show")]
    [InlineData("at its end")]
    public void AStoppedCameraStaysUntilAnotherRowIsChosen(string when) => WithFilm((page, show, send, film, song) =>
    {
        PlayCameraRow(page, show, send);
        var camera = show.MediaPlayer;
        send("T" + song, 2);
        page.Choose("<<Capture>>5", 1); // (the page is the chosen row's, a143)
        page.Press("_mediaStop");
        page.Press("_mediaPlay");
        Assert.Equal((camera, PlayState.Running, false), (show.MediaPlayer, camera.ClipState, page.Own.InUse));
        page.Choose(film, 3);
        show.StopLiveVideo();
        page.Refresh();
        if (when == "after the show") page.Choose("<<Capture>>5", 1);
        if (when != "in the show") EndShow(page, show);
        Assert.Equal(when != "at its end", CameraLit(page));
        if (when == "after the show") // (the next one has it as it was)
        {
            Gf.Show.Running = true;
            Call(show, "OpenKeptCamera");
            Assert.Equal(PlayState.Stopped, show.MediaPlayer?.ClipState);
            EndShow(page, show);
        }
        page.Choose(film, 4);
        Assert.Equal((null, false), (show.MediaPlayer, CameraLit(page)));
        Assert.False(show.KeepsCamera);
    });

    // MainViewModel.IsLoadedTheLiveItems: the live row's sound that is over is the live item's from whichever button it plays.
    [Theory]
    [InlineData("stopped")]
    [InlineData("ended")]
    public void PlayOnOutputOfTheLiveRowsSoundThatIsOverIsTheLiveItems(string sound) => WithFilm((page, show, send, _, song) => WithOutput(() =>
    {
        page.Choose(page.LiveFile, 1);
        send("M" + page.LiveFile, 1);
        if (sound == "stopped") show.Remote_SoundStop();
        else
        {
            Seek(show.MediaPlayer, 59);
            Assert.True(Until(() => !show.MediaPlayer.PlayingOrPaused));
        }
        page.Refresh();
        PlayOnOutput(page, page.LiveFile);
        Assert.False(page.Own.InUse);
        AssertPlays(show.MediaPlayer, page.LiveFile, 0);
        send("T" + song, 2);
        Assert.Equal((null, false), (show.MediaPlayer, page.Own.InUse));
    }));

    // Axicultus plays from where the bar stands, whichever live item had the file.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ThePageOfARowOfTheLiveSongsFilePlaysFromItsBar(bool video) => WithFilm((page, show, send, film, song) =>
    {
        string file = video ? film : page.LiveFile;
        _songMedium = $"50=2>51={file}>";
        send("T" + song, 1);
        page.Refresh();
        page.Press("_stripPlay");
        if (video) show.StopLiveVideo(); else show.Remote_SoundStop();
        page.Choose(file, 4);
        Assert.True(Until(() => page.On("_mediaBar")));
        page.Drag("_mediaBar", 0.5);
        page.Press("_mediaPlay");
        Assert.False(page.Own.InUse);
        AssertPlays(show.MediaPlayer, file, 30);
    });

    // SentMedia.TheRowsCameraChosenInTheCameraMenu_KeepsTheOutput: a camera picked in the menu goes out at once, whatever was on, and is the switch's.
    [Theory]
    [InlineData("the row's camera is on")]
    [InlineData("the row's camera was turned off")]
    [InlineData("the row's camera stayed on after its show")]
    public void ACameraPickedInTheMenuGoesOutAndIsTheSwitchs(string before) => WithFilm((page, show, send, film, song) =>
    {
        var chosen = Gf.MediaOutput;
        var kept = (chosen.CamNumber, chosen.CamDevicePath, chosen.CamDeviceName);
        try
        {
            PlayCameraRow(page, show, send);
            if (before.EndsWith("turned off")) page.Form.ToggleLiveCamera();
            if (before.EndsWith("after its show"))
            {
                EndShow(page, show);
                Gf.Show.Running = true;
            }
            var choice = (ToolStripMenuItem)typeof(FrmMain).GetMethod("LiveCameraChoice", Hidden)!.Invoke(page.Form, ["another camera", "usb-another", ""])!;
            choice.PerformClick();
            Assert.Equal((true, "usb-another", true), (Gf.ShowLiveCam, chosen.CamDevicePath, CameraLit(page)));
            send("M" + film, 2);
            Assert.True(Gf.ShowLiveCam && CameraLit(page)); // (it keeps the output)
            page.Form.ToggleLiveCamera();
            Assert.False(Gf.ShowLiveCam || CameraLit(page));
        }
        finally
        {
            (chosen.CamNumber, chosen.CamDevicePath, chosen.CamDeviceName) = kept;
            foreach (string name in new[] { "LiveCamDevicePath", "LiveCamDeviceName" }) Util.RegUtil.Profile.DeleteValue("monitors", name); // (the tests' own file)
        }
    });

    // A dragged row is a copy of itself in the list: it is no other row.
    [Theory]
    [InlineData("the chosen row", true)]
    [InlineData("another row", false)]
    public void ARowThatIsDraggedKeepsTheOperatorsSound(string dragged, bool keeps) => WithFilm((page, show, send, film, song) =>
    {
        var list = page.Part<ListView>("WorshipListItems");
        list.Items.Add(Row(page.OwnFile));
        list.Items.Add(Row(page.OwnFile));
        send("T" + song, 5);
        page.Choose(page.OwnFile, 2);
        Field(page.Form, "_soundOver").SetValue(page.Form, (page.OwnFile, new SongFormat(), 2));
        list.Items[keeps ? 1 : 2].Selected = true;
        _ = Record.Exception(() => Call(page.Form, "MoveSelectedWorshipListRows", 0));
        page.Choose(page.OwnFile, 1);
        Assert.True(keeps == page.Form.HasSound, dragged);
    });

    // MainViewModel.PlaySelectedWorshipMediaOnOutput: with the row's options, and a song's assigned file goes before one of its title.
    [Theory]
    [InlineData("a media row")]
    [InlineData("a song")]
    public void PlayOnOutputHasTheRowsOptionsAndItsOwnFile(string row) => WithShow((page, show, send) => WithOutput(() =>
    {
        var list = page.Part<ListView>("WorshipListItems");
        list.Items.Add(Row(page.OwnFile));
        page.Choose(page.OwnFile, 1, new SongFormat { MediaVolume = 30, MediaOption = 2, MediaLocation = page.OwnFile });
        if (row == "a song") (Gf.PreviewItem.Type, Gf.PreviewItem.UseDefaultFormat, list.Items[0].SubItems[1].Text) = ("T", false, "Tsong");
        list.Items[0].Selected = true;
        Call(page.Form, "CMenuWorship_PlayOnOutput_Click", list, EventArgs.Empty);
        Assert.Equal((page.OwnFile, PlayState.Running, 30), (page.Own.UnseenFile, page.Own.ClipState, page.Own.ClipVolume));
    }));

    // The slide show run a second time: the show window goes above it, and the operator's video above both (seen in the harness, a134).
    [Fact]
    public void TheVideoIsPutOverTheShowWindowThatWasPutOverTheSlides() =>
        Assert.Matches(@"KeepWindowTopMost\(Handle\);\s*FrmMain\.frmMain\?\.CoverVideo\(\);", LicenceWiringTests.Method("FrmLaunchShow", "KeepAboveSlideShow()"));

    // The operator's video is over the deck (OutputMonitorMediaPlayer's window is a topmost one): a reload that is no send, or the slide
    // show run again, leaves it there. Under Black the page's is covered. (The deck's file is not there: no PowerPoint is asked.)
    [Theory]
    [InlineData("the page", false)]
    [InlineData("play on the output monitor", false)]
    [InlineData("the page", true)]
    public void AReloadOfTheDeckLeavesTheOperatorsVideoOverIt(string by, bool black) => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        send("P" + song + ".pptx", 2);
        page.Choose(film, 1);
        _ = show.Handle;
        if (by == "the page") page.Press("_mediaPlay");
        else PlayOnOutput(page, film);
        try
        {
            Gf.Show.Black = black;
            show.Remote_SongReloaded();
            Assert.Equal((true, !black), (page.Own.Visible, IsOver(page.Own, show)));
        }
        finally { Gf.Show.Black = false; }
        page.Key(MediaKeyAction.StopPlaying);
    }));
}