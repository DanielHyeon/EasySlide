using System;
using System.IO;
using System.Reflection;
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
        string[] files = MediaStartMeter.Files is { Length: > 0 } given ? given : [tone, clip];
        bool church = files[0] != tone;
        long silentStart = 0; // (of the file measured)
        using var meter = new MediaStartMeter(anyPicture: church);
        // (the meter looks for any other picture on the screens that are not the main one)
        var monitors = (Gf.Monitors.OutputName, Gf.Monitors.OutputOption);
        if (church) (Gf.Monitors.OutputName, Gf.Monitors.OutputOption) = (Array.Find(Screen.AllScreens, screen => !screen.Primary)!.DeviceName, 0);
        Log("A126", $"INFO output monitor {Axicultus.Util.DisplayInfo.ResolveLaunchDisplays()}");

        async Task Start(string what, bool picture, Action play)
        {
            await Settle(500);
            meter.Start();
            play();
            long returned = meter.Now;
            await Until(() => meter.Sound >= 0 && (!picture || meter.Picture >= 0), church ? 10_000 : 6000);
            bool pass = meter.Sound >= 0 && meter.Sound <= StartLimitMs + silentStart && (!picture || church || (meter.Picture >= 0 && meter.Picture <= meter.Sound + 2200));
            bool held = picture && (meter.Picture < 0 || meter.Picture > meter.Sound + 700);
            if (!pass) _failed++;
            Log("A126", $"{(!pass ? "FAIL" : held ? "OPEN" : "PASS")} {what}: sound {meter.Sound}, picture {(picture ? $"{meter.Picture} ({meter.Changes} changes)" : "-")} | call returned {returned}" + (church && picture ? $" | picture changes at {meter.ChangeTimes}" : ""));
            await Settle(700);
        }

        foreach (string file in files)
        {
            string kind = church ? Path.GetFileName(file) : Path.GetExtension(file);
            silentStart = church ? MediaStartMeter.SilentStart(file, 1) : 0;
            if (church) Log("A126", $"INFO {kind}: {new FileInfo(file).Length / 1048576.0:0.0} MB, silent for its first {silentStart} ms");
            MediaStartMeter.ForgetCached(file);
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
            foreach (string file in files)
            {
                string kind = church ? Path.GetFileName(file) : Path.GetExtension(file);
                bool video = Path.GetExtension(file) == ".mp4";
                silentStart = church ? MediaStartMeter.SilentStart(file, 1) : 0;
                MediaStartMeter.ForgetCached(file);
                await Start($"output monitor, {kind}, first", video, () => typeof(FrmMain).GetMethod("PlayMediaOnOutputMonitor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [file, null, 0.0]));
                Call(form, "PausePlayMedia");
                await Start($"output monitor, {kind}, play after a pause", false, () => Call(form, "PausePlayMedia"));
                form.CloseMediaPlayer();
                await Start($"output monitor, {kind}, again", video, () => typeof(FrmMain).GetMethod("PlayMediaOnOutputMonitor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [file, null, 0.0]));
                form.CloseMediaPlayer();
            }
        }
        finally { form.CloseMediaPlayer(); (Gf.Monitors.OutputName, Gf.Monitors.OutputOption) = monitors; }
        // The row's double click and its menu's Play Media: a sound file plays here and starts no other program; a video goes to
        // Windows' player, which is really started and ended here (skipped when it runs already).
        var list = Field<ListView>(form, "WorshipListItems")!;
        foreach (string file in files)
        {
            bool sound = Path.GetExtension(file) == ".mp3";
            silentStart = church ? MediaStartMeter.SilentStart(file, 1) : 0;
            var row = new ListViewItem([Path.GetFileName(file), "M" + file, "52=30>54=4>", "", "", ""]);
            list.Items.Add(row);
            try
            {
                foreach (string how in new[] { "WorshipListItems_DoubleClick", "CMenuWorship_Play_Click" })
                {
                    string what = $"{how}, {Path.GetFileName(file)}";
                    if (!meter.WatchPlayerOf(file)) { Log("A126", $"NOTE step not run: {what}: Windows' player for it runs already or is not known"); continue; }
                    foreach (ListViewItem other in list.SelectedItems) other.Selected = false;
                    row.Selected = true;
                    Call(form, "WorshipListIndexChanged");
                    MediaStartMeter.ForgetCached(file);
                    await Settle(700);
                    meter.Start();
                    Call(form, how, form, EventArgs.Empty);
                    await Until(() => meter.Sound >= 0 || meter.PlayerSound >= 0 && (sound || !church || meter.Picture >= 0), 10_000);
                    await Settle(1000); // (a player started late)
                    bool started = meter.PlayerProcesses.Length > 0;
                    bool pass = sound ? !started && meter.Sound >= 0 && meter.Sound <= StartLimitMs + silentStart : started && meter.Sound < 0;
                    if (!pass) _failed++;
                    Log("A126", $"{(pass ? "PASS" : "FAIL")} {what}: sound in the app {meter.Sound}; {meter.Player} started {started}, its sound {meter.PlayerSound}" + (church && !sound ? $", its picture {meter.Picture}" : ""));
                    meter.EndPlayer();
                    form.CloseMediaPlayer();
                    await Settle(500);
                }
            }
            finally { list.Items.Remove(row); meter.EndPlayer(); form.CloseMediaPlayer(); }
        }
        Call(form, "WorshipListIndexChanged");
        await Settle(500);
    }
}
