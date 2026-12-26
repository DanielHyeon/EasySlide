using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using Axicultus.Wpf;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;
using Media = System.Windows.Media;

namespace Harness;

// a124: what the audience's screen shows while the output changes. The pixels of the screen itself are read, not the window's
// own picture. "a124" sends two full red and blue pictures over a green background (no PowerPoint): a Fade never shows green,
// "None" shows nothing between the two. "a124ppt" steps and changes real decks of the copy's list, and tells which window
// covers the screen. Each runs with the display panel (the default) and without it, and puts back every setting it changes.
// Results are [A124] PASS/FAIL lines.
internal static partial class Program
{
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(System.Drawing.Point point);

    private static void A124(bool pass, string what) => Log("A124", (pass ? "PASS " : "FAIL ") + what);

    private sealed record ScreenLine(long At, Color[] Pixels, string Window, nint Handle);

    // One row of pixels at half the height of the output's screen; or, for a real slide, a column at a third of its width,
    // which crosses every line of a song (the row can lie between two lines, where all slides look the same).
    private static ScreenLine ReadScreenLine(Rectangle screen, Stopwatch watch, bool column = false)
    {
        int step = column ? 4 : 40;
        var at = watch.ElapsedMilliseconds;
        using var line = column ? new Bitmap(1, screen.Height) : new Bitmap(screen.Width, 1);
        using (var graphics = Graphics.FromImage(line)) graphics.CopyFromScreen(screen.Left + (column ? screen.Width / 3 : 0), screen.Top + (column ? 0 : screen.Height / 2), 0, 0, line.Size);
        var kind = new StringBuilder(100);
        var front = WindowFromPoint(new System.Drawing.Point(screen.Left + screen.Width / 2, screen.Top + screen.Height / 2));
        GetClassName(front, kind, kind.Capacity);
        return new ScreenLine(at, [.. Enumerable.Range(0, Math.Max(line.Width, line.Height) / step).Select(i => i * step + step / 2).Select(i => column ? line.GetPixel(0, i) : line.GetPixel(i, 0))], kind.ToString().Split('[')[0], front);
    }

    // The screen from just before the change until ms after it. The change runs on the UI thread, the reading beside it.
    private static async Task<List<ScreenLine>> WatchScreen(Rectangle screen, int ms, Func<Task> change, bool column = false)
    {
        var watch = Stopwatch.StartNew();
        var lines = new List<ScreenLine> { ReadScreenLine(screen, watch, column) };
        var stop = false;
        var reader = Task.Run(() => { while (!Volatile.Read(ref stop)) lines.Add(ReadScreenLine(screen, watch, column)); });
        await change();
        await Task.Delay(ms);
        Volatile.Write(ref stop, true);
        await reader;
        Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
        return lines;
    }

    // The settings of one run; Dispose puts the stored values back.
    private sealed class A124Settings : IDisposable
    {
        private readonly ISettingsService _settings = _sp.GetRequiredService<ISettingsService>();
        private readonly Stack<Action> _back = new();

        public void Set<T>(SettingKey<T> key, T value)
        {
            var stored = _settings.Get(key);
            _back.Push(() => _settings.Set(key, stored));
            _settings.Set(key, value);
        }

        public void Dispose() { while (_back.TryPop(out var back)) back(); }
    }

    private static async Task A124Phase()
    {
        foreach (var panel in new[] { true, false }) await A124Colours(panel);
    }

    private static async Task A124PowerPointPhase()
    {
        foreach (var panel in new[] { true, false }) await A124Decks(panel);
    }

    private static async Task A124Colours(bool panel)
    {
        var with = panel ? "a124 (panel) " : "a124 (no panel) ";
        Ctx(with + "open output");
        using var settings = new A124Settings();
        var red = A124Picture(255, 0);
        var blue = A124Picture(0, 255);
        var number = 0; // (a step is another slide number: the same one is the slide sent again)
        LiveQueueItem Slide(string id, Media.ImageSource picture) => new(id, id, LiveItemKinds.PowerPoint) { PreviewSource = picture, PreviewFillMode = ImageFillMode.Stretch, SlideNumber = ++number };
        settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, 250);
        void Transition(string name, int ms)
        {
            settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, name);
            settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, name);
            settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, ms);
        }
        settings.Set(AxicultusSettingKeys.LyricsMonitorUseFadeTransition, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, "");
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, unchecked((int)0xFF00FF00));
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, panel);
        var queue = _vm.Queue.ToList();
        _vm.LoadQueue([new LiveQueueItem("a124-0", "a124", LiveItemKinds.Notice) { Lyrics = "a124" }]);
        _vm.SelectedItem = _vm.Queue[0];
        await Settle(800);
        await Exec("OpenOutputCommand", null, 2000);
        await Exec("GoLiveCommand", null, 2000); // (the app's own way, which gives the output window its place on the screen)
        try
        {
            if (OutputWin() is not OutputWindow output) { A124(false, "no output window"); return; }
            GetWindowRect(new WindowInteropHelper(output).Handle, out Rect32 place);
            var screen = Rectangle.FromLTRB(place.Left, place.Top, place.Right, place.Bottom);
            var monitor = _vm.Session.Current.OutputMonitorName ?? "";
            Task Send(LiveQueueItem item)
            {
                var watch = Stopwatch.StartNew();
                _vm.Session.GoLive(item, monitor);
                Log("A124", $"NOTE GoLive kept the UI thread {watch.ElapsedMilliseconds} ms ({screen.Width}x{screen.Height}), old frame {(output.Scene.FindName("FadeLayer") as System.Windows.Controls.Decorator)?.Child?.GetType().Name ?? "none"}");
                return Task.CompletedTask;
            }
            string Line(List<ScreenLine> lines) => string.Join(" ", lines.Select(l => $"{l.At}:{Middle(l).R},{Middle(l).G},{Middle(l).B}"));
            static Color Middle(ScreenLine line) => line.Pixels[line.Pixels.Length / 2];
            static bool Mixed(ScreenLine line) => Middle(line) is { R: > 20 and < 235 } or { B: > 20 and < 235 };
            bool Quiet() => output.Scene.FindName("FadeLayer") is not System.Windows.Controls.Decorator { Child: not null } && output.Scene.PreviousLayer.Source == null;

            Transition("None", 250);
            await Send(Slide("a124-1", red));
            await Idle(800);
            var start = Middle(ReadScreenLine(screen, Stopwatch.StartNew()));
            A124(start is { R: > 235, G: < 20, B: < 20 }, $"the screen {screen} is read: red is {start}");
            var still = ReadScreenLine(screen, Stopwatch.StartNew()).Pixels;
            int[] covered = [.. Enumerable.Range(0, still.Length).Where(i => still[i] is { R: > 235, G: < 20 })];
            // (with the panel, the item's title lies on the slide and the line may cross it)
            A124(panel ? covered.Length > still.Length * 0.8 : covered.Length == still.Length, $"the still slide covers {covered.Length} of {still.Length} points of the output window");
            var view = (OutputWindowViewModel)output.DataContext;
            Log("A124", $"NOTE scene {output.Scene.ActualWidth:0}x{output.Scene.ActualHeight:0} DIP at {Media.VisualTreeHelper.GetDpi(output).DpiScaleX:0.##}, content area {output.Scene.ContentArea.ActualWidth:0}x{output.Scene.ContentArea.ActualHeight:0}, slide {view.ContentWidth:0}x{view.ContentHeight:0}");
            ScreenPictures(panel ? "a124-still-panel" : "a124-still");
            int Green(IEnumerable<ScreenLine> lines) => lines.Max(l => covered.Max(i => l.Pixels[i].G));

            foreach (var (what, id, ms) in new[] { ("a slide step, 250 ms", "a124-1", 250), ("an item change, 250 ms", "a124-2", 250), ("a slide step, 1000 ms", "a124-2", 1000) })
            {
                Ctx(with + "Fade: " + what);
                Transition("Fade", ms);
                bool toBlue = Middle(ReadScreenLine(screen, Stopwatch.StartNew())).B < 128;
                var lines = await WatchScreen(screen, ms + 400, () => Send(Slide(id, toBlue ? blue : red)));
                var end = Middle(lines[^1]);
                A124(Green(lines) < 20, $"no background: {lines.Count} readings, most green {Green(lines)}: {Line(lines)}");
                A124(lines.Count(Mixed) >= 2, $"the two pictures mix in {lines.Count(Mixed)} readings");
                A124((toBlue ? end.B : end.R) > 235 && (toBlue ? end.R : end.B) < 20 && Quiet(), $"afterwards only the new picture {end}, no old frame kept {Quiet()}");
            }

            Ctx(with + "Fade: a step during the fade");
            var twice = await WatchScreen(screen, 1400, async () =>
            {
                await Send(Slide("a124-2", red));
                await Task.Delay(400);
                await Send(Slide("a124-2", blue));
                A124(Quiet(), "a step during a fade ends it and cuts");
                await Task.Delay(300);
                await Send(Slide("a124-2", red));
            });
            // A busy PC may draw the end of a fade late: read until the screen is still, and say how late it was.
            var late = Stopwatch.StartNew();
            while (late.ElapsedMilliseconds < 5000 && Middle(twice[^1]).R <= 235) twice.Add(ReadScreenLine(screen, late));
            Log("A124", $"NOTE the last picture stood alone {late.ElapsedMilliseconds} ms after the 1400 ms given to the last fade");
            A124(Green(twice) < 20 && Middle(twice[^1]).R > 235 && Quiet(), $"no background, the last picture stays, no old frame kept {Quiet()}: {Line(twice)}");

            Ctx(with + "Fade: a held key");
            Transition("Fade", 250);
            const int Steps = 91; // (a step every 33 ms for 3 s; each slide a little brighter than the one before it, the last one blue)
            var shades = Enumerable.Range(0, Steps).Select(i => i == Steps - 1 ? blue : A124Picture((byte)(40 + 2 * i), 0, 64, 36)).ToArray();
            var sent = new List<long>();
            var longest = 0L;
            var held = await WatchScreen(screen, 800, async () =>
            {
                var watch = Stopwatch.StartNew();
                while (sent.Count < Steps && watch.ElapsedMilliseconds < 3030)
                {
                    if (watch.ElapsedMilliseconds < sent.Count * 33) { await Task.Delay(1); continue; }
                    var one = Stopwatch.StartNew();
                    sent.Add(watch.ElapsedMilliseconds);
                    _vm.Session.GoLive(Slide("a124-2", shades[sent.Count - 1]), monitor);
                    longest = Math.Max(longest, one.ElapsedMilliseconds);
                }
            });
            // How many slides the screen is behind the operator, from the fifth step (the first fade is over) to the last.
            var behind = held.Where(l => sent.Count > 5 && l.At > sent[4] && l.At < sent[^1]).Select(l => sent.Count(at => at <= l.At) - 1 - (Middle(l).R - 40) / 2.0).Order().ToArray();
            Log("A124", $"NOTE held key: the longest step kept the UI thread {longest} ms; {behind.Length} readings of the screen, behind by {behind[behind.Length / 2]:0.#} slides (median), {behind[^1]:0.#} at most");
            A124(sent.Count == Steps, $"{sent.Count} of {Steps} steps handled in 3 s");
            A124(behind[behind.Length / 2] <= 3, "the screen follows a held key");
            A124(Green(held) < 20 && Middle(held[^1]).B > 235 && Quiet(), $"no background, the last picture stays, no old frame kept {Quiet()}");
            await Send(Slide("a124-2", red));
            await Idle(600);

            Ctx(with + "None");
            Transition("None", 1000);
            var cut = await WatchScreen(screen, 600, () => Send(Slide("a124-2", blue)));
            A124(!cut.Any(Mixed) && Green(cut) < 20 && Middle(cut[^1]).B > 235, $"the picture changes at once, nothing between: {Line(cut)}");

            Ctx(with + "Fade: hidden during the fade");
            Transition("Fade", 1000);
            await Send(Slide("a124-2", red));
            await Task.Delay(300);
            var hide = Stopwatch.StartNew();
            _vm.ToggleOutputBlackCommand.Execute(null);
            Log("A124", $"NOTE Black during a fade kept the UI thread {hide.ElapsedMilliseconds} ms");
            await Idle(300);
            var black = Middle(ReadScreenLine(screen, Stopwatch.StartNew()));
            A124(black is { R: < 20, G: < 20, B: < 20 } && Quiet(), $"black during a fade: {black}, no old frame kept {Quiet()}");
            await Exec("ToggleOutputBlackCommand", null, 1500);
        }
        finally
        {
            await Exec("StopLiveCommand", null, 1500);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 2000);
            _vm.LoadQueue(queue);
        }
    }

    // A full picture of one colour at the size of a slide on a full HD screen.
    private static Media.ImageSource A124Picture(byte r, byte b, int width = 1920, int height = 1080)
    {
        var bytes = new byte[width * height * 4];
        for (var i = 0; i < bytes.Length; i += 4) (bytes[i], bytes[i + 2], bytes[i + 3]) = (b, r, 255);
        var picture = Media.Imaging.BitmapSource.Create(width, height, 96, 96, Media.PixelFormats.Bgra32, null, bytes, width * 4);
        picture.Freeze();
        return picture;
    }

    private static string WindowsOver(Rectangle screen)
    {
        var found = new List<string>();
        EnumWindows((handle, _) =>
        {
            if (IsWindowVisible(handle) && GetWindowRect(handle, out Rect32 r) && r.Left < screen.Right && r.Right > screen.Left && r.Top < screen.Bottom && r.Bottom > screen.Top)
            {
                var kind = new StringBuilder(100);
                GetClassName(handle, kind, kind.Capacity);
                found.Add($"{kind.ToString().Split('[')[0]} {r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}");
            }
            return found.Count < 6;
        }, IntPtr.Zero);
        return string.Join(" | ", found);
    }

    private static async Task A124Decks(bool panel)
    {
        var with = panel ? "a124ppt (panel) " : "a124ppt (no panel) ";
        Ctx(with + "open output");
        var queue = _vm.Queue.ToList();
        var decks = queue.Where(q => q.Kind.Contains("Power", StringComparison.OrdinalIgnoreCase) && q.ContentPath is { Length: > 0 }).Take(2).ToArray();
        if (decks.Length < 2) { A124(false, "the copy's list has no two decks"); return; }
        using var settings = new A124Settings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, panel);
        settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "Fade");
        settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, "Fade");
        var show = _sp.GetRequiredService<IPowerPointSlideShowControl>();
        _vm.LoadQueue(decks);
        await Settle(800);
        await Exec("OpenOutputCommand", null, 2000);
        try
        {
            if (OutputWin() is not OutputWindow output) { A124(false, "no output window"); return; }
            var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(output).Handle).Bounds;
            int seen = 0;
            // A reading is "outside" where a pixel is darker or brighter than in both the picture before and the one after.
            // own: from one show to the next the output window is seen for a moment (a133: no old slide and no bare background there).
            // It draws the same slides itself, less sharp than PowerPoint and above the panel, so its two pictures are read as
            // references too. A reading counts by them only while the output window is the first window on the screen, or was at the
            // reading before: the window is asked after the pixels are copied, and the desktop is drawn a frame later.
            async Task Look(string what, string command, int ms, object? parameter = null, bool own = false)
            {
                Ctx(with + what);
                async Task<Color[]> Own() => await A133Own(() => ReadScreenLine(screen, Stopwatch.StartNew(), column: true).Pixels);
                var ownFirst = own ? await Own() : [];
                nint outputWindow = A133Output();
                var taken = new List<string>();
                void Take(object? sender, EventArgs e) => taken.Add((output.Scene.FindName("FadeLayer") as System.Windows.Controls.Decorator)?.Child?.GetType().Name ?? "none");
                var view = (OutputWindowViewModel)output.DataContext;
                view.SceneChanged += Take;
                var lines = await WatchScreen(screen, ms, async () => await Exec(command, parameter, 100), column: true);
                view.SceneChanged -= Take;
                var (first, last) = (lines[0].Pixels, lines[^1].Pixels);
                var ownLast = own ? await Own() : [];
                static bool Out(byte v, byte a, byte b) => v < Math.Min(a, b) - 24 || v > Math.Max(a, b) + 24;
                static double Beside(ScreenLine l, Color[] first, Color[] last) => l.Pixels.Where((p, i) => Out(p.R, first[i].R, last[i].R) || Out(p.G, first[i].G, last[i].G) || Out(p.B, first[i].B, last[i].B)).Count() / (double)first.Length;
                double Outside(ScreenLine l) => own && (l.Handle == outputWindow || lines[Math.Max(0, lines.IndexOf(l) - 1)].Handle == outputWindow) ? Math.Min(Beside(l, first, last), Beside(l, ownFirst, ownLast)) : Beside(l, first, last);
                var windows = new List<string>();
                string frames = string.Join(" ", taken.Distinct());
                foreach (var line in lines) if (windows.Count == 0 || !windows[^1].EndsWith(line.Window, StringComparison.Ordinal)) windows.Add($"{line.At}:{line.Window}");
                double changed = first.Where((p, i) => Math.Abs(p.R - last[i].R) + Math.Abs(p.G - last[i].G) + Math.Abs(p.B - last[i].B) > 48).Count() / (double)first.Length;
                Log("A124", $"NOTE {what}: slide {_vm.OutputPowerPoint.SlideNumber}/{_vm.OutputPowerPoint.SlideCount}, native show {show.HasOutputShow}, status \"{_vm.StatusText}\", {changed:P0} of the line changed; old frames: {frames}; windows over the output's screen, top first: {WindowsOver(screen)}");
                Log("A124", $"NOTE {what}: windows on the screen {string.Join(" ", windows)}; {lines.Count} readings, outside both pictures: " +
                    string.Join(" ", lines.Where(l => Outside(l) > 0.02).Select(l => $"{l.At}:{Outside(l):P0}").DefaultIfEmpty("none")));
                // (the start fades from the screen before the show; every later change goes from one slide to another)
                if (changed > 0.01) seen++;
                if (own) Log("A124", $"NOTE {what}: {lines.Count(l => Beside(l, first, last) > 0.02)} readings are outside the shows' two pictures; {lines.Count(l => Outside(l) > 0.02)} of them outside the output window's own two as well");
                if (command != "GoLiveCommand") A124(lines.All(l => Outside(l) <= 0.02), $"{what}: the screen shows the slide before, the one after, or their mix");
            }
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(3500);
            await Look("the first deck starts", "GoLiveCommand", 9000);
            for (var i = 0; i < 3; i++) await Look($"next slide {i + 1}", "NextOutputSlideCommand", 2500);
            await Look("a slide picked", "GoToOutputSlideCommand", 2500, 1);
            await Look("the next deck", "NextOutputItemCommand", 9000, own: true);
            await Look("next slide in it", "NextOutputSlideCommand", 2500);
            A124(seen >= 5, $"{seen} of 7 changes are seen in the pixels that are read");
        }
        finally
        {
            await Exec("StopLiveCommand", null, 3000);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 2000);
            _vm.LoadQueue(queue);
        }
    }
}
