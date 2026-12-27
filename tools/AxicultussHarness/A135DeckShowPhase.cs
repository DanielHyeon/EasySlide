// The a135 cases of the a134 phase (A134_CASE). proof=1: a deck made here (plain red; a video; an animation on click; a
// wipe transition) is shown and stepped as the operator does it, and the output is read: the slide seen, the video and the
// animation and the transition running, the show window's place and order, the foreground window, PowerPoint's windows. user=1: the
// same file is also open in PowerPoint with an unsaved change, as the operator's own document. stopat=<ms>: the show is
// stopped that long after Go Live and started again at once; exit=1 with it: the window is closed at the end, in the middle of it.
// hang=1: PowerPoint (this run's own) is suspended hangat=<ms> after the second file is open, and goes on again later; with it
// stophang=1 the show is stopped while it stands still (restart=<ms>: Go Live that long after it goes on, 3000 without it), stranger=1 another program's copy (untitled, no window, no mark) is open,
// wpf=1 a process with the WPF app's name runs. shapes=<n>: the second deck has so many hidden shapes that it opens slowly.
// pause=<ms>: PowerPoint stands still so long in the opening of a later file (hangat=, as above): a slow file; with
// lose=1 another copy is gone when it answers again, with during=1 a deck is sent as soon as the window goes on.
// ahead=1: nothing is opened ahead while a deck is live (also under the black screen); the files follow when a song is.
// change=1: during a song's show a deck is added to the list and sent, then another list with other decks is opened.
// big=<MB>: the second deck holds a video of that size (with heart=1: how long such a file keeps the window).
// bad=1: the second deck is no PowerPoint file (row=deck: a list in which only decks are sent). With row=deck also: the file repaired and sent
// again, and a deck without slides. gone=1: PowerPoint (this run's own) ends in a song's show, then good decks are sent. still=1: it stands
// still with a deck live while another deck is sent twice. alert=1: an alert scrolls from the show's start on; film=1: the first deck starts
// with a video: how smooth they run while the files are opened (gaps of the picture).
// [A135] PASS/FAIL lines. No OS input.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Localization;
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

    // What PowerPoint itself has open: the name, this app's mark (which run, which file; "" without one), the windows.
    private static List<(string Name, string Mark, int Windows)> A135InPowerPoint()
    {
        using var documents = (Gf.LivePP.prePowerPointApp ?? Gf.PreviewPPT.prePowerPointApp).Presentations;
        var found = new List<(string, string, int)>();
        for (int i = 1; i <= documents.Count; i++) found.Add((documents[i].FullName, documents[i].Tags["AXICULTUS_SHOWCOPY"] ?? "", documents[i].Windows.Count));
        return found;
    }

    // Untitled, no window, no mark: a copy of an opening that was given up (or another program's).
    private static int A135Unmarked() => A135InPowerPoint().Count(d => d.Windows == 0 && d.Mark.Length == 0 && !d.Name.Contains('\\'));

    private static string A135Decks() => string.Join("; ", A135InPowerPoint().Select(d => $"{d.Name} [{Path.GetFileName(d.Mark)}] {d.Windows}"));

    // Each file of the list once: no copy more than the app lists, no file with two.
    private static void A135Once(string what, string? file = null)
    {
        var marks = A135InPowerPoint().Select(d => d.Mark).Where(k => k.Length > 0).ToList();
        A135Check(marks.Count == marks.Distinct(StringComparer.OrdinalIgnoreCase).Count() && (marks.Count == Gf.PowerpointList.Count || A134Number("lose", 0) == 1)
            && (file == null || marks.Count(k => k.EndsWith("|" + file, StringComparison.OrdinalIgnoreCase)) == 1),
            $"no file is open twice, {what}: {marks.Count} copies in PowerPoint, {marks.Distinct(StringComparer.OrdinalIgnoreCase).Count()} files, {Gf.PowerpointList.Count} listed{(file == null ? "" : $"; '{Path.GetFileName(file)}' {marks.Count(k => k.EndsWith("|" + file, StringComparison.OrdinalIgnoreCase))} time(s)")}");
    }

    // What a key press would wait: a message of the window's thread every 15 ms, until told to stop.
    private static Task<List<(long At, long Wait)>> A135Waits(FrmMain form, Stopwatch clock, Func<bool> stop) => Task.Run(() =>
    {
        var waits = new List<(long, long)>();
        while (!stop())
        {
            long at = clock.ElapsedMilliseconds;
            using var done = new ManualResetEventSlim();
            form.BeginInvoke(done.Set);
            done.Wait(90_000);
            waits.Add((at, clock.ElapsedMilliseconds - at));
            Thread.Sleep(15);
        }
        return waits;
    });

    // A limit the case names (window=, first=, wait=): judged only then.
    private static void A135Limit(string key, long value, string what)
    {
        if (A134Case.ContainsKey(key)) A135Check(value >= 0 && value <= A134Number(key, 0), $"{what}: {value} ms, limit {A134Number(key, 0)} ms");
    }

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
        if (A134Number("big", 0) is > 0 and var megabytes)
        {
            // (a "free" box behind the film: the players pass over it)
            var filler = new byte[megabytes << 20];
            new Random(1).NextBytes(filler);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(filler, filler.Length);
            "free"u8.CopyTo(filler.AsSpan(4));
            using var end = new FileStream(clip, FileMode.Append);
            end.Write(filler);
        }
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

    // The list changes during a show.
    private static async Task A135Change(FrmMain form)
    {
        int decks = A134Number("decks", 0);
        var list = Field<ListView>(form, "WorshipListItems")!;
        string folder = Path.Combine(Gf.Paths.Root, "a134"), added = Path.Combine(folder, "a135 added.pptx");
        File.Copy(Path.Combine(folder, "a134 deck 01.pptx"), added, true);
        await A134Select(form, 0);
        await Settle(1000);
        Step("a135 a deck added");
        Call(form, "PreviewItemToLive");
        await Until(() => Gf.PowerpointList.Count == decks, 30_000);
        Call(form, "AddExternalFileToWorshipList", added, list.Items.Count);
        await A134Select(form, list.Items.Count - 1);
        await Settle(1000);
        var clock = Stopwatch.StartNew();
        Call(form, "PreviewItemToLive");
        long back = clock.ElapsedMilliseconds;
        bool up = await Until(() => A135ShowWindows().Count == 1, 5000);
        A135Check(up && await A135On(1), $"a deck added during the show and sent is shown {up}: handler {back} ms, live item '{Gf.LiveItem.Title}' slides {Gf.LiveItem.TotalSlides}, {Gf.PowerpointList.Count} files open");
        Step("a135 another list");
        await A134Select(form, 0);
        await Settle(1000);
        Call(form, "PreviewItemToLive");
        await Settle(1000);
        int before = Gf.PowerpointList.Count;
        clock.Restart();
        Field<ComboBox>(form, "SessionList")!.SelectedItem = A134List + "b";
        back = clock.ElapsedMilliseconds;
        bool all = await Until(() => Gf.PowerpointList.Count == before + decks, 30_000);
        A135Check(all && Gf.OpenLists.WorshipList == A134List + "b", $"another list with {decks} other decks: handler {back} ms, all open after {clock.ElapsedMilliseconds} ms ({before} -> {Gf.PowerpointList.Count}); the show runs {Gf.Show.Running}");
        await A134Select(form, list.Items.Count - 1);
        await Settle(1000);
        Call(form, "PreviewItemToLive");
        // (the first deck's show runs on under it, as always)
        up = await Until(() => Gf.LivePP.CurrentSlideShowWindow != IntPtr.Zero && OfficeLib.PowerPoint.IsTopMostWindow(Gf.LivePP.CurrentSlideShowWindow), 5000);
        A135Check(up && await A135On(1), $"its last deck is shown {up}: '{Gf.LiveItem.Title}', {A135ShowWindows().Count} show windows");
        GoLiveMethod().Invoke(form, [false]);
        await Settle(3000);
        A135Check(Gf.PowerpointList.Count == 0 && A135ShowWindows().Count == 0, $"after the stop {Gf.PowerpointList.Count} copies listed");
    }

    // A file of the list that PowerPoint cannot open: the others are open, it is told once, the show runs.
    private static async Task A135BadFile(FrmMain form)
    {
        string Notice() => Field<ToolStripStatusLabel>(form, "errorNoticeLabel") is { Visible: true } label ? label.Text ?? "" : "";
        int decks = A134Number("decks", 0);
        if (A134Row() > 3) { await A135BadFileDecksOnly(form); return; }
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
            string before = Notice();
            A135SelectNow(form, 5);
            await Settle(1000);
            Call(form, "PreviewItemToLive");
            await Settle(1500);
            A135Check(Notice().Contains("a134 deck 02.pptx", StringComparison.Ordinal), $"told '{before}'; its row is sent: '{Notice()}'");
            Step($"a135 bad file stop {n}");
            GoLiveMethod().Invoke(form, [false]);
            await Settle(3000);
            A135Check(!Gf.Show.Running && Gf.PowerpointList.Count == 0, $"after the stop {Gf.PowerpointList.Count} copies listed, {Process.GetProcessesByName("POWERPNT").Length} POWERPNT");
        }
    }

    // A134Select waits for the preview of the row; this does not.
    private static void A135SelectNow(FrmMain form, int row)
    {
        var list = Field<ListView>(form, "WorshipListItems")!;
        list.SelectedItems.Clear();
        list.Items[row].Selected = list.Items[row].Focused = true;
        Call(form, "WorshipListIndexChanged");
    }

    // Only decks are sent: when and how is the operator told of a file that does not open, at each sending of its row?
    private static async Task A135BadFileDecksOnly(FrmMain form)
    {
        int decks = A134Number("decks", 0);
        string Deck(int n) => Path.Combine(Gf.Paths.Root, "a134", $"a134 deck {n:00}.pptx");
        string Named(int n) => UiText.Format("gfFileHelpers", "PowerPointFileNotOpened", Path.GetFileName(Deck(n)));
        string notStarted = UiText.Format("gfPowerPoint", "ItemNotStarted", "");
        var given = new List<string>();
        var hook = typeof(FrmMain).GetField("noticeGiven", BindingFlags.Static | BindingFlags.NonPublic)!;
        hook.SetValue(null, (Action<string>)given.Add);
        // Sends the row (0: the song) and reads the notices it brings.
        async Task<string[]> Send(int deck, string what)
        {
            A135SelectNow(form, deck == 0 ? 0 : 3 + deck); // (no preview comes of a broken file)
            await Settle(1500);
            given.Clear();
            Call(form, "PreviewItemToLive");
            await Settle(2500);
            string bar = Field<ToolStripStatusLabel>(form, "errorNoticeLabel") is { Visible: true } label ? label.Text ?? "" : "";
            A134($"{what}: notices [{string.Join(" || ", given)}], bar '{bar}', live '{Gf.LiveItem.Title}' run {Gf.PowerPointRuns.LiveRun}, {Gf.PowerpointList.Count} of {decks} open");
            return [.. given];
        }
        bool Shown() => Gf.PowerPointRuns.LiveRun == Gf.LivePowerPointRun.Started && Gf.LivePP.ReadRunSlideNumber() == 1;
        bool Is(string[] told, string text) => told.Length == 1 && told[0].Contains(text, StringComparison.Ordinal);
        try
        {
            string[] told;
            if (A134Number("gone", 0) == 1)
            {
                await Send(0, "a song");
                await Until(() => Gf.PowerpointList.Count == decks, 20_000);
                Step("a135 PowerPoint ends in the show");
                var mine = Process.GetProcessesByName("POWERPNT");
                if (mine.Length != 1 || mine[0].StartTime < Process.GetCurrentProcess().StartTime || mine[0].MainWindowHandle != IntPtr.Zero) { A135Check(false, $"not ended: {mine.Length} POWERPNT, not surely this run's"); return; }
                mine[0].Kill();
                mine[0].WaitForExit(5000);
                foreach (int deck in new[] { 1, 1, 4, 4 })
                {
                    told = await Send(deck, $"PowerPoint is gone, the good deck {deck:00} is sent");
                    A135Check(!told.Any(t => t.Contains(Named(deck), StringComparison.Ordinal)) && (Shown() || told.Length > 0), $"shown {Shown()}; not told as a broken file, and not silent when not shown");
                }
                return;
            }
            if (A134Number("still", 0) == 1)
            {
                await Send(1, "a deck is live");
                Step("a135 PowerPoint stands still, a deck is live");
                using var powerPoint = Process.GetProcessesByName("POWERPNT").Single();
                A135Check(OfficeLib.PowerPoint.IsTopMostWindow(Gf.LivePP.CurrentSlideShowWindow), "the live deck's show is on top");
                A135SelectNow(form, 6);
                await Settle(2500);
                _ = NtSuspendProcess(powerPoint.Handle);
                try
                {
                    for (int n = 1; n <= 2; n++)
                    {
                        given.Clear();
                        Call(form, "PreviewItemToLive");
                        await Settle(300);
                        A135Check(given.Count(t => t.Contains(notStarted, StringComparison.Ordinal)) == 1, $"another deck is sent, {n}: [{string.Join(" || ", given)}], run {Gf.PowerPointRuns.LiveRun}");
                    }
                }
                finally { _ = NtResumeProcess(powerPoint.Handle); }
                await Settle(2500);
                await Send(3, "it goes on, the deck is sent again");
                var shows = A135ShowWindows();
                A135Check(Shown() && shows.Count(w => OfficeLib.PowerPoint.IsTopMostWindow(w)) == 1 && OfficeLib.PowerPoint.IsTopMostWindow(Gf.LivePP.CurrentSlideShowWindow), $"it is shown, and only its own show is on top ({shows.Count} show windows)");
                return;
            }
            await A134Select(form, 4);
            await Settle(1000);
            Step("a135 bad file, decks only");
            told = await Send(1, "the first deck");
            await Settle(3000);
            A135Check(told.Length == 0 && given.Count == 0 && Gf.PowerpointList.Count == 1, "with the first deck live nothing is told and no other file is open");
            for (int n = 1; n <= 2; n++) A135Check(Is(await Send(2, $"the bad file is sent, {n}"), Named(2)), $"sending {n}: one notice, with its name");
            File.Copy(Deck(1), Deck(2), true);
            told = await Send(2, "the bad file is repaired and sent again");
            A135Check(told.Length == 0 && Shown(), "it is shown");

            File.WriteAllBytes(Deck(3), new byte[60_000]);
            A135Check(Is(await Send(3, "another bad file is sent"), Named(3)), "one notice, with its name");
            File.Delete(Deck(3));
            using (var all = Gf.PreviewPPT.prePowerPointApp.Presentations)
            using (var empty = all.Add(MsoTriState.msoFalse)) { empty.SaveAs(Deck(3)); empty.Close(); }
            A135Check(Is(await Send(3, "it opens now, but has no slides"), notStarted), "one notice, that it could not be started");

            told = await Send(0, "a song");
            await Until(() => Gf.PowerpointList.Count == decks, 10_000);
            await Settle(1500);
            A135Check(given.Count == 0 && Gf.PowerpointList.Count == decks, $"the others are opened with no notice more ({given.Count})");
        }
        finally
        {
            hook.SetValue(null, null);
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
            // (each turn of the timer that opens the files: from inside another call of the window's thread, or by itself)
            var ticks = new List<string>();
            void Tick(object? s, EventArgs e) => ticks.Add($"{clock.ElapsedMilliseconds}{(Environment.StackTrace.Split("Tick").Length > 0 && System.Text.RegularExpressions.Regex.Matches(Environment.StackTrace, "at Axicultus\\.").Count > 1 ? " " + string.Join("<", System.Text.RegularExpressions.Regex.Matches(Environment.StackTrace, "at (Axicultus\\.\\S+?|NetOffice\\.\\S+?)\\(").Select(x => x.Groups[1].Value)) : "")}");
            var timer = Field<System.Windows.Forms.Timer>(form, "_showFilesTimer")!;
            if (A134Number("ticks", 0) == 1) timer.Tick += Tick;
            var files = Task.Run(() => { while (!Volatile.Read(ref stop)) { int now = Gf.PowerpointList.Count; for (; before < now; before++) opened.Add(clock.ElapsedMilliseconds); Thread.Sleep(5); } });
            var foreground = new List<string>();
            var positions = new List<(long At, int Position)>();
            Task<List<(long At, long Wait)>>? beat = null;
            var seen = await A135See(film ? 5000 : 16000, foreground, () =>
            {
                Call(form, "PreviewItemToLive");
                // (the app's own command plays the video: see the proof)
                if (film) { form.PlayPowerPointAnimation(1); if (A134Number("read", 1) == 1) A135Positions(positions); }
                if (A134Number("heart", 0) == 1) beat = A135Waits(form, clock, () => Volatile.Read(ref stop));
            });
            Volatile.Write(ref stop, true);
            timer.Tick -= Tick;
            if (ticks.Count > 0) A134("TICKS " + string.Join(", ", ticks));
            await files;
            if (beat != null)
            {
                var waits = await beat;
                A134($"WAITS {(film ? "video" : "alert")} {n}: longest {waits.Max(w => w.Wait)} ms of {waits.Count}; over 200 ms: {string.Join(", ", waits.Where(w => w.Wait > 200).Select(w => w.Wait + " at " + w.At))}");
                A135Limit("wait", waits.Max(w => w.Wait), $"the longest wait of a key while the files are opened and a {(film ? "video" : "alert")} is live, {n}");
            }
            screen.Paint -= Paint;
            string gaps;
            if (film)
            {
                // The clip has another colour each 250 ms (some neighbours read as the same name).
                var changes = seen.Zip(seen.Skip(1)).Where(p => p.First.Left != p.Second.Left).Select(p => p.Second.At).ToList();
                gaps = $"colour changes {changes.Count}: {string.Join(" ", changes)}; its positions {string.Join(", ", positions.Select(p => p.At + ":" + p.Position))}";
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
        bool stranger = A134Number("stranger", 0) == 1, wpf = A134Number("wpf", 0) == 1;
        if (stranger)
        {
            using var others = Gf.PreviewPPT.prePowerPointApp.Presentations;
            others.Open(Path.Combine(Gf.Paths.Root, "a134", "a134 deck 01.pptx"), MsoTriState.msoFalse, MsoTriState.msoTrue, MsoTriState.msoFalse);
        }
        Process? other = null;
        if (wpf)
        {
            string name = Path.Combine(Gf.Paths.Root, "a134", "Axicultus.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), name, true);
            other = Process.Start(new ProcessStartInfo(name, "-n 120 127.0.0.1") { CreateNoWindow = true, UseShellExecute = false })!;
        }
        // (not the UI thread: it may be in the middle of the third file)
        var suspended = Task.Run(() =>
        {
            for (int i = 0; i < 4000 && Gf.PowerpointList.Count < 2; i++) Thread.Sleep(5);
            Thread.Sleep(A134Number("hangat", 0));
            _ = NtSuspendProcess(powerPoint.Handle);
            return Gf.PowerpointList.Count;
        });
        var clock = Stopwatch.StartNew();
        Call(form, "PreviewItemToLive");
        long live = clock.ElapsedMilliseconds;
        // (from the command's end on: the file in whose opening it stands still is waited for)
        bool stop = false;
        var waits = A135Waits(form, clock, () => Volatile.Read(ref stop));
        int open = await suspended;
        try
        {
            bool told = await Until(() => OfficeLib.PowerPointGate.NotResponding, 60_000);
            await Settle(3000);
            Volatile.Write(ref stop, true);
            long wait = (await waits).Max(w => w.Wait);
            A135Check(told && Gf.Show.Running && open >= 2 && open < decks && wait < 5500, $"PowerPoint stands still with {open} of {decks} files open: known {told}, the show runs {Gf.Show.Running}; Go Live took {live} ms, the window stood still for {wait} ms at most after it");
            // The show goes on without it: another song line, a Bible row.
            long longest = 0;
            for (int i = 0; i < 20; i++) { long at = clock.ElapsedMilliseconds; await Settle(100); longest = Math.Max(longest, clock.ElapsedMilliseconds - at); }
            await A134Select(form, 1);
            Call(form, "PreviewItemToLive");
            A135Check(Gf.LiveItem.Type == "B" && longest < 400, $"the show goes on: live item type {Gf.LiveItem.Type}; a wait of 100 ms took {longest} ms at most; {Gf.PowerpointList.Count} files open");
            A135Check(OfficeLib.PowerPoint.LeftOpenCount == 1, $"one opening was given up in its middle and is remembered: {OfficeLib.PowerPoint.LeftOpenCount} (else this run proves nothing about it)");
            if (A134Number("stophang", 0) == 1)
            {
                clock.Restart();
                GoLiveMethod().Invoke(form, [false]);
                A135Check(!Gf.Show.Running && OfficeLib.PowerPoint.LeftOpenCount == 1, $"the show is stopped while it stands still: {clock.ElapsedMilliseconds} ms; still remembered: {OfficeLib.PowerPoint.LeftOpenCount}");
            }
        }
        finally { _ = NtResumeProcess(powerPoint.Handle); }
        await Settle(A134Number("restart", 3000));
        Step("a135 after the hang");
        if (A134Number("stophang", 0) == 1)
        {
            if (!A134Case.ContainsKey("restart")) A135Check(A135Unmarked() == 1, "PowerPoint finished the opening that was given up: " + A135Decks());
            if (A134Number("exit", 0) == 1) return; // (the app's end closes it: PowerPoint's end tells)
            await A134Select(form, 0);
            Call(form, "PreviewItemToLive");
            await Until(() => Gf.PowerpointList.Count >= decks, 15_000);
            A135Check(A135Unmarked() == 0 && OfficeLib.PowerPoint.LeftOpenCount == 0 && Gf.PowerpointList.Count == decks, $"the next show start closed it, and all files are opened ({Gf.PowerpointList.Count} of {decks}): {OfficeLib.PowerPoint.LeftOpenCount} remembered; {A135Decks()}");
            GoLiveMethod().Invoke(form, [false]);
            await Settle(3000);
            A135Check(A135InPowerPoint().Count == 0, "after the stop PowerPoint has nothing open: " + A135Decks());
            return;
        }
        await A134Select(form, Field<ListView>(form, "WorshipListItems")!.Items.Count - 1);
        Call(form, "PreviewItemToLive");
        bool shown = await Until(() => Gf.LivePP.ReadRunSlideNumber() == 1 && A135ShowWindows().Count > 0, 20_000);
        // (with the deck live nothing is opened ahead)
        await A134Select(form, 0);
        Call(form, "PreviewItemToLive");
        bool all = await Until(() => Gf.PowerpointList.Count >= decks - 1, 30_000);
        // (the file in whose opening it stood still is left for its own turn)
        A135Check(shown && all, $"PowerPoint answers again: the last deck, sent now, is shown {shown}; the other files follow with a song: {Gf.PowerpointList.Count} of {decks}");
        int kept = stranger ? 2 : wpf ? 1 : 0;
        A135Check(A135Unmarked() == kept && OfficeLib.PowerPoint.LeftOpenCount == (kept > 0 ? 1 : 0),
            (kept == 0 ? "the copy of the given-up opening is closed" : "copies whose owner cannot be told are left alone") + $": {A135Unmarked()} without a mark, {OfficeLib.PowerPoint.LeftOpenCount} remembered; {A135Decks()}");
        A135Once("after the hang");
        string[] lines = [.. AppLogSince(log).Split('\n').Where(l => l.Contains("PowerPoint", StringComparison.Ordinal))];
        A135Check(lines.Count(l => l.Contains("PowerPoint is not responding: ", StringComparison.Ordinal)) == 1 && lines.Count(l => l.Contains("answers again: ", StringComparison.Ordinal)) == 1 && !lines.Any(l => l.Contains("was not opened", StringComparison.Ordinal)),
            "told once that it does not answer and once that it does, no file told as not opened: " + string.Join(" | ", lines.Select(l => l.Trim())));
        GoLiveMethod().Invoke(form, [false]);
        await Settle(3000);
        A135Check(Gf.PowerpointList.Count == 0 && A135InPowerPoint().Count == kept, $"after the stop {Gf.PowerpointList.Count} copies listed; PowerPoint has open: {A135Decks()}");
        if (other == null) return;
        other.Kill();
        other.WaitForExit();
        other.Dispose();
        await A134Select(form, 0);
        Call(form, "PreviewItemToLive");
        await Settle(2000);
        A135Check(A135Unmarked() == 0 && OfficeLib.PowerPoint.LeftOpenCount == 0, $"the WPF app has gone: the next show start closed the copy: {A135Decks()}");
    }

    // The second deck gets so many shapes that PowerPoint needs seconds for it.
    private static void A135SlowDeck(string path)
    {
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Update))
        {
            var entry = zip.GetEntry("ppt/slides/slide1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open())) xml = reader.ReadToEnd();
            entry.Delete();
            var shapes = new System.Text.StringBuilder();
            for (int i = 0; i < A134Number("shapes", 0); i++)
                shapes.Append($"<p:sp><p:nvSpPr><p:cNvPr id=\"{100000 + i}\" name=\"s{i}\" hidden=\"1\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"{i % 200 * 40000}\" y=\"{i / 200 * 40000}\"/><a:ext cx=\"30000\" cy=\"30000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" sz=\"100\"/><a:t>word {i}</a:t></a:r></a:p></p:txBody></p:sp>");
            using var writer = new StreamWriter(zip.CreateEntry("ppt/slides/slide1.xml").Open());
            writer.Write(xml.Replace("</p:spTree>", shapes + "</p:spTree>", StringComparison.Ordinal));
        }
        var clock = Stopwatch.StartNew();
        using var documents = Gf.PreviewPPT.prePowerPointApp.Presentations;
        documents.Open(path, MsoTriState.msoFalse, MsoTriState.msoTrue, MsoTriState.msoFalse).Close();
        A134($"the second deck has {A134Number("shapes", 0)} shapes more; PowerPoint opens it in {clock.ElapsedMilliseconds} ms");
    }

    // The files are opened while a song is live, then the row of the case is sent.
    private static async Task A135OpenAll(FrmMain form)
    {
        await A134Select(form, 0);
        Call(form, "PreviewItemToLive");
        await Until(() => Gf.PowerpointList.Count == A134Number("decks", 0), 30_000);
        await A134Select(form, A134Row());
        if (A134Row() > 3) Call(form, "PreviewItemToLive");
    }

    private static async Task A135Ahead(FrmMain form)
    {
        int decks = A134Number("decks", 0);
        await A134Select(form, 4);
        await Settle(1500);
        for (int n = 1; n <= A134Number("times", 2); n++)
        {
            await A134Select(form, 4);
            Step($"a135 ahead {n}");
            Call(form, "PreviewItemToLive");
            await Settle(4000);
            A135Check(Gf.LiveItem.Type == "P" && Gf.PowerpointList.Count == 1 && A135InPowerPoint().Count == 1, $"a deck is live for 4 s: its own file only is open ({Gf.PowerpointList.Count} of {decks}; {A135Decks()})");
            form.LiveBlack(Gf.Show.Black = true);
            await Settle(2000);
            A135Check(Gf.PowerpointList.Count == 1, $"the same under the black screen: {Gf.PowerpointList.Count}");
            form.LiveBlack(Gf.Show.Black = false);
            await A134Select(form, 0);
            var clock = Stopwatch.StartNew();
            Call(form, "PreviewItemToLive");
            await Until(() => Gf.PowerpointList.Count == decks, 30_000);
            A135Check(Gf.LiveItem.Type != "P" && Gf.PowerpointList.Count == decks, $"a song is sent: {Gf.PowerpointList.Count} of {decks} files are open after {clock.ElapsedMilliseconds} ms");
            A135Once("after the song");
            GoLiveMethod().Invoke(form, [false]);
            await Settle(3000);
        }
    }

    // The copies have no window and nothing of the app holds them: they must be there for the whole service.
    private static async Task A135Stay(FrmMain form)
    {
        int decks = A134Number("decks", 0);
        await A134Select(form, A134Row());
        await Settle(1500);
        Step("a135 stay");
        await A135OpenAll(form);
        await Settle(1000);
        var clock = Stopwatch.StartNew();
        for (int n = 0; ; n++)
        {
            // (what the runtime still holds of PowerPoint is let go)
            for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
            await Settle(500);
            A135Once($"{clock.ElapsedMilliseconds / 1000} s after the files were opened");
            if (clock.ElapsedMilliseconds > A134Number("stay", 0) * 1000L) break;
            await Settle(20_000);
        }
        A134("STAY " + A135Decks());
    }

    // PowerPoint stands still while the open presentations are looked through (as each opening does first): the copies stay open.
    private static async Task A135Look(FrmMain form)
    {
        int decks = A134Number("decks", 0);
        await A134Select(form, A134Row());
        await Settle(1500);
        Step("a135 look");
        await A135OpenAll(form);
        await Settle(1000);
        var check = typeof(OfficeLib.PowerPoint).GetMethod("IsFileOpenInPowerPoint", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        using var powerPoint = Process.GetProcessesByName("POWERPNT").Single();
        for (int n = 1; n <= A134Number("look", 0); n++)
        {
            var stands = Task.Run(() =>
            {
                Thread.Sleep(40 + n * 7);
                _ = NtSuspendProcess(powerPoint.Handle);
                try { Thread.Sleep(2500); }
                finally { _ = NtResumeProcess(powerPoint.Handle); }
            });
            using (var gate = OfficeLib.PowerPointGate.Enter(OfficeLib.PowerPointCallWeight.Heavy, "look", 1000))
                while (gate != null && !OfficeLib.PowerPointCallLimit.CurrentAbandoned) check.Invoke(Gf.LivePP, [@"C:\none.pptx"]);
            await stands;
            await Until(() => { Gf.LivePP.ReadRunSlideNumber(); return !OfficeLib.PowerPointGate.NotResponding; }, 10_000);
            await Settle(500);
            A135Once("looked through while it stood still, " + n);
            if (A135InPowerPoint().Count != decks) A134($"LOOK {n}: {A135Decks()}");
        }
    }

    // A good file that takes longer than the opening ahead may: what the operator sees, step by step. Told, and judged where a rule says it.
    private static async Task A135Slow(FrmMain form)
    {
        int decks = A134Number("decks", 0), pause = A134Number("pause", 0), row = pause > 0 ? 6 : 5;
        string slow = Path.Combine(Gf.Paths.Root, "a134", $"a134 deck {row - 3:00}.pptx");
        bool deckLive = A134Row() > 3;
        if (pause == 0) A135SlowDeck(slow);
        await A134Select(form, row);
        await A134Select(form, 4);
        await A134Select(form, A134Row());
        await Settle(1500);
        Step("a135 slow file");
        long log = File.Exists(AppLogPath) ? new FileInfo(AppLogPath).Length : 0;
        var clock = Stopwatch.StartNew();
        if (pause > 0)
            _ = Task.Run(() =>
            {
                // (this run's own PowerPoint: none ran before it)
                using var powerPoint = Process.GetProcessesByName("POWERPNT").Single();
                while (clock.ElapsedMilliseconds < 12_000 && Gf.PowerpointList.Count < 2) Thread.Sleep(5);
                if (Gf.PowerpointList.Count < 2)
                {
                    A134("no file was opened ahead, so PowerPoint could not stand still in one");
                    return;
                }
                Thread.Sleep(A134Number("hangat", 200));
                long at = clock.ElapsedMilliseconds;
                _ = NtSuspendProcess(powerPoint.Handle);
                try { Thread.Sleep(pause); }
                finally { _ = NtResumeProcess(powerPoint.Handle); }
                A134($"PowerPoint stood still from {at} to {clock.ElapsedMilliseconds} ms");
            });
        Call(form, "PreviewItemToLive");
        long live = clock.ElapsedMilliseconds;
        bool stop = false;
        var beat = A135Waits(form, clock, () => Volatile.Read(ref stop));
        var steps = new List<string>();
        void Lose(bool notResponding, string reason)
        {
            if (notResponding) return;
            using var documents = Gf.LivePP.prePowerPointApp.Presentations;
            for (int i = documents.Count; i > 0; i--)
                if (documents[i].Tags["AXICULTUS_SHOWCOPY"].EndsWith("deck 02.pptx", StringComparison.Ordinal)) documents[i].Close();
            A134("SLOW: the copy of deck 02 is closed: " + A135Decks());
        }
        if (A134Number("lose", 0) == 1) OfficeLib.PowerPointGate.StateChanged += Lose;
        long known = -1, again = -1;
        bool sentDuring = false;
        int skipped = 0, taken = 0;
        while (clock.ElapsedMilliseconds < 15_000)
        {
            await Settle(300);
            bool still = OfficeLib.PowerPointGate.NotResponding;
            if (still && known < 0) known = clock.ElapsedMilliseconds;
            if (!still && known >= 0 && again < 0)
            {
                again = clock.ElapsedMilliseconds;
                A134($"SLOW: PowerPoint answers again, {Gf.PowerpointList.Count} listed; it has {A135Decks()}");
            }
            if (known >= 0 && !sentDuring && A134Number("during", 0) == 1)
            {
                // The deck that is open already, sent while PowerPoint may still stand still.
                sentDuring = true;
                A135SelectNow(form, 4);
                long sentAt = clock.ElapsedMilliseconds;
                Call(form, "PreviewItemToLive");
                long handler = clock.ElapsedMilliseconds - sentAt;
                bool started = await Until(() => Gf.LivePP.ReadRunSlideNumber() == 1, 3000);
                A134($"DURING: a deck sent at {sentAt} ms (handler {handler} ms) is shown {started} after {clock.ElapsedMilliseconds - sentAt} ms; run {Gf.PowerPointRuns.LiveRun}");
                sentAt = clock.ElapsedMilliseconds;
                if (!started) { Call(form, "PreviewItemToLive"); started = await Until(() => Gf.LivePP.ReadRunSlideNumber() == 1, 5000); }
                A135Check(started, $"a deck sent after the window stood still is shown, at the latest when it is sent again: {started}, {clock.ElapsedMilliseconds - sentAt} ms");
            }
            if (!deckLive) continue;
            int before = Gf.LiveItem.CurSlide;
            long at = clock.ElapsedMilliseconds;
            form.MoveToSlide(Gf.OutputItem, before < Gf.LiveItem.TotalSlides ? KeyDirection.NextOne : KeyDirection.FirstOne);
            if (Gf.LiveItem.CurSlide == before) skipped++; else taken++;
            steps.Add($"{at}{(still ? "!" : "")} {before}>{Gf.LiveItem.CurSlide} ({clock.ElapsedMilliseconds - at})");
        }
        Volatile.Write(ref stop, true);
        var waits = await beat;
        string[] told = [.. AppLogSince(log).Split('\n').Where(l => l.Contains("PowerPoint gate", StringComparison.Ordinal) || l.Contains("not opened", StringComparison.Ordinal)).Where(l => !l.Contains("skipped", StringComparison.Ordinal)).Select(l => l.Trim())];
        A134($"SLOW: Go Live {live} ms; not responding from {known} to {again} ms; longest wait {waits.Max(w => w.Wait)} ms; over 200 ms: {string.Join(", ", waits.Where(w => w.Wait > 200).Select(w => w.Wait + " at " + w.At))}; steps taken {taken}, skipped {skipped}: {string.Join(", ", steps)}");
        A134($"SLOW: {Gf.PowerpointList.Count} of {decks} files open, {OfficeLib.PowerPoint.LeftOpenCount} remembered; {A135Decks()}; told: {string.Join(" | ", told)}");
        A135Check(Gf.Show.Running && told.Count(l => l.Contains("is not responding: ", StringComparison.Ordinal)) <= 1 && waits.Max(w => w.Wait) < 5500, "the show runs, one notice at most, the window stood still for one limit at most");
        if (deckLive)
        {
            A135Check(skipped == 0 && taken > 20 && known < 0 && Gf.PowerpointList.Count == 1, $"no slide step of the live deck is lost: {taken} taken, {skipped} lost; not responding at {known}; {Gf.PowerpointList.Count} file(s) open");
            A135Limit("wait", waits.Max(w => w.Wait), "the longest wait of a key with a deck live");
            await A134Select(form, 0);
            Call(form, "PreviewItemToLive");
            await Until(() => Gf.PowerpointList.Count == decks, 30_000);
            A135Check(Gf.PowerpointList.Count == decks, $"the files follow with a song: {Gf.PowerpointList.Count} of {decks}");
        }
        if (told.FirstOrDefault(l => l.Contains("not opened", StringComparison.Ordinal)) is { } line)
        {
            // (which file stood still is a matter of milliseconds)
            int n = int.Parse(line.AsSpan(line.IndexOf("a134 deck ", StringComparison.Ordinal) + 10, 2));
            (row, slow) = (n + 3, slow[..^7] + $"{n:00}.pptx");
        }
        Step("a135 slow file sent");
        await A134Select(form, row);
        clock.Restart();
        Call(form, "PreviewItemToLive");
        long back = clock.ElapsedMilliseconds;
        bool shown = await Until(() => Gf.LiveItem.Title.Contains($"deck {row - 3:00}", StringComparison.Ordinal) && Gf.LivePP.ReadRunSlideNumber() == 1, 30_000);
        A135Check(shown, $"the slow file is shown when its row is sent {shown}: handler {back} ms, shown after {clock.ElapsedMilliseconds} ms");
        if (Gf.PowerpointList.Count < decks)
        {
            await A134Select(form, 0);
            Call(form, "PreviewItemToLive");
            await Until(() => Gf.PowerpointList.Count >= decks, 30_000);
        }
        A135Check(Gf.PowerpointList.Count == decks && A135Unmarked() == 0 && OfficeLib.PowerPoint.LeftOpenCount == 0, $"all files are open, the first copy of the slow one is closed: {Gf.PowerpointList.Count} of {decks}, {A135Unmarked()} without a mark");
        A135Once("after the slow file was sent", slow);
        // A file that was open before PowerPoint stood still.
        int early = row == 5 ? 6 : 5;
        await A134Select(form, early);
        Call(form, "PreviewItemToLive");
        shown = await Until(() => Gf.LiveItem.Title.Contains($"deck {early - 3:00}", StringComparison.Ordinal) && Gf.LivePP.ReadRunSlideNumber() == 1, 10_000);
        A135Check(shown, $"a file that was open before is shown when its row is sent {shown}: '{Gf.LiveItem.Title}'");
        OfficeLib.PowerPointGate.StateChanged -= Lose;
        GoLiveMethod().Invoke(form, [false]);
        await Settle(3000);
        A135Check(A135InPowerPoint().Count == 0, "after the stop PowerPoint has nothing open: " + A135Decks());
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
