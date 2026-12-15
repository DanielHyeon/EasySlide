// The onair phases (a089 task 2.9): the on-air mark (Local\Axicultus.ShowOnAir) that tells the service preparation server
// (Axicultus.Mcp) a show is on, so it changes no file and starts no PowerPoint meanwhile.
// onair: no mark before; the mark while the output window is open (no show yet) and while a show runs (a text row, no
// PowerPoint); none once the show has stopped and the output is closed; and none after the main window closed (RunAsync).
// onairkill (alone): the mark held with the output open, then this process is ended the hard way (Process.Kill, as Task
// Manager does); the command after the run (README) checks that the mark went with it. It is not killed while any
// PowerPoint runs (one the app started would be left behind). Results are [ONAIR] PASS/FAIL lines. No OS input.
using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Shell;

namespace Harness;

internal static partial class Program
{
    private static bool OnAirMarkThere()
    {
        if (!Mutex.TryOpenExisting(OnAirMark.Name, out var mark)) return false;
        mark.Dispose();
        return true;
    }

    private static void OnAirCheck(bool pass, string what) => Log("ONAIR", $"{(pass ? "PASS" : "FAIL")} {what}");

    private static string OnAirState() =>
        $"output open={_vm.CloseOutputCommand.CanExecute(null)} show={_vm.IsShowRunning} key screen shown={_vm.KeyScreenShown} held by the app={_vm.OnAirMarkHeld} mark there={OnAirMarkThere()}";

    private static async Task OnAirPhase()
    {
        Ctx("onair before");
        OnAirCheck(MainViewModel.OnAirMarkName == OnAirMark.Name, $"the app takes the real mark {OnAirMark.Name} (now '{MainViewModel.OnAirMarkName}')");
        OnAirCheck(!_vm.OnAirMarkHeld && !OnAirMarkThere(), "before any output: no mark: " + OnAirState());
        try
        {
            Ctx("onair open output");
            await Exec("OpenOutputCommand", null, 2000);
            OnAirCheck(_vm.OnAirMarkHeld && OnAirMarkThere(), "the output window open (no show): the mark is there: " + OnAirState());

            var item = _vm.Queue.FirstOrDefault(i => !i.Kind.Contains("Power", StringComparison.OrdinalIgnoreCase)
                && !i.Kind.Contains("Media", StringComparison.OrdinalIgnoreCase) && !i.Kind.Contains("Video", StringComparison.OrdinalIgnoreCase));
            if (item == null) Log("ONAIR", "NOTE no text row in the copy's worship list: the show part is skipped");
            else
            {
                Ctx($"onair go live [{item.Kind}] {item.Title}");
                _vm.SelectedItem = item;
                await Settle(900);
                await Exec("GoLiveCommand", null, 1500);
                OnAirCheck(_vm.IsShowRunning && _vm.OnAirMarkHeld && OnAirMarkThere(), "during the show: the mark is there: " + OnAirState());
                Ctx("onair stop");
                await Exec("StopLiveCommand", null, 1500);
            }
            Ctx("onair close output");
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 2000);
            OnAirCheck(!_vm.IsShowRunning && !_vm.OnAirMarkHeld && !OnAirMarkThere(), "the show stopped and the output closed: the mark is gone: " + OnAirState());
        }
        finally
        {
            if (_vm.IsShowRunning) await Exec("StopLiveCommand", null, 1500);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 2000);
        }
    }

    // After the main window has closed (RunAsync): nothing holds the mark.
    private static void AfterOnAirClose() => OnAirCheck(!OnAirMarkThere(), "after the main window closed: the mark is gone");

    private static async Task OnAirKillPhase()
    {
        Ctx("onairkill open output");
        await Exec("OpenOutputCommand", null, 2000);
        if (!(_vm.OnAirMarkHeld && OnAirMarkThere()))
        {
            OnAirCheck(false, "not killed: the mark is not there with the output open: " + OnAirState());
            return;
        }
        if (Process.GetProcessesByName("POWERPNT") is { Length: > 0 } running)
        {
            OnAirCheck(false, $"not killed: PowerPoint runs (#{string.Join(", #", running.Select(p => p.Id))}); one the app started would be left behind");
            await Exec("CloseOutputCommand", null, 2000);
            return;
        }
        Ctx("onairkill kill");
        Log("ONAIR", $"NOTE KILL: this process (#{Environment.ProcessId}) ends now with the output open and the mark held; the driver's exit code is -1 and the command after the run must print 'mark absent'");
        Process.GetCurrentProcess().Kill();
        await Task.Delay(Timeout.Infinite);
    }
}
