using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Axicultus.Wpf;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Shell;

namespace Harness;

// a134 (alone): how long the first Go Live of a process takes, and the next ones (as the WinForms harness's phase of this name).
// A134_CASE: decks=<n> PowerPoint rows in the order (copies of the files in A134_DECKS), row=song|bible|deck|text|media, early=1 the
// command given when the window has just been shown, times=<n>. Nothing is judged: [A134] NOTE lines.
internal static partial class Program
{
    private static readonly Dictionary<string, string> A134Case = (Environment.GetEnvironmentVariable("A134_CASE") ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1]);
    private static int A134Number(string key, int other) => A134Case.TryGetValue(key, out var v) ? int.Parse(v) : other;
    private static void A134(string text) => Log("A134", "NOTE " + text);
    private static double SinceStart() => (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
    private static int A134Row() => Array.IndexOf(["song", "bible", "text", "media", "deck"], A134Case.GetValueOrDefault("row", "song"));

    private static List<LiveQueueItem> A134Rows()
    {
        string folder = Directory.CreateDirectory(Path.Combine(_work, "a134")).FullName, text = Path.Combine(folder, "a134 text.txt");
        File.WriteAllText(text, "a134 words\r\na134 words");
        var (clip, _) = A130Media(folder);
        var rows = new List<LiveQueueItem>
        {
            new("a134-song", "a134 song", LiveItemKinds.Song) { Lyrics = "[1]\na134 words\na134 words\n[2]\na134 more words" },
            new("a134-bible", "a134 Bible 1:1", LiveItemKinds.Bible) { Lyrics = "1 a134 words" },
            new("esw:T:" + text, "a134 text.txt", LiveItemKinds.Notice) { Lyrics = "a134 words", ContentPath = text },
            new("a134-clip", "a134 clip.avi", LiveItemKinds.Media) { ContentPath = clip },
        };
        foreach (var (deck, n) in Directory.GetFiles(Environment.GetEnvironmentVariable("A134_DECKS")!, "*.pptx").Order().Take(A134Number("decks", 0)).Select((d, n) => (d, n + 1)))
        {
            string copy = Path.Combine(folder, $"a134 deck {n:00}.pptx");
            File.Copy(deck, copy, true);
            File.SetAttributes(copy, FileAttributes.Normal);
            rows.Add(new LiveQueueItem("a134-deck" + n, Path.GetFileName(copy), LiveItemKinds.PowerPoint) { ContentPath = copy });
        }
        return rows;
    }

    private static int[] A134Read(Bitmap shot, Rectangle area)
    {
        using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);
        var data = shot.LockBits(new Rectangle(System.Drawing.Point.Empty, shot.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            var row = new int[shot.Width];
            var points = new List<int>();
            for (int y = 8; y < shot.Height; y += 16)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int x = 8; x < shot.Width; x += 16) points.Add(row[x] & 0xFFFFFF);
            }
            return [.. points];
        }
        finally { shot.UnlockBits(data); }
    }

    private static double A134Alike(int[] a, int[] b)
    {
        static bool Near(int p, int q) => Math.Abs((p >> 16) - (q >> 16)) <= 24 && Math.Abs((p >> 8 & 255) - (q >> 8 & 255)) <= 24 && Math.Abs((p & 255) - (q & 255)) <= 24;
        return a.Where((p, i) => Near(p, b[i])).Count() / (double)a.Length;
    }

    // The visible top-level windows on the screen: this process's, and PowerPoint's show ("screenClass").
    private static (List<IntPtr> Own, bool SlideShow) A134Windows(Rectangle screen)
    {
        var own = new List<IntPtr>();
        bool show = false;
        EnumWindows((window, _) =>
        {
            if (!IsWindowVisible(window)) return true;
            GetWindowThreadProcessId(window, out uint process);
            if (process == Environment.ProcessId)
            {
                if (GetWindowRect(window, out Rect32 r) && r.Right - r.Left > 400 && r.Bottom - r.Top > 200 && screen.IntersectsWith(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom))) own.Add(window);
                return true;
            }
            var kind = new System.Text.StringBuilder(100);
            GetClassName(window, kind, kind.Capacity);
            if (kind.ToString() == "screenClass") show = true;
            return true;
        }, IntPtr.Zero);
        return (own, show);
    }

    private static async Task A134Look(string what)
    {
        Ctx("a134 " + what);
        var screen = System.Windows.Forms.Screen.AllScreens.First(s => !s.Primary).Bounds;
        int powerPoints = Process.GetProcessesByName("POWERPNT").Length;
        var before = A134Windows(screen).Own;
        var watch = new Stopwatch();
        var seen = new List<(long At, int[] Pixels)>();
        long visible = -1, slideShow = -1, started = -1, back = -1, idle = -1, done = -1;
        bool stop = false;
        using var shot = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppRgb);
        seen.Add((0, A134Read(shot, screen)));
        double at = SinceStart();
        watch.Start();
        var windows = Task.Run(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                var (own, show) = A134Windows(screen);
                if (visible < 0 && own.Except(before).Any()) visible = watch.ElapsedMilliseconds;
                if (slideShow < 0 && show) slideShow = watch.ElapsedMilliseconds;
                Thread.Sleep(2);
            }
        });
        var pixels = Task.Run(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                long now = watch.ElapsedMilliseconds;
                seen.Add((now, A134Read(shot, screen)));
                Thread.Sleep(5);
            }
        });
        // As a click comes: among the input.
        _ = _app.Dispatcher.InvokeAsync(async () =>
        {
            started = watch.ElapsedMilliseconds;
            var command = _vm.GoLiveCommand;
            var task = command.ExecuteAsync(null);
            back = watch.ElapsedMilliseconds;
            _ = _app.Dispatcher.InvokeAsync(() => idle = watch.ElapsedMilliseconds, DispatcherPriority.ApplicationIdle);
            await task;
            done = watch.ElapsedMilliseconds;
        }, DispatcherPriority.Input);
        while (watch.ElapsedMilliseconds < 60_000 && !(done >= 0 && idle >= 0 && visible >= 0)) await Task.Delay(20);
        await Idle(3000);
        Volatile.Write(ref stop, true);
        await Task.WhenAll(windows, pixels);
        long changed = seen.FirstOrDefault(s => A134Alike(s.Pixels, seen[0].Pixels) < 0.98, (-1, [])).At;
        long final = seen.FirstOrDefault(s => s.At > 0 && A134Alike(s.Pixels, seen[^1].Pixels) > 0.97, (-1, [])).At;
        A134($"RESULT {what}: window {visible}; screen changed {changed}; final picture {final}; command taken {started}; handler back {back}; command done {done}; idle {idle}; " +
            $"slide show {slideShow}; at {at:0} ms of the process; POWERPNT before {powerPoints}; live '{_vm.Session.Current.CurrentItemTitle}' {_vm.Session.Current.State}; status \"{_vm.StatusText}\"; {seen.Count} readings");
    }

    private static async Task A134Select(bool wait)
    {
        var clock = Stopwatch.StartNew();
        _vm.SelectedItem = _vm.Queue[A134Row()];
        if (!wait) return;
        await Idle(500);
        for (int i = 0; i < 150 && A134Row() == 4 && _vm.PowerPoint.State != PowerPointPreviewState.Ready; i++) await Idle(200);
        A134($"selected '{_vm.SelectedItem?.Title}': preview {_vm.PowerPoint.State} after {clock.ElapsedMilliseconds} ms");
        await Idle(1500);
    }

    // The window was shown a moment ago (its start-up work is still queued).
    private static async Task A134Early()
    {
        A134($"case {string.Join(",", A134Case.Select(p => p.Key + "=" + p.Value))}; the window is shown {SinceStart():0} ms after the process start");
        _vm.LoadQueue(A134Rows());
        if (A134Number("early", 0) == 0) return;
        await A134Select(wait: false);
        await A134Look("early 1");
        A134($"kept clip {_vm.Media.State}");
    }

    private static async Task A134Phase()
    {
        if (_vm.Queue.FirstOrDefault()?.Id != "a134-song") _vm.LoadQueue(A134Rows());
        for (int n = 1; n <= A134Number("times", 3); n++)
        {
            if (!(n == 1 && _vm.IsShowRunning))
            {
                await A134Select(wait: true);
                await A134Look("go live " + n);
            }
            Ctx("a134 stop " + n);
            var clock = Stopwatch.StartNew();
            await _vm.StopLiveCommand.ExecuteAsync(null);
            A134($"stop {n}: {clock.ElapsedMilliseconds} ms");
            await Idle(1000);
            if (_vm.CloseOutputCommand.CanExecute(null)) _vm.CloseOutputCommand.Execute(null);
            await Idle(3000);
            A134($"after stop {n}: {Process.GetProcessesByName("POWERPNT").Length} POWERPNT, show running {_vm.IsShowRunning}");
        }
    }
}
