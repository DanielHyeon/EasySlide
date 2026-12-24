using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Axicultus.Wpf.Composites;
using Axicultus.Wpf.Shell;
using Axicultus.Wpf.Tests.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Composites;

// a117: where a drop into the worship list lands, and the line that shows it. The panel is laid out without a window and
// gets made drag events.
[Collection("WPF Application")]
public sealed class WorshipListDropLineTests
{
    // The same table as in the WinForms app's tests.
    [Theory]
    [InlineData(1, 3, 22, 20, 1)]   // upper half
    [InlineData(1, 3, 30, 20, 2)]   // exact middle
    [InlineData(1, 3, 39, 20, 2)]   // lower half
    [InlineData(2, 3, 59, 40, 3)]   // lower half of the last row
    [InlineData(-1, 3, 200, 0, 3)]  // below the last row
    [InlineData(-1, 0, 5, 0, 0)]    // empty list
    [InlineData(0, 3, 0, 0, 0)]     // top of the first row
    public void InsertIndex_IsTheNearestGap(int row, int count, double y, double rowTop, int expected)
        => WorshipListPanel.InsertIndex(row, count, y, rowTop, 20).Should().Be(expected);

    // The same table as in the WinForms app's tests (one row here); the gap counts in the order before the move.
    [Theory]
    [InlineData("A", 2, "BACD")]
    [InlineData("A", 4, "BCDA")]
    [InlineData("C", 0, "CABD")]
    [InlineData("B", 1, "ABCD")]
    [InlineData("B", 2, "ABCD")]
    public void AMovedRowLandsInTheGap(string moved, int gap, string expected)
    {
        using var sut = Main("ABCD");
        int changes = 0;
        sut.Queue.CollectionChanged += (_, _) => changes++;

        sut.MoveQueueItemRelativeTo(sut.Queue.Single(i => i.Title == moved), gap < sut.Queue.Count ? sut.Queue[gap] : null);

        Order(sut).Should().Be(expected);
        changes.Should().Be(expected == "ABCD" ? 0 : 1, "an unchanged order is not touched, so nothing is saved");
    }

    // row -1: 2 DIP above the first row; row 3: below the last one. part: of the row's height.
    [Theory]
    [InlineData(0, 0.25, 0, "xABC")]
    [InlineData(1, 0.25, 1, "AxBC")]
    [InlineData(1, 0.75, 2, "ABxC")]
    [InlineData(2, 0.75, 3, "ABCx")]
    [InlineData(3, 3.0, 3, "ABCx")]
    [InlineData(-1, 0.0, 0, "xABC")]
    public void AFileGoesWhereTheLineIs(int row, double part, int gap, string expected) => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("ABC");
        var panel = Shown(sut);
        var rows = Rows(panel);
        double y = row < 0 ? 0 : row < 3 ? rows[row].Top + part * rows[row].Height : rows[2].Bottom + part * rows[2].Height;
        foreach (double x in new[] { 20, panel.QueueList.ActualWidth - 3 }) // over the title, and at the list's right edge
        {
            Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), y, x).Should().Be(DragDropEffects.Copy);
            LineShown(panel).Should().BeTrue();
            LineCentre(panel).Should().BeApproximately(gap < 3 ? rows[gap].Top : rows[2].Bottom, 2);
        }

        Raise(panel, DragDrop.DropEvent, File("x.mp4"), y);

        Order(sut).Should().Be(expected);
        LineShown(panel).Should().BeFalse("the drop is done");
    });

    [Fact]
    public void AnEmptyListShowsTheLineAtItsTop() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("");
        var panel = Shown(sut);

        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), 100).Should().Be(DragDropEffects.Copy);
        LineShown(panel).Should().BeTrue();
        LineCentre(panel).Should().BeLessThan(3);

        Raise(panel, DragDrop.DropEvent, File("x.mp4"), 100);
        Order(sut).Should().Be("x");
    });

    [Theory]
    [InlineData(0, 1, 0.25, false, "ABC")] // A before B: its own place
    [InlineData(0, 1, 0.75, true, "BAC")]
    [InlineData(0, 2, 0.75, true, "BCA")]
    [InlineData(2, 0, 0.75, true, "ACB")]
    [InlineData(1, 0, 0.75, false, "ABC")]
    [InlineData(1, 1, 0.25, false, "ABC")]
    [InlineData(1, 1, 0.75, false, "ABC")]
    public void AMovedRowGoesWhereTheLineIs(int from, int over, double part, bool line, string expected) => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("ABC");
        var panel = Shown(sut);
        var row = Rows(panel)[over];
        var data = new DataObject(typeof(LiveQueueItem), sut.Queue[from]);

        Raise(panel, DragDrop.DragOverEvent, data, row.Top + part * row.Height).Should().Be(DragDropEffects.Move);
        LineShown(panel).Should().Be(line);
        Raise(panel, DragDrop.DropEvent, data, row.Top + part * row.Height);

        Order(sut).Should().Be(expected);
    });

    [Fact]
    public void FilesOfWhichNoneIsTakenShowNoLineAndNoDrop() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("ABC");
        var panel = Shown(sut);
        double y = Rows(panel)[1].Top + 2;

        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), y);
        Raise(panel, DragDrop.DragOverEvent, File("x.txt", "y.png", "none.esw"), y).Should().Be(DragDropEffects.None);
        LineShown(panel).Should().BeFalse();
        Raise(panel, DragDrop.DragOverEvent, File("x.txt", "y.pptx"), y).Should().Be(DragDropEffects.Copy, "one of them goes in");
        LineShown(panel).Should().BeTrue();
        Raise(panel, DragDrop.DragOverEvent, new DataObject("some text"), y).Should().Be(DragDropEffects.None);
        LineShown(panel).Should().BeFalse();
    });

    // WPF raises leave and enter in one step when the pointer passes from one part of a row to another: the enter puts the
    // line back before anything is drawn.
    [Fact]
    public void LeavingTheListHidesTheLineAndEnteringAPartOfItShowsIt() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("ABC");
        var panel = Shown(sut);
        double y = Rows(panel)[1].Top + 2;

        Raise(panel, DragDrop.DragEnterEvent, File("x.mp4"), y).Should().Be(DragDropEffects.Copy);
        LineShown(panel).Should().BeTrue();
        Raise(panel, DragDrop.DragLeaveEvent, File("x.mp4"), y);
        LineShown(panel).Should().BeFalse();
        Order(sut).Should().Be("ABC");
    });

    // All rows are equal by value (one song many times): the scroll and the drop go by the row, not by its value.
    [Fact]
    public void HeldAtAnEdgeTheListScrollsByOneRowEvery300ms_AndTheDropGoesWhereTheLineIs() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main(new string('A', 60));
        var panel = Shown(sut);
        double bottom = panel.QueueList.ActualHeight - 4;

        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), panel.QueueList.ActualHeight / 2);
        Tick(panel, 1000);
        FirstInSight(panel).Should().Be(0, "away from the edges nothing scrolls");

        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), bottom);
        for (int step = 0; step < 5; step++)
        {
            Tick(panel, 299);
            FirstInSight(panel).Should().Be(step, "not before 300 ms");
            Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), bottom - step % 2); // (moves on the same row do not matter)
            FirstInSight(panel).Should().Be(step);
            Tick(panel, 1);
            FirstInSight(panel).Should().Be(step + 1, "one row a step");
        }

        // The line was put again after the last step; the drop goes there.
        int expected = GapOfLine(panel);
        Raise(panel, DragDrop.DropEvent, File("x.mp4"), bottom);
        Order(sut).IndexOf('x').Should().Be(expected).And.BeGreaterThan(20);
        panel.EdgeTimer.IsEnabled.Should().BeFalse("the drop is done");

        Settle(panel);
        int first = FirstInSight(panel);
        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), 4);
        Tick(panel, 300);
        FirstInSight(panel).Should().Be(first - 1);
    });

    [Fact]
    public void AnotherRowUnderThePointer_OrLeavingTheList_StartsThe300msAgain() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main(new string('A', 60));
        var panel = Shown(sut);
        double bottom = panel.QueueList.ActualHeight - 4;
        double above = Row(panel, 21)!.Value.Top + 2; // (wholly in sight, the cut row 22 is below it: an edge row too)

        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), bottom);
        panel.EdgeTimer.IsEnabled.Should().BeTrue();
        _now += 200;
        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), above);
        Tick(panel, 299);
        FirstInSight(panel).Should().Be(0);

        Raise(panel, DragDrop.DragLeaveEvent, File("x.mp4"), above);
        Pump();
        panel.EdgeTimer.IsEnabled.Should().BeFalse("the pointer left the list");
        _now += 200;
        Raise(panel, DragDrop.DragEnterEvent, File("x.mp4"), above);
        Tick(panel, 299);
        FirstInSight(panel).Should().Be(0);
        // From one part of the row to another (leave and enter in one step) the time goes on.
        Raise(panel, DragDrop.DragLeaveEvent, File("x.mp4"), above);
        Raise(panel, DragDrop.DragEnterEvent, File("x.mp4"), above);
        Pump();
        Tick(panel, 1);
        FirstInSight(panel).Should().Be(1);

        Raise(panel, DragDrop.DragOverEvent, File("x.txt"), above);
        panel.EdgeTimer.IsEnabled.Should().BeFalse("nothing scrolls for a file it cannot take");
    });

    // The lowest pixels of a list whose last row is cut off: the row comes whole into sight, and its lower half is the end.
    [Fact]
    public void AtTheBottomEdgeTheLastRowComesWholeIntoSight_AndTheEndIsReached() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main(new string('A', 23));
        var panel = Shown(sut);
        double bottom = panel.QueueList.ActualHeight - 3;
        Row(panel, 22)!.Value.Bottom.Should().BeGreaterThan(panel.QueueList.ActualHeight, "the last row is cut off at first");

        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), bottom);
        Tick(panel, 300);

        var last = Row(panel, 22)!.Value;
        last.Bottom.Should().BeLessThanOrEqualTo(panel.QueueList.ActualHeight);
        LineCentre(panel).Should().BeApproximately(last.Bottom, 2);
        Raise(panel, DragDrop.DropEvent, File("x.mp4"), bottom);
        Order(sut).Should().EndWith("Ax");
    });

    // A click whose hand slips is a drag to Windows: on the row itself nothing scrolls however long it takes, also when the
    // pointer passes from the title to the space beside it (leave and enter in one step), and the drop changes nothing.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AtAnEdgeTheDraggedRowScrollsOnlyAfterThePointerLeftIt(bool top) => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrst");
        var panel = Shown(sut);
        string before = Order(sut);
        if (top) ScrollDown(panel, 1);
        int first = FirstInSight(panel);
        int from = top ? first : 22;
        var data = new DataObject(typeof(LiveQueueItem), sut.Queue[from]);
        // (over the top border too: no other row is there)
        double y = top ? 0 : panel.QueueList.ActualHeight - 4;

        foreach (var what in new[] { DragDrop.DragOverEvent, DragDrop.DragLeaveEvent, DragDrop.DragEnterEvent, DragDrop.DragOverEvent, DragDrop.DragOverEvent })
        {
            Raise(panel, what, data, y);
            if (what == DragDrop.DragLeaveEvent) continue;
            Pump();
            Tick(panel, 400);
            FirstInSight(panel).Should().Be(first);
            LineShown(panel).Should().BeFalse();
        }
        Raise(panel, DragDrop.DropEvent, data, y);
        Order(sut).Should().Be(before);

        // The next drag, out of the list and back: now it scrolls, after the 300 ms.
        Raise(panel, DragDrop.DragOverEvent, data, y);
        Raise(panel, DragDrop.DragLeaveEvent, data, y);
        Pump();
        Raise(panel, DragDrop.DragEnterEvent, data, y);
        FirstInSight(panel).Should().Be(first);
        Tick(panel, 300);
        FirstInSight(panel).Should().Be(top ? first - 1 : first + 1);
    });

    [Fact]
    public void TheDraggedRowScrollsTheListAfterAnotherRowWasUnderThePointer() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main(new string('A', 60));
        var panel = Shown(sut);
        var data = new DataObject(typeof(LiveQueueItem), sut.Queue[21]);
        Raise(panel, DragDrop.DragOverEvent, data, Row(panel, 20)!.Value.Top + 2);
        Raise(panel, DragDrop.DragOverEvent, data, Row(panel, 21)!.Value.Top + 2);
        Tick(panel, 299);
        FirstInSight(panel).Should().Be(0);
        Tick(panel, 1);
        FirstInSight(panel).Should().Be(1);
    });

    [Fact]
    public void OnTheTopBorderOfAScrolledListTheGapIsBeforeTheFirstRowInSight() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrst");
        var panel = Shown(sut);
        ScrollDown(panel, 3);

        Raise(panel, DragDrop.DropEvent, File("x.mp4"), 0);

        Order(sut).Should().StartWith("ABCxD");
    });

    // The pointer rests for this long, then the timer ticks.
    private static void Tick(WorshipListPanel panel, long milliseconds)
    {
        _now += milliseconds;
        panel.ShowDropPlace();
    }

    private static void ScrollDown(WorshipListPanel panel, int rows)
    {
        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), panel.QueueList.ActualHeight - 4);
        for (int i = 0; i < rows; i++) Tick(panel, 300);
        FirstInSight(panel).Should().Be(rows);
        Raise(panel, DragDrop.DragLeaveEvent, File("x.mp4"), 0);
        Pump();
    }

    private static int GapOfLine(WorshipListPanel panel)
    {
        double line = LineCentre(panel);
        return Enumerable.Range(0, panel.QueueList.Items.Count).Select(i => (i, row: Row(panel, i))).Where(r => r.row is not null)
            .Select(r => Math.Abs(r.row!.Value.Top - line) < 2 ? r.i : Math.Abs(r.row.Value.Bottom - line) < 2 ? r.i + 1 : -1).First(gap => gap >= 0);
    }

    private static void Pump() => System.Windows.Threading.Dispatcher.CurrentDispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background);

    [ThreadStatic] private static long _now; // the panel's clock

    private static MainViewModel Main(string titles)
    {
        var sut = MainViewModelTests.CreateSut(seedSampleQueue: false);
        sut.LoadQueue(titles.Select(t => new LiveQueueItem(t.ToString(), t.ToString(), LiveItemKinds.Notice)));
        return sut;
    }

    private static string Order(MainViewModel sut) => string.Concat(sut.Queue.Select(i => Path.GetFileNameWithoutExtension(i.Title)));

    private static DataObject File(params string[] names) => new(DataFormats.FileDrop, names.Select(n => @"C:\a117\" + n).ToArray());

    private static WorshipListPanel Shown(MainViewModel sut)
    {
        MainWindowTextSizeTests.EnsureStyles();
        var panel = new WorshipListPanel { DataContext = sut, TickCount = () => _now };
        _now = 1000;
        panel.Resources.MergedDictionaries.Add(new global::Wpf.Ui.Markup.ThemesDictionary { Theme = global::Wpf.Ui.Appearance.ApplicationTheme.Light });
        panel.Resources.MergedDictionaries.Add(new global::Wpf.Ui.Markup.ControlsDictionary());
        Settle(panel);
        return panel;
    }

    private static void Settle(WorshipListPanel panel)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            panel.Measure(new Size(290, 500));
            panel.Arrange(new Rect(0, 0, 290, 500));
            panel.UpdateLayout();
        }
    }

    private static Rect? Row(WorshipListPanel panel, int index)
        => panel.QueueList.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement row
            ? new Rect(row.TranslatePoint(default, panel.QueueList), row.RenderSize)
            : null;

    private static List<Rect> Rows(WorshipListPanel panel)
        => [.. Enumerable.Range(0, panel.QueueList.Items.Count).Select(i => Row(panel, i)).OfType<Rect>()];

    private static int FirstInSight(WorshipListPanel panel)
        => Enumerable.Range(0, panel.QueueList.Items.Count).First(i => Row(panel, i) is { } r && r.Bottom > r.Height / 2);

    private static Border Line(WorshipListPanel panel) => (Border)panel.FindName("DropLine");

    private static bool LineShown(WorshipListPanel panel) => Line(panel).Visibility == Visibility.Visible;

    private static double LineCentre(WorshipListPanel panel)
    {
        panel.UpdateLayout();
        return Line(panel).TranslatePoint(new Point(0, Line(panel).ActualHeight / 2), panel.QueueList).Y;
    }

    private static DragDropEffects Raise(WorshipListPanel panel, RoutedEvent what, IDataObject data, double y, double x = 20)
    {
        var args = (DragEventArgs)typeof(DragEventArgs).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single()
            .Invoke([data, DragDropKeyStates.LeftMouseButton, DragDropEffects.All, panel.QueueList, new Point(x, y)]);
        args.RoutedEvent = what;
        panel.QueueList.RaiseEvent(args);
        return args.Effects;
    }
}
