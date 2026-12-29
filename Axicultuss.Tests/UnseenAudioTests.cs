#nullable enable
using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Axicultus.Global;
using Axicultus.Module;
using Axicultus.Util;
using DirectShowLib;
using Xunit;
using Xunit.Abstractions;

namespace Axicultus.Tests;

// a116: an audio file played on the output monitor opens no video window.
public class UnseenAudioTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(@"C:\media\song.mp3", true)]
    [InlineData(@"C:\media\SONG.MP3", true)]
    [InlineData(@"C:\media\clip.mp4", false)]
    [InlineData(@"C:\media\clip.xyz", false)] // (not listed: it may be a video, so its window is shown)
    [InlineData("", false)]
    [InlineData("<<Capture>>1", false)]
    public void OnlyAFileOfTheAudioListIsAudio(string path, bool audio)
    {
        var previous = Gf.MediaFileExtensions.ToArray();
        try
        {
            Gf.MediaFileExtensions.Clear();
            Gf.MediaFileExtensions.Add(new MediaExtension { Extension = ".mp3", TypeName = MediaBackgroundStyle.Audio.ToString() });
            Gf.MediaFileExtensions.Add(new MediaExtension { Extension = ".mp4", TypeName = MediaBackgroundStyle.Video.ToString() });
            Assert.Equal(audio, Gf.IsAudioFile(path));
        }
        finally
        {
            Gf.MediaFileExtensions.Clear();
            Gf.MediaFileExtensions.AddRange(previous);
        }
    }

    // Silence through the real player: half a second to its end, or a minute that the graph aborts.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnAudioFilePlaysWithTheWindowHiddenAndLetsGoAtItsEnd(bool aborts)
    {
        bool present = Gf.WMP_Present;
        string file = Path.Combine(Path.GetTempPath(), $"axicultuss-silence-{Guid.NewGuid():N}.wav");
        WriteSilence(file, halfSeconds: aborts ? 120 : 1);
        try
        {
            MonitorPresentationTests.RunOnSta(() =>
            {
                Gf.WMP_Present = true;
                using var player = new FrmLaunchMediaPlayer();
                int changes = 0;
                player.PlayingUnseenChanged += (_, _) => changes++;
                if (player.PlayStandaloneFile(file, unseen: true) == 0)
                {
                    output.WriteLine("No sound device here: playing not checked.");
                    player.Remote_StopItem();
                    Assert.False(player.InUse);
                    return;
                }
                Assert.True(player.InUse);
                Assert.True(FrmMain.AudienceOutputOn(false, null, player, false), "the audience hears it");
                if (aborts)
                {
                    const BindingFlags part = BindingFlags.Instance | BindingFlags.NonPublic;
                    var clip = typeof(FrmLaunchMediaPlayer).GetField("DShowPlayer", part)!.GetValue(player);
                    var graph = (IMediaEventSink)typeof(DShowLib).GetField("graphBuilder", part)!.GetValue(clip)!;
                    graph.Notify(EventCode.ErrorAbort, unchecked((int)0x80004005), IntPtr.Zero);
                }
                var until = DateTime.Now.AddSeconds(10);
                while (player.InUse && DateTime.Now < until)
                {
                    Assert.False(player.Visible);
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(10);
                }
                Assert.False(player.InUse, "it played to its end");
                Assert.Equal(2, changes);
                Assert.False(FrmMain.AudienceOutputOn(false, null, player, false));
            });
        }
        finally
        {
            Gf.WMP_Present = present;
            File.Delete(file);
        }
    }

    // a126: a sound file row's double click and menu: in the app's own player, with the row's options and no output monitor asked for.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public void ASoundRowPlaysInTheAppsPlayerWithItsOptions(int mute, int repeat) => WithSoundRow((form, player, file, play) =>
    {
        var format = Gf.PreviewItem.Format;
        (format.MediaVolume, format.MediaBalance, format.MediaMute, format.MediaRepeat) = (50, 20, mute, repeat);
        Assert.True(play(file), "no other program is asked");
        if (!player.InUse) { output.WriteLine("No sound device here: playing not checked."); return; }
        Assert.Equal(file, player.UnseenFile);
        Assert.False(player.Visible);
        Assert.True(player.Remote_ItemPlayingStatus());
        var clip = (DShowLib)Get(player, "DShowPlayer")!;
        var audio = (IBasicAudio)Get(clip, "basicAudio")!;
        audio.get_Volume(out int volume);
        audio.get_Balance(out int balance);
        Assert.InRange(volume, mute == 1 ? -10000 : -760, mute == 1 ? -9000 : -740); // (50 %: 2500 log10 0.5)
        Assert.Equal(193, balance);
        Assert.Equal(repeat == 1, clip.LoopClip);

        // Played on the output it has no row's options: as loud as the file, once.
        Assert.NotEqual(0, player.PlayStandaloneFile(file, unseen: true));
        audio = (IBasicAudio)Get(clip, "basicAudio")!;
        audio.get_Volume(out volume);
        audio.get_Balance(out balance);
        Assert.Equal((0, 0, false), (volume, balance, clip.LoopClip));
        player.Remote_StopItem();
    });

    [Fact]
    public void ARowThatIsNoSoundFileOrWhoseFileIsMissing_PlaysNothingHere() => WithSoundRow((form, player, file, play) =>
    {
        var told = new System.Collections.Generic.List<string>();
        var notice = typeof(FrmMain).GetField("noticeGiven", BindingFlags.Static | BindingFlags.NonPublic)!;
        notice.SetValue(null, (Action<string>)told.Add);
        try
        {
            string video = Path.ChangeExtension(file, ".mp4");
            File.Copy(file, video);
            try { Assert.False(play(video), "a video goes to Windows' player"); }
            finally { File.Delete(video); }
            Assert.Empty(told);
            string gone = Path.ChangeExtension(file, ".gone.wav");
            Assert.True(play(gone), "it is dealt with: no other program, not sent live");
            Assert.Contains(gone, Assert.Single(told));
            Assert.True(play(video), "a video that is missing too (a141)");
            Assert.Equal(2, told.Count);
            Assert.Contains(video, told[1]);
            Assert.False(player.InUse);
            Assert.False(play("<<Capture>>1"), "a camera is no file");
            // A video of that player is on the output: it stays, and the sound goes to Windows' player.
            player.ApplyOutputMonitor(new MonitorPlacement("", new(-32000, -32000, 10, 10), Enabled: true));
            player.Show();
            Assert.False(play(file));
            Assert.True(player.Visible);
            player.Hide();
        }
        finally { notice.SetValue(null, null); }
    });

    [Theory]
    [InlineData("FrmMain.WorshipList", "WorshipListItems_DoubleClick(", "PlaySoundRow(mediaPath) || Gf.RunProcess(mediaPath)")]
    [InlineData("FrmMain.MediaPlayer", "void WorshipListPlay()", "if (PlaySoundRow(idValue)) return;")]
    public void TheRowsDoubleClickAndMenuAskForASoundFileFirst(string file, string method, string ask)
    {
        string body = LicenceWiringTests.Method(file, method);
        Assert.InRange(body.IndexOf(ask, StringComparison.Ordinal), 0, body.LastIndexOf("Gf.RunProcess(", StringComparison.Ordinal));
    }

    // a126, a141: a sound the operator started, by its row (row) or by "play on output", is the operator's: a send, the show's end and an
    // ended slide show close the player (CloseMediaPlayer) but leave that sound; the operator's stop ends it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhatTheShowClosesLeavesASoundTheOperatorStarted(bool row) => WithSoundRow((form, player, file, play) =>
    {
        void Do(string method) => typeof(FrmMain).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.Invoke(form, null);
        if (row) play(file); else player.PlayStandaloneFile(file, unseen: true);
        if (!player.Remote_ItemPlayingStatus()) { output.WriteLine("No sound device here: playing not checked."); return; }
        Do("CloseMediaPlayer");
        Assert.True(player.InUse);
        Assert.True(player.Remote_ItemPlayingStatus());
        Assert.Equal(true, Get(form, "_isMediaPlayerHookActive")); // (its keys work on)
        player.Remote_PausePlayItem();
        Do("CloseMediaPlayer");
        Assert.True(player.InUse, "paused, it waits too");
        Do("StopMediaPlayer");
        Assert.False(player.InUse);
        Assert.False(player.Remote_ItemPlayingStatus());
        Assert.Equal(false, Get(form, "_isMediaPlayerHookActive"));
    });

    // These need the real show or main form: read from the source.
    [Theory]
    [InlineData("FrmLaunchShow", "void FormClosingCleanup(", "FrmMain.frmMain?.CloseMediaPlayer();")]
    [InlineData("FrmLaunchShow", "void LoadItem(", "FrmMain.frmMain?.CloseMediaPlayer();")]
    [InlineData("FrmMain.Events", "void RefreshMonitorLayout(", "TryStep(\"Stop media after monitor change\", CloseMediaPlayer);")]
    [InlineData("FrmMain.Show", "void LivePowerPointEnded(", "        CloseMediaPlayer();")]
    public void TheShowsEndASendAMonitorChangeAndAnEndedSlideShow_CloseThePlayer(string file, string method, string call)
        => Assert.Contains(call, LicenceWiringTests.Method(file, method));

    // A sound that ends by itself with no show: nothing is left for the player's keys, so the keyboard hook goes too.
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void ASoundThatEndsByItself_LetsTheKeyboardGo_UnlessAShowRuns(bool row, bool show) => WithSoundRow((form, _, file, play) =>
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(FrmMain).GetField("_mediaPlayerWindow", hidden)!.SetValue(form, null);
        typeof(FrmMain).GetMethod("EnsureMediaPlayerWindow", hidden)!.Invoke(form, null);
        using var player = (FrmLaunchMediaPlayer)Get(form, "_mediaPlayerWindow")!;
        WriteSilence(file, halfSeconds: 1);
        bool running = Gf.Show.Running;
        try
        {
            if (row) play(file); else player.PlayStandaloneFile(file, unseen: true);
            if (!player.InUse) { output.WriteLine("No sound device here: playing not checked."); return; }
            Assert.Equal(true, Get(form, "_isMediaPlayerHookActive"));
            Gf.Show.Running = show;
            var until = DateTime.Now.AddSeconds(10);
            while (player.InUse && DateTime.Now < until) { Application.DoEvents(); System.Threading.Thread.Sleep(10); }
            Assert.False(player.InUse, "it played to its end");
            Assert.Equal(show, Get(form, "_isMediaPlayerHookActive"));
        }
        finally { Gf.Show.Running = running; }
    });

    // The sent item's own medium takes over, unless its file is missing (asked only while such a sound is in use: on a network share that is
    // gone the question holds the send up); the live camera shows no medium of the item. (LoadItem needs the real
    // show: harness phase a134, sound=1.)
    [Fact]
    public void TheSentItemsOwnMediumStopsIt()
    {
        string body = LicenceWiringTests.Method("FrmLaunchShow", "void LoadItem(");
        int at = body.IndexOf("if (mediaBackgroundStyle != MediaBackgroundStyle.None && !missing && FrmMain.frmMain is { SoundFileInUse: true } main", StringComparison.Ordinal);
        Assert.InRange(at, body.IndexOf("if (liveCameraOverridesItem)", StringComparison.Ordinal), body.IndexOf("Remote_LoadItem", StringComparison.Ordinal));
        string file = Path.GetTempFileName();
        Assert.True(Gf.MediaIsThere(file));
        File.Delete(file);
        Assert.False(Gf.MediaIsThere(file));
        Assert.True(Gf.MediaIsThere("<<Capture>>1"), "a camera is no file");
    }

    // A file the player cannot open goes to Windows' player, as before a126: no message, and the player is free.
    [Fact]
    public void ASoundFileThePlayerCannotOpen_GoesToWindowsPlayer() => WithSoundRow((form, player, file, play) =>
    {
        // (asked first: a message box would hold the test)
        Assert.Contains("return PlayUnseen(path, format, start);", LicenceWiringTests.Method("FrmMain.MediaPlayer", "bool PlaySoundFile("));
        Assert.DoesNotContain("MessageBox", LicenceWiringTests.Method("FrmMain.MediaPlayer", "bool PlayUnseen("));
        File.WriteAllText(file, "no sound at all");
        Assert.False(play(file));
        Assert.False(player.InUse);
        Assert.Null(player.UnseenFile);
    });

    // The menu on a row that is no media file: its linked medium (the same-title file), a sound file here with the row's options.
    [Fact]
    public void ASongRowsMenuPlaysItsLinkedSoundInTheAppsPlayer() => WithSoundRow((form, player, file, play) =>
    {
        // (asked first: without it the menu would start Windows' player here)
        Assert.Contains("Gf.Play_Media(songTitle, title, PlaySoundRow);", LicenceWiringTests.Method("FrmMain.MediaPlayer", "void WorshipListPlay()"));
        string media = Gf.Paths.MediaDir;
        using var list = new ListView();
        typeof(FrmMain).GetField("WorshipListItems", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, list);
        list.Items.Add(new ListViewItem([Path.GetFileNameWithoutExtension(file), "T" + Path.ChangeExtension(file, ".txt"), ""]));
        _ = list.Handle;
        list.Items[0].Selected = true;
        var format = Gf.PreviewItem.Format;
        (format.MediaVolume, format.MediaBalance, format.MediaMute, format.MediaRepeat) = (50, 20, 0, 1);
        var live = (Gf.LiveItem.ItemID, Gf.OutputItem.ItemID, Gf.Show.Running, Gf.Show.MediaLocation);
        try
        {
            Gf.Paths.MediaDir = Path.GetDirectoryName(file) + @"\";
            typeof(FrmMain).GetMethod("WorshipListPlay", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
        }
        finally { Gf.Paths.MediaDir = media; }
        Assert.Equal(live, (Gf.LiveItem.ItemID, Gf.OutputItem.ItemID, Gf.Show.Running, Gf.Show.MediaLocation));
        if (!player.InUse) { NothingPlaysHere(file, play); return; }
        Assert.Equal(file, player.UnseenFile);
        var clip = (DShowLib)Get(player, "DShowPlayer")!;
        ((IBasicAudio)Get(clip, "basicAudio")!).get_Volume(out int volume);
        Assert.InRange(volume, -760, -740);
        Assert.True(clip.LoopClip);
        player.Remote_StopItem();
    });

    // The medium given to the row comes first, then the list's; the file of its title only without one (a camera is no file to play).
    [Theory]
    [InlineData("the row's", true)]
    [InlineData("the list's", true)]
    [InlineData("the row's camera", false)]
    [InlineData("none", false)]
    public void ASongRowsMenuPlaysTheSoundGivenToIt(string medium, bool given) => WithSoundRow((form, player, file, play) =>
    {
        Assert.Contains("Gf.Play_Media(songTitle, title, PlaySoundRow);", LicenceWiringTests.Method("FrmMain.MediaPlayer", "void WorshipListPlay()"));
        var (item, format, listFormat, media) = (Gf.PreviewItem, Gf.PreviewItem.Format, Gf.ListFormat, Gf.Paths.MediaDir);
        var before = (item.UseDefaultFormat, item.Type, format.MediaOption, format.MediaLocation, listFormat.MediaOption, listFormat.MediaLocation);
        string folder = Directory.CreateTempSubdirectory("axicultuss-media-").FullName, titled = Path.Combine(folder, "Grace.wav");
        File.Copy(file, titled);
        using var list = new ListView();
        typeof(FrmMain).GetField("WorshipListItems", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, list);
        list.Items.Add(new ListViewItem(["Grace", @"TC:\songs\Grace.txt", ""]));
        _ = list.Handle;
        list.Items[0].Selected = true;
        try
        {
            Gf.Paths.MediaDir = folder + @"\";
            (item.UseDefaultFormat, item.Type) = (medium == "the list's", "T");
            (format.MediaOption, format.MediaLocation) = medium switch { "the row's" => (2, file), "the row's camera" => (3, ""), _ => (0, "") };
            (listFormat.MediaOption, listFormat.MediaLocation) = medium == "the list's" ? (2, file) : (0, "");
            typeof(FrmMain).GetMethod("WorshipListPlay", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null);
            if (!player.InUse) { NothingPlaysHere(file, play); return; }
            Assert.Equal(given ? file : titled, player.UnseenFile);
            player.Remote_StopItem();
        }
        finally
        {
            Gf.Paths.MediaDir = media;
            (item.UseDefaultFormat, item.Type, format.MediaOption, format.MediaLocation, listFormat.MediaOption, listFormat.MediaLocation) = before;
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public void TheMenuCanBePressedOnASongRow_AndItsDoubleClickPlaysNothing()
    {
        Assert.Contains("CMenuWorship_Play.Enabled = WorshipListItems.SelectedItems.Count == 1;", LicenceWiringTests.Method("FrmMain.WorshipList", "WorshipList_MouseUp("));
        string body = LicenceWiringTests.Method("FrmMain.WorshipList", "WorshipListItems_DoubleClick(");
        int media = body.IndexOf("if (Gf.PreviewItem.Type == \"M\")", StringComparison.Ordinal), send = body.IndexOf("if (Gf.Show.Running)", StringComparison.Ordinal);
        Assert.InRange(body.IndexOf("PlaySoundRow(", StringComparison.Ordinal), media, send); // (in the media rows' own part)
        Assert.DoesNotContain("PlaySoundRow(", body[send..]);
        Assert.DoesNotContain("Play_Media", body);
    }

    // The menu played nothing: right only where the file itself does not play either.
    private void NothingPlaysHere(string file, Func<string, bool> play)
    {
        Assert.False(play(file), "the file plays here, but the menu did not play it");
        output.WriteLine("No sound device here: playing not checked.");
    }

    private static object? Get(object of, string field) => of.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(of);

    // (the main form cannot be made in a test: one without its constructor, with the parts the method uses)
    private static void WithSoundRow(Action<FrmMain, FrmLaunchMediaPlayer, string, Func<string, bool>> exercise)
    {
        bool present = Gf.WMP_Present;
        var extensions = Gf.MediaFileExtensions.ToArray();
        var format = Gf.PreviewItem.Format;
        var options = (format.MediaVolume, format.MediaBalance, format.MediaMute, format.MediaRepeat);
        string file = Path.Combine(Path.GetTempPath(), $"axicultuss-silence-{Guid.NewGuid():N}.wav");
        WriteSilence(file, halfSeconds: 120);
        try
        {
            Gf.MediaFileExtensions.Clear();
            Gf.MediaFileExtensions.Add(new MediaExtension { Extension = ".wav", TypeName = MediaBackgroundStyle.Audio.ToString() });
            Gf.MediaFileExtensions.Add(new MediaExtension { Extension = ".mp4", TypeName = MediaBackgroundStyle.Video.ToString() });
            MonitorPresentationTests.RunOnSta(() =>
            {
                Gf.WMP_Present = true;
                using var player = new FrmLaunchMediaPlayer();
                using var status = new StatusStrip();
                for (int i = 0; i < 4; i++) status.Items.Add("");
                var form = (FrmMain)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));
                GC.SuppressFinalize(form);
                void Set(string field, object value) => typeof(FrmMain).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, value);
                Set("_mediaPlayerWindow", player);
                Set("statusStripMain", status);
                Set("_isMediaPlayerHookActive", true); // (no keyboard hook in a test)
                var method = typeof(FrmMain).GetMethod("PlaySoundRow", BindingFlags.Instance | BindingFlags.NonPublic);
                Assert.NotNull(method);
                exercise(form, player, file, method.CreateDelegate<Func<string, bool>>(form));
            });
        }
        finally
        {
            Gf.WMP_Present = present;
            Gf.MediaFileExtensions.Clear();
            Gf.MediaFileExtensions.AddRange(extensions);
            (format.MediaVolume, format.MediaBalance, format.MediaMute, format.MediaRepeat) = options;
            File.Delete(file);
        }
    }

    internal static void WriteSilence(string file, int halfSeconds)
    {
        const int rate = 8000;
        int bytes = rate * halfSeconds; // 16 bit mono
        using var writer = new BinaryWriter(File.Create(file));
        writer.Write("RIFF"u8);
        writer.Write(36 + bytes);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(rate);
        writer.Write(rate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(bytes);
        writer.Write(new byte[bytes]);
    }
}