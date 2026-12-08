// The turncost phase (a047 Phase 2, review 2): the UI thread's time for one turn of the output column, the app's own
// turn and the caption tab's work on it apart, in each state of the tab, for a text item, the longest Bible passage of
// the copy and a deck. The caption host's timer is held during a turn, so its poll runs at a known point: the app's turn
// (MoveToSlide) and the queued work it leaves are measured first, then the host's poll and the queued work that leaves.
// Nothing here starts the show; rows go to the output column as the preview's "send to output" puts them there.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Captions;
using Axicultus.Wpf.Captions;
using Sw = System.Windows;

namespace Harness;

internal static partial class Program
{
    private const int Turns = 20;
    // ms of the captions' work on a turn with the tab hidden ("a few milliseconds at most": a deck's turn still prepares its slide's caption)
    private const double HiddenAverageLimit = 5, HiddenMaxLimit = 15;

    // Where a text turn's time went: one caption preview's text fit (CameraCaptionView on the 1920x1080 camera frame) of
    // each page, trying one size at a time (as before the review) and by halving (CaptionFit now).
    private static void FitCost(List<string> pages)
    {
        const double baseSize = 54, width = 1920 * .88 - 2 * 54 * .55;
        Sw.Controls.TextBlock Block(string text) => new()
        {
            Text = Axicultus.Core.LyricWordBreaks.ForDisplay(text), TextWrapping = Sw.TextWrapping.Wrap, FontWeight = Sw.FontWeights.SemiBold,
            LineStackingStrategy = Sw.LineStackingStrategy.BlockLineHeight, TextAlignment = Sw.TextAlignment.Center,
        };
        var oneByOne = new List<(double Ms, int Measures)>();
        var halving = new List<double>();
        foreach (string page in pages)
        {
            var text = Block(page);
            var watch = Stopwatch.StartNew();
            int measures = 0;
            for (double size = baseSize; ; size *= .94)
            {
                text.FontSize = size;
                text.LineHeight = size * CaptionFit.Spacing;
                text.Measure(new Sw.Size(width, double.PositiveInfinity));
                measures++;
                if (text.DesiredSize.Height <= baseSize * CaptionFit.Spacing * 3 + .5 || size < baseSize * .35) break;
            }
            oneByOne.Add((watch.Elapsed.TotalMilliseconds, measures));
            text = Block(page);
            watch.Restart();
            CaptionFit.Apply(text, new Sw.Controls.Border { Child = text }, width, baseSize);
            halving.Add(watch.Elapsed.TotalMilliseconds);
        }
        Log("TURNCOST", $"one preview's text fit per page ({pages.Count} pages): one size at a time avg {oneByOne.Average(f => f.Ms):0.0} ms max {oneByOne.Max(f => f.Ms):0.0} ms " +
            $"({oneByOne.Average(f => f.Measures):0.0} measures avg, {oneByOne.Max(f => f.Measures)} max); by halving avg {halving.Average():0.0} ms max {halving.Max():0.0} ms");
    }

    // Where the shown tab's time goes on a text turn: the session's change of text with everything listening to it, and
    // the parts of it one at a time (the held preview's fit, the on-air preview's fit, the steps).
    private static async Task Profile(FrmMain form, CaptionSession session, List<string> pages)
    {
        form.ShowCaptionTab(true);
        await Settle(1500);
        var console = form.CaptionTab!;
        var dispatcher = Sw.Threading.Dispatcher.CurrentDispatcher;
        MethodInfo Private(Type type, string name) => type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)!;
        var refit = Private(typeof(CameraCaptionView), "Refit");
        var steps = Private(typeof(CaptionConsole), "UpdateSteps");
        double Time(Action action) { var watch = Stopwatch.StartNew(); action(); return watch.Elapsed.TotalMilliseconds; }
        var lines = new List<string>();
        foreach (var (page, n) in pages.Select((page, n) => (page, n)))
        {
            double change = Time(() => session.ShowScreenText(page));
            double queued = Time(() => dispatcher.Invoke(() => { }, Sw.Threading.DispatcherPriority.Background));
            double held = Time(() => refit.Invoke(console.HeldCaption, null));
            double stepsTime = Time(() => steps.Invoke(console, null));
            lines.Add($"{n + 1}: text change {change:0.0} (queued after it {queued:0.0}), one held fit {held:0.0}, steps {stepsTime:0.0}");
            await Settle(100);
        }
        Log("TURNCOST", "profile, tab shown, off air: " + string.Join("; ", lines));
        form.ShowCaptionTab(false);
        await Settle(800);
    }

    private static async Task TurnCostPhase(FrmMain form)
    {
        Stage("turncost");
        if (!await Until(() => form.CaptionTab != null, 15_000)) { Check(false, "the caption tab was made within 15 s"); return; }
        var list = Field<ListView>(form, "WorshipListItems")!;
        var sessions = Field<ComboBox>(form, "SessionList")!;
        var host = form.CaptionHost!;
        var timer = (System.Windows.Forms.Timer)typeof(WinFormsCaptionHost).GetField("_timer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
        var session = Field<CaptionSession>(form, "_captionSession")!;
        var commands = (ICaptionCommands)form;
        var dispatcher = Sw.Threading.Dispatcher.CurrentDispatcher;
        var onAir = (ToolStripMenuItem)Field<ToolStripItem[]>(form, "_captionMenu")![2];
        double Drain()
        {
            var watch = Stopwatch.StartNew();
            dispatcher.Invoke(() => { }, Sw.Threading.DispatcherPriority.Background); // (everything queued above it: data binding, layout, render)
            Application.DoEvents(); // (and the WinForms messages: paint)
            return watch.Elapsed.TotalMilliseconds;
        }
        // The output column's item from a row, as the preview's send puts it there (no caption tab involved).
        async Task<bool> Send(Func<ListViewItem, bool> row)
        {
            int index = Enumerable.Range(0, list.Items.Count).FirstOrDefault(i => row(list.Items[i]), -1);
            if (index < 0) return false;
            list.SelectedItems.Clear();
            list.Items[index].Selected = true;
            form.GetType().GetMethod("WorshipListIndexChanged", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)!.Invoke(form, null);
            form.CopyPreviewToOutput();
            await Settle(1500);
            return Gf.OutputItem.CurItemNo == index + 1;
        }
        async Task OpenList(string name)
        {
            if (Gf.OpenLists.WorshipList == name) return;
            var before = form.CaptionTab;
            sessions.SelectedItem = name;
            await Until(() => form.CaptionTab is { } tab && tab != before && tab.IsLoaded, 15_000);
            await Settle(1000);
        }
        int direction = 1;
        // One state: Turns turns, each the app's turn then (unless baseline) the host's poll, each with the queued work after it.
        async Task<(double[] App, double[] Caption)> Measure(string item, string state, bool baseline)
        {
            Stage($"turncost {item} {state}");
            var app = new List<double>();
            var caption = new List<double>();
            var lines = new List<string>();
            for (int i = 0; i < Turns; i++)
            {
                int total = Gf.OutputItem.TotalSlides, at = Gf.OutputItem.CurSlide;
                if (total > 1 && (at >= total && direction > 0 || at <= 1 && direction < 0)) direction = -direction;
                timer.Stop();
                try
                {
                    var watch = Stopwatch.StartNew();
                    commands.StepOutput(direction);
                    double turn = watch.Elapsed.TotalMilliseconds, appQueued = Drain();
                    app.Add(turn + appQueued);
                    if (!baseline)
                    {
                        watch.Restart();
                        host.Poll();
                        double poll = watch.Elapsed.TotalMilliseconds, queued = Drain();
                        caption.Add(poll + queued);
                        lines.Add($"{Gf.OutputItem.CurSlide}: app {turn:0.0}+{appQueued:0.0} caption {poll:0.0}+{queued:0.0}");
                    }
                    else lines.Add($"{Gf.OutputItem.CurSlide}: app {turn:0.0}+{appQueued:0.0}");
                }
                finally { timer.Start(); }
                await Settle(250);
            }
            string Stats(List<double> times) => times.Count == 0 ? "-" : $"avg {times.Average():0.0} max {times.Max():0.0}";
            Log("TURNCOST", $"{item} | {state} | app turn ms {Stats(app)} | caption work ms {Stats(caption)} | per turn: {string.Join("; ", lines)}");
            return ([.. app], [.. caption]);
        }
        async Task States(string item)
        {
            var tab = form.CaptionTab!;
            await Measure(item, "baseline: the captions not polled (the app's own turn)", baseline: true);
            var hidden = await Measure(item, "a: tab hidden, never opened, off air", baseline: false);
            form.ShowCaptionTab(true);
            await Settle(1500);
            form.ShowCaptionTab(false);
            await Settle(800);
            var opened = await Measure(item, "b: tab hidden after it was opened, off air", baseline: false);
            onAir.PerformClick();
            await Settle(500);
            bool onBefore = session.Visible;
            var onAirHidden = await Measure(item, "c: tab hidden, caption on air", baseline: false);
            await Settle(500);
            // on air, and the caption is the output's text now (a deck: its slide's text or score row)
            bool onAfter = session.Visible;
            string caption = session.PublicText, output = host.OutputText;
            bool followed = onBefore && onAfter && (output.Length > 0 ? caption == output : session.HasText);
            onAir.PerformClick();
            form.ShowCaptionTab(true);
            await Settle(1500);
            await Measure(item, "d: tab shown, off air", baseline: false);
            onAir.PerformClick();
            await Settle(500);
            await Measure(item, "e: tab shown, caption on air", baseline: false);
            onAir.PerformClick();
            form.ShowCaptionTab(false);
            await Settle(800);
            foreach (var (state, times) in new[] { ("a", hidden.Caption), ("b", opened.Caption) })
                Check(times.Average() <= HiddenAverageLimit && times.Max() <= HiddenMaxLimit,
                    $"{item}, state {state}: the hidden caption tab's work on a turn is negligible (avg {times.Average():0.0} ms <= {HiddenAverageLimit}, max {times.Max():0.0} ms <= {HiddenMaxLimit})");
            Check(followed, $"{item}, state c: the on-air caption follows the turns while the tab is hidden (on air before {onBefore}, " +
                $"after {onAfter}, caption '{Trim(caption)}', output '{Trim(output)}')");
            Note($"{item}, state c: the caption's work avg {onAirHidden.Caption.Average():0.0} ms max {onAirHidden.Caption.Max():0.0} ms");
        }

        try
        {
            // a text item of about 10 pages (list 01)
            if (await Send(row => row.SubItems[1].Text.StartsWith('T') && row.Text.Contains("사도신경"))) await States("text (사도신경, 10 pages)");
            else Check(false, "no text row of about 10 pages to send");

            // the longest Bible passage of the copy, in its own list (a tab of that list, never opened yet)
            string first = Gf.OpenLists.WorshipList;
            var longest = Directory.EnumerateFiles(Gf.Paths.WorshipDir, "*.json")
                .SelectMany(file =>
                {
                    try
                    {
                        var items = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))?["items"]?.AsArray() ?? [];
                        return items.Select(i => (List: Path.GetFileNameWithoutExtension(file), Id: (string?)i?["itemId"] ?? "", Title: (string?)i?["title"] ?? ""));
                    }
                    catch { return []; }
                })
                .Where(p => p.Id.StartsWith('B'))
                .OrderByDescending(p => p.Id.Split(';') is { Length: >= 8 } f && int.TryParse(f[4], out int c1) && int.TryParse(f[5], out int v1)
                    && int.TryParse(f[6], out int c2) && int.TryParse(f[7], out int v2) ? (c2 - c1) * 40 + v2 - v1 + 1 : 0)
                .FirstOrDefault();
            if (longest.Title is { Length: > 0 })
            {
                await OpenList(longest.List);
                if (await Send(row => row.Text == longest.Title))
                {
                    await States($"Bible ({longest.Title}, {Gf.OutputItem.TotalSlides} pages)");
                    FitCost(host.OutputPages.Select(page => page.Text).ToList());
                    await Profile(form, session, host.OutputPages.Select(page => page.Text).ToList());
                }
                else Check(false, $"the Bible row '{longest.Title}' was not sent");
            }
            else Note("no Bible row in the copy");

            // a deck (slide turns), list 01 again: a new tab, never opened
            await OpenList(first);
            if (await Send(row => row.SubItems[1].Text is { } id && id.StartsWith('P') && !id.StartsWith(@"P\\") && id.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase) && File.Exists(id[1..])))
            {
                await Settle(2000);
                await States($"deck ({Path.GetFileName(Gf.OutputItem.Path)}, {Gf.OutputItem.TotalSlides} slides)");
            }
            else Check(false, "no local .pptx row to send");
        }
        finally
        {
            if (session.Visible) session.SetVisible(false);
            Check(!Gf.Show.Running, "the show never ran");
        }
    }
}
