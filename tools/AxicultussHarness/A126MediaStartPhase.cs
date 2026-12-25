using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;

namespace Harness;

// a126: how long after each way of starting media the first sound is heard and the first picture is seen, on the real
// player and the real sound device: the media window's own preview (its Play button) and the output monitor's player.
// Each start writes one [A126] line: FAIL for sound after more than a second or a picture that does not move, OPEN for the
// known second or two for which the picture of some files stands still on a monitor that is not the main one. No show is started. The output player's volume is full.
internal static partial class Program
{
    private const int StartLimitMs = 1000;

    private static async Task A126Phase(FrmMain form)
    {
        Step("a126");
        string tone = MediaStartMeter.Tone, clip = MediaStartMeter.Clip;
        using var meter = new MediaStartMeter();

        async Task Start(string what, bool picture, Action play)
        {
            await Settle(500);
            meter.Start();
            play();
            long returned = meter.Now;
            await Until(() => meter.Sound >= 0 && (!picture || meter.Picture >= 0), 6000);
            bool pass = meter.Sound is >= 0 and <= StartLimitMs && (!picture || (meter.Picture >= 0 && meter.Picture <= meter.Sound + 2200));
            bool held = picture && meter.Picture > meter.Sound + 700;
            if (!pass) _failed++;
            Log("A126", $"{(!pass ? "FAIL" : held ? "OPEN" : "PASS")} {what}: sound {meter.Sound}, picture {(picture ? $"{meter.Picture} ({meter.Changes} changes)" : "-")} | call returned {returned}");
            await Settle(700);
        }

        foreach (string file in new[] { tone, clip })
        {
            string kind = Path.GetExtension(file);
            using var window = new FrmMediaPlayerControl(new MediaPlayerSettings { Option = 2, Location = file, Volume = 30, CaptureDeviceNumber = 1 });
            window.Show(form);
            await Settle(500);
            var play = Field<Button>(window, "PlayPauseBtn")!;
            var stop = Field<Button>(window, "StopBtn")!;
            await Start($"media window, {kind}, first press", false, play.PerformClick);
            play.PerformClick();
            await Start($"media window, {kind}, press after a pause", false, play.PerformClick);
            stop.PerformClick();
            await Start($"media window, {kind}, press after a stop", false, play.PerformClick);
            stop.PerformClick();
            window.Close();
            await Settle(500);
        }
        try
        {
            foreach (string file in new[] { tone, clip })
            {
                string kind = Path.GetExtension(file);
                bool video = file == clip;
                await Start($"output monitor, {kind}, first", video, () => Call(form, "PlayMediaOnOutputMonitor", file));
                Call(form, "PausePlayMedia");
                await Start($"output monitor, {kind}, play after a pause", false, () => Call(form, "PausePlayMedia"));
                form.CloseMediaPlayer();
                await Start($"output monitor, {kind}, again", video, () => Call(form, "PlayMediaOnOutputMonitor", file));
                form.CloseMediaPlayer();
            }
        }
        finally { form.CloseMediaPlayer(); }
        await Settle(500);
    }
}
