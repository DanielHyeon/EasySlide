using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Xunit;

namespace Axicultus.Tests;

// a118: the open item settings panel is widened by its right edge. (No window is seen: the controls are laid out without one or off the screens.)
[Collection("Global presentation hooks")]
public class ItemSettingsWidthTests
{
    private const BindingFlags Part = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int Rail = 32, Grip = 4;

    private const int Least = ItemSettingsWidth.Least;

    // The same table in the WPF app's tests (the default 340, the room 900).
    [Theory]
    [InlineData(0, 340, 900, 340)] // never dragged: the default
    [InlineData(500, 340, 900, 500)]
    [InlineData(340, 340, 900, 340)]
    [InlineData(Least + 1, 340, 900, Least + 1)] // wanted below the default
    [InlineData(Least, 340, 900, Least)]
    [InlineData(Least - 1, 340, 900, Least)] // wanted below the least
    [InlineData(1200, 340, 900, 900)]
    [InlineData(900, 340, 900, 900)]
    [InlineData(500, 340, 300, 340)] // no room even for the default
    [InlineData(0, 340, 300, 340)]
    [InlineData(Least + 20, 340, 100, Least + 20)]
    public void TheWidthStaysBetweenTheLeastAndTheRoom(int wanted, int normal, int room, int shown) =>
        Assert.Equal(shown, ItemSettingsWidth.Shown(wanted, normal, Least, room));

    // 220 at a scale of 100 %, more pixels at a higher one. (The scale is this PC's: at 100 % the two cannot be told apart.)
    [DesktopFact]
    public void TheLeastWidthIs220InDip() => WithColumns(columns =>
    {
        Assert.Equal(220, ItemSettingsWidth.Least);
        Assert.Equal((int)Math.Round(220 * columns.Dpi / 96.0), columns.Least);
    });

    // The main form cannot be made in a test: one without its constructor, with the parts the width rule reads, laid out as
    // BuildLiveView and SetItemSettingsShown(true) leave them.
    private sealed class Columns : IDisposable
    {
        internal const int Wide = 1600;
        internal readonly Form Host = new UnseenForm { ClientSize = new Size(Wide, 600), StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false };
        internal readonly SplitContainer Main = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 }, Panes = new() { Dock = DockStyle.Fill, Panel1Collapsed = true };
        internal readonly Panel Header = new() { Dock = DockStyle.Top, Height = 33 }, Settings = new() { Dock = DockStyle.Left }, SettingsRail = new() { Dock = DockStyle.Left, Width = Rail, Visible = false };
        internal readonly Splitter Edge = (Splitter)Activator.CreateInstance(typeof(FrmMain).GetField("_settingsGrip", Part)!.FieldType)!;
        private readonly GroupBox _group = new() { Width = 320 };
        internal FrmMain Form => _form;
        internal void Set(string field, object value) => typeof(FrmMain).GetField(field, Part)!.SetValue(_form, value);
        private readonly FrmMain _form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));

        internal Columns(int wide = Wide)
        {
            GC.SuppressFinalize(_form);
            Host.ClientSize = new Size(wide, 600);
            if (SystemInformation.MaxWindowTrackSize.Width < wide) throw new DesktopTooSmallException(wide); // (cut when the window is made)
            (Edge.Dock, Edge.Width) = (DockStyle.Left, Grip);
            Header.Controls.Add(new Button { Dock = DockStyle.Right, Width = 200 });
            Panes.Panel2.Controls.Add(Header);
            Main.Panel2.Controls.AddRange([Panes, Settings, Edge, SettingsRail]);
            Host.Controls.Add(Main);
            Main.SplitterDistance = 300;
            foreach (var (name, value) in new (string, object)[] { ("splitContainerMain", Main), ("splitContainer2", Panes), ("panel10", Header),
                ("_settingsPanel", Settings), ("_settingsRail", SettingsRail), ("_settingsGrip", Edge), ("IndgroupBox1", _group) })
                typeof(FrmMain).GetField(name, Part)!.SetValue(_form, value);
            Shown = true;
            Call("KeepSettingsOrder");
            Call("HookSettingsGrip");
            Main.Panel2.Resize += (_, _) => Call("FitSettingsPanel");
            Call("FitSettingsPanel");
        }

        internal int Wanted
        {
            get => (int)typeof(FrmMain).GetField("_settingsWanted", Part)!.GetValue(_form)!;
            set
            {
                typeof(FrmMain).GetField("_settingsWanted", Part)!.SetValue(_form, value);
                Call("FitSettingsPanel");
            }
        }

        internal bool Shown { set => typeof(FrmMain).GetProperty("ItemSettingsShown", Part)!.SetValue(_form, value); }
        internal int Normal => Get("SettingsWidth"); // (the default)
        internal int Least => Get("SettingsLeast");
        internal int ToSave => Get("SettingsWidthToSave");
        internal int Dpi => _form.DeviceDpi;
        internal int LiveLeast => Get("LiveColumnLeast");
        internal int Side => Get("LiveViewSideWidth");
        internal int Room => Main.Panel2.Width - Grip - LiveLeast;
        internal void Call(string method) => typeof(FrmMain).GetMethod(method, Part)!.Invoke(_form, null);
        private int Get(string property) => (int)typeof(FrmMain).GetProperty(property, Part)!.GetValue(_form)!;

        // The mouse on the edge, as the control raises it.
        internal void Mouse(string handler, int x, int clicks = 1) => typeof(Splitter).GetMethod(handler, Part)!
            .Invoke(Edge, [new MouseEventArgs(MouseButtons.Left, clicks, x, 100, 0)]);

        internal void Drag(int by)
        {
            Mouse("OnMouseDown", 1);
            Mouse("OnMouseMove", 1 + by);
            Mouse("OnMouseUp", 1 + by);
        }

        // Windows' order: press, release, second press, double click, its release.
        internal void DoubleClick()
        {
            Drag(0);
            Mouse("OnMouseDown", 1, clicks: 2);
            typeof(Control).GetMethod("OnDoubleClick", Part)!.Invoke(Edge, [EventArgs.Empty]);
            Mouse("OnMouseUp", 1);
        }

        internal void AssertOrder()
        {
            Assert.Equal(0, Settings.Left);
            Assert.Equal(Settings.Right, Edge.Left);
            Assert.Equal(Edge.Right, Panes.Left);
            Assert.Equal(Main.Panel2.Width, Panes.Right);
        }

        public void Dispose() => Host.Dispose();
    }

    [DesktopFact]
    public void DraggingTheEdgeSizesThePanelOnRelease() => WithColumns(columns =>
    {
        columns.AssertOrder();
        int normal = columns.Normal, room = columns.Room;
        Assert.True(room > normal + 200);
        Assert.Equal(normal, columns.Settings.Width);

        columns.Mouse("OnMouseDown", 1);
        columns.Mouse("OnMouseMove", 101);
        Assert.Equal(normal, columns.Settings.Width); // (a line only)
        columns.Mouse("OnMouseUp", 101);
        Assert.Equal((normal + 100, normal + 100), (columns.Settings.Width, columns.Wanted));
        columns.AssertOrder();

        columns.Drag(5000); // as far as the live column's least width, with the hidden rail beside it
        Assert.Equal((room, room), (columns.Settings.Width, columns.Wanted));
        Assert.Equal(columns.LiveLeast, columns.Panes.Width);

        columns.Drag(normal - room); // (narrower again)
        Assert.Equal((normal, normal), (columns.Settings.Width, columns.Wanted));

        // a121: and narrower than the default, down to the least; the window's side stays worked out from the default.
        Assert.True(columns.Least < normal - 20);
        columns.Drag(-20);
        Assert.Equal((normal - 20, normal - 20), (columns.Settings.Width, columns.Wanted));
        columns.Drag(-5000);
        Assert.Equal((columns.Least, columns.Least), (columns.Settings.Width, columns.Wanted));
        Assert.Equal(normal + Grip, columns.Side);
        columns.AssertOrder();
        columns.Drag(30);
        Assert.Equal(columns.Least + 30, columns.Settings.Width);
        columns.AssertOrder();
    });

    [DesktopFact]
    public void APressWithoutADragKeepsTheWidthWanted() => WithColumns(columns =>
    {
        columns.Wanted = 5000; // (shown clamped)
        columns.Drag(0);
        Assert.Equal((columns.Room, 5000), (columns.Settings.Width, columns.Wanted));

        columns.Wanted = 0;
        columns.Drag(300);
        int wide = columns.Wanted;
        columns.Host.Width -= columns.Room - wide + 120; // (after a drag, then a narrower window)
        columns.Drag(0);
        Assert.Equal((wide - 120, wide), (columns.Settings.Width, columns.Wanted));
    });

    // The Splitter handles the waiting messages between the panel's new width and SplitterMoved: one that sizes the live side
    // (here its height, as a notice that shows) fits the panel to the width wanted before.
    [DesktopFact]
    public void ADragIsKeptWhenTheLiveSideIsSizedAtItsRelease() => WithColumns(columns =>
    {
        columns.Host.Show();
        columns.Mouse("OnMouseDown", 1);
        columns.Mouse("OnMouseMove", 201);
        columns.Host.BeginInvoke(() => columns.Host.Height -= 24);
        columns.Mouse("OnMouseUp", 201);
        Assert.Equal((columns.Normal + 200, columns.Normal + 200), (columns.Settings.Width, columns.Wanted));
    });

    // (What SaveLiveViewState writes; the save itself would go to the user's own settings here: the harness checks it.)
    [DesktopFact]
    public void TheWidthSavedIsTheOneWantedInDip() => WithColumns(columns =>
    {
        columns.Wanted = 5000; // (shown clamped)
        Assert.True(columns.Settings.Width < 5000);
        Assert.Equal((int)Math.Round(5000 * 96.0 / columns.Dpi), columns.ToSave);
    });

    [DesktopFact]
    public void ADoubleClickOnTheEdgeGivesTheDefaultWidth() => WithColumns(columns =>
    {
        columns.Wanted = columns.Normal + 150;
        Assert.Equal(columns.Normal + 150, columns.Settings.Width);
        columns.DoubleClick();
        Assert.Equal((columns.Normal, 0), (columns.Settings.Width, columns.Wanted));
    });

    // Drags (narrower than the default too), windows of other widths and double clicks in any order: the width is always the
    // rule's, worked out once a step, and the window never asks for more.
    [DesktopFact]
    public void AnyOrderOfDragsAndWindowWidthsEndsAtTheRulesWidth() => WithColumns(columns =>
    {
        var random = new Random(121);
        columns.Host.Show();
        int sized = 0, moved = 0;
        columns.Settings.SizeChanged += (_, _) => sized++;
        columns.Edge.SplitterMoved += (_, _) => moved++;
        for (int step = 0; step < 300; step++)
        {
            (sized, moved) = (0, 0);
            switch (random.Next(4))
            {
                case 0: columns.Host.Width = random.Next(320 + columns.LiveLeast + columns.Normal, 2000); break;
                case 1: columns.DoubleClick(); break;
                default: columns.Drag(random.Next(-600, 600)); break;
            }
            Application.DoEvents();
            Assert.Equal(ItemSettingsWidth.Shown(columns.Wanted, columns.Normal, columns.Least, columns.Room), columns.Settings.Width);
            Assert.InRange(sized, 0, 2);
            Assert.InRange(moved, 0, 1);
            columns.AssertOrder();
        }
    });

    [DesktopFact]
    public void ANarrowerWindowTakesTheExtraWidthAndAWiderOneGivesItBack() => WithColumns(columns =>
    {
        int wide = columns.Wanted = columns.Normal + 300;
        columns.Host.Width -= columns.Room - wide + 120;
        Assert.Equal(wide - 120, columns.Settings.Width);
        Assert.Equal(columns.LiveLeast, columns.Panes.Width);
        Assert.Equal(wide, columns.Wanted);
        columns.AssertOrder();
        columns.Host.Width += 400;
        Assert.Equal(wide, columns.Settings.Width);
    });

    // The window's MinimumSize only ever goes up until the next start: a wide panel must not raise it.
    [DesktopFact]
    public void AWidePanelDoesNotRaiseTheWindowsLeastWidth() => WithColumns(columns =>
    {
        int Minimum()
        {
            typeof(FrmMain).GetMethod("ApplyHeaderMinimumWidths", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [columns.Host, columns.Main, columns.Panes, null, columns.Header, 0, 0, 0, columns.Side]);
            return columns.Host.MinimumSize.Width;
        }

        int before = Minimum();
        columns.Wanted = columns.Normal + 300;
        Assert.Equal(columns.Normal + 300, columns.Settings.Width);
        Assert.Equal(columns.Normal + Grip, columns.Side);
        Assert.Equal(before, Minimum());
        columns.Shown = false;
        Assert.Equal(Rail, columns.Side);
    });

    // A part folded away at the start gets its window when it first shows, which can change the docking order. (A window far off
    // the screens, not activated.)
    [DesktopFact]
    public void ThePartsStayInOrderWhenThePanelFirstShows() => WithColumns(columns =>
    {
        void Fold(bool folded)
        {
            columns.Shown = !folded;
            columns.Main.Panel2.SuspendLayout();
            columns.SettingsRail.Visible = folded;
            columns.Settings.Visible = columns.Edge.Visible = !folded;
            columns.Call("KeepSettingsOrder");
            columns.Call("FitSettingsPanel");
            columns.Main.Panel2.ResumeLayout(true);
        }

        Fold(true);
        columns.Host.Show();
        Assert.Equal((0, Rail), (columns.SettingsRail.Left, columns.Panes.Left));
        columns.Wanted = columns.Normal + 200; // (saved wide: not applied while folded)
        for (int turn = 0; turn < 2; turn++)
        {
            Fold(false);
            Assert.Equal(columns.Normal + 200, columns.Settings.Width);
            columns.AssertOrder();
            Fold(true);
            Assert.Equal((0, Rail), (columns.SettingsRail.Left, columns.Panes.Left));
        }

        // The peek: the panel out of the docking and back at its index, as OpenPeek and ClosePeek do.
        var area = columns.Main.Panel2.Controls;
        int index = area.GetChildIndex(columns.Settings);
        columns.Settings.Dock = DockStyle.None;
        columns.Settings.Visible = true;
        columns.Settings.BringToFront();
        Assert.Equal((Rail, columns.Main.Panel2.Width), (columns.Panes.Left, columns.Panes.Right)); // (the live column stays)
        columns.Settings.Visible = false;
        columns.Settings.Dock = DockStyle.Left;
        area.SetChildIndex(columns.Settings, index);
        Fold(false);
        columns.AssertOrder();
    });

    // ---- Esc in a drag, and a drag whose mouse was taken away (review of a118) ----

    private static bool SendEsc(Form window, bool held = false)
    {
        object[] key = [Message.Create(0, 0x100, (nint)(int)Keys.Escape, held ? 1 << 30 : 0), Keys.Escape];
        return (bool)window.GetType().GetMethod("ProcessCmdKey", Part)!.Invoke(window, key)!;
    }

    // A show runs (its window made, not shown), the main window's keys and the keyboard hook's router wired as in the app.
    private static void WithShow(Action<Columns, FrmLaunchShow, GlobalShortcutRouter, ShowEnd> check) => WithColumns(columns =>
    {
        var changed = Gf.Show.GetType().GetField("RunningChanged", Part)!;
        var (watchers, running, mayBeUp, dual, main) = (changed.GetValue(Gf.Show), Gf.Show.Running, Gf.Show.PowerPointShowMayBeUp, Gf.OutputScreen.Dual, FrmMain.frmMain);
        var mainForm = typeof(FrmMain).GetProperty("frmMain")!;
        changed.SetValue(Gf.Show, null);
        using var show = new FrmLaunchShow();
        using var search = new ToolStripTextBox();
        var end = new ShowEnd(show);
        var router = new GlobalShortcutRouter(_ => false, (_, _) => { }, end.Posted.Add);
        try
        {
            Gf.Show.Running = true;
            Gf.OutputScreen.Dual = true;
            show.OnMessage += (_, _) => end.ByItsWindow++;
            _ = (show.Handle, columns.Main.Handle);
            foreach (var (name, value) in new (string, object)[] { ("LiveShow", show), ("Main_UnifiedSearch", search), ("_usedKeys", new UsedKeys()), ("_globalShortcuts", router) })
                columns.Set(name, value);
            columns.Call("WireMediaKeys");
            mainForm.SetValue(null, columns.Form);
            check(columns, show, router, end);
        }
        finally
        {
            changed.SetValue(Gf.Show, null); // (the test form's own watch)
            (Gf.Show.Running, Gf.Show.PowerPointShowMayBeUp, Gf.OutputScreen.Dual) = (running, mayBeUp, dual);
            changed.SetValue(Gf.Show, watchers);
            mainForm.SetValue(null, main);
        }
    });

    // What asked the show to end: the main window, the show window itself, the hook (Posted: its actions).
    private sealed class ShowEnd(FrmLaunchShow show)
    {
        internal readonly System.Collections.Generic.List<MediaKeyAction> Posted = [];
        internal int ByItsWindow;
        internal bool ByTheMainWindow => (bool)typeof(FrmLaunchShow).GetField("endShowRequestPending", Part)!.GetValue(show)!;
    }

    private static void StartDrag(Columns columns)
    {
        columns.Mouse("OnMouseDown", 1);
        columns.Mouse("OnMouseMove", 201);
        Assert.True(columns.Edge.Capture);
    }

    // The drag is over with the button still down: the later move and release do nothing, and the next drag works.
    private static void AssertNothingApplied(Columns columns)
    {
        Assert.False(columns.Edge.Capture);
        Assert.Equal((columns.Normal, 0), (columns.Settings.Width, columns.Wanted));
        columns.Mouse("OnMouseMove", 301);
        columns.Mouse("OnMouseUp", 301);
        Assert.Equal((columns.Normal, 0), (columns.Settings.Width, columns.Wanted));
        columns.AssertOrder();
        columns.Drag(120);
        Assert.Equal((columns.Normal + 120, columns.Normal + 120), (columns.Settings.Width, columns.Wanted));
    }

    [DesktopFact]
    public void EscInADragCancelsItAndTheShowStays() => WithShow((columns, _, _, end) =>
    {
        StartDrag(columns);
        Assert.True(SendEsc(columns.Form));
        SendEsc(columns.Form, held: true);
        Assert.False(end.ByTheMainWindow);
        AssertNothingApplied(columns);
        Assert.True(SendEsc(columns.Form)); // after the drag: the show's again
        Assert.True(end.ByTheMainWindow);
    });

    [DesktopFact]
    public void EscWithNoDragEndsTheShow() => WithShow((columns, _, _, end) =>
    {
        columns.Drag(0);
        Assert.True(SendEsc(columns.Form));
        Assert.True(end.ByTheMainWindow);
    });

    [DesktopFact]
    public void EscInTheShowWindowCancelsADragToo() => WithShow((columns, show, _, end) =>
    {
        StartDrag(columns);
        SendEsc(show);
        SendEsc(show, held: true); // (this window acts on a held key's repeats)
        Assert.Equal(0, end.ByItsWindow);
        AssertNothingApplied(columns);
        SendEsc(show);
        SendEsc(show, held: true);
        Assert.Equal(2, end.ByItsWindow); // (as before)
    });

    // The hook has Esc before any window: a video over the output, a live video, the live deck's slide show in front.
    [DesktopTheory]
    [InlineData("App", true, false, "CloseVideo", true)]
    [InlineData("Other", true, false, "CloseVideo", false)]
    [InlineData("App", false, true, "CloseVideo", true)]
    [InlineData("LiveDeck", false, false, "EndShow", true)]
    public void EscTakenByTheHookCancelsADragToo(string front, bool video, bool liveVideo, string action, bool taken) => WithShow((columns, _, router, end) =>
    {
        router.Front = () => Enum.Parse<KeyboardFront>(front);
        router.VideoOnScreen = () => video;
        router.LiveVideoPlaying = () => liveVideo;
        bool Esc()
        {
            var key = new KeyEventArgs(Keys.Escape);
            router.OnMediaKeyDown(null, key);
            router.OnMediaKeyDown(null, new KeyEventArgs(Keys.Escape)); // (held)
            router.OnMediaKeyUp(null, new KeyEventArgs(Keys.Escape));
            return key.Handled;
        }

        StartDrag(columns);
        Assert.Equal(taken, Esc());
        Application.DoEvents(); // (the cancel is posted, as all the hook's work)
        Assert.Empty(end.Posted);
        AssertNothingApplied(columns);
        Assert.Equal(taken, Esc());
        Assert.Equal([action], end.Posted.ConvertAll(done => done.ToString()));
    });

    [DesktopFact]
    public void ADragThatLosesTheMouseIsNotApplied() => WithColumns(columns =>
    {
        StartDrag(columns);
        using var other = new Panel();
        other.Capture = true;
        AssertNothingApplied(columns);
    });

    // Windows' own messages for the press and the release: the mouse taken and given back in them does not end the drag.
    [DesktopFact]
    public void ARealPressAndReleaseApplyTheDrag() => WithColumns(columns =>
    {
        columns.Host.Show();
        nint at = 100 << 16 | 1;
        SendMessage(columns.Edge.Handle, 0x201 /* WM_LBUTTONDOWN */, 1, at);
        Assert.True(columns.Edge.Capture);
        columns.Mouse("OnMouseMove", 201);
        SendMessage(columns.Edge.Handle, 0x202 /* WM_LBUTTONUP */, 0, at + 200);
        Assert.False(columns.Edge.Capture);
        Assert.Equal((columns.Normal + 200, columns.Normal + 200), (columns.Settings.Width, columns.Wanted));
    });

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    // A narrower window while the edge is held: the width wanted before stays, not the one shown at the press.
    [DesktopFact]
    public void ACancelledDragKeepsTheWidthWantedInAWindowSizedMeanwhile() => WithColumns(columns =>
    {
        int wide = columns.Wanted = columns.Normal + 300;
        StartDrag(columns);
        columns.Host.Width -= columns.Room - wide + 120;
        columns.Edge.Capture = false;
        columns.Mouse("OnMouseUp", 301);
        Assert.Equal((wide - 120, wide), (columns.Settings.Width, columns.Wanted));
    });

    // The Splitter handles waiting messages while it applies a release: a quick second press comes there, inside the first
    // release (its own release too, or after it), and the first one's width must not come back. (By 0, or a hand's small slip.)
    [DesktopTheory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(2, false)]
    [InlineData(2, true)]
    public void ASecondPressInsideTheFirstReleaseGivesTheDefaultWidth(int slip, bool releasedThereToo) => WithColumns(columns =>
    {
        columns.Host.Show();
        columns.Wanted = columns.Least;
        nint at = 100 << 16 | 1, window = columns.Edge.Handle;
        SendMessage(window, 0x201 /* WM_LBUTTONDOWN */, 1, at);
        if (slip != 0) columns.Mouse("OnMouseMove", 1 + slip);
        PostMessage(window, 0x203 /* WM_LBUTTONDBLCLK */, 1, at);
        if (releasedThereToo) PostMessage(window, 0x202, 0, at);
        SendMessage(window, 0x202 /* WM_LBUTTONUP */, 0, at + slip);
        Application.DoEvents();
        if (!releasedThereToo) SendMessage(window, 0x202, 0, at);
        Application.DoEvents();
        Assert.Equal((columns.Normal, 0), (columns.Settings.Width, columns.Wanted));
        Assert.False(columns.Edge.Capture);
    });

    // Off the screens and never the active window.
    private sealed class UnseenForm : Form
    {
        protected override bool ShowWithoutActivation => true;

        // The main window's keys (FrmMain itself cannot be shown here): WinForms asks them as in the app.
        internal Func<Message, Keys, bool> KeyTaken = (_, _) => false;
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData) => KeyTaken(msg, keyData) || base.ProcessCmdKey(ref msg, keyData);
    }

    // ---- a119: Esc in a drag of the window's other handles: the SplitContainers, the slides row's, the caption tab's ----

    private static void MouseOn(Control control, string handler, int x, int y) =>
        typeof(Control).GetMethod(handler, Part)!.Invoke(control, [new MouseEventArgs(MouseButtons.Left, 1, x, y, 0)]);

    private static void DragMain(Columns columns, int by, bool release = true)
    {
        int x = columns.Main.SplitterRectangle.X + 1;
        columns.Main.Capture = true; // (what Windows' press does first)
        MouseOn(columns.Main, "OnMouseDown", x, 100);
        if (by != 0) MouseOn(columns.Main, "OnMouseMove", x + by, 100);
        if (release) MouseOn(columns.Main, "OnMouseUp", x + by, 100);
    }

    // The drag is over with the button still down.
    private static void AssertMainKept(Columns columns)
    {
        Assert.False(columns.Main.Capture);
        Assert.Equal(300, columns.Main.SplitterDistance);
        MouseOn(columns.Main, "OnMouseMove", 420, 100);
        MouseOn(columns.Main, "OnMouseUp", 420, 100);
        Assert.Equal(300, columns.Main.SplitterDistance);
        DragMain(columns, 60);
        Assert.Equal(360, columns.Main.SplitterDistance);
    }

    private static bool HookEsc(GlobalShortcutRouter router)
    {
        var key = new KeyEventArgs(Keys.Escape);
        router.OnMediaKeyDown(null, key);
        var repeat = new KeyEventArgs(Keys.Escape);
        router.OnMediaKeyDown(null, repeat);
        Assert.Equal(key.Handled, repeat.Handled);
        router.OnMediaKeyUp(null, new KeyEventArgs(Keys.Escape));
        return key.Handled;
    }

    private static void SetHook(GlobalShortcutRouter router, string front, bool video, bool liveVideo) =>
        (router.Front, router.VideoOnScreen, router.LiveVideoPlaying) = (() => Enum.Parse<KeyboardFront>(front), () => video, () => liveVideo);

    // The hook takes the key from Windows, so the SplitContainer's own message filter never has it (by: 0: pressed, not moved yet).
    [DesktopTheory]
    [InlineData("App", true, false, "CloseVideo", true, 80)]
    [InlineData("App", true, false, "CloseVideo", true, 0)]
    [InlineData("Other", true, false, "CloseVideo", false, 80)]
    [InlineData("App", false, true, "CloseVideo", true, 80)]
    [InlineData("LiveDeck", false, false, "EndShow", true, 80)]
    public void EscTakenByTheHookCancelsASplitContainersDrag(string front, bool video, bool liveVideo, string action, bool taken, int by) => WithShow((columns, _, router, end) =>
    {
        SetHook(router, front, video, liveVideo);
        DragMain(columns, by, release: false);
        Assert.Equal(taken, HookEsc(router));
        Application.DoEvents();
        Assert.Empty(end.Posted);
        AssertMainKept(columns);
        Assert.Equal(taken, HookEsc(router));
        Assert.Equal([action], end.Posted.ConvertAll(done => done.ToString()));
    });

    // With no hook the SplitContainer's own filter has the press, whichever window of the app has the keyboard; the repeats
    // come after it (the show window acts on them).
    [DesktopTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheRepeatsOfTheEscASplitContainerTookDoNothing(bool inTheShowWindow) => WithShow((columns, show, _, end) =>
    {
        Form window = inTheShowWindow ? show : columns.Form;
        DragMain(columns, 80, release: false);
        var press = Message.Create(show.Handle, 0x100, (nint)(int)Keys.Escape, 0);
        Assert.True(Application.FilterMessage(ref press));
        SendEsc(window, held: true);
        SendEsc(window, held: true);
        Assert.Equal((0, false), (end.ByItsWindow, end.ByTheMainWindow));
        AssertMainKept(columns);
        SendEsc(window);
        Assert.Equal((inTheShowWindow ? 1 : 0, !inTheShowWindow), (end.ByItsWindow, end.ByTheMainWindow));
    });

    // The mouse held on something else is no drag of a handle: Esc is the show's.
    [DesktopFact]
    public void EscWithTheMouseHeldElsewhereIsTheShows() => WithShow((columns, _, router, end) =>
    {
        SetHook(router, "App", video: true, liveVideo: false);
        columns.Header.Capture = true;
        Assert.True(HookEsc(router));
        columns.Main.Capture = true; // (pressed with another button: no drag begun)
        Assert.True(HookEsc(router));
        Assert.Equal([MediaKeyAction.CloseVideo, MediaKeyAction.CloseVideo], end.Posted);
        Assert.True(SendEsc(columns.Form));
        Assert.True(end.ByTheMainWindow);
        columns.Main.Capture = false;
    });

    private static Panel AddSlidesGrip(Columns columns, SplitContainer output)
    {
        var grip = new Panel { Dock = DockStyle.Bottom, Height = 8 };
        columns.Panes.Panel2.Controls.AddRange([output, grip]);
        foreach (var (name, value) in new (string, object)[] { ("_nextSlidesGrip", grip), ("_nextSlides", new FlowLayoutPanel { Dock = DockStyle.Bottom }),
            ("_nextSlidesTimer", new Timer()), ("_nextSlideRows", 1), ("splitContainerOutput", output) })
            columns.Set(name, value);
        columns.Call("HookNextSlidesGrip");
        return grip;
    }

    [DesktopTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void EscInADragOfTheSlidesRowsGripPutsTheRowsBack(bool byTheHook) => WithShow((columns, _, router, end) =>
    {
        using var output = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, Panel2Collapsed = true };
        var grip = AddSlidesGrip(columns, output);
        SetHook(router, "App", video: true, liveVideo: false);
        grip.Capture = true;
        MouseOn(grip, "OnMouseDown", 5, 4);
        MouseOn(grip, "OnMouseMove", 5, -60);
        Assert.Equal(2, columns.Form.NextSlideRows);
        if (byTheHook) Assert.True(HookEsc(router));
        else Assert.True(SendEsc(columns.Form));
        Application.DoEvents();
        Assert.Equal((1, false), (columns.Form.NextSlideRows, grip.Capture));
        MouseOn(grip, "OnMouseMove", 5, -90);
        Assert.Equal(1, columns.Form.NextSlideRows);
        Assert.Empty(end.Posted);
        Assert.False(end.ByTheMainWindow);
        Assert.True(SendEsc(columns.Form));
        Assert.True(end.ByTheMainWindow);
    });

    // A change of the rows fits the live list to the picture, or leaves the fit for later while the picture or its column is
    // hidden: both as at the press, also when the rows are at their old number again (moves: past the snap, and back).
    [DesktopTheory]
    [InlineData("", false, -60)]
    [InlineData("", false, -60, 4)]
    [InlineData("picture", false, -60)]
    [InlineData("picture", false, -60, 4)]
    [InlineData("picture", true, -60)]
    [InlineData("column", false, -60)]
    [InlineData("column", false, -60, 4)]
    [InlineData("column", true, -60)]
    public void EscInADragOfTheSlidesRowsGripPutsTheLiveListBack(string hidden, bool fitLeft, params int[] moves) => WithShow((columns, _, _, _) =>
    {
        using var output = new SplitContainer { Orientation = Orientation.Horizontal, Size = new Size(700, 550), SplitterWidth = 5 };
        Panel picture = new() { Dock = DockStyle.Fill }, status = new() { Dock = DockStyle.Top, Height = 27 }, buttons = new() { Dock = DockStyle.Top, Height = 31 };
        output.Panel2.Controls.AddRange([picture, status, buttons]);
        var grip = AddSlidesGrip(columns, output);
        output.CreateControl();
        output.SplitterDistance = 250;
        var row = (Control)typeof(FrmMain).GetField("_nextSlides", Part)!.GetValue(columns.Form)!;
        foreach (var (name, value) in new (string, object)[] { ("panelOutputBottom", picture), ("panel8", status), ("panel2", buttons),
            ("_nextSlideSize", new Size(107, 60)), ("_fitOutputWhenShown", fitLeft) })
            columns.Set(name, value);
        columns.Call("PlaceNextSlides");
        int rowHeight = row.Height;
        row.SizeChanged += (_, _) => output.Height = 550 + rowHeight - row.Height; // (as docked over the row, which is not shown here)
        if (hidden == "picture") output.Panel2Collapsed = true;
        if (hidden == "column")
        {
            var type = typeof(FrmMain).GetField("_captionConsole", Part)!.FieldType;
            var console = RuntimeHelpers.GetUninitializedObject(type);
            var strip = RuntimeHelpers.GetUninitializedObject(type.GetProperty("Strip", Part)!.PropertyType);
            strip.GetType().GetField("CaptionTab", Part)!.SetValue(strip, new System.Windows.Controls.RadioButton { IsChecked = true });
            type.GetField("<Strip>k__BackingField", Part)!.SetValue(console, strip);
            columns.Set("_captionConsole", console);
            output.Visible = false;
        }
        (int, int, int, bool) State() => (columns.Form.NextSlideRows, output.Height, output.SplitterDistance,
            (bool)typeof(FrmMain).GetField("_fitOutputWhenShown", Part)!.GetValue(columns.Form)!);
        Assert.Equal((1, 550, 250, fitLeft), State());

        grip.Capture = true;
        MouseOn(grip, "OnMouseDown", 5, 4);
        foreach (int y in moves) MouseOn(grip, "OnMouseMove", 5, y);
        Assert.Equal(moves.Length == 1 ? 2 : 1, columns.Form.NextSlideRows);
        Assert.NotEqual((1, 550, 250, false), State()); // (the drag did change something)
        Assert.True(SendEsc(columns.Form));
        Assert.Equal((1, 550, 250, fitLeft), State());
    });

    // The caption tab: WPF in an ElementHost, which has a key before the main window's ProcessCmdKey. Its Esc (hide the caption)
    // is on the console's preview of the key, the main window's own look at the keys around it, as OpenCaptions makes them.
    [DesktopTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void EscInADragOfTheCaptionTabsSplitterStopsBeforeTheTab(bool byTheHook) => WithShow((columns, _, router, end) =>
    {
        var splitter = new System.Windows.Controls.GridSplitter { Height = 4, HorizontalAlignment = System.Windows.HorizontalAlignment.Stretch,
            ResizeDirection = System.Windows.Controls.GridResizeDirection.Rows, ResizeBehavior = System.Windows.Controls.GridResizeBehavior.PreviousAndNext };
        var grid = new System.Windows.Controls.Grid { Focusable = true };
        foreach (var height in new[] { new System.Windows.GridLength(1, System.Windows.GridUnitType.Star), System.Windows.GridLength.Auto, new System.Windows.GridLength(200) })
            grid.RowDefinitions.Add(new() { Height = height });
        System.Windows.Controls.Grid.SetRow(splitter, 1);
        grid.Children.Add(splitter);
        int hidden = 0;
        grid.PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape && !e.IsRepeat) hidden++; };
        var tab = new System.Windows.Controls.Border { Child = grid };
        tab.PreviewKeyDown += typeof(FrmMain).GetMethod("CaptionTabKey", Part)!.CreateDelegate<System.Windows.Input.KeyEventHandler>(columns.Form);
        using var host = new System.Windows.Forms.Integration.ElementHost { Dock = DockStyle.Fill, Child = tab };
        columns.Panes.Panel2.Controls.Add(host);
        host.BringToFront();
        columns.Set("_captionTabHost", host);
        ((UnseenForm)columns.Host).KeyTaken = (msg, key) => (bool)typeof(FrmMain).GetMethod("ProcessCmdKey", Part)!.Invoke(columns.Form, [msg, key])!;
        columns.Host.Show();
        Gf.Show.Running = false; // (the tab's Esc, not the show's)
        SetHook(router, "App", video: true, liveVideo: false);
        Application.DoEvents();
        host.Focus();
        System.Windows.Input.Keyboard.Focus(grid);

        // (a press, its repeats, the release)
        void Esc(int repeats = 0)
        {
            nint window = ((System.Windows.Interop.HwndSource)System.Windows.PresentationSource.FromVisual(grid)!).Handle;
            for (int i = 0; i <= repeats; i++) PostMessage(window, 0x100, (nint)(int)Keys.Escape, i > 0 ? 1 << 30 | 0x10001 : 0x10001);
            PostMessage(window, 0x101, (nint)(int)Keys.Escape, unchecked((nint)(int)0xC0010001));
            Application.DoEvents();
        }

        Esc();
        Assert.Equal(1, hidden); // (no drag: the tab's own)

        var press = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = System.Windows.UIElement.MouseLeftButtonDownEvent };
        splitter.RaiseEvent(press);
        Assert.True(splitter.IsDragging);
        splitter.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(0, -60));
        Assert.NotEqual(200, grid.RowDefinitions[2].Height.Value);
        if (byTheHook) Assert.True(HookEsc(router));
        else Esc(repeats: 2);
        Application.DoEvents();
        Assert.Equal((1, false, 200.0), (hidden, splitter.IsDragging, grid.RowDefinitions[2].Height.Value));
        Assert.Empty(end.Posted);
        Esc();
        Assert.Equal(2, hidden);

        StartDrag(columns); // the panel's edge, the keyboard in the tab
        Esc(repeats: 2);
        AssertNothingApplied(columns);
        Assert.Equal(2, hidden);
    });

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(nint window, int message, nint wParam, nint lParam);

    // ---- a121: Esc in a drag and drop (Windows' own: DoDragDrop returns when it ends) ----

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        internal int Size, Flags;
        internal nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        internal Rectangle CaretBounds;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint thread, ref GuiThreadInfo info);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ScreenToClient(nint window, ref Point at);

    // The drag waits for the mouse, then asks its source over and over. (The real pointer is not moved.)
    private static System.Threading.Timer MouseForTheDrag()
    {
        Application.OleRequired();
        uint thread = GetCurrentThreadId();
        int at = 0;
        return new System.Threading.Timer(_ =>
        {
            var info = new GuiThreadInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<GuiThreadInfo>() };
            if (!GetGUIThreadInfo(thread, ref info) || info.Capture == 0) return;
            var to = Cursor.Position; // (Windows takes the place from the message: the pointer's own, or the drag goes elsewhere)
            ScreenToClient(info.Capture, ref to);
            PostMessage(info.Capture, 0x200 /* WM_MOUSEMOVE */, 1 /* the button down */, (to.Y << 16) | ((to.X + ++at % 2) & 0xFFFF));
        }, null, 30, 30);
    }

    // Windows runs one drag at a time on a desktop. While another program's drag runs or hangs (one left by another test host
    // waits until the mouse moves), DoDragDrop fails at once and asks its source nothing. A drag that was not asked anything is
    // the desktop's doing only when a plain one, without the app, is refused too: the test is then skipped. Else it is tried
    // again (the other may just have ended), and one the app does not start at all fails.
    private static void DragOrSkip(Func<bool> asked, Action drag)
    {
        for (int i = 0; i < 3 && !asked(); i++)
        {
            drag();
            if (!asked() && APlainDragIsRefused()) throw new DesktopRefusesException("Windows refused the drag, and a plain one without the app too: another program's drag runs (or hangs) on this desktop.");
        }
        Assert.True(asked(), "The app started no drag, though Windows runs one.");
    }

    private static bool APlainDragIsRefused()
    {
        bool asked = false;
        using var plain = new Control();
        plain.QueryContinueDrag += (_, e) => (asked, e.Action) = (true, DragAction.Cancel);
        using var mouse = MouseForTheDrag();
        plain.DoDragDrop(new DataObject("axicultus test", ""), DragDropEffects.Link);
        return !asked;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern nint WindowFromPoint(Point at);
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern int GetClassName(nint window, System.Text.StringBuilder name, int size);

    /// <summary>One real drag of the app's, watched: over a window of the test's own that cannot be seen and stays under the
    /// pointer. What came there is noted and checked after the drag (Windows would lose an exception in a drop's handlers). The
    /// drag always ends: the test cancels it when its time is out.</summary>
    private sealed class WatchedDrag : IDisposable
    {
        private readonly UnseenForm _target = new() { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, TopMost = true, Opacity = .01, AllowDrop = true };
        private readonly Timer _timer = new() { Interval = 30 };
        private readonly Control _source;
        private readonly Func<DragEventArgs, string> _what;
        private readonly System.Collections.Generic.HashSet<string> _came = [];
        private readonly System.Collections.Generic.List<string> _dropped = [];
        private bool _asked, _heard, _gaveUp;
        private int _left = 200; // (of 30 ms: a drag that never comes over the window, or is not ended by the test)
        private string _over = "";
        private readonly System.Text.StringBuilder _trail = new(); // for a failure's message
        private DragAction _ended;

        internal bool Over { get; private set; } // over the test's window, and that one is under the pointer
        internal bool Entered => _came.Count > 0;
        internal Action Tick = () => { }; // each 30 ms while the drag is over the window
        internal Action Worked = () => { }; // the drop, or that the drag left
        internal Func<QueryContinueDragEventArgs, DragAction> Ask = _ => DragAction.Continue;

        internal WatchedDrag(Control source, Func<DragEventArgs, string> what, DragDropEffects takes = DragDropEffects.Link)
        {
            (_source, _what) = (source, what);
            _target.DragEnter += (_, e) =>
            {
                Over = true;
                _trail.Append($" {_left} entered;");
                _came.Add($"{_what(e)}, offered {e.AllowedEffect}");
                e.Effect = takes;
            };
            _target.DragLeave += (_, _) => 
            {
                Over = false;
                _trail.Append($" {_left} left;");
                Worked();
            };
            _target.DragDrop += (_, e) =>
            {
                _dropped.Add($"{_what(e)}, {e.Effect}{(_target.Bounds.Contains(e.X, e.Y) ? "" : " elsewhere")}");
                Worked();
            };
            source.QueryContinueDrag += (_, e) =>
            {
                _asked = true;
                e.Action = _heard && Over && WindowFromPoint(Cursor.Position) == _target.Handle ? Ask(e) : DragAction.Continue;
                if (_left > 0 || e.Action != DragAction.Continue) return;
                _gaveUp = true;
                e.Action = DragAction.Cancel;
            };
            _timer.Tick += (_, _) =>
            {
                _left--;
                Follow();
                nint over = WindowFromPoint(Cursor.Position);
                var name = new System.Text.StringBuilder(256);
                string was = _over;
                _over = over == _target.Handle ? "" : over != 0 && GetClassName(over, name, name.Capacity) > 0 ? $"a window of the class {name}" : "no window of this desktop";
                if (_over != was) _trail.Append($" {_left} under the pointer: {(_over == "" ? "the test's window" : _over)};");
                if (_asked && !_heard) // (after the app's own listener: how the drag goes on in the end)
                {
                    _heard = true;
                    source.QueryContinueDrag += (_, e) => _ended = e.Action;
                }
                if (Over) Tick();
            };
            Follow();
        }

        private void Follow() => _target.Bounds = new Rectangle(Cursor.Position.X - 60, Cursor.Position.Y - 60, 120, 120);

        internal void Run(Action drag)
        {
            _target.Show();
            using var mouse = MouseForTheDrag();
            _timer.Start();
            DragOrSkip(() => _asked, drag);
            _timer.Stop();
            if (Entered && !(_gaveUp && _over != "")) return;
            Assert.True(_gaveUp, "The drag ended before it came over a window, and the test did not end it: the app did.");
            Assert.True(_over != "", "The drag never came over the test's window, though that one lies under the pointer.");
            throw new DesktopRefusesException($"The drag could not go on over the test's window: {_over} is under the pointer.");
        }

        // What was offered to the window, what was dropped on it, and how the drag ended.
        internal void Expect(string what, bool dropped, DragAction ended)
        {
            Assert.Equal([$"{what}, offered Link"], _came);
            Assert.Equal(dropped ? [$"{what}, Link"] : [], _dropped);
            Assert.True((_ended, _gaveUp) == (ended, false), $"The drag ended with {_ended}{(_gaveUp ? " when the test's time was out" : "")}, not with {ended}:{_trail}");
        }

        public void Dispose()
        {
            _timer.Dispose();
            _target.Dispose();
        }
    }

    // Runs the list's own drag handler; the button counts as held until Esc comes or it has gone on long enough. What the drag
    // carries is what the worship list takes for this list's rows (or the Bible text's passage); it is never dropped.
    private static bool DragEndsByEsc(Columns columns, string source, string handler, Action inTheDrag)
    {
        Control list = source == "BibleText" ? new RichTextBox { Text = "a" } : new ListView();
        columns.Panes.Panel2.Controls.Add(list);
        (list as RichTextBox)?.SelectAll();
        columns.Set(source, list);
        bool byEsc = false;
        int ticks = 0;
        using var drag = new WatchedDrag(list, e => (string)typeof(FrmMain).GetMethod("DragDropItemType", Part)!.Invoke(columns.Form, [e])!);
        drag.Tick = () =>
        {
            if (++ticks == 1) inTheDrag();
        };
        drag.Ask = e =>
        {
            byEsc |= e.EscapePressed;
            return e.EscapePressed || ticks > 10 ? DragAction.Cancel : DragAction.Continue;
        };
        object args = source == "BibleText" ? new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0) : new ItemDragEventArgs(MouseButtons.Left);
        drag.Run(() => typeof(FrmMain).GetMethod(handler, Part)!.Invoke(columns.Form, [list, args]));
        drag.Expect(source switch { "WorshipListItems" => "WorshipList", "BibleText" => "BiblePassage", _ => source }, dropped: false, DragAction.Cancel);
        Assert.InRange(ticks, 1, 30); // (it did run)
        return byEsc;
    }

    // What Windows' loop needs: the key's own message. With the key taken by the hook there is none.
    [DesktopTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void ADragAndDropEndsByTheMessageOfEscOnly(bool sent) => WithShow((columns, _, _, _) =>
        Assert.Equal(sent, DragEndsByEsc(columns, "SongsList", "SongsList_ItemDrag", () =>
        {
            if (sent) PostMessage(columns.Main.Handle, 0x100, (nint)(int)Keys.Escape, 0x10001);
        })));

    [DesktopTheory]
    [InlineData("WorshipListItems", "WorshipList_ItemDrag", "App", "CloseVideo")]
    [InlineData("WorshipListItems", "WorshipList_ItemDrag", "Other", "CloseVideo")]
    [InlineData("WorshipListItems", "WorshipList_ItemDrag", "LiveDeck", "EndShow")]
    [InlineData("SongsList", "SongsList_ItemDrag", "App", "CloseVideo")]
    [InlineData("InfoScreenList", "InfoScreenList_ItemDrag", "App", "CloseVideo")]
    [InlineData("PowerpointList", "PowerpointList_ItemDrag", "App", "CloseVideo")]
    [InlineData("MediaList", "MediaList_ItemDrag", "App", "CloseVideo")]
    [InlineData("BibleText", "BibleText_MouseDown", "App", "CloseVideo")]
    public void EscInADragAndDropCancelsItOnly(string source, string handler, string front, string action) => WithShow((columns, show, router, end) =>
    {
        SetHook(router, front, video: action == "CloseVideo", liveVideo: false);
        bool taken = front != "Other";
        Assert.True(DragEndsByEsc(columns, source, handler, () => Assert.Equal(taken, HookEsc(router))));
        Application.DoEvents();
        Assert.Empty(end.Posted);
        SendEsc(columns.Form, held: true); // (the press's repeats, had the hook been off)
        SendEsc(show, held: true);
        Assert.Equal((0, false), (end.ByItsWindow, end.ByTheMainWindow));
        Assert.Equal(taken, HookEsc(router));
        Assert.Equal([action], end.Posted.ConvertAll(done => done.ToString()));
        Assert.True(SendEsc(columns.Form));
        Assert.True(end.ByTheMainWindow);
    });

    // Windows calls the drop's handler inside DoDragDrop, and its work can take long (a PowerPoint file's slides) and handle
    // messages: Esc then is the show's. A real drop, or one the target does not take (it hears that the drag left), on a window
    // of the test's own that cannot be seen and stays under the pointer; the drag is let go over that window only.
    [DesktopTheory]
    [InlineData(true, "App", "CloseVideo")]
    [InlineData(true, "LiveDeck", "EndShow")]
    [InlineData(false, "App", "CloseVideo")]
    public void EscWhileADropIsWorkedOnIsTheShows(bool taken, string front, string action) => WithShow((columns, _, router, end) =>
    {
        SetHook(router, front, video: action == "CloseVideo", liveVideo: false);
        using var list = new ListView();
        columns.Panes.Panel2.Controls.Add(list);
        bool letGo = false;
        var work = new System.Collections.Generic.List<string>();
        // (Windows adds IsShowing... formats of its own for the picture at the pointer.)
        using var drag = new WatchedDrag(list, e => $"{string.Join(",", Array.FindAll(e.Data!.GetFormats(), format => !format.StartsWith("IsShowing")))}: {e.Data.GetData("axicultus test")}", taken ? DragDropEffects.Link : DragDropEffects.None);
        drag.Ask = _ =>
        {
            letGo = true;
            return DragAction.Drop;
        };
        drag.Worked = () =>
        {
            if (!letGo) return;
            HookEsc(router);
            Application.DoEvents();
            SendEsc(columns.Form);
            work.Add($"{string.Join(",", end.Posted)} main {end.ByTheMainWindow}");
        };
        drag.Run(() => typeof(FrmMain).GetMethod("DragAndDrop", Part)!.Invoke(columns.Form, [list, new DataObject("axicultus test", "a verse")]));
        drag.Expect("axicultus test: a verse", dropped: taken, DragAction.Drop);
        Assert.Equal([$"{action} main True"], work); // (once: the work of this drop)
    });

    // The key's message for Windows' loop comes when the drag has just ended by itself: it is marked, and is no Esc for the show
    // (also with a new press between).
    [DesktopTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCancelsOwnEscAfterTheDragDoesNothing(bool pressBetween) => WithShow((columns, _, _, end) =>
    {
        using var list = new ListView();
        columns.Panes.Panel2.Controls.Add(list);
        list.CreateControl();
        bool asked = false;
        ((UnseenForm)columns.Host).KeyTaken = (msg, key) =>
        {
            asked = true;
            return (bool)typeof(FrmMain).GetMethod("ProcessCmdKey", Part)!.Invoke(columns.Form, [msg, key])!;
        };
        columns.Set("_dragSource", list);
        Assert.True(SendEsc(columns.Form)); // (posts it)
        columns.Set("_dragSource", null);
        columns.Set("_escCancelledDrag", !pressBetween);
        Application.DoEvents();
        Assert.Equal((true, false, 0), (asked, end.ByTheMainWindow, end.ByItsWindow));
    });

    // A drag that fails with an exception leaves nothing behind either. (No drag runs here: Windows is given no data.)
    [DesktopFact]
    public void ADragLeavesNoListenerAndNoSource() => WithShow((columns, _, _, _) =>
    {
        object? Source() => typeof(FrmMain).GetField("_dragSource", Part)!.GetValue(columns.Form);
        using var list = new ListView();
        Assert.Throws<TargetInvocationException>(() => typeof(FrmMain).GetMethod("DragAndDrop", Part)!.Invoke(columns.Form, [list, null]));
        Assert.Null(Source());
        columns.Set("_dragSource", list);
        typeof(Control).GetMethod("OnQueryContinueDrag", Part)!.Invoke(list, [new QueryContinueDragEventArgs(0, false, DragAction.Drop)]);
        Assert.Same(list, Source());
        columns.Set("_dragSource", null);
    });

    // The window closed while its list is dragged from: the cancel, posted before, finds the list gone.
    [DesktopFact]
    public void ACancelAfterTheListIsGoneDoesNothing() => WithShow((columns, _, router, _) =>
    {
        SetHook(router, "App", video: true, liveVideo: false);
        var list = new ListView();
        list.CreateControl();
        columns.Set("_dragSource", list);
        Assert.True(HookEsc(router));
        list.Dispose();
        Application.DoEvents();
        SendEsc(columns.Form);
        columns.Set("_dragSource", null);
    });

    // A program that died in its drag never says that it left. A button held on something of this window is no such drag.
    [DesktopFact]
    public void EscAfterAnotherProgramDiedInItsDragIsTheShows() => WithShow((columns, _, router, end) =>
    {
        SetHook(router, "App", video: true, liveVideo: false);
        var platform = HookManager.Platform;
        try
        {
            var keys = new HeldButton { Down = true };
            HookManager.Platform = keys;
            columns.Set("_otherDragOver", true);
            columns.Header.Capture = true;
            Assert.True(HookEsc(router));
            Assert.Single(end.Posted);
            columns.Header.Capture = false;
            Assert.True(HookEsc(router)); // (forgotten)
            Assert.Equal(2, end.Posted.Count);

            columns.Set("_otherDragOver", true);
            keys.Down = false;
            HookEsc(router);
            keys.Down = true;
            HookEsc(router);
            Assert.Equal(4, end.Posted.Count);
        }
        finally { HookManager.Platform = platform; }
    });

    [Fact]
    public void TheMainWindowWatchesForOtherProgramsDrags()
    {
        var root = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (!System.IO.File.Exists(System.IO.Path.Combine(root.FullName, "Axicultus.sln"))) root = root.Parent!;
        string code = System.IO.File.ReadAllText(System.IO.Path.Combine(root.FullName, "Axicultuss", "Forms", "FrmMain.cs"));
        Assert.Matches(@"(?m)^\s*WatchOtherProgramsDrags\(this, WorshipListItems, PraiseBookItems, PreviewScreen\);", code);
    }

    // Another program's drag (it has the key and ends it). Only while a button is down.
    [DesktopTheory]
    [InlineData("Other", false, "CloseVideo")]
    [InlineData("App", true, "CloseVideo")]
    public void EscInAnotherProgramsDragOverTheWindowLeavesTheShow(string front, bool taken, string action) => WithShow((columns, _, router, end) =>
    {
        using Control window = new Panel(), list = new ListView();
        typeof(FrmMain).GetMethod("WatchOtherProgramsDrags", Part)!.Invoke(columns.Form, [new[] { window, list }]);
        Assert.True(window.AllowDrop);
        void Raise(string name, Control on, object args) => typeof(Control).GetMethod(name, Part)!.Invoke(on, [args]);
        var data = new DragEventArgs(new DataObject(), 1, 0, 0, DragDropEffects.Link, DragDropEffects.None);
        SetHook(router, front, video: true, liveVideo: false);
        var platform = HookManager.Platform;
        try
        {
            var keys = new HeldButton();
            HookManager.Platform = keys;
            int acted = 0;
            foreach (var target in new[] { window, list })
            {
                foreach (string ends in new[] { "OnDragLeave", "OnDragDrop" })
                {
                    keys.Down = true;
                    Raise("OnDragEnter", target, data);
                    Assert.Equal(DragDropEffects.None, data.Effect);
                    Assert.Equal(taken, HookEsc(router));
                    Assert.True(SendEsc(columns.Form));
                    Assert.Equal((acted, false), (end.Posted.Count, end.ByTheMainWindow));
                    keys.Down = false; // (it died there)
                    HookEsc(router);
                    Assert.Equal(++acted, end.Posted.Count);
                    keys.Down = true;
                    Raise(ends, target, ends == "OnDragDrop" ? data : EventArgs.Empty);
                    HookEsc(router);
                    Assert.Equal(++acted, end.Posted.Count);
                }
            }
            Assert.All(end.Posted, done => Assert.Equal(action, done.ToString()));
        }
        finally { HookManager.Platform = platform; }
    });

    private sealed class HeldButton : HookManager.HookApi
    {
        internal bool Down;
        internal override short AsyncState(Keys key) => (short)(Down && key == Keys.LButton ? -32768 : 0);
    }

    private static void WithColumns(Action<Columns> check) => MonitorPresentationTests.RunOnSta(() =>
    {
        using var columns = new Columns();
        try { check(columns); }
        // (the monitors went away while the test ran)
        catch (Exception) when (SystemInformation.MaxWindowTrackSize.Width < Columns.Wide) { throw new DesktopTooSmallException(Columns.Wide); }
    });

    // Without its monitors (asleep, taken off the bus, a remote session that ended) Windows has a desktop about 1024 wide, and
    // WinForms makes no window wider than that: the widths of this class say nothing then.
    [Fact]
    public void AWindowWiderThanTheDesktopIsNoFailureOfThePanel() => MonitorPresentationTests.RunOnSta(() =>
    {
        int desktop = SystemInformation.MaxWindowTrackSize.Width;
        var told = Assert.Throws<DesktopTooSmallException>(() => new Columns(desktop + 100));
        Assert.Equal($"the desktop is {desktop} wide; the test needs {desktop + 100}", told.Message);
    });
}
