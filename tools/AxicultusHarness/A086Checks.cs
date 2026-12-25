using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Axicultus.Wpf;
using Axicultus.Wpf.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

// a086: the item settings panel in a smaller window: unfolding it leaves the worship order's width (its room comes from the
// live column); folding it again or hiding the live picture leaves the next strip's buttons on the window; the rail's tab
// buttons open the peek on their page and a second press closes it.
internal static partial class Program
{
    private static void A086(bool pass, string what) => Log("A086", (pass ? "PASS " : "FAIL ") + what);

    private static string Sends()
    {
        Rect window = At("ClassicFrmMainConsole");
        var parts = new[] { "previousSend", "nextSend", "copySend", "showSend" }.Select(name => (name, part: Part<FrameworkElement>(name))).ToArray();
        var lost = parts.Where(p => !p.part.IsVisible || p.part.ActualWidth < 1 || !window.Contains(At(p.part))).Select(p => $"{p.name} {At(p.part)} visible {p.part.IsVisible}").ToArray();
        return lost.Length == 0 ? "" : string.Join("; ", lost) + $" (window {window})";
    }

    // The source tabs share the strip's width in one row, each at least its name's width and 28 DIP high; a strip too narrow
    // for that: rows, every name whole.
    private static void A086Tabs(string where)
    {
        var strip = Part<TabControl>("LeftBrowserTabs");
        var tabs = strip.Items.OfType<TabItem>().Where(tab => tab.IsVisible).ToArray();
        var at = tabs.Select(tab => At(tab)).ToArray();
        bool whole = tabs.All(tab => tab.Header is FrameworkElement header && header.ActualWidth >= header.DesiredSize.Width - .5 && tab.ActualWidth >= header.DesiredSize.Width);
        bool oneRow = at.All(r => Math.Abs(r.Top - at[0].Top) < 1);
        bool shared = oneRow && at.All(r => Math.Abs(r.Width - at[0].Width) < 1) && at[^1].Right >= At(strip).Right - tabs.Length - 2;
        bool tall = at.All(r => r.Height >= 28 - .5);
        A086(whole && tall && (shared || !oneRow), $"{where}: the source tabs {(shared ? "share the strip" : oneRow ? "in one row, NOT sharing it" : "in rows")} ({At(strip).Width} DIP): {string.Join(", ", tabs.Select((tab, i) => $"'{(tab.Header as TextBlock)?.Text}' {at[i].Width}x{at[i].Height}"))}");
    }

    // The Set page's text boxes in the open panel show their whole line (a fixed 26 DIP cut the image path's foot).
    private static async Task A086SetPage()
    {
        _vm.PreviewPanelMode = Axicultus.Wpf.Shell.PreviewPanelMode.Format;
        await Settle(800);
        SaveWindowPicture(_main, "a086-set-page.png");
        var boxes = Descendants(Part<FrameworkElement>("ItemSettingsPanel")).OfType<TextBox>().Where(box => box.IsVisible).ToArray();
        var cut = boxes.Where(box => box.Template.FindName("PART_ContentHost", box) is ScrollViewer host && host.ExtentHeight > host.ViewportHeight + .5)
            .Select(box => $"'{System.Windows.Automation.AutomationProperties.GetName(box)}{box.Name}' {box.ActualHeight:0.#} DIP").ToArray();
        A086(boxes.Length > 0 && cut.Length == 0, $"the Set page's {boxes.Length} text boxes show their whole line{(cut.Length > 0 ? ": cut " + string.Join(", ", cut) : "")}");
        _vm.PreviewPanelMode = Axicultus.Wpf.Shell.PreviewPanelMode.Text;
        await Settle(400);
    }

    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var deeper in Descendants(child)) yield return deeper;
        }
    }

    private static async Task A086Phase()
    {
        Ctx("a086 panel in a smaller window");
        if (_main.CaptionTab != null) _main.ShowCaptionTab(false);
        bool pinned = _vm.IsItemSettingsPanelShown, picture = LivePictureShown;
        var state = _main.WindowState;
        double width = _main.Width, left = _main.Left;
        try
        {
            _main.WindowState = WindowState.Normal;
            foreach (double size in new[] { 1400.0, 1150, 1000, 900, 800 })
            {
                _vm.IsItemSettingsPanelShown = false;
                await Settle(500);
                _main.Width = size;
                await Settle(800);
                if (!LivePictureShown) Push("livePictureButton");
                await Settle(500);
                Rect order = At("ClassicSourcePane");
                double windowWidth = _main.ActualWidth;
                Push("itemSettingsExpand");
                await Settle(800);
                Rect opened = At("ClassicSourcePane");
                SaveWindowPicture(_main, $"a086-open-{size:0}.png");
                // (a window too narrow for the live column's least beside the panel grows by the rest)
                bool kept = Math.Abs(opened.Width - order.Width) < 1;
                A086(kept && _vm.IsItemSettingsPanelShown,
                    $"{size:0} DIP: unfolded, the worship order {opened.Width} DIP as folded ({order.Width}); the window {windowWidth:0} -> {_main.ActualWidth:0}, the live column {At("OutputColumnHost").Width}");
                string fault = Sends();
                A086(fault == "", $"{size:0} DIP open: the send buttons on the window {fault}");
                if (size == 800) await A086SetPage();
                Push("livePictureButton");
                await Settle(800);
                fault = Sends();
                SaveWindowPicture(_main, $"a086-open-hidden-{size:0}.png");
                A086(fault == "", $"{size:0} DIP open, the live picture hidden: the send buttons on the window {fault}");
                Push("livePictureButton");
                await Settle(800);
                Push("itemSettingsToggle");
                await Settle(800);
                fault = Sends();
                SaveWindowPicture(_main, $"a086-folded-again-{size:0}.png");
                A086(fault == "" && Math.Abs(At("ClassicSourcePane").Width - order.Width) < 1,
                    $"{size:0} DIP folded again: the worship order {At("ClassicSourcePane").Width} ({order.Width}); the send buttons on the window {fault}");
                Push("livePictureButton");
                await Settle(800);
                fault = Sends();
                SaveWindowPicture(_main, $"a086-folded-hidden-{size:0}.png");
                A086(fault == "", $"{size:0} DIP folded, the live picture hidden: the send buttons on the window {fault}");
                Push("livePictureButton");
                await Settle(500);
                A086Tabs($"{size:0} DIP");
            }

            // The rail's tab buttons: a press opens the peek on its page, the same one again closes it, another moves it.
            _vm.IsItemSettingsPanelShown = false;
            await Settle(500);
            Push("itemSettingsRailText");
            await Settle(400);
            bool openText = _vm.IsItemSettingsPeekOpen && Part<System.Windows.Controls.Primitives.ToggleButton>("IndradioButtonText").IsChecked == true;
            Push("itemSettingsRailInfo");
            await Settle(400);
            bool movedInfo = _vm.IsItemSettingsPeekOpen && Part<System.Windows.Controls.Primitives.ToggleButton>("IndradioButtonInfo").IsChecked == true;
            Push("itemSettingsRailInfo");
            await Settle(400);
            bool closed = !_vm.IsItemSettingsPeekOpen;
            A086(openText && movedInfo && closed, $"the rail's Text opens the peek on its page ({openText}), Info moves it ({movedInfo}), Info again closes it ({closed})");
        }
        finally
        {
            if (_vm.IsItemSettingsPeekOpen) _vm.ClosePeek();
            _main.Width = width;
            _main.Left = left;
            _main.WindowState = state;
            _vm.IsItemSettingsPanelShown = pinned;
            if (LivePictureShown != picture) Push("livePictureButton");
            await Settle(600);
        }
    }

    // a118: the panel's edge dragged (the thumb's own events, no mouse): the window and the worship order keep their widths, the
    // live column its least; the width comes back after a fold and after a narrow window; the peek has it without the edge; a
    // double click gives the default back.
    private static async Task A118Phase()
    {
        Ctx("a118 the panel's width dragged");
        if (_main.CaptionTab != null) _main.ShowCaptionTab(false);
        var settings = _sp.GetRequiredService<ISettingsService>();
        var grip = Part<Thumb>("itemSettingsGrip");
        bool pinned = _vm.IsItemSettingsPanelShown;
        var state = _main.WindowState;
        double width = _main.Width, left = _main.Left;
        double Body() => Part<FrameworkElement>("ItemSettingsBody").ActualWidth;
        async Task Drag(params double[] steps)
        {
            grip.RaiseEvent(new DragStartedEventArgs(0, 0));
            foreach (double step in steps) { grip.RaiseEvent(new DragDeltaEventArgs(step, 0)); await Settle(150); }
            grip.RaiseEvent(new DragCompletedEventArgs(steps.Sum(), 0, false));
            await Settle(500);
        }
        try
        {
            _main.WindowState = WindowState.Normal;
            _vm.IsItemSettingsPanelShown = true;
            _vm.ItemSettingsPanelWidth = 0;
            _main.Width = 1400;
            await Settle(800);
            double window = _main.ActualWidth, least = _main.MinWidth, order = At("ClassicSourcePane").Width;
            bool Kept() => _main.ActualWidth == window && _main.MinWidth == least && Math.Abs(At("ClassicSourcePane").Width - order) < 1 && At("OutputColumnHost").Width >= 339;
            string Now() => $"panel {Body():0.#}, saved {settings.Get(AxicultusSettingKeys.MainItemSettingsPanelWidth)}, window {_main.ActualWidth:0} (least {_main.MinWidth:0}), worship order {At("ClassicSourcePane").Width}, live {At("OutputColumnHost").Width}";
            const double narrow = MainWindow.ItemSettingsWidth.Least;
            await Drag(-1000);
            A086(Math.Abs(Body() - narrow) < 1 && settings.Get(AxicultusSettingKeys.MainItemSettingsPanelWidth) == narrow && Kept(), "a121 dragged narrower than the default, the least: " + Now());
            Push("itemSettingsToggle");
            await Settle(800);
            Push("itemSettingsRailTitle");
            await Settle(500);
            A086(_vm.IsItemSettingsPeekOpen && Math.Abs(Body() - narrow) < 1, $"a121 the peek as narrow: {At("ItemSettingsPeekHost")}");
            _vm.ClosePeek();
            Push("itemSettingsExpand");
            await Settle(800);
            A086(Math.Abs(Body() - narrow) < 1 && Kept(), "a121 folded and unfolded: " + Now());
            await Drag(340 - narrow + 60, 60);
            A086(Math.Abs(Body() - 460) < 1 && settings.Get(AxicultusSettingKeys.MainItemSettingsPanelWidth) == 460 && At("nextStrip").Width >= 459 && Kept(), "a118 dragged 120 DIP wider: " + Now());
            SaveWindowPicture(_main, "a118-wide.png");
            Push("itemSettingsToggle");
            await Settle(800);
            Push("itemSettingsRailTitle");
            await Settle(500);
            A086(_vm.IsItemSettingsPeekOpen && Math.Abs(Body() - 460) < 1 && !grip.IsVisible && At("OutputColumnHost").Contains(At("ItemSettingsPeekHost")), $"a118 the peek at {At("ItemSettingsPeekHost")} over {At("OutputColumnHost")}, no edge ({!grip.IsVisible})");
            SaveWindowPicture(_main, "a118-peek.png");
            _vm.ClosePeek();
            Push("itemSettingsExpand");
            await Settle(800);
            A086(Math.Abs(Body() - 460) < 1 && Kept(), "a118 folded and unfolded: " + Now());
            await Drag(5000);
            A086(Math.Abs(At("OutputColumnHost").Width - 340) < 2 && Kept(), "a118 dragged as far as it goes: " + Now());
            int saved = settings.Get(AxicultusSettingKeys.MainItemSettingsPanelWidth);
            SaveWindowPicture(_main, "a118-widest.png");
            _main.Width = 1100;
            await Settle(800);
            A086(Body() < saved - 50 && At("OutputColumnHost").Width >= 339 && settings.Get(AxicultusSettingKeys.MainItemSettingsPanelWidth) == saved, "a118 the window narrower, the panel gives: " + Now());
            await Drag(); // (a press alone keeps the saved width)
            _main.Width = 1400;
            await Settle(800);
            A086(Math.Abs(Body() - saved) < 2, "a118 the window wide again: " + Now());
            grip.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Control.PreviewMouseDoubleClickEvent });
            await Settle(500);
            A086(Math.Abs(Body() - 340) < 1 && settings.Get(AxicultusSettingKeys.MainItemSettingsPanelWidth) == 0 && Kept(), "a118 a double click, the default width: " + Now());
        }
        finally
        {
            if (_vm.IsItemSettingsPeekOpen) _vm.ClosePeek();
            _vm.ItemSettingsPanelWidth = _panelWidth;
            _main.Width = width;
            _main.Left = left;
            _main.WindowState = state;
            _vm.IsItemSettingsPanelShown = pinned;
            await Settle(600);
        }
    }

    // a086b: the window as the profile left it (its place and size, over both screens maybe): fold and unfold, the worship order's
    // column and its worship list measured each time; the Set page in the open panel.
    private static async Task A086Kept()
    {
        Ctx("a086 the profile's window");
        if (_main.CaptionTab != null) _main.ShowCaptionTab(false);
        string Where() => $"window {_main.Left:0},{_main.Top:0} {_main.ActualWidth:0}x{_main.ActualHeight:0} dpi {System.Windows.Media.VisualTreeHelper.GetDpi(_main).PixelsPerDip:0.##}, " +
            $"source {At("ClassicSourcePane")}, right col {Part<ColumnDefinition>("ClassicRightColumn").ActualWidth:0.#} (min {Part<ColumnDefinition>("ClassicRightColumn").MinWidth:0.#}), live {At("OutputColumnHost").Width}, panel shown {_vm.IsItemSettingsPanelShown}";
        Log("A086", "start: " + Where());
        SaveWindowPicture(_main, "a086b-start.png");
        foreach (int round in new[] { 1, 2 })
        {
            if (_vm.IsItemSettingsPanelShown) { Push("itemSettingsToggle"); await Settle(800); }
            Rect folded = At("ClassicSourcePane");
            Log("A086", $"round {round} folded: " + Where());
            SaveWindowPicture(_main, $"a086b-folded-{round}.png");
            Push("itemSettingsExpand");
            await Settle(800);
            Rect open = At("ClassicSourcePane");
            Log("A086", $"round {round} unfolded: " + Where());
            SaveWindowPicture(_main, $"a086b-open-{round}.png");
            A086(Math.Abs(open.Width - folded.Width) < 1, $"round {round}: the worship order {open.Width} DIP unfolded, {folded.Width} folded");
        }
        _vm.PreviewPanelMode = Axicultus.Wpf.Shell.PreviewPanelMode.Format;
        await Settle(800);
        SaveWindowPicture(_main, "a086b-format.png");
        _vm.PreviewPanelMode = Axicultus.Wpf.Shell.PreviewPanelMode.Text;
        await Settle(400);
    }
}
