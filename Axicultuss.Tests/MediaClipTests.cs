#nullable enable
using System;
using System.IO;
using System.Reflection;
using Axicultus.Module;
using DirectShowLib;
using Xunit;
using Xunit.Abstractions;

namespace Axicultus.Tests;

// a140: the player's clip as the media page shows and changes it, through the real player with a silent file.
public class MediaClipTests(ITestOutputHelper output)
{
    // The live item lost its mute (set before the file was opened, ended by the volume after it) and never had its balance.
    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void ALiveItemPlaysWithItsVolumeBalanceAndMute(int mute) => WithPlayer((player, file) =>
    {
        var live = Gf.LiveItem;
        var kept = (live.Type, live.ItemID, live.Format);
        try
        {
            (live.Type, live.ItemID) = ("M", file);
            live.Format = new SongFormat { MediaOption = 2, MediaLocation = file, MediaVolume = 50, MediaBalance = 20, MediaMute = mute };
            player.PreparePlayer();
            if (player.Remote_PlayItem() == 0) { output.WriteLine("No sound device here: not checked."); return; }
            Assert.Equal((mute == 1, 193), Sound(player));

            // Stopped and played again: the file is opened anew, as loud as before.
            player.Remote_StopItem();
            player.PausePlayOrRestart();
            Assert.Equal((mute == 1, 193), Sound(player));
        }
        finally { (live.Type, live.ItemID, live.Format) = kept; }
    });

    // What the page's bar, volume and switches do to the clip.
    [Fact]
    public void ThePageMovesTheClipAndChangesItsSound() => WithPlayer((player, file) =>
    {
        var row = new SongFormat { MediaVolume = 80, MediaRepeat = 1 };
        if (player.PlayStandaloneFile(file, unseen: true, row) == 0) { output.WriteLine("No sound device here: not checked."); return; }
        Assert.Equal((file, PlayState.Running, 60, 80, false, true), (player.ClipFile, player.ClipState, player.ClipSeconds, player.ClipVolume, player.ClipMuted, player.ClipRepeats));

        player.Remote_PausePlayItem();
        player.Seek(30);
        Assert.Equal((PlayState.Paused, 30), (player.ClipState, player.ClipPosition)); // (paused stays paused)
        player.Seek(-5);
        Assert.Equal(0, player.ClipPosition);
        player.Seek(500);
        Assert.Equal(60, player.ClipPosition);

        // The volume changes at once and does not end a mute; the mute's end brings the new volume.
        player.SetClipVolume(50);
        Assert.Equal((false, 0), Sound(player));
        player.ToggleStandaloneMute();
        player.SetClipVolume(80);
        player.SetClipVolume(50);
        Assert.True(Sound(player).Muted);
        player.ToggleStandaloneMute();
        Assert.Equal((50, false), (player.ClipVolume, Sound(player).Muted));

        player.ToggleRepeat();
        Assert.False(player.ClipRepeats);

        // Stored nowhere: the file loaded again has the row's options again.
        player.PlayStandaloneFile(file, unseen: true, row);
        Assert.Equal((80, false, true), (player.ClipVolume, player.ClipMuted, player.ClipRepeats));

        // Stopped: no length, so nothing to move.
        player.Remote_StopItem();
        player.Seek(10);
        Assert.Equal((PlayState.Stopped, 0, 0), (player.ClipState, player.ClipSeconds, player.ClipPosition));
    });

    // The place set before the play is where the clip begins, also after a stop; the play after it begins at the start again.
    [Fact]
    public void AClipStartsAtThePlaceSetForItOnce() => WithPlayer((player, file) =>
    {
        if (player.PlayStandaloneFile(file, unseen: true, start: 30) == 0) { output.WriteLine("No sound device here: not checked."); return; }
        Assert.Equal((PlayState.Running, 30), (player.ClipState, player.ClipPosition));
        player.Remote_ResumeItemFromStart();
        Assert.Equal((PlayState.Running, 0), (player.ClipState, player.ClipPosition));

        player.Remote_StopItem();
        player.NextStart = 40;
        player.PausePlayOrRestart(); // (the key and the media button)
        Assert.Equal((PlayState.Running, 40, 0.0), (player.ClipState, player.ClipPosition, player.NextStart));
        player.Remote_StopItem();
        player.PausePlayOrRestart();
        Assert.Equal(0, player.ClipPosition);

        player.Remote_StopItem();
        player.NextStart = 40;
        player.PlayStandaloneFile(file, unseen: true); // (loaded anew: another row's play)
        Assert.Equal((0, 0.0), (player.ClipPosition, player.NextStart));
    });

    // DShowLib calls an ended clip running: the media button's first press paused it, the second played it, "stopped" all the while.
    [Fact]
    public void AnEndedLiveClipPlayedAgainByTheMediaButtonIsCalledPlaying() => WithPlayer((player, file) =>
    {
        var live = Gf.LiveItem;
        var kept = (live.Type, live.ItemID, live.Format);
        try
        {
            (live.Type, live.ItemID) = ("M", file);
            live.Format = new SongFormat { MediaOption = 2, MediaLocation = file };
            player.PreparePlayer();
            if (player.Remote_PlayItem() == 0) { output.WriteLine("No sound device here: not checked."); return; }
            for (var end = DateTime.UtcNow.AddSeconds(5); player.PlayingOrPaused && DateTime.UtcNow < end; System.Threading.Thread.Sleep(10)) System.Windows.Forms.Application.DoEvents();
            Assert.Equal(PlayState.Stopped, player.ClipState);
            foreach (var state in new[] { PlayState.Running, PlayState.Paused, PlayState.Running })
            {
                player.Remote_PausePlayItem();
                Assert.Equal((state, state == PlayState.Running), (player.ClipState, player.Remote_ItemPlayingStatus()));
            }
        }
        finally { (live.Type, live.ItemID, live.Format) = kept; }
    }, seconds: 1);

    // The bar moved after the end: the clip waits at that place and does not play by itself.
    [Fact]
    public void AnEndedClipMovedByTheBarWaitsThere() => WithPlayer((player, file) =>
    {
        var live = Gf.LiveItem;
        var kept = (live.Type, live.ItemID, live.Format);
        try
        {
            (live.Type, live.ItemID) = ("M", file);
            live.Format = new SongFormat { MediaOption = 2, MediaLocation = file };
            player.PreparePlayer();
            if (player.Remote_PlayItem() == 0) { output.WriteLine("No sound device here: not checked."); return; }
            for (var end = DateTime.UtcNow.AddSeconds(5); player.PlayingOrPaused && DateTime.UtcNow < end; System.Threading.Thread.Sleep(10)) System.Windows.Forms.Application.DoEvents();
            player.Seek(0);
            Assert.Equal((PlayState.Paused, 0, false), (player.ClipState, player.ClipPosition, player.Remote_ItemPlayingStatus()));
            System.Threading.Thread.Sleep(300);
            Assert.Equal(0, player.ClipPosition);
        }
        finally { (live.Type, live.ItemID, live.Format) = kept; }
    }, seconds: 1);

    // The tests' settings are never the real profile's (TestSettingsFile).
    [Fact]
    public void TheTestsHaveTheirOwnSettingsFile()
    {
        TestSettingsFile.Check(Axicultus.Util.RegUtil.Profile.FilePath);
        Assert.Throws<InvalidOperationException>(() => TestSettingsFile.Check(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Axicultuss", "settings.json")));
    }

    // The camera button's camera keeps the settings' sound. A camera that is not there is the chosen one: with none chosen, a
    // camera of this PC would be taken and saved.
    [Fact]
    public void TheLiveCameraHasTheSettingsSound() => WithPlayer((player, _) =>
    {
        var set = Gf.MediaOutput;
        var kept = (set.CamVolume, set.CamBalance, set.CamMute, set.CamDevicePath, set.CamDeviceName, Gf.ShowLiveCam);
        try
        {
            CaptureDevices.Lister = () => [];
            CaptureDevices.DevicesChanged();
            (set.CamVolume, set.CamBalance, set.CamMute, set.CamDevicePath, set.CamDeviceName) = (35, -20, true, "no-such-device", "none");
            player.GetType().GetMethod("LoadLiveCam", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(player, null);
            Assert.Equal((35, -20, true), (player.ClipVolume, player.ClipBalance, player.ClipMuted));
            Assert.Null(Axicultus.Util.RegUtil.Profile.ReadValue("monitors", "LiveCamDevicePath")); // (nothing was saved)
        }
        finally
        {
            (set.CamVolume, set.CamBalance, set.CamMute, set.CamDevicePath, set.CamDeviceName, Gf.ShowLiveCam) = kept;
            CaptureDevices.Lister = CaptureDevices.List;
            CaptureDevices.DevicesChanged();
        }
    });

    // The quieter side plays (100 - |balance|) % of the full level, linear, as in Axicultus; in DirectShow's 1/100 dB.
    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, -8)]
    [InlineData(-10, -91)] // (90 %)
    [InlineData(20, 193)]
    [InlineData(-50, -602)] // (50 %)
    [InlineData(98, 3397)]
    [InlineData(100, 10000)] // (silent)
    [InlineData(-100, -10000)]
    [InlineData(101, 0)] // (no balance)
    public void TheBalanceIsLinear(int balance, int attenuation) => Assert.Equal(attenuation, DShowLib.BalanceAttenuation(balance));

    // A live clip's repeat chosen on the page stays through a pause (each start read the live item's again).
    [Fact]
    public void ALiveClipsChosenRepeatStaysThroughAPause() => WithPlayer((player, file) =>
    {
        var live = Gf.LiveItem;
        var kept = (live.Type, live.ItemID, live.Format, live.RotateTotal);
        try
        {
            (live.Type, live.ItemID, live.RotateTotal) = ("M", file, 0);
            live.Format = new SongFormat { MediaOption = 2, MediaLocation = file };
            player.PreparePlayer();
            if (player.Remote_PlayItem() == 0) { output.WriteLine("No sound device here: not checked."); return; }
            player.ToggleRepeat();
            player.Remote_PausePlayItem();
            player.Remote_PausePlayItem();
            Assert.True(player.ClipRepeats);
            player.Remote_PlayItem();
            Assert.False(player.ClipRepeats);
        }
        finally { (live.Type, live.ItemID, live.Format, live.RotateTotal) = kept; }
    });

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(-3, "00:00")]
    [InlineData(754, "12:34")]
    [InlineData(3599, "59:59")]
    [InlineData(3600, "1:00:00")] // (it read "00:00")
    [InlineData(3723, "1:02:03")]
    [InlineData(90061, "25:01:01")]
    public void AClipsTimeHasItsHours(int seconds, string text) => Assert.Equal(text, DShowLib.TimeText(seconds));

    // (muted, balance) of the graph; the volume, when not muted, is the row's 50 %.
    private static (bool Muted, int Balance) Sound(FrmLaunchMediaPlayer player)
    {
        var audio = (IBasicAudio)Get(Get(player, "DShowPlayer")!, "basicAudio")!;
        audio.get_Volume(out int volume);
        audio.get_Balance(out int balance);
        if (volume > -9000) Assert.InRange(volume, -760, -740); // (2500 log10 0.5)
        return (volume <= -9000, balance);
    }

    private static object? Get(object of, string field) => of.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(of);

    internal static void WithPlayer(Action<FrmLaunchMediaPlayer, string> exercise, int seconds = 60)
    {
        bool present = Gf.WMP_Present;
        string file = Path.Combine(Path.GetTempPath(), $"axicultuss-silence-{Guid.NewGuid():N}.wav");
        UnseenAudioTests.WriteSilence(file, halfSeconds: seconds * 2);
        try
        {
            MonitorPresentationTests.RunOnSta(() =>
            {
                Gf.WMP_Present = true;
                using var player = new FrmLaunchMediaPlayer();
                try { exercise(player, file); }
                finally { player.Remote_StopItem(); }
            });
        }
        finally
        {
            Gf.WMP_Present = present;
            File.Delete(file);
        }
    }
}
