using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Threading;
using Axicultus.Captions;
using Xunit;
using WpfControls = System.Windows.Controls;

namespace Axicultus.Tests;

/// <summary>a047 Phase 2 review (design 2g): what the main form wires round the caption tab.</summary>
public sealed class CaptionWiringTests
{
    // 2g.1: what reaches the WPF dispatcher of the captions (queued work, a timer's tick) is logged and handled, not thrown
    // out of the message loop; once stopped, it is not caught any more.
    [Fact]
    public void ExceptionsThatReachTheCaptionsDispatcherAreLoggedAndHandled() => MonitorPresentationTests.RunOnSta(() =>
    {
        var dispatcher = Dispatcher.CurrentDispatcher;
        var logged = new List<string>();
        var stop = FrmMain.CatchCaptionExceptions(dispatcher, error => logged.Add(error.Message));
        dispatcher.BeginInvoke(() => throw new InvalidOperationException("queued"));
        var timer = new DispatcherTimer(DispatcherPriority.Normal, dispatcher) { Interval = TimeSpan.FromMilliseconds(10) };
        timer.Tick += (_, _) => { timer.Stop(); throw new InvalidOperationException("tick"); };
        timer.Start();
        Pump(dispatcher, () => logged.Count == 2);
        Assert.Equal(["queued", "tick"], logged);

        stop();
        dispatcher.BeginInvoke(() => throw new InvalidOperationException("after"));
        Assert.Throws<InvalidOperationException>(() => Pump(dispatcher, () => false, 300));
        Assert.Equal(2, logged.Count);
    });

    // a052 review S2: the dispatcher's catch is on before any WPF object of the form is made (the ATEM row is made before
    // the captions), once, in Form1_Load; the captions' start no longer attaches it.
    [Fact]
    public void TheWpfCatchIsOnBeforeTheAtemRowAndTheCaptions()
    {
        string forms = Path.Combine(Root(), "Axicultuss", "Forms");
        string load = File.ReadAllText(Path.Combine(forms, "FrmMain.cs"));
        load = load[load.IndexOf("private void Form1_Load", StringComparison.Ordinal)..];
        int catching = load.IndexOf("CatchCaptionExceptions(", StringComparison.Ordinal);
        Assert.InRange(catching, 0, load.IndexOf("StartAtem", StringComparison.Ordinal));
        Assert.True(catching < load.IndexOf("StartCaptions();", StringComparison.Ordinal));
        Assert.DoesNotContain("CatchCaptionExceptions(", File.ReadAllText(Path.Combine(forms, "FrmMain.Captions.cs")).Replace("static Action CatchCaptionExceptions(", ""));
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(dir!.FullName, "Axicultus.sln"))) dir = dir.Parent;
        return dir.FullName;
    }

    private static void Pump(Dispatcher dispatcher, Func<bool> done, int milliseconds = 3000)
    {
        var watch = Stopwatch.StartNew();
        while (!done() && watch.ElapsedMilliseconds < milliseconds)
        {
            var frame = new DispatcherFrame();
            dispatcher.BeginInvoke(DispatcherPriority.Background, () => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            Thread.Sleep(5);
        }
    }

    // 2g.3: the keyboard in a text box (or password box) of the caption tab or its settings window; not a button there,
    // not a text box elsewhere, not nothing.
    [Fact]
    public void ATextBoxOfTheCaptionsIsTold() => MonitorPresentationTests.RunOnSta(() =>
    {
        var text = new WpfControls.TextBox();
        var password = new WpfControls.PasswordBox();
        var button = new WpfControls.Button();
        var tab = new WpfControls.StackPanel { Children = { new WpfControls.Border { Child = text }, button } };
        var settings = new WpfControls.Grid { Children = { password } };
        var elsewhere = new WpfControls.TextBox();
        Assert.True(FrmMain.IsCaptionTextInput(text, tab, settings));
        Assert.True(FrmMain.IsCaptionTextInput(password, tab, settings));
        Assert.False(FrmMain.IsCaptionTextInput(button, tab, settings));
        Assert.False(FrmMain.IsCaptionTextInput(elsewhere, tab, settings));
        Assert.False(FrmMain.IsCaptionTextInput(null, tab, settings));
        Assert.False(FrmMain.IsCaptionTextInput(text, null, null)); // (no tab)
    });

    // code review: a slow double-click (the second press after the first click's wait has run past half way, held long)
    // is no pick: the list tells DoubleClick only at the second release, so the second press cancels the waiting click.
    [Fact]
    public void ASlowDoubleClickIsNoPick() => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list, picks) = PickList(doubleClickTime: 300);
        using (form) using (picks)
        {
            Select(list, 1);
            picks.Released(MouseButtons.Left); // the first click's release (0 ms)
            Wait(150);
            picks.Pressed(MouseButtons.Left, clicks: 2); // the second press (150 ms), held...
            Wait(400); // ...past the first click's wait (300 ms)
            picks.Released(MouseButtons.Left); // the second release
            picks.DoubleClicked();
            Wait(400);
            Assert.Null(picks.Picked);
        }
    });

    // code review: a key whose release never reached the list (Alt+Tab, the Windows key) leaves no stale state: the next
    // key that does not move the selection is no pick.
    [Fact]
    public void AKeyReleasedElsewhereLeavesNoStaleState() => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list, picks) = PickList(doubleClickTime: 300);
        using (form) using (picks)
        {
            Select(list, 1);
            picks.KeyPressed(); // pressed in the list, released elsewhere
            picks.FocusLost();
            Select(list, 2); // (a click elsewhere, a programme's own selection)
            picks.KeyPressed();
            picks.KeyReleased(Keys.Right); // did not move the selection
            Assert.Null(picks.Picked);
        }
    });

    private static (Form Form, ListView List, WorshipListPicks Picks) PickList(int doubleClickTime)
    {
        var form = new Form();
        var list = new ListView { View = View.Details, MultiSelect = false, HideSelection = false };
        list.Columns.Add("title");
        for (int i = 0; i < 4; i++) list.Items.Add(new ListViewItem(["row " + i, "T" + i]));
        form.Controls.Add(list);
        _ = form.Handle;
        _ = list.Handle;
        return (form, list, new WorshipListPicks(list, doubleClickTime));
    }

    private static void Select(ListView list, int row) { list.SelectedItems.Clear(); list.Items[row].Selected = true; }

    private static void Wait(int ms) { var watch = Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(5); } }

    // 2g.4, 2g.5: a pick is a left click once the double-click time passed with no double-click, or a key that moved the
    // selection; not a right click, a double-click, a key that left the selection, a key pressed elsewhere, Delete, nor
    // the row the app selected itself.
    [Fact]
    public void APickIsTheOperatorsLeftClickOrAKeyThatMovedTheSelection() => MonitorPresentationTests.RunOnSta(() =>
    {
        using var form = new Form();
        var list = new ListView { View = View.Details, MultiSelect = false, HideSelection = false };
        list.Columns.Add("title");
        for (int i = 0; i < 4; i++) list.Items.Add(new ListViewItem(["row " + i, "T" + i]));
        form.Controls.Add(list);
        _ = form.Handle;
        _ = list.Handle;
        list.Items[0].Selected = true; // the app's own selection at the start
        using var picks = new WorshipListPicks(list, 150);
        void Select(int row) { list.SelectedItems.Clear(); list.Items[row].Selected = true; }
        void Wait(int ms) { var watch = Stopwatch.StartNew(); while (watch.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(5); } }
        Assert.Null(picks.Picked);

        Select(1);
        picks.Released(MouseButtons.Right); // the menu
        Wait(300);
        Assert.Null(picks.Picked);

        picks.Released(MouseButtons.Left);
        Assert.Null(picks.Picked); // not before the double-click time
        Wait(300);
        Assert.Same(list.Items[1], picks.Picked);

        Select(2);
        picks.Released(MouseButtons.Left);
        picks.DoubleClicked(); // a double-click: it goes live, no pick
        picks.Released(MouseButtons.Left); // (its second release)
        Wait(300);
        Assert.Same(list.Items[1], picks.Picked);

        picks.KeyReleased(Keys.Tab); // pressed elsewhere (Tab into the list)
        picks.KeyPressed();
        picks.KeyReleased(Keys.F6); // a key that left the selection where it was
        Assert.Same(list.Items[1], picks.Picked);

        picks.KeyPressed();
        picks.KeyPressed(); // (held: repeats)
        Select(3);
        picks.KeyReleased(Keys.Down);
        Assert.Same(list.Items[3], picks.Picked); // at once

        picks.KeyPressed();
        Select(0);
        picks.KeyReleased(Keys.Delete); // an edit
        Assert.Same(list.Items[3], picks.Picked);

        Select(1);
        picks.Released(MouseButtons.Left);
        picks.KeyPressed();
        Select(2);
        picks.KeyReleased(Keys.Down); // a key right after a click: the key's row
        Wait(300);
        Assert.Same(list.Items[2], picks.Picked);
    });
}
