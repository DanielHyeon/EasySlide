// The a144 phase: what the preview and the output pane keep for a PowerPoint slide and for a song, and the time of a change
// between them. No show is started and no OS input is used. The same file runs on the code before a144 (A144_BEFORE=1: the
// size checks are NOTE lines then), so both can be compared. [A144] PASS/FAIL/NOTE lines; the panes are saved beside the log.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private static void A144Check(bool pass, string what)
    {
        bool before = Environment.GetEnvironmentVariable("A144_BEFORE") == "1";
        if (!pass && !before) _failed++;
        Log("A144", (before ? "NOTE (before) " : pass ? "PASS " : "FAIL ") + what);
    }

    private static List<Image> A144Pictures(ImageTransitionControl screen)
    {
        var found = new HashSet<Image>(ReferenceEqualityComparer.Instance);
        foreach (string name in new[] { "_ownImages", "_compositeBuffers", "_textDrawBuffers", "_panelDrawBuffers" })
            foreach (object? image in (IEnumerable)Field<object>(screen, name)!) if (image is Image picture) found.Add(picture);
        foreach (Image? shown in new[] { screen.NewCombinedImage, screen.NewBackgroundPicture }) if (shown != null) found.Add(shown);
        return [.. found];
    }

    private static string A144Told(IEnumerable<Image> pictures)
    {
        var all = pictures.ToList();
        return $"{all.Count} pictures, {all.Sum(p => (long)p.Width * p.Height * 4) / 1048576.0:0.0} MB ({string.Join(", ", all.GroupBy(p => p.Size).Select(g => $"{g.Count()} of {g.Key.Width}x{g.Key.Height}"))})";
    }

    private static async Task A144Phase(FrmMain form)
    {
        Stage("a144");
        if (CopyEditedDecks(Gf.Paths.Root) is not { Count: > 1 } decks) return;
        // Two decks and two rows of one song.
        var song = new ServiceListEntry("D10245", "우리교회말씀", "복음성가", "");
        if (!await OpenOwnList(form, "99.a144", [new("P1", decks[0].Path, "", ""), new("P1", decks[1].Path, "", ""), song, song]))
        {
            A144Check(false, "the list of two decks and a song is open");
            return;
        }
        var preview = Field<ImageTransitionControl>(form, "PreviewScreen")!;
        var output = Field<ImageTransitionControl>(form, "OutputScreen")!;
        if (form.CaptionTabShown) form.ShowCaptionTab(false); // (the output pane is on the live tab)
        Call(form, "FitOutputPicture"); // (the copy's saved splitter leaves it no height)
        await Settle(1000);
        A144Check(output.Width > 0 && output.Height > 0 && output.Visible, $"the output pane is on the screen ({output.Size}, visible {output.Visible}, picture shown {form.LivePictureShown})");
        var full = new Size(Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight);
        string pictures = Path.Combine(Path.GetDirectoryName(HarnessRoot + Path.DirectorySeparatorChar)!, "logs");
        string run = Environment.GetEnvironmentVariable("A144_BEFORE") == "1" ? "before" : "after";

        async Task Measure(string what, int row, bool slide)
        {
            Step("a144 " + what);
            A135SelectNow(form, row);
            await Settle(1500);
            Call(form, "CopyPreviewToOutput");
            await Settle(3000);
            GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            GC.WaitForPendingFinalizers();
            await Settle(1000);
            using var process = Process.GetCurrentProcess();
            Log("A144", $"NOTE {what}: private {process.PrivateMemorySize64 >> 20} MB, .NET heap {GC.GetTotalMemory(false) >> 20} MB; preview {A144Told(A144Pictures(preview))}; output {A144Told(A144Pictures(output))}");
            foreach (var (name, screen) in new[] { ("preview", preview), ("output", output) })
            {
                Size size = screen.NewCombinedImage?.Size ?? Size.Empty;
                A144Check(size.Width == Math.Min(640, full.Width) && Math.Abs(size.Height - (double)size.Width * full.Height / full.Width) <= 1, // (songs too since a145)
                    $"{what}: the {name} pane shows {size.Width}x{size.Height} (output {full.Width}x{full.Height})");
                if (screen.Width <= 0 || screen.Height <= 0) continue;
                using var seen = new Bitmap(screen.Width, screen.Height);
                screen.DrawToBitmap(seen, screen.ClientRectangle);
                seen.Save(Path.Combine(pictures, $"a144-{run}-{what.Replace(' ', '-')}-{name}.png"));
            }
        }

        await Measure("deck", 0, true);
        await Measure("song", 2, false);
        await Measure("deck again", 1, true);

        foreach (var (what, from, to) in new[] { ("deck to song", 0, 2), ("song to deck", 2, 0), ("deck to deck", 0, 1), ("song to song", 2, 3) })
        {
            Step("a144 time " + what);
            var took = new List<double>();
            for (int i = 0; i < 11; i++)
            {
                A135SelectNow(form, from);
                await Settle(300);
                var clock = Stopwatch.StartNew();
                A135SelectNow(form, to);
                preview.Update();
                if (i > 0) took.Add(clock.Elapsed.TotalMilliseconds); // (the first one warms up)
                await Settle(300);
            }
            took.Sort();
            Log("A144", $"NOTE time {what}, 10 times: {took[0]:0}/{(took[4] + took[5]) / 2:0}/{took[9]:0} ms (min/median/max)");
        }
    }
}
