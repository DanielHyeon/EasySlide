using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Axicultus.Core;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Axicultus;

/// <summary>
/// The next item's slides under the live picture while the preview column is collapsed (a066, operator 2026-12-10): the
/// preview item's slides as thumbnails in one row (the default) or two. The grip over them: dragged up, two rows; down,
/// one; a double click toggles (saved). They behave as the preview column's thumbnails (the same handlers): a click picks
/// the preview slide (highlighted), a double click does what it does there. A text item's slides are drawn from a copy of
/// the preview item into a screen of their own, one per timer tick (those in view first, never inside a send), saved as
/// pictures in the session folder and kept for the last few items; a PowerPoint item shows the pictures its preview exported.
/// </summary>
public partial class FrmMain
{
    private const string Reg_NextSlideRows = "NextSlideRows";
    private const int NextSlidesKept = 6; // items whose slide pictures are kept (the oldest deleted)

    private FlowLayoutPanel _nextSlides;
    private Panel _nextSlidesGrip;
    private int _nextSlideRows = 1;
    private int? _gripFrom; // a drag on the grip: the screen Y since its last snap
    private string _nextSlidesKey; // the item (text and format) the thumbnails show
    private int _nextSlidesSelected;
    private Size _nextSlideSize;
    private NextSlidesJob _nextSlidesJob;
    private bool _drawingNextSlide;
    private bool _nextSlidesDeckKnown;
    private string _blankSlide;
    private int _nextSlidesSerial;
    private readonly System.Windows.Forms.Timer _nextSlidesTimer = new() { Interval = 30 };
    private readonly List<NextSlidesEntry> _nextSlidesCache = []; // the newest last

    /// <summary>How long the last item's slides took to draw (the harness reports it): null while they are drawn, zero when
    /// there was nothing to draw.</summary>
    internal TimeSpan? NextSlidesFillTime { get; private set; }

    /// <summary>The longest one slide of the last item took to draw (a key pressed meanwhile waits for it at most; the
    /// harness reports it).</summary>
    internal TimeSpan NextSlidesLongestDraw { get; private set; }

    /// <summary>The last item's fill in detail (a070, the harness reports it).</summary>
    internal NextSlidesTimes NextSlidesTimes { get; private set; } = new() { Visible = TimeSpan.Zero };

    internal int NextSlideRows => _nextSlideRows;

    private bool NextSlidesShown => !PreviewShown && _worshipMode;

    // An item's slide pictures: null not drawn yet, "" none (it could not be drawn).
    private sealed record NextSlidesEntry(string Key, int Serial, string[] Paths);

    // The drawing of an item's slides: a copy of the item and a screen of its own (disposed when done or replaced).
    private sealed class NextSlidesJob(NextSlidesEntry entry, SongSettings item) : IDisposable
    {
        internal NextSlidesEntry Entry { get; } = entry;
        internal SongSettings Item { get; } = item;
        internal ImageTransitionControl Screen { get; } = new() { Size = new Size(Math.Max(1, Gf.OutputScreen.BufferWidth), Math.Max(1, Gf.OutputScreen.BufferHeight)) };
        internal Stopwatch Clock { get; } = Stopwatch.StartNew();
        internal bool BackgroundSet { get; set; }

        public void Dispose()
        {
            Screen.Dispose();
            Item.LyricsAndNotationsList.Dispose();
        }
    }

    private void BuildNextSlides()
    {
        var area = splitContainerOutput.Panel2;
        _nextSlidesGrip = new Panel
        {
            Name = "nextSlidesGrip", Dock = DockStyle.Bottom, Height = LogicalToDeviceUnits(8), Cursor = Cursors.SizeNS, Visible = false,
            AccessibleRole = AccessibleRole.Grip, AccessibleName = UiText.Get(nameof(FrmMain), "NextSlidesGripTip"),
        };
        _nextSlidesGrip.Paint += (_, e) =>
        {
            int width = LogicalToDeviceUnits(32), x = (_nextSlidesGrip.Width - width) / 2, y = _nextSlidesGrip.Height / 2;
            e.Graphics.DrawLine(SystemPens.ControlDark, x, y - 1, x + width, y - 1);
            e.Graphics.DrawLine(SystemPens.ControlDark, x, y + 1, x + width, y + 1);
        };
        // The snap is on the move (12 DIP up: two rows, down: one); the release decides nothing (a drag may go on past a snap).
        _nextSlidesGrip.MouseDown += (_, e) =>
        {
            _gripFrom = null;
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks > 1) Guard("switch the slide rows", () => SetNextSlideRows(3 - _nextSlideRows));
            else _gripFrom = _nextSlidesGrip.PointToScreen(e.Location).Y;
        };
        _nextSlidesGrip.MouseMove += (_, e) =>
        {
            if (_gripFrom is not int from) return;
            int y = _nextSlidesGrip.PointToScreen(e.Location).Y, snap = LogicalToDeviceUnits(12);
            if (_nextSlideRows == 2 ? y < from + snap : y > from - snap) return;
            _gripFrom = y;
            Guard("switch the slide rows", () => SetNextSlideRows(3 - _nextSlideRows));
        };
        _nextSlidesGrip.MouseUp += (_, _) => _gripFrom = null;
        _nextSlidesGrip.MouseCaptureChanged += (_, _) => _gripFrom = null;
        toolTip1.SetToolTip(_nextSlidesGrip, _nextSlidesGrip.AccessibleName);
        _nextSlides = new FlowLayoutPanel
        {
            Name = "nextSlides", Dock = DockStyle.Bottom, AutoScroll = true, Visible = false,
            Padding = new Padding(LogicalToDeviceUnits(4), LogicalToDeviceUnits(1), LogicalToDeviceUnits(4), 0),
            AccessibleName = UiText.Get(nameof(FrmMain), "NextSlidesName"),
        };
        area.Controls.AddRange([_nextSlidesGrip, _nextSlides]);
        KeepNextSlidesOrder();
        _nextSlideRows = RegUtil.GetRegValue("settings", Reg_NextSlideRows, 1) == 2 ? 2 : 1;
        _nextSlideSize = NextSlideSize(OutputSlideSize());
        _nextSlidesTimer.Tick += (_, _) => Guard("draw the next item's slides", DrawNextSlide);
        Disposed += (_, _) =>
        {
            StopNextSlides();
            _nextSlidesTimer.Dispose();
        };
        PlaceNextSlides();
    }

    // Docked in reverse z-order: the strip at the bottom, the slides over it, the grip over them. Set again each time
    // they show: a hidden control's window is made when it first shows, and WinForms then takes the windows' order
    // as the controls' order, which put the grip under the slides.
    private void KeepNextSlidesOrder()
    {
        var area = splitContainerOutput.Panel2;
        foreach (Control part in new Control[] { _nextSlidesGrip, _nextSlides, _nextStrip }) area.Controls.SetChildIndex(part, area.Controls.Count - 1);
    }

    /// <summary>At close, before the session folder is deleted: no more drawing, the drawing screen and copy released.</summary>
    private void StopNextSlides()
    {
        _nextSlidesTimer.Stop();
        if (!_drawingNextSlide) _nextSlidesJob?.Dispose(); // (else the drawing disposes it when it ends)
        _nextSlidesJob = null;
    }

    /// <summary>One row or two (the grip). Saved at close.</summary>
    internal void SetNextSlideRows(int rows)
    {
        rows = Math.Clamp(rows, 1, 2);
        if (rows == _nextSlideRows) return;
        _nextSlideRows = rows;
        PlaceNextSlides();
        FitOutputPicture();
    }

    // Shown with the preview column collapsed (not in the praise-book mode): the strip's thumbnail is then hidden.
    private void PlaceNextSlides()
    {
        bool shown = NextSlidesShown;
        var area = splitContainerOutput.Panel2;
        area.SuspendLayout();
        _nextSlidesGrip.Visible = _nextSlides.Visible = shown;
        KeepNextSlidesOrder();
        _nextThumb.Visible = !shown;
        _nextSlides.WrapContents = _nextSlideRows > 1; // two rows: the second continues the first; one: scrolled sideways
        _nextSlides.Height = NextSlidesHeight();
        area.ResumeLayout(true);
        _nextKey = null; // the strip's thumbnail taken again when it shows
        if (shown)
        {
            RefreshNextSlides();
            ScrollToNextSlide();
        }
        else _nextSlidesTimer.Stop();
    }

    private int NextSlidesHeight()
    {
        int row = _nextSlideSize.Height + 2 * LogicalToDeviceUnits(2);
        return _nextSlides.Padding.Vertical + (_nextSlideRows > 1 ? 2 * row : row + SystemInformation.GetHorizontalScrollBarHeightForDpi(DeviceDpi));
    }

    // A thumbnail about 60 DIP high for slides of this size, framed as the preview column's.
    private Size NextSlideSize(Size slide)
    {
        int width = Math.Max(1, LogicalToDeviceUnits(60) * slide.Width / slide.Height);
        return new Size(width, ImageCanvas.PowerPointThumbnailHeight(width, slide));
    }

    private static Size OutputSlideSize() =>
        Gf.OutputScreen.BufferWidth > 0 && Gf.OutputScreen.BufferHeight > 0 ? new Size(Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight) : new Size(16, 9);

    /// <summary>The thumbnails follow the preview item: its slides again when its text or format changed, else the
    /// selection. On the live view's tick and when the preview loads an item.</summary>
    private void RefreshNextSlides()
    {
        if (_nextSlides == null || !NextSlidesShown || MainFormClosing)
        {
            _nextSlidesTimer.Stop();
            return;
        }
        SongSettings preview = Gf.PreviewItem;
        string key = NextSlidesKey(preview);
        if (key != _nextSlidesKey) LoadNextSlides(preview, key);
        else
        {
            if (_nextSlidesJob != null) _nextSlidesTimer.Start(); // (stopped while hidden)
            SelectNextSlide(preview.CurSlide);
            if (preview.Type == "P" && key != "") RetryPowerPointSlides(preview);
        }
    }

    // What the slides are drawn from: the item, its text, its paging and its format (the list's too), the toggles laid
    // over it and the output's size. Not the slide shown.
    internal static string NextSlidesKey(SongSettings item)
    {
        if (item.ItemID == "" || item.Type == "" || item.TotalSlides < 1) return "";
        if (item.Type == "P") return $"P|{item.ItemID}|{item.Path}|{item.TotalSlides}|{Gf.PreviewSlideImages.FullPath}";
        var hash = new HashCode();
        hash.Add(item.Title);
        hash.Add(item.CompleteLyrics);
        hash.Add(item.UseDefaultFormat);
        hash.Add(item.FontSizeFactor);
        hash.Add(item.LyricsAndNotationsList.Items.Count);
        foreach (int value in item.Slide) hash.Add(value);
        AddFields(ref hash, item.Format);
        AddFields(ref hash, Gf.ListFormat);
        var show = Gf.Show;
        hash.Add((show.LyricsOffset, show.HeadingsOffset, show.VerticalAlignOffset, show.NotationsToggled, show.ShadowToggled, show.OutlineToggled, show.InterlaceToggled));
        hash.Add((Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight));
        return $"{item.Type}|{item.ItemID}|{item.TotalSlides}|{hash.ToHashCode():x8}";
    }

    private static void AddFields(ref HashCode hash, object source)
    {
        foreach (var field in source.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (field.GetValue(source) is Array array)
                foreach (object element in array) hash.Add(element);
            else hash.Add(field.GetValue(source));
        }
    }

    private void LoadNextSlides(SongSettings preview, string key)
    {
        StopNextSlides(); // (what it drew stays in the cache)
        _nextSlidesKey = key;
        NextSlidesFillTime = TimeSpan.Zero; // nothing to draw (drawn before, or a PowerPoint item's own pictures)
        NextSlidesTimes = new() { Visible = TimeSpan.Zero };
        int count = key == "" ? 0 : preview.TotalSlides;
        string[] paths;
        if (count == 0) paths = [];
        else if (preview.Type == "P")
        {
            string prefix = Gf.PreviewSlideImages.FullPath;
            paths = [.. Enumerable.Range(1, count).Select(n => SlideImageManifest.ImagePath(prefix, n))];
            Size deck = PowerPointThumbnailPanel.DeckSlideSize(prefix, Math.Max(1, preview.CurSlide), count);
            _nextSlidesDeckKnown = !deck.IsEmpty;
            _nextSlideSize = NextSlideSize(deck.IsEmpty ? OutputSlideSize() : deck);
        }
        else
        {
            var entry = CachedNextSlides(key, count);
            paths = entry.Paths;
            _nextSlideSize = NextSlideSize(OutputSlideSize());
            NextSlidesTimes.FromCache = !paths.Contains(null);
            if (paths.Contains(null))
            {
                NextSlidesFillTime = null;
                NextSlidesTimes.Visible = null;
                NextSlidesLongestDraw = TimeSpan.Zero;
                _nextSlidesJob = new NextSlidesJob(entry, preview.CopyForDrawing());
            }
        }
        _nextSlides.SuspendLayout();
        SetNextSlideCount(count);
        _nextSlidesSelected = 0;
        int selected = Math.Clamp(preview.CurSlide, 1, Math.Max(1, count));
        for (int i = 0; i < count; i++) ShowNextSlide(i, paths[i], selected);
        _nextSlides.ResumeLayout(true);
        int height = NextSlidesHeight();
        if (_nextSlides.Height != height)
        {
            _nextSlides.Height = height;
            FitOutputPicture();
        }
        SelectNextSlide(preview.CurSlide);
        if (_nextSlidesJob != null) _nextSlidesTimer.Start();
    }

    // The item's pictures drawn before (moved to the newest), or a new empty list (the oldest item's pictures deleted).
    private NextSlidesEntry CachedNextSlides(string key, int count)
    {
        int at = _nextSlidesCache.FindIndex(entry => entry.Key == key);
        NextSlidesEntry found;
        if (at >= 0)
        {
            found = _nextSlidesCache[at];
            _nextSlidesCache.RemoveAt(at);
        }
        else found = new NextSlidesEntry(key, ++_nextSlidesSerial, new string[count]);
        _nextSlidesCache.Add(found);
        while (_nextSlidesCache.Count > NextSlidesKept)
        {
            foreach (string path in _nextSlidesCache[0].Paths.Where(path => !string.IsNullOrEmpty(path))) DeleteQuietly(path);
            _nextSlidesCache.RemoveAt(0);
        }
        return found;
    }

    private static void DeleteQuietly(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Debug.WriteLine($"Could not delete {path}: {ex.Message}"); }
    }

    // As the preview column's thumbnails (FormatPowerPointThumbContainers): its name, handlers and colours.
    private void SetNextSlideCount(int count)
    {
        while (_nextSlides.Controls.Count > count)
        {
            var removed = _nextSlides.Controls[^1];
            toolTip1.SetToolTip(removed, null);
            removed.Dispose();
        }
        while (_nextSlides.Controls.Count < count)
        {
            int index = _nextSlides.Controls.Count;
            var canvas = new ImageCanvas
            {
                Name = "PP_Preview", Tag = index.ToString(), SlideNumber = index + 1, PowerPoint = true,
                Margin = new Padding(LogicalToDeviceUnits(2)),
            };
            canvas.MouseUp += PowerPointImage_MouseUp;
            canvas.DoubleClick += PowerPointImage_DoubleClick;
            canvas.KeyUp += PowerPointImage_KeyUp;
            ApplyModernThumbStyle(canvas, flowLayoutPreviewPowerPoint);
            _nextSlides.Controls.Add(canvas);
        }
    }

    // A slide not drawn yet keeps its place, black with its number. The selection first: a canvas whose picture stays
    // redraws its mark.
    private void ShowNextSlide(int index, string path, int selected)
    {
        var canvas = (ImageCanvas)_nextSlides.Controls[index];
        canvas.UpdateSlideSelection(selected);
        canvas.BuildImageThumbnail(index, _nextSlideSize.Width, _nextSlideSize.Height, string.IsNullOrEmpty(path) ? BlankSlide() : path,
            selected, _nextSlides.BackColor, toolTip1, false);
    }

    // A black picture of the output's shape (one per size, in the session folder).
    private string BlankSlide()
    {
        Size slide = OutputSlideSize();
        int width = 2 * _nextSlideSize.Width, height = Math.Max(1, width * slide.Height / slide.Width);
        string path = $"{Gf.SessionTempPath}~NextSlideBlank-{width}x{height}.jpg";
        if (path == _blankSlide) return path;
        if (!File.Exists(path))
        {
            using var blank = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(blank)) g.Clear(Color.Black);
            blank.Save(path, ImageFormat.Jpeg);
        }
        return _blankSlide = path;
    }

    // A PowerPoint item's pictures are exported while it loads: those not shown yet are tried again on the tick (a canvas
    // waits up to 30 s after its third failure), and the row is sized again once the deck's slide size is known.
    private void RetryPowerPointSlides(SongSettings preview)
    {
        string prefix = Gf.PreviewSlideImages.FullPath;
        if (!_nextSlidesDeckKnown && !PowerPointThumbnailPanel.DeckSlideSize(prefix, Math.Max(1, preview.CurSlide), preview.TotalSlides).IsEmpty)
        {
            LoadNextSlides(preview, _nextSlidesKey);
            return;
        }
        for (int i = 0; i < _nextSlides.Controls.Count; i++)
            if (!((ImageCanvas)_nextSlides.Controls[i]).ImageDone) ShowNextSlide(i, SlideImageManifest.ImagePath(prefix, i + 1), Math.Max(1, _nextSlidesSelected));
    }

    /// <summary>The preview slide highlighted (and scrolled into view). Also from MoveToSlide, at once.</summary>
    private void SelectNextSlide(int slide)
    {
        if (_nextSlides == null || _nextSlides.Controls.Count == 0) return;
        slide = Math.Clamp(slide, 1, _nextSlides.Controls.Count);
        if (slide == _nextSlidesSelected) return;
        if (_nextSlidesSelected >= 1 && _nextSlidesSelected <= _nextSlides.Controls.Count) ((ImageCanvas)_nextSlides.Controls[_nextSlidesSelected - 1]).UpdateSlideSelection(slide);
        ((ImageCanvas)_nextSlides.Controls[slide - 1]).UpdateSlideSelection(slide);
        _nextSlidesSelected = slide;
        ScrollToNextSlide();
    }

    private void ScrollToNextSlide()
    {
        if (_nextSlides.Visible && _nextSlidesSelected >= 1 && _nextSlidesSelected <= _nextSlides.Controls.Count)
            _nextSlides.ScrollControlIntoView(_nextSlides.Controls[_nextSlidesSelected - 1]);
    }

    // One slide per tick: one in view first, then from the selected slide on, then from the first. Not inside a send nor
    // inside another drawing (a send or a load may pump messages): F11 waits for one slide at most.
    private void DrawNextSlide()
    {
        var job = _nextSlidesJob;
        if (job == null || !NextSlidesShown || MainFormClosing)
        {
            _nextSlidesTimer.Stop();
            return;
        }
        if (_drawingNextSlide || _nextGuard.Running || _previousGuard.Running) return;
        string[] paths = job.Entry.Paths;
        int index = NextSlideToDraw(paths);
        if (index < 0)
        {
            _nextSlidesTimer.Stop();
            NextSlidesFillTime = job.Clock.Elapsed;
            Debug.WriteLine($"Next slides: {paths.Length} drawn in {job.Clock.ElapsedMilliseconds} ms");
            job.Dispose();
            _nextSlidesJob = null;
            return;
        }
        _drawingNextSlide = true;
        long started = Stopwatch.GetTimestamp();
        try { paths[index] = DrawSlidePicture(job, index + 1); }
        catch (Exception error)
        {
            // Not drawn again; unless the job was replaced meanwhile (a message pumped during the drawing): then its
            // screen was the one that failed, and the slide is drawn when the item comes back.
            paths[index] = job == _nextSlidesJob ? "" : null;
            WriteDebugLogThrottled("draw a next slide", error);
        }
        finally
        {
            _drawingNextSlide = false;
            var took = Stopwatch.GetElapsedTime(started);
            if (took > NextSlidesLongestDraw) NextSlidesLongestDraw = took;
        }
        if (job != _nextSlidesJob) job.Dispose(); // replaced (or stopped) while it drew: released now
        else
        {
            var times = NextSlidesTimes;
            long shown = Stopwatch.GetTimestamp();
            if (index < _nextSlides.Controls.Count) ShowNextSlide(index, paths[index], Math.Max(1, _nextSlidesSelected));
            times.Show += Stopwatch.GetElapsedTime(shown);
            times.Drawn++;
            if (times.Visible == null && NextSlideInView(paths) < 0) times.Visible = job.Clock.Elapsed;
        }
    }

    // The first slide in view not drawn yet, or -1.
    private int NextSlideInView(string[] paths)
    {
        var view = _nextSlides.ClientRectangle;
        for (int i = 0; i < paths.Length && i < _nextSlides.Controls.Count; i++)
            if (paths[i] == null && _nextSlides.Controls[i].Bounds.IntersectsWith(view)) return i;
        return -1;
    }

    private int NextSlideToDraw(string[] paths)
    {
        int inView = NextSlideInView(paths);
        if (inView >= 0) return inView;
        int from = Math.Clamp(_nextSlidesSelected - 1, 0, Math.Max(0, paths.Length - 1));
        for (int n = 0; n < paths.Length; n++)
        {
            int i = (from + n) % paths.Length;
            if (paths[i] == null) return i;
        }
        return -1;
    }

    // The slide drawn as the preview draws it (ShowSlide: ShowDBSlide), at the output's size, from the copy; saved at twice
    // the thumbnail's width (the canvas's raster). "" when nothing was drawn.
    private string DrawSlidePicture(NextSlidesJob job, int slide)
    {
        var item = job.Item;
        var screen = job.Screen;
        var times = NextSlidesTimes;
        long started = Stopwatch.GetTimestamp();
        if (!job.BackgroundSet) Gf.SetDefaultBackScreen(ref screen);
        item.CurSlide = slide;
        item.FirstShowing = false; // no reference alert (it runs a timer on the screen)
        bool drawn = Gf.ShowDBSlide(item, ref screen, DoActiveIndicator: false, ImageTransitionControl.TransitionAction.None, RedoBackground: !job.BackgroundSet);
        job.BackgroundSet = true;
        times.Draw += Stopwatch.GetElapsedTime(started);
        if (!drawn || screen.NewCombinedImage is not Image picture || picture.Width < 1 || picture.Height < 1) return "";
        int width = Math.Min(picture.Width, 2 * _nextSlideSize.Width);
        int height = Math.Max(1, (int)((long)width * picture.Height / picture.Width));
        string path = $"{Gf.SessionTempPath}~NextSlide{job.Entry.Serial}-{slide}.jpg";
        using (var small = new Bitmap(width, height, PixelFormat.Format24bppRgb))
        {
            started = Stopwatch.GetTimestamp();
            using (var g = Graphics.FromImage(small))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(picture, new Rectangle(0, 0, width, height));
            }
            times.Shrink += Stopwatch.GetElapsedTime(started);
            started = Stopwatch.GetTimestamp();
            small.Save(path, ImageFormat.Jpeg);
            times.Save += Stopwatch.GetElapsedTime(started);
        }
        return path;
    }
}
