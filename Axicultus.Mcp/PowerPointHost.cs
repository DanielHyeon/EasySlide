using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Axicultus.Module;

namespace Axicultus.Mcp;

/// <summary>Thrown when PowerPoint cannot or must not be used now; the whole call is refused and no file of the user's changes.</summary>
public sealed class PowerPointRefusedException(string message) : Exception(message);

/// <summary>
/// Runs work in PowerPoint for the server (refit of text boxes, slide pictures) without touching anything of the user's:
/// - refused before any COM call: the on-air mark, PowerPoint not installed, a slide show window on screen ("screenClass",
///   as the apps find it); and again, once attached, when PowerPoint reports a slide show window;
/// - COM on a dedicated STA thread, alerts off and macros disabled while it works (restored when the PowerPoint was already
///   running), every COM object released, only the presentations the work opened are closed;
/// - a PowerPoint the server started is quit when nothing else is open in it, and ended by its id if it is still there
///   long after; a PowerPoint that was already running is never quit or killed;
/// - a call that does not finish within the time limit is refused; only a PowerPoint process the server started is killed
///   for it, by its id.
/// The work only ever opens copies in a temp folder, never the user's file. One call at a time per server.
/// </summary>
public sealed class PowerPointHost
{
    private const int MsoTrue = -1, MsoFalse = 0, PpAlertsNone = 1, MsoAutomationSecurityForceDisable = 3, PpWindowMinimized = 2;

    // Measured on the dev PC (a089 task 2.7): PowerPoint takes about 23 s to end after Quit, and the last release of its
    // Application object waits for that. The answer does not wait: the call's thread ends PowerPoint afterwards and only
    // then lets the next call in.
    private static readonly TimeSpan EndWait = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim one = new(1, 1);
    private readonly Func<bool> onAir;
    private readonly Func<bool> installed;
    private readonly Func<bool> slideShowOpen;
    private readonly TimeSpan limit;

    public PowerPointHost() : this(OnAirMark.Exists) { }

    internal PowerPointHost(Func<bool> onAir, Func<bool>? installed = null, Func<bool>? slideShowOpen = null, TimeSpan? limit = null)
    {
        this.onAir = onAir;
        this.installed = installed ?? (() => Type.GetTypeFromProgID("PowerPoint.Application") is not null);
        this.slideShowOpen = slideShowOpen ?? SlideShowWindowOpen;
        this.limit = limit ?? TimeSpan.FromMinutes(2);
    }

    /// <summary>The process id of the PowerPoint the last call started, null when it used one that was running.</summary>
    internal int? LastStarted { get; private set; }

    /// <summary>How the last call ended its PowerPoint (a test shows it when a process is left).</summary>
    internal string LastEnd { get; private set; } = "";

    /// <summary>Waits until the last call has ended its PowerPoint (tests check that no process is left).</summary>
    internal bool WaitIdle(TimeSpan wait)
    {
        if (!one.Wait(wait)) return false;
        one.Release();
        return true;
    }

    /// <summary>Checks that PowerPoint may be used now, without starting or asking it anything.</summary>
    public void RefuseNow()
    {
        if (onAir()) throw new PowerPointRefusedException("A show is on air (Axicultuss or Axicultus has its output on), so PowerPoint is not used now. Try again after the show has ended.");
        if (!installed()) throw new PowerPointRefusedException("PowerPoint is not installed on this PC.");
        if (slideShowOpen()) throw new PowerPointRefusedException("A PowerPoint slide show is running on this PC, so PowerPoint is not used now. Try again after it has ended.");
    }

    private sealed class Call
    {
        public int? Started;
        public object? App;
        public bool Own;
        public string Ended = "";
        public readonly ManualResetEventSlim Answered = new();
    }

    /// <summary>
    /// Runs <paramref name="work"/> with PowerPoint's Application object on an STA thread. The work opens copies through
    /// <see cref="Open"/> and keeps every other COM object it gets with <see cref="Session.Hold"/>: all are released, and
    /// the presentations closed, when it returns.
    /// </summary>
    public T Run<T>(Func<dynamic, Session, T> work)
    {
        RefuseNow();
        if (!one.Wait(EndWait))
            throw new PowerPointRefusedException("PowerPoint is still busy with an earlier call of this server; try again later.");
        var before = Pids();
        var call = new Call();
        T result = default!;
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            // A PowerPoint that is busy (starting, loading, closing a file) rejects calls; COM asks this filter whether to
            // try again instead of failing the call with RPC_E_CALL_REJECTED / RPC_E_SERVERCALL_RETRYLATER.
            CoRegisterMessageFilter(new RetryWhileBusy(), out _);
            try { result = Work(work, call, before); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally
            {
                call.Answered.Set();
                End(call);
                CoRegisterMessageFilter(null, out _);
                LastEnd = call.Ended;
                one.Release();
            }
        }) { IsBackground = true, Name = "Axicultus.Mcp PowerPoint" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!call.Answered.Wait(limit))
        {
            // Not known yet when the call hangs while PowerPoint starts: then a process that was not there before is ours.
            int? pid = call.Started ?? (before.Length == 0 && Pids() is [int only] ? only : null);
            if (pid is int own)
            {
                Kill(own);
                throw new PowerPointRefusedException($"PowerPoint did not finish within {limit.TotalSeconds:0} seconds; the PowerPoint this server started (process {own}) was ended. Nothing was changed.");
            }
            throw new PowerPointRefusedException($"PowerPoint did not finish within {limit.TotalSeconds:0} seconds. It is a PowerPoint that was already running, so it was left as it is; nothing was changed. Try again later.");
        }
        LastStarted = call.Started;
        if (failure is null) return result;
        if (failure.SourceException is PowerPointRefusedException or ModelContextProtocol.McpException or OutOfMemoryException) failure.Throw();
        throw new PowerPointRefusedException($"PowerPoint failed ({failure.SourceException.GetType().Name} 0x{failure.SourceException.HResult:X8}): {failure.SourceException.Message}");
    }

    /// <summary>COM's message filter (IMessageFilter) for the call's thread.</summary>
    [ComImport, Guid("00000016-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IOleMessageFilter
    {
        [PreserveSig] int HandleInComingCall(int callType, IntPtr caller, int tickCount, IntPtr interfaceInfo);
        [PreserveSig] int RetryRejectedCall(IntPtr callee, int tickCount, int rejectType);
        [PreserveSig] int MessagePending(IntPtr callee, int tickCount, int pendingType);
    }

    /// <summary>A call PowerPoint rejects because it is busy is tried again every 100 ms for up to RetryFor; then it fails.</summary>
    internal sealed class RetryWhileBusy : IOleMessageFilter
    {
        internal static readonly TimeSpan RetryFor = TimeSpan.FromSeconds(30);
        private const int ServerCallIsHandled = 0, PendingMsgWaitDefProcess = 2, Cancel = -1, RetryAfterMs = 100;

        public int HandleInComingCall(int callType, IntPtr caller, int tickCount, IntPtr interfaceInfo) => ServerCallIsHandled;

        // rejectType 1 (SERVERCALL_REJECTED) or 2 (SERVERCALL_RETRYLATER); tickCount: milliseconds since the call was first made.
        public int RetryRejectedCall(IntPtr callee, int tickCount, int rejectType) =>
            rejectType is 1 or 2 && tickCount < RetryFor.TotalMilliseconds ? RetryAfterMs : Cancel;

        public int MessagePending(IntPtr callee, int tickCount, int pendingType) => PendingMsgWaitDefProcess;
    }

    [DllImport("ole32.dll")]
    private static extern int CoRegisterMessageFilter(IOleMessageFilter? newFilter, out IOleMessageFilter? oldFilter);

    /// <summary>The COM objects of one call, released in reverse order; the presentations it opened are closed first.</summary>
    public sealed class Session
    {
        private readonly List<object> held = [];
        private readonly List<object> opened = [];

        /// <summary>Keeps a COM object for release at the end and gives it back.</summary>
        public dynamic Hold(object value)
        {
            held.Add(value);
            return value;
        }

        internal void Opened(object presentation) => opened.Add(presentation);

        internal void Close()
        {
            foreach (dynamic presentation in Enumerable.Reverse(opened))
                try { presentation.Close(); } catch (COMException) { }
            for (int i = held.Count - 1; i >= 0; i--) Release(held[i]);
            held.Clear();
            opened.Clear();
        }
    }

    /// <summary>Opens a copy in a temp folder. withWindow: PowerPoint recomputes "shrink text on overflow" only for a
    /// presentation with a window (measured, a089 task 2.7); the window is minimized at once.</summary>
    public static dynamic Open(dynamic app, Session session, string copy, bool readOnly, bool withWindow)
    {
        dynamic presentations = session.Hold(app.Presentations);
        dynamic presentation = session.Hold(presentations.Open(copy, readOnly ? MsoTrue : MsoFalse, MsoFalse, withWindow ? MsoTrue : MsoFalse));
        session.Opened(presentation);
        if (withWindow)
        {
            dynamic windows = session.Hold(presentation.Windows);
            if ((int)windows.Count > 0) session.Hold(windows.Item(1)).WindowState = PpWindowMinimized;
        }
        return presentation;
    }

    private static T Work<T>(Func<dynamic, Session, T> work, Call call, int[] before)
    {
        var session = new Session();
        int? alerts = null, security = null;
        try
        {
            call.App = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application")
                ?? throw new PowerPointRefusedException("PowerPoint is not installed on this PC."));
            dynamic app = call.App!;
            // PowerPoint runs once per session: CreateInstance gives the one that runs, if any. It is ours only when its
            // process was not there before (two new ones: not told apart, so neither is ever ended).
            var fresh = Pids().Except(before).ToList();
            if (fresh is [int only])
            {
                call.Own = true;
                call.Started = only;
            }
            call.Ended = $"pids before [{string.Join(",", before)}], new [{string.Join(",", fresh)}]";
            if ((int)session.Hold(app.SlideShowWindows).Count > 0)
                throw new PowerPointRefusedException("A PowerPoint slide show is running on this PC, so PowerPoint is not used now. Try again after it has ended.");
            alerts = (int)app.DisplayAlerts;
            app.DisplayAlerts = PpAlertsNone;
            security = (int)app.AutomationSecurity;
            app.AutomationSecurity = MsoAutomationSecurityForceDisable;
            return work(app, session);
        }
        finally
        {
            session.Close();
            if (call.App is not null)
            {
                dynamic app = call.App;
                try
                {
                    if (call.Own)
                    {
                        // Quit only when nothing else was opened in it meanwhile (the user may have started PowerPoint and got ours).
                        dynamic presentations = app.Presentations;
                        dynamic protectedView = app.ProtectedViewWindows;
                        int open = (int)presentations.Count + (int)protectedView.Count;
                        Release(protectedView);
                        Release(presentations);
                        call.Ended += $"; {open} presentation(s) open after closing ours";
                        if (open == 0) app.Quit();
                        else call.Own = false; // someone uses it now: it is not ended
                    }
                    else
                    {
                        if (alerts is int a) app.DisplayAlerts = a;
                        if (security is int s) app.AutomationSecurity = s;
                    }
                }
                catch (COMException ex) { call.Ended += $"; ending failed: 0x{ex.HResult:X8} {ex.Message}"; }
            }
        }
    }

    // After the answer: the last release (it waits while a quitting PowerPoint ends), then a PowerPoint this server started
    // and quit must be gone; if it is not, it is ended by its id.
    private static void End(Call call)
    {
        Release(call.App);
        call.App = null;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        if (call is { Own: true, Started: int pid })
        {
            var waited = Stopwatch.StartNew();
            bool exited;
            try
            {
                using var process = Process.GetProcessById(pid);
                exited = process.WaitForExit(EndWait);
            }
            catch (ArgumentException) { exited = true; } // has exited already
            if (!exited) Kill(pid);
            long exitMs = waited.ElapsedMilliseconds;
            // A PowerPoint that has exited can still be in the process list for a while (seen on the dev PC: exited at the
            // release, still listed after it) and does not answer COM then: the next call is let in only once it is gone.
            bool unlisted = Unlisted(pid, EndWait);
            call.Ended += $"; {pid} {(exited ? "exited" : "killed")} {exitMs} ms after the release, {(unlisted ? "gone from the list" : "still listed")} at {waited.ElapsedMilliseconds} ms";
        }
        else call.Ended += $"; not ended here (own {call.Own}, started {call.Started})";
    }

    private static bool Unlisted(int pid, TimeSpan wait)
    {
        var waited = Stopwatch.StartNew();
        while (Pids().Contains(pid))
        {
            if (waited.Elapsed > wait) return false;
            Thread.Sleep(100);
        }
        return true;
    }

    private static void Release(object? value)
    {
        if (value is null || !Marshal.IsComObject(value)) return;
        try { Marshal.FinalReleaseComObject(value); } catch (InvalidComObjectException) { } catch (COMException) { }
    }

    internal static int[] Pids()
    {
        var processes = Process.GetProcessesByName("POWERPNT");
        try { return [.. processes.Select(p => p.Id).Order()]; }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    private static void Kill(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!process.ProcessName.Equals("POWERPNT", StringComparison.OrdinalIgnoreCase)) return;
            process.Kill();
            process.WaitForExit(TimeSpan.FromSeconds(10));
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }

    /// <summary>Whether a visible PowerPoint slide show window ("screenClass") is on screen, in any process.</summary>
    internal static bool SlideShowWindowOpen()
    {
        bool found = false;
        var name = new System.Text.StringBuilder(64);
        EnumWindows((handle, _) =>
        {
            name.Clear();
            if (IsWindowVisible(handle) && GetClassName(handle, name, name.Capacity) > 0 && name.ToString() == "screenClass")
            {
                found = true;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr handle);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr handle, System.Text.StringBuilder name, int capacity);
}
