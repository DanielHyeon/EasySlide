using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axicultus.Module;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>One piece of PowerPoint work (a089 task 3.0). refit: Copy is the copy PowerPoint saves, Targets its boxes; render:
/// Copy is opened read-only, the pictures go to Folder (Slides: "3,5-7" or all). OnAirMark: the mark the helper looks at.
/// AppRunning: whether the server saw Axicultuss, Axicultus or Easislides running (the helper's rules use the server's view).
/// Ask: PowerPoint's alerts stay on, so a deck it wants to repair stops at its question (tests only; never on the normal desktop).</summary>
public sealed record PowerPointJob(string Job, string Copy, IReadOnlyList<ShrinkTarget>? Targets = null, string? Folder = null, string? Slides = null, string? OnAirMark = null,
    bool? AppRunning = null, bool? Ask = null);

/// <summary>refit: the shrink boxes still overflowing when the copy was saved; render: the deck's slide count, the pictures'
/// height and the slides drawn (Folder\slide-NNN.png).</summary>
public sealed record PowerPointJobResult(IReadOnlyList<ShrinkTarget>? Overflowing = null, int SlideCount = 0, int Height = 0, IReadOnlyList<int>? Drawn = null);

/// <summary>A line the helper writes: the PowerPoint it got, then one of done / refused / failed, then how it ended.</summary>
internal sealed record HelperLine(int? PowerPoint = null, PowerPointJobResult? Done = null, string? Refused = null, string? Failed = null, string? Ended = null);

/// <summary>
/// The server's PowerPoint on a private desktop (design.md, the section on the hidden desktop): for each job the
/// server makes a desktop nobody sees (CreateDesktop), starts its own exe there with <see cref="HelperArgument"/> and hands
/// it the job as one JSON line on standard input; the helper runs the job with a PowerPoint of its own (COM gives a client on
/// another desktop a new PowerPoint, and no program on the operator's desktop can reach that one) and answers with JSON
/// lines on standard output. The helper's pipes are its own: nothing of it reaches the server's standard output. When the
/// desktop or the helper cannot be had, or the helper fails before it has a PowerPoint of its own, the job runs in the
/// server as before (<see cref="Run"/>, with all its rules); the answer says which.
/// </summary>
public sealed partial class PowerPointHost
{
    internal const string HelperArgument = "--powerpoint-helper";
    internal const string DesktopPrefix = "Axicultus.Mcp-";
    internal const string NotItsOwn = "the helper did not get a PowerPoint of its own on the private desktop";
    internal const string OnPrivateDesktopPath = "the server's own PowerPoint on a private desktop";

    // The helper's own limit, longer than the server's: it ends its PowerPoint itself when the server is gone and the work hangs.
    private static readonly TimeSpan HelperLimit = TimeSpan.FromMinutes(5);

    internal static readonly JsonSerializerOptions Lines = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    /// <summary>The helper exe (seam: a test names a missing one).</summary>
    internal string HelperPath { get; set; } = Path.Combine(AppContext.BaseDirectory, "Axicultus.Mcp.exe");

    /// <summary>Makes the desktop; IntPtr.Zero when it cannot (seam: a test makes it fail).</summary>
    internal Func<string, IntPtr> MakeDesktop { get; set; } = name => CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, GenericAll, IntPtr.Zero);

    /// <summary>The process id of the last helper.</summary>
    internal int? LastHelper { get; private set; }

    internal static bool UsePrivateDesktop(DataRoot root)
    {
        string? setting;
        try { setting = root.ReadSettings()?.PowerPointDesktop; }
        catch (McpException ex)
        {
            throw new PowerPointRefusedException($"{ex.Message} The server reads powerPointDesktop (where its PowerPoint runs) from this file, " +
                                                 "so PowerPoint is not used until the file is fixed.");
        }
        return setting?.ToLowerInvariant() switch
        {
            null or "private" => true,
            "normal" => false,
            _ => throw new PowerPointRefusedException($"powerPointDesktop in {root.SettingsFile} is \"{setting}\"; it must be \"private\" or \"normal\"."),
        };
    }

    /// <summary>Runs a job on the private desktop, or in the server when that cannot be had. PowerPoint: which way it ran.
    /// First the leftovers of servers that died are swept (<see cref="Sweep"/>).</summary>
    public (PowerPointJobResult Result, string PowerPoint) Do(PowerPointJob job)
    {
        Sweep();
        string why;
        if (privateDesktop?.Invoke() == true)
        {
            RefuseNow(); // Run does it itself on the normal desktop
            if (OnDesktop(JsonSerializer.Serialize(job with { OnAirMark = onAirMark, AppRunning = appRunning() }, Lines), out string? fallback) is { } done) return (done, OnPrivateDesktopPath);
            why = fallback!;
        }
        else why = privateDesktop is null ? "this host does not use a private desktop" : "powerPointDesktop is \"normal\" in the settings";
        string way = $"PowerPoint on the normal desktop, because {why}";
        Console.Error.WriteLine($"Axicultus.Mcp: {way}");
        try { return (Run((app, session) => Execute((object)app, session, job)), way); }
        catch (PowerPointRefusedException ex) { throw new PowerPointRefusedException($"{ex.Message} ({way}.)"); }
    }

    /// <summary>The job's work, the same in the helper and in the server. Paths go through GetFullPath: PowerPoint opens a path
    /// with '/' but cannot save or export to one (measured, a089 package 3).</summary>
    internal static PowerPointJobResult Execute(object app, Session session, PowerPointJob job) => job.Job switch
    {
        "refit" => new(Overflowing: PowerPointRefit.Work(app, session, Path.GetFullPath(job.Copy), job.Targets ?? [])),
        "render" => RenderTools.Draw(app, session, Path.GetFullPath(job.Copy), Path.GetFullPath(job.Folder!), job.Slides),
        _ => throw new PowerPointRefusedException($"'{job.Job}' is not a PowerPoint job (refit, render)."),
    };

    // The helper's answer to a request line, or null and why the job falls back to the normal desktop (tests send raw lines).
    // Before the helper has said which PowerPoint it got, the desktop's processes decide (design.md, the rules set after the adversarial review): no
    // PowerPoint came up there, the job falls back; one did, it is ended and the answer is a failure.
    internal PowerPointJobResult? OnDesktop(string request, out string? fallback)
    {
        fallback = null;
        if (!one.Wait(EndBudget + TimeSpan.FromSeconds(30)))
            throw new PowerPointRefusedException("PowerPoint is still busy with an earlier call of this server; try again later.");
        int[] before = [];
        IntPtr desktop = IntPtr.Zero;
        Process? helper = null;
        BlockingCollection<string>? lines = null;
        int? powerPoint = null;
        bool handedOver = false, cleaned = false;
        var log = new StringBuilder();
        try
        {
            before = Pids();
            if (onAir()) throw new PowerPointRefusedException(OnAirRefusal);
            string name = $"{DesktopPrefix}{Environment.ProcessId}-{Guid.NewGuid():N}";
            desktop = MakeDesktop(name);
            if (desktop == IntPtr.Zero)
            {
                fallback = $"the private desktop could not be made (error {Marshal.GetLastPInvokeError()})";
                return null;
            }
            var started = Stopwatch.StartNew();
            try { helper = StartHelper(name); }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                fallback = $"the PowerPoint helper could not be started ({ex.Message})";
                return null;
            }
            LastHelper = helper.Id;
            log.Append($"pids before [{string.Join(",", before)}], desktop {name}, helper {helper.Id} started in {started.ElapsedMilliseconds} ms");
            lines = ReadLines(helper);
            var waited = Stopwatch.StartNew();
            // The request is written within the limit: a helper that does not read must not hold the call.
            var proc = helper;
            var writing = Task.Run(() =>
            {
                proc.StandardInput.WriteLine(request);
                proc.StandardInput.Flush();
            });
            writing.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
            string? notTaken = null;
            try
            {
                if (!writing.Wait(limit))
                {
                    cleaned = true;
                    throw new PowerPointRefusedException(TimedOutOnDesktop(helper, desktop, before, log));
                }
            }
            catch (AggregateException ex) when (ex.InnerException is IOException io) { notTaken = $"the PowerPoint helper did not take the request ({io.Message})"; }
            if (notTaken is not null)
            {
                cleaned = true;
                fallback = FallBackOrFail(helper, desktop, before, notTaken, log);
                return null;
            }
            while (true)
            {
                var left = limit - waited.Elapsed;
                if (left <= TimeSpan.Zero || !lines.TryTake(out string? line, left))
                {
                    cleaned = true;
                    if (!lines.IsCompleted) throw new PowerPointRefusedException(TimedOutOnDesktop(helper, desktop, before, log));
                    helper.WaitForExit(TimeSpan.FromSeconds(10));
                    string ended = $"the PowerPoint helper ended without an answer (exit code {(helper.HasExited ? helper.ExitCode : "?")})";
                    if (powerPoint is null)
                    {
                        fallback = FallBackOrFail(helper, desktop, before, ended, log);
                        return null;
                    }
                    var (gone, titles) = EndOnDesktop(helper, desktop, before);
                    log.Append("; ").Append(ended).Append(": ").Append(gone);
                    throw new PowerPointFailedException($"PowerPoint failed: {ended}; {gone}. Windows on that desktop: {string.Join(", ", titles)}. Nothing was changed.");
                }
                HelperLine? reply;
                try { reply = JsonSerializer.Deserialize<HelperLine>(line, Lines); }
                catch (JsonException) { reply = null; }
                if (reply is null)
                {
                    Console.Error.WriteLine($"Axicultus.Mcp: the PowerPoint helper wrote a line that is not its protocol ({line.Length} characters); it is ignored.");
                    continue;
                }
                if (reply.PowerPoint is int pid)
                {
                    powerPoint = LastStarted = pid;
                    log.Append($", PowerPoint {pid} after {started.ElapsedMilliseconds} ms");
                    continue;
                }
                if (reply.Failed is string failed)
                {
                    if (powerPoint is null)
                    {
                        cleaned = true;
                        fallback = FallBackOrFail(helper, desktop, before, $"the PowerPoint helper failed before it had a PowerPoint of its own: {failed}", log);
                        return null;
                    }
                    throw new PowerPointFailedException(failed);
                }
                log.Append($", answered after {started.ElapsedMilliseconds} ms");
                if (reply.Refused is string refused) throw new PowerPointRefusedException(refused);
                if (reply.Done is { } done) return done;
            }
        }
        finally
        {
            if (helper is not null && lines is not null && fallback is null && !helper.HasExited)
            {
                // Answer first, end later: the helper quits its PowerPoint (about 16-23 s); the next call waits for it.
                handedOver = true;
                var (h, l, d, b, c) = (helper, lines, desktop, before, cleaned);
                new Thread(() => Finish(h, l, d, b, c, EndBudget + TimeSpan.FromSeconds(10), log)) { IsBackground = true, Name = "Axicultus.Mcp PowerPoint helper end" }.Start();
            }
            if (!handedOver)
            {
                if (helper is not null) Finish(helper, lines, desktop, before, cleaned, TimeSpan.FromSeconds(10), log);
                else
                {
                    if (desktop != IntPtr.Zero) CloseDesktop(desktop);
                    one.Release();
                }
            }
        }
    }

    // How long a call may take to end its PowerPoint: the wait for its exit, a kill (10 s) and the wait until it is gone from
    // the process list.
    private TimeSpan EndBudget => endWait + BusyWait + TimeSpan.FromSeconds(15);

    // The helper gave up before it said which PowerPoint it got: the helper is ended; a PowerPoint on its desktop is ended and
    // the call fails (its windows named), else the call falls back to the normal desktop (the reason is returned).
    private static string FallBackOrFail(Process helper, IntPtr desktop, int[] before, string why, StringBuilder log)
    {
        var (gone, titles, ended) = EndOnDesktopCounted(helper, desktop, before);
        log.Append("; ").Append(why).Append(": ").Append(gone);
        if (ended == 0) return why;
        throw new PowerPointFailedException($"PowerPoint failed on the server's private desktop: {why}; {gone}. Windows on that desktop: {string.Join(", ", titles)}. " +
                                            "The job was not moved to the normal desktop; nothing was changed.");
    }

    // Waits for the helper to end; past the wait, ends it and its PowerPoint. A helper that ended without its end line
    // (killed, an error it did not catch) leaves its PowerPoint: that is ended too. Then closes the desktop and lets the next
    // call in. It often runs on a thread of its own after the answer, where an exception would end the server: a failure is
    // written to the log, and the desktop, the helper's process and the next call are let go all the same.
    private void Finish(Process helper, BlockingCollection<string>? lines, IntPtr desktop, int[] before, bool cleaned, TimeSpan wait, StringBuilder log)
    {
        bool closed = false;
        try
        {
            var waited = Stopwatch.StartNew();
            if (helper.WaitForExit(wait)) log.Append($"; helper gone {waited.ElapsedMilliseconds} ms later");
            else
            {
                log.Append("; helper still there after ").Append((int)wait.TotalSeconds).Append(" s: ").Append(EndOnDesktop(helper, desktop, before).Log);
                cleaned = true;
            }
            bool endLine = false;
            while (lines is not null && lines.TryTake(out string? line, TimeSpan.FromSeconds(2)))
                if (Deserialize(line)?.Ended is string ended)
                {
                    endLine = true;
                    log.Append("; the helper: ").Append(ended);
                }
            if (!endLine && !cleaned) log.Append("; the helper ended without its end line: ").Append(EndOnDesktop(helper, desktop, before).Log);
            closed = true;
            log.Append(CloseDesktop(desktop) ? "; desktop closed" : $"; desktop not closed (error {Marshal.GetLastPInvokeError()})");
        }
        catch (Exception ex)
        {
            log.Append("; the end of the call failed: ").Append(ex.GetType().Name).Append(": ").Append(ex.Message);
        }
        finally
        {
            try
            {
                if (!closed) log.Append(CloseDesktop(desktop) ? "; desktop closed" : $"; desktop not closed (error {Marshal.GetLastPInvokeError()})");
                helper.Dispose(); // its pipe readers stop quietly (ReadLines)
                LastEnd = log.ToString();
                Console.Error.WriteLine($"Axicultus.Mcp: PowerPoint on a private desktop: {LastEnd}");
            }
            catch (Exception ex) { Console.Error.WriteLine($"Axicultus.Mcp: ending a PowerPoint helper failed: {ex}"); }
            finally { one.Release(); }
        }
    }

    private static HelperLine? Deserialize(string line)
    {
        try { return JsonSerializer.Deserialize<HelperLine>(line, Lines); }
        catch (JsonException) { return null; }
    }

    // The call hangs (a dialog nobody can answer, most likely): the helper and its PowerPoint are ended, and the answer names
    // the desktop's windows. No fallback: the same dialog would come up on the operator's screen.
    private string TimedOutOnDesktop(Process helper, IntPtr desktop, int[] before, StringBuilder log)
    {
        var (ended, titles) = EndOnDesktop(helper, desktop, before);
        log.Append("; timed out: ").Append(ended);
        string windows = string.Join(", ", titles);
        return $"PowerPoint did not finish within {limit.TotalSeconds:0.#} seconds on the server's private desktop; {ended}. Nothing was changed. " +
               $"Windows on that desktop: {windows}. If PowerPoint asks something when it starts (first start, licence, safe mode), open PowerPoint once by hand, answer it, and try again.";
    }

    private static (string Log, IReadOnlyList<string> Titles) EndOnDesktop(Process helper, IntPtr desktop, int[] before)
    {
        var (log, titles, _) = EndOnDesktopCounted(helper, desktop, before);
        return (log, titles);
    }

    // How long the end looks for a PowerPoint that is still starting (its process there, its windows not yet): at least
    // StartLook, at most StartWait while a new automation PowerPoint without windows on the desktop runs.
    private static readonly TimeSpan StartLook = TimeSpan.FromSeconds(1), StartWait = TimeSpan.FromSeconds(5);

    // Ends the helper, then every PowerPoint of the desktop: by id, each one that was not there before the call, was started
    // for automation and has windows on the server's desktop (<see cref="ToEnd"/>).
    private static (string Log, IReadOnlyList<string> Titles, int Ended) EndOnDesktopCounted(Process helper, IntPtr desktop, int[] before)
    {
        var parts = new List<string>();
        try
        {
            if (!helper.HasExited)
            {
                helper.Kill();
                helper.WaitForExit(TimeSpan.FromSeconds(10));
                parts.Add($"the helper (process {helper.Id}) was ended");
            }
        }
        catch (InvalidOperationException) { } catch (Win32Exception) { }
        IReadOnlyList<string> titles = Titles(DesktopWindows(desktop));
        var ended = new List<int>();
        var looked = Stopwatch.StartNew();
        while (true)
        {
            var windows = DesktopWindows(desktop);
            if (windows.Count > 0) titles = Titles(windows);
            foreach (int pid in ToEnd(Pids(), before, StartedForAutomation, windows.Select(w => w.Pid).ToHashSet()))
            {
                Kill(pid);
                ended.Add(pid);
                parts.Add($"its PowerPoint (process {pid}) was ended{(Unlisted(pid, BusyWait) ? "" : " but is still listed")}");
            }
            bool starting = Pids().Except(before).Except(ended).Any(StartedForAutomation);
            if (looked.Elapsed >= (starting ? StartWait : StartLook)) break;
            Thread.Sleep(100);
        }
        if (ended.Count == 0) parts.Add("no PowerPoint came up on the server's desktop");
        return (string.Join(", ", parts), titles, ended.Count);
    }

    // A dialog waiting for an answer is visible; the hidden ones (PowerPoint's own frame, IME windows) only for the record.
    private static IReadOnlyList<string> Titles(List<DesktopWindow> windows)
    {
        var visible = windows.Where(w => w.Visible && w.Title.Length > 0).Select(w => $"'{w.Title}'").Distinct().Take(12).ToList();
        return visible.Count > 0 ? visible
            : [$"none visible (hidden: {string.Join(", ", windows.Where(w => w.Title.Length > 0).Select(w => $"'{w.Title}'").Distinct().Take(12))})"];
    }

    /// <summary>The PowerPoint processes the server may end on a desktop: running now, not there before the call, with
    /// windows on that desktop, started for automation. Each condition has a test that fails without it.</summary>
    internal static int[] ToEnd(IEnumerable<int> running, IReadOnlyCollection<int> before, Func<int, bool> forAutomation, IReadOnlySet<int> onDesktop) =>
        [.. running.Where(pid => !before.Contains(pid) && onDesktop.Contains(pid) && forAutomation(pid))];

    /// <summary>The leftovers of servers that died (design.md, the sweep of leftovers): on each desktop of this window station whose name
    /// is the prefix and a server's process id that no longer runs, the automation PowerPoints with windows there are ended
    /// by id. A desktop of a server that runs is not touched. What was ended, for the log.</summary>
    internal static string Sweep()
    {
        var swept = new List<string>();
        foreach (string name in Desktops())
        {
            if (ServerOf(name) is not int server || ProcessRuns(server)) continue;
            IntPtr desktop = OpenDesktopW(name, 0, false, DesktopReadObjects | DesktopEnumerate);
            if (desktop == IntPtr.Zero) continue;
            try
            {
                var windows = DesktopWindows(desktop);
                foreach (int pid in ToEnd(Pids(), [], StartedForAutomation, windows.Select(w => w.Pid).ToHashSet()))
                {
                    Kill(pid);
                    swept.Add($"PowerPoint {pid} on {name}");
                }
            }
            finally { CloseDesktop(desktop); }
        }
        string done = string.Join(", ", swept);
        if (swept.Count > 0) Console.Error.WriteLine($"Axicultus.Mcp: ended what servers that died left: {done}");
        return done;
    }

    /// <summary>The server's process id in a desktop name of the server ("Axicultus.Mcp-&lt;pid&gt;-&lt;guid&gt;"), else null.</summary>
    internal static int? ServerOf(string desktop) =>
        desktop.StartsWith(DesktopPrefix, StringComparison.Ordinal) && desktop[DesktopPrefix.Length..].Split('-') is [var id, _] && int.TryParse(id, out int pid) ? pid : null;

    private static bool ProcessRuns(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return !process.HasExited; }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }

    // The helper's two output pipes are read on threads of their own. Finish disposes the helper's process, and with it these
    // readers, while a thread may still read: a process the helper left can hold the pipes open for any time, so the threads
    // are not waited for; they stop quietly when their reader is disposed. No exception may leave them: on a thread of its own
    // it would end the server (code review of package 3).
    private static BlockingCollection<string> ReadLines(Process helper)
    {
        var lines = new BlockingCollection<string>();
        StreamReader output = helper.StandardOutput, error = helper.StandardError; // the process object itself is disposed too
        new Thread(() =>
        {
            try { for (string? line; (line = output.ReadLine()) is not null;) lines.Add(line); }
            catch (Exception ex) { ReaderStopped("output", ex); }
            finally { lines.CompleteAdding(); }
        }) { IsBackground = true, Name = "Axicultus.Mcp PowerPoint helper output" }.Start();
        new Thread(() =>
        {
            try { for (string? line; (line = error.ReadLine()) is not null;) Console.Error.WriteLine($"Axicultus.Mcp PowerPoint helper: {line}"); }
            catch (Exception ex) { ReaderStopped("error output", ex); }
        }) { IsBackground = true, Name = "Axicultus.Mcp PowerPoint helper log" }.Start();
        return lines;
    }

    // A closed pipe or a disposed reader is the normal end; anything else is written to the log.
    private static void ReaderStopped(string which, Exception ex)
    {
        if (ex is IOException or ObjectDisposedException) return;
        try { Console.Error.WriteLine($"Axicultus.Mcp: reading the PowerPoint helper's {which} stopped: {ex.GetType().Name}: {ex.Message}"); }
        catch (Exception) { } // nothing more to do on this thread
    }

    // --- the helper ---

    /// <summary>
    /// The helper process (<c>Axicultus.Mcp.exe --powerpoint-helper</c>): reads one job line, runs it with a PowerPoint of its
    /// own, writes its JSON lines, waits until that PowerPoint is gone and exits. Started by hand it does nothing: it runs only
    /// on a desktop the server made (name <see cref="DesktopPrefix"/>…), opens only copies in the server's temp folders, and
    /// with no job line (standard input closed) it exits. When the server dies its standard input closes; a job under way
    /// finishes (its answer goes nowhere) and PowerPoint is quit as usual; a job that hangs is ended by the helper's own limit.
    /// </summary>
    internal static int Helper()
    {
        // The server reads the helper's error output as UTF-8 (the console's code page would garble Korean).
        Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
        string? desktop = DesktopName(ThisDesktop());
        if (desktop?.StartsWith(DesktopPrefix, StringComparison.Ordinal) != true)
        {
            Console.Error.WriteLine($"Axicultus.Mcp {HelperArgument} is started by the server on a private desktop; here (desktop '{desktop}') it does nothing.");
            return 2;
        }
        var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true };
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        void Send(HelperLine line)
        {
            try { output.WriteLine(JsonSerializer.Serialize(line, Lines)); }
            catch (IOException) { } // the server is gone: the work still ends its PowerPoint
        }
        string? request = input.ReadLine();
        if (request is null) return 0;
        PowerPointJob job;
        try { job = CheckJob(JsonSerializer.Deserialize<PowerPointJob>(request, Lines)); }
        catch (Exception ex) when (ex is JsonException or PowerPointRefusedException or ArgumentException or NotSupportedException)
        {
            Send(new(Refused: $"The PowerPoint helper refused the request: {ex.Message}"));
            return 2;
        }
        var host = new PowerPointHost(() => OnAirMark.Exists(job.OnAirMark!), appRunning: () => job.AppRunning == true, limit: HelperLimit, onPrivateDesktop: true);
        try
        {
            var result = host.Run((app, session) =>
            {
                Send(new(PowerPoint: session.Pid));
                if (job.Ask == true) app.DisplayAlerts = 2; // ppAlertsAll
                return Execute((object)app, session, job);
            });
            Send(new(Done: result));
        }
        catch (PowerPointFailedException ex) { Send(new(Failed: ex.Message)); }
        catch (PowerPointRefusedException ex) { Send(new(Refused: ex.Message)); }
        catch (McpException ex) { Send(new(Refused: ex.Message)); }
        host.WaitIdle(Timeout.InfiniteTimeSpan);
        Send(new(Ended: $"{host.LastEnd}; the server saw an app running: {job.AppRunning == true}"));
        return 0;
    }

    /// <summary>The request as the helper takes it: a known job on a copy in the server's temp folders (pptx_edit's refit
    /// copies, pptx_render's copies and pictures), with an on-air mark to look at.</summary>
    internal static PowerPointJob CheckJob(PowerPointJob? job)
    {
        if (job is null) throw new PowerPointRefusedException("the request is empty");
        if (string.IsNullOrEmpty(job.OnAirMark)) throw new PowerPointRefusedException("the request names no on-air mark");
        switch (job.Job)
        {
            case "refit":
                Inside(job.Copy, PptxEditor.RefitRoot);
                if (job.Targets is null or { Count: 0 }) throw new PowerPointRefusedException("a refit names no boxes");
                break;
            case "render":
                Inside(job.Copy, RenderTools.RenderRoot);
                Inside(job.Folder, RenderTools.RenderRoot);
                break;
            default: throw new PowerPointRefusedException($"'{job.Job}' is not a request (refit, render)");
        }
        if (!File.Exists(job.Copy)) throw new PowerPointRefusedException($"there is no file '{job.Copy}'");
        return job;
    }

    private static void Inside(string? path, string root)
    {
        string full = Path.GetFullPath(path ?? throw new PowerPointRefusedException("a path is missing"));
        string folder = Path.GetFullPath(root).TrimEnd('\\') + "\\";
        if (!full.StartsWith(folder, StringComparison.OrdinalIgnoreCase) || full.IndexOf(':', 2) >= 0)
            throw new PowerPointRefusedException($"'{path}' is not in the server's temp folder {folder}");
        // A folder on the way that is a junction or link may point anywhere: refused like a path outside.
        for (string? at = full; at is not null && at.Length >= folder.Length - 1; at = Path.GetDirectoryName(at))
        {
            try
            {
                if (File.GetAttributes(at).HasFlag(FileAttributes.ReparsePoint))
                    throw new PowerPointRefusedException($"'{path}' is not in the server's temp folder {folder} ('{at}' is a link to another place)");
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
        }
    }

    // --- desktops, windows and the helper's start ---

    internal sealed record DesktopWindow(int Pid, string Title, bool Visible);

    /// <summary>The top-level windows of a desktop (hidden ones too).</summary>
    internal static List<DesktopWindow> DesktopWindows(IntPtr desktop)
    {
        var found = new List<DesktopWindow>();
        var title = new StringBuilder(256);
        EnumWindowsProc each = (handle, _) =>
        {
            GetWindowThreadProcessId(handle, out uint pid);
            title.Clear();
            GetWindowTextW(handle, title, title.Capacity);
            found.Add(new((int)pid, title.ToString(), IsWindowVisible(handle)));
            return true;
        };
        EnumDesktopWindows(desktop, each, IntPtr.Zero);
        GC.KeepAlive(each);
        return found;
    }

    private static bool HasWindowsOn(IntPtr desktop, int pid) => DesktopWindows(desktop).Any(w => w.Pid == pid);

    private static IntPtr ThisDesktop() => GetThreadDesktop(GetCurrentThreadId());

    internal static string? DesktopName(IntPtr desktop)
    {
        var name = new byte[512];
        return GetUserObjectInformationW(desktop, 2 /* UOI_NAME */, name, name.Length, out int length)
            ? Encoding.Unicode.GetString(name, 0, Math.Max(0, length - 2)) : null;
    }

    /// <summary>The desktops of this process's window station (tests: none of the server's is left).</summary>
    internal static List<string> Desktops()
    {
        var names = new List<string>();
        EnumDesktopProc each = (name, _) => { names.Add(name); return true; };
        EnumDesktopsW(GetProcessWindowStation(), each, IntPtr.Zero);
        GC.KeepAlive(each);
        return names;
    }

    // CreateProcess with the desktop, inside .NET's process start (it prepares the pipes and holds its lock); the helper
    // inherits its three pipe ends and nothing else of the server (the MCP channel stays the server's alone).
    internal Process StartHelper(string desktop)
    {
        if (!File.Exists(HelperPath)) throw new IOException($"there is no {HelperPath}");
        var utf8 = new UTF8Encoding(false);
        var info = new ProcessStartInfo(HelperPath, [HelperArgument])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = utf8,
            StandardOutputEncoding = utf8,
            StandardErrorEncoding = utf8,
            CreateNoWindow = true,
        };
        string station = DesktopName(GetProcessWindowStation()) ?? "WinSta0"; // the server's window station (a service's is not WinSta0)
        return WindowsProcessStartArguments.Start(info, prepared => CreateOnDesktop(prepared, station + "\\" + desktop));
    }

    private static unsafe nint CreateOnDesktop(WindowsProcessStartArguments prepared, string desktop)
    {
        const int CreateNoWindow = 0x08000000, CreateUnicodeEnvironment = 0x00000400, ExtendedStartupInfoPresent = 0x00080000, UseStdHandles = 0x100;
        IntPtr size = IntPtr.Zero;
        InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
        IntPtr attributes = Marshal.AllocHGlobal(size);
        IntPtr handles = Marshal.AllocHGlobal(3 * IntPtr.Size);
        bool initialized = false;
        try
        {
            Marshal.WriteIntPtr(handles, 0, prepared.StandardInput);
            Marshal.WriteIntPtr(handles, IntPtr.Size, prepared.StandardOutput);
            Marshal.WriteIntPtr(handles, 2 * IntPtr.Size, prepared.StandardError);
            if (!(initialized = InitializeProcThreadAttributeList(attributes, 1, 0, ref size))
                || !UpdateProcThreadAttribute(attributes, 0, 0x20002 /* PROC_THREAD_ATTRIBUTE_HANDLE_LIST */, handles, 3 * IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
                throw new Win32Exception();
            var startup = new StartupInfoEx
            {
                StartupInfo = new StartupInfo
                {
                    Size = Marshal.SizeOf<StartupInfoEx>(),
                    Desktop = desktop,
                    Flags = UseStdHandles,
                    StdInput = prepared.StandardInput,
                    StdOutput = prepared.StandardOutput,
                    StdError = prepared.StandardError,
                },
                AttributeList = attributes,
            };
            if (!CreateProcessW(IntPtr.Zero, (IntPtr)prepared.Arguments, IntPtr.Zero, IntPtr.Zero, true,
                    CreateNoWindow | CreateUnicodeEnvironment | ExtendedStartupInfoPresent, (IntPtr)prepared.EnvironmentVariables, IntPtr.Zero, ref startup, out var process))
                throw new Win32Exception();
            CloseHandle(process.Thread);
            return process.Process;
        }
        finally
        {
            if (initialized) DeleteProcThreadAttributeList(attributes);
            Marshal.FreeHGlobal(handles);
            Marshal.FreeHGlobal(attributes);
        }
    }

    private const uint GenericAll = 0x10000000, DesktopReadObjects = 0x0001, DesktopEnumerate = 0x0040;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenDesktopW(string name, int flags, bool inherit, uint access);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public string? Reserved, Desktop, Title;
        public int X, Y, Width, Height, CountCharsX, CountCharsY, FillAttribute, Flags;
        public short ShowWindow, Reserved2Size;
        public IntPtr Reserved2, StdInput, StdOutput, StdError;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfoEx
    {
        public StartupInfo StartupInfo;
        public IntPtr AttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process, Thread;
        public int ProcessId, ThreadId;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcessW(IntPtr application, IntPtr commandLine, IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles,
        int flags, IntPtr environment, IntPtr directory, ref StartupInfoEx startup, out ProcessInformation information);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returned);

    [DllImport("kernel32.dll")]
    private static extern void DeleteProcThreadAttributeList(IntPtr list);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, int flags, uint access, IntPtr security);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool CloseDesktop(IntPtr desktop);

    [DllImport("user32.dll")]
    private static extern bool EnumDesktopWindows(IntPtr desktop, EnumWindowsProc callback, IntPtr parameter);

    private delegate bool EnumDesktopProc([MarshalAs(UnmanagedType.LPWStr)] string name, IntPtr parameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDesktopsW(IntPtr station, EnumDesktopProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern IntPtr GetProcessWindowStation();

    [DllImport("user32.dll")]
    private static extern IntPtr GetThreadDesktop(uint thread);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetUserObjectInformationW(IntPtr handle, int index, byte[] information, int length, out int needed);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr handle, StringBuilder text, int capacity);
}
