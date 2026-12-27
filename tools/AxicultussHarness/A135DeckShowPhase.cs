// The a135 cases of the a134 phase (A134_CASE). proof=1: a deck made here (plain red; a video; an animation on click; a
// push transition) is shown and stepped as the operator does it, and the output is read: the slide seen, the video and the
// animation and the transition running, the show window's place and order, the foreground window, PowerPoint's windows. user=1: the
// same file is also open in PowerPoint with an unsaved change, as the operator's own document. stopat=<ms>: the show is
// stopped that long after Go Live and started again at once; exit=1 with it: the window is closed at the end, in the middle of it.
// [A135] PASS/FAIL lines. No OS input.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;
using NetOffice.OfficeApi.Enums;
using NetOffice.PowerPointApi.Enums;

namespace Harness;

internal static partial class Program
{
    [StructLayout(LayoutKind.Sequential)] private struct A135Rect { internal int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out A135Rect rect);

    private static void A135Check(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("A135", (pass ? "PASS " : "FAIL ") + what);
    }

    private static string A135Colour(int c)
    {
        static bool Is(int v) => v > 150;
        return (Is(c >> 16 & 255), Is(c >> 8 & 255), Is(c & 255)) switch
        {
            (true, false, false) => "red", (false, true, false) => "green", (false, false, true) => "blue", (true, true, false) => "yellow",
            (true, false, true) => "magenta", (false, true, true) => "cyan", (true, true, true) => "white", _ => "dark",
        };
    }

    private static List<IntPtr> A135ShowWindows()
    {
        var found = new List<IntPtr>();
        Native.EnumWindows((window, _) => { if (Native.IsWindowVisible(window) && Native.ClassOf(window) == "screenClass") found.Add(window); return true; }, IntPtr.Zero);
        return found;
    }

    // The proof deck, written over the list's first deck (a copy in the run's own folder) before it is read by the app.
    private static void A135MakeDeck(string path, string clip)
    {
        A134Clip(clip, moving: true);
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
        Add(0x0000FF); // red
        var video = Add(0x000000).Shapes.AddMediaObject2(clip, MsoTriState.msoFalse, MsoTriState.msoTrue, 0, 0, width, height);
        video.AnimationSettings.PlaySettings.PlayOnEntry = MsoTriState.msoTrue;
        var animated = Add(0x000000);
        var box = animated.Shapes.AddShape(MsoAutoShapeType.msoShapeRectangle, 0, 0, width, height);
        box.Fill.ForeColor.RGB = 0x00FF00; // green
        animated.TimeLine.MainSequence.AddEffect(box, MsoAnimEffect.msoAnimEffectWipe, MsoAnimateByLevel.msoAnimateLevelNone, MsoAnimTriggerType.msoAnimTriggerOnPageClick).Timing.Duration = 2f;
        var pushed = Add(0xFF00FF); // magenta
        pushed.SlideShowTransition.EntryEffect = PpEntryEffect.ppEffectPushLeft;
        pushed.SlideShowTransition.Duration = 2f;
        deck.SaveCopyAs(path, PpSaveAsFileType.ppSaveAsOpenXMLPresentation, MsoTriState.msoFalse);
        deck.Saved = MsoTriState.msoTrue;
        deck.Close();
    }

    // The colours at the left and the right quarter of the output, and the foreground windows of other processes, while a step runs.
    private static async Task<List<(long At, string Left, string Right)>> A135See(int milliseconds, List<string> foreground, Action step)
    {
        var area = Gf.OutputScreen.Bounds;
        var seen = new List<(long, string, string)>();
        bool stop = false;
        var watch = Stopwatch.StartNew();
        using var shot = new Bitmap(area.Width, 8, PixelFormat.Format32bppRgb);
        var reader = Task.Run(() =>
        {
            using var graphics = Graphics.FromImage(shot);
            while (!Volatile.Read(ref stop))
            {
                long now = watch.ElapsedMilliseconds;
                graphics.CopyFromScreen(new Point(area.Left, area.Top + area.Height / 2), Point.Empty, shot.Size);
                seen.Add((now, A135Colour(shot.GetPixel(area.Width / 4, 4).ToArgb()), A135Colour(shot.GetPixel(area.Width * 3 / 4, 4).ToArgb())));
                IntPtr front = Native.GetForegroundWindow();
                Native.GetWindowThreadProcessId(front, out uint process);
                if (process != Environment.ProcessId)
                {
                    string who = $"{Native.ClassOf(front)} '{Native.TextOf(front)}'";
                    if (foreground.Count == 0 || !foreground[^1].EndsWith(who, StringComparison.Ordinal)) foreground.Add($"{now} ms {who}");
                }
                Thread.Sleep(10);
            }
        });
        await Task.Yield();
        step();
        while (watch.ElapsedMilliseconds < milliseconds) await Settle(100);
        Volatile.Write(ref stop, true);
        await reader;
        return seen;
    }

    private static string A135Told(List<(long At, string Left, string Right)> seen)
    {
        var parts = new List<string>();
        string last = "";
        foreach (var (at, left, right) in seen)
        {
            string now = left == right ? left : left + "/" + right;
            if (now != last) parts.Add($"{at} {now}");
            last = now;
        }
        return string.Join(", ", parts) + $" ({seen.Count} readings)";
    }

    private static async Task A135Proof(FrmMain form)
    {
        string folder = Path.Combine(Gf.Paths.Root, "a134"), path = Path.Combine(folder, "a134 deck 01.pptx");
        bool user = A134Number("user", 0) == 1;
        Step("a135 make the deck");
        A135MakeDeck(path, Path.Combine(folder, "a135 clip.avi"));
        await A134Select(form, 4);
        NetOffice.PowerPointApi.Presentation? own = null;
        PpWindowState state = default;
        using var dialogs = new PowerPointDialogWatch();
        try
        {
            if (user)
            {
                Step("a135 the operator's own document");
                using var documents = Gf.PreviewPPT.prePowerPointApp.Presentations;
                own = documents.Open(path, MsoTriState.msoFalse, MsoTriState.msoFalse, MsoTriState.msoTrue);
                own.Slides[1].Background.Fill.ForeColor.RGB = 0xFFFFFF; // not saved: the show must not have it
                state = own.Windows[1].WindowState;
                await Settle(1500);
            }
            var foreground = new List<string>();
            bool front = Native.BringToForeground(form.Handle);
            A134($"proof: operator window in the foreground {front}; user document {(own == null ? "none" : own.FullName + " " + state)}");
            Step("a135 go live");
            var start = await A135See(6000, foreground, () => Call(form, "PreviewItemToLive"));
            var area = Gf.OutputScreen.Bounds;
            A135Check(start[^1] is (_, "red", "red"), $"the show has the saved first slide (red): {A135Told(start)}");
            var shows = A135ShowWindows();
            A135Check(shows.Count == 1 && GetWindowRect(shows[0], out var r) && Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) == area,
                $"one show window of PowerPoint, over the output area {area}: {string.Join("; ", shows.Select(w => { GetWindowRect(w, out var q); return $"{q.Left},{q.Top} {q.Right - q.Left}x{q.Bottom - q.Top} '{Native.TextOf(w)}'"; }))}");
            A135Check(shows.Count == 1 && OfficeLib.PowerPoint.IsTopMostWindow(shows[0]) && Gf.LivePP.CurrentSlideShowWindow == shows[0], "the app found that window and it is topmost");
            A135Check(Gf.LivePP.ReadRunSlideNumber() == 1 && Gf.LiveItem.TotalSlides == 4, $"the app reads slide {Gf.LivePP.ReadRunSlideNumber()} of {Gf.LiveItem.TotalSlides}");

            Step("a135 video");
            var video = await A135See(5000, foreground, () => form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne));
            A135Check(video.Count(s => s.Left == "blue") >= 3 && video.Count(s => s.Left == "yellow") >= 3 && Gf.LivePP.ReadRunSlideNumber() == 2, $"slide 2: the video runs: {A135Told(video)}");
            Step("a135 animation");
            // The video is a step of its own on some versions of PowerPoint: on until slide 3 is there.
            for (int i = 0; i < 3 && Gf.LivePP.ReadRunSlideNumber() != 3; i++) await A135See(1500, foreground, () => form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne));
            var animation = await A135See(4000, foreground, () => form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne));
            A135Check(animation[0].Left == "dark" && animation[^1] is (_, "green", "green") && animation.Count(s => s.Left != s.Right || s.Left is not ("dark" or "green")) + animation.Count(s => s.Left == "dark") >= 3 && Gf.LivePP.ReadRunSlideNumber() == 3,
                $"slide 3: the animation runs on the step: {A135Told(animation)}; show slide {Gf.LivePP.ReadRunSlideNumber()}, app slide {Gf.LiveItem.CurSlide}");
            Step("a135 transition");
            var transition = await A135See(4000, foreground, () => form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne));
            A135Check(transition[^1] is (_, "magenta", "magenta") && transition.Count(s => s is (_, "green", "magenta")) >= 3 && Gf.LivePP.ReadRunSlideNumber() == 4,
                $"slide 4: the transition runs: {A135Told(transition)}; show slide {Gf.LivePP.ReadRunSlideNumber()}, app slide {Gf.LiveItem.CurSlide}");
            Step("a135 back");
            var back = await A135See(2500, foreground, () => form.MoveToSlide(Gf.OutputItem, KeyDirection.FirstOne));
            A135Check(back[^1] is (_, "red", "red") && Gf.LivePP.ReadRunSlideNumber() == 1, $"back to slide 1: {A135Told(back)}");
            A135Check(foreground.Count == 0, "the foreground stays in the app's windows: " + (foreground.Count == 0 ? "yes" : string.Join("; ", foreground)));
            A135Check(!dialogs.Seen.Contains("Presenter", StringComparison.OrdinalIgnoreCase) && !dialogs.Seen.Contains("발표자", StringComparison.Ordinal), $"no presenter view; PowerPoint's visible windows: {dialogs.Seen}");
            Step("a135 stop");
            GoLiveMethod().Invoke(form, [false]);
            await Settle(4000);
            A135Check(A135ShowWindows().Count == 0 && Gf.PowerpointList.Count == 0, $"after the stop: {A135ShowWindows().Count} show window(s), {Gf.PowerpointList.Count} copies listed");
            if (own != null)
                A135Check(own.Windows.Count == 1 && own.Saved == MsoTriState.msoFalse && own.Windows[1].WindowState == state,
                    $"the operator's document is as it was: windows {own.Windows.Count}, unsaved {own.Saved == MsoTriState.msoFalse}, {own.Windows[1].WindowState} (before {state})");
        }
        finally
        {
            if (Gf.Show.Running) GoLiveMethod().Invoke(form, [false]);
            if (own != null) { own.Saved = MsoTriState.msoTrue; own.Close(); own.Dispose(); }
        }
    }

    // Stop in the middle of the files' opening, and Go Live again at once.
    private static async Task A135StopEarly(FrmMain form)
    {
        await A134Select(form, A134Row());
        await Settle(1500);
        for (int n = 1; n <= A134Number("times", 3); n++)
        {
            Step($"a135 stop early {n}");
            Call(form, "PreviewItemToLive");
            await Settle(A134Number("stopat", 0));
            int open = Gf.PowerpointList.Count;
            var clock = Stopwatch.StartNew();
            GoLiveMethod().Invoke(form, [false]);
            long stopped = clock.ElapsedMilliseconds;
            A135Check(!Gf.Show.Running && Gf.PowerpointList.Count == 0, $"stop {n}, {A134Number("stopat", 0)} ms after Go Live with {open} file(s) open: {stopped} ms, {Gf.PowerpointList.Count} copies listed");
            // A song as a rule: the show itself is up at once.
            clock.Restart();
            Call(form, "PreviewItemToLive");
            long live = clock.ElapsedMilliseconds;
            int decks = A134Number("decks", 0);
            bool all = await Until(() => Gf.PowerpointList.Count == decks, 60_000);
            A135Check(Gf.Show.Running && all, $"Go Live again {n}: {live} ms, all {Gf.PowerpointList.Count} of {decks} files open after {clock.ElapsedMilliseconds} ms");
            GoLiveMethod().Invoke(form, [false]);
            await Settle(1000);
            int left = Gf.LivePP.prePowerPointApp == null ? 0 : -1;
            using (var documents = Gf.PreviewPPT.prePowerPointApp?.Presentations) left = documents?.Count ?? left;
            A135Check(!Gf.Show.Running && left is 0, $"after the second stop {n}: {left} presentation(s) open in PowerPoint, {Process.GetProcessesByName("POWERPNT").Length} POWERPNT");
        }
        if (A134Number("exit", 0) != 1) return;
        // The app is closed in the middle of the opening: the run's end tells whether a PowerPoint is left.
        Step("a135 close early");
        Call(form, "PreviewItemToLive");
        await Settle(A134Number("stopat", 0));
        A134($"closing the window with {Gf.PowerpointList.Count} file(s) open, show running {Gf.Show.Running}");
        // (the phase does not stop the show: the window's close does)
    }
}
