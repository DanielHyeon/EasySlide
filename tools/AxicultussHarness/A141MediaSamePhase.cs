// a141: the rules both apps share, on the real players and with real shows: a sound the operator started plays on over the show
// whatever started it, Esc ends the show first; a video with no show has a window that goes with it; the output strip with no
// show; the place of the page's bar for the next send; a missing file told in the status line (a message box would end the run,
// Guards). The files are silent ones made here and the shared clip (muted). [A141] PASS/FAIL lines.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using DirectShowLib;

namespace Harness;

internal static partial class Program
{
    private static void A141Check(bool pass, string what)
    {
        Log("A141", (pass ? "PASS " : "FAIL ") + what);
        if (!pass) _failed++;
    }

    private static async Task A141Phase(FrmMain form)
    {
        Step("a141");
        const int Song = 0, Tone = 1, Video = 2, Gone = 3, GoneSound = 4, Short = 5, Plain = 6, PlainVideo = 7, SongVideo = 8, CameraRow = 9, SongSound = 10, H264 = 11;
        T Part<T>(string field) where T : class => Field<T>(form, field)!;
        FrmLaunchMediaPlayer? Own() => Field<FrmLaunchMediaPlayer>(form, "_mediaPlayerWindow");
        FrmLaunchMediaPlayer? Live() => Gf.Show.Running ? Field<FrmLaunchShow>(form, "LiveShow")?.MediaPlayer : null;
        bool HandPlays() => Own() is { IsDisposed: false, InUse: true, Visible: false } own && own.Remote_ItemPlayingStatus();
        bool OwnIsGone() => Own() is not { IsDisposed: false } own || !own.Visible && !own.InUse;
        var strip = Part<Panel>("_mediaStrip");
        string Seen() => $"strip {(strip.Visible ? "shown" : "hidden")} '{Part<Label>("_stripTitle").Text}' '{Part<Label>("_stripSource").Text}' '{Part<Label>("_stripStatus").Text}'; page '{Part<Label>("_mediaStatus").Text}' '{Part<Label>("_mediaFile").Text}'; "
            + $"own {(Own() is { IsDisposed: false } own ? $"visible {own.Visible} {own.ClipState} at {own.ClipPosition}" : "none")}; live {(Live() is { } live ? $"visible {live.Visible} {live.ClipState} at {live.ClipPosition}" : "none")}; show {Gf.Show.Running} '{Gf.LiveItem.Title}'";
        async Task Press(string button)
        {
            Part<Control>(button).AccessibilityObject.DoDefaultAction(); // (the mouse on them: a140)
            await Settle(500);
        }
        async Task Choose(int row)
        {
            A135SelectNow(form, row);
            await Settle(700); // (a row's length is read once it has stayed chosen)
        }
        async Task Send(int row)
        {
            await Choose(row);
            form.CopyPreviewToOutput();
            await Settle(1500);
        }
        async Task<bool> Start(int row)
        {
            await Choose(row);
            form.CopyPreviewToOutput();
            await Settle(500);
            GoLiveMethod().Invoke(form, [true]);
            bool runs = await Until(() => Gf.Show.Running, 10_000);
            await Settle(1500);
            return runs;
        }
        static Bitmap SmallShot()
        {
            var area = Gf.OutputScreen.Bounds;
            using var whole = new Bitmap(area.Width, area.Height);
            using (var graphics = Graphics.FromImage(whole)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
            return new Bitmap(whole, 96, 54);
        }
        // Pictures of the output one after another, taken beside the main thread, until the answer is asked for.
        static Func<List<(long At, bool Camera, Bitmap Picture)>> Watch()
        {
            List<(long, bool, Bitmap)> pictures = [];
            bool stop = false;
            var clock = Stopwatch.StartNew();
            var work = Task.Run(() => { while (!System.Threading.Volatile.Read(ref stop)) pictures.Add((clock.ElapsedMilliseconds, CaptureDevices.Ownership.HasLocalCapture, SmallShot())); });
            return () => { System.Threading.Volatile.Write(ref stop, true); work.Wait(); return pictures; };
        }
        async Task End()
        {
            if (Gf.Show.Running) GoLiveMethod().Invoke(form, [false]);
            await Until(() => !Gf.Show.Running, 10_000);
            await Settle(1500);
        }
        // Esc as the main window gets it.
        async Task Esc()
        {
            object[] key = [Message.Create(form.Handle, 0x100, (nint)Keys.Escape, 1), Keys.Escape];
            typeof(FrmMain).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, key);
            await Settle(500);
        }
        void SetPlace(double share)
        {
            var bar = Part<MediaSlider>("_mediaBar");
            foreach (int message in new[] { 0x201, 0x200, 0x202 })
                A140Send(bar.Handle, message, message == 0x202 ? 0 : 1, (nint)((int)(6 * bar.DeviceDpi / 96.0 + share * (bar.Width - 12 * bar.DeviceDpi / 96.0)) | bar.Height / 2 << 16));
        }
        var output = DisplayInfo.ResolveLaunchDisplays();
        if (!output.Enabled || !output.IsDual) { Log("A141", $"NOTE SKIPPED: the copy gives no dual-monitor output ({output})"); return; }

        string tone = A140Silence("a141 four minutes.wav", 240), brief = A140Silence("a141 six seconds.wav", 6);
        string gone = Path.Combine(Gf.Paths.Root, "a141 gone.mp4"), goneSound = Path.Combine(Gf.Paths.Root, "a141 gone.wav");
        if (!await ShowSongFolder(form, 1)) { A141Check(false, "a songs folder with a song"); return; }
        var song = Part<ListView>("SongsList").Items.Cast<ListViewItem>().First(i => i.SubItems.Count > 1 && i.SubItems[1].Text.StartsWith('D'));
        ServiceListEntry[] rows = [new(song.SubItems[1].Text, song.Text, "", ""), new("M" + tone, "a141 sound", "", "52=30>54=0>"), new("M" + MediaStartMeter.Clip, "a141 video", "", "52=60>54=1>"),
            new("M" + gone, "a141 gone video", "", "54=0>"), new("M" + goneSound, "a141 gone sound", "", "54=0>"), new("M" + brief, "a141 short", "", "52=30>54=0>"), new("M" + brief, "a141 short, the list's format", "", ""),
            new("M" + MediaStartMeter.Clip, "a141 video, the list's format", "", ""), new(song.SubItems[1].Text, song.Text, "", $"50=2>51={MediaStartMeter.Clip}>52=60>54=1>"), new("M<<Capture>>1", "a141 camera", "", "54=0>"), new(song.SubItems[1].Text, song.Text, "", $"50=2>51={tone}>52=30>54=0>"),
            new("M" + Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..\\..\\..\\..\\AxicultusHarness\\Media\\a128 h264.mp4")), "a141 H.264 video", "", "54=1>")];
        if (!await OpenOwnList(form, "99.a141", rows)) { A141Check(false, "the phase's list is open"); return; }
        List<string> told = [];
        var hook = typeof(FrmMain).GetField("noticeGiven", BindingFlags.Static | BindingFlags.NonPublic)!;
        hook.SetValue(null, (Action<string>)told.Add);
        try
        {
            Part<RadioButton>("IndradioButtonText").Checked = true;

            // ---- the operator's own sound over the show (1.2) ----
            foreach (var (how, start) in new (string, Func<Task>)[] { ("the page's play button", () => Press("_mediaPlay")),
                ("play on output", () => { Call(form, "CMenuWorship_PlayOnOutput_Click", form, EventArgs.Empty); return Settle(500); }), ("a double click", () => { Call(form, "WorshipListItems_DoubleClick", form, EventArgs.Empty); return Settle(500); }) })
            {
                Step("a141 own sound, " + how);
                await Choose(Tone);
                await start();
                bool began = HandPlays();
                told.Clear();
                int from = Own()?.ClipPosition ?? -1;
                bool started = await Start(Song);
                A141Check(began && started && HandPlays() && Own()!.ClipPosition > from, $"{how}: it plays on over the show's start, {from} s -> {Seen()}");
                await Send(Gone);
                A141Check(HandPlays() && Gf.LiveItem.ItemID == gone && told.Any(text => text.Contains(gone)), $"{how}: a row with a missing file is sent: it plays on: {Seen()}");
                await Esc();
                await Until(() => !Gf.Show.Running, 10_000);
                await Settle(1500);
                A141Check(!Gf.Show.Running && HandPlays(), $"{how}: Esc in the show ends the show only: {Seen()}");
                await Esc();
                A141Check(OwnIsGone(), $"{how}: Esc with no show ends the sound: {Seen()}");
            }
            Step("a141 own media take over");
            await Choose(Tone);
            await Press("_mediaPlay");
            await Start(Song);
            await Send(Video);
            A141Check(OwnIsGone() && Live() is { Visible: true, ClipState: PlayState.Running }, "a video row sent ends the operator's sound: " + Seen());
            // Its pictures are drawn from its start: a clip started unseen, or not made ready, loses those before its next key picture.
            for (int play = 1; play <= 5; play++)
            {
                await Send(Song);
                await Choose(H264);
                form.CopyPreviewToOutput();
                await Until(() => Live()?.ClipState == PlayState.Running, 5000);
                await Settle(1500);
                var graph = Live() is { } live ? Field<IGraphBuilder>(Field<DShowLib>(live, "DShowPlayer")!, "graphBuilder") : null;
                double clock = -1;
                (graph as IMediaPosition)?.get_CurrentPosition(out clock);
                int drawn = DrawnOf(graph);
                A141Check(clock > 0.5 && drawn >= clock * 30 * 0.8 - 2, $"an H.264 video sent, {play}: drawn from its start: {drawn} pictures of 30 a second at {clock:0.00} s");
            }
            // Its repeats run on without a wait: what the first second of each draws.
            if (Live() is { } looped)
            {
                var player = Field<DShowLib>(looped, "DShowPlayer")!;
                var graph = Field<IGraphBuilder>(player, "graphBuilder")!;
                double At() { ((IMediaPosition)graph).get_CurrentPosition(out double at); return at; }
                player.LoopClip = true;
                for (int loop = 1; loop <= 2; loop++)
                {
                    int drew = 0;
                    double last = At();
                    if (!await Until(() => { double at = At(); bool wrapped = at < last - 1; if (!wrapped) drew = DrawnOf(graph); last = at; return wrapped; }, 15_000)) { Log("A141", $"NOTE repeat {loop}: not seen"); break; }
                    int drawn = DrawnOf(graph);
                    await Settle(1000);
                    Log("A141", $"NOTE repeat {loop}: {DrawnOf(graph)} pictures drawn at {At():0.00} s ({drew} before it, {drawn} at once after it; 30 a second)");
                }
                player.LoopClip = false;
            }
            await End();

            // ---- a video with no show (3.1, 3.2) ----
            Step("a141 video with no show");
            await Send(Song);
            Call(form, "RefreshMediaViews");
            A141Check(!strip.Visible, "a song in the output area, no show: no strip: " + Seen());
            ToolStripItem Pane() => Part<StatusStrip>("statusStripMain").Items[2];
            Call(form, "btnToOutput_Click", form, EventArgs.Empty);
            await Settle(2000);
            A141Check(Pane().Text == UiText.Format("FrmMain", "OutputReady", Gf.OutputItem.Title), $"sent with no show: the status bar says it is ready: '{Pane().Text}'");
            string first = Gf.OutputItem.Title;
            Call(form, "btnToOutputMoveNext_Click", form, EventArgs.Empty);
            await Settle(2000);
            A141Check(Pane().Text == UiText.Format("FrmMain", "OutputReadyNextPreview", first, Gf.PreviewItem.Title) && Gf.PreviewItem.CurItemNo == Song + 2, $"sent with next: and the preview's: '{Pane().Text}'");
            Call(form, "ManualMoveToItem", Gf.OutputItem, KeyDirection.NextOne);
            await Settle(2000);
            A141Check(Pane().Text == UiText.Format("FrmMain", "OutputReady", Gf.OutputItem.Title) && Gf.OutputItem.CurItemNo == Song + 2, $"the output's next item: '{Pane().Text}'");
            await Send(Song); // (an item without a medium: no strip when the video goes)
            async Task Play()
            {
                await Choose(Video);
                await Press("_mediaPlay");
                await Settle(1200);
            }
            await Play();
            A141Check(!Gf.Show.Running && Own() is { Visible: true, ClipState: PlayState.Running } && strip.Visible && Part<Label>("_stripSource").Text == MediaStartMeter.Clip && Part<Label>("_stripStatus").Text.StartsWith(UiText.Get("FrmMain", "MediaStatePlaying")), "play: its window, the strip is its: " + Seen());
            await Press("_stripPlay");
            A141Check(Own()!.ClipState == PlayState.Paused && Part<Label>("_stripStatus").Text.StartsWith(UiText.Get("FrmMain", "MediaStatePaused")), "the strip pauses it: " + Seen());
            await Press("_stripPlay");
            A141Check(Own()!.ClipState == PlayState.Running, "and plays it on: " + Seen());
            await Press("_mediaStop");
            A141Check(OwnIsGone() && !strip.Visible, "the page's stop closes its window, the strip goes: " + Seen());
            await Play();
            typeof(FrmMain).GetMethod("RunMediaKey", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [MediaKeyAction.StopPlaying]);
            await Settle(700);
            A141Check(OwnIsGone() && !strip.Visible, "the key S: the same: " + Seen());
            await Play();
            await Esc();
            await Settle(500);
            A141Check(OwnIsGone() && !strip.Visible, "Esc: the same: " + Seen());
            await Play();
            if (Own()!.ClipRepeats) await Press("_mediaRepeat");
            SetPlace(0.97);
            bool ended = await Until(OwnIsGone, 15_000);
            await Settle(700);
            A141Check(ended && !strip.Visible, "the video's own end: the same: " + Seen());
            await Play();
            if (!Own()!.ClipRepeats) await Press("_mediaRepeat");
            SetPlace(0.97);
            bool again = await Until(() => Own() is { Visible: true, ClipState: PlayState.Running, ClipPosition: < 3 }, 15_000);
            A141Check(again && strip.Visible, "with repeat on it plays again in its window: " + Seen());
            bool show = await Start(Song);
            A141Check(show && OwnIsGone() && !strip.Visible, "a show starts: its window is closed, the show has the output: " + Seen());
            await End();

            Step("a141 the output area's item");
            await Send(Video);
            await Choose(Song);
            A141Check(!Gf.Show.Running && OwnIsGone() && strip.Visible && Part<Label>("_stripSource").Text == MediaStartMeter.Clip, "a video in the output area, no show and no clip: the strip is its: " + Seen());
            await Press("_stripPlay");
            await Settle(1000);
            A141Check(!Gf.Show.Running && Own() is { Visible: true, ClipState: PlayState.Running }, "the strip's button plays it in its own window: " + Seen());
            form.StopMediaPlayer();

            // ---- the place set before a send (3.3) ----
            Step("a141 the place");
            await Start(Song);
            await Choose(Tone);
            SetPlace(0.5);
            form.CopyPreviewToOutput();
            await Settle(1500);
            A141Check(Live() is { PlayingOrPaused: true, ClipPosition: >= 118 and <= 124 }, "the bar set to the middle, then sent: it starts there: " + Seen());
            int before = Live()!.ClipPosition;
            form.CopyPreviewToOutput();
            await Settle(1500);
            A141Check(Live() is { ClipState: PlayState.Running } plays && plays.ClipPosition > before && plays.ClipPosition < before + 6, $"sent again while it plays: it goes on, {before} -> " + Seen());
            await Press("_mediaPlay");
            before = Live()!.ClipPosition;
            form.CopyPreviewToOutput();
            await Settle(1500);
            A141Check(Live() is { ClipState: PlayState.Paused } paused && paused.ClipPosition == before, $"sent again while it is paused: still paused at {before}: " + Seen());
            Call(form, "Menu_RestartCurrentItem_Click", form, EventArgs.Empty);
            await Settle(1500);
            A141Check(Live() is { ClipState: PlayState.Running, ClipPosition: <= 3 }, "restart the current item: it plays from its start: " + Seen());
            await Press("_mediaStop");
            form.CopyPreviewToOutput();
            await Settle(1500);
            A141Check(Live() is { ClipState: PlayState.Running, ClipPosition: <= 3 }, "stopped, then sent again: from the start: " + Seen());
            await Send(Song);
            await Choose(Tone);
            SetPlace(0.5);
            await Choose(Song);
            await Send(Tone);
            A141Check(Live() is { ClipState: PlayState.Running, ClipPosition: <= 3 }, "another row chosen in between: from the start: " + Seen());
            await Send(Song);
            await Choose(Tone);
            SetPlace(0.5);
            Call(form, "WorshipListItems_DoubleClick", form, EventArgs.Empty);
            await Settle(700);
            A141Check(HandPlays() && Own()!.ClipPosition <= 2, "a double click: from the start: " + Seen());
            form.StopMediaPlayer();
            await Send(Short);
            bool over = await Until(() => Live() is { PlayingOrPaused: false }, 12_000);
            form.CopyPreviewToOutput();
            await Settle(1500);
            A141Check(over && Live() is { PlayingOrPaused: true, ClipPosition: <= 3 }, "ended, then sent again: from the start: " + Seen());
            await Until(() => Live() is { PlayingOrPaused: false }, 12_000);
            SetPlace(0.5);
            await Settle(500);
            bool waits = Live() is { ClipState: PlayState.Stopped, ClipPosition: >= 2 and <= 4 };
            form.CopyPreviewToOutput();
            await Settle(700);
            A141Check(waits && Live() is { ClipState: PlayState.Running, ClipPosition: >= 2 }, "ended, moved to the middle, then sent again: it plays from there: " + Seen());
            // The list's format changed: the show loads the item again, and that is no send.
            await Send(Plain);
            over = await Until(() => Live() is { PlayingOrPaused: false }, 12_000);
            async Task ChangeTheFormat()
            {
                Call(form, "RefreshDefaultOutput", false, ImageTransitionControl.TransitionAction.None);
                await Settle(1200);
            }
            int loads = Gf.PowerPointRuns.LiveLoadSerial;
            await ChangeTheFormat();
            A141Check(over && Gf.PowerPointRuns.LiveLoadSerial > loads && Live() is { PlayingOrPaused: false }, "ended, then the list's format changed: it stays ended: " + Seen());
            await Choose(Plain);
            SetPlace(0.5);
            await Settle(500);
            await ChangeTheFormat();
            A141Check(Live() is { ClipState: PlayState.Stopped, ClipPosition: >= 2 and <= 4 }, "ended and moved, then the format changed: it waits there: " + Seen());
            form.CopyPreviewToOutput();
            await Settle(700);
            A141Check(Live() is { ClipState: PlayState.Running, ClipPosition: >= 2 }, "and its send plays it from there: " + Seen());
            // A video that had ended when the live camera closed its window (its close and its note, without the device): no room is drawn for one.
            bool Pictures() => (bool)typeof(FrmLaunchShow).GetField("MediaCurrentItemIsVideo", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            await Send(PlainVideo);
            bool shown = Pictures() && Live() is { ClipState: PlayState.Running };
            var window = Field<FrmLaunchShow>(form, "LiveShow")!;
            typeof(FrmLaunchShow).GetField("clipIsOver", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, true);
            Call(window, "CloseLiveMediaWindow");
            loads = Gf.PowerPointRuns.LiveLoadSerial;
            await ChangeTheFormat();
            A141Check(shown && Gf.PowerPointRuns.LiveLoadSerial > loads && Live() == null && !Pictures(), "a video that is over and closed, then the format changed: no video, and no room drawn for one: " + Seen());
            foreach (bool pause in new[] { false, true })
            {
                await Send(Song);
                await Choose(Tone);
                await Press("_mediaPlay");
                SetPlace(0.5);
                if (pause) await Press("_mediaPlay");
                bool open = Own() is { InUse: true, ClipPosition: >= 118 and <= 124 };
                form.CopyPreviewToOutput();
                await Settle(1500);
                A141Check(open && OwnIsGone() && Live() is { ClipState: PlayState.Running, ClipPosition: >= 118 and <= 126 }, $"the row's sound {(pause ? "paused" : "playing")} in the app's own player, moved to the middle, then sent: it starts there: " + Seen());
            }
            foreach (string next in new[] { "btnToOutputMoveNext_Click", "Menu_PreviewGoLiveNext_Click" })
            {
                await End();
                await Choose(Tone);
                SetPlace(0.5);
                Call(form, next, form, EventArgs.Empty);
                await Settle(1500);
                bool moved = Gf.PreviewItem.ItemID != tone && Gf.OutputItem.ItemID == tone;
                if (!Gf.Show.Running) GoLiveMethod().Invoke(form, [true]);
                await Until(() => Gf.Show.Running, 10_000);
                await Settle(1500);
                A141Check(moved && Live() is { ClipState: PlayState.Running, ClipPosition: >= 118 and <= 128 }, $"{next} with no show, the bar in the middle: the show starts it there: " + Seen());
            }
            // ---- the place kept by "next": one place for one row ----
            foreach (string then in new[] { "the bar moved to 0", "played by the page", "a double click", "another output item", "the row above moved below it" })
            {
                Step("a141 kept place, " + then);
                await End();
                await Choose(Tone);
                SetPlace(0.5);
                Call(form, "btnToOutputMoveNext_Click", form, EventArgs.Empty);
                await Settle(1000);
                bool ready = !Gf.Show.Running && Gf.PreviewItem.ItemID != tone && Gf.OutputItem.ItemID == tone;
                bool stays = then == "the row above moved below it";
                if (stays)
                {
                    await Choose(Song);
                    Call(form, "MoveSongDown");
                    await Settle(700);
                    ready &= Gf.OutputItem.CurItemNo == Tone; // (one less: the row numbers begin with 1)
                }
                else if (then == "another output item")
                {
                    form.LoadWorshipListItemToOutput(Song + 1, 1, NotifyLiveShow: false);
                    await Settle(700);
                    await Choose(Tone);
                    ready &= Part<MediaSlider>("_mediaBar").Value < 1;
                    await Choose(Video);
                    form.LoadWorshipListItemToOutput(Tone + 1, 1, NotifyLiveShow: false);
                }
                else
                {
                    await Choose(Tone);
                    ready &= Math.Abs(Part<MediaSlider>("_mediaBar").Value - 120) < 4;
                    if (then == "the bar moved to 0") SetPlace(0);
                    else
                    {
                        if (then == "a double click") Call(form, "WorshipListItems_DoubleClick", form, EventArgs.Empty);
                        else await Press("_mediaPlay");
                        await Settle(700);
                        ready &= HandPlays();
                        await Press("_mediaStop");
                    }
                    await Choose(Video);
                }
                GoLiveMethod().Invoke(form, [true]);
                await Until(() => Gf.Show.Running, 10_000);
                await Settle(1500);
                int least = stays ? 118 : 0;
                A141Check(ready && Live() is { ClipState: PlayState.Running } kept && kept.ClipPosition >= least && kept.ClipPosition <= least + 10, $"sent with next, {then}, the show starts: {(stays ? "from the middle" : "from its start")}: " + Seen());
                if (!stays) continue;
                await Choose(Tone); // (the song's row now)
                Call(form, "MoveSongUp");
                await Settle(500);
                A141Check(Gf.PreviewItem.CurItemNo == Song + 1 && Gf.OutputItem.CurItemNo == Tone + 1, "the rows are as they were");
            }
            await Send(Song);
            await Choose(Video);
            double middle = Part<MediaSlider>("_mediaBar").Maximum * 0.5;
            SetPlace(0.5);
            form.CopyPreviewToOutput();
            await Settle(1200);
            A141Check(middle >= 3 && Live() is { Visible: true, ClipState: PlayState.Running } video && video.ClipPosition >= middle - 1 && video.ClipPosition <= middle + 4, $"a video sent from the middle ({middle:0.0} s): " + Seen());

            // ---- as Axicultus (round 4): one clip, what is paused waits for its row, a song's video for the button ----
            Step("a141 one clip");
            Live()!.Seek(4);
            await Press("_stripPlay");
            bool wasPaused = Live() is { ClipState: PlayState.Paused };
            await Send(Song);
            bool away = Live() == null && !strip.Visible;
            await Send(Video);
            A141Check(wasPaused && away && Live() is { Visible: true, ClipState: PlayState.Running, ClipPosition: >= 4 and <= 8 }, "a paused video, a song sent, the video sent again: it plays on from its place: " + Seen());
            await Press("_mediaStop");
            A141Check(Live() is { Visible: true, ClipState: PlayState.Stopped, ClipPosition: 0 } && Pictures(), "the live video stopped: it stands on its first picture: " + Seen());
            await Choose(Tone);
            await Press("_mediaPlay");
            A141Check(HandPlays() && Live() == null && !Pictures(), "the page plays a sound: the video that stood there leaves the output: " + Seen());
            await Send(SongVideo);
            string readied = Part<Label>("_stripStatus").Text;
            using var words = ScreenShot(Gf.OutputScreen.Bounds, "a141-song-video-words")!;
            A141Check(OwnIsGone() && Live() == null && strip.Visible && readied.StartsWith(UiText.Get("FrmMain", "MediaStripReady")), "a song with a video sent: the operator's sound ends, the video waits: " + Seen());
            await Press("_stripPlay");
            await Settle(1000);
            A141Check(Live() is { Visible: true, ClipState: PlayState.Running } && Pictures(), "the strip's button plays the song's video: " + Seen());
            Call(form, "RunMediaKey", MediaKeyAction.StopPlaying);
            await Settle(500);
            // How far the output is from a picture taken before, by its pixels: a hole over the desktop is not told by any state (round 7).
            double Apart(Bitmap before, string name)
            {
                using var now = ScreenShot(Gf.OutputScreen.Bounds, name)!;
                return MeanDifference(before, now);
            }
            double apartNow = Apart(words, "a141-song-video-stopped");
            A141Check(Live() == null && !Pictures() && apartNow < 1 && !Field<FrmLaunchShow>(form, "LiveShow")!.LiveVideoShown && Part<Label>("_stripStatus").Text.StartsWith(UiText.Get("FrmMain", "MediaStripReady")), $"and stopped it leaves the lyrics (apart from them before {apartNow:0.00}), Space is the next verse again: " + Seen());
            Call(form, "SetLiveCamera", true);
            await Settle(3000);
            bool camera = Gf.ShowLiveCam;
            await Send(Video);
            bool under = Gf.ShowLiveCam;
            Call(form, "SetLiveCamera", false);
            await Settle(1500);
            if (!camera) Log("A141", "NOTE SKIPPED: the live camera did not go on");
            else A141Check(under && Live() == null && Part<Label>("_stripStatus").Text.StartsWith(UiText.Get("FrmMain", "MediaStripReady")), "a video sent under the live camera: it does not start, nor when the camera goes off: " + Seen());
            if (camera)
            {
                A141Check(Gf.PreviewItem.ItemID == MediaStartMeter.Clip && form.GlobalHookTakes(System.Windows.Input.Key.Escape, 0) == false, "Esc is the show's then");
                Call(form, "RunMediaKey", MediaKeyAction.PausePlay);
                await Settle(1500);
                A141Check(Live() is { Visible: true, ClipState: PlayState.Running, ClipPosition: >= 1 }, "Space, its row still chosen: it plays: " + Seen());
                await Send(Song);
                await Choose(Video);
                using var songAlone = ScreenShot(Gf.OutputScreen.Bounds, "a141-song-alone")!;
                Call(form, "SetLiveCamera", true);
                await Settle(3000);
                under = Gf.ShowLiveCam;
                await Press("_mediaPlay");
                await Settle(1500);
                A141Check(under && !Gf.ShowLiveCam && Live() == null && Own() is { Visible: true, ClipState: PlayState.Running, ClipPosition: >= 1 }, "a video the page plays over the live camera takes its place: " + Seen());
                bool Over() { for (var at = GetWindow(Own()!.Handle, 2); at != 0; at = GetWindow(at, 2)) if (at == window.Handle) return true; return false; }
                bool seen = Over() && form.GlobalHookTakes(System.Windows.Input.Key.Space, 0);
                Call(form, "Menu_BlackScreen_Click", form, EventArgs.Empty);
                await Settle(700);
                A141Check(seen && !Over() && !form.GlobalHookTakes(System.Windows.Input.Key.Space, 0) && Own() is { Visible: true, ClipState: PlayState.Running }, "the page's video under a black screen: covered, its keys are the show's, it plays on: " + Seen());
                using (ScreenShot(Gf.OutputScreen.Bounds, "a141-page-video-black")) { }
                Call(form, "Menu_BlackScreen_Click", form, EventArgs.Empty);
                await Settle(700);
                A141Check(Over() && form.GlobalHookTakes(System.Windows.Input.Key.Space, 0), "black off: it is seen again and has its keys: " + Seen());
                await Press("_mediaStop");
                apartNow = Apart(songAlone, "a141-page-video-stopped");
                A141Check(OwnIsGone() && !Gf.ShowLiveCam && Gf.Show.Running && !Pictures() && apartNow < 1, $"and stopped, the live item is there again (apart from it before {apartNow:0.00}): " + Seen());

                // ---- the page's video started under a black screen: no frame of it is seen (round 7) ----
                Call(form, "Menu_BlackScreen_Click", form, EventArgs.Empty);
                await Settle(1500);
                using (var dark = SmallShot())
                {
                    var frames = Watch();
                    await Press("_mediaPlay");
                    await Settle(1500);
                    var seenFrames = frames();
                    double most = seenFrames.Max(frame => MeanDifference(dark, frame.Picture));
                    A141Check(Own() is { Visible: true, ClipState: PlayState.Running } && !Over() && seenFrames.Count > 10 && most < 1, $"the page's video started under a black screen: {seenFrames.Count} pictures of the output in {seenFrames[^1].At} ms, none further from black than {most:0.00}: " + Seen());
                    foreach (var (_, _, picture) in seenFrames) picture.Dispose();
                }
                Call(form, "Menu_BlackScreen_Click", form, EventArgs.Empty);
                await Settle(700);
                await Press("_mediaStop");

                // ---- "send and next" in a show tells what waits in the preview (round 7) ----
                await Choose(Song);
                string live = Gf.PreviewItem.Title;
                Call(form, "btnToOutputMoveNext_Click", form, EventArgs.Empty);
                await Settle(2000);
                A141Check(Gf.Show.Running && Gf.LiveItem.Title == live && Pane().Text == UiText.Format("FrmMain", "OutputReadyNextPreview", live, Gf.PreviewItem.Title), $"sent with next in the show: '{Pane().Text}'");
                await Choose(Video);

                // ---- a file that cannot be opened, and the show's end (round 6) ----
                string broken = Path.Combine(Gf.Paths.Root, "a141 broken.mp4");
                File.WriteAllText(broken, "nothing to play");
                Call(form, "SetLiveCamera", true);
                await Settle(3000);
                under = Gf.ShowLiveCam;
                told.Clear();
                typeof(FrmMain).GetMethod("PlayMediaOnOutputMonitor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [broken, null, 0.0, false]);
                await Settle(1500);
                A141Check(under && !Gf.ShowLiveCam && OwnIsGone() && told.Count == 1 && told[0].Contains(broken), $"a file that cannot be opened, played over the live camera: the camera is off, told [{string.Join(" || ", told)}]: " + Seen());
                File.Delete(broken);
                bool Lit() => Part<ToolStripMenuItem>("_liveCameraMenu").Checked;

                // ---- a row's camera and what comes after it (the fourth review) ----
                Log("A141", $"NOTE the camera of this run: {UseCameraWithAPicture()}");
                await Send(SongSound);
                await Settle(2000);
                using var lyrics = ScreenShot(Gf.OutputScreen.Bounds, "a141-song-sound");
                await Send(CameraRow);
                await Press("_stripPlay");
                await Settle(3000);
                await Send(Song);
                A141Check(window.RowsCameraOn && Pictures() && strip.Visible && Part<Label>("_stripTitle").Text == Part<ListView>("WorshipListItems").Items.Cast<ListViewItem>().Single(row => row.SubItems[1].Text == "M<<Capture>>1").Text, "a row's camera, then a song: it stays on and has the strip: " + Seen());
                await Press("_stripPlay");
                A141Check(window.RowsCameraOn && Live() is { Visible: true, ClipState: PlayState.Paused } && Lit(), "the strip pauses it: " + Seen());
                await Press("_stripPlay");
                await Choose(Video);
                bool named = Part<Panel>("_mediaPage").Visible && Part<Button>("_mediaStop").Enabled;
                await Press("_mediaStop");
                apartNow = Apart(songAlone, "a141-camera-stopped");
                A141Check(window.RowsCameraOn && Live() is { Visible: false, ClipState: PlayState.Stopped } && Lit() && named && !Pictures() && apartNow < 1, $"the page (its stop button on {named}) stops it: the song is seen (apart from it before {apartNow:0.00}), its switch stays lit: " + Seen());
                await Press("_mediaPlay");
                await Settle(700);
                A141Check(Live() is { Visible: true, ClipState: PlayState.Running } && Lit() && Pictures(), "and plays it on: " + Seen());
                await Send(SongSound);
                await Settle(1000);
                bool stayed = window.RowsCameraOn && Pictures();
                await Press("_stripPlay");
                await Settle(2000);
                using (var now = ScreenShot(Gf.OutputScreen.Bounds, "a141-song-sound-after-camera"))
                {
                    double apart = MeanDifference(lyrics, now);
                    A141Check(stayed && !window.RowsCameraOn && Live() is { Visible: false, ClipState: PlayState.Running } && !Pictures() && !Gf.LiveItem.Format.MediaTransparent && apart < 1,
                        $"the song's own sound played over the camera: the lyrics are on their own background again (apart from them without a camera {apart:0.00}): " + Seen());
                }
                await Send(Song);
                // ---- each way a camera ends gives the song back, by its pixels; before it the camera's own picture is seen (round 7) ----
                static Task Do(Action action) { action(); return Task.CompletedTask; }
                Task PlayOnOutput(string file) => Do(() => typeof(FrmMain).GetMethod("PlayMediaOnOutputMonitor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [file, null, 0.0, false]));
                foreach (bool rowsCamera in new[] { true, false })
                    foreach (var (way, end) in new (string, Func<Task>)[]
                    {
                        ("its switch", () => Do(form.ToggleLiveCamera)),
                        ("OBS takes it", () => Do(((Axicultus.Captions.ICaptionCommands)form).StopLiveCamera)),
                        ("a file that cannot be opened", async () => { File.WriteAllText(broken, "nothing to play"); await PlayOnOutput(broken); File.Delete(broken); }),
                        ("a sound played on the output", () => PlayOnOutput(tone)),
                        ("a video played on the output, stopped", async () => { await PlayOnOutput(MediaStartMeter.Clip); await Settle(1500); Call(form, "StopMediaPlayer"); }),
                        ("the switch's camera on and off", async () => { Call(form, "SetLiveCamera", true); await Settle(3000); Call(form, "SetLiveCamera", false); }),
                        ("stopped, another row chosen", async () => { await Choose(Video); await Press("_mediaStop"); await Choose(Tone); }),
                    })
                    {
                        if (!rowsCamera && (way.StartsWith("the switch") || way.StartsWith("stopped"))) continue; // (a row's only)
                        if (rowsCamera) { await Send(CameraRow); await Press("_stripPlay"); }
                        else Call(form, "SetLiveCamera", true);
                        await Settle(3000);
                        await Send(Song);
                        bool lit = Lit() && (rowsCamera ? window.RowsCameraOn : Gf.ShowLiveCam), picture;
                        double from;
                        using (var overSong = ScreenShot(Gf.OutputScreen.Bounds, "a141-camera-over-the-song")!)
                            (picture, from) = (!OneColour(overSong), MeanDifference(overSong, songAlone));
                        await end();
                        await Settle(1000);
                        apartNow = Apart(songAlone, "a141-camera-ended");
                        A141Check(lit && from > 5 && !Lit() && !Pictures() && apartNow < 1, $"{(rowsCamera ? "a row's camera" : "the switch's camera")} over the song (apart from it {from:0.0}; {(picture ? "judged with a picture" : "its picture NOT CHECKED: the camera gives one colour")}) ended by: {way}: the song is there (apart from it before {apartNow:0.00}): " + Seen());
                        Call(form, "StopMediaPlayer");
                    }
                await Send(Song);
                var (path, name) = (Gf.MediaOutput.CamDevicePath, Gf.MediaOutput.CamDeviceName);
                if (CaptureDevices.Present() is { Length: > 0 } cameras)
                {
                    await Send(CameraRow);
                    await Press("_stripPlay");
                    await Settle(3000);
                    bool rowsOn = window.RowsCameraOn;
                    ((ToolStripMenuItem)typeof(FrmMain).GetMethod("LiveCameraChoice", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [cameras[0].Name, cameras[0].Path, ""])!).PerformClick();
                    await Settle(3000);
                    A141Check(rowsOn && Gf.ShowLiveCam && Lit(), "a camera picked in the menu while a row's is on: it is on the output, as the switch's: " + Seen());
                    await Send(Video);
                    A141Check(Gf.ShowLiveCam && Lit(), "and a video row sent leaves it there: " + Seen());
                    form.ToggleLiveCamera();
                    await Settle(1000);
                    Gf.MediaOutput.SaveCameraDevice(path, name);
                }
                else Log("A141", "NOTE SKIPPED: no camera to pick in the menu");
                foreach (string whose in new[] { "the switch's camera", "a row's camera" })
                {
                    bool byRow = whose.StartsWith("a row");
                    if (byRow) { await Send(CameraRow); await Press("_stripPlay"); }
                    else Call(form, "SetLiveCamera", true);
                    await Settle(3000);
                    bool on = Lit() && Gf.ShowLiveCam != byRow;
                    await End();
                    A141Check(on && Lit() && !Gf.Show.Running && form.CameraWindow == null && !CaptureDevices.Ownership.HasLocalCapture, $"{whose}, the show ends: its window is gone, its switch stays lit: " + Seen());
                    await Start(Song);
                    await Settle(2000);
                    A141Check(Lit() && Gf.ShowLiveCam != byRow && Field<FrmLaunchMediaPlayer>(window, "liveMediaWindow") is { Visible: true }, $"{whose}: the next show has it again: " + Seen());
                    await End();
                    form.ToggleLiveCamera();
                    await Start(Song);
                    A141Check(!Lit() && !Gf.ShowLiveCam && Live() == null, $"{whose}: turned off after the show, the next one has none: " + Seen());
                }
                // The next show starts with a video row, which takes the camera's player: the camera is not opened for a moment (round 7).
                await Send(CameraRow);
                await Press("_stripPlay");
                await Settle(3000);
                using (var cameraPicture = SmallShot())
                {
                    await Settle(1000);
                    using var cameraLater = SmallShot(); // (how far its own pictures are from each other)
                    bool on = window.RowsCameraOn;
                    await End();
                    await Send(Video);
                    var frames = Watch();
                    GoLiveMethod().Invoke(form, [true]);
                    await Settle(3000);
                    var seenFrames = frames();
                    var held = seenFrames.Where(frame => frame.Camera).ToList();
                    long changed = seenFrames.Skip(1).FirstOrDefault(frame => MeanDifference(frame.Picture, seenFrames[0].Picture) > 5).At;
                    A141Check(on && Gf.Show.Running && Live() is { Visible: true, ClipState: PlayState.Running } && !Lit() && held.Count == 0, $"a row's camera kept, the next show starts with a video: it plays, the output changed after {changed} ms, the camera was open in {held.Count} of {seenFrames.Count} pictures, its picture among them {(OneColour(cameraPicture) ? "NOT CHECKED (the camera gives one colour)" : $"at the nearest {seenFrames.Min(frame => MeanDifference(cameraPicture, frame.Picture)):0.0} apart, its own pictures {MeanDifference(cameraPicture, cameraLater):0.0}")}: " + Seen());
                    foreach (var (_, _, picture) in seenFrames) picture.Dispose();
                }
                await End();
                await Start(Song);
            }

            // ---- a missing file (2.1) ----
            Step("a141 a missing file");
            foreach (var (row, file) in new[] { (Gone, gone), (GoneSound, goneSound) })
            {
                await Send(Song);
                foreach (int time in new[] { 1, 2 })
                {
                    told.Clear();
                    await Send(row);
                    string bar = Field<ToolStripStatusLabel>(form, "errorNoticeLabel") is { Visible: true } label ? label.Text ?? "" : "";
                    A141Check(Gf.Show.Running && told.Count == 1 && told[0].Contains(file) && bar.Contains(file) && Live() is not { PlayingOrPaused: true }, $"send {time} of {Path.GetFileName(file)}: told [{string.Join(" || ", told)}], status line '{bar}': {Seen()}");
                }
                foreach (var (how, act) in new (string, Action)[] { ("double click", () => Call(form, "WorshipListItems_DoubleClick", form, EventArgs.Empty)), ("Play Media", () => Call(form, "CMenuWorship_Play_Click", form, EventArgs.Empty)),
                    ("play on output", () => Call(form, "CMenuWorship_PlayOnOutput_Click", form, EventArgs.Empty)), ("the strip's button", () => Part<Control>("_stripPlay").AccessibilityObject.DoDefaultAction()) })
                {
                    told.Clear();
                    act();
                    await Settle(500);
                    A141Check(told.Count == 1 && told[0].Contains(file) && OwnIsGone() && Live() is not { PlayingOrPaused: true }, $"{how}, {Path.GetFileName(file)}: told [{string.Join(" || ", told)}]");
                }
            }
            await Send(Song);
            Call(form, "Menu_BlackScreen_Click", form, EventArgs.Empty);
            await Settle(500);
            told.Clear();
            await Send(Gone);
            A141Check(told.Count == 1 && told[0].Contains(gone) && Live() is not { PlayingOrPaused: true }, $"sent while the output is black: nothing plays, it is named [{string.Join(" || ", told)}]");
            Call(form, "Menu_BlackScreen_Click", form, EventArgs.Empty);
            await End();

            Step("a141 no output monitor");
            var monitors = (Gf.Monitors.OutputName, Gf.Monitors.OutputOption);
            try
            {
                Gf.Monitors.OutputName = MonitorLayout.None;
                await Choose(Video);
                told.Clear();
                await Press("_mediaPlay");
                A141Check(told.SequenceEqual([UiText.Get("FrmMain", "ConfigureOutputMonitor")]) && OwnIsGone() && !Gf.Show.Running, $"play with the output 'None': told [{string.Join(" || ", told)}]: {Seen()}");
            }
            finally { (Gf.Monitors.OutputName, Gf.Monitors.OutputOption) = monitors; }
        }
        finally
        {
            Step("a141 end");
            hook.SetValue(null, null);
            await End();
            form.StopMediaPlayer();
            await Settle(700);
            foreach (string file in new[] { tone, brief }) File.Delete(file);
        }
    }
}