// The a134 phase (alone): how long the first Go Live of a process takes, and the next ones. Nothing is judged: [A134] NOTE lines.
// A134_CASE names the run: decks=<n> the PowerPoint rows of the list (copies of the files in A134_DECKS), row=song|bible|deck|text|media
// the row that is sent, early=1 the command at the window's first showing (no wait for the start-up's PowerPoint), steps=1 the
// steps of the show's start called one by one before the first Go Live (2, 3: the files opened without a window after, before them),
// quiet=1 no reading of the screen, times=<n> how many times the show is started, send=<ms> another row sent that long after the
// command (sendrow=<n>, the last one without it), heart=1 how long the window's thread is away until every file is open, gone=1 the
// run's PowerPoint is ended before the first command, settled=<ms>: send= counts from this long after the command's end (deck to deck,
// [A134] NOTE FIRST: the picture on the screen). window=, first= (the slide show), wait= <ms>: limits, judged. More: a126, a135, a137.
// The list is the one open at the app's start, so no list of the copy (whose rows name real decks) is opened.
// No OS input: the button's handler is called.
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
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Harness;

internal static partial class Program
{
    private const string A134List = "99.a134";
    private static readonly Dictionary<string, string> A134Case = (Environment.GetEnvironmentVariable("A134_CASE") ?? "")
        .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(p => p.Split('=')).ToDictionary(p => p[0], p => p[1]);
    private static int A134Number(string key, int other) => A134Case.TryGetValue(key, out var v) ? int.Parse(v) : other;
    private static void A134(string text) => Log("A134", "NOTE " + text);
    private static double SinceStart() => (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;

    // Before the main form is made: the list of this run, and it as the list to open.
    private static void A134Seed()
    {
        string root = RegUtil.GetRegValue("config", RegUtil.Reg_RootAxicultusDir, "");
        string lists = Path.Combine(root, "Admin", "WorshipLists", "Json"), folder = Directory.CreateDirectory(Path.Combine(root, "a134")).FullName;
        string text = Path.Combine(folder, "a134 text.txt"), clip = Path.Combine(folder, "a134 clip.avi");
        File.WriteAllText(text, "a134 words\r\na134 words");
        A134Clip(clip);
        var rows = new List<ServiceListEntry>
        {
            new("D10245", "우리교회말씀", "복음성가", ""),
            new("B0;개역개정-20131025.db;;42;1;46;1;55;", "누가복음 1:46-55 (개역개정)", "", ""),
            new("T1", text, "", ""),
            new("M1", clip, "", ""),
        };
        var decks = Directory.GetFiles(Environment.GetEnvironmentVariable("A134_DECKS")!, "*.pptx").Order().Take(A134Number("decks", 0));
        foreach (var (deck, n) in decks.Select((d, n) => (d, n + 1)))
        {
            string copy = Path.Combine(folder, $"a134 deck {n:00}.pptx");
            File.Copy(deck, copy, true);
            File.SetAttributes(copy, FileAttributes.Normal);
            if (n == 2 && A134Number("bad", 0) == 1) File.WriteAllBytes(copy, [.. Enumerable.Range(0, 60_000).Select(i => (byte)(i * 7 % 251))]);
            rows.Add(new ServiceListEntry("P1", copy, "", ""));
        }
        if (A134Number("sound", 0) == 1) A126ShowRows(rows, folder);
        if (A134Number("keys", 0) == 1) KeyRows(rows, folder);
        var format = ServiceListDocument.ReadJson(File.ReadAllText(Path.Combine(lists, "01.주일예배.json")));
        (format with { Items = rows }).Save(Path.Combine(lists, A134List + ".json"));
        if (A134Number("change", 0) == 1)
        {
            // The other list, with decks of its own.
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i].ItemId != "P1") continue;
                string other = rows[i].Title.Replace("a134 deck", "a134 other", StringComparison.Ordinal);
                File.Copy(rows[i].Title, other, true);
                rows[i] = rows[i] with { Title = other };
            }
            if (A134Number("listkeys", 0) >= 3) (rows[0], rows[1]) = (rows[1], rows[0]);
            (format with { Items = rows }).Save(Path.Combine(lists, A134List + "b.json"));
        }
        if (A134Number("listkeys", 0) >= 2)
        {
            A137Paint(Path.Combine(lists, A134List + ".json"), "#FF0000FF");
            A137Paint(Path.Combine(lists, A134List + "b.json"), "#FFFFFF00");
        }
        RegUtil.SaveRegValue("config", "current_session", A134List);
        A134($"case {string.Join(",", A134Case.Select(p => p.Key + "=" + p.Value))}; {rows.Count} rows; build {(typeof(FrmMain).Assembly.GetCustomAttributes(typeof(DebuggableAttribute), false) is [DebuggableAttribute { IsJITOptimizerDisabled: true }] ? "Debug" : "Release")}");
    }

    // An uncompressed blue clip of 30 s (as the WPF harness makes it, A130Media).
    private static void A134Clip(string path)
    {
        const int w = 160, h = 90, fps = 4, n = 120, size = w * h * 3;
        using var b = new BinaryWriter(File.Create(path));
        void Text(string t) => b.Write(System.Text.Encoding.ASCII.GetBytes(t));
        void Ints(params int[] values) { foreach (int v in values) b.Write(v); }
        const int movi = 4 + n * (8 + size), stream = 4 + 8 + 56 + 8 + 40, header = 4 + 8 + 56 + 8 + stream;
        Text("RIFF"); Ints(4 + 8 + header + 8 + movi + 8 + 16 * n); Text("AVI LIST"); Ints(header); Text("hdrlavih");
        Ints(56, 1000000 / fps, size * fps, 0, 0x10, n, 0, 1, size, w, h, 0, 0, 0, 0);
        Text("LIST"); Ints(stream); Text("strlstrh"); Ints(56); Text("vidsDIB "); Ints(0, 0, 0, 1, fps, 0, n, size, -1, size, 0, w | h << 16);
        Text("strf"); Ints(40, 40, w, h, 1 | 24 << 16, 0, size, 0, 0, 0, 0);
        Text("LIST"); Ints(movi); Text("movi");
        var blue = new byte[size];
        for (int i = 0; i < size; i += 3) blue[i] = 255;
        for (int i = 0; i < n; i++) { Text("00db"); Ints(size); b.Write(blue); }
        Text("idx1"); Ints(16 * n);
        for (int i = 0; i < n; i++) { Text("00db"); Ints(0x10, 4 + i * (8 + size), size); }
    }

    // Every 16th pixel of every 16th row of the output area.
    private static int[] A134Read(Bitmap shot, Rectangle area)
    {
        using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
        var data = shot.LockBits(new Rectangle(Point.Empty, shot.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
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

    private static bool A134SlideShowUp()
    {
        bool found = false;
        Native.EnumWindows((window, _) => !(found = Native.IsWindowVisible(window) && Native.ClassOf(window) == "screenClass"), IntPtr.Zero);
        return found;
    }

    private static async Task A134Look(FrmMain form, string what)
    {
        Step("a134 " + what);
        var area = Gf.OutputScreen.Bounds;
        int powerPoints = Process.GetProcessesByName("POWERPNT").Length;
        var show = Field<FrmLaunchShow>(form, "LiveShow")!;
        var watch = new Stopwatch();
        var seen = new List<(long At, int[] Pixels)>();
        var foreground = new List<string>();
        long visible = -1, slideShow = -1;
        bool stop = false, quiet = A134Number("quiet", 0) == 1; // (quiet: the screen is not read: what the reading itself costs)
        using var shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
        seen.Add((0, A134Read(shot, area)));
        long load = -1, handle = -1, shown = -1, running = -1;
        void Loaded(object? s, EventArgs e) => load = watch.ElapsedMilliseconds;
        void Made(object? s, EventArgs e) => handle = watch.ElapsedMilliseconds;
        void Shown(object? s, EventArgs e) => shown = watch.ElapsedMilliseconds;
        void Running(object? s, EventArgs e) { if (Gf.Show.Running) running = watch.ElapsedMilliseconds; }
        show.Load += Loaded; show.HandleCreated += Made; show.Shown += Shown; Gf.Show.RunningChanged += Running;
        double at = SinceStart();
        watch.Start();
        var windows = Task.Run(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                if (visible < 0 && show.IsHandleCreated && Native.IsWindowVisible(show.Handle)) visible = watch.ElapsedMilliseconds;
                if (slideShow < 0 && A134SlideShowUp()) slideShow = watch.ElapsedMilliseconds;
                IntPtr front = Native.GetForegroundWindow();
                Native.GetWindowThreadProcessId(front, out uint owner);
                if (owner != Environment.ProcessId && Native.ClassOf(front) + " '" + Native.TextOf(front) + "'" is var who && (foreground.Count == 0 || !foreground[^1].EndsWith(who, StringComparison.Ordinal)))
                    foreground.Add(watch.ElapsedMilliseconds + " ms " + who);
                Thread.Sleep(quiet ? 50 : 2);
            }
        });
        var pixels = Task.Run(() =>
        {
            while (!quiet && !Volatile.Read(ref stop))
            {
                long now = watch.ElapsedMilliseconds;
                seen.Add((now, A134Read(shot, area)));
                Thread.Sleep(5);
            }
        });
        // The next message pump turn, as a click comes.
        long back = -1, idle = -1;
        form.BeginInvoke(() =>
        {
            Call(form, "PreviewItemToLive");
            back = watch.ElapsedMilliseconds;
            form.BeginInvoke(() => idle = watch.ElapsedMilliseconds);
        });
        long posted = -1, begun = -1, sent = -1;
        int listed = -1;
        if (A134Case.ContainsKey("send"))
            _ = Task.Run(() =>
            {
                if (A134Case.ContainsKey("settled"))
                {
                    while (Volatile.Read(ref idle) < 0) Thread.Sleep(1);
                    Thread.Sleep(A134Number("settled", 0));
                    listed = Gf.PowerpointList.Count;
                }
                while (watch.ElapsedMilliseconds < A134Number("send", 0)) Thread.Sleep(1);
                posted = watch.ElapsedMilliseconds;
                form.BeginInvoke(() =>
                {
                    begun = watch.ElapsedMilliseconds;
                    var list = Field<ListView>(form, "WorshipListItems")!;
                    int row = A134Number("sendrow", list.Items.Count) - 1;
                    list.SelectedItems.Clear();
                    list.Items[row].Selected = list.Items[row].Focused = true;
                    Call(form, "WorshipListIndexChanged");
                    Call(form, "PreviewItemToLive");
                    sent = watch.ElapsedMilliseconds;
                });
            });
        await Until(() => idle >= 0 && Gf.Show.Running && visible >= 0, 60_000);
        Task<List<(long At, long Wait)>>? beat = null;
        int decks = A134Number("decks", 0);
        if (A134Number("heart", 0) == 1)
        {
            // From the command's end on: a message a turn (a key press would wait as long), until every file is open.
            beat = A135Waits(form, watch, () => Volatile.Read(ref stop));
            // (while a deck is live nothing is opened ahead)
            bool deckLive = Gf.LiveItem.Type == "P";
            await Until(() => Gf.PowerpointList.Count >= (deckLive ? 1 : decks), 60_000);
            A134($"{(deckLive ? "the live deck" : "every file")} open {watch.ElapsedMilliseconds} ms after the command ({Gf.PowerpointList.Count} of {decks})");
        }
        if (A134Case.ContainsKey("send")) await Until(() => sent >= 0 && slideShow >= 0, 60_000);
        await Settle(3000);
        if (A134Row() > 3 && !A134Case.ContainsKey("send") && !A134Case.ContainsKey("base")) A135Check(Gf.PowerpointList.Count == 1, $"nothing is opened ahead while a deck is live: {Gf.PowerpointList.Count} of {decks} open");
        Volatile.Write(ref stop, true);
        await Task.WhenAll(windows, pixels);
        show.Load -= Loaded; show.HandleCreated -= Made; show.Shown -= Shown; Gf.Show.RunningChanged -= Running;
        if (beat != null)
        {
            var waits = await beat;
            A134($"WAITS {what}: longest {waits.Max(w => w.Wait)} ms of {waits.Count} messages; over 100 ms: {string.Join(", ", waits.Where(w => w.Wait > 100).Select(w => $"{w.Wait} at {w.At}"))}");
            A135Limit("wait", waits.Max(w => w.Wait), $"the longest wait of a key while {decks} files are opened, {what}");
        }
        A135Limit("window", visible, $"the output window with {decks} files in the list, {what}");
        A135Limit("first", A134Case.ContainsKey("send") ? slideShow - posted : slideShow, $"the slide show from the command, {what}");
        if (decks > 0 && Gf.PowerpointList.Count == decks) A135Once(what, Gf.LiveItem.Type == "P" ? Gf.WorshipSongs[Gf.LiveItem.CurItemNo].IdString[1..] : null);
        if (posted >= 0)
            A134($"SENT {what}: row {A134Number("sendrow", 0)} posted {posted}, taken {begun}, back {sent}, slide show {slideShow}, from the post {slideShow - posted}; live item '{Gf.LiveItem.Title}' {Gf.LiveItem.CurSlide}/{Gf.LiveItem.TotalSlides}");
        if (listed >= 0)
        {
            var before = seen.Last(s => s.At <= posted).Pixels;
            long first = seen.FirstOrDefault(s => s.At > posted && A134Alike(s.Pixels, seen[^1].Pixels) > 0.97, (-1, [])).At;
            A134($"FIRST {what}: the slide is on the screen {first - posted} ms after the command (handler {sent - begun}, taken after {begun - posted}); {listed} files open before; the picture before is {A134Alike(before, seen[^1].Pixels):0.00} alike; live '{Gf.LiveItem.Title}'");
        }
        A134($"FOREGROUND {what}: {(foreground.Count == 0 ? "the app's own windows only" : string.Join("; ", foreground))}");
        long changed = seen.FirstOrDefault(s => A134Alike(s.Pixels, seen[0].Pixels) < 0.98, (-1, [])).At;
        long final = seen.FirstOrDefault(s => s.At > 0 && A134Alike(s.Pixels, seen[^1].Pixels) > 0.97, (-1, [])).At;
        A134($"RESULT {what}: window {visible}; screen changed {changed}; final picture {final}; handler back {back}; next message {idle}; " +
            $"running {running}; handle {handle}; load done {load}; shown {shown}; slide show {slideShow}; at {at:0} ms of the process; POWERPNT before {powerPoints}; " +
            $"live item '{Gf.LiveItem.Title}' type {Gf.LiveItem.Type}; area {area}; {seen.Count} readings; copies open {Gf.PowerpointList.Count}");
    }

    private static async Task A134Select(FrmMain form, int row)
    {
        var list = Field<ListView>(form, "WorshipListItems")!;
        list.SelectedItems.Clear();
        list.Items[row].Selected = list.Items[row].Focused = true;
        var clock = Stopwatch.StartNew();
        Call(form, "WorshipListIndexChanged");
        long back = clock.ElapsedMilliseconds;
        bool deck = row > 3;
        await Until(() => Gf.PreviewItem.CurItemNo == row + 1 && (!deck || Gf.PreviewItem.TotalSlides > 0), 60_000);
        A134($"selected row {row + 1} '{Gf.PreviewItem.Title}' ({Gf.PreviewItem.TotalSlides} slides): handler {back} ms, preview ready {clock.ElapsedMilliseconds} ms");
    }

    private static async Task A134Steps(FrmMain form)
    {
        double Time(Action action) { var clock = Stopwatch.StartNew(); action(); return clock.Elapsed.TotalMilliseconds; }
        Step("a134 steps");
        var lines = new List<string>();
        void Add(string name, Action action) => lines.Add($"{name} {Time(action):0}");
        if (A134Number("steps", 0) == 3) { await A134Windowless(form, lines, Add); lines.Clear(); } // (first, in a fresh process: no file was opened before)
        Add("CopyPreviewToOutput", () => form.CopyPreviewToOutput());
        Add("SizeLaunchDisplay", () => DisplayInfo.SizeLaunchDisplay());
        Add("ValidateWorshipListItems", () => Call(form, "ValidateWorshipListItems", true));
        Add("LowerLeftoverSlideShowWindows", () => Gf.LowerLeftoverSlideShowWindows("a134"));
        Add("RetryPowerPointCleanUp", () => Gf.RetryPowerPointCleanUp("a134"));
        Add("NewApp", Gf.LivePP.NewApp);
        for (int i = 1; i <= Gf.TotalWorshipListItems; i++)
        {
            if (Gf.WorshipSongs[i].Type != "P") continue;
            string path = Gf.WorshipSongs[i].IdString[1..];
            Add($"Open {Path.GetFileName(path)} ({new FileInfo(path).Length / 1024} KB)", () => Gf.LivePP.Open(path, Gf.PowerpointList));
        }
        A134("STEPS " + string.Join("; ", lines));
        await Settle(500);
        if (A134Number("steps", 0) == 2) await A134Windowless(form, lines, Add);
    }

    private static async Task A134Windowless(FrmMain form, List<string> lines, Action<string, Action> Add)
    {
        // For a proposal: the same files opened as the live reload opens them, without a window, and closed again.
        lines.Clear();
        var open = typeof(OfficeLib.PowerPoint).GetMethod("OpenShowCopy", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        var copies = new List<NetOffice.PowerPointApi.Presentation>();
        foreach (string path in Directory.GetFiles(Path.Combine(Gf.Paths.Root, "a134"), "*.pptx").Order())
            Add($"Open without a window {Path.GetFileName(path)}", () => copies.Add((NetOffice.PowerPointApi.Presentation)open.Invoke(null,
                [Gf.LivePP.prePowerPointApp.Presentations, path, NetOffice.OfficeApi.Enums.MsoTriState.msoFalse, false])!));
        foreach (var copy in copies) Add("Close", () => { copy.Close(); copy.Dispose(); });
        A134("WINDOWLESS " + string.Join("; ", lines));
        await Settle(500);
    }

    // The first showing of the window: before the harness waits for the start-up's PowerPoint.
    private static async Task A134Early(FrmMain form)
    {
        A134($"the window is shown {SinceStart():0} ms after the process start; list '{Gf.OpenLists.WorshipList}'");
        form.BeginInvoke(() => A134($"the window takes the next message {SinceStart():0} ms after the process start"));
        if (A134Number("early", 0) == 0) return;
        await A134Select(form, A134Row());
        await A134Look(form, "early 1");
    }

    private static int A134Row() => Array.IndexOf(["song", "bible", "text", "media", "deck"], A134Case.GetValueOrDefault("row", "song"));

    private static async Task A134Phase(FrmMain form)
    {
        A134($"start-up PowerPoint attached by {SinceStart():0} ms after the process start; {Process.GetProcessesByName("POWERPNT").Length} POWERPNT; list '{Gf.OpenLists.WorshipList}' rows {Field<ListView>(form, "WorshipListItems")!.Items.Count}");
        if (Gf.OpenLists.WorshipList != A134List) { HarnessError("a134", new InvalidOperationException("the run's own list is not open")); return; }
        try
        {
            if (A134Case.ContainsKey("big"))
            {
                string folder = Path.Combine(Gf.Paths.Root, "a134"), second = Path.Combine(folder, "a134 deck 02.pptx");
                A135MakeDeck(second, Path.Combine(folder, "a135 clip.mp4"));
                A134($"the second deck has {new FileInfo(second).Length >> 20} MB");
            }
            if (A134Number("keys", 0) == 1) { await KeyPhase(form); return; }
            if (A134Number("sound", 0) == 1) { await A126Show(form); return; }
            if (A134Number("proof", 0) == 1) { await A135Proof(form); return; }
            if (A134Number("step", 0) == 1) { await A136Step(form); return; }
            if (A134Number("step", 0) == 2) { await A136Busy(form); return; }
            if (A134Number("listkeys", 0) == 1) { await A137ListKeys(form); return; }
            if (A134Number("listkeys", 0) == 2) { await A137ListSeen(form); return; }
            if (A134Number("listkeys", 0) >= 3) { await A137ListEdited(form); return; }
            if (A134Number("select", 0) > 0) { await A138Selected(form); return; }
            if (A134Number("change", 0) == 1) { await A135Change(form); return; }
            if (A134Number("bad", 0) == 1) { await A135BadFile(form); return; }
            if (A134Number("gone", 0) == 1 || A134Number("still", 0) == 1) { await A135BadFileDecksOnly(form); return; }
            if (A134Number("alert", 0) == 1 || A134Number("film", 0) == 1) { await A135Smooth(form); return; }
            if (A134Number("ahead", 0) > 0) { await A135Ahead(form); return; }
            if (A134Number("stay", 0) > 0) { await A135Stay(form); return; }
            if (A134Number("look", 0) > 0) { await A135Look(form); return; }
            if (A134Number("shapes", 0) + A134Number("pause", 0) > 0) { await A135Slow(form); return; }
            if (A134Number("hang", 0) == 1) { await A135Hang(form); return; }
            if (A134Case.ContainsKey("stopat")) { await A135StopEarly(form); return; }
            // The row that is sent during the show: its pictures are there, as after the list was prepared.
            if (A134Case.ContainsKey("send")) { await A134Select(form, A134Number("sendrow", Field<ListView>(form, "WorshipListItems")!.Items.Count) - 1); await Settle(1500); }
            for (int n = 1; n <= A134Number("times", 3); n++)
            {
                if (n == 1 && Gf.Show.Running) { }
                else
                {
                    await A134Select(form, A134Row());
                    await Settle(1500);
                    if (n == 1 && A134Number("steps", 0) > 0) await A134Steps(form);
                    if (n == 1 && A134Number("gone", 0) == 1)
                    {
                        // (no PowerPoint ran before this run: it is the run's own)
                        using var own = Process.GetProcessesByName("POWERPNT").Single();
                        own.Kill();
                        own.WaitForExit();
                        A134("the run's PowerPoint is ended");
                    }
                    await A134Look(form, "go live " + n);
                }
                Step("a134 stop " + n);
                var clock = Stopwatch.StartNew();
                GoLiveMethod().Invoke(form, [false]);
                A134($"stop {n}: {clock.ElapsedMilliseconds} ms");
                await Settle(4000);
                A134($"after stop {n}: {Process.GetProcessesByName("POWERPNT").Length} POWERPNT, copies open {Gf.PowerpointList.Count}");
            }
        }
        catch (Exception ex) { HarnessError("the a134 phase", ex); }
        finally { if (Gf.Show.Running && A134Number("exit", 0) == 0) GoLiveMethod().Invoke(form, [false]); } // (exit=1: the window's close ends it)
    }
}
