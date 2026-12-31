using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Axicultus.Wpf;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;

namespace Harness;

// a130: a live media row's title (its file's name) is not on the audience's screen, before it plays, while it plays, paused and
// stopped. The pixels of the screen are read with a green background and magenta text, as in a129. The rows of the other kinds go
// live too; what they show is a NOTE, but a song without words must have no title in the middle (a131).
// The clip and the sound file are made here (the clip is blue, the sound silent). No camera is opened: its row goes live and is not played. No PowerPoint and no Word is started. Results are [A130] PASS/FAIL lines.
internal static partial class Program
{
    private static void A130(bool pass, string what) => Log("A130", (pass ? "PASS " : "FAIL ") + what);

    private static (string Clip, string Sound) A130Media(string folder, bool halves = false) // halves: blue, then red from the middle on (a141)
    {
        string clip = Path.Combine(folder, "a130 clip.avi"), sound = Path.Combine(folder, "a130 sound.mp3");
        const int w = 160, h = 90, fps = 4, n = 120, size = w * h * 3;
        using (var b = new BinaryWriter(File.Create(clip)))
        {
            void Text(string t) => b.Write(Encoding.ASCII.GetBytes(t));
            void Ints(params int[] values) { foreach (int v in values) b.Write(v); }
            const int movi = 4 + n * (8 + size), stream = 4 + 8 + 56 + 8 + 40, header = 4 + 8 + 56 + 8 + stream;
            Text("RIFF"); Ints(4 + 8 + header + 8 + movi + 8 + 16 * n); Text("AVI LIST"); Ints(header); Text("hdrlavih");
            Ints(56, 1000000 / fps, size * fps, 0, 0x10, n, 0, 1, size, w, h, 0, 0, 0, 0);
            Text("LIST"); Ints(stream); Text("strlstrh"); Ints(56); Text("vidsDIB "); Ints(0, 0, 0, 1, fps, 0, n, size, -1, size, 0, w | h << 16);
            Text("strf"); Ints(40, 40, w, h, 1 | 24 << 16, 0, size, 0, 0, 0, 0);
            Text("LIST"); Ints(movi); Text("movi");
            var blue = new byte[size];
            var red = new byte[size];
            for (int i = 0; i < size; i += 3) blue[i] = red[i + 2] = 255;
            for (int i = 0; i < n; i++) { Text("00db"); Ints(size); b.Write(halves && i >= n / 2 ? red : blue); }
            Text("idx1"); Ints(16 * n);
            for (int i = 0; i < n; i++) { Text("00db"); Ints(0x10, 4 + i * (8 + size), size); }
        }
        using (var file = File.Create(sound))
            for (int i = 0; i < 1600; i++) // (40 s of empty MPEG-1 layer 3 frames)
            {
                file.Write([0xFF, 0xFB, 0x90, 0x64]);
                file.Write(new byte[413]);
            }
        return (clip, sound);
    }

    // The texts of the output that name the live item: in the middle, in the panel's corner, over the words.
    private static string A130Names(OutputWindowViewModel? v) => v is null ? "" : string.Join(" ", new[]
    {
        v.DisplayTitleVisibility == Visibility.Visible && v.DisplayTitle.Length > 0 ? $"middle \"{v.DisplayTitle}\"" : "",
        v.TitleOnPanelVisibility == Visibility.Visible ? $"corner \"{v.DisplayTitle}\"" : "",
        v.TitleHeadingVisibility == Visibility.Visible ? $"heading \"{v.DisplayTitle}\"" : "",
    }.Where(t => t.Length > 0));

    // The screen from before the step until ms after it: how long letters stood in its middle, and what the output names.
    private static async Task<(long Letters, string Names)> A130Look(string what, Rectangle screen, Func<Task> step, int ms = 1500)
    {
        Ctx("a130 " + what);
        var seen = new List<(long At, int Letters)>();
        var names = new List<string>();
        int columns = (screen.Width - 4 + 7) / 8, rows = (screen.Height - 4 + 7) / 8;
        var stop = false;
        var watch = Stopwatch.StartNew();
        using var shot = new Bitmap(screen.Width, screen.Height, PixelFormat.Format32bppRgb);
        int[] pixels = [];
        var reader = Task.Run(() =>
        {
            while (!Volatile.Read(ref stop))
            {
                long at = watch.ElapsedMilliseconds;
                pixels = ReadScreen(shot, screen);
                int letters = 0;
                for (int y = rows / 4; y < rows * 3 / 4; y++)
                    for (int x = columns / 8; x < columns * 7 / 8; x++) if (IsLetter(pixels[y * columns + x])) letters++;
                seen.Add((at, letters));
            }
        });
        void Name() { var n = A130Names(OutputWin()?.DataContext as OutputWindowViewModel); if (names.Count == 0 || names[^1] != n) names.Add(n); }
        await step();
        while (watch.ElapsedMilliseconds < ms) { Name(); await Task.Delay(5); }
        Volatile.Write(ref stop, true);
        await reader;
        Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
        // (the first reading is the screen before the step)
        long stood = Enumerable.Range(1, Math.Max(0, seen.Count - 2)).Where(i => seen[i].Letters > 0).Sum(i => seen[i + 1].At - seen[i].At);
        string all = string.Join(" | ", names.Select(n => n.Length == 0 ? "none" : n));
        Log("A130", $"NOTE {what}: letters in the middle {stood} of {seen[^1].At} ms ({seen.Count} readings, before {seen[0].Letters}, at the end {seen[^1].Letters} points); names: {all}; media {_vm.Media.State} {_vm.Media.MediaType}, live {_vm.Session.Current.State} {_vm.Session.Current.CurrentItemKind}, output {(OutputWin() is null ? "closed" : "open")}");
        using var small = new Bitmap(columns, rows);
        for (int i = 0; i < columns * rows; i++) small.SetPixel(i % columns, i / columns, Color.FromArgb(unchecked((int)0xFF000000) | pixels[i]));
        small.Save(Path.Combine(Directory.CreateDirectory(Path.Combine(_logDirectory, "a130")).FullName, string.Join('_', what.Split(Path.GetInvalidFileNameChars())) + ".png"));
        return (stood, all);
    }

    private static async Task A130Phase()
    {
        Ctx("a130 prepare");
        var queue = _vm.Queue.ToList();
        string folder = Directory.CreateDirectory(Path.Combine(_work, "a130")).FullName;
        var (clip, sound) = A130Media(folder);
        string gone = Path.Combine(folder, "gone ");
        string text = Path.Combine(folder, "a130 text.txt"), info = Path.Combine(folder, "a130 info.esi"), word = Path.Combine(folder, "a130 word.docx");
        foreach (var file in new[] { text, info, word }) File.WriteAllText(file, "a130 words");
        LiveQueueItem Media(string name, string source, string kind = LiveItemKinds.Media) => new("a130:" + name, name, kind) { ContentPath = source };
        LiveQueueItem Row(string id, string name, string kind, string words, string? file = null) => new(id, name, kind) { Lyrics = words, ContentPath = file };
        (string Kind, LiveQueueItem Row)[] media =
        [
            ("video", Media("a130 clip.avi", clip)),
            ("sound file", Media("a130 sound.mp3", sound)),
            ("camera row", Media("a130 camera", "<<Capture>>1")),
            ("camera kind", Media("a130 live camera", "<<Capture>>1", "Live Camera")),
        ];
        (string Kind, LiveQueueItem Row)[] others =
        [
            ("song", Row("a130:song", "a130 song", LiveItemKinds.Song, "[1]\na130 words")),
            ("song without words", Row("a130:song0", "a130 song 0", LiveItemKinds.Song, "")),
            ("Bible", Row("a130:bible", "a130 Bible 1:1", LiveItemKinds.Bible, "1 a130 words")),
            ("Bible without words", Row("a130:bible0", "a130 Bible 0", LiveItemKinds.Bible, "")),
            ("text file", Row("esw:T:" + text, "a130 text.txt", LiveItemKinds.Notice, "a130 words", text)),
            ("text file without words", Row("esw:T:" + text + "0", "a130 text 0.txt", LiveItemKinds.Notice, "", gone + "a130 text 0.txt")),
            ("info screen", Row("esw:I:" + info, "a130 info.esi", LiveItemKinds.Notice, "a130 words", info)),
            ("info screen without words", Row("esw:I:" + info + "0", "a130 info 0.esi", LiveItemKinds.Notice, "", gone + "a130 info 0.esi")),
            ("Word", Row("esw:W:" + word, "a130 word.docx", LiveItemKinds.Notice, "a130 words", word)),
            ("Word not read", Row("esw:W:" + word + "0", "a130 word 0.docx", LiveItemKinds.Notice, "", gone + "a130 word 0.docx")),
        ];
        using var settings = new A124Settings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundImagePath, "");
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundIsGradient, false);
        settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, unchecked((int)0xFF00FF00));
        settings.Set(AxicultusSettingKeys.LyricsMonitorTextColorArgb, unchecked((int)0xFFFF00FF));
        settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "None");
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, true);
        settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleHeading, true);
        Task Do(string command) { Command(command)!.Execute(null); return Task.CompletedTask; }
        Task Player(System.Windows.Input.ICommand command) { command.Execute(null); return Task.CompletedTask; }
        try
        {
            // corner: "Show title on panel" writes the title in the panel's corner, whatever the row is.
            foreach (var (panel, corner) in new[] { (true, true), (false, true), (true, false) })
            {
                string with = panel ? corner ? "(panel) " : "(panel, no title option) " : "(no panel) ";
                string Named(string title) => corner ? $"corner \"{title}\"" : "none";
                settings.Set(AxicultusSettingKeys.LyricsMonitorShowDisplayPanel, panel);
                settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, corner);
                settings.Set(AxicultusSettingKeys.LyricsMonitorShowTitleHeading, corner);
                // Live before each row: a row of a file that is gone, so that no letter is left over (a typed row's title is its words).
                var empty = Row("esw:T:a130-empty", "a130 empty", LiveItemKinds.Notice, "", gone + "a130 empty.txt");
                _vm.LoadQueue([empty, .. media.Select(m => m.Row), .. others.Select(o => o.Row)]);
                _vm.SelectedItem = _vm.Queue[0];
                await Settle(500);
                await Exec("GoLiveCommand", null, 2000);
                if (OutputWin() is not OutputWindow output) { A130(false, with + "no output window"); return; }
                GetWindowRect(new WindowInteropHelper(output).Handle, out Rect32 place);
                var screen = Rectangle.FromLTRB(place.Left, place.Top, place.Right, place.Bottom);

                foreach (var (kind, row) in media)
                {
                    async Task Check(string state, Func<Task> step)
                    {
                        var (letters, names) = await A130Look($"{with}{kind}, {state}", screen, step);
                        A130(letters == 0 && names == Named(row.Title), $"{with}{kind}, {state}: no name in the middle of the audience's screen ({letters} ms; {names})");
                    }
                    _vm.SelectedItem = _vm.Queue.First(q => q.Id == row.Id);
                    await Idle(600);
                    await Check("live", () => Do("GoLiveCommand"));
                    A130(_vm.Session.Current.CurrentItemId == row.Id && _vm.Session.Current.State == LiveState.Active && _vm.LiveBar.CurrentItemTitle == row.Title,
                        $"{with}{kind}: live, and the operator's bar names it \"{_vm.LiveBar.CurrentItemTitle}\"");
                    SaveWindowPicture(_main, $"a130\\operator {with}{kind}.png");
                    if (kind is "video" or "sound file")
                    {
                        A130(_vm.Media.State == MediaPlaybackState.Playing, $"{with}{kind}: it plays at once (a141): {_vm.Media.State}");
                        foreach (var (state, command, expected) in new[] { ("paused", _vm.Media.PlayPauseCommand, MediaPlaybackState.Paused),
                                     ("playing", _vm.Media.PlayPauseCommand, MediaPlaybackState.Playing), ("stopped", _vm.Media.StopCommand, MediaPlaybackState.Stopped) })
                        {
                            await Check(state, () => Player(command));
                            A130(_vm.Media.State == expected, $"{with}{kind}: it is {_vm.Media.State}");
                        }
                        A130(_vm.OutputMediaTitle == row.Title, $"{with}{kind}: the operator's output panel names it \"{_vm.OutputMediaTitle}\"");
                        await Check("a message over it", () => { _vm.Session.SetLyricsAlertMessage("1234"); return Task.CompletedTask; });
                        _vm.Session.SetLyricsAlertMessage("");
                    }
                    await Check("its player taken down", () => { _vm.Media.Unload(); return Task.CompletedTask; }); // (as another row's selection does)
                    _vm.SelectedItem = _vm.Queue[0];
                    await Idle(300);
                    await Exec("GoLiveCommand", null, 800);
                }
                foreach (var (kind, row) in others)
                {
                    _vm.SelectedItem = _vm.Queue.First(q => q.Id == row.Id);
                    await Idle(600);
                    var (letters, names) = await A130Look($"{with}{kind}", screen, () => Do("GoLiveCommand"));
                    if (kind == "song without words") // (a131)
                        A130(letters == 0 && names == Named(row.Title) && _vm.LiveBar.CurrentItemTitle == row.Title,
                            $"{with}{kind}: its title is in the operator's bar and where the option puts it, not in the middle ({letters} ms; {names})");
                    _vm.SelectedItem = _vm.Queue[0];
                    await Idle(300);
                    await Exec("GoLiveCommand", null, 800);
                }
                await A130Look(with + "notice sent at once", screen, () => { _vm.PublishNotice("a130 words"); return Task.CompletedTask; });
                await Exec("StopLiveCommand", null, 1500);
                if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);

                // Nothing live, the output closed: the send opens the window ("OUTPUT READY" may stand for a frame, as in a129).
                var (ok, figures) = await A129Short(with + "video, from nothing live", async () =>
                {
                    var (ready, named) = await A130Look(with + "video, from nothing live", screen, () => Do("GoLiveCommand"), 2500);
                    A130(!named.Contains("middle \"a130"), $"{with}video, from nothing live: the output has no name in its middle ({named})");
                    _vm.Media.Unload();
                    await Exec("StopLiveCommand", null, 1500);
                    if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
                    return (ready, $"letters {ready} ms");
                }, () => { _vm.SelectedItem = _vm.Queue[1]; return Idle(600); });
                A130(ok, $"{with}video, from nothing live: no large letters in the middle of the audience's screen ({figures})");
            }
        }
        finally
        {
            _vm.Media.Unload();
            await Exec("StopLiveCommand", null, 1500);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
            _vm.OutputItem = null;
            _vm.LoadQueue(queue);
        }
    }
}
