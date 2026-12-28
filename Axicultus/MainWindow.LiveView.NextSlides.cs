using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Axicultus.Core;
using Axicultus.Interop;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Shell;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Axicultus.Wpf;

/// <summary>A text item's slide in the next slides' rows (a PowerPoint item's rows show its own slide thumbnails).</summary>
public sealed partial class NextSlideThumb(int pageIndex) : ObservableObject
{
    public int PageIndex { get; } = pageIndex;
    public int SlideNumber => PageIndex + 1;
    [ObservableProperty] private ImageSource? _image;
    [ObservableProperty] private bool _isCurrent;
    public string VerseMark { get; init; } = ""; // a073 D5 (VerseMarks)
}

// a066 (a065 mirror, FrmMain.LiveView.NextSlides.cs): with the preview column collapsed, the preview item's slides as
// thumbnails under the live picture, one row (the default, scrolled sideways) or two (the second continues the first).
// a076: under the whole output column, over the next strip, so under the caption tab too (a thumbnail there takes no keyboard).
// The grip over them: 12 DIP up two rows, down one; a double click toggles; saved (NextSlideRows). A click picks the
// preview slide (highlighted), a double click does what it does in the preview column: nothing is sent.
// A text item's slides are drawn as the preview draws them (its page projection, a sample screen of their own) from the
// item as it was when its slides were asked for, a few at a time at background priority between the operator's input
// (those in view first, never while a send runs; a070), kept for the last few items and drawn again when the text, format
// or paging changes. With nothing left to draw, the row F11 brings next is drawn ahead (a070). A PowerPoint item shows the
// slide pictures its preview exported; any other item its preview picture.
public partial class MainWindow
{
    internal const double NextSlidesGripSnap = 12;
    internal const double NextSlideHeight = 60; // the thumbnail with its frame, as a066
    private const int NextSlidesKept = 6; // items whose slide pictures are kept
    private const int NextSlideTries = 3; // times a slide that cannot be drawn is tried (a078), and again when its item comes back
    private const int NextSlideRetryAfter = 400; // ms before the next try (what failed may pass)
    private static readonly DrawingImage NotDrawn = new(); // its empty frame

    private double? _nextGripFrom;
    private readonly ObservableCollection<NextSlideThumb> _nextSlideThumbs = [];
    private readonly List<(string Key, ImageSource?[] Pictures)> _nextSlidesCache = []; // the newest last
    private string? _nextSlidesKey;
    private NextSlidesJob? _nextSlidesJob;
    private DispatcherTimer? _nextSlidesTimer;
    private bool _nextSlidesRefreshQueued;
    private bool _nextSlidesContinued; // a drawing queued right after the last (the timer is the fallback)
    private string? _aheadFor; // the preview item (its key) and the row drawn ahead after it
    private static readonly TimeSpan NextSlidesBudget = TimeSpan.FromMilliseconds(15); // a turn's drawing at most (and one slide more)
    private int _settingsRevision;

    /// <summary>How long the last item's slides took to draw (the harness reports it): null while they are drawn, zero
    /// when there was nothing to draw.</summary>
    internal TimeSpan? NextSlidesFillTime { get; private set; } = TimeSpan.Zero;

    /// <summary>The longest one slide of the last item took to draw (a key pressed meanwhile waits for it at most).</summary>
    internal TimeSpan NextSlidesLongestDraw { get; private set; }

    /// <summary>The last item's fill in detail (a070, the harness reports it).</summary>
    internal NextSlidesTimes NextSlidesTimes { get; private set; } = new() { Visible = TimeSpan.Zero };

    internal bool IsDrawingNextSlides => _nextSlidesJob != null;

    // The drawing of an item's slides: the item as asked for, its pages, and a sample screen of its own. Ahead: the next
    // row, drawn into the cache only (no thumbnails, no times).
    private sealed class NextSlidesJob(LiveQueueItem item, int[] pages, ImageSource?[] pictures, OutputWindowViewModel sample, FrameworkElement scene,
        NextSlidesTimes times, bool ahead = false)
    {
        internal NextSlidesTimes Times { get; } = times;
        internal bool Ahead { get; } = ahead;
        internal LiveQueueItem Item { get; } = item;
        internal int[] Pages { get; } = pages;
        internal ImageSource?[] Pictures { get; } = pictures;
        internal OutputWindowViewModel Sample { get; } = sample;
        internal FrameworkElement Scene { get; } = scene;
        internal Stopwatch Clock { get; } = Stopwatch.StartNew();
        internal int Tries { get; set; } = 1;
        internal long NotBefore { get; set; } // (Environment.TickCount64)
    }

    private void NextSlides_Loaded()
    {
        nextSlides.ItemsSource = _nextSlideThumbs;
        ApplyNextSlideRows(refit: false);
        _viewModel.PreviewLyricsPages.CollectionChanged += (_, _) => QueueNextSlidesRefresh();
        _viewModel.PowerPoint.Thumbnails.CollectionChanged += (_, _) => QueueNextSlidesRefresh();
        if (_settings != null) _settings.SettingsChanged += NextSlides_SettingsChanged;
        Closed += (_, _) =>
        {
            if (_settings != null) _settings.SettingsChanged -= NextSlides_SettingsChanged;
            StopNextSlides();
        };
        QueueNextSlidesRefresh();
    }

    // Any setting may change how a slide is drawn (the list's format, the toggles): drawn again, except for the window's own state.
    private void NextSlides_SettingsChanged(object? sender, Settings.SettingsChangedEventArgs e)
    {
        if (e.ChangedKeys.All(key => key.StartsWith("general.main", StringComparison.Ordinal))) return;
        _settingsRevision++;
        Dispatcher.BeginInvoke(QueueNextSlidesRefresh);
    }

    private void NextSlides_PropertyChanged(string? property)
    {
        if (property == nameof(MainViewModel.NextSlideRows) && IsLoaded) ApplyNextSlideRows(refit: true);
        if (property == nameof(MainViewModel.SampleScreenHeight) && IsLoaded) ApplyNextSlideRows(refit: false);
        if (property == nameof(MainViewModel.IsNextSlidesShown) && IsLoaded) RefitOutputPictureSoon(); // (the picture takes the row's height)
        if (property is nameof(MainViewModel.PreviewPanelItem) or nameof(MainViewModel.LyricsPageIndex) or nameof(MainViewModel.IsNextSlidesShown)
            or nameof(MainViewModel.AudiencePlacement) or nameof(MainViewModel.SampleScreenHeight) or nameof(MainViewModel.PreviewAreaShowNotations))
            QueueNextSlidesRefresh();
    }

    private void QueueNextSlidesRefresh()
    {
        if (_nextSlidesRefreshQueued || !IsLoaded) return;
        _nextSlidesRefreshQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            _nextSlidesRefreshQueued = false;
            RefreshNextSlides();
        });
    }

    // One row or two: the scroll direction, the height, the thumbnail's width at the output's shape.
    private void ApplyNextSlideRows(bool refit)
    {
        bool two = _viewModel.NextSlideRows > 1;
        nextSlidesScroll.HorizontalScrollBarVisibility = two ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
        nextSlidesScroll.VerticalScrollBarVisibility = two ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        const double row = NextSlideHeight + 4; // the thumbnail and its margins
        nextSlidesScroll.Height = nextSlidesScroll.Padding.Top + (two ? 2 * row : row + SystemParameters.HorizontalScrollBarHeight);
        nextSlides.Tag = NextSlideWidth(_viewModel.SampleScreenHeight);
        // The strip's small picture: the scene alone. Without it the brush takes in whatever the scene's parts draw past its
        // edges (cut off there, not for the brush), and the picture was a few pixels in a black box.
        nextThumbPicture.Viewbox = SceneArea;
        SizeNextPicture();
        if (refit) RefitOutputPictureSoon();
    }

    private Rect SceneArea => new(0, 0, 960, Math.Max(1, _viewModel.SampleScreenHeight));

    /// <summary>The thumbnail's width with its 3 DIP frame: the picture inside at the sample screen's shape.</summary>
    internal static double NextSlideWidth(double sampleScreenHeight)
        => Math.Round((NextSlideHeight - 6) * 960 / (sampleScreenHeight > 0 ? sampleScreenHeight : 540)) + 6;

    private void NextSlidesGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // not the output pane's keyboard surface
        _nextGripFrom = null;
        if (e.ClickCount > 1)
        {
            _viewModel.NextSlideRows = 3 - _viewModel.NextSlideRows;
            return;
        }
        if (!nextSlidesGrip.CaptureMouse()) return;
        _nextGripFrom = e.GetPosition(this).Y;
        _beforeNextGrip = (_viewModel.NextSlideRows, OutputTopControlRow.Height, OutputBottomScreenRow.Height, _livePictureRows is null, _refitOutputWhenShown);
    }

    private (int Rows, GridLength List, GridLength Picture, bool PictureShown, bool RefitWhenShown) _beforeNextGrip;

    // a119: Esc in the drag: all as at the press. The rows (saved again as they were), and what each change of them moved: the
    // live list over the picture, or the refit kept for later. (The slides' scroll comes back by itself.)
    private void CancelNextSlidesDrag()
    {
        nextSlidesGrip.ReleaseMouseCapture(); // (NextSlidesGrip_LostMouseCapture ends the drag)
        var before = _beforeNextGrip;
        _viewModel.NextSlideRows = before.Rows;
        // At the refits' own priority: after those the changes of the rows, this one too, have asked for.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (before.PictureShown != _livePictureRows is null) return; // (the picture hidden or shown meanwhile: another split)
            (OutputTopControlRow.Height, OutputBottomScreenRow.Height) = (before.List, before.Picture);
            _refitOutputWhenShown = before.RefitWhenShown;
        });
    }

    // The snap is on the move; the release decides nothing (a drag may go on past a snap).
    private void NextSlidesGrip_MouseMove(object sender, MouseEventArgs e)
    {
        if (_nextGripFrom is not double from) return;
        double y = e.GetPosition(this).Y;
        if (NextRowsAfterDrag(_viewModel.NextSlideRows, from, y) is not int rows) return;
        _nextGripFrom = y;
        _viewModel.NextSlideRows = rows;
    }

    /// <summary>The grip dragged from <paramref name="from"/> to <paramref name="y"/>: two rows after 12 DIP up, one
    /// after 12 DIP down; null while it stays.</summary>
    internal static int? NextRowsAfterDrag(int rows, double from, double y)
        => rows > 1 ? (y >= from + NextSlidesGripSnap ? 1 : null) : (y <= from - NextSlidesGripSnap ? 2 : null);

    private void NextSlidesGrip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _nextGripFrom = null;
        nextSlidesGrip.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void NextSlidesGrip_LostMouseCapture(object sender, MouseEventArgs e) => _nextGripFrom = null;

    private void NextSlide_Click(object sender, RoutedEventArgs e) => PickNextSlide(sender, twice: false);

    // a073 D6: the slide 320 DIP wide in the thumbnail's tooltip. A text page is drawn again at that size (the row's
    // pictures are drawn at the thumbnail's pixels); a deck's slide and an item's own picture are shown as they are.
    internal const double NextSlideZoomWidth = 320;

    private void NextSlide_ToolTipOpening(object sender, ToolTipEventArgs e)
    {
        if (sender is not FrameworkElement { ToolTip: ToolTip { Content: Panel { Children: [Image zoom, ..] } } } button) return;
        var pages = _viewModel.PreviewLyricsPages;
        zoom.Source = button.DataContext switch
        {
            NextSlideThumb page when pages.Count > 0 && _viewModel.PreviewPanelItem is { } item && pages.Any(p => p.PageIndex == page.PageIndex)
                => DrawZoomedSlide(item, pages, page.PageIndex),
            NextSlideThumb picture => picture.Image,
            PowerPointSlideThumbnail slide => slide.Image,
            _ => null,
        };
    }

    private ImageSource? DrawZoomedSlide(LiveQueueItem item, IReadOnlyList<OperatorLyricsPageCard> pages, int page)
    {
        var job = NewNextSlidesJob(item, pages, new ImageSource?[pages.Count], new NextSlidesTimes());
        try { return DrawSlidePicture(job, page, NextSlideZoomWidth * Math.Max(1, _viewModel.SampleScreenHeight) / 960); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or OutOfMemoryException)
        {
            Debug.WriteLine($"Slide {page + 1} not drawn big: {error.Message}");
            return null;
        }
        finally { job.Sample.Dispose(); }
    }

    private void NextSlide_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        PickNextSlide(sender, twice: true);
        e.Handled = true;
    }

    // As the preview column's thumbnails: a text page is picked (twice too); a PowerPoint slide is picked, and a double
    // click shows it again in the preview. Neither sends.
    private void PickNextSlide(object sender, bool twice)
    {
        switch ((sender as FrameworkElement)?.DataContext)
        {
            case NextSlideThumb page when _viewModel.GoToPreviewLyricsPageCommand.CanExecute(page.PageIndex):
                _viewModel.GoToPreviewLyricsPageCommand.Execute(page.PageIndex);
                break;
            case PowerPointSlideThumbnail slide:
                var command = twice ? _viewModel.ReplayPreviewPowerPointSlideCommand : _viewModel.GoToSlideCommand;
                if (command.CanExecute(slide.SlideNumber)) command.Execute(slide.SlideNumber);
                break;
        }
    }

    /// <summary>The thumbnails follow the preview item: its slides again when its text, format or paging changed, else
    /// the highlight.</summary>
    private void RefreshNextSlides()
    {
        if (!_viewModel.IsNextSlidesShown)
        {
            _nextSlidesTimer?.Stop();
            return;
        }
        var item = _viewModel.PreviewPanelItem;
        if (item is { Kind: LiveItemKinds.PowerPoint })
        {
            // (a text item's key differs: its slides are loaded when it comes; the next row drawn ahead goes on meanwhile)
            if (_nextSlidesKey != $"P|{item.Id}")
            {
                StopNextSlides();
                _nextSlidesKey = $"P|{item.Id}";
                NextSlidesFillTime = TimeSpan.Zero;
                NextSlidesTimes = new() { Visible = TimeSpan.Zero };
            }
            StartNextSlidesTimer();
            if (!ReferenceEquals(nextSlides.ItemsSource, _viewModel.PowerPoint.Thumbnails)) nextSlides.ItemsSource = _viewModel.PowerPoint.Thumbnails;
            ScrollToNextSlide(_viewModel.PowerPoint.Thumbnails.FirstOrDefault(slide => slide.IsCurrent));
            return;
        }
        if (!ReferenceEquals(nextSlides.ItemsSource, _nextSlideThumbs)) nextSlides.ItemsSource = _nextSlideThumbs;
        var pages = _viewModel.PreviewLyricsPages;
        string key = NextSlidesKey(item, pages, _settingsRevision, OutputWindowViewModel.SceneSize(_viewModel.AudienceState), _viewModel.SampleScreenHeight);
        if (key != _nextSlidesKey) LoadNextSlides(item!, pages, key);
        StartNextSlidesTimer(); // (stopped while hidden; with nothing to draw, the next row is drawn ahead)
        int current = pages.FirstOrDefault(page => page.IsCurrent)?.PageIndex ?? 0;
        NextSlideThumb? selected = null;
        foreach (var thumb in _nextSlideThumbs)
        {
            thumb.IsCurrent = thumb.PageIndex == current;
            if (thumb.IsCurrent) selected = thumb;
        }
        ScrollToNextSlide(selected);
    }

    /// <summary>What a text item's slides are drawn from: the item (its text and format), its pages, the settings and the
    /// output's size in DIP (a075: the scene is laid out at it, so a display's scaling counts). Not the page shown. Empty
    /// when there is nothing to show.</summary>
    internal static string NextSlidesKey(LiveQueueItem? item, IReadOnlyList<OperatorLyricsPageCard> pages, int settingsRevision, Size scene, double sampleHeight)
    {
        if (item is null) return "";
        var hash = new HashCode();
        hash.Add(item); // by reference: an edit (text, format) replaces the row, a text file's new text its pages; picking a page does not
        hash.Add(item.FormatData); // (an info screen's row takes its file's new look in place)
        foreach (var page in pages)
        {
            hash.Add(page.PageIndex);
            hash.Add(page.BodyText);
            hash.Add(page.SectionHeading);
        }
        hash.Add((settingsRevision, scene.Width, scene.Height, sampleHeight));
        return $"{item.Id}|{pages.Count}|{hash.ToHashCode():x8}";
    }

    private void LoadNextSlides(LiveQueueItem item, IReadOnlyList<OperatorLyricsPageCard> pages, string key)
    {
        StopNextSlides(); // (what it drew stays in the cache)
        _nextSlidesKey = key;
        NextSlidesFillTime = TimeSpan.Zero;
        NextSlidesTimes = new() { Visible = TimeSpan.Zero };
        _nextSlideThumbs.Clear();
        if (pages.Count == 0)
        {
            // Not paged (a picture, a video): its preview picture, as it is drawn; no thumbnail for one without (a078).
            if (!_viewModel.HasNextPicture) return;
            var scene = ClassicPreviewScene;
            var picture = new DrawingImage(new GeometryDrawing(new VisualBrush(scene) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = SceneArea }, null, new RectangleGeometry(SceneArea)));
            _nextSlideThumbs.Add(new NextSlideThumb(0) { Image = picture });
            return;
        }
        var pictures = CachedNextSlides(key, pages.Count);
        for (int i = 0; i < pages.Count; i++)
            _nextSlideThumbs.Add(new NextSlideThumb(pages[i].PageIndex) { Image = pictures[i], VerseMark = VerseMarks.ForHeading(pages[i].SectionHeading) });
        NextSlidesTimes.FromCache = !pictures.Contains(null);
        if (!pictures.Contains(null)) return;
        NextSlidesFillTime = null;
        NextSlidesTimes.Visible = null;
        NextSlidesLongestDraw = TimeSpan.Zero;
        _nextSlidesJob = NewNextSlidesJob(item, pages, pictures, NextSlidesTimes);
    }

    private NextSlidesJob NewNextSlidesJob(LiveQueueItem item, IReadOnlyList<OperatorLyricsPageCard> pages, ImageSource?[] pictures, NextSlidesTimes times, bool ahead = false)
    {
        var sample = new OutputWindowViewModel(_outputRenderer, _settings);
        return new NextSlidesJob(item, [.. pages.Select(page => page.PageIndex)], pictures, sample, NextSlideScene(sample), times, ahead);
    }

    // The timer is the fallback (after a send, after input): while there is work and the thread is free, each turn queues
    // the next at background priority, after input and rendering.
    private void StartNextSlidesTimer()
    {
        _nextSlidesTimer ??= NewNextSlidesTimer();
        _nextSlidesTimer.Start();
    }

    private DispatcherTimer NewNextSlidesTimer()
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(30) };
        timer.Tick += (_, _) => DrawNextSlides();
        return timer;
    }

    // An item's pictures drawn before (moved to the newest), or a new empty list (the oldest item's dropped).
    private ImageSource?[] CachedNextSlides(string key, int count)
    {
        int at = _nextSlidesCache.FindIndex(entry => entry.Key == key);
        var found = at >= 0 ? _nextSlidesCache[at] : (key, new ImageSource?[count]);
        if (at >= 0) _nextSlidesCache.RemoveAt(at);
        _nextSlidesCache.Add(found);
        while (_nextSlidesCache.Count > NextSlidesKept) _nextSlidesCache.RemoveAt(0);
        DrawAgain(found.Item2);
        return found.Item2;
    }

    // The slides that could not be drawn are to be drawn again; false when there are none.
    private static bool DrawAgain(ImageSource?[] pictures)
    {
        bool any = false;
        for (int i = 0; i < pictures.Length; i++)
            if (ReferenceEquals(pictures[i], NotDrawn)) (pictures[i], any) = (null, true);
        return any;
    }

    private void StopNextSlides()
    {
        _nextSlidesTimer?.Stop();
        if (_nextSlidesJob is { Ahead: true }) _aheadFor = null; // stopped before it was done: started again (it goes on from the cache)
        _nextSlidesJob?.Sample.Dispose();
        _nextSlidesJob = null;
    }

    private void ScrollToNextSlide(object? slide)
    {
        if (slide != null && nextSlides.ItemContainerGenerator.ContainerFromItem(slide) is FrameworkElement container) container.BringIntoView();
    }

    // Slides drawn for up to NextSlidesBudget a turn, the next one not started while input waits: one in view first, then
    // from the picked slide on, then from the first. Not while a send runs: F11 waits for one slide at most. With the
    // item's slides all drawn, the next row is drawn ahead.
    private void DrawNextSlides()
    {
        if (!_viewModel.IsNextSlidesShown)
        {
            _nextSlidesTimer?.Stop();
            return;
        }
        if (_viewModel.IsSendRunning) return;
        if (_nextSlidesJob is not { } job)
        {
            if (!StartNextSlidesAhead()) _nextSlidesTimer?.Stop();
            return; // drawn from the next turn
        }
        if (job.NotBefore > Environment.TickCount64) return; // (the timer comes back)
        IdleWork.Run(() => job == _nextSlidesJob && _viewModel.IsNextSlidesShown && !_viewModel.IsSendRunning, () => DrawNextSlide(job),
            NextSlidesBudget, IdleWork.InputWaiting);
        if (_nextSlidesJob != null && !_nextSlidesContinued && !IdleWork.InputWaiting())
        {
            _nextSlidesContinued = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                _nextSlidesContinued = false;
                DrawNextSlides();
            });
        }
    }

    // One slide of the job, shown at once. False when the job is done, or waits to try again.
    private bool DrawNextSlide(NextSlidesJob job)
    {
        int index = job.Ahead ? Array.IndexOf(job.Pictures, null) : NextSlideToDraw(job.Pictures);
        if (index < 0)
        {
            if (job.Tries < NextSlideTries && DrawAgain(job.Pictures)) // (after the others)
            {
                job.Tries++;
                job.NotBefore = Environment.TickCount64 + NextSlideRetryAfter;
                return false;
            }
            if (!job.Ahead)
            {
                NextSlidesFillTime = job.Clock.Elapsed;
                Debug.WriteLine($"Next slides: {job.Pictures.Length} drawn in {job.Clock.ElapsedMilliseconds} ms ({job.Times.Describe(NextSlidesFillTime)})");
            }
            job.Sample.Dispose();
            _nextSlidesJob = null;
            return false;
        }
        long started = Stopwatch.GetTimestamp();
        try { job.Pictures[index] = DrawSlidePicture(job, job.Pages[index]); }
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or OutOfMemoryException)
        {
            job.Pictures[index] = NotDrawn;
            Debug.WriteLine($"Next slide {index + 1} not drawn: {error.Message}");
        }
        if (job.Ahead) return true;
        var took = Stopwatch.GetElapsedTime(started);
        if (took > NextSlidesLongestDraw) NextSlidesLongestDraw = took;
        var times = job.Times;
        long shown = Stopwatch.GetTimestamp();
        if (index < _nextSlideThumbs.Count && _nextSlideThumbs[index].PageIndex == job.Pages[index]) _nextSlideThumbs[index].Image = job.Pictures[index];
        times.Show += Stopwatch.GetElapsedTime(shown);
        times.Drawn++;
        if (times.Visible == null && NextSlideInView(job.Pictures) < 0) times.Visible = job.Clock.Elapsed;
        return true;
    }

    // With the preview item's slides all there, the row F11 brings next is drawn ahead into the cache, once per preview
    // item and row: a paged text item only (a PowerPoint item shows its own thumbnails).
    private bool StartNextSlidesAhead()
    {
        var next = _viewModel.RowAfterSend();
        string aheadFor = $"{_nextSlidesKey}|{next?.Id}";
        if (aheadFor == _aheadFor) return false;
        _aheadFor = aheadFor;
        if (next == null || LiveItemKindMatcher.IsPowerPoint(next.Kind)) return false;
        var pages = _viewModel.PreviewPagesOf(next);
        if (pages.Count == 0) return false;
        string key = NextSlidesKey(next, pages, _settingsRevision, OutputWindowViewModel.SceneSize(_viewModel.AudienceState), _viewModel.SampleScreenHeight);
        if (key == _nextSlidesKey) return false;
        var pictures = CachedNextSlides(key, pages.Count);
        if (!pictures.Contains(null)) return false;
        _nextSlidesJob = NewNextSlidesJob(next, pages, pictures, new NextSlidesTimes(), ahead: true);
        return true;
    }

    // The first slide in view not drawn yet, or -1.
    private int NextSlideInView(ImageSource?[] pictures)
    {
        var view = new Rect(0, 0, nextSlidesScroll.ViewportWidth, nextSlidesScroll.ViewportHeight);
        for (int i = 0; i < pictures.Length; i++)
        {
            if (pictures[i] != null || nextSlides.ItemContainerGenerator.ContainerFromIndex(i) is not FrameworkElement container || !container.IsVisible) continue;
            var bounds = container.TransformToAncestor(nextSlidesScroll).TransformBounds(new Rect(container.RenderSize));
            if (bounds.IntersectsWith(view)) return i;
        }
        return -1;
    }

    private int NextSlideToDraw(ImageSource?[] pictures)
    {
        int inView = NextSlideInView(pictures);
        if (inView >= 0) return inView;
        int from = Math.Max(0, _nextSlideThumbs.ToList().FindIndex(thumb => thumb.IsCurrent));
        for (int n = 0; n < pictures.Length; n++)
        {
            int i = (from + n) % pictures.Length;
            if (pictures[i] == null) return i;
        }
        return -1;
    }

    // The page drawn as the preview draws it (RefreshSample): the output's scene laid out at the output's size (a075), drawn
    // at the thumbnail's pixel size.
    private ImageSource DrawSlidePicture(NextSlidesJob job, int page, double shownHeight = NextSlideHeight - 6)
    {
        long started = Stopwatch.GetTimestamp();
        FitSample(job.Sample);
        job.Sample.ApplySession(SampleSnapshot(_viewModel.ProjectPreviewLyricsPage(job.Item, page)));
        LayOutScene(job.Scene, job.Sample);
        job.Times.Draw += Stopwatch.GetElapsedTime(started);
        started = Stopwatch.GetTimestamp();
        var picture = DrawScene(job.Scene, job.Sample, Math.Max(1, (int)Math.Round(shownHeight * VisualTreeHelper.GetDpi(this).DpiScaleY)));
        job.Times.Shrink += Stopwatch.GetElapsedTime(started);
        return picture;
    }

    // The scene laid out at the output window's size in DIP (a075), so its lines break where the output's do.
    internal static void LayOutScene(FrameworkElement scene, OutputWindowViewModel sample)
    {
        double width = sample.SceneWidth, height = sample.SceneHeight;
        scene.Width = width;
        scene.Height = height;
        // First what changed since the last slide, with its parents (a078): the Arrange below would measure it without telling
        // them its new size, and they kept the last slide's height and cut a longer slide's last lines.
        scene.UpdateLayout();
        scene.Measure(new Size(width, height));
        scene.Arrange(new Rect(0, 0, width, height));
        scene.UpdateLayout();
    }

    // The laid-out scene drawn at a lower resolution: a picture (height) pixels high, at the output's shape.
    internal static BitmapSource DrawScene(FrameworkElement scene, OutputWindowViewModel sample, int height)
    {
        double sceneWidth = sample.SceneWidth, sceneHeight = sample.SceneHeight;
        int width = Math.Max(1, (int)Math.Round(height * sceneWidth / sceneHeight));
        var bitmap = new RenderTargetBitmap(width, height, 96.0 * width / sceneWidth, 96.0 * height / sceneHeight, PixelFormats.Pbgra32);
        bitmap.Render(scene);
        bitmap.Freeze();
        return bitmap;
    }

    // The output's scene (a075), the same control the output window shows, for a sample of its own.
    internal static FrameworkElement NextSlideScene(OutputWindowViewModel sample) => new Controls.OutputScene { DataContext = sample };
}
