// The a126 case of the a134 phase (A134_CASE=decks=1,sound=1): a sound file started by hand and the show. First what the show's own media
// do when a sound row is double clicked meanwhile (judged: nothing of the show changes); then whether the sound plays on when the show
// starts, another row is sent, the screen goes black or clear and the show ends ([A126] NOTE lines: a table, nothing is judged).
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
    // The rows after the decks: two sounds of five minutes, and a song whose own medium is the first.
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
    }

    private static async Task A126Show(FrmMain form)
    {
        var list = Field<ListView>(form, "WorshipListItems")!;
        int one = list.Items.Count - 3, two = one + 1, song = one + 2;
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
            Call(form, "WorshipListItems_DoubleClick", form, EventArgs.Empty);
            await Settle(1800);
            string after = State();
            int to = Own() is { IsDisposed: false } still ? At(still) : -1;
            bool stopped = what.EndsWith("stopped");
            bool pass = after == before && (stopped || (before.StartsWith("playing True") && to > from)) && item == $"{Gf.LiveItem.Type}{Gf.LiveItem.ItemID} {Gf.LiveItem.CurSlide} {Gf.Show.MediaLocation}" && HandPlays();
            if (!pass) _failed++;
            Log("A126", $"{(pass ? "PASS" : "FAIL")} {what}: the show's player before [{before}, {from} s], after [{after}, {to} s]; the sound row plays in the app's other player {HandPlays()}");
            form.CloseMediaPlayer();
        }
        GoLiveMethod().Invoke(form, [false]);
        await Settle(2500);

        foreach (string start in new[] { "WorshipListItems_DoubleClick", "CMenuWorship_Play_Click", "CMenuWorship_PlayOnOutput_Click" })
        {
            Step("a126 a sound started by hand, " + start);
            async Task Look(string what, Func<Task> act)
            {
                await Select(one);
                Call(form, start, form, EventArgs.Empty);
                await Settle(700);
                bool began = HandPlays();
                await act();
                await Settle(500);
                if (!began) _failed++;
                Log("A126", $"{(began ? "NOTE" : "FAIL")} {start}, then {what}: {(HandPlays() ? "PLAYS ON" : "stops")} (began {began}, show {Gf.Show.Running}, live '{Gf.LiveItem.Title}')");
            }
            await Look("the show started (song)", () => Send(0));
            await Look("next slide", () => { form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne); return Settle(500); });
            await Look("Bible sent", () => Send(1));
            await Look("text sent", () => Send(2));
            await Look("song sent", () => Send(0));
            await Look("deck sent", () => Send(4));
            await Look("media row sent", () => Send(3));
            await Send(0);
            foreach (string screen in new[] { "Menu_BlackScreen_Click", "Menu_ClearScreen_Click" })
            {
                await Look(screen, () => { Call(form, screen, form, EventArgs.Empty); return Settle(500); });
                Call(form, screen, form, EventArgs.Empty);
                await Settle(300);
            }
            await Look("the show ended", async () => { GoLiveMethod().Invoke(form, [false]); await Settle(2500); });
            form.CloseMediaPlayer();
        }
    }
}
