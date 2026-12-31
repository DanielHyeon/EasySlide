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
    [InlineData(@"D:\a film.mp4", 0, true)]
    [InlineData(@"D:\a film.avi", -1, true)] // (an old "no balance")
    [InlineData(@"D:\a film.mp4", 30, false)]
    [InlineData(@"D:\a sound.wav", 0, false)]
    [InlineData("<<Capture>>5", 0, false)]
    public void AVideoFileWithoutABalanceIsForVlc(string file, int balance, bool vlc) => Assert.Equal(vlc, VlcClip.Plays(file, balance));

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