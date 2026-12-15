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
using System.Reflection;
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

    private static readonly FieldInfo NativeShowMayExist =
        typeof(MainViewModel).GetField("_nativeShowMayExist", BindingFlags.Instance | BindingFlags.NonPublic)!;

    private static bool NativeShowMayBeUp() => (bool)NativeShowMayExist.GetValue(_vm)!;

    // a089 review 1: a show with a PowerPoint slide show stopped with the live stop (StopLiveCommand), and the output window
    // closed when it is still open (so nothing else holds the mark). The mark must stay until the stop of the slide show has
    // succeeded (_nativeShowMayExist false). Sampled from another thread, as the server sees it: the mark first, then that
    // state (which turns false before the mark can go), so a sample with the mark gone and the state still set is a real FAIL.
    // The times of "Running false", "clean-up done" and "mark gone" are logged (ms after the stop was asked).
    private static async Task OnAirPowerPointStop(string what)
    {
        OnAirCheck(_vm.IsShowRunning && NativeShowMayBeUp() && _vm.OnAirMarkHeld && OnAirMarkThere(),
            $"{what}: while the PowerPoint slide show runs the mark is there: " + OnAirState());
        var clock = Stopwatch.StartNew();
        long showOff = -1, cleanedUp = -1, markGone = -1;
        int samples = 0;
        string? early = null;
        using var stopSampling = new CancellationTokenSource();
        var sampling = Task.Run(() =>
        {
            while (!stopSampling.IsCancellationRequested && markGone < 0)
            {
                bool mark = OnAirMarkThere(); // first the mark, then the state
                bool pending = NativeShowMayBeUp(), running = _vm.IsShowRunning;
                long now = clock.ElapsedMilliseconds;
                samples++;
                if (!running && showOff < 0) showOff = now;
                if (!pending && cleanedUp < 0) cleanedUp = now;
                if (!mark && markGone < 0) markGone = now;
                if (!mark && pending && early == null) early = $"at {now} ms the mark was gone with the slide show's stop not yet done (show running={running})";
                Thread.Sleep(1);
            }
        });
        bool closedByStop = false;
        try
        {
            Ctx($"{what} stop");
            await Exec("StopLiveCommand", null, 3000);
            closedByStop = !_vm.CloseOutputCommand.CanExecute(null);
            if (!closedByStop)
            {
                Ctx($"{what} close output");
                await Exec("CloseOutputCommand", null, 2000);
            }
            await Task.WhenAny(sampling, Task.Delay(60_000));
        }
        finally { stopSampling.Cancel(); }
        await sampling;
        static string At(long ms) => ms < 0 ? "never" : ms + " ms";
        string times = $"Running false at {At(showOff)}, clean-up done at {At(cleanedUp)}, mark gone at {At(markGone)} ({samples} samples; the output window {(closedByStop ? "closed with the stop" : "closed after it")})";
        Log("ONAIR", $"NOTE {what}: {times}");
        OnAirCheck(early == null && cleanedUp >= 0 && markGone >= cleanedUp,
            $"{what}: the mark went only after the slide show's stop had succeeded: {early ?? times}");
        OnAirCheck(!_vm.IsShowRunning && !_vm.OnAirMarkHeld && !OnAirMarkThere(), $"{what}: after the stop the mark is gone: " + OnAirState());
    }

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
