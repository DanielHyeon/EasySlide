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

    // One picture a second: none in the first second and a half, though libVLC plays. It is given a little more before DirectShow has the film.
    [Fact]
    public void AVlcClipThatPlaysIsWaitedForALittleLonger() => WithVlc((page, show, send, film, _) =>
    {
        Assert.True(Until(() => { try { System.IO.File.WriteAllBytes(film, Film(60)); return true; } catch (System.IO.IOException) { return false; } }));
        send("M" + film, 1);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var player = Get<DShowLib>(show.MediaPlayer, "DShowPlayer");
        Until(() => !player.IsVlc || Get<bool>(VlcOf(show.MediaPlayer), "shown"));
        Assert.True(player.IsVlc || watch.ElapsedMilliseconds > 1900, $"after {watch.ElapsedMilliseconds} ms");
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

    [Fact]
    public void AVlcClipThatEndsStandsOnItsFirstPictureOrRepeats() => WithVlc((page, show, send, film, _) =>
    {
        send("M" + film, 1);
        var clip = show.MediaPlayer;
        var player = Get<DShowLib>(clip, "DShowPlayer");
        clip.ToggleRepeat();
        Assert.True(clip.ClipRepeats);
        clip.Seek(58);
        var seen = new List<string>();
        bool repeated = Until(() =>
        {
            string now = $"{clip.ClipPlace:0.0} {clip.ClipState} {(player.IsVlc ? Get<LibVLCSharp.Shared.MediaPlayer>(Get<VlcClip>(player, "vlc"), "player").State : null)}";
            if (seen.Count == 0 || seen[^1] != now) seen.Add(now);
            return clip.ClipPosition is > 0 and < 50;
        });
        Assert.True(repeated && player.IsVlc, string.Join(" | ", seen));
        Assert.Equal(PlayState.Running, clip.ClipState);
        clip.ToggleRepeat();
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