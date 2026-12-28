using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Axicultus.Wpf;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

// a121: the item settings panel narrower than its default width: what each page still shows whole at a width, and the edge dragged
// with the REAL pointer (a118 sends the thumb's events).
internal static partial class Program
{
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out System.Drawing.Point at);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint what, int x, int y, uint data, UIntPtr extra);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);

    // A press on the edge, moves of so many DIP, a release. Only when this window is the one under the pointer, and at the drag's
    // end too; the pointer goes back to where it was, unless it was moved from outside (that ends the drag). Widths: the panel's
    // after each move and at the end; none when the edge did not take the press.
    private static async Task<(DragEnd End, string Why)> PointerDrag(FrameworkElement grip, List<double> widths, params double[] steps)
    {
        widths.Clear();
        if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0) return (DragEnd.Moved, "a mouse button is held");
        var from = grip.PointToScreen(new Point(grip.ActualWidth / 2, grip.ActualHeight / 3));
        double scale = VisualTreeHelper.GetDpi(grip).DpiScaleX, x = from.X;
        nint app = new WindowInteropHelper(_main).Handle;
        var at = new System.Drawing.Point((int)from.X, (int)from.Y);
        if (await RealDrag.StillOver(app, at, at with { X = (int)(x + steps.Sum() * scale) }) is { } over) return (DragEnd.Covered, over);
        GetCursorPos(out var home);
        string? moved = null;
        try
        {
            SetCursorPos(at.X, at.Y);
            await Settle(100);
            if ((moved = RealDrag.MovedFrom(at)) != null) return (DragEnd.Moved, moved);
            if (RealDrag.Over(app, at) is { } late) return (DragEnd.Covered, late);
            mouse_event(2, 0, 0, 0, UIntPtr.Zero); // (left down)
            try
            {
                await Settle(100);
                if ((moved = RealDrag.MovedFrom(at)) != null) return (DragEnd.Moved, moved);
                if (!grip.IsMouseCaptured) return (DragEnd.NotTaken, "NOT DRAGGED: the edge did not take the press");
                foreach (double step in steps)
                {
                    at.X = (int)Math.Round(x += step * scale);
                    SetCursorPos(at.X, at.Y);
                    await Settle(60);
                    if ((moved = RealDrag.MovedFrom(at)) != null) return (DragEnd.Moved, moved);
                    widths.Add(At("ItemSettingsBody").Width);
                }
            }
            finally
            {
                mouse_event(4, 0, 0, 0, UIntPtr.Zero); // (left up)
                await Settle(500);
            }
            widths.Add(At("ItemSettingsBody").Width);
            return (DragEnd.Ran, "");
        }
        finally
        {
            if (moved == null) SetCursorPos(home.X, home.Y); // (else the user has it)
        }
    }

    // The panel's controls that are not whole: past the right edge of what shows them, or cut by their own row.
    private static string CutInPanel()
    {
        var host = Part<FrameworkElement>("ItemSettingsPanelHost");
        var cut = new List<string>();
        foreach (var part in VisualDescendants(host).OfType<FrameworkElement>())
        {
            if (!part.IsVisible || part.ActualWidth < 1 || part is not (ButtonBase or TextBox or ComboBox or Slider) || part.TemplatedParent != null) continue;
            double right = At("ItemSettingsBody").Right;
            for (DependencyObject? up = part; up != null && up != host; up = VisualTreeHelper.GetParent(up))
                if (up is ScrollContentPresenter view) right = Math.Min(right, At(view).Right);
            var own = LayoutInformation.GetLayoutClip(part)?.Bounds.Width;
            if (At(part).Right > right + .5 || own < part.ActualWidth - .5)
                cut.Add($"{(part.Name.Length > 0 ? part.Name : part.GetType().Name + " " + (part as ContentControl)?.Content)} by {Math.Round(Math.Max(At(part).Right - right, part.ActualWidth - (own ?? part.ActualWidth)), 1)}");
        }
        return string.Join(", ", cut);
    }

    private static async Task A121Phase()
    {
        Ctx("a121 the panel narrower than its default");
        if (_main.CaptionTab != null) _main.ShowCaptionTab(false);
        var settings = _sp.GetRequiredService<ISettingsService>();
        var grip = Part<Thumb>("itemSettingsGrip");
        var body = Part<FrameworkElement>("ItemSettingsBody");
        var song = _vm.Queue.First(i => i.Kind == LiveItemKinds.Song);
        LiveQueueItem[] items = [song, new LiveQueueItem("media:a121", "a121 동영상", LiveItemKinds.Media)];
        int Saved() => settings.Get(AxicultusSettingKeys.MainItemSettingsPanelWidth);
        const double least = MainWindow.ItemSettingsWidth.Least;
        void Check(bool pass, string what) => Log("A121", (pass ? "PASS " : "FAIL ") + what);
        string Now() => $"panel {body.ActualWidth:0.#}, saved {Saved()}, window {_main.ActualWidth:0} (least {_main.MinWidth:0}), worship order {At("ClassicSourcePane").Width}, live {At("OutputColumnHost").Width}";
        Check(_panelWidth == 0 || Math.Abs(body.ActualWidth - _panelWidth) < 1, $"started with {_panelWidth} saved: " + Now());

        // Whole at the least width, each page, a song and a video, also in the larger interface sizes.
        _main.WindowState = WindowState.Normal;
        _main.Width = 1400;
        _vm.IsItemSettingsPanelShown = true;
        _vm.LoadQueue(items);
        _vm.ItemSettingsPanelWidth = (int)least;
        await Settle(800);
        var theme = _sp.GetRequiredService<Axicultus.Wpf.Theme.IThemeService>();
        var size = theme.CurrentSize;
        foreach (var at in new[] { size, Axicultus.Wpf.Theme.InterfaceSize.Large, Axicultus.Wpf.Theme.InterfaceSize.Senior })
        {
            theme.ApplyInterfaceSize(at);
            foreach (var item in items)
                foreach (var page in Enum.GetValues<PreviewPanelMode>())
                {
                    _vm.SelectedItem = item;
                    _vm.PreviewPanelMode = page;
                    await Settle(400);
                    string cut = CutInPanel();
                    Check(cut == "", $"at {least}, size {at}, {item.Kind} {page}: cut [{cut}]; tabs to {At("ItemSettingsTabs").Right}, sends from {At("itemSettingsSends").Left}");
                    SaveWindowPicture(_main, $"a121-{at}-{item.Kind}-{page}.png");
                    if (page != PreviewPanelMode.Format) continue;
                    Part<ScrollViewer>("ClassicPreviewInfo").ScrollToEnd();
                    await Settle(200);
                    SaveWindowPicture(_main, $"a121-{at}-{item.Kind}-{page}-end.png");
                }
        }
        theme.ApplyInterfaceSize(size);
        _vm.PreviewPanelMode = PreviewPanelMode.Text;

        // The real pointer: wider, back past the default to the least, and wider again.
        // A step that another window or the user's own mouse keeps from running is a NOTE, no PASS and no FAIL (RealDrag).
        async Task Set(double width)
        {
            _vm.ItemSettingsPanelWidth = (int)width;
            await Settle(800);
        }
        bool topmost = _main.Topmost;
        _main.Topmost = true; // (nothing over the edge)
        try
        {
            foreach (var (start, by, expected) in new[] { (0d, 160d, 500d), (500d, -300d, least), (least, 40d, least + 40), (least + 40, -200d, least) })
            {
                var widths = new List<double>();
                string why = "", what = $"the real pointer {by} DIP";
                if (!await RealDrag.Step(what, () => Set(start), async () =>
                {
                    var went = await PointerDrag(grip, widths, [.. Enumerable.Repeat(by / 10, 10)]);
                    why = went.Why;
                    return went;
                }, () => Set(expected), line => Log("A121", line))) continue;
                Check(widths.Count > 0 && Math.Abs(widths[^1] - expected) < 2 && Math.Abs(Saved() - expected) < 2,
                    $"{what}: expected {expected}, {Now()}; {string.Join(" ", widths)}{why}");
            }
        }
        finally
        {
            _main.Topmost = !topmost; // (the harness may have put it on top past WPF)
            _main.Topmost = topmost;
            RealDrag.Summary(line => Log("A121", line));
        }

        // Unfolded in a small window: it grows for the default width, as before; the panel keeps its own.
        _vm.IsItemSettingsPanelShown = false;
        await Settle(600);
        _main.Width = 800;
        await Settle(800);
        double order = At("ClassicSourcePane").Width;
        _vm.IsItemSettingsPanelShown = true;
        await Settle(1000);
        Check(Math.Abs(body.ActualWidth - least) < 1 && At("OutputColumnHost").Width >= 339 && Math.Abs(At("ClassicSourcePane").Width - order) < 1, $"unfolded at 800 DIP (worship order {order}): " + Now());

        // Random steps: no size that moves another without end.
        var random = new Random(121);
        int sizes = 0, most = 0;
        SizeChangedEventHandler count = (_, _) => sizes++;
        foreach (string name in new[] { "ItemSettingsPanel", "ClassicRightConsole", "ClassicFrmMainConsole" }) Part<FrameworkElement>(name).SizeChanged += count;
        string wrong = "";
        for (int i = 0; i < 200; i++)
        {
            string step;
            sizes = 0;
            switch (random.Next(3))
            {
                case 0: double to = random.Next(780, 2000); _main.Width = to; step = $"window {to}"; break;
                case 1: int wide = random.Next(200, 900); _vm.ItemSettingsPanelWidth = wide; step = $"panel {wide}"; break;
                default: _vm.IsItemSettingsPanelShown = !_vm.IsItemSettingsPanelShown; step = "fold"; break;
            }
            await Settle(80);
            most = Math.Max(most, sizes);
            bool shown = _vm.IsItemSettingsPanelShown;
            if (sizes > 12 || At("OutputColumnHost").Width < 339 || (shown && (body.ActualWidth < least - .5 || body.ActualWidth > Math.Max(340, Saved()) + .5)))
                wrong += $" #{i} {step}: {sizes} sizes, {Now()};";
        }
        foreach (string name in new[] { "ItemSettingsPanel", "ClassicRightConsole", "ClassicFrmMainConsole" }) Part<FrameworkElement>(name).SizeChanged -= count;
        Check(wrong == "", $"200 random steps, at most {most} size changes a step;{wrong}");

        // Left narrow; then the double click.
        _vm.IsItemSettingsPanelShown = true;
        _main.Width = 1400;
        _vm.ItemSettingsPanelWidth = (int)least;
        await Settle(800);
        grip.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Control.PreviewMouseDoubleClickEvent });
        await Settle(400);
        Check(Math.Abs(body.ActualWidth - 340) < 1 && Saved() == 0, "a double click, the default: " + Now());
    }
}
