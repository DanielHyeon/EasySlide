// a075: the main window's live and preview pictures and the next slides' thumbnails are the output window's picture. A
// song with chords and a second region, the outline and the shadow on: its page live, the same page in the preview; the
// output window's picture against the live picture, the preview picture and the thumbnail, all at the thumbnail's pixel
// size (mean difference 6 at most, as Axicultuss). Pictures for a person go to logs\<Name>-a075\ (the output at its own
// pixels, to compare two runs). Then Ps 119's thumbnails are timed with these effects on. Results are [LIVEVIEW] lines.
using System;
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
        var keys = new[] { AxicultusSettingKeys.LyricsMonitorOutline, AxicultusSettingKeys.LyricsMonitorShadow,
            AxicultusSettingKeys.LyricsMonitorShowNotations, AxicultusSettingKeys.PreviewAreaShowNotations };
        var before = keys.Select(settings.Get).ToArray();
        string folder = Path.Combine(_logDirectory, Path.GetFileNameWithoutExtension(((FileStream)_log.BaseStream).Name) + "-a075");
        Directory.CreateDirectory(folder);
        try
        {
            foreach (var key in keys) settings.Set(key, true);
            await Exec("StopLiveCommand", null, 800);
            var row = await SongWithChordsAndRegion2();
            if (row is null) { Check(false, "pictures: no song with chords and a second region shown in the copy's library"); return; }
            await Exec("OpenOutputCommand", null, 1500);
            await Exec("GoLiveCommand", null, 2500);
            var output = _app.Windows.OfType<OutputWindow>().FirstOrDefault(w => w.IsVisible);
            var outputModel = output?.DataContext as OutputWindowViewModel;
            if (output is null || outputModel is null) { Check(false, "pictures: no output window"); return; }
            // A page of both regions, its chords shown.
            for (int step = 0; step < 4 && !(outputModel.SecondaryParagraph != null && outputModel.PrimaryParagraph?.NotationLines.Length > 0); step++)
                await Exec("NextOutputSlideCommand", null, 900);
            int page = _vm.Session.Current.CurrentLyricsPageIndex;
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(800);
            if (_vm.GoToPreviewLyricsPageCommand.CanExecute(page)) _vm.GoToPreviewLyricsPageCommand.Execute(page);
            var fill = Stopwatch.StartNew();
            while (_main.NextSlidesFillTime == null && fill.ElapsedMilliseconds < 60_000) await Idle(100);
            await Settle(1500); // the output's fade
            var thumbs = ((ItemsControl)_main.FindName("nextSlides")).Items.OfType<NextSlideThumb>().ToList();
            var thumb = thumbs.FirstOrDefault(t => t.PageIndex == page)?.Image as BitmapSource;
            var otherThumb = thumbs.FirstOrDefault(t => t.PageIndex != page)?.Image as BitmapSource;
            var outputRoot = (FrameworkElement)output.Content;
            var live = (FrameworkElement)_main.FindName("ClassicOutputBack");
            var preview = (FrameworkElement)_main.FindName("ClassicPreviewBack");
            string what = $"'{row.Title}' page {page + 1}/{_vm.LyricsPageCount}, output region 2 {outputModel.SecondaryParagraph != null}, " +
                $"chord lines {outputModel.PrimaryParagraph?.NotationLines.Length ?? 0}, outline {outputModel.BodyHasOutline}, shadow {outputModel.BodyHasShadow}";
            if (thumb is null) { Check(false, $"pictures: no thumbnail for {what}"); return; }

            // The output at its own pixels (two runs compared like with like), the pictures side by side at 640 wide.
            var dpi = VisualTreeHelper.GetDpi(output);
            SavePng(Shrink(outputRoot, (int)Math.Round(outputRoot.ActualWidth * dpi.DpiScaleX), (int)Math.Round(outputRoot.ActualHeight * dpi.DpiScaleY)), Path.Combine(folder, "output-full.png"));
            int wide = 640, high = (int)Math.Round(640 * outputRoot.ActualHeight / outputRoot.ActualWidth);
            SavePng(Shrink(outputRoot, wide, high), Path.Combine(folder, "output.png"));
            SavePng(Shrink(live, wide, high), Path.Combine(folder, "live.png"));
            SavePng(Shrink(preview, wide, high), Path.Combine(folder, "preview.png"));
            SavePng(new TransformedBitmap(thumb, new ScaleTransform(4, 4)), Path.Combine(folder, "thumbnail-x4.png"));
            SavePng(Shrink(outputRoot, thumb.PixelWidth, thumb.PixelHeight), Path.Combine(folder, "output-thumbnail-size-x4.png"), 4);
            // The big picture of a thumbnail's tooltip (a073 D6).
            var slides = (ItemsControl)_main.FindName("nextSlides");
            slides.UpdateLayout();
            if (slides.ItemContainerGenerator.ContainerFromIndex(thumbs.FindIndex(t => t.PageIndex == page)) is FrameworkElement container
                && VisualDescendants(container).OfType<Button>().FirstOrDefault() is { } button)
            {
                var opening = (System.Windows.Controls.ToolTipEventArgs)Activator.CreateInstance(typeof(System.Windows.Controls.ToolTipEventArgs),
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic, null, [true], null)!;
                typeof(MainWindow).GetMethod("NextSlide_ToolTipOpening", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(_main, [button, opening]);
                if (button.ToolTip is ToolTip { Content: Panel { Children: [Image { Source: BitmapSource zoom }, ..] } })
                    SavePng(zoom, Path.Combine(folder, "zoom.png"));
            }
            Log("PICTURE", $"a075 pictures in {folder}");

            var small = Shrink(outputRoot, thumb.PixelWidth, thumb.PixelHeight);
            double toLive = PictureDifference(small, Shrink(live, thumb.PixelWidth, thumb.PixelHeight));
            double toPreview = PictureDifference(small, Shrink(preview, thumb.PixelWidth, thumb.PixelHeight));
            double toThumb = PictureDifference(small, thumb);
            double toOther = otherThumb is null ? -1 : PictureDifference(small, otherThumb);
            Check(toLive <= 6 && toPreview <= 6 && toThumb <= 6 && toOther > toThumb,
                $"{what}: the output window's picture at the thumbnail's {thumb.PixelWidth}x{thumb.PixelHeight} px against the live picture {toLive:0.0}, " +
                $"the preview picture {toPreview:0.0}, the thumbnail {toThumb:0.0} (6 at most; another page's thumbnail {toOther:0.0})");

            // Ps 119 with these effects on (the liveview timing is that of the copy's settings).
            await Exec("StopLiveCommand", null, 800);
            var hit = (await _vm.FindUnifiedSearchHitsAsync("시 119")).FirstOrDefault(h => h.Kind == UnifiedSearchHitKind.Bible && h.IsChapterOnly);
            if (hit is null) { Log("LIVEVIEW", "NOTE SKIPPED Ps 119 with effects: no Bible in the copy"); return; }
            await _vm.OpenUnifiedSearchHitAsync(hit, send: false);
            await Settle(500);
            fill.Restart();
            while (_main.NextSlidesFillTime == null && fill.ElapsedMilliseconds < 180_000) await Idle(100);
            Log("LIVEVIEW", $"NOTE timing: '시 119' ({_vm.PreviewLyricsPages.Count} slides) with outline, shadow and chords on: filled in " +
                $"{_main.NextSlidesFillTime?.TotalMilliseconds:0} ms, in view {_main.NextSlidesTimes.Visible?.TotalMilliseconds:0} ms, the longest slide " +
                $"{_main.NextSlidesLongestDraw.TotalMilliseconds:0} ms: {_main.NextSlidesTimes.Describe(_main.NextSlidesFillTime)}");
        }
        finally
        {
            for (int i = 0; i < keys.Length; i++) settings.Set(keys[i], before[i]);
            await Settle(500);
        }
    }

    // The first library song with stored chords and a [region 2] that the preview shows with both regions and chords,
    // alone in the worship list and picked.
    private static async Task<LiveQueueItem?> SongWithChordsAndRegion2()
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
                if (detail is null || detail.Notations.Length == 0 || !detail.Lyrics.Contains("[region 2]")) continue;
                var item = new LiveQueueItem("song:" + song.SongId, detail.Title, LiveItemKinds.Song)
                {
                    Lyrics = detail.Lyrics, Notations = detail.Notations, SourceFolderNo = detail.FolderNo, Capo = detail.Capo,
                    Sequence = string.IsNullOrWhiteSpace(detail.Sequence) ? null : detail.Sequence,
                };
                _vm.LoadQueue([item]);
                await Settle(500);
                _vm.SelectedItem = _vm.Queue[0];
                await Settle(800);
                var sample = _main.PreviewSample;
                if (sample.SecondaryParagraph != null && sample.PrimaryParagraph?.NotationLines.Length > 0) return _vm.Queue[0];
                if (++tried >= 40) return null;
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
