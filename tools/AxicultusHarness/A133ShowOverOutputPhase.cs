using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Interop;
using Axicultus.Wpf;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Interop;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;
using Desktop = Axicultus.Interop.DesktopWindows;

namespace Harness;

// a133: the order of PowerPoint's show window and the app's output window on the audience's screen, read from Windows, and what is
// seen there, read from the pixels (green background, magenta text, a blue and red clip). Copies of the first two decks of the
// copy's list are shown. Results are [A133] PASS/FAIL lines. The output is on the operator's own monitor for the last case.
internal static partial class Program
{
    private static void A133(bool pass, string what) => Log("A133", (pass ? "PASS " : "FAIL ") + what);

    private static OfficePptSession.OutputShow? A133Show(IPowerPointSlideShowControl? control = null)
        => (OfficePptSession.OutputShow?)typeof(OfficePowerPointSlideShowControl).GetProperty("Output", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(control ?? _sp.GetRequiredService<IPowerPointSlideShowControl>());

    // The output window's own picture of what is live, read while that window lies over the show for a moment. The app's next look
    // at the show (every 400 ms) puts the show on top again. (Before a133 the output window was over it all the time.)
    private static async Task<T> A133Own<T>(Func<T> read)
    {
        var put = typeof(OutputWindow).Assembly.GetType("Axicultus.Wpf.Platform.DesktopWindowPlacement")!.GetMethod("PutOver", BindingFlags.NonPublic | BindingFlags.Static);
        for (int i = 0; ; i++)
        {
            nint show = A133Show()?.Handle ?? 0, output = A133Output();
            put?.Invoke(null, [output, show]);
            await Task.Delay(100); // (the desktop is drawn)
            var picture = read();
            if (A133IsOver(output, show)) { await Idle(1500); return picture; }
            if (i == 20) throw new InvalidOperationException("the output window did not stay over the show");
        }
    }

    private static nint A133Output() => OutputWin() is { } window ? new WindowInteropHelper(window).Handle : 0;

    private static bool A133IsOver(nint window, nint other)
    {
        nint first = 0;
        Desktop.EnumWindows((h, _) => { if (h != window && h != other) return true; first = h; return false; }, 0);
        return window != 0 && first == window;
    }

    private static string A133State()
    {
        var show = A133Show();
        nint handle = show?.Handle ?? 0, output = A133Output(), front = GetForegroundWindow();
        return $"show 0x{handle:X} asked topmost {show?.Topmost}, is topmost {OfficeLib.PowerPoint.IsTopMostWindow(handle)}, over the output {A133IsOver(handle, output)}; output topmost {OfficeLib.PowerPoint.IsTopMostWindow(output)}; " +
            $"keyboard in {(front == new WindowInteropHelper(_main).Handle ? "the operator window" : $"0x{front:X} \"{Desktop.ReadWindowTitle(front, 60)}\"")}";
    }

    // What was seen from just before a command (times below 0) until ms after it, and which window had the keyboard.
    private static async Task<List<(long At, int[] Pixels, nint Front, bool ShowOver)>> A133Watch(Rectangle screen, Func<Task> command, int ms)
    {
        var seen = new List<(long, int[], nint, bool)>();
        var control = _sp.GetRequiredService<IPowerPointSlideShowControl>();
        nint output = A133Output();
        bool stop = false;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var reader = Task.Run(() => { while (!Volatile.Read(ref stop)) seen.Add((watch.ElapsedMilliseconds, A128Read(screen), GetForegroundWindow(), A133Show(control) is { Handle: not 0 } show && A133IsOver(show.Handle, output))); });
        await Task.Delay(150);
        long start = watch.ElapsedMilliseconds;
        await command();
        await Task.Delay(ms);
        Volatile.Write(ref stop, true);
        await reader;
        Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
        return [.. seen.Select(s => (s.Item1 - start, s.Item2, s.Item3, s.Item4))];
    }

    private static async Task A133Phase()
    {
        Ctx("a133");
        var queue = _vm.Queue.ToList();
        var files = queue.Where(q => q.Kind.Contains("Power", StringComparison.OrdinalIgnoreCase) && File.Exists(q.ContentPath)).Select(q => q.ContentPath!).Distinct().Take(2).ToArray();
        if (files.Length < 2) { A133(false, "the copy's list has no two decks"); return; }
        string folder = Directory.CreateDirectory(Path.Combine(_work, "a133")).FullName;
        LiveQueueItem Deck(int number)
        {
            string file = Path.Combine(folder, $"a133 deck {number}{Path.GetExtension(files[number])}");
            File.Copy(files[number], file, true);
            File.SetAttributes(file, FileAttributes.Normal);
            return new("a133-deck" + number, $"a133 deck {number}, a title as long as a reference alert", LiveItemKinds.PowerPoint) { ContentPath = file };
        }
        var operatorWindow = new WindowInteropHelper(_main).Handle;
        using var settings = new A124Settings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, "");
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, unchecked((int)0xFF00FF00));
        settings.Set(AxicultusSettingKeys.LyricsMonitorTextColorArgb, unchecked((int)0xFFFF00FF));
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "None");
        settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, "None");
        var first = _vm.SelectedOutputDisplay;

        void Over(string what) => A133(A133Show() is { Handle: not 0 } show && A133IsOver(show.Handle, A133Output()), $"{what}: the show is over the output window; {A133State()}");
        void Under(string what) => A133(A133Show() is not { Handle: not 0 } show || A133IsOver(A133Output(), show.Handle), $"{what}: the output window is over the show; {A133State()}");
        async Task Shown(LiveQueueItem deck)
        {
            for (int i = 0; i < 400 && !(A133Show() is { Handle: not 0 } show && string.Equals(show.Path, deck.ContentPath, StringComparison.OrdinalIgnoreCase)); i++) await Task.Delay(50);
            await Idle(1500);
        }
        async Task Select(LiveQueueItem row)
        {
            _vm.SelectedItem = row;
            await Idle(300);
            if (row.Kind == LiveItemKinds.PowerPoint) for (int i = 0; i < 150 && _vm.PowerPoint.State != PowerPointPreviewState.Ready; i++) await Idle(200);
            await Idle(400);
        }
        void Keyboard(string what, List<(long At, int[] Pixels, nint Front, bool ShowOver)> seen)
        {
            var other = seen.Where(s => s.Front != operatorWindow).ToList();
            A133(other.Count == 0, $"{what}: the keyboard stays in the operator window ({seen.Count} readings{(other.Count == 0 ? "" : $", {other.Count} elsewhere from {other[0].At} ms: \"{Desktop.ReadWindowTitle(other[0].Front, 60)}\"")})");
        }
        double Green(int[] p) => p.Count(IsBackground) / (double)p.Length;
        // The longest time without a break in which the readings were such a picture.
        long Longest(List<(long At, int[] Pixels, nint Front, bool ShowOver)> seen, Func<int[], bool> of)
        {
            long most = 0, from = -1;
            foreach (var s in seen) { if (!of(s.Pixels)) from = -1; else { if (from < 0) from = s.At; most = Math.Max(most, s.At - from); } }
            return most;
        }

        try
        {
            var (clip, _, _) = A128Media();
            var song = new LiveQueueItem("a133-song", "a133 song", LiveItemKinds.Song) { Lyrics = "[1]\na133 song\na133 song" };
            _vm.LoadQueue([song, Deck(0), Deck(1), A128Row("a133 video", clip)]);
            LiveQueueItem deck = _vm.Queue[1], deck2 = _vm.Queue[2], video = _vm.Queue[3];
            song = _vm.Queue[0];
            await Select(song);
            _main.Activate();
            await Exec("GoLiveCommand", null, 2500);
            if (OutputWin() is not OutputWindow output) { A133(false, "no output window"); return; }
            var screen = A128Place(output);
            var songSeen = A128Read(screen);
            A133(Green(songSeen) > 0.5 && songSeen.Any(IsLetter), $"the song is read on {screen}");

            // 1.2, 1.4, 1.6: from a song to a deck, a deck to a deck.
            await Select(deck);
            var seen = await A133Watch(screen, async () => { Command("GoLiveCommand")!.Execute(null); await Shown(deck); }, 1000);
            Over("song to deck");
            Keyboard("song to deck", seen);
            long bare = Longest(seen, p => Green(p) > 0.5 && !p.Any(IsLetter));
            A133(bare <= 90, $"song to deck: no bare background before the slide ({bare} ms)");
            var deckSeen = A128Read(screen);

            seen = await A133Watch(screen, async () => await Exec("NextOutputSlideCommand", null, 1500), 500);
            Over("slide step");
            Keyboard("slide step", seen);
            await Exec("PreviousOutputSlideCommand", null, 1500);
            var stepSeen = A128Read(screen);

            // 1.6: black, hide, clear.
            foreach (var (name, on, off) in new[] { ("Black", "ToggleOutputBlackCommand", "ToggleOutputBlackCommand"), ("Hide", "HideOutputCommand", "GoLiveCommand") })
            {
                seen = await A133Watch(screen, () => { Command(on)!.Execute(null); return Task.CompletedTask; }, 1500);
                long at = seen.FirstOrDefault(s => A128Changed(s.Pixels, stepSeen) > 0.5).At;
                A133(A128Black(seen[^1].Pixels) > 0.99, $"{name}: the audience's screen is black {A128Black(seen[^1].Pixels):P1} (first reading {at} ms)");
                A128Picture(screen, "a133 " + name);
                Under(name);
                Keyboard(name, seen);
                Command(off)!.Execute(null);
                await Idle(1800);
                Over(name + " taken off");
                A133(A128Changed(A128Read(screen), stepSeen) < 0.03, $"{name} taken off: the slide is back ({A128Changed(A128Read(screen), stepSeen):P1} differs, {_vm.Session.Current.State})");
            }
            seen = await A133Watch(screen, () => { Command("ToggleOutputClearCommand")!.Execute(null); return Task.CompletedTask; }, 1500);
            Over("Clear");
            A133(seen.All(s => A128Changed(s.Pixels, stepSeen) < 0.03), $"Clear: the deck stays on the screen (at most {seen.Max(s => A128Changed(s.Pixels, stepSeen)):P1} differs, {_vm.Session.Current.State})");
            seen = await A133Watch(screen, () => { Command("ToggleOutputBlackCommand")!.Execute(null); return Task.CompletedTask; }, 1500);
            bare = Longest(seen, p => Green(p) > 0.5);
            A133(A128Black(seen[^1].Pixels) > 0.99 && bare <= 90, $"Clear, then Black: black {A128Black(seen[^1].Pixels):P1}, bare background {bare} ms");
            await Exec("ToggleOutputBlackCommand", null, 1500);
            if (_vm.Session.Current.State != LiveState.Active) await Exec("ToggleOutputClearCommand", null, 1500);
            Over($"both taken off ({_vm.Session.Current.State})");

            // a141: a camera, playing or paused, is seen over the deck until it is switched off; then the slide is there without a new send.
            var ownDeck = await A133Own(() => A128Read(screen));
            var cameraImage = output.Scene.OutputCameraImage;
            // The points beside the camera's picture, or those it covers.
            int[] Part(int[] p, bool beside)
            {
                double scale = screen.Width / output.ActualWidth, half = cameraImage.ActualWidth * scale / 2, tall = cameraImage.ActualHeight * scale / 2;
                int wide = (screen.Width + 3) / 8;
                // (in the middle of the screen; not the points on its edge)
                double Off(int n) => Math.Max(Math.Abs(4 + n % wide * 8 - screen.Width / 2.0) - half, Math.Abs(4 + n / wide * 8 - screen.Height / 2.0) - tall);
                return p.Where((_, n) => beside ? Off(n) > 8 : Off(n) < -8).ToArray();
            }
            string Kind(int[] p, bool beside)
            {
                int[] here = Part(p, beside);
                return here.Length == 0 ? "none" : $"{here.Length} points, black {A128Black(here):P1}, the show's slide {1 - A128Changed(here, Part(stepSeen, beside)):P1}, the output window's own slide {1 - A128Changed(here, Part(ownDeck, beside)):P1}";
            }
            async Task<bool> CameraOver(string what, bool paused)
            {
                await Exec("ToggleOutputCameraCommand", null, 4000);
                for (int i = 0; i < 60 && cameraImage.Source is null; i++) await Idle(100);
                if (paused) { _vm.Media.PlayPauseCommand.Execute(null); await Idle(1000); }
                Under(what);
                bool picture = cameraImage.Source is not null;
                var now = A128Read(screen);
                if (picture) A133(A128Changed(now, stepSeen) > 0.3, $"{what}: the camera is seen, not the slide ({A128Changed(now, stepSeen):P1} differs, {_vm.Media.State})");
                else Log("A133", $"NOTE {what}: its picture is NOT CHECKED, no camera gives one ({_vm.Media.State}); {A128Changed(now, stepSeen):P1} of the slide differs, black {A128Black(now):P1}");
                if (!picture) return false;
                A128Picture(screen, "a133 " + what);
                Log("A133", $"NOTE {what}: camera \"{_vm.LiveCameraName}\", picture {(cameraImage.Source as System.Windows.Media.Imaging.BitmapSource)?.PixelWidth}x{(cameraImage.Source as System.Windows.Media.Imaging.BitmapSource)?.PixelHeight} shown {cameraImage.ActualWidth:F0}x{cameraImage.ActualHeight:F0} on {screen}; beside it: {Kind(now, true)}");
                cameraImage.MaxWidth = output.ActualHeight; // (as a camera whose picture is narrower than the screen)
                await Idle(500);
                A128Picture(screen, "a133 " + what + ", narrower");
                Log("A133", $"NOTE {what}: made narrower, {cameraImage.ActualWidth:F0}x{cameraImage.ActualHeight:F0}; beside it: {Kind(A128Read(screen), true)}");
                cameraImage.ClearValue(System.Windows.FrameworkElement.MaxWidthProperty);
                await Idle(300);
                cameraImage.Opacity = 0; // (what lies under it)
                await Idle(500);
                A128Picture(screen, "a133 " + what + ", under it");
                Log("A133", $"NOTE {what}: under it: {Kind(A128Read(screen), false)}");
                cameraImage.ClearValue(System.Windows.UIElement.OpacityProperty);
                await Idle(300);
                return true;
            }
            foreach (bool paused in new[] { false, true })
            {
                string what = "camera " + (paused ? "paused" : "playing") + " over the deck";
                await CameraOver(what, paused);
                await Exec("ToggleOutputCameraCommand", null, 1500);
                Over(what + ", switched off");
                A133(A128Changed(A128Read(screen), stepSeen) < 0.03, $"{what}, switched off: the slide is back ({A128Changed(A128Read(screen), stepSeen):P1} differs)");
            }
            await CameraOver("camera switched on again", false);
            await Select(song);
            await Exec("GoLiveCommand", null, 2500);
            Under("the next song under the camera");
            A133(_vm.IsOutputCameraOn && _vm.Session.Current.CurrentItemId == song.Id, $"the next song is live, the camera stays on ({_vm.Media.State})");
            if (cameraImage.Source is not null) A133(A128Changed(A128Read(screen), songSeen) > 0.3, $"the next song: the camera is seen, not the song ({A128Changed(A128Read(screen), songSeen):P1} differs)");
            await Exec("ToggleOutputCameraCommand", null, 1500);
            A133(A128Changed(A128Read(screen), songSeen) < 0.03, $"the camera switched off: the song is seen ({A128Changed(A128Read(screen), songSeen):P1} differs)");
            await Select(deck);
            await Exec("GoLiveCommand", null, 500);
            await Shown(deck);
            A133(A128Changed(A128Read(screen), stepSeen) < 0.03, $"the deck is live again ({A128Changed(A128Read(screen), stepSeen):P1} differs)");

            // 1.7: a message or an alert for the audience is drawn by the output window, so that window lies over the show while one is
            // up. "(as before a133)": what the audience sees is compared with the log of a run on the code before a133.
            var view = (OutputWindowViewModel)output.DataContext;
            settings.Set(AxicultusSettingKeys.ReferenceAlertDurationSeconds, 4);
            settings.Set(AxicultusSettingKeys.ReferenceAlertSource, 1); // (the item's title)
            settings.Set(AxicultusSettingKeys.ReferenceAlertUsePick, false);
            settings.Set(AxicultusSettingKeys.ReferenceAlertFlash, true); // (red in turn: its own colours are those of the slide's paper)
            async Task Slide(string command)
            {
                int from = _vm.Session.Current.PptSlideNumber;
                for (int i = 0; i < 8 && _vm.Session.Current.PptSlideNumber == from; i++) await Exec(command, null, 1500); // (a click animation is no new slide)
            }
            int one = _vm.Session.Current.PptSlideNumber;
            var show1 = A128Read(screen);
            var own1 = await A133Own(() => A128Read(screen));
            await Slide("NextOutputSlideCommand");
            int two = _vm.Session.Current.PptSlideNumber;
            var show2 = A128Read(screen);
            var own2 = await A133Own(() => A128Read(screen));
            await Slide("PreviousOutputSlideCommand");
            A133(two != one && !SamePicture(show1, show2) && !SamePicture(own1, own2), $"two slides that differ: {one} and {two}, {A128Changed(show1, show2):P1}; the output window's own pictures differ from the show's by {A128Changed(show1, own1):P1} and {A128Changed(show2, own2):P1}");
            string Seen(int[] p) => $"{A128Changed(p, own1):P1} of the output window's slide {one}, {A128Changed(p, own2):P1} of its slide {two}, black {A128Black(p):P1}, background {Green(p):P1}";
            void Message(string what, List<(long At, int[] Pixels, nint Front, bool ShowOver)> look, int[] own, bool flashes = false)
            {
                A128Picture(screen, "a133 " + what);
                Under(what);
                double changed = flashes ? look.Where(s => s.At > 200).Max(s => A128Changed(s.Pixels, own)) : A128Changed(look[^1].Pixels, own);
                A133(!look[^1].ShowOver && changed is > 0.005 and < 0.6 && Longest(look, p => Green(p) > 0.5) <= 90, $"{what}: it is seen over the slide ({changed:P1} of the screen, first at {look.FirstOrDefault(s => s.At > 0 && A128Changed(s.Pixels, own) > 0.005 && !s.ShowOver).At} ms); status \"{_vm.StatusText}\"");
                Keyboard(what, look);
            }
            // The show again: from when, and nothing but the slide (or the picture just before) on the way.
            void Back(string what, List<(long At, int[] Pixels, nint Front, bool ShowOver)> look, int[] show, int[] own)
            {
                int at = look.FindLastIndex(s => !s.ShowOver) + 1;
                int gone = look.FindIndex(s => !SamePicture(s.Pixels, look[0].Pixels) || A128Changed(s.Pixels, look[0].Pixels) > 0.004);
                var other = look.Where(s => !SamePicture(s.Pixels, look[0].Pixels) && !SamePicture(s.Pixels, show) && !SamePicture(s.Pixels, own)).ToList();
                Over(what);
                A133(at < look.Count && SamePicture(look[^1].Pixels, show) && other.Count == 0,
                    $"{what}: the show is on top from {(at < look.Count ? look[at].At : -1)} ms, the picture changed first at {(gone < 0 ? -1 : look[gone].At)} ms, {other.Count} readings of another picture{(other.Count == 0 ? "" : $" ({other[0].At} to {other[^1].At} ms)")}, slide {_vm.Session.Current.PptSlideNumber}; {A128Changed(look[^1].Pixels, show):P1} differs from the show before");
                Keyboard(what, look);
            }
            Task<List<(long At, int[] Pixels, nint Front, bool ShowOver)>> Do(Action act, int ms = 2000) => A133Watch(screen, () => { act(); return Task.CompletedTask; }, ms);
            void Run(string command) => Command(command)!.Execute(null);
            void Send() { _vm.OutputLiveMessage = "a133 message"; Run("SendLiveMessageCommand"); }
            void Alert(int seconds, bool parental = false) => _vm.Session.SetAudienceAlert(parental, new OutputAlert("a133 alert", false, false, false, DateTimeOffset.UtcNow.AddSeconds(seconds)));

            // a, c: up and gone, by hand and by its own time.
            Message("live message", await Do(Send, 4000), own1); // (it flashes first)
            Back("live message gone", await Do(() => Run("ClearLiveMessageCommand")), show1, own1);
            Message("reference alert (4 s)", await Do(() => Run("ToggleOutputReferenceAlertCommand"), 1500), own1, flashes: true);
            Back("reference alert gone by its own time", await Do(() => { }, 4000), show1, own1);
            await Exec("ToggleOutputReferenceAlertCommand", null, 1000);
            Back("reference alert switched off", await Do(() => Run("ToggleOutputReferenceAlertCommand")), show1, own1);
            Message("message alert (4 s)", await Do(() => Alert(4), 1500), own1);
            Back("message alert gone by its own time", await Do(() => { }, 4000), show1, own1);
            Message("parental alert", await Do(() => Alert(60, true), 1500), own1);
            Back("parental alert stopped", await Do(() => _vm.Session.SetAudienceAlert(true, null)), show1, own1);

            // d: a step. A live message goes with it (as before a133), an alert stays.
            await Do(Send, 4000);
            seen = await Do(() => Run("NextOutputSlideCommand"), 3000);
            for (int i = 0; i < 8 && _vm.Session.Current.PptSlideNumber != two; i++) seen = await Do(() => Run("NextOutputSlideCommand"), 3000);
            Log("A133", $"NOTE step under a live message: message visible after it {view.LyricsAlertVisibility}; {Seen(seen[^1].Pixels)}");
            Back("step under a live message", seen, show2, own2);
            await Slide("PreviousOutputSlideCommand");
            await Do(() => Alert(60));
            await Slide("NextOutputSlideCommand");
            var stepped = A128Read(screen);
            Under("step under an alert");
            A133(_vm.Session.Current.PptSlideNumber == two && A128Changed(stepped, own2) < A128Changed(stepped, own1) / 2, $"step under an alert: slide {_vm.Session.Current.PptSlideNumber} is seen, and the alert; {Seen(stepped)}");
            Back("that alert stopped", await Do(() => _vm.Session.SetAudienceAlert(false, null)), show2, own2);
            await Slide("PreviousOutputSlideCommand");

            // e: Black, Hide and Clear under a message, and a message sent under each.
            foreach (var (name, on, off) in new[] { ("Black", "ToggleOutputBlackCommand", "ToggleOutputBlackCommand"), ("Hide", "HideOutputCommand", "GoLiveCommand"), ("Clear", "ToggleOutputClearCommand", "ToggleOutputClearCommand") })
            {
                bool clear = name == "Clear";
                await Do(Send, 4000);
                Alert(120);
                await Idle(500);
                seen = await Do(() => Run(on));
                Log("A133", $"NOTE {name} under a message (as before a133): {Seen(seen[^1].Pixels)}");
                if (clear) Back($"{name} under a message", seen, show1, own1);
                else { Under($"{name} under a message"); A133(A128Black(seen[^1].Pixels) > 0.99, $"{name} under a message: black {A128Black(seen[^1].Pixels):P1}"); Keyboard($"{name} under a message", seen); }
                seen = await Do(Send, 1500);
                Log("A133", $"NOTE a message sent under {name} (as before a133): {Seen(seen[^1].Pixels)}; status \"{_vm.StatusText}\"");
                A133(clear ? SamePicture(seen[^1].Pixels, show1) : seen.All(s => A128Black(s.Pixels) > 0.99), $"a message sent under {name}: {(clear ? "the show stays" : "the screen stays black")}");
                seen = await Do(() => Run(off), 4000);
                Log("A133", $"NOTE {name} taken off with a message (as before a133): {Seen(seen[^1].Pixels)}; message {view.LyricsAlertVisibility}, alert {view.MessageAlert?.Text}");
                Message($"{name} taken off with a message", seen, own1);
                _vm.Session.SetAudienceAlert(false, null);
                Back($"the message under {name} gone", await Do(() => Run("ClearLiveMessageCommand")), show1, own1);
            }

            // g: another row while an alert is up.
            Alert(120);
            await Select(deck2);
            seen = await A133Watch(screen, async () => { Run("GoLiveCommand"); await Shown(deck2); }, 1000);
            Under("deck to deck under an alert");
            var under = seen[^1].Pixels;
            Keyboard("deck to deck under an alert", seen);
            seen = await Do(() => _vm.Session.SetAudienceAlert(false, null));
            Over("deck to deck under an alert, then stopped");
            var next2 = seen[^1].Pixels;
            var nextOwn = await A133Own(() => A128Read(screen));
            A133(!SamePicture(next2, show1) && A128Changed(under, nextOwn) is > 0.005 and < 0.3, $"deck to deck under an alert: the next deck's slide and the alert were seen ({A128Changed(under, nextOwn):P1} of its picture was the alert)");
            Alert(120);
            await Idle(800);
            await Select(song);
            seen = await Do(() => Run("GoLiveCommand"), 3000);
            A133(A133Show() is null && A133TopmostShows() == 0 && A128Changed(seen[^1].Pixels, songSeen) < 0.3 && Green(seen[^1].Pixels) > 0.5 && seen[^1].Pixels.Any(IsLetter),
                $"deck to song under an alert: the song and the alert are seen ({A128Changed(seen[^1].Pixels, songSeen):P1} differs from the song alone), show {A133Show()}, topmost show windows {A133TopmostShows()}");
            Keyboard("deck to song under an alert", seen);
            _vm.Session.SetAudienceAlert(false, null);
            await Select(deck);
            await Exec("GoLiveCommand", null, 500);
            await Shown(deck);
            Over("the first deck again, no alert");
            // A notice is a live item of its own.
            _vm.PublishNotice("a133 notice");
            await Idle(1500);
            Under("a notice over a deck");
            A133(Green(A128Read(screen)) > 0.5 && A128Read(screen).Any(IsLetter), $"a notice over a deck is seen ({_vm.Session.Current.CurrentItemKind})");
            _vm.SelectedItem = song;
            await Select(deck);
            await Exec("GoLiveCommand", null, 500);
            await Shown(deck);
            Over("the deck sent again after the notice");
            stepSeen = A128Read(screen);

            // 1.3: the output window is placed again, the deck is saved, a video over the slides ends.
            output.Topmost = false;
            output.ApplyPlacement(_sp.GetRequiredService<IOutputWindowService>().Current.Placement);
            await Idle(1000);
            Over("the output window placed again");

            var old = A133Show()!.Handle;
            File.Copy(files[1], deck.ContentPath!, true);
            File.SetLastWriteTimeUtc(deck.ContentPath!, DateTime.UtcNow);
            seen = await A133Watch(screen, async () => { for (int i = 0; i < 400 && A133Show()?.Handle == old; i++) await Task.Delay(50); }, 2500);
            A133(A133Show()?.Handle != old && A128Changed(A128Read(screen), stepSeen) > 0.03, $"the deck saved in PowerPoint: a new show window (0x{old:X} -> 0x{A133Show()?.Handle:X}) with the new slide");
            Over("the deck saved in PowerPoint");
            Keyboard("the deck saved in PowerPoint", seen);
            await Idle(4000); // (its new pictures are made)
            stepSeen = A128Read(screen);

            bool Clip(int[] p) => p.Count(c => (c >> 8 & 255) < 80 && Math.Max(c >> 16, c & 255) > 170) > p.Length / 2;
            _vm.SelectedItem = video;
            await Idle(1000);
            void Play()
            {
                Command("PlaySelectedWorshipMediaOnOutputCommand")!.Execute(null);
                foreach (System.Windows.Window player in System.Windows.Application.Current.Windows) if (player.Title == "Axicultus Media Output") Keep.Add(player); // (no dialog to close)
            }
            Play();
            await Idle(2500);
            A133(Clip(A128Read(screen)) && _vm.Media.IsOutputPlayerOverSlides, $"a video over the slides (own player window) is seen ({_vm.Media.State})");
            Over("under that player's window");
            _vm.Media.StopCommand.Execute(null);
            await Idle(1500);
            Over("the video over the slides stopped");
            A133(SamePicture(A128Read(screen), stepSeen), $"the video over the slides stopped: the slide is back ({A128Changed(A128Read(screen), stepSeen):P1} differs)");

            Log("A133", $"NOTE windows over the output's screen, top first: {WindowsOver(screen)}");

            // A second deck sent while that player runs does not cover the video.
            Play();
            await Idle(1500);
            await Select(deck2);
            bool still = _vm.Media.IsOutputPlayerOverSlides;
            await Exec("GoLiveCommand", null, 500);
            await Shown(deck2);
            A133(!_vm.Media.IsOutputPlayerOverSlides || Clip(A128Read(screen)), $"deck to deck under a playing video (player was over {still}, is {_vm.Media.IsOutputPlayerOverSlides}): the video is not covered");
            if (_vm.Media.IsPlayingOrPaused) _vm.Media.StopCommand.Execute(null);
            await Idle(1500);
            Over("deck to deck, no video left");

            // A clip played in the output window over a live deck, and its row sent live.
            _vm.SelectedItem = video;
            await Idle(800);
            _vm.Media.PagePlayCommand.Execute(null);
            await Idle(1800);
            A133(Clip(A128Read(screen)), $"a clip played in the output window over a live deck is seen ({_vm.Media.State}, player window {_vm.Media.IsOutputPlayerVisible})");
            _vm.Media.StopCommand.Execute(null);
            await Idle(1200);
            Over("that clip stopped");
            await Exec("GoLiveCommand", null, 1500);
            if (_vm.Media.State != MediaPlaybackState.Playing) { _vm.Media.PagePlayCommand.Execute(null); await Idle(1500); }
            A133(Clip(A128Read(screen)) && A133Show() is null, $"the video row live: the video is seen and the show is closed ({_vm.Media.State}, show {A133Show()})");
            _vm.Media.StopCommand.Execute(null);

            // 1.6: from a deck to a song: the show goes, no bare background and no old slide after the song came.
            await Select(deck2);
            await Exec("GoLiveCommand", null, 500);
            await Shown(deck2);
            Over("video row to deck");
            var last = A128Read(screen);
            await Select(song);
            seen = await A133Watch(screen, () => { Command("GoLiveCommand")!.Execute(null); return Task.CompletedTask; }, 2500);
            bool IsSong(int[] p) => A128Changed(p, songSeen) < 0.01;
            int came = seen.FindIndex(s => IsSong(s.Pixels));
            bare = Longest(seen, p => Green(p) > 0.5 && !p.Any(IsLetter));
            A133(came >= 0 && seen.Skip(came).All(s => IsSong(s.Pixels)) && bare <= 90, $"deck to song: the song comes ({(came < 0 ? -1 : seen[came].At)} ms) and stays, bare background {bare} ms, other pictures after it {(came < 0 ? -1 : seen.Skip(came).Count(s => !IsSong(s.Pixels)))}");
            A133(A133Show() is null, $"deck to song: the show is closed ({A133Show()})");
            Keyboard("deck to song", seen);

            // Nothing topmost is left when the show ends.
            await Select(deck2);
            await Exec("GoLiveCommand", null, 500);
            await Shown(deck2);
            Over("song to deck again");

            // The output leaves its own monitor during the deck (the operator picks another one, or the projector's display is gone):
            // the show must not stay over the windows there, also not after the next looks at it (every 400 ms).
            var own = System.Windows.Forms.Screen.FromHandle(operatorWindow).DeviceName;
            var away = _vm.OutputDisplays.First(d => d.Id == A133Screen(output));
            var before = A128Read(screen);
            async Task<(long Last, int Readings)> Topmost(int ms) // when a topmost show window was last seen
            {
                long last = -1;
                int readings = 0;
                for (var time = System.Diagnostics.Stopwatch.StartNew(); time.ElapsedMilliseconds < ms; readings++) { if (A133TopmostShows() > 0) last = time.ElapsedMilliseconds; await Task.Delay(20); }
                return (last, readings);
            }
            _vm.SelectedOutputDisplay = _vm.OutputDisplays.First(d => d.Id == own);
            var (topmost, count) = await Topmost(2500);
            A133(topmost < 400, $"the output moved to the operator's monitor during a deck: a topmost show window was last seen at {topmost} ms of 2500 ({count} readings); {A133State()}");
            Log("A133", $"NOTE there: status \"{_vm.StatusText}\"; the audience's monitor differs {A128Changed(A128Read(screen), before):P1} from before; its windows, top first: {WindowsOver(screen)}; the operator's monitor: {WindowsOver(System.Windows.Forms.Screen.FromHandle(operatorWindow).Bounds)}");
            nint moved = A133Show()!.Handle;
            A133(A133IsOver(operatorWindow, moved), "there the operator window is over the show");
            // Windows moves the windows of a display that is gone to one that is left; here the show is moved there by hand.
            var there = A128Place(output);
            Axicultus.Interop.DesktopPixels.Place(moved, there.Left, there.Top, there.Width, there.Height);
            (topmost, count) = await Topmost(1500);
            A133(topmost < 0 && A133IsOver(A133Output(), moved) && A133IsOver(operatorWindow, moved), $"the show moved there too: it lies under the output window and the operator window and is not topmost ({count} readings); {A133State()}");
            _vm.SelectedOutputDisplay = away;
            (topmost, count) = await Topmost(1500);
            A133(topmost < 400 && A133IsOver(A133Output(), operatorWindow) && A133IsOver(operatorWindow, moved), $"only the output is back: the show on the operator's monitor is not raised and lies under the operator window ({A133IsOver(operatorWindow, moved)}), last topmost at {topmost} ms; status \"{_vm.StatusText}\"; {A133State()}");
            Axicultus.Interop.DesktopPixels.Place(moved, screen.Left, screen.Top, screen.Width, screen.Height);
            await Idle(1500);
            Over("the show is back on the output's monitor too");
            A133(A128Place(output) == screen && SamePicture(A128Read(screen), before), $"the same slide is seen there ({A128Changed(A128Read(screen), before):P1} differs, output at {A128Place(output)})");
            _vm.SelectedOutputDisplay = _vm.OutputDisplays.First(d => d.Id == own);
            await Idle(1500);
            seen = await A133Watch(screen, () => { _vm.SelectedOutputDisplay = away; return Task.CompletedTask; }, 1500);
            Over("there and back again");
            int up = seen.FindLastIndex(s => !s.ShowOver) + 1;
            A133(up < seen.Count && !seen.Any(s => Green(s.Pixels) > 0.5), $"there and back again: the show is on top from {(up < seen.Count ? seen[up].At : -1)} ms, no bare background");
            Keyboard("there and back again", seen);

            // Until the next deck's show is up its slide is seen in the output window: not the old deck again, no bare background.
            File.Copy(files[0], deck.ContentPath!, true); // (it holds the second deck since it was saved above)
            File.SetLastWriteTimeUtc(deck.ContentPath!, DateTime.UtcNow);
            foreach (var (next, panel) in new[] { (deck, false), (deck2, true) })
            {
                string what = "deck to deck" + (panel ? " (panel)" : "");
                settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, panel);
                await Select(next);
                last = A128Read(screen);
                seen = await A133Watch(screen, async () => { Command("GoLiveCommand")!.Execute(null); await Task.Delay(200); A128Picture(screen, "a133 " + what); await Shown(next); }, 1000);
                came = seen.FindIndex(s => !SamePicture(s.Pixels, last));
                bare = Longest(seen, p => Green(p) > 0.5);
                A133(came >= 0 && !seen.Skip(came).Any(s => SamePicture(s.Pixels, last)) && bare <= 90, $"{what}: the old slide goes at {(came < 0 ? -1 : seen[came].At)} ms and does not come back, bare background {bare} ms");
                A128Picture(screen, "a133 " + what + ", its show");
                Over(what);
                Keyboard(what, seen);
            }
            var handle = A133Show()!.Handle;
            await Exec("StopLiveCommand", null, 3000);
            A133(!OfficeLib.PowerPoint.IsTopMostWindow(handle) && A133TopmostShows() == 0, $"the show ended: topmost PowerPoint show windows left {A133TopmostShows()}");
            if (OutputWin() is not null && _vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);

            // From the send to the show on top: with the output window open (after a song), and with one that this send opens.
            settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, false);
            foreach (bool open in new[] { true, false })
            {
                var times = new List<long>();
                for (int i = 0; i < 4; i++)
                {
                    if (open) { await Select(song); await Exec("GoLiveCommand", null, 1500); }
                    await Select(deck2);
                    var time = System.Diagnostics.Stopwatch.StartNew();
                    Command("GoLiveCommand")!.Execute(null);
                    while (time.ElapsedMilliseconds < 15000 && !(A133Show() is { Handle: not 0 } on && A133IsOver(on.Handle, A133Output()) && OfficeLib.PowerPoint.IsTopMostWindow(on.Handle))) await Task.Delay(5);
                    times.Add(time.ElapsedMilliseconds);
                    await Idle(1500);
                    if (open) continue;
                    await Exec("StopLiveCommand", null, 3000);
                    if (OutputWin() is not null && _vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
                }
                if (open) await Exec("StopLiveCommand", null, 3000);
                if (OutputWin() is not null && _vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
                A133(times.Max() < 15000, $"from the send to the show on top, output window {(open ? "open" : "opened by it")}: {string.Join(", ", times)} ms");
            }

            // 1.5: the output on the operator's own monitor: not topmost.
            _vm.SelectedOutputDisplay = _vm.OutputDisplays.First(d => d.Id == own);
            await Exec("GoLiveCommand", null, 500);
            await Shown(deck2);
            A133(A133Show() is { Handle: not 0, Topmost: false } single && !OfficeLib.PowerPoint.IsTopMostWindow(single.Handle) && !OfficeLib.PowerPoint.IsTopMostWindow(A133Output()),
                $"output on the operator's monitor: nothing is topmost; the show over the operator window {A133IsOver(A133Show()?.Handle ?? 0, operatorWindow)}; {A133State()}");
            await Exec("StopLiveCommand", null, 3000);
            if (OutputWin() is not null && _vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
        }
        finally
        {
            if (_vm.Session.Current.State != LiveState.Off) await Exec("StopLiveCommand", null, 3000);
            if (OutputWin() is not null && _vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
            if (first is not null) _vm.SelectedOutputDisplay = _vm.OutputDisplays.FirstOrDefault(d => d.Id == first.Id) ?? first;
            _vm.LoadQueue(queue);
        }
    }

    private static string A133Screen(OutputWindow output) => System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(output).Handle).DeviceName;

    private static int A133TopmostShows()
    {
        int count = 0;
        Desktop.EnumWindows((h, _) => { if (Desktop.WindowHasClass(h, "screenClass", StringComparison.OrdinalIgnoreCase) && OfficeLib.PowerPoint.IsTopMostWindow(h)) count++; return true; }, 0);
        return count;
    }
}
