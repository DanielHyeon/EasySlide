// a077: the caption tab cleanup's checks, shared by both harnesses (each passes its own check, note, settle, picture and tab
// helpers). Written against the caption library of main too (a077's new parts are found by name, its new members by
// reflection), so the same checks can be run on main and seen to fail there. Run with the caption tab shown and a text item
// of three pages or more in the output column; the copy's caption choices are put back after.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Axicultus.Atem;
using Axicultus.Wpf.Captions;

namespace Harness;

internal static class A077CaptionChecks
{
    // ShowLiveTab(true): the live tab shown, (false) the caption tab. Hold: a window the harness must not close meanwhile.
    internal sealed record Helpers(Action<bool, string> Check, Action<string> Note, Func<int, Task> Settle, Action<FrameworkElement, string> Picture,
        Func<bool, Task> ShowLiveTab, Action<Window, bool>? Hold = null);

    internal static async Task Run(Helpers h, CaptionConsole console, CaptionSession session, AtemCameraSwitch? atem, CaptionAtemPool? pool)
    {
        void Check(bool pass, string what) => h.Check(pass, "a077 " + what);
        var host = console.HostApp;
        var keptStyle = session.Style;
        bool keptVisible = session.Visible;
        int Current() => host.OutputPages.ToList().FindIndex(page => page.IsCurrent);
        int count = host.OutputPages.Count;
        string title = host.OutputItem?.Title ?? "";
        string State() => $"page {Current() + 1}/{host.OutputPages.Count} of '{title}', on air {session.Visible}, sync {session.SyncShow}, " +
            $"position '{console.ScoreRowLabel.Text}', item '{Text(console, "ItemLabel")}', reason '{Text(console, "StepProblem")}', next '{Text(console, "NextText")}'";
        if (count < 3)
        {
            Check(false, $"needs a text item of three pages or more in the output column: {State()}");
            return;
        }
        try
        {
            async Task<bool> PageIs(int page)
            {
                for (int i = 0; i < 30 && Current() != page; i++) await h.Settle(100);
                return Current() == page;
            }
            host.GoToOutputPage(host.OutputPages[0].Index);
            await PageIs(0);
            await h.Settle(400);

            // 1.2 (1): Next with "caption only" (sync off) turns a song's output page, as a step card does.
            session.SyncShow = false;
            await h.Settle(300);
            Invoke(console.NextButton);
            bool turned = await PageIs(1);
            Check(turned && !session.SyncShow, $"risky 1: Next with sync off turns the text item's output page (1 -> {Current() + 1}), the saved choice kept: {State()}");

            // 1.2 (2): Space on the caption tab is Next; it never shows or hides.
            console.ReleaseFocus();
            await h.Settle(300);
            bool visible = session.Visible;
            bool handled = Press(console.Surface, Key.Space);
            bool stepped = await PageIs(2);
            await h.Settle(300);
            Check(handled && stepped && session.Visible == visible,
                $"risky 2: Space on the caption tab steps (2 -> {Current() + 1}) and leaves the caption {(visible ? "on air" : "hidden")} (now {session.Visible}): {State()}");
            if (session.Visible != visible) session.SetVisible(visible);

            // The place large and the item small; the reason a step cannot be taken, in red under the buttons.
            host.GoToOutputPage(host.OutputPages[count - 1].Index);
            await PageIs(count - 1);
            await h.Settle(400);
            Check(console.ScoreRowLabel.Text == CaptionText.Format("CaptionConsole", "CaptionPosition", count, count) && Text(console, "ItemLabel") == title && title.Length > 0,
                $"the position '{console.ScoreRowLabel.Text}' large, the item's name under it: {State()}");
            Invoke(console.NextButton);
            await h.Settle(600);
            var reason = Find<TextBlock>(console, "StepProblem");
            Check(Current() == count - 1 && reason is { IsVisible: true } && reason.Text == CaptionText.Get("CaptionConsole", "StepLastPage")
                    && reason.Foreground is SolidColorBrush { Color.R: > 150, Color.G: < 120 },
                $"Next on the last page says why in red under the buttons and turns nothing: {State()}");
            if (Find<FrameworkElement>(console, "NavArea") is { } nav) h.Picture(nav, "a077-steps-reason");
            Invoke(console.PreviousButton);
            bool back = await PageIs(count - 2);
            await h.Settle(300);
            Check(back && reason is { IsVisible: false }, $"Previous takes a step and the reason goes: {State()}");

            // The scope selector instead of the sync check box: greyed for a text item, with the reason; Next says what it turns.
            var scope = Find<FrameworkElement>(console, "ScopeTrack");
            Check(scope is { IsEnabled: false } && Equals(scope.ToolTip, CaptionText.Get("CaptionConsole", "ScopeAlwaysScreen"))
                    && Find<RadioButton>(console, "ScreenStep") is { IsChecked: true } && !session.SyncShow && Text(console, "NextText") == CaptionText.Get("CaptionConsole", "NextScreen")
                    && console.FindName("SyncShow") == null,
                $"the scope selector replaces the sync check box: greyed for a text item ({scope?.IsEnabled}, tip '{scope?.ToolTip}') on \"screen too\", as Next does there, the saved choice kept ({session.SyncShow}), Next '{Text(console, "NextText")}'");
            session.SyncShow = true;
            await h.Settle(300);
            bool followsChoice = Find<RadioButton>(console, "ScreenStep") is { IsChecked: true };
            session.SyncShow = false;
            await h.Settle(300);
            Check(followsChoice && Find<RadioButton>(console, "ScreenStep") is { IsChecked: true } && !session.SyncShow,
                "greyed, the selector stays on \"screen too\" whatever the saved choice (the sync key) is, and does not write it");

            // The names: the labels before the choices and over the steps; "follow the singing"; "recover".
            string[] labels = ["SourceLabel", "ShowLabel", "StepsLabel"];
            Check(labels.All(name => Text(console, name).Length > 0) && Find<Button>(console, "RecoverNowButton") is { } recover
                    && Equals(recover.Content, CaptionText.Get("CaptionConsole", "RecoverNow")),
                $"the labels {string.Join(", ", labels.Select(name => $"'{Text(console, name)}'"))}, the recover button '{Find<Button>(console, "RecoverNowButton")?.Content}', " +
                $"follow the singing '{console.AutoNext.Content}'");

            // The status chips over the preview: a click shows the chip's details and its fixes.
            var chips = Find<Panel>(console, "StatusChips");
            var shown = chips?.Children.OfType<Button>().Where(chip => chip.IsVisible).ToList() ?? [];
            Check(chips is { IsVisible: true } && shown.Count >= 2 && shown.All(chip => AutomationProperties.GetName(chip).Length > 0)
                    && shown.Count == 2 + (atem != null ? 1 : 0) + (host.KeyScreen != null ? 1 : 0),
                $"the status chips ({shown.Count}): {string.Join(" | ", shown.Select(chip => $"{AutomationProperties.GetName(chip)} ({AutomationProperties.GetHelpText(chip).ReplaceLineEndings(" / ")})"))}");
            if (chips != null) h.Picture((FrameworkElement)chips.Parent, "a077-chips");
            if (shown.FirstOrDefault() is { } obs)
            {
                Invoke(obs);
                await h.Settle(500);
                var detail = console.FindName("ChipDetail") as Popup;
                var fixes = Find<Panel>(console, "ChipFixes");
                Check(detail is { IsOpen: true } && fixes?.Children.OfType<Button>().Any() == true,
                    $"a click on the '{AutomationProperties.GetName(obs)}' chip shows its details and fixes: {string.Join(", ", fixes?.Children.OfType<Button>().Select(fix => fix.Content) ?? [])}");
                if (detail?.Child is FrameworkElement open) h.Picture(open, "a077-chip-detail");
                if (detail != null) detail.IsOpen = false;
            }

            // The "look" fold: closed at first, the look summed up on its header; opened, kept with the look.
            var fold = Find<ToggleButton>(console, "LookToggle");
            Check(fold is { IsChecked: false } && console.LookRow.Visibility != Visibility.Visible && Text(console, "LookSummary").Length > 0,
                $"the look's fold is closed at first, its header '{Text(console, "LookSummary")}'");
            if (Find<FrameworkElement>(console, "LookArea") is { } look) h.Picture(look, "a077-look-closed");
            if (fold != null)
            {
                ((IToggleProvider)new ToggleButtonAutomationPeer(fold)).Toggle();
                await h.Settle(400);
                bool kept = session.Style.GetType().GetProperty("LookOpen")?.GetValue(session.Style) is true;
                Check(console.LookRow.IsVisible && kept, $"opened, the look's rows show and the fold is kept with the look ({kept})");
                if (Find<FrameworkElement>(console, "LookArea") is { } opened) h.Picture(opened, "a077-look-open");
                ((IToggleProvider)new ToggleButtonAutomationPeer(fold)).Toggle();
                await h.Settle(300);
            }

            // The overlap warning: the front screen and the ATEM media pool both on (never blocked).
            if (pool != null)
            {
                session.SetStyle(keptStyle with { Camera = true, Key = true, KeyMethod = CaptionStyle.PoolMethod });
                await h.Settle(500);
                var warning = Find<FrameworkElement>(console, "OverlapWarning");
                Check(warning is { IsVisible: true } && session.AudienceEnabled && session.KeyEnabled,
                    $"the front screen with the ATEM media pool shows the overlap warning and blocks neither (front {session.AudienceEnabled}, pool {session.KeyEnabled})");
                if (Find<FrameworkElement>(console, "ChipsArea") is { } area) h.Picture(area, "a077-overlap");
                session.AudienceEnabled = false;
                await h.Settle(300);
                Check(warning is { IsVisible: false }, "the warning goes as soon as the front screen is off");
                session.SetStyle(keptStyle);
                await h.Settle(300);
            }
            else h.Note("a077 no media pool destination in this app: the overlap warning is not checked here");

            // The caption settings window no longer holds the "ATEM captions" card (the app has an ATEM switch).
            ((IInvokeProvider)new ButtonAutomationPeer(console.SettingsButton)).Invoke();
            for (int i = 0; i < 50 && !console.Settings.IsVisible; i++) await h.Settle(100);
            h.Hold?.Invoke(console.Settings, true);
            await h.Settle(600);
            var oldCard = Named(console.Settings, "KeyScreenCard");
            Check(console.Settings.IsVisible && (atem == null || oldCard is not { IsVisible: true }),
                $"the caption settings window {(atem == null ? "keeps the card (no ATEM switch)" : "has no ATEM card")}: card {(oldCard is { IsVisible: true } ? "shown" : "none")}");
            h.Picture((FrameworkElement)console.Settings.Content, "a077-caption-settings");
            h.Hold?.Invoke(console.Settings, false);
            console.Settings.Close(); // (hidden)
            await h.Settle(500);

            if (atem != null) await AtemChecks(h, Check, console, atem);
        }
        finally
        {
            session.SetStyle(keptStyle);
            if (session.Visible != keptVisible) session.SetVisible(keptVisible);
            await h.Settle(300);
        }
    }

    // The ATEM row: "ATEM 1"~"ATEM 4" and "ATEM settings"; its status a dot on the live tab (the chip's on the caption tab); the
    // "ATEM captions" card in the ATEM settings window.
    private static async Task AtemChecks(Helpers h, Action<bool, string> Check, CaptionConsole console, AtemCameraSwitch atem)
    {
        var row = atem.Row;
        string[] cameras = [.. Enumerable.Range(1, 4).Select(n => (row.FindName("Camera" + n) as Button)?.Content?.ToString() ?? "")];
        var gear = row.FindName("SettingsButton") as Button;
        string gearName = gear == null ? "" : AutomationProperties.GetName(gear);
        Check(cameras.SequenceEqual(Enumerable.Range(1, 4).Select(n => $"ATEM {n}")) && gearName.StartsWith("ATEM", StringComparison.Ordinal),
            $"the row's buttons '{string.Join("|", cameras)}', its gear '{gearName}' (tip '{gear?.ToolTip}')");
        var dot = row.FindName("StatusDot") as FrameworkElement;
        bool onCaptionTab = dot is { IsVisible: false } && row.FindName("StatusText") == null;
        await h.ShowLiveTab(true);
        await h.Settle(600);
        bool onLiveTab = dot is { IsVisible: true } && dot.ToolTip is string tip && tip.Length > 0;
        h.Picture(row, "a077-atem-row-live");
        Check(onCaptionTab && onLiveTab, $"the row's status is a dot on the live tab ({onLiveTab}: '{dot?.ToolTip}'), none on the caption tab ({onCaptionTab})");

        // (the gear's own call; on main it is internal)
        atem.GetType().GetMethod("OpenSettings", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, Type.EmptyTypes)?.Invoke(atem, null);
        for (int i = 0; i < 50 && atem.SettingsWindow is not { IsVisible: true }; i++) await h.Settle(100);
        if (atem.SettingsWindow is { } window)
        {
            h.Hold?.Invoke(window, true);
            await h.Settle(800);
            var card = Named(window, "KeyScreenCard");
            Check(card is { IsVisible: true }, $"the ATEM settings window '{window.Title}' holds the \"ATEM captions\" card");
            h.Picture((FrameworkElement)window.Content, "a077-atem-settings");
            h.Hold?.Invoke(window, false);
            window.Close(); // (closed without OK: saves nothing)
            await h.Settle(500);
        }
        else Check(false, "the ATEM settings window opens");
        await h.ShowLiveTab(false);
        await h.Settle(600);
    }

    private static T? Find<T>(CaptionConsole console, string name) where T : class => console.FindName(name) as T;

    private static string Text(CaptionConsole console, string name) => (console.FindName(name) as TextBlock)?.Text ?? "";

    // An element by name anywhere in the window (templates and content controls included).
    private static FrameworkElement? Named(DependencyObject root, string name)
    {
        var stack = new Stack<DependencyObject>([root]);
        var seen = new HashSet<DependencyObject>();
        while (stack.Count > 0)
        {
            var at = stack.Pop();
            if (!seen.Add(at)) continue;
            if (at is FrameworkElement { Name: var found } element && found == name) return element;
            foreach (var child in LogicalTreeHelper.GetChildren(at).OfType<DependencyObject>()) stack.Push(child);
            if (at is Visual)
                for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) stack.Push(VisualTreeHelper.GetChild(at, i));
        }
        return null;
    }

    // A click as the mouse makes it (the button's automation peer raises Click).
    private static void Invoke(Button button) => ((IInvokeProvider)new ButtonAutomationPeer(button).GetPattern(PatternInterface.Invoke)).Invoke();

    // A key as the keyboard sends it to the element: its preview, then the key itself if not handled.
    private static bool Press(UIElement at, Key key)
    {
        var source = PresentationSource.FromVisual(at);
        var down = new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        at.RaiseEvent(down);
        if (!down.Handled) at.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, source, 0, key) { RoutedEvent = Keyboard.KeyDownEvent });
        return down.Handled;
    }
}
