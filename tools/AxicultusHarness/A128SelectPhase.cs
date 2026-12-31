using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Wpf;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

// a128: a media row that is only selected changes nothing on the audience's screen. The pixels of the screen itself are read
// (every 8th in both directions), from before the selection until some seconds after it. The clip is made here: blue and red
// in turn, without sound; the sound file is silent. "a128" needs no PowerPoint, "a128ppt" starts the first deck of the copy's list.
internal static partial class Program
{
    private static void A128(bool pass, string what) => Log("A128", (pass ? "PASS " : "FAIL ") + what);

    // a141: the DirectShow way, which the app takes when Windows' player failed twice on a file; null while the element plays it.
    private static DirectShowVideo? A128Graph(OutputWindow output)
        => (typeof(OutputWindow).GetField("_backend", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(output) as WpfMediaElementPlaybackBackend)?.FileGraph;

    // The place of the player that has the clip. (The element stands at 0 for good while DirectShow plays.)
    private static TimeSpan A128Clock(OutputWindow output, out string way)
    {
        var graph = A128Graph(output);
        way = graph is null ? "" : " (DirectShow)";
        if (graph is null) return output.Scene.OutputMediaElement.Position;
        ((DirectShowLib.IMediaSeeking)typeof(DirectShowVideo).GetField("_graph", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(graph)!).GetCurrentPosition(out long at);
        return TimeSpan.FromTicks(at);
    }

    // The clip's colour at a point of the picture: 'r', 'b' or 'm'; ' ' is not the clip. Two colours are a moving picture, whatever a clock says.
    private static char A128Clip(int p)
    {
        int r = p >> 16 & 255, g = p >> 8 & 255, b = p & 255;
        return g < 80 && Math.Max(r, b) > 170 ? r > 170 && b > 170 ? 'm' : r > 170 ? 'r' : 'b' : ' ';
    }

    private static async Task<bool> A128Moves(Rectangle screen, int ms)
    {
        var spot = new Rectangle(screen.Left + screen.Width / 4, screen.Top + screen.Height / 4, 8, 8);
        var seen = new HashSet<char>();
        for (var watch = System.Diagnostics.Stopwatch.StartNew(); watch.ElapsedMilliseconds < ms && seen.Count < 2; await Task.Delay(20))
            if (A128Clip(A128Read(spot)[0]) is not ' ' and var colour) seen.Add(colour);
        return seen.Count > 1;
    }

    private static int[] A128Read(Rectangle screen)
    {
        using var shot = new Bitmap(screen.Width, screen.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(screen.Location, System.Drawing.Point.Empty, screen.Size);
        var bits = shot.LockBits(new Rectangle(0, 0, shot.Width, shot.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, shot.PixelFormat);
        try
        {
            var points = new List<int>(shot.Width * shot.Height / 64);
            for (int y = 4; y < shot.Height; y += 8)
                for (int x = 4; x < shot.Width; x += 8) points.Add(Marshal.ReadInt32(bits.Scan0, y * bits.Stride + x * 4) & 0xffffff);
            return [.. points];
        }
        finally { shot.UnlockBits(bits); }
    }

    private static double A128Changed(int[] a, int[] b)
    {
        static int Off(int p, int q) => Math.Abs((p & 255) - (q & 255)) + Math.Abs((p >> 8 & 255) - (q >> 8 & 255)) + Math.Abs((p >> 16) - (q >> 16));
        return a.Where((p, i) => Off(p, b[i]) > 24).Count() / (double)a.Length;
    }

    // Where the changed points lie: a small spot of another program is told from the scene.
    private static string A128Where(Rectangle screen, int[] a, int[] b)
    {
        int columns = (screen.Width - 4 + 7) / 8;
        var spots = Enumerable.Range(0, a.Length).Where(i => a[i] != b[i]).Select(i => new Rectangle(i % columns * 8, i / columns * 8, 8, 8)).ToList();
        return spots.Count == 0 ? "" : $" in {spots.Aggregate(Rectangle.Union)}";
    }

    // Only the output window's own place: the rest of the screen belongs to other programs.
    private static void A128Picture(Rectangle screen, string name)
    {
        using var shot = new Bitmap(screen.Width, screen.Height);
        using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(screen.Location, System.Drawing.Point.Empty, screen.Size);
        shot.Save(Path.Combine(_logDirectory, name + ".png"));
    }

    private static Rectangle A128Place(OutputWindow output)
    {
        GetWindowRect(new System.Windows.Interop.WindowInteropHelper(output).Handle, out Rect32 place);
        return Rectangle.FromLTRB(place.Left, place.Top, place.Right, place.Bottom);
    }

    private static double A128Black(int[] a) => a.Count(p => (p & 255) < 12 && (p >> 8 & 255) < 12 && p >> 16 < 12) / (double)a.Length;

    // The screen while and after a change of the operator's: how much of it ever differed from the screen before.
    private static async Task A128Same(Rectangle screen, string what, Func<Task> change, int ms = 2500, bool fails = true)
    {
        var before = A128Read(screen);
        double most = 0;
        string where = "";
        long first = -1;
        bool stop = false;
        var watch = Stopwatch.StartNew();
        var reader = Task.Run(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                var now = A128Read(screen);
                double changed = A128Changed(before, now);
                if (changed > 0.001 && first < 0) first = watch.ElapsedMilliseconds;
                if (changed > most) (most, where) = (changed, A128Where(screen, before, now));
            }
        });
        await change();
        await Task.Delay(ms);
        Volatile.Write(ref stop, true);
        await reader;
        Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
        var after = A128Read(screen);
        string line = $"{what}: at most {most:P1} of the screen changed{where} (first after {first} ms), {A128Changed(before, after):P1} at the end; black {A128Black(before):P0} -> {A128Black(after):P0}; media {_vm.Media.State} {_vm.Media.MediaType}, live {_vm.Session.Current.State}";
        if (fails) A128(most <= 0.001, line); else Log("A128", "NOTE " + line);
        if (most > 0.001) A128Picture(screen, "a128 " + string.Join('_', what.Split(Path.GetInvalidFileNameChars())));
    }

    private static (string Clip, string Clip2, string Sound) A128Media()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_work, "a128")).FullName;
        string clip = Path.Combine(folder, "a128 clip.avi"), clip2 = Path.Combine(folder, "a128 second clip.avi"), sound = Path.Combine(folder, "a128 silence.mp3");
        const int w = 160, h = 90, n = 450, size = w * h * 3;
        using (var b = new BinaryWriter(File.Create(clip)))
        {
            void Text(string t) => b.Write(System.Text.Encoding.ASCII.GetBytes(t));
            void Ints(params int[] values) { foreach (int v in values) b.Write(v); }
            const int movi = 4 + n * (8 + size), stream = 4 + 8 + 56 + 8 + 40, header = 4 + 8 + 56 + 8 + stream;
            Text("RIFF"); Ints(4 + 8 + header + 8 + movi + 8 + 16 * n); Text("AVI LIST"); Ints(header); Text("hdrlavih");
            Ints(56, 33333, size * 30, 0, 0x10, n, 0, 1, size, w, h, 0, 0, 0, 0);
            Text("LIST"); Ints(stream); Text("strlstrh"); Ints(56); Text("vidsDIB "); Ints(0, 0, 0, 1, 30, 0, n, size, -1, size, 0, w | h << 16);
            Text("strf"); Ints(40, 40, w, h, 1 | 24 << 16, 0, size, 0, 0, 0, 0);
            Text("LIST"); Ints(movi); Text("movi");
            var blue = new byte[size];
            var red = new byte[size];
            for (int i = 0; i < size; i += 3) blue[i] = red[i + 2] = 255;
            for (int i = 0; i < n; i++) { Text("00db"); Ints(size); b.Write(i / 7 % 2 == 0 ? blue : red); }
            Text("idx1"); Ints(16 * n);
            for (int i = 0; i < n; i++) { Text("00db"); Ints(0x10, 4 + i * (8 + size), size); }
        }
        File.Copy(clip, clip2, true);
        using (var file = File.Create(sound))
            for (int i = 0; i < 400; i++) // (10 s of empty MPEG-1 layer 3 frames)
            {
                file.Write([0xFF, 0xFB, 0x90, 0x64]);
                file.Write(new byte[413]);
            }
        return (clip, clip2, sound);
    }

    private static LiveQueueItem A128Row(string name, string source) => new("a128:" + name, name, LiveItemKinds.Media) { ContentPath = source };

    private static async Task A128Phase()
    {
        foreach (bool panel in new[] { true, false }) await A128Run(panel);
    }

    private static async Task A128Run(bool panel)
    {
        string with = panel ? "panel on, " : "panel off, ";
        Ctx("a128 " + with);
        var settings = _sp.GetRequiredService<ISettingsService>();
        var (showPanel, back) = (settings.Get(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel), settings.Get(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb));
        var picture = settings.Get(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath);
        var queue = _vm.Queue.ToList();
        var (clip, clip2, sound) = A128Media();
        LiveQueueItem Song(string name) => new("a128:" + name, name, LiveItemKinds.Song) { Lyrics = "[1]\n" + name + " line one\nline two\n[2]\nlast" };
        try
        {
            settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, panel);
            settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, "");
            settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, unchecked((int)0xFF008040)); // (not black: a black box shows)
            _vm.LoadQueue([Song("a128 song"), A128Row("video", clip), A128Row("mp3", sound), A128Row("camera", "<<Capture>>1"), A128Row("second video", clip2), Song("a128 second song")]);
            var (song, video, mp3, camera, video2, song2) = (_vm.Queue[0], _vm.Queue[1], _vm.Queue[2], _vm.Queue[3], _vm.Queue[4], _vm.Queue[5]);
            Task Select(LiveQueueItem row) { _vm.SelectedItem = row; return Task.CompletedTask; }

            _vm.SelectedItem = song2;
            await Settle(800);
            await Exec("GoLiveCommand", null, 2500);
            if (OutputWin() is not OutputWindow output) { A128(false, "no output window"); return; }
            var screen = A128Place(output);
            var secondLive = A128Read(screen);
            _vm.SelectedItem = song;
            await Settle(800);
            await Exec("GoLiveCommand", null, 2500);
            var songLive = A128Read(screen);
            A128(A128Black(songLive) < 0.5 && A128Changed(songLive, secondLive) > 0.001, $"{with}the screen {screen} is read: black {A128Black(songLive):P0}, the two songs differ in {A128Changed(songLive, secondLive):P1}");

            foreach (var row in new[] { video, mp3, camera })
            {
                await A128Same(screen, $"{with}song live, {row.Title} row selected", () => Select(row));
                await A128Same(screen, $"{with}song live, song row selected after {row.Title}", () => Select(song));
                A128(A128Changed(songLive, A128Read(screen)) <= 0.001, $"{with}after that the song is on the screen as before");
            }

            foreach (var (name, command) in new[] { ("Black", "ToggleOutputBlackCommand"), ("Clear", "ToggleOutputClearCommand") })
            {
                await Exec(command, null, 1500);
                await A128Same(screen, $"{with}{name}, video row selected", () => Select(video));
                await Exec(command, null, 1500);
                A128(A128Changed(songLive, A128Read(screen)) <= 0.001, $"{with}{name} taken off with the video row selected: the song is back (black {A128Black(A128Read(screen)):P0})");
                _vm.SelectedItem = song;
                await Settle(1000);
            }

            // F11 sends the preview's row and selects the next one, here a video.
            _vm.SelectedItem = song2;
            await Settle(500);
            await Exec("GoLiveCommand", null, 1500);
            _vm.SelectedItem = song;
            await Settle(500);
            await Exec("SendToOutputAndNextCommand", null, 2500);
            A128(_vm.SelectedItem == video && A128Changed(songLive, A128Read(screen)) <= 0.001, $"{with}F11 on the song before the video row: live '{_vm.Session.Current.CurrentItemTitle}', selected '{_vm.SelectedItem?.Title}', black {A128Black(A128Read(screen)):P0}");

            // Played: how long until the picture is there. A new selection before each play, as an operator does it.
            var seen = new List<long>();
            var moved = new List<long>();
            var middle = new Rectangle(screen.Left + screen.Width / 2, screen.Top + screen.Height / 2, 8, 8);
            static bool Coloured(int p) => (p >> 8 & 255) < 60 && Math.Abs((p >> 16) - (p & 255)) > 150;
            for (int i = 0; i < 10; i++)
            {
                _vm.SelectedItem = song;
                await Settle(500);
                _vm.SelectedItem = video;
                await Settle(1000);
                long shown = -1, position = -1;
                var watch = Stopwatch.StartNew();
                _vm.Media.PlayPauseCommand.Execute(null);
                while (watch.ElapsedMilliseconds < 6000 && (shown < 0 || position < 0))
                {
                    if (shown < 0 && Coloured(A128Read(middle)[0])) shown = watch.ElapsedMilliseconds;
                    if (position < 0 && output.Scene.OutputMediaElement.Position > TimeSpan.Zero) position = watch.ElapsedMilliseconds;
                    await Task.Delay(3);
                }
                seen.Add(shown);
                moved.Add(position);
                if (i == 0)
                {
                    A128Picture(screen, panel ? "a128-plays-panel" : "a128-plays");
                    await Select(song2);
                    await Settle(700);
                    var (one, two) = (_vm.Media.Position, _vm.Media.Source);
                    await Select(video2);
                    await Settle(1200);
                    A128(_vm.Media.State == MediaPlaybackState.Playing && _vm.Media.Source == clip && two == clip && Coloured(A128Read(middle)[0]), $"{with}the clip plays on when other rows are selected: {_vm.Media.State}, {one} -> {_vm.Media.Position}");
                    _vm.Media.PlayPauseCommand.Execute(null);
                    await Settle(800);
                    await A128Same(screen, $"{with}paused, the mp3 row selected", () => Select(mp3), 1500);
                    A128(_vm.Media.State == MediaPlaybackState.Paused && _vm.Media.Source == clip, $"{with}and it stays paused: {_vm.Media.State}");
                }
                _vm.Media.StopCommand.Execute(null);
                await Settle(500);
                if (i == 0) A128(A128Changed(songLive, A128Read(screen)) <= 0.001, $"{with}stopped: the song is back on the screen");
                if (i < 2) A128(_vm.Media.State == MediaPlaybackState.Ready && _vm.Media.Source == _vm.SelectedItem?.ContentPath, $"{with}and the selected row is ready to play: {_vm.Media.State} {Path.GetFileName(_vm.Media.Source)}");
            }
            long Median(List<long> all) => all.Order().ElementAt(all.Count / 2);
            A128(!seen.Contains(-1) && !moved.Contains(-1), $"{with}play after selecting: picture after {Median(seen)} ms (median of {seen.Count}; {string.Join(" ", seen)}), position moved after {Median(moved)} ms ({string.Join(" ", moved)})");

            // The clip's own row goes live, plays, stops and stays when other rows are selected. It is taken down by another clip that is
            // played over it. Then it is only selected again, and the scene changes for other reasons.
            _vm.SelectedItem = video;
            await Settle(700);
            await Exec("GoLiveCommand", null, 1500);
            await PlayAndStop();
            await A128Same(screen, $"{with}the video row live and stopped, the song row selected", () => Select(song));
            await TakeDown();
            var title = A128Read(screen);
            A128(A128Black(title) < 0.5, $"{with}the video row live, its clip taken down by another one: its title stands, black {A128Black(title):P0}");
            await A128Same(screen, $"{with}the live video row only selected again", () => Select(video));
            void TitleStands(string after) { var now = A128Read(screen); A128(A128Changed(title, now) <= 0.001, $"{with}{after}: {A128Changed(title, now):P1} differs from the title, black {A128Black(now):P0}, media {_vm.Media.State}"); }
            _vm.Session.SetLyricsAlertMessage("1234");
            await Settle(1200);
            double alert = A128Black(A128Read(screen));
            A128(alert < 0.5, $"{with}a message over it: black {alert:P0}");
            _vm.Session.SetLyricsAlertMessage("");
            await Settle(1200);
            TitleStands("the message taken away");
            foreach (string command in new[] { "ToggleOutputBlackCommand", "ToggleOutputClearCommand" })
            {
                await Exec(command, null, 1200);
                await Exec(command, null, 1500);
                TitleStands(command + " on and off");
            }
            await Exec("RefreshOutputCommand", null, 1500);
            TitleStands("the output refreshed");
            await Exec("GoLiveCommand", null, 1500);
            Log("A128", $"NOTE {with}the row sent again: black {A128Black(A128Read(screen)):P0}, media {_vm.Media.State}");

            // The clip played and stopped, then the output moves to the song with its own keys while the video row stays selected.
            await PlayAndStop();
            A128(A128Changed(title, A128Read(screen)) > 0.5, $"{with}the clip stopped on its own live row: its still picture stands, black {A128Black(A128Read(screen)):P0}");
            var still = A128Read(screen);
            await Exec("RefreshOutputCommand", null, 1500);
            await Exec("RefreshOutputCommand", null, 1500);
            A128(A128Changed(still, A128Read(screen)) <= 0.001, $"{with}the output refreshed twice: the still picture stands, {A128Changed(still, A128Read(screen)):P1} differs, media {_vm.Media.State}");
            await Exec("PreviousOutputItemCommand", null, 2500);
            A128(_vm.SelectedItem == video && _vm.Session.Current.CurrentItemId == song.Id && A128Changed(songLive, A128Read(screen)) <= 0.001,
                $"{with}the output moved to '{_vm.Session.Current.CurrentItemTitle}' with its own key, '{_vm.SelectedItem?.Title}' selected: {A128Changed(songLive, A128Read(screen)):P1} differs from the song, media {_vm.Media.State}");

            // The clip is open and hidden now: it covers nothing when the scene changes. Then the output comes back to it.
            _vm.Session.SetLyricsAlertMessage("1234");
            await Settle(1200);
            double over = A128Black(A128Read(screen));
            _vm.Session.SetLyricsAlertMessage("");
            await Settle(1200);
            foreach (string command in new[] { "ToggleOutputBlackCommand", "ToggleOutputClearCommand" })
            {
                await Exec(command, null, 1200);
                await Exec(command, null, 1500);
            }
            await Exec("RefreshOutputCommand", null, 1500);
            var bare = A128Read(screen);
            A128(over < 0.5 && A128Changed(songLive, bare) <= 0.001, $"{with}the stopped clip hidden, a message ({over:P0} black under it), Black, Clear and refresh: {A128Changed(songLive, bare):P1} differs from the song, media {_vm.Media.State}");
            await Exec("NextOutputItemCommand", null, 1500);
            A128(_vm.Session.Current.CurrentItemId == video.Id && _vm.Media.State == MediaPlaybackState.Playing && Coloured(A128Read(middle)[0]), $"{with}the output moved back to '{_vm.Session.Current.CurrentItemTitle}': it plays at once (a141), {_vm.Media.State} at {_vm.Media.Position}");
            _vm.Media.StopCommand.Execute(null);
            await Settle(700);
            var returned = A128Read(screen);
            A128(_vm.Session.Current.CurrentItemId == video.Id && A128Changed(still, returned) <= 0.001, $"{with}and stopped there: {A128Changed(still, returned):P1} differs from the still picture, black {A128Black(returned):P0}, media {_vm.Media.State}");

            // The clip's own row goes live (it plays at once, a141) and is stopped: what another selection does.
            await TakeDown();
            _vm.SelectedItem = video;
            await Settle(1000);
            await Exec("GoLiveCommand", null, 2500);
            Log("A128", $"NOTE {with}the video row live: black {A128Black(A128Read(screen)):P0}, media {_vm.Media.State}");
            A128Picture(screen, panel ? "a128-video-live-panel" : "a128-video-live");
            await PlayAndStop();
            foreach (var row in new[] { video2, mp3, song })
            {
                await A128Same(screen, $"{with}the video row live and stopped, {row.Title} row selected", () => Select(row), 1500);
                _vm.SelectedItem = video;
                await Settle(700);
            }
            async Task TakeDown()
            {
                _vm.SelectedItem = video2;
                await Settle(500);
                _vm.Media.PagePlayCommand.Execute(null);
                await Settle(1500);
                _vm.Media.StopCommand.Execute(null);
                await Settle(1500);
            }
            async Task PlayAndStop()
            {
                if (_vm.Media.State is not (MediaPlaybackState.Stopped or MediaPlaybackState.Playing)) _vm.Media.PlayPauseCommand.Execute(null);
                await Settle(2500);
                if (_vm.Media.State == MediaPlaybackState.Playing) _vm.Media.StopCommand.Execute(null);
                await Settle(700);
            }

            // No show, the output window open; then the window opens again with the video row selected.
            await Exec("StopLiveCommand", null, 1500);
            _vm.SelectedItem = song;
            await Settle(500);
            if (OutputWin() is null) await Exec("OpenOutputCommand", null, 1500);
            // (without a show the window need not fill the screen; its frame and the shadow beside it are left out)
            Rectangle Inside() => OutputWin() is OutputWindow window ? Rectangle.Inflate(A128Place(window), -48, -48) : screen;
            var opened = Inside();
            var open = A128Read(opened);
            await A128Same(opened, $"{with}no show, the output window open, video row selected", () => Select(video));
            await Exec("CloseOutputCommand", null, 1500);
            await Exec("OpenOutputCommand", null, 2000);
            var again = A128Read(Inside());
            A128(OutputWin() is not null && Inside().Size == opened.Size && A128Changed(open, again) <= 0.001, $"{with}no show, the output window opens with the video row selected: black {A128Black(again):P0}, media {_vm.Media.State}");
        }
        finally
        {
            _vm.Media.Unload();
            await Exec("StopLiveCommand", null, 1500);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
            settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, showPanel);
            settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, back);
            settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, picture);
            _vm.OutputItem = null;
            _vm.LoadQueue(queue);
            await Settle(500);
        }
    }

    private static async Task A128PowerPointPhase()
    {
        Ctx("a128ppt");
        var queue = _vm.Queue.ToList();
        var deck = queue.FirstOrDefault(q => q.Kind.Contains("Power", StringComparison.OrdinalIgnoreCase) && q.ContentPath is { Length: > 0 });
        if (deck is null) { A128(false, "the copy's list has no deck"); return; }
        var (clip, _, sound) = A128Media();
        try
        {
            _vm.LoadQueue([deck, A128Row("video", clip), A128Row("mp3", sound), A128Row("camera", "<<Capture>>1")]);
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(3500);
            await Exec("GoLiveCommand", null, 9000);
            if (OutputWin() is not OutputWindow output) { A128(false, "no output window"); return; }
            var screen = System.Windows.Forms.Screen.FromHandle(new System.Windows.Interop.WindowInteropHelper(output).Handle).Bounds;
            Log("A128", $"NOTE deck live: native show {_sp.GetRequiredService<Axicultus.Wpf.Rendering.IPowerPointSlideShowControl>().HasOutputShow}, status \"{_vm.StatusText}\"");
            foreach (var row in _vm.Queue.Skip(1).ToList())
            {
                await A128Same(screen, $"a deck live, {row.Title} row selected", () => { _vm.SelectedItem = row; return Task.CompletedTask; });
                _vm.SelectedItem = _vm.Queue[0];
                await Settle(1500);
            }
        }
        finally
        {
            _vm.Media.Unload();
            await Exec("StopLiveCommand", null, 3000);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 2000);
            _vm.OutputItem = null;
            _vm.LoadQueue(queue);
            await Settle(500);
        }
    }
}
