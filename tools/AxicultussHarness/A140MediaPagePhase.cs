// a140: the media page over the Preview page and the media strip under the live lyrics, on the real players. The files are
// silent ones made here and the shared clip (muted), the controls are pressed by the messages a mouse sends to them (no real
// mouse), the clip is read from the player itself. The show runs on this phase's own list in the copy. [A140] PASS/FAIL lines.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;
using DirectShowLib;
using NAudio.CoreAudioApi;

namespace Harness;

internal static partial class Program
{
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint A140Send(nint window, int message, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "GetFocus")]
    private static extern nint A140Focus();

    [DllImport("user32.dll", EntryPoint = "WindowFromPoint")]
    private static extern nint A140WindowAt(Point screen);

    private static void A140Check(bool pass, string what)
    {
        Log("A140", (pass ? "PASS " : "FAIL ") + what);
        if (!pass) _failed++;
    }

    // Silence of any length: a header, and nothing but zeros after it.
    private static string A140Silence(string name, int seconds)
    {
        string file = Path.Combine(Gf.Paths.Root, name);
        const int rate = 8000;
        int bytes = rate * seconds * 2;
        using var writer = new BinaryWriter(File.Create(file));
        writer.Write("RIFF"u8); writer.Write(36 + bytes); writer.Write("WAVEfmt "u8); writer.Write(16);
        writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
        writer.Write("data"u8); writer.Write(bytes);
        writer.BaseStream.SetLength(44 + bytes);
        return file;
    }

    private static async Task A140Phase(FrmMain form)
    {
        Step("a140");
        T Part<T>(string field) where T : class => Field<T>(form, field)!;
        var page = Part<Panel>("_mediaPage");
        var strip = Part<Panel>("_mediaStrip");
        var bar = Part<MediaSlider>("_mediaBar");
        var volume = Part<MediaSlider>("_mediaVolume");
        var balance = Part<MediaSlider>("_mediaBalance");
        FrmLaunchMediaPlayer? Own() => Field<FrmLaunchMediaPlayer>(form, "_mediaPlayerWindow");
        FrmLaunchMediaPlayer? Live() => Gf.Show.Running ? Field<FrmLaunchShow>(form, "LiveShow")!.MediaPlayer : null;
        string Text(string label) => Part<Label>(label).Text;
        string Word(string key) => Axicultus.Localization.UiText.Get("FrmMain", key);
        int Sides(FrmLaunchMediaPlayer player)
        {
            ((IBasicAudio)Field<object>(Field<object>(player, "DShowPlayer")!, "basicAudio")!).get_Balance(out int level);
            return level;
        }
        string Seen() => $"page {(page.Visible ? "shown" : "hidden")}: '{Text("_mediaStatus")}' '{Text("_mediaFile")}' '{Text("_mediaTime")}' volume '{Text("_mediaVolumeText")}'; "
            + $"strip {(strip.Visible ? "shown" : "hidden")}: '{Text("_stripTitle")}' '{Text("_stripSource")}' '{Text("_stripStatus")}'";
        int Loud(FrmLaunchMediaPlayer player)
        {
            var clip = Field<object>(player, "DShowPlayer")!;
            if (Field<VlcClip>(clip, "vlc") is { } vlc) return Field<LibVLCSharp.Shared.MediaPlayer>(vlc, "player")!.Volume == 0 ? -10000 : 0;
            ((IBasicAudio)Field<object>(clip, "basicAudio")!).get_Volume(out int level);
            return level;
        }
        nint At(Control part, double share) => (nint)((int)(6 * part.DeviceDpi / 96.0 + share * (part.Width - 12 * part.DeviceDpi / 96.0)) | part.Height / 2 << 16);
        void Mouse(Control part, int message, double share = 0.5) => A140Send(part.Handle, message, message == 0x202 ? 0 : 1, At(part, share));
        void Drag(Control part, double share)
        {
            Mouse(part, 0x201, share);
            Mouse(part, 0x200, share);
            Mouse(part, 0x202, share);
        }
        async Task Press(string field)
        {
            var button = Part<Control>(field);
            nint focus = A140Focus();
            // A button counts a mouse press only when no other window lies over it: under the video on the output (this window may
            // be on that screen) the button is pressed as a screen reader does.
            if (A140WindowAt(button.PointToScreen(new Point(button.Width / 2, button.Height / 2))) == button.Handle)
            {
                Mouse(button, 0x201);
                Mouse(button, 0x202);
            }
            else
            {
                Log("A140", $"NOTE {field} is covered: pressed by its default action");
                button.AccessibilityObject.DoDefaultAction();
            }
            await Settle(250);
            nint now = A140Focus();
            // (a141, as in Axicultus: after a press on the page the keyboard is the preview's, after one on the strip the output's)
            if (!Part<Control>(field.StartsWith("_media") ? "flowLayoutPreviewLyrics" : "OutputInfo").ContainsFocus) A140Check(false, $"{field}: the keyboard went from {focus:X} ({Control.FromHandle(focus)?.Name}) to {now:X} ({Control.FromChildHandle(now)?.Name}); the active window is {Form.ActiveForm?.Name ?? "another program's"}");
        }
        async Task Choose(int row)
        {
            A135SelectNow(form, row);
            await Settle(700); // (a row's length is read once it has stayed chosen)
        }

        string tone = A140Silence("a140 four minutes.wav", 240), hour = A140Silence("a140 an hour.wav", 3723);
        if (!await ShowSongFolder(form, 1)) { A140Check(false, "a songs folder with a song"); return; }
        var song = Field<ListView>(form, "SongsList")!.Items.Cast<ListViewItem>().First(i => i.SubItems.Count > 1 && i.SubItems[1].Text.StartsWith('D'));
        // (52 volume, 54 a bit each for mute and repeat)
        ServiceListEntry[] rows = [new(song.SubItems[1].Text, song.Text, "", ""), new("M" + tone, "a140 sound", "", "52=30>54=0>"), new("M" + MediaStartMeter.Clip, "a140 video", "", "52=60>54=3>"),
            new("M" + hour, "a140 an hour", "", "52=40>54=0>"), new("M<<Capture>>1", "a140 camera", "", "54=0>"),
            new(song.SubItems[1].Text, song.Text, "", "50=3>55=1>"), new("M" + tone + ".gone", "a140 missing", "", "54=0>")];
        if (!await OpenOwnList(form, "99.a140", rows)) { A140Check(false, "the phase's list is open"); return; }
        try
        {
            // ---- shown for a media row on the Preview page only ----
            Step("a140 shown");
            Part<RadioButton>("IndradioButtonText").Checked = true;
            await Choose(0);
            A140Check(!page.Visible && !strip.Visible, "a song's row: no page, no strip: " + Seen());
            await Choose(1);
            A140Check(page.Visible && Text("_mediaFile") == tone && Text("_mediaStatus") == Word("MediaStateReady") && Text("_mediaTime") == "00:00 / 04:00", "a sound row that never played has its length: " + Seen());
            A140Check(bar.Enabled && Part<Control>("_mediaRewind").Enabled && volume.Enabled && volume.Value == 30 && Own() is not { InUse: true }, "not loaded: the bar is on, the volume is the row's 30, no player has it");
            await Choose(6);
            string[] stillOn = [.. Part<Control>("_mediaButtons").Controls.Cast<Control>().Append(bar).Where(part => part is ButtonBase or MediaSlider && part.Enabled).Select(part => part.Name)];
            A140Check(Text("_mediaStatus").Contains("a140 four minutes.wav.gone") && stillOn.Length == 0 && Own() is not { InUse: true }, $"a missing file's row says so when it is chosen, and has nothing to press ({string.Join(", ", stillOn)}): " + Seen());
            GalleryCrop(form, page, "a140-page-missing", "the media page of a file that is not there");
            await Choose(4);
            A140Check(!bar.Enabled && Part<Control>("_mediaPlay").Enabled && !Text("_mediaFile").Contains("<<"), $"a camera's row: its name, no bar; '{Text("_mediaCamera")}': " + Seen());
            GalleryCrop(form, page, "a140-page-camera", "the media page of a camera's row");
            await Choose(1);
            foreach (string other in new[] { "IndradioButtonFormat", "IndradioButtonInfo" })
            {
                Part<RadioButton>(other).Checked = true;
                Part<RadioButton>("IndradioButtonText").Checked = false;
                Call(form, "SetPreviewAreas");
                bool hidden = !page.Visible;
                Part<RadioButton>(other).Checked = false;
                Part<RadioButton>("IndradioButtonText").Checked = true;
                Call(form, "SetPreviewAreas");
                A140Check(hidden && page.Visible, $"{other}: no page over it, and the page again after it");
            }
            await Choose(1);

            // ---- the buttons on a sound ----
            Step("a140 sound");
            Drag(bar, 0.5);
            await Press("_mediaPlay");
            await Settle(700);
            var own = Own()!;
            A140Check(own.UnseenFile == tone && own.ClipPosition is >= 119 and <= 124, $"the bar set to the middle before the play: it starts there, {own.ClipPosition}");
            await Press("_mediaRestart");
            await Settle(2200);
            A140Check(own.UnseenFile == tone && own.Remote_ItemPlayingStatus() && Text("_mediaStatus") == Word("MediaStatePlaying") && own.ClipPosition >= 1 && bar.Value >= 1 && Text("_mediaTime").EndsWith(" / 04:00"), "play: " + Seen());
            GalleryCrop(form, page, "a140-page-sound", "the media page, a sound file plays");
            GalleryShot(form, "a140-window", "the main window with the media page");
            await Press("_mediaPlay");
            A140Check(own.ClipState == PlayState.Paused && Text("_mediaStatus") == Word("MediaStatePaused"), "pause: " + Seen());
            int at = own.ClipPosition;
            await Press("_mediaForward");
            A140Check(own.ClipPosition == at + 5 && own.ClipState == PlayState.Paused, $"fast forward 5 s, still paused: {at} -> {own.ClipPosition}");
            await Press("_mediaRewind");
            A140Check(own.ClipPosition == at, $"rewind 5 s: {own.ClipPosition}");
            await Press("_mediaMute");
            A140Check(own.ClipMuted && Loud(own) == -10000 && Part<CheckBox>("_mediaMute").Checked, $"mute: level {Loud(own)}");
            Mouse(volume, 0x201, 0.8);
            Mouse(volume, 0x202, 0.8);
            A140Check(own.ClipVolume is >= 78 and <= 82 && Loud(own) == -10000, $"the volume moved to {own.ClipVolume} does not end the mute: level {Loud(own)}");
            await Press("_mediaMute");
            int loud = Loud(own);
            Mouse(volume, 0x201, 0.8);
            Mouse(volume, 0x200, 0.5);
            int during = Loud(own), shown = own.ClipVolume;
            Mouse(volume, 0x202, 0.5);
            A140Check(loud > -350 && during is > -850 and < -650 && shown is >= 48 and <= 52, $"mute off, then the volume changes while it is dragged: {loud} -> {during} (volume {shown})");
            Drag(balance, 0);
            int left = Sides(own);
            await Settle(700);
            string leftText = Text("_mediaBalanceText");
            Drag(balance, 1);
            int right = Sides(own);
            await Settle(700);
            GalleryCrop(form, page, "a140-page-balance", "the media page, the balance at the right end");
            string rightText = Text("_mediaBalanceText");
            Drag(balance, 0.51);
            await Settle(700);
            A140Check((left, right, Sides(own), leftText, rightText, Text("_mediaBalanceText")) == (-10000, 10000, 0, "-100", "100", "0") && Loud(own) is > -850 and < -650, $"the balance while it is loaded: {left} '{leftText}', {right} '{rightText}', {Sides(own)} '{Text("_mediaBalanceText")}', the volume as it was");
            await Press("_mediaRepeat");
            A140Check(own.ClipRepeats && Part<CheckBox>("_mediaRepeat").Checked, "repeat");

            // ---- the bar ----
            Step("a140 bar");
            Mouse(bar, 0x201, 0.5);
            Mouse(bar, 0x202, 0.5);
            await Settle(250);
            A140Check(own.ClipPosition is >= 118 and <= 122 && own.ClipState == PlayState.Paused, $"a press on the track goes there, still paused: {own.ClipPosition}");
            await Press("_mediaPlay");
            await Settle(1500);
            Call(form, "RefreshMediaViews");
            double thumb = bar.Value / bar.Maximum;
            int from = own.ClipPosition;
            Mouse(bar, 0x201, thumb);
            await Settle(1300);
            Mouse(bar, 0x202, thumb);
            await Settle(100);
            A140Check(own.ClipPosition >= from + 1, $"the thumb pressed and let go without a move: the clip goes on, {from} -> {own.ClipPosition}");
            Call(form, "RefreshMediaViews");
            Mouse(bar, 0x201, bar.Value / bar.Maximum);
            Mouse(bar, 0x200, 0.7);
            await Settle(1300); // (two ticks: the thumb stays under the hand, the clip is where it was)
            double held = bar.Value;
            int still = own.ClipPosition;
            Mouse(bar, 0x200, 0.25);
            Mouse(bar, 0x202, 0.25);
            await Settle(100);
            A140Check(held is >= 166 and <= 170 && still < 140 && own.ClipPosition is >= 58 and <= 63 && own.ClipState == PlayState.Running, $"a drag: thumb held at {held:0}, clip at {still}, after the release {own.ClipPosition}, playing");

            // ---- low windows ----
            // The rows of controls at the narrowest and the widest pane.
            Step("a140 widths");
            var wanted = typeof(FrmMain).GetField("_settingsWanted", BindingFlags.Instance | BindingFlags.NonPublic)!;
            object? operators = wanted.GetValue(form); // (the width the operator dragged the panel to)
            foreach (bool narrow in new[] { true, false })
            {
                wanted.SetValue(form, narrow ? 1 : 900);
                Call(form, "FitSettingsPanel");
                await Settle(500);
                string end = narrow ? "narrowest" : "widest";
                GalleryCrop(form, page, "a140-page-" + end, $"the media page at its {end}, {page.Width} wide");
                var transport = new[] { "_mediaRewind", "_mediaPlay", "_mediaRestart", "_mediaStop", "_mediaForward" }.Select(Part<Control>).ToList();
                A140Check(transport.All(b => b.Top == transport[0].Top && b.Width == transport[0].Width) && transport[^1].Right <= Part<Control>("_mediaButtons").Width
                    && Part<Control>("_mediaMute").Top == Part<Control>("_mediaRepeat").Top && (volume.Left, volume.Right) == (balance.Left, balance.Right) && Part<Control>("_mediaBalanceText").Right <= Part<Control>("_mediaButtons").Width,
                    $"the {end} page ({page.Width} wide): five buttons of {transport[0].Width} in one row, both sliders {volume.Left}-{volume.Right}");
            }
            wanted.SetValue(form, operators);
            Call(form, "FitSettingsPanel");
            await Settle(300);

            Step("a140 low");
            var (state, bounds) = (form.WindowState, form.Bounds);
            form.WindowState = FormWindowState.Normal;
            Log("A140", $"NOTE the main window's own minimum size: {form.MinimumSize} (none: 480 high stands for it)");
            foreach (var size in new[] { new Size(1024, Math.Max(480, form.MinimumSize.Height)), new Size(1024, 640), new Size(1366, 768) })
            {
                form.Size = size;
                await Settle(500);
                var parts = page.Controls.Cast<Control>().Concat(Part<Control>("_mediaButtons").Controls.Cast<Control>()).ToList();
                bool wide = parts.All(part => part.Left >= 0 && part.Right <= part.Parent!.ClientSize.Width);
                int needed = page.DisplayRectangle.Height;
                GalleryCrop(form, page, $"a140-page-{form.Height}", $"the media page in a window {form.Width} x {form.Height}");
                nint focus = A140Focus();
                var before = (volume.Value, balance.Value, own.ClipVolume, own.ClipBalance);
                foreach (Control part in new Control[] { bar, volume, balance })
                    for (int i = 0; i < 10; i++) A140Send(part.Handle, 0x20A, -120 << 16, 0);
                await Settle(100);
                bool foot = page.ClientSize.Height > 0 && Part<Control>("_mediaCamera").Bottom <= page.ClientSize.Height;
                A140Check(wide && foot && before == (volume.Value, balance.Value, own.ClipVolume, own.ClipBalance) && A140Focus() == focus,
                    $"window {form.Width} x {form.Height}: the page has {page.ClientSize}, needs {needed}, {(page.VerticalScroll.Visible ? "scrolls" : "no scrolling")}; the wheel reaches the last line and changes no slider");
                if (page.VerticalScroll.Visible) GalleryCrop(form, page, $"a140-page-{form.Height}-end", "the same page scrolled to its end");
            }
            (form.Bounds, form.WindowState) = (bounds, state);
            await Settle(500);

            // ---- another row while it plays, and after the stop ----
            Step("a140 rows");
            await Choose(2);
            A140Check(Text("_mediaFile") == MediaStartMeter.Clip && own.Remote_ItemPlayingStatus() && own.ClipFile == tone, "another row chosen while it plays: the page is that row's, the clip plays on (a143): " + Seen());
            await Choose(1);
            A140Check(Text("_mediaFile") == tone && own.Remote_ItemPlayingStatus(), "its own row chosen again: the page is the clip's: " + Seen());
            await Press("_mediaRestart");
            A140Check(own.ClipPosition <= 1 && own.Remote_ItemPlayingStatus() && own.ClipVolume == shown, $"from the start: {own.ClipPosition}, volume {own.ClipVolume}");
            await Press("_mediaStop");
            await Choose(2);
            A140Check(!own.InUse && Text("_mediaFile") == MediaStartMeter.Clip && volume.Value == 60 && Part<CheckBox>("_mediaMute").Checked && Part<CheckBox>("_mediaRepeat").Checked, "stop: the page is the chosen row's, with its options: " + Seen());
            await Choose(1);
            A140Check(volume.Value == 30 && !Part<CheckBox>("_mediaRepeat").Checked, "the sound row chosen again has its own options again: " + Seen());
            await Choose(3);
            await Press("_mediaPlay");
            Mouse(bar, 0x201, 0.99);
            Mouse(bar, 0x202, 0.99);
            await Settle(700);
            A140Check(Text("_mediaTime").StartsWith("1:01:") && Text("_mediaTime").EndsWith(" / 1:02:03") && Part<StatusStrip>("statusStripMain").Items[2].Text!.Contains("a140 an hour"), "an hour and more: " + Seen());
            await Press("_mediaStop");

            // ---- the balance by channel: a quiet tone, the peaks of the speakers' device ----
            Step("a140 channels");
            string sine = A140Silence("a140 tone.wav", 1);
            const int rate = 44100, count = rate * 30;
            using (var b = new BinaryWriter(File.Create(sine)))
            {
                b.Write("RIFF"u8); b.Write(36 + count * 4); b.Write("WAVEfmt "u8); b.Write(16); b.Write((short)1); b.Write((short)2);
                b.Write(rate); b.Write(rate * 4); b.Write((short)4); b.Write((short)16); b.Write("data"u8); b.Write(count * 4);
                for (int i = 0; i < count * 2; i++) b.Write((short)(0.1 * short.MaxValue * Math.Sin(2 * Math.PI * 440 * (i / 2) / rate)));
            }
            Call(form, "PlaySoundRow", sine);
            own = Own()!;
            using (var devices = new MMDeviceEnumerator())
            {
                async Task<(float Left, float Right)> Peaks(int to)
                {
                    own.SetClipBalance(to);
                    await Settle(700);
                    using var speakers = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
                    var channels = speakers.AudioMeterInformation.PeakValues;
                    float one = 0, two = 0;
                    for (int n = 0; n < 40 && channels.Count >= 2; n++, await Task.Delay(20)) (one, two) = (Math.Max(one, channels[0]), Math.Max(two, channels[1]));
                    return (one, two);
                }
                try
                {
                    var centre = await Peaks(0);
                    if (centre.Left < 0.001) Log("A140", $"NOTE SKIPPED: the speakers' device shows no level by channel ({centre})");
                    else
                    {
                        foreach (int to in new[] { -5, -10, -20, -50, -100, 20 })
                        {
                            var (one, two) = await Peaks(to);
                            Log("A140", $"NOTE balance {to}: left {one:0.00000}, right {two:0.00000}; of the centre's {centre.Left:0.00000}: {one / centre.Left:P2} / {two / centre.Right:P2}");
                        }
                        var (l, r) = await Peaks(-100);
                        A140Check(l > centre.Left * 0.9 && r < l * 0.05, $"balance -100 is the left side alone: {l:0.00000} / {r:0.00000}");
                        (l, r) = await Peaks(100);
                        A140Check(r > centre.Right * 0.9 && l < r * 0.05, $"balance 100 is the right side alone: {l:0.00000} / {r:0.00000}");
                    }
                }
                catch (COMException error) { Log("A140", "NOTE SKIPPED: no speakers' device: " + error.Message); }
            }
            form.StopMediaPlayer();
            File.Delete(sine);

            var output = DisplayInfo.ResolveLaunchDisplays();
            if (!output.Enabled || !output.IsDual) { Log("A140", $"NOTE SKIPPED: the copy gives no dual-monitor output ({output}): the video and the show"); return; }

            // ---- a video, with no show ----
            Step("a140 video");
            await Choose(2);
            await Press("_mediaPlay");
            await Settle(1500);
            own = Own()!;
            A140Check(own.Visible && own.ClipFile == MediaStartMeter.Clip && own.ClipMuted && own.ClipVolume == 60 && own.ClipRepeats, "play on a video's row: on the output, with the row's options: " + Seen());
            await Press("_mediaPlay");
            A140Check(own.ClipState == PlayState.Paused, "pause: " + Seen());
            await Press("_mediaStop");
            A140Check(!own.Visible && !own.InUse && !strip.Visible && Text("_mediaStatus") == Word("MediaStateStopped"), "stop, as the key S: its window goes too (a141): " + Seen());
            await Choose(1);
            A140Check(volume.Enabled && Part<Control>("_mediaMute").Enabled && Part<Control>("_mediaPlay").Enabled, "no video is left loaded, another row does not wait: " + Seen());

            // ---- the show ----
            Step("a140 show");
            await Choose(2);
            form.CopyPreviewToOutput();
            await Settle(500);
            GoLiveMethod().Invoke(form, [true]);
            if (!await Until(() => Gf.Show.Running && Live() is { PlayingOrPaused: true }, 10_000)) { A140Check(false, "the show runs with the video: " + Seen()); return; }
            await Settle(1500);
            var live = Live()!;
            A140Check(strip.Visible && Text("_stripTitle") == Gf.LiveItem.Title && Text("_stripSource") == MediaStartMeter.Clip && Text("_stripStatus").StartsWith(Word("MediaStatePlaying") + " 0") && Text("_stripStatus").EndsWith(" | clip.mp4"), "the video is live: " + Seen());
            A140Check(live.ClipMuted && Loud(live) == -10000, $"it is muted as its row says: level {Loud(live)}");
            A140Check(strip.Bottom == strip.Parent!.ClientSize.Height && strip.Width == strip.Parent.ClientSize.Width && Part<Control>("flowLayoutOutputLyrics").Bottom <= strip.Top, $"the strip is at the area's foot {strip.Bounds} of {strip.Parent.ClientSize}, the lyrics over it {Part<Control>("flowLayoutOutputLyrics").Bounds}");
            GalleryCrop(form, strip, "a140-strip", "the media strip, a video is live");
            GalleryCrop(form, page, "a140-page-live", "the media page of the live video");
            await Press("_mediaPlay");
            A140Check(live.ClipState == PlayState.Paused && Text("_stripStatus").StartsWith(Word("MediaStatePaused")) && Text("_mediaStatus") == Word("MediaStatePaused"), "the page pauses the live video: " + Seen());
            await Press("_stripPlay");
            A140Check(live.ClipState == PlayState.Running, "the strip's button plays it: " + Seen());
            Call(form, "PlaySoundRow", tone); // (what a double click on the sound's row asks first; then it is Windows' player's, a141)
            await Settle(700);
            await Press("_stripPlay");
            A140Check(live.ClipState == PlayState.Paused && Own() is not { InUse: true }, "a sound's row while it plays: the app's own player leaves the audience's clip alone, the strip's button pauses it: " + Seen());
            await Press("_stripPlay");
            await Choose(1);
            A140Check(Text("_mediaFile") == tone && live.PlayingOrPaused, "another row chosen: nothing changes for the audience, the page is that row's (a143): " + Seen());
            live.StopAtStart(); // (the key S)
            await Settle(700);
            A140Check(Gf.Show.Running && Live() is { ClipState: PlayState.Stopped } && Text("_mediaFile") == tone && !volume.Enabled, "stop, as the key: the show runs on, the chosen row waits: " + Seen());
            await Press("_stripPlay");
            A140Check(live.ClipState == PlayState.Running && live.ClipPosition <= 1, "the strip's button plays the stopped live clip again: " + Seen());
            form.CopyPreviewToOutput();
            await Settle(1500);
            A140Check(Live() is { Visible: false, PlayingOrPaused: true } && Text("_stripSource") == tone, "the sound is live: " + Seen());
            await Press("_mediaStop");
            string stopped = Text("_stripStatus");
            await Press("_stripPlay");
            A140Check(Live() is { Visible: false, PlayingOrPaused: true } && stopped.StartsWith(Word("MediaStateStopped")) && Text("_stripStatus").StartsWith(Word("MediaStatePlaying")), $"a live sound stopped ('{stopped}') and played again by the strip: " + Seen());
            await Choose(0);
            form.CopyPreviewToOutput();
            await Settle(1500);
            A140Check(Gf.Show.Running && !strip.Visible, "a song is live: no strip: " + Seen());

            // ---- a video of the page over the live lyrics ----
            Step("a140 over the show");
            var screen = Gf.OutputScreen.Bounds;
            Bitmap Audience()
            {
                var picture = new Bitmap(screen.Width, screen.Height);
                using var g = Graphics.FromImage(picture);
                g.CopyFromScreen(screen.Location, Point.Empty, screen.Size);
                return picture;
            }
            static double Same(Bitmap one, Bitmap other)
            {
                int same = 0, all = 0;
                for (int y = 0; y < one.Height; y += 7)
                    for (int x = 0; x < one.Width; x += 7, all++)
                        if (one.GetPixel(x, y) == other.GetPixel(x, y)) same++;
                return (double)same / all;
            }
            using var lyrics = Audience();
            await Choose(2);
            await Press("_mediaPlay");
            await Settle(1000);
            own = Own()!;
            using (var over = Audience())
                A140Check(own.Visible && own.PlayingOrPaused && Same(lyrics, over) < 0.9, $"the page's video is over the lyrics: {Same(lyrics, over):0.000} of the picture is the same");
            await Press("_mediaStop");
            await Settle(500);
            using (var after = Audience())
            {
                A140Check(!own.Visible && Gf.Show.Running && Same(lyrics, after) == 1, $"stop: the lyrics are back on the output, {Same(lyrics, after):0.000} of the picture is the same: " + Seen());
                after.Save(Path.Combine(_galleryDir!, "a140-audience-after-stop.png"));
            }
            await Press("_mediaPlay");
            await Settle(700);
            if (own.ClipRepeats) await Press("_mediaRepeat");
            Drag(bar, 0.99);
            bool gone = await Until(() => !own.Visible, 10_000);
            await Settle(500);
            using (var after = Audience())
                A140Check(gone && Gf.Show.Running && Same(lyrics, after) == 1, $"the clip's end: the lyrics are back, {Same(lyrics, after):0.000} of the picture is the same: " + Seen());

            // ---- a camera ----
            Step("a140 camera");
            var cameras = CaptureDevices.List();
            await Choose(4);
            form.CopyPreviewToOutput();
            await Settle(3000);
            var slot = CaptureDevices.SlotDevices(cameras, Gf.MediaOutput.CaptureSlotPaths)[0];
            string name = slot is { } there ? CaptureDevices.DisplayName(cameras, there.Path) : CaptureDevices.UnknownName(1);
            Log("A140", $"NOTE cameras: {(cameras.Length == 0 ? "none" : string.Join(" | ", cameras.Select(c => c.Name)))}");
            // (a141, as in Axicultus: a sent camera waits, and the status line has the row's title; the device is named from its play on)
            string sent = Part<StatusStrip>("statusStripMain").Items[2].Text ?? "";
            A140Check(Text("_stripStatus") == Word("MediaStripReady") + " | " + name && sent.Contains(CaptureDevices.UnknownName(1)) && !sent.Contains("<<") && (cameras.Length == 0 || !sent.Contains(name)), $"the sent camera waits, status line '{sent}': " + Seen());
            await Press("_stripPlay");
            await Settle(3000);
            A140Check(strip.Visible && Text("_stripSource") == name && Text("_stripStatus").Contains(name) && !Seen().Contains("<<") && !bar.Enabled && Part<StatusStrip>("statusStripMain").Items[2].Text is { } line && line.Contains(name) && !line.Contains("<<")
                && Field<ListView>(form, "WorshipListItems")!.Items[4].Text == CaptureDevices.UnknownName(1), $"camera 1 is '{name}', status line '{Part<StatusStrip>("statusStripMain").Items[2].Text}': " + Seen());
            await Choose(5); // (as the options page makes it: a song with the camera under it)
            form.CopyPreviewToOutput();
            await Settle(1500);
            A140Check(strip.Visible && !page.Visible && Text("_stripTitle") == Gf.LiveItem.Title && Text("_stripSource") == name && !Seen().Contains("<<"), "a song with that camera: " + Seen());
            GalleryCrop(form, strip, "a140-strip-camera", "the media strip, a camera is live");
            await Choose(4);
            A140Check(Text("_mediaCamera").StartsWith(Word("LiveCamera") + " ") && !Text("_mediaCamera").Contains("<<"), $"the page's camera line: '{Text("_mediaCamera")}'");
        }
        finally
        {
            Step("a140 end");
            if (Gf.Show.Running) GoLiveMethod().Invoke(form, [false]);
            await Until(() => !Gf.Show.Running, 10_000);
            form.StopMediaPlayer();
            await Settle(1000);
        }
        Call(form, "RefreshMediaViews");
        A140Check(strip.Visible, "the show is off: the strip is the output area's item's (a141): " + Seen());
        foreach (string file in new[] { tone, hour }) File.Delete(file);
    }
}
