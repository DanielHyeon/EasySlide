using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Extensions.DependencyInjection;
using Axicultus.Wpf.Theme;

namespace Harness;

// a140: every line and control of the media page can be reached at every height of the window, by its scroll area.
internal static partial class Program
{
    private static async Task A140Heights()
    {
        Ctx("a140 heights");
        var play = Descendants(_main).OfType<Button>().First(b => AutomationProperties.GetName(b) == "재생/일시정지" && b.Command == _vm.Media.PagePlayCommand);
        IEnumerable<FrameworkElement> Above(DependencyObject of)
        {
            for (var up = VisualTreeHelper.GetParent(of); up is FrameworkElement element; up = VisualTreeHelper.GetParent(up)) yield return element;
        }
        var scroll = Above(play).TakeWhile(up => up is not TabControl).OfType<ScrollViewer>().FirstOrDefault();
        if (scroll?.Content is not Grid page) { A140(false, "the page has no scroll area"); return; }
        var controls = Above(play).OfType<StackPanel>().First();
        var parts = Descendants(page).OfType<FrameworkElement>().Where(part => part is Button or ToggleButton or Slider
            || part is TextBlock && (part.Parent == page || part.Parent is StackPanel lines && lines.Parent == page)).ToList();
        var time = page.Children.OfType<TextBlock>().Single();
        string Name(FrameworkElement part) => part == time ? "the time" : part is TextBlock text ? "\"" + new System.Windows.Documents.TextRange(text.ContentStart, text.ContentEnd).Text + "\"" : AutomationProperties.GetName(part);
        // Whole inside everything it stands in, up to the window.
        bool Seen(FrameworkElement part) => part.ActualHeight > 0 && Above(part).Prepend(part).All(up =>
        {
            var at = part.TransformToVisual(up).TransformBounds(new Rect(part.RenderSize));
            var room = LayoutInformation.GetLayoutClip(up)?.Bounds ?? new Rect(up.RenderSize);
            return at.Top > room.Top - 1 && at.Bottom < room.Bottom + 1 && at.Left > room.Left - 1 && at.Right < room.Right + 1;
        });
        bool Reached(FrameworkElement part)
        {
            scroll.ScrollToVerticalOffset(part.TranslatePoint(new Point(0, part.ActualHeight / 2), page).Y + page.Margin.Top - scroll.ViewportHeight / 2);
            scroll.UpdateLayout();
            return Seen(part);
        }

        var theme = _sp.GetRequiredService<IThemeService>();
        var size = theme.CurrentSize;
        double width = _main.Width, height = _main.Height;
        int panel = _vm.ItemSettingsPanelWidth;
        var state = _main.WindowState;
        _main.WindowState = WindowState.Normal;
        try
        {
            // The panel's width: 260 is its least, 0 the default, 600 as wide as the window leaves. (The lowest window at the default is the last: the wheel needs it.)
            foreach (var (at, high, wide) in new[] { InterfaceSize.Standard, InterfaceSize.Senior }.SelectMany(at =>
                new[] { (at, 768d, 600), (at, 768, 260), (at, 540, 260), (at, 1000, 0), (at, 768, 0), (at, 640, 0), (at, 540, 0) }))
            {
                _vm.ItemSettingsPanelWidth = wide;
                theme.ApplyInterfaceSize(at);
                _main.Width = 1280;
                _main.Height = high;
                await Settle(500);
                scroll.ScrollToTop();
                await Idle(200);
                SaveWindowPicture(_main, $"a140-page-{at}-{high:0}{(wide == 0 ? "" : "-panel" + wide)}.png");
                // The controls by the height of their middles.
                var rows = parts.Where(part => part is Button or ToggleButton || part is Slider && part.IsDescendantOf(controls))
                    .GroupBy(part => Math.Round(part.TranslatePoint(new Point(0, part.ActualHeight / 2), page).Y / 10)).Select(row => row.Count()).ToList();
                var sliders = Descendants(controls).OfType<Slider>().Select(slider => (Left: slider.TranslatePoint(new Point(), page).X, slider.ActualWidth)).ToList();
                A140(rows.SequenceEqual([5, 2, 1, 1]) && sliders[0] == sliders[1],
                    $"{at} {_main.ActualHeight:0}, panel {wide}, page {page.ActualWidth:0} wide: controls in rows of {string.Join("/", rows)}, buttons {play.ActualWidth:0} wide, sliders at {string.Join(" and ", sliders.Select(s => $"{s.Left:0}, {s.ActualWidth:0} wide"))}");
                var notSeen = parts.Where(part => !Seen(part)).Select(Name).ToList();
                var lost = parts.Where(part => !Reached(part)).Select(Name).ToList();
                scroll.ScrollToTop();
                A140(lost.Count == 0, $"{at} {_main.ActualHeight:0}, panel {wide}: rows {string.Join("/", page.RowDefinitions.Select(row => row.ActualHeight.ToString("0")))}, the time {time.ActualHeight:0} high, to scroll {scroll.ScrollableHeight:0}"
                    + $"; not whole at once: {(notSeen.Count == 0 ? "none" : string.Join(", ", notSeen))}; out of reach: {(lost.Count == 0 ? "none" : string.Join(", ", lost))}");
            }
            // The window is at its least height here, so there is something to scroll.
            await Idle(200);
            foreach (var slider in parts.OfType<Slider>())
            {
                double value = slider.Value, top = scroll.VerticalOffset;
                slider.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) { RoutedEvent = UIElement.MouseWheelEvent });
                await Idle(100);
                A140(slider.IsEnabled && slider.Value == value && scroll.VerticalOffset > top, $"the wheel over \"{Name(slider)}\": it stays at {slider.Value:0.0} (was {value:0.0}), the page scrolls {top:0} -> {scroll.VerticalOffset:0}");
                scroll.ScrollToTop();
                await Idle(100);
            }
            bool taken = false;
            foreach (var key in new[] { Key.Down, Key.Right, Key.PageDown, Key.End })
            {
                var press = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(play)!, Environment.TickCount, key) { RoutedEvent = UIElement.KeyDownEvent };
                play.RaiseEvent(press);
                await Idle(50);
                taken |= press.Handled || scroll.VerticalOffset != 0;
            }
            A140(!taken && !scroll.Focusable, "the scroll area takes no arrow, Page or End key from a button on it, and no focus");
        }
        finally
        {
            theme.ApplyInterfaceSize(size);
            _vm.ItemSettingsPanelWidth = panel;
            (_main.Width, _main.Height, _main.WindowState) = (width, height, state);
            await Settle(500);
        }
    }
}
