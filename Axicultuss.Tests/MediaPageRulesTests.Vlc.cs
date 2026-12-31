#nullable enable
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Xunit;
using static Axicultus.Tests.LicenceRefusalTests;

namespace Axicultus.Tests;

// a142: a video file of the show is played by libVLC; all else, and what libVLC cannot play, by DirectShow as before.
public sealed partial class MediaPageRulesTests
{
    // The other tests look into DirectShow's graph: for them libVLC is not there, and that was told already.
    [ModuleInitializer]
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
            SetVlc(false);
        }
    });

    [Theory]
    [InlineData(@"D:\a film.mp4", 0, false, true)]
    [InlineData(@"D:\a film.avi", -1, false, true)] // (an old "no balance")
    [InlineData(@"D:\a film.mp4", 30, false, false)]
    [InlineData(@"D:\a film.mp4", 0, true, false)]
    [InlineData(@"D:\a sound.wav", 0, false, false)]
    [InlineData("<<Capture>>5", 0, false, false)]
    public void AVideoFileWithoutABalanceOrARepeatIsForVlc(string file, int balance, bool repeats, bool vlc) => Assert.Equal(vlc, VlcClip.Plays(file, balance, repeats));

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
        PlayOnOutput(page, film);
        Assert.False(Get<DShowLib>(page.Own, "DShowPlayer").IsVlc);
    });

    // libVLC is black at each repeat: at the clip's end DirectShow has it from its start, as loud as it was, and nothing is told.
    [Theory]
    [InlineData("on the page before the send")]
    [InlineData("while it plays")]
    public void AVlcClipThatRepeatsGoesToDirectShowAtItsEnd(string set) => WithVlc((page, show, send, film, _) =>
    {
        page.Choose(film, 1);
        if (set != "while it plays") page.Press("_mediaRepeat");
        page.Press("_mediaMute");
        send("M" + film, 1);
        page.Refresh();
        if (set == "while it plays") page.Press("_mediaRepeat");
        var clip = show.MediaPlayer;
        var player = Get<DShowLib>(clip, "DShowPlayer");
        Assert.True(player.IsVlc && clip.ClipRepeats);
        clip.SetClipVolume(30);
        Assert.Empty(Told(() =>
        {
            clip.Seek(58);
            Assert.True(Until(() => !player.IsVlc));
        }));
        AssertPlays(clip, film, 0);
        Assert.Equal((30, true, true), (clip.ClipVolume, clip.ClipMuted, clip.ClipRepeats));
        Assert.Equal(-10000, player.currentVolume);
        // Switched off again it ends as DirectShow's clips do.
        clip.ToggleRepeat();
        Seek(clip, 57);
        Assert.True(Until(() => clip.ClipState == PlayState.Stopped));
        Assert.False(player.IsVlc);
    });

    // What DirectShow cannot open (here: the file is spoilt while it tries; which formats it knows differs by PC) libVLC repeats.
    [Fact]
    public void AVlcClipThatDirectShowCannotOpenRepeatsThere() => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        var clip = show.MediaPlayer;
        var player = Get<DShowLib>(clip, "DShowPlayer");
        var first = VlcOf(clip);
        clip.ToggleRepeat();
        clip.Seek(58);
        byte[] head = System.IO.File.ReadAllBytes(film)[..512];
        int closed = 0;
        player.ForeColorChanged += (_, _) =>
        {
            if (player.currentState != PlayState.Init || ++closed > 2) return;
            using var file = new System.IO.FileStream(film, System.IO.FileMode.Open, System.IO.FileAccess.Write, System.IO.FileShare.ReadWrite);
            file.Write(closed == 1 ? new byte[512] : head);
        };
        Assert.True(Until(() => closed > 2));
        Assert.True(player.IsVlc && first != VlcOf(clip));
        AssertPlays(clip, film, 0);
        Assert.True(Until(() => clip.ClipPosition is > 0 and < 50));
        Assert.True(clip.ClipRepeats);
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