#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Axicultus.Captions;
using Axicultus.Module;
using Axicultus.Util;
using DirectShowLib;
using Xunit;
using static Axicultus.Tests.LicenceRefusalTests;
using SwInput = System.Windows.Input;

namespace Axicultus.Tests;

// a141, round 6: a camera over the show's end and under a deck, a file that cannot be opened, the page's video under Black, a live
// video that nobody loaded, an item as long as its clip, and the words at a send with no show. As Axicultus.
public sealed partial class MediaPageRulesTests
{
    [DllImport("user32.dll")]
    private static extern nint GetWindow(nint window, uint which);

    private static bool IsOver(Form upper, Form lower)
    {
        for (nint at = upper.Handle; at != 0; at = GetWindow(at, 2)) if (at == lower.Handle) return true;
        return false;
    }

    // The show's end as the main form runs it, without the windows and PowerPoint it tidies up.
    private static void EndShow(Page page, FrmLaunchShow show)
    {
        show.Remote_StopShow();
        show.Remote_StopShow(); // (its clean-up closes the player once more)
        Gf.Show.Running = false;
        page.Form.CloseMediaPlayer();
        page.Refresh();
    }

    private static bool CameraLit(Page page) => page.Part<ToolStripMenuItem>("_liveCameraMenu").Checked;

    // MainViewModel.EndMediaWithTheShow leaves a camera alone: its switch stays lit, and the next output window shows it again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ARowsCameraStaysOnOverTheShowsEndAndIsInTheNextShow(bool held) => WithFilm((page, show, send, film, song) =>
    {
        PlayCameraRow(page, show, send);
        show.MediaPlayer.SetClipVolume(35);
        show.MediaPlayer.SetClipBalance(20);
        show.ToggleLiveVideoMute();
        if (held) show.MediaPlayer.Remote_PausePlayItem();
        send("T" + song, 2);
        EndShow(page, show);
        page.Choose(film, 3); // (MainViewModel.LoadSelectedMedia: one that plays or is paused is left alone)
        Assert.Equal((true, null), (CameraLit(page), show.MediaPlayer));

        Gf.Show.Running = true;
        Call(show, "OpenKeptCamera");
        send("T" + song, 2);
        Assert.Equal(("<<Capture>>5", held ? PlayState.Paused : PlayState.Running, true), (show.MediaPlayer?.ClipFile, show.MediaPlayer?.ClipState, show.MediaPlayer?.Visible));
        Assert.Equal((35, 20, true), (show.MediaPlayer!.ClipVolume, show.MediaPlayer.ClipBalance, show.MediaPlayer.ClipMuted));
        Assert.True(CameraLit(page) && Gf.LiveItem.Format.MediaTransparent);
        send("M" + film, 3); // (a media row takes its place, as in the show before)
        AssertPlays(show.MediaPlayer, film, 0);
        EndShow(page, show);
        Assert.False(CameraLit(page));
    });

    // ToggleOutputCamera and MediaPlaybackService.Load: one press of its switch ends it, and so does a clip the operator plays.
    [Theory]
    [InlineData("its switch")]
    [InlineData("the captions' OBS switch")]
    [InlineData("a video")]
    [InlineData("a sound")]
    public void ACameraThatStayedOnEndsWithItsSwitchOrAnotherClip(string by) => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        PlayCameraRow(page, show, send);
        EndShow(page, show);
        Assert.True(CameraLit(page));
        Assert.Equal(false, typeof(FrmMain).GetMethod("PlaySoundRow", Hidden)!.Invoke(page.Form, [page.OwnFile])); // (a sound row's double click leaves the camera alone, as in the show)
        if (by == "its switch") page.Form.ToggleLiveCamera();
        else if (by.StartsWith("the captions")) ((ICaptionCommands)page.Form).StopLiveCamera();
        else PlayOnOutput(page, by == "a video" ? film : page.OwnFile);
        page.Refresh();
        Assert.False(CameraLit(page) || Gf.ShowLiveCam);
        Gf.Show.Running = true;
        Call(show, "OpenKeptCamera");
        Assert.Null(show.MediaPlayer);
    }));

    // The same for the switch's camera: the show's end leaves the switch as it is, and a show begins with the camera that is on.
    [Fact]
    public void TheShowsEndLeavesTheCamerasSwitchAlone()
    {
        Assert.DoesNotMatch(@"ShowLiveCam\s*=[^=]", LicenceWiringTests.Method("FrmLaunchShow", "FormClosingCleanup()"));
        string start = LicenceWiringTests.Method("FrmLaunchShow", "InitForm()");
        Assert.InRange(start.IndexOf("OpenKeptCamera();", StringComparison.Ordinal), 1, start.IndexOf("LoadItem(", StringComparison.Ordinal));
        Assert.Contains("CloseMediaOfTheShow();", LicenceWiringTests.Method("FrmLaunchShow", "FormClosingCleanup()"));
    }

    // SentMedia.ASongSentAfterACameraRow_LeavesTheCameraOn, with a deck between them (its file is not there: no PowerPoint is asked).
    [Fact]
    public void ADeckCoversARowsCameraAndTheNextSongShowsItAgain() => WithFilm((page, show, send, _, song) =>
    {
        PlayCameraRow(page, show, send);
        var camera = show.MediaPlayer;
        send("P" + song + ".pptx", 2);
        Assert.Equal((camera, PlayState.Running, false), (show.MediaPlayer, camera.ClipState, camera.Visible));
        Assert.True(CameraLit(page));
        send("T" + song, 3);
        Assert.Equal((camera, PlayState.Running, true, true), (show.MediaPlayer, camera.ClipState, camera.Visible, Gf.LiveItem.Format.MediaTransparent));
    });

    // MediaPlaybackService.Load: what the operator plays has the one player also when it then cannot be opened, and the status line says so.
    [Theory]
    [InlineData("the live camera", ".mp4")]
    [InlineData("the live camera", ".broken.wav")]
    [InlineData("a row's camera", ".mp4")]
    [InlineData("the live video", ".mp4")]
    [InlineData("the live camera", ".gone.mp4")]
    public void AFileThatCannotBeOpenedTakesThePlayerAndIsToldInTheStatusLine(string on, string extension) => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        bool missing = extension == ".gone.mp4";
        string broken = page.OwnFile + extension;
        if (!missing) File.WriteAllText(broken, "nothing to play");
        try
        {
            if (on == "a row's camera") PlayCameraRow(page, show, send);
            else send(on == "the live video" ? "M" + film : "T" + song, 2);
            page.Choose(broken, 4);
            if (on == "the live camera") SwitchCamera(show, true);
            var told = Told(() =>
            {
                if (missing) page.Press("_mediaPlay"); // (its button asks for the file first)
                else PlayOnOutput(page, broken);
            });
            page.Refresh();
            Assert.Contains(broken, Assert.Single(told));
            Assert.Equal(missing, CameraLit(page) || Gf.ShowLiveCam);
            Assert.Equal((null, false, false), (show.MediaPlayer, page.Own.InUse, page.Own.Visible));
            if (!missing) Assert.StartsWith(UiTextStart("MediaStateFailed"), told[0]);
        }
        finally { File.Delete(broken); }
    }));

    private static string UiTextStart(string key) => Word(key).Split('{')[0];

    // MainViewModel.IsVideoOnScreen: Black covers a clip in the output window (the page's), and its keys are the show's then; "play on the
    // output monitor" has a window of its own over the slides: neither.
    [Theory]
    [InlineData("the page", "before")]
    [InlineData("the page", "under it")]
    [InlineData("play on the output monitor", "before")]
    [InlineData("play on the output monitor", "under it")]
    public void ABlackScreenCoversThePagesVideo(string by, string when) => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        send("T" + song, 2);
        page.Choose(film, 1);
        _ = show.Handle;
        show.TopMost = true;
        void Black(bool on)
        {
            Gf.OutputItem.CurSlide = Gf.LiveItem.CurSlide = 0; // (nothing to draw here)
            page.Form.LiveBlack(on);
        }
        bool HasKeys() => page.Form.GlobalHookTakes(SwInput.Key.Space, SwInput.ModifierKeys.None);
        bool covered = by == "the page";
        try
        {
            if (when == "under it") Black(true);
            if (covered) page.Press("_mediaPlay");
            else PlayOnOutput(page, film);
            if (when == "before")
            {
                Assert.Equal((true, true), (HasKeys(), IsOver(page.Own, show)));
                Black(true);
            }
            Assert.Equal((!covered, !covered), (HasKeys(), IsOver(page.Own, show)));
            AssertPlays(page.Own, film, 0);
            Black(false);
            Assert.Equal((true, true), (HasKeys(), IsOver(page.Own, show)));
            Black(true);
            page.Refresh();
            page.Press("_mediaStop"); // (the page's own buttons go on working)
            Assert.False(page.Own.InUse || page.Own.Visible);
        }
        finally { Gf.Show.Black = false; }
    }));

    // MainViewModel.LoadSelectedMediaAgain and IsLiveItemsOwnClip: the player that became empty takes the chosen media row; when that is the
    // live video's, Space and Enter play it. Esc is the show's: nothing plays.
    [Theory]
    [InlineData("the live row", true)]
    [InlineData("another row", false)]
    [InlineData("the live row, black", false)]
    [InlineData("the live row, the operator's clip in play", false)]
    [InlineData("the live row, its file is gone", false)]
    public void SpacePlaysAVideoSentUnderTheCameraOnceItIsOffWhileItsRowIsChosen(string chosen, bool plays) => WithFilm((page, show, send, film, song) =>
    {
        var shown = typeof(FrmMain).GetProperty("LiveVideoShown", Hidden)!;
        bool Shown() => (bool)shown.GetValue(page.Form)!;
        send("T" + song, 2);
        SwitchCamera(show, true);
        page.Choose(film, 1);
        send("M" + film, 1);
        Assert.False(Shown());
        SwitchCamera(show, false);
        if (chosen == "another row") page.Choose(page.LiveFile, 2);
        page.Refresh();
        if (chosen.EndsWith("in play")) page.Own.PlayStandaloneFile(page.OwnFile, unseen: true);
        string away = film + ".away";
        try
        {
            if (chosen.EndsWith("gone"))
            {
                Assert.True(Until(() => page.On("_mediaBar"))); // (its length was read: nobody holds the file)
                File.Move(film, away);
                page.Choose(page.LiveFile, 2);
                page.Choose(film, 1);
                Assert.True(Until(() => !page.On("_mediaPlay")));
            }
            Gf.Show.Black = chosen.EndsWith("black");
            Assert.Equal((plays, null), (Shown(), show.MediaPlayer));
            Assert.False((bool)typeof(FrmMain).GetProperty("LiveVideoPlaying", Hidden)!.GetValue(page.Form)!); // (Esc)
            page.Key(MediaKeyAction.StopPlaying);
            Assert.Null(show.MediaPlayer);
            page.Key(MediaKeyAction.Mute);
            page.Key(MediaKeyAction.PausePlay);
            if (!plays)
            {
                Assert.Null(show.MediaPlayer);
                return;
            }
            AssertPlays(show.MediaPlayer, film, 0);
            Assert.Equal((true, true), (show.MediaPlayer.Visible, show.MediaPlayer.ClipMuted));
        }
        finally
        {
            Gf.Show.Black = false;
            if (File.Exists(away)) File.Move(away, film);
        }
    });

    // Axicultus has no item as long as its clip. Until the film is started the item keeps the time of its slides, so the order goes on by
    // itself; from its start on the item is as long as the film.
    [Fact]
    public void AnItemAsLongAsItsFilmTakesTheFilmsLengthWhenItIsStarted() => WithRotation("2;0;0;»5;", (page, show, films, send, tick) =>
    {
        send(1);
        Assert.Equal((false, 15), (Gf.Show.MediaRotates, Gf.LiveItem.RotateTotal));
        page.Press("_stripPlay");
        AssertPlays(show.MediaPlayer, films[0], 0);
        Assert.Equal((true, 60, false), (Gf.Show.MediaRotates, Gf.LiveItem.RotateTotal, show.MediaPlayer.ClipRepeats));
        Seek(show.MediaPlayer, 20);
        page.Refresh();
        page.Press("_stripPlay"); // (paused it waits, as one whose length is written down)
        tick();
        Assert.Equal(1, Gf.LiveItem.CurItemNo);
        page.Press("_stripPlay");
        Assert.True(Gf.Show.MediaRotates);
        show.StopLiveVideo();
        tick();
        Assert.Equal((2, 15), (Gf.LiveItem.CurItemNo, Gf.LiveItem.RotateTotal));
        tick(); // (nobody starts the second film: it does not hang)
        Assert.Equal(1, Gf.LiveItem.CurItemNo);
    });

    // A film that cannot be played leaves the item the time it had.
    [Fact]
    public void AnItemAsLongAsItsFilmKeepsItsTimeWhenTheFilmIsGone() => WithRotation("2;0;0;»5;", (page, show, films, send, tick) =>
    {
        send(1);
        File.WriteAllText(films[0], "nothing to play");
        page.Press("_stripPlay");
        Assert.Equal((false, 15), (Gf.Show.MediaRotates, Gf.LiveItem.RotateTotal));
        tick();
        Assert.Equal(2, Gf.LiveItem.CurItemNo);
    });

    // MainViewModel: OutputReady, OutputReadyNextPreview.
    [Theory]
    [InlineData(null, "송출 준비: 주의 기도")]
    [InlineData("성찬", "송출 준비: 주의 기도 / 미리보기 다음: 성찬")]
    public void ASendWithNoShowIsToldInTheStatusBar(string? next, string text) => WithPage(page =>
    {
        Gf.Show.Running = false;
        (Gf.OutputItem.ItemID, Gf.OutputItem.Type, Gf.OutputItem.Title) = ("1", "D", "주의 기도");
        var pane = page.Part<StatusStrip>("statusStripMain").Items[2];
        Call(page.Form, "TellReady", next ?? "");
        Assert.Equal(text, pane.Text);
        page.Choose(page.OwnFile, 1);
        page.Press("_mediaPlay");
        Assert.StartsWith(text + " - ", pane.Text); // (the sound that plays is told beside it, as beside the item's place)
        Gf.Show.Running = true;
        Call(page.Form, "SetStatusBarMediaTimings");
        Assert.DoesNotContain(text, pane.Text); // (the show started: it is ready no more)
    });

    [Theory]
    [InlineData("FrmMain.Show", "btnToOutput_Click(", "TellReady();")]
    [InlineData("FrmMain.Show", "btnToOutputMoveNext_Click(", "TellReady(")]
    [InlineData("FrmMain.Show", "void MoveToOutputItem(", "TellReady();")]
    [InlineData("KeyboardActionHandler", "case Keys.F7 ", "TellReady();")]
    [InlineData("KeyboardActionHandler", "case Keys.F8 ", "TellReady();")]
    [InlineData("FrmMain.Captions", "ICaptionCommands.SendPickedToOutput()", "TellReady();")]
    public void EachSendWithNoShowTellsIt(string file, string method, string call)
    {
        string source = File.ReadAllText(Path.Combine(CompactScaleTests.RepoRoot(), "Axicultuss", "Forms", file + ".cs"));
        int at = source.IndexOf(method, StringComparison.Ordinal);
        Assert.InRange(source.IndexOf(call, at, StringComparison.Ordinal), at, source.IndexOf(method[0] == 'c' ? "break;" : "\n    }", at, StringComparison.Ordinal));
    }
}
