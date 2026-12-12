using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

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
            foreach (double size in new[] { 1400.0, 1150, 1000, 900 })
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
                // (a window too narrow for the live column's least beside the panel: the worship order gives only the rest)
                double live = At("OutputColumnHost").Width;
                bool kept = Math.Abs(opened.Width - order.Width) < 1 || Math.Abs(live - 340) < 1 && opened.Width < order.Width;
                A086(kept && _vm.IsItemSettingsPanelShown,
                    $"{size:0} DIP: unfolded, the worship order {opened.Width} DIP as folded ({order.Width}); the window {windowWidth:0} -> {_main.ActualWidth:0}, the live column {At("OutputColumnHost").Width}");
                string fault = Sends();
                A086(fault == "", $"{size:0} DIP open: the send buttons on the window {fault}");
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
}
