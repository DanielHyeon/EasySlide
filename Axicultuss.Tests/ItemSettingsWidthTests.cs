using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Xunit;

namespace Axicultus.Tests;

// a118: the open item settings panel is widened by its right edge. (No window is seen: the controls are laid out without one or off the screens.)
public class ItemSettingsWidthTests
{
    private const BindingFlags Part = BindingFlags.Instance | BindingFlags.NonPublic;
    private const int Rail = 32, Grip = 4;

    // The same table in the WPF app's tests.
    [Theory]
    [InlineData(0, 340, 900, 340)] // never dragged
    [InlineData(200, 340, 900, 340)]
    [InlineData(500, 340, 900, 500)]
    [InlineData(1200, 340, 900, 900)]
    [InlineData(500, 340, 300, 340)] // no room even for the least
    [InlineData(900, 340, 900, 900)]
    public void TheWidthStaysBetweenTheLeastAndTheRoom(int wanted, int least, int room, int shown) =>
        Assert.Equal(shown, ItemSettingsWidth.Shown(wanted, least, room));

    // The main form cannot be made in a test: one without its constructor, with the parts the width rule reads, laid out as
    // BuildLiveView and SetItemSettingsShown(true) leave them.
    private sealed class Columns : IDisposable
    {
        internal readonly Form Host = new UnseenForm { ClientSize = new Size(1600, 600), StartPosition = FormStartPosition.Manual, Location = new Point(-20000, -20000), ShowInTaskbar = false };
        internal readonly SplitContainer Main = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 }, Panes = new() { Dock = DockStyle.Fill, Panel1Collapsed = true };
        internal readonly Panel Header = new() { Dock = DockStyle.Top, Height = 33 }, Settings = new() { Dock = DockStyle.Left }, SettingsRail = new() { Dock = DockStyle.Left, Width = Rail, Visible = false };
        internal readonly Splitter Edge = new() { Dock = DockStyle.Left, Width = Grip };
        private readonly GroupBox _group = new() { Width = 320 };
        private readonly FrmMain _form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));

        internal Columns()
        {
            GC.SuppressFinalize(_form);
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
        internal int Least => Get("SettingsWidth");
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

        internal void AssertOrder()
        {
            Assert.Equal(0, Settings.Left);
            Assert.Equal(Settings.Right, Edge.Left);
            Assert.Equal(Edge.Right, Panes.Left);
            Assert.Equal(Main.Panel2.Width, Panes.Right);
        }

        public void Dispose() => Host.Dispose();
    }

    [Fact]
    public void DraggingTheEdgeSizesThePanelOnRelease() => WithColumns(columns =>
    {
        columns.AssertOrder();
        int least = columns.Least, room = columns.Room;
        Assert.True(room > least + 200);
        Assert.Equal(least, columns.Settings.Width);

        columns.Mouse("OnMouseDown", 1);
        columns.Mouse("OnMouseMove", 101);
        Assert.Equal(least, columns.Settings.Width); // (a line only)
        columns.Mouse("OnMouseUp", 101);
        Assert.Equal((least + 100, least + 100), (columns.Settings.Width, columns.Wanted));
        columns.AssertOrder();

        columns.Drag(5000); // as far as the live column's least width, with the hidden rail beside it
        Assert.Equal((room, room), (columns.Settings.Width, columns.Wanted));
        Assert.Equal(columns.LiveLeast, columns.Panes.Width);

        columns.Drag(-5000);
        Assert.Equal(least, columns.Settings.Width);
        columns.AssertOrder();
    });

    [Fact]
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
    [Fact]
    public void ADragIsKeptWhenTheLiveSideIsSizedAtItsRelease() => WithColumns(columns =>
    {
        columns.Host.Show();
        columns.Mouse("OnMouseDown", 1);
        columns.Mouse("OnMouseMove", 201);
        columns.Host.BeginInvoke(() => columns.Host.Height -= 24);
        columns.Mouse("OnMouseUp", 201);
        Assert.Equal((columns.Least + 200, columns.Least + 200), (columns.Settings.Width, columns.Wanted));
    });

    // (What SaveLiveViewState writes; the save itself would go to the user's own settings here: the harness checks it.)
    [Fact]
    public void TheWidthSavedIsTheOneWantedInDip() => WithColumns(columns =>
    {
        columns.Wanted = 5000; // (shown clamped)
        Assert.True(columns.Settings.Width < 5000);
        Assert.Equal((int)Math.Round(5000 * 96.0 / columns.Dpi), columns.ToSave);
    });

    [Fact]
    public void ADoubleClickOnTheEdgeGivesTheDefaultWidth() => WithColumns(columns =>
    {
        columns.Wanted = columns.Least + 150;
        Assert.Equal(columns.Least + 150, columns.Settings.Width);
        typeof(Control).GetMethod("OnDoubleClick", Part)!.Invoke(columns.Edge, [EventArgs.Empty]);
        Assert.Equal((columns.Least, 0), (columns.Settings.Width, columns.Wanted));
    });

    [Fact]
    public void ANarrowerWindowTakesTheExtraWidthAndAWiderOneGivesItBack() => WithColumns(columns =>
    {
        int wide = columns.Wanted = columns.Least + 300;
        columns.Host.Width -= columns.Room - wide + 120;
        Assert.Equal(wide - 120, columns.Settings.Width);
        Assert.Equal(columns.LiveLeast, columns.Panes.Width);
        Assert.Equal(wide, columns.Wanted);
        columns.AssertOrder();
        columns.Host.Width += 400;
        Assert.Equal(wide, columns.Settings.Width);
    });

    // The window's MinimumSize only ever goes up until the next start: a wide panel must not raise it.
    [Fact]
    public void AWidePanelDoesNotRaiseTheWindowsLeastWidth() => WithColumns(columns =>
    {
        int Minimum()
        {
            typeof(FrmMain).GetMethod("ApplyHeaderMinimumWidths", BindingFlags.Static | BindingFlags.NonPublic)!
                .Invoke(null, [columns.Host, columns.Main, columns.Panes, null, columns.Header, 0, 0, 0, columns.Side]);
            return columns.Host.MinimumSize.Width;
        }

        int before = Minimum();
        columns.Wanted = columns.Least + 300;
        Assert.Equal(columns.Least + 300, columns.Settings.Width);
        Assert.Equal(columns.Least + Grip, columns.Side);
        Assert.Equal(before, Minimum());
        columns.Shown = false;
        Assert.Equal(Rail, columns.Side);
    });

    // A part folded away at the start gets its window when it first shows, which can change the docking order. (A window far off
    // the screens, not activated.)
    [Fact]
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
        columns.Wanted = columns.Least + 200; // (saved wide: not applied while folded)
        for (int turn = 0; turn < 2; turn++)
        {
            Fold(false);
            Assert.Equal(columns.Least + 200, columns.Settings.Width);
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

    // Off the screens and never the active window.
    private sealed class UnseenForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    private static void WithColumns(Action<Columns> check) => MonitorPresentationTests.RunOnSta(() =>
    {
        using var columns = new Columns();
        check(columns);
    });
}
