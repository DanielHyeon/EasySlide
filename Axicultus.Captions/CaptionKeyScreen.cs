using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Axicultus.Wpf.Captions;

/// <summary>An area the host app shows an output on, in device pixels: the congregation output, or another one (stage, lyrics monitor).</summary>
public sealed record CaptionOutputArea(Rect Area, bool Congregation = true);

/// <summary>
/// The caption's third destination (a053): a window over the whole of the monitor chosen in the caption settings, in the key
/// colour, with only the caption on air on it, for an ATEM keyer fed from that monitor. It shows while the destination is on
/// and its monitor is there, the main window does not lie on it and none of the app's outputs is on it; else it is closed
/// and <see cref="Problem"/> says why (it never moves to another monitor). Made by the host app with the session on its UI
/// thread, which also ends it with the captions. The host tells it: <see cref="Update"/> when its main window moved,
/// <see cref="OutputChanged"/> when its outputs may have changed, <see cref="DisplaysRead"/> when it has read the displays
/// again after a change of the display settings (on such a change the window closes at once and stays closed until then).
/// Nothing it does throws at the host: a failure is logged and told, and after one the window is not made again until
/// something it depends on changed.
/// </summary>
public sealed class CaptionKeyScreen : IDisposable
{
    // A maximized window's frame reaches about 8-11 px into the neighbouring monitor: that much is not "on" it.
    private const double MainWindowOverhang = 16;
    private readonly CaptionSession _session;
    private readonly Func<Rect?> _mainWindow;
    private readonly Func<IReadOnlyList<CaptionOutputArea>> _outputAreas;
    private readonly Action<string, Exception>? _failed;
    private readonly Action<string>? _noted;
    private readonly Func<IReadOnlyList<CaptionScreen>> _screens;
    private readonly IDisposable _displays;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Dictionary<string, string> _logged = []; // per action: the failure last logged while it repeats
    private readonly Dictionary<string, string> _noteWritten = []; // per kind (the decision, the settings list): the line last written
    private (string Inputs, string Problem)? _failure; // showing last failed with these inputs, told with this reason
    private bool _waitingForDisplays, _lookQueued, _disposed;

    /// <param name="mainWindow">The main window's rectangle in device pixels (minimized: where it comes back to); null before it exists.</param>
    /// <param name="outputAreas">The app's output areas in device pixels (those it shows on or is set to show on).</param>
    /// <param name="failed">Told of a failure (the host's error log).</param>
    /// <param name="noted">Told a line when the decision or what it is made from changed (the host's log; a064), never per poll.</param>
    public CaptionKeyScreen(CaptionSession session, Func<Rect?> mainWindow, Func<IReadOnlyList<CaptionOutputArea>> outputAreas, Action<string, Exception>? failed = null,
        Action<string>? noted = null)
        : this(session, mainWindow, outputAreas, failed, CaptionWindowPlacement.Screens, noted: noted) { }

    /// <param name="watchDisplays">Starts watching the display settings with the handler; disposing the result stops it.</param>
    internal CaptionKeyScreen(CaptionSession session, Func<Rect?> mainWindow, Func<IReadOnlyList<CaptionOutputArea>> outputAreas, Action<string, Exception>? failed,
        Func<IReadOnlyList<CaptionScreen>> screens, Func<EventHandler, IDisposable>? watchDisplays = null, Action<string>? noted = null)
    {
        (_session, _mainWindow, _outputAreas, _failed, _screens, _noted) = (session, mainWindow, outputAreas, failed, screens, noted);
        session.PropertyChanged += StyleChanged;
        _displays = (watchDisplays ?? WatchDisplays)(DisplaysChanged);
        Update();
    }

    private static IDisposable WatchDisplays(EventHandler handler)
    {
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += handler;
        return new Undo(() => Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= handler);
    }

    private sealed class Undo(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>Why the key screen is on but not shown, in words for the caption tab; empty when it is shown or off.</summary>
    public string Problem { get; private set; } = "";

    /// <summary><see cref="Problem"/> changed. Raised on the UI thread.</summary>
    public event EventHandler? Changed;

    /// <summary>Whether the window is up: the captions go to the keyer, so the app is on air (a089 on-air mark).</summary>
    public bool Shown => Window != null;

    /// <summary><see cref="Shown"/> changed. Raised on the UI thread.</summary>
    public event EventHandler? ShownChanged;

    /// <summary>The window while it is shown (a test and the harness look at it).</summary>
    internal CaptionKeyWindow? Window
    {
        get => _window;
        private set
        {
            bool was = _window != null;
            _window = value;
            if (was == (value != null)) return;
            try { ShownChanged?.Invoke(this, EventArgs.Empty); }
            catch (Exception error) { Log("tell the key screen is shown", error); }
        }
    }

    private CaptionKeyWindow? _window;

    /// <summary>How many windows were made (a test counts the tries).</summary>
    internal int WindowsMade { get; private set; }

    /// <summary>Puts a window at a rectangle in device pixels (a test gives one that fails).</summary>
    internal Action<nint, Rect> Placer { get; set; } = (handle, bounds) => Axicultus.Interop.DesktopPixels.Place(handle, bounds.Left, bounds.Top, bounds.Width, bounds.Height);

    /// <summary>
    /// The monitors now, each with why the key screen may not go on it (null: it may), for the settings window's list. Written
    /// to the log when it changed: an operator who cannot pick the monitor leaves no decision to log.
    /// </summary>
    internal IReadOnlyList<(CaptionScreen Screen, string? Refusal)> Listed()
    {
        var screens = _screens();
        var main = _mainWindow();
        var outputs = _outputAreas();
        var listed = screens.Select(screen => (Screen: screen, Refusal: Refusal(screen, screens, main, outputs))).ToList();
        string Seen(string mainArea) => $"key screen list: {string.Join(", ", listed.Select(item => $"{Monitor(item.Screen)} {item.Refusal ?? "free"}"))}; "
            + $"{Chosen(_session.Style)}; main window {mainArea}on {MainOn(screens, main)}; outputs {Outputs(outputs)}";
        Note("list", Seen(""), Seen(Area(main) + " "));
        return listed;
    }

    /// <summary>Why the key screen may not go on the screen (the CaptionConsole text key), or null when it may.</summary>
    internal string? Refusal(CaptionScreen screen, IReadOnlyList<CaptionScreen> screens) => Refusal(screen, screens, _mainWindow(), _outputAreas());

    /// <summary>
    /// The rule: not a monitor the main window lies on (beyond a maximized window's overhang; a main window off every monitor
    /// lies on the nearest one), nor one any output area is on (the congregation's, else another of the app's).
    /// </summary>
    internal static string? Refusal(CaptionScreen screen, IReadOnlyList<CaptionScreen> screens, Rect? main, IReadOnlyList<CaptionOutputArea> outputs)
    {
        if (main is { IsEmpty: false } window && OnMainWindow(screen, screens, window)) return "KeyOnMainWindow";
        var on = outputs.Where(output => Overlaps(output.Area, screen.Bounds)).ToList();
        return on.Count == 0 ? null : on.Any(output => output.Congregation) ? "KeyOnOutput" : "KeyOnOtherOutput";
    }

    private static bool OnMainWindow(CaptionScreen screen, IReadOnlyList<CaptionScreen> screens, Rect window)
    {
        var inner = window;
        inner.Inflate(-MainWindowOverhang, -MainWindowOverhang);
        if (!inner.IsEmpty && screens.Any(any => Overlaps(inner, any.Bounds))) return Overlaps(inner, screen.Bounds);
        // (off every monitor, or too small to tell: the monitor nearest its centre, as the settings window is placed)
        return screens.Count > 0 && CaptionWindowPlacement.At(new Point(window.Left + window.Width / 2, window.Top + window.Height / 2), screens) == screen;
    }

    private static bool Overlaps(Rect a, Rect b) => Rect.Intersect(a, b) is { IsEmpty: false, Width: > 0, Height: > 0 };

    /// <summary>The monitor as the tab names it: n of \\.\DISPLAYn, else its whole name.</summary>
    internal static string Label(string name)
    {
        const string prefix = @"\\.\DISPLAY";
        return name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && name.Length > prefix.Length ? name[prefix.Length..] : name;
    }

    /// <summary>The app's outputs may be changing: judged now, and again once the change has settled (after the work now queued).</summary>
    public void OutputChanged()
    {
        Update();
        LookAgain();
    }

    /// <summary>The app has read the displays again after a change of the display settings: the window may show again.</summary>
    public void DisplaysRead()
    {
        _waitingForDisplays = false;
        Update();
    }

    /// <summary>Shows, puts back, moves or closes the window as the choices, the monitors, the main window and the outputs are now.</summary>
    public void Update()
    {
        if (_disposed) return;
        string problem;
        try { problem = Judge(); }
        catch (Exception error) // (reading the monitors, the main window or the outputs failed)
        {
            Close();
            problem = CaptionText.Format("CaptionConsole", "KeyFailed", error.Message);
            Log("show the key screen", error);
            string line = $"key screen: failed: {problem}; {Chosen(_session.Style)}";
            Note("decision", line, line);
        }
        if (problem == Problem) return;
        Problem = problem;
        try
        {
            Changed?.Invoke(this, EventArgs.Empty);
            Forget("tell the key screen's reason");
        }
        catch (Exception error) { Log("tell the key screen's reason", error); }
    }

    // The window as things are now; the reason it is not shown (empty: shown or off). Off, waiting for the displays or
    // refused ends a failure: the next show is a new try. A failure with the same inputs as now is not tried again and keeps
    // its own reason.
    private string Judge()
    {
        var style = _session.Style;
        // (the ATEM destination done by the media pool, a068: no key screen)
        if (style is not { Key: true, KeyMonitor: { } name, KeyMethod: CaptionStyle.ScreenMethod } || _waitingForDisplays)
        {
            Close();
            Succeeded();
            string line = $"key screen: {(style is { Key: true, KeyMonitor: not null, KeyMethod: CaptionStyle.ScreenMethod } ? "waiting for the displays to be read" : "off")}; {Chosen(style)}";
            Note("decision", line, line);
            return "";
        }
        var screens = _screens();
        var main = _mainWindow();
        var outputs = _outputAreas();
        string mainOn = MainOn(screens, main);
        // (the main window's rectangle is in the line, but only the monitors it is on make a new one: a drag is many moves)
        string Seen(string mainArea) => $"{Chosen(style)}; monitors {string.Join(", ", screens.Select(Monitor))}; main window {mainArea}on {mainOn}; outputs {Outputs(outputs)}";
        void Decided(string decision) => Note("decision", $"key screen: {decision}; {Seen("")}", $"key screen: {decision}; {Seen(Area(main) + " ")}");
        var target = screens.FirstOrDefault(screen => string.Equals(screen.Name, name, StringComparison.OrdinalIgnoreCase));
        string? refusal = target == null ? "KeyMissing" : Refusal(target, screens, main, outputs);
        if (refusal != null)
        {
            Close();
            Succeeded();
            Decided($"refused {refusal}");
            return CaptionText.Format("CaptionConsole", refusal, Label(name));
        }
        // What showing depends on: after a failure it is not tried again until one of these changed.
        string inputs = string.Join("|", style.Key, name, style.KeyColor,
            string.Join(";", screens.Select(screen => $"{screen.Name}={screen.Bounds}")),
            mainOn,
            string.Join(";", outputs.Select(output => $"{output.Area}:{output.Congregation}")));
        if (_failure is { } failed && failed.Inputs == inputs)
        {
            Decided($"failed: {failed.Problem}");
            return failed.Problem;
        }
        try
        {
            if (Window is { } made && !made.Alive) Close(); // (destroyed from outside: a new one)
            if (Window == null)
            {
                WindowsMade++;
                Window = new CaptionKeyWindow(_session);
                Window.Moved += LookAgain;
            }
            Window.Show(target!.Bounds, style.KeyColor, Placer, name);
            Succeeded();
            Decided("shown");
            return "";
        }
        catch (Exception error)
        {
            Close();
            string problem = error is NotInPlaceException notInPlace
                ? CaptionText.Format("CaptionConsole", "KeyNotInPlace", Label(notInPlace.Monitor))
                : CaptionText.Format("CaptionConsole", "KeyFailed", error.Message);
            _failure = (inputs, problem);
            Log("show the key screen", error);
            Decided($"failed: {problem}");
            return problem;
        }
    }

    private void Succeeded()
    {
        _failure = null;
        Forget("show the key screen");
    }

    // Once after the work now queued (one look for many calls).
    private void LookAgain()
    {
        if (_lookQueued || _disposed) return;
        _lookQueued = true;
        _dispatcher.BeginInvoke(() =>
        {
            _lookQueued = false;
            Update();
        });
    }

    private void Close()
    {
        var window = Window;
        if (window == null) return;
        Window = null;
        window.Moved -= LookAgain;
        try { window.Close(); }
        catch (Exception error) { Log("close the key screen", error); }
    }

    // A failure is written once while it repeats (per action), and again after that action worked.
    private void Log(string action, Exception error)
    {
        string failure = $"{error.GetType().FullName}|{error.Message}";
        if (_logged.TryGetValue(action, out var written) && written == failure) return;
        _logged[action] = failure;
        try { _failed?.Invoke(action, error); }
        catch { } // (a log that cannot be written is no reason to stop)
    }

    private void Forget(string action) => _logged.Remove(action);

    // One line per kind while what it says stays the same (the key: the line without what may move by the pixel): a poll that
    // finds all as it was writes nothing.
    private void Note(string kind, string key, string line)
    {
        if (_noteWritten.TryGetValue(kind, out var written) && written == key) return;
        _noteWritten[kind] = key;
        try { _noted?.Invoke(line); }
        catch { } // (a log that cannot be written is no reason to stop)
    }

    private static string MainOn(IReadOnlyList<CaptionScreen> screens, Rect? main) =>
        main is { IsEmpty: false } window && screens.Where(screen => OnMainWindow(screen, screens, window)).Select(screen => screen.Name).ToList() is { Count: > 0 } on
            ? string.Join(", ", on) : "none";

    private static string Chosen(CaptionStyle style) => $"chosen {style.KeyMonitor ?? "none"} {(style.Key ? "on" : "off")} {style.KeyColor}{(style.KeyMethod == CaptionStyle.PoolMethod ? " (media pool)" : "")}";

    private static string Area(Rect? area) => area is { IsEmpty: false } at ? FormattableString.Invariant($"{at.X},{at.Y},{at.Width},{at.Height}") : "none";

    private static string Monitor(CaptionScreen screen) => $"{screen.Name} {Area(screen.Bounds)}{(screen.Primary ? " primary" : "")}";

    private static string Outputs(IReadOnlyList<CaptionOutputArea> outputs) =>
        outputs.Count == 0 ? "none" : string.Join(", ", outputs.Select(output => $"{Area(output.Area)} {(output.Congregation ? "congregation" : "other")}"));

    private void StyleChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CaptionSession.Style)) Update();
    }

    // The display settings changed: closed at once (the app's outputs are not known yet), judged again on DisplaysRead.
    private void DisplaysChanged(object? sender, EventArgs e)
    {
        void Hold()
        {
            if (_disposed) return;
            _waitingForDisplays = true;
            Update();
        }
        try
        {
            if (_dispatcher.CheckAccess()) Hold();
            else _dispatcher.BeginInvoke(Hold);
        }
        catch (Exception error) { Log("follow the display settings", error); }
    }

    /// <summary>The captions end: the window closes and nothing brings it back.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _displays.Dispose(); }
        catch (Exception error) { Log("stop following the display settings", error); }
        _session.PropertyChanged -= StyleChanged;
        Close();
    }
}

/// <summary>The key screen's window could not be kept over its monitor.</summary>
internal sealed class NotInPlaceException(string monitor, Rect wanted, Rect actual)
    : InvalidOperationException($"The key screen's window is at {actual}, not over monitor {monitor} at {wanted}.")
{
    internal string Monitor { get; } = monitor;
}

/// <summary>
/// The key screen's window: a borderless, topmost HwndSource in device pixels holding the caption library's CameraCaptionView
/// on the key colour (as Axicultuss's camera caption window, but opaque and over a whole monitor). Never active: no
/// activation, no keyboard, the mouse goes through it (layered and transparent to the mouse), not in the taskbar or Alt+Tab.
/// The caption's box is drawn opaque here (a half-clear one would mix with the key colour). <see cref="Moved"/> tells when
/// anything moved or resized it (a DPI change's suggested rectangle, Windows after a display drop-out).
/// </summary>
internal sealed class CaptionKeyWindow
{
    private const int Popup = unchecked((int)0x80000000), ExNoActivate = 0x08000000, ExTransparent = 0x20, ExToolWindow = 0x80, ExTopmost = 0x08;
    private const int WindowPosChanged = 0x0047, DpiChanged = 0x02E0;
    private const uint NoSize = 0x1, NoMove = 0x2, NoActivate = 0x10, ShowWindow = 0x40;
    private readonly HwndSource _source;

    internal CaptionKeyWindow(CaptionSession session)
    {
        View.DataContext = session;
        View.LowerThirdArea.SetBinding(Border.BackgroundProperty, new Binding(nameof(CaptionSession.CaptionBackground)) { Converter = Opaque.Brush });
        View.ScoreArea.SetBinding(Border.BackgroundProperty, new Binding(nameof(CaptionSession.ScoreBackground)) { Converter = Opaque.Brush });
        Root = new Grid { IsHitTestVisible = false, Focusable = false, Children = { View } };
        Root.SizeChanged += (_, e) => View.Fit(e.NewSize); // (as on the output screen: the area in WPF units)
        // shortcut: per-pixel opacity is what lets the mouse through; a new layered window may show nothing for its first
        // frame (the desktop under it, key-coloured by the checklist of design 3). Cloak it until drawn if that is seen on air.
        _source = new HwndSource(new HwndSourceParameters("Caption key screen")
        {
            WindowStyle = Popup,
            ExtendedWindowStyle = ExNoActivate | ExTransparent | ExToolWindow | ExTopmost,
            UsesPerPixelOpacity = true,
            Width = 1,
            Height = 1,
        });
        _source.RootVisual = Root;
        _source.AddHook(Watch);
        _source.Disposed += (_, _) => Moved?.Invoke(); // (destroyed from outside too: look again)
    }

    /// <summary>Its window still exists (anything may destroy it: a posted WM_CLOSE, a window tool).</summary>
    internal bool Alive => !_source.IsDisposed && Windows.Win32.PInvoke.IsWindow((Windows.Win32.Foundation.HWND)_source.Handle);

    internal Grid Root { get; }

    internal CameraCaptionView View { get; } = new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, IsHitTestVisible = false,
    };

    internal nint Handle => _source.IsDisposed ? 0 : _source.Handle;

    /// <summary>The window was moved or resized, or its DPI changed (raised from its window procedure: look later, not here).</summary>
    internal event Action? Moved;

    private nint Watch(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message is WindowPosChanged or DpiChanged) Moved?.Invoke();
        return 0;
    }

    /// <summary>
    /// Over the bounds (device pixels) in the colour, topmost, shown without being activated. Put back where it really is not;
    /// <see cref="NotInPlaceException"/> when it cannot be.
    /// </summary>
    internal void Show(Rect bounds, string color, Action<nint, Rect> place, string monitor)
    {
        var key = (Color)ColorConverter.ConvertFromString(color);
        if (Root.Background is not SolidColorBrush { Color: var now } || now != key)
        {
            var brush = new SolidColorBrush(key);
            brush.Freeze();
            Root.Background = brush;
            _source.CompositionTarget.BackgroundColor = key;
        }
        nint handle = Handle;
        if (CaptionWindowPlacement.Bounds(handle) != bounds)
        {
            place(handle, bounds);
            if (CaptionWindowPlacement.Bounds(handle) is var actual && actual != bounds)
                throw new NotInPlaceException(monitor, bounds, actual ?? Rect.Empty);
        }
        if (!Windows.Win32.PInvoke.IsWindowVisible((Windows.Win32.Foundation.HWND)handle))
            Axicultus.Interop.DesktopWindows.SetWindowPos(handle, -1, 0, 0, 0, 0, NoMove | NoSize | NoActivate | ShowWindow); // (-1: topmost)
    }

    /// <summary>Destroyed; its caption lets go of the session first (no fitting for a dead view until it is collected).</summary>
    internal void Close()
    {
        View.DataContext = null;
        BindingOperations.ClearBinding(View.LowerThirdArea, Border.BackgroundProperty);
        BindingOperations.ClearBinding(View.ScoreArea, Border.BackgroundProperty);
        _source.Dispose();
    }

    // The box's brush at full opacity; a clear one (no box) stays clear.
    private sealed class Opaque : IValueConverter
    {
        internal static readonly Opaque Brush = new();

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            if (value is not SolidColorBrush { Color: var color } || color.A is 0 or 255) return value;
            var opaque = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
            opaque.Freeze();
            return opaque;
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
