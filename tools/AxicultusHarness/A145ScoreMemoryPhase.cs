// The a145 phase: the app's memory as it is left to itself (nothing is collected here) after a song and after a deck of scores
// (A145_DECK, a .pptx; copied into the run's work folder) are on the output pane and the captions have read it.
// No show is started and no OS input is used. tools\AxicultussHarness has the same phase for the WinForms app. [A145] NOTE lines.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Axicultus.Wpf;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private static async Task A145Phase()
    {
        Ctx("a145");
        if (Environment.GetEnvironmentVariable("A145_DECK") is not { Length: > 0 } from) { Log("A145", "FAIL A145_DECK names no deck"); return; }
        string deck = Path.Combine(Directory.CreateDirectory(Path.Combine(_work, "a145")).FullName, "a145.pptx");
        File.Copy(from, deck, true);
        static void Told(string what)
        {
            using var process = Process.GetCurrentProcess();
            Log("A145", $"NOTE {what}: private {process.PrivateMemorySize64 >> 20} MB, .NET heap live {GC.GetTotalMemory(false) >> 20} MB, committed {GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes >> 20} MB");
        }
        _vm.LoadQueue([
            new LiveQueueItem("a145:1", "a145 song", LiveItemKinds.Song) { Lyrics = "[1]\nfirst line\n[2]\nsecond line" },
            new LiveQueueItem("ppt:a145", "a145", LiveItemKinds.PowerPoint) { ContentPath = deck }]);
        Told("start");
        foreach (var (what, row) in new[] { ("song", 0), ("score deck", 1) })
        {
            Ctx("a145 " + what);
            _vm.SelectedItem = _vm.Queue[row];
            await Settle(1500);
            await Exec("CopyPreviewToOutputCommand", null, 0);
            for (int s = 3; s <= 15; s += 3) { await Settle(3000); Told($"{what}, {s} s"); }
        }
        var captions = _main.CaptionTab!;
        Log("A145", $"NOTE caption tab never shown: loaded {captions.IsLoaded}, follows the screen {captions.ScreenMode.IsChecked}, deck '{captions.DeckLabel.Text}'");
        Ctx("a145 caption put on air from the live tab");
        var air = captions.Strip.AirButton;
        void Press() => ((System.Windows.Automation.Provider.IInvokeProvider)new System.Windows.Automation.Peers.ButtonAutomationPeer(air).GetPattern(System.Windows.Automation.Peers.PatternInterface.Invoke)).Invoke();
        var session = _sp.GetRequiredService<Axicultus.Wpf.Captions.CaptionSession>();
        Press(); await Settle(6000);
        Log("A145", $"NOTE on air from the live tab: visible {session.Visible}, loaded {captions.IsLoaded}, deck {Path.GetFileName(session.Deck?.Path ?? "none")}, row image {session.PublicImage != null}");
        Press(); await Settle(1000);
        Ctx("a145 caption tab shown");
        _main.ShowCaptionTab(true);
        for (int s = 3; s <= 12; s += 3) { await Settle(3000); Told($"score deck, caption tab shown, {s} s"); }
        _main.ShowCaptionTab(false);
        await Task.WhenAny(Task.WhenAll(captions.ScorePreparation, captions.LyricsReading), Task.Delay(40_000));
        await Settle(5000);
        Told($"score deck, lyrics read ({captions.LyricsReading.Status}, {captions.DeckLabel.Text})");
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        await Settle(1000);
        Told("score deck, collected by the phase (what is really kept)");
    }
}