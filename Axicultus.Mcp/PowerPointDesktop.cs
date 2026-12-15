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
/// Copy is opened read-only, the pictures go to Folder (Slides: "3,5-7" or all). OnAirMark: the mark the helper looks at.</summary>
public sealed record PowerPointJob(string Job, string Copy, IReadOnlyList<ShrinkTarget>? Targets = null, string? Folder = null, string? Slides = null, string? OnAirMark = null);

/// <summary>refit: the shrink boxes still overflowing when the copy was saved; render: the deck's slide count, the pictures'
/// height and the slides drawn (Folder\slide-NNN.png).</summary>
public sealed record PowerPointJobResult(IReadOnlyList<ShrinkTarget>? Overflowing = null, int SlideCount = 0, int Height = 0, IReadOnlyList<int>? Drawn = null);

/// <summary>A line the helper writes: the PowerPoint it got, then one of done / refused / failed, then how it ended.</summary>
internal sealed record HelperLine(int? PowerPoint = null, PowerPointJobResult? Done = null, string? Refused = null, string? Failed = null, string? Ended = null);

/// <summary>
/// The server's PowerPoint on a private desktop (design.md "서버의 PowerPoint는 보이지 않는 데스크톱에서 돈다"): for each job the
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
    internal const string NotItsOwn = "the private desktop did not give a PowerPoint of its own";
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
        catch (McpException ex) { throw new PowerPointRefusedException(ex.Message); }
        return setting?.ToLowerInvariant() switch
        {
            null or "private" => true,
            "normal" => false,
            _ => throw new PowerPointRefusedException($"powerPointDesktop in {root.SettingsFile} is \"{setting}\"; it must be \"private\" or \"normal\"."),
        };
    }

    /// <summary>Runs a job on the private desktop, or in the server when that cannot be had. PowerPoint: which way it ran.</summary>
    public (PowerPointJobResult Result, string PowerPoint) Do(PowerPointJob job)
    {
        string why;
        if (privateDesktop?.Invoke() == true)
        {
            RefuseNow(); // Run does it itself on the normal desktop
            if (OnDesktop(JsonSerializer.Serialize(job with { OnAirMark = onAirMark }, Lines), out string? fallback) is { } done) return (done, OnPrivateDesktopPath);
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
    internal PowerPointJobResult? OnDesktop(string request, out string? fallback)
    {
        fallback = null;
        if (!one.Wait(EndBudget + TimeSpan.FromSeconds(30)))
            throw new PowerPointRefusedException("PowerPoint is still busy with an earlier call of this server; try again later.");
        var before = Pids();
        IntPtr desktop = IntPtr.Zero;
        Process? helper = null;
        BlockingCollection<string>? lines = null;
        int? powerPoint = null;
        bool handedOver = false;
        var log = new StringBuilder();
        try
        {
            if (onAir()) throw new PowerPointRefusedException(OnAirRefusal);
            string name = DesktopPrefix + Guid.NewGuid().ToString("N");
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
            helper.StandardInput.WriteLine(request);
            helper.StandardInput.Flush();
            var waited = Stopwatch.StartNew();
            while (true)
            {
                var left = limit - waited.Elapsed;
                if (left <= TimeSpan.Zero || !lines.TryTake(out string? line, left))
                {
                    if (!lines.IsCompleted) throw new PowerPointRefusedException(TimedOutOnDesktop(helper, desktop, before, powerPoint, log));
                    helper.WaitForExit(TimeSpan.FromSeconds(10));
                    string ended = $"the PowerPoint helper ended without an answer (exit code {(helper.HasExited ? helper.ExitCode : "?")})";
                    if (powerPoint is null)
                    {
                        fallback = ended + " before it had a PowerPoint";
                        return null;
                    }
                    throw new PowerPointFailedException($"PowerPoint failed: {ended}.");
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
                        fallback = $"the PowerPoint helper failed before it had a PowerPoint of its own: {failed}";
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
                var (h, l, d) = (helper, lines, desktop);
                new Thread(() => Finish(h, l, d, before, powerPoint, EndBudget + TimeSpan.FromSeconds(10), log)) { IsBackground = true, Name = "Axicultus.Mcp PowerPoint helper end" }.Start();
            }
            if (!handedOver)
            {
                if (helper is not null) Finish(helper, lines, desktop, before, powerPoint, TimeSpan.FromSeconds(10), log);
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

    // Waits for the helper to end; past the wait, ends it and its PowerPoint. Then closes the desktop and lets the next call in.
    private void Finish(Process helper, BlockingCollection<string>? lines, IntPtr desktop, int[] before, int? powerPoint, TimeSpan wait, StringBuilder log)
    {
        try
        {
            var waited = Stopwatch.StartNew();
            if (helper.WaitForExit(wait)) log.Append($"; helper gone {waited.ElapsedMilliseconds} ms later");
            else log.Append("; helper still there after ").Append((int)wait.TotalSeconds).Append(" s: ").Append(EndOnDesktop(helper, desktop, before, powerPoint).Log);
            while (lines is not null && lines.TryTake(out string? line, TimeSpan.FromSeconds(2)))
                if (Deserialize(line)?.Ended is string ended) log.Append("; the helper: ").Append(ended);
            log.Append(CloseDesktop(desktop) ? "; desktop closed" : $"; desktop not closed (error {Marshal.GetLastPInvokeError()})");
            helper.Dispose();
            LastEnd = log.ToString();
            Console.Error.WriteLine($"Axicultus.Mcp: PowerPoint on a private desktop: {LastEnd}");
        }
        finally { one.Release(); }
    }

    private static HelperLine? Deserialize(string line)
    {
        try { return JsonSerializer.Deserialize<HelperLine>(line, Lines); }
        catch (JsonException) { return null; }
    }

    // The call hangs (a dialog nobody can answer, most likely): the helper and its PowerPoint are ended, and the answer names
    // the desktop's windows. No fallback: the same dialog would come up on the operator's screen.
    private string TimedOutOnDesktop(Process helper, IntPtr desktop, int[] before, int? powerPoint, StringBuilder log)
    {
        var (ended, titles) = EndOnDesktop(helper, desktop, before, powerPoint);
        log.Append("; timed out: ").Append(ended);
        string windows = string.Join(", ", titles);
        return $"PowerPoint did not finish within {limit.TotalSeconds:0} seconds on the server's private desktop; {ended}. Nothing was changed. " +
               $"Windows on that desktop: {windows}. If PowerPoint asks something when it starts (first start, licence, safe mode), open PowerPoint once by hand, answer it, and try again.";
    }

    // Ends the helper, then its PowerPoint: the pid the helper reported, or a process with windows on the desktop, only when
    // it was not there before the call, was started for automation and has windows on the server's desktop.
    private static (string Log, IReadOnlyList<string> Titles) EndOnDesktop(Process helper, IntPtr desktop, int[] before, int? reported)
    {
        var windows = DesktopWindows(desktop);
        // A dialog waiting for an answer is visible; the hidden ones (PowerPoint's own frame, IME windows) only for the record.
        var visible = windows.Where(w => w.Visible && w.Title.Length > 0).Select(w => $"'{w.Title}'").Distinct().Take(12).ToList();
        var titles = visible.Count > 0 ? visible
            : [$"none visible (hidden: {string.Join(", ", windows.Where(w => w.Title.Length > 0).Select(w => $"'{w.Title}'").Distinct().Take(12))})"];
        try { helper.Kill(); helper.WaitForExit(TimeSpan.FromSeconds(10)); } catch (InvalidOperationException) { } catch (Win32Exception) { }
        var parts = new List<string> { $"the helper (process {helper.Id}) was ended" };
        var candidates = windows.Select(w => w.Pid).Append(reported ?? 0).Where(p => p > 0).Distinct();
        foreach (int pid in candidates.Where(p => Pids().Contains(p)))
        {
            if (before.Contains(pid) || !StartedForAutomation(pid) || !windows.Any(w => w.Pid == pid)) continue;
            Kill(pid);
            parts.Add($"its PowerPoint (process {pid}) was ended{(Unlisted(pid, BusyWait) ? "" : " but is still listed")}");
        }
        if (parts.Count == 1) parts.Add("no PowerPoint of the server's desktop was found to end");
        return (string.Join(", ", parts), titles);
    }

    private static BlockingCollection<string> ReadLines(Process helper)
    {
        var lines = new BlockingCollection<string>();
        new Thread(() =>
        {
            try { for (string? line; (line = helper.StandardOutput.ReadLine()) is not null;) lines.Add(line); }
            catch (IOException) { }
            finally { lines.CompleteAdding(); }
        }) { IsBackground = true, Name = "Axicultus.Mcp PowerPoint helper output" }.Start();
        new Thread(() =>
        {
            try { for (string? line; (line = helper.StandardError.ReadLine()) is not null;) Console.Error.WriteLine($"Axicultus.Mcp PowerPoint helper: {line}"); }
            catch (IOException) { }
        }) { IsBackground = true, Name = "Axicultus.Mcp PowerPoint helper log" }.Start();
        return lines;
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
        var host = new PowerPointHost(() => OnAirMark.Exists(job.OnAirMark!), limit: HelperLimit, onPrivateDesktop: true);
        try
        {
            var result = host.Run((app, session) =>
            {
                Send(new(PowerPoint: session.Pid));
                return Execute((object)app, session, job);
            });
            Send(new(Done: result));
        }
        catch (PowerPointFailedException ex) { Send(new(Failed: ex.Message)); }
        catch (PowerPointRefusedException ex) { Send(new(Refused: ex.Message)); }
        catch (McpException ex) { Send(new(Refused: ex.Message)); }
        host.WaitIdle(Timeout.InfiniteTimeSpan);
        Send(new(Ended: host.LastEnd));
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
    private Process StartHelper(string desktop)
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
        return WindowsProcessStartArguments.Start(info, prepared => CreateOnDesktop(prepared, "WinSta0\\" + desktop));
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

    private const uint GenericAll = 0x10000000;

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
    private static extern bool CloseDesktop(IntPtr desktop);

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
