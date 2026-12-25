using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Controls;
using Axicultus.Wpf;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;

namespace Harness;

// a126: how long after each way of starting media the first sound is heard and the first picture is seen, on the real
// player and the real sound device. Each start writes one [A126] line with its steps. FAIL: a fault of the app (sound after
// more than a second, a picture that does not move, a play that ends by itself). OPEN: the known second or two for which Windows'
// MediaElement holds the picture on a monitor that is not the main one, until it is decided what to do about it.
internal static partial class Program
{
    private const int StartLimitMs = 1000;

    private static async Task A126Phase()
    {
        Ctx("a126 media starts at once");
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        static object? Get(object? of, string field) => of?.GetType().GetField(field, Hidden)?.GetValue(of);
        var settings = (ISettingsService)Get(_vm, "_settings")!;
        object backend = Get(Get(_vm.Media, "_playback"), "_backend")!;
        MediaElement? Element() => Get(backend.GetType().GetProperty("Active", Hidden)!.GetValue(backend) is { } active
            ? Get(active, "_backend") ?? active : null, "_element") as MediaElement;
        string tone = MediaStartMeter.Tone, clip = MediaStartMeter.Clip, second = Path.Combine(_work, "a126 second.mp3");
        File.Copy(tone, second, true); // (in the isolated copy)
        LiveQueueItem Row(string file) => new($"media:{file}", Path.GetFileName(file), LiveItemKinds.Media)
            { ContentPath = file, FormatData = "52=3>54=4>", UseIndividualFormatting = true };
        LiveQueueItem Song(string title, string format) => new("a126:" + title, title, LiveItemKinds.Song)
            { Lyrics = "a126", FormatData = format, UseIndividualFormatting = format.Length > 0 };

        var queue = _vm.Queue.ToList();
        string before = settings.Get(AxicultusSettingKeys.DefaultMediaFormat);
        using var meter = new MediaStartMeter();

        // The output player's window: the harness closes a window it does not expect after a second, and that ended the play.
        void KeepPlayer()
        {
            foreach (var window in _app.Windows.Cast<System.Windows.Window>().Where(w => w.Title == "Axicultus Media Output")) Hold(window, true);
        }

        // The item's media window has a player of its own: its Play button opens the file.
        async Task AssignmentWindow(string file)
        {
            var window = new MediaAssignmentWindow("a126", new ItemMediaOptions(2, file, 3, 0, 4, 1, ""), _work, []) { Owner = _main };
            Hold(window, true);
            window.Show();
            await Settle(600);
            var player = (MediaElement)window.FindName("Player")!;
            void Press(string button) => window.GetType().GetMethod(button + "_Click", Hidden)!.Invoke(window, [window, new System.Windows.RoutedEventArgs()]);
            foreach (string which in new[] { "first press", "press after a stop" })
            {
                meter.Start();
                Press("Play");
                long moved = -1;
                while (meter.Now < 5000 && (meter.Sound < 0 || moved < 0))
                {
                    if (moved < 0 && player.Position > TimeSpan.Zero) moved = meter.Now;
                    await Task.Delay(5);
                }
                Log("A126", $"{(meter.Sound is >= 0 and <= StartLimitMs ? "PASS" : "FAIL")} the item's media window, {Path.GetFileName(file)}, {which}: sound {meter.Sound}, position moved {moved}");
                Press("Stop");
                await Settle(700);
            }
            Hold(window, false);
            window.Close();
            await Settle(400);
        }

        async Task Start(string what, bool picture, Action play, bool settle = true)
        {
            if (settle) await Settle(400);
            MediaElement? watched = null;
            long opened = -1, playing = -1, position = -1, gap = 0;
            string failed = "";
            bool shot = false;
            void Opened(object sender, System.Windows.RoutedEventArgs e) => opened = meter.Now;
            void Failed(object? sender, System.Windows.ExceptionRoutedEventArgs e) => failed += $", the element failed at {meter.Now}: 0x{e.ErrorException.HResult:X8} {e.ErrorException.Message}";
            void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
            {
                if (playing < 0 && _vm.Media.State == MediaPlaybackState.Playing) playing = meter.Now;
            }
            _vm.Media.PropertyChanged += Changed;
            meter.Start();
            play();
            KeepPlayer();
            long returned = meter.Now, last = returned;
            while (meter.Now < 8000 && (meter.Sound < 0 || (picture && meter.Picture < 0) || position < 0))
            {
                if (watched is null && Element() is { } element) { watched = element; watched.MediaOpened += Opened; watched.MediaFailed += Failed; }
                if (position < 0 && watched is { } at && at.Position > TimeSpan.Zero) position = meter.Now;
                if (picture && meter.Picture < 0 && meter.Now > 700 && !shot) { shot = true; SaveScreens("a126 " + what); }
                await Task.Delay(5);
                gap = Math.Max(gap, meter.Now - last);
                last = meter.Now;
            }
            while (picture && meter.Now < 3000) await Task.Delay(20); // (does it go on playing?)
            _vm.Media.PropertyChanged -= Changed;
            if (watched != null) { watched.MediaOpened -= Opened; watched.MediaFailed -= Failed; }
            bool pass = meter.Sound is >= 0 and <= StartLimitMs && (!picture || (meter.Picture >= 0 && meter.Picture <= meter.Sound + 2200 && meter.LastSound > 2000 && meter.Changes >= 3));
            bool held = picture && meter.Picture > meter.Sound + 700;
            Log("A126", $"{(!pass ? "FAIL" : held ? "OPEN" : "PASS")} {what}: sound {meter.Sound}, picture {(picture ? $"{meter.Picture} ({meter.Changes} changes, sound until {meter.LastSound})" : "-")} | play asked {playing}, " +
                $"command returned {returned}, opened {opened}, position moved {position}, longest UI stop after it {gap} ms, {_vm.Media.State}, volume {Element()?.Volume:0.##}{failed}" + (_vm.Media.State == MediaPlaybackState.Failed ? $", '{_vm.Media.StatusText}'" : ""));
            await Settle(700);
        }

        static void SaveScreens(string name)
        {
            int n = 0;
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                using var bitmap = new System.Drawing.Bitmap(screen.Bounds.Width, screen.Bounds.Height);
                using (var graphics = System.Drawing.Graphics.FromImage(bitmap)) graphics.CopyFromScreen(screen.Bounds.Location, System.Drawing.Point.Empty, screen.Bounds.Size);
                using var small = new System.Drawing.Bitmap(bitmap, screen.Bounds.Width / 3, screen.Bounds.Height / 3);
                small.Save(Path.Combine(_logDirectory, $"{string.Join('_', name.Split(Path.GetInvalidFileNameChars()))} {n++}.png"));
            }
        }

        async Task Stop() { _vm.Media.StopCommand.Execute(null); await Settle(700); }
        void Do(string command)
        {
            var c = Command(command)!;
            if (!c.CanExecute(null)) { Log("A126", $"FAIL {command} cannot run"); return; }
            c.Execute(null);
        }
        async Task Pause() { _vm.Media.PlayPauseCommand.Execute(null); await Settle(400); } // (so that the sound heard is the new start's)

        try
        {
            settings.Set(AxicultusSettingKeys.DefaultMediaFormat, "52=3>54=4>");
            var rows = new List<LiveQueueItem>(queue) { Row(tone), Row(clip), Row(second), Song("a126 own", $"50=2>51={tone}>52=3>54=4>"), Song("a126 default", "") };
            _vm.LoadQueue(rows);
            var (toneRow, clipRow, secondRow, ownRow, defaultRow) = (_vm.Queue[^5], _vm.Queue[^4], _vm.Queue[^3], _vm.Queue[^2], _vm.Queue[^1]);

            // The preview's play button (no output window: a sound file has a player of its own).
            _vm.SelectedItem = toneRow;
            await Settle(1500);
            await Start("preview, mp3, first press after the app's start", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Pause();
            await Stop();
            await Settle(40_000, 60_000);
            await Start("preview, mp3, 40 s after the row was selected", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Pause();
            await Start("preview, mp3, press after a pause", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Stop();
            await Start("preview, mp3, press after a stop", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Stop();
            _vm.SelectedItem = ownRow;
            await Settle(600);
            _vm.SelectedItem = toneRow;
            await Settle(600);
            await Start("preview, mp3, row left and selected again", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Stop();
            _vm.SelectedItem = secondRow;
            await Settle(600);
            await Start("preview, another mp3 row", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Stop();
            _vm.SelectedItem = ownRow;
            await Settle(600);
            _vm.SelectedItem = toneRow;
            await Start("preview, mp3, pressed at once after the row's click", false, () => _vm.Media.PlayPauseCommand.Execute(null), settle: false);
            await Stop();
            await AssignmentWindow(tone);
            await AssignmentWindow(clip);
            // The row's double click and its menu's Play Media hand the file to Windows' player for it: how soon, not opened here.
            var launcher = typeof(MainViewModel).GetField("_worshipMediaLauncher", Hidden)!;
            object usual = launcher.GetValue(_vm)!;
            long handed = -1;
            launcher.SetValue(_vm, (Func<string, bool>)(_ => { handed = meter.Now; return true; }));
            try
            {
                foreach (string command in new[] { "WorshipListDoubleClickCommand", "PlaySelectedWorshipMediaCommand" })
                {
                    handed = -1;
                    meter.Start();
                    Do(command);
                    await Settle(700);
                    Log("A126", $"{(handed is >= 0 and <= 300 ? "PASS" : "FAIL")} {command}: the file was handed to Windows' player after {handed} ms");
                }
            }
            finally { launcher.SetValue(_vm, usual); }
            // The same with the output window open: the preview's button plays in that window.
            await Exec("OpenOutputCommand", null, 1500);
            _vm.SelectedItem = clipRow;
            await Settle(600);
            await Start("preview, video, output window open, first press", true, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Pause();
            await Start("preview, video, press after a pause", true, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Stop();
            await Start("preview, video, press after a stop", true, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Stop();
            _vm.SelectedItem = toneRow;
            await Settle(600);
            await Start("preview, mp3, output window open", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Stop();
            await Exec("CloseOutputCommand", null, 1500);

            // The output's play button, a sound file, no output window.
            _vm.OutputItem = toneRow;
            await Start("mp3, output play, first after the app's start", false, () => Do("PlayOutputMediaCommand"));
            await Stop();
            await Start("mp3, output play, again", false, () => Do("PlayOutputMediaCommand"));
            await Pause();
            await Start("mp3, preview play after a pause (Ctrl+M)", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Stop();
            await Start("mp3, preview play", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Pause();
            await Start("mp3, restart button", false, () => _vm.Media.RestartCommand.Execute(null));
            await Stop();
            await Start("mp3, play on output (row menu)", false, () => Do("PlaySelectedWorshipMediaOnOutputCommand"));
            await Stop();

            // A video.
            _vm.SelectedItem = clipRow;
            await Settle(600);
            await Start("video, play on output (row menu), first", true, () => Do("PlaySelectedWorshipMediaOnOutputCommand"));
            await Stop();
            await Start("video, play on output (row menu), again", true, () => Do("PlaySelectedWorshipMediaOnOutputCommand"));
            await Start("video, play on output (row menu), while it still plays", true, () => Do("PlaySelectedWorshipMediaOnOutputCommand"));
            await Pause();
            await Start("video, play on output (row menu), play after a pause", true, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Start("video, play on output (row menu), restart", true, () => _vm.Media.RestartCommand.Execute(null));
            for (int i = 0; i < 120 && _vm.Media.State == MediaPlaybackState.Playing; i++) await Task.Delay(100);
            await Start("video, play on output (row menu), after it ended by itself", true, () => Do("PlaySelectedWorshipMediaOnOutputCommand"));
            await Stop();
            _vm.OutputItem = clipRow;
            await Start("video, output play, the output window opens", true, () => Do("PlayOutputMediaCommand"));
            await Stop();
            await Start("video, output play, again", true, () => Do("PlayOutputMediaCommand"));
            await Stop();

            // Live.
            await Exec("GoLiveCommand", null, 1500);
            Log("A126", $"live: {_vm.IsShowRunning}, media {_vm.Media.State}, '{_vm.StatusText}'");
            await Start("video, live, output play", true, () => Do("PlayOutputMediaCommand"));
            await Pause();
            await Start("video, live, play after a pause (Space)", true, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Pause();
            await Start("video, live, restart item", true, () => Do("RestartCurrentItemCommand"));
            await Stop();
            _vm.SelectedItem = toneRow;
            await Settle(600);
            await Exec("GoLiveCommand", null, 1500);
            await Start("mp3, live, output play", false, () => Do("PlayOutputMediaCommand"));
            await Pause();
            await Start("mp3, live, restart item", false, () => Do("RestartCurrentItemCommand"));
            await Stop();
            await Start("mp3, live, preview play (Ctrl+M)", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Stop();

            _vm.SelectedItem = ownRow;
            await Settle(600);
            await Exec("GoLiveCommand", null, 1500);
            await Start("a song's own mp3, live, output play", false, () => Do("PlayOutputMediaCommand"));
            await Stop();
            settings.Set(AxicultusSettingKeys.DefaultMediaFormat, $"50=2>51={clip}>52=3>54=4>");
            _vm.SelectedItem = defaultRow;
            await Settle(600);
            await Exec("GoLiveCommand", null, 1500);
            await Start("the default video, live, output play", true, () => Do("PlayOutputMediaCommand"));
            await Stop();
        }
        finally
        {
            _vm.Media.Unload();
            await Exec("CloseOutputCommand", null, 1500);
            settings.Set(AxicultusSettingKeys.DefaultMediaFormat, before);
            _vm.OutputItem = null;
            _vm.LoadQueue(queue);
            await Settle(300);
        }
    }
}
