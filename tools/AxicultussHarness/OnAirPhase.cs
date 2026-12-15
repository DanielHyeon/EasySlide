// The onair phases (a089 task 2.9): the on-air mark (Local\Axicultus.ShowOnAir) that tells the service preparation server
// (Axicultus.Mcp) a show is on, so it changes no file and starts no PowerPoint meanwhile.
// onair: no mark before the show, the mark during it, none after it; and (AfterOnAirClose) none after the main form closed.
// onairkill (alone): the mark held with the show on, then this process is ended the hard way (Process.Kill, as Task Manager
// does); the command after the run (README) checks that the mark went with it. Before the kill it does what closing would
// have done that a kill would leave behind: the screen saver setting given back, the app's PowerPoint let go and gone.
// Both: dual-monitor output only (a single-monitor show is modal), the text-only worship list of captionshow (no PowerPoint
// show), the show stopped in a finally. Results are [ONAIR] PASS/FAIL lines. No OS input.
using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private static bool OnAirMarkThere()
    {
        if (!Mutex.TryOpenExisting(OnAirMark.Name, out var mark)) return false;
        mark.Dispose();
        return true;
    }

    private static void OnAirCheck(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("ONAIR", (pass ? "PASS " : "FAIL ") + what);
    }

    private static string OnAirState(FrmMain form) =>
        $"show={Gf.Show.Running} held by the app={form.OnAirMarkHeld} mark there={OnAirMarkThere()} key screen shown={form.KeyScreen?.Shown == true} camera window={form.CameraWindow != null}";

    private static MethodInfo GoLiveMethod() => typeof(FrmMain).GetMethod("GoLive", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(bool)])!;

    // The show on the text-only list's first row (as captionshow starts it). False, with a NOTE or FAIL line, when it cannot be.
    private static async Task<bool> OnAirShowStart(FrmMain form)
    {
        var output = DisplayInfo.ResolveLaunchDisplays();
        if (!output.Enabled || !output.IsDual)
        {
            Log("ONAIR", $"NOTE SKIPPED: no dual-monitor output in the copy ({output})");
            return false;
        }
        var sessions = Field<ComboBox>(form, "SessionList")!;
        var list = Field<ListView>(form, "WorshipListItems")!;
        if (!sessions.Items.Cast<object>().Any(item => item?.ToString() == ShowList)) { OnAirCheck(false, $"the copy has the text-only worship list '{ShowList}'"); return false; }
        if (Gf.OpenLists.WorshipList != ShowList)
        {
            sessions.SelectedItem = ShowList;
            await Until(() => Gf.OpenLists.WorshipList == ShowList && list.Items.Count > 0, 15_000);
            await Settle(1000);
        }
        string[] ids = [.. list.Items.Cast<ListViewItem>().Select(row => row.SubItems[1].Text)];
        if (Gf.OpenLists.WorshipList != ShowList || ids.Length == 0 || ids.Any(id => id.Length == 0 || id[0] is not ('B' or 'D' or 'T')))
        {
            OnAirCheck(false, $"the worship list '{Gf.OpenLists.WorshipList}' has text rows only: {string.Join(" | ", ids)}; the show is not started");
            return false;
        }
        list.SelectedItems.Clear();
        list.Items[0].Selected = true;
        Call(form, "WorshipListIndexChanged");
        form.CopyPreviewToOutput();
        await Settle(1000);
        Step("onair go live");
        GoLiveMethod().Invoke(form, [true]);
        if (!await Until(() => Gf.Show.Running && Field<FrmLaunchShow>(form, "LiveShow") is { Visible: true }, 10_000))
        {
            OnAirCheck(false, "the show started within 10 s: " + OnAirState(form));
            return false;
        }
        await Settle(1000);
        return true;
    }

    private static async Task OnAirShowStop(FrmMain form)
    {
        if (!Gf.Show.Running) return;
        Step("onair stop");
        GoLiveMethod().Invoke(form, [false]);
        await Until(() => !Gf.Show.Running, 10_000);
        await Settle(1000);
    }

    // a089 review 1: a show with a PowerPoint slide show stopped as the Stop button does (GoLive(false)). The mark must stay
    // until the app's PowerPoint clean-up has reported that no slide show of the app is left (Gf.Show.PowerPointShowMayBeUp
    // false). Sampled from another thread, as the server sees it: the mark first, then the clean-up state (which turns false
    // before the mark is let go), so a sample with the mark gone and the clean-up still pending is a real FAIL. The times of
    // "Running false", "clean-up done" and "mark gone" are logged (ms after the stop was asked).
    private static async Task OnAirPowerPointStop(FrmMain form, string what)
    {
        if (!Gf.Show.Running) return;
        OnAirCheck(form.OnAirMarkHeld && OnAirMarkThere(), $"{what}: while the PowerPoint slide show runs the mark is there: " + OnAirState(form));
        var clock = Stopwatch.StartNew();
        long showOff = -1, cleanedUp = -1, markGone = -1;
        int samples = 0;
        string? early = null;
        bool markAtShowOff = false, pendingAtShowOff = false, seenShowOff = false;
        // (after the app's own handler: the mark as the app left it at "Running false")
        void Running(object? sender, EventArgs e)
        {
            if (Gf.Show.Running || seenShowOff) return;
            seenShowOff = true;
            (markAtShowOff, pendingAtShowOff) = (OnAirMarkThere(), Gf.Show.PowerPointShowMayBeUp);
        }
        using var stopSampling = new CancellationTokenSource();
        var sampling = Task.Run(() =>
        {
            while (!stopSampling.IsCancellationRequested && markGone < 0)
            {
                bool mark = OnAirMarkThere(); // first the mark, then the state
                bool pending = Gf.Show.PowerPointShowMayBeUp, running = Gf.Show.Running;
                long now = clock.ElapsedMilliseconds;
                samples++;
                if (!running && showOff < 0) showOff = now;
                if (!pending && cleanedUp < 0) cleanedUp = now;
                if (!mark && markGone < 0) markGone = now;
                if (!mark && pending && early == null) early = $"at {now} ms the mark was gone with the clean-up still pending (show running={running})";
                Thread.Sleep(1);
            }
        });
        Gf.Show.RunningChanged += Running;
        try
        {
            Step($"{what} stop");
            GoLiveMethod().Invoke(form, [false]);
            await Until(() => !Gf.Show.Running, 10_000);
            await Task.WhenAny(sampling, Task.Delay(60_000));
        }
        finally
        {
            stopSampling.Cancel();
            Gf.Show.RunningChanged -= Running;
        }
        await sampling;
        await Settle(1000);
        static string At(long ms) => ms < 0 ? "never" : ms + " ms";
        string times = $"Running false at {At(showOff)}, clean-up done at {At(cleanedUp)}, mark gone at {At(markGone)} ({samples} samples)";
        Log("ONAIR", $"NOTE {what}: {times}");
        OnAirCheck(seenShowOff && markAtShowOff && pendingAtShowOff,
            $"{what}: at \"Running false\" the mark was still there and the PowerPoint clean-up still to come (mark there={markAtShowOff}, clean-up pending={pendingAtShowOff})");
        OnAirCheck(early == null && cleanedUp >= 0 && markGone >= cleanedUp,
            $"{what}: the mark went only after the PowerPoint clean-up had finished: {early ?? times}");
        OnAirCheck(!form.OnAirMarkHeld && !OnAirMarkThere(), $"{what}: after the stop the mark is gone: " + OnAirState(form));
    }

    private static async Task OnAirPhase(FrmMain form)
    {
        Stage("onair");
        OnAirCheck(FrmMain.OnAirMarkName == OnAirMark.Name, $"the app takes the real mark {OnAirMark.Name} (now '{FrmMain.OnAirMarkName}')");
        OnAirCheck(!Gf.Show.Running && !form.OnAirMarkHeld && !OnAirMarkThere(), "before the show: no mark: " + OnAirState(form));
        try
        {
            if (!await OnAirShowStart(form)) return;
            OnAirCheck(form.OnAirMarkHeld && OnAirMarkThere(), "during the show: the mark is there: " + OnAirState(form));
            await OnAirShowStop(form);
            OnAirCheck(!Gf.Show.Running && !form.OnAirMarkHeld && !OnAirMarkThere(), "after the show: the mark is gone: " + OnAirState(form));
        }
        catch (Exception ex) { HarnessError("the onair phase", ex); }
        finally { await OnAirShowStop(form); }
    }

    // After the main form has closed (Main, after Application.Run): nothing holds the mark.
    private static void AfterOnAirClose() => OnAirCheck(!OnAirMarkThere(), "after the main form closed: the mark is gone");

    private static async Task OnAirKillPhase(FrmMain form)
    {
        Stage("onairkill");
        try
        {
            if (!await OnAirShowStart(form)) return;
            OnAirCheck(form.OnAirMarkHeld && OnAirMarkThere(), "the show is on and the mark is there before the kill: " + OnAirState(form));
            Step("onairkill clean-up");
            Gf.RestoreScreenSaverSettings();
            Gf.ShutdownPowerpoint(Field<OfficeLib.PowerPoint>(form, "MainPPT")!);
            if (!await Until(() => Process.GetProcessesByName("POWERPNT").Length == 0, 60_000))
            {
                OnAirCheck(false, "not killed: a PowerPoint still runs 60 s after the app let its own go (a kill would leave it behind)");
                return;
            }
            if (!OnAirMarkThere()) { OnAirCheck(false, "not killed: the mark went before the kill: " + OnAirState(form)); return; }
            Step("onairkill kill");
            Log("ONAIR", $"NOTE KILL: this process (#{Environment.ProcessId}) ends now with the show on and the mark held; the driver's exit code is -1 and the command after the run must print 'mark absent'");
            Process.GetCurrentProcess().Kill();
            await Task.Delay(Timeout.Infinite);
        }
        catch (Exception ex) { HarnessError("the onairkill phase", ex); }
        finally { await OnAirShowStop(form); }
    }
}
