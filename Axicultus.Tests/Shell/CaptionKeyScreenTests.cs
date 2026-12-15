using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Axicultus.Localization;
using Axicultus.Wpf.Captions;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>
/// a053: the caption's third destination, the key screen: a window over one chosen monitor in the key colour with only the
/// caption on air on it (for an ATEM keyer). The monitors are given (far off every real screen: a window shown on one is
/// never seen, and this PC's own monitors play no part), and so are the main window's place and the output area.
/// </summary>
[Collection("WPF Application")] // loads caption XAML the caption tab tests load too (see WpfApplicationCollection)
public sealed class CaptionKeyScreenTests
{
    private const string Green = "#00FF00", Black = "#000000";
    internal static readonly CaptionScreen Operator = new(new(-30000, -30000, 640, 360), new(-30000, -30000, 640, 330), 1, true, @"\\.\DISPLAY1");
    internal static readonly CaptionScreen Audience = new(new(-29360, -30000, 640, 360), new(-29360, -30000, 640, 360), 1, false, @"\\.\DISPLAY2");
    // (its work area is not its bounds and its scale is not 1: the window covers the bounds, in device pixels)
    internal static readonly CaptionScreen Spare = new(new(-28720, -30000, 480, 270), new(-28720, -30000, 480, 240), 1.5, false, @"\\.\DISPLAY3");
    private static readonly Rect MainWindow = new(-29900, -29900, 400, 200); // on the operator's monitor

    // A session, the monitors, the main window and the output areas, and the key screen made from them; the display
    // settings' change is raised by the test.
    private sealed class Rig : IDisposable
    {
        public readonly FakeCaptionHost.FakeLive Live = new();
        public readonly CaptionSession Session;
        public List<CaptionScreen> Screens = [Operator, Audience, Spare];
        public Rect? Main = MainWindow;
        public List<CaptionOutputArea> Outputs = [new(Audience.Bounds)];
        public Func<IReadOnlyList<CaptionScreen>>? ScreensRead;
        public readonly List<string> Failures = [];
        public readonly List<string> Notes = []; // the decision log's lines (a064)
        public Action<string>? Noted;
        public readonly CaptionKeyScreen Key;
        public int Told, MainRead;
        public EventHandler? DisplaysChanged;
        public bool DisplaysUnwatched;

        public Rig(string? stylePath = null)
        {
            Session = new CaptionSession(Live, null, stylePath);
            Key = new CaptionKeyScreen(Session, () => { MainRead++; return Main; }, () => Outputs, (action, _) => Failures.Add(action),
                () => ScreensRead?.Invoke() ?? Screens, handler =>
                {
                    DisplaysChanged = handler;
                    return new Unwatch(() => DisplaysUnwatched = true);
                }, line =>
                {
                    Notes.Add(line);
                    Noted?.Invoke(line);
                });
            Key.Changed += (_, _) => Told++;
        }

        private sealed class Unwatch(Action undo) : IDisposable
        {
            public void Dispose() => undo();
        }

        public void Choose(string? monitor, bool on = true, string color = Green) =>
            Session.SetStyle(Session.Style with { KeyMonitor = monitor, Key = on, KeyColor = color });

        public void Dispose()
        {
            Key.Dispose();
            Session.Dispose();
        }
    }

    private static Task Idle() => Dispatcher.CurrentDispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle).Task;

    private static Task OnSta(Func<Rig, Task> exercise) => StaHelper.RunOnStaAsync(async () =>
    {
        using var rig = new Rig();
        await exercise(rig);
    });

    private static Rect Pixels(nint handle)
    {
        Assert.True(Axicultus.Interop.DesktopWindows.GetWindowRect(handle, out var bounds));
        return new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
    }

    private static string Label(CaptionScreen screen) => CaptionKeyScreen.Label(screen.Name);

    // ---- the kept choices ----

    // The spec's scenario "an earlier settings file": a caption-style.json from before has no key screen items.
    [Fact]
    public void AnEarlierStyleFileReadsTheKeyScreenOffWithNoMonitorAndGreen()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "caption-style.json");
            const string earlier = """{"Color":"#FFE14D","Box":false,"Camera":false,"Obs":false,"Sync":true,"Lines":2,"Score":2,"Display":"text","Preview":300}""";
            File.WriteAllText(path, earlier);
            using (var session = new CaptionSession(new FakeCaptionHost.FakeLive(), null, path))
            {
                Assert.Equal((false, (string?)null, Green), (session.Style.Key, session.Style.KeyMonitor, session.Style.KeyColor));
                Assert.Equal(new CaptionStyle("#FFE14D", false, false, false, true, 2, 2, "text", 300), session.Style);
                Assert.False(session.KeyEnabled);
            }
            Assert.Equal(earlier, File.ReadAllText(path)); // not written back
        }
        finally { directory.Delete(true); }
    }

    [Theory]
    [InlineData("""{"Key":true,"KeyMonitor":"\\\\.\\DISPLAY3","KeyColor":"#000000"}""", true, @"\\.\DISPLAY3", Black)]
    [InlineData("""{"Key":true,"KeyMonitor":"\\\\.\\DISPLAY3","KeyColor":"#000000","Lines":"x"}""", true, @"\\.\DISPLAY3", Black)]
    [InlineData("""{"Key":true,"KeyMonitor":null}""", false, null, Green)] // on without a monitor is off
    [InlineData("""{"Key":true,"KeyMonitor":"  "}""", false, null, Green)]
    [InlineData("""{"Key":"yes","KeyMonitor":"\\\\.\\DISPLAY2","KeyColor":"#123456"}""", false, @"\\.\DISPLAY2", Green)]
    [InlineData("""{"Key":true,"KeyMonitor":"\\\\.\\DISPLAY2","KeyColor":"#00ff00"}""", true, @"\\.\DISPLAY2", Green)]
    [InlineData("""{"KeyColor":"#000000"}""", false, null, Black)]
    [InlineData("""{"KeyColor":42,"KeyMonitor":7}""", false, null, Green)]
    public void TheKeyScreenChoicesAreReadItemByItem(string saved, bool key, string? monitor, string color)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "caption-style.json");
            File.WriteAllText(path, saved);
            using var session = new CaptionSession(new FakeCaptionHost.FakeLive(), null, path);
            Assert.Equal((key, monitor, color), (session.Style.Key, session.Style.KeyMonitor, session.Style.KeyColor));
            Assert.Equal(key, session.KeyEnabled);
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void TheKeyScreenChoicesAreKeptWithTheOthers()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "caption-style.json");
            using (var session = new CaptionSession(new FakeCaptionHost.FakeLive(), null, path))
            {
                session.SetStyle(session.Style with { Lines = 2, Obs = false, KeyMonitor = Spare.Name, KeyColor = Black });
                session.KeyEnabled = true;
            }
            using var reopened = new CaptionSession(new FakeCaptionHost.FakeLive(), null, path);
            Assert.Equal((true, Spare.Name, Black, 2, false), (reopened.Style.Key, reopened.Style.KeyMonitor, reopened.Style.KeyColor, reopened.Style.Lines, reopened.Style.Obs));
        }
        finally { directory.Delete(true); }
    }

    // The spec: without a chosen monitor the key screen cannot be turned on.
    [Fact]
    public void WithoutAChosenMonitorTheKeyScreenCannotBeTurnedOn()
    {
        using var session = new CaptionSession(new FakeCaptionHost.FakeLive());
        session.KeyEnabled = true;
        Assert.False(session.KeyEnabled);
        session.SetStyle(session.Style with { Key = true });
        Assert.False(session.Style.Key);
        session.SetStyle(session.Style with { KeyMonitor = Spare.Name });
        session.KeyEnabled = true;
        Assert.True(session.KeyEnabled);
        session.SetStyle(session.Style with { KeyMonitor = null }); // "not used": off too
        Assert.False(session.KeyEnabled);
        Assert.Equal(Green, CaptionStyle.Parse(null, true, keyColor: "#00FF01").KeyColor);
    }

    // ---- where it shows ----

    // a089: the apps hold the on-air mark while the key screen is shown; it tells when that changes, once per change.
    [Fact]
    public Task ShownTellsWhenTheWindowComesAndGoes() => OnSta(async rig =>
    {
        var told = new List<bool>();
        rig.Key.ShownChanged += (_, _) => told.Add(rig.Key.Shown);
        Assert.False(rig.Key.Shown);
        rig.Choose(Spare.Name);
        await Idle();
        rig.Choose(Spare.Name, color: Black); // (the same window again: no change)
        await Idle();
        Assert.True(rig.Key.Shown);
        rig.Choose(Spare.Name, on: false);
        await Idle();
        Assert.False(rig.Key.Shown);
        Assert.Equal([true, false], told);
    });

    [Fact]
    public Task OnTheChosenMonitorTheWindowCoversItAllInTheKeyColour() => OnSta(async rig =>
    {
        Assert.Null(rig.Key.Window); // nothing chosen: no window
        rig.Choose(Spare.Name);
        await Idle();
        var window = rig.Key.Window;
        Assert.NotNull(window);
        Assert.Equal("", rig.Key.Problem);
        Assert.True(PInvoke.IsWindowVisible((HWND)window.Handle));
        Assert.Equal(Spare.Bounds, Pixels(window.Handle)); // the whole monitor, its device pixels (not its work area)
        Assert.Equal(Colors.Lime, ((SolidColorBrush)window.Root.Background).Color);
        Assert.Equal(Colors.Lime, Corner(window));
        rig.Choose(Spare.Name, color: Black);
        await Idle();
        Assert.Same(window, rig.Key.Window);
        Assert.Equal(Colors.Black, ((SolidColorBrush)window.Root.Background).Color);
        Assert.Equal(Colors.Black, Corner(window));
    });

    // The window's corner as WPF draws it: the key colour, opaque (no desktop shows through).
    private static Color Corner(CaptionKeyWindow window)
    {
        window.Root.UpdateLayout();
        var bitmap = new RenderTargetBitmap(Math.Max(1, (int)window.Root.ActualWidth), Math.Max(1, (int)window.Root.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(window.Root);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect(1, 1, 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
    }

    // The spec's scenario "the keyboard during the service" (what the window can promise: it never becomes the active window, takes no keys
    // and lets the mouse through).
    [Fact]
    public Task TheKeyWindowIsNeverActiveAndTakesNoInput() => OnSta(async rig =>
    {
        var before = PInvoke.GetForegroundWindow();
        rig.Choose(Spare.Name);
        await Idle();
        var window = rig.Key.Window!;
        Assert.Equal(before, PInvoke.GetForegroundWindow());
        int extended = PInvoke.GetWindowLong((HWND)window.Handle, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);
        const int noActivate = 0x08000000, transparent = 0x20, toolWindow = 0x80, topmost = 0x08, layered = 0x80000;
        foreach (int style in new[] { noActivate, transparent, toolWindow, topmost, layered })
            Assert.True((extended & style) == style, $"extended style 0x{style:X} missing: 0x{extended:X8}");
        Assert.False(window.Root.IsHitTestVisible);
        Assert.False(window.Root.Focusable);
        Assert.Null(System.Windows.Input.Keyboard.FocusedElement as DependencyObject is { } focused && window.Root.IsAncestorOf(focused) ? focused : null);
    });

    // The spec: on a monitor that is missing, holds the main window or is the congregation output, no window, the reason on the tab.
    [Theory]
    [InlineData(@"\\.\DISPLAY9", "KeyMissing")]
    [InlineData(@"\\.\DISPLAY1", "KeyOnMainWindow")]
    [InlineData(@"\\.\DISPLAY2", "KeyOnOutput")]
    public Task TheKeyScreenIsNotShownOverTheOperatorOrTheCongregation(string monitor, string reason) => OnSta(async rig =>
    {
        rig.Choose(monitor);
        await Idle();
        Assert.Null(rig.Key.Window);
        Assert.Equal(CaptionText.Format("CaptionConsole", reason, CaptionKeyScreen.Label(monitor)), rig.Key.Problem);
        Assert.True(rig.Session.KeyEnabled); // the choice stays: it shows again once the monitor is right
        Assert.Empty(rig.Failures);
    });

    // The spec's scenario "the monitor is unplugged": closed, not moved to another monitor; back with its monitor.
    [Fact]
    public Task TheWindowGoesWhenItsMonitorGoesAndComesBackWithIt() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        await Idle();
        var handle = rig.Key.Window!.Handle;
        rig.Screens = [Operator, Audience];
        rig.Key.Update(); // (the app: the display settings changed)
        Assert.Null(rig.Key.Window);
        Assert.False(PInvoke.IsWindow((HWND)handle));
        Assert.Equal(CaptionText.Format("CaptionConsole", "KeyMissing", Label(Spare)), rig.Key.Problem);
        var renumbered = Spare with { Bounds = new(-28720, -29000, 320, 180), WorkArea = new(-28720, -29000, 320, 180) };
        rig.Screens = [Operator, Audience, renumbered];
        rig.Key.Update();
        Assert.NotNull(rig.Key.Window);
        Assert.Equal("", rig.Key.Problem);
        Assert.Equal(renumbered.Bounds, Pixels(rig.Key.Window!.Handle)); // the monitor of that name, where it is now
        // Windows gives the monitor another name: the window goes, it does not move to the monitor now at that place.
        rig.Screens = [Operator, Audience, renumbered with { Name = @"\\.\DISPLAY4" }];
        rig.Key.Update();
        Assert.Null(rig.Key.Window);
        await Idle();
    });

    // The spec's scenario "the main window is moved onto that monitor".
    [Fact]
    public Task TheWindowGivesWayToTheMainWindowAndComesBack() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        await Idle();
        Assert.NotNull(rig.Key.Window);
        rig.Main = new Rect(Spare.Bounds.Left + 40, Spare.Bounds.Top + 20, 300, 200); // its centre on that monitor
        rig.Key.Update();
        Assert.Null(rig.Key.Window);
        Assert.Equal(CaptionText.Format("CaptionConsole", "KeyOnMainWindow", Label(Spare)), rig.Key.Problem);
        rig.Main = MainWindow;
        rig.Key.Update();
        Assert.NotNull(rig.Key.Window);
        Assert.Equal("", rig.Key.Problem);
        rig.Main = null; // (no main window to be read: nothing to give way to)
        rig.Key.Update();
        Assert.NotNull(rig.Key.Window);
    });

    // The spec's scenario "a monitor used as the output screen": a custom output area over part of the monitor counts; no output, none does.
    [Fact]
    public Task TheWindowGivesWayToTheOutputArea() => OnSta(async rig =>
    {
        rig.Outputs = [new(new Rect(Spare.Bounds.Left + 100, Spare.Bounds.Top + 50, 64, 36))];
        rig.Choose(Spare.Name);
        await Idle();
        Assert.Null(rig.Key.Window);
        Assert.Equal(CaptionText.Format("CaptionConsole", "KeyOnOutput", Label(Spare)), rig.Key.Problem);
        rig.Outputs = [new(new Rect(Spare.Bounds.Right, Spare.Bounds.Top, 64, 36))]; // beside it, touching only
        rig.Key.Update();
        Assert.NotNull(rig.Key.Window);
        rig.Outputs = []; // the output monitor "None"
        rig.Choose(Audience.Name);
        await Idle();
        Assert.Equal(Audience.Bounds, Pixels(rig.Key.Window!.Handle));
    });

    [Fact]
    public Task ChangedIsToldOnlyWhenWhatTheTabShowsChanges() => OnSta(async rig =>
    {
        rig.Choose(Operator.Name);
        await Idle();
        int told = rig.Told;
        Assert.True(told >= 1);
        rig.Key.Update();
        rig.Key.Update();
        Assert.Equal(told, rig.Told); // the same reason: not told again
        rig.Choose(Spare.Name);
        Assert.Equal(told + 1, rig.Told);
        rig.Key.Update();
        Assert.Equal(told + 1, rig.Told);
        await Idle();
    });

    // ---- what it shows ----

    // The spec's scenarios "a caption over the cameras" and "the caption hidden".
    [Fact]
    public Task TheCaptionOnAirIsWhatTheKeyScreenShows() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        rig.Session.Publish("주님은 나의 목자");
        await Idle();
        var view = rig.Key.Window!.View;
        Assert.Equal("주님은 나의 목자", Text(view));
        Assert.Equal(Visibility.Visible, view.LowerThirdArea.Visibility);
        rig.Session.Publish("내게 부족함 없으리");
        await Idle();
        Assert.Equal("내게 부족함 없으리", Text(view));
        rig.Session.SetVisible(false); // hidden: the window stays, the key colour only
        await Idle();
        Assert.Same(view, rig.Key.Window?.View);
        Assert.Equal(Visibility.Collapsed, view.LowerThirdArea.Visibility);
        Assert.Null(view.LowerThirdImage.Source);
        rig.Session.SetVisible(true);
        rig.Live.Set(CaptionLiveState.Hidden); // the output screen blacked out: nothing goes out
        await Idle();
        Assert.Equal(Visibility.Collapsed, view.LowerThirdArea.Visibility);
        rig.Live.Set(CaptionLiveState.Standby);
        await Idle();
        Assert.Equal(Visibility.Collapsed, view.LowerThirdArea.Visibility);
        rig.Live.Set(CaptionLiveState.Active);
        await Idle();
        Assert.Equal("내게 부족함 없으리", Text(view));
        // A score row on air: the picture (as the output screen's camera caption).
        var row = BitmapSource.Create(8, 4, 96, 96, PixelFormats.Bgr32, null, new byte[8 * 4 * 4], 8 * 4);
        row.Freeze();
        rig.Session.SetImage(row);
        await Idle();
        Assert.NotNull(rig.Session.PublicImage);
        Assert.Same(rig.Session.PublicImage, view.LowerThirdImage.Source);
        rig.Session.SetVisible(false);
        await Idle();
        Assert.Null(view.LowerThirdImage.Source);
    });

    private static string Text(CameraCaptionView view) => view.LowerThirdText.Text.Replace("\u2060", "");

    // Design 2.2: a half-clear box would mix with the key colour; on the key screen it is opaque, elsewhere as it was.
    [Fact]
    public Task TheBoxIsOpaqueOnTheKeyScreenOnly() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        rig.Session.Publish("주님은 나의 목자");
        var outputScreen = new CameraCaptionView { DataContext = rig.Session }; // as the output screen's camera caption
        await Idle();
        var box = Assert.IsType<SolidColorBrush>(rig.Key.Window!.View.LowerThirdArea.Background);
        Assert.Equal(Color.FromArgb(0xFF, 0x10, 0x10, 0x10), box.Color);
        Assert.Equal(Color.FromArgb(0xCC, 0x10, 0x10, 0x10), ((SolidColorBrush)rig.Session.CaptionBackground).Color);
        Assert.Equal(Color.FromArgb(0xCC, 0x10, 0x10, 0x10), ((SolidColorBrush)outputScreen.LowerThirdArea.Background).Color);
        rig.Session.SetStyle(rig.Session.Style with { Box = false });
        await Idle();
        Assert.Equal(0, ((SolidColorBrush)rig.Key.Window!.View.LowerThirdArea.Background).Color.A); // no box: none here either
    });

    // As the output screen's camera caption: 88% of the width, 5% above the foot, at the bottom in the middle.
    [Fact]
    public Task TheCaptionIsPlacedAsOnTheOutputScreen() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        rig.Session.Publish("주님은 나의 목자");
        await Idle();
        var window = rig.Key.Window!;
        window.Root.UpdateLayout();
        Assert.True(window.Root.ActualWidth > 0);
        Assert.Equal(window.Root.ActualWidth * .88, window.View.Width, 3);
        Assert.Equal(window.Root.ActualHeight * .05, window.View.Margin.Bottom, 3);
        Assert.Equal((HorizontalAlignment.Center, VerticalAlignment.Bottom), (window.View.HorizontalAlignment, window.View.VerticalAlignment));
    });

    // ---- when it goes ----

    [Fact]
    public Task TurningItOffOrEndingTheCaptionsClosesIt() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        await Idle();
        var handle = rig.Key.Window!.Handle;
        rig.Session.KeyEnabled = false;
        Assert.Null(rig.Key.Window);
        Assert.False(PInvoke.IsWindow((HWND)handle));
        Assert.Equal("", rig.Key.Problem);
        rig.Session.KeyEnabled = true;
        Assert.NotNull(rig.Key.Window);
        handle = rig.Key.Window!.Handle;
        rig.Key.Dispose(); // the captions end
        Assert.Null(rig.Key.Window);
        Assert.False(PInvoke.IsWindow((HWND)handle));
        rig.Session.KeyEnabled = false;
        rig.Session.KeyEnabled = true; // (after the end nothing comes back)
        rig.Key.Update();
        Assert.Null(rig.Key.Window);
        await Idle();
    });

    // Design 2.2: a window that cannot be made or placed is logged and told; nothing else is touched.
    [Fact]
    public Task AFailureIsLoggedAndToldAndLeavesTheRestAlone() => OnSta(async rig =>
    {
        rig.ScreensRead = () => throw new InvalidOperationException("no screens");
        rig.Choose(Spare.Name);
        rig.Session.Publish("주님은 나의 목자");
        await Idle();
        Assert.Null(rig.Key.Window);
        Assert.Equal(CaptionText.Format("CaptionConsole", "KeyFailed", "no screens"), rig.Key.Problem);
        Assert.Single(rig.Failures); // once while it repeats
        rig.Key.Update();
        Assert.Single(rig.Failures);
        Assert.Equal("주님은 나의 목자", rig.Session.PublicText);
        rig.ScreensRead = null;
        rig.Key.Update();
        Assert.NotNull(rig.Key.Window);
    });

    // ---- the decision log (a064: the church PC showed no key screen and no reason; its next try must say why) ----

    private const string AllMonitors = @"monitors \\.\DISPLAY1 -30000,-30000,640,360 primary, \\.\DISPLAY2 -29360,-30000,640,360, \\.\DISPLAY3 -28720,-30000,480,270";

    // One line when the decision or what it is made from changes (monitors, chosen monitor, main window, outputs); a poll
    // that finds all as it was writes nothing.
    [Fact]
    public Task TheDecisionIsWrittenOnlyWhenItOrWhatItIsMadeFromChanges() => OnSta(async rig =>
    {
        Assert.Equal(["key screen: off; chosen none off #00FF00"], rig.Notes); // (made with the session: off)
        rig.Key.Update();
        rig.Key.Update();
        Assert.Single(rig.Notes);
        rig.Choose(Spare.Name);
        await Idle();
        Assert.Equal(@"key screen: shown; chosen \\.\DISPLAY3 on #00FF00; " + AllMonitors
            + @"; main window -29900,-29900,400,200 on \\.\DISPLAY1; outputs -29360,-30000,640,360 congregation", rig.Notes[^1]);
        int written = rig.Notes.Count;
        for (int poll = 0; poll < 5; poll++) rig.Key.Update();
        await Idle();
        Assert.Equal(written, rig.Notes.Count);

        rig.Outputs = [new(Audience.Bounds), new(Spare.Bounds, Congregation: false)]; // (a lyrics monitor there)
        rig.Key.Update();
        rig.Key.Update();
        Assert.Equal(written + 1, rig.Notes.Count);
        Assert.Equal(@"key screen: refused KeyOnOtherOutput; chosen \\.\DISPLAY3 on #00FF00; " + AllMonitors
            + @"; main window -29900,-29900,400,200 on \\.\DISPLAY1; outputs -29360,-30000,640,360 congregation, -28720,-30000,480,270 other", rig.Notes[^1]);

        // The main window dragged within its monitor: nothing new (a drag is many moves); onto another monitor: a line.
        for (int x = -29890; x < -29750; x += 10) // (its inner rectangle stays on DISPLAY1)
        {
            rig.Main = new Rect(x, -29900, 400, 200);
            rig.Key.Update();
        }
        Assert.Equal(written + 1, rig.Notes.Count);
        rig.Main = new Rect(-29300, -29900, 400, 200);
        rig.Key.Update();
        Assert.Equal(written + 2, rig.Notes.Count);
        Assert.Contains(@"; main window -29300,-29900,400,200 on \\.\DISPLAY2;", rig.Notes[^1]);
        rig.Main = null;
        rig.Key.Update();
        Assert.Contains("; main window none on none;", rig.Notes[^1]);

        rig.Session.KeyEnabled = false;
        Assert.Equal(@"key screen: off; chosen \\.\DISPLAY3 off #00FF00", rig.Notes[^1]);
        rig.Key.Update();
        Assert.Equal(written + 4, rig.Notes.Count);
    });

    // A failure is one line while it repeats with the same inputs; waiting for the displays and a missing monitor say so.
    [Fact]
    public Task AFailureAndTheWaitsAreWrittenOnce() => OnSta(async rig =>
    {
        rig.Key.Placer = (_, _) => throw new InvalidOperationException("no place");
        rig.Choose(Spare.Name);
        rig.Key.Update();
        rig.Key.Update();
        await Idle();
        Assert.Single(rig.Notes, line => line.StartsWith("key screen: failed: ", StringComparison.Ordinal));
        Assert.Contains("no place", rig.Notes[^1]);
        Assert.EndsWith("outputs -29360,-30000,640,360 congregation", rig.Notes[^1]);

        rig.DisplaysChanged!(null, EventArgs.Empty);
        Assert.Equal(@"key screen: waiting for the displays to be read; chosen \\.\DISPLAY3 on #00FF00", rig.Notes[^1]);
        rig.Screens = [Operator, Audience];
        rig.Key.DisplaysRead();
        Assert.StartsWith(@"key screen: refused KeyMissing; chosen \\.\DISPLAY3 on #00FF00; monitors \\.\DISPLAY1", rig.Notes[^1]);
        int written = rig.Notes.Count;
        rig.Key.Update();
        Assert.Equal(written, rig.Notes.Count);
    });

    // A log that cannot be written is no reason to stop.
    [Fact]
    public Task ALogThatThrowsDoesNotStopTheKeyScreen() => OnSta(async rig =>
    {
        rig.Noted = _ => throw new IOException("log locked");
        rig.Choose(Spare.Name);
        await Idle();
        Assert.NotNull(rig.Key.Window);
        Assert.Equal("", rig.Key.Problem);
    });

    // The settings window's list: each monitor with why it cannot be chosen, written when that changes (an operator who
    // cannot pick the monitor never gets a decision to log).
    [Fact]
    public Task TheSettingsListIsWrittenWhenItChanges() => OnSta(async rig =>
    {
        var listed = rig.Key.Listed();
        Assert.Equal([(Operator, "KeyOnMainWindow"), (Audience, "KeyOnOutput"), (Spare, (string?)null)], listed.Select(item => (item.Screen, item.Refusal)));
        Assert.Equal(@"key screen list: \\.\DISPLAY1 -30000,-30000,640,360 primary KeyOnMainWindow, \\.\DISPLAY2 -29360,-30000,640,360 KeyOnOutput, "
            + @"\\.\DISPLAY3 -28720,-30000,480,270 free; chosen none off #00FF00; main window -29900,-29900,400,200 on \\.\DISPLAY1; outputs -29360,-30000,640,360 congregation", rig.Notes[^1]);
        int written = rig.Notes.Count;
        rig.Key.Listed();
        Assert.Equal(written, rig.Notes.Count);
        rig.Outputs = [new(Audience.Bounds), new(Spare.Bounds, Congregation: false)];
        rig.Key.Listed();
        Assert.Contains(@"\\.\DISPLAY3 -28720,-30000,480,270 KeyOnOtherOutput;", rig.Notes[^1]);
        await Idle();
    });

    // ---- the caption tab and its settings window ----

    private static Task WithKeyConsole(Func<CaptionConsole, CaptionSession, CaptionKeyScreen, Task> exercise, string? language = null,
        Func<Rect?>? main = null, IReadOnlyList<CaptionOutputArea>? outputs = null) =>
        FakeCaptionHost.WithConsole((console, session, host, _) => exercise(console, session, host.KeyScreen!),
            keyScreen: session => new CaptionKeyScreen(session, main ?? (() => MainWindow), () => outputs ?? [new(Audience.Bounds)], null,
                () => [Operator, Audience, Spare], _ => new Nothing()),
            language: language);

    private sealed class Nothing : IDisposable
    {
        public void Dispose() { }
    }

    private static CheckBox ToKey(CaptionConsole console) => console.ToKey;

    [Fact]
    public Task TheKeyScreenIsADestinationBesideTheCameraAndObs() => WithKeyConsole(async (console, session, key) =>
    {
        var toKey = ToKey(console);
        Assert.Same(console.ToObs.Parent, toKey.Parent);
        Assert.Equal(Visibility.Visible, toKey.Visibility);
        Assert.False(toKey.IsEnabled); // no monitor chosen
        Assert.True(ToolTipService.GetShowOnDisabled(toKey));
        Assert.Equal(CaptionText.Get("CaptionConsole", "ToKeyNoMonitorTip"), toKey.ToolTip);
        Assert.NotEqual(ChipState.Problem, console.KeyChip.State);
        session.SetStyle(session.Style with { KeyMonitor = Spare.Name });
        await Idle();
        Assert.True(toKey.IsEnabled);
        Assert.Equal(CaptionText.Get("CaptionConsole", "ToKeyTip"), toKey.ToolTip);
        toKey.IsChecked = true;
        Assert.True(session.KeyEnabled);
        await Idle();
        Assert.NotNull(key.Window);
        Assert.NotEqual(ChipState.Problem, console.KeyChip.State);
        session.SetStyle(session.Style with { KeyMonitor = Operator.Name }); // the main window's monitor: the reason on the tab
        await Idle();
        Assert.Null(key.Window);
        Assert.Equal(ChipState.Problem, console.KeyChip.State); // (a077: the key chip)
        Assert.Equal(key.Problem, console.KeyChip.Detail);
        Assert.Equal(CaptionText.Format("CaptionConsole", "KeyOnMainWindow", Label(Operator)), console.KeyChip.Detail);
        toKey.IsChecked = false;
        await Idle();
        Assert.NotEqual(ChipState.Problem, console.KeyChip.State);
    });

    [Fact]
    public Task AHostWithoutAKeyScreenShowsNoneOfIt() => FakeCaptionHost.WithConsole(async (console, session, _, _) =>
    {
        session.SetStyle(session.Style with { KeyMonitor = Spare.Name, Key = true });
        await Idle();
        Assert.Equal(Visibility.Collapsed, ToKey(console).Visibility);
        Assert.Equal(Visibility.Collapsed, console.KeyChip.Visibility);
        Assert.Equal(Visibility.Collapsed, console.AtemCard.KeyScreenCard.Visibility);
    });

    // Design 2.3: the monitors, "not used" first; the main window's monitor and the output screen cannot be chosen.
    [Fact]
    public Task TheSettingsWindowChoosesTheMonitorAndTheColour() => WithKeyConsole(async (console, session, key) =>
    {
        await CaptionConsoleTests.ClickAsync(console.SettingsButton);
        var list = console.AtemCard.KeyMonitors;
        var items = list.Items.Cast<ComboBoxItem>().ToList();
        Assert.Equal([null, Operator.Name, Audience.Name, Spare.Name], items.Select(item => item.Tag as string));
        Assert.Equal(CaptionText.Get("CaptionSettingsWindow", "KeyNone"), items[0].Content);
        Assert.Same(items[0], list.SelectedItem);
        Assert.Equal([true, false, false, true], items.Select(item => item.IsEnabled));
        Assert.Contains("640 × 360", (string)items[1].Content);
        Assert.Contains(CaptionText.Get("CaptionSettingsWindow", "KeyPrimary"), (string)items[1].Content);
        Assert.Contains(CaptionText.Get("CaptionSettingsWindow", "KeyMainWindowMark"), (string)items[1].Content);
        Assert.Contains(CaptionText.Get("CaptionSettingsWindow", "KeyOutputMark"), (string)items[2].Content);
        Assert.DoesNotContain(CaptionText.Get("CaptionSettingsWindow", "KeyPrimary"), (string)items[3].Content);
        Assert.True(console.AtemCard.KeyGreen.IsChecked);
        list.SelectedItem = items[3];
        Assert.Equal(Spare.Name, session.Style.KeyMonitor);
        Assert.False(session.KeyEnabled); // chosen, not yet on
        console.AtemCard.KeyBlack.IsChecked = true;
        Assert.Equal(Black, session.Style.KeyColor);
        session.KeyEnabled = true;
        await Idle();
        Assert.Equal(Colors.Black, ((SolidColorBrush)key.Window!.Root.Background).Color);
        console.AtemCard.KeyGreen.IsChecked = true;
        Assert.Equal(Green, session.Style.KeyColor);
        list.SelectedItem = list.Items[0]; // "not used": off
        Assert.Equal(((string?)null, false), (session.Style.KeyMonitor, session.KeyEnabled));
        await Idle();
        Assert.Null(key.Window);
    });

    // As for the settings window's other lists: Esc with the monitor list open closes the list, the caption stays on air.
    [Fact]
    public Task EscWithTheMonitorListOpenOnlyClosesIt() => WithKeyConsole(async (console, session, _) =>
    {
        await CaptionConsoleTests.ClickAsync(console.SettingsButton);
        await CaptionConsoleTests.ClickAsync(console.AirButton);
        Assert.True(session.Visible);
        console.AtemCard.KeyMonitors.IsDropDownOpen = true;
        Assert.False(CaptionConsoleTests.Press(console.AtemCard.KeyMonitors, System.Windows.Input.Key.Escape));
        Assert.True(session.Visible);
        console.AtemCard.KeyMonitors.IsDropDownOpen = false;
        Assert.True(CaptionConsoleTests.Press(console.AtemCard.KeyMonitors, System.Windows.Input.Key.Escape)); // closed: Esc hides
        Assert.False(session.Visible);
    });

    // A kept monitor not connected now stays chosen, marked (it shows again when it is back).
    [Fact]
    public Task AKeptMonitorThatIsGoneStaysChosen() => WithKeyConsole(async (console, session, _) =>
    {
        session.SetStyle(session.Style with { KeyMonitor = @"\\.\DISPLAY7", Key = true });
        await CaptionConsoleTests.ClickAsync(console.SettingsButton);
        var chosen = Assert.IsType<ComboBoxItem>(console.AtemCard.KeyMonitors.SelectedItem);
        Assert.Equal(@"\\.\DISPLAY7", chosen.Tag);
        Assert.False(chosen.IsEnabled);
        Assert.Contains(CaptionText.Get("CaptionSettingsWindow", "KeyMissingMark"), (string)chosen.Content);
        Assert.Equal((@"\\.\DISPLAY7", true), (session.Style.KeyMonitor, session.KeyEnabled)); // reading the list changed nothing
    });

    // tasks 0.2: the destination row's three check boxes stay in the tab's least column (300 DIP), in both languages, also
    // with the WPF app's control theme (WPF UI gives a check box a least width of 120 DIP: the row wraps there).
    [Theory]
    [InlineData(UiLanguage.Korean, 0d)]
    [InlineData(UiLanguage.English, 0d)]
    [InlineData(UiLanguage.Korean, 120d)]
    [InlineData(UiLanguage.English, 120d)]
    public Task TheDestinationsStayInTheLeastColumn(string language, double boxLeast) => WithKeyConsole(async (console, session, _) =>
    {
        session.SetStyle(session.Style with { KeyMonitor = Spare.Name, LookOpen = true }); // (a087: the row is in the settings fold)
        var boxes = new[] { console.ToCamera, console.ToObs, ToKey(console) };
        foreach (var box in boxes) box.MinWidth = boxLeast;
        CaptionConsoleTests.SizeAsWindow(console, 320, 900); // the column at its least
        await Idle();
        await Idle();
        Assert.Equal(console.Column.MinWidth, console.Column.ActualWidth, 1);
        var row = (FrameworkElement)ToKey(console).Parent;
        double top = console.ToCamera.TranslatePoint(new Point(0, 0), row).Y;
        foreach (var box in boxes)
        {
            var at = box.TranslatePoint(new Point(0, 0), console.Column);
            Assert.True(box.IsVisible && at.X >= 0 && at.X + box.ActualWidth <= console.Column.ActualWidth + .5,
                $"{language}, least {boxLeast}: {box.Name} at {at.X:0.#}-{at.X + box.ActualWidth:0.#} of {console.Column.ActualWidth:0.#} DIP");
        }
        // a line the row wrapped onto starts at the row's left edge (no gap meant for a box before it)
        foreach (var line in boxes.Select(box => box.TranslatePoint(new Point(0, 0), row)).Where(at => at.Y > top + 1).GroupBy(at => Math.Round(at.Y)))
            Assert.True(line.Min(at => at.X) < .5, $"{language}, least {boxLeast}: a wrapped line starts {line.Min(at => at.X):0.#} DIP from the left");
        Assert.Equal(language == UiLanguage.English ? "Key screen" : "키 화면", ToKey(console).Content);
    }, language);

    // ---- review round (a053) ----

    // The spec's scenario "the main window is minimized": it counts where it will come back to, not as no main window.
    [Fact]
    public Task AMinimizedMainWindowCountsWhereItComesBack() => StaHelper.RunOnStaAsync(async () =>
    {
        var place = new Rect(-29900, -29900, 400, 200);
        var window = new Window { ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize };
        CaptionWindowPlacement.Apply(window, place, new Size(0, 0));
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        try
        {
            Assert.Equal(place, CaptionWindowPlacement.Main(handle));
            window.Show();
            await Idle();
            Assert.Equal(place, CaptionWindowPlacement.Main(handle));
            PInvoke.ShowWindow((HWND)handle, SHOW_WINDOW_CMD.SW_SHOWMINNOACTIVE);
            await Idle();
            Assert.NotEqual(place, CaptionWindowPlacement.Bounds(handle)); // (Windows parks a minimized window elsewhere)
            Assert.Equal(place, CaptionWindowPlacement.Main(handle));
        }
        finally { window.Close(); }
        Assert.Null(CaptionWindowPlacement.Main(handle)); // gone: none
        Assert.Null(CaptionWindowPlacement.Main(0)); // not made yet: none
    });

    // The main window refuses every monitor it lies on, except for the few pixels a maximized window's frame reaches into the
    // neighbouring one; a main window off every monitor refuses the nearest.
    [Fact]
    public void TheMainWindowRefusesEveryMonitorItLiesOn()
    {
        IReadOnlyList<CaptionScreen> screens = [Operator, Audience, Spare];
        string? Refused(CaptionScreen screen, Rect main) => CaptionKeyScreen.Refusal(screen, screens, main, []);
        var straddling = new Rect(Operator.Bounds.Right - 300, -29900, 400, 200); // most of it on the operator's monitor
        Assert.Equal(("KeyOnMainWindow", "KeyOnMainWindow", (string?)null), (Refused(Operator, straddling), Refused(Audience, straddling), Refused(Spare, straddling)));
        var maximized = Operator.Bounds;
        maximized.Inflate(11, 11); // its frame 11 px into the neighbour
        Assert.Equal(("KeyOnMainWindow", (string?)null), (Refused(Operator, maximized), Refused(Audience, maximized)));
        var over = new Rect(Operator.Bounds.Left, Operator.Bounds.Top, Operator.Bounds.Width + 40, 200); // 40 px onto the neighbour
        Assert.Equal("KeyOnMainWindow", Refused(Audience, over));
        var away = new Rect(-40000, -29950, 200, 100); // off every monitor, nearest the operator's
        Assert.Equal(("KeyOnMainWindow", (string?)null, (string?)null), (Refused(Operator, away), Refused(Audience, away), Refused(Spare, away)));
        Assert.Null(CaptionKeyScreen.Refusal(Spare, screens, null, []));
    }

    // The app's other output screens (stage, lyrics monitor) are refused too, with their own reason.
    [Fact]
    public Task AnotherOutputScreenOfTheAppIsRefused() => OnSta(async rig =>
    {
        rig.Outputs = [new(Audience.Bounds), new(new Rect(Spare.Bounds.Left + 10, Spare.Bounds.Top + 10, 100, 60), Congregation: false)];
        rig.Choose(Spare.Name);
        await Idle();
        Assert.Null(rig.Key.Window);
        Assert.Equal(CaptionText.Format("CaptionConsole", "KeyOnOtherOutput", Label(Spare)), rig.Key.Problem);
        Assert.Equal("KeyOnOutput", rig.Key.Refusal(Audience, rig.Screens));
    });

    // Something else moved or resized the window (a DPI change, Windows after a display drop-out): put back, at the next
    // look and as it happens.
    [Fact]
    public Task AWindowMovedByAnythingElseIsPutBack() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        await Idle();
        var handle = rig.Key.Window!.Handle;
        const uint noZOrderNoActivate = 0x4 | 0x10;
        Axicultus.Interop.DesktopWindows.SetWindowPos(handle, 0, (int)Spare.Bounds.Left + 30, (int)Spare.Bounds.Top + 20, 200, 100, noZOrderNoActivate);
        Assert.NotEqual(Spare.Bounds, Pixels(handle));
        rig.Key.Update(); // the next look
        Assert.Equal(Spare.Bounds, Pixels(handle));
        Axicultus.Interop.DesktopWindows.SetWindowPos(handle, 0, (int)Spare.Bounds.Left + 30, (int)Spare.Bounds.Top + 20, 200, 100, noZOrderNoActivate);
        await Idle(); // as it happens (nothing else looks)
        Assert.Equal(Spare.Bounds, Pixels(handle));
        Assert.Equal(handle, rig.Key.Window?.Handle); // the same window, not made again
        Assert.Equal(1, rig.Key.WindowsMade);
    });

    // A window that cannot be put back is closed and the reason told.
    [Fact]
    public Task AWindowThatCannotBePutBackIsClosed() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        await Idle();
        var handle = rig.Key.Window!.Handle;
        rig.Key.Placer = (_, _) => { }; // it does not move
        Axicultus.Interop.DesktopWindows.SetWindowPos(handle, 0, (int)Spare.Bounds.Left + 30, (int)Spare.Bounds.Top + 20, 200, 100, 0x4 | 0x10);
        rig.Key.Update();
        Assert.Null(rig.Key.Window);
        Assert.False(PInvoke.IsWindow((HWND)handle));
        Assert.Equal(CaptionText.Format("CaptionConsole", "KeyNotInPlace", Label(Spare)), rig.Key.Problem);
        Assert.Single(rig.Failures);
        await Idle();
    });

    // After a failure the window is not made again until something it depends on changed (not every poll).
    [Fact]
    public Task AfterAFailureItIsTriedAgainOnlyWhenSomethingChanged() => OnSta(async rig =>
    {
        rig.Key.Placer = (_, _) => throw new InvalidOperationException("place failed");
        rig.Choose(Spare.Name);
        Assert.Equal((1, (CaptionKeyWindow?)null), (rig.Key.WindowsMade, rig.Key.Window));
        Assert.Equal(CaptionText.Format("CaptionConsole", "KeyFailed", "place failed"), rig.Key.Problem);
        rig.Key.Update();
        rig.Key.Update();
        rig.Main = new Rect(MainWindow.X + 10, MainWindow.Y, MainWindow.Width, MainWindow.Height); // moved, same monitor
        rig.Key.Update();
        Assert.Equal(1, rig.Key.WindowsMade);
        rig.Main = new Rect(Audience.Bounds.Left + 40, Audience.Bounds.Top + 40, 300, 200); // another monitor
        rig.Key.Update();
        Assert.Equal(2, rig.Key.WindowsMade);
        rig.Outputs = [];
        rig.Key.Update();
        Assert.Equal(3, rig.Key.WindowsMade);
        rig.Choose(Spare.Name, color: Black);
        Assert.Equal(4, rig.Key.WindowsMade);
        rig.Screens = [Operator, Audience, Spare with { Bounds = new(-28720, -30000, 320, 180) }];
        rig.Key.Update();
        Assert.Equal(5, rig.Key.WindowsMade);
        Assert.Single(rig.Failures); // (the same failure: written once)
        rig.Key.Placer = (handle, bounds) => Axicultus.Interop.DesktopPixels.Place(handle, bounds.Left, bounds.Top, bounds.Width, bounds.Height);
        rig.Key.Update(); // nothing changed: not tried
        Assert.Null(rig.Key.Window);
        rig.Choose(Spare.Name, color: Green);
        Assert.NotNull(rig.Key.Window);
        await Idle();
    });

    // Nothing escapes the key screen: a listener that throws is logged.
    [Fact]
    public Task AListenerThatThrowsDoesNotEscape() => OnSta(async rig =>
    {
        rig.Key.Changed += (_, _) => throw new InvalidOperationException("listener");
        rig.Choose(Operator.Name); // (the reason changes: told)
        rig.Key.Update();
        rig.Choose(Spare.Name);
        Assert.NotNull(rig.Key.Window);
        Assert.Contains(rig.Failures, failure => failure.Contains("tell", StringComparison.Ordinal));
        rig.Key.Dispose();
        await Idle();
    });

    // The spec: on a display configuration change the window closes first and is judged again only once the app has read
    // the new configuration; the watch ends with the key screen.
    [Fact]
    public Task ADisplayChangeClosesTheWindowUntilTheAppHasReadTheDisplays() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        await Idle();
        Assert.NotNull(rig.Key.Window);
        rig.DisplaysChanged!(null, EventArgs.Empty);
        Assert.Null(rig.Key.Window); // at once
        rig.Key.Update();
        rig.Key.OutputChanged();
        await Idle();
        Assert.Null(rig.Key.Window); // the app has not read them yet
        rig.Key.DisplaysRead();
        Assert.NotNull(rig.Key.Window);
        Assert.False(rig.DisplaysUnwatched);
        rig.Key.Dispose();
        Assert.True(rig.DisplaysUnwatched);
    });

    // A change of the app's outputs is judged at once and again once it has settled.
    [Fact]
    public Task AnOutputChangeIsJudgedAgainOnceSettled() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        await Idle();
        rig.Key.OutputChanged(); // told in the middle of the change...
        rig.Outputs = [new(Audience.Bounds), new(Spare.Bounds, Congregation: false)]; // ...which ends afterwards
        Assert.NotNull(rig.Key.Window);
        await Idle();
        Assert.Null(rig.Key.Window);
    });

    // The tab's check box follows the choice: "not used" in the settings window clears it.
    [Fact]
    public Task NotUsedClearsTheTabsCheckBox() => WithKeyConsole(async (console, session, _) =>
    {
        session.SetStyle(session.Style with { KeyMonitor = Spare.Name, Key = true });
        await Idle();
        Assert.True(ToKey(console).IsChecked);
        await CaptionConsoleTests.ClickAsync(console.SettingsButton);
        console.AtemCard.KeyMonitors.SelectedItem = console.AtemCard.KeyMonitors.Items[0];
        await Idle();
        Assert.False(ToKey(console).IsChecked);
        Assert.False(ToKey(console).IsEnabled);
    });

    // ---- code review (a053) ----

    // After a failure, the operator turning the key screen off and on is a new try, and the reason is told again.
    [Fact]
    public Task AfterAFailureOffAndOnTriesAgainAndTellsWhy() => OnSta(async rig =>
    {
        rig.Key.Placer = (_, _) => throw new InvalidOperationException("place failed");
        rig.Choose(Spare.Name);
        string failed = CaptionText.Format("CaptionConsole", "KeyFailed", "place failed");
        Assert.Equal((1, failed), (rig.Key.WindowsMade, rig.Key.Problem));
        rig.Session.KeyEnabled = false;
        Assert.Equal("", rig.Key.Problem);
        rig.Session.KeyEnabled = true;
        Assert.Equal((2, failed), (rig.Key.WindowsMade, rig.Key.Problem));
        await Idle();
    });

    // A refusal in between (the main window onto the key monitor and back) is a new try too, and never leaves its own reason.
    [Fact]
    public Task AfterAFailureARefusalThatEndsTriesAgain() => OnSta(async rig =>
    {
        rig.Key.Placer = (_, _) => throw new InvalidOperationException("place failed");
        rig.Choose(Spare.Name);
        rig.Main = new Rect(Spare.Bounds.Left + 40, Spare.Bounds.Top + 20, 300, 200);
        rig.Key.Update();
        Assert.Equal(CaptionText.Format("CaptionConsole", "KeyOnMainWindow", Label(Spare)), rig.Key.Problem);
        rig.Main = MainWindow;
        rig.Key.Update();
        Assert.Equal((2, CaptionText.Format("CaptionConsole", "KeyFailed", "place failed")), (rig.Key.WindowsMade, rig.Key.Problem));
        await Idle();
    });

    // A window destroyed from outside (a posted WM_CLOSE, a window tool) counts as none: a new one is made, at once when the
    // look comes and by itself as soon as the old one is gone.
    [Fact]
    public Task AWindowClosedFromOutsideIsMadeAgain() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        await Idle();
        var first = rig.Key.Window!.Handle;
        const int close = 0x0010; // WM_CLOSE
        Axicultus.Interop.DesktopWindows.SendMessage(first, close, 0, 0);
        Assert.False(PInvoke.IsWindow((HWND)first));
        await Idle(); // (it goes by itself)
        Assert.NotNull(rig.Key.Window);
        Assert.NotEqual(first, rig.Key.Window!.Handle);
        Assert.Equal(Spare.Bounds, Pixels(rig.Key.Window.Handle));
        var second = rig.Key.Window.Handle;
        Axicultus.Interop.DesktopWindows.SendMessage(second, close, 0, 0);
        rig.Key.Update(); // (and at the next look)
        Assert.NotNull(rig.Key.Window);
        Assert.True(PInvoke.IsWindow((HWND)rig.Key.Window!.Handle));
        Assert.Equal(Spare.Bounds, Pixels(rig.Key.Window.Handle));
        Assert.Equal("", rig.Key.Problem);
        Assert.Empty(rig.Failures);
    });

    // A closed window's caption no longer follows the session (no fitting for nothing until it is collected).
    [Fact]
    public Task AClosedWindowLetsGoOfTheSession() => OnSta(async rig =>
    {
        rig.Choose(Spare.Name);
        await Idle();
        var window = rig.Key.Window!;
        rig.Session.KeyEnabled = false;
        Assert.Null(window.View.DataContext);
        Assert.Null(System.Windows.Data.BindingOperations.GetBindingExpression(window.View.LowerThirdArea, Border.BackgroundProperty));
    });

    // A maximized main window lies on its monitor only (not on the neighbour its frame reaches into, at any DPI), and one
    // minimized from maximized comes back on that monitor, whatever its restore rectangle straddles.
    [Fact]
    public Task AMaximizedMainWindowIsItsMonitor() => StaHelper.RunOnStaAsync(async () =>
    {
        var window = new Window { ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.SingleBorderWindow };
        CaptionWindowPlacement.Apply(window, new Rect(-29900, -29900, 400, 200), new Size(0, 0));
        var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        // (invisible and passed through by the mouse while it is maximized over a real monitor for a moment)
        const int layered = 0x80000, transparent = 0x20, noActivate = 0x08000000;
        SetWindowLong(handle, -20, GetWindowLong(handle, -20) | layered | transparent | noActivate);
        SetLayeredWindowAttributes(handle, 0, 0, 2);
        try
        {
            window.Show();
            window.WindowState = WindowState.Maximized;
            await Idle();
            var monitor = System.Windows.Forms.Screen.FromHandle(handle).Bounds;
            var expected = new Rect(monitor.X, monitor.Y, monitor.Width, monitor.Height);
            Assert.Equal(expected, CaptionWindowPlacement.Main(handle));
            PInvoke.ShowWindow((HWND)handle, SHOW_WINDOW_CMD.SW_SHOWMINNOACTIVE);
            await Idle();
            Assert.Equal(expected, CaptionWindowPlacement.Main(handle)); // it comes back maximized there
        }
        finally { window.Close(); }
    });

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(nint window, int index, int value);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);

    // The mouse wheel over the closed monitor list does not change the monitor (it is the settings window's scroll).
    [Fact]
    public Task TheWheelOverTheClosedMonitorListDoesNotPick() => WithKeyConsole(async (console, session, _) =>
    {
        session.SetStyle(session.Style with { KeyMonitor = Spare.Name, Key = true });
        await CaptionConsoleTests.ClickAsync(console.SettingsButton);
        var list = console.AtemCard.KeyMonitors;
        var wheel = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, 120)
            { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent };
        list.RaiseEvent(wheel);
        Assert.True(wheel.Handled); // (the list's own wheel would pick the next monitor while it has the keyboard)
        Assert.Equal((Spare.Name, true), (session.Style.KeyMonitor, session.KeyEnabled));
        list.IsDropDownOpen = true; // open, the wheel is the list's own
        var open = new System.Windows.Input.MouseWheelEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, 120)
            { RoutedEvent = System.Windows.Input.Mouse.PreviewMouseWheelEvent };
        list.RaiseEvent(open);
        Assert.False(open.Handled);
        list.IsDropDownOpen = false;
    });

    // Passing "not used" on the way to another monitor (the arrows on the closed list) leaves the key screen as it was.
    [Fact]
    public Task PassingNotUsedAndBackKeepsTheKeyScreenOn() => WithKeyConsole(async (console, session, _) =>
    {
        session.SetStyle(session.Style with { KeyMonitor = Spare.Name, Key = true });
        await CaptionConsoleTests.ClickAsync(console.SettingsButton);
        var list = console.AtemCard.KeyMonitors;
        list.SelectedItem = list.Items[0];
        Assert.False(session.KeyEnabled);
        list.SelectedItem = list.Items[3];
        Assert.Equal((Spare.Name, true), (session.Style.KeyMonitor, session.KeyEnabled));
        // Off before: picked again, still off.
        session.KeyEnabled = false;
        list.SelectedItem = list.Items[0];
        list.SelectedItem = list.Items[3];
        Assert.False(session.KeyEnabled);
    });

    [Fact]
    public Task TheSettingsListMarksTheAppsOtherOutputs() => WithKeyConsole(async (console, _, _) =>
    {
        await CaptionConsoleTests.ClickAsync(console.SettingsButton);
        var items = console.AtemCard.KeyMonitors.Items.Cast<ComboBoxItem>().ToList();
        Assert.False(items[3].IsEnabled);
        Assert.Contains(CaptionText.Get("CaptionSettingsWindow", "KeyOtherOutputMark"), (string)items[3].Content);
    }, outputs: [new(Audience.Bounds), new(Spare.Bounds, Congregation: false)]);
}
