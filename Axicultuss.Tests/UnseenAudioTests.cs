#nullable enable
using System;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using Axicultus.Global;
using Axicultus.Module;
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