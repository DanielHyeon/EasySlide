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
// covers the screen. Results are [A124] PASS/FAIL lines.
internal static partial class Program
{
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(System.Drawing.Point point);

    private static void A124(bool pass, string what) => Log("A124", (pass ? "PASS " : "FAIL ") + what);

    private sealed record ScreenLine(long At, Color[] Pixels, string Window);

    // One row of pixels at half the height of the output's screen.
    private static ScreenLine ReadScreenLine(Rectangle screen, Stopwatch watch)
    {
        const int Step = 40;
        var at = watch.ElapsedMilliseconds;
        using var row = new Bitmap(screen.Width, 1);
        using (var graphics = Graphics.FromImage(row)) graphics.CopyFromScreen(screen.Left, screen.Top + screen.Height / 2, 0, 0, row.Size);
        var kind = new StringBuilder(100);
        GetClassName(WindowFromPoint(new System.Drawing.Point(screen.Left + screen.Width / 2, screen.Top + screen.Height / 2)), kind, kind.Capacity);
        return new ScreenLine(at, [.. Enumerable.Range(0, screen.Width / Step).Select(i => row.GetPixel(i * Step + Step / 2, 0))], kind.ToString().Split('[')[0]);
    }

    // The screen from just before the change until ms after it. The change runs on the UI thread, the reading beside it.
    private static async Task<List<ScreenLine>> WatchScreen(Rectangle screen, int ms, Func<Task> change)
    {
        var watch = Stopwatch.StartNew();
        var lines = new List<ScreenLine> { ReadScreenLine(screen, watch) };
        var stop = false;
        var reader = Task.Run(() => { while (!Volatile.Read(ref stop)) lines.Add(ReadScreenLine(screen, watch)); });
        await change();
        await Task.Delay(ms);
        Volatile.Write(ref stop, true);
        await reader;
        Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
        return lines;
    }

    private static async Task A124Phase()
    {
        Ctx("a124 open output");
        var settings = _sp.GetRequiredService<ISettingsService>();
        var red = A124Picture(255, 0);
        var blue = A124Picture(0, 255);
        LiveQueueItem Slide(string id, Media.ImageSource picture) => new(id, id, LiveItemKinds.PowerPoint) { PreviewSource = picture, PreviewFillMode = ImageFillMode.Stretch };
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
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, false);
        await Exec("OpenOutputCommand", null, 2000);
        try
        {
            if (OutputWin() is not OutputWindow output) { A124(false, "no output window"); return; }
            var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(output).Handle).Bounds;
            var monitor = _vm.Session.Current.OutputMonitorName ?? "";
            Task Send(LiveQueueItem item)
            {
                var watch = Stopwatch.StartNew();
                _vm.Session.GoLive(item, monitor);
                Log("A124", $"NOTE GoLive kept the UI thread {watch.ElapsedMilliseconds} ms ({screen.Width}x{screen.Height})");
                return Task.CompletedTask;
            }
            string Line(List<ScreenLine> lines) => string.Join(" ", lines.Select(l => $"{l.At}:{Middle(l).R},{Middle(l).G},{Middle(l).B}"));
            static Color Middle(ScreenLine line) => line.Pixels[line.Pixels.Length / 2];
            static bool Mixed(ScreenLine line) => Middle(line) is { R: > 20 and < 235 } or { B: > 20 and < 235 };
            bool Quiet() => new[] { "FadeLayer", "PreviousLayer" }.All(name => output.Scene.FindName(name) is not System.Windows.Controls.Image { Source: not null });

            Transition("None", 250);
            await Send(Slide("a124-1", red));
            await Idle(800);
            var start = Middle(ReadScreenLine(screen, Stopwatch.StartNew()));
            A124(start is { R: > 235, G: < 20, B: < 20 }, $"the screen {screen} is read: red is {start}");

            foreach (var (what, id, ms) in new[] { ("a slide step, 250 ms", "a124-1", 250), ("an item change, 250 ms", "a124-2", 250), ("a slide step, 1000 ms", "a124-2", 1000) })
            {
                Ctx("a124 Fade: " + what);
                Transition("Fade", ms);
                bool toBlue = Middle(ReadScreenLine(screen, Stopwatch.StartNew())).B < 128;
                var lines = await WatchScreen(screen, ms + 400, () => Send(Slide(id, toBlue ? blue : red)));
                var end = Middle(lines[^1]);
                A124(lines.All(l => l.Pixels.All(p => p.G < 20)), $"no background: {lines.Count} readings, most green {lines.Max(l => l.Pixels.Max(p => p.G))}: {Line(lines)}");
                A124(lines.Count(Mixed) >= 2, $"the two pictures mix in {lines.Count(Mixed)} readings");
                A124((toBlue ? end.B : end.R) > 235 && (toBlue ? end.R : end.B) < 20 && Quiet(), $"afterwards only the new picture {end}, no old frame kept {Quiet()}");
            }

            Ctx("a124 Fade: a step during the fade");
            var twice = await WatchScreen(screen, 1400, async () =>
            {
                await Send(Slide("a124-2", red));
                await Task.Delay(400);
                await Send(Slide("a124-2", blue));
                await Task.Delay(300);
                await Send(Slide("a124-2", red));
            });
            A124(twice.All(l => l.Pixels.All(p => p.G < 20)) && Middle(twice[^1]).R > 235 && Quiet(), $"no background, the last picture stays, no old frame kept {Quiet()}: {Line(twice)}");

            Ctx("a124 None");
            Transition("None", 1000);
            var cut = await WatchScreen(screen, 600, () => Send(Slide("a124-2", blue)));
            A124(!cut.Any(Mixed) && cut.All(l => l.Pixels.All(p => p.G < 20)) && Middle(cut[^1]).B > 235, $"the picture changes at once, nothing between: {Line(cut)}");

            Ctx("a124 Fade: hidden during the fade");
            Transition("Fade", 1000);
            await Send(Slide("a124-2", red));
            await Task.Delay(300);
            await Exec("ToggleOutputBlackCommand", null, 300);
            var black = Middle(ReadScreenLine(screen, Stopwatch.StartNew()));
            A124(black is { R: < 20, G: < 20, B: < 20 } && Quiet(), $"black during a fade: {black}, no old frame kept {Quiet()}");
            await Exec("ToggleOutputBlackCommand", null, 1500);
        }
        finally
        {
            await Exec("StopLiveCommand", null, 1500);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 2000);
        }
    }

    // A full picture of one colour at the size of a slide on a full HD screen.
    private static Media.ImageSource A124Picture(byte r, byte b)
    {
        const int Width = 1920, Height = 1080;
        var bytes = new byte[Width * Height * 4];
        for (var i = 0; i < bytes.Length; i += 4) (bytes[i], bytes[i + 2], bytes[i + 3]) = (b, r, 255);
        var picture = Media.Imaging.BitmapSource.Create(Width, Height, 96, 96, Media.PixelFormats.Bgra32, null, bytes, Width * 4);
        picture.Freeze();
        return picture;
    }

    private static async Task A124PowerPointPhase()
    {
        Ctx("a124ppt open output");
        var decks = _vm.Queue.Where(q => q.Kind.Contains("Power", StringComparison.OrdinalIgnoreCase) && q.ContentPath is { Length: > 0 }).Take(2).ToArray();
        if (decks.Length < 2) { A124(false, "the copy's list has no two decks"); return; }
        var settings = _sp.GetRequiredService<ISettingsService>();
        settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "Fade");
        settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, "Fade");
        _vm.LoadQueue(decks);
        await Settle(800);
        await Exec("OpenOutputCommand", null, 2000);
        try
        {
            if (OutputWin() is not OutputWindow output) { A124(false, "no output window"); return; }
            var screen = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(output).Handle).Bounds;
            // A reading is "outside" where a pixel is darker or brighter than in both the picture before and the one after.
            async Task Look(string what, string command, int ms, object? parameter = null)
            {
                Ctx("a124ppt " + what);
                var lines = await WatchScreen(screen, ms, async () => await Exec(command, parameter, 100));
                var (first, last) = (lines[0].Pixels, lines[^1].Pixels);
                static bool Out(byte v, byte a, byte b) => v < Math.Min(a, b) - 24 || v > Math.Max(a, b) + 24;
                double Outside(ScreenLine l) => l.Pixels.Where((p, i) => Out(p.R, first[i].R, last[i].R) || Out(p.G, first[i].G, last[i].G) || Out(p.B, first[i].B, last[i].B)).Count() / (double)first.Length;
                var windows = new List<string>();
                foreach (var line in lines) if (windows.Count == 0 || !windows[^1].EndsWith(line.Window, StringComparison.Ordinal)) windows.Add($"{line.At}:{line.Window}");
                Log("A124", $"NOTE {what}: windows on the screen {string.Join(" ", windows)}; {lines.Count} readings, outside both pictures: " +
                    string.Join(" ", lines.Where(l => Outside(l) > 0.02).Select(l => $"{l.At}:{Outside(l):P0}").DefaultIfEmpty("none")));
            }
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(3500);
            await Look("the first deck starts", "GoLiveCommand", 9000);
            for (var i = 0; i < 3; i++) await Look($"next slide {i + 1}", "NextOutputSlideCommand", 2500);
            await Look("a slide picked", "GoToOutputSlideCommand", 2500, 1);
            await Look("the next deck", "NextOutputItemCommand", 9000);
            await Look("next slide in it", "NextOutputSlideCommand", 2500);
        }
        finally
        {
            await Exec("StopLiveCommand", null, 3000);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 2000);
        }
    }
}
