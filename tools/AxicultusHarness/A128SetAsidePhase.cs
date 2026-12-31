using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using Axicultus.Wpf;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

// a128j: a sent video that is paused or stopped is set aside while a song or a deck is live and never lies over it. A paused one
// shows its frame when its row is live again and goes on from there. Green background and yellow words: the clips are magenta, red
// and blue, so a title in the middle of a live video row is told from the picture. Starts PowerPoint (a copy of the list's first deck).
internal static partial class Program
{
    private static bool A128Yellow(int p) => (p >> 16) > 200 && (p >> 8 & 255) > 200 && (p & 255) < 60;

    private static async Task A128SetAsidePhase()
    {
        Ctx("a128j");
        var queue = _vm.Queue.ToList();
        var show = _sp.GetRequiredService<IPowerPointSlideShowControl>();
        var source = queue.FirstOrDefault(q => q.Kind.Contains("Power", StringComparison.OrdinalIgnoreCase) && File.Exists(q.ContentPath))?.ContentPath;
        if (source is null) { A128(false, "the copy's list has no deck"); return; }
        string file = Path.Combine(Directory.CreateDirectory(Path.Combine(_work, "a128j")).FullName, "a128 deck" + Path.GetExtension(source));
        File.Copy(source, file, overwrite: true);
        File.SetAttributes(file, FileAttributes.Normal);
        string h264 = Path.Combine(AppContext.BaseDirectory, "Media", "a128 h264.mp4");
        var (avi, other2, _) = A128Media();
        using var settings = new A124Settings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, "");
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, unchecked((int)0xFF008040));
        settings.Set(AxicultusSettingKeys.LyricsMonitorTextColorArgb, unchecked((int)0xFFFFFF00));
        settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "None");
        settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, "None");
        try
        {
            foreach (var (name, clip) in new[] { ("h264", h264), ("avi", avi) })
            {
                _vm.LoadQueue([new("a128:s", "a128 song", LiveItemKinds.Song) { Lyrics = "[1]\none\ntwo" }, A128Row("a128 video name", clip),
                    new("a128:d", "a128 deck", LiveItemKinds.PowerPoint) { ContentPath = file }, A128Row("a128 other video", other2)]);
                var (song, video, deck, video2) = (_vm.Queue[0], _vm.Queue[1], _vm.Queue[2], _vm.Queue[3]);
                async Task Select(LiveQueueItem row)
                {
                    _vm.SelectedItem = row;
                    await Settle(700);
                    for (int i = 0; row == deck && i < 150 && _vm.PowerPoint.State != PowerPointPreviewState.Ready; i++) await Idle(200);
                }
                // The row that is asked to be live is live, and a deck's own show stands there.
                async Task Arrived(LiveQueueItem row)
                {
                    for (int i = 0; i < 150 && !(_vm.Session.Current.CurrentItemId == row.Id && (row != deck || show.HasOutputShow)); i++) await Idle(100);
                    await Settle(row == deck ? 2500 : 1000);
                }
                async Task Send(LiveQueueItem row) { await Select(row); await Exec("GoLiveCommand", null, 300); await Arrived(row); }

                await Send(deck);
                if (OutputWin() is not OutputWindow output) { A128(false, "no output window"); return; }
                var screen = A128Place(output);
                double At() => A128Clock(output, out _).TotalSeconds;
                string Way() => A128Graph(output) is null ? "" : " (DirectShow)";
                var pictures = new Dictionary<LiveQueueItem, int[]> { [deck] = A128Read(screen) };
                await Send(song);
                pictures[song] = A128Read(screen);
                A128(pictures[song].Any(A128Yellow) && A128Changed(pictures[song], pictures[deck]) > 0.05, $"{name}: the song's words are yellow ({pictures[song].Count(A128Yellow)} points), the deck is another picture ({A128Changed(pictures[song], pictures[deck]):P0} differs)");

                foreach (bool paused in new[] { true, false })
                    foreach (var other in new[] { song, deck })
                    {
                        string with = $"{name}, {(paused ? "paused" : "stopped")}, {(other == deck ? "deck" : "song")}: ";
                        // Without the lowest twentieth: the taskbar now and then lies over the output there (known, not judged here).
                        double Off(int[] a, int[] b) => A128Changed(a[..(a.Length * 19 / 20)], b[..(b.Length * 19 / 20)]);
                        void Alone(string what)
                        {
                            var now = A128Read(screen);
                            double off = Off(pictures[other], now);
                            A128(_vm.Session.Current.CurrentItemId == other.Id && off <= 0.001, $"{with}{what}: {off:P1} differs from the {(other == deck ? "deck" : "song")} alone{(off > 0.001 ? A128Where(screen, pictures[other], now) : "")}, media {_vm.Media.State}, video on screen {_vm.IsVideoOnScreen}");
                            if (off > 0.001) A128Picture(screen, "a128j " + string.Join('_', (with + what).Split(Path.GetInvalidFileNameChars())));
                        }
                        void NoTitle(string what)
                        {
                            var now = A128Read(screen); // (nor here: the taskbar has yellow buttons)
                            int points = now[..(now.Length * 19 / 20)].Count(A128Yellow);
                            A128(points == 0, $"{with}{what}: no title in the picture ({points} yellow points)");
                            if (points > 0) A128Picture(screen, "a128j " + string.Join('_', (with + what).Split(Path.GetInvalidFileNameChars())));
                        }
                        async Task<(int[] Shot, double At)> Held()
                        {
                            await Send(video);
                            NoTitle("the video row live");
                            await Task.Delay(800); // (it plays since the send, a141)
                            if (paused) _vm.Media.PlayPauseCommand.Execute(null); else _vm.Media.StopCommand.Execute(null);
                            await Task.Delay(500);
                            NoTitle("held");
                            var shot = A128Read(screen);
                            int clip = shot.Count(p => (p >> 8 & 255) < 80 && Math.Max(p >> 16, p & 255) > 170);
                            A128(clip > shot.Length / 2 && _vm.Media.State == (paused ? MediaPlaybackState.Paused : MediaPlaybackState.Stopped), $"{with}the clip's picture stands there ({clip / (double)shot.Length:P0}), {_vm.Media.State} at {At():F2} s{Way()}");
                            return (shot, At());
                        }
                        void Back(string what, (int[] Shot, double At) held)
                        {
                            double off = Off(held.Shot, A128Read(screen));
                            A128(_vm.Session.Current.CurrentItemId == video.Id && off <= 0.001 && Math.Abs(At() - held.At) < 0.001,
                                $"{with}{what}: {off:P1} differs from the held picture, {_vm.Media.State} at {At():F2} s{Way()} (left at {held.At:F2} s)");
                        }
                        // The video row sent again, or reached with the output's keys: the clip goes on at once where it was left (a141).
                        async Task SentBack(string what, string command, double at)
                        {
                            double black = 0;
                            bool stop = false, seen = false;
                            int turns = 0; // (its colour changed: once can be another picture that stands, twice is a picture that moves)
                            char last = ' ';
                            var watch = Stopwatch.StartNew();
                            var reader = Task.Run(() =>
                            {
                                while (!Volatile.Read(ref stop))
                                {
                                    var now = A128Read(screen);
                                    seen |= now.Count(p => (p >> 8 & 255) < 80 && Math.Max(p >> 16, p & 255) > 170) > now.Length / 2;
                                    if (seen) black = Math.Max(black, A128Black(now));
                                    if (A128Clip(now[(screen.Height + 3) / 32 * ((screen.Width + 3) / 8) + (screen.Width + 3) / 32]) is not ' ' and var colour && colour != last) { if (last != ' ') turns++; last = colour; }
                                }
                            });
                            await Exec(command, null, 0);
                            while (_vm.Media.State != MediaPlaybackState.Playing && watch.ElapsedMilliseconds < 8000) await Task.Delay(2);
                            double from = watch.Elapsed.TotalSeconds;
                            await Task.Delay(1200);
                            double run = watch.Elapsed.TotalSeconds - from, place = At();
                            Volatile.Write(ref stop, true);
                            await reader;
                            A128(_vm.Session.Current.CurrentItemId == video.Id && _vm.Media.State == MediaPlaybackState.Playing && place > at + 0.2 && place < at + run + 0.5 && seen && turns > 1 && black < 0.001,
                                $"{with}{what}, it plays at once: from {at:F2} s, {run:F2} s later at {place:F2} s{Way()}, its picture {(seen ? turns > 1 ? "seen and moving" : $"seen, NOT moving ({turns} changes)" : "not seen")}, most black after it {black:P0}, {_vm.Media.State}");
                        }
                        async Task GoesOn(string what, double at)
                        {
                            double black = 0;
                            bool stop = false;
                            var watch = Stopwatch.StartNew();
                            var reader = Task.Run(() => { while (!Volatile.Read(ref stop)) black = Math.Max(black, A128Black(A128Read(screen))); });
                            bool taken = _vm.TryHandleMediaKey(Key.Space, false, false, false);
                            await Task.Delay(900);
                            double run = watch.Elapsed.TotalSeconds, now = At();
                            Volatile.Write(ref stop, true);
                            await reader;
                            A128(taken && _vm.Media.State == MediaPlaybackState.Playing && Math.Abs(now - at - run) < 0.25 && black < 0.001, $"{with}{what}, Space: from {at:F2} s, {run:F2} s later at {now:F2} s, most black {black:P0}");
                        }

                        // The user's plain sequence.
                        var held = await Held();
                        await Select(video2);
                        Back("another video selected", held);
                        await Select(other);
                        Back("another row selected", held);
                        await Send(other);
                        Alone("plain, sent");
                        await A128Same(screen, $"{with}plain, the video row selected", () => { _vm.SelectedItem = video; return Task.CompletedTask; }, 2500, fails: other != deck);
                        Alone("plain, the video row selected");
                        await SentBack("plain, back on the video", "GoLiveCommand", held.At);
                        NoTitle("plain, the video row live again");
                        _vm.Media.StopCommand.Execute(null);

                        // The same over a third row: two rows sent from the list.
                        held = await Held();
                        await Send(other);
                        Alone("third row, the first sent");
                        await Send(other == song ? deck : song);
                        await Select(video);
                        await SentBack("third row, back on the video", "GoLiveCommand", held.At);
                        NoTitle("third row, back on the video");
                        _vm.Media.StopCommand.Execute(null);

                        // Another video selected and played with the page's button while the live one stands still.
                        if (!paused && other == song)
                        {
                            held = await Held();
                            await Select(video2);
                            Back("another video selected before its play", held);
                            _vm.Media.PagePlayCommand.Execute(null);
                            await Task.Delay(1800);
                            A128(_vm.Media.State == MediaPlaybackState.Playing && _vm.Media.Source == other2 && A128Black(A128Read(screen)) < 0.001 && At() > 1 && await A128Moves(screen, 600),
                                $"{with}the selected video plays: {_vm.Media.State} {Path.GetFileName(_vm.Media.Source)} at {At():F2} s{Way()}, black {A128Black(A128Read(screen)):P0}");
                            _vm.Media.StopCommand.Execute(null);
                            await Task.Delay(300);
                        }

                        if (paused)
                        {
                            bool Clip() { var now = A128Read(screen); return now.Count(p => (p >> 8 & 255) < 80 && Math.Max(p >> 16, p & 255) > 170) > now.Length / 2; }
                            bool PlayerSeen() => System.Windows.Application.Current.Windows.Cast<System.Windows.Window>().Any(w => w.Title == "Axicultus Media Output" && w.IsVisible);

                            // Paused in the output monitor's own player and sent again: that player's window is down for the next item (J1).
                            await Send(video);
                            _vm.PlaySelectedWorshipMediaOnOutputCommand.Execute(null);
                            foreach (System.Windows.Window player in System.Windows.Application.Current.Windows) if (player.Title == "Axicultus Media Output") Keep.Add(player);
                            await Task.Delay(1500);
                            _vm.Media.PlayPauseCommand.Execute(null);
                            await Task.Delay(300);
                            A128(PlayerSeen() && Clip() && _vm.Media.State == MediaPlaybackState.Paused, $"{with}paused in the output monitor's player: its window {(PlayerSeen() ? "is seen" : "is not seen")}, {_vm.Media.State}");
                            await Exec("GoLiveCommand", null, 700);
                            await Exec(other == deck ? "NextOutputItemCommand" : "PreviousOutputItemCommand", null, 300);
                            await Arrived(other);
                            Alone("paused in the output monitor's player, sent again, the next item");
                            A128(!PlayerSeen(), $"{with}the player's window is down");

                            // It plays on over a notice and stands still there when it is paused (J2).
                            await Send(video);
                            _vm.PublishNotice("a128 notice");
                            await Task.Delay(700);
                            bool over = Clip();
                            _vm.TryHandleMediaKey(Key.Space, false, false, false);
                            await Task.Delay(700);
                            A128(over && Clip() && _vm.Media.State == MediaPlaybackState.Paused && _vm.IsVideoOnScreen, $"{with}playing over a notice: the clip's picture {(over ? "stands" : "does not stand")} there, paused {(Clip() ? "still there" : "gone")}, {_vm.Media.State}");
                            await GoesOn("paused over a notice", At());
                            _vm.Media.StopCommand.Execute(null);

                            // Another video selected while it stands still, and the output on the next item: play is the selected one's (J3).
                            await Held();
                            await Select(video2);
                            await Exec(other == deck ? "NextOutputItemCommand" : "PreviousOutputItemCommand", null, 300);
                            await Arrived(other);
                            Alone("another video selected, then the next item");
                            _vm.Media.PagePlayCommand.Execute(null);
                            await Task.Delay(1800);
                            A128(_vm.Media.State == MediaPlaybackState.Playing && _vm.Media.Source == other2 && Clip(), $"{with}the page's play button then: {_vm.Media.State} {Path.GetFileName(_vm.Media.Source)} at {At():F2} s{Way()}");
                            _vm.Media.StopCommand.Execute(null);
                            await Task.Delay(300);
                            Alone("the played video stopped");
                        }

                        // The output's own keys: there and back; for the song on through the deck too.
                        held = await Held();
                        string there = other == deck ? "NextOutputItemCommand" : "PreviousOutputItemCommand", back = other == deck ? "PreviousOutputItemCommand" : "NextOutputItemCommand";
                        await Exec(there, null, 300);
                        await Arrived(other);
                        Alone("keys, there");
                        await SentBack("keys, back", back, held.At);
                        NoTitle("keys, back");
                        if (other == song)
                        {
                            await Exec(there, null, 300);
                            await Arrived(other);
                            await Exec(back, null, 300);
                            await Arrived(video);
                            await Exec("NextOutputItemCommand", null, 300);
                            await Arrived(deck);
                            await Exec("PreviousOutputItemCommand", null, 300);
                            await Arrived(video);
                            var now = A128Read(screen);
                            A128(_vm.Media.State == MediaPlaybackState.Playing && now.Count(p => (p >> 8 & 255) < 80 && Math.Max(p >> 16, p & 255) > 170) > now.Length / 2, $"{with}keys, song, video, deck, video: it plays, {_vm.Media.State} at {At():F2} s{Way()}");
                        }
                        _vm.Media.StopCommand.Execute(null);

                        // Set aside and then another video is selected: it takes the player, and the live row stays as it is.
                        held = await Held();
                        await Exec(there, null, 300);
                        await Arrived(other);
                        await Select(video);
                        await Select(video2);
                        Alone("another video selected while set aside");
                        await Send(video);
                        NoTitle("let go, the video row live again");
                        // (Its clip was opened anew and sent: the first play, which can stand still.)
                        A128(_vm.Media.State == MediaPlaybackState.Playing && At() > 0.2 && await A128Moves(screen, 600), $"{with}let go, back on the video, it plays and moves: {Off(held.Shot, A128Read(screen)):P1} differs from the held picture, black {A128Black(A128Read(screen)):P0}, media {_vm.Media.State} at {At():F2} s{Way()}");
                        _vm.Media.StopCommand.Execute(null);
                        await Task.Delay(300);
                    }
                await Exec("StopLiveCommand", null, 2500);
            }
        }
        finally
        {
            _vm.Media.Unload();
            await Exec("StopLiveCommand", null, 1500);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
            _vm.OutputItem = null;
            _vm.LoadQueue(queue);
            await Settle(500);
        }
    }
}
