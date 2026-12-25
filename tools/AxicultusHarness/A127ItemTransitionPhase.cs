using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Interop;
using Axicultus.Wpf;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;

namespace Harness;

// a127: an item's own transitions on the audience's screen. Songs, the operator's commands for the next item and the next
// verse, on a list with "None" and on one with Fade; the pixels of the screen are read as in a124: a Fade has readings between
// the old picture and the new one, a cut has none. Results are [A127] PASS/FAIL lines;
// a change with too few readings is a NOTE, and the last NOTE counts them.
internal static partial class Program
{
    private static async Task A127Phase()
    {
        const string words = "[1]\n████████\n[2]\n.";
        static LiveQueueItem Song(int n, uint background, string? transitions) => new("a127:" + n, "a127 " + n, LiveItemKinds.Song)
        { Lyrics = words, UseIndividualFormatting = true, FormatData = $"26={unchecked((int)background)}>29=-1{transitions}" };
        (LiveQueueItem Row, string What, bool? ItemFades, bool? StepFades)[] rows =
        [
            (Song(1, 0xFF800000, null), "without its own", null, null),
            (Song(2, 0xFF000080, ">72=Fade>73=None"), "Fade, then None", true, false),
            (Song(3, 0xFF006000, ">72=None>73=Fade"), "None, then Fade", false, true),
            (Song(4, 0xFF600060, null), "without its own", null, null), // (null: as the list)
        ];
        using var settings = new A124Settings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorUseFadeTransition, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, 700);
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, "");
        var queue = _vm.Queue.ToList();
        int looked = 0, unread = 0;
        try
        {
            foreach (var list in new[] { "None", "Fade" })
            {
                Ctx($"a127 list {list}: open output");
                settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, list);
                settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, list);
                _vm.LoadQueue(rows.Select(r => r.Row));
                _vm.SelectedItem = _vm.Queue[0];
                await Settle(800);
                if (OutputWin() is null) await Exec("OpenOutputCommand", null, 2000);
                await Exec("GoLiveCommand", null, 2000);
                if (OutputWin() is not OutputWindow output) { Log("A127", "FAIL no output window"); return; }
                GetWindowRect(new WindowInteropHelper(output).Handle, out Rect32 place);
                var screen = Rectangle.FromLTRB(place.Left, place.Top, place.Right, place.Bottom);

                async Task Look(string what, bool fades, System.Windows.Input.ICommand command, object? parameter, Func<bool> arrived)
                {
                    Ctx($"a127 list {list}: {what}");
                    looked++;
                    var lines = await WatchScreen(screen, 1500, () => { command.Execute(parameter); return Task.CompletedTask; }, column: true);
                    int[] changed = [.. Enumerable.Range(0, lines[0].Pixels.Length).Where(i => Distance(lines[0].Pixels[i], lines[^1].Pixels[i]) > 60)];
                    int between = lines.Count(l => changed.Count(i => Distance(l.Pixels[i], lines[0].Pixels[i]) > 20 && Distance(l.Pixels[i], lines[^1].Pixels[i]) > 20) > changed.Length / 4);
                    if (lines.Count < 40) // (a busy PC; a clean run has 110 to 215)
                    {
                        unread++;
                        Log("A127", $"NOTE not enough readings: list {list}, {what}: {lines.Count} in 1.5 s, neither right nor wrong");
                        await Idle(300);
                        return;
                    }
                    bool pass = arrived() && changed.Length >= 5 && (fades ? between >= 2 : between == 0);
                    Log("A127", $"{(pass ? "PASS" : "FAIL")} list {list}, {what}: {(fades ? "fades" : "cuts")}; {between} of {lines.Count} readings between the two pictures, {changed.Length} points changed, arrived {arrived()}; {lines[0].Pixels[1]} to {lines[^1].Pixels[1]} on {lines[^1].Window} at {screen}");
                    await Idle(300);
                }

                for (int i = 0; i < rows.Length; i++)
                {
                    var (row, own, item, step) = rows[i];
                    if (i > 0) await Look($"to song {i + 1} ({own})", item ?? list == "Fade", _vm.NextOutputItemCommand, null, () => _vm.Session.Current.CurrentItemId == row.Id);
                    await Look($"verse 2 of song {i + 1} ({own})", step ?? list == "Fade", _vm.GoToOutputLyricsPageCommand, 1, () => _vm.Session.Current.CurrentLyricsPageIndex == 1);
                }
            }
        }
        finally
        {
            await Exec("StopLiveCommand", null, 1500);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 2000);
            _vm.LoadQueue(queue);
            Log("A127", $"NOTE {looked} changes looked at, {unread} of them with not enough readings");
        }

        static int Distance(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
    }
}
