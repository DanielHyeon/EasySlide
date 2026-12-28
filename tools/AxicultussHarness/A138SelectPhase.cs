// a138, cases of the a134 phase (A134_CASE decks=11,select=<n>): decks without pictures selected while the live deck plays a video
// without end. 1: how long the window's thread is held, the video, the pictures, the slide keys, the verse buttons. 2: the work is
// broken off: another row, the row sent, the file saved again, PowerPoint suspended, the show's end. 3: the app is closed during
// the work (the run's own check of a PowerPoint left). 4: the time of a selection while no show runs (NOTE only). 5: a sent deck
// gets the rest of its pictures whatever is selected after it. 6: the work ended while PowerPoint stands still. [A138] PASS/FAIL lines.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using NetOffice.OfficeApi.Enums;
using NetOffice.PowerPointApi.Enums;
using OfficeLib;

namespace Harness;

internal static partial class Program
{
    private static void A138Check(bool pass, string what)
    {
        Log("A138", (pass ? "PASS " : "FAIL ") + what);
        if (!pass) _failed++;
    }

    private static string A138Deck(int deck) => Path.Combine(Gf.Paths.Root, "a134", $"a134 deck {deck:00}.pptx");
    // The pictures made by the running work; -1: none runs.
    private static int A138Made(FrmMain form) => typeof(FrmMain).GetField("_slideWork", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(form) is { } work
        ? (int)work.GetType().GetProperty("Made")!.GetValue(work)! : -1;
    private static int A138Pictures(string prefix) => Enumerable.Range(1, 100).TakeWhile(i => File.Exists(SlideImageManifest.ImagePath(prefix, i))).Count();
    private static bool A138Recorded(string prefix, int deck, int slides) => SlideImageManifest.TryMatch(prefix, A138Deck(deck), out int n) && n == slides;
    private static int A138Open() { using var all = Gf.PreviewPPT.prePowerPointApp.Presentations; return all.Count; }
    // Without its pictures: the file has another time.
    private static void A138Select(FrmMain form, int deck) { File.SetLastWriteTimeUtc(A138Deck(deck), DateTime.UtcNow); A135SelectNow(form, 3 + deck); }
    // Without its pictures: they are deleted, the file is not touched (a touched live deck is exported again by its reload).
    private static void A138Fresh(FrmMain form, int deck)
    {
        A135SelectNow(form, 4);
        foreach (string prefix in new[] { Gf.PreviewSlideImages.Prefix, Gf.OutputSlideImages.Prefix })
        {
            string of = Gf.PowerpointImagePrefix(new SongSettingsBase { Path = A138Deck(deck), Title = $"a134 deck {deck:00}" }, prefix);
            foreach (string file in Directory.GetFiles(Path.GetDirectoryName(of)!)) if (file.StartsWith(of, StringComparison.OrdinalIgnoreCase)) File.Delete(file);
        }
    }
    private static Task<bool> A138At(FrmMain form, int made) => Until(() => A138Made(form) >= made, 15_000);
    private static Task<bool> A138Done(FrmMain form) => Until(() => A138Made(form) < 0, 60_000);
    private static string[] A138Hashes(string prefix, int slides) => [.. Enumerable.Range(1, slides).Select(i => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(SlideImageManifest.ImagePath(prefix, i)))))];

    private static async Task A138Video(FrmMain form)
    {
        A135SelectNow(form, 4);
        await Settle(1000);
        Call(form, "PreviewItemToLive");
        await Settle(1500);
        form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
        await Settle(1500);
    }

    private static (int Changes, long Stand) A138Stand(List<(long At, string Left, string Right)> seen)
    {
        var at = seen.Zip(seen.Skip(1)).Where(p => p.First.Left != p.Second.Left).Select(p => p.Second.At).ToList();
        return (at.Count, at.Zip(at.Skip(1), (a, b) => b - a).DefaultIfEmpty().Max());
    }

    // The slide that each verse button of the preview goes to.
    private static string A138Buttons(FrmMain form)
    {
        var told = new List<string>();
        foreach (var field in typeof(FrmMain).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).Where(f => f.Name.StartsWith("PreviewBtnVerse")).OrderBy(f => f.Name))
        {
            // Its own state: the panel that holds the buttons may be off the screen.
            if (field.GetValue(form) is not Button button || !(bool)typeof(Control).GetProperty("DesiredVisibility", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(button)!) continue;
            Call(form, "PreviewBtnVerse_Click", button, EventArgs.Empty);
            told.Add($"{field.Name["PreviewBtnVerse".Length..]}:{Gf.PreviewItem.CurSlide}");
        }
        return string.Join(" ", told);
    }

    private static void A138MarkedDeck(string path)
    {
        using var documents = Gf.LivePP.prePowerPointApp.Presentations;
        var deck = documents.Add(MsoTriState.msoFalse);
        string[] notes = ["", "1", "c", "2", "c", "two words", "b", "3", "e", "p"];
        for (int i = 0; i < notes.Length; i++)
        {
            var slide = deck.Slides.Add(i + 1, PpSlideLayout.ppLayoutBlank);
            if (notes[i] != "") slide.NotesPage.Shapes.Placeholders[2].TextFrame.TextRange.Text = notes[i];
        }
        deck.SaveCopyAs(path, PpSaveAsFileType.ppSaveAsOpenXMLPresentation, MsoTriState.msoFalse);
        deck.Saved = MsoTriState.msoTrue;
        deck.Close();
    }

    private static async Task A138Selected(FrmMain form)
    {
        int which = A134Number("select", 0);
        var told = new List<string>();
        var clock = Stopwatch.StartNew();
        PowerPointGate.StateChanged += (silent, reason) => told.Add($"{clock.ElapsedMilliseconds} {(silent ? "NOT RESPONDING" : "answers")}: {reason}");
        if (which == 4)
        {
            var took = new List<long>();
            Step("a138 no show runs");
            for (int i = 0; i < 11; i++)
            {
                A135SelectNow(form, 4);
                await Settle(800);
                File.SetLastWriteTimeUtc(A138Deck(6), DateTime.UtcNow);
                clock.Restart();
                A135SelectNow(form, 9);
                if (i > 0) took.Add(clock.ElapsedMilliseconds);
                A138Check(A138Recorded(Gf.PreviewSlideImages.FullPath, 6, 12), $"no show runs: the 12 pictures are there when the row is selected ({clock.ElapsedMilliseconds} ms)");
            }
            took.Sort();
            Log("A138", $"NOTE a deck of 12 slides selected while no show runs, 10 times: {took[0]}/{(took[4] + took[5]) / 2}/{took[9]} ms (min/median/max)");
            return;
        }
        bool advance = Gf.Flow.AdvanceNextItem;
        Gf.Flow.AdvanceNextItem = false;
        try
        {
            if (which == 3)
            {
                Step("a138 the app closed during the work");
                A135SelectNow(form, 8);
                await Settle(1500);
                Call(form, "PreviewItemToLive");
                await Settle(1500);
                A138Select(form, 4);
                A138Check(await A138At(form, 5), $"the app is closed with {A138Made(form)} of 29 pictures made and the show running");
                form.BeginInvoke(form.Close);
                return;
            }
            Step("a138 make the decks");
            A136MakeDeck(A138Deck(1), Path.Combine(Gf.Paths.Root, "a134", "a136 clip.mp4"), loop: true);
            A135SelectNow(form, 4);
            await Settle(3000);
            if (which == 1) await A138Times(form, told);
            else if (which == 5) await A138SentRest(form, clock);
            else if (which == 6) await A138Silent(form, told, clock);
            else await A138BrokenOff(form, told, clock);
        }
        finally
        {
            Gf.Flow.AdvanceNextItem = advance;
            if (which != 3 && Gf.Show.Running)
            {
                GoLiveMethod().Invoke(form, [false]);
                await Settle(3000);
            }
        }
    }

    private static async Task A138Times(FrmMain form, List<string> told)
    {
        A138MarkedDeck(A138Deck(11));
        A138Select(form, 11);
        await Settle(500);
        string byPowerPoint = A138Buttons(form);

        Step("a138 the video alone");
        await A138Video(form);
        var watched = A135See(8000, [], () => { });
        var holds = await A136Holds(form, watched);
        var alone = A138Stand(await watched);
        Log("A138", $"NOTE the video alone, 8 s: longest hold {holds.DefaultIfEmpty().Max()} ms, {alone.Changes} colour changes, longest stand {alone.Stand} ms");

        foreach (var (deck, slides) in new[] { (2, 1), (5, 4), (6, 12), (4, 29), (9, 29) })
        {
            Step("a138 select " + deck);
            long handler = 0, first = 0, all = 0;
            async Task During()
            {
                await Settle(700);
                var clock = Stopwatch.StartNew();
                A138Select(form, deck);
                handler = clock.ElapsedMilliseconds;
                string prefix = Gf.PreviewSlideImages.FullPath;
                while (clock.ElapsedMilliseconds < 45_000 && !A138Recorded(prefix, deck, slides))
                {
                    if (first == 0 && A138Pictures(prefix) > 0) first = clock.ElapsedMilliseconds;
                    await Settle(20);
                }
                all = clock.ElapsedMilliseconds;
                await Settle(500);
            }
            var eye = A135See(slides > 12 ? 9000 : 5000, [], () => { });
            holds = await A136Holds(form, During());
            var (changes, stand) = A138Stand(await eye);
            var panel = Field<PowerPointThumbnailPanel>(form, "flowLayoutPreviewPowerPoint")!;
            foreach (ImageCanvas canvas in panel.Controls) canvas.CalculateImage();
            int shown = panel.Controls.Cast<ImageCanvas>().Count(canvas => canvas.ImageDone);
            A138Check(holds.DefaultIfEmpty().Max() <= 700, $"{slides} slides: longest hold {holds.DefaultIfEmpty().Max()} ms (limit 700), selecting {handler} ms");
            A138Check(A138Recorded(Gf.PreviewSlideImages.FullPath, deck, slides) && panel.Controls.Count == slides && shown == slides && Gf.PreviewItem.TotalSlides == slides, $"{slides} slides: the first picture after {first} ms, all after {all} ms; the preview has {shown} pictures of {panel.Controls.Count}");
            A138Check(changes > 10 && stand <= alone.Stand + 300, $"{slides} slides: the video plays on: {changes} colour changes, longest stand {stand} ms (alone {alone.Stand} ms, limit 300 ms more)");
            A135SelectNow(form, 4);
            await Settle(700);
        }

        Step("a138 slide keys");
        var delays = new List<double>();
        var steps = new List<string>();
        int lost = 0;
        for (int round = 0; round < 12 && delays.Count < 12; round++)
        {
            A135SelectNow(form, 4);
            await Settle(400);
            Gf.OutputItem.CurSlide = A136Films;
            form.MoveToSlide(Gf.OutputItem, KeyDirection.Refresh);
            await Settle(700);
            A138Select(form, 4);
            await Task.Run(() =>
            {
                for (int i = 0; i < 4; i++)
                {
                    Thread.Sleep(150 + 130 * ((round + 3 * i) % 5));
                    int made = A138Made(form), from = 0, to = 0;
                    long at = Stopwatch.GetTimestamp(), begun = 0, end = 0;
                    if (made < 0) return;
                    // Posted, as a key is.
                    form.Invoke(() => { begun = Stopwatch.GetTimestamp(); from = Gf.LiveItem.CurSlide; form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne); end = Stopwatch.GetTimestamp(); to = Gf.LiveItem.CurSlide; });
                    delays.Add(Stopwatch.GetElapsedTime(at, begun).TotalMilliseconds);
                    if (to != from + 1) lost++;
                    steps.Add($"{made} made: waited {delays[^1]:0}, handler {Stopwatch.GetElapsedTime(begun, end).TotalMilliseconds:0} ms, {from}->{to}");
                }
            });
            await A138Done(form);
        }
        delays.Sort();
        A138Check(delays.Count >= 10 && lost == 0 && delays[^1] <= 400, delays.Count == 0 ? "no key fell into the work" : $"{delays.Count} keys while pictures are made: the work delays them {delays[0]:0}/{delays[delays.Count / 2]:0}/{delays[^1]:0} ms (min/median/max, limit 400), {lost} lost: {string.Join("; ", steps)}");

        Step("a138 verse buttons");
        await A138Video(form);
        A138Select(form, 11);
        int madeThen = A138Made(form);
        string byFile = A138Buttons(form);
        await A138Done(form);
        A138Check(byFile == byPowerPoint && byFile.Split(' ').Length >= 5 && A138Buttons(form) == byPowerPoint, $"the verse buttons with {madeThen} pictures made: [{byFile}]; read by PowerPoint: [{byPowerPoint}]");
        A138Check(told.Count == 0, $"no notice of PowerPoint not responding ({string.Join(" | ", told)})");
    }

    private static async Task A138BrokenOff(FrmMain form, List<string> told, Stopwatch clock)
    {
        Step("a138 another row");
        await A138Video(form);
        int open = A138Open();
        A138Select(form, 4);
        await A138At(form, 5);
        string prefix = Gf.PreviewSlideImages.FullPath;
        int made = A138Made(form);
        A138Select(form, 6);
        int then = A138Pictures(prefix);
        await A138Done(form);
        await Settle(500);
        A138Check(made is >= 5 and < 29 && A138Pictures(prefix) == then && then < 29 && !A138Recorded(prefix, 4, 29) && A138Open() == open, $"another row at {made} of 29: the deck keeps {A138Pictures(prefix)} pictures without a record; {A138Open()} files open ({open} before)");
        A138Check(A138Recorded(Gf.PreviewSlideImages.FullPath, 6, 12) && Gf.PreviewItem.TotalSlides == 12, "the new row has its 12 pictures");
        A135SelectNow(form, 7);
        await A138Done(form);
        A138Check(A138Recorded(prefix, 4, 29), "selected again: all 29 pictures");

        Step("a138 sent with all pictures");
        var clocks = new List<long>();
        foreach (bool ready in new[] { true, false })
        {
            await A138Video(form);
            if (ready) A135SelectNow(form, 7); else A138Select(form, 4);
            if (!ready) await A138At(form, 5); else await Settle(1000);
            made = A138Made(form);
            clock.Restart();
            Call(form, "PreviewItemToLive");
            clocks.Add(clock.ElapsedMilliseconds);
            bool shows = Gf.PowerPointRuns.LiveRun == Gf.LivePowerPointRun.Started && Gf.LivePP.ReadRunSlideNumber() == 1 && string.Equals(Gf.LiveItem.Path, A138Deck(4), StringComparison.OrdinalIgnoreCase) && PowerPoint.IsTopMostWindow(Gf.LivePP.CurrentSlideShowWindow);
            await A138Done(form);
            long all = clock.ElapsedMilliseconds;
            A138Check(shows && Gf.OutputItem.TotalSlides == 29 && A138Recorded(Gf.OutputSlideImages.FullPath, 4, 29) && A138Recorded(prefix, 4, 29), $"sent {(ready ? "with all pictures" : $"at {made} of 29")}: the show is there on slide 1 after {clocks[^1]} ms; the output has {A138Pictures(Gf.OutputSlideImages.FullPath)} pictures after {all} ms");
        }
        A138Check(clocks[1] < clocks[0] + 700, $"the sending waits for no picture: {clocks[1]} ms against {clocks[0]} ms");

        Step("a138 the file saved again");
        A135SelectNow(form, 7);
        await A138Done(form);
        string[] before = A138Hashes(prefix, 29);
        await A138Video(form);
        open = A138Open();
        A138Select(form, 4);
        await A138At(form, 5);
        made = A138Made(form);
        File.Copy(A138Deck(4), A138Deck(4) + ".old", true);
        File.Copy(A138Deck(9), A138Deck(4) + ".new", true);
        File.SetLastWriteTimeUtc(A138Deck(4) + ".new", DateTime.UtcNow);
        File.Move(A138Deck(4) + ".new", A138Deck(4), true); // (as PowerPoint saves)
        await A138Done(form);
        string[] during = A138Hashes(prefix, A138Pictures(prefix));
        int same = during.Zip(before).Count(p => p.First == p.Second);
        A138Check(made < 29 && during.Length == 29 && same == 29 && !File.Exists(prefix + "build.txt"), $"saved again at {made} of 29: {same} of {during.Length} pictures are the first version's, record {File.Exists(prefix + "build.txt")}");
        A135SelectNow(form, 7);
        await A138Done(form);
        string[] after = A138Hashes(prefix, A138Pictures(prefix));
        var different = after.Zip(before).Count(p => p.First != p.Second);
        string other = Gf.PreviewSlideImages.FullPath;
        A135SelectNow(form, 12);
        await A138Done(form);
        A138Check(other == prefix && after.SequenceEqual(A138Hashes(Gf.PreviewSlideImages.FullPath, 29)) && different > 0 && A138Recorded(prefix, 4, 29), $"selected again: {after.Length} pictures, all of the new version ({different} differ from the first version's)");
        File.Move(A138Deck(4) + ".old", A138Deck(4), true);
        A138Check(A138Open() == open, $"{A138Open()} files open ({open} before)");

        Step("a138 PowerPoint suspended");
        using var powerPoint = Process.GetProcessesByName("POWERPNT").Single();
        foreach (int still in new[] { 3000, 9000 })
        {
            await A138Video(form);
            open = A138Open();
            A138Select(form, 4);
            await A138At(form, 5);
            made = A138Made(form);
            told.Clear();
            async Task Still()
            {
                await Task.Run(() => { _ = NtSuspendProcess(powerPoint.Handle); try { Thread.Sleep(still); } finally { _ = NtResumeProcess(powerPoint.Handle); } });
                await A138Done(form);
            }
            var holds = await A136Holds(form, Still());
            await Settle(3000);
            string states = string.Join(" | ", told);
            A138Check(A138Recorded(prefix, 4, 29) && holds.Max() < 6500 && !PowerPointGate.NotResponding, $"PowerPoint stands still for {still} ms at {made} of 29: the work goes on to {A138Pictures(prefix)} pictures; longest hold {holds.Max()} ms (a call's limit is 5 s); states [{states}]");
            A138Check(A138Open() == open && PowerPoint.LeftOpenCount == 0, $"{A138Open()} files open ({open} before), {PowerPoint.LeftOpenCount} to close later, {PowerPoint.HeldProxyCount} proxies held");
        }

        Step("a138 the show ends");
        await A138Video(form);
        A138Select(form, 4);
        await A138At(form, 5);
        made = A138Made(form);
        clock.Restart();
        GoLiveMethod().Invoke(form, [false]);
        long ended = clock.ElapsedMilliseconds;
        int left = A138Pictures(prefix);
        await Settle(3000);
        int files = 0;
        try { files = A138Open(); } catch (Exception e) { Log("A138", "NOTE PowerPoint after the show: " + e.GetBaseException().Message); }
        A138Check(made is >= 5 and < 29 && A138Made(form) < 0 && files == 0 && A138Pictures(prefix) == left && Gf.PowerpointList.Count == 0, $"the show ended at {made} of 29 ({ended} ms): no more pictures ({left}), {files} files open");
        A135SelectNow(form, 9);
        await Settle(300);
        A135SelectNow(form, 7);
        A138Check(A138Recorded(prefix, 4, 29), "selected again without a show: all 29 pictures at once");
    }

    private static async Task A138SentRest(FrmMain form, Stopwatch clock)
    {
        string whole = A138Deck(10) + ".whole";
        foreach (string way in new[] { "nothing", "the next row, a deck without pictures,", "the next row by F11", "the next row by F11, a deck that only PowerPoint can read,", "a deck and then a song" })
        {
            Step("a138 sent, then " + way);
            await A138Video(form);
            A138Fresh(form, 9);
            A138Fresh(form, 10);
            bool old = way.Contains("only PowerPoint");
            if (old)
            {
                File.Copy(A138Deck(10), whole, true);
                using var zip = ZipFile.Open(A138Deck(10), ZipArchiveMode.Update);
                var entry = zip.GetEntry("_rels/.rels")!;
                string text;
                using (var reader = new StreamReader(entry.Open())) text = reader.ReadToEnd();
                entry.Delete();
                using var writer = new StreamWriter(zip.CreateEntry("_rels/.rels").Open());
                writer.Write(text.Replace("ppt/presentation.xml", "PPT/presentation.xml"));
            }
            int open = A138Open();
            A135SelectNow(form, 12);
            await A138At(form, 5);
            int made = A138Made(form);
            clock.Restart();
            if (way.Contains("F11")) Call(form, "Menu_PreviewGoLiveNext_Click", form, EventArgs.Empty);
            else
            {
                Call(form, "PreviewItemToLive");
                if (way != "nothing") A135SelectNow(form, 13);
                if (way.EndsWith("song")) { await A138At(form, 3); A135SelectNow(form, 0); }
            }
            string output = Gf.OutputSlideImages.FullPath, next = Gf.PreviewItem.Path;
            bool there = await Until(() => A138Recorded(output, 9, 29) && A138Made(form) < 0, 25_000);
            long all = clock.ElapsedMilliseconds;
            await Settle(300);
            var panel = Field<PowerPointThumbnailPanel>(form, "flowLayoutOutputPowerPoint")!;
            foreach (ImageCanvas canvas in panel.Controls) canvas.CalculateImage();
            int shown = panel.Controls.Cast<ImageCanvas>().Count(canvas => canvas.ImageDone);
            bool second = way is "nothing" || way.EndsWith("song") || A138Recorded(Gf.PreviewSlideImages.FullPath, 10, 12);
            A138Check(made is >= 5 and < 29 && there && shown == 29 && second && Gf.OutputItem.TotalSlides == 29 && Gf.OutputSlideImages.FullPath == output && A138Open() <= open + 1,
                $"sent at {made} of 29, then {way}: the output has {A138Pictures(output)} pictures, {shown} shown, record {A138Recorded(output, 9, 29)}, after {all} ms; preview '{Path.GetFileName(next)}' complete {second}; {A138Open()} files open ({open} before)");
            GoLiveMethod().Invoke(form, [false]);
            await Settle(3000);
            if (old) File.Move(whole, A138Deck(10), true);
        }
    }

    private static async Task A138Silent(FrmMain form, List<string> told, Stopwatch clock)
    {
        using var powerPoint = Process.GetProcessesByName("POWERPNT").Single();
        void Stop() { _ = NtSuspendProcess(powerPoint.Handle); _ = Task.Run(() => { Thread.Sleep(12_000); _ = NtResumeProcess(powerPoint.Handle); }); }
        IDisposable? Slides() => typeof(FrmMain).GetField("_slideWork", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(form) is { } work
            ? work.GetType().GetField("slides", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(work) as IDisposable : null;
        bool Released(IDisposable? slides) => slides == null || ((NetOffice.COMObject)slides).IsDisposed;

        foreach (bool known in new[] { false, true })
        {
            Step("a138 another row while PowerPoint stands still, known " + known);
            await A138Video(form);
            int open = A138Open();
            A138Fresh(form, 4);
            A135SelectNow(form, 7);
            await A138At(form, 5);
            told.Clear();
            var slides = Slides();
            int made = A138Made(form);
            Stop();
            if (known) await Until(() => PowerPointGate.NotResponding, 9000);
            clock.Restart();
            A135SelectNow(form, 4);
            long took = clock.ElapsedMilliseconds;
            var holds = await A136Holds(form, Settle(14_000 - (known ? 5000 : 0)));
            await Settle(1000);
            A138Check(took < 2500 && holds.DefaultIfEmpty().Max() < 2500 && A138Open() == open && PowerPoint.LeftOpenCount == 0 && PowerPoint.HeldProxyCount == 0 && Released(slides),
                $"another row while PowerPoint stands still for 12 s at {made} of 29, {(known ? "known already" : "not known yet")}: {took} ms, longest hold after it {holds.DefaultIfEmpty().Max()} ms (limit 2500); {A138Open()} files open ({open} before), {PowerPoint.LeftOpenCount} to close, {PowerPoint.HeldProxyCount} held, slides released {Released(slides)}; states [{string.Join(" | ", told)}]");
        }
        long without = 0;
        foreach (bool work in new[] { false, true })
        {
            Step("a138 the show ends while PowerPoint stands still, work " + work);
            await A138Video(form);
            A138Fresh(form, 4);
            if (work) { A135SelectNow(form, 7); await A138At(form, 5); } else await Settle(1500);
            var slides = Slides();
            int made = A138Made(form);
            Stop();
            clock.Restart();
            GoLiveMethod().Invoke(form, [false]);
            long took = clock.ElapsedMilliseconds;
            if (!work) without = took;
            await Settle(16_000);
            // (the next show's start closes what this end left)
            await A138Video(form);
            A138Check(took <= without + 700 && PowerPoint.LeftOpenCount == 0 && PowerPoint.HeldProxyCount == 0 && Released(slides),
                $"the show ended while PowerPoint stands still, {(work ? $"at {made} of 29" : "no work")}: {took} ms ({without} without a work); after the next start {PowerPoint.LeftOpenCount} to close, {PowerPoint.HeldProxyCount} held, slides released {Released(slides)}");
        }
    }
}
