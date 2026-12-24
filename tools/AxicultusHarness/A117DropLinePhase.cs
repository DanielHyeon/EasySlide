using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Axicultus.Wpf;
using Axicultus.Wpf.Composites;
using Axicultus.Wpf.Shell;

namespace Harness;

// a117: the line that shows where a drop into the worship list lands, in the real window with the app's theme: at the rows,
// below the last one, in an empty list, at the bottom edge of a long list. Made drag events (no mouse, nothing is dropped);
// the pictures show the line's look. Results are [A117] PASS/FAIL lines.
internal static partial class Program
{
    private static void A117(bool pass, string what) => Log("A117", (pass ? "PASS " : "FAIL ") + what);

    private static async Task A117Phase()
    {
        Ctx("a117 drop line");
        if (_main.CaptionTab != null) _main.ShowCaptionTab(false);
        var queue = _vm.Queue.ToList();
        var panel = (WorshipListPanel)_main.FindName("WorshipListPanel");
        var list = panel.QueueList;
        var line = panel.DropLine;
        LiveQueueItem[] Rows(int count) => [.. Enumerable.Range(1, count).Select(n => new LiveQueueItem($"text:a117-{n}", $"a117 {n}", LiveItemKinds.Notice))];
        Rect? RowOf(int index) => list.ItemContainerGenerator.ContainerFromIndex(index) is FrameworkElement row ? new Rect(row.TranslatePoint(default, list), row.RenderSize) : null;
        DragDropEffects Raise(RoutedEvent what, object data, double y)
        {
            var args = (DragEventArgs)typeof(DragEventArgs).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance).Single()
                .Invoke([data, DragDropKeyStates.LeftMouseButton, DragDropEffects.All, list, new Point(30, y)]);
            args.RoutedEvent = what;
            list.RaiseEvent(args);
            return args.Effects;
        }
        async Task Check(string where, double y, Func<double> expected, string picture)
        {
            var effects = Raise(DragDrop.DragOverEvent, new DataObject(DataFormats.FileDrop, new[] { @"C:\a117\x.mp4" }), y);
            await Settle(300);
            double at = line.TranslatePoint(new Point(0, line.ActualHeight / 2), list).Y;
            A117(effects == DragDropEffects.Copy && line.IsVisible && line.ActualWidth > list.ActualWidth / 2 && Math.Abs(at - expected()) < 3,
                $"{where}: the line visible {line.IsVisible} at {at:0.#} (expected {expected():0.#}), {line.ActualWidth:0}x{line.ActualHeight}, effects {effects}");
            SaveWindowPicture(_main, picture);
        }
        // The events are made, so the real pointer is anywhere.
        var pointer = panel.PointerOverList;
        panel.PointerOverList = () => true;
        try
        {
            _vm.LoadQueue(Rows(3));
            await Settle(800);
            var second = RowOf(1)!.Value;
            await Check("the second row's upper half", second.Top + 0.25 * second.Height, () => second.Top, "a117-upper-half.png");
            await Check("the second row's lower half", second.Top + 0.75 * second.Height, () => second.Bottom, "a117-lower-half.png");
            await Check("below the last row", RowOf(2)!.Value.Bottom + 5, () => RowOf(2)!.Value.Bottom, "a117-end.png");

            var none = Raise(DragDrop.DragOverEvent, new DataObject(DataFormats.FileDrop, new[] { @"C:\a117\x.txt" }), second.Top + 2);
            A117(none == DragDropEffects.None && !line.IsVisible, $"a file it cannot take: effects {none}, the line visible {line.IsVisible}");
            var own = Raise(DragDrop.DragOverEvent, new DataObject(typeof(LiveQueueItem), _vm.Queue[1]), second.Top + 2);
            A117(own == DragDropEffects.Move && !line.IsVisible, $"the dragged row itself: effects {own}, the line visible {line.IsVisible}");

            _vm.LoadQueue([]);
            await Settle(500);
            await Check("an empty list", list.ActualHeight / 2, () => 0, "a117-empty.png");
            Raise(DragDrop.DragLeaveEvent, new DataObject(), 5);
            A117(!line.IsVisible, $"after the drag left: the line visible {line.IsVisible}");

            const int Many = 60;
            _vm.LoadQueue(Rows(Many));
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(800);
            // One event, then the pointer rests: the panel's own timer scrolls, about three rows a second.
            Raise(DragDrop.DragOverEvent, new DataObject(DataFormats.FileDrop, new[] { @"C:\a117\x.mp4" }), list.ActualHeight - 3);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            while (watch.ElapsedMilliseconds < Many * 500 && !(RowOf(Many - 1)?.Bottom <= list.ActualHeight)) await Idle(100);
            Log("A117", $"NOTE scrolled to the end of {Many} rows in {watch.ElapsedMilliseconds} ms, list {list.ActualHeight:0} DIP high");
            await Check("the end of a long list, reached at its bottom edge", list.ActualHeight - 3, () => RowOf(Many - 1)?.Bottom ?? -1, "a117-long-end.png");
        }
        finally
        {
            panel.PointerOverList = pointer;
            Raise(DragDrop.DragLeaveEvent, new DataObject(), 5);
            _vm.LoadQueue(queue);
            _vm.SelectedItem = _vm.Queue.FirstOrDefault();
            await Settle(1000);
        }
    }
}
