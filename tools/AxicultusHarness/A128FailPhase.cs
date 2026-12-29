using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Wpf;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Shell;

namespace Harness;

internal static partial class Program
{
    // a128: does a clip play each time, and when is it seen? A player that was loaded and hidden failed in 2 to 4 of 120 plays,
    // never in a short run. A128_RUN: "path:clip:plays" with commas between; clip is h264 (it changes its colour each 250 ms) or avi.
    //   selected  a song is live, the clip's row is only selected and played
    //   sent      the clip's row goes live, then it is played
    //   new       the same, the clip opened anew each time (a141)
    //   placed    the same as new, with a place set on the bar before it goes live (a141)
    //   wnew, wplaced  as new and placed, and the send opens the output window (a141)
    //   kept      its live row's clip was played and stopped, the output moves to the song and back, it is played again
    //   hidden    the same, but played while the song is live
    private static async Task A128FailPhase()
    {
        Ctx("a128f");
        var queue = _vm.Queue.ToList();
        try
        {
            foreach (string run in (Environment.GetEnvironmentVariable("A128_RUN") is { Length: > 0 } own ? own : "selected:h264:120").Split(','))
            {
                var parts = run.Split(':');
                await A128Plays(parts[0], parts[1], int.Parse(parts[2]));
            }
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

    private static async Task A128Plays(string path, string clip, int plays)
    {
        const int limit = 1700;
        string file = clip == "avi" ? A128Media().Clip : Path.Combine(AppContext.BaseDirectory, "Media", "a128 h264.mp4");
        _vm.LoadQueue([new("a128:s", "a128 song", LiveItemKinds.Song) { Lyrics = "[1]\none\ntwo" }, A128Row("video", file)]);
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
        static bool Clip(string colour) => colour is "magenta" or "red" or "blue";
        if (path is "kept" or "hidden" or "paused")
        {
            _vm.SelectedItem = video;
            await Settle(700);
            await Exec("GoLiveCommand", null, 1500);
            _vm.Media.PlayPauseCommand.Execute(null);
            await Task.Delay(2500);
            if (path == "paused") _vm.Media.PlayPauseCommand.Execute(null); else _vm.Media.StopCommand.Execute(null);
            await Task.Delay(500);
        }
        var service = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<IMediaPlaybackService>(_sp);
        int wrongPlace = 0;
        int failed = 0, late = 0, still = 0, noStill = 0, covered = 0;
        List<long> pictures = [], moves = [], clocks = [], blacks = [];
        for (int i = 0; i < plays; i++)
        {
            var at = element.Position; var pausedShot = A128Read(screen);
            if (path is "kept" or "hidden" or "paused")
            {
                await Exec("PreviousOutputItemCommand", null, 600);
                var now = A128Read(screen);
                if (_vm.Session.Current.CurrentItemId != song.Id || A128Changed(songLive, now) > 0.001) { covered++; if (covered < 4) A128Picture(screen, $"a128 {path} covered {i} {Environment.TickCount64}"); Log("A128", $"{path} {i}: {A128Changed(songLive, now):P1} differs from the song{A128Where(screen, songLive, now)}, black {A128Black(now):P0}"); }
                if (path is "kept" or "paused")
                {
                    await Exec("NextOutputItemCommand", null, 600);
                    string back = Colour(A128Read(spot)[0]);
                    if (path == "paused" ? A128Changed(pausedShot, A128Read(screen)) > 0.001 || element.Position != at || _vm.Media.State != MediaPlaybackState.Paused : !Clip(back)) { noStill++; if (noStill < 4) Log("A128", $"kept {i}: {back}, not the still picture, {A128Changed(pausedShot, A128Read(screen)):P1}{A128Where(screen, pausedShot, A128Read(screen))}, at {at} then {element.Position}, media {_vm.Media.State}"); }
                }
            }
            else
            {
                _vm.SelectedItem = song;
                await Task.Delay(300);
                if (path is "sent" or "new" or "placed") await Exec("GoLiveCommand", null, 500);
                if (path is not ("selected" or "sent")) _vm.Media.Unload();
                if (path is "wnew" or "wplaced") { await Exec("StopLiveCommand", null, 300); await Exec("CloseOutputCommand", null, 500); }
                _vm.SelectedItem = video;
                await Task.Delay(700);
                if (path is "placed" or "wplaced") _vm.Media.PagePositionSeconds = 4;
                if (path != "selected") await Exec("GoLiveCommand", null, path[0] == 'w' ? 1500 : 700);
                if (path[0] == 'w' && OutputWin() is OutputWindow anew) element = anew.Scene.OutputMediaElement;
            }
            if (i == 0) A128(_vm.Media.Duration > TimeSpan.Zero && _vm.Media.State is MediaPlaybackState.Ready or MediaPlaybackState.Stopped or MediaPlaybackState.Paused, $"{path}, {clip}: length {_vm.Media.DurationText}, {_vm.Media.State}, live '{_vm.Session.Current.CurrentItemTitle}'");

            var seen = new List<(string Colour, long At)>();
            bool stop = false;
            long clock = -1;
            var watch = Stopwatch.StartNew();
            var reader = Task.Run(() =>
            {
                while (!Volatile.Read(ref stop))
                {
                    string c = Colour(A128Read(spot)[0]);
                    if (seen.Count == 0 || seen[^1].Colour != c) seen.Add((c, watch.ElapsedMilliseconds));
                }
            });
            _vm.Media.PlayPauseCommand.Execute(null);
            while (watch.ElapsedMilliseconds < limit)
            {
                if (clock < 0 && element.Position > (path == "paused" ? at : TimeSpan.Zero)) clock = watch.ElapsedMilliseconds;
                await Task.Delay(2);
            }
            double went = (element.Position - at).TotalSeconds, took = watch.Elapsed.TotalSeconds;
            if (path == "paused" && Math.Abs(went - took) > 0.25) { wrongPlace++; Log("A128", $"paused {i}: from {at}, {took:F2} s later at {element.Position}"); }
            Volatile.Write(ref stop, true);
            await reader;
            int first = seen.FindIndex(s => Clip(s.Colour)), dark = seen.FindIndex(s => s.Colour == "black");
            int second = first < 0 ? -1 : seen.FindIndex(first + 1, s => Clip(s.Colour) && s.Colour != seen[first].Colour);
            long picture = first < 0 ? limit : seen[first].At;
            string line = $"{path} {clip} {i}: {string.Join(" ", seen.Take(8).Select(s => $"{s.Colour}@{s.At}"))}, clock {clock}, {_vm.Media.State} {_vm.Media.StatusText}";
            if (_vm.Media.State != MediaPlaybackState.Playing) { failed++; Log("A128", "did not play: " + line); }
            else if (picture > 1300) { late++; Log("A128", "late picture: " + line); }
            else if (second < 0) { still++; Log("A128", "no movement: " + line); }
            else if (i < 2 || dark >= 0 && dark < first && path == "selected" && picture - seen[dark].At > 500 && blacks.Count(b => b > 500) < 3) Log("A128", line);
            if (path == "paused" && seen.Any(s => s.Colour is "black" or "scene")) Log("A128", "not the clip: " + line);
            pictures.Add(picture);
            if (second >= 0) moves.Add(seen[second].At);
            if (clock >= 0) clocks.Add(clock);
            blacks.Add(dark < 0 || first >= 0 && dark > first ? 0 : picture - seen[dark].At);
            if (path == "paused")
            {
                if (element.Position > TimeSpan.FromSeconds(3)) { service.Seek(TimeSpan.FromSeconds(0.6)); await Task.Delay(400); }
                _vm.Media.PlayPauseCommand.Execute(null);
                await Task.Delay(300);
            }
            else _vm.Media.StopCommand.Execute(null);
            await Task.Delay(200);
            if (path == "hidden") // (stopped over the song it was taken down: the next play needs one on its own row again)
            {
                await Exec("NextOutputItemCommand", null, 500);
                _vm.Media.PlayPauseCommand.Execute(null);
                await Task.Delay(800);
                _vm.Media.StopCommand.Execute(null);
                await Task.Delay(200);
            }
            Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
        }
        static string Of(List<long> all) => all.Count == 0 ? "-" : $"{all.Order().ElementAt(all.Count / 2)} ({all.Min()}-{all.Max()})";
        A128(failed + late == 0, $"{path}, {clip}, {plays} plays: {failed} did not play, {late} with a picture later than 1.3 s; median ms (least-most): picture {Of(pictures)}, movement {Of(moves)}, clock {Of(clocks)}, black before the picture {Of(blacks)}");
        Log("A128", $"NOTE {path}, {clip}: picture but no movement within {limit} ms: {still} of {plays}; black for more than 500 ms: {blacks.Count(b => b > 500)}");
        if (path == "paused") Log("A128", $"NOTE paused: did not go on from its place: {wrongPlace}");
        if (path is "kept" or "hidden" or "paused") A128(covered + noStill == 0, $"{path}, {clip}: the song covered or black while the clip was hidden: {covered} of {plays}; without the still picture when it came back: {noStill}");
    }
}
