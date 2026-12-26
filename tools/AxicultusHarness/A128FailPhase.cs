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
    // a128: does a clip that was only selected play each time? A song is live; the clip (H.264, 1080p, a very quiet tone) is
    // selected and played 120 times. A player that was loaded and hidden failed in 2 to 4 of 120, never in a short run.
    // A128_CLIP: another clip; one that changes its colour shows when the picture moves too.
    private static async Task A128FailPhase()
    {
        Ctx("a128f");
        var queue = _vm.Queue.ToList();
        int failed = 0, noPicture = 0;
        var seen = new List<long>();
        var moves = new List<long>();
        try
        {
            _vm.LoadQueue([new("a128:s", "a128 song", LiveItemKinds.Song) { Lyrics = "[1]\none\ntwo" },
                A128Row("video", Environment.GetEnvironmentVariable("A128_CLIP") is { Length: > 0 } own ? own : Path.Combine(AppContext.BaseDirectory, "Media", "a128 h264.mp4"))]);
            var (song, video) = (_vm.Queue[0], _vm.Queue[1]);
            _vm.SelectedItem = song;
            await Settle(800);
            await Exec("GoLiveCommand", null, 2500);
            if (OutputWin() is not OutputWindow output) { A128(false, "no output window"); return; }
            var screen = A128Place(output);
            var spot = new Rectangle(screen.Left + screen.Width / 4, screen.Top + screen.Height / 4, 8, 8);
            for (int i = 0; i < 120; i++)
            {
                _vm.SelectedItem = song;
                await Task.Delay(300);
                _vm.SelectedItem = video;
                await Task.Delay(700);
                if (i == 0) A128(_vm.Media.Duration > TimeSpan.Zero && _vm.Media.State == MediaPlaybackState.Ready, $"the length of the selected clip: {_vm.Media.DurationText}, {_vm.Media.State}");
                long picture = -1, moved = -1;
                int first = 0;
                var watch = Stopwatch.StartNew();
                _vm.Media.PlayPauseCommand.Execute(null);
                while (watch.ElapsedMilliseconds < 1300 || (picture < 0 && watch.ElapsedMilliseconds < 5000 && _vm.Media.State == MediaPlaybackState.Playing))
                {
                    int p = A128Read(spot)[0];
                    int r = p >> 16, g = p >> 8 & 255, b = p & 255;
                    bool coloured = Math.Max(r, b) > 170 && g < 70;
                    if (picture < 0 && coloured) (picture, first) = (watch.ElapsedMilliseconds, p);
                    else if (picture >= 0 && moved < 0 && coloured && Math.Abs(r - (first >> 16)) > 100) moved = watch.ElapsedMilliseconds;
                    await Task.Delay(3);
                }
                if (picture >= 0) seen.Add(picture);
                if (moved >= 0) moves.Add(moved);
                if (_vm.Media.State != MediaPlaybackState.Playing) { failed++; Log("A128", $"play {i}: {_vm.Media.State}, picture after {picture} ms, '{_vm.Media.StatusText}'"); }
                else if (picture is < 0 or > 1300) { noPicture++; Log("A128", $"play {i}: plays, picture after {picture} ms (-1: not in 5 s)"); }
                _vm.Media.StopCommand.Execute(null);
                await Task.Delay(200);
                Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
            }
            seen.Sort();
            moves.Sort();
            A128(failed + noPicture == 0, $"120 plays of a selected clip: {failed} did not play, {noPicture} with a picture later than 1.3 s; picture after {seen.ElementAtOrDefault(seen.Count / 2)} ms (median; {seen.FirstOrDefault()} to {seen.LastOrDefault()}, {seen.Count(t => t < 400)} of {seen.Count} under 400 ms){(moves.Count > 0 ? $"; it moves after {moves[moves.Count / 2]} ms (median of {moves.Count}; {moves[0]} to {moves[^1]})" : "")}");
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
}
