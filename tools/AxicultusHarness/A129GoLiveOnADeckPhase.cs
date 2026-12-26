using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Axicultus.Wpf;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

// a129: Go Live on a PowerPoint row while nothing is live. The pixels of the audience's screen are read from before the command
// until PowerPoint's own show stands there. The background is green and the text magenta for the run, so that "the background
// alone" and "a name in large letters" can be told from the slide. Copies of the first two decks of the copy's list are shown,
// so that "no picture made yet" is true for a new copy. Every setting is put back. Results are [A129] PASS/FAIL lines.
internal static partial class Program
{
    private static void A129(bool pass, string what) => Log("A129", (pass ? "PASS " : "FAIL ") + what);

    // Every 8th pixel of every 8th row of the output's screen.
    private sealed record ScreenSeen(long At, int[] Pixels, string App);

    private static int[] ReadScreen(Bitmap shot, Rectangle screen)
    {
        using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(screen.Location, System.Drawing.Point.Empty, screen.Size);
        var data = shot.LockBits(new Rectangle(System.Drawing.Point.Empty, shot.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try
        {
            var row = new int[shot.Width];
            var points = new List<int>(shot.Width * shot.Height / 64);
            for (int y = 4; y < shot.Height; y += 8)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                for (int x = 4; x < shot.Width; x += 8) points.Add(row[x] & 0xFFFFFF);
            }
            return [.. points];
        }
        finally { shot.UnlockBits(data); }
    }

    private static int[] Read(Rectangle screen)
    {
        using var shot = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppRgb);
        return ReadScreen(shot, screen);
    }

    private static (int R, int G, int B) Parts(int p) => (p >> 16, p >> 8 & 255, p & 255);
    private static bool IsBackground(int p) => Parts(p) is { R: < 40, G: > 215, B: < 40 };
    private static bool IsLetter(int p) => Parts(p) is { R: > 215, G: < 40, B: > 215 };
    private static bool Alike(int p, int q)
    {
        var (a, b) = (Parts(p), Parts(q));
        return Math.Abs(a.R - b.R) <= 40 && Math.Abs(a.G - b.G) <= 40 && Math.Abs(a.B - b.B) <= 40;
    }

    // Another picture than the one asked for is known by its pixels: the readings of the last look, and its last one.
    private static List<ScreenSeen> _a129Seen = [];
    // Without the lowest twentieth: the taskbar now and then lies over the output there (a question of its own, noted by A129Look).
    private static bool SamePicture(int[] a, int[] b) => a.Length == b.Length && a.Take(a.Length * 19 / 20).Where((p, i) => Alike(p, b[i])).Count() > 0.97 * (a.Length * 19 / 20);
    // How long the audience saw this picture during the last look (from its second reading: the first is the screen before it).
    private static long SeenFor(int[] picture) => Enumerable.Range(1, Math.Max(0, _a129Seen.Count - 2)).Where(i => SamePicture(_a129Seen[i].Pixels, picture)).Sum(i => _a129Seen[i + 1].At - _a129Seen[i].At);

    // The window's own opening may be read once ("OUTPUT READY" for a frame, the start of a Fade from it). One reading takes 55 to 65 ms,
    // so on a busy PC a flash shorter than that is now and then read twice. Such a step is done once more and fails when it is too long
    // again. Three readings are no accident: that fails at once (the libraries' 240 ms came once in a run of the app and never again).
    // extra: a Fade of 250 ms still looks like the background for its first 40 ms (IsBackground lets a colour be 40 of 255 off).
    private const int Opening = 90, TooLong = 150;
    private static async Task<(bool Ok, string Figures)> A129Short(string what, Func<Task<(long Worst, string Figures)>> look, Func<Task> before, int extra = 0)
    {
        await before();
        var first = await look();
        if (first.Worst <= Opening + extra || first.Worst > TooLong + extra) return (first.Worst <= Opening + extra, first.Figures);
        Log("A129", $"NOTE {what}: over {Opening + extra} ms ({first.Figures}), tried once more");
        await before();
        var second = await look();
        return (second.Worst <= Opening + extra, $"{first.Figures}; once more: {second.Figures}");
    }

    // command: what the operator does. pictureMade: the deck's preview is drawn, so its slide has to be the first picture.
    private static async Task<(long Slide, long Background, long Letters, long Show)> A129Look(string what, Rectangle screen, Func<Task> command, bool pictureMade, int limit = 30000)
    {
        Ctx("a129 " + what);
        var show = _sp.GetRequiredService<IPowerPointSlideShowControl>();
        int powerPoints = Process.GetProcessesByName("POWERPNT").Length;
        string before = $"PowerPoint processes {powerPoints}, its libraries {(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "PowerPointApi") ? "loaded" : "NOT LOADED")}, native show {show.HasOutputShow}, preview {_vm.PowerPoint.State} slide {_vm.PowerPoint.SlideNumber}/{_vm.PowerPoint.SlideCount}, output {(OutputWin() is null ? "closed" : "open")}";
        var watch = new Stopwatch();
        var sent = new List<string>();
        void Changed(object? sender, LiveSessionChangedEventArgs e) => sent.Add(FormattableString.Invariant($"{watch.ElapsedMilliseconds}:{e.Snapshot.State} slide {e.Snapshot.PptSlideNumber} {(e.Snapshot.CurrentItemPreviewSource is null ? "NO PICTURE" : "picture")}"));
        _vm.Session.SessionChanged += Changed;
        var seen = new List<ScreenSeen>();
        var stop = false;
        long shown = -1;
        OutputWindowViewModel? view = null;
        using var shot = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppRgb);
        seen.Add(new ScreenSeen(0, ReadScreen(shot, screen), ""));
        watch.Start();
        var reader = Task.Run(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                var at = watch.ElapsedMilliseconds;
                var pixels = ReadScreen(shot, screen);
                if (shown < 0 && show.HasOutputShow) shown = watch.ElapsedMilliseconds;
                var v = Volatile.Read(ref view);
                seen.Add(new ScreenSeen(at, pixels, v is null ? "" : $"{(v.ContentVisibility == Visibility.Visible ? "picture" : "")}{(v.DisplayTitleVisibility == Visibility.Visible ? "+\"" + v.DisplayTitle + "\"" : "")}"));
                Thread.Sleep(5);
            }
        });
        await command();
        long back = watch.ElapsedMilliseconds;
        while (watch.ElapsedMilliseconds < limit && !(show.HasOutputShow && _vm.Session.Current.CurrentItemPreviewSource is not null))
        {
            Volatile.Write(ref view, OutputWin()?.DataContext as OutputWindowViewModel);
            await Task.Delay(5);
        }
        await Idle(2500);
        Volatile.Write(ref stop, true);
        await reader;
        _vm.Session.SessionChanged -= Changed;
        _a129Seen = seen;

        var last = seen[^1].Pixels;
        double Share(ScreenSeen s, Func<int, int, bool> holds) => s.Pixels.Where((p, i) => holds(p, i)).Count() / (double)last.Length;
        string Kind(ScreenSeen s)
        {
            double slide = Share(s, (p, i) => Alike(p, last[i])), background = Share(s, (p, _) => IsBackground(p)), letters = Share(s, (p, _) => IsLetter(p));
            string name = letters > 0.0001 ? "+LETTERS" : ""; // (over the slide's picture too: the last reading may hold the name)
            return slide > 0.97 && name == "" ? "slide" : slide > 0.85 ? "slide" + name + "~" : background > 0.5 ? "BACKGROUND" + name : "other" + name;
        }
        var kinds = seen.Select(s => (s.At, Kind: Kind(s), s.App)).ToList();
        var line = new List<string>();
        foreach (var k in kinds) if (line.Count == 0 || !line[^1].EndsWith(":" + k.Kind + "[" + k.App + "]", StringComparison.Ordinal)) line.Add($"{k.At}:{k.Kind}[{k.App}]");
        // What stood there before the command is no fault of it: counted from the first reading that is another one.
        int changed = Math.Max(0, seen.FindIndex(s => Share(s, (p, i) => !Alike(p, seen[0].Pixels[i])) > 0.02));
        long Sum(Func<string, bool> of) => Enumerable.Range(changed, kinds.Count - 1 - changed).Where(i => of(kinds[i].Kind)).Sum(i => kinds[i + 1].At - kinds[i].At);
        long firstSlide = kinds.FirstOrDefault(k => k.Kind.StartsWith("slide", StringComparison.Ordinal)).At;
        long background = Sum(k => k.StartsWith("BACKGROUND", StringComparison.Ordinal)), letters = Sum(k => k.Contains("LETTERS", StringComparison.Ordinal));
        Log("A129", $"NOTE {what}: before: {before}; command back after {back} ms; session {string.Join(", ", sent)}; native show at {shown} ms; status \"{_vm.StatusText}\"");
        string windows = WindowsOver(screen);
        Log("A129", $"NOTE {what}: windows over the output's screen, top first: {windows}");
        if (windows.StartsWith("Shell_", StringComparison.Ordinal)) Log("A129", $"NOTE {what}: KNOWN, not judged here: the taskbar lies over the lower edge of the output");
        Log("A129", $"NOTE {what}: {kinds.Count} readings: {string.Join(" ", line)}");
        Log("A129", $"NOTE {what}: slide first seen at {firstSlide} ms, background alone {background} ms, letters {letters} ms");
        if (Environment.GetEnvironmentVariable("A129_SHOTS") is { Length: > 0 } shots)
        {
            string kind = "";
            foreach (var (s, k) in seen.Zip(kinds)) if (k.App.Length > 0 && (k.Kind + k.App) != kind)
            {
                kind = k.Kind + k.App;
                int width = (screen.Width + 3) / 8, height = s.Pixels.Length / width;
                using var small = new Bitmap(width, height);
                for (var i = 0; i < width * height; i++) small.SetPixel(i % width, i / width, Color.FromArgb(unchecked((int)0xFF000000) | s.Pixels[i]));
                small.Save(Path.Combine(shots, string.Concat($"{what} {s.At:0000} {k.Kind}.png".Where(c => !Path.GetInvalidFileNameChars().Contains(c)))));
            }
        }
        A129(!kinds.Any(k => k.App.Contains(".ppt", StringComparison.OrdinalIgnoreCase)), $"{what}: the output names no file");
        if (limit == 30000) A129(firstSlide > 0 || kinds.Count > 0 && kinds[0].Kind == "slide", $"{what}: the slide comes ({firstSlide} ms)");
        return (firstSlide, background, letters, shown);
    }

    private static async Task A129Phase()
    {
        Ctx("a129 prepare");
        // The app loads them while it is idle after its start, so that the first deck sent does not wait for them.
        A129(AppDomain.CurrentDomain.GetAssemblies().Any(a => a.GetName().Name == "PowerPointApi") && Process.GetProcessesByName("POWERPNT").Length == 0,
            $"PowerPoint's libraries are loaded and PowerPoint is not running ({Process.GetProcessesByName("POWERPNT").Length} of it, {_vm.Queue.Count} rows, selected {_vm.SelectedItem?.Kind ?? "none"})");
        var queue = _vm.Queue.ToList();
        var files = queue.Where(q => q.Kind.Contains("Power", StringComparison.OrdinalIgnoreCase) && File.Exists(q.ContentPath)).Select(q => q.ContentPath!).Distinct().Take(2).ToArray();
        if (files.Length < 2) { A129(false, "the copy's list has no two decks"); return; }
        string folder = Directory.CreateDirectory(Path.Combine(_work, "a129")).FullName;
        var (clip, sound) = A130Media(folder);
        int number = 0;
        LiveQueueItem NewDeck(int file)
        {
            string name = $"a129 deck {++number}{Path.GetExtension(files[file])}", path = Path.Combine(folder, name);
            File.Copy(files[file], path, overwrite: true);
            File.SetAttributes(path, FileAttributes.Normal);
            return new LiveQueueItem("a129-" + number, name, LiveItemKinds.PowerPoint) { ContentPath = path };
        }
        using var settings = new A124Settings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, "");
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, unchecked((int)0xFF00FF00));
        settings.Set(AxicultusSettingKeys.LyricsMonitorTextColorArgb, unchecked((int)0xFFFF00FF));
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorUseFadeTransition, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorTransitionDurationMs, 250);
        void Transition(string name)
        {
            settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, name);
            settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, name);
        }
        async Task Stop()
        {
            await Exec("StopLiveCommand", null, 2500);
            if (OutputWin() is not null && _vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
        }
        async Task Ready() { for (var i = 0; i < 150 && _vm.PowerPoint.State != PowerPointPreviewState.Ready; i++) await Idle(200); await Idle(500); }
        Task Do(string command) { Command(command)!.Execute(null); return Task.CompletedTask; }
        // before: the state the command is given in, made again for a second try. after: what must hold in every try.
        async Task Case(string what, Rectangle screen, Func<Task> before, Func<Task> command, bool pictureMade, Action? after = null, int limit = 30000, int extra = 0)
        {
            var (ok, figures) = await A129Short(what, async () =>
            {
                var (_, background, letters, _) = await A129Look(what, screen, command, pictureMade, limit);
                after?.Invoke();
                await Stop();
                return (Math.Max(letters, pictureMade ? background : 0), $"letters {letters} ms, background {background} ms");
            }, before, extra);
            A129(ok, $"{what}: no large letters{(pictureMade ? " and no background alone" : "")} before the slide ({figures})");
        }
        try
        {
            // The screen the output takes: opened once and closed again.
            await Exec("OpenOutputCommand", null, 1500);
            await Exec("CloseOutputCommand", null, 800);
            var display = _vm.SelectedOutputDisplay;
            var screen = System.Windows.Forms.Screen.AllScreens.FirstOrDefault(s => display is not null && s.DeviceName == display.Id)?.Bounds
                ?? System.Windows.Forms.Screen.AllScreens.First(s => !s.Primary).Bounds;
            Log("A129", $"NOTE output display {display?.Id} \"{display?.Name}\", screen {screen}");

            foreach (var panel in new[] { true, false })
            {
                string with = panel ? "(panel) " : "(no panel) ";
                settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, panel);
                Transition("None");
                LiveQueueItem deck = null!;
                await Case(with + "deck without pictures, Go Live at once", screen, () =>
                {
                    deck = NewDeck(0);
                    _vm.LoadQueue([deck]);
                    _vm.SelectedItem = _vm.Queue[0];
                    return Task.CompletedTask;
                }, () => Do("GoLiveCommand"), pictureMade: false);
                await Case(with + "deck with pictures, output closed", screen, Ready, () => Do("GoLiveCommand"), pictureMade: true);
                await Case(with + "deck with pictures, output opened before", screen, async () => { await Ready(); await Exec("OpenOutputCommand", null, 1500); }, () => Do("GoLiveCommand"), pictureMade: true);
                await Case(with + "deck with pictures, double click on the row", screen, Ready, () => Do("WorshipListDoubleClickCommand"), pictureMade: true);
                await Case(with + "deck with pictures, the output's own start (F9)", screen, Ready, () => Do("ToggleOutputLiveCommand"), pictureMade: true);
                Transition("Fade");
                await Case(with + "deck with pictures, Fade", screen, Ready, () => Do("GoLiveCommand"), pictureMade: true, extra: 40);
                Transition("None");
                var slide = new int[0];
                await Case(with + "the deck alone", screen, Ready, () => Do("GoLiveCommand"), pictureMade: true, () => slide = _a129Seen[^1].Pixels);

                // A clip that was played and stopped does not stay over the deck, nor over a song.
                var words = new LiveQueueItem("a129-words", "a129 words", LiveItemKinds.Song) { Lyrics = "[1]\na129 words\na129 words" };
                foreach (bool open in new[] { false, true })
                {
                    string what = with + "after a stopped clip, output " + (open ? "left open" : "closed again");
                    async Task Stopped(LiveQueueItem next)
                    {
                        _vm.LoadQueue([new LiveQueueItem("a129-video", "a129 clip.avi", LiveItemKinds.Media) { ContentPath = clip }, next]);
                        _vm.SelectedItem = _vm.Queue[0];
                        await Idle(600);
                        await Exec("CopyPreviewToOutputCommand", null, 600);
                        _vm.SelectedItem = _vm.Queue[1];
                        if (next == deck) await Ready(); else await Idle(600);
                        await Exec("PlayOutputMediaCommand", null, 1500);
                        var played = _vm.Media.State;
                        _vm.Media.StopCommand.Execute(null);
                        await Idle(600);
                        if (!open) await Exec("CloseOutputCommand", null, 800);
                        if (next == deck) await Ready();
                        A129(played == MediaPlaybackState.Playing && _vm.Media.State == MediaPlaybackState.Stopped && OutputWin() is null != open,
                            $"{what}: the clip was {played}, is {_vm.Media.State}, output {(OutputWin() is null ? "closed" : "open")}");
                    }
                    await Case(what, screen, () => Stopped(deck), () => Do("GoLiveCommand"), pictureMade: true,
                        () => A129(SamePicture(_a129Seen[^1].Pixels, slide), $"{what}: the deck's slide stands there at the end (media {_vm.Media.State}; {WindowsOver(screen)})"));
                    await Stopped(words);
                    await Exec("GoLiveCommand", null, 2000);
                    var song = Read(screen);
                    A129(song.Count(IsBackground) > 0.5 * song.Length && song.Any(IsLetter), $"{what}, a song: its words stand there at the end (media {_vm.Media.State})");
                    await Stop();
                }

                // A sound that was stopped covers nothing and is kept: Ctrl+M plays it again when the next item is live (a116).
                foreach (var next in new[] { words, deck })
                {
                    string what = $"{with}a stopped sound, then a {(next == deck ? "deck" : "song")} live";
                    var keys = _sp.GetRequiredService<ShortcutRegistry>();
                    _vm.LoadQueue([new LiveQueueItem("a129-song", "a129 song", LiveItemKinds.Song) { Lyrics = "[1]\na129 song" }, next,
                        new LiveQueueItem("a129-sound", "a129 sound.mp3", LiveItemKinds.Media) { ContentPath = sound }]);
                    _vm.SelectedItem = _vm.Queue[0];
                    await Idle(600);
                    await Exec("GoLiveCommand", null, 1500);
                    _vm.SelectedItem = _vm.Queue[2];
                    await Idle(600);
                    _vm.Media.PlayPauseCommand.Execute(null);
                    await Idle(1500);
                    _vm.SelectedItem = _vm.Queue[1];
                    if (next == deck) await Ready(); else await Idle(600);
                    var played = _vm.Media.State;
                    bool stopped = keys.TryHandle(System.Windows.Input.Key.M, System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift);
                    await Idle(600);
                    A129(played == MediaPlaybackState.Playing && stopped && !_vm.Media.IsPlayingOrPaused, $"{what}: it played on beside the song ({played}), Ctrl+Shift+M stopped it ({_vm.Media.State})");
                    await Exec("NextOutputItemCommand", null, next == deck ? 4000 : 1500);
                    var before = Read(screen);
                    A129(_vm.Session.Current.CurrentItemId == next.Id && (next != deck || SamePicture(before, slide)), $"{what}: it is on the audience's screen");
                    bool taken = keys.TryHandle(System.Windows.Input.Key.M, System.Windows.Input.ModifierKeys.Control);
                    await Idle(1500);
                    A129(taken && _vm.Media.State == MediaPlaybackState.Playing && string.Equals(_vm.Media.Source, sound, StringComparison.OrdinalIgnoreCase) && _vm.Media.Position > TimeSpan.Zero,
                        $"{what}: Ctrl+M plays the sound again (taken {taken}, {_vm.Media.State}, at {_vm.Media.Position})");
                    A129(SamePicture(Read(screen), before), $"{what}: the audience's screen stays as it was");
                    keys.TryHandle(System.Windows.Input.Key.M, System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift);
                    await Stop();
                    _vm.Media.Unload();
                }

                // A deck whose file is another one than its preview: the slide of the old file is not shown.
                foreach (var (command, open, gone) in new[] { ("WorshipListDoubleClickCommand", false, false), ("WorshipListDoubleClickCommand", true, false),
                             ("ToggleOutputLiveCommand", true, false), ("GoLiveCommand", false, false), ("WorshipListDoubleClickCommand", false, true), ("GoLiveCommand", false, true) })
                {
                    string what = $"{with}{(gone ? "file gone" : "saved")} since its preview, {command}, output {(open ? "open" : "closed")}";
                    await Case(what, screen, async () =>
                    {
                        var other = NewDeck(0);
                        _vm.LoadQueue([other]);
                        _vm.SelectedItem = _vm.Queue[0];
                        await Ready();
                        if (open) { await Exec("OpenOutputCommand", null, 1500); await Ready(); }
                        if (gone) File.Delete(other.ContentPath!);
                        else { File.Copy(files[1], other.ContentPath!, overwrite: true); File.SetLastWriteTimeUtc(other.ContentPath!, DateTime.UtcNow); }
                    }, () => Do(command), pictureMade: false, () =>
                    {
                        long old = SeenFor(slide);
                        A129(old == 0, $"{what}: the old file's slide is not shown ({old} ms)");
                        if (gone) A129(_a129Seen[^1].Pixels.Count(IsBackground) > 0.5 * _a129Seen[^1].Pixels.Length, $"{what}: the background alone");
                        else A129(!SamePicture(_a129Seen[^1].Pixels, slide), $"{what}: the new file's slide stands there at the end");
                    }, gone ? 5000 : 30000);
                }

                // "Show title on panel": the deck's name in the corner, none in the middle. This send opens the window too.
                settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, true);
                var (ok, figures) = await A129Short(with + "title on the panel", async () =>
                {
                    var (middle, names) = await A130Look(with + "deck, title on the panel", screen, () => Do("GoLiveCommand"), 3000);
                    A129(names == $"corner \"{deck.Title}\"", $"{with}title on the panel: the deck's name in the corner alone ({names})");
                    await Stop();
                    return (middle, $"letters {middle} ms");
                }, async () => { _vm.LoadQueue([deck]); _vm.SelectedItem = _vm.Queue[0]; await Ready(); });
                A129(ok, $"{with}title on the panel: no large letters in the middle ({figures})");
                settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, false);

                await Case(with + "from a live song to a deck", screen, async () =>
                {
                    _vm.LoadQueue([new LiveQueueItem("a129-song", "a129 song", LiveItemKinds.Song) { Lyrics = "[1]\na129 song\na129 song" }, NewDeck(1)]);
                    _vm.SelectedItem = _vm.Queue[1];
                    await Ready();
                    _vm.SelectedItem = _vm.Queue[0];
                    await Idle(500);
                    await Exec("GoLiveCommand", null, 2000);
                }, () => Do("NextOutputItemCommand"), pictureMade: true);
            }
        }
        finally
        {
            await Stop();
            _vm.LoadQueue(queue);
        }
    }
}
