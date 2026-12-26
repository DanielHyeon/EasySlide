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

    private static OfficePptSession.OutputShow? A133Show()
        => (OfficePptSession.OutputShow?)typeof(OfficePowerPointSlideShowControl).GetProperty("Output", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(_sp.GetRequiredService<IPowerPointSlideShowControl>());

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

    // What was seen from just before a command until ms after it, and which window had the keyboard.
    private static async Task<List<(long At, int[] Pixels, nint Front)>> A133Watch(Rectangle screen, Func<Task> command, int ms)
    {
        var seen = new List<(long, int[], nint)>();
        bool stop = false;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var reader = Task.Run(() => { while (!Volatile.Read(ref stop)) seen.Add((watch.ElapsedMilliseconds, A128Read(screen), GetForegroundWindow())); });
        await command();
        await Task.Delay(ms);
        Volatile.Write(ref stop, true);
        await reader;
        Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
        return seen;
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
            return new("a133-deck" + number, "a133 deck " + number, LiveItemKinds.PowerPoint) { ContentPath = file };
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
        void Keyboard(string what, List<(long At, int[] Pixels, nint Front)> seen)
        {
            var other = seen.Where(s => s.Front != operatorWindow).ToList();
            A133(other.Count == 0, $"{what}: the keyboard stays in the operator window ({seen.Count} readings{(other.Count == 0 ? "" : $", {other.Count} elsewhere from {other[0].At} ms: \"{Desktop.ReadWindowTitle(other[0].Front, 60)}\"")})");
        }
        double Green(int[] p) => p.Count(IsBackground) / (double)p.Length;
        // The longest time without a break in which the readings were such a picture.
        long Longest(List<(long At, int[] Pixels, nint Front)> seen, Func<int[], bool> of)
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

            // 1.7: a message for the audience is drawn by the output window, under the show. A question for the user, so a NOTE.
            var plain = A128Read(screen);
            _vm.OutputLiveMessage = "a133 message";
            await Exec("SendLiveMessageCommand", null, 1500);
            Log("A133", $"NOTE a live message over a deck: {A128Changed(A128Read(screen), plain):P1} of the screen changed; drawn by the output window: {(output.DataContext as OutputWindowViewModel)?.LyricsAlertVisibility} \"{(output.DataContext as OutputWindowViewModel)?.LyricsAlertText}\"; status \"{_vm.StatusText}\"");
            await Exec("ClearLiveMessageCommand", null, 800);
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

            // 1.5: the output on the operator's own monitor: not topmost.
            var own = System.Windows.Forms.Screen.FromHandle(operatorWindow).DeviceName;
            _vm.SelectedOutputDisplay = _vm.OutputDisplays.First(d => d.Id == own);
            await Exec("GoLiveCommand", null, 500);
            await Shown(deck2);
            A133(A133Show() is { Handle: not 0, Topmost: false } single && !OfficeLib.PowerPoint.IsTopMostWindow(single.Handle) && !OfficeLib.PowerPoint.IsTopMostWindow(A133Output()),
                $"output on the operator's monitor: nothing is topmost; {A133State()}");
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

    private static int A133TopmostShows()
    {
        int count = 0;
        Desktop.EnumWindows((h, _) => { if (Desktop.WindowHasClass(h, "screenClass", StringComparison.OrdinalIgnoreCase) && OfficeLib.PowerPoint.IsTopMostWindow(h)) count++; return true; }, 0);
        return count;
    }
}
