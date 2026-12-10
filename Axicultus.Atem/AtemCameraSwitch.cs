using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Axicultus.Atem;

/// <summary>
/// The ATEM camera buttons of one app (a052): owns the connection made from the folder's <c>atem.json</c>, the camera row
/// that shows it and the settings window. Made and used on the UI thread; nothing it does throws to the host (every
/// failure is logged and shown on the row).
/// </summary>
public sealed class AtemCameraSwitch : IDisposable
{
    private readonly string _folder;
    private readonly Action<string, bool> _log;
    private readonly Action<FrameworkElement>? _prepare;
    private readonly Func<AtemSettings, IAtemConnection?> _connect;
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private AtemSettings _settings = new();
    private AtemStatus? _logged;
    private AtemSettingsWindow? _window;
    private bool _disposed;

    /// <param name="folder">The app's settings folder (atem.json).</param>
    /// <param name="log">Writes a line to the app's log, and whether it is a failure (an exception, a failed state, a lost cut, a setting not saved): the state's other changes and a saved setting are notes.</param>
    /// <param name="prepare">Done to the row and to each settings window before it is shown: the host's look, and in a WinForms app the settings window's keyboard.</param>
    public AtemCameraSwitch(string folder, Action<string, bool> log, Action<FrameworkElement>? prepare = null)
        : this(folder, log, prepare, settings => settings.CreateConnection()) { }

    internal AtemCameraSwitch(string folder, Action<string, bool> log, Action<FrameworkElement>? prepare, Func<AtemSettings, IAtemConnection?> connect)
    {
        (_folder, _log, _prepare, _connect) = (folder, log, prepare, connect);
        Stills = new AtemStillOutput(log);
        Row = new AtemCameraRow();
        Row.CameraPressed += camera => _ = Cut(camera);
        Row.ReconnectPressed += Reconnect;
        Row.SettingsPressed += () => Guard("open the settings", OpenSettings);
        Guard("prepare the row", () => _prepare?.Invoke(Row));
        Guard("read the settings", () => _settings = AtemSettings.Read(folder));
        Connect();
    }

    /// <summary>The camera row, for the host to place.</summary>
    public AtemCameraRow Row { get; }

    /// <summary>The captions' media pool destination (a068), on this switch's connection whichever it is.</summary>
    public AtemStillOutput Stills { get; }

    /// <summary>The settings window while it is open.</summary>
    public Window? SettingsWindow => _window;

    internal IAtemConnection? Connection { get; private set; }

    /// <summary>The connection's status as last shown (null: ATEM not used, or no connection could be made).</summary>
    public AtemStatus? Status { get; private set; }

    /// <summary>The status changed (a077: the caption tab's ATEM chip). Raised on the UI thread.</summary>
    public event Action? StatusChanged;

    /// <summary>
    /// Raised when the settings window is made, before it is shown (a077: the captions add their "ATEM captions" section).
    /// </summary>
    public event Action<AtemSettingsWindow>? SettingsOpening;

    /// <summary>Tries the connection again ("reconnect" on the row, the caption tab's ATEM chip).</summary>
    public void Reconnect() => Guard("reconnect", () =>
    {
        if (Connection is { } connection) connection.Reconnect();
        else if (!_disposed) Connect(); // (none could be made: try again)
    });

    /// <summary>How the settings window is shown (the tests show it without taking the activation).</summary>
    internal Action<Window> ShowSettings { get; set; } = window =>
    {
        window.Show();
        window.Activate();
    };

    // A connection from the settings, subscribed before it starts; none when ATEM is not used.
    private void Connect()
    {
        try
        {
            Connection = _connect(_settings);
            if (Connection != null) Connection.StatusChanged += Changed;
            Show(Connection?.Status);
            // (a network ATEM's media pool through an SDK connection to the same address, made when the destination is on)
            var settings = _settings;
            Guard("follow the connection with the media pool", () => Stills.Use(Connection,
                settings.Mode == AtemMode.Network ? () => new UsbAtemConnection(settings.Address) : null));
            Connection?.Start();
        }
        catch (Exception e)
        {
            // (not the old connection's state: no connection, and why in the log)
            _logged = null;
            Guard("show the status", () => Show(new AtemStatus(AtemState.Failed, AtemFailure.Unexpected, 0, $"start the connection ({_settings.Mode}): {e}")));
        }
    }

    // On the connection's pool thread: shown on the UI thread, if it is still this switch's connection.
    private void Changed(object? sender, AtemStatus status)
    {
        try
        {
            _dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(sender, Connection)) Guard("show the status", () => Show(status)); // (not after a disposal or another connection)
            });
        }
        catch (Exception e) { _log($"show the status: {e}", true); }
    }

    private void Show(AtemStatus? status)
    {
        if (status is { } now && (now.State, now.Failure) != (_logged?.State, _logged?.Failure))
            _log($"{now.State} {now.Failure} {now.Detail}".TrimEnd(), now.State == AtemState.Failed);
        _logged = status;
        Status = status;
        Row.Show(status);
        _window?.ShowStatus(status);
        if (StatusChanged is { } changed) Guard("tell the status", changed);
    }

    private async Task Cut(int camera)
    {
        try
        {
            if (Connection is { } connection && !await connection.SetProgramInputAsync(camera)) _log($"camera {camera}: the switcher did not take the cut", true);
        }
        catch (Exception e) { _log($"cut to camera {camera}: {e}", true); }
    }

    /// <summary>Opens the settings window (the row's ⚙, the caption tab's chip and tips), or brings the open one forward.</summary>
    public void OpenSettings()
    {
        if (_disposed) return;
        if (_window is { } open)
        {
            open.Activate();
            return;
        }
        var window = new AtemSettingsWindow(_settings, Save);
        Guard("add the settings window's sections", () => SettingsOpening?.Invoke(window));
        Guard("prepare the settings window", () => _prepare?.Invoke(window));
        if (Window.GetWindow(Row) is { } main) window.Owner = main;
        else if (PresentationSource.FromVisual(Row) is HwndSource source) new WindowInteropHelper(window).Owner = GetAncestor(source.Handle, RootWindow); // (an ElementHost's form)
        window.Closed += (_, _) => { if (_window == window) _window = null; };
        _window = window;
        window.ShowStatus(Connection?.Status);
        try { ShowSettings(window); }
        catch
        {
            _window = null; // (never shown, it would never be let go by Closed: the next click makes another)
            throw;
        }
    }

    // The settings window's OK: kept, then the old connection ends and one from the new settings starts.
    private bool Save(AtemSettings settings)
    {
        if (!settings.Write(_folder))
        {
            _log($"could not save {AtemSettings.FileName} in {_folder}", true);
            return false;
        }
        _log($"settings saved: {settings.Mode} {settings.Address}".TrimEnd(), false);
        _settings = settings;
        Disconnect();
        Connect();
        return true;
    }

    private void Disconnect()
    {
        if (Connection is not { } old) return;
        Guard("put the media pool's keyer back", () => Stills.Use(null)); // (on the old connection, before it goes)
        Connection = null;
        _logged = null;
        old.StatusChanged -= Changed;
        Guard("close the connection", old.Dispose);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Guard("end the media pool", Stills.Dispose);
        Disconnect();
        Guard("close the settings window", () => _window?.Close());
        _window = null;
    }

    private void Guard(string action, Action step)
    {
        try { step(); }
        catch (Exception e) { _log($"{action}: {e}", true); }
    }

    private const uint RootWindow = 2; // GA_ROOT

    [DllImport("user32.dll")]
    private static extern nint GetAncestor(nint window, uint flags);
}
