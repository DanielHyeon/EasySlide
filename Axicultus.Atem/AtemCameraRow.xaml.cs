using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Axicultus.Atem;

/// <summary>
/// The ATEM camera buttons (a052): made by <see cref="AtemCameraSwitch"/>, which shows the connection's status on it and
/// acts on its buttons; the host only places it, and (a077) hides its status dot while the caption tab, whose ATEM chip
/// says the same, is shown.
/// </summary>
public partial class AtemCameraRow : UserControl
{
    /// <summary>The least room (DIP) left beside cameras that show their names; in less they show only their numbers.</summary>
    internal const double StatusRoom = 40;

    private readonly Button[] _cameras;
    private long _reconnectedAt = long.MinValue / 2;

    internal Func<long> Clock { get; set; } = () => Environment.TickCount64;

    internal long DoubleClickTime { get; set; } = GetDoubleClickTime();

    internal event Action<int>? CameraPressed;
    internal event Action? ReconnectPressed;
    internal event Action? SettingsPressed;

    public AtemCameraRow()
    {
        InitializeComponent();
        _cameras = [Camera1, Camera2, Camera3, Camera4];
        for (int i = 0; i < _cameras.Length; i++) AutomationProperties.SetName(_cameras[i], CameraName(i + 1));
        SizeChanged += (_, e) => { if (e.WidthChanged) ShowCaptions(); };
        Show(null);
    }

    internal Button Camera(int camera) => _cameras[camera - 1];

    // The width that shows the cameras' names, "reconnect"'s room kept (ShowCaptions).
    private double _names;

    // a081: in a column sized to the row (the caption strip's line) it asks for the width that shows the names, "reconnect"'s
    // room kept, shown or not; where it is given a width (its own row) it takes what it is given, as before.
    protected override Size MeasureOverride(Size constraint)
    {
        var size = base.MeasureOverride(constraint);
        return new Size(Math.Max(size.Width, Math.Min(_names, constraint.Width)), size.Height);
    }

    private static string CameraName(int camera) => AtemText.Format(nameof(AtemCameraRow), "Camera", camera);

    // The names when the row holds them and "reconnect" (in this language and type size), else the numbers: "reconnect"
    // counts whether it is shown or not, so the cameras do not move with it.
    // The accessible names and tool tips stay whole.
    private void ShowCaptions()
    {
        for (int i = 0; i < _cameras.Length; i++) _cameras[i].Content = CameraName(i + 1);
        var shown = ReconnectButton.Visibility;
        ReconnectButton.Visibility = Visibility.Visible; // (measured as when shown)
        var any = new Size(double.PositiveInfinity, double.PositiveInfinity);
        double names = Bar.Margin.Left + Bar.Margin.Right + StatusRoom;
        foreach (var part in new FrameworkElement[] { CameraButtons, ReconnectButton, SettingsButton, StatusDot })
        {
            part.Measure(any);
            names += part.DesiredSize.Width;
        }
        ReconnectButton.Visibility = shown;
        // Only ever more: measured here while the cameras' words change, it can come out less for a moment, and a width that
        // followed it would size the row again and again (a081: in the caption strip's line, sized to it).
        if (names > _names + .5)
        {
            _names = names;
            InvalidateMeasure();
        }
        if (ActualWidth > 0 && ActualWidth < names - 1) // (1: a width rounded to the screen's pixels)
            for (int i = 0; i < _cameras.Length; i++) _cameras[i].Content = (i + 1).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The connection's status; null when ATEM is not used. The camera on program is the one the switcher reports.</summary>
    internal void Show(AtemStatus? status)
    {
        bool connected = status?.State == AtemState.Connected;
        string text = Describe(status);
        bool problem = status is { State: AtemState.Failed or AtemState.NotConnected };
        StatusDot.SetResourceReference(Shape.FillProperty, connected ? "Brush.Status.Success" : problem ? "Brush.Status.Danger" : "Brush.Text.Tertiary");
        StatusDot.ToolTip = problem ? AtemText.Get(nameof(AtemCameraRow), "Problem") + Environment.NewLine + text : text;
        AutomationProperties.SetName(StatusDot, (string)StatusDot.ToolTip);
        for (int i = 0; i < _cameras.Length; i++)
        {
            var camera = _cameras[i];
            bool onProgram = connected && status!.ProgramInput == i + 1;
            camera.IsEnabled = connected;
            camera.Tag = onProgram;
            camera.ToolTip = connected ? CameraName(i + 1) : CameraName(i + 1) + Environment.NewLine + text;
            AutomationProperties.SetItemStatus(camera, onProgram ? AtemText.Get(nameof(AtemCameraRow), "OnProgram") : "");
        }
        // Trying again can help with every failure but an address the operator has to correct.
        ReconnectButton.Visibility = status is { State: AtemState.Failed, Failure: not AtemFailure.InvalidAddress } ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// The status dot at the row's end (a077): shown on the live tab, hidden while the caption tab (its ATEM chip) is.
    /// </summary>
    public bool StatusDotShown
    {
        get => StatusDot.Visibility == Visibility.Visible;
        set => StatusDot.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>What the status says (the dot's tool tip, the settings window and the caption tab's ATEM chip).</summary>
    public static string Describe(AtemStatus? status) => status switch
    {
        null => AtemText.Get(nameof(AtemCameraRow), "NotUsed"),
        { State: AtemState.Connected } => AtemText.Get(nameof(AtemCameraRow), "Connected"),
        { State: AtemState.Connecting } => AtemText.Get(nameof(AtemCameraRow), "Connecting"),
        { State: AtemState.Failed, Failure: var failure } => AtemText.Get(nameof(AtemCameraRow), $"Failure{(failure == AtemFailure.None ? AtemFailure.Unexpected : failure)}"),
        _ => AtemText.Get(nameof(AtemCameraRow), "NotConnected"),
    };

    private void Camera_Click(object sender, RoutedEventArgs e)
    {
        // (the second click of a double-click on "reconnect", which a quick answer may have turned the cameras on for)
        if (Clock() - _reconnectedAt < DoubleClickTime) return;
        CameraPressed?.Invoke(Array.IndexOf(_cameras, sender) + 1);
    }

    private void Reconnect_Click(object sender, RoutedEventArgs e)
    {
        _reconnectedAt = Clock();
        ReconnectPressed?.Invoke();
    }

    private void Settings_Click(object sender, RoutedEventArgs e) => SettingsPressed?.Invoke();

    [DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();
}
