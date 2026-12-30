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

    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] private static extern int RmStartSession(out uint session, int flags, char[] key);
    [DllImport("rstrtmgr.dll")] private static extern int RmEndSession(uint session);
    [DllImport("rstrtmgr.dll", CharSet = CharSet.Unicode)] private static extern int RmRegisterResources(uint session, uint files, string[] names, uint programs, nint program, uint services, nint service);
    [DllImport("rstrtmgr.dll")] private static extern int RmGetList(uint session, out uint needed, ref uint count, [In, Out] RmProcess[] found, out uint reasons);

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
        // A row's camera stays on under a deck and is seen again with the next song (a141).
        Step("a126 a row's camera and a deck");
        await Send(camera);
        Call(form, "PausePlayMedia");
        await Settle(3000);
        string Camera() => Own() is { IsDisposed: false } own ? $"on {Field<FrmLaunchShow>(form, "LiveShow")!.RowsCameraOn}, visible {own.Visible}" : "none";
        List<string> seen = [Camera()];
        foreach (int row in new[] { 4, 0 }) { await Send(row); seen.Add(Camera()); }
        bool stays = seen.SequenceEqual(["on True, visible True", "on True, visible False", "on True, visible True"]);
        if (!stays) _failed++;
        Log("A126", $"{(stays ? "PASS" : "FAIL")} a row's camera, then a deck, then a song: {string.Join("; ", seen)}");
        form.ToggleLiveCamera();

        // A reload that is no send runs the deck's slide show again and raises it: the operator's video stays over it (a141).
        Step("a126 the operator's video over a deck");
        await Send(4);
        await Select(3);
        Call(form, "CMenuWorship_PlayOnOutput_Click", form, EventArgs.Empty);
        await Settle(1500);
        var show = Field<FrmLaunchShow>(form, "LiveShow")!;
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
