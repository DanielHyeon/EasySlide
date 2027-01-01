// The a144 phase: the memory of the app with a deck, a song and a song on a picture in the preview, three times over, and with
// the songs on the output monitor. No deck is sent and no OS input is used. [A144] NOTE lines; a growth from the second to the
// third time of more than 60 MB is a FAIL.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf;

namespace Harness;

internal static partial class Program
{
    private static async Task A144Phase()
    {
        Ctx("a144");
        if (CopyEditedDecks() is not { Count: > 1 } decks) return;
        string picture = Directory.EnumerateFiles(Path.Combine(_work, "Images"), "*.jpg", SearchOption.AllDirectories).MaxBy(f => new FileInfo(f).Length)!;
        LiveQueueItem Song(int n, string format) => new("a144:" + n, "a144 " + n, LiveItemKinds.Song) { Lyrics = "[1]\nfirst line\n[2]\nsecond line", UseIndividualFormatting = true, FormatData = format };
        List<LiveQueueItem> rows =
        [
            .. decks.Select((d, i) => new LiveQueueItem($"ppt:a144-{i + 1}", Path.GetFileNameWithoutExtension(d.Path), LiveItemKinds.PowerPoint) { ContentPath = d.Path }),
            Song(1, $"26={unchecked((int)0xFF800000)}>29=-1"), Song(2, $"61={picture}>29=-1"),
        ];
        long Private(string what)
        {
            GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            GC.WaitForPendingFinalizers();
            GC.Collect();
            using var process = Process.GetCurrentProcess();
            Log("A144", $"NOTE {what}: private {process.PrivateMemorySize64 >> 20} MB, .NET heap {GC.GetTotalMemory(false) >> 20} MB, slides kept {_vm.PowerPoint.Thumbnails.Count}"
                + $" ({string.Join(", ", _vm.PowerPoint.Thumbnails.GroupBy(t => $"{t.PixelWidth}x{t.PixelHeight}").Select(g => $"{g.Count()} of {g.Key}"))})");
            return process.PrivateMemorySize64 >> 20;
        }
        Private("start");
        _vm.LoadQueue(rows);
        var ends = new List<long>();
        for (int turn = 1; turn <= 3; turn++)
        {
            for (int row = 0; row < rows.Count; row++)
            {
                Ctx($"a144 turn {turn} row {row + 1}");
                _vm.SelectedItem = _vm.Queue[row];
                if (row < decks.Count)
                {
                    var clock = Stopwatch.StartNew();
                    while ((_vm.PowerPoint.IsLoading || !EditedSamePath(_vm.PowerPoint.LoadedContentPath, decks[row].Path) || _vm.PowerPoint.Thumbnails.Count != decks[row].Slides) && clock.ElapsedMilliseconds < 30_000) await Idle(50);
                }
                await Settle(700);
                Private($"turn {turn}, preview {(row < decks.Count ? $"deck of {decks[row].Slides} slides" : row == decks.Count ? "song" : "song on a picture")}");
            }
            ends.Add(Private($"end of turn {turn}"));
        }
        Log("A144", $"{(ends[2] - ends[1] <= 60 ? "PASS" : "FAIL")} the same rows again do not add memory: {string.Join(", ", ends)} MB");

        Ctx("a144 on the output monitor");
        _vm.SelectedItem = _vm.Queue[decks.Count];
        await Settle(700);
        if (OutputWin() is null) await Exec("OpenOutputCommand", null, 2000);
        await Exec("GoLiveCommand", null, 2000);
        Private($"a song on the output monitor ({(OutputWin() is { } window ? $"{window.ActualWidth:0}x{window.ActualHeight:0}" : "no window")})");
    }
}
