// a066 (operator 2026-12-10; a073: always, no preview column): the next item's slides are thumbnails under the live picture,
// one row by default, two when the grip is dragged up (no more), one again dragged down; a double click on the grip toggles;
// saved. They behave as the preview column's thumbnails: a click picks the preview slide (highlighted), a double click does
// the same (it sends nothing). Checked: the rows and the grip, the count and the highlight against the preview item, each
// thumbnail the picture the preview draws for that slide, the thumbnails following the preview, the strip's buttons whole,
// how long a long chapter (Ps 119) takes to fill, and F11 while they are still drawn. a070: the targets (all in 1.5 s, those in
// view in 0.3 s, F11 waiting 50 ms at most while they are drawn) and the next order item drawn ahead (filled 0.1 s after F11).
// a074: Axicultuss's targets 2.5 s and 0.4 s, the ways of drawing a thumbnail measured, the output unchanged (ThumbCostChecks.cs).
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    // The mean difference per colour (0-255) between a saved thumbnail and a picture scaled to its size.
    private static double PictureDifference(string path, Image picture)
    {
        using var stored = new Bitmap(path);
        using var scaled = new Bitmap(stored.Width, stored.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(scaled))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(picture, new Rectangle(0, 0, scaled.Width, scaled.Height));
        }
        long sum = 0, count = 0;
        for (int y = 0; y < stored.Height; y += 2)
            for (int x = 0; x < stored.Width; x += 2)
            {
                Color a = stored.GetPixel(x, y), b = scaled.GetPixel(x, y);
                sum += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
                count += 3;
            }
        return count == 0 ? 255 : (double)sum / count;
    }

    // a070: a slide picture at the output's size shrunk to a thumbnail's raster as the app did (HighQualityBicubic) and in a
    // lighter mode, both saved (8x, nearest pixel) to the gallery to look at side by side; their difference and times logged.
    private static void ShrinkComparison(Image picture, int width)
    {
        EnsureGalleryDir();
        int height = Math.Max(1, width * picture.Height / picture.Width);
        Bitmap Shrink(InterpolationMode mode, out double ms)
        {
            var small = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = mode;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(picture, new Rectangle(0, 0, width, height));
            }
            ms = watch.Elapsed.TotalMilliseconds;
            return small;
        }
        using var bicubic = Shrink(InterpolationMode.HighQualityBicubic, out double bicubicMs);
        using var bilinear = Shrink(InterpolationMode.HighQualityBilinear, out double bilinearMs);
        long sum = 0;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Color a = bicubic.GetPixel(x, y), b = bilinear.GetPixel(x, y);
                sum += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
            }
        foreach (var (shot, name) in new[] { (bicubic, "a070-shrink-bicubic"), (bilinear, "a070-shrink-bilinear") })
        {
            using var big = new Bitmap(width * 8, height * 8, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(big))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(shot, new Rectangle(0, 0, big.Width, big.Height));
            }
            big.Save(System.IO.Path.Combine(_galleryDir, name + ".png"), ImageFormat.Png);
        }
        Log("LIVEVIEW", $"NOTE shrink {picture.Width}x{picture.Height} -> {width}x{height}: HighQualityBicubic {bicubicMs:0.0} ms, HighQualityBilinear " +
            $"{bilinearMs:0.0} ms, mean difference {(double)sum / (3L * width * height):0.00} per colour; pictures a070-shrink-*.png in {_galleryDir}");
    }

    private static async Task NextSlidesChecks(FrmMain form, ListView list, Action<bool, string> Ok, Action<int> Pick, Func<SongSettings, string> Key, Func<bool> Fitted)
    {
        var slides = Field<FlowLayoutPanel>(form, "_nextSlides")!;
        var grip = Field<Panel>(form, "_nextSlidesGrip")!;
        var strip = Field<Panel>(form, "_nextStrip")!;
        var thumb = Field<PictureBox>(form, "_nextThumb")!;
        var nextSend = Field<Button>(form, "_nextSend")!;
        var previousSend = Field<Button>(form, "_previousSend")!;
        var holder = Field<Control>(form, "OutputHolder")!;
        var previewScreen = Field<ImageTransitionControl>(form, "PreviewScreen")!;
        int click = SystemInformation.DoubleClickTime + 300, dip30 = form.LogicalToDeviceUnits(30);
        Rectangle OnScreen(Control c) => c.RectangleToScreen(c.ClientRectangle);
        ImageCanvas[] Canvases() => [.. slides.Controls.OfType<ImageCanvas>()];
        int Selected() => Array.FindIndex(Canvases(), c => c.IsDrawnSelected) + 1;
        bool OneSelected(int slide) => Canvases().Count(c => c.IsDrawnSelected) == 1 && Selected() == slide;
        // a073: the strip under the whole output column, the slides at the foot of the live area just over it (other parents).
        // a079: with the panel open the strip is at the panel's foot, the slides at the column's.
        bool SlidesOverStrip() => StripInPlace(form) && Math.Abs(OnScreen(slides).Bottom - (strip.Parent == slides.Parent ? OnScreen(strip).Top : OnScreen(slides.Parent!).Bottom)) <= 2;
        int RowsInView() => Canvases().Where(c => c.Visible && slides.ClientRectangle.IntersectsWith(c.Bounds)).Select(c => c.Top).Distinct().Count();
        bool Drawn() => Canvases().All(c => c.Visible && c.FileName.Contains("~NextSlide") && !c.FileName.Contains("Blank"));
        string NextKey() => Field<string>(form, "_nextSlidesKey") ?? "";
        string Item() => $"{Gf.PreviewItem.Type}{Gf.PreviewItem.ItemID} '{Gf.PreviewItem.Title}' slide {Gf.PreviewItem.CurSlide}/{Gf.PreviewItem.TotalSlides}";
        async Task<bool> Filled() => await NextSlidesFilled(form, 180_000);
        async Task Drag(int by)
        {
            int x = grip.Width / 2, y = grip.Height / 2;
            Mouse(grip, "OnMouseDown", 1, x, y);
            Mouse(grip, "OnMouseMove", 0, x, y + by / 2);
            Mouse(grip, "OnMouseMove", 0, x, y + by);
            Mouse(grip, "OnMouseUp", 1, x, y + by);
            await Settle(500);
        }
        async Task DoubleClickGrip()
        {
            int x = grip.Width / 2, y = grip.Height / 2;
            Mouse(grip, "OnMouseDown", 1, x, y);
            Mouse(grip, "OnMouseUp", 1, x, y);
            Mouse(grip, "OnMouseDown", 2, x, y);
            Mouse(grip, "OnMouseUp", 2, x, y);
            await Settle(500);
        }
        // The strip's buttons whole, in the strip, its thumbnail in it too (a076: always shown), and the strip inside the column.
        string Clipped() => string.Join("; ", new[] { nextSend, previousSend }
            .Where(b => !b.Visible || !OnScreen(strip).Contains(OnScreen(b)) || b.Width < TextRenderer.MeasureText(b.Text, b.Font).Width || b.Parent!.Width < b.Width)
            .Select(b => $"{b.Name} {OnScreen(b)} in strip {OnScreen(strip)}")
            .Append(thumb.Visible && OnScreen(strip).Contains(OnScreen(thumb)) ? "" : $"thumbnail shown {thumb.Visible} {OnScreen(thumb)} in strip {OnScreen(strip)}")
            .Append(OnScreen(strip.Parent!).Contains(OnScreen(strip)) && Field<Panel>(form, "_nextRow")!.Height == form.LogicalToDeviceUnits(56) ? "" : $"strip {OnScreen(strip)} in {OnScreen(strip.Parent!)}")
            .Where(s => s.Length > 0));

        Step("liveview next slides");
        form.SetNextSlideRows(1);
        await Settle(500);
        Pick(1);
        await Settle(click);
        Call(form, "RefreshLiveView");
        bool filled = await Filled();
        await Settle(300);
        int count = Gf.PreviewItem.TotalSlides;
        bool oneRow = form.NextSlideRows == 1 && grip.Visible && slides.Visible && thumb.Visible && !slides.WrapContents && grip.Bottom == slides.Top
            && SlidesOverStrip() && RowsInView() == 1 && Fitted();
        bool counted = filled && Canvases().Length == count && count >= 2 && OneSelected(Gf.PreviewItem.CurSlide) && Drawn();
        string clippedOne = Clipped();
        GalleryShot(form, "FrmMain-a066-one-row", "a066 (a073: always): the next item's slides in one row under the live picture (the default), the grip over them");
        Log("LIVEVIEW", "NOTE the output column's rows, docked from the last: " + string.Join("; ", grip.Parent!.Controls.Cast<Control>()
            .Select((c, i) => $"{i} {c.Name} {c.Dock} {(c.Visible ? "" : "hidden ")}{c.Bounds}")));
        Ok(oneRow && counted && clippedOne.Length == 0,
            $"one row by default under the live picture, the grip over it, the strip under it with its thumbnail ({oneRow}: rows in view {RowsInView()}, " +
            $"grip {grip.Bounds}, slides {slides.Bounds}, strip {strip.Bounds}); {Canvases().Length} thumbnails for {Item()}, drawn ({filled}, " +
            $"{form.NextSlidesFillTime?.TotalMilliseconds:0} ms), slide {Selected()} highlighted ({counted}); the strip's buttons whole ({clippedOne})");

        // A click picks the preview slide; each thumbnail is the picture the preview draws for its slide.
        string outputBefore = Key(Gf.OutputItem);
        int target = Math.Min(3, count);
        var canvas = Canvases()[target - 1];
        Mouse(canvas, "OnMouseUp", 1, canvas.Width / 2, canvas.Height / 2);
        await Settle(click);
        bool clicked = Gf.PreviewItem.CurSlide == target && OneSelected(target) && Key(Gf.OutputItem) == outputBefore;
        double same = previewScreen.NewCombinedImage is Image shown ? PictureDifference(canvas.FileName, shown) : 255;
        double other = previewScreen.NewCombinedImage is Image shownToo ? PictureDifference(Canvases()[target - 2].FileName, shownToo) : 0;
        bool accurate = same <= 6 && other >= 2 * same && other > 1;
        long? previewDiffer = previewScreen.NewCombinedImage is Image shownRef ? OutputAgainstReference($"preview-{Gf.PreviewItem.Type}{Gf.PreviewItem.ItemID}-{target}", shownRef) : -1;
        // A double click: as in the preview column, the slide picked, nothing sent.
        int doubled = target - 1;
        canvas = Canvases()[doubled - 1];
        typeof(Control).GetMethod("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(canvas, [EventArgs.Empty]);
        await Settle(click);
        bool doubleClicked = Gf.PreviewItem.CurSlide == doubled && OneSelected(doubled) && Key(Gf.OutputItem) == outputBefore;
        Ok(clicked && accurate && doubleClicked && previewDiffer is null or 0,
            $"a click on thumbnail {target} picks preview slide {target} and highlights it, nothing sent ({clicked}: preview slide {Gf.PreviewItem.CurSlide}, " +
            $"output {Key(Gf.OutputItem)}); the thumbnail is the preview's picture of that slide (difference {same:0.0}, another slide's {other:0.0}; {accurate}); " +
            $"a double click on {doubled} does as in the preview column: picked, not sent ({doubleClicked}); the preview's picture against its a074 reference: {Same(previewDiffer)}");

        // The grip: two rows dragged up, no third, one again dragged down; a double click toggles; saved.
        int pictureOne = holder.Width;
        await Drag(-dip30);
        int perRow = Math.Max(1, slides.ClientSize.Width / (canvas.Width + canvas.Margin.Horizontal));
        bool twoRows = form.NextSlideRows == 2 && slides.WrapContents && grip.Bottom == slides.Top && SlidesOverStrip()
            && RowsInView() == (count > perRow ? 2 : 1) && Fitted();
        string clippedTwo = Clipped();
        GalleryShot(form, "FrmMain-a066-two-rows", "a066: the grip dragged up: the next item's slides in two rows, the second continuing the first");
        int twoHeight = slides.Height;
        await Drag(-dip30 * 2);
        bool maximum = form.NextSlideRows == 2 && slides.Height == twoHeight;
        await Drag(dip30);
        bool snappedBack = form.NextSlideRows == 1 && !slides.WrapContents && RowsInView() == 1 && Math.Abs(holder.Width - pictureOne) <= 2;
        await DoubleClickGrip();
        bool doubleTwo = form.NextSlideRows == 2;
        Call(form, "SaveLiveViewState");
        bool savedTwo = RegUtil.GetRegValue("settings", "NextSlideRows", 0) == 2;
        await DoubleClickGrip();
        bool doubleOne = form.NextSlideRows == 1;
        Call(form, "SaveLiveViewState");
        bool savedOne = RegUtil.GetRegValue("settings", "NextSlideRows", 0) == 1;
        Ok(twoRows && maximum && snappedBack && doubleTwo && doubleOne && savedTwo && savedOne && clippedTwo.Length == 0,
            $"dragged up, two rows ({twoRows}: rows in view {RowsInView()}, {perRow} a row, {slides.Height} px); no third ({maximum}); dragged down, one again " +
            $"({snappedBack}); a double click two ({doubleTwo}), again one ({doubleOne}); saved ({savedTwo}, {savedOne}); the strip's buttons whole ({clippedTwo})");

        // The thumbnails follow the preview item.
        string keyBefore = NextKey();
        Pick(2);
        await Settle(click);
        Call(form, "RefreshLiveView");
        bool refilled = await Filled();
        await Settle(300);
        bool follows = refilled && NextKey() != keyBefore && Canvases().Length == Gf.PreviewItem.TotalSlides && OneSelected(Gf.PreviewItem.CurSlide) && Drawn();
        Pick(0); // the output's row: "지금 송출 중" in the strip over its slides
        await Settle(click);
        Call(form, "RefreshLiveView");
        await Filled();
        await Settle(300);
        // a074: its pictures were saved after its fill; picked again, it comes whole from the cache.
        bool fromCache = form.NextSlidesTimes.FromCache && Drawn() && Canvases().All(c => File.Exists(c.FileName) && c.ImageDone);
        GalleryShot(form, "FrmMain-a066-rows-live", "a066: the preview item is the live one: '지금 송출 중' in the strip, its slides in the row");
        Ok(follows && fromCache, $"another item picked: its {Canvases().Length} slides ({Item()}), drawn and highlighted ({follows}: key {keyBefore} -> {NextKey()}); " +
            $"the first item picked again comes whole from the cache, its saved pictures ({fromCache})");

        // A long chapter: how long its slides take to fill; F11 while another chapter's slides are still drawn.
        if (Field<ComboBox>(form, "BookLookup")!.Items.Count >= 66)
        {
            Step("liveview next slides chapter");
            var search = Field<ToolStripTextBox>(form, "Main_UnifiedSearch")!;
            var results = Field<ListBox>(form, "_searchResults")!;
            async Task<bool> Chapter(string query)
            {
                form.OpenUnifiedSearch();
                search.Text = query;
                await Settle(400);
                string hit = form.SearchResultTexts.FirstOrDefault(t => t.StartsWith("성경")) ?? "";
                if (hit.Length == 0) return false;
                results.SelectedIndex = form.SearchResultTexts.ToList().IndexOf(hit);
                string keyBefore = NextKey();
                form.OpenSearchHit(send: false);
                return await Until(() => Gf.PreviewItem is { Type: "B", Source: ItemSource.HolyBible } && NextKey() != keyBefore, 10_000);
            }
            if (await Chapter("시 23") && await Filled())
                Log("LIVEVIEW", $"NOTE timing: '시 23' ({Gf.PreviewItem.TotalSlides} slides) filled in {form.NextSlidesFillTime?.TotalMilliseconds:0} ms: {form.NextSlidesTimes.Describe(form.NextSlidesFillTime)}");
            bool psalm = await Chapter("시 119");
            // a074: at the fill's end every thumbnail shows its picture (from memory), before the pictures are saved.
            bool psalmFilled = await Until(() => form.NextSlidesFillTime != null, 180_000);
            int notShown = Canvases().Count(c => !c.ImageDone), toSave = Field<System.Collections.IList>(form, "_unsavedNextSlides")!.Count;
            psalmFilled = psalmFilled && await Filled();
            double fill = form.NextSlidesFillTime?.TotalMilliseconds ?? -1, longest = form.NextSlidesLongestDraw.TotalMilliseconds;
            double visible = form.NextSlidesTimes.Visible?.TotalMilliseconds ?? -1;
            int psalmSlides = Gf.PreviewItem.TotalSlides;
            bool psalmCounted = psalm && psalmFilled && Canvases().Length == psalmSlides && Drawn();
            await Settle(300);
            GalleryShot(form, "FrmMain-a066-rows-chapter", "a066: '시 119' in the preview: its slides in the row (scrolled sideways)");
            Log("LIVEVIEW", $"NOTE timing: '시 119' ({psalmSlides} slides) filled in {fill:0} ms, the longest slide {longest:0} ms: {form.NextSlidesTimes.Describe(form.NextSlidesFillTime)}");
            // a074: 2.5 s and 0.4 s at 2560x1440 (a070 had 6 s and 0.8 s, exact drawing at output size).
            Ok(psalmCounted && notShown == 0 && longest < 250 && fill is >= 0 and <= 2500 && visible is >= 0 and <= 400,
                $"'시 119' in the preview: {Canvases().Length} thumbnails for its {psalmSlides} slides, all drawn ({psalmCounted}) in {fill:0} ms (2500 at most), " +
                $"all shown at the fill's end (not shown: {notShown}; pictures then still to save: {toSave}), " +
                $"those in view in {visible:0} ms (400 at most), ways {NextSlideThumbnail.Ways}; one slide took at most {longest:0} ms (a key waits for one slide at most)");
            // a074: most of these thumbnails were made after the load, between the drawing: each as one made with the item.
            var misplaced = Canvases().Select((c, i) => (c, i)).Where(p => p.c.Tag as string != p.i.ToString() || p.c.SlideNumber != p.i + 1
                || p.c.PowerPointSlideNumbering != p.i + 1 || !p.c.FileName.EndsWith($"-{p.i + 1}.jpg")).Select(p => p.i + 1).ToList();
            var marks = FrmMain.NextSlideMarks(Gf.PreviewItem.Type, Gf.PreviewItem.Slide, psalmSlides);
            var wrongMarks = Canvases().Select((c, i) => (c, i)).Where(p => p.i >= marks.Length || p.c.VerseMark != marks[p.i]).Select(p => p.i + 1).ToList();
            // In order in one row; wrapped in order in two.
            bool InOrder() => Canvases().Zip(Canvases().Skip(1)).All(p => p.Second.Top > p.First.Top || (p.Second.Top == p.First.Top && p.Second.Left > p.First.Left));
            bool oneRowOrder = InOrder() && Canvases().Select(c => c.Top).Distinct().Count() == 1;
            int slideBefore = Gf.PreviewItem.CurSlide, late = Math.Max(1, psalmSlides - 5);
            var lateCanvas = Canvases().ElementAtOrDefault(late - 1);
            bool lateClicked = false, lateHover = false, lateLeft = false, twoOrder = false, lateInView = false;
            int twoRowsInView = 0;
            bool oneAgain = false;
            if (psalmCounted && lateCanvas != null)
            {
                Mouse(lateCanvas, "OnMouseUp", 1, lateCanvas.Width / 2, lateCanvas.Height / 2);
                await Settle(click);
                lateClicked = Gf.PreviewItem.CurSlide == late && OneSelected(late);
                typeof(Control).GetMethod("OnMouseHover", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(lateCanvas, [EventArgs.Empty]);
                var zoom = Field<PictureBox>(form, "_nextSlideZoom");
                lateHover = zoom is { Visible: true, Image: not null };
                typeof(Control).GetMethod("OnMouseLeave", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(lateCanvas, [EventArgs.Empty]);
                lateLeft = zoom is { Visible: false };
                form.SetNextSlideRows(2);
                await Settle(500);
                // (the two rows themselves are checked with the grip above; scrolled to the end, a part of a third may show)
                twoOrder = InOrder() && Canvases().Select(c => c.Top).Distinct().Count() > 2;
                twoRowsInView = RowsInView();
                lateInView = slides.ClientRectangle.IntersectsWith(lateCanvas.Bounds);
                form.SetNextSlideRows(1);
                await Settle(500);
                oneAgain = InOrder() && Canvases().Select(c => c.Top).Distinct().Count() == 1 && RowsInView() == 1 && slides.ClientRectangle.IntersectsWith(lateCanvas.Bounds);
                var back = Canvases()[Math.Clamp(slideBefore, 1, psalmSlides) - 1];
                Mouse(back, "OnMouseUp", 1, back.Width / 2, back.Height / 2);
                await Settle(click);
            }
            bool saved = Canvases().All(c => File.Exists(c.FileName));
            Ok(psalmCounted && saved && misplaced.Count == 0 && wrongMarks.Count == 0 && oneRowOrder && lateClicked && lateHover && lateLeft && twoOrder && lateInView && oneAgain,
                $"a074: each of the {Canvases().Length} thumbnails, most made between the drawing, has its own slide's number, tag and picture, saved after the fill ({saved}) " +
                $"(wrong: {string.Join(", ", misplaced.Take(10))}) and verse mark (wrong: {string.Join(", ", wrongMarks.Take(10))}); in order in one row ({oneRowOrder}) " +
                $"and two ({twoOrder}, rows in view {twoRowsInView}, thumbnail {late} in view: {lateInView}), one again ({oneAgain}); thumbnail {late}: a click picks it ({lateClicked}), a hover shows it big ({lateHover}), " +
                $"leaving hides it ({lateLeft}); laid out at {form.NextSlidesTimes.Loaded?.TotalMilliseconds:0} ms, first slide at {form.NextSlidesTimes.FirstSlide?.TotalMilliseconds:0} ms");
            if (previewScreen.NewCombinedImage is Image slidePicture && Canvases().FirstOrDefault() is { } first) ShrinkComparison(slidePicture, 2 * first.Width);
            await ThumbWaysMatrix(form);

            // F11 during the drawing: sent at once (the drawing waits), the thumbnails then follow the preview.
            await Settle(SendRepeatGuard.Window + 200);
            bool other78 = await Chapter("시 78");
            bool drawing = Field<object>(form, "_nextSlidesJob") != null && form.NextSlidesFillTime == null;
            int selected = Gf.GetSelectedIndex(list);
            // As a key comes: posted from another thread at some moment of the drawing; waited = until its handler starts.
            var watch = new System.Diagnostics.Stopwatch();
            long waited = -1, sendMs = -1;
            _ = Task.Run(async () =>
            {
                await Task.Delay(7);
                watch.Start();
                form.BeginInvoke(() =>
                {
                    waited = watch.ElapsedMilliseconds;
                    SendWay(form, "Menu_CopyToOutputMoveNext");
                    sendMs = watch.ElapsedMilliseconds - waited;
                });
            });
            await Until(() => sendMs >= 0, 10_000);
            await Settle(click + 500);
            Call(form, "RefreshLiveView");
            bool sent = Gf.OutputItem is { Type: "B", Source: ItemSource.HolyBible };
            bool afterFilled = await Filled();
            bool followed = afterFilled && Canvases().Length == Gf.PreviewItem.TotalSlides && (selected < 0 || Gf.PreviewItem.CurItemNo == selected + 1);
            Log("LIVEVIEW", $"NOTE timing: F11 during the drawing of '시 78' waited {waited} ms and took {sendMs} ms");
            Ok(other78 && drawing && sent && followed && waited is >= 0 and <= 50,
                $"F11 while '시 78''s slides are drawn ({drawing}) waits {waited} ms (50 at most) and sends it ({sent}: {Gf.OutputItem.Title}, {sendMs} ms); " +
                $"the slides then follow the preview ({followed}: {Item()})");
            Call(form, "CloseUnifiedSearch");

            // The next order item drawn ahead: with row 1's slides all there, row 2's are drawn into the cache; F11 then brings
            // them whole (from the cache, in view at once).
            Step("liveview next slides ahead");
            Pick(0);
            await Settle(click);
            Call(form, "RefreshLiveView");
            await Filled();
            string firstKey = NextKey();
            bool ahead = await Until(() => Field<object>(form, "_nextSlidesJob") == null && Field<string>(form, "_aheadFor")?.StartsWith(firstKey + "|") == true, 20_000);
            await Settle(SendRepeatGuard.Window + 200);
            watch.Restart();
            SendWay(form, "Menu_CopyToOutputMoveNext");
            long aheadSend = watch.ElapsedMilliseconds;
            watch.Restart();
            var inView = Canvases().Where(c => c.Visible && slides.ClientRectangle.IntersectsWith(c.Bounds)).ToList();
            foreach (var c in inView) c.Update(); // painted now, as the next paint would
            long aheadShown = watch.ElapsedMilliseconds;
            bool whole = Gf.PreviewItem.CurItemNo == 2 && form.NextSlidesFillTime != null && form.NextSlidesTimes.FromCache && Drawn() && inView.Count > 0 && inView.All(c => c.ImageDone);
            Log("LIVEVIEW", $"NOTE timing: drawn ahead ({ahead}); F11 took {aheadSend} ms, the next item's {inView.Count} thumbnails in view shown {aheadShown} ms after it: " +
                form.NextSlidesTimes.Describe(form.NextSlidesFillTime));
            if (!whole) Log("LIVEVIEW", $"NOTE the row loaded as drawn ahead against the preview: {AheadDifference()}");
            Ok(ahead && whole && aheadShown <= 100,
                $"with row 1's slides all there, row 2's are drawn ahead ({ahead}); F11 brings them whole from the cache ({whole}: {Item()}), those in view shown " +
                $"{aheadShown} ms after it (100 at most; F11 itself {aheadSend} ms)");
            await Settle(500);
            Pick(0);
            form.CopyPreviewToOutput(); // the output on row 1 again, as the next steps expect
            await Settle(800);
        }
        else Log("LIVEVIEW", "NOTE SKIPPED the chapter timing: no Bible open in the copy");

        // What makes the preview's key differ from that of its row loaded as the ahead drawing loads it.
        string AheadDifference()
        {
            var preview = Gf.PreviewItem;
            var rows = Field<ListView>(form, "WorshipListItems")!.Items;
            var loaded = (SongSettings)typeof(FrmMain).GetMethod("LoadOrderItem", BindingFlags.NonPublic | BindingFlags.Static)!
                .Invoke(null, [rows, preview.CurItemNo - 1])!;
            static string Text(object value) => value is System.Collections.IEnumerable list and not string ? string.Join(",", list.Cast<object>()) : $"{value}";
            var differs = new System.Collections.Generic.List<string>();
            void Compare(string name, object a, object b) { if (Text(a) != Text(b)) differs.Add($"{name}: '{Text(a)}' / '{Text(b)}'"); }
            Compare("key", FrmMain.NextSlidesKey(preview), FrmMain.NextSlidesKey(loaded));
            Compare("Title", preview.Title, loaded.Title);
            Compare("CompleteLyrics", preview.CompleteLyrics.Length, loaded.CompleteLyrics.Length);
            Compare("UseDefaultFormat", preview.UseDefaultFormat, loaded.UseDefaultFormat);
            Compare("FontSizeFactor", preview.FontSizeFactor, loaded.FontSizeFactor);
            Compare("Lines", preview.LyricsAndNotationsList.Items.Count, loaded.LyricsAndNotationsList.Items.Count);
            Compare("PrevTitle", preview.PrevTitle, loaded.PrevTitle);
            Compare("NextTitle", preview.NextTitle, loaded.NextTitle);
            Compare("Slide", preview.Slide.Cast<int>().Take((preview.TotalSlides + 1) * preview.Slide.GetLength(1)), loaded.Slide.Cast<int>().Take((loaded.TotalSlides + 1) * loaded.Slide.GetLength(1)));
            foreach (var field in typeof(SongFormat).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                Compare("Format." + field.Name, field.GetValue(preview.Format), field.GetValue(loaded.Format));
            loaded.LyricsAndNotationsList.Dispose();
            return differs.Count == 0 ? "the same" : string.Join("; ", differs);
        }
        await ThumbPictureChecks(form, Ok, Pick, click);
        form.SetNextSlideRows(1);
        Call(form, "SaveLiveViewState");
        await Settle(500);
    }
}
