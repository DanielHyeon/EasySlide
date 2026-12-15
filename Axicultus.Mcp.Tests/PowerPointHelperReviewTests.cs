using System.Diagnostics;
using System.Text.Json;
using Axicultus.Module;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>The rules after the adversarial review of the PowerPoint helper (design.md, the section on the hidden desktop, its
/// rules set after the adversarial review of 2026-12-15): a helper that dies leaves no PowerPoint, the fallback is decided by the
/// desktop's processes, the helper's PowerPoint must have windows on its desktop, the request is written within the limit,
/// junctions are refused, leftovers of a dead server are swept. Stand-in helpers: Axicultus.Mcp.FakeHelper.</summary>
[Collection(PowerPointCollection.Name)]
public class PowerPointHelperReviewTests
{
    private readonly int[] atStart = PowerPointHost.Pids();
    private readonly string mark = NewMark();

    /// <summary>An on-air mark name of the test's own (a host on the private desktop is given one; the real one is never read).</summary>
    internal static string NewMark() => @"Local\Axicultus.ShowOnAir.test-" + Guid.NewGuid().ToString("N");

    private PowerPointHost Host(TimeSpan? limit = null) => new(() => OnAirMark.Exists(mark), limit: limit, privateDesktop: () => true, onAirMark: mark);

    /// <summary>The stand-in helper that does <paramref name="what"/> (Axicultus.Mcp.FakeHelper\Program.cs), copied under its name.</summary>
    internal static string Fake(string what)
    {
        string source = Path.Combine(AppContext.BaseDirectory, "Axicultus.Mcp.FakeHelper.exe");
        string copy = Path.Combine(AppContext.BaseDirectory, $"Axicultus.Mcp.FakeHelper.{what}.exe");
        if (!File.Exists(copy) || File.GetLastWriteTimeUtc(copy) < File.GetLastWriteTimeUtc(source)) File.Copy(source, copy, overwrite: true);
        return copy;
    }

    /// <summary>A copy of the real sermon with 100 more slides (drawn in about 12 s).</summary>
    internal static string LongDeck(TempFolder folder)
    {
        string deck = folder.File("long.pptx");
        var (longer, _, _, _) = PptxEditor.Edit(deck, File.ReadAllBytes(PowerPointTests.RealSermon),
            [.. Enumerable.Repeat(new PptxOperation("duplicate_slide", 1, After: 1), 100)], new ShrinkRefitUnavailable());
        File.WriteAllBytes(deck, longer);
        return deck;
    }

    private string RenderLine(string deck, string folder) =>
        JsonSerializer.Serialize(new PowerPointJob("render", deck, Folder: folder, OnAirMark: mark), PowerPointHost.Lines);

    // The PowerPoint processes a test left (started for automation since the test began), ended by id; their ids.
    private int[] EndLeftovers()
    {
        var left = PowerPointHost.Pids().Except(atStart).Where(PowerPointHost.StartedForAutomation).ToArray();
        foreach (int pid in left)
            try { using var process = Process.GetProcessById(pid); process.Kill(); process.WaitForExit(TimeSpan.FromSeconds(10)); } catch (ArgumentException) { }
        return left;
    }

    // No PowerPoint of the test is left within a few seconds, and no desktop of the server.
    private void NoPowerPointOfOursLeft(string what, bool afterAKill = false)
    {
        var waited = Stopwatch.StartNew();
        int[] left;
        while ((left = PowerPointHost.Pids().Except(atStart).ToArray()).Length > 0 && waited.Elapsed < TimeSpan.FromSeconds(10)) Thread.Sleep(100);
        Assert.True(left.Length == 0, $"{what}: PowerPoint left [{string.Join(",", left)}] {waited.ElapsedMilliseconds} ms after the call");
        PowerPointDesktopTests.NoDesktopOfOursLeft(afterAKill);
    }

    private static int[] McpProcesses()
    {
        var processes = Process.GetProcessesByName("Axicultus.Mcp");
        try { return [.. processes.Select(p => p.Id)]; }
        finally { foreach (var process in processes) process.Dispose(); }
    }

    private static bool Running(int pid)
    {
        try { using var process = Process.GetProcessById(pid); return !process.HasExited; }
        catch (ArgumentException) { return false; }
    }

    private static int WaitFor(Func<int?> found, string what, int seconds = 60)
    {
        var waited = Stopwatch.StartNew();
        while (waited.Elapsed < TimeSpan.FromSeconds(seconds))
        {
            if (found() is int value) return value;
            Thread.Sleep(20);
        }
        throw new TimeoutException($"no {what} within {seconds} s");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenDesktopW(string name, int flags, bool inherit, uint access);

    // The server's PowerPoint: a PowerPoint with windows on a desktop of the server (only such a one may a sweep end). A
    // PowerPoint of an earlier test that is still quitting is not taken for it.
    private static int ServersPowerPoint(int server) => WaitFor(() =>
    {
        int[] powerPoints = PowerPointHost.Pids();
        foreach (string name in PowerPointHost.Desktops().Where(d => PowerPointHost.ServerOf(d) == server))
        {
            IntPtr desktop = OpenDesktopW(name, 0, false, 0x0001 | 0x0040);
            if (desktop == IntPtr.Zero) continue;
            try { if (PowerPointHost.DesktopWindows(desktop).Select(w => w.Pid).FirstOrDefault(powerPoints.Contains) is int pid and > 0) return pid; }
            finally { PowerPointHost.CloseDesktop(desktop); }
        }
        return null;
    }, $"a PowerPoint with windows on the desktop of server {server}", seconds: 150); // a PowerPoint killed while it started can hold the next start 30-45 s

    // F1: the helper is killed after it answered, while it quits its PowerPoint (it never writes its end line): the server
    // ends that PowerPoint by id before the next call may start, and closes the desktop.
    [PowerPointFact]
    public void WhenTheHelperIsKilledAfterItsAnswerItsPowerPointIsEnded()
    {
        using var folder = new TempFolder();
        string deck = folder.File("deck.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        var host = Host();
        try
        {
            var (result, _) = RenderTools.Render(host, deck, "1");
            Directory.Delete(result.Folder, recursive: true);
            int powerPoint = host.LastStarted!.Value;
            using (var helper = Process.GetProcessById(host.LastHelper!.Value)) { helper.Kill(); helper.WaitForExit(TimeSpan.FromSeconds(10)); }
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            Console.WriteLine(host.LastEnd);
            Assert.False(PowerPointHost.Pids().Contains(powerPoint), $"the helper's PowerPoint {powerPoint} is still there when the next call may start; {host.LastEnd}");
            Assert.Contains("without its end line", host.LastEnd);
            NoPowerPointOfOursLeft("helper killed after its answer", afterAKill: true);
        }
        finally
        {
            host.WaitIdle(TimeSpan.FromSeconds(120));
            EndLeftovers();
        }
    }

    // F1: the helper is killed from outside while its PowerPoint draws: the answer is a failure (no fallback to the normal
    // desktop), and the server ends that PowerPoint by id and closes the desktop.
    [PowerPointFact]
    public void WhenTheHelperIsKilledItsPowerPointAndDesktopAreEnded()
    {
        using var folder = new TempFolder();
        string deck = LongDeck(folder);
        var host = Host();
        try
        {
            var render = Task.Run(() => RenderTools.Render(host, deck, null));
            int powerPoint = WaitFor(() => host.LastStarted, "PowerPoint line from the helper");
            Thread.Sleep(1000);
            using (var helper = Process.GetProcessById(host.LastHelper!.Value)) { helper.Kill(); helper.WaitForExit(TimeSpan.FromSeconds(10)); }
            var failed = Assert.Throws<McpException>(() => { try { render.Wait(); } catch (AggregateException ex) { throw ex.InnerException!; } });
            Console.WriteLine(failed.Message);
            Assert.DoesNotContain("normal desktop", failed.Message);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            Console.WriteLine(host.LastEnd);
            Assert.False(PowerPointHost.Pids().Contains(powerPoint), $"the helper's PowerPoint {powerPoint} is still there; {host.LastEnd}");
            NoPowerPointOfOursLeft("killed helper", afterAKill: true);
        }
        finally
        {
            host.WaitIdle(TimeSpan.FromSeconds(120));
            EndLeftovers();
        }
    }

    // F1: a time-out while the helper's PowerPoint is starting (no window yet): the server waits briefly for it and ends it.
    [PowerPointFact]
    public void ACallTimedOutWhilePowerPointStartsLeavesNoPowerPoint()
    {
        using var folder = new TempFolder();
        string deck = folder.File("deck.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        var leftovers = new List<string>();
        foreach (int ms in new[] { 300, 500, 700, 900 })
        {
            var host = Host(TimeSpan.FromMilliseconds(ms));
            try
            {
                var refused = Assert.Throws<McpException>(() => RenderTools.Render(host, deck, null));
                Assert.Contains("did not finish within", refused.Message);
                Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
                Thread.Sleep(3000); // a PowerPoint the helper had asked for comes up within this
                int[] left = PowerPointHost.Pids().Except(atStart).ToArray();
                Console.WriteLine($"limit {ms} ms: {refused.Message} | left [{string.Join(",", left)}] | {host.LastEnd}");
                if (left.Length > 0) leftovers.Add($"{ms} ms: [{string.Join(",", left)}]");
            }
            finally
            {
                host.WaitIdle(TimeSpan.FromSeconds(120));
                EndLeftovers();
            }
        }
        Assert.True(leftovers.Count == 0, "PowerPoint left after a time-out: " + string.Join("; ", leftovers));
        PowerPointDesktopTests.NoDesktopOfOursLeft(afterAKill: true);
    }

    // F2: a helper that dies (or fails) after starting PowerPoint, before its PowerPoint line: the server does not fall back
    // to the normal desktop; it ends that PowerPoint and answers a failure with the desktop's windows.
    [PowerPointFact]
    public void AHelperThatStartedPowerPointIsNotAReasonToFallBack()
    {
        using var folder = new TempFolder();
        string deck = folder.File("deck.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        foreach (string what in new[] { "powerpoint-exit", "powerpoint-fail" })
        {
            var host = Host();
            host.HelperPath = Fake(what);
            try
            {
                string? fallback = "not set";
                var failed = Assert.Throws<PowerPointFailedException>(() => host.OnDesktop(RenderLine(deck, folder.Path), out fallback));
                Console.WriteLine($"{what}: {failed.Message}");
                Assert.Contains("Windows on that desktop", failed.Message);
                Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
                NoPowerPointOfOursLeft(what, afterAKill: true);
            }
            finally
            {
                host.WaitIdle(TimeSpan.FromSeconds(120));
                EndLeftovers();
            }
        }
    }

    // F4: a helper that ends before it reads a large request is a fallback (no PowerPoint came up), not an IOException.
    [PowerPointFact]
    public void AHelperThatEndsBeforeReadingALargeRequestFallsBack()
    {
        var host = Host();
        host.HelperPath = Fake("exit");
        string line = JsonSerializer.Serialize(new PowerPointJob("render", new string('x', 1 << 20), Folder: "y", OnAirMark: mark), PowerPointHost.Lines);
        Assert.Null(host.OnDesktop(line, out string? fallback));
        Console.WriteLine(fallback);
        Assert.Contains("helper", fallback);
        Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
        NoPowerPointOfOursLeft("exit");
    }

    // Code review of package 3: the call ends (Finish disposes the helper's process and its pipe readers) while a process
    // the helper left behind still writes on the helper's output pipes. The reader threads must survive the disposal (an
    // exception on them would end the server, and the MCP client would lose its connection), and the call is let go.
    [Fact]
    public void LinesStillComingWhenTheCallEndsDoNotEndTheServer()
    {
        var host = Host();
        Fake("stderr-writer"); // the helper starts this copy
        host.HelperPath = Fake("answer-and-leave-a-writer");
        var writersBefore = Writers();
        try
        {
            Assert.NotNull(host.OnDesktop(RenderLine("deck.pptx", "pictures"), out string? fallback));
            Assert.Null(fallback);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)), "the call was not let go");
            Console.WriteLine(host.LastEnd);
            Assert.Contains("desktop closed", host.LastEnd);
            // The writer goes on for 8 s after its start; the readers meet the disposed pipes within that time.
            int[] writers = [.. Writers().Except(writersBefore)];
            Assert.NotEmpty(writers);
            foreach (int pid in writers)
                try { using var process = Process.GetProcessById(pid); Assert.True(process.WaitForExit(TimeSpan.FromSeconds(30)), $"stand-in writer {pid} still runs"); }
                catch (ArgumentException) { }
            Thread.Sleep(1000);
        }
        finally
        {
            foreach (int pid in Writers().Except(writersBefore))
                try { using var process = Process.GetProcessById(pid); process.Kill(); process.WaitForExit(TimeSpan.FromSeconds(10)); } catch (ArgumentException) { }
        }
        NoPowerPointOfOursLeft("writer left behind");

        static int[] Writers()
        {
            var processes = Process.GetProcessesByName("Axicultus.Mcp.FakeHelper.stderr-writer");
            try { return [.. processes.Select(p => p.Id)]; }
            finally { foreach (var process in processes) process.Dispose(); }
        }
    }

    // F4: writing a large request to a helper that does not read is within the time limit.
    [PowerPointFact]
    public void ALargeRequestToAHelperThatDoesNotReadIsWithinTheLimit()
    {
        var host = Host(TimeSpan.FromSeconds(3));
        host.HelperPath = Fake("sleep");
        string line = JsonSerializer.Serialize(new PowerPointJob("render", new string('x', 1 << 20), Folder: "y", OnAirMark: mark), PowerPointHost.Lines);
        var call = Task.Run(() => host.OnDesktop(line, out _));
        try
        {
            Assert.True(call.Wait(TimeSpan.FromSeconds(30)) || call.IsFaulted, "the call was still writing its request 30 s after a 3 s limit");
        }
        catch (AggregateException) { }
        var refused = Assert.IsType<PowerPointRefusedException>(call.Exception?.InnerException);
        Assert.Contains("did not finish within 3 seconds", refused.Message);
        Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
        NoPowerPointOfOursLeft("sleep");
    }

    // F3: the helper's host uses only a PowerPoint with windows on its own desktop (here its desktop is an empty one, and COM
    // gives the test's desktop a new hidden PowerPoint): refused as "did not get its own", the work never runs.
    [PowerPointFact]
    public void TheHelpersHostDoesNotUseAPowerPointWithoutWindowsOnItsDesktop()
    {
        var maker = Host();
        IntPtr empty = maker.MakeDesktop(PowerPointHost.DesktopPrefix + "empty-" + Guid.NewGuid().ToString("N"));
        Assert.NotEqual(IntPtr.Zero, empty);
        var host = new PowerPointHost(() => false, appRunning: () => false, onPrivateDesktop: true, ownDesktop: () => empty);
        try
        {
            int asked = 0;
            var failed = Assert.Throws<PowerPointFailedException>(() => host.Run((app, session) => ++asked));
            Assert.Contains(PowerPointHost.NotItsOwn, failed.Message);
            Assert.Equal(0, asked);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
        }
        finally
        {
            host.WaitIdle(TimeSpan.FromSeconds(60));
            PowerPointHost.CloseDesktop(empty);
        }
        NoPowerPointOfOursLeft("not its desktop");
    }

    // F6: the server ends a PowerPoint of its desktop only when it is new since the call, has windows on that desktop and
    // was started for automation; without any one of these conditions one of these cases fails.
    [Theory]
    [InlineData(1, false)] // there before the call
    [InlineData(2, false)] // not started for automation
    [InlineData(3, false)] // no window on the desktop
    [InlineData(4, true)]
    public void OnlyANewAutomationPowerPointWithWindowsOnTheDesktopIsEnded(int pid, bool ended) =>
        Assert.Equal(ended, PowerPointHost.ToEnd([1, 2, 3, 4], [1], p => p != 2, new HashSet<int> { 1, 2, 4 }).Contains(pid));

    // The sweep reads the server's process id from the desktop's name; other names are not the server's.
    [Theory]
    [InlineData("Axicultus.Mcp-123-0f0e", 123)]
    [InlineData("Axicultus.Mcp-0f0e", null)]
    [InlineData("Axicultus.Mcp-12-34-56", null)]
    [InlineData("Default", null)]
    public void TheSweepReadsTheServerFromTheDesktopName(string name, int? server) => Assert.Equal(server, PowerPointHost.ServerOf(name));

    // F7: a host that uses the private desktop is given the mark the helper looks at; tests never let it read the real one.
    [Fact]
    public void AHostOnThePrivateDesktopIsGivenTheMarkName() =>
        Assert.Throws<ArgumentException>(() => new PowerPointHost(() => false, privateDesktop: () => true));

    // F8: a folder in the temp root that is a junction to another place is refused, like a path outside.
    [Fact]
    public void TheHelperRefusesAPathThroughAJunction()
    {
        using var outside = new TempFolder();
        string deck = outside.File("deck.pptx", "x");
        Directory.CreateDirectory(PptxEditor.RefitRoot);
        string link = Path.Combine(PptxEditor.RefitRoot, "test-junction-" + Guid.NewGuid().ToString("N"));
        var made = Process.RunAndCaptureText(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, outside.Path]) { RedirectStandardOutput = true, RedirectStandardError = true });
        Assert.True(made.ExitStatus.ExitCode == 0, made.StandardError);
        try
        {
            var job = new PowerPointJob("refit", Path.Combine(link, "deck.pptx"), [new ShrinkTarget(1, 2, "normAutofit")], OnAirMark: "m");
            Assert.True(File.Exists(job.Copy));
            var refused = Assert.Throws<PowerPointRefusedException>(() => PowerPointHost.CheckJob(job));
            Assert.Contains("is not in the server's temp folder", refused.Message);
        }
        finally { Directory.Delete(link); } // the junction only, not the folder it points to
        Assert.True(File.Exists(deck));
    }

    // F9: the helper's error output reaches the server as UTF-8 (a Korean desktop name in its "does nothing" line).
    [Fact]
    public void TheHelpersErrorOutputIsUtf8()
    {
        var host = Host();
        string name = "한글 데스크톱-" + Guid.NewGuid().ToString("N")[..8];
        IntPtr desktop = host.MakeDesktop(name);
        Assert.NotEqual(IntPtr.Zero, desktop);
        try
        {
            using var helper = host.StartHelper(name);
            helper.StandardInput.Close();
            string error = helper.StandardError.ReadToEnd();
            Assert.True(helper.WaitForExit(TimeSpan.FromSeconds(30)));
            Assert.Equal(2, helper.ExitCode);
            Assert.Contains($"desktop '{name}'", error);
        }
        finally { PowerPointHost.CloseDesktop(desktop); }
    }

    // F9: a settings file that cannot be read refuses pptx_render (the server reads from it where PowerPoint runs) and says so.
    [Fact]
    public void ABrokenSettingsFileRefusesARenderAndSaysWhy()
    {
        using var root = new WriteRoot();
        string deck = TestDecks.Sermon(root.Folder);
        root.Folder.File(@"Admin\Mcp\service-prep.json", "{ not json");
        var host = new PowerPointHost(() => false, privateDesktop: () => PowerPointHost.UsePrivateDesktop(root.Root), onAirMark: root.MarkName);
        var refused = Assert.Throws<McpException>(() => RenderTools.Render(host, deck, null));
        Console.WriteLine(refused.Message);
        Assert.Contains("service-prep.json", refused.Message);
        Assert.Contains("powerPointDesktop", refused.Message);
        Assert.Null(host.LastHelper);
    }

    // Starts the real server (its own exe) and asks it to draw the deck; the server's process.
    private static Process Server(string dataRoot, string deck, string? slides)
    {
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "Axicultus.Mcp.exe"), ["--data-root", dataRoot])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var server = Process.Start(info)!;
        server.ErrorDataReceived += (_, e) => { if (e.Data is not null) Console.WriteLine("server: " + e.Data); };
        server.BeginErrorReadLine();
        server.StandardInput.WriteLine("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
        Assert.Contains("\"id\":1", server.StandardOutput.ReadLine());
        server.StandardInput.WriteLine("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        server.StandardInput.WriteLine(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 2, method = "tools/call", @params = new { name = "pptx_render", arguments = new { path = deck, slides } } }));
        return server;
    }

    private static string[] Renders() => Directory.Exists(RenderTools.RenderRoot) ? Directory.GetDirectories(RenderTools.RenderRoot, "render-*") : [];

    // Sweep: a server and its helper both died while PowerPoint ran on their desktop; the next call of a server sweeps the
    // desktop (its server's id no longer runs) and ends that PowerPoint.
    [PowerPointFact]
    public void ThePowerPointOfADeadServersDesktopIsEndedAtTheNextCall()
    {
        using var folder = new TempFolder();
        string deck = LongDeck(folder);
        var renders = Renders();
        var mcpBefore = McpProcesses();
        int? orphan = null;
        var host = Host();
        try
        {
            using (var server = Server(folder.Path, deck, "1-119"))
            {
                orphan = ServersPowerPoint(server.Id);
                int helper = WaitFor(() => McpProcesses().Except(mcpBefore).FirstOrDefault(p => p != server.Id) is int h and > 0 ? h : null, "helper");
                server.Kill();
                server.WaitForExit(TimeSpan.FromSeconds(10));
                using (var process = Process.GetProcessById(helper)) { process.Kill(); process.WaitForExit(TimeSpan.FromSeconds(10)); }
            }
            Thread.Sleep(2000);
            Assert.True(PowerPointHost.Pids().Contains(orphan.Value), "the dead server's PowerPoint ended by itself; nothing to sweep");
            string small = folder.File("small.pptx");
            File.Copy(PowerPointTests.RealSermon, small);
            var (result, _) = RenderTools.Render(host, small, "1");
            Directory.Delete(result.Folder, recursive: true);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            Assert.False(PowerPointHost.Pids().Contains(orphan.Value), $"the dead server's PowerPoint {orphan} is still there after the next call");
            NoPowerPointOfOursLeft("sweep", afterAKill: true);
        }
        finally
        {
            host.WaitIdle(TimeSpan.FromSeconds(120));
            EndLeftovers();
            foreach (string left in Renders().Except(renders)) try { Directory.Delete(left, recursive: true); } catch (IOException) { }
        }
    }

    // Sweep: the desktop of a server that runs is not touched; its call finishes.
    [PowerPointFact]
    public void ARunningServersDesktopIsNotSwept()
    {
        using var folder = new TempFolder();
        string deck = LongDeck(folder);
        string small = folder.File("small.pptx");
        File.Copy(PowerPointTests.RealSermon, small);
        var renders = Renders();
        var host = Host();
        try
        {
            using var server = Server(folder.Path, deck, "1-119");
            int theirs = ServersPowerPoint(server.Id);
            string swept = PowerPointHost.Sweep();
            Assert.True(Running(theirs), $"the running server's PowerPoint {theirs} was ended by the sweep: {swept}");
            var (result, _) = RenderTools.Render(host, small, "1");
            Directory.Delete(result.Folder, recursive: true);
            Assert.NotEqual(theirs, host.LastStarted);
            string? answer = server.StandardOutput.ReadLine();
            Console.WriteLine(answer);
            Assert.Contains("\"id\":2", answer);
            Assert.Contains("\"result\"", answer); // a JSON-RPC error has "error" instead
            Assert.DoesNotContain("\"error\"", answer);
            Assert.DoesNotContain("\"isError\":true", answer);
            server.StandardInput.Close();
            Assert.True(server.WaitForExit(TimeSpan.FromSeconds(120)));
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            NoPowerPointOfOursLeft("running server");
        }
        finally
        {
            host.WaitIdle(TimeSpan.FromSeconds(120));
            EndLeftovers();
            foreach (string left in Renders().Except(renders)) try { Directory.Delete(left, recursive: true); } catch (IOException) { }
        }
    }
}
