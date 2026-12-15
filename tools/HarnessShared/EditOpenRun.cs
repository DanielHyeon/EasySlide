// The editopen phase's server part (a089 task 3.0), shared by both harnesses: with the app open and not on air, the
// EditedDecks tool (New-EditedDecks.ps1 builds it and names it in the manifest) refits a "shrink text on overflow" box of a
// deck copy and draws its slide through the service preparation server's code, whose PowerPoint runs on a private desktop.
// Meanwhile every PowerPoint window on the normal desktop is watched every 20 ms. The checks: both were done by the
// server's own PowerPoint on a private desktop, a PowerPoint that was not there before (the app's is never used), no new
// visible PowerPoint window appeared, the app's PowerPoint is still the same process, and nothing of the tool's is left.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Harness;

internal static class EditOpenRun
{
    internal const string PrivateDesktop = "the server's own PowerPoint on a private desktop";

    internal static int[] PowerPoints()
    {
        var processes = Process.GetProcessesByName("POWERPNT");
        try { return [.. processes.Select(p => p.Id).Order()]; }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    // Visible top-level windows of PowerPoint processes on this (the normal) desktop: "pid class 'title'" by handle.
    private static Dictionary<IntPtr, string> VisiblePowerPointWindows()
    {
        var ids = PowerPoints().ToHashSet();
        var found = new Dictionary<IntPtr, string>();
        if (ids.Count == 0) return found;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint pid);
            if (ids.Contains((int)pid) && IsWindowVisible(window))
            {
                var name = new StringBuilder(256);
                var text = new StringBuilder(256);
                GetClassNameW(window, name, name.Capacity);
                GetWindowTextW(window, text, text.Capacity);
                found[window] = $"{pid} {name} '{text}'";
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Runs the tool on a copy of the source in the folder and checks the server's part; the refit deck's manifest
    /// entry (path, slides, markers, how) when it was made.</summary>
    internal static async Task<JsonObject?> RunAsync(string tool, string source, string folder, Action<bool, string> check, Action<string> note)
    {
        int[] before = PowerPoints();
        var windowsBefore = VisiblePowerPointWindows();
        note($"PowerPoint before: [{string.Join(",", before)}] (the app's), its visible windows: {(windowsBefore.Count == 0 ? "none" : string.Join(" | ", windowsBefore.Values))}");
        var shown = new ConcurrentDictionary<IntPtr, string>();
        using var stop = new CancellationTokenSource();
        var watch = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                foreach (var (window, what) in VisiblePowerPointWindows())
                    if (!windowsBefore.ContainsKey(window)) shown.TryAdd(window, what);
                Thread.Sleep(20);
            }
        });
        var info = new ProcessStartInfo(tool, ["--open", folder, source])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            InheritedHandles = [],
        };
        var took = Stopwatch.StartNew();
        string output, error;
        int exit;
        using (var process = Process.Start(info)!)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(6));
            var exited = process.SafeHandle.WaitForExitOrKillOnCancellationAsync(limit.Token);
            (output, error) = await process.ReadAllTextAsync(limit.Token);
            var status = await exited;
            exit = status.Canceled ? -1 : status.ExitCode;
        }
        stop.Cancel();
        await watch;
        int[] after = PowerPoints();
        note($"the tool took {took.ElapsedMilliseconds} ms, exit {exit}; its error output: {(error.Trim().Length == 0 ? "none" : error.Trim().Replace(Environment.NewLine, " | "))}");

        string resultFile = Path.Combine(folder, "open.json");
        var result = File.Exists(resultFile) ? JsonNode.Parse(File.ReadAllText(resultFile))!.AsObject() : null;
        check(exit == 0 && result is not null && result["error"] is null,
            $"the tool refitted and drew a deck copy through the server's code with the app open (exit {exit}{(result?["error"] is { } e ? ", " + e : "")})");
        if (result is null) return null;
        note($"refit: helper {result["refitHelper"]}, PowerPoint {result["refitPowerPoint"]}; {result["refitEnd"]}");
        note($"render: helper {result["renderHelper"]}, PowerPoint {result["renderPowerPoint"]}; {result["renderEnd"]}");

        var fits = result["deck"]?["fits"]?.AsArray() ?? [];
        string?[] fitWays = [.. fits.Select(f => f?["PowerPoint"]?.GetValue<string>())];
        check(fits.Count > 0 && fitWays.All(w => w == PrivateDesktop), $"the refit ran on the server's private desktop: {string.Join(" | ", fitWays)}; fits {fits.ToJsonString()}");
        string? renderWay = result["render"]?["powerPoint"]?.GetValue<string>();
        long pngBytes = result["render"]?["bytes"]?.GetValue<long>() ?? 0;
        check(renderWay == PrivateDesktop && pngBytes > 0, $"pptx_render drew slide {result["render"]?["slide"]} on the server's private desktop ({renderWay}; {pngBytes} bytes)");

        int?[] used = [result["refitPowerPoint"]?.GetValue<int>(), result["renderPowerPoint"]?.GetValue<int>()];
        check(used.All(p => p is int pid && !before.Contains(pid)),
            $"the server used PowerPoint processes of its own ({string.Join(", ", used)}), none that was there before ([{string.Join(",", before)}], the app's)");
        check(shown.IsEmpty, $"no new visible PowerPoint window on the normal desktop while the tool ran (every 20 ms): {(shown.IsEmpty ? "none" : string.Join(" | ", shown.Values))}");
        check(before.All(after.Contains), $"the app's PowerPoint is the same process afterwards: before [{string.Join(",", before)}], after [{string.Join(",", after)}]");
        check(after.Except(before).ToArray() is [], $"no PowerPoint of the tool is left: after [{string.Join(",", after)}]");
        return result["deck"]?.AsObject();
    }

    private delegate bool EnumProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int size);
}
