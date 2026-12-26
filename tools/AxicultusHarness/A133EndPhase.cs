using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Wpf;
using Axicultus.Wpf.Shell;

namespace Harness;

// a133: no PowerPoint window stays over all others when the app ends during a show.
// a133close (last): a copy of the list's first deck is live when the main window is closed.
// a133kill (alone): the same, and this process is ended the hard way. Its PowerPoint stays, with the show topmost.
// a133after (alone, the next run, with -KeepState): what the app's start does about that. Nothing here ends PowerPoint.
internal static partial class Program
{
    private static async Task<bool> A133DeckLive()
    {
        string? file = _vm.Queue.FirstOrDefault(q => q.Kind.Contains("Power", StringComparison.OrdinalIgnoreCase) && File.Exists(q.ContentPath))?.ContentPath;
        if (file is null) { A133(false, "the copy's list has no deck"); return false; }
        string copy = Path.Combine(Directory.CreateDirectory(Path.Combine(_work, "a133")).FullName, "a133 end" + Path.GetExtension(file));
        File.Copy(file, copy, true);
        File.SetAttributes(copy, FileAttributes.Normal);
        _vm.LoadQueue([new LiveQueueItem("a133-end", "a133 end", LiveItemKinds.PowerPoint) { ContentPath = copy }]);
        _vm.SelectedItem = _vm.Queue[0];
        for (int i = 0; i < 150 && _vm.PowerPoint.State != Axicultus.Wpf.Rendering.PowerPointPreviewState.Ready; i++) await Idle(200);
        await Exec("GoLiveCommand", null, 500);
        for (int i = 0; i < 200 && A133Show() is not { Handle: not 0 }; i++) await Idle(100);
        await Idle(1500);
        bool over = A133Show() is { Handle: not 0 } show && A133IsOver(show.Handle, A133Output());
        A133(over && A133TopmostShows() == 1, $"a deck is live, {A133TopmostShows()} topmost show window; {A133State()}");
        return over;
    }

    private static async Task A133ClosePhase()
    {
        Ctx("a133close");
        await A133DeckLive();
    }

    // After the main window has closed and the services are disposed, as App.OnExit does it. The runner tells whether PowerPoint is gone.
    private static void AfterA133Close()
    {
        var watch = Stopwatch.StartNew();
        while (A133TopmostShows() > 0 && watch.ElapsedMilliseconds < 5000) Thread.Sleep(50);
        A133(!_main.IsVisible && A133TopmostShows() == 0, $"the app closed during a show: topmost show windows left {A133TopmostShows()} (waited {watch.ElapsedMilliseconds} ms), main window visible {_main.IsVisible}");
    }

    private static async Task A133KillPhase()
    {
        Ctx("a133kill");
        if (Process.GetProcessesByName("POWERPNT").Length > 1 || !await A133DeckLive()) { A133(false, "not killed"); return; }
        Log("A133", $"NOTE KILL: this process (#{Environment.ProcessId}) ends now; its PowerPoint is #{string.Join(", #", Process.GetProcessesByName("POWERPNT").Select(p => p.Id))}; the driver's exit code is -1");
        Process.GetCurrentProcess().Kill();
        await Task.Delay(Timeout.Infinite);
    }

    private static async Task A133AfterPhase()
    {
        Ctx("a133after");
        int before = A133TopmostShows();
        // (the harness never runs the app's own start, which would open the real profile)
        var watch = Stopwatch.StartNew();
        typeof(App).GetMethod("LowerLeftoverSlideShows", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
        Log("A133", $"NOTE the start-up lowering took {watch.ElapsedMilliseconds} ms");
        await Idle(1000);
        A133(before == 1 && A133TopmostShows() == 0, $"after a killed run: topmost show windows {before}, after the app's start-up lowering {A133TopmostShows()}");
    }
}
