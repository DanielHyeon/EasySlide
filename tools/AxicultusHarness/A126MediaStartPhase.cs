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
// more than a second, a picture that does not move, a play that ends by itself; since a141 also a picture that stands for the second or
// two for which Windows' MediaElement held it on a monitor that is not the main one, and a clip that is heard while it runs in).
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
        string[] files = MediaStartMeter.Files;
        using var meter = new MediaStartMeter(anyPicture: files.Length > 0);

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

        long silentStart = 0; // (of the file measured)
        async Task Start(string what, bool picture, Action play, bool settle = true)
        {
            long limit = StartLimitMs + silentStart;
            if (settle) await Settle(400);
            MediaElement? watched = null;
            long opened = -1, playing = -1, position = -1, gap = 0;
            string failed = "";
            int shots = 0;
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
                // (from outside: two looks a second apart, the same picture in both is one that stands)
                if (picture && meter.Picture < 0 && shots < (files.Length > 0 ? 2 : 1) && meter.Now > 700 + shots * 1000) SaveScreens($"a126 {what} {++shots}");
                await Task.Delay(5);
                gap = Math.Max(gap, meter.Now - last);
                last = meter.Now;
            }
            while (picture && meter.Now < (files.Length > 0 ? 10_000 : 3000)) await Task.Delay(20); // (does it go on playing?)
            _vm.Media.PropertyChanged -= Changed;
            if (watched != null) { watched.MediaOpened -= Opened; watched.MediaFailed -= Failed; }
            // (whether and when the picture of a file from outside moves is the file's own affair too: held, not failed)
            bool held = picture && (meter.Picture < 0 || meter.Picture > meter.Sound + 700);
            bool early = picture && opened > 20 && meter.Output >= 0 && meter.Output < opened + 200; // (opened by this play: its first 0.3 s are run in, and only what leaves the PC counts)
            bool pass = (files.Length > 0 || (!held && !early)) && meter.Sound >= 0 && meter.Sound <= limit && (!picture || files.Length > 0 || (meter.Picture >= 0 && meter.Picture <= meter.Sound + 2200 && meter.LastSound > 2000 && meter.Changes >= 3));
            Log("A126", $"{(!pass ? "FAIL" : held ? "OPEN" : "PASS")} {what}: sound {meter.Sound}, picture {(picture ? $"{meter.Picture} ({meter.Changes} changes, sound until {meter.LastSound})" : "-")} | play asked {playing}, " +
                $"command returned {returned}, opened {opened}, position moved {position}, longest UI stop after it {gap} ms{(early ? $", HEARD WHILE IT RAN IN at {meter.Output} (or another program was)" : "")}, {_vm.Media.State}, volume {Element()?.Volume:0.##}{failed}" + (_vm.Media.State == MediaPlaybackState.Failed ? $", '{_vm.Media.StatusText}'" : "") + (files.Length > 0 && picture ? $" | picture changes at {meter.ChangeTimes}" : ""));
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

        // The row's double click or its menu's Play Media: a sound file plays here and starts no other program; a video goes to
        // Windows' player, which is really started (and ended here) only for the files given from outside.
        async Task PlayRow(string command, LiveQueueItem row, bool sound, bool real)
        {
            _vm.SelectedItem = row;
            await Settle(600);
            var launcher = typeof(MainViewModel).GetField("_worshipMediaLauncher", Hidden)!;
            var usual = (Func<string, bool>)launcher.GetValue(_vm)!;
            long handed = -1;
            string what = $"{command}, {row.Title}";
            bool watched = real && meter.WatchPlayerOf(row.ContentPath!);
            launcher.SetValue(_vm, (Func<string, bool>)(file => { handed = meter.Now; return !watched || usual(file); }));
            try
            {
                if (sound) await Start(what, false, () => Do(command));
                else
                {
                    meter.Start();
                    Do(command);
                    while (watched && meter.Now < 10_000 && (meter.PlayerSound < 0 || meter.Picture < 0)) await Task.Delay(20);
                    await Settle(700);
                }
                bool own = _vm.Media.State == MediaPlaybackState.Playing;
                Log("A126", $"{((sound ? handed < 0 && own : handed is >= 0 and <= 300 && !own) ? "PASS" : "FAIL")} {what}: plays in the app {own}, handed to Windows' player after {handed} ms, '{_vm.StatusText}'" +
                    (watched ? $"; {meter.Player}: sound {meter.PlayerSound}, picture {meter.Picture}" : ""));
            }
            finally
            {
                launcher.SetValue(_vm, usual);
                if (watched) meter.EndPlayer();
            }
            await Stop();
        }

        // A sound row double clicked while the player holds what the live row shows or sounds: it is handed to Windows' player, and the
        // live row's clip keeps its state (and goes on, when it played).
        async Task BesideLive(string what, LiveQueueItem row)
        {
            _vm.SelectedItem = row;
            await Settle(600);
            var launcher = typeof(MainViewModel).GetField("_worshipMediaLauncher", Hidden)!;
            var usual = (Func<string, bool>)launcher.GetValue(_vm)!;
            string handed = "";
            launcher.SetValue(_vm, (Func<string, bool>)(file => { handed = Path.GetFileName(file); return true; }));
            string Now() => $"{Path.GetFileName(_vm.Media.Source)} {_vm.Media.State}, live {_vm.Session.Current.CurrentItemId}";
            string before = Now();
            var at = Element()?.Position ?? default;
            bool played = _vm.Media.State == MediaPlaybackState.Playing;
            try { Do("WorshipListDoubleClickCommand"); await Settle(700); }
            finally { launcher.SetValue(_vm, usual); }
            var to = Element()?.Position ?? default;
            bool seen = _app.Windows.OfType<OutputWindow>().FirstOrDefault() is { } output && ((System.Windows.FrameworkElement)((System.Windows.FrameworkElement)output.FindName("Scene")).FindName("MediaHost")).IsVisible;
            bool pass = handed == Path.GetFileName(row.ContentPath) && Now() == before && (played ? to > at : to == at);
            Log("A126", $"{(pass ? "PASS" : "FAIL")} {what}, {row.Title} double clicked: handed over '{handed}', before [{before}, {at.TotalSeconds:0.0} s], after [{Now()}, {to.TotalSeconds:0.0} s], the clip's picture shown {seen}");
        }

        // A sound file started by the operator (its row, or a141 any other button), then the show: heard on and not started again across rows without a medium and the show's end,
        // gone when a video row is sent, which plays at once.
        TimeSpan last = default;
        async Task HandSound(string command, Action play, LiveQueueItem sound, LiveQueueItem song, LiveQueueItem bible, LiveQueueItem video)
        {
            async Task Look(string what, bool expected)
            {
                var from = _vm.Media.Source == sound.ContentPath ? _vm.Media.Position : default;
                meter.Start();
                while (meter.Now < 1200) await Task.Delay(20);
                bool heard = meter.LastSound > 900, own = _vm.Media.Source == sound.ContentPath && _vm.Media.State == MediaPlaybackState.Playing;
                bool pass = heard == expected && own == expected && (!expected || (_vm.Media.Position > from && from > last));
                last = _vm.Media.Position;
                Log("A126", $"{(pass ? "PASS" : "FAIL")} {command}, then {what}: {(heard ? "HEARD" : "silent")}, {Path.GetFileName(_vm.Media.Source)} {_vm.Media.State} at {last.TotalSeconds:0.0} s, show {_vm.IsShowRunning}, live {_vm.Session.Current.CurrentItemId}");
            }
            async Task Send(LiveQueueItem row) { _vm.SelectedItem = row; await Settle(400); await Exec("GoLiveCommand", null, 1200); }
            _vm.SelectedItem = sound;
            await Settle(600);
            play();
            last = default;
            await Settle(700);
            await Look("nothing", true);
            await Send(song);
            await Look("the show started with a song", true);
            await Send(bible);
            await Look("a Bible row sent", true);
            await Exec("StopLiveCommand", null, 1500);
            await Look("the show ended", true);
            await Send(song);
            await Look("the show started again", true);
            await Send(video);
            Log("A126", $"{(_vm.Media.Source == video.ContentPath && _vm.Media.State == MediaPlaybackState.Playing ? "PASS" : "FAIL")} {command}, then a video row sent: the sound is over and the video plays (a141): {Path.GetFileName(_vm.Media.Source)} {_vm.Media.State} at {_vm.Media.Position.TotalSeconds:0.0} s");
            await Exec("StopLiveCommand", null, 1500);
        }

        // Files given from outside, each read from the disk at its first start. Twice, so that the second round tells the app's own first
        // play from the file's.
        async Task Church()
        {
            var rows = files.Select(Row).ToList();
            _vm.LoadQueue([.. queue, Song("a126 other", ""), .. rows]);
            var other = _vm.Queue[^(rows.Count + 1)];
            var output = (IOutputWindowService)Get(_vm, "_output")!;
            var usual = _vm.SelectedOutputDisplay;
            var audience = _vm.OutputDisplays.First(d => !d.IsPrimary);
            _vm.SelectedOutputDisplay = audience;
            Log("A126", $"INFO output on {audience.Name}, the whole screen as in a service");
            async Task OpenOutput() { await Exec("OpenOutputCommand", null, 700); output.MoveTo(audience, windowed: false); await Settle(800); }
            await OpenOutput();
            foreach (int round in new[] { 1, 2 })
            for (int i = 0; i < files.Length; i++)
            {
                var row = _vm.Queue[^(files.Length - i)];
                bool sound = Path.GetExtension(files[i]) == ".mp3";
                string name = $"[{round}] {Path.GetFileName(files[i])}";
                silentStart = MediaStartMeter.SilentStart(files[i], 0.03f);
                Log("A126", $"INFO {name}: {new FileInfo(files[i]).Length / 1048576.0:0.0} MB, silent for its first {silentStart} ms at the volume used");
                async Task Leave() { await Stop(); _vm.SelectedItem = other; await Settle(600); MediaStartMeter.ForgetCached(files[i]); }
                if (!sound) await OpenOutput(); else await Exec("CloseOutputCommand", null, 1500);
                await Leave();
                _vm.SelectedItem = row;
                await Settle(1500);
                await Start($"{name}, play button, first", !sound, () => _vm.Media.PlayPauseCommand.Execute(null));
                await Stop();
                await Start($"{name}, play button, after a stop", !sound, () => _vm.Media.PlayPauseCommand.Execute(null));
                await Leave();
                await Start($"{name}, play button at once after the row's click", !sound, () => { _vm.SelectedItem = row; _vm.Media.PlayPauseCommand.Execute(null); });
                await Leave();
                _vm.SelectedItem = row;
                await Settle(600);
                await Start($"{name}, play on output (row menu)", !sound, () => Do("PlaySelectedWorshipMediaOnOutputCommand"));
                await Leave();
                _vm.OutputItem = row;
                await Start($"{name}, output play button", !sound, () => Do("PlayOutputMediaCommand"));
                await Leave();
                if (!sound) await Exec("CloseOutputCommand", null, 1500);
                await PlayRow("WorshipListDoubleClickCommand", row, sound, real: true);
            }
            await Exec("CloseOutputCommand", null, 1500);
            _vm.SelectedOutputDisplay = usual;
        }

        try
        {
            settings.Set(AxicultusSettingKeys.DefaultMediaFormat, "52=3>54=4>");
            if (files.Length > 0) { await Church(); return; }
            var rows = new List<LiveQueueItem>(queue) { Song("a126 video", $"50=2>51={clip}>52=3>54=4>"), Row(tone), Row(clip), Row(second), Song("a126 own", $"50=2>51={tone}>52=3>54=4>"), Song("a126 default", "") };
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
            foreach (string command in new[] { "WorshipListDoubleClickCommand", "PlaySelectedWorshipMediaCommand" })
            {
                await PlayRow(command, toneRow, sound: true, real: false);
                await PlayRow(command, clipRow, sound: false, real: false);
            }
            // The menu on a song row with a sound file, then a video, linked to it.
            var panel = (Axicultus.Wpf.Composites.WorshipListPanel)_main.FindName("WorshipListPanel");
            foreach (var (song, sound) in new[] { (ownRow, true), (_vm.Queue[^6], false) })
            {
                string live = $"{_vm.IsShowRunning} {_vm.Session.Current.CurrentItemId} {_vm.OutputItem?.Id}";
                _vm.SelectedItem = song;
                await Settle(300);
                panel.GetType().GetMethod("CMenuWorship_Opened", Hidden)!.Invoke(panel, [panel, new System.Windows.RoutedEventArgs()]);
                bool enabled = ((MenuItem)Get(panel, "CMenuWorship_Play")!).IsEnabled;
                await PlayRow("PlaySelectedWorshipMediaCommand", song, sound, real: false);
                bool same = live == $"{_vm.IsShowRunning} {_vm.Session.Current.CurrentItemId} {_vm.OutputItem?.Id}";
                Log("A126", $"{(enabled && same ? "PASS" : "FAIL")} song row {song.Title}: the menu's Play Media can be pressed {enabled}, live and output item unchanged {same}");
            }
            _vm.SelectedItem = toneRow;
            await Settle(600);
            // The same with the output window open: a video of the preview's button is shown in that window (a sound is not, a141).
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
            await Start("video, output play, it opens its window", true, () => Do("PlayOutputMediaCommand"));
            await Stop();
            await Start("video, output play, again (its window closed with the stop, a141)", true, () => Do("PlayOutputMediaCommand"));
            await Stop();

            // Live.
            await Start("video, sent with the show's start (a141)", true, () => Do("GoLiveCommand"));
            Log("A126", $"live: {_vm.IsShowRunning}, media {_vm.Media.State}, '{_vm.StatusText}'");
            await BesideLive("live video playing", toneRow);
            await Stop();
            await Start("video, live, output play", true, () => Do("PlayOutputMediaCommand"));
            await Pause();
            await Start("video, live, play after a pause (Space)", true, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Pause();
            await Start("video, live, restart item", true, () => Do("RestartCurrentItemCommand"));
            await Stop();
            await BesideLive("live video stopped", toneRow);
            _vm.SelectedItem = toneRow;
            await Settle(600);
            await Start("mp3, sent (a141)", false, () => Do("GoLiveCommand"));
            await Stop();
            await Start("mp3, live, output play", false, () => Do("PlayOutputMediaCommand"));
            await Pause();
            await Start("mp3, live, restart item", false, () => Do("RestartCurrentItemCommand"));
            await BesideLive("live mp3 row playing", secondRow);
            _vm.Media.RestartCommand.Execute(null); // (the tone is short: not at its end during the look)
            await BesideLive("live mp3 row playing, itself", toneRow);
            await Stop();
            await Start("mp3, live, preview play (Ctrl+M)", false, () => _vm.Media.PlayPauseCommand.Execute(null));
            await Stop();

            _vm.SelectedItem = ownRow;
            await Settle(600);
            await Exec("GoLiveCommand", null, 1500);
            await Start("a song's own mp3, live, output play", false, () => Do("PlayOutputMediaCommand"));
            await BesideLive("live song's own mp3 playing", secondRow);
            await Stop();
            settings.Set(AxicultusSettingKeys.DefaultMediaFormat, $"50=2>51={clip}>52=3>54=4>");
            _vm.SelectedItem = defaultRow;
            await Settle(600);
            await Exec("GoLiveCommand", null, 1500);
            await Start("the default video, live, output play", true, () => Do("PlayOutputMediaCommand"));
            await Stop();

            settings.Set(AxicultusSettingKeys.DefaultMediaFormat, "52=3>54=4>");
            await Exec("StopLiveCommand", null, 1500);
            string hand = Path.Combine(_work, "a126 long.wav");
            var tones = new NAudio.Wave.SampleProviders.SignalGenerator(8000, 1) { Gain = 0.3, Frequency = 330 };
            NAudio.Wave.WaveFileWriter.CreateWaveFile16(hand, NAudio.Wave.WaveExtensionMethods.Take(tones, TimeSpan.FromMinutes(5)));
            _vm.LoadQueue([.. queue, Row(hand), Song("a126 words", ""), new LiveQueueItem("a126 bible", "a126 bible", LiveItemKinds.Bible) { Lyrics = "a126" }, Row(clip)]);
            foreach (string command in new[] { "WorshipListDoubleClickCommand", "PlaySelectedWorshipMediaCommand", "PlaySelectedWorshipMediaOnOutputCommand" })
                await HandSound(command, () => Do(command), _vm.Queue[^4], _vm.Queue[^3], _vm.Queue[^2], _vm.Queue[^1]);
            await HandSound("the page's play button", () => _vm.Media.PagePlayCommand.Execute(null), _vm.Queue[^4], _vm.Queue[^3], _vm.Queue[^2], _vm.Queue[^1]);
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
