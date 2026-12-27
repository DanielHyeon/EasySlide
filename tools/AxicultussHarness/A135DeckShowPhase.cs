// The a135 cases of the a134 phase (A134_CASE). proof=1: a deck made here (plain red; a video; an animation on click; a
// wipe transition) is shown and stepped as the operator does it, and the output is read: the slide seen, the video and the
// animation and the transition running, the show window's place and order, the foreground window, PowerPoint's windows. user=1: the
// same file is also open in PowerPoint with an unsaved change, as the operator's own document. stopat=<ms>: the show is
// stopped that long after Go Live and started again at once; exit=1 with it: the window is closed at the end, in the middle of it.
// hang=1: PowerPoint (this run's own) is suspended while files are still to be opened, and goes on again later.
// bad=1: the second deck is no PowerPoint file. alert=1: an alert scrolls from the show's start on; film=1: the first deck starts
// with a video: how smooth they run while the files are opened (gaps of the picture).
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

    [DllImport("ntdll.dll")] private static extern int NtSuspendProcess(IntPtr process);
    [DllImport("ntdll.dll")] private static extern int NtResumeProcess(IntPtr process);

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
    private static void A135MakeDeck(string path, string clip, bool filmFirst = false)
    {
        // (the WPF harness's clip: an h264 video that changes its colour each 250 ms)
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
        if (!filmFirst) Add(0x0000FF); // red
        var film = Add(0x000000);
        var video = film.Shapes.AddMediaObject2(clip, MsoTriState.msoFalse, MsoTriState.msoTrue, 0, 0, width, height);
        // Plays by itself when the slide comes.
        film.TimeLine.MainSequence.AddEffect(video, MsoAnimEffect.msoAnimEffectMediaPlay, MsoAnimateByLevel.msoAnimateLevelNone, MsoAnimTriggerType.msoAnimTriggerAfterPrevious);
        var animated = Add(0x000000);
        var box = animated.Shapes.AddShape(MsoAutoShapeType.msoShapeRectangle, 0, 0, width, height);
        box.Fill.ForeColor.RGB = 0x00FF00; // green
        animated.TimeLine.MainSequence.AddEffect(box, MsoAnimEffect.msoAnimEffectWipe, MsoAnimateByLevel.msoAnimateLevelNone, MsoAnimTriggerType.msoAnimTriggerOnPageClick).Timing.Duration = 2f;
        var wiped = Add(0xFF00FF); // magenta
        wiped.SlideShowTransition.EntryEffect = PpEntryEffect.ppEffectWipeLeft;
        wiped.SlideShowTransition.Duration = 2f;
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

    // The video's own position (ms), read from the show about four times a second for 4 s.
    private static async void A135Positions(List<(long At, int Position)> positions)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 4000)
        {
            await Task.Delay(250);
            try
            {
                using var windows = Gf.PreviewPPT.prePowerPointApp.SlideShowWindows;
                positions.Add((watch.ElapsedMilliseconds, windows[1].View.Player(2).CurrentPosition));
            }
            catch (Exception ex) when (ex is COMException or NullReferenceException) { }
        }
    }

    // PowerPoint may be busy with an animation when it is asked (the app gives a reading 300 ms).
    private static Task<bool> A135On(int slide) => Until(() => Gf.LivePP.ReadRunSlideNumber() == slide, 6000);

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
        A135MakeDeck(path, Path.Combine(folder, "a135 clip.mp4"));
        await A134Select(form, 4);
        NetOffice.PowerPointApi.Presentation? own = null;
        NetOffice.PowerPointApi.Presentations? documents = null; // (disposing it disposes what was opened through it)
        PpWindowState state = default;
        using var dialogs = new PowerPointDialogWatch();
        try
        {
            if (user)
            {
                Step("a135 the operator's own document");
                documents = Gf.PreviewPPT.prePowerPointApp.Presentations;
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
            A135Check(shows.Count == 1 && GetWindowRect(shows[0], out var r) && Gf.LivePP.TargetBounds == (r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top),
                $"one show window of PowerPoint, where the app places it {Gf.LivePP.TargetBounds} (output area {area}, option {Gf.Monitors.OutputOption}): {string.Join("; ", shows.Select(w => { GetWindowRect(w, out var q); return $"{q.Left},{q.Top} {q.Right - q.Left}x{q.Bottom - q.Top} '{Native.TextOf(w)}'"; }))}");
            A135Check(shows.Count == 1 && OfficeLib.PowerPoint.IsTopMostWindow(shows[0]) && Gf.LivePP.CurrentSlideShowWindow == shows[0], "the app found that window and it is topmost");
            A135Check(Gf.LivePP.ReadRunSlideNumber() == 1 && Gf.LiveItem.TotalSlides == 4, $"the app reads slide {Gf.LivePP.ReadRunSlideNumber()} of {Gf.LiveItem.TotalSlides}");

            Step("a135 video");
            var positions = new List<(long At, int Position)>();
            // The step itself ends an automatic video at once (after View.Next the show window asks for the same slide again, on
            // the base too): the app's own command for an animation or a video plays it.
            await A135See(1500, foreground, () => form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne));
            var video = await A135See(5000, foreground, () => { form.PlayPowerPointAnimation(2); if (A134Number("read", 1) == 1) A135Positions(positions); });
            A135Check((positions.Count == 0 || positions[^1].Position - positions[0].Position > 2500) && video.Zip(video.Skip(1)).Count(p => p.First.Left != p.Second.Left) >= 8 && await A135On(2), $"slide 2: the video runs: its positions {string.Join(", ", positions.Select(p => p.At + ":" + p.Position))}; the picture {A135Told(video)}");
            Step("a135 animation");
            // The video is a step of its own on some versions of PowerPoint: on until slide 3 is there.
            for (int i = 0; i < 3 && Gf.LivePP.ReadRunSlideNumber() != 3; i++) await A135See(1500, foreground, () => form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne));
            var animation = await A135See(4000, foreground, () => form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne));
            A135Check(animation[0].Left == "dark" && animation[^1] is (_, "green", "green") && animation.Count(s => s.Left != s.Right || s.Left is not ("dark" or "green")) + animation.Count(s => s.Left == "dark") >= 3 && await A135On(3),
                $"slide 3: the animation runs on the step: {A135Told(animation)}; show slide {Gf.LivePP.ReadRunSlideNumber()}, app slide {Gf.LiveItem.CurSlide}");
            Step("a135 transition");
            var transition = await A135See(4000, foreground, () => form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne));
            A135Check(transition[^1] is (_, "magenta", "magenta") && await A135On(4),
                $"slide 4 comes with the step (which ends the transition, as the video's): {A135Told(transition)}; show slide {Gf.LivePP.ReadRunSlideNumber()}, app slide {Gf.LiveItem.CurSlide}");
            Step("a135 transition by PowerPoint");
            using (var windows = Gf.PreviewPPT.prePowerPointApp.SlideShowWindows)
            {
                // As a click on the show itself steps it.
                var view = windows[1].View;
                view.GotoSlide(3);
                await Settle(1000);
                view.Next();
                await Settle(3000);
                var whole = await A135See(4000, foreground, view.Next);
                A135Check(whole[^1] is (_, "magenta", "magenta") && whole.Count(s => s.Left != s.Right || s.Left is not ("green" or "magenta")) >= 5, $"the transition runs: {A135Told(whole)}");
            }
            Step("a135 back");
            var back = await A135See(2500, foreground, () => form.MoveToSlide(Gf.OutputItem, KeyDirection.FirstOne));
            A135Check(back[^1] is (_, "red", "red") && await A135On(1), $"back to slide 1: {A135Told(back)}");
            // (another program of this PC may come to the front by itself or by its user: told, not judged)
            A135Check(!foreground.Any(f => f.Contains("PPTFrameClass", StringComparison.Ordinal) || f.Contains("screenClass", StringComparison.Ordinal)),
                "no window of PowerPoint takes the foreground; windows of other programs: " + (foreground.Count == 0 ? "none" : string.Join("; ", foreground)));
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
            if (own != null)
            {
                own.Saved = MsoTriState.msoTrue;
                own.Close();
                // (a PowerPoint with a window of the operator stays; this one is the run's own)
                if (documents!.Count == 0) Gf.PreviewPPT.prePowerPointApp.Quit();
                documents.Dispose();
            }
        }
    }

    // A file of the list that PowerPoint cannot open: the others are open, it is told once, the show runs.
    private static async Task A135BadFile(FrmMain form)
    {
        int decks = A134Number("decks", 0);
        for (int n = 1; n <= 2; n++)
        {
            await A134Select(form, A134Row());
            await Settle(1000);
            Step($"a135 bad file {n}");
            long log = File.Exists(AppLogPath) ? new FileInfo(AppLogPath).Length : 0;
            using var dialogs = new PowerPointDialogWatch();
            Call(form, "PreviewItemToLive");
            await Until(() => Gf.PowerpointList.Count >= decks - 1, 30_000);
            await Settle(2000);
            string[] told = [.. AppLogSince(log).Split('\n').Where(l => l.Contains("was not opened", StringComparison.Ordinal)).Select(l => l.Trim())];
            A135Check(Gf.Show.Running && Gf.PowerpointList.Count == decks - 1 && told.Length == 1 && told[0].Contains("a134 deck 02", StringComparison.Ordinal),
                $"show {Gf.Show.Running}, {Gf.PowerpointList.Count} of {decks} files open; told: {string.Join(" | ", told)}; PowerPoint's visible windows: {dialogs.Seen}");
            Step($"a135 bad file stop {n}");
            GoLiveMethod().Invoke(form, [false]);
            await Settle(3000);
            A135Check(!Gf.Show.Running && Gf.PowerpointList.Count == 0, $"after the stop {Gf.PowerpointList.Count} copies listed, {Process.GetProcessesByName("POWERPNT").Length} POWERPNT");
        }
    }

    // What moves on the output while the files are opened: an alert that scrolls (drawn by the app), or a video (played by PowerPoint).
    private static async Task A135Smooth(FrmMain form)
    {
        int decks = A134Number("decks", 0);
        bool film = A134Number("film", 0) == 1;
        if (film)
        {
            string folder = Path.Combine(Gf.Paths.Root, "a134");
            A135MakeDeck(Path.Combine(folder, "a134 deck 01.pptx"), Path.Combine(folder, "a135 clip.mp4"), filmFirst: true);
        }
        for (int n = 1; n <= A134Number("times", 3); n++)
        {
            await A134Select(form, film ? 4 : 0);
            await Settle(1500);
            Step($"a135 smooth {n}");
            if (!film)
            {
                Gf.Alert.MessageDetails = "a135 a line of words that comes in from the side for some seconds, long enough";
                Gf.MessageAlert.Scroll = true; Gf.MessageAlert.Flash = false; Gf.MessageAlert.Duration = 30;
                Gf.Alert.MessageRequested = true; // (the show's start shows it, as the alert window does)
            }
            var show = Field<FrmLaunchShow>(form, "LiveShow")!;
            var clock = Stopwatch.StartNew();
            var painted = new List<long>();
            var opened = new List<long>();
            void Paint(object? s, PaintEventArgs e) => painted.Add(clock.ElapsedMilliseconds);
            var screen = Field<Control>(show, "LiveScreen")!;
            screen.Paint += Paint;
            bool stop = false;
            int before = 0;
            // (not the UI thread: a plain read of a counter)
            var files = Task.Run(() => { while (!Volatile.Read(ref stop)) { int now = Gf.PowerpointList.Count; for (; before < now; before++) opened.Add(clock.ElapsedMilliseconds); Thread.Sleep(5); } });
            var foreground = new List<string>();
            var seen = await A135See(16000, foreground, () => Call(form, "PreviewItemToLive"));
            Volatile.Write(ref stop, true);
            await files;
            screen.Paint -= Paint;
            string gaps;
            if (film)
            {
                // The clip has another colour each 250 ms (some neighbours read as the same name).
                var changes = seen.Zip(seen.Skip(1)).Where(p => p.First.Left != p.Second.Left).Select(p => p.Second.At).ToList();
                gaps = $"colour changes {changes.Count}: {string.Join(" ", changes)}";
            }
            else
            {
                var steps = painted.Zip(painted.Skip(1)).Select(p => (At: p.First, Gap: p.Second - p.First)).ToList();
                gaps = $"alert live {Gf.Alert.MessageLive}, {painted.Count} pictures from {painted.FirstOrDefault()} to {painted.LastOrDefault()} ms; longest gap {(steps.Count == 0 ? -1 : steps.Max(g => g.Gap))} ms; over 250 ms: {string.Join(", ", steps.Where(g => g.Gap > 250).Select(g => g.Gap + " at " + g.At))}";
            }
            A134($"SMOOTH {(film ? "video" : "alert")} {n}: {gaps}; files open at {string.Join(" ", opened)} ({Gf.PowerpointList.Count} of {decks})");
            GoLiveMethod().Invoke(form, [false]);
            await Settle(3000);
        }
    }

    // PowerPoint stops answering while files are still to be opened. No PowerPoint ran before this run (Run-Harness.ps1), so
    // the suspended one is its own.
    private static async Task A135Hang(FrmMain form)
    {
        int decks = A134Number("decks", 0);
        await A134Select(form, Field<ListView>(form, "WorshipListItems")!.Items.Count - 1);
        await A134Select(form, 0);
        await Settle(1500);
        Step("a135 hang");
        long log = File.Exists(AppLogPath) ? new FileInfo(AppLogPath).Length : 0;
        using var powerPoint = Process.GetProcessesByName("POWERPNT").Single();
        Call(form, "PreviewItemToLive");
        bool some = await Until(() => Gf.PowerpointList.Count >= 2, 20_000);
        _ = NtSuspendProcess(powerPoint.Handle);
        int open = Gf.PowerpointList.Count;
        var clock = Stopwatch.StartNew();
        try
        {
            bool told = await Until(() => OfficeLib.PowerPointGate.NotResponding, 60_000);
            A135Check(some && told && Gf.Show.Running && open < decks, $"PowerPoint stands still with {open} of {decks} files open: known {clock.ElapsedMilliseconds} ms later, the show runs {Gf.Show.Running}");
            // The show goes on without it: another song line, a Bible row.
            long longest = 0;
            for (int i = 0; i < 20; i++) { long at = clock.ElapsedMilliseconds; await Settle(100); longest = Math.Max(longest, clock.ElapsedMilliseconds - at); }
            await A134Select(form, 1);
            Call(form, "PreviewItemToLive");
            A135Check(Gf.LiveItem.Type == "B" && longest < 400, $"the show goes on: live item type {Gf.LiveItem.Type}; a wait of 100 ms took {longest} ms at most; {Gf.PowerpointList.Count} files open");
        }
        finally { _ = NtResumeProcess(powerPoint.Handle); }
        await Settle(3000);
        Step("a135 after the hang");
        await A134Select(form, Field<ListView>(form, "WorshipListItems")!.Items.Count - 1);
        Call(form, "PreviewItemToLive");
        bool shown = await Until(() => Gf.LivePP.ReadRunSlideNumber() == 1 && A135ShowWindows().Count > 0, 20_000);
        bool all = await Until(() => Gf.PowerpointList.Count == decks, 30_000);
        A135Check(shown && all, $"PowerPoint answers again: the last deck, sent now, is shown {shown}; the other files follow: {Gf.PowerpointList.Count} of {decks}");
        string[] lines = [.. AppLogSince(log).Split('\n').Where(l => l.Contains("PowerPoint", StringComparison.Ordinal))];
        A135Check(lines.Count(l => l.Contains("PowerPoint is not responding: ", StringComparison.Ordinal)) == 1 && lines.Count(l => l.Contains("answers again: ", StringComparison.Ordinal)) == 1 && !lines.Any(l => l.Contains("was not opened", StringComparison.Ordinal)),
            "told once that it does not answer and once that it does, no file told as not opened: " + string.Join(" | ", lines.Select(l => l.Trim())));
        GoLiveMethod().Invoke(form, [false]);
        await Settle(3000);
        A135Check(Gf.PowerpointList.Count == 0, $"after the stop {Gf.PowerpointList.Count} copies listed");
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
