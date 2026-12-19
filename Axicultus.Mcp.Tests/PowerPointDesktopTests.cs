using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using System.Windows.Media.Imaging;
using Axicultus.Module;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The server's PowerPoint on a private desktop (a089 task 3.0, design.md "서버의 PowerPoint는 보이지 않는 데스크톱에서
/// 돈다"): the helper, its protocol, its end, and the fallback to the normal desktop.</summary>
[Collection(PowerPointCollection.Name)]
public class PowerPointDesktopTests
{
    private readonly int[] atStart = PowerPointHost.Pids();

    private static PptxOperation SetText(int slide, uint shape, params string[] paragraphs) =>
        new("set_text", slide, shape, paragraphs.Select(p => JsonSerializer.SerializeToElement(p)).ToArray());

    private static (WriteRoot Root, PowerPointHost Host, string Deck) Sermon(Func<bool>? appRunning = null, TimeSpan? limit = null)
    {
        var root = new WriteRoot();
        var host = new PowerPointHost(() => OnAirMark.Exists(root.MarkName), appRunning: appRunning, limit: limit, privateDesktop: () => true, onAirMark: root.MarkName);
        root.Refit = new PowerPointRefit(host);
        string deck = root.Folder.File(@"주일예배\설교-주일오전.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        root.Recipe(deck);
        return (root, host, deck);
    }

    // Nothing of the call is left: its helper, the PowerPoint it reported, the server's desktops.
    private static void NothingOfOursLeft(PowerPointHost host, bool afterAKill = false)
    {
        Assert.True(host.WaitIdle(TimeSpan.FromSeconds(180)), "the helper did not end");
        if (host.LastHelper is int helper) Assert.False(Running(helper), $"helper {helper} left; {host.LastEnd}");
        if (host.LastStarted is int powerPoint) Assert.DoesNotContain(powerPoint, PowerPointHost.Pids());
        NoDesktopOfOursLeft(afterAKill);
    }

    // A closed desktop leaves the window station's list a moment later (seen: still listed right after CloseDesktop). After a
    // PowerPoint on it was killed (not quit), Windows keeps the closed desktop listed for about six minutes with nothing on it
    // (measured 2026-12-15: no window, no process of ours, no handle in any process this user can open; it went by itself
    // after ~6 min, like COM's clean-up of a dead process). A test that killed a PowerPoint (afterAKill) lets such an empty
    // desktop stay, named; later tests let those stay too. Any other desktop of the server must be gone.
    internal static void NoDesktopOfOursLeft(bool afterAKill = false)
    {
        var waited = Stopwatch.StartNew();
        List<string> ours;
        while ((ours = Ours()).Count > 0 && waited.Elapsed < TimeSpan.FromSeconds(30))
            Thread.Sleep(100);
        var kept = afterAKill ? ours.Where(Empty).ToList() : [];
        lock (KeptByWindows) KeptByWindows.UnionWith(kept);
        var left = ours.Except(kept).ToList();
        Assert.True(left.Count == 0, $"desktops left after {waited.ElapsedMilliseconds} ms: {string.Join(", ", left.Select(d => $"{d} (windows of processes {string.Join(",", WindowPids(d))})"))}");
        Console.WriteLine($"desktops of the server gone {waited.ElapsedMilliseconds} ms after the call's end{(kept.Count > 0 ? $"; kept listed by Windows with nothing on them after a killed PowerPoint: {string.Join(", ", kept)}" : "")}");
    }

    private static readonly HashSet<string> KeptByWindows = [];

    private static List<string> Ours()
    {
        lock (KeptByWindows)
            return [.. PowerPointHost.Desktops().Where(d => d.StartsWith(PowerPointHost.DesktopPrefix, StringComparison.Ordinal) && !(KeptByWindows.Contains(d) && Empty(d)))];
    }

    private static bool Empty(string desktop) => WindowPids(desktop) is [];

    private static int[] WindowPids(string name)
    {
        IntPtr desktop = OpenDesktopW(name, 0, false, 0x0001 | 0x0040);
        if (desktop == IntPtr.Zero) return [];
        try { return [.. PowerPointHost.DesktopWindows(desktop).Select(w => w.Pid).Distinct()]; }
        finally { PowerPointHost.CloseDesktop(desktop); }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenDesktopW(string name, int flags, bool inherit, uint access);

    private static bool Running(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }

    // Every 20 ms: the PowerPoint processes with a visible top-level window on the normal desktop (the test's).
    private sealed class WindowWatch : IDisposable
    {
        private readonly CancellationTokenSource stop = new();
        private readonly Task task;
        public ConcurrentBag<int> Shown { get; } = [];

        public WindowWatch() => task = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                foreach (int pid in PowerPointHost.Pids())
                    if (PowerPointHost.VisibleWindows(pid).Count > 0) Shown.Add(pid);
                Thread.Sleep(20);
            }
        });

        public void Dispose()
        {
            stop.Cancel();
            task.Wait();
        }
    }

    [PowerPointFact]
    public void RenderOnThePrivateDesktopGivesTheSamePicturesAsInTheServer()
    {
        using var folder = new TempFolder();
        string deck = folder.File("deck.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        var onDesktop = new PowerPointHost(() => false, privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
        var inServer = new PowerPointHost(() => false);
        try
        {
            var (helper, _) = RenderTools.Render(onDesktop, deck, "3,17");
            Assert.Equal(PowerPointHost.OnPrivateDesktopPath, helper.PowerPoint);
            NothingOfOursLeft(onDesktop);
            var (server, _) = RenderTools.Render(inServer, deck, "3,17");
            Assert.StartsWith("PowerPoint on the normal desktop", server.PowerPoint);
            Assert.True(inServer.WaitIdle(TimeSpan.FromSeconds(120)));
            foreach (var (a, b) in helper.Slides.Zip(server.Slides))
            {
                byte[] first = File.ReadAllBytes(a.Png), second = File.ReadAllBytes(b.Png);
                bool same = first.AsSpan().SequenceEqual(second);
                Console.WriteLine($"slide {a.Slide}: {(same ? "the same bytes" : "different bytes, pixels compared")}");
                if (!same) Assert.Equal(Pixels(first), Pixels(second));
            }
            Directory.Delete(helper.Folder, recursive: true);
            Directory.Delete(server.Folder, recursive: true);
        }
        finally
        {
            onDesktop.WaitIdle(TimeSpan.FromSeconds(180));
            inServer.WaitIdle(TimeSpan.FromSeconds(120));
        }
        Assert.Empty(PowerPointHost.Pids());
    }

    private static int[] Pixels(byte[] png)
    {
        var frame = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad), System.Windows.Media.PixelFormats.Bgra32, null, 0);
        var pixels = new int[frame.PixelWidth * frame.PixelHeight];
        frame.CopyPixels(pixels, frame.PixelWidth * 4, 0);
        return pixels;
    }

    // Started by hand (on the normal desktop) the helper does nothing: no PowerPoint, nothing on standard output.
    [Fact]
    public void TheHelperStartedByHandDoesNothing()
    {
        var before = PowerPointHost.Pids();
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Axicultus.Mcp.exe"), [PowerPointHost.HelperArgument])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var helper = Process.Start(info)!;
        helper.StandardInput.WriteLine("""{"job":"render","copy":"C:\\x.pptx","folder":"C:\\","onAirMark":"x"}""");
        helper.StandardInput.Close();
        var (output, error) = helper.ReadAllText(TimeSpan.FromSeconds(30));
        Assert.True(helper.WaitForExit(TimeSpan.FromSeconds(30)));
        Assert.Equal(2, helper.ExitCode);
        Assert.Equal("", output);
        Assert.Contains("does nothing", error);
        Assert.Equal(before, PowerPointHost.Pids());
    }

    private static (int Visible, int Presentations, int Windows) State(PowerPointClient client) =>
        client.Do(app => ((int)app.Visible, (int)app.Presentations.Count, (int)app.Windows.Count));

    // The first PowerPoint process that was not there before (the helper's, when the test starts nothing else).
    private static int NewPowerPoint(int[] before)
    {
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(60))
        {
            if (PowerPointHost.Pids().Except(before).FirstOrDefault() is int pid and > 0) return pid;
            Thread.Sleep(20);
        }
        throw new TimeoutException("no new PowerPoint within 60 s");
    }

    // Spec "앱을 켜 둔 채 구절 글상자를 고친다": a stand-in app holds a hidden PowerPoint with a deck open and an app runs; the
    // long verse is refitted on the private desktop to the values PowerPoint gives the same text typed with a window, no
    // PowerPoint window shows on the normal desktop at any moment, and the stand-in's PowerPoint is as it was.
    [PowerPointFact]
    public void AShrinkBoxIsRefittedOnThePrivateDesktopWhileAnAppHoldsAHiddenPowerPointWithADeckOpen()
    {
        var (root, host, deck) = Sermon(appRunning: () => true);
        using (root)
        {
            string standIn = root.Folder.File("stand-in.pptx");
            File.Copy(PowerPointTests.RealSermon, standIn);
            ShrinkFit fit;
            using (var client = new PowerPointClient())
            {
                try
                {
                    client.Open(standIn);
                    var state = State(client);
                    Assert.Equal((0, 1, 0), state);
                    using (var watch = new WindowWatch())
                    {
                        fit = Assert.Single(root.Tools.PptxEdit(deck, [SetText(17, PowerPointTests.VerseBox, PowerPointTests.LongVerse)]).Refitted!);
                        NothingOfOursLeft(host);
                        Assert.Empty(watch.Shown);
                    }
                    Assert.Equal(PowerPointHost.OnPrivateDesktopPath, fit.PowerPoint);
                    Assert.True(fit.FontScale is < 100000, $"fontScale {fit.FontScale}");
                    Assert.NotEqual(client.Pid, host.LastStarted);
                    Assert.DoesNotContain(host.LastStarted!.Value, atStart);
                    Assert.Equal(state, State(client));
                    Assert.True(client.Running);
                }
                finally { host.WaitIdle(TimeSpan.FromSeconds(180)); }
                Console.WriteLine(host.LastEnd);
                Assert.Contains("the server saw an app running: True", host.LastEnd); // the helper worked under the server's view (F5)
            }
            Assert.Empty(PowerPointHost.Pids());
            string control = root.Folder.File("control.pptx");
            File.Copy(PowerPointTests.RealSermon, control);
            var baseline = new PowerPointHost(() => false, appRunning: () => false);
            try { Assert.Equal(fit with { PowerPoint = null }, PowerPointTests.Control(baseline, control, 17, PowerPointTests.VerseBox, "normAutofit", PowerPointTests.LongVerse)); }
            finally { Assert.True(baseline.WaitIdle(TimeSpan.FromSeconds(120))); }
            Assert.Empty(PowerPointHost.Pids());
        }
    }

    // A program that starts PowerPoint on the normal desktop while the helper's PowerPoint runs gets a process of its own.
    [PowerPointFact]
    public void AClientOnTheNormalDesktopGetsAPowerPointOfItsOwnWhileTheHelpersRuns()
    {
        using var folder = new TempFolder();
        string deck = folder.File("deck.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        var host = new PowerPointHost(() => false, privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
        PowerPointClient? client = null;
        try
        {
            var render = Task.Run(() => RenderTools.Render(host, deck, null));
            int helpers = NewPowerPoint(atStart);
            client = new PowerPointClient();
            bool stillThere = PowerPointHost.Pids().Contains(helpers);
            var (result, _) = render.Result;
            Assert.Equal(19, result.Slides.Count);
            Assert.Equal(helpers, host.LastStarted);
            Assert.True(stillThere, "the helper's PowerPoint had ended before the client started its own");
            Assert.NotEqual(helpers, client.Pid);
            Directory.Delete(result.Folder, recursive: true);
            NothingOfOursLeft(host);
            Assert.True(client.Running);
        }
        finally
        {
            host.WaitIdle(TimeSpan.FromSeconds(180));
            client?.Dispose();
        }
        Assert.Empty(PowerPointHost.Pids());
    }

    // The time limit on the private desktop: the helper and its PowerPoint are ended, the answer names the desktop's windows
    // and says what to do; a PowerPoint on the normal desktop is not touched.
    [PowerPointFact]
    public void ACallPastTheLimitOnThePrivateDesktopEndsTheHelperAndItsPowerPointAndNamesTheWindows()
    {
        using var folder = new TempFolder();
        string deck = folder.File("deck.pptx");
        // 119 slides (drawn in about 12 s, measured 0.1 s a slide): the limit falls in the middle of the drawing.
        var (longer, _, _, _) = PptxEditor.Edit(deck, File.ReadAllBytes(PowerPointTests.RealSermon),
            [.. Enumerable.Repeat(new PptxOperation("duplicate_slide", 1, After: 1), 100)], new ShrinkRefitUnavailable());
        File.WriteAllBytes(deck, longer);
        var host = new PowerPointHost(() => false, limit: TimeSpan.FromSeconds(4), privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
        using (var client = new PowerPointClient())
        {
            try
            {
                var renders = Directory.Exists(RenderTools.RenderRoot) ? Directory.GetDirectories(RenderTools.RenderRoot, "render-*") : [];
                var refused = Assert.Throws<McpException>(() => RenderTools.Render(host, deck, null));
                Console.WriteLine(refused.Message);
                Assert.Contains("did not finish within 4 seconds on the server's private desktop", refused.Message);
                Assert.Contains($"the helper (process {host.LastHelper}) was ended", refused.Message);
                Assert.Matches(@"its PowerPoint \(process \d+\) was ended", refused.Message);
                Assert.Contains("Windows on that desktop: none visible (hidden: ", refused.Message);
                Assert.Contains("'PowerPoint'", refused.Message);
                Assert.Contains("open PowerPoint once by hand, answer it, and try again", refused.Message);
                Assert.Equal(renders, Directory.GetDirectories(RenderTools.RenderRoot, "render-*"));
                NothingOfOursLeft(host, afterAKill: true);
                Assert.Equal([client.Pid], PowerPointHost.Pids());
                Assert.True(client.Running);
            }
            finally { host.WaitIdle(TimeSpan.FromSeconds(180)); }
        }
        Assert.Empty(PowerPointHost.Pids());
    }

    // A show going on air while the helper works: refused, nothing saved, as in the server; the helper's PowerPoint is quit
    // all the same (no show can reach it on the private desktop).
    [PowerPointFact]
    public void AShowGoingOnAirDuringTheWorkOnThePrivateDesktopRefusesTheEdit()
    {
        var (root, host, deck) = Sermon();
        using (root)
        {
            string sha = Bytes.Sha(deck);
            IDisposable? mark = null;
            var marking = Task.Run(() =>
            {
                NewPowerPoint(atStart);
                mark = root.OnAir();
            });
            try
            {
                var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(17, PowerPointTests.VerseBox, PowerPointTests.LongVerse)]));
                marking.Wait();
                Assert.Contains("on air", refused.Message);
                Assert.Contains("nothing was saved", refused.Message);
                Assert.Equal(sha, Bytes.Sha(deck));
                Assert.False(Directory.Exists(Path.Combine(root.Mcp, "backup")));
                NothingOfOursLeft(host);
                Assert.Contains("; quit", host.LastEnd);
            }
            finally
            {
                mark?.Dispose();
                host.WaitIdle(TimeSpan.FromSeconds(180));
            }
        }
        Assert.Empty(PowerPointHost.Pids());
    }

    private static int[] McpProcesses()
    {
        var processes = Process.GetProcessesByName("Axicultus.Mcp");
        try { return [.. processes.Select(p => p.Id)]; }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    // The server dies while the helper works: the helper finishes, quits its PowerPoint and exits; its desktop goes too.
    [PowerPointFact]
    public void WhenTheServerDiesTheHelperQuitsItsPowerPointAndEnds()
    {
        using var folder = new TempFolder();
        string deck = folder.File("deck.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        var mcpBefore = McpProcesses();
        string[] renders = Directory.Exists(RenderTools.RenderRoot) ? Directory.GetDirectories(RenderTools.RenderRoot, "render-*") : [];
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Axicultus.Mcp.exe"), ["--data-root", folder.Path])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var server = Process.Start(info)!;
        server.ErrorDataReceived += (_, _) => { };
        server.BeginErrorReadLine();
        int? helper = null, powerPoint = null;
        try
        {
            server.StandardInput.WriteLine("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
            Assert.Contains("\"id\":1", server.StandardOutput.ReadLine());
            server.StandardInput.WriteLine("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
            server.StandardInput.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 2, method = "tools/call", @params = new { name = "pptx_render", arguments = new { path = deck } } }));
            powerPoint = NewPowerPoint(atStart);
            helper = Assert.Single(McpProcesses().Except(mcpBefore), p => p != server.Id);
            server.Kill();
            Assert.True(server.WaitForExit(TimeSpan.FromSeconds(10)));
            // The server's standard output ends with the server: the helper holds no handle of it (it inherits only its own pipes).
            var ended = Task.Run(() => server.StandardOutput.ReadToEnd());
            Assert.True(ended.Wait(TimeSpan.FromSeconds(5)), "the server's standard output stayed open after the server ended");
            var waited = Stopwatch.StartNew();
            while ((Running(helper.Value) || PowerPointHost.Pids().Contains(powerPoint.Value)) && waited.Elapsed < TimeSpan.FromSeconds(150)) Thread.Sleep(100);
            Console.WriteLine($"helper and PowerPoint gone {waited.ElapsedMilliseconds} ms after the server was ended");
            Assert.False(Running(helper.Value), "the helper is still there");
            Assert.DoesNotContain(powerPoint.Value, PowerPointHost.Pids());
            NoDesktopOfOursLeft();
        }
        finally
        {
            if (!server.HasExited) server.Kill();
            foreach (int pid in new[] { helper, powerPoint }.OfType<int>().Where(Running))
                try { using var left = Process.GetProcessById(pid); left.Kill(); left.WaitForExit(TimeSpan.FromSeconds(10)); } catch (ArgumentException) { }
            // The killed server cannot remove its render folder: the test does.
            foreach (string left in (Directory.Exists(RenderTools.RenderRoot) ? Directory.GetDirectories(RenderTools.RenderRoot, "render-*") : []).Except(renders))
                try { Directory.Delete(left, recursive: true); } catch (IOException) { }
        }
        Assert.Empty(PowerPointHost.Pids());
    }

    // The protocol: a line that is not JSON, an unknown request, and a path outside the server's temp folders are refused by
    // the helper before it starts PowerPoint, and are not a reason to fall back to the normal desktop.
    [Fact]
    public void TheHelperRefusesABadRequestWithoutStartingPowerPoint()
    {
        if (PowerPointHost.Pids().Length > 0 || PowerPointHost.AppRunning()) return; // the test counts PowerPoint processes
        using var folder = new TempFolder();
        string outside = folder.File("deck.pptx", "x");
        var host = new PowerPointHost(() => false, privateDesktop: () => true, onAirMark: PowerPointHelperReviewTests.NewMark());
        foreach (var (line, expected) in new[]
        {
            ("{not json", "refused the request: "),
            ("null", "the request is empty"),
            ("""{"job":"print","copy":"x","onAirMark":"m"}""", "'print' is not a request"),
            ("""{"job":"render","copy":"x","folder":"y"}""", "names no on-air mark"),
            (JsonSerializer.Serialize(new PowerPointJob("render", outside, Folder: RenderTools.RenderRoot, OnAirMark: "m"), PowerPointHost.Lines), "is not in the server's temp folder"),
            (JsonSerializer.Serialize(new PowerPointJob("refit", outside, [new ShrinkTarget(1, 2, "normAutofit")], OnAirMark: "m"), PowerPointHost.Lines), "is not in the server's temp folder"),
            (JsonSerializer.Serialize(new PowerPointJob("refit", Path.Combine(PptxEditor.RefitRoot, @"..\deck.pptx"), [new ShrinkTarget(1, 2, "normAutofit")], OnAirMark: "m"), PowerPointHost.Lines), "is not in the server's temp folder"),
            (JsonSerializer.Serialize(new PowerPointJob("refit", Path.Combine(PptxEditor.RefitRoot, "deck.pptx:stream"), [new ShrinkTarget(1, 2, "normAutofit")], OnAirMark: "m"), PowerPointHost.Lines), "is not in the server's temp folder"),
        })
        {
            var refused = Assert.Throws<PowerPointRefusedException>(() => host.OnDesktop(line, out string? fallback));
            Assert.IsNotType<PowerPointFailedException>(refused);
            Assert.StartsWith("The PowerPoint helper refused the request: ", refused.Message);
            Assert.Contains(expected, refused.Message);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
            Assert.Empty(PowerPointHost.Pids());
        }
        Assert.Null(host.LastStarted);
        NoDesktopOfOursLeft();
    }

    // Rule 2: the helper never uses a PowerPoint that was there before (here, run on the normal desktop, COM gives it the
    // stand-in's): refused as a failure (the server then falls back), the stand-in untouched.
    [PowerPointFact]
    public void TheHelpersHostDoesNotUseAPowerPointThatWasThereBefore()
    {
        using var folder = new TempFolder();
        string standIn = folder.File("stand-in.pptx");
        File.Copy(PowerPointTests.RealSermon, standIn);
        var host = new PowerPointHost(() => false, appRunning: () => false, onPrivateDesktop: true);
        using (var client = new PowerPointClient())
        {
            client.Open(standIn);
            int asked = 0;
            var failed = Assert.Throws<PowerPointFailedException>(() => host.Run((app, session) => ++asked));
            Assert.Contains(PowerPointHost.NotItsOwn, failed.Message);
            Assert.Equal(0, asked);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
            Assert.Equal((0, 1, 0), State(client));
            Assert.True(client.Running);
        }
        Assert.Empty(PowerPointHost.Pids());
    }

    // The setting powerPointDesktop: "private" (the default) or "normal"; anything else refuses the call.
    [Fact]
    public void TheSettingTurnsThePrivateDesktopOff()
    {
        using var root = new WriteRoot();
        Assert.True(PowerPointHost.UsePrivateDesktop(root.Root));
        foreach (var (value, expected) in new[] { ("private", true), ("Normal", false), ("normal", false) })
        {
            root.Folder.File(@"Admin\Mcp\service-prep.json", JsonSerializer.Serialize(new { powerPointDesktop = value }));
            Assert.Equal(expected, PowerPointHost.UsePrivateDesktop(root.Root));
        }
        root.Folder.File(@"Admin\Mcp\service-prep.json", """{ "powerPointDesktop": "hidden" }""");
        Assert.Contains("must be \"private\" or \"normal\"", Assert.Throws<PowerPointRefusedException>(() => PowerPointHost.UsePrivateDesktop(root.Root)).Message);
    }
}
