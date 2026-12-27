// The a137 case that reads the audience's screen (A134_CASE=decks=6,change=1,bad=1,listkeys=2): a row is live, another list is
// chosen, and what the output monitor shows is judged, not the slide numbers. The proof deck of a135 (red, video, black with a green
// box, magenta); this run's lists have a background of one colour each: the first blue, the other one yellow. [A137] lines. No OS input.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Harness;

internal static partial class Program
{
    // The list's own background (the first ones of the file: the rows have theirs below them).
    private static void A137Paint(string list, string argb)
    {
        string text = File.ReadAllText(list);
        foreach (var (key, value) in new[] { ("backgroundStartColorArgb", argb), ("backgroundEndColorArgb", argb), ("backgroundImagePath", "") })
            text = new Regex($"(\"{key}\": )\"[^\"]*\"").Replace(text, $"$1\"{value}\"", 1);
        File.WriteAllText(list, text);
    }

    // The colour most of the audience's screen has.
    private static string A137Screen()
    {
        var area = Gf.OutputScreen.Bounds;
        using var shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppRgb);
        return A134Read(shot, area).GroupBy(A135Colour).MaxBy(g => g.Count())!.Key;
    }

    // whole: no other colour may come in between either.
    private static async Task<string> A137See(string what, string wanted, Action step, bool whole = false)
    {
        // (a transition or an animation keeps PowerPoint busy, and a key pressed then is not taken: with or without a list change)
        if (Gf.PowerPointRuns.LiveRun == Gf.LivePowerPointRun.Started && !Gf.LivePowerPointEnded) await Until(() => Gf.LivePP.ReadRunSlideNumber() > 0, 6000);
        var seen = await A135See(2500, [], step);
        string now = A137Screen();
        A137Check(wanted.Split('|').Contains(now) && (!whole || seen.All(s => s.Left == wanted && s.Right == wanted)), $"SEEN {what}: {wanted} wanted, {now} is seen; {A135Told(seen)}; {A137Now()}");
        return now;
    }

    private static async Task A137ListSeen(FrmMain form)
    {
        string folder = Path.Combine(Gf.Paths.Root, "a134");
        A135MakeDeck(Path.Combine(folder, "a134 deck 01.pptx"), Path.Combine(folder, "a135 clip.mp4"));
        var sessions = Field<ComboBox>(form, "SessionList")!;
        void Change() => sessions.SelectedItem = Gf.OpenLists.WorshipList == A134List ? A134List + "b" : A134List;
        void Key(KeyDirection key) => form.MoveToSlide(Gf.OutputItem, key);
        void Slide(int slide) { Gf.OutputItem.CurSlide = slide; Key(KeyDirection.Refresh); }
        void Send() => Call(form, "PreviewItemToLive");
        // Whether the list change asks for the slide the show is on (the main form, the show window): every such request sets the
        // wrapper's last error anew, so a mark put there before the change is still there when none was made.
        var mark = new InvalidOperationException("no request");
        void Mark() { foreach (var p in new[] { Field<PowerPoint>(form, "MainPPT")!, Gf.LivePP }) typeof(PowerPoint).GetProperty("LastNavigationError")!.SetValue(p, mark); }
        string Asked() => string.Join(", ", new[] { Field<PowerPoint>(form, "MainPPT")!, Gf.LivePP }.Select(p => p.LastNavigationError == mark ? "not asked" : p.LastNavigationError == null ? "asked" : "refused"));
        // Nothing live, the first list open, the row chosen.
        async Task Row(int row)
        {
            if (Gf.Show.Running) { GoLiveMethod().Invoke(form, [false]); await Settle(4000); }
            if (Gf.OpenLists.WorshipList != A134List) { Change(); await Settle(1500); }
            await A134Select(form, row);
        }

        Step("a137 seen: a deck, another list");
        await Row(4);
        await A137See("the deck is sent", "red", Send);
        await A137See("Clear (hides the text: a deck has none)", "red", () => Call(form, "LiveClear", true));
        await A137See("Clear off", "red", () => Call(form, "LiveClear", false));
        await A137See("another list is chosen", "red", Change, whole: true);
        await A137See("last", "magenta", () => Key(KeyDirection.LastOne));
        await A137See("previous", "dark|green", () => Key(KeyDirection.PrevOne)); // (slide 3, before or after its box)
        await A137See("slide 3 chosen", "dark", () => Slide(3));
        await A137See("next (the box)", "green", () => Key(KeyDirection.NextOne));
        await A137See("next", "magenta", () => Key(KeyDirection.NextOne));
        await A137See("first", "red", () => Key(KeyDirection.FirstOne));
        await A137See("slide 4 chosen", "magenta", () => Slide(4));
        await A137See("Black", "dark", () => form.LiveBlack(true));
        await A137See("another list under Black", "dark", Change, whole: true);
        await A137See("Black off", "magenta", () => form.LiveBlack(false));
        await A137See("Clear", "magenta", () => Call(form, "LiveClear", true));
        await A137See("another list under Clear", "magenta", Change, whole: true);
        await A137See("Clear off after it", "magenta", () => Call(form, "LiveClear", false));
        // The gallery's and the panel's way to a new default background.
        await A137See("a new default background", "magenta", () => { Mark(); Field<FrmLaunchShow>(form, "LiveShow")!.Remote_BackgroundChanged(); }, whole: true);
        A137Check(!Asked().EndsWith("not asked"), $"a request made after a list change is sent ({Asked()})");
        await A134Select(form, 6);
        await A135See(2500, [], Send);
        A137Check(Gf.LiveItem.Title == Gf.PreviewItem.Title && A137Screen() is not ("blue" or "yellow" or "magenta"), $"SEEN a deck of the open list is sent: '{Gf.LiveItem.Title}', {A137Screen()} is seen; {A137Now()}");

        string asked = "";
        foreach (int n in new[] { 1, 2, 3, 4 })
        {
            Step($"a137 seen: video {n}");
            await Row(4);
            Send();
            await Settle(2000);
            Key(KeyDirection.NextOne);
            await Settle(3000);
            var positions = new List<(long At, int Position)>();
            var seen = await A135See(5000, [], () =>
            {
                form.PlayPowerPointAnimation(2);
                if (n < 3) A135Positions(positions); // (the reading itself keeps PowerPoint at work)
                _ = Task.Delay(1500).ContinueWith(_ => form.BeginInvoke(() => { Mark(); Change(); asked = Asked(); }));
            });
            int changes = seen.Zip(seen.Skip(1)).Count(p => p.First.At is > 2300 and < 4500 && p.First.Left != p.Second.Left);
            A137Check(asked == "not asked, not asked" && changes >= 4 && (n > 2 || positions.Count > 4 && positions[^1].Position - positions[0].Position > 2500),
                $"SEEN a video plays on through the list change at 1500 ms ({asked}): {changes} colour changes from 2300 to 4500 ms; its positions {string.Join(", ", positions.Select(p => p.At + ":" + p.Position))}; {A135Told(seen)}");
        }

        // The 2 s transition to slide 4, made by PowerPoint itself (the app's own step ends it on this branch: a136). Told how long it
        // was seen: alone, with the list change (which leaves it whole: the left quarter comes some 500 ms after the right one), and
        // with a request for the slide it is on, which ends it.
        foreach (var (with, at) in new[] { ("nothing", 0), ("request", 300), ("list", 300), ("list", 300), ("list", 300), ("list", 300), ("list", 300), ("request", 900) })
        {
            Step($"a137 seen: transition with {with} at {at}");
            await Row(4);
            Send();
            await Settle(2000);
            Slide(3);
            await Settle(1000);
            using var windows = Gf.PreviewPPT.prePowerPointApp.SlideShowWindows;
            NetOffice.PowerPointApi.SlideShowWindow? window = null;
            for (int i = 1; i <= windows.Count; i++) if (windows[i].Presentation.Slides.Count == 4) window = windows[i];
            window!.View.Next();
            await Settle(3000);
            var ran = new List<long>();
            asked = "";
            var seen = await A135See(4000, [], () =>
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                window.View.Next();
                (Gf.OutputItem.CurSlide, Gf.LiveItem.CurSlide) = (4, 4);
                if (with != "nothing")
                    _ = Task.Delay(at).ContinueWith(_ => form.BeginInvoke(() =>
                    {
                        ran.Add(clock.ElapsedMilliseconds);
                        if (with == "list") { Mark(); Change(); }
                        else window.View.GotoSlide(4, NetOffice.OfficeApi.Enums.MsoTriState.msoFalse);
                        ran.Add(clock.ElapsedMilliseconds);
                        if (with == "list") asked = Asked();
                    }));
            });
            var left = seen.FirstOrDefault(s => s.Left == "magenta");
            var right = seen.FirstOrDefault(s => s.Right == "magenta");
            A137Check(A137Screen() == "magenta" && (with != "list" || asked == "not asked, not asked" && left.At - right.At > 350), $"SEEN a transition with {with} (ran {string.Join(" to ", ran)} ms; {asked}) ends on its slide; the right quarter comes at {right.At} ms, the left one at {left.At} ms ({left.At - right.At} ms between them); {A135Told(seen)}");
        }

        Step("a137 seen: the show has ended");
        await Row(4);
        Send();
        await Settle(2500);
        using (var windows = Gf.PreviewPPT.prePowerPointApp.SlideShowWindows)
            for (int i = windows.Count; i >= 1; i--) if (windows[i].Presentation.Slides.Count == 4) windows[i].View.Exit();
        await Settle(1500);
        Log("A137", $"NOTE the deck's show is ended in PowerPoint: {A137Screen()} is seen");
        await A137See("another list with the ended show", "yellow", Change);
        await A137See("and back", "blue", Change);

        Step("a137 seen: a deck that cannot be opened");
        await Row(5);
        Send();
        await Until(() => Gf.PowerPointRuns.LiveRun == Gf.LivePowerPointRun.NotStarted, 20_000);
        await A137See("the bad deck, another list", "yellow", Change);
        await A137See("and back", "blue", Change);

        foreach (var (row, what) in new[] { (1, "a Bible row"), (0, "a song") })
        {
            Step("a137 seen: " + what);
            await Row(row);
            await A137See(what + " is sent", "blue", Send);
            await A137See($"{what}, another list", "yellow", Change);
            if (Gf.OutputItem.TotalSlides > 1) await A137See("next", "yellow", () => Key(KeyDirection.NextOne));
        }

        Step("a137 seen: the camera");
        Gf.MediaOutput.CamDevicePath = MissingCameraPath; // (no camera is opened: the output is black)
        await Row(6);
        Send();
        await Settle(2000);
        await A137See("the camera is on", "dark", () => form.SetLiveCamera(true));
        await A134Select(form, 4);
        await A137See("the deck is sent under the camera", "dark", Send);
        await A137See("another list under the camera", "dark", Change);
        await A137See("the camera is off: the deck that was sent", "red", () => form.SetLiveCamera(false));
        A137Check(Gf.LiveItem.Path == Gf.OutputItem.Path && Gf.LiveItem.TotalSlides == 4, $"the show and the operator's output are one item: {A137State(Gf.LiveItem)}; {A137State(Gf.OutputItem)}");
        await A137See("last", "magenta", () => Key(KeyDirection.LastOne));
        await Row(1);
        Send();
        await Settle(1500);
        string sent = Gf.LiveItem.Title, text = Gf.LiveItem.CompleteLyrics;
        form.SetLiveCamera(true);
        await Settle(1500);
        // The other list has the same row there: another row number is as another list's.
        (Gf.OutputItem.CurItemNo, Gf.LiveItem.CurItemNo) = (1, 1);
        await A137See("the camera off with a Bible row whose number is another row's", "blue", () => form.SetLiveCamera(false));
        A137Check(Gf.LiveItem.Type == "B" && Gf.LiveItem.Title == sent && Gf.LiveItem.CompleteLyrics == text, $"the Bible row is live again: [{Gf.LiveItem.Type}] '{sent}' -> '{Gf.LiveItem.Title}'");
        await Row(4);
        Send();
        await Settle(1500);
        form.SetLiveCamera(true);
        await Settle(1500);
        await A137See("the camera off, the same list", "red", () => form.SetLiveCamera(false));

        Step("a137 seen: the N key's method");
        var show = Field<FrmLaunchShow>(form, "LiveShow")!;
        await A137See("chords on", "red", () => Call(show, "ToggleShowNotations"), whole: true);
        A137Check(Gf.LiveItem.TotalSlides == 4, $"the live deck keeps its slides: {Gf.LiveItem.TotalSlides} of 4");
        Call(show, "ToggleShowNotations");

        Step("a137 seen: go on to the next item");
        await Row(4);
        Send();
        await Settle(2000);
        Gf.Flow.AdvanceNextItem = true;
        Change();
        await Settle(1500);
        Slide(4);
        await Settle(2500);
        await A135On(4);
        Key(KeyDirection.NextOne);
        await Settle(2500);
        Log("A137", $"NOTE 'go on to the next item' past the last slide of row 5, another list open: live is row {Gf.LiveItem.CurItemNo} [{Gf.LiveItem.Type}] '{Gf.LiveItem.Title}', output row {Gf.OutputItem.CurItemNo} '{Gf.OutputItem.Title}'");
        Gf.Flow.AdvanceNextItem = false;
        GoLiveMethod().Invoke(form, [false]);
        await Settle(3000);
        A137Check(!Gf.Show.Running && Gf.PowerpointList.Count == 0, $"after the stop {Gf.PowerpointList.Count} copies listed");
    }
}
