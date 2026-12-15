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
