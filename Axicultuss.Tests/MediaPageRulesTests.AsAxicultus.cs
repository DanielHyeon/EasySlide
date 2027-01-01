#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using DirectShowLib;
using Xunit;
using static Axicultus.Tests.LicenceRefusalTests;

namespace Axicultus.Tests;

// a141, round 4: what Axicultuss does as Axicultus does it (one player there, two here). Each test names the rule's test there.
public sealed partial class MediaPageRulesTests
{
    // An uncompressed film of white pictures, one a second: every Windows plays it.
    private static byte[] Film(int seconds, int side = 32, int rate = 1)
    {
        seconds *= rate; // (its pictures, from here on)
        int size = side * side * 3;
        using var file = new MemoryStream();
        using var b = new BinaryWriter(file);
        void Text(string text) => b.Write(System.Text.Encoding.ASCII.GetBytes(text));
        void Numbers(params int[] numbers) { foreach (int number in numbers) b.Write(number); }
        int movi = 4 + seconds * (8 + size), hdrl = 4 + 8 + 56 + 8 + 4 + 8 + 56 + 8 + 40;
        Text("RIFF"); Numbers(4 + 8 + hdrl + 8 + movi + 8 + 16 * seconds); Text("AVI LIST"); Numbers(hdrl);
        Text("hdrlavih"); Numbers(56, 1000000 / rate, size * rate, 0, 0x10, seconds, 0, 1, size, side, side, 0, 0, 0, 0);
        Text("LIST"); Numbers(4 + 8 + 56 + 8 + 40); Text("strlstrh"); Numbers(56); Text("vidsDIB "); Numbers(0, 0, 0, 1, rate, 0, seconds, size, -1, size, 0, side | side << 16);
        Text("strf"); Numbers(40, 40, side, side, 1 | 24 << 16, 0, size, 0, 0, 0, 0);
        Text("LIST"); Numbers(movi); Text("movi");
        var white = new byte[size];
        Array.Fill(white, (byte)255);
        for (int i = 0; i < seconds; i++) { Text("00db"); Numbers(size); b.Write(white); }
        Text("idx1"); Numbers(16 * seconds);
        for (int i = 0; i < seconds; i++) { Text("00db"); Numbers(0x10, 4 + i * (8 + size), size); }
        b.Flush();
        return file.ToArray();
    }

    // A show with a video file (60 s) and a song's text file; the video's row is in the list.
    private static void WithFilm(Action<Page, FrmLaunchShow, Action<string, int>, string, string> exercise) => WithShow((page, show, send) =>
    {
        string film = page.OwnFile + ".avi", song = page.OwnFile + ".txt";
        Gf.MediaFileExtensions.Add(new() { Extension = ".avi", TypeName = nameof(MediaBackgroundStyle.Video) });
        File.WriteAllBytes(film, Film(60));
        File.WriteAllText(song, "a song");
        var list = page.Part<ListView>("WorshipListItems");
        list.Items.Add(Row(film));
        _ = list.Handle;
        try { exercise(page, show, send, film, song); }
        finally
        {
            _songMedium = "";
            Gf.ShowLiveCam = false;
            show.MediaPlayer?.Remote_StopItem();
            page.Own.Remote_StopItem();
            page.Own.Hide();
            Until(() => Get<object>(page.Form, "_lengths") is not { } lengths || Get<HashSet<string>>(lengths, "_reading").Count == 0);
            File.Delete(film);
            File.Delete(song);
            page.Other.Focus();
        }
    });

    private static void AssertPlays(FrmLaunchMediaPlayer? player, string file, int place)
    {
        Assert.Equal((file, PlayState.Running), (player?.ClipFile, player?.ClipState));
        Assert.InRange(player!.ClipPosition, place, place + 2);
    }

    // (a seek in the first milliseconds of a play can end this short film at once: DirectShow under load)
    private static void Seek(FrmLaunchMediaPlayer player, int seconds)
    {
        Until(() => player.ClipPlace > 0);
        player.Seek(seconds);
        // (nor may it be paused in the first milliseconds after the seek: with one picture a second it is at its end when it goes on)
        Until(() => player.ClipPlace > seconds + 0.25);
    }

    private static bool StripShown(Page page) => page.Part<Control>("_mediaStrip").Visible;
    private static string Strip(Page page) => StripShown(page) ? page.Text("_stripStatus") : "";
    private static string Ready(string file) => Word("MediaStripReady") + " | " + Path.GetFileName(file);
    private static bool ShowsPause(Page page, string button) => page.Part<Control>(button).Tag is ValueTuple<string, string> { Item1: "pause_circle" };

    private static void PausedAt20(Page page, FrmLaunchShow show, Action<string, int> send, string film)
    {
        page.Choose(film, 1);
        send("M" + film, 1);
        Seek(show.MediaPlayer, 20);
        show.MediaPlayer.Remote_PausePlayItem();
        page.Refresh();
        Assert.Equal((PlayState.Paused, 20), (show.MediaPlayer.ClipState, show.MediaPlayer.ClipPosition));
    }

    // ---- a clip that comes back (SentMedia.AVideoRowThatComesBack_PlaysAtOnce, APausedVideoRow_ThatComesBackFromTheGapScreen_Plays) ----

    [Theory]
    [InlineData("paused", "song", 20)]
    [InlineData("paused", "song with a video of its own", 20)]
    [InlineData("paused", "gap", 20)]
    [InlineData("stopped", "song", 0)]
    [InlineData("stopped and moved", "song", 30)]
    [InlineData("plays", "song", 0)]
    public void AVideoRowThatComesBackPlaysAtOnce(string clip, string between, int place) => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(film, 1);
        send("M" + film, 1);
        Seek(show.MediaPlayer, 20);
        if (clip == "paused") show.MediaPlayer.Remote_PausePlayItem();
        if (clip.StartsWith("stopped")) show.StopLiveVideo();
        page.Refresh();
        if (clip == "stopped and moved") page.Drag("_mediaBar", 0.5);
        if (between == "gap")
        {
            Gf.OutputItem.Type = "G";
            _ = Record.Exception(show.Remote_SongJumpTo);
        }
        else
        {
            if (between != "song") _songMedium = $"50=2>51={page.LiveFile}>";
            send("T" + song, 2);
            _songMedium = "";
        }
        page.Refresh();
        Assert.Null(show.MediaPlayer); // (nothing of it is seen or heard)
        send("M" + film, 1);
        AssertPlays(show.MediaPlayer, film, place);
    });

    [Theory]
    [InlineData("another media row is chosen", 0)]
    [InlineData("another media row was chosen before", 20)]
    [InlineData("a sound plays", 0)]
    [InlineData("the song's medium plays", 0)]
    [InlineData("a sound row is sent", 0)]
    [InlineData("a video row is sent", 0)]
    [InlineData("the show ends", 0)]
    [InlineData("its row is deleted", 0)]
    [InlineData("stopped on its page", 0)]
    [InlineData("a format changes", 20)]
    public void WhatTakesThePlayerDropsAClipThatWasSetAside(string what, int place) => WithFilm((page, show, send, film, song) =>
    {
        PausedAt20(page, show, send, film);
        if (what.EndsWith("chosen before")) page.Choose(page.OwnFile, 7);
        if (what == "the song's medium plays") _songMedium = $"50=2>51={page.LiveFile}>";
        send("T" + song, 2);
        switch (what)
        {
            case "another media row is chosen": page.Choose(page.OwnFile, 7); page.Choose(film, 1); break;
            case "a sound plays": Assert.Equal(true, typeof(FrmMain).GetMethod("PlaySoundRow", Hidden)!.Invoke(page.Form, [page.OwnFile])); page.Own.Remote_StopItem(); break;
            case "the song's medium plays": page.Press("_stripPlay"); break;
            case "a sound row is sent": send("M" + page.LiveFile, 5); break;
            case "a video row is sent":
                File.Copy(film, film + ".avi");
                send("M" + film + ".avi", 5);
                break;
            case "the show ends":
                Gf.Show.Running = false;
                page.Form.CloseMediaPlayer();
                Gf.Show.Running = true;
                break;
            case "its row is deleted":
                page.Part<ListView>("WorshipListItems").Items.Clear();
                page.Refresh();
                break;
            case "stopped on its page": page.Press("_mediaStop"); break;
            case "a format changes": ChangeAFormat(page); break;
        }
        _songMedium = "";
        send("M" + film, 1);
        AssertPlays(show.MediaPlayer, film, place);
        send("T" + song, 2);
        File.Delete(film + ".avi");
    });

    // (AVideoRowThatComesBack..., its page meanwhile: the clip is still in Axicultus' player)
    [Fact]
    public void AClipThatWasSetAsideHasThePageOfItsRow() => WithFilm((page, show, send, film, song) =>
    {
        PausedAt20(page, show, send, film);
        send("T" + song, 2);
        Assert.True(Until(() => page.On("_mediaBar")));
        Assert.Equal((Word("MediaStatePaused"), "00:20 / 01:00", true), (page.Text("_mediaStatus"), page.Text("_mediaTime"), page.On("_mediaStop")));
        Assert.False(StripShown(page));
        page.Drag("_mediaBar", 0.5);
        Assert.Equal((Word("MediaStatePaused"), "00:30 / 01:00"), (page.Text("_mediaStatus"), page.Text("_mediaTime")));
        send("M" + film, 1);
        AssertPlays(show.MediaPlayer, film, 30);

        show.MediaPlayer.Remote_PausePlayItem();
        send("T" + song, 2);
        page.Press("_mediaStop");
        Assert.Equal((Word("MediaStateReady"), 0.0, false), (page.Text("_mediaStatus"), page.Slider("_mediaBar").Value, page.On("_mediaStop")));
    });

    // ---- the same file again (SentMedia.TheFilesOtherRow_..., MediaRow.NextRowGoesLiveWithTheSameClip_...) ----

    [Theory]
    [InlineData("plays", 20)]
    [InlineData("paused", 20)]
    [InlineData("stopped", 0)]
    [InlineData("stopped and moved", 30)]
    public void AnotherRowOfTheLiveFilePlaysOnWithItsOwnOptions(string clip, int place) => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(film, 1);
        send("M" + film, 1);
        var player = show.MediaPlayer;
        Seek(player, 20);
        if (clip == "paused") player.Remote_PausePlayItem();
        if (clip.StartsWith("stopped")) show.StopLiveVideo();
        page.Refresh();
        if (clip == "stopped and moved") page.Drag("_mediaBar", 0.5);
        _songMedium = "52=30>";
        send("M" + film, 2);
        AssertPlays(show.MediaPlayer, film, place);
        Assert.Equal((player, 30), (show.MediaPlayer, player.ClipVolume)); // (not opened again)
    });

    [Fact]
    public void AnotherRowsOptionsAreHeardOnTheLoadedClip() => WithFilm((page, show, send, film, song) =>
    {
        send("M" + page.LiveFile, 1);
        Assert.Equal((0, false), (Graph(show.MediaPlayer), show.MediaPlayer.ClipRepeats));
        _songMedium = "53=100>54=2>";
        send("M" + page.LiveFile, 2);
        Assert.Equal((10000, true), (Graph(show.MediaPlayer), show.MediaPlayer.ClipRepeats));
    });

    // The place set for the file's other row goes with its send, also when the clip is loaded and plays on.
    [Fact]
    public void APlaceSetForARowIsUsedUpByItsSend() => WithFilm((page, show, send, film, song) =>
    {
        SetPlace(page, page.LiveFile, 2);
        send("M" + page.LiveFile, 1);
        send("M" + page.LiveFile, 2);
        send("T" + song, 3);
        send("M" + page.LiveFile, 2);
        AssertPlays(show.MediaPlayer, page.LiveFile, 0);
    });

    // SentMedia.APausedLiveVideoRow_WhoseOptionsWereEdited_StaysPausedAtItsSend
    [Fact]
    public void ARowSentAgainTakesEditedOptionsAndLeavesWhatThePageChanged() => WithFilm((page, show, send, film, song) =>
    {
        PausedAt20(page, show, send, film);
        page.Drag("_mediaVolume", 0.7);
        int volume = show.MediaPlayer.ClipVolume;
        Assert.InRange(volume, 65, 75);
        send("M" + film, 1);
        Assert.Equal((PlayState.Paused, volume), (show.MediaPlayer.ClipState, show.MediaPlayer.ClipVolume));
        _songMedium = "52=30>";
        send("M" + film, 1);
        Assert.Equal((PlayState.Paused, 20, 30), (show.MediaPlayer.ClipState, show.MediaPlayer.ClipPosition, show.MediaPlayer.ClipVolume));
    });

    // SentMedia.ASentVideoThatRepeats_BeginsAgainAtItsEnd: what the page set for the row is its send's too.
    [Fact]
    public void WhatThePageSetForTheRowHoldsForItsSend() => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(film, 1);
        page.Press("_mediaRepeat");
        page.Press("_mediaMute");
        page.Drag("_mediaVolume", 0.7);
        send("M" + film, 1);
        Assert.Equal((true, true), (show.MediaPlayer.ClipRepeats, show.MediaPlayer.ClipMuted));
        Assert.InRange(show.MediaPlayer.ClipVolume, 65, 75);
        // (another row has its own)
        send("M" + page.LiveFile, 2);
        Assert.Equal((false, false, 50), (show.MediaPlayer.ClipRepeats, show.MediaPlayer.ClipMuted, show.MediaPlayer.ClipVolume));
    });

    // ---- a song with a medium (does.txt (d)) ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ASongsMediumWaitsForTheStripsButton(bool video) => WithFilm((page, show, send, film, song) =>
    {
        string medium = video ? film : page.LiveFile;
        DoubleClick(page, page.OwnFile);
        _songMedium = $"50=2>51={medium}>";
        send("T" + song, 2);
        Assert.Null(show.MediaPlayer);
        Assert.False(page.Own.InUse); // (the operator's sound ended at the send)
        Assert.Equal(Ready(medium), Strip(page));
        foreach (var key in new[] { MediaKeyAction.SoundPausePlay, MediaKeyAction.PausePlay }) page.Key(key);
        Assert.Null(show.MediaPlayer);
        page.Press("_stripPlay");
        AssertPlays(show.MediaPlayer, medium, 0);
        Assert.Equal((video, video), (show.MediaPlayer.Visible, Gf.LiveItem.Format.MediaTransparent));
        Assert.Equal(video, show.LiveVideoPlaying); // (MediaKeys.AVideoOverTheLyrics_SpaceAndEnterArePlayPause)
        _songMedium = "";
        send("T" + song + ".txt", 3);
        Assert.Equal((null, false), (show.MediaPlayer, StripShown(page)));
    });

    // The song's medium is in the player already: it goes on as it is (MediaRow.NextRowGoesLiveWithTheSameClip_...).
    [Theory]
    [InlineData("the live clip", false)]
    [InlineData("the live clip", true)]
    [InlineData("the operator's sound", false)]
    [InlineData("the operator's sound", true)]
    public void ASongWhoseMediumIsLoadedLeavesItAsItIs(string clip, bool paused) => WithFilm((page, show, send, film, song) =>
    {
        string file = clip == "the live clip" ? page.LiveFile : page.OwnFile;
        if (clip == "the live clip") send("M" + file, 1);
        else DoubleClick(page, file);
        var player = show.MediaPlayer ?? page.Own;
        Seek(player, 20);
        if (paused) player.Remote_PausePlayItem();
        _songMedium = $"50=2>51={file}>52=30>";
        send("T" + song, 2);
        Assert.False(page.Own.InUse);
        Assert.Equal((file, paused ? PlayState.Paused : PlayState.Running, 30), (show.MediaPlayer?.ClipFile, show.MediaPlayer?.ClipState, show.MediaPlayer?.ClipVolume));
        Assert.InRange(show.MediaPlayer!.ClipPosition, 20, 21);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASongsMissingMediumOrACameraIsNotStartedAtItsSend(bool camera) => WithFilm((page, show, send, film, song) =>
    {
        DoubleClick(page, page.OwnFile);
        string gone = page.LiveFile + ".gone.wav";
        _songMedium = camera ? "50=3>55=5>" : $"50=2>51={gone}>";
        Assert.Empty(Told(() => send("T" + song, 2)));
        Assert.Null(show.MediaPlayer); // (SentMedia.ASentCameraRow_IsNotTurnedOn)
        Assert.Equal(!camera, page.Own.InUse);
        Assert.StartsWith(Word("MediaStripReady"), Strip(page));
        if (!camera) Assert.Equal([UiText.Format("FrmMain", "OutputMediaNotFound", gone)], Told(() => page.Press("_stripPlay")));
    });

    // ---- one clip at a time ----

    [Fact]
    public void TheLiveClipEndsTheOperatorsSoundWhenItsButtonPlaysIt() => WithFilm((page, show, send, _, _) =>
    {
        send("M" + page.LiveFile, 2);
        show.Remote_SoundStop();
        page.Refresh();
        Assert.StartsWith(Word("MediaStateStopped"), Strip(page));
        DoubleClick(page, page.OwnFile);
        Assert.Equal(Ready(page.LiveFile), Strip(page)); // (the player has another clip)
        page.Press("_stripPlay");
        Assert.Equal((false, page.LiveFile, PlayState.Running), (page.Own.InUse, show.MediaPlayer?.ClipFile, show.MediaPlayer?.ClipState));
    });

    // A sound played from the page takes the player from a video that stands still.
    [Fact]
    public void ASoundOfThePageTakesTheVideoThatStandsStillFromTheOutput() => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(film, 1);
        send("M" + film, 1);
        page.Press("_mediaStop");
        page.Choose(page.OwnFile, 2);
        page.Press("_mediaPlay");
        Assert.Equal((null, page.OwnFile), (show.MediaPlayer, page.Own.UnseenFile));
        Assert.Equal((Ready(film), false), (Strip(page), Gf.LiveItem.Format.MediaTransparent));
        ChangeAFormat(page); // (it does not come back by itself)
        Assert.Equal((null, page.OwnFile), (show.MediaPlayer, page.Own.UnseenFile));
    });

    [Fact]
    public void AClipPlayedOnTheOutputTakesThePlayerFromTheLiveOne() => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        page.Choose(film, 1);
        send("M" + film, 1);
        PlayOnOutput(page, page.OwnFile);
        page.Refresh();
        Assert.Equal((null, page.OwnFile, Ready(film)), (show.MediaPlayer, page.Own.UnseenFile, Strip(page)));
    }));

    // MainViewModel.IsPlayerTheAudiences: Windows' player has the double click's sound then, and the clip is not touched.
    [Theory]
    [InlineData("a video plays", false)]
    [InlineData("a video is paused", false)]
    [InlineData("a video stands still", false)]
    [InlineData("its sound plays", false)]
    [InlineData("its sound is paused", false)]
    [InlineData("its sound was stopped", true)]
    [InlineData("the live camera is on", false)]
    [InlineData("nothing", true)]
    public void ADoubleClickedSoundLeavesTheAudiencesPlayerAlone(string clip, bool here) => WithFilm((page, show, send, film, song) =>
    {
        if (clip.StartsWith("a video")) send("M" + film, 1);
        if (clip.StartsWith("its sound")) send("M" + page.LiveFile, 1);
        if (clip.EndsWith("paused")) show.MediaPlayer.Remote_PausePlayItem();
        if (clip == "a video stands still") show.StopLiveVideo();
        if (clip == "its sound was stopped") show.Remote_SoundStop();
        Gf.ShowLiveCam = clip == "the live camera is on";
        var (player, state) = (show.MediaPlayer, show.MediaPlayer?.ClipState);
        Assert.Equal(here, typeof(FrmMain).GetMethod("PlaySoundRow", Hidden)!.Invoke(page.Form, [page.OwnFile]));
        Assert.Equal((here, player, state), (page.Own.InUse, show.MediaPlayer, show.MediaPlayer?.ClipState));
    });

    // MainViewModel.OnMediaPropertyChanged (MarkByHand): the live item's own sound is its again, whichever button plays it.
    [Theory]
    [InlineData("page")]
    [InlineData("double click")]
    [InlineData("Ctrl+M")]
    [InlineData("tool row")]
    public void TheLiveItemsStoppedSoundIsPlayedAgainAsItsOwn(string by) => WithFilm((page, show, send, _, _) =>
    {
        page.Choose(page.LiveFile, 1);
        send("M" + page.LiveFile, 1);
        show.Remote_SoundStop();
        page.Refresh();
        if (by == "page") page.Press("_mediaPlay");
        else if (by == "double click") DoubleClick(page, page.LiveFile);
        else if (by == "Ctrl+M") page.Key(MediaKeyAction.SoundPausePlay);
        else Call(page.Form, "PausePlayMedia");
        AssertPlays(show.MediaPlayer, page.LiveFile, 0);
        Assert.False(page.Own.InUse);
    });

    // MediaKeys.TheOperatorsSoundThatIsOverInAShow_StartsAgainByCtrlM
    [Theory]
    [InlineData("stopped", true)]
    [InlineData("ended", true)]
    [InlineData("another media row is chosen", false)] // (then that row's sound: CtrlM_PlaysTheSelectedSound_WhileTheLiveVideoStandsStill)
    [InlineData("a song is chosen", true)]
    [InlineData("the show ended", true)] // (GoLiveDeck.StoppedSound_AfterTheNextItemWentLive_CtrlMPlaysItAgain, "NewShow")
    public void TheOperatorsSoundThatIsOverInAShowPlaysAgainByCtrlM(string what, bool plays) => WithFilm((page, show, send, film, song) =>
    {
        using var own = Wired(page);
        send("T" + song, 2);
        page.Choose(page.OwnFile, 1);
        DoubleClick(page, page.OwnFile);
        if (what == "a song is chosen") // (GoLiveDeck.StoppedSound_AfterTheNextItemWentLive_CtrlMPlaysItAgain)
        {
            (Gf.PreviewItem.Type, Gf.PreviewItem.ItemID) = ("T", song);
            page.Refresh();
        }
        if (what == "ended") own.Remote_StopItem(); // (what its end does)
        else page.Key(MediaKeyAction.StopSound);
        page.Refresh();
        if (what == "another media row is chosen") page.Choose(page.LiveFile, 4);
        if (what == "the show ended")
        {
            Gf.Show.Running = false;
            page.Form.CloseMediaPlayer();
            Gf.Show.Running = true;
        }
        page.Key(MediaKeyAction.SoundPausePlay);
        Assert.Equal(plays ? page.OwnFile : page.LiveFile, own.UnseenFile);
        own.Remote_StopItem();
    });

    // The app's own player as the main form makes it, with what it tells the form.
    private static FrmLaunchMediaPlayer Wired(Page page)
    {
        Field(page.Form, "_mediaPlayerWindow").SetValue(page.Form, null);
        Call(page.Form, "EnsureMediaPlayerWindow");
        return page.Part<FrmLaunchMediaPlayer>("_mediaPlayerWindow");
    }

    // GoLiveDeck.CtrlM_PlaysTheSelectedSound_WhileTheLiveVideoStandsStill
    [Fact]
    public void CtrlMPlaysTheChosenSoundBesideAVideoThatStandsStill() => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(film, 1);
        send("M" + film, 1);
        page.Key(MediaKeyAction.SoundPausePlay);
        Assert.Equal(PlayState.Running, show.MediaPlayer.ClipState); // (a video is not the sound keys')
        page.Press("_mediaStop");
        page.Key(MediaKeyAction.SoundPausePlay);
        Assert.Equal(PlayState.Stopped, show.MediaPlayer.ClipState);
        page.Choose(page.OwnFile, 2);
        page.Key(MediaKeyAction.SoundPausePlay);
        Assert.Equal((null, page.OwnFile), (show.MediaPlayer, page.Own.UnseenFile));
        page.Key(MediaKeyAction.SoundPausePlay);
        Assert.Equal(PlayState.Paused, page.Own.ClipState);
    });

    // MainViewModel.LoadSelectedMedia: a row chosen after the live sound's stop or end has the player.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARowChosenAfterTheLiveSoundIsOverHasThePlayer(bool stopped) => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(page.LiveFile, 1);
        send("M" + page.LiveFile, 1);
        if (stopped) show.Remote_SoundStop();
        else Field(show.MediaPlayer, "ended").SetValue(show.MediaPlayer, true);
        page.Refresh();
        Assert.StartsWith(Word("MediaStateStopped"), Strip(page));
        page.Choose(page.OwnFile, 2);
        Assert.True(Until(() => page.On("_mediaBar")));
        Assert.Equal((Word("MediaStateReady"), true, Ready(page.LiveFile)), (page.Text("_mediaStatus"), page.On("_mediaVolume"), Strip(page)));
        page.Key(MediaKeyAction.SoundPausePlay);
        Assert.Equal((page.OwnFile, null), (page.Own.UnseenFile, show.MediaPlayer));
    });

    // The tool row's button is the strip's (PlayOutputMedia).
    [Fact]
    public void TheToolRowsMediaButtonIsTheStrips() => WithFilm((page, show, send, film, song) =>
    {
        DoubleClick(page, page.OwnFile);
        send("T" + song, 2);
        _songMedium = $"50=2>51={film}>";
        send("T" + song, 3);
        DoubleClick(page, page.OwnFile);
        Assert.True(page.Own.InUse);
        Call(page.Form, "PausePlayMedia");
        AssertPlays(show.MediaPlayer, film, 0); // (not the operator's sound)
        Assert.False(page.Own.InUse);
        Call(page.Form, "PausePlayMedia");
        Assert.Equal(PlayState.Paused, show.MediaPlayer.ClipState);
    });

    // does.txt (i)
    [Fact]
    public void WithNoShowTheStripPlaysTheOutputItemsFileInPlaceOfTheOperatorsSound() => WithPage(page =>
    {
        page.Choose(page.LiveFile, 1);
        page.Press("_mediaPlay");
        SetOutputItem(page.OwnFile, 2);
        page.Refresh();
        Assert.Equal(Ready(page.OwnFile), Strip(page));
        page.Press("_stripPlay");
        Assert.Equal((page.OwnFile, PlayState.Running), (page.Own.UnseenFile, page.Own.ClipState));
        // (no medium: no strip, and the sound plays on)
        (Gf.OutputItem.Type, Gf.OutputItem.UseDefaultFormat) = ("P", false);
        page.Refresh();
        Assert.Equal((false, page.OwnFile), (StripShown(page), page.Own.UnseenFile));
    });

    // does.txt (g), (h)
    [Theory]
    [InlineData("plays", 20)]
    [InlineData("paused", 20)]
    [InlineData("stopped", 0)]
    public void TheOperatorsSoundWhoseRowIsSentGoesOnAsTheLiveRows(string sound, int place) => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(page.OwnFile, 1);
        DoubleClick(page, page.OwnFile);
        Seek(page.Own, 20);
        (Gf.Show.Black, Gf.Show.Clear) = (true, false);
        _ = Record.Exception(show.Remote_LiveBlackClearChanged);
        (Gf.Show.Black, Gf.Show.Clear) = (false, true);
        _ = Record.Exception(show.Remote_LiveBlackClearChanged);
        Gf.Show.Clear = false;
        Assert.Equal((page.OwnFile, PlayState.Running), (page.Own.UnseenFile, page.Own.ClipState));
        if (sound == "paused") page.Own.Remote_PausePlayItem();
        if (sound == "stopped") page.Key(MediaKeyAction.StopSound);
        page.Refresh();
        _songMedium = "52=30>";
        send("M" + page.OwnFile, 1);
        AssertPlays(show.MediaPlayer, page.OwnFile, place);
        Assert.Equal((30, false), (show.MediaPlayer.ClipVolume, page.Own.InUse));
        _songMedium = "";
        send("T" + song, 2);
        Assert.Null(show.MediaPlayer);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AClipThatBrokeOffIsOpenedAnew(bool sentAgain) => WithFilm((page, show, send, film, song) =>
    {
        using var own = Wired(page);
        page.Choose(page.LiveFile, 1);
        send("M" + page.LiveFile, 1);
        object Graph() => Get<object>(Get<object>(show.MediaPlayer, "DShowPlayer"), "graphBuilder");
        var broken = Graph();
        _ = Told(() => BreakOff(show.MediaPlayer));
        if (sentAgain) send("M" + page.LiveFile, 1);
        else page.Key(MediaKeyAction.SoundPausePlay);
        AssertPlays(show.MediaPlayer, page.LiveFile, 0);
        Assert.NotSame(broken, Graph());
    });

    [Fact]
    public void ASongSentAfterAStoppedSoundIsReady() => WithFilm((page, show, send, film, song) =>
    {
        send("M" + page.LiveFile, 1);
        show.Remote_SoundStop();
        _songMedium = $"50=2>51={film}>";
        send("T" + song, 2);
        Assert.Equal(Ready(film), Strip(page));
    });

    // The player still has the clip that was set aside: a row that was chosen before is ready beside it.
    [Fact]
    public void ARowChosenBeforeWaitsBesideAClipSetAside() => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(page.OwnFile, 7);
        send("M" + film, 1);
        Seek(show.MediaPlayer, 20);
        show.MediaPlayer.Remote_PausePlayItem();
        send("T" + song, 2);
        Assert.True(Until(() => page.Text("_mediaTime") == "00:00 / 01:00"));
        Assert.Equal((Word("MediaStateReady"), false, false, true), (page.Text("_mediaStatus"), page.On("_mediaBar"), page.On("_mediaVolume"), page.On("_mediaPlay")));
    });

    // The live clip took the player: the place set for the chosen row is not kept.
    [Fact]
    public void APlaceIsLostWhenAnotherClipTakesThePlayer() => WithFilm((page, show, send, film, song) =>
    {
        SetPlace(page, page.OwnFile, 2);
        send("M" + film, 1);
        show.StopLiveVideo();
        page.Refresh();
        Assert.True(Until(() => page.Text("_mediaTime") == "00:00 / 01:00"));
        page.Press("_mediaPlay");
        AssertPlays(page.Own, page.OwnFile, 0);
    });

    // (a video of the app's own player, over the live one)
    [Fact]
    public void AVideoPlayedOnTheOutputTakesThePlayerFromTheLiveOne() => WithFilm((page, show, send, film, song) => WithOutput(() =>
    {
        send("M" + film, 1);
        File.Copy(film, film + ".avi");
        PlayOnOutput(page, film + ".avi");
        page.Refresh();
        Assert.Equal((null, film + ".avi", true), (show.MediaPlayer, page.Own.ClipFile, page.Own.Visible));
        page.Own.Remote_StopItem();
        File.Delete(film + ".avi");
    }));

    // ---- the page beside a clip on the output (MediaPlaybackViewModel.Waiting) ----

    [Fact]
    public void ARowBesideAVideoThatStandsStillShowsOnlyItsLength() => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(film, 1);
        send("M" + film, 1);
        page.Press("_mediaStop");
        page.Choose(page.OwnFile, 2);
        Assert.True(Until(() => page.Text("_mediaTime") == "00:00 / 01:00"));
        Assert.Equal(Word("MediaStateReady"), page.Text("_mediaStatus"));
        foreach (string part in new[] { "_mediaBar", "_mediaRewind", "_mediaForward", "_mediaStop", "_mediaMute", "_mediaRepeat", "_mediaVolume", "_mediaBalance" }) Assert.False(page.On(part), part);
        Assert.True(page.On("_mediaPlay") && page.On("_mediaRestart"));
    });

    // OutputWindowSelectedMediaTests: the first picture stays on the output, and the bar moves it.
    [Fact]
    public void ALiveVideoThatIsStoppedStaysOnItsFirstPicture() => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(film, 1);
        send("M" + film, 1);
        var player = show.MediaPlayer;
        Seek(player, 20);
        page.Press("_mediaStop");
        Assert.Equal((player, true, 60, 0), (show.MediaPlayer, player.Visible, player.ClipSeconds, player.ClipPosition)); // (its file is open)
        Assert.Equal((Word("MediaStateStopped"), false, PlayState.Stopped), (page.Text("_mediaStatus"), page.On("_mediaStop"), player.ClipState));
        Assert.StartsWith(Word("MediaStateStopped"), Strip(page));
        page.Drag("_mediaBar", 0.5);
        Assert.Equal((Word("MediaStateStopped"), PlayState.Stopped, 30), (page.Text("_mediaStatus"), player.ClipState, player.ClipPosition));
        page.Press("_mediaPlay");
        AssertPlays(player, film, 30);
        page.Press("_mediaStop");
        page.Drag("_mediaBar", 0.5);
        page.Press("_mediaRestart");
        AssertPlays(player, film, 0);
        page.Press("_mediaStop");
        page.Drag("_mediaBar", 0.5);
        send("M" + film, 1);
        AssertPlays(show.MediaPlayer, film, 30);
        Assert.Same(player, show.MediaPlayer);
    });

    // The same at its own end; an item that lasts as long as its clip moves on by its own clock then.
    [Fact]
    public void ALiveVideoThatEndsStaysOnItsFirstPicture() => WithFilm((page, show, send, film, song) =>
    {
        page.Choose(film, 1);
        send("M" + film, 1);
        var player = show.MediaPlayer;
        Seek(player, 59);
        (Gf.Show.MediaRotates, Gf.Show.MediaDoRotate, Gf.Show.MediaPlayedTime) = (true, true, TimeSpan.FromSeconds(59));
        Assert.True(Until(() => !player.PlayingOrPaused && player.ClipPosition == 0));
        page.Refresh();
        Assert.Equal((player, true, 0, PlayState.Stopped), (show.MediaPlayer, player.Visible, player.ClipPosition, player.ClipState));
        Assert.StartsWith(Word("MediaStateStopped"), Strip(page));
        Assert.False(Gf.Show.MediaDoRotate);
        Assert.InRange((DateTime.Now - Gf.Show.MediaStartTime).TotalSeconds, 59, 62);
    });

    // MainViewModel.IsVideoOnScreen: the live row's own video has Space, Enter, S and M also while it stands still, but not Esc.
    [Fact]
    public void AVideoThatStandsStillIsPlayedBySpace() => WithFilm((page, show, send, film, song) =>
    {
        send("M" + film, 1);
        show.StopLiveVideo();
        Assert.False(show.LiveVideoPlaying); // (Esc ends the show)
        page.Key(MediaKeyAction.Mute);
        Assert.True(show.MediaPlayer.ClipMuted);
        page.Key(MediaKeyAction.StopPlaying);
        page.Key(MediaKeyAction.PausePlay);
        AssertPlays(show.MediaPlayer, film, 0);
    });

    // After a stop of a clip over another live item it is unloaded and its row is ready again.
    [Fact]
    public void AClipStoppedOverAnotherLiveItemIsReadyAgain() => WithFilm((page, show, send, film, song) =>
    {
        send("T" + song, 2);
        page.Choose(film, 1);
        Page.OffScreen(page.Own, shown: true);
        Field(page.Form, "_mediaPlayerRow").SetValue(page.Form, 1);
        Assert.NotEqual(0, page.Own.PlayStandaloneFile(film));
        page.Refresh();
        page.Press("_mediaStop");
        Assert.Equal((Word("MediaStateReady"), false), (page.Text("_mediaStatus"), page.Own.Visible));
    });

    // ---- the live camera (does.txt (c); SentMedia.AVideoRowSentUnderTheLiveCamera_DoesNotTakeItDown) ----

    [Theory]
    [InlineData("sent under it")]
    [InlineData("played before it")]
    [InlineData("paused before it")]
    public void NothingStartsWhenTheLiveCameraGoesOff(string row) => WithFilm((page, show, send, film, song) =>
    {
        void Camera(bool on)
        {
            (Gf.ShowLiveCam, Gf.WMP_Present) = (on, !on); // (no camera of this PC is opened)
            _ = Record.Exception(show.Remote_LiveCamStartStop);
            Gf.WMP_Present = true;
        }
        if (row != "sent under it") send("M" + film, 1);
        if (row == "paused before it") show.MediaPlayer.Remote_PausePlayItem();
        Camera(true);
        if (row == "sent under it") send("M" + film, 1);
        page.Refresh();
        Assert.Equal(Ready(film), Strip(page));
        Camera(false);
        page.Refresh();
        Assert.Equal((null, Ready(film)), (show.MediaPlayer, Strip(page)));
        page.Press("_stripPlay");
        AssertPlays(show.MediaPlayer, film, 0);
    });

    // The one player goes to the camera (ToggleOutputCamera, Media.LoadLiveCamera): the operator's sound and a place set end.
    [Fact]
    public void TheLiveCameraTakesThePlayer() => WithFilm((page, show, send, film, song) =>
    {
        send("T" + song, 2);
        SetPlace(page, page.LiveFile, 1);
        DoubleClick(page, page.OwnFile);
        (Gf.ShowLiveCam, Gf.WMP_Present) = (true, false);
        _ = Record.Exception(show.Remote_LiveCamStartStop);
        Gf.WMP_Present = true;
        Assert.Equal((false, 0.0), (page.Own.InUse, page.Part<double>("_mediaStart")));
    });

    // ---- the notices ----

    // MainViewModel 6496: the sentence as it is there; and a row that is the camera's token alone is a file that is missing.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PlayFromTheMenuSaysOfACameraWhatAxicultusSays(bool assigned) => WithPage(page =>
    {
        var list = page.Part<ListView>("WorshipListItems");
        list.Items.Add(new ListViewItem(["our camera", assigned ? "D1" : "M<<Capture>>5", ""]));
        _ = list.Handle;
        list.Items[0].Selected = true;
        if (assigned) (Gf.PreviewItem.Type, Gf.PreviewItem.UseDefaultFormat, Gf.PreviewItem.Format) = ("D", false, new SongFormat { MediaOption = 3, MediaCaptureDeviceNumber = 5 });
        else (Gf.PreviewItem.Type, Gf.PreviewItem.ItemID) = ("M", "<<Capture>>5");
        string told = Assert.Single(Told(() => _ = Record.Exception(() => Call(page.Form, "WorshipListPlay"))));
        Assert.Equal(assigned ? "연결된 카메라는 송출 모니터 재생에서 열 수 있습니다." : "미디어 파일을 찾을 수 없습니다: our camera", told);
        Assert.False(page.Own.InUse);
    });

    private static void BreakOff(FrmLaunchMediaPlayer player)
    {
        var graph = (IMediaEventSink)Get<object>(Get<object>(player, "DShowPlayer"), "graphBuilder");
        graph.Notify(EventCode.ErrorAbort, unchecked((int)0x80004005), IntPtr.Zero);
        Until(() => !player.PlayingOrPaused);
        for (int i = 0; i < 20; i++) Application.DoEvents();
    }

    // MainViewModel 7873; OutputWindowSelectedMediaTests.AClipThatFailsWhilePlaying_GivesTheLiveItemBack
    [Theory]
    [InlineData("sent video")]
    [InlineData("sent sound")]
    [InlineData("video over the lyrics")]
    [InlineData("the operator's sound")]
    public void AClipThatBreaksOffIsToldWithItsError(string clip) => WithFilm((page, show, send, film, song) =>
    {
        using var own = Wired(page);
        string file = clip switch { "sent sound" => page.LiveFile, "the operator's sound" => page.OwnFile, _ => film };
        page.Choose(file, 1);
        if (clip == "video over the lyrics")
        {
            _songMedium = $"50=2>51={film}>";
            send("T" + song, 2);
            page.Press("_stripPlay");
        }
        else if (clip == "the operator's sound") DoubleClick(page, file);
        else send("M" + file, 1);
        var player = show.MediaPlayer ?? own;
        Seek(player, 7);
        string told = Assert.Single(Told(() => BreakOff(player)));
        Assert.StartsWith("실패: ", told);
        Assert.True(told.Length > "실패: ".Length + 3);
        Assert.DoesNotContain(file, told);
        page.Refresh();
        Assert.Equal(told, page.Text("_mediaStatus"));
        if (clip == "the operator's sound") return;
        Assert.Matches("^" + System.Text.RegularExpressions.Regex.Escape(told) + @" 00:0[78]/01:00 \| ", Strip(page));
        Assert.Equal((false, false), (player.Visible, Gf.LiveItem.Format.MediaTransparent)); // (the live item is there again)
        page.Press("_stripPlay");
        AssertPlays(show.MediaPlayer, file, 0);
        Assert.Equal(file == film, show.MediaPlayer.Visible);
    });

    // ---- cameras ----

    // MediaKeys.ACameraThatIsNotThere_IsNotCalledPlaying_OnTheStripOrThePage: its button is a pause while it is waited for.
    [Fact]
    public void ACameraThatIsWaitedForIsPausedByItsButton() => WithFilm((page, show, send, _, _) =>
    {
        CaptureDevices.Lister = () => [];
        CaptureDevices.DevicesChanged();
        Gf.MediaOutput.CaptureSlotPaths[4] = "usb-5";
        page.Choose("<<Capture>>5", 1);
        send("M<<Capture>>5", 1);
        Assert.Null(show.MediaPlayer);
        page.Press("_stripPlay");
        string news = page.Text("_mediaStatus");
        Assert.DoesNotContain(news, new[] { Word("MediaStatePlaying"), Word("MediaStatePaused"), Word("MediaStateStopped"), Word("MediaStateReady") });
        Assert.Equal((true, true, true), (ShowsPause(page, "_mediaPlay"), ShowsPause(page, "_stripPlay"), page.On("_mediaStop")));
        page.Press("_stripPlay");
        Assert.Equal((Word("MediaStatePaused"), false, true), (page.Text("_mediaStatus"), ShowsPause(page, "_mediaPlay"), page.On("_mediaStop")));
        Assert.StartsWith(Word("MediaStatePaused"), Strip(page));
        page.Press("_mediaPlay");
        Assert.Equal((news, true), (page.Text("_mediaStatus"), ShowsPause(page, "_mediaPlay")));
        page.Press("_mediaPlay");
        page.Press("_mediaStop");
        Assert.False(ShowsPause(page, "_mediaPlay"));
        page.Press("_stripPlay"); // (its pause ended with the stop)
        Assert.Equal((news, true), (page.Text("_mediaStatus"), ShowsPause(page, "_mediaPlay")));
    });

    // MediaKeys.ACameraPluggedInLater_IsNamed..._AndUnpluggedItKeepsItsNameWhileItIsLoaded
    [Fact]
    public void AnUnpluggedLiveCameraHasItsNameOnlyWhileItIsLoaded()
    {
        var chosen = Gf.MediaOutput;
        var before = (chosen.CamNumber, chosen.CamDevicePath, chosen.CamDeviceName);
        try
        {
            (chosen.CamNumber, chosen.CamDevicePath, chosen.CamDeviceName) = (3, "usb-gone-r4", "Our camera");
            CaptureDevices.Lister = () => [];
            CaptureDevices.DevicesChanged();
            string Name() => (string)typeof(FrmMain).GetMethod("LiveCameraName", Hidden)!.Invoke(null, null)!;
            Assert.Equal("3", Name());
            Gf.ShowLiveCam = true;
            Assert.Equal("Our camera", Name());
            Gf.ShowLiveCam = false;
            CaptureDevices.Lister = () => [new("Our camera", "usb-gone-r4")];
            CaptureDevices.DevicesChanged();
            Assert.Equal("Our camera", Name());
        }
        finally { (chosen.CamNumber, chosen.CamDevicePath, chosen.CamDeviceName) = before; }
    }

    // ---- the keyboard after a click on the page (MainWindow: FocusPreviewArea) ----

    [Fact]
    public void AClickOnThePageGivesTheKeyboardToThePreview() => WithPage(page =>
    {
        var preview = page.Part<Control>("flowLayoutPreviewLyrics");
        page.Host.Controls.Add(preview);
        preview.Visible = true;
        page.Choose(page.OwnFile, 1);
        Assert.True(Until(() => page.On("_mediaBar")));
        foreach (var act in new Action[] { () => page.Press("_mediaMute"), () => page.Drag("_mediaVolume", 0.3), () => page.Drag("_mediaBar", 0.5), () => page.Press("_mediaPlay") })
        {
            page.Other.Focus();
            act();
            Assert.True(preview.ContainsFocus, "the keyboard is at " + Control.FromChildHandle(GetFocus())?.GetType().Name);
        }
        page.Other.Focus();
        page.Own.Remote_StopItem();
    });

    // MainWindow.xaml, OutputBtnMediaInline: Click="FocusOutputArea_Click"
    [Fact]
    public void TheStripsButtonGivesTheKeyboardToTheOutput() => WithFilm((page, show, send, film, song) =>
    {
        var output = page.Part<Control>("OutputInfo");
        page.Host.Controls.Add(output);
        output.Visible = true;
        send("M" + film, 1);
        foreach (var state in new[] { PlayState.Paused, PlayState.Running })
        {
            page.Other.Focus();
            page.Press("_stripPlay");
            Assert.Equal(state, show.MediaPlayer.ClipState);
            Assert.True(output.ContainsFocus, "the keyboard is at " + Control.FromChildHandle(GetFocus())?.Name);
        }
        page.Other.Focus();
    });

    // MainViewModel.LiveStatusOf: the live row's title at the send; the device is named from its play on (ShowCameraStatus).
    [Fact]
    public void ACameraRowThatWaitsIsNotNamedByItsDeviceOnTheStatusLine() => WithFilm((page, show, send, film, song) =>
    {
        CaptureDevices.Lister = () => [];
        CaptureDevices.DevicesChanged();
        Gf.MediaOutput.CaptureSlotPaths[4] = "usb-5";
        string Line()
        {
            Call(page.Form, "SetStatusBarMediaTimings");
            return page.Part<StatusStrip>("statusStripMain").Items[2].Text ?? "";
        }
        send("M<<Capture>>5", 1);
        Assert.Equal(Word("MediaStripReady") + " | " + CaptureDevices.UnknownName(5), Strip(page));
        Assert.DoesNotContain(CaptureDevices.UnknownName(5), Line());
        page.Press("_stripPlay");
        Assert.EndsWith(CaptureDevices.UnknownName(5), Line());
    });

    // MainWindow.xaml.cs 883: Space on the preview of a media row is the running show's.
    [Theory]
    [InlineData("M", true, false)]
    [InlineData("M", false, true)]
    [InlineData("D", true, true)]
    public void SpaceBesideTheMediaPageIsTheShows(string type, bool show, bool preview)
    {
        var item = typeof(FrmMain).GetMethod("PreviewKeysItem", Hidden);
        Assert.NotNull(item);
        var kept = (Gf.PreviewItem.Type, Gf.Show.Running);
        try
        {
            (Gf.PreviewItem.Type, Gf.Show.Running) = (type, show);
            Assert.Same(preview ? Gf.PreviewItem : Gf.OutputItem, item.Invoke(null, [Keys.Space]));
            Assert.Same(Gf.PreviewItem, item.Invoke(null, [Keys.PageDown]));
        }
        finally { (Gf.PreviewItem.Type, Gf.Show.Running) = kept; }
    }

    // A list edit gives the live row another number: it is still the row that was sent.
    [Fact]
    public void TheLiveRowsNumberGoesWithAListEdit() => WithFilm((page, show, send, film, song) =>
    {
        var list = page.Part<ListView>("WorshipListItems");
        list.Items[0].SubItems[6].Text = "O";
        PausedAt20(page, show, send, film);
        list.Items.Insert(0, Row(page.OwnFile));
        Call(page.Form, "UpdateOutputCurItemNo", false);
        Assert.Equal(2, Gf.OutputItem.CurItemNo);
        send("M" + film, 2);
        Assert.Equal((PlayState.Paused, 20), (show.MediaPlayer.ClipState, show.MediaPlayer.ClipPosition));
    });

    // SentMedia.TheClipIsPaused_AndARowOfItsFileIsSent ("first row deleted"): the file's next row takes the deleted row's number.
    [Fact]
    public void ARowOfTheFileSentAfterTheLiveRowWasDeletedPlays() => WithFilm((page, show, send, film, song) =>
    {
        var list = page.Part<ListView>("WorshipListItems");
        list.Items.Add(Row(film));
        Gf.Show.OutputList = Gf.OpenLists.WorshipList;
        list.Items[0].SubItems[6].Text = "O";
        PausedAt20(page, show, send, film);
        list.Items[0].Selected = true;
        _ = Record.Exception(() => Call(page.Form, "RemoveWorshipListSong", true)); // (it sends the next row; its drawing needs a window that is shown)
        Assert.Single(list.Items);
        send("M" + film, 1);
        AssertPlays(show.MediaPlayer, film, 20);
    });

    // ---- a camera row (not the camera switch): it ends as any other row does, and what is sent after it plays at once ----

    [Theory]
    [InlineData("a row of its own", true)]
    [InlineData("a row of its own", false)]
    [InlineData("a song's camera", true)]
    [InlineData("a song's camera", false)]
    public void ARowSentAfterACameraRowPlaysAtOnce(string camera, bool video) => WithFilm((page, show, send, film, song) =>
    {
        CaptureDevices.Lister = () => [];
        CaptureDevices.DevicesChanged();
        Gf.MediaOutput.CaptureSlotPaths[4] = "usb-5";
        if (camera == "a song's camera") _songMedium = "50=3>55=5>";
        send(camera == "a song's camera" ? "T" + song : "M<<Capture>>5", 1);
        _songMedium = "";
        page.Press("_stripPlay");
        Assert.Equal((true, "<<Capture>>5"), (show.HasClipInUse, show.MediaPlayer.ClipFile)); // (it is waited for)
        string file = video ? film : page.LiveFile;
        page.Choose(file, 2);
        send("M" + file, 2);
        AssertPlays(show.MediaPlayer, file, 0);
        Assert.Equal((video, video), (show.MediaPlayer.Visible, Gf.LiveItem.Format.MediaTransparent));
        Assert.StartsWith(Word("MediaStatePlaying"), Strip(page));
    });

    // ---- the automatic rotation (its tick is a send) ----

    // A list of two info screens that change after 60 s, each with a film of its own.
    private static void WithRotation(string rotation, Action<Page, FrmLaunchShow, string[], Action<int>, Action> exercise) => WithFilm((page, show, send, film, song) =>
    {
        string[] films = [film, film + ".avi"], infos = [film + ".1.esi", film + ".2.esi"];
        File.Copy(films[0], films[1]);
        var (on, style) = (Gf.Flow.AutoRotateOn, Gf.Flow.AutoRotateStyle);
        try
        {
            for (int i = 0; i < 2; i++)
            {
                File.WriteAllText(infos[i], $"<Axicultus><Item><Title1>info</Title1><Contents>one</Contents><Settings>10={rotation}&gt;</Settings><FormatData>21=0&gt;50=2&gt;51={films[i]}&gt;</FormatData></Item></Axicultus>");
                (Gf.WorshipSongs[i + 1].IdString, Gf.WorshipSongs[i + 1].Title, Gf.WorshipSongs[i + 1].FormatString) = ("I" + infos[i], "info", "");
            }
            Gf.TotalWorshipListItems = 2;
            (Gf.Flow.AutoRotateOn, Gf.Flow.AutoRotateStyle) = (true, 3);
            exercise(page, show, films, row => { send("I" + infos[row - 1], row); Gf.Show.StartPresAt = row; }, () =>
            {
                (Gf.Show.MediaStartTime, Gf.Show.RestartCurrentItem) = (DateTime.Now.AddSeconds(-61), false);
                Gf.Show.RestartItemActioned = true;
                _ = Record.Exception(() => Call(show, "TimerRotate_Tick", show, EventArgs.Empty));
                page.Refresh();
            });
        }
        finally
        {
            (Gf.Flow.AutoRotateOn, Gf.Flow.AutoRotateStyle) = (on, style);
            Gf.WorshipSongs.Clear();
            foreach (string file in infos) File.Delete(file);
            show.MediaPlayer?.Remote_StopItem();
            Until(() => { try { File.Delete(films[1]); return true; } catch (IOException) { return false; } });
        }
    });

    private static void Bring(FrmLaunchShow show, string clip)
    {
        Seek(show.MediaPlayer, clip == "ended" ? 59 : 20);
        if (clip == "paused") show.MediaPlayer.Remote_PausePlayItem();
        if (clip == "stopped") show.StopLiveVideo();
        if (clip != "ended") return;
        Assert.True(Until(() => show.MediaPlayer is not { PlayingOrPaused: true } and not { ClipPosition: > 0 })); // (a media row's stands there, another item's has left)
    }

    // Only songs and info screens with a time of their own rotate here: no tick comes for a media row, whatever its clip does.
    [Theory]
    [InlineData("ended")]
    [InlineData("stopped")]
    [InlineData("paused")]
    public void AMediaRowIsNotInTheRotation(string clip) => WithRotation("1;60;0;", (page, show, films, send, tick) =>
    {
        for (int i = 0; i < 2; i++) Gf.WorshipSongs[i + 1].IdString = "M" + films[i];
        SetOutputItem(films[0], 1);
        Gf.OutputItem.Format.FormatString = "21=0>";
        _ = Record.Exception(() => show.Remote_SongChanged(false));
        Bring(show, clip);
        var before = (films[0], show.MediaPlayer, show.MediaPlayer.ClipState, show.MediaPlayer.ClipPosition);
        tick();
        Assert.False(Get<bool>(show, "CurItemRotates"));
        Assert.Equal(before, (Gf.LiveItem.ItemID, show.MediaPlayer, show.MediaPlayer.ClipState, show.MediaPlayer.ClipPosition));
    });

    // One row: what is loaded (paused) its send leaves as it is, and what is over is ready. Two rows: the next one's medium waits for the strip's button.
    [Theory]
    [InlineData("ended")]
    [InlineData("stopped")]
    [InlineData("paused")]
    public void TheRotationsTickIsASend(string clip) => WithRotation("1;60;0;", (page, show, films, send, tick) =>
    {
        send(1);
        page.Press("_stripPlay");
        Bring(show, clip);
        var before = (show.MediaPlayer, show.MediaPlayer?.ClipState, show.MediaPlayer?.ClipPosition);
        Assert.Equal(clip == "paused", show.MediaPlayer != null);
        Gf.TotalWorshipListItems = 1;
        tick();
        Assert.Equal(before, (show.MediaPlayer, show.MediaPlayer?.ClipState, show.MediaPlayer?.ClipPosition));
        Assert.Equal((121, Ready(films[0])), (Get<int>(show, "ItemRotationNextTiming"), clip == "paused" ? Ready(films[0]) : Strip(page))); // (the item began anew)
        Gf.TotalWorshipListItems = 2;
        Field(show, "ItemRotationNextTiming").SetValue(show, 60);
        foreach (int row in new[] { 2, 1 })
        {
            tick();
            Assert.Equal((row, null, Ready(films[row - 1])), (Gf.LiveItem.CurItemNo, show.MediaPlayer, Strip(page)));
        }
    });

    // An item as long as its clip: over or stopped, the item goes on by its own clock, also after a format was changed; paused, it waits.
    [Theory]
    [InlineData("ended", 2)]
    [InlineData("stopped", 2)]
    [InlineData("paused", 1)]
    public void AFormatChangedLeavesTheItemsRotationAsItIs(string clip, int row) => WithRotation("2;0;60;", (page, show, films, send, tick) =>
    {
        send(1);
        page.Press("_stripPlay");
        Assert.Equal((true, true), (Gf.Show.MediaRotates, Gf.Show.MediaDoRotate)); // (from its play on)
        Bring(show, clip);
        ChangeAFormat(page);
        tick();
        Assert.Equal(row, Gf.LiveItem.CurItemNo);
    });

    [Fact]
    public void AnItemOfAnotherLengthKeepsItsOwnClockWhenItsClipIsPlayed() => WithRotation("2;0;45;", (page, show, films, send, tick) =>
    {
        send(1);
        page.Press("_stripPlay");
        AssertPlays(show.MediaPlayer, films[0], 0);
        Assert.False(Gf.Show.MediaRotates || Gf.Show.MediaDoRotate);
    });
}
