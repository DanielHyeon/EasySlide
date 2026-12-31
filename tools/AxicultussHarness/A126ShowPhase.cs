// The a126 case of the a134 phase (A134_CASE=decks=1,sound=1): a sound file started by hand and the show. First what the show's own media
// do when a sound row is double clicked meanwhile (nothing of the show changes: the sound goes to Windows' player, as in Axicultus, which is
// really started here: each case looks for the program that has the pressed file open, and ends it when it was not there before the case);
// then whether the sound plays on when the show starts,
// another row is sent, the screen goes black or clear and the show ends: whatever started it, it stops only for a row with a medium of
// its own (a126, a141).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;

namespace Harness;

internal static partial class Program
{
    // The rows after the decks: two sounds of five minutes, a song whose own medium is the first, and one whose sound is missing; a camera.
    private static void A126ShowRows(List<ServiceListEntry> rows, string folder)
    {
        string[] sounds = [Path.Combine(folder, "a126 one.wav"), Path.Combine(folder, "a126 two.wav")];
        foreach (string sound in sounds)
        {
            var tone = new NAudio.Wave.SampleProviders.SignalGenerator(8000, 1) { Gain = 0.01, Frequency = sound == sounds[0] ? 330 : 440 };
            NAudio.Wave.WaveFileWriter.CreateWaveFile16(sound, NAudio.Wave.WaveExtensionMethods.Take(tone, TimeSpan.FromMinutes(5)));
            rows.Add(new ServiceListEntry("M1", sound, "", "52=30>54=4>"));
        }
        rows.Add(new ServiceListEntry("D10245", "우리교회말씀", "복음성가", $"50=2>51={sounds[0]}>52=30>54=4>"));
        rows.Add(new ServiceListEntry("D10245", "우리교회말씀", "복음성가", $"50=2>51={Path.Combine(folder, "a126 gone.wav")}>52=30>54=4>"));
        rows.Add(new ServiceListEntry("M<<Capture>>1", "a141 camera", "", "54=0>"));
    }

    // The players of other programs that have this file open, as Windows' Restart Manager tells it.
    private static Process[] HoldersOf(string file)
    {
        if (RmStartSession(out uint session, 0, new string('\0', 33).ToCharArray()) != 0) return [];
        try
        {
            if (RmRegisterResources(session, 1, [file], 0, 0, 0, 0) != 0) return [];
            var found = new RmProcess[16];
            uint count = (uint)found.Length;
            if (RmGetList(session, out _, ref count, found, out _) != 0) return [];
            return [.. found.Take((int)count).Where(p => p.Id != Environment.ProcessId).Select(p => { try { return Process.GetProcessById(p.Id); } catch (ArgumentException) { return null; } }).OfType<Process>().Where(p => p.ProcessName.Contains("player", StringComparison.OrdinalIgnoreCase))];
        }
        finally { _ = RmEndSession(session); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct RmProcess
    {
        internal int Id;
        internal System.Runtime.InteropServices.ComTypes.FILETIME Started;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] internal string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] internal string Service;
        internal int Kind;
        internal uint Status, Session;
        [MarshalAs(UnmanagedType.Bool)] internal bool Restartable;
    }

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int WindowStyle(nint window, int index);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] private static extern int RmStartSession(out uint session, int flags, char[] key);
    [DllImport("rstrtmgr.dll")] private static extern int RmEndSession(uint session);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] private static extern int RmRegisterResources(uint session, uint files, string[] names, uint programs, nint program, uint services, nint service);
    [DllImport("rstrtmgr.dll")] private static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] RmProcess[] found, out uint reasons);

    // Camera rows ("camera 1") and the live camera on a camera that has a picture, not OBS' virtual one; for this run only.
    private static string UseCameraWithAPicture()
    {
        if (CaptureDevices.List().Where(device => !device.Name.Contains("OBS", StringComparison.OrdinalIgnoreCase)).Take(1).ToArray() is not [var camera]) return "none but OBS'";
        Gf.MediaOutput.CaptureSlotPaths[0] = camera.Path;
        (Gf.MediaOutput.CamDevicePath, Gf.MediaOutput.CamDeviceName) = (camera.Path, camera.Name);
        return camera.Name;
    }

    private static async Task A126Show(FrmMain form)
    {
        var list = Field<ListView>(form, "WorshipListItems")!;
        int one = list.Items.Count - 5, two = one + 1, song = one + 2, gone = one + 3, camera = one + 4;
        using var meter = new MediaStartMeter();
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        FrmLaunchMediaPlayer? Hand() => Field<FrmLaunchMediaPlayer>(form, "_mediaPlayerWindow");
        FrmLaunchMediaPlayer? Own() => Field<FrmLaunchShow>(form, "LiveShow") is { } show ? (FrmLaunchMediaPlayer?)typeof(FrmLaunchShow).GetField("liveMediaWindow", Hidden)!.GetValue(show) : null;
        static int At(FrmLaunchMediaPlayer player)
        {
            string duration = "", position = "";
            int length = 0, at = -1;
            player.Remote_GetMediaTimings(ref duration, ref position, ref length, ref at);
            return at;
        }
        bool HandPlays() => Hand() is { IsDisposed: false, InUse: true } player && player.Remote_ItemPlayingStatus();
        async Task Select(int row)
        {
            list.SelectedItems.Clear();
            list.Items[row].Selected = list.Items[row].Focused = true;
            Call(form, "WorshipListIndexChanged");
            await Settle(500);
        }
        async Task Send(int row) { await Select(row); Call(form, "PreviewItemToLive"); await Until(() => Gf.Show.Running, 30_000); await Settle(row == 4 ? 4000 : 1200); }

        Step("a126 the show's own media and a double click");
        await Send(0);
        foreach (var (what, live, pressed) in new[] { ("a live video plays", 3, one), ("a live video was stopped", 3, one), ("a live sound row plays", one, two), ("a live sound row plays, itself", one, one), ("a live song's own sound plays", song, two) })
        {
            await Send(live);
            if (what.EndsWith("stopped")) { Field<FrmLaunchShow>(form, "LiveShow")!.StopLiveVideo(); await Settle(300); }
            string State() => Own() is { IsDisposed: false } own ? $"playing {own.Remote_ItemPlayingStatus()}, visible {own.Visible}" : "no player";
            string item = $"{Gf.LiveItem.Type}{Gf.LiveItem.ItemID} {Gf.LiveItem.CurSlide} {Gf.Show.MediaLocation}", before = State();
            int from = Own() is { IsDisposed: false } at ? At(at) : -1;
            await Select(pressed);
            string sound = list.Items[pressed].SubItems[1].Text[1..];
            var others = Process.GetProcesses().Select(p => p.Id).ToHashSet();
            bool free = HoldersOf(sound).Length == 0; // (a player of the case before would prove nothing)
            Call(form, "WorshipListItems_DoubleClick", form, EventArgs.Empty);
            Process[] players = [];
            await Until(() => (players = HoldersOf(sound)).Length > 0, 10_000);
            await Settle(1800);
            string after = State();
            int to = Own() is { IsDisposed: false } still ? At(still) : -1;
            bool stopped = what.EndsWith("stopped");
            bool pass = after == before && (stopped || (before.StartsWith("playing True") && to > from)) && item == $"{Gf.LiveItem.Type}{Gf.LiveItem.ItemID} {Gf.LiveItem.CurSlide} {Gf.Show.MediaLocation}" && !HandPlays()
                && free && players.Length > 0;
            string named = string.Join(", ", players.Select(p => $"{p.ProcessName}#{p.Id}"));
            // Ended only when it has this phase's own file open now and began after the case did: never a player of the user's.
            var ours = HoldersOf(sound).Where(p => !others.Contains(p.Id)).ToArray();
            foreach (var player in ours) { player.Kill(); player.WaitForExit(5000); }
            bool ended = await Until(() => HoldersOf(sound).Length == 0, 5000);
            pass &= ended;
            if (!pass) _failed++;
            Log("A126", $"{(pass ? "PASS" : "FAIL")} {what}: the show's player before [{before}, {from} s], after [{after}, {to} s]; the sound row plays in the app's other player {HandPlays()}, in Windows' player [{named}] (its file free before {free}, that player ended {ended})");
            form.StopMediaPlayer();
        }
        Log("A126", $"NOTE the camera of this run: {UseCameraWithAPicture()}");
        // A camera that plays or is paused stays seen over a deck and the item after it; its switch gives the deck back at once, as it is
        // without a camera (a141, as Axicultus: OutputWindow.UpdateClipShown).
        Step("a126 a camera and a deck");
        var show = Field<FrmLaunchShow>(form, "LiveShow")!;
        static bool Above(nint upper, nint lower) { for (var at = GetWindow(upper, 2); at != 0; at = GetWindow(at, 2)) if (at == lower) return true; return false; }
        nint Slides() => Gf.LivePP.CurrentSlideShowWindow;
        object Front() => typeof(FrmMain).GetMethod("KeyboardFrontNow", Hidden)!.Invoke(form, null)!;
        async Task Next() { form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne); await Settle(2500); }
        bool Lit() => Field<ToolStripMenuItem>(form, "_liveCameraMenu")!.Checked;
        void Judge(bool pass, string line)
        {
            if (!pass) _failed++;
            Log("A126", $"{(pass ? "PASS" : "FAIL")} {line}");
        }
        await Send(0);
        using var songAlone = ScreenShot(Gf.OutputScreen.Bounds, "a126-song-alone")!;
        await Send(4);
        await Next();
        await Settle(1500);
        using var deckAlone = ScreenShot(Gf.OutputScreen.Bounds, "a126-deck-alone")!;
        var (frontAlone, slideAlone) = (Front(), Gf.LiveItem.CurSlide);
        // The taskbar comes up over the output when no window fills its monitor any more; the show's area may be a part of it (a141).
        string WindowAt(double x, double y) => Native.ClassOf(GetAncestor(WindowFromPoint(new System.Drawing.Point((int)(Gf.OutputScreen.Bounds.Left + x * Gf.OutputScreen.Bounds.Width), (int)(Gf.OutputScreen.Bounds.Top + y * Gf.OutputScreen.Bounds.Height))), 2));
        bool Taskbar() => WindowAt(0.04, 0.994).StartsWith("Shell_");
        void Edge(string when, bool alsoTrue = true) => Judge(!Taskbar() && alsoTrue, $"{when}: the lower edge of the output is the show's, not the taskbar's (taskbar {Taskbar()}, the picture as it should be {alsoTrue})");
        bool AllBlack() { using var seen = ScreenShot(Gf.OutputScreen.Bounds, "a126-black")!; return NotBlack(seen, new(0, 0, seen.Width, seen.Height)) == 0; }
        string OnTop()
        {
            List<string> found = [];
            for (var at = GetWindow(form.Handle, 0); at != 0; at = GetWindow(at, 2))
                if (Native.IsWindowVisible(at) && (WindowStyle(at, -20) & 8) != 0 && GetWindowThreadProcessId(at, out uint process) != 0 && (process == Environment.ProcessId || Native.ClassOf(at) == "screenClass"))
                    found.Add(at == show.Handle ? "the show window" : Native.ClassOf(at));
            return string.Join(", ", found);
        }
        Edge("a deck, no camera yet");
        await Send(0);
        Edge("a deck, then a song, no camera yet");
        foreach (string whose in new[] { "a row's camera", "a row's camera, paused", "the switch's camera" })
        {
            bool byRow = whose.StartsWith("a row");
            async Task On()
            {
                await Send(byRow ? camera : 0);
                if (byRow) Call(form, "PausePlayMedia"); else form.ToggleLiveCamera();
                await Settle(3000);
                if (whose.EndsWith("paused")) { Call(form, "PausePlayMedia"); await Settle(500); }
            }
            string Camera() => Own() is { IsDisposed: false } own ? $"lit {Lit()}, visible {own.Visible}, {own.ClipState}, under the show window {Above(show.Handle, own.Handle)}" : $"lit {Lit()}, no player";
            string wanted = $"lit True, visible True, {(whose.EndsWith("paused") ? "Paused" : "Running")}, under the show window True";
            string shot = "a126-" + whose.Replace(",", "").Replace("'", "").Replace(' ', '-');
            await On();
            string at = Camera();
            using var cameraAlone = ScreenShot(Gf.OutputScreen.Bounds, shot + "-alone")!;
            // (a camera without a picture is a black window: that it covers the slides is seen, what it shows is not)
            bool picture = !OneColour(cameraAlone);
            bool Nearer(System.Drawing.Bitmap seen, System.Drawing.Bitmap than) => !picture || MeanDifference(seen, cameraAlone) < MeanDifference(seen, than);
            if (!picture) Log("A126", $"NOTE NOT CHECKED: {whose}, its picture over the deck, switched on again and over the next song: the camera gives one colour; only its window, state and place are");
            await Send(4);
            await Settle(1500);
            bool over = !byRow || Above(Own()!.Handle, Slides()); // (under the switch's camera the deck waits: it runs when the camera goes)
            using (var seen = ScreenShot(Gf.OutputScreen.Bounds, shot + "-over-deck")!)
                Judge(at == wanted && Camera() == wanted && over && MeanDifference(seen, deckAlone) > 5 && Nearer(seen, deckAlone), $"{whose}, a deck sent (judged with a picture {picture}): [{Camera()}], over the slides {over}, apart from the deck {MeanDifference(seen, deckAlone):0.0}, from the camera before {MeanDifference(seen, cameraAlone):0.0}");
            Edge($"{whose}, a deck sent");
            int first = Gf.LiveItem.CurSlide;
            await Next();
            over = !byRow || Above(Own()!.Handle, Slides());
            Judge(Camera() == wanted && over && Gf.LiveItem.CurSlide == first + 1 && Gf.LiveItem.CurSlide == slideAlone, $"{whose}, the next slide under it: slide {first} to {Gf.LiveItem.CurSlide}, [{Camera()}], over the slides {over}, the keyboard at {Front()} (without a camera {frontAlone})");
            form.ToggleLiveCamera();
            await Settle(byRow ? 400 : 2500); // (the switch's: the slide show is run again)
            using (var deck = ScreenShot(Gf.OutputScreen.Bounds, shot + "-switched-off")!)
                Judge(!Lit() && Own() is not { Visible: true } && MeanDifference(deck, deckAlone) < 1 && Equals(Front(), frontAlone), $"{whose}, its switch pressed over the deck: the slides are seen (apart from the deck without a camera {MeanDifference(deck, deckAlone):0.00}), the keyboard at {Front()} as without a camera {frontAlone}");
            form.ToggleLiveCamera();
            await Settle(3000);
            using (var again = ScreenShot(Gf.OutputScreen.Bounds, shot + "-switched-on-again")!)
                Judge(Camera() == "lit True, visible True, Running, under the show window True" && Gf.ShowLiveCam && MeanDifference(again, deckAlone) > 5 && Nearer(again, deckAlone), $"{whose}, the switch again over the deck (judged with a picture {picture}): [{Camera()}], switch {Gf.ShowLiveCam}, the camera's window covers it (apart from the deck {MeanDifference(again, deckAlone):0.0}, from the camera before {MeanDifference(again, cameraAlone):0.0})");
            Edge($"{whose}, off and on again over the deck");
            Call(form, "Menu_BlackScreen_Click", form, EventArgs.Empty);
            await Settle(1500);
            Edge($"{whose}, Black over the camera and the deck", AllBlack());
            Call(form, "Menu_BlackScreen_Click", form, EventArgs.Empty);
            await Settle(1500);
            var alert = Gf.MessageAlert;
            var kept = (Gf.Alert.MessageDetails, alert.Transparent, alert.Flash, alert.Scroll, alert.BackColour, alert.Duration);
            var pink = System.Drawing.Color.FromArgb(255, 0, 200);
            int Pink() { using var seen = ScreenShot(Gf.OutputScreen.Bounds, shot + "-alert")!; int n = 0; for (int y = 0; y < seen.Height; y += 4) for (int x = 0; x < seen.Width; x += 4) if (seen.GetPixel(x, y).ToArgb() == pink.ToArgb()) n++; return n; }
            int without = Pink();
            (Gf.Alert.MessageDetails, alert.Transparent, alert.Flash, alert.Scroll, alert.BackColour, alert.Duration) = ("a141 alert", false, false, false, pink, 5);
            show.Remote_MessageAlertRequested();
            await Settle(2000);
            int with = Pink();
            Judge(without == 0 && with > 500 && Camera() == "lit True, visible True, Running, under the show window True", $"{whose}, an alert over the camera: {without} points of its colour before, {with} with it, [{Camera()}]");
            (Gf.Alert.MessageDetails, alert.Transparent, alert.Flash, alert.Scroll, alert.BackColour, alert.Duration) = kept;
            await Settle(5000);
            for (int again = 1; again <= 5; again++)
            {
                form.ToggleLiveCamera();
                await Settle(2500);
                bool off = !Lit();
                form.ToggleLiveCamera();
                await Settle(3000);
                Judge(off && Camera() == "lit True, visible True, Running, under the show window True" && Gf.ShowLiveCam, $"{whose}, switch off and on over the deck, {again} of 5: [{Camera()}], switch {Gf.ShowLiveCam}, in front at the middle {WindowAt(0.5, 0.5)}, the keyboard's window {Native.ClassOf(GetForegroundWindow())}");
            }
            form.ToggleLiveCamera();
            await On();
            await Send(4);
            await Send(0);
            Edge($"{whose}, a deck, then a song");
            string next = Camera();
            using (var seen = ScreenShot(Gf.OutputScreen.Bounds, shot + "-next-song")!)
                Judge(next == wanted && MeanDifference(seen, songAlone) > 5 && MeanDifference(seen, deckAlone) > 5 && Nearer(seen, songAlone), $"{whose}, a deck, then a song (judged with a picture {picture}): [{next}], apart from the song {MeanDifference(seen, songAlone):0.0}, from the deck {MeanDifference(seen, deckAlone):0.0}, from the camera before {MeanDifference(seen, cameraAlone):0.0}");
            form.ToggleLiveCamera();
            await Settle(1500);
            using (var seen = ScreenShot(Gf.OutputScreen.Bounds, shot + "-song-after")!)
                Edge($"{whose}, switched off over the song (apart from the song without a camera {MeanDifference(seen, songAlone):0.00})", !Lit() && MeanDifference(seen, songAlone) < 1);
            Judge(OnTop() == "the show window", $"{whose}, gone: the topmost windows of the app and of PowerPoint: {OnTop()}");
            await Send(0);
            Edge($"{whose}, then the song sent again");
            Call(form, "Menu_BlackScreen_Click", form, EventArgs.Empty);
            await Settle(1500);
            Edge($"{whose}, then Black", AllBlack());
            Call(form, "Menu_BlackScreen_Click", form, EventArgs.Empty);
            await Settle(1500);
            Edge($"{whose}, then Black off");
            await Send(4);
            Edge($"{whose}, then a deck sent");
            await Send(0);
            Edge($"{whose}, then a song sent");
        }
        await Send(camera);
        Call(form, "PausePlayMedia");
        await Settle(3000);
        await Send(4);
        GoLiveMethod().Invoke(form, [false]);
        await Settle(3000);
        Judge(!Gf.Show.Running && Lit() && form.CameraWindow == null && !CaptureDevices.Ownership.HasLocalCapture, $"a row's camera over a deck, the show ends: running {Gf.Show.Running}, lit {Lit()}, held {CaptureDevices.Ownership.HasLocalCapture}");
        Judge(OnTop() == "", $"the show ended: no window of the app or of PowerPoint is topmost ({OnTop()}); the taskbar is there, as after a show without a camera: {Taskbar()}");
        form.ToggleLiveCamera();
        // A reload that is no send runs the deck's slide show again and raises it: the operator's video stays over it (a141).
        Step("a126 the operator's video over a deck");
        await Send(4);
        await Select(3);
        Call(form, "CMenuWorship_PlayOnOutput_Click", form, EventArgs.Empty);
        await Settle(1500);
        show = Field<FrmLaunchShow>(form, "LiveShow")!;
        bool Over(nint window) { for (var at = GetWindow(Hand()!.Handle, 2); at != 0; at = GetWindow(at, 2)) if (at == window) return true; return false; }
        string Video() => $"plays {HandPlays()}, visible {Hand()!.Visible}, over the show {Over(show.Handle)}, over the slides {Over(Gf.LivePP.CurrentSlideShowWindow)}";
        const string Wanted = "plays True, visible True, over the show True, over the slides True";
        async Task See(string what)
        {
            await Settle(3000);
            using (ScreenShot(Gf.OutputScreen.Bounds, "a126-video-over-deck-" + what.Replace(' ', '-'))) { }
            bool pass = Video() == Wanted;
            if (!pass) _failed++;
            Log("A126", $"{(pass ? "PASS" : "FAIL")} a video over a deck, {what}: {Video()}");
        }
        await See("played");
        show.Remote_SongReloaded();
        await See("the deck loaded again");
        form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
        await See("next slide");
        form.StopMediaPlayer();
        GoLiveMethod().Invoke(form, [false]);
        await Settle(2500);

        Step("a126 the menu on a song with its own sound");
        await Select(song);
        Call(form, "CMenuWorship_Play_Click", form, EventArgs.Empty);
        await Settle(700);
        bool own = HandPlays() && Path.GetFileName(Hand()!.UnseenFile) == "a126 one.wav";
        if (!own) _failed++;
        Log("A126", $"{(own ? "PASS" : "FAIL")} Play Media on the song row: {Hand()?.UnseenFile ?? "nothing"} plays {HandPlays()}");
        form.StopMediaPlayer();

        foreach (string start in new[] { "WorshipListItems_DoubleClick", "CMenuWorship_Play_Click", "CMenuWorship_PlayOnOutput_Click" })
        {
            Step("a126 a sound started by hand, " + start);
            async Task Look(string what, bool expected, Func<Task> act)
            {
                await Select(one);
                Call(form, start, form, EventArgs.Empty);
                await Settle(700);
                bool began = HandPlays();
                int from = began ? At(Hand()!) : -1;
                await act();
                await Settle(500);
                bool plays = HandPlays();
                int to = plays ? At(Hand()!) : -1;
                meter.Start();
                if (plays) await Until(() => meter.Sound >= 0, 1000);
                bool pass = began && plays == expected && (!plays || (meter.Sound >= 0 && to >= from));
                if (!pass) _failed++;
                Log("A126", $"{(pass ? "PASS" : "FAIL")} {start}, then {what}: {(plays ? "PLAYS ON" : "stops")} (began {began} at {from} s, now {to} s, heard {meter.Sound}, show {Gf.Show.Running}, live '{Gf.LiveItem.Title}', its own {Gf.Show.MediaLocation})");
            }
            await Look("the show started (song)", true, () => Send(0));
            await Look("next slide", true, () => { form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne); return Settle(500); });
            await Look("Bible sent", true, () => Send(1));
            await Look("text sent", true, () => Send(2));
            await Look("song sent", true, () => Send(0));
            await Look("song whose sound is missing sent", true, () => Send(gone));
            await Look("deck sent", true, () => Send(4));
            await Look("video row sent", false, () => Send(3));
            await Send(0); // (a sound pressed while the show's own medium plays goes to Windows' player)
            await Look("sound row sent", false, () => Send(two));
            await Send(0);
            await Look("song with its own sound sent", false, () => Send(song));
            await Send(0);
            foreach (string screen in new[] { "Menu_BlackScreen_Click", "Menu_ClearScreen_Click" })
            {
                await Look(screen, true, () => { Call(form, screen, form, EventArgs.Empty); return Settle(500); });
                Call(form, screen, form, EventArgs.Empty);
                await Settle(300);
            }
            await Look("the show ended", true, async () => { GoLiveMethod().Invoke(form, [false]); await Settle(2500); });
            form.StopMediaPlayer();
        }
    }
}
