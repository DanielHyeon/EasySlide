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
        Assert.Equal(1400, balance);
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
            Assert.False(play(@"C:\media\clip.mp4"), "a video goes to Windows' player");
            Assert.Empty(told);
            string gone = Path.ChangeExtension(file, ".gone.wav");
            Assert.True(play(gone), "it is dealt with: no other program, not sent live");
            Assert.Contains(gone, Assert.Single(told));
            Assert.False(player.InUse);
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