// The a126 case of the a134 phase (A134_CASE=decks=1,sound=1): a sound file started by hand and the show. First what the show's own media
// do when a sound row is double clicked meanwhile (nothing of the show changes: the sound goes to Windows' player, as in Axicultus, which is
// really started here; one that Windows started for us, not this process, is not ended by EndPlayer and has to be closed after the run);
// then whether the sound plays on when the show starts,
// another row is sent, the screen goes black or clear and the show ends: whatever started it, it stops only for a row with a medium of
// its own (a126, a141).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;

namespace Harness;

internal static partial class Program
{
    // The rows after the decks: two sounds of five minutes, a song whose own medium is the first, and one whose sound is missing.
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
    }

    private static async Task A126Show(FrmMain form)
    {
        var list = Field<ListView>(form, "WorshipListItems")!;
        int one = list.Items.Count - 4, two = one + 1, song = one + 2, gone = one + 3;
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
            bool watched = meter.WatchPlayerOf(".wav"); // (false: one runs already)
            Call(form, "WorshipListItems_DoubleClick", form, EventArgs.Empty);
            await Settle(1800);
            string after = State();
            int to = Own() is { IsDisposed: false } still ? At(still) : -1;
            bool stopped = what.EndsWith("stopped");
            bool pass = after == before && (stopped || (before.StartsWith("playing True") && to > from)) && item == $"{Gf.LiveItem.Type}{Gf.LiveItem.ItemID} {Gf.LiveItem.CurSlide} {Gf.Show.MediaLocation}" && !HandPlays()
                && (!watched || meter.PlayerProcesses.Length > 0);
            if (!pass) _failed++;
            Log("A126", $"{(pass ? "PASS" : "FAIL")} {what}: the show's player before [{before}, {from} s], after [{after}, {to} s]; the sound row plays in the app's other player {HandPlays()}, in Windows' player {(watched ? meter.PlayerProcesses.Length > 0 : "not looked at, one ran already")}");
            meter.EndPlayer();
            form.StopMediaPlayer();
        }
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
