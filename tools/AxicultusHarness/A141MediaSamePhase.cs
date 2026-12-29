using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Axicultus.Wpf;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

// a141: a video played with no output window opens one on the output monitor, shows itself in the output strip with no show, and
// takes the window with it (stop, Esc, its own end, a show that starts). Then the place set on the bar: a sent row stands on the
// picture of that place and plays on from there, once. The clip is blue in its first half and red in the second, and the colour is
// read from the monitor itself. (The operator's sound across a show: a126.) Results are [A141] PASS/FAIL/NOTE lines.
internal static partial class Program
{
    private static void A141(bool pass, string what) => Log("A141", (pass ? "PASS " : "FAIL ") + what);

    private static async Task A141Phase()
    {
        Ctx("a141 windows");
        var queue = _vm.Queue.ToList();
        var usual = _vm.SelectedOutputDisplay;
        var media = _vm.Media;
        var (avi, _) = A130Media(Directory.CreateDirectory(Path.Combine(_work, "a141")).FullName, halves: true);
        string h264 = Path.Combine(AppContext.BaseDirectory, "Media", "a128 h264.mp4");
        var keys = _sp.GetRequiredService<ShortcutRegistry>();
        var strip = (FrameworkElement)_main.FindName("ClassicOutputMediaSurface");
        using var settings = new A124Settings();
        settings.Set(AxicultusSettingKeys.DefaultMediaFormat, "");
        settings.Set(AxicultusSettingKeys.LyricsMonitorItemTransitionName, "None");
        settings.Set(AxicultusSettingKeys.LyricsMonitorSlideTransitionName, "None");

        OutputWindow? Shown() => _app.Windows.OfType<OutputWindow>().FirstOrDefault(w => w.IsVisible);
        // The middle of the output window, read from the screen.
        string Colour()
        {
            if (Shown() is not { } window) return "no window";
            var at = window.PointToScreen(new System.Windows.Point(window.ActualWidth / 2, window.ActualHeight / 2));
            using var shot = new Bitmap(1, 1);
            using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen((int)at.X, (int)at.Y, 0, 0, shot.Size);
            var c = shot.GetPixel(0, 0);
            return c.B > 180 && c.R < 80 ? "blue" : c.R > 180 && c.B < 80 ? "red" : c.R + c.G + c.B < 60 ? "black" : c.ToString();
        }
        string Now() => $"{media.State} {media.Position.TotalSeconds:0.0}/{media.Duration.TotalSeconds:0.0} s, window {(Shown() is null ? "none" : "open")} ({Colour()}), strip {strip.IsVisible} \"{_vm.OutputMediaTitle}\" \"{_vm.OutputMediaStatusText}\", show {_vm.IsShowRunning}, output item {_vm.OutputItem?.Title ?? "none"}";
        async Task<bool> Until(Func<bool> done, int ms = 4000)
        {
            for (int i = 0; i < ms / 100 && !done(); i++) await Idle(100);
            return done();
        }

        try
        {
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
            var audience = _vm.OutputDisplays.First(d => !d.IsPrimary);
            _vm.SelectedOutputDisplay = audience;
            LiveQueueItem Row(string id, string file) => new("a141:" + id, "a141 " + id, LiveItemKinds.Media) { ContentPath = file };
            _vm.LoadQueue([new("a141:song", "a141 song", LiveItemKinds.Song) { Lyrics = "one\n\ntwo" }, Row("video", avi), Row("h264", h264)]);
            var (song, video, film) = (_vm.Queue[0], _vm.Queue[1], _vm.Queue[2]);
            _vm.OutputItem = null;

            async Task Play(string how)
            {
                _vm.OutputItem = how == "strip" ? video : null;
                _vm.SelectedItem = song;
                await Settle(400);
                _vm.SelectedItem = video;
                await Settle(700);
                if (how == "strip") await Exec("PlayOutputMediaCommand", null, 200);
                else (how == "page" ? media.PagePlayCommand : media.PlayPauseCommand).Execute(null);
                bool seen = await Until(() => Colour() == "blue");
                await Idle(700);
                var placed = Shown() is { } w ? w.PointToScreen(new System.Windows.Point(w.ActualWidth / 2, w.ActualHeight / 2)) : default;
                var screen = System.Windows.Forms.Screen.AllScreens.First(s => !s.Primary).Bounds;
                A141(seen && media.State == MediaPlaybackState.Playing && screen.Contains((int)placed.X, (int)placed.Y) && Shown()!.WindowState != WindowState.Minimized
                    && strip.IsVisible && _vm.OutputMediaTitle == video.Title && !_vm.IsShowRunning && _vm.OutputItem == (how == "strip" ? video : null),
                    $"{how}: with no window and no show the video is seen on the output monitor: {Now()}");
            }

            foreach (var (how, end) in new[] { ("page", "stop"), ("tool row", "esc"), ("strip", "stop"), ("page", "own end"), ("strip", "esc while paused") })
            {
                Ctx($"a141 {how}, {end}");
                await Play(how);
                if (how == "page" && end == "stop") SaveWindowPicture(_main, "a141-strip-no-show.png");
                if (end == "esc while paused")
                {
                    await Exec("PlayOutputMediaCommand", null, 600);
                    A141(media.State == MediaPlaybackState.Paused && Colour() == "blue" && strip.IsVisible, "the strip's button pauses it, the picture stays: " + Now());
                }
                bool done = true;
                if (end == "stop") media.PageStopCommand.Execute(null);
                else if (end == "own end") { media.PagePositionSeconds = media.Duration.TotalSeconds - 1.5; await Until(() => media.State != MediaPlaybackState.Playing, 8000); }
                else done = keys.TryInvoke(MainCommandIds.EndShow);
                A141(done && await Until(() => Shown() is null) && !media.IsPlayingOrPaused && !_vm.AudienceOutputOn && strip.IsVisible == (how == "strip"),
                    $"{how}, {end}: the window is gone with the video: {Now()}");
            }

            Ctx("a141 a show starts");
            await Play("page");
            _vm.SelectedItem = song;
            await Settle(400);
            await Exec("GoLiveCommand", null, 1500);
            A141(_vm.IsShowRunning && !media.IsPlayingOrPaused && Shown() is not null && Colour() != "blue" && _vm.Session.Current.CurrentItemId == song.Id,
                "a show that starts ends the video and has the window: " + Now());
            await Exec("CloseOutputCommand", null, 1500);

            // The place set on the bar.
            foreach (var (row, open) in new[] { (video, false), (video, true), (film, false) })
            {
                string what = $"{row.Title}, output window {(open ? "open" : "closed")}";
                Ctx("a141 place, " + what);
                _vm.SelectedItem = song;
                await Settle(500);
                if (open) await Exec("GoLiveCommand", null, 1500);
                _vm.SelectedItem = row;
                bool bar = await Until(() => media.CanSeekPage, 8000);
                double place = row == film ? 2 : 20; // (the film is 6 s long and must not end here)
                media.PagePositionSeconds = place;
                A141(bar && Math.Abs(media.Position.TotalSeconds - place) < 0.1, $"{what}: the bar of the chosen row is on, set to {place} s: {Now()}");
                await Exec("GoLiveCommand", null, 2500);
                string standing = Colour();
                double stands = media.Position.TotalSeconds;
                if (Shown() is { } output) { Log("A141", "NOTE " + what + ": " + Now()); SaveWindowPicture(output, $"a141-place-{row.Title[5..]}-{(open ? "open" : "closed")}.png"); }
                A141(media.State == MediaPlaybackState.Ready && Math.Abs(stands - place) < 0.3 && (row == film || standing == "red"),
                    $"{what}: sent, it waits on the picture of that place ({standing}): {Now()}");
                keys.TryInvoke(MainCommandIds.OutputSpace);
                await Idle(1500);
                double from = media.Position.TotalSeconds;
                A141(media.State == MediaPlaybackState.Playing && from > place + 0.3 && from < place + 4 && (row == film || Colour() == "red"), $"{what}: Space plays it on from there: {Now()}");
                _vm.SelectedItem = row;
                await Exec("GoLiveCommand", null, 700);
                A141(media.State == MediaPlaybackState.Playing && media.Position.TotalSeconds > from, $"{what}: sent again while it plays, it keeps its place: {Now()}");
                media.StopCommand.Execute(null);
                await Idle(700);
                await Exec("GoLiveCommand", null, 1500);
                A141(media.Position.TotalSeconds < 0.05 && media.State != MediaPlaybackState.Playing, $"{what}: stopped and sent again, it is at its beginning ({media.Position.TotalMilliseconds:0.0} ms): {Now()}");
                await Exec("CloseOutputCommand", null, 1500);
            }
        }
        finally
        {
            media.Unload();
            await Exec("StopLiveCommand", null, 1500);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
            _vm.SelectedOutputDisplay = usual;
            _vm.OutputItem = null;
            _vm.LoadQueue(queue);
            await Settle(300);
        }
    }
}
