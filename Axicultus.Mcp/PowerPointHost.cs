using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using Axicultus.Module;

namespace Axicultus.Mcp;

/// <summary>Thrown when PowerPoint cannot or must not be used now; the whole call is refused and no file of the user's changes.</summary>
public class PowerPointRefusedException(string message, bool timedOut = false) : Exception(message)
{
    /// <summary>PowerPoint was asked and did not answer in time: the file may be one it does not open.</summary>
    public bool TimedOut => timedOut;
}

/// <summary>PowerPoint failed (an error, not a rule): before the private desktop's PowerPoint exists, the server falls back
/// to the normal desktop.</summary>
public sealed class PowerPointFailedException(string message) : PowerPointRefusedException(message);

/// <summary>
/// Runs work in PowerPoint for the server (refit of text boxes, slide pictures) without touching anything of the user's
/// (design.md, the section on the PowerPoint the server uses):
/// - refused before any COM call: the on-air mark, PowerPoint not installed, a slide show window on screen ("screenClass",
///   as the apps find it); the mark is looked at again after the wait for the previous call, just before PowerPoint is
///   started, and whenever the work asks (<see cref="Session.RefuseIfOnAir"/>); and the call is refused once attached
///   when PowerPoint reports a slide show window;
/// - COM on a dedicated STA thread, alerts off and macros disabled while it works, every COM object released, only the
///   presentations the work opened are closed (without saving);
/// - the PowerPoint is the server's own only when its process (found from the Application's window) was not there before
///   the call, was started for automation (/AUTOMATION) and was hidden with nothing open when the call got it;
/// - the server's own PowerPoint is quit, and ended by its id if it is still there long after, only when at that moment
///   no show is on air, no Axicultuss, Axicultus or Easislides runs, it shows no window the server did not open and no
///   presentation the server did not open is in it. Otherwise, and for a PowerPoint that is not the server's, the
///   settings are put back and the references released: a hidden PowerPoint nobody else holds then exits by itself;
/// - a call that does not finish within the time limit is refused; its PowerPoint is ended by its id only when it is the
///   server's own and the same conditions hold, otherwise the answer says it was left running and why.
/// The work only ever opens copies in a temp folder, never the user's file, and always with a wrong password in the path,
/// so PowerPoint never asks for one. One call at a time per server.
/// </summary>
public sealed partial class PowerPointHost
{
    private const int MsoTrue = -1, MsoFalse = 0, PpAlertsNone = 1, MsoAutomationSecurityForceDisable = 3, PpWindowMinimized = 2, MsoGroup = 6;

    internal const string OnAirRefusal = "A show is on air (Axicultuss or Axicultus has its output on), so PowerPoint is not used now. Try again after the show has ended.";
    internal const string SlideShowRefusal = "A PowerPoint slide show is running on this PC, so PowerPoint is not used now. Try again after it has ended.";

    // The password PowerPoint is given for every copy it opens ("path::open::modify", a089 review item 5): a deck that
    // needs one then fails at once instead of showing a password prompt nobody may see. Measured: it changes nothing for
    // a deck without a password.
    internal const string NoPassword = "::x::x";

    // Measured on the dev PC (a089 task 2.7): PowerPoint takes about 23 s to end after Quit, and the last release of its
    // Application object waits for that. The answer does not wait: the call's thread ends PowerPoint afterwards and only
    // then lets the next call in.
    private static readonly TimeSpan BusyWait = TimeSpan.FromSeconds(60);

    // Measured (a089 review item 2): a hidden PowerPoint started for automation, with nothing open, exits about 125 ms
    // after its last reference is released, without Quit. One that has shown a window does not exit by itself.
    private static readonly TimeSpan ReleaseExitWait = TimeSpan.FromSeconds(5);

    private static readonly string[] Apps = ["Axicultuss", "Axicultus", "Easislides"];

    private readonly SemaphoreSlim one = new(1, 1);
    private readonly Func<bool> onAir;
    private readonly Func<bool> installed;
    private readonly Func<bool> slideShowOpen;
    private readonly Func<bool> appRunning;
    private readonly Func<int, IReadOnlyCollection<IntPtr>, bool> foreignWindow;
    private readonly TimeSpan limit;
    private readonly TimeSpan endWait;
    private readonly Func<bool>? privateDesktop;
    private readonly string onAirMark;
    private readonly bool onPrivateDesktop;
    private readonly Func<IntPtr> ownDesktop;

    /// <summary>The server's host: PowerPoint on a private desktop.</summary>
    public PowerPointHost() : this(OnAirMark.Exists, privateDesktop: () => true, onAirMark: OnAirMark.Name) { }

    /// <summary>The server's host with the working folder's setting powerPointDesktop ("private", the default, or "normal").</summary>
    public PowerPointHost(DataRoot root) : this(OnAirMark.Exists, privateDesktop: () => UsePrivateDesktop(root), onAirMark: OnAirMark.Name) { }

    /// <param name="privateDesktop">Whether jobs (<see cref="Do"/>) run in a helper on a private desktop; null: never (tests of
    /// the in-process rules). <paramref name="onAirMark"/>: the mark the helper looks at. <paramref name="onPrivateDesktop"/>:
    /// this host is the helper's, on the private desktop.</param>
    internal PowerPointHost(Func<bool> onAir, Func<bool>? installed = null, Func<bool>? slideShowOpen = null, TimeSpan? limit = null,
        Func<bool>? appRunning = null, Func<int, IReadOnlyCollection<IntPtr>, bool>? foreignWindow = null, TimeSpan? endWait = null,
        Func<bool>? privateDesktop = null, string? onAirMark = null, bool onPrivateDesktop = false, Func<IntPtr>? ownDesktop = null)
    {
        this.ownDesktop = ownDesktop ?? ThisDesktop;
        this.onAir = onAir;
        this.privateDesktop = privateDesktop;
        // The helper looks at the mark it is named: a test names its own, so no test reads the real one.
        this.onAirMark = onAirMark ?? (privateDesktop is null ? OnAirMark.Name : throw new ArgumentException("A host on the private desktop is given the on-air mark's name.", nameof(onAirMark)));
        this.onPrivateDesktop = onPrivateDesktop;
        this.installed = installed ?? (() => Type.GetTypeFromProgID("PowerPoint.Application") is not null);
        this.slideShowOpen = slideShowOpen ?? SlideShowWindowOpen;
        this.appRunning = appRunning ?? AppRunning;
        this.foreignWindow = foreignWindow ?? ForeignWindow;
        this.limit = limit ?? TimeSpan.FromMinutes(2);
        this.endWait = endWait ?? TimeSpan.FromSeconds(60);
    }

    /// <summary>The process id of the PowerPoint the last call started (on the private desktop: the one the helper reported),
    /// null when it used one that was running.</summary>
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
        if (onAir()) throw new PowerPointRefusedException(OnAirRefusal);
        if (!installed()) throw new PowerPointRefusedException("PowerPoint is not installed on this PC.");
        if (slideShowOpen()) throw new PowerPointRefusedException(SlideShowRefusal);
    }

    private sealed class Call
    {
        private readonly object gate = new();
        private readonly HashSet<IntPtr> ownWindows = [];
        private int? pid, started;
        private bool own;

        public object? App;
        public bool VisibleAtStart;
        public bool Quit;
        public string Ended = "";
        public readonly ManualResetEventSlim Answered = new();

        /// <summary>The PowerPoint process the call got (from the Application's window).</summary>
        public int? Pid { get { lock (gate) return pid; } set { lock (gate) pid = value; } }

        /// <summary>The process, when the server started it (it was not there before and runs for automation).</summary>
        public int? Started { get { lock (gate) return started; } set { lock (gate) started = value; } }

        /// <summary>Whether the PowerPoint is the server's own (may be quit and ended).</summary>
        public bool Own { get { lock (gate) return own; } set { lock (gate) own = value; } }

        public void AddWindows(IEnumerable<IntPtr> windows) { lock (gate) ownWindows.UnionWith(windows); }

        public IReadOnlyCollection<IntPtr> OwnWindows() { lock (gate) return [.. ownWindows]; }
    }

    /// <summary>
    /// Runs <paramref name="work"/> with PowerPoint's Application object on an STA thread. The work opens copies through
    /// <see cref="Open"/> and keeps every other COM object it gets with <see cref="Session.Hold"/>: all are released, and
    /// the presentations closed, when it returns.
    /// </summary>
    public T Run<T>(Func<dynamic, Session, T> work)
    {
        RefuseNow();
        // The previous call may still be ending its PowerPoint: the wait for its exit, a kill (10 s) and the wait until it
        // is gone from the process list (seen once in a Release run: 60 s was not enough).
        if (!one.Wait(endWait + BusyWait + TimeSpan.FromSeconds(15)))
            throw new PowerPointRefusedException("PowerPoint is still busy with an earlier call of this server; try again later.");
        if (onAir())
        {
            one.Release();
            throw new PowerPointRefusedException(OnAirRefusal);
        }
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
        if (!call.Answered.Wait(limit)) throw new PowerPointRefusedException(TimedOut(call, before), timedOut: true);
        LastStarted = call.Started;
        if (failure is null) return result;
        if (failure.SourceException is PowerPointRefusedException or ModelContextProtocol.McpException or OutOfMemoryException) failure.Throw();
        throw new PowerPointFailedException($"PowerPoint failed ({failure.SourceException.GetType().Name} 0x{failure.SourceException.HResult:X8}): {failure.SourceException.Message}");
    }

    // The call hangs. Its PowerPoint is ended only when it is the server's own and nothing else may be using it. When the
    // call hangs while PowerPoint starts, the one new process started for automation is the server's.
    private string TimedOut(Call call, int[] before)
    {
        string late = $"PowerPoint did not finish within {limit.TotalSeconds:0.#} seconds";
        // On the private desktop only a process with windows there can be the call's (the operator may start one meanwhile).
        int? pid = call.Pid is null && Pids().Except(before).Where(p => !onPrivateDesktop || HasWindowsOn(ownDesktop(), p)).ToList() is [int only] && StartedForAutomation(only)
            ? only : call.Own ? call.Pid : null;
        if (pid is not int own)
        {
            string whose = call.Pid is int other ? $"PowerPoint (process {other}) is not one this server started for itself" : "No PowerPoint this server started could be told";
            return $"{late}. {whose}, so it was left running as it is; nothing was changed. Try again later.";
        }
        if (Busy(call, own, app: null) is string reason)
            return $"{late}. The PowerPoint this server started (process {own}) was left running because {reason}; nothing was changed. Try again later.";
        Kill(own);
        return $"{late}; the PowerPoint this server started (process {own}) was ended. Nothing was changed.";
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

    /// <summary>The COM objects of one call, released in reverse order; the presentations it opened are closed first,
    /// without saving.</summary>
    public sealed class Session
    {
        private readonly List<object> held = [];
        private readonly List<object> opened = [];
        private readonly PowerPointHost host;
        private readonly Call call;

        private Session(PowerPointHost host, Call call)
        {
            this.host = host;
            this.call = call;
        }

        internal static Session For(PowerPointHost host, object call) => new(host, (Call)call);

        /// <summary>Keeps a COM object for release at the end and gives it back.</summary>
        public dynamic Hold(object value)
        {
            held.Add(value);
            return value;
        }

        /// <summary>Refuses the call when a show has gone on air meanwhile: the work stops, its presentations are closed
        /// without saving and nothing is changed.</summary>
        public void RefuseIfOnAir()
        {
            if (host.onAir()) throw new PowerPointRefusedException(OnAirRefusal);
        }

        /// <summary>Why a presentation may not be opened with a window, or null when it may: a PowerPoint that has shown a
        /// window cannot be hidden again and does not exit when released, so a hidden one gets a window only when it is the
        /// server's own and the end can quit it, which it does not while an app runs (a089 review item 7, part 3 item 1).
        /// A PowerPoint that was visible at the start keeps showing.</summary>
        internal string? NoWindow =>
            call.VisibleAtStart || host.onPrivateDesktop ? null
            : !call.Own ? "the PowerPoint running now is a hidden one of Axicultuss or Axicultus (or another program), which a window would show for good"
            : host.appRunning() ? "Axicultuss, Axicultus or Easislides is running, so this server cannot quit its PowerPoint afterwards and a window would stay for good"
            : null;

        internal int? Pid => call.Pid;

        internal void Opened(object presentation) => opened.Add(presentation);

        internal void WindowsOpened(IEnumerable<IntPtr> windows) => call.AddWindows(windows);

        internal void Close()
        {
            foreach (dynamic presentation in Enumerable.Reverse(opened))
            {
                try { presentation.Saved = MsoTrue; } catch (COMException) { }
                try { presentation.Close(); } catch (COMException) { }
            }
            for (int i = held.Count - 1; i >= 0; i--) Release(held[i]);
            held.Clear();
            opened.Clear();
        }
    }

    /// <summary>Opens a copy in a temp folder, with a wrong password in the path so a deck that needs one fails instead of
    /// asking. withWindow: PowerPoint recomputes "shrink text on overflow" only for a presentation with a window (measured,
    /// a089 task 2.7); the window is minimized at once. Refused, before anything opens, in a hidden PowerPoint that is not
    /// the server's and, while an app runs, in the server's own (see <see cref="Session.NoWindow"/>).</summary>
    public static dynamic Open(dynamic app, Session session, string copy, bool readOnly, bool withWindow)
    {
        if (withWindow && session.NoWindow is string why)
            throw new PowerPointRefusedException($"This edit needs PowerPoint with a window to recompute the text's shrink, and {why}. " +
                                                 "Close Axicultuss/Axicultus and try again; nothing was changed.");
        var windowsBefore = withWindow && session.Pid is int pid ? VisibleWindows(pid) : [];
        dynamic presentations = session.Hold(app.Presentations);
        try
        {
            dynamic presentation = session.Hold(presentations.Open(copy + NoPassword, readOnly ? MsoTrue : MsoFalse, MsoFalse, withWindow ? MsoTrue : MsoFalse));
            session.Opened(presentation);
            if (withWindow)
            {
                dynamic windows = session.Hold(presentation.Windows);
                if ((int)windows.Count > 0) session.Hold(windows.Item(1)).WindowState = PpWindowMinimized;
            }
            return presentation;
        }
        finally
        {
            // Also when the deck does not open: PowerPoint has shown its frame, and one not noted here keeps it from Quit.
            if (withWindow && session.Pid is int shown) session.WindowsOpened(VisibleWindows(shown).Except(windowsBefore));
        }
    }

    /// <summary>The shapes of a slide's shape collection with the shapes inside groups, depth first.</summary>
    internal static IEnumerable<dynamic> AllShapes(Session session, dynamic shapes)
    {
        int count = shapes.Count;
        for (int i = 1; i <= count; i++)
        {
            dynamic shape = session.Hold(shapes.Item(i));
            yield return shape;
            if ((int)shape.Type == MsoGroup)
                foreach (var inner in AllShapes(session, session.Hold(shape.GroupItems))) yield return inner;
        }
    }

    private T Work<T>(Func<dynamic, Session, T> work, Call call, int[] before)
    {
        var session = Session.For(this, call);
        int? alerts = null, security = null;
        try
        {
            session.RefuseIfOnAir();
            call.App = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application")
                ?? throw new PowerPointRefusedException("PowerPoint is not installed on this PC."));
            dynamic app = call.App!;
            Attach(app, call, before);
            // The helper uses only a PowerPoint the private desktop gave it: never one that was there before, and only one with
            // windows on the helper's own desktop (the end's checks are off in the helper because of this).
            if (onPrivateDesktop && !(call.Own && call.Pid is int mine && HasWindowsOn(ownDesktop(), mine)))
            {
                call.Ended += $"; not used: {(call.Own ? "it has no window on the helper's desktop" : "not its own")}";
                call.Own = false;
                call.Started = null;
                throw new PowerPointFailedException($"{NotItsOwn} ({call.Ended})");
            }
            if ((int)session.Hold(app.SlideShowWindows).Count > 0) throw new PowerPointRefusedException(SlideShowRefusal);
            alerts = (int)app.DisplayAlerts;
            app.DisplayAlerts = PpAlertsNone;
            security = (int)app.AutomationSecurity;
            app.AutomationSecurity = MsoAutomationSecurityForceDisable;
            return work(app, session);
        }
        finally
        {
            var closing = Stopwatch.StartNew();
            session.Close();
            if (closing.ElapsedMilliseconds > 0) call.Ended += $"; closed and released the work's objects in {closing.ElapsedMilliseconds} ms";
            if (call.App is not null)
            {
                dynamic app = call.App;
                string? reason = call.Own ? Busy(call, call.Pid!.Value, app) : null;
                try
                {
                    if (call.Own && reason is null)
                    {
                        app.Quit();
                        call.Quit = true;
                        call.Ended += "; quit";
                    }
                    else
                    {
                        if (call.Own) call.Ended += $"; not quit: {reason}";
                        call.Own = false;
                        if (alerts is int a) app.DisplayAlerts = a;
                        if (security is int s) app.AutomationSecurity = s;
                        call.Ended += "; settings put back";
                    }
                }
                catch (COMException ex) { call.Ended += $"; ending failed: 0x{ex.HResult:X8} {ex.Message}"; }
            }
        }
    }

    // Which PowerPoint the call got, and whether it is the server's own (a089 review item 1).
    private static void Attach(dynamic app, Call call, int[] before)
    {
        int? pid;
        string found = "from its window";
        try { pid = ProcessOf(WindowOf(app)); }
        catch (Exception ex) when (ex is COMException or InvalidCastException or NotImplementedException or MissingMemberException)
        {
            pid = Pids().Except(before).ToList() is [int only] ? only : null; // the window cannot be asked: the one new process
            found = $"as the one new process ({ex.GetType().Name})";
        }
        call.Pid = pid;
        bool started = pid is int p && !before.Contains(p) && StartedForAutomation(p);
        call.VisibleAtStart = (int)app.Visible == MsoTrue;
        dynamic presentations = app.Presentations;
        dynamic protectedView = app.ProtectedViewWindows;
        int open = (int)presentations.Count + (int)protectedView.Count;
        Release(protectedView);
        Release(presentations);
        if (started) call.Started = pid;
        call.Own = started && !call.VisibleAtStart && open == 0;
        call.Ended = $"pids before [{string.Join(",", before)}], got {pid?.ToString() ?? "?"} {found} (started {started}, visible {call.VisibleAtStart}, {open} open, own {call.Own})";
    }

    /// <summary>Why the server's PowerPoint must not be quit or ended now, or null when nothing else may be using it.
    /// app null: PowerPoint is not asked (after Quit, or while a call hangs).</summary>
    private string? Busy(Call call, int pid, dynamic? app)
    {
        if (onPrivateDesktop) return null; // no other program can reach a PowerPoint on the private desktop
        if (onAir()) return "a show is on air";
        if (appRunning()) return "Axicultuss, Axicultus or Easislides is running and may be using it";
        if (foreignWindow(pid, call.OwnWindows())) return $"it shows a window this server did not open";
        if (app is null) return null;
        try
        {
            dynamic presentations = app.Presentations;
            dynamic protectedView = app.ProtectedViewWindows;
            int open = (int)presentations.Count + (int)protectedView.Count;
            Release(protectedView);
            Release(presentations);
            return open > 0 ? $"{open} presentation(s) this server did not open are open in it" : null;
        }
        catch (COMException ex) { return $"it could not be asked what is open in it (0x{ex.HResult:X8})"; }
    }

    // After the answer: the last release. A PowerPoint the server quit must then be gone; if it is not, it is ended by its
    // id, but only when nothing else may be using it now. A PowerPoint the server started and only released exits by
    // itself when nobody else holds it.
    private void End(Call call)
    {
        var releasing = Stopwatch.StartNew();
        Release(call.App);
        call.App = null;
        GC.Collect();
        GC.WaitForPendingFinalizers();
        call.Ended += $"; released in {releasing.ElapsedMilliseconds} ms";
        if (call.Started is not int pid)
        {
            call.Ended += "; not started by this server, left as it is";
            return;
        }
        var waited = Stopwatch.StartNew();
        bool exited = Exited(pid, call.Quit ? endWait : ReleaseExitWait);
        string how = exited ? "exited" : "";
        if (!exited && call.Quit)
        {
            if (Busy(call, pid, app: null) is string reason) call.Ended += $"; {pid} still there {waited.ElapsedMilliseconds} ms after the release, left running because {reason}";
            else
            {
                Kill(pid);
                exited = true;
                how = "killed";
            }
        }
        else if (!exited) call.Ended += $"; {pid} still there {waited.ElapsedMilliseconds} ms after the release (another program holds it, or it has shown a window), left running";
        if (!exited) return;
        long exitMs = waited.ElapsedMilliseconds;
        // A PowerPoint that has exited can still be in the process list for a while (seen on the dev PC: exited at the
        // release, still listed after it) and does not answer COM then: the next call is let in only once it is gone.
        bool unlisted = Unlisted(pid, BusyWait);
        call.Ended += $"; {pid} {how} {exitMs} ms after the release, {(unlisted ? "gone from the list" : "still listed")} at {waited.ElapsedMilliseconds} ms";
    }

    private static bool Exited(int pid, TimeSpan wait)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.WaitForExit(wait);
        }
        catch (ArgumentException) { return true; } // has exited already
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

    /// <summary>Whether Axicultuss, Axicultus or Easislides runs (any of them may hold a PowerPoint through COM).</summary>
    internal static bool AppRunning()
    {
        foreach (string name in Apps)
        {
            var processes = Process.GetProcessesByName(name);
            foreach (var process in processes) process.Dispose();
            if (processes.Length > 0) return true;
        }
        return false;
    }

    /// <summary>Whether the process was started for automation: its command line has /AUTOMATION (as COM starts it).</summary>
    internal static bool StartedForAutomation(int pid) => CommandLine(pid)?.Contains("/AUTOMATION", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>A process's command line, or null when it cannot be read.</summary>
    internal static string? CommandLine(int pid)
    {
        const int QueryLimitedInformation = 0x1000, ProcessCommandLineInformation = 60;
        IntPtr handle = OpenProcess(QueryLimitedInformation, false, pid);
        if (handle == IntPtr.Zero) return null;
        try
        {
            NtQueryInformationProcess(handle, ProcessCommandLineInformation, IntPtr.Zero, 0, out int length);
            if (length <= 0) return null;
            IntPtr buffer = Marshal.AllocHGlobal(length);
            try
            {
                if (NtQueryInformationProcess(handle, ProcessCommandLineInformation, buffer, length, out _) != 0) return null;
                // UNICODE_STRING: Length (bytes), MaximumLength, then the pointer at the next pointer-aligned offset.
                int bytes = (ushort)Marshal.ReadInt16(buffer);
                return Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, IntPtr.Size), bytes / 2);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        finally { CloseHandle(handle); }
    }

    /// <summary>Application.HWND. PowerPoint's IDispatch does not answer it by name or by id (DISP_E_MEMBERNOTFOUND,
    /// measured; the dynamic binder says "Error while invoking HWND"); it is a property of the dual interface only, so it
    /// is called through that interface's table at the place the type information gives.</summary>
    internal static IntPtr WindowOf(object app)
    {
        Marshal.ThrowExceptionForHR(((IDispatchInfo)app).GetTypeInfo(0, 0, out var dispatchInfo));
        var info = dispatchInfo;
        try
        {
            // The dispinterface of a dual interface refers to the interface itself at index -1.
            try
            {
                dispatchInfo.GetRefTypeOfImplType(-1, out int reference);
                dispatchInfo.GetRefTypeInfo(reference, out info);
            }
            catch (COMException) { }
            info.GetTypeAttr(out IntPtr attributes);
            var attribute = Marshal.PtrToStructure<System.Runtime.InteropServices.ComTypes.TYPEATTR>(attributes);
            info.ReleaseTypeAttr(attributes);
            if (attribute.typekind != System.Runtime.InteropServices.ComTypes.TYPEKIND.TKIND_INTERFACE) throw new MissingMemberException("PowerPoint.Application", "HWND");
            for (int i = 0; i < attribute.cFuncs; i++)
            {
                info.GetFuncDesc(i, out IntPtr described);
                var function = Marshal.PtrToStructure<System.Runtime.InteropServices.ComTypes.FUNCDESC>(described);
                info.ReleaseFuncDesc(described);
                if (function.invkind != System.Runtime.InteropServices.ComTypes.INVOKEKIND.INVOKE_PROPERTYGET) continue;
                info.GetDocumentation(function.memid, out string name, out _, out _, out _);
                if (name != "HWND") continue;
                Guid iid = attribute.guid;
                IntPtr unknown = Marshal.GetIUnknownForObject(app);
                int queried = Marshal.QueryInterface(unknown, in iid, out IntPtr typed);
                Marshal.Release(unknown);
                Marshal.ThrowExceptionForHR(queried);
                try
                {
                    IntPtr slot = Marshal.ReadIntPtr(Marshal.ReadIntPtr(typed), function.oVft);
                    Marshal.ThrowExceptionForHR(Marshal.GetDelegateForFunctionPointer<GetInt>(slot)(typed, out int window));
                    return new IntPtr(window);
                }
                finally { Marshal.Release(typed); }
            }
            throw new MissingMemberException("PowerPoint.Application", "HWND");
        }
        finally
        {
            if (!ReferenceEquals(info, dispatchInfo)) Marshal.ReleaseComObject(info);
            Marshal.ReleaseComObject(dispatchInfo);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetInt(IntPtr self, out int value);

    [ComImport, Guid("00020400-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDispatchInfo
    {
        [PreserveSig] int GetTypeInfoCount(out int count);
        [PreserveSig] int GetTypeInfo(int index, int locale, out System.Runtime.InteropServices.ComTypes.ITypeInfo info);
    }

    private static int? ProcessOf(IntPtr window)
    {
        if (window == IntPtr.Zero) return null;
        GetWindowThreadProcessId(window, out uint pid);
        return pid == 0 ? null : (int)pid;
    }

    /// <summary>The visible top-level windows of a process.</summary>
    internal static List<IntPtr> VisibleWindows(int pid)
    {
        var found = new List<IntPtr>();
        EnumWindows((handle, _) =>
        {
            GetWindowThreadProcessId(handle, out uint owner);
            if (owner == pid && IsWindowVisible(handle)) found.Add(handle);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>Whether the process shows a visible top-level window that is not one of the server's own windows nor owned
    /// by one of them (a dialog of the server's presentation).</summary>
    internal static bool ForeignWindow(int pid, IReadOnlyCollection<IntPtr> own) =>
        VisibleWindows(pid).Any(window => !OwnedBy(window, own));

    private static bool OwnedBy(IntPtr window, IReadOnlyCollection<IntPtr> own)
    {
        const uint Owner = 4; // GW_OWNER
        for (int depth = 0; window != IntPtr.Zero && depth < 16; depth++, window = GetWindow(window, Owner))
            if (own.Contains(window)) return true;
        return false;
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

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr handle, uint command);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr handle, System.Text.StringBuilder name, int capacity);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(int access, bool inherit, int processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(IntPtr process, int informationClass, IntPtr information, int length, out int returned);
}
