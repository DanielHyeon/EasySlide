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
    // never in a short run. A128_RUN: "path:clip:plays" with commas between; clip is h264 (it changes its colour each 250 ms),
    // onekey (the same with one key frame, its first: a player that lost its pictures stands still to the end, a141) or avi.
    //   selected  a song is live, the clip's row is only selected and played
    //   sent      the clip's row goes live and plays at once (a141: the play is the send here and below)
    //   new       the same, the clip opened anew each time (a141)
    //   next      the output moves on to the clip's row, which nobody chose: the clip is loaded and played in one go (a141)
    //   placed    the same as new, with a place set on the bar before it goes live (a141)
    //   wnew, wplaced  as new and placed, and the send opens the output window (a141)
    //   kept      its live row's clip was played and stopped, the output moves to the song and back, which plays it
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
        bool sends = path is not ("selected" or "hidden");
        int limit = sends ? 2700 : 1700;
        string file = clip == "avi" ? A128Media().Clip : Path.Combine(AppContext.BaseDirectory, "Media", $"a128 {clip}.mp4");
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
            await Exec("GoLiveCommand", null, 1500); // (plays at once, a141)
            await Task.Delay(path == "paused" ? 1000 : 2500); // (the clip is 6 s long: played on for 2.7 s it must not end)
            if (path == "paused") _vm.Media.PlayPauseCommand.Execute(null); else _vm.Media.StopCommand.Execute(null);
            await Task.Delay(500);
        }
        var service = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<IMediaPlaybackService>(_sp);
        int wrongPlace = 0, broke = 0, graphs = 0;
        var errors = new HashSet<string>();
        void Broke(object? _, System.Windows.ExceptionRoutedEventArgs e) { broke++; errors.Add($"{e.ErrorException?.HResult:X8}"); }
        element.MediaFailed += Broke;
        int failed = 0, late = 0, still = 0, covered = 0;
        List<long> pictures = [], moves = [], clocks = [], blacks = [], asks = [];
        var shown = new List<(string How, long Picture, long Stays, long Moves, long Scene, long Black)>(); // (from the send or the play key on)
        for (int i = 0; i < plays; i++)
        {
            var at = element.Position;
            if (path is "kept" or "hidden" or "paused")
            {
                await Exec("PreviousOutputItemCommand", null, 600);
                var now = A128Read(screen);
                if (_vm.Session.Current.CurrentItemId != song.Id || A128Changed(songLive, now) > 0.001) { covered++; if (covered < 4) A128Picture(screen, $"a128 {path} covered {i} {Environment.TickCount64}"); Log("A128", $"{path} {i}: {A128Changed(songLive, now):P1} differs from the song{A128Where(screen, songLive, now)}, black {A128Black(now):P0}"); }
            }
            else
            {
                _vm.SelectedItem = song;
                await Task.Delay(300);
                if (path is "sent" or "new" or "next" or "placed") await Exec("GoLiveCommand", null, 500);
                if (path is not ("selected" or "sent")) _vm.Media.Unload();
                if (path is "wnew" or "wplaced") { await Exec("StopLiveCommand", null, 300); await Exec("CloseOutputCommand", null, 500); }
                if (path != "next") _vm.SelectedItem = video;
                await Task.Delay(700);
                if (path is "placed" or "wplaced") _vm.Media.PagePositionSeconds = 2; // (the clip is 6 s long and must not end here)
            }

            int brokeBefore = broke;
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
            (sends ? Command(path is "kept" or "paused" or "next" ? "NextOutputItemCommand" : "GoLiveCommand")! : _vm.Media.PlayPauseCommand).Execute(null);
            long asked = -1; // (when the play was asked for: a send does other things before it)
            while (watch.ElapsedMilliseconds < limit)
            {
                if (asked < 0 && _vm.Media.State == MediaPlaybackState.Playing) asked = watch.ElapsedMilliseconds;
                if (path[0] == 'w' && OutputWin() is OutputWindow anew && anew != output)
                {
                    output = anew;
                    element = anew.Scene.OutputMediaElement;
                    element.MediaFailed += Broke;
                }
                if (clock < 0 && A128Clock(output, out _) > (path == "paused" ? at : TimeSpan.Zero)) clock = watch.ElapsedMilliseconds;
                await Task.Delay(2);
            }
            if (A128Graph(output) is not null) graphs++;
            double went = (A128Clock(output, out string way) - at).TotalSeconds, took = watch.Elapsed.TotalSeconds - Math.Max(asked, 0) / 1000.0;
            if (i == 0) A128(_vm.Media.Duration > TimeSpan.Zero, $"{path}, {clip}: length {_vm.Media.DurationText}, {_vm.Media.State}, live '{_vm.Session.Current.CurrentItemTitle}'");
            if (path == "paused" && Math.Abs(went - took) > 0.25) { wrongPlace++; Log("A128", $"paused {i}: from {at}, {took:F2} s later at {element.Position}"); }
            Volatile.Write(ref stop, true);
            await reader;
            int first = seen.FindIndex(s => Clip(s.Colour));
            int second = first < 0 ? -1 : seen.FindIndex(first + 1, s => Clip(s.Colour) && s.Colour != seen[first].Colour);
            long picture = first < 0 ? limit : seen[first].At, waited = picture - Math.Max(asked, 0);
            string line = $"{path} {clip} {i}: {string.Join(" ", seen.Take(8).Select(s => $"{s.Colour}@{s.At}"))}, play asked {asked}, clock {clock}, {_vm.Media.State} {_vm.Media.StatusText}{way}";
            if (_vm.Media.State != MediaPlaybackState.Playing) { failed++; Log("A128", "did not play: " + line); }
            else if (waited > 1300) { late++; Log("A128", "late picture: " + line); }
            else if (second < 0) { still++; Log("A128", "no movement: " + line); }
            long black = seen.Select((s, k) => s.Colour == "black" ? (k + 1 < seen.Count ? seen[k + 1].At : limit) - Math.Max(s.At, asked) : 0).Max();
            blacks.Add(Math.Max(black, 0));
            if (i < 2 || way.Length > 0 || black > 500 && blacks.Count(b => b > 500) < 12) Log("A128", line);
            if (path == "paused" && seen.SkipWhile(s => !Clip(s.Colour)).Any(s => s.Colour is "black" or "scene")) Log("A128", "not the clip: " + line);
            long Gone(string colour) => seen.Select((s, k) => k > first && s.Colour == colour ? (k + 1 < seen.Count ? seen[k + 1].At : limit) - s.At : 0).Sum();
            int stays = seen.FindLastIndex(s => !Clip(s.Colour)) + 1; // (the picture that is not taken away again)
            shown.Add((way.Length > 0 ? "DirectShow" : broke > brokeBefore ? "second opening" : "no failure", picture, stays < seen.Count ? seen[stays].At : limit,
                second < 0 ? limit : seen[second].At, first < 0 ? 0 : Gone("scene"), first < 0 ? 0 : Gone("black")));
            pictures.Add(waited);
            if (asked >= 0) asks.Add(asked);
            if (second >= 0) moves.Add(seen[second].At - Math.Max(asked, 0));
            if (clock >= 0) clocks.Add(clock - Math.Max(asked, 0));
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
                await Exec("NextOutputItemCommand", null, 1300);
                _vm.Media.StopCommand.Execute(null);
                await Task.Delay(200);
            }
            Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
        }
        static string Of(List<long> all) => all.Count == 0 ? "-" : $"{all.Order().ElementAt(all.Count / 2)} ({all.Min()}-{all.Max()})";
        A128(failed + late == 0, $"{path}, {clip}, {plays} plays: {failed} did not play, {late} with a picture later than 1.3 s; median ms (least-most): picture {Of(pictures)}, movement {Of(moves)}, clock {Of(clocks)}, longest black {Of(blacks)}{(sends ? $"; the play is asked {Of(asks)} after the send, the other times count from there" : "")}");
        A128(still + blacks.Count(b => b > 500) == 0, $"{path}, {clip}: picture but no movement within {limit} ms: {still} of {plays}; black for more than 500 ms, before the picture or after it: {blacks.Count(b => b > 500)}");
        element.MediaFailed -= Broke;
        Log("A128", $"NOTE {path}, {clip}, {plays} plays: Windows' player failed {broke} times ({string.Join(", ", errors)}), {graphs} plays went on through DirectShow");
        foreach (var how in shown.GroupBy(s => s.How).OrderBy(g => g.Key == "DirectShow").ThenBy(g => g.Key))
            Log("A128", $"NOTE {path}, {clip}, {how.Key}: {how.Count()} plays; ms from the {(sends ? "send" : "play key")}, median (least-most): first picture {Of([.. how.Select(s => s.Picture)])}, the picture that stays {Of([.. how.Select(s => s.Stays)])}, second colour {Of([.. how.Select(s => s.Moves)])}; after the first picture what lies under the clip shows for {Of([.. how.Select(s => s.Scene)])}, black for {Of([.. how.Select(s => s.Black)])}");
        if (path == "paused") Log("A128", $"NOTE paused: did not go on from its place: {wrongPlace}");
        if (path is "kept" or "hidden" or "paused") A128(covered == 0, $"{path}, {clip}: the song covered or black while the clip was hidden: {covered} of {plays}");
    }
}
