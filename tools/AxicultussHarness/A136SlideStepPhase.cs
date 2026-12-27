// The a136 case of the a134 phase (A134_CASE decks=2,step=1): a slide step keeps the new slide's automatic video and its
// transition. A deck made here is shown and stepped through every path of the app (the operator's step, a chosen slide number,
// the rotation of the show window, a slide changed in PowerPoint itself), and what must stay as it was is looked at too: click
// animations, the end of the show, Black and Clear, another row and back, an edited deck, an ended show, the time of a step.
// [A136] PASS/FAIL lines; NOTE lines tell what is not judged. No OS input.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus;
using Axicultus.Module;
using NetOffice.OfficeApi.Enums;
using NetOffice.PowerPointApi.Enums;

namespace Harness;

internal static partial class Program
{
    private const int A136Film = 2, A136Green = 3, A136Wipe = 4, A136Clicks = 5, A136Yellow = 6, A136Blue = 7, A136Films = 8, A136Pairs = 13, A136Last = 19;

    private static void A136Check(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("A136", (pass ? "PASS " : "FAIL ") + what);
    }

    private static void A136Note(string what) => Log("A136", "NOTE " + what);

    // 1 red; 2 a video of 6 s that plays by itself; 3 green (or white: the edited deck); 4 cyan with a wipe of 2 s;
    // 5 three clicks (red, green, white over black); 6 yellow; 7 blue; 8 to 12 as 2 (PowerPoint plays such a video only at the
    // first visit of its slide, so each check has its own); 13 to 18 as 2 and 6 in turn; 19 red.
    private static void A136MakeDeck(string path, string clip, int third = 0x00FF00, bool loop = false)
    {
        File.Copy(Path.Combine(AppContext.BaseDirectory, "..\\..\\..\\..\\AxicultusHarness\\Media\\a128 h264.mp4"), clip, true);
        using var documents = Gf.LivePP.prePowerPointApp.Presentations;
        var deck = documents.Add(MsoTriState.msoFalse);
        float width = deck.PageSetup.SlideWidth, height = deck.PageSetup.SlideHeight;
        NetOffice.PowerPointApi.Slide Add(int rgb)
        {
            var slide = deck.Slides.Add(deck.Slides.Count + 1, PpSlideLayout.ppLayoutBlank);
            slide.FollowMasterBackground = MsoTriState.msoFalse;
            slide.Background.Fill.Solid();
            slide.Background.Fill.ForeColor.RGB = rgb; // (BGR)
            return slide;
        }
        Add(0x0000FF);
        void Film()
        {
            var film = Add(0x000000);
            var video = film.Shapes.AddMediaObject2(clip, MsoTriState.msoFalse, MsoTriState.msoTrue, 0, 0, width, height);
            if (loop) video.AnimationSettings.PlaySettings.LoopUntilStopped = MsoTriState.msoTrue;
            film.TimeLine.MainSequence.AddEffect(video, MsoAnimEffect.msoAnimEffectMediaPlay, MsoAnimateByLevel.msoAnimateLevelNone, MsoAnimTriggerType.msoAnimTriggerAfterPrevious);
        }
        Film();
        Add(third);
        var wiped = Add(0xFFFF00);
        wiped.SlideShowTransition.EntryEffect = PpEntryEffect.ppEffectWipeLeft;
        wiped.SlideShowTransition.Duration = 2f;
        var clicks = Add(0x000000);
        foreach (int rgb in new[] { 0x0000FF, 0x00FF00, 0xFFFFFF })
        {
            var box = clicks.Shapes.AddShape(MsoAutoShapeType.msoShapeRectangle, 0, 0, width, height);
            box.Fill.ForeColor.RGB = rgb;
            clicks.TimeLine.MainSequence.AddEffect(box, MsoAnimEffect.msoAnimEffectAppear, MsoAnimateByLevel.msoAnimateLevelNone, MsoAnimTriggerType.msoAnimTriggerOnPageClick);
        }
        Add(0x00FFFF);
        Add(0xFF0000);
        for (int slide = A136Films; slide < A136Pairs; slide++) Film();
        for (int slide = A136Pairs; slide < A136Last; slide += 2) { Film(); Add(0x00FFFF); }
        Add(0x0000FF);
        deck.SaveCopyAs(path, PpSaveAsFileType.ppSaveAsOpenXMLPresentation, MsoTriState.msoFalse);
        deck.Saved = MsoTriState.msoTrue;
        deck.Close();
    }

    private static string A136Where() => $"show slide {Gf.LivePP.ReadRunSlideNumber()?.ToString() ?? "none"}, app slide {Gf.OutputItem.CurSlide}/{Gf.LiveItem.CurSlide}";

    // The windows at the first reading point of the output, from the top.
    private static string A136Windows()
    {
        var area = Gf.OutputScreen.Bounds;
        int x = area.Left + area.Width / 4, y = area.Top + area.Height / 2;
        var found = new List<string>();
        Native.EnumWindows((window, _) =>
        {
            if (Native.IsWindowVisible(window) && GetWindowRect(window, out var r) && x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom)
                found.Add($"{Native.ClassOf(window)} '{Native.TextOf(window)}' {r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}{(OfficeLib.PowerPoint.IsTopMostWindow(window) ? " topmost" : "")}");
            return found.Count < 6;
        }, IntPtr.Zero);
        return string.Join(" | ", found);
    }

    private static Task<bool> A136At(int slide) => Until(() => Gf.LivePP.ReadRunSlideNumber() == slide && Gf.LiveItem.CurSlide == slide && Gf.OutputItem.CurSlide == slide, 6000);

    // The clip has another colour each 250 ms for 6 s: played once from the start to the end, not stopped, not started again.
    private static (bool Whole, string Told) A136Played(List<(long At, string Left, string Right)> seen)
    {
        var at = seen.Zip(seen.Skip(1)).Where(p => p.First.Left != p.Second.Left).Select(p => p.Second.At).ToList();
        long gap = at.Count < 2 ? -1 : at.Zip(at.Skip(1)).Max(p => p.Second - p.First);
        return (at.Count >= 15 && at[^1] is > 5000 and < 8000 && gap < 900, $"{at.Count} colour changes, the last at {at.LastOrDefault()} ms, longest gap {gap} ms: {A135Told(seen)}");
    }

    // From the first quarter that has the new slide to the second one.
    private static (long Length, string Told) A136Wiped(List<(long At, string Left, string Right)> seen)
    {
        long first = seen.FirstOrDefault(s => s.Left != "green" || s.Right != "green", (-1, "", "")).At;
        long whole = seen.FirstOrDefault(s => s.Left == "cyan" && s.Right == "cyan", (-1, "", "")).At;
        return (whole < 0 ? -1 : whole - first, $"{whole - first} ms: {A135Told(seen)}");
    }

    private static async Task A136Step(FrmMain form)
    {
        string folder = Path.Combine(Gf.Paths.Root, "a134"), path = Path.Combine(folder, "a134 deck 01.pptx"), clip = Path.Combine(folder, "a136 clip.mp4");
        bool advance = Gf.Flow.AdvanceNextItem;
        var none = new List<string>();
        void Next() => form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
        void Jump(int slide) { Gf.OutputItem.CurSlide = slide; form.MoveToSlide(Gf.OutputItem, KeyDirection.Refresh); }
        // As PowerPoint does it alone (a click on the show itself).
        void InPowerPoint(Action<NetOffice.PowerPointApi.SlideShowView> move)
        {
            using var windows = Gf.PreviewPPT.prePowerPointApp.SlideShowWindows;
            move(windows[1].View);
        }
        Step("a136 make the decks");
        A136MakeDeck(path, clip);
        A135MakeDeck(Path.Combine(folder, "a134 deck 02.pptx"), clip, filmFirst: true);
        await A134Select(form, 4);
        try
        {
            Gf.Flow.AdvanceNextItem = false;
            Step("a136 go live");
            var seen = await A135See(5000, none, () => Call(form, "PreviewItemToLive"));
            A136Check(seen[^1] is (_, "red", "red") && await A136At(1) && Gf.LiveItem.TotalSlides == A136Last, $"the show starts on slide 1: {A135Told(seen)}; {A136Where()}");

            Step("a136 video step");
            var (whole, told) = A136Played(await A135See(9000, none, Next));
            A136Check(whole && await A136At(A136Film), $"the operator's step: the video plays once to its end: {told}; {A136Where()}");

            Step("a136 transition step");
            Next();
            await Settle(1500);
            A136Check(await A136At(A136Green), "a step on from the video: " + A136Where());
            long handled = 0;
            var (app, toldApp) = A136Wiped(await A135See(4500, none, () => { long at = Stopwatch.GetTimestamp(); Next(); handled = (long)Stopwatch.GetElapsedTime(at).TotalMilliseconds; }));
            A136Note($"the step's handler with the transition: {handled} ms");
            bool there = await A136At(A136Wipe);
            Step("a136 transition by PowerPoint");
            InPowerPoint(view => view.GotoSlide(A136Green));
            await A136At(A136Green);
            await Settle(1500);
            var (own, toldOwn) = A136Wiped(await A135See(4500, none, () => InPowerPoint(view => view.Next())));
            A136Check(there && own > 400 && Math.Abs(app - own) <= 150, $"the operator's step: the transition is as long as PowerPoint's own ({app} and {own} ms); the step's {toldApp}; PowerPoint's {toldOwn}");
            A136Check(await A136At(A136Wipe), "a slide changed in PowerPoint itself is followed: " + A136Where());

            Step("a136 chosen slides");
            Jump(1);
            await Settle(1500);
            A136Check(await A136At(1), "a chosen slide number, back to 1: " + A136Where());
            (whole, told) = A136Played(await A135See(9000, none, () => Jump(A136Films)));
            A136Check(whole && await A136At(A136Films), $"a chosen slide number: the video plays once to its end: {told}; {A136Where()}");
            Jump(A136Green);
            await Settle(1500);
            (app, toldApp) = A136Wiped(await A135See(4500, none, () => Jump(A136Wipe)));
            A136Check(Math.Abs(app - own) <= 150 && await A136At(A136Wipe), $"a chosen slide number: the whole transition: {toldApp}; {A136Where()}");

            Step("a136 step on in a transition");
            // The next step while the transition still runs, at three moments: as two steps in PowerPoint alone (there a step
            // early in a transition only finishes it).
            foreach (int wait in new[] { 200, 700, 1200 })
            {
                Jump(A136Green);
                await Settle(3500);
                long begun = Stopwatch.GetTimestamp();
                Next();
                long first = (long)Stopwatch.GetElapsedTime(begun).TotalMilliseconds;
                await Settle(wait);
                begun = Stopwatch.GetTimestamp();
                Next();
                long second = (long)Stopwatch.GetElapsedTime(begun).TotalMilliseconds;
                // (the gate refuses a step with an error: the last slide alone does not tell that)
                string error = Gf.MainFormPPT.LastNavigationError?.Message ?? "none";
                await Settle(500);
                string soon = $"{A136Where()}, not responding {OfficeLib.PowerPointGate.NotResponding}";
                await Settle(3000);
                string end = A136Where();
                int? shown = Gf.LivePP.ReadRunSlideNumber();
                bool agree = shown is { } slide && await A136At(slide);
                Jump(A136Green);
                await Settle(3500);
                InPowerPoint(view => view.Next());
                await Settle((int)first + wait);
                InPowerPoint(view => view.Next());
                await Settle(3500);
                int? alone = Gf.LivePP.ReadRunSlideNumber();
                A136Check(error == "none" && agree && shown == alone, $"the next step {wait} ms after a step with a transition is taken (error {error}) and does as in PowerPoint alone (slide {alone}): handlers {first} and {second} ms; 0.5 s later {soon}; at the end {end}");
            }

            Step("a136 step on from a playing video");
            for (int i = 0; i < 3; i++)
            {
                int slide = A136Pairs + 2 * i, wait = 700 + 1000 * i;
                Jump(slide);
                await Settle(wait);
                long begun = Stopwatch.GetTimestamp();
                Next();
                long handler = (long)Stopwatch.GetElapsedTime(begun).TotalMilliseconds;
                string at = A136Where();
                A136Check(await A136At(slide + 1), $"a step {wait} ms into a video leaves its slide {slide}: handler {handler} ms; {at}; at the end {A136Where()}");
                await Settle(1500);
            }

            Step("a136 rotation");
            // As the show window's DoRotate: its own item first, then the message to the main form.
            var show = Field<FrmLaunchShow>(form, "LiveShow")!;
            Jump(1);
            await Settle(1500);
            (whole, told) = A136Played(await A135See(9000, none, () =>
            {
                Gf.LiveItem.CurSlide = A136Films + 1;
                Call(show, "MoveToSlideLiveItem", Gf.LiveItem, KeyDirection.Refresh);
                form.Remote_SlideChanged();
            }));
            A136Check(whole && await A136At(A136Films + 1), $"the rotation's step: the video plays once to its end: {told}; {A136Where()}");

            Step("a136 clicks");
            Jump(A136Clicks);
            await Settle(1500);
            var clicks = new List<string>();
            for (int i = 0; i < 4; i++) clicks.Add((await A135See(1500, none, Next))[^1].Left + " on " + Gf.LivePP.ReadRunSlideNumber());
            A136Check(clicks.SequenceEqual(["red on 5", "green on 5", "white on 5", "yellow on 6"]) && await A136At(A136Yellow), $"three clicks, one a step, then the next slide: {string.Join(", ", clicks)}; {A136Where()}");

            Step("a136 step time");
            var handlers = new List<double>();
            var screens = new List<long>();
            for (int i = 0; i < 20; i++)
            {
                bool on = i % 2 == 0;
                double handler = 0;
                seen = await A135See(700, none, () =>
                {
                    long at = Stopwatch.GetTimestamp();
                    form.MoveToSlide(Gf.OutputItem, on ? KeyDirection.NextOne : KeyDirection.PrevOne);
                    handler = Stopwatch.GetElapsedTime(at).TotalMilliseconds;
                });
                handlers.Add(handler);
                screens.Add(seen.FirstOrDefault(s => s.Left == (on ? "blue" : "yellow"), (-1, "", "")).At);
            }
            handlers.Sort(); screens.Sort();
            A136Note($"STEP TIME of 20 steps, min/median/max: the handler {handlers[0]:0.0}/{handlers[10]:0.0}/{handlers[^1]:0.0} ms, the new slide on the screen {screens[0]}/{screens[10]}/{screens[^1]} ms");
            // (the limits are about twice what the base and the fix take)
            A136Check(screens[0] >= 0 && handlers[10] < 150 && screens[10] < 80 && await A136At(A136Yellow), $"20 steps there and back, medians {handlers[10]:0} ms (under 150) and {screens[10]} ms (under 80): {A136Where()}");

            Step("a136 end of the show");
            Jump(A136Last);
            await Settle(1000);
            var ends = new List<string>();
            foreach (var key in new[] { KeyDirection.NextOne, KeyDirection.SpaceOne, KeyDirection.Refresh, KeyDirection.PrevOne })
            {
                seen = await A135See(1500, none, () => form.MoveToSlide(Gf.OutputItem, key));
                ends.Add($"{key}: {seen[^1].Left}, {A136Where()}, ended {Gf.LivePowerPointEnded}");
            }
            int before = A136Last - 1;
            string[] wanted = [$"NextOne: red, show slide {A136Last}, app slide {A136Last}/{A136Last}, ended False", $"SpaceOne: dark, show slide none, app slide {A136Last}/{A136Last}, ended False", $"Refresh: red, show slide {A136Last}, app slide {A136Last}/{A136Last}, ended False", $"PrevOne: yellow, show slide {before}, app slide {before}/{before}, ended False"];
            A136Check(ends.SequenceEqual(wanted), "the end of the show, as on the base: " + string.Join("; ", ends));

            Step("a136 black");
            foreach (var (name, slideNo, turn) in new (string, int, Action<bool>)[] { ("Black", A136Films + 2, on => form.LiveBlack(on)), ("Clear", A136Films + 3, on => Call(form, "LiveClear", on)) })
            {
                Jump(1);
                await Settle(1000);
                Jump(slideNo);
                await Settle(1500);
                var under = await A135See(1500, none, () => turn(true));
                string slide = A136Where();
                var after = await A135See(2500, none, () => turn(false));
                A136Note($"{name.ToUpperInvariant()} 1.5 s into the video: {A135Told(under)}; {slide}; off again: {A135Told(after)}; {A136Where()}");
            }
            Jump(1);
            await Settle(1000);
            Jump(A136Films + 4);
            await Settle(1500);
            var alert = await A135See(3000, none, form.QueryShowActive);
            form.QueryShowActive();
            A136Note($"REFERENCE ALERT 1.5 s into the video: {A135Told(alert)}; {A136Where()}");
            foreach (var (name, turn) in new (string, Action<bool>)[] { ("Black", on => form.LiveBlack(on)), ("Clear", on => Call(form, "LiveClear", on)) })
            {
                Jump(A136Green);
                await Settle(1000);
                seen = await A135See(700, none, () => turn(true));
                string during = A135Told(seen);
                seen = await A135See(1000, none, () => turn(false));
                A136Check(seen[^1] is (_, "green", "green") && await A136At(A136Green), $"{name} and back on slide 3: {during}; off again: {A135Told(seen)}; {A136Where()}");
            }

            Step("a136 another row");
            await A134Select(form, 0);
            Call(form, "PreviewItemToLive");
            await Settle(1500);
            string row = Gf.LiveItem.Type;
            await A134Select(form, 4);
            seen = await A135See(4000, none, () => Call(form, "PreviewItemToLive"));
            A136Check(row == "D" && seen[^1] is (_, "red", "red") && await A136At(1), $"a song and back to the deck: {A135Told(seen)}; {A136Where()}; windows there: {A136Windows()}");

            Step("a136 PowerPoint stands still");
            // A PowerPoint that really does not answer is told by the slide read (a busy one is not). It is this run's own: none
            // ran before it (Run-Harness.ps1).
            using (var powerPoint = Process.GetProcessesByName("POWERPNT").Single())
            {
                var still = Stopwatch.StartNew();
                _ = NtSuspendProcess(powerPoint.Handle);
                try
                {
                    bool noticed = await Until(() => OfficeLib.PowerPointGate.NotResponding, 10_000);
                    long known = still.ElapsedMilliseconds;
                    long begun = Stopwatch.GetTimestamp();
                    Next();
                    A136Check(noticed && known < 5000 && Stopwatch.GetElapsedTime(begun).TotalMilliseconds < 1500, $"a suspended PowerPoint is noticed {noticed} after {known} ms; a step then returns after {Stopwatch.GetElapsedTime(begun).TotalMilliseconds:0} ms");
                }
                finally { _ = NtResumeProcess(powerPoint.Handle); }
            }
            bool answers = await Until(() => !OfficeLib.PowerPointGate.NotResponding, 10_000);
            Jump(A136Yellow);
            A136Check(answers && await A136At(A136Yellow), $"it answers again {answers}, and a chosen slide is shown: {A136Where()}");

            Step("a136 edited deck");
            Jump(A136Green);
            await Settle(1000);
            string edited = Path.Combine(folder, "a136 edited.pptx");
            A136MakeDeck(edited, clip, 0xFFFFFF);
            File.Copy(edited, path, true);
            seen = await A135See(12000, none, () => { });
            A136Check(seen[^1] is (_, "white", "white") && await A136At(A136Green), $"the edited deck is shown on the same slide: {A135Told(seen)}; {A136Where()}");
            Jump(1);
            await Settle(1000);
            A136Check(await A136At(1), "a chosen slide after the reload: " + A136Where());

            Step("a136 ended show");
            InPowerPoint(view => view.Exit());
            await Until(() => Gf.LivePowerPointEnded, 5000);
            seen = await A135See(1500, none, Next);
            A136Check(Gf.LivePowerPointEnded && A135ShowWindows().Count == 0 && Gf.LiveItem.CurSlide >= 1, $"a step on a show that ended in PowerPoint: ended {Gf.LivePowerPointEnded}, the output {A135Told(seen)}, app slide {Gf.LiveItem.CurSlide}");

            Step("a136 video first");
            await A134Select(form, 5);
            A136Note("GO LIVE on a deck whose first slide has the video: " + A136Played(await A135See(9000, none, () => Call(form, "PreviewItemToLive"))).Told);
        }
        finally
        {
            Gf.Flow.AdvanceNextItem = advance;
            Step("a136 stop");
            if (Gf.Show.Running) GoLiveMethod().Invoke(form, [false]);
            await Settle(3000);
        }
        A136Check(!Gf.Show.Running && Gf.PowerpointList.Count == 0, $"after the stop {Gf.PowerpointList.Count} copies listed");
    }
}
