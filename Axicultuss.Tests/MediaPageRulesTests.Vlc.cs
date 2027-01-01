#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Xunit;
using static Axicultus.Tests.LicenceRefusalTests;

namespace Axicultus.Tests;

// a142: a video file of the show is played by libVLC; all else, and what libVLC cannot play, by DirectShow as before.
public sealed partial class MediaPageRulesTests
{
    // The other tests look into DirectShow's graph: for them libVLC is not there, and that was told already. (TestSettingsFile calls it)
    internal static void WithoutVlc() => SetVlc(false);

    private static readonly PropertyInfo Library = typeof(VlcClip).GetProperty("Library", BindingFlags.Static | BindingFlags.NonPublic)!;
    private static object? _library; // (one for the process)

    private static void SetVlc(bool there, bool told = true)
    {
        if (there && _library == null)
        {
            VlcClip.Load();
            _library = VlcClip.Library;
            Assert.NotNull(_library); // (its files are beside the program)
        }
        Library.SetValue(null, there ? _library : null);
        var notes = (HashSet<string>)typeof(DShowLib).GetField("toldWithoutVlc", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        notes.Clear();
        if (told) notes.Add("");
    }

    private static void WithVlc(Action<Page, FrmLaunchShow, Action<string, int>, string, string> exercise) => WithFilm((page, show, send, film, song) =>
    {
        // (with one picture a second libVLC has none to show in time, and DirectShow plays the film)
        Assert.True(Until(() => { try { System.IO.File.WriteAllBytes(film, Film(60, rate: 10)); return true; } catch (System.IO.IOException) { return false; } }));
        SetVlc(true);
        try { exercise(page, show, send, film, song); }
        finally
        {
            show.MediaPlayer?.Remote_StopItem();
            page.Own.Remote_StopItem();
            SetVlc(false);
        }
    });

    [Theory]
    [InlineData(@"D:\a film.mp4", 0, true)]
    [InlineData(@"D:\a film.avi", -1, true)] // (an old "no balance")
    [InlineData(@"D:\a film.mp4", 30, false)]
    [InlineData(@"D:\a sound.wav", 0, false)]
    [InlineData("<<Capture>>5", 0, false)]
    public void AVideoFileWithoutABalanceIsForVlc(string file, int balance, bool vlc) => Assert.Equal(vlc, VlcClip.Plays(file, balance));

    private static VlcClip VlcOf(FrmLaunchMediaPlayer? player) => Get<VlcClip>(Get<DShowLib>(player, "DShowPlayer"), "vlc");
    private static LibVLCSharp.Shared.MediaPlayer PlayerOf(FrmLaunchMediaPlayer? player) => Get<LibVLCSharp.Shared.MediaPlayer>(VlcOf(player), "player");

    [Fact]
    public void AMuteIsHeardOnAVlcClipAndItsEndToo() => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        Assert.True(Until(() => PlayerOf(show.MediaPlayer).Volume == VlcClip.VolumeOf(show.MediaPlayer.ClipVolume)));
        page.Choose(film, 1);
        page.Press("_mediaMute");
        Assert.True(show.MediaPlayer.ClipMuted);
        Assert.True(Until(() => PlayerOf(show.MediaPlayer).Volume == 0));
        page.Press("_mediaMute");
        Assert.True(Until(() => PlayerOf(show.MediaPlayer).Volume == VlcClip.VolumeOf(show.MediaPlayer.ClipVolume)));
    });

    [Fact]
    public void AVlcClipSentMutedIsHeardAfterItsMute() => WithVlc((page, show, send, film, _) =>
    {
        page.Choose(film, 1);
        page.Press("_mediaMute");
        send("M" + film, 1);
        page.Refresh();
        Assert.True(show.MediaPlayer.ClipMuted);
        Assert.True(Until(() => Get<bool>(VlcOf(show.MediaPlayer), "shown")));
        Assert.True(Until(() => PlayerOf(show.MediaPlayer).Volume == 0));
        page.Press("_mediaMute");
        Assert.True(Until(() => PlayerOf(show.MediaPlayer).Volume == VlcClip.VolumeOf(show.MediaPlayer.ClipVolume)));
    });

    // It is played again for its first picture: nothing of that is heard.
    [Fact]
    public void AVlcClipThatStandsAfterItsEndIsSilentUntilItIsPlayed() => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        var clip = show.MediaPlayer;
        clip.Seek(58);
        Assert.True(Until(() => clip.ClipState == PlayState.Stopped && !Get<bool>(VlcOf(clip), "shown")));
        Assert.True(Until(() => Get<bool>(VlcOf(clip), "shown")));
        // (this film has no sound, so libVLC has no volume to tell after its stop: what is heard is measured by the harness, "mute")
        Assert.True(Get<bool>(VlcOf(clip), "stands"));
        clip.PausePlayOrRestart();
        Assert.False(Get<bool>(VlcOf(clip), "stands"));
        AssertPlays(clip, film, 0);
    });

    // libVLC's player goes only after all that was asked of it: a stop of one that is gone would end the program.
    [Fact]
    public void AVlcClipIsClosedAfterTheStopBeforeIt() => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        var (clip, player) = (VlcOf(show.MediaPlayer), PlayerOf(show.MediaPlayer));
        using var goOn = new System.Threading.ManualResetEventSlim();
        Call(clip, "Behind", (Action)(() => goOn.Wait(5000)));
        show.MediaPlayer.Remote_StopItem();
        System.Threading.Thread.Sleep(600);
        Assert.NotEqual(0, player.NativeReference);
        goOn.Set();
        Assert.True(Until(() => player.NativeReference == 0));
    });

    // Sent over while libVLC makes its first picture (there after about 0.2 s): it is closed all the same, and the clip after it has its
    // picture.
    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    [InlineData(150)]
    [InlineData(200)]
    [InlineData(250)]
    [InlineData(300)]
    public void AVlcClipClosedBeforeItsPictureLeavesTheNextOneItsOwn(int after) => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        var first = PlayerOf(show.MediaPlayer);
        var close = DateTime.Now.AddMilliseconds(after);
        Until(() => DateTime.Now >= close); // (this thread answers for its windows, as in the program)
        show.MediaPlayer.Remote_StopItem();
        send("M" + film, 2);
        Assert.NotSame(first, PlayerOf(show.MediaPlayer));
        Assert.True(Until(() => Get<bool>(VlcOf(show.MediaPlayer), "shown")));
        Assert.True(Until(() => first.NativeReference == 0));
    });

    // Its limit is over before its first picture: a clip that libVLC is at work on has a little more, once. Then DirectShow has it.
    [Fact]
    public void AVlcClipAtWorkIsWaitedForOnceMore() => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        var player = Get<DShowLib>(show.MediaPlayer, "DShowPlayer");
        var clip = VlcOf(show.MediaPlayer);
        for (var end = DateTime.Now.AddSeconds(1); PlayerOf(show.MediaPlayer).State is LibVLCSharp.Shared.VLCState.NothingSpecial && DateTime.Now < end;) System.Threading.Thread.Sleep(1);
        Call(clip, "Late");
        Assert.True(player.IsVlc);
        Call(clip, "Late");
        Assert.False(player.IsVlc);
        AssertPlays(show.MediaPlayer, film, 0);
    });

    // As loud as before: DirectShow's percent is (p/100)^1.25, libVLC's the cube.
    [Theory]
    [InlineData(100, 100)]
    [InlineData(50, 75)]
    [InlineData(1, 15)]
    [InlineData(0, 0)]
    public void ThePercentIsAsLoudAsBefore(int percent, int vlc) => Assert.Equal(vlc, VlcClip.VolumeOf(percent));

    [Fact]
    public void TheShowsVideoIsPlayedByVlcAndNothingElse() => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        var player = Get<DShowLib>(show.MediaPlayer, "DShowPlayer");
        Assert.True(player.IsVlc);
        AssertPlays(show.MediaPlayer, film, 0);
        Assert.Equal(60, show.MediaPlayer.ClipSeconds);
        page.Choose(film, 1);
        page.Press("_mediaPlay");
        Assert.Equal(PlayState.Paused, show.MediaPlayer.ClipState);
        show.MediaPlayer.Seek(30);
        Assert.Equal(30, show.MediaPlayer.ClipPosition);
        page.Press("_mediaPlay");
        AssertPlays(show.MediaPlayer, film, 30);
        show.MediaPlayer.PlayFrom(10);
        AssertPlays(show.MediaPlayer, film, 10);
        send("M" + page.OwnFile, 2);
        Assert.False(player.IsVlc || Get<DShowLib>(show.MediaPlayer, "DShowPlayer").IsVlc);
    });

    // a143: a video is sent and paused, and another one chosen. The page is the chosen one's at once, and its button plays that one in place
    // of the other, by libVLC too (DirectShow now and then played it with a black picture). The strip is the output's all the while.
    [Theory]
    [InlineData("sent")]
    [InlineData("played by the page")]
    public void TheChosenVideoHasThePageWhileAnotherIsPaused(string first) => WithVlc((page, show, send, film, _) => WithOutput(() =>
    {
        string next = film + ".next.avi";
        System.IO.File.Copy(film, next);
        try
        {
            page.Choose(film, 1);
            if (first == "sent") send("M" + film, 1); else page.Press("_mediaPlay");
            var clip = first == "sent" ? show.MediaPlayer : page.Own;
            Assert.True(Until(() => Get<bool>(VlcOf(clip), "shown")));
            page.Press("_mediaPlay");
            Assert.Equal((film, PlayState.Paused), (page.Text("_mediaFile"), clip.ClipState));
            page.Choose(next, 2);
            Assert.Equal((next, Word("MediaStateReady"), false), (page.Text("_mediaFile"), page.Text("_mediaStatus"), page.On("_mediaStop")));
            Assert.Equal((film, PlayState.Paused), (clip.ClipFile, clip.ClipState));
            page.Choose(film, 1);
            Assert.Equal((film, true), (page.Text("_mediaFile"), page.On("_mediaStop")));
            page.Choose(next, 2);
            page.Press("_mediaPlay");
            Assert.Equal((next, PlayState.Running, true), (page.Own.ClipFile, page.Own.ClipState, Get<DShowLib>(page.Own, "DShowPlayer").IsVlc));
            Assert.True(Until(() => Get<bool>(VlcOf(page.Own), "shown")));
            Assert.Null(show.MediaPlayer);
            Assert.Equal((next, true), (page.Text("_mediaFile"), page.On("_mediaStop")));
        }
        finally
        {
            page.Form.StopMediaPlayer();
            Until(() => { try { System.IO.File.Delete(next); return true; } catch (System.IO.IOException) { return false; } });
        }
    }));

    // a143: DirectShow cannot go on with what libVLC played: it broke off, and no black window stays on the output.
    [Fact]
    public void ABalanceOnAVideoThatDirectShowCannotOpenTakesItsWindowDown() => WithVlc((page, show, send, film, _) => WithOutput(() =>
    {
        try
        {
            page.Choose(film, 1);
            page.Press("_mediaPlay");
            var own = page.Own;
            Assert.True(Until(() => Get<bool>(VlcOf(own), "shown")));
            Get<DShowLib>(own, "DShowPlayer").newFilename = film + ".gone.avi";
            bool broke = false, over = false;
            own.BrokeOff += (_, _) => broke = true; // (the operator is told)
            own.VideoEnded += (_, _) => over = true; // (the window goes)
            own.SetClipBalance(40);
            Assert.True(Until(() => broke && over));
            Assert.False(own.PlayingOrPaused);
        }
        finally { page.Form.StopMediaPlayer(); }
    }));

    // Bit 2 of the row's media options is its repeat.
    private static void SendRepeating(Action<string, int> send, string film, bool repeats)
    {
        _songMedium = repeats ? "54=2>" : "";
        try { send("M" + film, 1); }
        finally { _songMedium = ""; }
    }

    private static LibVLCSharp.Shared.VLCState StateOf(FrmLaunchMediaPlayer clip) => PlayerOf(clip).State;

    // libVLC goes round by itself when it was told of the repeat at the clip's start: the same play goes on. One that was not told is
    // started anew at its first end and goes round from then on. Nothing is told, and the sound stays as it was.
    [Theory]
    [InlineData("in the row")]
    [InlineData("in the row, from a place")]
    [InlineData("on the page before the send")]
    [InlineData("while it plays")]
    public void AVlcClipThatRepeatsStaysWithVlc(string set) => WithVlc((page, show, send, film, _) =>
    {
        bool row = set.StartsWith("in the row");
        page.Choose(film, 1, new SongFormat { MediaRepeat = row ? 1 : 0 });
        if (set == "on the page before the send") page.Press("_mediaRepeat");
        SendRepeating(send, film, row);
        page.Refresh();
        var clip = show.MediaPlayer;
        var player = Get<DShowLib>(clip, "DShowPlayer");
        if (set == "in the row, from a place") clip.Remote_PlayItem(30);
        if (set == "while it plays") page.Press("_mediaRepeat");
        page.Press("_mediaMute");
        clip.SetClipVolume(30);
        Assert.True(player.IsVlc && clip.ClipRepeats);
        var vlc = VlcOf(clip);
        int first = Get<int>(vlc, "run"), ends = 0;
        player.ClipEnded += (_, _) => ends++;
        Assert.Empty(Told(() =>
        {
            for (int round = 1; round <= 3; round++)
            {
                Assert.True(Until(() => Get<bool>(vlc, "shown") && clip.ClipPlace > 0));
                clip.Seek(58);
                Assert.True(Until(() => clip.ClipPlace > 58.2));
                double place = 60;
                Assert.True(Until(() => (place = clip.ClipPlace) < 50));
                Assert.InRange(place, 0, 0.1); // (at once: libVLC's own clock says it up to half a second later)
                Assert.True(Until(() => clip.ClipPlace is > 0.3 and < 5)); // (it runs on, from its start)
            }
        }));
        Assert.Equal((first + (set == "in the row" ? 0 : 1), 0), (Get<int>(vlc, "run"), ends));
        Assert.Same(vlc, VlcOf(clip));
        Assert.Equal((PlayState.Running, 30, true, true), (clip.ClipState, clip.ClipVolume, clip.ClipMuted, clip.ClipRepeats));
    });

    // The repeat switched off while libVLC goes round by itself: at its next end the clip stands on its first picture, silent, told once.
    // Set late in its last second, it is played from there first; set at the very end it goes round while that place is still being set.
    [Theory]
    [InlineData(58, 1000)]
    [InlineData(59.6, 100)]
    [InlineData(60, 0)]
    public void AVlcClipThatNoLongerRepeatsEndsWhereItGoesRound(double late, int notBefore) => WithVlc((page, show, send, film, _) =>
    {
        SendRepeating(send, film, repeats: true);
        var clip = show.MediaPlayer;
        var player = Get<DShowLib>(clip, "DShowPlayer");
        var vlc = VlcOf(clip);
        int ends = 0;
        player.ClipEnded += (_, _) => ends++;
        Assert.True(clip.ClipRepeats && Until(() => clip.ClipPlace > 0));
        clip.ToggleRepeat();
        // A place set back from late in the clip is no end.
        clip.Seek(50);
        Assert.True(Until(() => clip.ClipPlace > 50.2));
        clip.Seek(5);
        Assert.True(Until(() => clip.ClipPlace is > 5.5 and < 20));
        Assert.Equal(0, ends);
        var since = System.Diagnostics.Stopwatch.StartNew();
        clip.Seek(late);
        Assert.True(Until(() => clip.ClipState == PlayState.Stopped));
        Assert.InRange(since.ElapsedMilliseconds, notBefore, 5000);
        Assert.True(Until(() => StateOf(clip) == LibVLCSharp.Shared.VLCState.Paused));
        Assert.Equal((1, true, true, 1), (ends, player.IsVlc, Get<bool>(vlc, "stands"), Get<int>(vlc, "run")));
        for (var wait = DateTime.Now.AddMilliseconds(700); DateTime.Now < wait;) { Application.DoEvents(); System.Threading.Thread.Sleep(5); }
        Assert.Equal((1, 0, PlayState.Stopped), (ends, clip.ClipPosition, clip.ClipState));
        clip.PausePlayOrRestart();
        Assert.False(Get<bool>(vlc, "stands"));
        AssertPlays(clip, film, 0);
        Assert.True(Until(() => clip.ClipPlace > 0.5));
    });

    // What libVLC tells, one after the other: only an emptied buffer near the end, or the clock's fall to the start, is a round.
    [Fact]
    public void AnEmptiedBufferIsARoundOnlyAtTheClipsEnd() => WithVlc((page, show, send, film, _) =>
    {
        using var clip = VlcClip.Open(film, show);
        int rounds = 0;
        clip.Over += end => rounds += end ? 1 : 100;
        Set("loops");
        void Set(string flag) => typeof(VlcClip).GetField(flag, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(clip, true);
        void Clock(double seconds) => Call(clip, "ClockTold", seconds);
        void Emptied(int expected)
        {
            for (int i = 0; i < 3; i++) Call(clip, "BufferEmptied"); // (libVLC says it more than once)
            Application.DoEvents();
            Assert.Equal(expected, rounds);
        }
        void Later() => System.Threading.Thread.Sleep(300);

        Emptied(0); // (its start)
        Clock(45);
        Emptied(0); // (the drive stalled)
        Clock(59.6);
        Emptied(1);
        Assert.Equal(0, clip.Place);
        // The place set empties the buffer itself; the round after it counts.
        clip.Place = 59.8;
        Emptied(1);
        Assert.Equal(59.8, clip.Place);
        Later();
        Emptied(2);
        // So near the end that both come together: the clock tells of the round.
        clip.Place = 60;
        Emptied(2);
        Later();
        Clock(0.4);
        Emptied(3);
        // Set back from the end, with one more word of the clock from before it.
        Clock(59.9);
        clip.Place = 5;
        Clock(59.9);
        Emptied(3);
        Later();
        Clock(5.3);
        Emptied(3);
        // Paused in the moment of the round.
        Clock(59.9);
        Set("held");
        Emptied(4);
        // A file shorter than it says.
        Clock(20);
        Clock(0.4);
        Emptied(5);
    });

    // Paused as its last picture goes: it is started anew for its repeat, and waits there.
    [Fact]
    public void AVlcClipPausedAtItsEndIsStillPausedInItsNextRound() => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        var clip = show.MediaPlayer;
        clip.ToggleRepeat();
        clip.Seek(59);
        Assert.True(Until(() => clip.ClipPlace > 59.2));
        // (this thread is held to the end, so the program has not heard of it yet when the pause comes)
        for (var end = DateTime.Now.AddSeconds(8); StateOf(clip) != LibVLCSharp.Shared.VLCState.Ended && DateTime.Now < end;) System.Threading.Thread.Sleep(5);
        Assert.Equal((LibVLCSharp.Shared.VLCState.Ended, 1), (StateOf(clip), Get<int>(VlcOf(clip), "run")));
        clip.Remote_PauseItem();
        Assert.True(Until(() => Get<int>(VlcOf(clip), "run") == 2 && StateOf(clip) == LibVLCSharp.Shared.VLCState.Paused));
        Assert.Equal((PlayState.Paused, 0), (clip.ClipState, clip.ClipPosition));
    });

    // The sound is set before the graph runs: a muted clip was heard for a moment.
    [Theory]
    [InlineData("sent")]
    [InlineData("played again after its stop")]
    public void AMutedClipIsMutedBeforeItsGraphRuns(string how) => WithShow((page, show, send) =>
    {
        send("M" + page.LiveFile, 1);
        var clip = show.MediaPlayer;
        var player = Get<DShowLib>(clip, "DShowPlayer");
        var volumes = new List<int>();
        player.ForeColorChanged += (_, _) =>
        {
            if (player.currentState != PlayState.Running) return;
            ((DirectShowLib.IBasicAudio)Get<object>(player, "basicAudio")).get_Volume(out int volume);
            volumes.Add(volume);
        };
        if (how == "sent")
        {
            Gf.LiveItem.Format.MediaMute = 1;
            clip.Remote_PlayItem();
        }
        else
        {
            clip.ToggleStandaloneMute();
            clip.Remote_StopItem();
            clip.PausePlayOrRestart();
        }
        Assert.Equal(-10000, Assert.Single(volumes));
    });

    [Fact]
    public void AVlcClipThatEndsStandsOnItsFirstPicture() => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        var clip = show.MediaPlayer;
        var player = Get<DShowLib>(clip, "DShowPlayer");
        clip.Seek(58);
        Assert.True(Until(() => clip.ClipState == PlayState.Stopped));
        Assert.True(player.IsVlc);
        Assert.Equal((0, true), (clip.ClipPosition, clip.Visible));
        clip.PausePlayOrRestart();
        AssertPlays(clip, film, 0);
    });

    // The balance is DirectShow's: the clip goes on there, from its place and as it was.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ABalanceGivenToAVlcClipTakesItToDirectShow(bool paused) => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        var clip = show.MediaPlayer;
        Assert.True(Get<DShowLib>(clip, "DShowPlayer").IsVlc);
        clip.Seek(20);
        if (paused) clip.Remote_PauseItem();
        clip.SetClipBalance(40);
        Assert.False(Get<DShowLib>(clip, "DShowPlayer").IsVlc);
        Assert.Equal(paused ? PlayState.Paused : PlayState.Running, clip.ClipState);
        Assert.InRange(clip.ClipPosition, 19, 21);
    });

    [Fact]
    public void WithoutVlcTheShowsVideoIsPlayedAsBeforeAndToldOnce() => WithFilm((page, show, send, film, _) =>
    {
        SetVlc(false, told: false);
        string words = UiText.Format(nameof(FrmMain), "MediaWithoutVlc", System.IO.Path.GetFileName(film));
        Assert.Equal([words], Told(() => send("M" + film, 1)));
        AssertPlays(show.MediaPlayer, film, 0);
        Assert.False(Get<DShowLib>(show.MediaPlayer, "DShowPlayer").IsVlc);
        send("M" + page.OwnFile, 2);
        Assert.Empty(Told(() => send("M" + film, 1)));
    });
}