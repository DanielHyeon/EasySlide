// a066 (a065 mirror of the WinForms NextSlidesChecks; a073: always, no preview column): the next item's slides are
// thumbnails under the live picture, one row by default, two when the grip is dragged up (no more), one again dragged
// down; a double click on the grip toggles; saved. They behave as the preview column's thumbnails: a click picks the
// preview slide (highlighted), a double click does the same (nothing is sent). Checked: the rows and the grip (over the
// slides, the strip under them), the count and the highlight against the preview, each thumbnail the picture the
// preview draws for that slide, the thumbnails following the preview, how long a long chapter (Ps 119) takes to fill,
// and F11 while they are still drawn. a070: the targets (all in 1.5 s, those in view in 0.3 s, F11 waiting 50 ms at most
// while they are drawn) and the next row drawn ahead (filled 0.1 s after F11). Results are [LIVEVIEW] PASS/FAIL lines.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Axicultus.Wpf;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    // a076 (operator 2026-12-10): the strip's picture always shows, also with the slides and under the caption tab: the
    // preview's scene through its brush (not the live picture), with content (not one colour: the Axicultuss strip showed
    // its black back in a076-ss9); hidden only with no preview item.
    private static bool StripPictureShown(out string how)
    {
        var thumb = (FrameworkElement)_main.FindName("nextThumb");
        var scene = _main.FindName("ClassicPreviewScene");
        bool preview = thumb is Border { Child: System.Windows.Shapes.Rectangle { Fill: VisualBrush brush } } && ReferenceEquals(brush.Visual, scene);
        if (_vm.PreviewPanelItem == null) { how = $"no preview item, picture {thumb.Visibility}"; return thumb.Visibility == Visibility.Hidden; }
        bool content = false;
        string pixels = "not drawn";
        if (thumb.IsVisible && thumb.ActualWidth >= 1 && thumb.ActualHeight >= 1)
        {
            // a077: and it is the scene whole, at the strip's size (it was a few pixels of it in a black box: content, yes)
            BitmapSource shown = AsWindowShowsIt(thumb);
            // (4:3: narrower than the box, in its middle)
            int wide = Math.Min(shown.PixelWidth, (int)Math.Round(shown.PixelHeight * 960 / _vm.SampleScreenHeight));
            shown = new CroppedBitmap(shown, new Int32Rect((shown.PixelWidth - wide) / 2, 0, wide, shown.PixelHeight));
            double off = PictureDifference(Shrink((FrameworkElement)scene, shown.PixelWidth, shown.PixelHeight), shown);
            content = HasContent(shown, out pixels) && off <= 15;
            pixels += $", {off:0.0} off the scene";
        }
        how = $"picture shown {thumb.IsVisible}, the preview's scene {preview}, content {content} ({pixels})";
        return thumb.IsVisible && preview && content;
    }

    // An element's pixels as the window draws it: the window's content rendered whole and cut to the element. (Shrink, a
    // VisualBrush of the element, drew the strip's own VisualBrush of the off-screen scene black: a076-wpf4.)
    private static BitmapSource AsWindowShowsIt(FrameworkElement element)
    {
        var root = (FrameworkElement)_main.Content;
        var dpi = VisualTreeHelper.GetDpi(_main);
        Vector shift = VisualTreeHelper.GetOffset(root);
        var whole = new RenderTargetBitmap((int)Math.Ceiling((root.ActualWidth + shift.X) * dpi.DpiScaleX), (int)Math.Ceiling((root.ActualHeight + shift.Y) * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        whole.Render(root);
        // (the render keeps the root's own offset in its parent: its margin)
        Rect at = element.TransformToAncestor(root).TransformBounds(new Rect(element.RenderSize));
        at.Offset(shift);
        int x = Math.Clamp((int)(at.X * dpi.DpiScaleX), 0, whole.PixelWidth - 1), y = Math.Clamp((int)(at.Y * dpi.DpiScaleY), 0, whole.PixelHeight - 1);
        int width = Math.Clamp((int)(at.Width * dpi.DpiScaleX), 1, whole.PixelWidth - x), height = Math.Clamp((int)(at.Height * dpi.DpiScaleY), 1, whole.PixelHeight - y);
        return new CroppedBitmap(whole, new Int32Rect(x, y, width, height));
    }

    // A picture with content: at least 0.5 % of its pixels away from its most common colour (channels in steps of 16). A
    // solid black (the strip's back) and a solid fill fail (StripPictureCheckFailsUniform).
    private static bool HasContent(BitmapSource source, out string how)
    {
        var picture = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        var bytes = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(bytes, picture.PixelWidth * 4, 0);
        var counts = new Dictionary<int, int>();
        for (int i = 0; i < bytes.Length; i += 4)
        {
            int q = (bytes[i + 2] >> 4) << 8 | (bytes[i + 1] >> 4) << 4 | bytes[i] >> 4;
            counts[q] = counts.GetValueOrDefault(q) + 1;
        }
        int total = bytes.Length / 4;
        var top = counts.Count == 0 ? default : counts.MaxBy(p => p.Value);
        double other = total == 0 ? 0 : 1 - (double)top.Value / total;
        how = $"{picture.PixelWidth}x{picture.PixelHeight}, most common #{top.Key:x3} on {100 * (1 - other):0.0} %";
        return other >= 0.005;
    }

    // The check itself: a solid black and a solid fill must fail it.
    private static bool StripPictureCheckFailsUniform(out string how)
    {
        BitmapSource Solid(Color colour)
        {
            var pixels = new byte[84 * 47 * 4];
            for (int i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (colour.B, colour.G, colour.R, 255);
            return BitmapSource.Create(84, 47, 96, 96, PixelFormats.Bgra32, null, pixels, 84 * 4);
        }
        bool black = HasContent(Solid(Colors.Black), out string blackHow), fill = HasContent(Solid(Color.FromRgb(31, 78, 121)), out string fillHow);
        how = $"black: {blackHow}; fill: {fillHow}";
        return !black && !fill;
    }

    // The mean difference per colour (0-255) between two pictures of the same pixel size (255 when they differ in size).
    private static double PictureDifference(BitmapSource a, BitmapSource b)
    {
        if (a.PixelWidth != b.PixelWidth || a.PixelHeight != b.PixelHeight) return 255;
        byte[] Pixels(BitmapSource s)
        {
            var bgra = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            var bytes = new byte[s.PixelWidth * s.PixelHeight * 4];
            bgra.CopyPixels(bytes, s.PixelWidth * 4, 0);
            return bytes;
        }
        byte[] x = Pixels(a), y = Pixels(b);
        long sum = 0, count = 0;
        for (int i = 0; i < x.Length; i += 4)
            for (int c = 0; c < 3; c++)
            {
                sum += Math.Abs(x[i + c] - y[i + c]);
                count++;
            }
        return count == 0 ? 255 : (double)sum / count;
    }

    // A picture next to the log at 8 times its size (nearest pixel), to look at a thumbnail beside the preview.
    private static void SavePicture(BitmapSource picture, string name)
    {
        var big = new TransformedBitmap(picture, new ScaleTransform(8, 8));
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(big));
        using var file = System.IO.File.Create(System.IO.Path.Combine(_logDirectory, name));
        encoder.Save(file);
        Log("PICTURE", System.IO.Path.Combine(_logDirectory, name));
    }

    private static async Task NextSlidesChecks(Action<bool, string> Check, Func<string> State)
    {
        Ctx("liveview next slides");
        T Named<T>(string name) where T : class => (T)_main.FindName(name);
        var settings = _sp.GetRequiredService<ISettingsService>();
        var grip = Named<FrameworkElement>("nextSlidesGrip");
        var scroll = Named<ScrollViewer>("nextSlidesScroll");
        var slides = Named<ItemsControl>("nextSlides");
        var strip = Named<FrameworkElement>("nextStrip");
        var thumb = Named<FrameworkElement>("nextThumb");
        // The preview's slide itself: ClassicPreviewScene also holds a drop shadow 16 DIP to the right and below.
        var scene = Named<FrameworkElement>("ClassicPreviewBack");
        var clickCount = typeof(MouseButtonEventArgs).GetProperty(nameof(MouseButtonEventArgs.ClickCount))!.GetSetMethod(true)!;
        void Raise(UIElement at, RoutedEvent kind, int clicks = 1)
        {
            var e = new MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = kind };
            clickCount.Invoke(e, [clicks]);
            at.RaiseEvent(e);
        }
        // A drag on the grip: the move handler reads the real pointer, so the moves are made through its state and its
        // snap rule (MainWindow.NextRowsAfterDrag) between the real press and release.
        async Task Drag(double by)
        {
            Raise(grip, UIElement.MouseLeftButtonDownEvent);
            var from = typeof(MainWindow).GetField("_nextGripFrom", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            if (from.GetValue(_main) is double start)
            {
                // Two moves, as the mouse goes: half the way, then all of it.
                foreach (double y in new[] { start + by / 2, start + by })
                    if (MainWindow.NextRowsAfterDrag(_vm.NextSlideRows, (double)from.GetValue(_main)!, y) is int rows)
                    {
                        from.SetValue(_main, y);
                        _vm.NextSlideRows = rows;
                    }
            }
            Raise(grip, UIElement.MouseLeftButtonUpEvent);
            await Settle(600);
        }
        async Task DoubleClickGrip()
        {
            Raise(grip, UIElement.MouseLeftButtonDownEvent, 1);
            Raise(grip, UIElement.MouseLeftButtonUpEvent, 1);
            Raise(grip, UIElement.MouseLeftButtonDownEvent, 2);
            Raise(grip, UIElement.MouseLeftButtonUpEvent, 2);
            await Settle(600);
        }
        List<FrameworkElement> Thumbs()
        {
            slides.UpdateLayout();
            return [.. Enumerable.Range(0, slides.Items.Count).Select(i => slides.ItemContainerGenerator.ContainerFromIndex(i)).OfType<FrameworkElement>()];
        }
        Button ThumbButton(int index) => VisualDescendants(Thumbs()[index]).OfType<Button>().First();
        List<NextSlideThumb> Items() => [.. slides.Items.OfType<NextSlideThumb>()];
        int Current() => _vm.PreviewLyricsPages.FirstOrDefault(p => p.IsCurrent)?.PageIndex ?? -1;
        bool OneHighlighted() => Items().Count(t => t.IsCurrent) == 1 && Items().Single(t => t.IsCurrent).PageIndex == Current();
        bool Drawn() => Items().Count > 0 && Items().All(t => t.Image is BitmapSource);
        Rect OnWindow(FrameworkElement e) => e.TransformToAncestor(_main).TransformBounds(new Rect(e.RenderSize));
        string Rows() => $"viewport {scroll.ViewportWidth:0}x{scroll.ViewportHeight:0} at {scroll.VerticalOffset:0}, tops " + string.Join(",",
            Thumbs().Select(t => Math.Round(t.TransformToAncestor(scroll).TransformBounds(new Rect(t.RenderSize)).Top)).Distinct());
        int RowsInView()
        {
            var view = new Rect(0, 0, scroll.ViewportWidth, scroll.ViewportHeight);
            return Thumbs().Select(t => t.TransformToAncestor(scroll).TransformBounds(new Rect(t.RenderSize)))
                .Where(b => b.IntersectsWith(view)).Select(b => Math.Round(b.Top)).Distinct().Count();
        }
        bool Stacked()
        {
            Rect g = OnWindow(grip), s = OnWindow(scroll), n = OnWindow(strip);
            return Math.Abs(g.Bottom - s.Top) < 1 && Math.Abs(s.Bottom - n.Top) < 1;
        }
        // The strip's buttons whole, inside the strip, with its picture (a076: always shown) in it too.
        string Clipped() => string.Join("; ", new[] { "previousSend", "nextSend", "nextThumb" }.Select(Named<FrameworkElement>)
            .Where(b => !b.IsVisible || !OnWindow(strip).Contains(OnWindow(b)) || b.ActualWidth + b.Margin.Left + b.Margin.Right < b.DesiredSize.Width - 0.5)
            .Select(b => $"{b.Name} {OnWindow(b)} in {OnWindow(strip)}"));
        async Task<bool> Filled(int timeout = 180_000)
        {
            var watch = Stopwatch.StartNew();
            while (_main.NextSlidesFillTime == null && watch.ElapsedMilliseconds < timeout) await Idle(100);
            await Settle(300);
            return _main.NextSlidesFillTime != null;
        }
        string Item() => $"{_vm.PreviewPanelItem?.Kind} '{_vm.PreviewPanelItem?.Title}' page {Current() + 1}/{_vm.PreviewLyricsPages.Count}";
        // The preview's own picture at a thumbnail's pixel size (the thumbnails are drawn as the preview draws); a brush, as
        // RenderTargetBitmap of the scene itself would keep its offset in its parent.
        BitmapSource PreviewPicture(BitmapSource like)
        {
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
                context.DrawRectangle(new VisualBrush(scene) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
                    Viewbox = new Rect(scene.RenderSize) }, null, new Rect(0, 0, like.PixelWidth, like.PixelHeight));
            var bitmap = new RenderTargetBitmap(like.PixelWidth, like.PixelHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            return bitmap;
        }

        // A text row of three slides or more, the preview collapsed, one row.
        _vm.NextSlideRows = 1;
        LiveQueueItem? row = null;
        foreach (var candidate in _vm.Queue.Where(r => !LiveItemKindMatcher.IsPowerPoint(r.Kind) && !string.IsNullOrWhiteSpace(r.Lyrics)))
        {
            _vm.SelectedItem = candidate;
            await Settle(600);
            if (_vm.PreviewLyricsPages.Count >= 3) { row = candidate; break; }
        }
        if (row is null) { Check(false, "next slides: no text row of three slides or more in the list"); return; }
        await Settle(800);
        bool filled = await Filled();
        int count = _vm.PreviewLyricsPages.Count;
        bool stripPictureOk = StripPictureShown(out string stripPicture);
        bool oneRow = _vm.NextSlideRows == 1 && grip.IsVisible && scroll.IsVisible && stripPictureOk && grip.ActualHeight is > 7 and < 9
            && scroll.HorizontalScrollBarVisibility == ScrollBarVisibility.Auto && RowsInView() == 1 && Stacked();
        bool counted = filled && Items().Count == count && OneHighlighted() && Drawn();
        string clippedOne = Clipped();
        SaveWindowPicture(_main, "liveview-next-one-row.png");
        Check(oneRow && counted && clippedOne.Length == 0,
            $"one row by default under the live picture, the grip over it and the strip under it with its picture ({stripPicture}) ({oneRow}: rows in view {RowsInView()}, " +
            $"grip {OnWindow(grip)}, slides {OnWindow(scroll)}, strip {OnWindow(strip)}); {Items().Count} thumbnails for {Item()}, drawn ({filled}, " +
            $"{_main.NextSlidesFillTime?.TotalMilliseconds:0} ms), page {Current() + 1} highlighted ({counted}); the strip's buttons whole ({clippedOne})");

        // A click picks the preview slide; each thumbnail is the picture the preview draws for its slide.
        var outputBefore = (_vm.OutputItem?.Id, _vm.Session.Current.State, _vm.Session.Current.CurrentLyricsPageIndex);
        int target = Math.Min(3, count);
        ThumbButton(target - 1).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        await Settle(1000);
        var sent = (_vm.OutputItem?.Id, _vm.Session.Current.State, _vm.Session.Current.CurrentLyricsPageIndex);
        bool clicked = Current() == Items()[target - 1].PageIndex && OneHighlighted() && sent == outputBefore;
        // The preview's picture, laid out off-screen (a073), drawn as the thumbnails are not redrawn.
        double same = 255, other = 0;
        if (Items()[target - 1].Image is BitmapSource picked && Items()[target - 2].Image is BitmapSource before)
        {
            var preview = PreviewPicture(picked);
            SavePicture(picked, "liveview-next-thumbnail.png");
            SavePicture(preview, "liveview-next-thumbnail-preview.png");
            Log("LIVEVIEW", $"NOTE thumbnail {picked.PixelWidth}x{picked.PixelHeight} px at {picked.DpiX:0.#} dpi; preview slide {scene.ActualWidth:0}x{scene.ActualHeight:0} DIP");
            same = PictureDifference(picked, preview);
            other = PictureDifference(before, preview);
        }
        bool kept = _main.NextSlidesFillTime != null && Drawn();
        bool accurate = same <= 6 && other >= 2 * same && other > 1;
        // A double click: as in the preview column, the slide picked, nothing sent.
        int doubled = target - 1;
        var button = ThumbButton(doubled - 1);
        button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        var twice = new MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = Control.MouseDoubleClickEvent };
        button.RaiseEvent(twice);
        await Settle(1000);
        bool doubleClicked = Current() == Items()[doubled - 1].PageIndex && OneHighlighted()
            && (_vm.OutputItem?.Id, _vm.Session.Current.State, _vm.Session.Current.CurrentLyricsPageIndex) == outputBefore;
        Check(clicked && accurate && kept && doubleClicked,
            $"a click on thumbnail {target} picks preview page {target} and highlights it, nothing sent ({clicked}: page {Current() + 1}, {State()}); " +
            $"the thumbnail is the preview's picture of that page (difference {same:0.0}, another page's {other:0.0}; {accurate}), kept over expand and collapse ({kept}); " +
            $"a double click on {doubled} does as in the preview column: picked, not sent ({doubleClicked})");

        // The grip: two rows dragged up, no third, one again dragged down; a double click toggles; saved.
        var picture = Named<FrameworkElement>("ClassicOutputHolder");
        await Settle(800);
        double pictureOne = picture.ActualWidth;
        await Drag(-30);
        int perRow = Math.Max(1, (int)(scroll.ViewportWidth / (MainWindow.NextSlideWidth(_vm.SampleScreenHeight) + 4)));
        int inViewTwo = RowsInView();
        bool stackedTwo = Stacked();
        bool twoRows = _vm.NextSlideRows == 2 && scroll.HorizontalScrollBarVisibility == ScrollBarVisibility.Disabled && stackedTwo
            && inViewTwo == (count > perRow ? 2 : 1);
        string clippedTwo = Clipped(), rowsTwo = Rows();
        SaveWindowPicture(_main, "liveview-next-two-rows.png");
        double twoHeight = scroll.ActualHeight;
        await Drag(-60);
        bool maximum = _vm.NextSlideRows == 2 && Math.Abs(scroll.ActualHeight - twoHeight) < 0.5;
        await Drag(30);
        await Settle(800);
        bool snappedBack = _vm.NextSlideRows == 1 && RowsInView() == 1 && Math.Abs(picture.ActualWidth - pictureOne) <= 2;
        await DoubleClickGrip();
        bool doubleTwo = _vm.NextSlideRows == 2 && settings.Get(AxicultusSettingKeys.MainNextSlideRows) == 2;
        await DoubleClickGrip();
        bool doubleOne = _vm.NextSlideRows == 1 && settings.Get(AxicultusSettingKeys.MainNextSlideRows) == 1;
        Check(twoRows && maximum && snappedBack && doubleTwo && doubleOne && clippedTwo.Length == 0,
            $"dragged up, two rows ({twoRows}: rows in view {inViewTwo}, {perRow} a row, {twoHeight:0} DIP, {rowsTwo}, stacked {stackedTwo}: grip {OnWindow(grip)}, slides {OnWindow(scroll)}, strip {OnWindow(strip)}); no third ({maximum}); dragged down, one again, " +
            $"the live picture as wide as before ({snappedBack}: {picture.ActualWidth:0} DIP, was {pictureOne:0}); a double click two, saved ({doubleTwo}), " +
            $"again one, saved ({doubleOne}); the strip's buttons whole ({clippedTwo})");

        // The thumbnails follow the preview item.
        var next = _vm.Queue.FirstOrDefault(r => !ReferenceEquals(r, row) && !LiveItemKindMatcher.IsPowerPoint(r.Kind) && !string.IsNullOrWhiteSpace(r.Lyrics));
        if (next != null)
        {
            _vm.SelectedItem = next;
            await Settle(1000);
            bool refilled = await Filled();
            bool follows = refilled && (_vm.PreviewLyricsPages.Count == 0 ? Items().Count == 1 : Items().Count == _vm.PreviewLyricsPages.Count && OneHighlighted() && Drawn());
            Check(follows, $"another item picked: its {Items().Count} slides ({Item()}), drawn and highlighted ({follows})");
        }

        // A long chapter: how long its slides take to fill; F11 while another chapter's slides are still drawn.
        // settle false: not waiting for the application to be idle (the slides would all be drawn by then).
        async Task<bool> Chapter(string query, bool settle = true)
        {
            var hit = (await _vm.FindUnifiedSearchHitsAsync(query)).FirstOrDefault(h => h.Kind == UnifiedSearchHitKind.Bible && h.IsChapterOnly);
            if (hit is null) return false;
            await _vm.OpenUnifiedSearchHitAsync(hit, send: false);
            if (settle) await Settle(500);
            else await Task.Delay(100);
            return _vm.PreviewPanelItem is { } preview && LiveItemKindMatcher.IsBible(preview.Kind);
        }
        if (await Chapter("시 23") && await Filled())
            Log("LIVEVIEW", $"NOTE timing: '시 23' ({_vm.PreviewLyricsPages.Count} slides) filled in {_main.NextSlidesFillTime?.TotalMilliseconds:0} ms: {_main.NextSlidesTimes.Describe(_main.NextSlidesFillTime)}");
        if (await Chapter("시 119"))
        {
            bool psalmFilled = await Filled();
            double fill = _main.NextSlidesFillTime?.TotalMilliseconds ?? -1, longest = _main.NextSlidesLongestDraw.TotalMilliseconds;
            double visible = _main.NextSlidesTimes.Visible?.TotalMilliseconds ?? -1;
            int psalmSlides = _vm.PreviewLyricsPages.Count;
            bool psalmCounted = psalmFilled && Items().Count == psalmSlides && psalmSlides > 10 && Drawn();
            SaveWindowPicture(_main, "liveview-next-chapter.png");
            Log("LIVEVIEW", $"NOTE timing: '시 119' ({psalmSlides} slides) filled in {fill:0} ms, the longest slide {longest:0} ms: {_main.NextSlidesTimes.Describe(_main.NextSlidesFillTime)}");
            Check(psalmCounted && longest < 250 && fill is >= 0 and <= 1500 && visible is >= 0 and <= 300,
                $"'시 119' in the preview: {Items().Count} thumbnails for its {psalmSlides} slides, all drawn ({psalmCounted}) in {fill:0} ms (1500 at most), " +
                $"those in view in {visible:0} ms (300 at most); one slide took at most {longest:0} ms (a key waits for one slide at most)");

            // F11 during the drawing: sent at once (the drawing waits), the thumbnails then follow the preview.
            await Idle(SendRepeatGuard.Window + 200);
            bool other78 = await Chapter("시 78", settle: false);
            // Its slides being drawn (not still loaded: the load and its layout are one piece of work before the drawing).
            for (var wait = Stopwatch.StartNew(); wait.ElapsedMilliseconds < 3000 && !(_main.IsDrawingNextSlides && _main.NextSlidesTimes.Drawn > 0);)
                await Task.Delay(5);
            bool drawing = _main.IsDrawingNextSlides && _main.NextSlidesFillTime == null;
            // As a key comes: posted from another thread at some moment of the drawing; waited = until its handler starts.
            var watch = new Stopwatch();
            long waited = -1;
            Task? send = null;
            _ = Task.Run(async () =>
            {
                await Task.Delay(7);
                watch.Start();
                _main.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
                {
                    waited = watch.ElapsedMilliseconds;
                    send = _vm.SendToOutputAndNextCommand.ExecuteAsync(null);
                });
            });
            while (send is null) await Task.Delay(5);
            await send;
            long sendMs = watch.ElapsedMilliseconds - waited;
            await Settle(1500);
            bool live = _vm.Session.Current.State != Axicultus.Wpf.Controls.LiveState.Off && _vm.OutputItem != null;
            bool afterFilled = await Filled();
            bool followed = afterFilled && (_vm.PreviewLyricsPages.Count == 0 ? Items().Count == 1 : Items().Count == _vm.PreviewLyricsPages.Count);
            Log("LIVEVIEW", $"NOTE timing: F11 during the drawing of '시 78' waited {waited} ms and took {sendMs} ms");
            Check(other78 && drawing && live && sendMs < 1500 && waited is >= 0 and <= 50 && followed,
                $"F11 while '시 78''s slides are drawn ({other78}, {drawing}) waits {waited} ms (50 at most) and sends at once ({live}: '{_vm.OutputItem?.Title}', " +
                $"{sendMs} ms); the slides then follow the preview ({followed}: {Item()})");
        }
        else Log("LIVEVIEW", "NOTE SKIPPED the chapter timing: no Bible in the copy");

        // The next row drawn ahead: with a text row's slides all there, the next text row's are drawn into the cache; F11
        // then brings them whole (from the cache).
        Ctx("liveview next slides ahead");
        bool Paged(LiveQueueItem r) => !LiveItemKindMatcher.IsPowerPoint(r.Kind) && !string.IsNullOrWhiteSpace(r.Lyrics);
        int pair = Enumerable.Range(0, Math.Max(0, _vm.Queue.Count - 1)).FirstOrDefault(i => Paged(_vm.Queue[i]) && Paged(_vm.Queue[i + 1]), -1);
        if (pair >= 0)
        {
            T? Private<T>(string name) => (T?)typeof(MainWindow).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(_main);
            await Idle(SendRepeatGuard.Window + 200);
            _vm.SelectedItem = _vm.Queue[pair];
            await Settle(600);
            await Filled();
            var aheadWatch = Stopwatch.StartNew();
            while (!(Private<object>("_nextSlidesJob") is null && Private<string>("_aheadFor") is { } aheadFor && aheadFor.StartsWith(Private<string>("_nextSlidesKey") + "|"))
                && aheadWatch.ElapsedMilliseconds < 20_000) await Idle(100);
            bool ahead = aheadWatch.ElapsedMilliseconds < 20_000;
            await Idle(SendRepeatGuard.Window + 200);
            aheadWatch.Restart();
            await _vm.SendToOutputAndNextCommand.ExecuteAsync(null);
            long aheadSend = aheadWatch.ElapsedMilliseconds;
            aheadWatch.Restart();
            var nextRow = _vm.Queue[pair + 1];
            bool Whole() => ReferenceEquals(_vm.PreviewPanelItem, nextRow) && _main.NextSlidesFillTime != null && Items().Count == _vm.PreviewLyricsPages.Count && Drawn();
            while (!Whole() && aheadWatch.ElapsedMilliseconds < 2000) await _main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
            long aheadShown = aheadWatch.ElapsedMilliseconds;
            bool whole = Whole() && _main.NextSlidesTimes.FromCache;
            Log("LIVEVIEW", $"NOTE timing: drawn ahead ({ahead}); F11 took {aheadSend} ms, the next row's {Items().Count} thumbnails there {aheadShown} ms after it: " +
                _main.NextSlidesTimes.Describe(_main.NextSlidesFillTime));
            Check(ahead && whole && aheadShown <= 100,
                $"with row {pair + 1}'s slides all there, row {pair + 2}'s are drawn ahead ({ahead}); F11 brings them whole from the cache ({whole}: {Item()}), " +
                $"{aheadShown} ms after it (100 at most; F11 itself {aheadSend} ms)");
        }
        else Log("LIVEVIEW", "NOTE SKIPPED the drawing ahead: no two text rows in a row in the list");

        _vm.NextSlideRows = 1;
        await Settle(800);
    }
}
