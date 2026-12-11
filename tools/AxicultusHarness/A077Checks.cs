// a077: the WPF app's own checks of a077: the View menu's slides row (off at first, saved, nothing drawn while off, the
// preview item drawn first when turned on, the worship list's height kept) and the item settings panel's header. Written
// against main too (new parts found by name or reflection), so they can be seen to fail there. The caption tab's own a077
// checks are shared (HarnessShared\A077CaptionChecks.cs). Results are [A077] PASS/FAIL lines.
using System;
using System.Collections;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Axicultus.Wpf;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private static bool _a077SlidesRowSeen;

    private static void A077(bool pass, string what) => Log("A077", (pass ? "PASS " : "FAIL ") + what);

    private static T? MainField<T>(string name) where T : class =>
        typeof(MainWindow).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(_main) as T;

    // The saved setting (null on main: no such key).
    private static bool? SlidesRowSaved()
    {
        var key = typeof(AxicultusSettingKeys).GetField("MainSlidesRowShown")?.GetValue(null) as SettingKey<bool>;
        return key == null ? null : _sp.GetRequiredService<ISettingsService>().Get(key);
    }

    private static string SlidesRows()
    {
        var row = (FrameworkElement)_main.FindName("nextSlidesScroll");
        var grip = (FrameworkElement)_main.FindName("nextSlidesGrip");
        var list = Logical(_main).OfType<ListView>().FirstOrDefault(l => l.Name == "QueueList");
        return $"row {row.Visibility} ({MainField<ICollection>("_nextSlideThumbs")?.Count} thumbnail(s), key '{MainField<string>("_nextSlidesKey")}'), " +
            $"grip {grip.Visibility}, drawing ahead {MainField<System.Windows.Threading.DispatcherTimer>("_nextSlidesTimer")?.IsEnabled == true}, " +
            $"worship list {list?.ActualHeight:0.#} DIP, preview '{_vm.PreviewPanelItem?.Title}', saved {SlidesRowSaved()?.ToString() ?? "(no key)"}";
    }

    private static void ToggleMenu(MenuItem item) => ((IToggleProvider)new MenuItemAutomationPeer(item)).Toggle();

    // The first phase that shows the slides row: off at first, then on from the View menu (later phases: on again). Left
    // on for the a076 checks.
    private static async Task A077SlidesRowOn()
    {
        var item = _main.FindName("Menu_SlidesRow") as MenuItem;
        if (_a077SlidesRowSeen)
        {
            if (item is { IsChecked: false }) { ToggleMenu(item); await Settle(1000); }
            return;
        }
        _a077SlidesRowSeen = true;
        Ctx("a077 slides row on");
        var row = (FrameworkElement)_main.FindName("nextSlidesScroll");
        var grip = (FrameworkElement)_main.FindName("nextSlidesGrip");
        var thumbs = MainField<ICollection>("_nextSlideThumbs");
        var list = Logical(_main).OfType<ListView>().First(l => l.Name == "QueueList");
        double listHeight = list.ActualHeight;
        await Settle(800);
        A077(item is { IsCheckable: true, IsChecked: false } && !row.IsVisible && !grip.IsVisible && thumbs?.Count == 0
                && MainField<string>("_nextSlidesKey") == null && MainField<System.Windows.Threading.DispatcherTimer>("_nextSlidesTimer")?.IsEnabled != true
                && SlidesRowSaved() == false,
            $"View > '{item?.Header}' is off at first: no slides row, no grip, nothing drawn or drawn ahead: {SlidesRows()}");
        SaveWindowPicture(_main, "a077-slides-row-off.png");
        if (((FrameworkElement)_main.FindName("ShowStatusMenu")).Parent is MenuItem view)
        {
            view.IsSubmenuOpen = true;
            await Settle(500);
            if (view.Template.FindName("PART_Popup", view) is System.Windows.Controls.Primitives.Popup { Child: FrameworkElement menu })
                SaveElementPicture(menu, "a077-view-menu.png");
            view.IsSubmenuOpen = false;
            await Settle(300);
        }
        if (item == null) return;

        var watch = Stopwatch.StartNew();
        ToggleMenu(item);
        await Settle(300);
        while (_main.NextSlidesFillTime == null && watch.ElapsedMilliseconds < 60_000) await Idle(100);
        await Settle(500);
        var nextSlides = (ItemsControl)_main.FindName("nextSlides");
        A077(item.IsChecked && row.IsVisible && grip.IsVisible && _main.NextSlidesFillTime != null && nextSlides.Items.Count > 0
                && (_vm.PreviewLyricsPages.Count == 0 || thumbs?.Count == _vm.PreviewLyricsPages.Count)
                && Math.Abs(list.ActualHeight - listHeight) < 0.5 && SlidesRowSaved() == true,
            $"turned on, the row shows the preview item's slides, drawn first ({_main.NextSlidesFillTime?.TotalMilliseconds:0} ms), saved, " +
            $"the worship list's height kept (was {listHeight:0.#}): {SlidesRows()}");
        SaveWindowPicture(_main, "a077-slides-row-on.png");
    }

    // The slides row turned off again (the default, as the run leaves it): no row, nothing drawn, the worship list's height
    // kept, the strip's picture still shown; and the caption tab with it off.
    private static async Task A077SlidesRowOff()
    {
        Ctx("a077 slides row off");
        if (_main.FindName("Menu_SlidesRow") is not MenuItem item)
        {
            A077(false, "View > slides row: no such menu item");
            return;
        }
        var row = (FrameworkElement)_main.FindName("nextSlidesScroll");
        var grip = (FrameworkElement)_main.FindName("nextSlidesGrip");
        var list = Logical(_main).OfType<ListView>().First(l => l.Name == "QueueList");
        bool captionTab = _main.CaptionTab?.IsVisible == true;
        if (captionTab) _main.ShowCaptionTab(false);
        await Settle(600);
        double listHeight = list.ActualHeight;
        if (!item.IsChecked) { ToggleMenu(item); await Settle(1000); } // (on first, when an earlier stage left it off)
        ToggleMenu(item);
        await Settle(1500);
        bool picture = StripPictureShown(out string how);
        A077(!item.IsChecked && !row.IsVisible && !grip.IsVisible && MainField<System.Windows.Threading.DispatcherTimer>("_nextSlidesTimer")?.IsEnabled != true
                && Math.Abs(list.ActualHeight - listHeight) < 0.5 && picture && SlidesRowSaved() == false,
            $"turned off: no row, no grip, nothing drawn ahead, the worship list's height kept (was {listHeight:0.#}), the strip's picture shown ({how}): {SlidesRows()}");
        SaveWindowPicture(_main, "a077-slides-row-off-again.png");
        // Another output monitor's shape: the small picture follows the sample screen's height (its Viewbox is set in code).
        var settings = _sp.GetRequiredService<ISettingsService>();
        bool wide = settings.Get(AxicultusSettingKeys.IsMonitorWide);
        double heightBefore = _vm.SampleScreenHeight;
        settings.Set(AxicultusSettingKeys.IsMonitorWide, !wide);
        await Settle(1500);
        bool other = StripPictureShown(out string otherHow);
        double otherHeight = _vm.SampleScreenHeight;
        SaveElementPicture((FrameworkElement)_main.FindName("nextStrip"), "a077-strip-other-shape.png");
        settings.Set(AxicultusSettingKeys.IsMonitorWide, wide);
        await Settle(1500);
        bool again = StripPictureShown(out string againHow);
        A077(otherHeight != heightBefore && other && again && _vm.SampleScreenHeight == heightBefore,
            $"the sample screen {heightBefore} -> {otherHeight} high: the strip's picture is the scene whole ({otherHow}), and back ({againHow})");
        if (_main.CaptionTab != null)
        {
            _main.ShowCaptionTab(true);
            await Settle(1000);
            bool shownThere = StripPictureShown(out how);
            A077(!row.IsVisible && !grip.IsVisible && shownThere, $"under the caption tab with the row off: no row, the strip's picture shown ({how})");
            SaveWindowPicture(_main, "a077-captiontab-slides-row-off.png");
            _main.ShowCaptionTab(captionTab);
            await Settle(800);
        }
    }

    // The slides row and the caption tab's look fold kept over a restart: "a077set" turns both on and leaves them, the next
    // run with -KeepState starts with "a077kept", which finds them on and turns them off.
    private static async Task A077Set()
    {
        Ctx("a077 set before the restart");
        var item = _main.FindName("Menu_SlidesRow") as MenuItem;
        var fold = _main.CaptionTab?.FindName("LookToggle") as ToggleButton;
        A077(item is { IsChecked: false } && fold is { IsChecked: false }, $"the slides row and the look fold are off in a fresh copy: {SlidesRows()}, fold {fold?.IsChecked}");
        if (item == null || fold == null) return;
        ToggleMenu(item);
        _main.ShowCaptionTab(true);
        await Settle(800);
        ((IToggleProvider)new ToggleButtonAutomationPeer(fold)).Toggle();
        await Settle(1500);
        A077(item.IsChecked && fold.IsChecked == true, $"both turned on for the restart: {SlidesRows()}, fold {fold.IsChecked}");
        _main.ShowCaptionTab(false);
        await Settle(500);
    }

    private static async Task A077Kept()
    {
        Ctx("a077 kept after the restart");
        var item = _main.FindName("Menu_SlidesRow") as MenuItem;
        var row = (FrameworkElement)_main.FindName("nextSlidesScroll");
        _main.ShowCaptionTab(true);
        await Settle(1500);
        var fold = _main.CaptionTab?.FindName("LookToggle") as ToggleButton;
        bool rows = _main.CaptionTab?.LookRow.IsVisible == true;
        A077(item is { IsChecked: true } && row.IsVisible, $"after a restart the slides row is shown, as chosen: {SlidesRows()}");
        A077(fold is { IsChecked: true } && rows, $"after a restart the look fold is open, as chosen: fold {fold?.IsChecked}, its rows shown {rows}");
        SaveWindowPicture(_main, "a077-after-restart.png");
        if (fold is { IsChecked: true }) ((IToggleProvider)new ToggleButtonAutomationPeer(fold)).Toggle();
        if (item is { IsChecked: true }) ToggleMenu(item);
        _main.ShowCaptionTab(false);
        await Settle(800);
    }

    // The item settings panel's header: what its text is of (the next item to send, or the one live now).
    private static void A077Header(bool live)
    {
        var name = (TextBlock)_main.FindName("itemSettingsItemName");
        string title = _vm.PreviewPanelTitleText;
        string expected = UiText.Format("MainWindow", live ? "SettingsHeadLive" : "SettingsHeadNext", title);
        A077(name.Text == expected && title.Length > 0 && expected.Contains(title) && !expected.StartsWith('['),
            $"the item settings header says '{name.Text}' (expected '{expected}', the preview item {(live ? "live" : "next")})");
    }
}
