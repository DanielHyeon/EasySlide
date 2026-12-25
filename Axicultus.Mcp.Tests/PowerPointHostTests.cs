using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using Axicultus.Module;
using ModelContextProtocol;
using Xunit;

namespace Axicultus.Mcp.Tests;

/// <summary>
/// A stand-in for an app that holds PowerPoint through COM, on an STA thread of its own (a089 review item 10). Every test
/// that uses one starts with no PowerPoint running (<see cref="PowerPointFactAttribute"/>), so the PowerPoint it gets was
/// started by the test. Dispose closes what it opened, releases it and ends that process by its id if it is still there
/// after 10 s: nothing is left when a test fails half-way.
/// </summary>
internal sealed class PowerPointClient : IDisposable
{
    private readonly BlockingCollection<Action> queue = new();
    private readonly List<object> opened = [];
    private dynamic? app;
    private bool shown;

    /// <summary>Whether Dispose had to end the process: it is not ended while an app runs.</summary>
    public bool Killed { get; private set; }

    public int Pid { get; }

    public PowerPointClient()
    {
        var thread = new Thread(() => { foreach (var action in queue.GetConsumingEnumerable()) action(); }) { IsBackground = true, Name = "test PowerPoint client" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        var before = PowerPointHost.Pids();
        try
        {
            Pid = Do(_ =>
            {
                app = Activator.CreateInstance(Type.GetTypeFromProgID("PowerPoint.Application")!);
                GetWindowThreadProcessId(PowerPointHost.WindowOf(app!), out uint pid);
                return (int)pid;
            });
        }
        catch
        {
            queue.CompleteAdding();
            foreach (int started in PowerPointHost.Pids().Except(before)) EndProcess(started);
            throw;
        }
    }

    // Not while an app runs: the PowerPoint may have become the app's (it attaches to a running one).
    private static bool EndProcess(int pid)
    {
        bool killed = false;
        if (PowerPointHost.AppRunning()) return killed;
        try
        {
            using var process = Process.GetProcessById(pid);
            if (!process.WaitForExit(TimeSpan.FromSeconds(10)) && process.ProcessName.Equals("POWERPNT", StringComparison.OrdinalIgnoreCase))
            {
                process.Kill();
                killed = true;
                process.WaitForExit(TimeSpan.FromSeconds(10));
            }
        }
        catch (ArgumentException) { } // gone already
        WaitUnlisted(pid);
        return killed;
    }

    /// <summary>A PowerPoint that has exited stays in the process list for a moment (PowerPointHost waits for that after its
    /// own calls): the tests look at that list right after they end one.</summary>
    internal static void WaitUnlisted(int pid)
    {
        for (var waited = Stopwatch.StartNew(); waited.Elapsed < TimeSpan.FromSeconds(5) && PowerPointHost.Pids().Contains(pid);) Thread.Sleep(10);
    }

    /// <summary>Runs on the client's thread with its Application object.</summary>
    public T Do<T>(Func<dynamic, T> work)
    {
        T result = default!;
        ExceptionDispatchInfo? failure = null;
        using var done = new ManualResetEventSlim();
        queue.Add(() =>
        {
            try { result = work(app!); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
            finally { done.Set(); }
        });
        if (!done.Wait(TimeSpan.FromSeconds(90))) throw new TimeoutException("the test's PowerPoint client did not answer");
        failure?.Throw();
        return result;
    }

    /// <summary>Opens a deck (a copy the test made); with a window it can show a slide show.</summary>
    public void Open(string deck, bool window = false) => Do(a =>
    {
        dynamic presentations = a.Presentations;
        opened.Add(presentations.Open(deck, 0, 0, window ? -1 : 0));
        Marshal.FinalReleaseComObject(presentations);
        return 0;
    });

    /// <summary>Shows PowerPoint's frame, as a person starting it would.</summary>
    public void Show() => Do(a =>
    {
        a.Visible = -1;
        shown = true;
        return 0;
    });

    /// <summary>Runs the slide show of the last deck opened, in a small window.</summary>
    public void StartShow() => Do(_ =>
    {
        dynamic settings = ((dynamic)opened[^1]).SlideShowSettings;
        settings.ShowType = 2; // ppShowTypeWindow
        dynamic show = settings.Run();
        show.Width = 320;
        show.Height = 240;
        Marshal.FinalReleaseComObject(show);
        Marshal.FinalReleaseComObject(settings);
        return 0;
    });

    public bool Running => PowerPointHost.Pids().Contains(Pid);

    public void Dispose()
    {
        try
        {
            Do(_ =>
            {
                foreach (dynamic presentation in Enumerable.Reverse(opened))
                {
                    try { presentation.Saved = -1; presentation.Close(); } catch (COMException) { }
                    try { Marshal.FinalReleaseComObject(presentation); } catch (ArgumentException) { }
                }
                opened.Clear();
                // A PowerPoint that was shown stays when its last client lets go, and EndProcess leaves it while an app runs.
                // Quit does not end one an app holds; one with a presentation open is not touched.
                if (shown)
                {
                    try
                    {
                        dynamic presentations = app!.Presentations;
                        if ((int)presentations.Count == 0) app.Quit();
                        Marshal.FinalReleaseComObject(presentations);
                    }
                    catch (COMException) { }
                }
                if (app is not null) try { Marshal.FinalReleaseComObject(app); } catch (ArgumentException) { }
                app = null;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                return 0;
            });
        }
        catch (Exception ex) when (ex is TimeoutException or COMException or InvalidComObjectException) { }
        queue.CompleteAdding();
        Killed = EndProcess(Pid);
    }

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr handle, out uint processId);
}

/// <summary>The rules for the PowerPoint the server uses when something else uses PowerPoint too (a089 review items 1-7,
/// design.md "서버가 쓰는 PowerPoint"). Conditions that depend on the apps are given through the host's seams.</summary>
[Collection(PowerPointCollection.Name)]
public class PowerPointHostTests
{
    private const int AlertsAll = 2, SecurityByUi = 2, SecurityLow = 1, AlertsNone = 1;

    private static string Deck(TempFolder folder, string name = "deck.pptx")
    {
        string deck = folder.File(name);
        File.Copy(PowerPointTests.RealSermon, deck);
        return deck;
    }

    private static int CountSlides(PowerPointHost host, string deck) => host.Run((app, session) =>
        (int)session.Hold(PowerPointHost.Open(app, session, deck, readOnly: true, withWindow: false).Slides).Count);

    // xUnit makes an instance per test: the PowerPoints there when the test started (none, by PowerPointFact).
    private readonly int[] atStart = PowerPointHost.Pids();

    private void NothingLeft(PowerPointHost host) => NothingLeft(host, atStart, PowerPointHost.AppRunning);

    internal static void NothingLeft(PowerPointHost host, int[] atStart, Func<bool> appRunning)
    {
        bool idle = host.WaitIdle(TimeSpan.FromSeconds(120));
        var left = PowerPointHost.Pids();
        EndTheTestsOwn(left, atStart, appRunning);
        Assert.True(idle, "PowerPoint did not end");
        Assert.True(left.Length == 0, $"PowerPoint left running: [{string.Join(",", left)}]; the last call: {host.LastEnd}");
    }

    // Review part 3, item 3: the clean-up after a test ends only a PowerPoint the test started: not one that was there when
    // the test started, and none while Axicultuss, Axicultus or Easislides runs (an app's PowerPoint has /AUTOMATION too).
    // It still reports what was left.
    [PowerPointFact]
    public void TheCleanUpEndsOnlyAPowerPointTheTestStarted()
    {
        var host = new PowerPointHost(() => false, appRunning: () => false);
        using var client = new PowerPointClient(); // stands for an app's PowerPoint
        var thereAtStart = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => NothingLeft(host, [client.Pid], () => false));
        Assert.Contains($"[{client.Pid}]", thereAtStart.Message);
        Assert.True(client.Running);
        var appRuns = Assert.ThrowsAny<Xunit.Sdk.XunitException>(() => NothingLeft(host, [], () => true));
        Assert.Contains($"[{client.Pid}]", appRuns.Message);
        Assert.True(client.Running);
    }

    // Item 1, 3, 4: a PowerPoint another program started is never quit or ended, also when the call takes too long, and gets
    // its own settings back.
    [PowerPointFact]
    public void APowerPointAnotherProgramStartedIsNeitherQuitNorEndedAndGetsItsSettingsBack()
    {
        using var folder = new TempFolder();
        string deck = Deck(folder);
        var host = new PowerPointHost(() => false, appRunning: () => false, limit: TimeSpan.FromSeconds(8));
        using (var client = new PowerPointClient())
        {
            try
            {
                client.Do(app => { app.DisplayAlerts = AlertsAll; app.AutomationSecurity = SecurityByUi; return 0; });
                Assert.Equal(19, CountSlides(host, deck));
                Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
                Assert.Null(host.LastStarted);
                Assert.Contains("not started by this server", host.LastEnd);
                Assert.Equal((AlertsAll, SecurityByUi, 0), client.Do(app => ((int)app.DisplayAlerts, (int)app.AutomationSecurity, (int)app.Presentations.Count)));

                var refused = Assert.Throws<PowerPointRefusedException>(() => host.Run((app, session) =>
                {
                    Thread.Sleep(TimeSpan.FromSeconds(15));
                    return 0;
                }));
                Assert.Contains($"process {client.Pid}", refused.Message);
                Assert.Contains("left running", refused.Message);
                Assert.True(client.Running);
                Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
                Assert.Equal((AlertsAll, SecurityByUi), client.Do(app => ((int)app.DisplayAlerts, (int)app.AutomationSecurity)));
            }
            finally { host.WaitIdle(TimeSpan.FromSeconds(120)); }
        }
        NothingLeft(host);
    }

    // Item 2, 4 ("quit only when nothing else was opened"): another program attached to the server's PowerPoint during the
    // call and opened a deck: not quit, not ended, settings back (ForceDisable was left behind before).
    [PowerPointFact]
    public void TheServersPowerPointIsNotQuitWhenADeckOfAnotherProgramIsOpenInIt()
    {
        using var folder = new TempFolder();
        string deck = Deck(folder), other = Deck(folder, "other.pptx");
        var host = new PowerPointHost(() => false, appRunning: () => false, foreignWindow: (_, _) => false, endWait: TimeSpan.FromSeconds(5));
        PowerPointClient? client = null;
        try
        {
            host.Run((app, session) =>
            {
                client = new PowerPointClient();
                client.Open(other);
                return CountSlides0(app, session, deck);
            });
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
            Assert.Equal(host.LastStarted, client!.Pid);
            Assert.Contains("not quit: 1 presentation(s) this server did not open", host.LastEnd);
            Assert.True(client.Running, host.LastEnd);
            Assert.Equal((1, AlertsNone, SecurityLow), client.Do(app => ((int)app.Presentations.Count, (int)app.DisplayAlerts, (int)app.AutomationSecurity)));
        }
        finally
        {
            host.WaitIdle(TimeSpan.FromSeconds(120));
            client?.Dispose();
        }
        NothingLeft(host);
    }

    private static int CountSlides0(dynamic app, PowerPointHost.Session session, string deck) =>
        (int)session.Hold(PowerPointHost.Open(app, session, deck, readOnly: true, withWindow: false).Slides).Count;

    // Once attached, a slide show PowerPoint reports is refused even when no slide show window was seen before.
    [PowerPointFact]
    public void ASlideShowInThePowerPointTheCallGetsIsRefused()
    {
        using var folder = new TempFolder();
        string deck = Deck(folder);
        var host = new PowerPointHost(() => false, slideShowOpen: () => false, appRunning: () => false);
        using (var client = new PowerPointClient())
        {
            try
            {
                client.Open(deck, window: true);
                client.StartShow();
                var refused = Assert.Throws<PowerPointRefusedException>(() => host.Run((app, session) => 0));
                Assert.Contains("slide show", refused.Message);
                Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
                Assert.Equal(1, client.Do(app => (int)app.SlideShowWindows.Count));
            }
            finally { host.WaitIdle(TimeSpan.FromSeconds(120)); }
        }
        NothingLeft(host);
    }

    // Item 2: an app running, a show on air or a window the server did not open keep the server's PowerPoint from Quit and
    // kill; a client holding it keeps using it.
    [PowerPointFact]
    public void AnAppRunningKeepsTheServersPowerPointFromQuitAndKill() =>
        Kept(appRunning: () => true, foreignWindow: (_, _) => false, onAir: () => false, "not quit: Axicultuss, Axicultus or Easislides is running");

    [PowerPointFact]
    public void AForeignWindowKeepsTheServersPowerPointFromQuitAndKill() =>
        Kept(appRunning: () => false, foreignWindow: (_, _) => true, onAir: () => false, "not quit: it shows a window this server did not open");

    private void Kept(Func<bool> appRunning, Func<int, IReadOnlyCollection<IntPtr>, bool> foreignWindow, Func<bool> onAir, string expected)
    {
        using var folder = new TempFolder();
        string deck = Deck(folder);
        var host = new PowerPointHost(onAir, appRunning: appRunning, foreignWindow: foreignWindow, endWait: TimeSpan.FromSeconds(5));
        PowerPointClient? client = null;
        try
        {
            host.Run((app, session) =>
            {
                client = new PowerPointClient();
                return CountSlides0(app, session, deck);
            });
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
            Assert.Contains(expected, host.LastEnd);
            Assert.Contains("left running", host.LastEnd);
            Assert.True(client!.Running, host.LastEnd);
            Assert.Equal(("16.0", SecurityLow), client.Do(app => ((string)app.Version, (int)app.AutomationSecurity)));
        }
        finally
        {
            host.WaitIdle(TimeSpan.FromSeconds(120));
            client?.Dispose();
        }
        NothingLeft(host);
    }

    // The real window check: a client makes the server's PowerPoint show its frame (as a person starting PowerPoint would).
    [PowerPointFact]
    public void AWindowShownByAnotherProgramIsSeen()
    {
        using var folder = new TempFolder();
        string deck = Deck(folder);
        var host = new PowerPointHost(() => false, appRunning: () => false, endWait: TimeSpan.FromSeconds(5));
        PowerPointClient? client = null;
        try
        {
            host.Run((app, session) =>
            {
                client = new PowerPointClient();
                client.Show();
                return CountSlides0(app, session, deck);
            });
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
            Assert.Contains("not quit: it shows a window this server did not open", host.LastEnd);
            Assert.True(client!.Running, host.LastEnd);
        }
        finally
        {
            host.WaitIdle(TimeSpan.FromSeconds(120));
            client?.Dispose();
        }
        NothingLeft(host);
    }

    // A deck that does not open: the frame PowerPoint showed for it is the server's, not a person's.
    [PowerPointFact]
    public void ADeckThatDoesNotOpenInAWindowLeavesNoPowerPoint()
    {
        using var folder = new TempFolder();
        string deck = Deck(folder, "damaged.pptx");
        int altered = 0;
        using (var zip = System.IO.Compression.ZipFile.Open(deck, System.IO.Compression.ZipArchiveMode.Update))
            foreach (var slide in zip.Entries.Where(e => e.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal)).ToList())
            {
                string xml;
                using (var reader = new StreamReader(slide.Open())) xml = reader.ReadToEnd();
                if (!xml.Contains("r:embed=\"")) continue;
                altered++;
                using var writer = new StreamWriter(slide.Open());
                writer.BaseStream.SetLength(0);
                writer.Write(xml.Replace("r:embed=\"", "r:embed=\"a b\" cstate=\"")); // (shows the frame, then fails; other damage fails before it)
            }
        Assert.NotEqual(0, altered);
        var host = new PowerPointHost(() => false, appRunning: () => false);
        Assert.Throws<PowerPointFailedException>(() => host.Run((app, session) =>
        {
            PowerPointHost.Open(app, session, deck, readOnly: false, withWindow: true);
            return 0;
        }));
        NothingLeft(host);
        Assert.Contains("; quit", host.LastEnd);
    }

    // An app that runs at the end of a test keeps the clean-up from the kill: a shown PowerPoint must end without it.
    [PowerPointFact]
    public void AShownPowerPointOfATestEndsWithoutAKill()
    {
        var client = new PowerPointClient();
        try { client.Show(); }
        finally { client.Dispose(); }
        Assert.False(client.Killed);
        Assert.False(client.Running);
    }

    // Item 3: the kill after a Quit looks again; an app started after the Quit keeps the PowerPoint (another program holds
    // it, so it does not end). With nothing else there, it is ended as before.
    [PowerPointFact]
    public void TheKillAfterAQuitLooksAgain()
    {
        foreach (bool appLater in new[] { true, false })
        {
            using var folder = new TempFolder();
            string deck = Deck(folder);
            bool app = false;
            var host = new PowerPointHost(() => false, appRunning: () => app, foreignWindow: (_, _) => false, endWait: TimeSpan.FromSeconds(5));
            PowerPointClient? client = null;
            try
            {
                host.Run((a, session) =>
                {
                    client = new PowerPointClient();
                    return CountSlides0(a, session, deck);
                });
                app = appLater;
                Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
                Assert.Contains("; quit", host.LastEnd);
                if (appLater)
                {
                    Assert.Contains("left running because Axicultuss, Axicultus or Easislides is running", host.LastEnd);
                    Assert.True(client!.Running, host.LastEnd);
                }
                else
                {
                    Assert.Contains("killed", host.LastEnd);
                    Assert.False(client!.Running, host.LastEnd);
                }
            }
            finally
            {
                host.WaitIdle(TimeSpan.FromSeconds(120));
                client?.Dispose();
            }
            NothingLeft(host);
        }
    }

    // Item 3: past the limit, the server's own PowerPoint is not ended while an app runs; the answer says so.
    [PowerPointFact]
    public void ACallPastTheLimitLeavesTheServersPowerPointWhileAnAppRuns()
    {
        bool app = false;
        var host = new PowerPointHost(() => false, appRunning: () => app, limit: TimeSpan.FromSeconds(4));
        try
        {
            var refused = Assert.Throws<PowerPointRefusedException>(() => host.Run((a, session) =>
            {
                app = true;
                Thread.Sleep(TimeSpan.FromSeconds(12));
                return 0;
            }));
            Assert.Contains("was left running because Axicultuss, Axicultus or Easislides is running", refused.Message);
            Assert.NotEmpty(PowerPointHost.Pids());
        }
        finally { NothingLeft(host); }
        Assert.Contains("not quit", host.LastEnd);
    }

    // Item 6: the mark is looked at again after the wait for the previous call (it appeared while the call waited).
    [PowerPointFact]
    public void ACallThatWaitedIsRefusedWhenTheMarkAppearedMeanwhile()
    {
        bool onAir = false;
        var host = new PowerPointHost(() => onAir, appRunning: () => false);
        try
        {
            using var started = new ManualResetEventSlim();
            var first = Task.Run(() => host.Run((app, session) =>
            {
                started.Set();
                Thread.Sleep(TimeSpan.FromSeconds(4));
                return 1;
            }));
            Assert.True(started.Wait(TimeSpan.FromSeconds(60)));
            int asked = 0;
            var second = Task.Run(() => host.Run((app, session) => ++asked));
            Thread.Sleep(500); // the second call waits for the first
            onAir = true;
            Assert.Equal(1, first.Result);
            var refused = Assert.Throws<AggregateException>(() => second.Result).InnerException;
            Assert.Contains("on air", Assert.IsType<PowerPointRefusedException>(refused).Message);
            Assert.Equal(0, asked);
        }
        finally { NothingLeft(host); }
    }

    // Item 6: the mark appearing between two slide pictures stops pptx_render: no picture is answered or left.
    [PowerPointFact]
    public void TheMarkAppearingDuringARenderStopsIt()
    {
        using var folder = new TempFolder();
        string deck = Deck(folder);
        // The render asks the mark: before the call (1), at the call (2), after the wait (3), before PowerPoint starts (4),
        // before slide 1 (5), before slide 2 (6).
        int asked = 0;
        var host = new PowerPointHost(() => ++asked >= 6, appRunning: () => false);
        var before = Directory.Exists(RenderTools.RenderRoot) ? Directory.GetDirectories(RenderTools.RenderRoot, "render-*") : [];
        try
        {
            var refused = Assert.Throws<McpException>(() => new RenderTools(host).PptxRender(deck, "1-3"));
            Assert.Contains("on air", refused.Message);
            Assert.True(asked >= 6, $"asked {asked} times");
            Assert.Equal(before, Directory.GetDirectories(RenderTools.RenderRoot, "render-*"));
        }
        finally { NothingLeft(host); }
    }

    // Item 6: the mark appearing before PowerPoint saves the refit copy refuses the edit; the deck is as it was.
    [PowerPointFact]
    public void TheMarkAppearingBeforeTheRefitIsSavedRefusesTheEdit()
    {
        using var root = new WriteRoot();
        // The refit asks the mark: at the call (1), after the wait (2), before PowerPoint starts (3), before the Save (4).
        int asked = 0;
        var host = new PowerPointHost(() => ++asked >= 4, appRunning: () => false);
        root.Refit = new PowerPointRefit(host);
        string deck = root.Folder.File(@"주일예배\설교-주일오전.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        root.Recipe(deck);
        string sha = Bytes.Sha(deck);
        try
        {
            var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(17, PowerPointTests.VerseBox, "■ 1절", "짧은 구절")]));
            Assert.Contains("on air", refused.Message);
            Assert.Contains("nothing was saved", refused.Message);
            Assert.True(asked >= 4, $"asked {asked} times");
            Assert.Equal(sha, Bytes.Sha(deck));
            Assert.False(Directory.Exists(Path.Combine(root.Mcp, "backup")));
            // On air, the server's PowerPoint is not quit (a show may attach to it); the refit's window has made it visible,
            // so it does not exit by itself either: it is left running, and the answer's log says why.
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            Assert.Contains("not quit: a show is on air", host.LastEnd);
            Assert.Contains("left running", host.LastEnd);
        }
        finally { EndLeftovers(host); }
    }

    // Ends what the test's own call left on purpose (a PowerPoint the test started).
    private void EndLeftovers(PowerPointHost host)
    {
        host.WaitIdle(TimeSpan.FromSeconds(120));
        EndTheTestsOwn(PowerPointHost.Pids(), atStart, PowerPointHost.AppRunning);
        Assert.Empty(PowerPointHost.Pids());
    }

    // Ends, by id, the PowerPoints the test started: started for automation after the test began, and only while no app
    // runs (Axicultuss, Axicultus and Easislides start theirs with /AUTOMATION too).
    private static void EndTheTestsOwn(int[] pids, int[] atStart, Func<bool> appRunning)
    {
        if (appRunning()) return;
        foreach (int pid in pids.Except(atStart).Where(PowerPointHost.StartedForAutomation))
        {
            try { using var process = Process.GetProcessById(pid); process.Kill(); process.WaitForExit(TimeSpan.FromSeconds(10)); }
            catch (ArgumentException) { }
            PowerPointClient.WaitUnlisted(pid);
        }
    }

    private static PptxOperation SetText(int slide, uint shape, params string[] paragraphs) =>
        new("set_text", slide, shape, paragraphs.Select(p => JsonSerializer.SerializeToElement(p)).ToArray());

    // Item 7: a refit that needs a window is refused in an app's hidden PowerPoint (a window would show it for good);
    // a refit without a window and pptx_render go on working there.
    [PowerPointFact]
    public void AnAppsHiddenPowerPointIsNotGivenAWindow()
    {
        using var root = new WriteRoot();
        var host = new PowerPointHost(() => OnAirMark.Exists(root.MarkName), appRunning: () => false);
        root.Refit = new PowerPointRefit(host);
        string deck = root.Folder.File(@"주일예배\설교-주일오전.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        root.Recipe(deck);
        string sha = Bytes.Sha(deck);
        using (var client = new PowerPointClient())
        {
            try
            {
                var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(17, PowerPointTests.VerseBox, "■ 1절", "짧은 구절")]));
                Assert.Contains("Close Axicultuss/Axicultus and try again", refused.Message);
                Assert.Equal(sha, Bytes.Sha(deck));
                Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
                Assert.Equal(0, client.Do(app => (int)app.Visible));

                var fit = Assert.Single(root.Tools.PptxEdit(deck, [SetText(9, PowerPointTests.TitleTag, "『다른 제목』")]).Refitted!);
                Assert.NotNull(fit.Box);
                var (rendered, _) = RenderTools.Render(host, deck, "1");
                Assert.Single(rendered.Slides);
                Directory.Delete(rendered.Folder, recursive: true);
                Assert.True(host.WaitIdle(TimeSpan.FromSeconds(60)));
                Assert.Equal(0, client.Do(app => (int)app.Visible));
            }
            finally { host.WaitIdle(TimeSpan.FromSeconds(120)); }
        }
        NothingLeft(host);
    }

    // Review part 3, item 1, now the fallback's rule (task 3.0): when the private desktop cannot be made the job runs on the
    // normal desktop, and there, while an app runs, a refit that needs a window is refused in the server's own PowerPoint too
    // (the end could not quit it, and a PowerPoint that has shown a window does not exit when released). It is refused
    // before the copy opens, so no window is ever shown; the PowerPoint, hidden with nothing open, exits when released.
    // A refit without a window goes on working. The answers say which way PowerPoint ran and why.
    [PowerPointFact]
    public void WhenThePrivateDesktopCannotBeMadeTheFallbackRefusesAWindowRefitWhileAnAppRuns()
    {
        using var root = new WriteRoot();
        var host = new PowerPointHost(() => OnAirMark.Exists(root.MarkName), appRunning: () => true, privateDesktop: () => true, onAirMark: root.MarkName)
        {
            MakeDesktop = _ => IntPtr.Zero,
        };
        root.Refit = new PowerPointRefit(host);
        string deck = root.Folder.File(@"주일예배\설교-주일오전.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        root.Recipe(deck);
        string sha = Bytes.Sha(deck);
        var shown = new ConcurrentBag<int>();
        using var stop = new CancellationTokenSource();
        var watch = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                foreach (int pid in PowerPointHost.Pids())
                    if (PowerPointHost.VisibleWindows(pid).Count > 0) shown.Add(pid);
                Thread.Sleep(20);
            }
        });
        try
        {
            var refused = Assert.Throws<McpException>(() => root.Tools.PptxEdit(deck, [SetText(17, PowerPointTests.VerseBox, "■ 1절", "짧은 구절")]));
            Assert.Contains("Close Axicultuss/Axicultus and try again; nothing was changed", refused.Message);
            Assert.Contains("PowerPoint on the normal desktop, because the private desktop could not be made (error", refused.Message);
            Assert.Equal(sha, Bytes.Sha(deck));
            Assert.Null(host.LastHelper);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            Assert.NotNull(host.LastStarted);
            Assert.Contains("own True", host.LastEnd);
            Assert.Contains("not quit: Axicultuss, Axicultus or Easislides is running", host.LastEnd);
            Assert.Contains($"{host.LastStarted} exited", host.LastEnd);

            var fit = Assert.Single(root.Tools.PptxEdit(deck, [SetText(9, PowerPointTests.TitleTag, "『다른 제목』")]).Refitted!);
            Assert.NotNull(fit.Box);
            Assert.StartsWith("PowerPoint on the normal desktop, because the private desktop could not be made", fit.PowerPoint);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            Assert.Contains($"{host.LastStarted} exited", host.LastEnd);

            // The helper cannot be started: the same fallback, named.
            host.MakeDesktop = new PowerPointHost(() => false).MakeDesktop;
            host.HelperPath = root.Folder.File("missing.exe");
            var (rendered, _) = RenderTools.Render(host, deck, "1");
            Assert.StartsWith("PowerPoint on the normal desktop, because the PowerPoint helper could not be started", rendered.PowerPoint);
            Directory.Delete(rendered.Folder, recursive: true);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            PowerPointDesktopTests.NoDesktopOfOursLeft();
        }
        finally
        {
            stop.Cancel();
            watch.Wait();
            NothingLeft(host);
        }
        Assert.Empty(shown);
    }

    // Item 5: a deck with a password fails at once instead of asking; one with only a modify password is drawn read-only,
    // and its refit (which saves) is refused, never asked.
    [PowerPointFact]
    public void ADeckWithAPasswordIsNeverAskedFor()
    {
        foreach (bool onPrivateDesktop in new[] { true, false }) APasswordIsNeverAskedFor(onPrivateDesktop);
    }

    private void APasswordIsNeverAskedFor(bool onPrivateDesktop)
    {
        using var folder = new TempFolder();
        string source = Deck(folder, "source.pptx");
        string openPassword = folder.File("open.ppt"), modifyPassword = folder.File("modify.pptx");
        var host = new PowerPointHost(() => false, appRunning: () => false, limit: TimeSpan.FromSeconds(30), privateDesktop: onPrivateDesktop ? () => true : null, onAirMark: PowerPointHelperReviewTests.NewMark());
        try
        {
            host.Run((app, session) =>
            {
                foreach (var (path, format, open, modify) in new[] { (openPassword, 1, "secret", ""), (modifyPassword, 24, "", "secret") })
                {
                    dynamic presentation = PowerPointHost.Open(app, session, source, readOnly: true, withWindow: false);
                    if (open.Length > 0) presentation.Password = open;
                    if (modify.Length > 0) presentation.WritePassword = modify;
                    presentation.SaveAs(path, format);
                }
                return 0;
            });
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));

            var watch = Stopwatch.StartNew();
            var refused = Assert.Throws<McpException>(() => new RenderTools(host).PptxRender(openPassword));
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{watch.Elapsed} {refused.Message}");
            Assert.DoesNotContain("did not finish", refused.Message);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));

            var (drawn, _) = RenderTools.Render(host, modifyPassword, "1");
            Assert.Single(drawn.Slides);
            Directory.Delete(drawn.Folder, recursive: true);
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));

            watch.Restart();
            var notRefitted = Assert.Throws<ShrinkRefitException>(() => new PowerPointRefit(host).Refit(CopyOf(modifyPassword, folder),
                [new ShrinkTarget(17, PowerPointTests.VerseBox, "normAutofit")]));
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), $"{watch.Elapsed} {notRefitted.Message}");
            Assert.DoesNotContain("did not finish", notRefitted.Message);
            Assert.Equal(onPrivateDesktop, !notRefitted.Message.Contains("normal desktop"));
        }
        finally { NothingLeft(host); }
    }

    // In the refit's temp folder, as pptx_edit makes it (the helper opens nothing else).
    private static string CopyOf(string deck, TempFolder folder)
    {
        string copy = Path.Combine(PptxEditor.RefitRoot, "test-" + Guid.NewGuid().ToString("N"), Path.GetFileName(deck));
        Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
        File.Copy(deck, copy);
        return copy;
    }

    // Item 8: PowerPoint finds a box inside a group, as the editor does.
    [PowerPointFact]
    public void TheRefitFindsABoxInsideAGroup()
    {
        using var root = new WriteRoot();
        var host = new PowerPointHost(() => OnAirMark.Exists(root.MarkName), appRunning: () => false, privateDesktop: () => true, onAirMark: root.MarkName);
        root.Refit = new PowerPointRefit(host);
        string deck = root.Folder.File(@"주일예배\설교-주일오전.pptx");
        File.Copy(PowerPointTests.RealSermon, deck);
        root.Recipe(deck);
        try
        {
            // Group the verse box of slide 17 with another shape of the slide, in a copy that becomes the deck.
            string grouped = root.Folder.File("grouped.pptx");
            File.Copy(deck, grouped);
            host.Run((app, session) =>
            {
                dynamic presentation = PowerPointHost.Open(app, session, grouped, readOnly: false, withWindow: false);
                dynamic shapes = session.Hold(session.Hold(session.Hold(presentation.Slides).Item(17)).Shapes);
                // The verse box is the slide's only shape: a small rectangle joins it in the group.
                session.Hold(shapes.AddShape(1, 0, 0, 10, 10));
                int verse = 0, other = 0;
                for (int i = 1; i <= (int)shapes.Count; i++)
                {
                    dynamic shape = session.Hold(shapes.Item(i));
                    if ((uint)(int)shape.Id == PowerPointTests.VerseBox) verse = i;
                    else if (other == 0) other = i;
                }
                Assert.True(verse > 0 && other > 0, $"slide 17: verse box at {verse}, another shape at {other}");
                session.Hold(session.Hold(shapes.Range(new object[] { verse, other })).Group());
                presentation.Save();
                return 0;
            });
            Assert.True(host.WaitIdle(TimeSpan.FromSeconds(120)));
            File.Copy(grouped, deck, overwrite: true);
            Assert.Contains(PptxReader.Read(deck).Slides[16].Shapes, s => s.Id == PowerPointTests.VerseBox);

            var result = root.Tools.PptxEdit(deck, [SetText(17, PowerPointTests.VerseBox, "■ 1절", "짧은 구절")]);
            Assert.Equal(new ShrinkFit(17, PowerPointTests.VerseBox, null, null, PowerPoint: PowerPointHost.OnPrivateDesktopPath), Assert.Single(result.Refitted!));
        }
        finally { NothingLeft(host); }
    }
}

/// <summary>The host's helpers and the rules that need no PowerPoint.</summary>
public class PowerPointHostHelperTests
{
    [Fact]
    public void TheCommandLineOfAProcessIsRead()
    {
        string? line = PowerPointHost.CommandLine(Environment.ProcessId);
        Assert.NotNull(line);
        Assert.Contains(Path.GetFileNameWithoutExtension(Environment.ProcessPath!), line, StringComparison.OrdinalIgnoreCase);
        Assert.False(PowerPointHost.StartedForAutomation(Environment.ProcessId));
        Assert.Null(PowerPointHost.CommandLine(-1));
    }

    // Item 9: a shrink box still overflowing with no shrink saved gets a note; one shrunk as far as it goes and one that fits do not.
    [Fact]
    public void AnOverflowingBoxWithoutShrinkIsNamed()
    {
        var fits = new[] { new ShrinkFit(1, 2, null, null), new ShrinkFit(1, 3, 25000, 20000), new ShrinkFit(2, 2, null, null), new ShrinkFit(3, 4, null, null, new ShapeBox(1, 2, 3, 4)) };
        var noted = PowerPointRefit.Noted(fits, new HashSet<(int, uint)> { (1, 2), (1, 3), (3, 4) });
        Assert.Equal([PowerPointRefit.OverflowNote, null, null, null], noted.Select(f => f.Note));
    }
}
