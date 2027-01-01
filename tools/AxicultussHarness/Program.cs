// Driver: runs the Axicultuss main window in-process against the ISOLATED copy of its settings and data
// (New-IsolatedCopy.ps1) and logs every step and exception. Start it through Run-Harness.ps1 only: that script holds the
// guards for the machine with the real data and sets AXICULTUSS_SETTINGS_FILE, TEMP and TMP for this process.
//
// It does not go through the app's Program.Main: no OverlapProcessKill (it would end every other Axicultuss process), no
// hidden-PowerPoint kill, no topmost slide show lowering, no splash screen. It repeats only what FrmMain needs (code
// pages, the UI-thread exception mode, the settings file, the UI language, DPI and text rendering, visual styles).
// While it runs, the user's keys and clicks are dropped (InputFilter) and a modal dialog ends the run unanswered
// (ModalWatch). Exit codes: 0 pass, 1 unhandled UI exceptions, 2 not an isolated run, 3 hang, 4 the main form did not
// start, 5 unknown phase, 6 a modal dialog appeared.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Localization;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private const string MarkerName = ".axicultuss-isolated";
    private const int SmokeIdleMs = 5000;
    private const int SmokeAttachMs = 30_000;
    private const int HangMs = 120_000;

    private static readonly string HarnessRoot =
        Path.GetFullPath(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxicultussHarness"));

    private static readonly object Gate = new();
    private static StreamWriter? _log;
    private static string _logPath = "";
    private static volatile string _ctx = "startup";
    private static long _lastProgress = Environment.TickCount64;
    private static readonly HashSet<string> Seen = new();
    [ThreadStatic] private static bool _inHandler;
    private static int _unhandled;

    internal static void Log(string kind, string text)
    {
        lock (Gate)
        {
            _log?.WriteLine($"{DateTime.Now:HH:mm:ss.fff} [{kind}] <{_ctx}> {text}");
        }
    }

    private static void LogOnce(string kind, string key, string text)
    {
        lock (Gate)
        {
            if (!Seen.Add(kind + "|" + key)) return;
        }
        Log(kind, text);
    }

    private static void Step(string ctx)
    {
        _ctx = ctx;
        Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
        Log("STEP", "");
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 3) return 2;
        string settings = Path.GetFullPath(args[0]);
        string[] phases = args[2].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        // The log is opened for overwrite: only a file in the harness logs folder (no log can be written otherwise).
        string logPath = Path.GetFullPath(args[1]);
        if (!PathText.Within(logPath, Path.Combine(HarnessRoot, "logs")) || PathText.Normal(Path.GetDirectoryName(logPath)!) != PathText.Normal(Path.Combine(HarnessRoot, "logs")))
            return 2;
        _log = new StreamWriter(logPath, false, new UTF8Encoding(false)) { AutoFlush = true };
        _logPath = logPath;
        try
        {
            return Run(settings, phases);
        }
        catch (Exception ex)
        {
            Log("ABORT", ex.ToString());
            return 4;
        }
        finally
        {
            Step("end");
            lock (Gate)
            {
                _log.Dispose();
                _log = null;
            }
        }
    }

    private static int Run(string settings, string[] phases)
    {
        string[] unknown = phases.Where(p => p is not ("a126" or "smoke" or "captiontab" or "turncost" or "captionshow" or "singing" or "editwindows" or "showkeys" or "listformat" or "liveview" or "gallery" or "paging" or "shareda" or "sharedb" or "livecam" or "chordswitch" or "a077kept" or "a077upgrade" or "a079kept" or "a086" or "a086wide" or "a121" or "a121kept" or "editopen" or "editeddeck" or "onair" or "onairkill" or "slidesahead" or "licence" or "a134" or "a140" or "a141" or "a144" or "a145")).ToArray();
        if (phases.Length == 0 || unknown.Length > 0)
        {
            Log("ABORT", "unknown phase(s): " + string.Join(",", unknown) + " (known: a126, smoke, captiontab, turncost, captionshow, singing, editwindows, showkeys, listformat, liveview, gallery, paging, shareda, sharedb, livecam, chordswitch, a077kept, a077upgrade, a079kept, a086, a086wide, a121, a121kept, editopen, editeddeck, onair, onairkill, slidesahead, licence, a134, a140, a141, a144, a145)");
            return 5;
        }
        if (phases.Contains("a086wide") && phases.Length > 1)
        {
            Log("ABORT", "the phase a086wide runs alone: the item settings panel is wide in the whole run");
            return 5;
        }
        if (phases.Contains("a121kept") && phases.Length > 1)
        {
            Log("ABORT", "the phase a121kept runs alone: the item settings panel starts narrow in the whole run");
            return 5;
        }
        if (phases.Contains("a134") && phases.Length > 1)
        {
            Log("ABORT", "the phase a134 runs alone: it measures the first show of the process");
            return 5;
        }
        _phases = phases;

        Step("guard");
        // Before anything of the app reads a setting or makes a window.
        string? refusal;
        try { refusal = CheckIsolation(settings); }
        catch (Exception ex) { refusal = "the check failed: " + ex; }
        if (refusal != null)
        {
            Log("ABORT", "not an isolated run: " + refusal);
            return 2;
        }

        Step("init");
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        // (Program.Main also sets the console encodings; this driver has no console: the app's console and trace lines
        // come to the log instead.)
        Console.SetOut(new LogWriter("CONSOLE"));
        Console.SetError(new LogWriter("CONSOLE-ERR"));
        Trace.Listeners.Add(new LogListener());
        AppDomain.CurrentDomain.FirstChanceException += (_, e) => OnFirstChance(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log("UNHANDLED-DOMAIN", e.ExceptionObject?.ToString() ?? "");
        TaskScheduler.UnobservedTaskException += (_, e) => { Log("UNOBSERVED-TASK", e.Exception.ToString()); e.SetObserved(); };
        // As Program.Main: before any window, so a UI-thread exception comes here instead of the default dialog.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            Interlocked.Increment(ref _unhandled);
            Log("UNHANDLED-UI", e.Exception.ToString());
        };
        RegUtil.Profile.Initialize();
        // The phases start from the default layout, the item settings panel shown, whatever the operator's copied
        // settings keep (the copy is made from the real profile, which may have it collapsed). a073: the app no longer
        // reads the preview column's state; the copy keeps an old collapsed one, which the start must not mind and the
        // close must not delete (CaptionTabPhase.AfterClose).
        RegUtil.Settings.TryWriteValue("settings", "ItemSettingsPanelShown", 1, Microsoft.Win32.RegistryValueKind.DWord);
        // a118: at its default width; the phase a086wide (alone: the whole run has it) starts with one dragged wide.
        RegUtil.Settings.TryWriteValue("settings", "ItemSettingsPanelWidth", phases.Contains("a086wide") ? 700 : phases.Contains("a121kept") ? ItemSettingsWidth.Least : 0, Microsoft.Win32.RegistryValueKind.DWord);
        RegUtil.Settings.TryWriteValue("settings", "PreviewPaneShown", 0, Microsoft.Win32.RegistryValueKind.DWord);
        UiLanguage.Apply(RegUtil.GetRegValue("settings", FrmMain.Reg_UiLanguage, UiLanguage.Korean));
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.SetCompatibleTextRenderingDefault(false);
        Axicultus.Program.ApplyUiFont(); // as Program.Main (a061): the forms scale from this font
        Application.EnableVisualStyles();
        // The app's own debug log (beside its assembly, this driver's folder): what this run adds to it is copied to the
        // end of the harness log.
        string appLog = Path.Combine(Path.GetDirectoryName(typeof(FrmMain).Assembly.Location)!, "Axicultus_Debug.log");
        long appLogStart = File.Exists(appLog) ? new FileInfo(appLog).Length : 0;
        StartHangWatch(() => CopyAppLog(appLog, appLogStart));
        // Hands off: the user's keys and clicks never reach the app, and a modal dialog ends the run unanswered.
        Application.AddMessageFilter(new InputFilter((kind, text) => LogOnce("INPUT-DROPPED", kind, text)));
        ModalWatch.Start(Log, () => CopyAppLog(appLog, appLogStart));
        try { return RunForm(); }
        finally { CopyAppLog(appLog, appLogStart); }
    }

    private static int RunForm()
    {
        Step("construct");
        // The caption server on a port of its own (any free one), never the real app's 17948 that OBS's browser source reads.
        FrmMain.CaptionServerPort = 0;
        Log("INFO", "caption server port for this run: any free one (0), not 17948");
        // What reaches the WPF dispatcher (the caption tab) is a failure of the run, but for the phase's own probe; the
        // app's handler (a047 design 2g.1) marks it handled after this one has counted it.
        System.Windows.Threading.Dispatcher.CurrentDispatcher.UnhandledException += (_, e) =>
        {
            if (e.Exception.Message == DispatcherProbe) { _probeCaught++; return; }
            Interlocked.Increment(ref _unhandled);
            Log("DISPATCHER-EXCEPTION", e.Exception.ToString());
        };
        // The splitters as the copy keeps them: the start and the close must leave them as they were (a047 design 2g.2).
        _splittersBefore = Splitters.Select(name => RegUtil.GetRegValue("settings", name, -1)).ToArray();
        _unreadBefore = Unread.Select(name => RegUtil.GetRegValue("settings", name, -1)).ToArray();
        if (_phases.Contains("a077kept")) RegUtil.SaveRegValue("settings", "SlidesRowShown", 1); // (as a close with the row on saves it)
        if (_phases.Contains("a079kept")) RegUtil.SaveRegValue("settings", "LivePictureShown", 0); // (as a close with the picture hidden saves it)
        _a077RowBefore = RegUtil.GetRegValue("settings", "SlidesRowShown", -1);
        if (_phases.Contains("a134")) A134Seed();
        _ = Task.Run(VlcClip.Load); // (as the app does)
        var form = new FrmMain();
        if (form.IsDisposed || Field<bool>(form, "InitFormLoad"))
        {
            Log("ABORT", "the main form did not finish its start (Gf.InitAxicultusDir or InitFormControls failed)");
            return 4;
        }
        // No system-wide keyboard hook from the harness: the PC stays in use while it runs (Form1_Load installs the
        // hooks only when one of these options is on).
        Log("INFO", $"global key options in the copy: F7={Gf.Shortcuts.GlobalF7} F8={Gf.Shortcuts.GlobalF8} F9={Gf.Shortcuts.GlobalF9} " +
            $"F10={Gf.Shortcuts.GlobalF10} Arrow={Gf.Shortcuts.GlobalArrow} CtrlArrow={Gf.Shortcuts.GlobalCtrlArrow}; all off for this run");
        Gf.Shortcuts.GlobalF7 = Gf.Shortcuts.GlobalF8 = Gf.Shortcuts.GlobalF9 = Gf.Shortcuts.GlobalF10 = false;
        Gf.Shortcuts.GlobalArrow = Gf.Shortcuts.GlobalCtrlArrow = false;
        // a092: never with the copy's own list, whose rows name real decks (only the slidesahead phase starts it).
        Field<System.Windows.Forms.Timer>(form, "_slidesAheadTimer")!.Stop();

        // No drag and drop from Explorer (OLE, past the message filter): a drop on the worship list would add files and
        // open decks where they really are. Again once shown and on every idle tick, for controls made later.
        NoDrop(form, "after construction");
        if (form.IsHandleCreated) ModalWatch.SetMainWindow(form.Handle);
        form.HandleCreated += (_, _) => ModalWatch.SetMainWindow(form.Handle);
        // (while closing, and after, the main window may be disabled or gone: only native dialogs count then)
        form.FormClosing += (_, _) => ModalWatch.BeginClosing();
        form.Shown += async (_, _) =>
        {
            Step("smoke:shown");
            try { NoDrop(form, "after load"); }
            catch (Exception ex) { HarnessError("turning drag and drop off after load", ex); }
            // Drag and drop off again every 0.5 s while the form is open (controls made later, the caption tab's too).
            var noDrop = new System.Windows.Forms.Timer { Interval = 500 };
            noDrop.Tick += (_, _) =>
            {
                try { NoDrop(form, null); }
                catch (Exception ex) { HarnessError("turning drag and drop off", ex); }
            };
            noDrop.Start();
            // Whatever fails here, the form is closed (no 120 s hang with input dropped and no closing work).
            try
            {
                if (_phases.Contains("a134")) await A134Early(form);
                // Idle at least SmokeIdleMs, and until the start-up PowerPoint attaches (Gf.InitAppData, on a worker thread)
                // are done or SmokeAttachMs passed: closing while one is still starting PowerPoint would leave it running.
                var shown = Stopwatch.StartNew();
                bool attached;
                while (!((attached = new[] { Gf.LivePP, Gf.PreviewPPT, Gf.OutputPPT, Gf.ExternalPPT }.All(p => p.prePowerPointApp != null))
                    && shown.ElapsedMilliseconds >= SmokeIdleMs || shown.ElapsedMilliseconds >= SmokeAttachMs))
                    await Task.Delay(500);
                Step("smoke:report");
                Log("SMOKE", $"idle {shown.ElapsedMilliseconds} ms; start-up PowerPoint attaches done={attached}");
                Report(form);
                if (_phases.Contains("a077upgrade")) A077Upgrade(form);
                if (_phases.Contains("a077kept")) await A077Kept(form);
                if (_phases.Contains("a079kept")) await A079Kept(form);
                if (_phases.Contains("listformat")) ListFormatPhase();
                if (_phases.Contains("turncost")) await TurnCostPhase(form);
                if (_phases.Contains("captiontab")) await CaptionTabPhase(form);
                if (_phases.Contains("captionshow")) await CaptionShowPhase(form);
                if (_phases.Contains("singing")) await SingingPhase(form);
                if (_phases.Contains("editwindows")) await EditWindowsPhase(form);
                if (_phases.Contains("showkeys")) await ShowKeysPhase(form);
                if (_phases.Contains("liveview")) await LiveViewPhase(form);
                if (_phases.Contains("paging")) await PagingPhase(form);
                if (_phases.Contains("livecam")) await LiveCamPhase(form);
                if (_phases.Contains("a086") || _phases.Contains("a086wide")) await A086Phase(form);
                if (_phases.Contains("a126")) await A126Phase(form);
                if (_phases.Contains("a140")) await A140Phase(form);
                if (_phases.Contains("a141")) await A141Phase(form);
                if (_phases.Contains("a144")) await A144Phase(form);
                if (_phases.Contains("a145")) await A145Phase(form);
                if (_phases.Contains("a121") || _phases.Contains("a121kept")) await A121Phase(form, _phases.Contains("a121kept"));
                if (_phases.Contains("chordswitch")) await ChordSwitchPhase(form);
                if (_phases.Contains("gallery")) await GalleryPhase(form);
                if (_phases.Contains("shareda")) await SharedListPhase(form, false);
                if (_phases.Contains("sharedb")) await SharedListPhase(form, true);
                if (_phases.Contains("editopen")) await EditOpenPhase(form);
                if (_phases.Contains("slidesahead")) await SlidesAheadPhase(form);
                if (_phases.Contains("editeddeck")) await EditedDeckPhase(form);
                if (_phases.Contains("onair")) await OnAirPhase(form);
                if (_phases.Contains("a134")) await A134Phase(form);
                if (_phases.Contains("licence")) await LicencePhase(form);
                if (_phases.Contains("onairkill")) await OnAirKillPhase(form); // (last: it ends this process)
            }
            catch (Exception ex) { HarnessError("the run on the shown form", ex); }
            finally
            {
                noDrop.Stop();
                noDrop.Dispose();
                Step("smoke:close");
                form.Close();
            }
        };
        Step("smoke:run");
        Application.Run(form);
        Step("smoke:closed");
        Log("SMOKE", $"form disposed={form.IsDisposed} unhandled UI exceptions and harness errors={_unhandled}");
        if (_phases.Contains("a077upgrade")) A077AfterUpgrade();
        if (_phases.Contains("a079kept")) A079AfterClose();
        if (_phases.Contains("captiontab")) AfterClose(form);
        if (_phases.Contains("a121")) A121AfterClose();
        if (_phases.Contains("captionshow")) AfterShowClose(form);
        if (_phases.Contains("onair")) AfterOnAirClose();
        return _unhandled > 0 || _failed > 0 ? 1 : 0;
    }

    private static string[] _phases = [];
    private const string DispatcherProbe = "harness probe: an exception thrown on the WPF dispatcher";
    private static int _probeCaught;
    // FrmMain's Splitter_* settings: source width, folder height, output lyrics height
    private static readonly string[] Splitters = ["FolderWidthRatio", "FolderHeightRatio", "outputLyricsHeightRatio"];
    private static int[] _splittersBefore = [];
    // a073: the preview column's settings, no longer read or written (and not deleted)
    private static readonly string[] Unread = ["OutputWidthRatio", "PreviewLyricsHeightRatio", "PreviewPaneShown"];
    private static int[] _unreadBefore = [];
    private static int _failed; // FAIL lines of a phase

    /// <summary>
    /// Null when this run uses the isolated copy only; otherwise why not. Reads the settings exactly as the app will:
    /// through RegUtil.Profile, whose file path is checked first.
    /// </summary>
    private static string? CheckIsolation(string settings)
    {
        string harnessRoot = HarnessRoot;
        string isoRoot = Path.Combine(harnessRoot, "iso");
        if (!Within(settings, Path.Combine(isoRoot, "profile"))) return $"settings file {settings} is not in {isoRoot}\\profile";
        string? variable = Environment.GetEnvironmentVariable("AXICULTUSS_SETTINGS_FILE");
        if (variable == null || !string.Equals(Path.GetFullPath(variable), settings, StringComparison.OrdinalIgnoreCase))
            return $"AXICULTUSS_SETTINGS_FILE is '{variable}', not {settings}";
        string markerPath = Path.Combine(Path.GetDirectoryName(settings)!, MarkerName);
        if (!File.Exists(markerPath)) return $"no {MarkerName} beside {settings}";
        var marker = JsonNode.Parse(File.ReadAllText(markerPath));
        string realRoot = marker?["realRoot"]?.GetValue<string>() ?? "";
        string realProfile = marker?["realProfile"]?.GetValue<string>() ?? "";
        if (realRoot.Length == 0 || realProfile.Length == 0) return "the marker does not name the real folders";
        string userProfile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Axicultuss");
        foreach (string real in new[] { realRoot, realProfile, userProfile })
        {
            if (Overlap(harnessRoot, real)) return $"the harness root {harnessRoot} overlaps {real}";
        }

        // The app's temp folder (session folder, preview cache, deck copies), set by Run-Harness.ps1.
        string temp = Path.GetFullPath(Path.GetTempPath());
        if (!Within(temp, harnessRoot)) return $"the temp folder {temp} is not in {harnessRoot}";
        // The app writes Axicultus_Debug.log beside its own assembly: that must be this driver's folder.
        string appFolder = Path.GetDirectoryName(typeof(FrmMain).Assembly.Location)!;
        if (!string.Equals(Path.GetFullPath(appFolder).TrimEnd('\\'), Path.GetFullPath(AppContext.BaseDirectory).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
            || Within(appFolder, realRoot))
            return $"the app assembly is loaded from {appFolder}, not from the driver's folder";

        // The file the app's settings store was made with (RegUtil.Profile reads the variable once, at first use).
        var pathField = typeof(JsonProfileStore).GetField("path", BindingFlags.Instance | BindingFlags.NonPublic);
        if (pathField?.GetValue(RegUtil.Profile) is not string storePath) return "the settings store's file could not be read";
        if (!string.Equals(Path.GetFullPath(storePath), settings, StringComparison.OrdinalIgnoreCase)) return $"the app's settings store uses {storePath}";
        if (!File.Exists(settings)) return $"no settings file at {settings}";

        // No setting may resolve into the real data root or profile, in any spelling (/ or \, %variables%, 8.3 names).
        foreach (string text in Strings(JsonNode.Parse(File.ReadAllText(settings))))
        {
            foreach (string path in PathText.PathsIn(text))
            {
                foreach (string real in new[] { realRoot, realProfile, userProfile })
                {
                    if (PathText.Within(path, real)) return $"a setting resolves into {real}: {text}";
                }
            }
        }

        // The data root as Gf.InitAxicultusDir resolves it; an empty one would fall back to the real default folder.
        string root = RegUtil.GetRegValue("config", RegUtil.Reg_RootAxicultusDir, "");
        if (string.IsNullOrWhiteSpace(root)) return "config\\root_directory is empty (the app would use its default, real folder)";
        if (PathText.Resolve(root) is not { } resolved || !Within(resolved, Path.Combine(isoRoot, "work"))) return $"root_directory {root} is not in {isoRoot}\\work";
        if (!Directory.Exists(root)) return $"root_directory {root} does not exist (the app would ask for a working folder)";
        string database = ProductStorage.SongDatabase(root);
        if (!File.Exists(database)) return $"no song database at {database} (the app would offer to install one)";
        Log("GUARD", $"isolated: settings={settings} root={root} database={database} temp={temp} appFolder={appFolder} real root={realRoot}");
        return null;
    }

    private static void Report(FrmMain form)
    {
        Log("SMOKE", $"title='{form.Text}' visible={form.Visible} state={form.WindowState} bounds={form.Bounds}");
        var list = Field<ListView>(form, "WorshipListItems");
        var session = Field<ComboBox>(form, "SessionList");
        Log("SMOKE", $"worship list='{Gf.OpenLists.WorshipList}' (box '{session?.Text}') items={list?.Items.Count}" +
            (list == null ? "" : ": " + string.Join(" | ", list.Items.Cast<ListViewItem>().Take(10).Select(i => i.Text))));
        foreach (Screen screen in Screen.AllScreens)
            Log("SMOKE", $"screen {screen.DeviceName} bounds={screen.Bounds} primary={screen.Primary}");
        Log("SMOKE", $"output display={DisplayInfo.Output}");
        Log("SMOKE", $"root={Gf.Paths.Root} worship folder={Gf.Paths.WorshipDir} database={Gf.Paths.MainDbFile} show running={Gf.Show.Running}");
        Log("SMOKE", $"preview item='{Gf.PreviewItem.Title}' type={Gf.PreviewItem.Type} output item='{Gf.OutputItem.Title}' type={Gf.OutputItem.Type}");
        string debugLog = Path.Combine(Path.GetDirectoryName(typeof(FrmMain).Assembly.Location)!, "Axicultus_Debug.log");
        Log("SMOKE", $"app debug log {debugLog} exists={File.Exists(debugLog)}");
    }

    /// <summary>Turns AllowDrop off on the form and every control in it; logs how many had it on (when told when).</summary>
    private static void NoDrop(Control root, string? when)
    {
        int turnedOff = 0;
        var pending = new Stack<Control>([root]);
        while (pending.Count > 0)
        {
            Control control = pending.Pop();
            if (control.AllowDrop) { control.AllowDrop = false; turnedOff++; }
            foreach (Control child in control.Controls) pending.Push(child);
        }
        if (when != null) Log("INFO", $"drag and drop turned off {when}: {turnedOff} control(s) had it on");
        else if (turnedOff > 0) Log("INFO", $"drag and drop turned off again on {turnedOff} control(s) made or re-enabled later");
    }

    private static void CopyAppLog(string appLog, long start)
    {
        try
        {
            if (!File.Exists(appLog)) { Log("APPLOG", $"{appLog}: none"); return; }
            using var stream = new FileStream(appLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            // (the app rotates the file past its size limit: then it is read from the start)
            if (stream.Length >= start) stream.Position = start;
            using var reader = new StreamReader(stream);
            for (string? line; (line = reader.ReadLine()) != null;) Log("APPLOG", line);
        }
        catch (Exception ex)
        {
            Log("APPLOG", $"{appLog} not read: {ex.Message}");
        }
    }

    private static T? Field<T>(object owner, string name) =>
        (T?)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.GetValue(owner);

    private static IEnumerable<string> Strings(JsonNode? node) => node switch
    {
        JsonObject o => o.SelectMany(pair => Strings(pair.Value)),
        JsonArray a => a.SelectMany(Strings),
        JsonValue v when v.GetValueKind() == JsonValueKind.String => [v.GetValue<string>()],
        _ => [],
    };

    private static bool Within(string path, string root) => PathText.Within(path, root);

    private static bool Overlap(string a, string b) => Within(a, b) || Within(b, a);

    private static void OnFirstChance(Exception ex)
    {
        if (_inHandler) return;
        _inHandler = true;
        try
        {
            string top = new StackTrace(ex).GetFrame(0)?.GetMethod() is { } m ? m.DeclaringType?.FullName + "." + m.Name : "";
            LogOnce("FIRSTCHANCE", ex.GetType().FullName + "|" + ex.Message + "|" + top, $"{ex.GetType().FullName}: {ex.Message} at {top}");
        }
        catch
        {
        }
        finally
        {
            _inHandler = false;
        }
    }

    private static void HarnessError(string where, Exception ex)
    {
        Interlocked.Increment(ref _unhandled);
        Log("HARNESS-ERROR", where + " failed: " + ex);
    }

    private static void StartHangWatch(Action beforeExit)
    {
        new Thread(() =>
        {
            while (true)
            {
                Thread.Sleep(2000);
                if (Environment.TickCount64 - Interlocked.Read(ref _lastProgress) > HangMs)
                {
                    Log("HANG", $"no step for {HangMs / 1000} s; exiting");
                    try { beforeExit(); } catch { }
                    Environment.Exit(3);
                }
            }
        }) { IsBackground = true, Name = "hang watch" }.Start();
    }

    private sealed class LogWriter(string kind) : TextWriter
    {
        private readonly StringBuilder _line = new();
        public override Encoding Encoding => Encoding.UTF8;
        public override void Write(char value)
        {
            lock (_line)
            {
                if (value == '\n') { Flush(); return; }
                if (value != '\r') _line.Append(value);
            }
        }
        public override void Flush()
        {
            lock (_line)
            {
                if (_line.Length == 0) return;
                Log(kind, _line.ToString());
                _line.Clear();
            }
        }
    }

    private sealed class LogListener : TraceListener
    {
        private readonly StringBuilder _line = new();
        public override void Write(string? message) { lock (_line) _line.Append(message); }
        public override void WriteLine(string? message)
        {
            string text;
            lock (_line)
            {
                text = _line.Append(message).ToString();
                _line.Clear();
            }
            Log("TRACE", text);
        }
    }
}
