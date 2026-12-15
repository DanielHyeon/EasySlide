// The editopen phase's server part (a089 task 3.0), shared by both harnesses: with the app open and not on air, the
// EditedDecks tool (New-EditedDecks.ps1 builds it and names it in the manifest) refits a "shrink text on overflow" box of a
// deck copy and draws its slide through the service preparation server's code, whose PowerPoint runs on a private desktop.
// Meanwhile every PowerPoint window on the normal desktop is watched every 20 ms. The checks: both were done by the
// server's own PowerPoint on a private desktop, a PowerPoint that was not there before (the app's is never used), no new
// visible PowerPoint window appeared, the app's PowerPoint is still the same process, and nothing of the tool's is left.
// The app's PowerPoint (read through the running object table: the one on the normal desktop) must be there before the
// edit, and its Visible flag and open presentations are the same when the server has answered. Then, while the helper's
// PowerPoint is still ending, the phase starts a show in the app (whileEnding): the reverse direction.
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

    /// <summary>The PowerPoint on the normal desktop as COM's running object table gives it (the app's): its Visible flag and
    /// the files open in it; null when none is registered. Read only; every reference is released.</summary>
    internal static string? AppPowerPoint()
    {
        if (CLSIDFromProgID("PowerPoint.Application", out Guid clsid) != 0 || GetActiveObject(ref clsid, IntPtr.Zero, out object? found) != 0 || found is null) return null;
        var held = new List<object> { found };
        try
        {
            dynamic app = found;
            int visible = app.Visible;
            dynamic presentations = app.Presentations;
            held.Add(presentations);
            var names = new List<string>();
            for (int i = 1; i <= (int)presentations.Count; i++)
            {
                dynamic presentation = presentations.Item(i);
                held.Add(presentation);
                names.Add((string)presentation.FullName);
            }
            return $"visible {visible}, {names.Count} open: {string.Join(" | ", names)}";
        }
        catch (COMException ex) { return $"cannot be asked (0x{ex.HResult:X8})"; }
        finally
        {
            for (int i = held.Count - 1; i >= 0; i--) Marshal.ReleaseComObject(held[i]);
        }
    }

    /// <summary>Runs the tool on a copy of the source in the folder and checks the server's part; the refit deck's manifest
    /// entry (path, slides, markers, how) when it was made. appMustHold: the app has a PowerPoint now (Axicultuss always,
    /// WPF after it has opened a deck); otherwise what is not checked is said. whileEnding: called once the server has
    /// answered, with the helper's PowerPoint process, while that PowerPoint ends.</summary>
    internal static async Task<JsonObject?> RunAsync(string tool, string source, string folder, Action<bool, string> check, Action<string> note,
        bool appMustHold, Func<int?, Task> whileEnding)
    {
        int[] before = PowerPoints();
        string? appBefore = AppPowerPoint();
        if (appMustHold || appBefore is not null)
            check(before.Length > 0 && appBefore is not null, $"the app holds a PowerPoint before the edit: processes [{string.Join(",", before)}], {appBefore ?? "none in the running object table"}");
        else note($"NOT CHECKED: the app holds no PowerPoint now (processes [{string.Join(",", before)}]), so its Visible flag and presentations are not compared");
        string? appAnswered = null;
        bool ran = false;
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
        var errors = new StringBuilder();
        int exit;
        using (var process = Process.Start(info)!)
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(6));
            var exited = process.SafeHandle.WaitForExitOrKillOnCancellationAsync(limit.Token);
            await foreach (var line in process.ReadAllLinesAsync(limit.Token))
            {
                if (line.StandardError) { errors.AppendLine(line.Content); continue; }
                if (ran || !line.Content.StartsWith("answered", StringComparison.Ordinal)) continue;
                ran = true;
                // The watch for new visible PowerPoint windows ends here: from now on the app's own show window is expected.
                stop.Cancel();
                await watch;
                appAnswered = AppPowerPoint();
                if (appBefore is not null)
                    check(appAnswered == appBefore, $"the app's PowerPoint is as it was when the server answered: before {appBefore}; at the answer {appAnswered ?? "none"}");
                await whileEnding(int.TryParse(line.Content["answered".Length..].Trim(), out int helpers) ? helpers : null);
            }
            var status = await exited;
            exit = status.Canceled ? -1 : status.ExitCode;
        }
        string error = errors.ToString();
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
        check(shown.IsEmpty, $"no new visible PowerPoint window on the normal desktop while the server worked, until it answered (every 20 ms): {(shown.IsEmpty ? "none" : string.Join(" | ", shown.Values))}");
        check(before.All(after.Contains), $"the app's PowerPoint is the same process afterwards: before [{string.Join(",", before)}], after [{string.Join(",", after)}]");
        check(after.Except(before).ToArray() is [], $"no PowerPoint of the tool is left: after [{string.Join(",", after)}]");
        check(ran, "the tool said when the server had answered (the show was started while its PowerPoint ended)");
        return result["deck"]?.AsObject();
    }

    [DllImport("ole32.dll", CharSet = CharSet.Unicode)] private static extern int CLSIDFromProgID(string progId, out Guid clsid);
    [DllImport("oleaut32.dll")] private static extern int GetActiveObject(ref Guid clsid, IntPtr reserved, [MarshalAs(UnmanagedType.IUnknown)] out object? found);

    private delegate bool EnumProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr data);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr window, StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int size);
}
