#nullable enable
using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.SQLite;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Media;

namespace Axicultus.Captions;

/// <summary>
/// The main form as the caption tab's host (a047 design 2.1-2.3, 2b, 2c, 2e). Nothing in the app tells a change, so a
/// UI-thread timer reads its output state every 200 ms and tells only what changed; the values the tab reads, the live
/// output too, are read at the call. Each read and each listener fails on its own: written to the log, never to the main form.
/// </summary>
internal sealed class WinFormsCaptionHost : ICaptionHost, IDisposable
{
    private const string ReadingState = "read the output for the captions", ReadingPages = "read the output's pages for the captions",
        ReadingPlan = "read the worship list name", ReadingPick = "read the picked row",
        CheckingStep = "check a step of the output column", CheckingSend = "check whether the picked row can be sent",
        CheckingPage = "check a page of the output column";

    private readonly ICaptionCommands _commands;
    private readonly Func<CaptionAppState> _app;
    private readonly int _uiThread = Environment.CurrentManagedThreadId;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 200 };
    private readonly LiveSource _live;
    private readonly Dictionary<(string Action, object? Source), string> _failures = []; // per action and source (a listener): the failure last written while it repeats
    private CaptionOutputState _state = CaptionOutputState.Unreadable(null); // the last read (the values read at a call keep it up to date)
    private CaptionOutputState _told;  // what Changed last told
    private CaptionLiveSnapshot _liveKept, _liveTold;
    private string _plan;
    private CaptionRow? _pickedRow;
    private (CaptionRow Row, CaptionItem View)? _picked; // one view per picked row, as Picked promises
    private Task _sending = Task.CompletedTask;
    private bool _polling, _pagesFailed;
    private readonly Action<Exception> _pageFailure;

    /// <summary>Made on the main form's UI thread; app reads its state (a test gives its own).</summary>
    internal WinFormsCaptionHost(ICaptionCommands commands, Func<CaptionAppState>? app = null)
    {
        _commands = commands;
        _app = app ?? CaptionAppState.Now;
        _live = new(this);
        _pageFailure = error => { _pagesFailed = true; Fail(ReadingPages, error); };
        StorageFolder = CaptionStorage.Folder(); // (once, as RegUtil.Profile resolves its file once)
        _told = Now;
        _liveKept = _liveTold = _told.Live;
        _plan = Guard(ReadingPlan, () => _commands.PlanName ?? "", "");
        _pickedRow = Guard(ReadingPick, () => _commands.PickedRow, null);
        _timer.Tick += (_, _) => Poll();
        _timer.Start();
    }

    /// <summary>The folder of the caption files (caption-style.json, obs.json, the recovery): the settings file's (design 2.9).</summary>
    internal string StorageFolder { get; }

    public ICaptionLiveSource Live => _live;

    public event EventHandler<CaptionHostChange>? Changed;

    /// <summary>After each poll, changed or not (the camera caption window follows the show window from it, design 2h.1).</summary>
    internal event Action? Polled;

    /// <summary>The timer's work: reads the state, then tells what changed since it last told (a test calls it).</summary>
    internal void Poll()
    {
        if (_polling) return; // (a listener that pumps messages)
        _polling = true;
        try
        {
            var state = Now;
            var live = LiveOf(state);
            string plan = Guard(ReadingPlan, () => _commands.PlanName ?? "", _plan);
            var picked = Guard(ReadingPick, () => _commands.PickedRow, _pickedRow);
            var told = _told;
            bool output = !Equals(state.Item, told.Item) || state.Text != told.Text;
            bool pages = !state.Pages.SequenceEqual(told.Pages);
            bool planChanged = plan != _plan, pickChanged = !SameRow(picked, _pickedRow), liveChanged = live != _liveTold;
            (_told, _plan, _pickedRow, _liveTold) = (state, plan, picked, live); // (told before the listeners run: one failing is not told again)
            if (planChanged) Raise(CaptionHostChange.Plan);
            if (liveChanged) _live.Raise(live);
            if (output) Raise(CaptionHostChange.Output);
            if (pages) Raise(CaptionHostChange.OutputPages);
            if (pickChanged) Raise(CaptionHostChange.Picked);
        }
        catch (Exception error) { Fail("follow the output for the captions", error); }
        finally
        {
            _polling = false;
            // (a failed poll too: the camera caption still decides to hide, design 2i.3)
            const string following = "follow the show for the camera caption";
            try
            {
                Polled?.Invoke();
                Succeed(following);
            }
            catch (Exception error) { Fail(following, error); }
        }
    }

    // Each listener on its own: one failing does not keep the change from the others.
    private void Raise(CaptionHostChange change)
    {
        if (Changed is not { } changed) return;
        string action = $"tell the caption tab {change}";
        foreach (var listener in changed.GetInvocationList().Cast<EventHandler<CaptionHostChange>>())
        {
            try
            {
                listener(this, change);
                Succeed(action, listener);
            }
            catch (Exception error) { Fail(action, error, listener); }
        }
    }

    // The state now: read on the UI thread (the lyric rows are the app's controls), else the last read.
    private CaptionOutputState Now
    {
        get
        {
            if (Environment.CurrentManagedThreadId != _uiThread) return _state;
            CaptionAppState app;
            try { app = _app(); }
            catch (Exception error)
            {
                Fail(ReadingState, error);
                return _state = CaptionOutputState.Unreadable(_state);
            }
            Succeed(ReadingState);
            _pagesFailed = false;
            _state = CaptionOutputState.Read(app, _state, _pageFailure);
            if (!_pagesFailed) Succeed(ReadingPages);
            return _state;
        }
    }

    // The live output of state: one object while it is the same.
    private CaptionLiveSnapshot LiveOf(CaptionOutputState state) => state.Live == _liveKept ? _liveKept : _liveKept = state.Live;

    private T Guard<T>(string action, Func<T> read, T fallback)
    {
        try
        {
            var value = read();
            Succeed(action);
            return value;
        }
        catch (Exception error)
        {
            Fail(action, error);
            return fallback;
        }
    }

    // A failure seen on every tick is written once for its action and source, until that one succeeds again.
    private void Fail(string action, Exception error, object? source = null)
    {
        string failure = $"{error.GetType().FullName}|{error.Message}";
        if (_failures.TryGetValue((action, source), out var written) && written == failure) return;
        _failures[(action, source)] = failure;
        WriteError(action, error);
    }

    private void Succeed(string action, object? source = null) => _failures.Remove((action, source));

    private static bool SameRow(CaptionRow? a, CaptionRow? b) =>
        a is { } x ? b is { } y && ReferenceEquals(x.Key, y.Key) && x.Id == y.Id : b == null;

    // ---- values ----

    public string PlanName => Guard(ReadingPlan, () => _commands.PlanName ?? "", _plan);

    public CaptionItem? OutputItem => Now.Item;

    public string OutputText => Now.Text;

    public IReadOnlyList<CaptionPage> OutputPages => Now.Pages;

    // No deck panel of its own: the output item's PptSlide is the slide shown, and each turn is told as Output (design 2b).
    public CaptionSlidePanel? OutputPanel => null;

    // No preview panel: a picked deck is read from slide 1, and no small slide picture stands in for a score (design 2.11).
    public CaptionSlidePanel? PreviewPanel => null;

    public bool CanStepOutput(int direction) =>
        Guard(CheckingStep, () => CaptionOutputState.CanStep(_app(), direction, _commands.HasItemBeside), false);

    public Task StepOutputAsync(int direction)
    {
        try
        {
            _commands.StepOutput(direction);
            return Task.CompletedTask;
        }
        catch (Exception error) { return Task.FromException(error); } // (the tab tells and writes it)
    }

    // The main form turns Gf.OutputItem (OutputRichTextBox_ShowSlide sets its CurSlide unchecked, then tells the show
    // window): only a page of that item, and only while the pages shown are its own (not the show window's other item).
    public void GoToOutputPage(int index)
    {
        if (Guard<CaptionAppState?>(CheckingPage, _app, null) is not { } app || !CaptionOutputState.ShowsOutputItem(app)
            || index < 0 || index >= Math.Min(Now.Pages.Count, app.Output.TotalSlides)) return;
        try { _commands.ShowOutputSlide(index + 1); }
        catch (Exception error) { WriteError("go to the output page", error); } // (the tab does not catch here)
    }

    // ---- the picked row ----

    public CaptionItem? Picked
    {
        get
        {
            if (Guard(ReadingPick, () => _commands.PickedRow, null) is not { } row) return null;
            if (_picked is { } kept && SameRow(kept.Row, row)) return kept.View;
            string type = row.Id.Length > 0 ? row.Id[..1] : "";
            var kind = CaptionOutputState.KindOf(type);
            var view = kind == CaptionItemKind.PowerPoint ? new CaptionItem(row.Id, row.Title, kind, row.Id[1..]) : new CaptionItem(row.Id, row.Title, kind);
            _picked = (row, view);
            return view;
        }
    }

    // Not while the show runs (the main form's send changes the audience screen then), while the main form loads or
    // sends an item itself, while the preview holds something else (the tab never loads it), or while any of that cannot
    // be read; nor media (it would start playing).
    public bool CanSendPicked => _sending.IsCompleted
        && !Guard(CheckingSend, () => _app().ShowRunning || _commands.IsLoadingAnItem || !_commands.PickedInPreview, true)
        && Picked is { Kind: not CaptionItemKind.Media };

    public Task PickedSending => _sending;

    public Task SendPickedAsync()
    {
        if (!CanSendPicked) return Task.FromException(new InvalidOperationException("The picked row cannot be sent to the output column now."));
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _sending = sent.Task; // (the main form's load may pump messages: a tab asking meanwhile waits for it)
        try
        {
            _commands.SendPickedToOutput();
            sent.SetResult();
        }
        catch (Exception error) { sent.SetException(error); }
        return sent.Task;
    }

    // ---- what Axicultuss does not give (design 2.11) ----

    public ICaptionSlideRenderer? Renderer => null;

    public Func<string, CancellationToken, Task<CaptionDeck>>? ReadLegacyDeck => null;

    public ICaptionSongSource? SongDatabase { get; } = new CaptionSongDatabase();

    // The live camera (a069): one owner of the webcam, shared with the caption tab's OBS camera choice.
    public CameraOwnership? Camera => CaptureDevices.Ownership;

    public void StopLocalCamera() => Guard("stop the live camera for OBS", () => { _commands.StopLiveCamera(); return 0; }, 0);

    public Action? ToggleOutputCamera => () => Guard("turn the live camera on or off", () => { _commands.ToggleLiveCamera(); return 0; }, 0);

    public ICaptionQueueRecovery? Recovery => null;

    /// <summary>The main form's key screen (FrmMain.StartCaptions makes it with the session).</summary>
    public CaptionKeyScreen? KeyScreen { get; internal set; }

    /// <summary>The main form's ATEM media pool destination (FrmMain.StartCaptions makes it with the session).</summary>
    public CaptionAtemPool? AtemPool { get; internal set; }

    /// <summary>The main form's ATEM camera switch, once made (FrmMain.StartAtem may come after the captions).</summary>
    public Axicultus.Atem.AtemCameraSwitch? Atem
    {
        get;
        internal set
        {
            field = value;
            Raise(CaptionHostChange.Atem);
        }
    }

    public void WriteError(string action, Exception error)
    {
        try { _commands.WriteError(action, error); }
        catch { } // (a log that cannot be written is no reason to stop)
    }

    public void Dispose()
    {
        _timer.Stop();
        _timer.Dispose();
    }

    // The live output, read at the call as the other values are; Changed from the poll, on the UI thread.
    private sealed class LiveSource(WinFormsCaptionHost host) : ICaptionLiveSource
    {
        public CaptionLiveSnapshot Current => host.LiveOf(host.Now);

        public event EventHandler<CaptionLiveSnapshot>? Changed;

        internal void Raise(CaptionLiveSnapshot live)
        {
            if (Changed is not { } changed) return;
            const string action = "tell the caption tab the live output";
            foreach (var listener in changed.GetInvocationList().Cast<EventHandler<CaptionLiveSnapshot>>())
            {
                try
                {
                    listener(this, live);
                    host.Succeed(action, listener);
                }
                catch (Exception error) { host.Fail(action, error, listener); }
            }
        }
    }
}

/// <summary>The song database (a047 design 2.11): the app's own file, read-only, through the app's SQLite access.</summary>
internal sealed class CaptionSongDatabase : ICaptionSongSource
{
    public string DatabasePath => Gf.Paths.MainDbFile ?? "";

    // Off the UI thread; a connection of its own (nothing shared with the app's), read-only, so it never makes or changes the file.
    public Task<IReadOnlyList<CaptionSong>> ReadAsync(string path) => Task.Run<IReadOnlyList<CaptionSong>>(() =>
    {
        // (not DbController.GetDataTable: it writes a failure to the trace and returns null, the tab needs the failure, busy or not)
        using var connection = DbController.OpenReadOnly(path);
        using var command = DbController.CreateCommand(connection, "select TITLE_1, TITLE_2, LYRICS, FOLDERNO from SONG");
        using var reader = command.ExecuteReader();
        var songs = new List<CaptionSong>();
        while (reader.Read())
            songs.Add(new(Text(reader, 0), Text(reader, 1), Text(reader, 2), reader.IsDBNull(3) ? 0 : Convert.ToInt32(reader.GetValue(3))));
        return songs;
    });

    private static string Text(SQLiteDataReader reader, int column) => reader.IsDBNull(column) ? "" : Convert.ToString(reader.GetValue(column)) ?? "";

    public bool IsBusy(Exception error) => error is SQLiteException { ResultCode: SQLiteErrorCode.Busy or SQLiteErrorCode.Locked };
}

/// <summary>Where the caption files live (a047 design 2.9): beside the settings file in use, so an isolated run keeps to its copy.</summary>
internal static class CaptionStorage
{
    /// <summary>The folder of the settings file the app resolved at start (RegUtil.Profile: AXICULTUSS_SETTINGS_FILE, else %APPDATA%\Axicultuss).</summary>
    internal static string Folder() => Folder(Axicultus.Util.RegUtil.Profile);

    internal static string Folder(Axicultus.Util.JsonProfileStore store) => Path.GetDirectoryName(store.FilePath)!;
}
