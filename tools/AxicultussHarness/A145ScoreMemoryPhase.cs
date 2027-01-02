// The a145 phase: the app's memory as it is left to itself (nothing is collected here) after a song and after a deck of scores
// (A145_DECK, a .pptx; copied into the run's work folder) are on the output pane and the captions have read it.
// No show is started and no OS input is used. tools\AxicultusHarness has the same phase for the WPF app. [A145] NOTE lines.
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Axicultus;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private static async Task A145Phase(FrmMain form)
    {
        Stage("a145");
        if (Environment.GetEnvironmentVariable("A145_DECK") is not { Length: > 0 } from) { _failed++; Log("A145", "FAIL A145_DECK names no deck"); return; }
        string deck = Path.Combine(Directory.CreateDirectory(Path.Combine(Gf.Paths.Root, "a145")).FullName, "a145.pptx");
        File.Copy(from, deck, true);
        static void Told(string what)
        {
            using var process = Process.GetCurrentProcess();
            Log("A145", $"NOTE {what}: private {process.PrivateMemorySize64 >> 20} MB, .NET heap live {GC.GetTotalMemory(false) >> 20} MB, committed {GC.GetGCMemoryInfo(GCKind.Any).TotalCommittedBytes >> 20} MB");
        }
        if (!await OpenOwnList(form, "99.a145", [new("D10245", "우리교회말씀", "복음성가", ""), new("P1", deck, "", "")])) { _failed++; Log("A145", "FAIL the list is open"); return; }
        Told("start");
        foreach (var (what, row) in new[] { ("song", 0), ("score deck", 1) })
        {
            Step("a145 " + what);
            A135SelectNow(form, row);
            await Settle(1500);
            Call(form, "CopyPreviewToOutput");
            for (int s = 3; s <= 15; s += 3) { await Settle(3000); Told($"{what}, {s} s"); }
        }
        var captions = form.CaptionTab!;
        Log("A145", $"NOTE caption tab never shown: loaded {captions.IsLoaded}, follows the screen {captions.ScreenMode.IsChecked}, deck '{captions.DeckLabel.Text}'");
        Step("a145 caption tab shown");
        form.ShowCaptionTab(true);
        for (int s = 3; s <= 12; s += 3) { await Settle(3000); Told($"score deck, caption tab shown, {s} s"); }
        form.ShowCaptionTab(false);
        await Task.WhenAny(Task.WhenAll(captions.ScorePreparation, captions.LyricsReading), Task.Delay(40_000));
        await Settle(5000);
        Told($"score deck, lyrics read ({captions.LyricsReading.Status}, {captions.DeckLabel.Text})");
        GC.Collect(2, GCCollectionMode.Aggressive, true, true);
        GC.WaitForPendingFinalizers();
        await Settle(1000);
        Told("score deck, collected by the phase (what is really kept)");
    }
}