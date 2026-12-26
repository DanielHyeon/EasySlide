using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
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

    // The same notice many times in one list: the scroll and the drop go by the row.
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

    // The press itself scrolls the list: the cut-off lowest row takes the focus and WPF brings it wholly into sight, so the
    // next row is under a pointer that has not moved. A click with a small slip must not move anything.
    // (A message-only parent gives the row a real focus; no window is shown.)
    [Theory]
    [InlineData(100, 0)]
    [InlineData(100, 4)]
    [InlineData(350, 0)]
    [InlineData(350, 4)]
    public void APressOnTheCutOffLowestRowThatSlips_ChangesNothing(int held, int slip) => StaHelper.RunOnSta(() =>
    {
        var visibleParts = new HashSet<double>();
        var faults = new List<string>();
        // (every 2 DIP, and every half from 18 to 20: there the row ends within the list's own bottom edge)
        foreach (double height in Enumerable.Range(0, 10).Select(i => 260.0 + 2 * i).Concat([268.5, 269, 269.5]))
        foreach (bool low in new[] { true, false })
        {
            using var sut = Main(Alphabet);
            var panel = Shown(sut, height);
            using var source = MessageOnlyParent(panel, height);
            var (row, top, bottom) = LowestRow(panel);
            double visible = Math.Round(2 * (bottom - top)) / 2;
            visibleParts.Add(visible);
            double y = low ? bottom - 1 : top + visible / 2.0;

            var data = Press(panel, row, y);
            panel.QueueList.SelectedItem.Should().BeSameAs(sut.Queue[row]);
            int first = FirstInSight(panel);
            sut.WorshipListHasUnsavedChanges = false;
            double to = Math.Min(y + slip, panel.QueueList.ActualHeight - 0.25);
            Raise(panel, DragDrop.DragEnterEvent, data, to);
            bool line = LineShown(panel);
            Tick(panel, held);
            line |= LineShown(panel);
            int then = FirstInSight(panel);
            Raise(panel, DragDrop.DropEvent, data, to);
            if (line || then != first || Order(sut) != Alphabet || sut.WorshipListHasUnsavedChanges)
                faults.Add($"{visible} px visible, low {low}: line {line}, first {first} -> {then}, moved {Order(sut) != Alphabet}, changed {sut.WorshipListHasUnsavedChanges}");
        }

        visibleParts.Should().Contain([2, 6, 10, 14, 18, 18.5, 19, 19.5, 20]);
        faults.Should().BeEmpty();
    });

    // The timer may see the pointer outside before Windows reports the leave; the leave then finds no dragged row.
    [Fact]
    public void ARowPulledOutOfTheListAndBackMayMove_AlsoWhenTheTimerSawItFirst() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main(Alphabet);
        var panel = Shown(sut, 268);
        using var source = MessageOnlyParent(panel, 268);
        var (row, _, bottom) = LowestRow(panel);
        var data = Press(panel, row, bottom - 1);
        Raise(panel, DragDrop.DragOverEvent, data, bottom - 1);
        LineShown(panel).Should().BeFalse();

        panel.PointerOverList = () => false;
        Tick(panel, 50);
        Raise(panel, DragDrop.DragLeaveEvent, data, bottom - 1);
        Pump();
        panel.PointerOverList = () => true;
        Raise(panel, DragDrop.DragEnterEvent, data, bottom - 1);

        LineShown(panel).Should().BeTrue();
    });

    // The real question to Windows. The operator's pointer is only read; the panel, which nobody sees, is put under it or
    // beside it. Read again when the pointer moved meanwhile.
    [Theory]
    [InlineData(100, 100, true)]
    [InlineData(-40, 100, false)]
    [InlineData(100, -40, false)]
    [InlineData(400, 100, false)]
    [InlineData(100, 400, false)]
    public void ThePointerIsOverTheListOnlyWhereTheListIs(int x, int y, bool over) => StaHelper.RunOnSta(() =>
    {
        using var sut = Main(Alphabet);
        double scale = 1;
        for (int attempt = 0; attempt < 20; attempt++)
        {
            var before = System.Windows.Forms.Cursor.Position;
            var panel = Shown(sut, 268);
            var at = panel.QueueList.TranslatePoint(new Point(x, y), panel);
            using var source = MessageOnlyParent(panel, 268, before.X - (int)(at.X * scale), before.Y - (int)(at.Y * scale));
            scale = source.CompositionTarget.TransformToDevice.M11;
            if (attempt == 0) continue; // (the scale is known now)
            bool answer = panel.CursorIsOverList();
            if (System.Windows.Forms.Cursor.Position != before) continue;
            answer.Should().Be(over);
            return;
        }

        Assert.Fail("the pointer never rested");
    });

    // The same row can still be moved: up to a neighbour, and down after the pointer was off it.
    [Fact]
    public void TheCutOffLowestRowStillMovesAfterThePointerLeftIt() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main(Alphabet);
        var panel = Shown(sut, 268);
        using var source = MessageOnlyParent(panel, 268);
        var (row, top, bottom) = LowestRow(panel);
        (bottom - top).Should().BeInRange(14, 19);
        var data = Press(panel, row, bottom - 1);

        var above = Row(panel, row - 1)!.Value;
        Raise(panel, DragDrop.DragOverEvent, data, above.Top + 2);
        LineShown(panel).Should().BeTrue();
        var next = Row(panel, row + 1);
        next.Should().NotBeNull("the press brought the row wholly into sight");
        Raise(panel, DragDrop.DragOverEvent, data, bottom - 1);
        LineShown(panel).Should().BeTrue("the pointer has been on another row");
        Raise(panel, DragDrop.DropEvent, data, bottom - 1);
        Order(sut).Should().NotBe(Alphabet);
    });

    [Fact]
    public void APressedRowMovesToItsNeighbour_AndTheNextDragStartsOnItsOwnRowAgain() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main(Alphabet);
        var panel = Shown(sut, 270);
        using var source = MessageOnlyParent(panel, 270);
        var at = Row(panel, 3)!.Value;
        var data = Press(panel, 3, at.Top + 5);
        Raise(panel, DragDrop.DragOverEvent, data, at.Bottom + 0.75 * at.Height);
        LineShown(panel).Should().BeTrue();
        Raise(panel, DragDrop.DropEvent, data, at.Bottom + 0.75 * at.Height);
        Order(sut).Should().StartWith("ABCEDF");

        // The first drag left its row; the second, on the lowest row wholly in sight, has not.
        int first = FirstInSight(panel);
        int last = LowestRow(panel).Row - 1;
        var low = Row(panel, last)!.Value;
        data = Press(panel, last, low.Top + 5);
        Raise(panel, DragDrop.DragOverEvent, data, low.Top + 5);
        Tick(panel, 400);
        FirstInSight(panel).Should().Be(first);
    });

    // Only the pressed row moves here, so another selected row is a row like any other (the WinForms app moves the whole
    // selection, and a drop on it does nothing there).
    [Fact]
    public void ADropOnAnotherSelectedRowMovesTheDraggedRowOnly() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("ABCD");
        var panel = Shown(sut);
        panel.QueueList.SelectedItems.Add(sut.Queue[0]);
        panel.QueueList.SelectedItems.Add(sut.Queue[2]);
        var over = Rows(panel)[0];

        Raise(panel, DragDrop.DropEvent, new DataObject(typeof(LiveQueueItem), sut.Queue[2]), over.Top + 0.75 * over.Height);

        Order(sut).Should().Be("ACBD");
    });

    private sealed class SlowReader : Axicultus.Wpf.Library.IDocumentTextExtractor
    {
        internal readonly System.Threading.ManualResetEventSlim Go = new();

        public string ExtractText(string path)
        {
            Go.Wait(TimeSpan.FromSeconds(20));
            return "the document's text";
        }
    }

    // The press on a Word row starts reading its document; the row object is another one when it is read.
    [Fact]
    public Task AWordRowReadDuringItsDragIsFollowed() => StaHelper.RunOnStaAsync(async () =>
    {
        var document = Path.Combine(Path.GetTempPath(), $"a117-{Guid.NewGuid():N}.docx");
        System.IO.File.WriteAllText(document, "x");
        try
        {
            static string Item(string id) => $"<Item><ItemID>{id}</ItemID><Title1>{Path.GetFileNameWithoutExtension(id[1..])}</Title1><Folder /></Item>";
            var reader = new SlowReader();
            using var sut = Main("");
            sut.DocumentTextExtractor = reader;
            await sut.OpenLegacySessionAsync("a117", "<EasiSlides><ListItem>" + Item(@"TC:\a117\A.txt") + Item("W" + document)
                + Item(@"TC:\a117\C.txt") + Item(@"TC:\a117\D.txt") + "</ListItem></EasiSlides>", importCopy: true);
            var panel = Shown(sut, 270);
            using var source = MessageOnlyParent(panel, 270);
            var word = sut.Queue[1];
            var data = Press(panel, 1, Row(panel, 1)!.Value.Top + 5);
            double y = Row(panel, 2)!.Value.Top + 0.75 * 20;
            Raise(panel, DragDrop.DragOverEvent, data, y);
            LineShown(panel).Should().BeTrue();

            // Another row replaced meanwhile is not the dragged one.
            sut.Queue[0] = sut.Queue[0] with { Title = "A2" };
            data.GetData(typeof(LiveQueueItem)).Should().BeSameAs(word);

            reader.Go.Set();
            for (int i = 0; i < 400 && ReferenceEquals(sut.Queue[1], word); i++) await Task.Delay(25);
            var read = sut.Queue[1];
            read.Should().NotBeSameAs(word, "the read row is another object");
            panel.UpdateLayout();
            Tick(panel, 50);
            LineShown(panel).Should().BeTrue();
            Raise(panel, DragDrop.DropEvent, data, y);

            sut.Queue[2].Should().BeSameAs(read);
        }
        finally
        {
            System.IO.File.Delete(document);
        }
    });

    [Fact]
    public void ADraggedRowThatIsNoLongerInTheListShowsNoLine_ScrollsNothing_AndIsNotDropped() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main(Alphabet);
        var panel = Shown(sut);
        var data = new DataObject(typeof(LiveQueueItem), sut.Queue[1]);
        double bottom = panel.QueueList.ActualHeight - 4;
        Raise(panel, DragDrop.DragOverEvent, data, bottom);
        LineShown(panel).Should().BeTrue();

        sut.LoadQueue(Alphabet.Select(t => new LiveQueueItem(t.ToString(), t.ToString(), LiveItemKinds.Notice)));
        panel.UpdateLayout();
        Raise(panel, DragDrop.DragOverEvent, data, bottom);
        Tick(panel, 400);

        LineShown(panel).Should().BeFalse();
        FirstInSight(panel).Should().Be(0);
        Raise(panel, DragDrop.DropEvent, data, bottom);
        Order(sut).Should().Be(Alphabet);
    });

    private sealed class CountingFiles(params string[] files) : IDataObject
    {
        internal int Reads;

        public object? GetData(string format, bool autoConvert)
        {
            if (format != DataFormats.FileDrop) return null;
            Reads++;
            return files;
        }

        public object? GetData(string format) => GetData(format, true);
        public object? GetData(Type format) => null;
        public bool GetDataPresent(string format, bool autoConvert) => format == DataFormats.FileDrop;
        public bool GetDataPresent(string format) => GetDataPresent(format, true);
        public bool GetDataPresent(Type format) => false;
        public string[] GetFormats(bool autoConvert) => [DataFormats.FileDrop];
        public string[] GetFormats() => GetFormats(true);
        public void SetData(object data) => throw new NotSupportedException();
        public void SetData(string format, object data) => throw new NotSupportedException();
        public void SetData(Type format, object data) => throw new NotSupportedException();
        public void SetData(string format, object data, bool autoConvert) => throw new NotSupportedException();
    }

    [Theory]
    [InlineData("x.txt", DragDropEffects.None)]
    [InlineData("x.mp4", DragDropEffects.Copy)]
    public void TheFilesOfADragAreReadOnce(string name, DragDropEffects effects) => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("ABC");
        var panel = Shown(sut);
        var data = new CountingFiles(@"C:\a117\" + name);
        for (int i = 0; i < 10; i++) Raise(panel, DragDrop.DragOverEvent, data, 30).Should().Be(effects);
        data.Reads.Should().Be(1);
    });

    // A leave that starts at a row no longer in the list does not reach the panel (a list loaded anew, or a row scrolled far
    // out of sight): the timer finds out by itself that the pointer is gone or the button is up.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WithoutALeaveTheTimerEndsTheDropPlaceItself(bool overTheList) => StaHelper.RunOnSta(() =>
    {
        using var sut = Main(Alphabet);
        var panel = Shown(sut);
        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), panel.QueueList.ActualHeight - 4);
        Tick(panel, 100);
        panel.EdgeTimer.IsEnabled.Should().BeTrue();

        panel.PointerOverList = () => overTheList;
        panel.MouseButtonDown = () => !overTheList;
        Tick(panel, 400);

        LineShown(panel).Should().BeFalse();
        panel.EdgeTimer.IsEnabled.Should().BeFalse();
        FirstInSight(panel).Should().Be(0);
    });

    // A drag by touch or pen may hold no mouse button at all: that is no sign of its end.
    [Fact]
    public void ADragWithoutAMouseButtonKeepsItsLine() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("ABC");
        var panel = Shown(sut);
        panel.MouseButtonDown = () => false;
        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), 30);
        Tick(panel, 50);
        LineShown(panel).Should().BeTrue();
    });

    [Fact]
    public void UnloadingThePanelEndsTheDropPlace() => StaHelper.RunOnSta(() =>
    {
        using var sut = Main("ABC");
        var panel = Shown(sut);
        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), 30);

        panel.RaiseEvent(new RoutedEventArgs(FrameworkElement.UnloadedEvent));

        LineShown(panel).Should().BeFalse();
        panel.EdgeTimer.IsEnabled.Should().BeFalse();
    });

    // The panel's own timer, not a made tick: only the clock of the 300 ms is set here.
    [Fact]
    public Task TheTimerItselfScrollsUnderAPointerThatRests() => StaHelper.RunOnStaAsync(async () =>
    {
        using var sut = Main(Alphabet);
        var panel = Shown(sut);
        panel.EdgeTimer.Interval.Should().Be(TimeSpan.FromMilliseconds(50));
        Raise(panel, DragDrop.DragOverEvent, File("x.mp4"), panel.QueueList.ActualHeight - 4);
        _now += 300;
        for (int i = 0; i < 200 && FirstInSight(panel) == 0; i++) await Task.Delay(25);
        FirstInSight(panel).Should().Be(1);
        Raise(panel, DragDrop.DropEvent, File("x.mp4"), 30);
    });

    // a125: the press selects the row, which then takes its file's text; the drag must carry a row of the list.
    [Fact]
    public void ARowWhoseTextFileChangedIsDroppedWhereTheLineIs() => StaHelper.RunOnSta(() =>
    {
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".txt");
        System.IO.File.WriteAllText(file, "new");
        using var sut = MainViewModelTests.CreateSut(seedSampleQueue: false);
        sut.LoadQueue("ABC".Select(t => new LiveQueueItem(t.ToString(), t.ToString(), LiveItemKinds.Notice) { ContentPath = t == 'B' ? file : null, Lyrics = "old" }));
        var panel = Shown(sut);
        using var window = MessageOnlyParent(panel, 500);
        try
        {
            panel.PressAt(new Point(20, Rows(panel)[1].Top + 5));
            ((ListViewItem)panel.QueueList.ItemContainerGenerator.ContainerFromIndex(1)).RaiseEvent(
                new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            Mouse.Capture(null);
            Pump();
            panel.UpdateLayout();
            panel.QueueList.SelectedIndex.Should().Be(1);
            sut.Queue[1].Lyrics.Should().Be("new");

            var data = panel.BeginRowDrag();
            double y = Rows(panel)[2].Top + 0.75 * Rows(panel)[2].Height;
            Raise(panel, DragDrop.DragOverEvent, data, y);
            Raise(panel, DragDrop.DropEvent, data, y);
            Order(sut).Should().Be("ACB");
        }
        finally { System.IO.File.Delete(file); }
    });

    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrst";

    private static HwndSource MessageOnlyParent(WorshipListPanel panel, double height, int x = 0, int y = 0)
    {
        var source = new HwndSource(new HwndSourceParameters("a117") { ParentWindow = new IntPtr(-3), WindowStyle = 0, PositionX = x, PositionY = y, Width = 290, Height = (int)height })
        {
            SizeToContent = SizeToContent.Manual,
            RootVisual = panel,
        };
        Settle(panel, height);
        Pump();
        Settle(panel, height);
        return source;
    }

    // The lowest row in sight, its top and the end of the rows' area.
    private static (int Row, double Top, double Bottom) LowestRow(WorshipListPanel panel)
    {
        DependencyObject at = panel.QueueList.ItemContainerGenerator.ContainerFromIndex(FirstInSight(panel));
        while (at is not ScrollViewer) at = VisualTreeHelper.GetParent(at);
        var rows = (ScrollViewer)at;
        double bottom = rows.TranslatePoint(new Point(0, rows.ActualHeight), panel.QueueList).Y;
        int row = Enumerable.Range(0, panel.QueueList.Items.Count).Last(i => Row(panel, i) is { } r && r.Top < bottom - 1);
        return (row, Row(panel, row)!.Value.Top, bottom);
    }

    // The press as the window delivers it: the list's preview handler, then the row takes the focus and the selection.
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] keys);

    private static DataObject Press(WorshipListPanel panel, int index, double y)
    {
        SetKeyboardState(new byte[256]); // (this thread's view: the user may hold the real button, which would start a drag here)
        panel.PressAt(new Point(20, y));
        var row = (ListViewItem)panel.QueueList.ItemContainerGenerator.ContainerFromIndex(index);
        row.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        Mouse.Capture(null);
        Pump();
        panel.UpdateLayout();
        var data = panel.BeginRowDrag();
        data.GetData(typeof(LiveQueueItem)).Should().BeSameAs(panel.QueueList.Items[index]);
        return data;
    }

    // The pointer rests for this long, then the timer ticks.
    private static void Tick(WorshipListPanel panel, long milliseconds)
    {
        _now += milliseconds;
        panel.EdgeTimer_Tick(null, EventArgs.Empty);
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

    private static WorshipListPanel Shown(MainViewModel sut, double height = 500)
    {
        MainWindowTextSizeTests.EnsureStyles();
        var panel = new WorshipListPanel { DataContext = sut, TickCount = () => _now, PointerOverList = () => true, MouseButtonDown = () => true };
        _now = 1000;
        panel.Resources.MergedDictionaries.Add(new global::Wpf.Ui.Markup.ThemesDictionary { Theme = global::Wpf.Ui.Appearance.ApplicationTheme.Light });
        panel.Resources.MergedDictionaries.Add(new global::Wpf.Ui.Markup.ControlsDictionary());
        Settle(panel, height);
        return panel;
    }

    private static void Settle(WorshipListPanel panel, double height = 500)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            panel.Measure(new Size(290, height));
            panel.Arrange(new Rect(0, 0, 290, height));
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
