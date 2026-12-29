// a078: the WPF app's pictures of the next item. The creed's thumbnails, slides of two to four lines, against the output
// window itself: no thumbnail loses a line (a band of pixel rows in the output picture that the thumbnail lacks; a mean over
// the whole picture hides one). A deck being read: never the last deck's slide beside its title. A video without a picture:
// no thumbnail. A slide that could not be drawn is drawn again. Compiles and runs on the code before a078 too, to be seen to
// fail there. Results are [A078] lines.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Axicultus.Wpf;
using Axicultus.Wpf.Shell;

namespace Harness;

internal static partial class Program
{
    private static void A078(bool pass, string what) => Log("A078", (pass ? "PASS " : "FAIL ") + what);

    private static async Task A078Pictures()
    {
        var queue = _vm.Queue.ToList();
        try
        {
            await A078CreedThumbnails();
            await A078DeckBeingRead();
            await A078NotDrawn();
            await A078Video();
        }
        finally
        {
            await Exec("StopLiveCommand", null, 1500);
            _vm.LoadQueue(queue);
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(800);
        }
    }

    private static async Task SlidesFilled()
    {
        var watch = Stopwatch.StartNew();
        while (_main.NextSlidesFillTime == null && watch.ElapsedMilliseconds < 60_000) await Idle(100);
        await Settle(400);
    }

    private static List<NextSlideThumb> SlideThumbs() => [.. ((ItemsControl)_main.FindName("nextSlides")).Items.OfType<NextSlideThumb>()];

    // The worst pixel row: its mean difference per colour (0-255). A cut line is a whole band of the text's colour missing.
    private static double WorstRow(BitmapSource a, BitmapSource b, out int at)
    {
        byte[] Pixels(BitmapSource s)
        {
            var bgra = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            var bytes = new byte[s.PixelWidth * s.PixelHeight * 4];
            bgra.CopyPixels(bytes, s.PixelWidth * 4, 0);
            return bytes;
        }
        at = -1;
        if (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight) return 255;
        byte[] x = Pixels(a), y = Pixels(b);
        double worst = 0;
        for (int row = 0; row < a.PixelHeight; row++)
        {
            long sum = 0;
            for (int i = row * a.PixelWidth * 4; i < (row + 1) * a.PixelWidth * 4; i += 4)
                for (int c = 0; c < 3; c++) sum += Math.Abs(x[i + c] - y[i + c]);
            double mean = (double)sum / (3 * a.PixelWidth);
            if (mean > worst) (worst, at) = (mean, row);
        }
        return worst;
    }

    private static async Task A078CreedThumbnails()
    {
        Ctx("a078 creed thumbnails");
        var row = _vm.Queue.FirstOrDefault(i => i.Title.Contains("사도신경"));
        if (row == null) { A078(false, "no row '사도신경' in the copy's worship list"); return; }
        await Exec("OpenOutputCommand", null, 2000);
        _vm.SelectedItem = row;
        await Settle(800);
        await Exec("WorshipListDoubleClickCommand", null, 2500);
        _vm.SelectedItem = row;
        await Settle(800);
        // (each of its slides drawn now, in order, not from the cache)
        MainField<IList>("_nextSlidesCache")!.Clear();
        typeof(MainWindow).GetField("_nextSlidesKey", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(_main, null);
        typeof(MainWindow).GetMethod("QueueNextSlidesRefresh", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_main, null);
        await Settle(300);
        await SlidesFilled();
        var scroll = (FrameworkElement)_main.FindName("nextSlidesScroll");
        SaveElementPicture(scroll, "a078-creed-thumbnails.png");
        SaveWindowPicture(_main, "a078-creed-main-window.png");
        var output = _app.Windows.OfType<OutputWindow>().FirstOrDefault(window => window.IsVisible);
        if (output == null) { A078(false, "no output window"); return; }
        var thumbs = SlideThumbs();
        var report = new List<string>();
        // The output at its own pixels, every slide: two runs are compared with each other.
        string folder = Path.Combine(_logDirectory, Path.GetFileNameWithoutExtension(((FileStream)_log.BaseStream).Name) + "-a078");
        Directory.CreateDirectory(folder);
        var dpi = VisualTreeHelper.GetDpi(output);
        int cut = 0, longest = 0;
        for (int page = 0; page < thumbs.Count; page++)
        {
            _vm.GoToOutputLyricsPageCommand.Execute(page);
            await Settle(1500); // (the fade)
            var model = (OutputWindowViewModel)output.DataContext;
            int lines = model.BodyText.ReplaceLineEndings("\n").Split('\n').Length;
            longest = Math.Max(longest, lines);
            if (thumbs[page].Image is not BitmapSource thumb) { cut++; report.Add($"{page + 1}: no picture"); continue; }
            var root = (FrameworkElement)output.Content;
            SavePng(Shrink(root, (int)Math.Round(root.ActualWidth * dpi.DpiScaleX), (int)Math.Round(root.ActualHeight * dpi.DpiScaleY)), Path.Combine(folder, $"creed-{page + 1}-output-full.png"));
            var shown = Shrink(root, thumb.PixelWidth, thumb.PixelHeight);
            double worst = WorstRow(shown, thumb, out int at);
            if (worst > A078RowLimit || _vm.Session.Current.CurrentLyricsPageIndex != page) cut++;
            report.Add($"{page + 1}: {lines} line(s), worst row {worst:0.0} at {at}/{thumb.PixelHeight}");
            if (page is 1 or 6 or 9)
            {
                SavePicture(thumb, $"a078-creed-{page + 1}-thumbnail.png");
                SavePicture(shown, $"a078-creed-{page + 1}-output.png");
            }
        }
        A078(thumbs.Count >= 10 && longest >= 4 && cut == 0,
            $"'{row.Title}': each of its {thumbs.Count} thumbnails is the output window's picture of that slide, every line of it ({cut} not; a pixel row off {A078RowLimit} at most): {string.Join("; ", report)}");
        await Exec("StopLiveCommand", null, 1500);
    }

    private const double A078RowLimit = 4; // (a078-base-wpf1: a whole slide 0.0, a cut one 16 or more)

    // Each picture the window draws from picking deck B until its slide is there.
    private static async Task A078DeckBeingRead()
    {
        Ctx("a078 deck being read");
        var decks = _vm.Queue.Where(i => LiveItemKindMatcher.IsPowerPoint(i.Kind) && File.Exists(i.ContentPath)).DistinctBy(i => i.ContentPath, StringComparer.OrdinalIgnoreCase).ToList();
        if (decks.Count < 2) { A078(false, $"two decks in the copy's worship list ({decks.Count})"); return; }
        var (a, b) = (decks[0], decks[^1]);
        var picture = (System.Windows.Shapes.Rectangle)((Border)_main.FindName("nextThumb")).Child;
        var title = (TextBlock)_main.FindName("nextTitle");
        bool Read(LiveQueueItem deck) => string.Equals(_vm.PowerPoint.LoadedContentPath, deck.ContentPath, StringComparison.OrdinalIgnoreCase) && _vm.PowerPoint.State == Axicultus.Wpf.Rendering.PowerPointPreviewState.Ready;
        async Task<bool> Wait(LiveQueueItem deck)
        {
            var watch = Stopwatch.StartNew();
            while (!Read(deck) && watch.ElapsedMilliseconds < 90_000) await Idle(100);
            return Read(deck);
        }
        _vm.SelectedItem = a;
        bool first = await Wait(a);
        await Settle(800);
        bool shownA = picture.IsVisible;
        SaveElementPicture((FrameworkElement)_main.FindName("nextStrip"), "a078-deck-a.png");
        var thumbsOfA = _vm.PowerPoint.Thumbnails.ToList();

        int frames = 0, wrong = 0, wrongThumbs = 0, wrongCount = 0;
        var position = (TextBlock)_main.FindName("nextPosition");
        var watched = Stopwatch.StartNew();
        _vm.SelectedItem = b;
        while (!Read(b) && watched.ElapsedMilliseconds < 90_000)
        {
            await _main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render); // (what this frame shows)
            if (Read(b)) break;
            frames++;
            if (picture.IsVisible) wrong++;
            if (position.Text.Length > 0) wrongCount++;
            if (((ItemsControl)_main.FindName("nextSlides")).Items.OfType<object>().Any(item => thumbsOfA.Contains(item))) wrongThumbs++;
            if (frames == 1) SaveElementPicture((FrameworkElement)_main.FindName("nextStrip"), "a078-deck-b-being-read.png");
            await Task.Delay(15);
        }
        long took = watched.ElapsedMilliseconds;
        bool titled = title.Text.Contains(b.Title);
        await Settle(800);
        bool shownB = picture.IsVisible && StripPictureShown(out _);
        SaveElementPicture((FrameworkElement)_main.FindName("nextStrip"), "a078-deck-b-read.png");
        if (first && shownA && frames == 0 && titled && shownB)
        {
            Log("A078", $"NOTE '{a.Title}' shown, then '{b.Title}' picked: read in {took} ms, faster than one frame: nothing to judge; its own picture then shown by itself");
            return;
        }
        A078(first && shownA && frames > 0 && wrong == 0 && wrongThumbs == 0 && wrongCount == 0 && titled && shownB,
            $"'{a.Title}' shown ({shownA}), then '{b.Title}' picked: read in {took} ms, {frames} frame(s) seen meanwhile, {wrong} with a picture in the strip beside its title, " +
            $"{wrongThumbs} with the last deck's thumbnails, {wrongCount} with its slide count; its own picture then shown by itself ({shownB})");
    }

    // A slide marked as not drawn (as the drawing's failure marks it): while the others are drawn, and in the cache.
    private static async Task A078NotDrawn()
    {
        Ctx("a078 slide not drawn");
        var row = _vm.Queue.FirstOrDefault(i => i.Title.Contains("사도신경"));
        var other = _vm.Queue.FirstOrDefault(i => !ReferenceEquals(i, row) && !LiveItemKindMatcher.IsPowerPoint(i.Kind) && !string.IsNullOrWhiteSpace(i.Lyrics));
        if (row == null || other == null) { A078(false, "two text rows in the copy's worship list"); return; }
        // (before a078 each failure left an empty picture of its own)
        var mark = typeof(MainWindow).GetField("NotDrawn", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) as ImageSource ?? new DrawingImage();
        _vm.SelectedItem = row;
        await Settle(800);
        await SlidesFilled();
        ImageSource?[]? Cached()
        {
            string key = MainField<string>("_nextSlidesKey")!;
            return MainField<List<(string Key, ImageSource?[] Pictures)>>("_nextSlidesCache")!.FirstOrDefault(entry => entry.Key == key).Pictures;
        }
        if (Cached() is not { Length: > 2 } pictures) { A078(false, "the creed's pictures are not in the cache"); return; }
        pictures[1] = mark;
        _vm.SelectedItem = other;
        await Settle(800);
        await SlidesFilled();
        _vm.SelectedItem = row;
        await Settle(800);
        await SlidesFilled();
        bool back = SlideThumbs().Count > 2 && SlideThumbs().All(thumb => thumb.Image is BitmapSource);

        // drawn anew, the first slide marked as soon as one is drawn
        MainField<IList>("_nextSlidesCache")!.Clear();
        typeof(MainWindow).GetField("_nextSlidesKey", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(_main, null);
        typeof(MainWindow).GetMethod("RefreshNextSlides", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(_main, null);
        bool marked = Cached() is { } fresh && (fresh[0] = mark) != null && _main.IsDrawingNextSlides;
        await SlidesFilled();
        bool round = SlideThumbs().Count > 2 && SlideThumbs().All(thumb => thumb.Image is BitmapSource);
        A078(back && marked && round, $"a slide that could not be drawn: drawn when its item is picked again ({back}), and after the others while they are drawn ({marked}, {round})");
    }

    private static async Task A078Video()
    {
        Ctx("a078 video without a picture");
        var song = _vm.Queue.First(i => !LiveItemKindMatcher.IsPowerPoint(i.Kind) && !string.IsNullOrWhiteSpace(i.Lyrics));
        var drawing = new WriteableBitmap(160, 90, 96, 96, PixelFormats.Bgra32, null);
        drawing.Freeze();
        _vm.LoadQueue([song, new LiveQueueItem("media:a078", "그림 없는 동영상", LiveItemKinds.Media), new LiveQueueItem("image:a078", "그림", "Image") { PreviewSource = drawing }]);
        await Settle(500);
        var picture = (System.Windows.Shapes.Rectangle)((Border)_main.FindName("nextThumb")).Child;
        _vm.SelectedItem = _vm.Queue[1];
        await Settle(1000);
        int video = SlideThumbs().Count;
        bool strip = picture.IsVisible;
        SaveWindowPicture(_main, "a078-video-main-window.png");
        SaveElementPicture((FrameworkElement)_main.FindName("nextSlidesScroll"), "a078-video-row.png");
        _vm.SelectedItem = _vm.Queue[2];
        await Settle(1000);
        int image = SlideThumbs().Count;
        A078(video == 0 && !strip && image == 1, $"a video without a picture has {video} thumbnail(s) (0) and no picture in the strip ({!strip}); an item with its own picture has {image} (1)");
    }
}
