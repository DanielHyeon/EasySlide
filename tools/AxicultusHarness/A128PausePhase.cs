using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Axicultus.Wpf;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Shell;

namespace Harness;

internal static partial class Program
{
    // a128: a video that is paused stands still on the audience's screen. Both clips change their colour every 230 to 250 ms; they
    // are paused in the colour that their first picture does not have.
    private static async Task A128PausePhase()
    {
        Ctx("a128p");
        var queue = _vm.Queue.ToList();
        var (avi, avi2, sound) = A128Media();
        string h264 = Path.Combine(AppContext.BaseDirectory, "Media", "a128 h264.mp4");
        try
        {
            foreach (var (name, file) in new[] { ("h264", h264), ("avi", avi) })
                foreach (bool sent in new[] { true, false }) await A128Pause(name, file, avi2, sound, sent);
        }
        finally
        {
            _vm.Media.Unload();
            await Exec("StopLiveCommand", null, 1500);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
            _vm.OutputItem = null;
            _vm.LoadQueue(queue);
            await Settle(500);
        }
    }

    private static async Task A128Pause(string name, string file, string other, string sound, bool sent)
    {
        string with = $"{name}, {(sent ? "its row live" : "played over a live song, not sent")}: ";
        _vm.LoadQueue([new("a128:s", "a128 song", LiveItemKinds.Song) { Lyrics = "[1]\none\ntwo" }, A128Row("video", file), A128Row("second video", other), A128Row("mp3", sound),
            new("a128:s2", "a128 second song", LiveItemKinds.Song) { Lyrics = "[1]\nthree" }]);
        var (song, video) = (_vm.Queue[0], _vm.Queue[1]);
        _vm.SelectedItem = song;
        await Settle(800);
        await Exec("GoLiveCommand", null, 2500);
        if (OutputWin() is not OutputWindow output) { A128(false, "no output window"); return; }
        var screen = A128Place(output);
        var spot = new Rectangle(screen.Left + screen.Width / 4, screen.Top + screen.Height / 4, 8, 8);
        var element = output.Scene.OutputMediaElement;
        var songLive = A128Read(screen);
        static string Colour(int p)
        {
            int r = p >> 16, g = p >> 8 & 255, b = p & 255;
            return r < 14 && g < 14 && b < 14 ? "black" : g < 80 && Math.Max(r, b) > 170 ? r > 170 && b > 170 ? "magenta" : r > 170 ? "red" : "blue" : "scene";
        }
        string later = name == "avi" ? "red" : "blue"; // (not the colour of the first picture)
        _vm.SelectedItem = video;
        await Settle(800);
        if (sent) await Exec("GoLiveCommand", null, 1200);
        _vm.Media.PlayPauseCommand.Execute(null);

        // Paused at once when the later colour has just begun: some 200 ms of it are left.
        async Task<int[]> PauseInTheLaterColour(int ms)
        {
            await Task.Delay(ms);
            for (var end = Stopwatch.StartNew(); Colour(A128Read(spot)[0]) == later && end.ElapsedMilliseconds < 1000;) await Task.Delay(5);
            for (var end = Stopwatch.StartNew(); Colour(A128Read(spot)[0]) != later && end.ElapsedMilliseconds < 1000;) await Task.Delay(5);
            string before = Colour(A128Read(spot)[0]);
            _vm.Media.PlayPauseCommand.Execute(null);
            await Task.Delay(400);
            var shot = A128Read(screen);
            string after = Colour(A128Read(spot)[0]);
            A128(_vm.Media.State == MediaPlaybackState.Paused && before == later && after == later && A128Black(shot) < 0.001,
                $"{with}paused at {element.Position.TotalSeconds:F2} s: {before} before, {after} after, black {A128Black(shot):P0}, {_vm.Media.State}");
            return shot;
        }

        var paused = await PauseInTheLaterColour(1500);
        await A128Same(screen, $"{with}paused for 6 s", () => Task.CompletedTask, 6000);
        A128(A128Changed(paused, A128Read(screen)) <= 0.001, $"{with}and it is the picture of the pause: {A128Changed(paused, A128Read(screen)):P1} differs, at {element.Position.TotalSeconds:F2} s");
        foreach (var row in new[] { _vm.Queue[2], _vm.Queue[3], _vm.Queue[4], song, video })
            await A128Same(screen, $"{with}paused, {row.Title} selected", () => { _vm.SelectedItem = row; return Task.CompletedTask; }, 1500);

        foreach (var key in new[] { Key.Space, Key.Enter })
        {
            double at = element.Position.TotalSeconds;
            var seen = new List<(string Colour, long At)>();
            bool stop = false;
            double black = 0;
            var watch = Stopwatch.StartNew();
            var reader = Task.Run(() =>
            {
                while (!Volatile.Read(ref stop))
                {
                    var all = A128Read(screen);
                    black = Math.Max(black, A128Black(all));
                    string c = Colour(all[all.Length / 4 + screen.Width / 32]);
                    if (seen.Count == 0 || seen[^1].Colour != c) seen.Add((c, watch.ElapsedMilliseconds));
                }
            });
            bool taken = _vm.TryHandleMediaKey(key, false, false, false);
            await Task.Delay(900); // (the element gives 0 for a moment when it goes on: its place is read later)
            double run = watch.Elapsed.TotalSeconds, now = element.Position.TotalSeconds;
            Volatile.Write(ref stop, true);
            await reader;
            A128(taken && _vm.Media.State == MediaPlaybackState.Playing && Math.Abs(now - at - run) < 0.25 && black < 0.001 && seen[0].Colour == later && seen.Count > 2,
                $"{with}{key} goes on from {at:F2} s: {run:F2} s later at {now:F2} s, most black {black:P0}, {string.Join(" ", seen.Select(s => $"{s.Colour}@{s.At}"))}");
            if (key == Key.Space) await PauseInTheLaterColour(0);
        }

        paused = await PauseInTheLaterColour(0);
        if (!sent) { _vm.Media.StopCommand.Execute(null); await Task.Delay(500); return; }
        void Now(string what)
        {
            var now = A128Read(screen);
            var colours = now.GroupBy(Colour).OrderByDescending(g => g.Count()).Take(2).Select(g => $"{g.Key} {g.Count() / (double)now.Length:P0}");
            Log("A128", $"NOTE {with}{what}: live '{_vm.Session.Current.CurrentItemTitle}', {A128Changed(songLive, now):P1} differs from the song, {A128Changed(paused, now):P1} from the paused picture; {string.Join(", ", colours)}; media {_vm.Media.State}, at {element.Position.TotalSeconds:F2} s");
        }
        await Exec("PreviousOutputItemCommand", null, 1500);
        Now("paused, output previous");
        await Exec("NextOutputItemCommand", null, 1500);
        Now("paused, output previous and next");
        _vm.Media.PlayPauseCommand.Execute(null);
        await Task.Delay(1500);
        Now("and played");
        _vm.Media.StopCommand.Execute(null);
        await Task.Delay(500);
    }
}
