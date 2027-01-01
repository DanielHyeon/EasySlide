// The a141 clip measurement (A134_CASE keys=1): how the picture of a video starts and runs with its clock. A141_KEYS is a folder with the
// clips; they are copied into the isolated copy. Each play is written to logs\<run>-<clip>-<way>-<n>.raw (128x72 RGB pictures) and .txt.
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
using DirectShowLib;

namespace Harness;

internal static partial class Program
{
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(nint to, int x, int y, int w, int h, nint from, int fx, int fy, int fw, int fh, uint op);
    private struct KeyBox { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", EntryPoint = "GetWindowRect")] private static extern bool KeyRect(nint window, out KeyBox box);
    private const int KeyW = 128, KeyH = 72;

    [ComImport, Guid("212690FB-83E5-4526-8FD7-74478B7939CD")] private class KeyDecoder { }
    [ComImport, Guid("901db4c7-31ce-41a2-85dc-8fa0bf41b8da"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IKeyCodec
    {
        [PreserveSig] int IsSupported(in Guid api);
        [PreserveSig] int IsModifiable(in Guid api);
        [PreserveSig] int Range(in Guid api, nint least, nint most, nint step);
        [PreserveSig] int Values(in Guid api, nint values, nint count);
        [PreserveSig] int Default(in Guid api, [MarshalAs(UnmanagedType.Struct)] out object value);
        [PreserveSig] int GetValue(in Guid api, [MarshalAs(UnmanagedType.Struct)] out object value);
        [PreserveSig] int SetValue(in Guid api, [In, MarshalAs(UnmanagedType.Struct)] ref object value);
    }

    // The graphics driver's errors since the run began: a test that brings one ends at once.
    private static int KeyDriverErrors(DateTime since)
    {
        using var reader = new System.Diagnostics.Eventing.Reader.EventLogReader(new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName,
            $"*[System[Provider[@Name='nvlddmkm' or @Name='Display'] and TimeCreated[@SystemTime>='{since.ToUniversalTime():yyyy-MM-ddTHH:mm:ss.000Z}']]]"));
        int count = 0;
        while (reader.ReadEvent() is { } one) { one.Dispose(); count++; }
        return count;
    }
    private static void KeyRows(List<ServiceListEntry> rows, string folder)
    {
        foreach (string clip in Directory.GetFiles(Environment.GetEnvironmentVariable("A141_KEYS")!, "*.mp4").Order())
        {
            string copy = Path.Combine(folder, Path.GetFileName(clip));
            File.Copy(clip, copy, true);
            rows.Add(new("M1", copy, "", ""));
        }
        // An ordinary H.264 clip of the harness, beside the service's own.
        string plain = Path.Combine(folder, "plain h264.mp4");
        File.Copy(Path.Combine(AppContext.BaseDirectory, "..\\..\\..\\..\\AxicultusHarness\\Media\\a128 h264.mp4"), plain, true);
        rows.Add(new("M1", plain, "", ""));
        // Each file once more, with its repeat saved (bit 2 of a row's media options).
        foreach (var row in rows.Where(r => r.ItemId == "M1" && r.Title.StartsWith(folder)).ToList()) rows.Add(row with { FormatData = "54=2>" });
    }

    [DllImport("user32.dll")] private static extern int GetGuiResources(nint process, int kind);
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(nint process, int kind, nint to, int length, out int needed);
    [DllImport("ntdll.dll")] private static extern int NtQueryObject(nint handle, int kind, nint to, int length, out int needed);

    // What this process' own handles are, one word each; a registry key by its name.
    private static List<string> HandleKinds()
    {
        nint all = Marshal.AllocHGlobal(1 << 20), one = Marshal.AllocHGlobal(4096);
        var kinds = new List<string>();
        try
        {
            string Text(nint handle, int kind) => NtQueryObject(handle, kind, one, 4096, out _) == 0 && Marshal.ReadIntPtr(one + 8) is var text and not 0 ? Marshal.PtrToStringUni(text, Marshal.ReadInt16(one) / 2) : "?";
            if (NtQueryInformationProcess(-1, 51, all, 1 << 20, out _) != 0) return kinds;
            for (int i = 0; i < Marshal.ReadInt64(all); i++)
            {
                nint handle = Marshal.ReadIntPtr(all + 16 + i * 40); // (the handle comes first in each entry of 40 bytes)
                string kind = Text(handle, 2);
                kinds.Add(kind == "Key" ? "Key:" + Text(handle, 1).Replace(' ', '_') : kind);
            }
            return kinds;
        }
        finally { Marshal.FreeHGlobal(all); Marshal.FreeHGlobal(one); }
    }

    private static byte[] KeyPicture()
    {
        var area = Gf.OutputScreen.Bounds;
        using var small = new Bitmap(KeyW, KeyH, PixelFormat.Format24bppRgb);
        using (var graphics = Graphics.FromImage(small))
        {
            nint to = graphics.GetHdc(), from = GetDC(0);
            SetStretchBltMode(to, 4);
            StretchBlt(to, 0, 0, KeyW, KeyH, from, area.Left, area.Top, area.Width, area.Height, 0x00CC0020);
            ReleaseDC(0, from);
            graphics.ReleaseHdc(to);
        }
        var data = small.LockBits(new(0, 0, KeyW, KeyH), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        var bytes = new byte[KeyW * KeyH * 3];
        for (int y = 0; y < KeyH; y++) Marshal.Copy(data.Scan0 + y * data.Stride, bytes, y * KeyW * 3, KeyW * 3);
        small.UnlockBits(data);
        return bytes;
    }

    // The same graph with nothing of the app: which step of the start leaves a clip without a picture. Specs: <file>:<way>:<plays>.
    private static async Task KeyBare(string folder, string specs)
    {
        using var window = new Form { FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = Gf.OutputScreen.Bounds, BackColor = Color.Black, TopMost = true, ShowInTaskbar = false };
        window.Show();
        static void Each(IGraphBuilder graph, Action<IBaseFilter, string> act)
        {
            graph.EnumFilters(out IEnumFilters all);
            var one = new IBaseFilter[1];
            while (all.Next(1, one, IntPtr.Zero) == 0)
            {
                one[0].QueryFilterInfo(out FilterInfo info);
                if (info.pGraph != null) Marshal.ReleaseComObject(info.pGraph);
                act(one[0], info.achName);
                Marshal.ReleaseComObject(one[0]);
            }
            Marshal.ReleaseComObject(all);
        }
        static int Drawn(IGraphBuilder graph) { int drawn = -1; Each(graph, (f, _) => { if (f is IQualProp q) q.get_FramesDrawn(out drawn); }); return drawn; }
        static string Detail(IGraphBuilder graph)
        {
            string said = "";
            Each(graph, (f, name) =>
            {
                int hr = f.GetState(0, out FilterState state); if (f is IQualProp) { f.GetClassID(out Guid id); name += $" {id}"; }
                said += $"{Path.GetFileName(name)}: {state} 0x{hr:X}";
                f.EnumPins(out IEnumPins pins);
                var pin = new IPin[1];
                while (pins.Next(1, pin, IntPtr.Zero) == 0)
                {
                    pin[0].QueryDirection(out PinDirection way);
                    var type = new AMMediaType();
                    if (pin[0].ConnectionMediaType(type) == 0) { said += $" {way} {type.subType.ToString()[..8]}/{type.sampleSize}"; DsUtils.FreeAMMediaType(type); }
                    Marshal.ReleaseComObject(pin[0]);
                }
                Marshal.ReleaseComObject(pins);
                said += "; ";
            });
            var events = (IMediaEvent)graph;
            while (events.GetEvent(out EventCode code, out IntPtr one, out IntPtr two, 0) == 0) { said += $"event {code} {one:X} {two:X}, "; events.FreeEventParams(code, one, two); }
            return said;
        }
        bool told = false;
        var began = DateTime.Now;
        foreach (string spec in specs.Split(','))
        {
            string[] part = spec.Split(':');
            string[] kinds = part[1].Split('|');
            Dictionary<string, List<int>> blanks = kinds.ToDictionary(k => k, _ => new List<int>()), lates = kinds.ToDictionary(k => k, _ => new List<int>());
            var each = new List<string>(); // (the time to its picture and what the first second drew, a play)
            var fulls = kinds.ToDictionary(k => k, _ => 0);
            int plays = int.Parse(part[2]);
            var cue = new List<double>();
            for (int play = 1; play <= plays; play++)
            {
                // Ways that take turns; "+S": the decoder without the graphics card's help.
                string kind = kinds[(play - 1) % kinds.Length], way = kind.Split('+')[0];
                var graph = (IGraphBuilder)new FilterGraph();
                void At(string stage) { if (play <= kinds.Length) Log("A141KEY", $"NOTE bare {kind}, play {play}: {stage}"); }
                if (kind.EndsWith("+S"))
                {
                    var decoder = (IBaseFilter)new KeyDecoder();
                    var hardware = new Guid("f7db8a2f-4f48-4ee8-ae31-8b6ebe558ae2"); // (CODECAPI_AVDecVideoAcceleration_H264)
                    object was = null!, now = null!, off = 0u;
                    var codec = (IKeyCodec)decoder;
                    int read = codec.GetValue(hardware, out was), set = codec.SetValue(hardware, ref off);
                    codec.GetValue(hardware, out now);
                    int added = graph.AddFilter(decoder, "Microsoft DTV-DVD Video Decoder");
                    At($"hardware help was {was} (0x{read:X}), set 0x{set:X}, now {now}; added 0x{added:X}");
                }
                At("rendering");
                var control = (IMediaControl)graph;
                var video = (IVideoWindow)graph;
                int rendered = graph.RenderFile(Path.Combine(part[0].StartsWith("own ") ? Environment.GetEnvironmentVariable("A141_OWN")! : folder, part[0]), null);
                At("rendered");
                ((IBasicAudio)graph).put_Volume(-10_000);
                video.put_Owner(window.Handle);
                video.put_WindowStyle(DirectShowLib.WindowStyle.Child | DirectShowLib.WindowStyle.ClipSiblings | DirectShowLib.WindowStyle.ClipChildren);
                video.SetWindowPosition(0, 0, window.Width, window.Height);
                if (way != "hidden") video.put_Visible(OABool.True);
                // run: as the app. start: set to its start before Run. cue: Run after the first picture is ready. cuestart: ready, set to its
                // start, ready again, Run. hidden: as cuestart, and the window is shown only then. blind: Run, shown before anything (no owner).
                string cued = "";
                if (way == "start") ((IMediaPosition)graph).put_CurrentPosition(0);
                if (way is "cue" or "cuestart" or "cuetwice" or "hidden")
                {
                    var watch = Stopwatch.StartNew();
                    control.Pause();
                    int hr = control.GetState(3000, out FilterState state);
                    if (way != "cue") { ((IMediaPosition)graph).put_CurrentPosition(0); hr |= control.GetState(3000, out state); }
                    if (way == "cuetwice") { ((IMediaPosition)graph).put_CurrentPosition(0); hr |= control.GetState(3000, out state); }
                    cue.Add(watch.Elapsed.TotalMilliseconds);
                    cued = $"cue {state} 0x{hr:X} after {watch.Elapsed.TotalMilliseconds:0} ms, drawn {Drawn(graph)}; ";
                    video.put_Visible(OABool.True);
                }
                At("starts; " + cued);
                var load = Process.GetCurrentProcess().TotalProcessorTime;
                int ran = control.Run();
                var since = Stopwatch.StartNew();
                await Settle(1000);
                int drawn = Drawn(graph);
                At($"drawn {drawn}");
                each.Add($"{(cue.Count > 0 ? cue[^1] : 0):0}/{drawn}");
                if (play % 20 == 0) Log("A141KEY", $"NOTE bare play {play}");
                if (part.Length > 3)
                {
                    // <file>:<way>:<plays>:<seconds>: the price of a play.
                    int more = int.Parse(part[3]) * 1000;
                    await Settle(more);
                    double used = (Process.GetCurrentProcess().TotalProcessorTime - load).TotalMilliseconds / (more + 1000);
                    string said = "";
                    Each(graph, (f, _) => { if (f is IQualProp q) { q.get_FramesDroppedInRenderer(out int dropped); q.get_FramesDrawn(out int all); q.get_AvgFrameRate(out int rate); q.get_Jitter(out int jitter); said = $"drawn {all}, dropped {dropped}, {rate / 100.0} a second, jitter {jitter} ms"; } });
                    Log("A141KEY", $"NOTE price {part[0]} {kind}, play {play}: CPU {used * 100:0} % of one core, {said} in {more / 1000 + 1} s");
                }
                if (drawn > 15) fulls[kind]++; // (of some 24 or 30: from its first picture)
                if (drawn > 0 && !told) { told = true; Log("A141KEY", $"NOTE bare, a play with its picture: {cued}{Detail(graph)}"); }
                if (drawn <= 15)
                {
                    // Late: a picture within 3 s of the start (it waited for a key picture). None: still nothing then.
                    string first = drawn > 0 ? "within the first second" : "";
                    while (first == "" && since.ElapsedMilliseconds < KeyLate(part[0])) { await Settle(50); if (Drawn(graph) > 0) first = $"after {since.ElapsedMilliseconds} ms"; }
                    bool none = first == "";
                    (none ? blanks : lates)[kind].Add(play);
                    Log("A141KEY", $"NOTE bare {part[0]} {kind}, play {play}: {(none ? $"NO PICTURE in {KeyLate(part[0]) / 1000} s" : $"LATE, first picture {first}")}, drawn {drawn} at 1 s (render 0x{rendered:X}, run 0x{ran:X}); {cued}{Detail(graph)}");
                    if (none && kind.EndsWith("+S")) { Log("A141KEY", $"NOTE bare {part[0]} {kind}, play {play}: STOPPED, no picture without the card's help"); return; }
                }
                control.Stop();
                video.put_Visible(OABool.False);
                video.put_Owner(IntPtr.Zero);
                Marshal.ReleaseComObject(graph);
                At("released");
                await Settle(300);
                if (KeyDriverErrors(began) is > 0 and var errors) { Log("A141KEY", $"NOTE bare {kind}, play {play}: STOPPED, {errors} errors of the graphics driver"); return; }
            }
            Log("A141KEY", $"NOTE bare {spec}: {string.Join("; ", blanks.Keys.Select(k => $"{k}: right {fulls[k]}, late {lates[k].Count} ({string.Join(" ", lates[k])}), none {blanks[k].Count} ({string.Join(" ", blanks[k])})"))}{(cue.Count > 0 ? $"; cue {cue.Min():0} to {cue.Max():0} ms" : "")}; {string.Join(" ", each)}");
        }
    }

    // The size of the pictures a filter is given: 3110400 stayed in every play without a picture, 3317760 is the renderer's own.
    private static string KeyFormat(IBaseFilter filter)
    {
        IPin input = DsFindPin.ByDirection(filter, PinDirection.Input, 0);
        var type = new AMMediaType();
        string said = input.ConnectionMediaType(type) == 0 ? $"{type.sampleSize}" : "none";
        DsUtils.FreeAMMediaType(type);
        Marshal.ReleaseComObject(input);
        return said;
    }

    // How long a start that lost its first pictures may take, in ms: this clip has its next key picture only after some 5.5 s.
    private static int KeyLate(string file) => file.EndsWith("카운트다운-orig.mp4") ? 8000 : 3000;

    // The pictures a graph's renderer has drawn; -1: no video.
    private static int DrawnOf(IGraphBuilder? graph)
    {
        int drawn = -1;
        if (graph == null) return drawn;
        graph.EnumFilters(out IEnumFilters all);
        var one = new IBaseFilter[1];
        while (all.Next(1, one, IntPtr.Zero) == 0) { if (one[0] is IQualProp quality) quality.get_FramesDrawn(out drawn); Marshal.ReleaseComObject(one[0]); }
        Marshal.ReleaseComObject(all);
        return drawn;
    }

    // What the output monitor itself shows, whoever draws it: when a picture first stood there that is neither black nor the one before
    // the start, how often it changed in the second after that, and the longest it was black later on. In ms since the call; -1: never.
    private static async Task<(double First, int Changes, double Black, int Desktop)> KeyLook(byte[] before, int first, int then, byte[]? desktop = null)
    {
        int bare = 0;
        static double Apart(byte[] a, byte[] b) { long sum = 0; for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]); return (double)sum / a.Length; }
        var none = new byte[KeyW * KeyH * 3];
        var watch = Stopwatch.StartNew();
        double came = -1, black = 0, blackSince = -1;
        int changes = 0;
        byte[] last = KeyPicture();
        while (watch.Elapsed.TotalMilliseconds < (came < 0 ? first : came + then))
        {
            await Task.Delay(30);
            byte[] now = KeyPicture();
            double at = watch.Elapsed.TotalMilliseconds;
            bool dark = Apart(now, none) < 3;
            if (desktop != null && Apart(now, desktop) < 3) { bare++; continue; }
            if (came < 0 && !dark && Apart(now, before) > 3) came = at;
            if (came >= 0 && at <= came + 1000 && Apart(now, last) > 0.05) changes++;
            if (!dark || came < 0) blackSince = -1; else { if (blackSince < 0) blackSince = at; black = Math.Max(black, at - blackSince); }
            last = now;
        }
        return (came, changes, black, bare);
    }

    private static async Task KeyPhase(FrmMain form)
    {
        var list = Field<ListView>(form, "WorshipListItems")!;
        async Task Select(int row)
        {
            list.SelectedItems.Clear();
            list.Items[row].Selected = list.Items[row].Focused = true;
            Call(form, "WorshipListIndexChanged");
            await Settle(500);
        }
        FrmLaunchMediaPlayer? Player(string file) => new[] { Field<FrmLaunchShow>(form, "LiveShow")?.MediaPlayer, Field<FrmLaunchMediaPlayer>(form, "_mediaPlayerWindow") }
            .FirstOrDefault(p => p is { IsDisposed: false } && string.Equals(p.ClipFile, file, StringComparison.OrdinalIgnoreCase));
        IGraphBuilder? Graph(FrmLaunchMediaPlayer? player) => player == null ? null : Field<IGraphBuilder>(Field<DShowLib>(player, "DShowPlayer")!, "graphBuilder");
        double Clock(string file) { double at = -1; try { if (Player(file) is { } vlc && Field<DShowLib>(vlc, "DShowPlayer")!.IsVlc) return vlc.ClipPlace; if (Graph(Player(file)) is IMediaPosition position) position.get_CurrentPosition(out at); } catch (COMException) { } return at; }
        string Renderer(string file)
        {
            if (Graph(Player(file)) is not { } graph) return "no graph";
            string said = "";
            graph.EnumFilters(out IEnumFilters all);
            var one = new IBaseFilter[1];
            while (all.Next(1, one, IntPtr.Zero) == 0)
            {
                one[0].QueryFilterInfo(out FilterInfo info);
                said += info.achName;
                if (info.pGraph != null) Marshal.ReleaseComObject(info.pGraph);
                if (one[0] is IQualProp quality) { quality.get_FramesDroppedInRenderer(out int dropped); quality.get_FramesDrawn(out int drawn); quality.get_AvgFrameRate(out int rate); quality.get_Jitter(out int jitter); said += $" [drawn {drawn}, dropped {dropped}, {rate / 100.0} a second, jitter {jitter} ms, picture format {KeyFormat(one[0])}]"; }
                if (one[0] is IKeyCodec codec && codec.GetValue(new Guid("f7db8a2f-4f48-4ee8-ae31-8b6ebe558ae2"), out object help) == 0) said += $" [card help {help}]";
                said += "; ";
                Marshal.ReleaseComObject(one[0]);
            }
            Marshal.ReleaseComObject(all);
            return said;
        }
        if (Environment.GetEnvironmentVariable("A141_BARE") is { Length: > 0 } bare) await KeyBare(Path.GetDirectoryName(list.Items[Enumerable.Range(0, list.Items.Count).First(i => list.Items[i].SubItems[1].Text.EndsWith("-k2.mp4"))].SubItems[1].Text[1..])!, bare);
        string root = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath));
        string[] ways = Environment.GetEnvironmentVariable("A141_WAYS")!.Split(','), picks = (Environment.GetEnvironmentVariable("A141_CLIPS") ?? "k1,orig").Split(',', StringSplitOptions.RemoveEmptyEntries), many = (Environment.GetEnvironmentVariable("A141_MANY") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
        int Row(string file) => Enumerable.Range(0, list.Items.Count).First(i => list.Items[i].SubItems[1].Text.EndsWith(file, StringComparison.OrdinalIgnoreCase));
        string[] titles = ["27년신년카운트다운", "추억의영상"];
        await Select(0);
        byte[] desktop = KeyPicture(); // (no show yet)
        Call(form, "PreviewItemToLive");
        await Until(() => Gf.Show.Running, 30_000);
        await Settle(3000);
        async Task Plays(string[] picks, string[] ways)
        {
        foreach (int row in picks.SelectMany(kind => titles.Select(title => Row($"{title}-{kind}.mp4"))))
        {
            string file = list.Items[row].SubItems[1].Text[1..], name = Path.GetFileNameWithoutExtension(file);
            if (name.EndsWith("-k1") && ways.Contains("send"))
            {
                // What the clip shows at each tenth of a second: held there and moved (every picture is a key picture).
                await Select(row);
                Call(form, "PreviewItemToLive");
                await Until(() => Clock(file) > 0.3, 10_000);
                var graph = Graph(Player(file))!;
                ((IMediaControl)graph).Pause();
                using var pictures = File.Create($"{root}-{name}-ref.raw");
                for (int tenth = 0; tenth <= 200; tenth++)
                {
                    ((IMediaPosition)graph).put_CurrentPosition(tenth / 10.0);
                    ((IMediaControl)graph).GetState(1000, out _);
                    await Settle(60);
                    pictures.Write(KeyPicture());
                }
                Log("A141KEY", $"NOTE reference of {name} written, {Gf.OutputScreen.Bounds}");
                await Select(0);
                Call(form, "PreviewItemToLive");
                await Settle(1500);
            }
            double seconds = double.Parse(Environment.GetEnvironmentVariable("A141_SECONDS") ?? "17");
            foreach (string way in ways)
            for (int play = 1; play <= 6; play++)
            {
                bool quiet = play == 6; // (the machine's load without the reading of the screen)
                await Select(row);
                if (way == "strip") { Call(form, "PreviewItemToLive"); await Settle(2000); }
                string before = Player(file) is { } there ? $"{there.ClipState} at {Clock(file):0.00}" : "not loaded";
                var clocks = new List<(double T, double At)>();
                var pictures = new List<(double T, byte[] Picture)>();
                var watch = Stopwatch.StartNew();
                bool stop = false;
                var reader = new Thread(() => { while (!Volatile.Read(ref stop)) { double t = watch.Elapsed.TotalMilliseconds; pictures.Add((t, KeyPicture())); Thread.Sleep(5); } }) { IsBackground = true };
                var load = Process.GetCurrentProcess().TotalProcessorTime;
                if (!quiet) reader.Start();
                await Settle(200);
                double started = watch.Elapsed.TotalMilliseconds;
                if (way == "send") Call(form, "PreviewItemToLive");
                else if (way == "strip") Call(form, "StripPlayOrPause");
                else Call(form, "CMenuWorship_PlayOnOutput_Click", form, EventArgs.Empty);
                double back = watch.Elapsed.TotalMilliseconds;
                while (watch.Elapsed.TotalMilliseconds < started + seconds * 1000) { clocks.Add((watch.Elapsed.TotalMilliseconds, Clock(file))); await Task.Delay(40); }
                Volatile.Write(ref stop, true);
                if (!quiet) reader.Join(3000);
                double cpu = (Process.GetCurrentProcess().TotalProcessorTime - load).TotalMilliseconds / watch.Elapsed.TotalMilliseconds;
                string renderer = Renderer(file);
                using (var end = ScreenShot(Gf.OutputScreen.Bounds, $"key-{name}-{way}-{play}")) { }
                if (!quiet)
                {
                    using (var raw = File.Create($"{root}-{name}-{way}-{play}.raw")) foreach (var p in pictures) raw.Write(p.Picture);
                    File.WriteAllLines($"{root}-{name}-{way}-{play}.txt", [$"start {started:0.0}", .. pictures.Select(p => $"p {p.T:0.0}"), .. clocks.Select(c => $"c {c.T:0.0} {c.At:0.000}")]);
                }
                Log("A141KEY", $"NOTE {name}, {way}, {play}{(quiet ? " (screen not read)" : "")}: before [{before}], call {back - started:0} ms, {pictures.Count} pictures read, CPU {cpu * 100:0} % of one core (of {Environment.ProcessorCount}), {renderer}");
                await Select(0);
                Call(form, "PreviewItemToLive");
                form.StopMediaPlayer();
                await Settle(1500);
            }
        }
        }
        await Plays(picks, ways);
        // How often a play has no picture at all (the clock runs, the renderer draws nothing), and what brings it back.
        // (of the live player and the app's own, the one that draws)
        int Drawn(string file) => new[] { Field<FrmLaunchShow>(form, "LiveShow")?.MediaPlayer, Field<FrmLaunchMediaPlayer>(form, "_mediaPlayerWindow") }
            .Where(p => p is { IsDisposed: false } && string.Equals(p.ClipFile, file, StringComparison.OrdinalIgnoreCase)).Select(p => DrawnOf(Graph(p))).DefaultIfEmpty(-1).Max();
        string State(string file)
        {
            if (Player(file) is not { } player || Graph(player) is not { } graph) return "no player";
            var window = (IVideoWindow)graph;
            window.get_Visible(out OABool visible);
            window.GetWindowPosition(out int left, out int top, out int width, out int height);
            ((IMediaControl)graph).GetState(0, out FilterState state);
            string over = "";
            for (var at = GetWindow(player.Handle, 0); at != 0 && over.Length < 600; at = GetWindow(at, 2))
                if (Native.IsWindowVisible(at) && KeyRect(at, out var r) && r.Left < Gf.OutputScreen.Bounds.Right && r.Right > Gf.OutputScreen.Bounds.Left) over += (at == player.Handle ? "PLAYER" : Native.ClassOf(at)) + " > ";
            return $"player window visible {player.Visible}, {player.Bounds}, {player.ClipState}; video window visible {visible}, {left},{top} {width}x{height}; graph {state}, clock {Clock(file):0.00}; {Renderer(file)} windows: {over}";
        }
        string Seen() => string.Join(" | ", new[] { "_stripTitle", "_stripSource", "_stripStatus" }.Select(n => $"{n}='{Field<Control>(form, n)?.Text}'")) + $" strip visible {Field<Control>(form, "_stripStatus")?.Visible}; status bar '{string.Join(" / ", form.Controls.OfType<StatusStrip>().SelectMany(s => s.Items.Cast<ToolStripItem>()).Select(i => i.Text).Where(x => !string.IsNullOrEmpty(x)))}'";
        async Task<string> Brings(string file, Action play)
        {
            var watch = Stopwatch.StartNew();
            play();
            bool drew = await Until(() => Drawn(file) > 0 && Clock(file) > 0.02, 5000);
            double after = watch.Elapsed.TotalMilliseconds;
            await Settle(800);
            return $"{(drew ? "PICTURE" : "STILL NO PICTURE")} after {after:0} ms, drawn {Drawn(file)}, clock {Clock(file):0.00}";
        }
        foreach (string spec in many)
        {
            // <end of the row's file name>:<send|output>:<plays>
            string[] part = spec.Split(':');
            string way = part[1];
            int row = Row(part[0]), blank = 0, late = 0, played = 0, plays = int.Parse(part[2]);
            string file = list.Items[row].SubItems[1].Text[1..], name = Path.GetFileNameWithoutExtension(file);
            void Start() { if (way == "send") Call(form, "PreviewItemToLive"); else Call(form, "CMenuWorship_PlayOnOutput_Click", form, EventArgs.Empty); }
            void Stop() { if (way == "send") Field<FrmLaunchShow>(form, "LiveShow")!.StopLiveVideo(); else form.StopMediaPlayer(); }
            // "pause": paused longer than libVLC waits for room for a picture (1 s), played on, paused and closed at once. Its decoder gives up
            // no picture: each one given up is lost, and those after it are damaged until the next key picture.
            if (way == "pause")
            {
                int given = 0, vlcs = 0;
                void Told(object sender, LibVLCSharp.Shared.LogEventArgs e) { if (e.Message.Contains("picture allocation failed")) Interlocked.Increment(ref given); }
                VlcClip.Library!.Log += Told;
                for (int play = 0; play < plays; play++)
                {
                    await Select(row);
                    Call(form, "PreviewItemToLive");
                    await Until(() => Clock(file) > 0.3, 8000);
                    await Settle(1000);
                    var clip = Player(file)!;
                    if (Field<DShowLib>(clip, "DShowPlayer")!.IsVlc) vlcs++;
                    clip.PausePlayOrRestart();
                    await Settle(2000);
                    clip.PausePlayOrRestart();
                    await Settle(1500);
                    clip.PausePlayOrRestart();
                    await Settle(100);
                    await Select(0);
                    Call(form, "PreviewItemToLive");
                    await Settle(1500);
                }
                VlcClip.Library.Log -= Told;
                Log("A141KEY", $"{(given == 0 && vlcs == plays ? "PASS" : "FAIL")} {name}, pause: {given} pictures given up by libVLC's decoder in {plays} plays, {vlcs} by libVLC");
                continue;
            }
            // "steps": the 4th part's steps, then this row is chosen (what does the page name?) and started; what the output monitor shows then,
            // each 100 ms for 4 s. Steps, by ';': send=<row's file end>, pick=<the same, only chosen>, page (the page's play button), strip (the strip's),
            // wait=<ms>, end (to 2 s before the clip's end, and waited for). The last one is how this row is started: send or page.
            if (way == "steps")
            {
                string[] steps = part[3].Split(';');
                int wrongPage = 0, dark = 0;
                string now = "";
                async Task Step(string step)
                {
                    string[] s = step.Split('=');
                    if (s[0] is "send" or "pick" && s.Length > 1) { now = list.Items[Row(s[1])].SubItems[1].Text[1..]; await Select(Row(s[1])); }
                    if (s[0] == "send") Call(form, "PreviewItemToLive");
                    else if (s[0] == "page") Call(Field<Button>(form, "_mediaPlay")!, "OnClick", EventArgs.Empty);
                    else if (s[0] == "strip") Call(form, "StripPlayOrPause");
                    else if (s[0] == "wait") await Settle(int.Parse(s[1]));
                    else if (s[0] == "end") { Player(now)!.Seek(Player(now)!.ClipSeconds - 2); await Settle(3500); }
                }
                for (int play = 1; play <= plays; play++)
                {
                    foreach (string step in steps[..^1]) await Step(step);
                    await Select(row);
                    string page = Field<Control>(form, "_mediaFile")!.Text, state = Field<Control>(form, "_mediaStatus")!.Text;
                    bool wrong = !string.Equals(page, file, StringComparison.OrdinalIgnoreCase);
                    if (wrong) wrongPage++;
                    byte[] old = KeyPicture();
                    var watch = Stopwatch.StartNew();
                    await Step(steps[^1]);
                    double sent = watch.Elapsed.TotalMilliseconds;
                    var line = new List<string>();
                    int darks = 0, olds = 0;
                    while (watch.ElapsedMilliseconds < 4000)
                    {
                        byte[] seen = KeyPicture();
                        double light = seen.Average(b => (double)b);
                        bool same = Enumerable.Range(0, seen.Length).Sum(i => (long)Math.Abs(seen[i] - old[i])) < seen.Length;
                        if (watch.ElapsedMilliseconds > 1500) { if (light < 3) darks++; else if (same) olds++; }
                        line.Add($"{light:0}{(same ? "=" : "")}");
                        await Settle(100);
                    }
                    bool bad = darks + olds > 0;
                    if (bad) dark++;
                    string by = Player(file) is { } player ? Field<DShowLib>(player, "DShowPlayer")!.IsVlc ? "libVLC" : "DirectShow" : "no player";
                    Log("A141KEY", $"NOTE {name} after {part[3]}, play {play}: page named '{Path.GetFileName(page)}' ({state}); {(bad ? "DARK OR OLD PICTURE" : "right")}; by {by}, start took {sent:0} ms, {Player(file)?.ClipState}, clock {Clock(file):0.00}; light [{string.Join(' ', line)}]");
                    if (bad || play == 1)
                    {
                        using (ScreenShot(Gf.OutputScreen.Bounds, $"steps-{name}-{Array.IndexOf(many, spec)}-{play}")) { }
                        using (ScreenShot(Screen.PrimaryScreen!.Bounds, $"steps-{name}-{Array.IndexOf(many, spec)}-{play}-operator")) { }
                        Log("A141KEY", $"NOTE operator: {Seen()}");
                    }
                    await Select(0);
                    Call(form, "PreviewItemToLive");
                    form.StopMediaPlayer();
                    await Settle(700);
                }
                Log("A141KEY", $"{(wrongPage + dark == 0 ? "PASS" : "FAIL")} {name} after {part[3]}: the page named another clip in {wrongPage} of {plays}, the output was dark or stood on the old picture in {dark}");
                continue;
            }
            // "mute": what the speakers' device plays (its own meter) of a clip that is muted and unmuted, and of one sent muted from the page.
            if (way == "mute")
            {
                using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
                async Task<float> Peak(int wait = 500)
                {
                    await Settle(wait);
                    using var speakers = devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
                    float peak = 0;
                    for (int i = 0; i < 60; i++, await Task.Delay(20)) peak = Math.Max(peak, speakers.AudioMeterInformation.MasterPeakValue);
                    return peak;
                }
                void Mute() => Call(Field<FrmLaunchShow>(form, "LiveShow")!, "ToggleLiveVideoMute"); // (the button's own)
                string Player2() => Player(file) is { } p ? $"{(Field<DShowLib>(p, "DShowPlayer")!.IsVlc ? "libVLC" : "DirectShow")} {p.ClipState} muted {p.ClipMuted}" : "none";
                async Task Send() { Call(form, "PreviewItemToLive"); await Until(() => Clock(file) > 0.3, 8000); }
                float still = await Peak();
                await Select(row);
                await Send();
                float open = await Peak(); string first = Player2();
                Mute(); float muted = await Peak(); string second = Player2();
                Mute(); float again = await Peak(); string third = Player2();
                Log("A141KEY", $"{(open > 0.001 && open > still * 5 && muted < open / 50 && again > open / 5 ? "PASS" : "FAIL")} {name}, mute: nothing played {still:0.00000}; plays {open:0.00000} ({first}); muted {muted:0.00000} ({second}); unmuted {again:0.00000} ({third})");
                await Select(0); Call(form, "PreviewItemToLive"); await Settle(800); await Select(row);
                Field<Axicultus.Module.SongFormat>(form, "_mediaOptions")!.MediaMute = 1; // (the page's button before the send)
                await Send();
                muted = await Peak(); second = Player2(); Mute(); again = await Peak(); third = Player2();
                Log("A141KEY", $"{(muted < open / 50 && again > open / 5 ? "PASS" : "FAIL")} {name}, sent muted: {muted:0.00000} ({second}); unmuted {again:0.00000} ({third})");
                // Its end: it is played again for its first picture, and nothing of that may be heard.
                if (Player(file) is { } ending)
                {
                    ending.Seek(ending.ClipSeconds - 1);
                    bool over = await Until(() => ending.ClipState == PlayState.Stopped, 8000);
                    float after = await Peak(100); // (what the device still held of the clip is out)
                    Log("A141KEY", $"{(over && after < open / 50 ? "PASS" : "FAIL")} {name}, after its end: {after:0.00000}; end seen {over}, {Player2()}");
                }
                // Muted, it goes to DirectShow: nothing of it is heard while the graph is opened and run (read beside this thread, which is held).
                await Select(0); Call(form, "PreviewItemToLive"); await Settle(800); await Select(row);
                Field<Axicultus.Module.SongFormat>(form, "_mediaOptions")!.MediaMute = 1;
                await Send();
                await Settle(700);
                var held2 = Field<DShowLib>(Player(file)!, "DShowPlayer")!;
                bool was = held2.IsVlc, done2 = false;
                float loudest = 0;
                int readings = 0;
                var ear = new Thread(() =>
                {
                    using var own = new NAudio.CoreAudioApi.MMDeviceEnumerator();
                    using var speakers = own.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
                    for (; !Volatile.Read(ref done2); Thread.Sleep(3), readings++) loudest = Math.Max(loudest, speakers.AudioMeterInformation.MasterPeakValue);
                }) { IsBackground = true };
                ear.Start();
                Call(held2, "GoOnWithoutVlc", 0.0); // (from its start: the countdown's first beat is there)
                await Settle(1500);
                Volatile.Write(ref done2, true);
                ear.Join(1000);
                second = Player2(); Mute(); again = await Peak();
                Log("A141KEY", $"{(was && !held2.IsVlc && readings > 100 && loudest < open / 50 && again > open / 5 ? "PASS" : "FAIL")} {name}, muted on its way to DirectShow: loudest {loudest:0.00000} in {readings} readings ({second}); unmuted {again:0.00000}");
                await Select(0); Call(form, "PreviewItemToLive"); await Settle(800);
                continue;
            }
            // "next": the next item sent 0.2 s after the clip's end, while libVLC still stops it. (A fault here ends the program.)
            if (way == "next")
            {
                int ends = 0, vlcs = 0;
                for (int play = 1; play <= plays; play++)
                {
                    await Select(row);
                    Call(form, "PreviewItemToLive");
                    await Until(() => Clock(file) > 0.3, 8000);
                    if (Player(file) is not { } clip) continue;
                    if (Field<DShowLib>(clip, "DShowPlayer")!.IsVlc) vlcs++;
                    list.SelectedItems.Clear(); list.Items[0].Selected = list.Items[0].Focused = true; Call(form, "WorshipListIndexChanged"); await Settle(300);
                    clip.Seek(clip.ClipSeconds - 1);
                    if (await Until(() => clip.ClipState == PlayState.Stopped, 8000)) ends++;
                    await Task.Delay(200);
                    Call(form, "PreviewItemToLive");
                    await Settle(600);
                }
                Log("A141KEY", $"{(ends == plays && vlcs == plays ? "PASS" : "FAIL")} {name}, next: {plays} times the next item 0.2 s after the end; {ends} ends seen, {vlcs} by libVLC; the program goes on");
                continue;
            }
            // "leak": one process, clip after clip (this row's and the countdown's k2 in turn), and what the process holds after every ten.
            if (way == "leak")
            {
                using var self = Process.GetCurrentProcess();
                int ends = 0, vlcs = 0, open = 0;
                void Row10(int sends)
                {
                    GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); // (what is only not collected yet is no leak)
                    self.Refresh();
                    Log("A141KEY", $"NOTE leak;{sends};{self.PrivateMemorySize64};{self.WorkingSet64};{self.HandleCount};{self.Threads.Count};{GetGuiResources(self.Handle, 0)};{GetGuiResources(self.Handle, 1)};{GC.GetTotalMemory(false)};{ends};{vlcs};{open}");
                    Log("A141KEY", $"NOTE handles;{sends};{string.Join(" ", HandleKinds().GroupBy(h => h).OrderByDescending(g => g.Count()).Take(12).Select(g => $"{g.Key}={g.Count()}"))}");
                }
                int[] turn = [row, Row($"{titles[0]}-k2.mp4")];
                Row10(0);
                for (int play = 1; play <= plays; play++)
                {
                    int at = turn[play % 2];
                    string sent = list.Items[at].SubItems[1].Text[1..];
                    await Select(at);
                    Call(form, "PreviewItemToLive");
                    if (!await Until(() => Clock(sent) > 0.3, 8000)) open++; // (never played)
                    await Settle(2000);
                    if (Player(sent) is { } clip)
                    {
                        if (Field<DShowLib>(clip, "DShowPlayer")!.IsVlc) vlcs++;
                        if (play % 20 is 5 or 14) // (each of the two clips to its end)
                        {
                            clip.Seek(clip.ClipSeconds - 1);
                            if (await Until(() => clip.ClipState == PlayState.Stopped, 8000)) ends++;
                        }
                    }
                    if (play % 10 == 0) Row10(play);
                }
                await Select(0);
                Call(form, "PreviewItemToLive");
                await Settle(3000);
                Row10(plays + 1); // (no clip open)
                continue;
            }
            // "loop": what the output monitor shows from the clip's end into its next round, by its pixels. DirectShow plays it; with a 4th
            // part libVLC does: "saved", the row has repeat; "page", repeat set on the page before the send; "on", switched on while it plays;
            // "place", saved and begun at 20 s; "off", saved and switched off in the last round, which then has to end. A 5th part is what the
            // clip itself has at its repeat, in ms: "<dark pictures>/<sound under 0.01 before its first beat>"; its own fade is no fault.
            if (way == "loop")
            {
                static double Apart(byte[] a, byte[] b) { long sum = 0; for (int i = 0; i < a.Length; i++) sum += Math.Abs(a[i] - b[i]); return (double)sum / a.Length; }
                string repeat = part.Length > 3 ? part[3] : "";
                if (repeat is "saved" or "place" or "off") row = Enumerable.Range(0, list.Items.Count).Last(i => list.Items[i].SubItems[1].Text[1..] == file); // (KeyRows)
                await Select(row);
                if (repeat == "page") Field<Axicultus.Module.SongFormat>(form, "_mediaOptions")!.MediaRepeat = 1; // (the page's button)
                if (repeat == "place") SetField(form, "_mediaStart", 20.0);
                Call(form, "PreviewItemToLive");
                await Until(() => Clock(file) > 0.3, 15_000);
                await Settle(1000);
                var clip = Field<DShowLib>(Player(file)!, "DShowPlayer")!;
                if (repeat == "" && clip.IsVlc) Call(clip, "GoOnWithoutVlc", clip.GetExactPosition());
                if (repeat is "" or "on") Player(file)!.ToggleRepeat();
                int rightRounds = 0;
                Log("A141KEY", $"NOTE {name}, loop ({repeat}): sent with repeat {Gf.LiveItem.Format.MediaRepeat}, rotation {Gf.LiveItem.RotateStyle}/{Gf.LiveItem.RotateTotal}, restart {Gf.Show.RestartCurrentItem}; the page's {Field<Axicultus.Module.SongFormat>(form, "_mediaOptions")!.MediaRepeat}, the clip repeats {clip.LoopClip}");
                for (int round = 1; round <= plays; round++)
                {
                    bool ending = repeat == "off" && round == plays;
                    if (ending) Player(file)!.ToggleRepeat();
                    clip.SetCurrentPosition(Math.Max(1, clip.GetClipDuration() - (KeyLate(file) > 3000 ? 9 : 4)));
                    await Settle(300);
                    var watch = Stopwatch.StartNew();
                    var seen = new List<(double T, byte[] Picture)>();
                    var beats = new List<double>(); // (when the speakers' meter jumps)
                    var peaks = new List<(double T, float Peak)>();
                    bool stop = false, vlc = clip.IsVlc;
                    double last = Clock(file), wrap = -1, looked = 0, held = 0;
                    // (beside this thread, which the program may hold while it opens the clip anew)
                    var reader = new Thread(() =>
                    {
                        using var devices = new NAudio.CoreAudioApi.MMDeviceEnumerator();
                        using var speakers = devices.GetDefaultAudioEndpoint(NAudio.CoreAudioApi.DataFlow.Render, NAudio.CoreAudioApi.Role.Multimedia);
                        for (float before = 1; !Volatile.Read(ref stop); Thread.Sleep(5))
                        {
                            double t = watch.Elapsed.TotalMilliseconds;
                            seen.Add((t, KeyPicture()));
                            float peak = speakers.AudioMeterInformation.MasterPeakValue;
                            peaks.Add((watch.Elapsed.TotalMilliseconds, peak));
                            if (peak > 0.1 && before < 0.05) beats.Add(t);
                            before = peak;
                        }
                    }) { IsBackground = true };
                    reader.Start();
                    while (watch.ElapsedMilliseconds < (wrap < 0 ? 15_000 : wrap + KeyLate(file)))
                    {
                        double at = Clock(file);
                        if (wrap < 0 && at < last - 1) wrap = watch.Elapsed.TotalMilliseconds;
                        last = at;
                        held = Math.Max(held, watch.Elapsed.TotalMilliseconds - looked);
                        looked = watch.Elapsed.TotalMilliseconds;
                        await Task.Delay(15);
                    }
                    Volatile.Write(ref stop, true);
                    reader.Join(3000);
                    if (wrap < 0) { Log("A141KEY", $"NOTE {name}, loop {round}: no new round seen, clock {last:0.00}"); break; }
                    // Stretches of 100 ms and more in which nothing changes, and what stands there.
                    var none = new byte[KeyW * KeyH * 3];
                    var end = seen.Last(s => s.T <= wrap - held && Apart(s.Picture, none) >= 3).Picture;
                    var said = new List<string>();
                    int from = 0;
                    for (int i = 1; i <= seen.Count; i++)
                    {
                        if (i < seen.Count && Apart(seen[i].Picture, seen[i - 1].Picture) <= 0.05) continue;
                        double begins = seen[from].T - wrap, lasts = seen[i - 1].T - seen[from].T;
                        if (lasts >= 100 && begins + lasts > -1000)
                        {
                            byte[] still = seen[from].Picture;
                            double light = Apart(still, none), toEnd = Apart(still, end), toNext = i < seen.Count ? Apart(still, seen[i].Picture) : -1;
                            said.Add($"{(light < 3 ? "BLACK" : toEnd < 1 ? "the end's picture" : "another picture")} stands from {begins:0} for {lasts:0} ms (light {light:0.0}, from the end's {toEnd:0.0}, from the next {toNext:0.0})");
                        }
                        from = i;
                    }
                    Log("A141KEY", $"NOTE {name}, loop {round}{(repeat == "" ? "" : $" ({repeat})")}, {(vlc ? "libVLC" : "DirectShow")} to {(clip.IsVlc ? "libVLC" : "DirectShow")}: {seen.Count} readings, the program held for {held:0} ms at most, sound jumps at {string.Join(" ", beats.Where(b => Math.Abs(b - wrap) < 2600).Select(b => $"{b - wrap:0}"))}, {seen.Count(s => Apart(s.Picture, none) < 3)} black, {seen.Count(s => Apart(s.Picture, desktop) < 1)} the desktop; ms from the new round: {(said.Count == 0 ? "nothing stood 100 ms" : string.Join("; ", said))}");
                    // Judged by what was seen and heard alone: dark or bare for how long, when the picture and the sound came again after the clock.
                    double dark = 0, since = -1, gap = 0;
                    for (int i = 0; i < seen.Count; i++)
                    {
                        if (i > 0 && Math.Abs(seen[i].T - wrap) < 2000) gap = Math.Max(gap, seen[i].T - seen[i - 1].T);
                        if (seen[i].T < wrap - 1000) continue;
                        if (Apart(seen[i].Picture, none) >= 3 && Apart(seen[i].Picture, desktop!) >= 1) { since = -1; continue; }
                        if (since < 0) since = seen[i].T;
                        dark = Math.Max(dark, seen[i].T - since);
                    }
                    if (ending)
                    {
                        // It has to stand on its first picture (not a dark one in these clips), silent from the round on.
                        double loudest = peaks.Where(p => p.T > wrap - 200).Select(p => p.Peak).DefaultIfEmpty(9).Max(), lightThen = Apart(seen[^1].Picture, none);
                        double stands = seen[Enumerable.Range(1, seen.Count - 1).LastOrDefault(i => Apart(seen[i].Picture, seen[i - 1].Picture) > 0.05)].T - wrap;
                        bool readWell = gap is > 0 and < 100 && peaks.Any(p => p.T < wrap - 200 && p.Peak > 0.1);
                        bool ended = Player(file)?.ClipState == PlayState.Stopped && !clip.LoopClip && clip.IsVlc && Clock(file) < 0.01 && loudest < 0.01 && stands < 500 && lightThen >= 3 && Apart(seen[^1].Picture, desktop!) >= 1;
                        if (readWell && ended) rightRounds++;
                        Log("A141KEY", $"NOTE {name}, loop {round} (off): {(!readWell ? "NOT MEASURED" : ended ? "RIGHT" : "NOT RIGHT")}; {Player(file)?.ClipState}, repeats {clip.LoopClip}, place {Clock(file):0.00}; loudest from the new round on {loudest:0.0000}, heard last at {peaks.Where(p => p.Peak > 0.001).Select(p => p.T - wrap).DefaultIfEmpty(-9999).Max():0} ms; the picture stands from {stands:0} ms, light {lightThen:0.0}; readings at most {gap:0} ms apart");
                        using (ScreenShot(Gf.OutputScreen.Bounds, $"loop-off-{name}")) { }
                        break;
                    }
                    var moves = Enumerable.Range(1, seen.Count - 1).Where(i => seen[i].T > wrap && Apart(seen[i].Picture, seen[i - 1].Picture) > 0.05).Select(i => seen[i].T - wrap).ToList();
                    if (repeat != "")
                    {
                        // By the pixels and the meter; where to look is by the program's place.
                        string[] own = part.Length > 4 ? part[4].Split('/') : [];
                        double ownDark = own.Length > 0 ? double.Parse(own[0]) : 0, ownQuiet = own.Length > 1 ? double.Parse(own[1]) : -1;
                        var near = seen.Where(s => s.T > wrap - 1200 && s.T < wrap + 1200).ToList();
                        // The longest time without a lit picture that moves, from the last one to the next, and all dark times together.
                        double still = 0, black = 0, lit = near[0].T, step = near[0].T;
                        int changes = 0;
                        for (int i = 1; i < near.Count; i++)
                        {
                            if (Apart(near[i].Picture, none) < 3) continue;
                            if (Apart(near[i - 1].Picture, none) < 3) black += near[i].T - lit;
                            lit = near[i].T;
                            if (Apart(near[i].Picture, near[i - 1].Picture) <= 0.05) continue;
                            changes++;
                            still = Math.Max(still, near[i].T - step);
                            step = near[i].T;
                        }
                        (still, black) = (Math.Max(still, near[^1].T - step), black + near[^1].T - lit);
                        int uncovered = seen.Count(s => Apart(s.Picture, desktop!) < 1);
                        double beat = beats.Where(b => b > wrap - 600).DefaultIfEmpty(-99999).First(), second = beats.Where(b => b > beat).DefaultIfEmpty(-99999).First();
                        double quiet = beat - peaks.Where(p => p.T < beat - 20 && p.Peak >= 0.01).Select(p => p.T).DefaultIfEmpty(-99999).Last();
                        bool sees = gap is > 0 and < 100 && clip.LoopClip && vlc && clip.IsVlc && near.Count > 30 && changes > 10 && (ownDark == 0 || black > 0);
                        bool hears = beat > -99999 && second > -99999 && quiet < 90000;
                        bool sound = ownQuiet < 0 || (hears && Math.Abs(quiet - ownQuiet) <= 300 && Math.Abs(second - beat - 1000) <= 300);
                        bool fine = sees && (ownQuiet < 0 || hears) && black < ownDark + 100 && still < ownDark + 300 && uncovered == 0 && sound;
                        if (fine) rightRounds++;
                        Log("A141KEY", $"NOTE {name}, loop {round} ({repeat}): {(fine ? "RIGHT" : sees && (ownQuiet < 0 || hears) ? "NOT RIGHT" : "NOT MEASURED")}; dark for {black:0} ms in all at most (its own {ownDark:0}), no lit picture moved for {still:0}, desktop {uncovered}; {(ownQuiet < 0 ? "sound not judged" : $"quiet for {quiet:0} before its first beat (its own {ownQuiet:0}), the next beat after {second - beat:0}")}; {changes} changes, readings at most {gap:0} ms apart");
                        continue;
                    }
                    double moved = moves.Where(m => moves.Count(n => n >= m && n < m + 500) >= 5).DefaultIfEmpty(99999).First(); // (and goes on moving)
                    double heard = beats.Select(b => b - wrap).Where(b => b > -400).DefaultIfEmpty(99999).First();
                    bool measured = gap is > 0 and < 100 && clip.LoopClip && !vlc && !clip.IsVlc;
                    bool good = measured && dark < 100 && moved < 300 && heard < 300;
                    if (good) rightRounds++;
                    // (the clip's own light on its way: a clip that fades to black is dark at its end without any fault)
                    Log("A141KEY", $"NOTE {name}, loop {round}: light by ms from the new round: {string.Join(" ", seen.Where(s => s.T > wrap - 1000 && s.T < wrap + 400).Select(s => $"{s.T - wrap:0}={Apart(s.Picture, none):0.0}"))}");
                    Log("A141KEY", $"NOTE {name}, loop {round}: {(good ? "RIGHT" : measured ? "NOT RIGHT" : "NOT MEASURED")}; black or desktop {dark:0} ms, moves on at {moved:0}, sound at {heard:0}; readings at most {gap:0} ms apart, repeat {clip.LoopClip}");
                }
                Log("A141KEY", $"NOTE {name}, loop ({(repeat == "" ? "DirectShow" : repeat)}): {rightRounds} rounds right of {plays} asked for");
                if (clip.LoopClip) Player(file)!.ToggleRepeat();
                await Select(0);
                Call(form, "PreviewItemToLive");
                await Settle(500);
                continue;
            }
            var starts = new List<double>();
            // "see": sent, and judged by the pixels of the output monitor alone.
            int direct = 0, done = 0;
            for (int play = 1; way == "see" && play <= plays; play++)
            {
                await Select(row);
                byte[] before = KeyPicture();
                var call = Stopwatch.StartNew();
                Call(form, "PreviewItemToLive");
                double sent = call.Elapsed.TotalMilliseconds;
                var (first, changes, black, bareSeen) = await KeyLook(before, KeyLate(file), 1500, desktop);
                done++;
                bool vlc = Player(file) is { } player && Field<DShowLib>(player, "DShowPlayer")!.IsVlc;
                bool right = first >= 0 && sent + first < 1500 && changes >= 10 && black == 0 && bareSeen == 0;
                if (!vlc) direct++;
                if (first < 0) blank++; else if (!right) late++;
                starts.Add(first < 0 ? 99999 : sent + first);
                Log("A141KEY", $"NOTE {name}, see, play {play}: {(first < 0 ? "NO PICTURE" : right ? "right" : "NOT RIGHT")}; by {(vlc ? "libVLC" : "DirectShow")}, send took {sent:0} ms, picture {sent + first:0} ms after it, {changes} changes in its first second, black for {black:0} ms, desktop in {bareSeen} samples, clock {Clock(file):0.00}");
                if (!right || play == 1) using (ScreenShot(Gf.OutputScreen.Bounds, $"see-{name}-{play}")) { }
                if (!right || !vlc) Log("A141KEY", $"NOTE operator: {Seen()}");
                if (first < 0 || black > 1000 || bareSeen > 0) { Log("A141KEY", "NOTE stopped: a fault the audience would see"); break; }
                await Select(0);
                Call(form, "PreviewItemToLive");
                await Settle(800);
            }
            if (way == "see")
            {
                starts.Sort();
                Log("A141KEY", $"NOTE {name}, see: NO PICTURE in {blank} of {done} plays, not right in {late}, right in {done - blank - late}, by DirectShow {direct}; the picture came after {starts[0]:0} to {starts[^1]:0} ms, middle {starts[starts.Count / 2]:0}");
                continue;
            }
            for (int play = 1; play <= plays; play++)
            {
                await Select(row);
                var watch = Stopwatch.StartNew();
                Start();
                bool ran = await Until(() => Clock(file) > 0.02, 15_000);
                double start = watch.Elapsed.TotalMilliseconds;
                starts.Add(start);
                await Settle(1000);
                played++;
                double clock = Clock(file);
                int drawn = Drawn(file);
                double pictures = 30;
                if (Graph(Player(file)) is IBasicVideo basic && basic.get_AvgTimePerFrame(out double each) == 0 && each > 0) pictures = Math.Min(30, 1 / each); // (now and then 60 is said of a clip of 30)
                bool whole = drawn >= clock * pictures * 0.8 - 2; // (every picture since its start, not only those after its next key picture)
                if (played % 20 == 0) Log("A141KEY", $"NOTE {name}, {way}: {played} plays, {blank} without a picture, {late} late");
                if (!whole || drawn <= 0 || start >= 1500)
                {
                    // Late: a picture within 3 s of the start. None: still nothing then.
                    bool none = drawn <= 0 && !await Until(() => Drawn(file) > 0, KeyLate(file) - 1000);
                    double first = watch.Elapsed.TotalMilliseconds - start;
                    if (none) blank++; else if (!whole) late++;
                    Log("A141KEY", $"NOTE {name}, {way}, play {play}: {(none ? $"NO PICTURE in {KeyLate(file) / 1000} s" : whole ? "SLOW START" : drawn > 0 ? "LATE, first picture within the first second" : $"LATE, first picture after {first:0} ms")}, clock ran {ran} after {start:0} ms, drawn {drawn} at {clock:0.00} of {pictures:0} a second; {State(file)}");
                    Log("A141KEY", $"NOTE operator: {Seen()}");
                    using (ScreenShot(Gf.OutputScreen.Bounds, $"blank-{name}-{way}-{play}")) { }
                    using (ScreenShot(Screen.PrimaryScreen!.Bounds, $"blank-{name}-{way}-{play}-operator")) { }
                    await Settle(3000);
                    Log("A141KEY", $"NOTE 3 s later: {State(file)}");
                    if (none && Drawn(file) <= 0)
                    {
                        // By turns: a second send as it stands, or Stop and then Play.
                        if (way == "send" && blank % 3 == 2) Log("A141KEY", $"NOTE \"play on the output monitor\": {await Brings(file, () => Call(form, "CMenuWorship_PlayOnOutput_Click", form, EventArgs.Empty))}");
                        else if (way == "send" && blank % 3 == 0)
                        {
                            await Select(0); Call(form, "PreviewItemToLive"); await Select(row);
                            Log("A141KEY", $"NOTE another row sent, then this one: {await Brings(file, Start)}");
                        }
                        else if (blank % 2 == 0) Log("A141KEY", $"NOTE a second {way}: {await Brings(file, Start)}");
                        else Log("A141KEY", $"NOTE Stop, then Play: {await Brings(file, () => { Stop(); if (way == "send") Call(form, "StripPlayOrPause"); else Start(); })}");
                        using (ScreenShot(Gf.OutputScreen.Bounds, $"blank-{name}-{way}-{play}-again")) { }
                    }
                }
                await Select(0);
                Call(form, "PreviewItemToLive");
                form.StopMediaPlayer();
                await Settle(500);
            }
            starts.Sort();
            Log("A141KEY", $"NOTE {name}, {way}: NO PICTURE in {blank} of {played} plays, late in {late}, right from its start in {played - blank - late}; the clock ran after {starts[0]:0} to {starts[^1]:0} ms, middle {starts[starts.Count / 2]:0}");
        }
        await Plays((Environment.GetEnvironmentVariable("A141_LATER") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries), ["send", "output"]);
    }
}
