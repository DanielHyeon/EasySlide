// The second a136 case of the a134 phase (A134_CASE decks=2,step=2): what the app does while PowerPoint is slow, and while it
// serves no call although its window answers. A deck whose videos play without end: the window's thread is held shortly and no
// notice comes, each step is taken. Then PowerPoint's main window is flooded with sent messages (they go before the posted ones
// COM calls come as): told as "not responding", a command returns at once, and it goes on afterwards. [A136] PASS/FAIL lines.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Axicultus;
using Axicultus.Module;
using OfficeLib;

namespace Harness;

internal static partial class Program
{
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] private static extern IntPtr A136Send(IntPtr window, uint message, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);

    // How long the window's thread was away (30 ms or more), asked from another thread.
    private static async Task<List<long>> A136Holds(FrmMain form, Task during)
    {
        var holds = new List<long>();
        bool stop = false;
        var beat = Task.Run(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                long at = Stopwatch.GetTimestamp();
                using var done = new ManualResetEventSlim();
                form.BeginInvoke(done.Set);
                done.Wait(60_000);
                long took = (long)Stopwatch.GetElapsedTime(at).TotalMilliseconds;
                if (took >= 30) holds.Add(took);
                Thread.Sleep(5);
            }
        });
        await during;
        Volatile.Write(ref stop, true);
        await beat;
        return holds;
    }

    private static async Task A136Busy(FrmMain form)
    {
        string folder = Path.Combine(Gf.Paths.Root, "a134");
        bool advance = Gf.Flow.AdvanceNextItem;
        var told = new List<string>();
        var clock = Stopwatch.StartNew();
        void Told(bool silent, string reason) => told.Add($"{clock.ElapsedMilliseconds} {(silent ? "NOT RESPONDING" : "answers")}: {reason}");
        void Jump(int slide) { Gf.OutputItem.CurSlide = slide; form.MoveToSlide(Gf.OutputItem, KeyDirection.Refresh); }
        (long Took, string Error) Next()
        {
            long at = Stopwatch.GetTimestamp();
            form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
            return ((long)Stopwatch.GetElapsedTime(at).TotalMilliseconds, Gf.MainFormPPT.LastNavigationError?.Message ?? "none");
        }
        Step("a136 make the deck");
        A136MakeDeck(Path.Combine(folder, "a134 deck 01.pptx"), Path.Combine(folder, "a136 clip.mp4"), loop: true);
        await A134Select(form, 4);
        // (a139: the first read without an answer rests the reads too, the second in a row tells)
        long firstUnanswered = -1;
        void Traced(string line) { if (firstUnanswered < 0 && line.Contains("had no answer", StringComparison.Ordinal)) firstUnanswered = clock.ElapsedMilliseconds; }
        PowerPointGate.StateChanged += Told;
        PowerPointGate.Trace += Traced;
        try
        {
            Gf.Flow.AdvanceNextItem = false;
            Call(form, "PreviewItemToLive");
            A136Check(await A136At(1), "the show starts: " + A136Where());
            await Settle(2000);

            Step("a136 a long video");
            told.Clear();
            Next();
            await Settle(500);
            var watched = A135See(20_000, [], () => { });
            var holds = await A136Holds(form, watched);
            var seen = await watched;
            int changes = seen.Zip(seen.Skip(1)).Count(p => p.First.Left != p.Second.Left);
            A136Check(told.Count == 0 && changes > 60 && seen[^1].At - seen.Last(s => s.Left != seen[^1].Left).At < 1000 && Gf.LiveItem.CurSlide == A136Film, $"20 s of a video that plays without end ({changes} colour changes): no notice ({string.Join(" | ", told)}); the app is on slide {Gf.LiveItem.CurSlide}");
            A136Check(holds.Count == 0 || holds.Max() < 200, $"the window's thread is not held for 200 ms: {holds.Count} holds of 30 ms or more, longest {(holds.Count == 0 ? 0 : holds.Max())} ms, together {holds.Sum()} ms: {string.Join(" ", holds)}");

            Step("a136 steps from video to video");
            Jump(A136Films);
            for (int i = 0; i < 6; i++)
            {
                int wait = 300 + 480 * i, slide = A136Films + i + 1;
                await Settle(wait);
                var (took, error) = Next();
                A136Check(error == "none" && Gf.LiveItem.CurSlide == slide && Gf.OutputItem.CurSlide == slide && took < 1500, $"a step {wait} ms into a video is taken: slide {Gf.LiveItem.CurSlide} (to be {slide}), error {error}, handler {took} ms");
            }
            A136Check(told.Count == 0, $"no notice until here ({string.Join(" | ", told)})");
            Jump(1);
            A136Check(await A136At(1), "back on slide 1: " + A136Where());
            await Settle(2500);

            Step("a136 no call is served");
            uint process = (uint)Process.GetProcessesByName("POWERPNT").Single().Id;
            var frame = IntPtr.Zero;
            Native.EnumWindows((window, _) => { Native.GetWindowThreadProcessId(window, out uint p); if (p == process && Native.ClassOf(window) == "PPTFrameClass") frame = window; return true; }, IntPtr.Zero);
            for (int round = 1; round <= 7; round++)
            {
                // The last one begins in a rest: a video plays and the read has just found PowerPoint slow.
                if (round == 7)
                {
                    Next();
                    A136Check(await Until(() => PowerPointGate.Busy, 5000), "a video plays and the slide read rests (Busy)");
                }
                told.Clear();
                firstUnanswered = -1;
                bool flood = true;
                clock.Restart();
                // A read that rests (Busy) asks nothing for 2 s: the first read without an answer comes after it.
                bool rested = PowerPointGate.Busy;
                // (it ends by itself too: a held window must not keep it)
                for (int i = 0; i < 4; i++)
                    new Thread(() => { while (Volatile.Read(ref flood) && clock.ElapsedMilliseconds < 15_000) A136Send(frame, 0, IntPtr.Zero, IntPtr.Zero, 0, 1000, out _); }) { IsBackground = true }.Start();
                bool noticed = await Until(() => { rested |= firstUnanswered < 0 && PowerPointGate.Busy; return PowerPointGate.NotResponding; }, 10_000);
                long known = clock.ElapsedMilliseconds;
                // The first read without an answer in 1.5 s, the rest of 2 s, the next turn of the timer (0.6 s) and its read.
                int limit = rested ? 6500 : 4500;
                var answer = PowerPoint.ProbePowerPoint(300, out _);
                var (took, error) = Next();
                A136Check(noticed && known < limit && took < 500, $"round {round}: PowerPoint's window answers ({answer}) and no call is served: told {noticed} after {known} ms (limit {limit} ms: the read {(rested ? "rested, Busy" : "did not rest")}; the first one had no answer at {firstUnanswered} ms); a step then returns after {took} ms ({error})");
                await Settle(2300);
                var later = Next();
                A136Note($"round {round}: a step 2.3 s later: {later.Took} ms ({later.Error}); states {string.Join(" | ", told)}");
                Volatile.Write(ref flood, false);
                bool answers = await Until(() => !PowerPointGate.NotResponding, 10_000);
                await Settle(500);
                Jump(1);
                A136Check(answers && await A136At(1), $"round {round}: it serves calls again: told {answers}; {A136Where()}");
                await Settle(2500);
            }
        }
        finally
        {
            PowerPointGate.StateChanged -= Told;
            PowerPointGate.Trace -= Traced;
            Gf.Flow.AdvanceNextItem = advance;
            Step("a136 stop");
            if (Gf.Show.Running) GoLiveMethod().Invoke(form, [false]);
            await Settle(3000);
        }
        A136Check(!Gf.Show.Running && Gf.PowerpointList.Count == 0, $"after the stop {Gf.PowerpointList.Count} copies listed");
    }
}
