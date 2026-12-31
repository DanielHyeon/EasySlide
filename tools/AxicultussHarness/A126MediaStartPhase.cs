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
                await Start($"output monitor, {kind}, first", video, () => typeof(FrmMain).GetMethod("PlayMediaOnOutputMonitor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [file, null, 0.0, false]));
                Call(form, "PausePlayMedia");
                await Start($"output monitor, {kind}, play after a pause", false, () => Call(form, "PausePlayMedia"));
                form.StopMediaPlayer();
                await Start($"output monitor, {kind}, again", video, () => typeof(FrmMain).GetMethod("PlayMediaOnOutputMonitor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [file, null, 0.0, false]));
                form.StopMediaPlayer();
            }
        }
        finally { form.StopMediaPlayer(); (Gf.Monitors.OutputName, Gf.Monitors.OutputOption) = monitors; }
        // The row's double click and its menu's Play Media: a sound file plays here and starts no other program; a video goes to
        // Windows' player, which is really started and ended here (skipped when it runs already). The same for the menu on a song row
        // with the file linked by its title: the row's right click opens the menu, and the item is pressed there.
        var list = Field<ListView>(form, "WorshipListItems")!;
        string mediaDir = Gf.Paths.MediaDir;
        string? song = System.Linq.Enumerable.FirstOrDefault(System.Linq.Enumerable.Select(System.Linq.Enumerable.Cast<ListViewItem>(list.Items), i => i.SubItems[1].Text), id => id.StartsWith('D'));
        if (song == null) Log("A126", "NOTE step not run: no song row in the list to take the song of");
        void PressSongMenu(ListViewItem row)
        {
            row.EnsureVisible();
            var menu = Field<ContextMenuStrip>(form, "CMenuWorship")!;
            var play = Field<ToolStripMenuItem>(form, "CMenuWorship_Play")!;
            Call(form, "WorshipList_MouseUp", list, new MouseEventArgs(MouseButtons.Right, 1, row.Bounds.X + 4, row.Bounds.Y + 2, 0));
            Log("A126", $"INFO song row: the menu's Play Media can be pressed {play.Enabled}, Play on Output {Field<ToolStripMenuItem>(form, "CMenuWorship_PlayOnOutput")!.Enabled}");
            meter.Start();
            play.PerformClick();
            menu.Close();
        }
        foreach (string file in files)
        foreach (string id in song == null ? new[] { "M" + file } : ["M" + file, song])
        {
            bool sound = Path.GetExtension(file) == ".mp3";
            silentStart = church ? MediaStartMeter.SilentStart(file, 1) : 0;
            var row = new ListViewItem([id == song ? Path.GetFileNameWithoutExtension(file) : Path.GetFileName(file), id, "52=30>54=4>", "", "", ""]);
            string live = $"{Gf.Show.Running} {Gf.LiveItem.ItemID} {Gf.OutputItem.Type}{Gf.OutputItem.ItemID} {Gf.Show.MediaLocation}";
            list.Items.Add(row);
            try
            {
                if (id == song) Gf.Paths.MediaDir = Path.GetDirectoryName(file) + Path.DirectorySeparatorChar;
                foreach (string how in id == song ? new[] { "song row's menu" } : ["WorshipListItems_DoubleClick", "CMenuWorship_Play_Click"])
                {
                    string what = $"{how}, {Path.GetFileName(file)}";
                    if (!meter.WatchPlayerOf(file)) { Log("A126", $"NOTE step not run: {what}: Windows' player for it runs already or is not known"); continue; }
                    foreach (ListViewItem other in list.SelectedItems) other.Selected = false;
                    row.Selected = true;
                    Call(form, "WorshipListIndexChanged");
                    MediaStartMeter.ForgetCached(file);
                    await Settle(700);
                    meter.Start();
                    if (id == song) PressSongMenu(row); else Call(form, how, form, EventArgs.Empty);
                    await Until(() => meter.Sound >= 0 || meter.PlayerSound >= 0 && (sound || !church || meter.Picture >= 0), 10_000);
                    await Settle(1000); // (a player started late)
                    bool started = meter.PlayerProcesses.Length > 0;
                    bool pass = sound ? !started && meter.Sound >= 0 && meter.Sound <= StartLimitMs + silentStart : started && meter.Sound < 0;
                    pass &= live == $"{Gf.Show.Running} {Gf.LiveItem.ItemID} {Gf.OutputItem.Type}{Gf.OutputItem.ItemID} {Gf.Show.MediaLocation}";
                    if (!pass) _failed++;
                    Log("A126", $"{(pass ? "PASS" : "FAIL")} {what}: sound in the app {meter.Sound}; {meter.Player} started {started}, its sound {meter.PlayerSound}" + (church && !sound ? $", its picture {meter.Picture}" : ""));
                    meter.EndPlayer();
                    form.StopMediaPlayer();
                    await Settle(500);
                }
            }
            finally { Gf.Paths.MediaDir = mediaDir; list.Items.Remove(row); meter.EndPlayer(); form.StopMediaPlayer(); }
        }
        Call(form, "WorshipListIndexChanged");
        await Settle(500);
    }
}
