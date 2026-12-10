#nullable enable
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Axicultus.Captions;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Tests;

/// <summary>a047 Phase 2b: the camera caption on the congregation screen, the window over the show window (design 2.13, 2h).</summary>
// Alone (the Caption host globals collection runs beside no other test): the z-order tests read the order of all top-level
// windows, which other tests' windows would change.
[Collection(CaptionHostGlobals.Name)]
public sealed class CameraCaptionWindowTests
{
    private static readonly Rectangle Screen = new(3440, 0, 1920, 1080);

    // Shown only while the show runs with its window up, the screen is not black and the session has a caption for the
    // camera (on air, "camera" on, the screen not off); every other case hidden.
    [Theory]
    [InlineData(true, true, false, true, true)]
    [InlineData(false, true, false, true, false)] // the show does not run
    [InlineData(true, false, false, true, false)] // the show window is not up (yet, or any more)
    [InlineData(true, true, true, true, false)]   // the black screen (F9)
    [InlineData(true, true, false, false, false)] // no caption for the camera
    [InlineData(false, false, true, false, false)]
    public void TheCaptionShowsOnlyWhileEveryConditionHolds(bool showRunning, bool showWindow, bool black, bool cameraText, bool shows) =>
        Assert.Equal(shows, CameraCaptionRules.Shows(showRunning, showWindow, black, cameraText, Screen));

    [Fact]
    public void NoAreaNoCaption() => Assert.False(CameraCaptionRules.Shows(true, true, false, true, Rectangle.Empty));

    // The session's caption for the camera: on air, the destination "camera" on, the screen on; the clear (F3) and the
    // black screen are Hidden (design 4), the show's end Off (the caption goes off air).
    [Fact]
    public void TheSessionHasACameraCaptionOnlyOnAirWithTheCameraOnAndTheScreenOn() => Sta(() =>
    {
        var live = new Live();
        using var session = new CaptionSession(live);
        session.AudienceEnabled = true;
        session.Publish("첫째 줄", show: false);
        Assert.False(session.HasAudienceText); // off air
        session.SetVisible(true);
        Assert.True(session.HasAudienceText);
        session.AudienceEnabled = false;
        Assert.False(session.HasAudienceText); // "camera" off
        Assert.Equal("첫째 줄", session.ForObs.Text); // (OBS keeps it)
        session.AudienceEnabled = true;
        live.Set(CaptionLiveState.Hidden);
        Assert.False(session.HasAudienceText); // black or cleared
        live.Set(CaptionLiveState.Active);
        Assert.True(session.HasAudienceText); // back after it
        live.Set(CaptionLiveState.Off);
        Assert.False(session.HasAudienceText); // the show ended
        Assert.False(session.Visible);
    });

    // The congregation area the show window covers (a manual area too: the show window is placed on it); while the show
    // window is 0x0 over a PowerPoint slide show (NoPowerpointPanelOverlay) the caption keeps the congregation area.
    [Fact]
    public void TheCaptionTakesTheShowWindowsAreaOrTheCongregationAreaWhenTheWindowIsEmpty()
    {
        var manual = new Rectangle(100, 50, 1280, 720);
        Assert.Equal(Screen, CameraCaptionRules.Area(Screen, Screen));
        Assert.Equal(manual, CameraCaptionRules.Area(manual, manual));
        Assert.Equal(Screen, CameraCaptionRules.Area(new Rectangle(Screen.Location, Size.Empty), Screen));
        Assert.Equal(manual, CameraCaptionRules.Area(new Rectangle(100, 50, 0, 0), manual));
        Assert.True(CameraCaptionRules.Area(Rectangle.Empty, Rectangle.Empty).IsEmpty);
    }

    // The window: owned by the show window, never active (no activation, no keyboard), the mouse through it, not in the
    // taskbar or Alt+Tab, placed on the area in device pixels with its caption fitted to it in WPF units, hidden (not
    // destroyed) between uses, its caption bound only while shown. (Placed off the screens: nothing is drawn where the
    // user works.)
    [Fact]
    public void TheWindowIsPlacedOwnedAndNeverActive() => Sta(() =>
    {
        using var owner = new Form();
        var live = new Live();
        using var session = new CaptionSession(live);
        session.Publish("셋째 절", show: true);
        var area = new Rectangle(-20000, -20000, 960, 540);
        var window = new CameraCaptionWindow(session, owner.Handle, error => throw error);
        try
        {
            IntPtr foreground = GetForegroundWindow();
            window.Reveal(area);
            IntPtr handle = window.Handle;
            Assert.True(IsWindowVisible(handle));
            Assert.True(GetWindowRect(handle, out var at));
            Assert.Equal(area, Rectangle.FromLTRB(at.Left, at.Top, at.Right, at.Bottom));
            Assert.Equal(foreground, GetForegroundWindow());
            Assert.Equal(owner.Handle, GetWindow(handle, 4)); // GW_OWNER
            long style = GetWindowLongPtr(handle, -20).ToInt64(); // GWL_EXSTYLE
            Assert.Equal(0x08000000 | 0x20 | 0x80, style & (0x08000000 | 0x20 | 0x80)); // NOACTIVATE, TRANSPARENT, TOOLWINDOW (topmost as its show window is: the z-order test)
            Assert.Equal(0, style & 0x40000); // not APPWINDOW
            Assert.NotEqual(handle, GetFocus()); // (no keyboard)
            // WPF units: the pixels over the system scale (a person checks a monitor with another scale)
            double scale = GetDpiForWindow(handle) / 96.0;
            Assert.Equal(area.Width * .88 / scale, window.View.Width, 1);
            Assert.Same(session, window.View.DataContext);
            Assert.Equal("셋째 절", window.View.LowerThirdText.Text.Replace("⁠", ""));

            window.Conceal();
            Assert.False(IsWindowVisible(handle));
            Assert.Null(window.View.DataContext);
            window.Reveal(area);
            Assert.Equal(handle, window.Handle); // hidden between uses, not made again
            Assert.True(IsWindowVisible(handle));
        }
        finally { window.Close(); }
    });

    // A show window that goes (disposed, its handle made again) takes its caption window with it: the window tells it is
    // closed, so the main form makes a new one for the next show window.
    [Fact]
    public void TheCaptionWindowGoesWithItsShowWindow() => Sta(() =>
    {
        var owner = new Form();
        using var session = new CaptionSession(new Live());
        var window = new CameraCaptionWindow(session, owner.Handle, error => throw error);
        bool closed = false;
        window.Closed += (_, _) => closed = true;
        window.Reveal(new Rectangle(-20000, -20000, 320, 180));
        IntPtr handle = window.Handle;
        owner.Dispose();
        Assert.False(IsWindow(handle));
        Assert.True(closed);
    });

    // A layered window keeps the last image it pushed and a hidden one is not rendered (design 2i.2): concealed, the caption
    // is hidden at once and emptied; revealed, the window is shown cloaked and uncloaked only after WPF has rendered frames
    // with the caption it has now. (The picture is checked on the screen by the harness: PrintWindow of an off-screen
    // layered window gave nothing here, 0 pixels, so there is no unit-level capture.)
    [Fact]
    public void ARevealedCaptionIsCloakedUntilItsNewCaptionIsRendered() => Sta(() =>
    {
        using var owner = new Form();
        using var session = new CaptionSession(new Live());
        session.Publish("AAAA AAAA", show: true);
        var window = new CameraCaptionWindow(session, owner.Handle, error => throw error);
        try
        {
            var area = new Rectangle(-20000, -20000, 640, 360);
            window.Reveal(area);
            Assert.True(Cloaked(window.Handle), "cloaked right after the first reveal");
            Pump(500);
            Assert.False(Cloaked(window.Handle), "uncloaked once rendered");
            window.Conceal();
            Assert.False(IsWindowVisible(window.Handle));
            Assert.Equal(System.Windows.Visibility.Collapsed, window.View.Visibility);
            Assert.Null(window.View.DataContext);
            session.Publish("B", show: true);
            window.Reveal(area);
            Assert.True(IsWindowVisible(window.Handle) && Cloaked(window.Handle), "shown again cloaked: the old image never shows");
            Assert.Equal("B", window.View.LowerThirdText.Text);
            Pump(500);
            Assert.False(Cloaked(window.Handle));
        }
        finally { window.Close(); }
    });

    private static bool Cloaked(IntPtr window) => DwmGetWindowAttribute(window, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0; // DWMWA_CLOAKED

    private static void Pump(int milliseconds)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () => frame.Continue = false);
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            System.Threading.Thread.Sleep(10);
        }
    }
    // The first reveal leaves the show window where it is in the z-order: a window the app put above it afterwards (the
    // PowerPoint slide show, made topmost after the show window) stays above it (design 2i.4).
    [Fact]
    public void TheRevealLeavesTheShowWindowsZOrder() => Sta(() =>
    {
        using var owner = new Quiet { TopMost = true };
        using var other = new Quiet { TopMost = true };
        owner.Show();
        other.Show();
        SetWindowPos(owner.Handle, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10); // (HWND_TOPMOST, made sure: beside other tests it was not always)
        SetWindowPos(other.Handle, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10); // topmost after the show window: above it
        using var session = new CaptionSession(new Live());
        session.Publish("자막", show: true);
        var window = new CameraCaptionWindow(session, owner.Handle, error => throw error);
        try
        {
            var area = new Rectangle(-20000, -20000, 320, 180);
            Assert.True(ZIndex(other.Handle) < ZIndex(owner.Handle));
            foreach (string reveal in new[] { "first", "second" })
            {
                window.Reveal(area);
                Assert.True(ZIndex(other.Handle) < ZIndex(owner.Handle),
                    $"the {reveal} reveal lifted the show window: other {ZIndex(other.Handle)}, owner {ZIndex(owner.Handle)}, caption {ZIndex(window.Handle)}");
                Assert.Equal(owner.Handle, GetWindow(window.Handle, 2)); // directly above the show window (GW_HWNDNEXT)
                Assert.Equal(0x08, GetWindowLongPtr(window.Handle, -20).ToInt64() & 0x08); // topmost, as the show window
                window.Conceal();
                SetWindowPos(other.Handle, -1, 0, 0, 0, 0, 0x1 | 0x2 | 0x10); // the slide show raised again (HWND_TOPMOST, no activation)
            }
        }
        finally { window.Close(); }
    });

    // A form shown off the screens without taking activation (as a stand-in show window and slide show).
    private sealed class Quiet : Form
    {
        public Quiet()
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(-21000, -21000, 200, 100);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
        }
        protected override bool ShowWithoutActivation => true;
    }

    // Axicultuss's "camera" destination starts off while no caption style is saved (design 2i.1); once the operator turns it on, the saved
    // value rules. The library's own default (on, for the WPF app) is unchanged.
    [Fact]
    public void InAxicultussTheCameraStartsOffUntilTheOperatorTurnsItOn() => Sta(() =>
    {
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "a047-camera-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        try
        {
            string path = System.IO.Path.Combine(folder, "caption-style.json");
            using (var first = FrmMain.NewCaptionSession(new Live(), path))
            {
                Assert.False(first.AudienceEnabled);
                first.AudienceEnabled = true;
            }
            using (var again = FrmMain.NewCaptionSession(new Live(), path)) Assert.True(again.AudienceEnabled);
            using (var off = FrmMain.NewCaptionSession(new Live(), path)) off.AudienceEnabled = false;
            using (var kept = FrmMain.NewCaptionSession(new Live(), path)) Assert.False(kept.AudienceEnabled);
            using var library = new CaptionSession(new Live(), null, System.IO.Path.Combine(folder, "library.json"));
            Assert.True(library.AudienceEnabled);
        }
        finally { System.IO.Directory.Delete(folder, true); }
    });

    // Decided from what was read, not from the file's being there (code review 1): a style file that cannot be read
    // (not JSON, locked, no camera item) leaves the library on its default (camera on); Axicultuss still starts it off.
    [Theory]
    [InlineData("{ not json", false)]
    [InlineData("{\"Color\":\"#FFFF00\"}", false)]
    [InlineData("{\"Camera\":\"yes\"}", false)]
    [InlineData("{\"Camera\":false}", false)]
    [InlineData("{\"Camera\":true}", true)]
    [InlineData(null, false)] // locked while the session is made
    public void TheCameraIsOnOnlyWhenASavedChoiceOfOnWasRead(string? text, bool on) => Sta(() =>
    {
        string folder = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "a047-camera-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(folder);
        try
        {
            string path = System.IO.Path.Combine(folder, "caption-style.json");
            System.IO.File.WriteAllText(path, text ?? "{\"Camera\":true}");
            using var locked = text == null ? new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read, System.IO.FileShare.None) : null;
            using var session = FrmMain.NewCaptionSession(new Live(), path);
            Assert.Equal(on, session.AudienceEnabled);
        }
        finally { System.IO.Directory.Delete(folder, true); }
    });

    // A poll that fails still tells Polled: the camera caption decides to hide even then (design 2i.3).
    [Fact]
    public void AFailedPollStillTellsPolled() => Sta(() =>
    {
        using var host = new WinFormsCaptionHost(new NoCommands(), () => new(new(), new(), false, false, false, 0, false));
        int polled = 0;
        host.Polled += () => polled++;
        typeof(WinFormsCaptionHost).GetField("_told", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(host, null);
        host.Poll(); // (its comparison with what it told last throws)
        Assert.Equal(1, polled);
    });

    // A Polled listener's failure is written once while it repeats, and forgotten once a call works (code review 6),
    // as every other action of the host.
    [Fact]
    public void APolledFailureIsWrittenAgainAfterACallThatWorked() => Sta(() =>
    {
        var commands = new NoCommands();
        using var host = new WinFormsCaptionHost(commands, () => new(new(), new(), false, false, false, 0, false));
        bool fail = true;
        host.Polled += () => { if (fail) throw new InvalidOperationException("listener"); };
        host.Poll();
        host.Poll();
        Assert.Equal(1, commands.Errors); // (the same failure repeating: written once)
        fail = false;
        host.Poll();
        fail = true;
        host.Poll();
        Assert.Equal(2, commands.Errors);
    });

    private sealed class NoCommands : ICaptionCommands
    {
        public bool IsLoadingAnItem => false;
        public bool PickedInPreview => false;
        public string PlanName => "";
        public CaptionRow? PickedRow => null;
        public bool HasItemBeside(int direction) => false;
        public void StepOutput(int direction) { }
        public void ShowOutputSlide(int slide) { }
        public void SendPickedToOutput() { }
        public int Errors;
        public void WriteError(string action, Exception error) => Errors++;
        public void ToggleLiveCamera() { }
        public void StopLiveCamera() { }
    }

    private static int ZIndex(IntPtr window)
    {
        int index = -1, at = 0;
        EnumWindows((w, _) => { if (w == window) index = at; at++; return index < 0; }, IntPtr.Zero);
        return index;
    }

    private delegate bool EnumWindowsProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr data);
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

    private sealed class Live : ICaptionLiveSource
    {
        public CaptionLiveSnapshot Current { get; private set; } = new(CaptionLiveState.Active, null, 0);
        public event EventHandler<CaptionLiveSnapshot>? Changed;
        public void Set(CaptionLiveState state) => Changed?.Invoke(this, Current = new(state, null, 0));
    }

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);

    private static void Sta(Action check) => MonitorPresentationTests.RunOnSta(check);
}
