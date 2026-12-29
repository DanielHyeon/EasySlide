// a075: the main window's live and preview pictures and the next slides' thumbnails are the output window's picture. A
// song with chords and a second region, the outline and the shadow on: its page live, the same page in the preview; the
// output window's picture against the live picture, the preview picture and the thumbnail, all at the thumbnail's pixel
// size (mean difference 6 at most, as Axicultuss). Pictures for a person go to logs\<Name>-a075\ (the output at its own
// pixels, to compare two runs). Then Ps 119's thumbnails are timed with these effects on. Results are [LIVEVIEW] lines.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Axicultus.Wpf;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private static async Task PictureMatchChecks(Action<bool, string> Check)
    {
        Ctx("liveview pictures");
        var settings = _sp.GetRequiredService<ISettingsService>();
        // What the output draws beyond the bare text: outline, shadow, chords, the title and verse headings, the panel's title
        // and item number (a075: the main window's pictures lacked them).
        var keys = new[] { AxicultusSettingKeys.LyricsMonitorOutline, AxicultusSettingKeys.LyricsMonitorShadow,
            AxicultusSettingKeys.LyricsMonitorShowNotations, AxicultusSettingKeys.PreviewAreaShowNotations,
            AxicultusSettingKeys.LyricsMonitorShowTitleHeading, AxicultusSettingKeys.LyricsMonitorShowVerseHeading,
            AxicultusSettingKeys.LyricsMonitorShowTitleOnPanel, AxicultusSettingKeys.LyricsMonitorShowItemNumber };
        var before = keys.Select(settings.Get).ToArray();
        bool firstOnlyBefore = settings.Get(AxicultusSettingKeys.LyricsMonitorTitleHeadingFirstScreenOnly);
        var regionsBefore = settings.Get(AxicultusSettingKeys.LyricsMonitorRegionDisplay); // (no region 2 showed with the copy's setting)
        string folder = Path.Combine(_logDirectory, Path.GetFileNameWithoutExtension(((FileStream)_log.BaseStream).Name) + "-a075");
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var key in keys) settings.Set(key, true);
            settings.Set(AxicultusSettingKeys.LyricsMonitorTitleHeadingFirstScreenOnly, false);
            settings.Set(AxicultusSettingKeys.LyricsMonitorRegionDisplay, LyricsRegionDisplay.Both);
            // The copy's one song with both chords and a second region is in a folder that hides region 2: a song of each.
            await ComparePictures(Check, folder, "chords", detail => detail.Notations.Length > 0,
                model => model.PrimaryParagraph?.NotationLines.Length > 0);
            await ComparePictures(Check, folder, "region2", detail => detail.Lyrics.Contains("[region 2]"),
                model => model.SecondaryParagraph != null);

            // Ps 119 with these effects on (the liveview timing is that of the copy's settings).
            Ctx("liveview pictures");
            await Exec("StopLiveCommand", null, 800);
            var hit = (await _vm.FindUnifiedSearchHitsAsync("시 119")).FirstOrDefault(h => h.Kind == UnifiedSearchHitKind.Bible && h.IsChapterOnly);
            if (hit is null) { Log("LIVEVIEW", "NOTE SKIPPED Ps 119 with effects: no Bible in the copy"); return; }
            await _vm.OpenUnifiedSearchHitAsync(hit, send: false);
            await Settle(500);
            var fill = Stopwatch.StartNew();
            while (_main.NextSlidesFillTime == null && fill.ElapsedMilliseconds < 180_000) await Idle(100);
            Log("LIVEVIEW", $"NOTE timing: '시 119' ({_vm.PreviewLyricsPages.Count} slides) with outline, shadow, chords and headings on: filled in " +
                $"{_main.NextSlidesFillTime?.TotalMilliseconds:0} ms, in view {_main.NextSlidesTimes.Visible?.TotalMilliseconds:0} ms, the longest slide " +
                $"{_main.NextSlidesLongestDraw.TotalMilliseconds:0} ms: {_main.NextSlidesTimes.Describe(_main.NextSlidesFillTime)}");
        }
        finally
        {
            // Its own rows again: a format setting changed with other rows under the list's name saves those as the list (a120).
            if (_vm.CurrentWorshipListName is { Length: > 0 } name) await _vm.LoadWorshipListAsync(name);
            for (int i = 0; i < keys.Length; i++) settings.Set(keys[i], before[i]);
            settings.Set(AxicultusSettingKeys.LyricsMonitorTitleHeadingFirstScreenOnly, firstOnlyBefore);
            settings.Set(AxicultusSettingKeys.LyricsMonitorRegionDisplay, regionsBefore);
            await Settle(500);
        }
    }

    // A library song the store marks (wanted) whose page shows it (shown), alone in the worship list and live; the output
    // window's picture against the live and preview pictures of the same page and its thumbnail.
    private static async Task ComparePictures(Action<bool, string> Check, string folder, string name,
        Func<Axicultus.Wpf.Data.SongDetail, bool> wanted, Func<OutputWindowViewModel, bool> shown)
    {
        Ctx("liveview pictures " + name);
        await Exec("StopLiveCommand", null, 800);
        var row = await LibrarySong(wanted, () => shown(_main.PreviewSample));
        if (row is null) { Check(false, $"pictures ({name}): no such song shown in the copy's library"); return; }
        await Exec("OpenOutputCommand", null, 1500);
        await Exec("GoLiveCommand", null, 2500);
        var output = _app.Windows.OfType<OutputWindow>().FirstOrDefault(w => w.IsVisible);
        if (output?.DataContext is not OutputWindowViewModel outputModel) { Check(false, $"pictures ({name}): no output window"); return; }
        for (int step = 0; step < 6 && !shown(outputModel); step++)
            await Exec("NextOutputSlideCommand", null, 900);
        int page = _vm.Session.Current.CurrentLyricsPageIndex;
        _vm.SelectedItem = _vm.Queue[0];
        await Settle(800);
        if (_vm.GoToPreviewLyricsPageCommand.CanExecute(page)) _vm.GoToPreviewLyricsPageCommand.Execute(page);
        var fill = Stopwatch.StartNew();
        while (_main.NextSlidesFillTime == null && fill.ElapsedMilliseconds < 60_000) await Idle(100);
        await Settle(1500); // the output's fade
        var slides = (ItemsControl)_main.FindName("nextSlides");
        var thumbs = slides.Items.OfType<NextSlideThumb>().ToList();
        var thumb = thumbs.FirstOrDefault(t => t.PageIndex == page)?.Image as BitmapSource;
        var otherThumb = thumbs.FirstOrDefault(t => t.PageIndex != page)?.Image as BitmapSource;
        var outputRoot = (FrameworkElement)output.Content;
        var live = (FrameworkElement)_main.FindName("ClassicOutputBack");
        // The live picture's LIVE/STANDBY label lies over the scene for the operator: the scene itself is compared.
        var liveScene = _main.FindName("ClassicOutputScene") as FrameworkElement ?? live;
        var preview = (FrameworkElement)_main.FindName("ClassicPreviewBack");
        string what = $"{name}: '{row.Title}' page {page + 1}/{_vm.LyricsPageCount} (output region 2 {outputModel.SecondaryParagraph != null}, " +
            $"chord lines {outputModel.PrimaryParagraph?.NotationLines.Length ?? 0}, outline {outputModel.BodyHasOutline}, shadow {outputModel.BodyHasShadow})";
        if (thumb is null) { Check(false, $"pictures: no thumbnail for {what}"); return; }

        // The output at its own pixels (two runs compared like with like), the pictures side by side at 640 wide.
        var dpi = VisualTreeHelper.GetDpi(output);
        SavePng(Shrink(outputRoot, (int)Math.Round(outputRoot.ActualWidth * dpi.DpiScaleX), (int)Math.Round(outputRoot.ActualHeight * dpi.DpiScaleY)), Path.Combine(folder, name + "-output-full.png"));
        int wide = 640, high = (int)Math.Round(640 * outputRoot.ActualHeight / outputRoot.ActualWidth);
        SavePng(Shrink(outputRoot, wide, high), Path.Combine(folder, name + "-output.png"));
        SavePng(Shrink(live, wide, high), Path.Combine(folder, name + "-live.png"));
        SavePng(Shrink(preview, wide, high), Path.Combine(folder, name + "-preview.png"));
        SavePng(new TransformedBitmap(thumb, new ScaleTransform(4, 4)), Path.Combine(folder, name + "-thumbnail-x4.png"));
        SavePng(Shrink(outputRoot, thumb.PixelWidth, thumb.PixelHeight), Path.Combine(folder, name + "-output-thumbnail-size-x4.png"), 4);
        // The big picture of a thumbnail's tooltip (a073 D6).
        BitmapSource? zoomed = null;
        slides.UpdateLayout();
        if (slides.ItemContainerGenerator.ContainerFromIndex(thumbs.FindIndex(t => t.PageIndex == page)) is FrameworkElement container
            && VisualDescendants(container).OfType<Button>().FirstOrDefault() is { } button)
        {
            var opening = (ToolTipEventArgs)Activator.CreateInstance(typeof(ToolTipEventArgs),
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, [true], null)!;
            typeof(MainWindow).GetMethod("NextSlide_ToolTipOpening", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(_main, [button, opening]);
            if (button.ToolTip is ToolTip { Content: Panel { Children: [Image { Source: BitmapSource zoom }, ..] } })
            {
                SavePng(zoom, Path.Combine(folder, name + "-zoom.png"));
                zoomed = zoom;
            }
        }
        Log("PICTURE", $"a075 {name} pictures in {folder}");

        // The live and preview pictures at 640 wide (at a thumbnail's size a missing heading or chord row is a few pixels),
        // the thumbnail at its own size, the hover picture at its own.
        var big = Shrink(outputRoot, wide, high);
        double toLive = PictureDifference(big, Shrink(liveScene, wide, high));
        double toPreview = PictureDifference(big, Shrink(preview, wide, high));
        var small = Shrink(outputRoot, thumb.PixelWidth, thumb.PixelHeight);
        double toThumb = PictureDifference(small, thumb);
        double toOther = otherThumb is null ? -1 : PictureDifference(small, otherThumb);
        double toZoom = zoomed is null ? -1 : PictureDifference(Shrink(outputRoot, zoomed.PixelWidth, zoomed.PixelHeight), zoomed);
        // A mean over a mostly plain background hides a missing heading (the old pictures were 5.9 off): the parts the output
        // shows must show in the live and preview pictures, and the thumbnails are drawn with the output's own scene.
        var outputParts = PictureParts(outputRoot);
        string Missing(FrameworkElement picture) { var parts = PictureParts(picture); return string.Join(", ", outputParts.Where(p => !parts.Contains(p))); }
        string liveMissing = Missing(live), previewMissing = Missing(preview);
        var sceneOf = typeof(MainWindow).GetMethod("NextSlideScene", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        using var probe = new OutputWindowViewModel();
        var thumbScene = sceneOf.Invoke(sceneOf.IsStatic ? null : _main, [probe])?.GetType();
        Check(liveMissing.Length == 0 && previewMissing.Length == 0 && thumbScene == outputRoot.GetType(),
            $"{what}: the output shows [{string.Join(", ", outputParts)}]; the live picture lacks [{liveMissing}], the preview picture lacks " +
            $"[{previewMissing}]; the thumbnails are drawn with {thumbScene?.Name}, the output window with {outputRoot.GetType().Name}");
        Check(shown(outputModel) && toLive <= 6 && toPreview <= 6 && toThumb <= 6 && (otherThumb is null || toOther > toThumb) && zoomed != null && toZoom <= 6,
            $"{what}: the output window's picture against the live picture {toLive:0.0} and the preview picture {toPreview:0.0} at {wide}x{high} px, " +
            $"the thumbnail {toThumb:0.0} at {thumb.PixelWidth}x{thumb.PixelHeight} px, the hover picture {toZoom:0.0} at " +
            $"{zoomed?.PixelWidth}x{zoomed?.PixelHeight} px (6 at most; another page's thumbnail {toOther:0.0})");
    }

    // The parts of a slide's picture that are shown in an element's tree: chord rows, region 2, the headings, the panel's
    // texts, the outline.
    private static HashSet<string> PictureParts(FrameworkElement root)
    {
        string[] named = ["TitleHeadingVisibility", "VerseHeadingVisibility", "TitleOnPanelVisibility", "ItemNumberVisibility",
            "CopyrightVisibility", "PositionIndicatorVisibility", "ReferenceAlertVisibility", "PlainOutlineVisibility", "InterlaceVisibility"];
        var parts = new HashSet<string>();
        foreach (var element in VisualDescendants(root).OfType<FrameworkElement>().Where(e => e.IsVisible && e.RenderSize.Height > 0))
        {
            if (System.Windows.Data.BindingOperations.GetBindingExpression(element, UIElement.VisibilityProperty)?.ParentBinding.Path.Path is { } path && named.Contains(path))
                parts.Add(path.Replace("Visibility", ""));
            if (element is Axicultus.Wpf.Controls.LyricParagraphSurface { Paragraph: { } paragraph } surface)
            {
                if (paragraph.NotationLines.Length > 0) parts.Add("chords");
                if (System.Windows.Data.BindingOperations.GetBindingExpression(surface, Axicultus.Wpf.Controls.LyricParagraphSurface.ParagraphProperty)?.ParentBinding.Path.Path == "SecondaryParagraph")
                    parts.Add("region 2");
                if (paragraph.Outline) parts.Add("outline");
            }
        }
        return parts;
    }

    // The first library song the store marks (wanted) that the preview then shows (shown) on one of its first pages,
    // alone in the worship list and picked.
    private static async Task<LiveQueueItem?> LibrarySong(Func<Axicultus.Wpf.Data.SongDetail, bool> wanted, Func<bool> shown)
    {
        var db = _vm.Library.DatabasePath;
        var repo = _sp.GetRequiredService<Axicultus.Wpf.Data.IAdminDatabaseRepository>();
        var details = _sp.GetRequiredService<Axicultus.Wpf.Data.IAdminSongDetailRepository>();
        int tried = 0;
        foreach (var folder in await repo.GetSongFoldersAsync(db))
            foreach (var song in await repo.GetSongsAsync(db, folder.FolderNo))
            {
                System.Threading.Interlocked.Exchange(ref _lastProgress, Environment.TickCount64);
                var detail = await details.GetSongDetailAsync(db, song.SongId);
                if (detail is null || !wanted(detail)) continue;
                var item = new LiveQueueItem("song:" + song.SongId, detail.Title, LiveItemKinds.Song)
                {
                    Lyrics = detail.Lyrics, Notations = detail.Notations, SourceFolderNo = detail.FolderNo, Capo = detail.Capo,
                    Sequence = string.IsNullOrWhiteSpace(detail.Sequence) ? null : detail.Sequence,
                };
                _vm.LoadQueue([item]);
                await Settle(500);
                _vm.SelectedItem = _vm.Queue[0];
                await Settle(800);
                for (int page = 1; page < Math.Min(4, _vm.PreviewLyricsPages.Count) && !shown(); page++)
                {
                    _vm.GoToPreviewLyricsPageCommand.Execute(page);
                    await Settle(300);
                }
                if (shown()) return _vm.Queue[0];
                Log("LIVEVIEW", $"NOTE pictures: song {song.SongId} '{detail.Title}' (folder {detail.FolderNo}) is not shown so in the preview");
                if (++tried >= 20) return null;
                break; // a folder's layout decides it (region 2 hidden): the next folder
            }
        return null;
    }

    // An element's picture at a pixel size (a brush: RenderTargetBitmap of the element itself keeps its offset).
    private static BitmapSource Shrink(FrameworkElement element, int width, int height)
    {
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
            context.DrawRectangle(new VisualBrush(element) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute,
                Viewbox = new Rect(element.RenderSize) }, null, new Rect(0, 0, width, height));
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    private static void SavePng(BitmapSource picture, string path, int scale = 1)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(scale == 1 ? picture : new TransformedBitmap(picture, new ScaleTransform(scale, scale))));
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
