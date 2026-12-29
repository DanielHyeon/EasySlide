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
        var page = (Grid)VisualTreeHelper.GetParent(Above(play).OfType<WrapPanel>().First());
        var scroll = Above(page).TakeWhile(up => up is not TabControl).OfType<ScrollViewer>().FirstOrDefault();
        var parts = Descendants(page).OfType<FrameworkElement>().Where(part => part is Button or ToggleButton or Slider
            || part is TextBlock && (part.Parent == page || part.Parent is StackPanel lines && lines.Parent == page)).ToList();
        var time = page.Children.OfType<TextBlock>().Single();
        string Name(FrameworkElement part) => part == time ? "the time" : part is TextBlock text ? "\"" + new System.Windows.Documents.TextRange(text.ContentStart, text.ContentEnd).Text + "\"" : AutomationProperties.GetName(part);
        // Whole inside everything it stands in, up to the window.
        bool Seen(FrameworkElement part) => part.ActualHeight > 0 && Above(part).Prepend(part).All(up =>
        {
            var at = part.TransformToVisual(up).TransformBounds(new Rect(part.RenderSize));
            var room = LayoutInformation.GetLayoutClip(up)?.Bounds ?? new Rect(up.RenderSize);
            return at.Top > room.Top - 1 && at.Bottom < room.Bottom + 1;
        });
        bool Reached(FrameworkElement part)
        {
            if (scroll != null)
            {
                scroll.ScrollToVerticalOffset(part.TranslatePoint(new Point(0, part.ActualHeight / 2), page).Y + page.Margin.Top - scroll.ViewportHeight / 2);
                scroll.UpdateLayout();
            }
            return Seen(part);
        }

        var theme = _sp.GetRequiredService<IThemeService>();
        var size = theme.CurrentSize;
        double width = _main.Width, height = _main.Height;
        var state = _main.WindowState;
        _main.WindowState = WindowState.Normal;
        try
        {
            foreach (var (at, high) in new[] { (InterfaceSize.Standard, 1000d), (InterfaceSize.Standard, 768), (InterfaceSize.Standard, 640), (InterfaceSize.Standard, 540),
                (InterfaceSize.Senior, 1000), (InterfaceSize.Senior, 768), (InterfaceSize.Senior, 640), (InterfaceSize.Senior, 540) })
            {
                theme.ApplyInterfaceSize(at);
                _main.Width = 1280;
                _main.Height = high;
                await Settle(500);
                scroll?.ScrollToTop();
                await Idle(200);
                SaveWindowPicture(_main, $"a140-page-{at}-{high:0}.png");
                int controls = Above(play).OfType<WrapPanel>().First().Children.OfType<FrameworkElement>().Select(part => Math.Round(part.TranslatePoint(new Point(0, part.ActualHeight / 2), page).Y / 10)).Distinct().Count();
                var notSeen = parts.Where(part => !Seen(part)).Select(Name).ToList();
                var lost = parts.Where(part => !Reached(part)).Select(Name).ToList();
                scroll?.ScrollToTop();
                A140(lost.Count == 0, $"{at} {_main.ActualHeight:0}: rows {string.Join("/", page.RowDefinitions.Select(row => row.ActualHeight.ToString("0")))}, the time {time.ActualHeight:0} high, to scroll {scroll?.ScrollableHeight ?? 0:0}"
                    + $"; the controls stand in {controls} rows; not whole at once: {(notSeen.Count == 0 ? "none" : string.Join(", ", notSeen))}; out of reach: {(lost.Count == 0 ? "none" : string.Join(", ", lost))}");
            }
            // The window is at its least height here, so there is something to scroll.
            if (scroll == null) { A140(false, "the page has no scroll area"); return; }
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
            (_main.Width, _main.Height, _main.WindowState) = (width, height, state);
            await Settle(500);
        }
    }
}
