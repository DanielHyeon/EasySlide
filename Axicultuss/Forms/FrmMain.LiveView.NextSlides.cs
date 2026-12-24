using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Axicultus.Core;
using Axicultus.Global;
using Axicultus.Interop;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Axicultus;

/// <summary>
/// The next item's slides under the live picture while the preview column is collapsed (a066, operator 2026-12-10; a076:
/// under the whole output column, over the next strip, so under the caption tab too): the preview item's slides as
/// thumbnails in one row (the default) or two. The grip over them: dragged up, two rows; down,
/// one; a double click toggles (saved). They behave as the preview column's thumbnails (the same handlers): a click picks
/// the preview slide (highlighted), a double click does what it does there. A text item's slides are drawn from a copy of
/// the preview item into a screen of their own, a few at a time between the operator's input (those in view first, never
/// inside a send; a070), shown at once and saved as pictures in the session folder, kept for the last few items. With
/// nothing left to draw, the next text item of the order is drawn ahead (a070). A PowerPoint item shows the pictures its
/// preview exported.
/// </summary>
public partial class FrmMain
{
    private const string Reg_NextSlideRows = "NextSlideRows";
    private const string Reg_SlidesRowShown = "SlidesRowShown"; // a077: View > slides row, off by default
    private const int NextSlidesKept = 6; // items whose slide pictures are kept (the oldest deleted)
    private const int NextSlideTries = 3; // times a slide that cannot be drawn is tried (a078), and again when its item (the strip: or slide) changes
    private const int NextSlideRetryAfter = 400; // ms before the row's next try (what failed may pass)

    private FlowLayoutPanel _nextSlides;
    private Panel _nextSlidesGrip;
    private PictureBox _nextSlideZoom; // a073 D6: the slide under the mouse, big
    private int _nextSlideRows = 1;
    private int? _gripFrom; // a drag on the grip: the screen Y since its last snap
    private string _nextSlidesKey; // the item (text and format) the thumbnails show
    private int _nextSlidesSelected;
    private Size _nextSlideSize;
    private NextSlidesJob _nextSlidesJob;
    private bool _drawingNextSlide;
    private bool _nextSlidesDeckKnown;
    private string[] _nextSlidePaths = []; // the preview item's slide pictures (null: not drawn yet), for thumbnails made later
    private string[] _nextSlideMarks = [];
    // a074: the pictures of the preview item's slides, saved for the cache once the strip is filled (in the order drawn).
    private sealed record UnsavedSlide(NextSlidesEntry Entry, int Index, Bitmap Picture, NextSlidesTimes Times);
    private readonly List<UnsavedSlide> _unsavedNextSlides = [];
    private const int NextSlidesMadeAtOnce = 8; // thumbnails made in one step (about 1 ms each, mostly the window)
    private string _blankSlide;
    private int _nextSlidesSerial;
    private string _aheadFor; // the preview item (its key) and the order row drawn ahead after it
    // WM_TIMER comes after input and painting, so a short interval draws on whenever the thread is free (a070).
    private readonly System.Windows.Forms.Timer _nextSlidesTimer = new() { Interval = 10 };
    private static readonly TimeSpan NextSlidesBudget = TimeSpan.FromMilliseconds(15); // a tick's drawing at most (and one slide more)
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

    private ToolStripMenuItem Menu_SlidesRow;
    private bool _slidesRowOn;

    // a073: in the worship mode (no preview column); a077: only while View > slides row is on (off: nothing drawn ahead)
    private bool NextSlidesShown => _worshipMode && _slidesRowOn;

    internal bool SlidesRowOn => _slidesRowOn;

    // An item's slide pictures: null not drawn yet, "" none (it could not be drawn).
    private sealed record NextSlidesEntry(string Key, int Serial, string[] Paths);

    // The drawing of an item's slides: a copy of the item and a screen of its own (disposed when done or replaced). Ahead:
    // the next order item, drawn into the cache only (no thumbnails, no times).
    private sealed class NextSlidesJob(NextSlidesEntry entry, SongSettings item, NextSlidesTimes times, bool ahead = false) : IDisposable
    {
        internal NextSlidesEntry Entry { get; } = entry;
        internal SongSettings Item { get; } = item;
        internal NextSlidesTimes Times { get; } = times;
        internal bool Ahead { get; } = ahead;
        // (its layers are shrunk as they are: a074)
        internal ImageTransitionControl Screen { get; } = new() { Size = new Size(Math.Max(1, Gf.OutputScreen.BufferWidth), Math.Max(1, Gf.OutputScreen.BufferHeight)), CombineOnGo = false, KnownInk = [] };
        internal NextSlideThumbnail Thumbnail { get; } = new();
        internal Stopwatch Clock { get; } = Stopwatch.StartNew();
        internal bool BackgroundSet { get; set; }
        internal int Tries { get; set; } = 1;
        internal long NotBefore { get; set; } // (Environment.TickCount64)

        public void Dispose()
        {
            Screen.Dispose();
            Thumbnail.Dispose();
            if (Ahead) DisposeOwned(Item); // (a copy shares the preview's fonts)
            else Item.LyricsAndNotationsList.Dispose();
        }
    }

    private void BuildNextSlides()
    {
        var area = splitContainer2.Panel2; // a076: under the whole output column, over the next strip, so they show under the caption tab too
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
        HookNextSlidesGrip();
        toolTip1.SetToolTip(_nextSlidesGrip, _nextSlidesGrip.AccessibleName);
        _nextSlides = new FlowLayoutPanel
        {
            Name = "nextSlides", Dock = DockStyle.Bottom, AutoScroll = true, Visible = false,
            Padding = new Padding(LogicalToDeviceUnits(4), LogicalToDeviceUnits(1), LogicalToDeviceUnits(4), 0),
            AccessibleName = UiText.Get(nameof(FrmMain), "NextSlidesName"),
        };
        area.Controls.AddRange([_nextSlidesGrip, _nextSlides]);
        KeepNextStripOrder();
        _nextSlideRows = RegUtil.GetRegValue("settings", Reg_NextSlideRows, 1) == 2 ? 2 : 1;
        _slidesRowOn = RegUtil.GetRegValue("settings", Reg_SlidesRowShown, 0) == 1;
        Menu_SlidesRow = new ToolStripMenuItem(MenuText.View_SlidesRow) { Name = "Menu_SlidesRow", Checked = _slidesRowOn };
        Menu_SlidesRow.Click += (_, _) => Guard("show or hide the slides row", () => SetSlidesRowShown(!_slidesRowOn));
        Menu_MainView.DropDownItems.Insert(Menu_MainView.DropDownItems.IndexOf(Menu_StatusBar) + 1, Menu_SlidesRow);
        _nextSlideSize = NextSlideSize(OutputSlideSize());
        _nextSlidesTimer.Tick += (_, _) => Guard("draw the next item's slides", DrawNextSlides);
        Disposed += (_, _) =>
        {
            StopNextSlides();
            _nextSlidesTimer.Dispose();
            DropUnsavedNextSlides();
        };
        PlaceNextSlides();
    }

    // The snap is on the move (12 DIP up: two rows, down: one); the release decides nothing (a drag may go on past a snap).
    private void HookNextSlidesGrip()
    {
        _nextSlidesGrip.MouseDown += (_, e) =>
        {
            _gripFrom = null;
            if (e.Button != MouseButtons.Left) return;
            if (e.Clicks > 1) Guard("switch the slide rows", () => SetNextSlideRows(3 - _nextSlideRows));
            else
            {
                _gripFrom = _nextSlidesGrip.PointToScreen(e.Location).Y;
                _beforeGripDrag = (_nextSlideRows, splitContainerOutput.SplitterDistance, _fitOutputWhenShown);
            }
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
    }

    private (int Rows, int Lyrics, bool FitLeft) _beforeGripDrag;

    // Esc in the drag (a119): the rows as before it, and the live list, which each change of the rows fits to the picture or,
    // hidden, leaves to be fitted (the rows may be at their old number again: past the snap and back).
    private void CancelNextSlidesDrag()
    {
        _gripFrom = null;
        _nextSlidesGrip.Capture = false;
        var (rows, lyrics, fitLeft) = _beforeGripDrag;
        SetNextSlideRows(rows);
        if (splitContainerOutput.Height > 0 && splitContainerOutput.SplitterDistance != lyrics) splitContainerOutput.SplitterDistance = lyrics;
        _fitOutputWhenShown = fitLeft;
    }

    /// <summary>At close, before the session folder is deleted: no more drawing, the drawing screen and copy released.</summary>
    private void StopNextSlides()
    {
        _nextSlidesTimer.Stop();
        if (_nextSlidesJob is { Ahead: true }) _aheadFor = null; // stopped before it was done: started again (it goes on from the cache)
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

    /// <summary>View > slides row (a077): the row and its grip shown or not (saved at close). Turned on, the preview item
    /// is drawn first; the live lyrics list is fitted again, the worship list keeps its height.</summary>
    internal void SetSlidesRowShown(bool on)
    {
        if (on == _slidesRowOn) return;
        _slidesRowOn = on;
        Menu_SlidesRow.Checked = on;
        if (!_worshipMode) return; // (the praise-book mode has no row: it shows when the worship mode comes back)
        PlaceNextSlides();
        FitOutputPicture();
    }

    // Shown in the worship mode (not in the praise-book mode), under the live tab and the caption tab alike (a076); the
    // strip's thumbnail shows in every mode (operator 2026-12-10).
    private void PlaceNextSlides()
    {
        bool shown = NextSlidesShown;
        var area = splitContainer2.Panel2;
        area.SuspendLayout();
        _nextSlidesGrip.Visible = _nextSlides.Visible = shown;
        KeepNextStripOrder();
        if (_nextSlides.WrapContents != _nextSlideRows > 1)
        {
            // Scrolled, the panel lays out in its whole scrolled area (one row's width, or the rows' height): wrapped in
            // it, a long item stayed in one row (a074). Without scrolling for the change, it lays out in its own size.
            _nextSlides.AutoScroll = false;
            _nextSlides.WrapContents = _nextSlideRows > 1; // two rows: the second continues the first; one: scrolled sideways
            _nextSlides.AutoScroll = true;
        }
        _nextSlides.Height = NextSlidesHeight();
        area.ResumeLayout(true);
        _nextKey = null; // the strip's thumbnail taken again
        if (shown)
        {
            RefreshNextSlides();
            ScrollToNextSlide();
        }
        else
        {
            _nextSlidesTimer.Stop();
            HideNextSlideZoom();
        }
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
            _nextSlidesTimer.Start(); // (stopped while hidden; with nothing to draw, the next order item is drawn ahead)
            SelectNextSlide(preview.CurSlide);
            if (preview.Type == "P" && key != "") RetryPowerPointSlides(preview);
        }
    }

    // What the slides are drawn from: the item, its text, its paging and its format (the list's too), the toggles laid
    // over it and the output's size. Not the slide shown. "" for an item without slides to show, a video too (a078: its one
    // slide is the empty background) unless it has a background picture of its own.
    internal static string NextSlidesKey(SongSettings item)
    {
        if (item.ItemID == "" || item.Type == "" || item.TotalSlides < 1) return "";
        if (item.Type == "M" && (item.UseDefaultFormat || string.IsNullOrEmpty(item.Format.BackgroundPicture))) return "";
        if (item.Type == "P") return $"P|{item.ItemID}|{item.Path}|{item.TotalSlides}|{Gf.PreviewSlideImages.FullPath}";
        var hash = new HashCode();
        hash.Add(item.Title);
        hash.Add(item.CompleteLyrics);
        hash.Add(item.UseDefaultFormat);
        hash.Add(item.FontSizeFactor);
        hash.Add(item.LyricsAndNotationsList.Items.Count);
        hash.Add(item.PrevTitle); // (the data panel may show the neighbouring rows' titles)
        hash.Add(item.NextTitle);
        // The item's own slide rows: the preview item is loaded again and again into the same array, whose rows past its
        // last slide keep an earlier item's. Not columns 5 and 6: where each slide starts in the preview's text box and
        // its length (set when the text is shown, not drawn). With them the key differed from the same item loaded on its
        // own (a070).
        for (int row = 0; row <= Math.Min(item.TotalSlides, item.Slide.GetLength(0) - 1); row++)
            for (int column = 0; column < item.Slide.GetLength(1); column++)
                if (column is not (5 or 6)) hash.Add(item.Slide[row, column]);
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
        HideNextSlideZoom(); // another item: its canvases are reused or disposed without a MouseLeave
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
                _nextSlidesJob = new NextSlidesJob(entry, preview.CopyForDrawing(), NextSlidesTimes);
            }
        }
        _nextSlidePaths = paths;
        _nextSlideMarks = NextSlideMarks(preview.Type, preview.Slide, count);
        _nextSlidesSelected = 0;
        int selected = Math.Clamp(preview.CurSlide, 1, Math.Max(1, count));
        // With slides to draw, only the thumbnails in view are made now (those there kept): the rest are made between the
        // drawing (MakeNextSlides). Making 170 at once held the first slide back 160 ms (a074).
        int made = _nextSlidesJob == null ? count : Math.Max(Math.Min(_nextSlides.Controls.Count, count),
            NextSlidesMadeFirst(count, selected, _nextSlides.ClientSize.Width, _nextSlideSize.Width + 2 * LogicalToDeviceUnits(2), _nextSlideRows));
        _nextSlides.SuspendLayout();
        while (_nextSlides.Controls.Count > made)
        {
            var removed = _nextSlides.Controls[^1];
            toolTip1.SetToolTip(removed, null);
            removed.Dispose();
        }
        for (int i = 0; i < _nextSlides.Controls.Count; i++)
        {
            ShowNextSlide(i, paths[i], selected, UnsavedPicture(i));
            ((ImageCanvas)_nextSlides.Controls[i]).VerseMark = _nextSlideMarks[i];
        }
        while (_nextSlides.Controls.Count < made) AddNextSlide(selected);
        _nextSlides.ResumeLayout(true);
        int height = NextSlidesHeight();
        if (_nextSlides.Height != height)
        {
            _nextSlides.Height = height;
            FitOutputPicture();
        }
        SelectNextSlide(preview.CurSlide);
        if (_nextSlidesJob != null) NextSlidesTimes.Loaded = _nextSlidesJob.Clock.Elapsed;
        _nextSlidesTimer.Start(); // (with nothing to draw, the next order item is drawn ahead)
    }

    /// <summary>a073 D5: each thumbnail's verse mark (VerseMarks): a song's or a passage's section on its first slide (BuildSlides
    /// gives the section's other slides -1). None for the other kinds, whose slide rows may keep an earlier item's codes.</summary>
    internal static string[] NextSlideMarks(string type, int[,] slide, int count) =>
        [.. Enumerable.Range(1, count).Select(n => type is "D" or "B" && n < slide.GetLength(0) ? VerseMarks.ForCode(slide[n, 0]) : "")];

    // The item's pictures drawn before (moved to the newest), or a new empty list (the oldest item's pictures deleted).
    private NextSlidesEntry CachedNextSlides(string key, int count)
    {
        int at = _nextSlidesCache.FindIndex(entry => entry.Key == key);
        NextSlidesEntry found;
        if (at >= 0)
        {
            found = _nextSlidesCache[at];
            _nextSlidesCache.RemoveAt(at);
            DrawAgain(found.Paths);
        }
        else found = new NextSlidesEntry(key, ++_nextSlidesSerial, new string[count]);
        _nextSlidesCache.Add(found);
        while (_nextSlidesCache.Count > NextSlidesKept)
        {
            var oldest = _nextSlidesCache[0];
            foreach (var slide in _unsavedNextSlides.Where(slide => slide.Entry == oldest).ToList())
            {
                _unsavedNextSlides.Remove(slide);
                slide.Picture.Dispose();
            }
            foreach (string path in _nextSlidesCache[0].Paths.Where(path => !string.IsNullOrEmpty(path))) DeleteQuietly(path);
            _nextSlidesCache.RemoveAt(0);
        }
        return found;
    }

    // The slides that could not be drawn ("") are to be drawn again; false when there are none.
    private static bool DrawAgain(string[] paths)
    {
        bool any = false;
        for (int i = 0; i < paths.Length; i++)
            if (paths[i] == "") (paths[i], any) = (null, true);
        return any;
    }

    private static void DeleteQuietly(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Debug.WriteLine($"Could not delete {path}: {ex.Message}"); }
    }

    /// <summary>a074: how many thumbnails are made when an item loads: those in view (each row's and a part of one more
    /// at each side), from the first up to the selected one's row and the rows after it.</summary>
    internal static int NextSlidesMadeFirst(int count, int selected, int viewWidth, int thumbWidth, int rows) =>
        Math.Min(count, Math.Max(1, selected) + rows * (Math.Max(0, viewWidth) / Math.Max(1, thumbWidth) + 2));

    private bool NextSlidesMissing => _nextSlides.Controls.Count < _nextSlidePaths.Length;

    // The last thumbnail made is in view: the next one may be too.
    private bool NextSlidesViewShort() =>
        NextSlidesMissing && _nextSlides.Controls.Count > 0 && _nextSlides.Controls[^1].Bounds.IntersectsWith(_nextSlides.ClientRectangle);

    // A few more thumbnails, laid out once (a step of the drawing: a key waits for one step at most).
    private bool MakeNextSlides(int upTo = 0)
    {
        upTo = Math.Min(_nextSlidePaths.Length, Math.Max(upTo, _nextSlides.Controls.Count + NextSlidesMadeAtOnce));
        _nextSlides.SuspendLayout();
        try
        {
            while (_nextSlides.Controls.Count < upTo) AddNextSlide(Math.Max(1, _nextSlidesSelected));
        }
        finally { _nextSlides.ResumeLayout(true); }
        return true;
    }

    // As the preview column's thumbnails (FormatPowerPointThumbContainers): its name, handlers and colours; its picture
    // (drawn or not yet) and verse mark.
    internal bool IsNextSlideThumbnail(Control control) => _nextSlides != null && control.Parent == _nextSlides;

    // a076: under the caption tab the Tab key does not reach the next slides (the tab keeps the keyboard).
    private void SetNextSlidesTabStop(bool tabStop)
    {
        if (_nextSlides == null) return;
        foreach (Control canvas in _nextSlides.Controls) canvas.TabStop = tabStop;
    }

    private void AddNextSlide(int selected)
    {
        int index = _nextSlides.Controls.Count;
        var canvas = new ImageCanvas
        {
            Name = "PP_Preview", Tag = index.ToString(), SlideNumber = index + 1, PowerPoint = true,
            Margin = new Padding(LogicalToDeviceUnits(2)), TabStop = !CaptionTabShown, // (a076: no keyboard under the caption tab)
        };
        canvas.MouseUp += PowerPointImage_MouseUp;
        canvas.DoubleClick += PowerPointImage_DoubleClick;
        canvas.KeyUp += PowerPointImage_KeyUp;
        canvas.MouseHover += (_, _) => Guard("show the slide big", () => ShowNextSlideZoom(canvas));
        canvas.MouseLeave += (_, _) => HideNextSlideZoom();
        canvas.MouseDown += (_, _) => HideNextSlideZoom();
        ApplyModernThumbStyle(canvas, flowLayoutPreviewPowerPoint);
        _nextSlides.Controls.Add(canvas);
        ShowNextSlide(index, _nextSlidePaths[index], selected, UnsavedPicture(index));
        canvas.VerseMark = _nextSlideMarks[index];
    }

    // a073 D6: the hovered thumbnail's picture 320 DIP wide over it (under it when there is no room above), until the
    // mouse leaves or clicks. Read from its file: a text slide's is saved at least that wide (DrawSlidePicture).
    private void ShowNextSlideZoom(ImageCanvas canvas)
    {
        string path = canvas.FileName;
        SaveUnsavedNextSlides(slide => slide.Entry.Paths[slide.Index] == path);
        // (a slide not drawn yet shows the black placeholder: no big picture of it)
        if (string.IsNullOrEmpty(path) || path == _blankSlide || !File.Exists(path) || !canvas.IsHandleCreated) return;
        Bitmap picture;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        using (var read = Image.FromStream(stream)) picture = new Bitmap(read); // (no file lock: the cache deletes it)
        _nextSlideZoom ??= new PictureBox { Name = "nextSlideZoom", SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Black, BorderStyle = BorderStyle.FixedSingle, Visible = false };
        if (_nextSlideZoom.Parent != this) Controls.Add(_nextSlideZoom);
        var old = _nextSlideZoom.Image;
        _nextSlideZoom.Image = picture;
        old?.Dispose();
        int width = Math.Min(LogicalToDeviceUnits(320), ClientSize.Width), height = Math.Max(1, width * picture.Height / Math.Max(1, picture.Width));
        int gap = LogicalToDeviceUnits(4);
        var at = PointToClient(canvas.PointToScreen(Point.Empty));
        int x = Math.Clamp(at.X + (canvas.Width - width) / 2, 0, Math.Max(0, ClientSize.Width - width));
        int y = at.Y - height - gap >= 0 ? at.Y - height - gap : at.Y + canvas.Height + gap;
        _nextSlideZoom.SetBounds(x, y, width, height);
        _nextSlideZoom.Visible = true;
        _nextSlideZoom.BringToFront();
    }

    private void HideNextSlideZoom()
    {
        if (_nextSlideZoom is not { Visible: true } zoom) return;
        zoom.Visible = false;
        zoom.Image?.Dispose();
        zoom.Image = null;
    }

    // A slide not drawn yet keeps its place, black with its number. The selection first: a canvas whose picture stays
    // redraws its mark. A picture just drawn is shown from memory, not read back from its file on the next paint.
    private void ShowNextSlide(int index, string path, int selected, Image picture = null)
    {
        var canvas = (ImageCanvas)_nextSlides.Controls[index];
        canvas.UpdateSlideSelection(selected);
        canvas.BuildImageThumbnail(index, _nextSlideSize.Width, _nextSlideSize.Height, string.IsNullOrEmpty(path) ? BlankSlide() : path,
            selected, _nextSlides.BackColor, toolTip1, false);
        if (picture != null && !string.IsNullOrEmpty(path)) canvas.ShowPicture(picture);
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
        if (_nextSlides == null || _nextSlidePaths.Length == 0) return;
        if (slide > _nextSlides.Controls.Count && slide <= _nextSlidePaths.Length) MakeNextSlides(slide); // (not made yet)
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

    // Slides drawn for up to NextSlidesBudget a tick, the next one not started while input waits: one in view first, then
    // from the selected slide on, then from the first. Not inside a send nor inside another drawing (a send or a load may
    // pump messages): F11 waits for one slide at most. With the item's slides all drawn, the next order item is drawn ahead.
    private void DrawNextSlides()
    {
        if (!NextSlidesShown || MainFormClosing)
        {
            _nextSlidesTimer.Stop();
            return;
        }
        if (!MayDrawNextSlide() || _nextSlidesJob?.NotBefore > Environment.TickCount64) return;
        if (_nextSlidesJob == null && !NextSlidesMissing)
        {
            // The strip filled: its pictures saved for the cache, then the next order item drawn ahead.
            if (_unsavedNextSlides.Count > 0) IdleWork.Run(MayDrawNextSlide, SaveUnsavedNextSlide, NextSlidesBudget, IdleWork.InputWaiting);
            else if (!StartNextSlidesAhead()) _nextSlidesTimer.Stop();
            return; // drawn from the next tick
        }
        IdleWork.Run(MayDrawNextSlide, NextSlidesStep, NextSlidesBudget, IdleWork.InputWaiting);
    }

    // The slides in view drawn first, then the thumbnails not made yet, then the other slides.
    private bool NextSlidesStep()
    {
        var job = _nextSlidesJob;
        if (NextSlidesMissing && (job is null or { Ahead: true } || NextSlidesViewShort() || NextSlideInView(job.Entry.Paths) < 0)) return MakeNextSlides();
        return job != null && DrawNextSlide(job);
    }

    private bool MayDrawNextSlide() => NextSlidesShown && !MainFormClosing && !_drawingNextSlide && !_nextGuard.Running && !_previousGuard.Running;

    // One slide of the job, shown at once. False when the job is done (or was replaced while it drew), or waits to try again.
    private bool DrawNextSlide(NextSlidesJob job)
    {
        string[] paths = job.Entry.Paths;
        int index = job.Ahead ? Array.IndexOf(paths, null) : NextSlideToDraw(paths);
        if (index < 0)
        {
            if (job.Tries < NextSlideTries && DrawAgain(paths)) // (after the others)
            {
                job.Tries++;
                job.NotBefore = Environment.TickCount64 + NextSlideRetryAfter;
                return false;
            }
            if (!job.Ahead)
            {
                NextSlidesFillTime = job.Clock.Elapsed;
                Debug.WriteLine($"Next slides: {paths.Length} drawn in {job.Clock.ElapsedMilliseconds} ms ({job.Times.Describe(NextSlidesFillTime)})");
            }
            job.Dispose();
            _nextSlidesJob = null;
            return false;
        }
        _drawingNextSlide = true;
        job.Times.FirstSlide ??= job.Clock.Elapsed;
        long started = Stopwatch.GetTimestamp();
        Bitmap picture = null;
        try
        {
            (paths[index], picture) = DrawSlidePicture(job, index + 1);
            if (picture != null && job.Ahead) SaveSlidePicture(paths[index], picture, job.Times); // (no fill to keep short)
        }
        catch (Exception error)
        {
            picture?.Dispose();
            picture = null;
            // Drawn again after the others (DrawAgain); unless the job was replaced meanwhile (a message pumped during the
            // drawing): then its screen was the one that failed, and the slide is drawn when the item comes back.
            paths[index] = job == _nextSlidesJob ? "" : null;
            WriteDebugLogThrottled("draw a next slide", error);
        }
        finally
        {
            _drawingNextSlide = false;
            var took = Stopwatch.GetElapsedTime(started);
            if (!job.Ahead && took > NextSlidesLongestDraw) NextSlidesLongestDraw = took;
        }
        if (job.Ahead) picture?.Dispose();
        else if (picture != null && _nextSlidesCache.Contains(job.Entry)) _unsavedNextSlides.Add(new UnsavedSlide(job.Entry, index, picture, job.Times)); // (saved after the fill)
        else picture?.Dispose(); // (its item left the cache while it drew: its files are deleted)
        if (job != _nextSlidesJob)
        {
            job.Dispose(); // replaced (or stopped) while it drew: released now
            return false;
        }
        if (job.Ahead) return true;
        var times = job.Times;
        long shown = Stopwatch.GetTimestamp();
        if (index < _nextSlides.Controls.Count) ShowNextSlide(index, paths[index], Math.Max(1, _nextSlidesSelected), picture);
        times.Show += Stopwatch.GetElapsedTime(shown);
        times.Drawn++;
        if (times.Visible == null && NextSlideInView(paths) < 0 && !NextSlidesViewShort()) times.Visible = job.Clock.Elapsed;
        return true;
    }

    // With the preview item's slides all there, the order row F11 brings to the preview next (MoveOnAfterSend: the row
    // after the selected one for a listed or empty preview, else the selected row) is drawn ahead into the cache, once per
    // preview item and row. A song, a passage or a text file only: a PowerPoint item shows its own pictures, a Word file
    // would start Word. Not started while input waits: the load (the item's text and its slides laid out) is one piece.
    private bool StartNextSlidesAhead()
    {
        var preview = Gf.PreviewItem;
        var rows = WorshipListItems.Items;
        int row = Gf.GetSelectedIndex(WorshipListItems) + (preview.Source == ItemSource.WorshipList || preview.ItemID == "" ? 1 : 0);
        string id = row >= 0 && row < rows.Count ? rows[row].SubItems[1].Text : "";
        string aheadFor = $"{_nextSlidesKey}|{row}|{id}";
        if (aheadFor == _aheadFor || IdleWork.InputWaiting()) return false;
        _aheadFor = aheadFor;
        if (DataUtil.Left(id, 1) is not ("D" or "B" or "T")) return false;
        var item = LoadOrderItem(rows, row);
        string key = NextSlidesKey(item);
        var entry = key == "" || key == _nextSlidesKey ? null : CachedNextSlides(key, item.TotalSlides);
        if (entry == null || !entry.Paths.Contains(null))
        {
            DisposeOwned(item);
            return false;
        }
        _nextSlidesJob = new NextSlidesJob(entry, item, new NextSlidesTimes(), ahead: true);
        return true;
    }

    // An order row's item as the preview loads it (WorshipListIndexChanged, LoadItem), into an item of its own. The load
    // writes the item's folder fonts into Folders[0], which the preview's and the output's format read: kept as they were.
    private static SongSettings LoadOrderItem(ListView.ListViewItemCollection rows, int index)
    {
        var row = rows[index];
        string title = row.SubItems[0].Text, id = row.SubItems[1].Text, format = row.SubItems[2].Text;
        var item = new SongSettings();
        item.Initialise();
        item.Source = ItemSource.WorshipList;
        item.InMainItemText = title;
        item.InSubItemItem1Text = id;
        item.CurItemNo = index + 1;
        item.ListEntryText = gfFileHelpers.EntryText(row);
        item.TotalItems = rows.Count;
        var kept = Gf.Folders[0];
        Gf.Folders[0] = kept.Clone();
        try
        {
            Gf.InitialiseIndividualData(item, GapMedia.None, DataUtil.Left(id, 1));
            // The neighbouring titles as LoadItem gives a listed preview item (its data panel may show them).
            item.PrevTitle = index > 0 ? Gf.RemoveMusicSym(rows[index - 1].SubItems[0].Text) : "";
            item.NextTitle = index + 1 < rows.Count ? Gf.RemoveMusicSym(rows[index + 1].SubItems[0].Text) : "";
            Gf.LoadIndividualData(item, id, "", 1, ref title);
            Gf.LoadIndividualFormatData(item, format);
            SetItemFontSettings(item);
            Gf.FormatDisplayLyrics(item, PrepareSlides: true, UseStoredSequence: true);
            item.UseDefaultFormat = format == ""; // as AllowIndividualFormat sets the preview's
        }
        catch
        {
            DisposeOwned(item);
            throw;
        }
        finally { Gf.Folders[0] = kept; }
        return item;
    }

    // An item loaded on its own (not a copy): its list and the fonts its format made (not those of the shared caches).
    private static void DisposeOwned(SongSettings item)
    {
        item.LyricsAndNotationsList.Dispose();
        foreach (var lyrics in item.Lyrics)
            if (lyrics != null)
                foreach (var font in new[] { lyrics.Font, lyrics.ChorusFont, lyrics.FS_Font, lyrics.FS_ChorusFont })
                    if (font != null && !Gf.IsSharedFont(font)) font.Dispose();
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

    // The slide drawn as the preview draws it (ShowSlide: ShowDBSlide), at the output's size, from the copy, its layers
    // shrunk as the output combines them (NextSlideThumbnail, a074); saved at twice the thumbnail's width (the canvas's
    // raster), and at least 320 DIP for the big picture on a hover (a073 D6). "" (and no picture) when nothing was drawn.
    private (string Path, Bitmap Picture) DrawSlidePicture(NextSlidesJob job, int slide, int exactWidth = 0)
    {
        var item = job.Item;
        var screen = job.Screen;
        var times = job.Times;
        long started = Stopwatch.GetTimestamp();
        if (!job.BackgroundSet)
        {
            Gf.SetDefaultBackScreen(ref screen);
            times.Background += Stopwatch.GetElapsedTime(started);
            started = Stopwatch.GetTimestamp();
        }
        item.CurSlide = slide;
        item.FirstShowing = false; // no reference alert (it runs a timer on the screen)
        bool drawn = Gf.ShowDBSlide(item, ref screen, DoActiveIndicator: false, ImageTransitionControl.TransitionAction.None, RedoBackground: !job.BackgroundSet);
        job.BackgroundSet = screen.NewBackgroundPicture is Image; // (one that could not be made is made again)
        times.Draw += Stopwatch.GetElapsedTime(started);
        if (!drawn || screen.NewBackgroundPicture is not Image background || background.Width < 1 || background.Height < 1
            || screen.NewTextImage is not Bitmap text || screen.NewPanelImage is not Bitmap panel) return ("", null);
        // (a job drawn ahead sizes for the output's shape: the preview's row may be a deck's of another shape)
        int width = Math.Min(background.Width, exactWidth > 0 ? exactWidth : Math.Max(LogicalToDeviceUnits(320), 2 * (job.Ahead ? NextSlideSize(OutputSlideSize()) : _nextSlideSize).Width));
        int height = Math.Max(1, (int)((long)width * background.Height / background.Width));
        string path = $"{Gf.SessionTempPath}~NextSlide{job.Entry.Serial}-{slide}.jpg";
        if (screen.LiveCamOnShowAtGo)
        {
            // The output shows the camera through the key colour (Go clears its picture to it): so does the thumbnail.
            var key = new Bitmap(width, height, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(key)) g.Clear(Gf.TransparentColour);
            return (path, key);
        }
        // (saved at path for the item's return, the cache: by the caller; shown from memory now)
        return (path, job.Thumbnail.Make(background, text, panel, new Size(width, height), NextSlideThumbnail.Ways, times, screen.KnownInk));
    }

    private static void SaveSlidePicture(string path, Bitmap picture, NextSlidesTimes times, bool afterFill = false)
    {
        long started = Stopwatch.GetTimestamp();
        picture.Save(path, ImageFormat.Jpeg);
        if (afterFill) times.SavedAfter += Stopwatch.GetElapsedTime(started);
        else times.Save += Stopwatch.GetElapsedTime(started);
    }

    // One picture saved (the oldest drawn); false when none is left.
    private bool SaveUnsavedNextSlide()
    {
        if (_unsavedNextSlides.Count == 0) return false;
        var slide = _unsavedNextSlides[0];
        _unsavedNextSlides.RemoveAt(0);
        SaveUnsaved(slide);
        return _unsavedNextSlides.Count > 0;
    }

    /// <summary>a076: the next strip's picture, the preview slide as the next slides show it (a copy at the size it is shown
    /// at): drawn there (in memory or its file), a PowerPoint item's exported picture, or, with no slides row (the songbook),
    /// or when the row could not draw it, drawn here as the slides row draws it (tried NextSlideTries times). Pending (null)
    /// while it is not drawn yet; null for no item or one without slides.</summary>
    private Bitmap NextStripPicture(SongSettings preview, Size box, out bool pending)
    {
        pending = _stripSoft = false;
        if (NextSlidesKey(preview) == "" || box.Width < 1 || box.Height < 1) return null;
        int index = Math.Clamp(preview.CurSlide, 1, preview.TotalSlides) - 1;
        Bitmap fromRow = null;
        if (preview.Type == "P")
        {
            _stripFileTime = StripFileTime(preview);
            var exported = ReadStripPicture(SlideImageManifest.ImagePath(Gf.PreviewSlideImages.FullPath, index + 1), box);
            pending = exported == null; // (exported while the item loads)
            return exported;
        }
        if (NextSlidesShown)
        {
            // (RefreshNextSlides runs first on the tick: the row shows the preview item unless it is loaded on the next one)
            if (_nextSlidesKey != NextSlidesKey(preview) || index >= _nextSlidePaths.Length || _nextSlidePaths[index] == null)
            {
                pending = true;
                return null;
            }
            bool filling = _nextSlidesJob is { Ahead: false };
            if (UnsavedPicture(index) is Bitmap drawn) fromRow = Shrunk(drawn, box);
            else if (_nextSlidePaths[index] != "")
            {
                fromRow = ReadStripPicture(_nextSlidePaths[index], box);
                if (fromRow == null) // (being written)
                {
                    pending = true;
                    return null;
                }
            }
            else if (filling) // (the row tries it again itself)
            {
                pending = true;
                return null;
            }
            // The row's is sharp enough for the small picture; the large one is drawn on its own when the row has its slides.
            bool large = box.Width > LogicalToDeviceUnits(160);
            if (fromRow != null && (!large || filling))
            {
                _stripSoft = large;
                return fromRow;
            }
        }
        if (_drawingNextSlide || _nextGuard.Running || _previousGuard.Running || IdleWork.InputWaiting())
        {
            _stripSoft = fromRow != null;
            pending = fromRow == null;
            return fromRow;
        }
        _drawingNextSlide = true;
        try
        {
            using var job = new NextSlidesJob(new NextSlidesEntry("", 0, []), preview.CopyForDrawing(), new NextSlidesTimes());
            using Bitmap picture = DrawSlidePicture(job, index + 1, 2 * box.Width).Picture; // (its layers are shrunk bilinear: sharper in two steps)
            if (picture != null)
            {
                fromRow?.Dispose();
                return Shrunk(picture, box);
            }
        }
        catch (Exception error) { WriteDebugLogThrottled("draw the next strip's picture", error); }
        finally { _drawingNextSlide = false; }
        if (fromRow != null) return fromRow;
        pending = ++_stripTries < NextSlideTries; // (then the strip's background, until RefreshStripPicture's key changes)
        return null;
    }

    // A slide picture's file read without a lock (the cache deletes it) and shrunk; null for none, the blank or a bad file.
    private Bitmap ReadStripPicture(string path, Size box)
    {
        if (string.IsNullOrEmpty(path) || path == _blankSlide || !File.Exists(path)) return null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var read = Image.FromStream(stream);
            return Shrunk(read, box);
        }
        catch (Exception error) when (error is IOException or ArgumentException or UnauthorizedAccessException)
        {
            return null; // (being written: read on a later tick)
        }
    }

    // When the preview slide's exported picture was written (a deck may be exported again after it loaded).
    private static DateTime StripFileTime(SongSettings preview) =>
        File.GetLastWriteTimeUtc(SlideImageManifest.ImagePath(Gf.PreviewSlideImages.FullPath, Math.Clamp(preview.CurSlide, 1, Math.Max(1, preview.TotalSlides))));

    // A copy that fits the box, never larger than the picture (a079: shown pixel for pixel, so shrunk well).
    internal static Bitmap Shrunk(Image picture, Size box)
    {
        double scale = Math.Min(1, Math.Min((double)box.Width / picture.Width, (double)box.Height / picture.Height));
        int width = Math.Max(1, (int)Math.Round(picture.Width * scale)), height = Math.Max(1, (int)Math.Round(picture.Height * scale));
        var small = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(small);
        using var edges = new ImageAttributes();
        edges.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY); // (no light line at the edges)
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
        g.DrawImage(picture, new Rectangle(0, 0, width, height), 0, 0, picture.Width, picture.Height, GraphicsUnit.Pixel, edges);
        return small;
    }

    // The preview item's slide picture not saved yet (shown from memory), or null.
    private Bitmap UnsavedPicture(int index) => _unsavedNextSlides.Find(slide => slide.Entry.Paths == _nextSlidePaths && slide.Index == index)?.Picture;

    // Those a thumbnail is about to read, saved now.
    private void SaveUnsavedNextSlides(Func<UnsavedSlide, bool> needed)
    {
        foreach (var slide in _unsavedNextSlides.Where(needed).ToList())
        {
            _unsavedNextSlides.Remove(slide);
            SaveUnsaved(slide);
        }
    }

    // Not saved: the slide is drawn again when its item comes back; meanwhile the strip draws its own picture of it.
    private void SaveUnsaved(UnsavedSlide slide)
    {
        try { SaveSlidePicture(slide.Entry.Paths[slide.Index], slide.Picture, slide.Times, afterFill: true); }
        catch (Exception error)
        {
            slide.Entry.Paths[slide.Index] = "";
            WriteDebugLogThrottled("save a next slide", error);
        }
        finally { slide.Picture.Dispose(); }
    }

    /// <summary>At close (the session folder is deleted next): the pictures not saved yet released.</summary>
    private void DropUnsavedNextSlides()
    {
        foreach (var slide in _unsavedNextSlides) slide.Picture.Dispose();
        _unsavedNextSlides.Clear();
    }
}
