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
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

// a124clip: Fade and Cross from a sent video (playing, paused, stopped) to a song, to the next song, and back to the video, by the
// pixels of the audience's screen. The clip and what lay under it are never an old frame: the song comes in from the background.
// The change after it fades from the first song, and so does the way back to a video that was set aside. No PowerPoint.
internal static partial class Program
{
    private static async Task A124ClipPhase()
    {
        Ctx("a124clip");
        var queue = _vm.Queue.ToList();
        const int Green = 0x008040, Ms = 1500;
        using var settings = new A124Settings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, "");
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, unchecked((int)0xFF000000) | Green);
        settings.Set(AxicultusSettingKeys.LyricsMonitorTextColorArgb, unchecked((int)0xFFFFFF00));
        settings.Set(AxicultusSettingKeys.LyricsMonitorUseFadeTransition, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, Ms);
        void Transition(string name)
        {
            settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, name);
            settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, name);
        }
        static bool IsClip(int p) => (p >> 8 & 255) < 80 && Math.Max(p >> 16, p & 255) > 170;
        // Without the lowest twentieth: the taskbar now and then lies over the output there.
        static int[] Upper(int[] shot) => shot[..(shot.Length * 19 / 20)];
        // The part of the screen that is no mix of the two pictures: darker or brighter than both.
        static double Outside(int[] now, int[] a, int[] b)
        {
            int n = 0;
            for (int i = 0; i < now.Length; i++)
                foreach (int shift in new[] { 0, 8, 16 })
                {
                    int v = now[i] >> shift & 255, p = a[i] >> shift & 255, q = b[i] >> shift & 255;
                    if (v < Math.Min(p, q) - 24 || v > Math.Max(p, q) + 24) { n++; break; }
                }
            return n / (double)now.Length;
        }
        try
        {
            var (clip, _, _) = A128Media();
            _vm.LoadQueue([A128Row("a124 clip name", clip), new("a124:1", "a124 first", LiveItemKinds.Song) { Lyrics = "[1]\nFIRST SONG\nWORDS" },
                new("a124:2", "a124 second", LiveItemKinds.Song) { Lyrics = "[1]\niii\nl" }]);
            var (video, first, second) = (_vm.Queue[0], _vm.Queue[1], _vm.Queue[2]);
            Transition("None");
            async Task Send(LiveQueueItem row, int ms = 1200) { _vm.SelectedItem = row; await Settle(700); await Exec("GoLiveCommand", null, ms); }
            await Send(second, 2500);
            if (OutputWin() is not OutputWindow output) { A124(false, "a124clip: no output window"); return; }
            var screen = A128Place(output);
            var two = Upper(A128Read(screen));
            await Send(first);
            var one = Upper(A128Read(screen));
            var ground = Enumerable.Repeat(Green, one.Length).ToArray();
            int[] words = [.. Enumerable.Range(0, one.Length).Where(i => A128Yellow(one[i]) && !A128Yellow(two[i]) && A128Changed([two[i]], [Green]) == 0)];
            A124(words.Length > 50 && two.Any(A128Yellow), $"a124clip: two songs are told apart by {words.Length} points");

            async Task<List<(long At, int[] Shot)>> Watch(string command)
            {
                var watch = Stopwatch.StartNew();
                var seen = new List<(long, int[])> { (0, Upper(A128Read(screen))) };
                bool stop = false;
                var reader = Task.Run(() => { while (!Volatile.Read(ref stop)) { long at = watch.ElapsedMilliseconds; var shot = Upper(A128Read(screen)); seen.Add((at, shot)); } });
                await Exec(command, null, 0);
                await Task.Delay(Ms + 900);
                Volatile.Write(ref stop, true);
                await reader;
                return seen;
            }
            // How strong the first song's words are, 0 (gone) to 1, where the second song has none.
            double Strength(int[] shot) => words.Average(i => (shot[i] >> 16) / 255.0);
            string Row(IEnumerable<(long At, int[] Shot)> seen, Func<int[], double> value) => string.Join(" ", seen.Select(s => $"{s.At}:{value(s.Shot):0.00}"));

            foreach (string kind in new[] { "Fade", "Cross" })
            {
                // No clip yet: how the old frame looks. (Behind a Cross it is a copy of the pixels, a little softer than the words.)
                Transition(kind);
                var plain = await Watch("NextOutputItemCommand");
                double soft = plain.Max(s => Outside(s.Shot, one, two)) + 0.001;
                // The old frame stands there after the change has begun. (A Fade lets it go, a Cross keeps it to the end.)
                int Kept(List<(long At, int[] Shot)> seen) => seen.Count(s => s.At > 200 && Strength(s.Shot) > 0.05);
                A124(Kept(plain) >= 2 && soft < 0.006, $"a124clip {kind}, before any clip: the old words stand there in {Kept(plain)} readings, most outside both {soft - 0.001:P2}");
                foreach (string state in new[] { "playing", "paused", "stopped" })
                {
                    string with = $"a124clip {kind}, {state}: ";
                    Ctx(with + "start");
                    Transition("None");
                    await Send(video); // (plays at once, a141)
                    await Task.Delay(1500);
                    if (state == "paused") _vm.Media.PlayPauseCommand.Execute(null);
                    if (state == "stopped") _vm.Media.StopCommand.Execute(null);
                    await Task.Delay(500);
                    var held = Upper(A128Read(screen));
                    A124(held.Count(IsClip) > held.Length * 0.9, $"{with}the clip's picture stands there ({held.Count(IsClip) / (double)held.Length:P0}), {_vm.Media.State}");
                    Transition(kind);

                    void FromTheClip(string what, List<(long At, int[] Shot)> seen)
                    {
                        var after = seen.SkipWhile(s => s.Shot.Count(IsClip) > s.Shot.Length / 2).ToList();
                        // A Cross keeps a wrong old frame whole behind the song to its end, so the clip must be gone at once.
                        long gone = after.Count > 0 ? after[0].At : long.MaxValue;
                        double worst = after.Max(s => Outside(s.Shot, ground, one));
                        A124(_vm.Session.Current.CurrentItemId == first.Id && after.Count > 5 && gone < 400 && worst <= 0.001 && A128Changed(after[^1].Shot, one) <= 0.001,
                            $"{with}{what}: the clip is gone at {gone} ms, {after.Count} readings, nothing but the background and the song's words, most outside {worst:P2}, the song at the end; words {Row(after, Strength)}; media {_vm.Media.State}, file {(output.Scene.OutputMediaElement.Source is null ? "none" : "loaded")}");
                        if (worst > 0.001) A128Picture(screen, "a124clip end " + kind + " " + state);
                    }
                    FromTheClip("clip to song", await Watch("NextOutputItemCommand"));

                    var next = await Watch("NextOutputItemCommand");
                    A124(_vm.Session.Current.CurrentItemId == second.Id && Kept(next) >= 2 && next.Max(s => Outside(s.Shot, one, two)) <= soft && !next.Any(s => s.Shot.Any(IsClip)) && A128Changed(next[^1].Shot, two) <= 0.001,
                        $"{with}song to song: the old words stand there in {Kept(next)} readings, no point of the clip, most outside both {next.Max(s => Outside(s.Shot, one, two)):P2}: {Row(next, Strength)}");

                    await Exec("PreviousOutputItemCommand", null, Ms + 900);
                    var back = await Watch("PreviousOutputItemCommand");
                    // Loaded anew and not played: such a player draws black.
                    if (state == "playing") { Log("A124", $"NOTE {with}back on the clip (loaded anew): black {Row(back, A128Black)}, clip {Row(back, s => s.Count(IsClip) / (double)s.Length)}"); continue; }
                    // (It plays on at once, a141: its picture changes, so only the song's leaving and the end are compared.)
                    int fading = back.Count(s => A128Changed(s.Shot, one) > 0.01 && s.Shot.Count(IsClip) < s.Shot.Length * 0.9);
                    double dark = back.Max(s => A128Black(s.Shot));
                    A124(_vm.Session.Current.CurrentItemId == video.Id && _vm.Media.State == MediaPlaybackState.Playing && fading >= 2 && dark < 0.01 && back[^1].Shot.Count(IsClip) > back[^1].Shot.Length * 0.9,
                        $"{with}back on the clip: from the song to the clip that plays in {fading} readings, black at most {dark:P2}; clip {Row(back, s => s.Count(IsClip) / (double)s.Length)}");
                    FromTheClip("the clip shown again, to the song", await Watch("NextOutputItemCommand"));
                }
                Transition("None");
                await Send(first);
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
}
