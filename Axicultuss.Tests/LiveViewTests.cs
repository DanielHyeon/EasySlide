using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using Xunit;
using Axicultus.Module;

namespace Axicultus.Tests;

// a062 Live view: the rules the main window's live view runs on.
public class LiveViewTests
{
    private static SongSettings Item(ItemSource source, int row, string type, string id) =>
        new() { Source = source, CurItemNo = row, Type = type, ItemID = id };

    [Fact]
    public void ThePreviewItemIsLiveOnlyWhenItIsTheOutputsRowOrSourceItem()
    {
        var output = Item(ItemSource.WorshipList, 2, "D", "17");

        Assert.True(FrmMain.IsOutputItem(Item(ItemSource.WorshipList, 2, "D", "17"), output));
        // The same song on another row of the list has a format of its own.
        Assert.False(FrmMain.IsOutputItem(Item(ItemSource.WorshipList, 3, "D", "17"), output));
        // Another item on the row (after a reorder).
        Assert.False(FrmMain.IsOutputItem(Item(ItemSource.WorshipList, 2, "D", "18"), output));
        // The same song from the songs list: its format is the database's, not the list row's.
        Assert.False(FrmMain.IsOutputItem(Item(ItemSource.SongsList, 0, "D", "17"), output));
        Assert.True(FrmMain.IsOutputItem(Item(ItemSource.SongsList, 0, "D", "17"), Item(ItemSource.SongsList, 0, "D", "17")));
        // Nothing in the output.
        Assert.False(FrmMain.IsOutputItem(Item(ItemSource.WorshipList, 2, "", ""), Item(ItemSource.WorshipList, 2, "", "")));
    }

    // a066: on a collapse or an expand the live picture takes the column's width (16:9 of 90 % of it, as
    // ResizeSampleScreen fits it, and 15 px under it); the live lyrics list keeps its least height.
    [Theory]
    [InlineData(1000, 5, 110, 400, true, 180, 1000 - 5 - 110 - (360 * 9 / 16 + 15))]
    [InlineData(1000, 5, 110, 800, true, 180, 1000 - 5 - 110 - (720 * 9 / 16 + 15))]
    [InlineData(1000, 5, 110, 800, false, 180, 1000 - 5 - 110 - (720 * 3 / 4 + 15))]
    [InlineData(1000, 5, 110, 1600, true, 180, 180)] // the picture would leave the list less than its least
    public void TheLivePictureFitsTheColumnWidth(int height, int splitter, int chrome, int width, bool wide, int least, int expected) =>
        Assert.Equal(expected, FrmMain.FittedOutputLyricsHeight(height, splitter, chrome, width, wide, least));

    // a118: the live list over a picture row squeezed away, its half lower than the button and status rows: the fit counted
    // those rows only as high as that half, so the picture's place came out too low. The rows' own heights count.
    [Fact]
    public void ThePictureIsFittedTheSameFromARowSqueezedAway() => MonitorPresentationTests.RunOnSta(() =>
    {
        const BindingFlags part = BindingFlags.Instance | BindingFlags.NonPublic;
        using var split = new SplitContainer { Orientation = Orientation.Horizontal, Size = new Size(1000, 1400), SplitterWidth = 5, Panel1MinSize = 50, Panel2MinSize = 25 };
        var picture = new Panel { Dock = DockStyle.Fill };
        var status = new Panel { Dock = DockStyle.Top, Height = 27 };
        var buttons = new Panel { Dock = DockStyle.Top, Height = 31 };
        split.Panel2.Controls.AddRange([picture, status, buttons]);
        split.CreateControl(); // (unseen; a real window is never less than 0 high, a control without one is)
        var form = (FrmMain)RuntimeHelpers.GetUninitializedObject(typeof(FrmMain));
        GC.SuppressFinalize(form);
        foreach (var (name, value) in new (string, object)[] { ("splitContainerOutput", split), ("panelOutputBottom", picture), ("panel8", status), ("panel2", buttons) })
            typeof(FrmMain).GetField(name, part)!.SetValue(form, value);

        int Fitted(int from)
        {
            split.SplitterDistance = from;
            typeof(FrmMain).GetMethod("FitOutputPicture", part)!.Invoke(form, null);
            return split.SplitterDistance;
        }

        int fitted = Fitted(400);
        Assert.Equal(fitted, Fitted(1370)); // (25 px left for the rows of 58)
        Assert.Equal(1400 - 5 - 58 - fitted, picture.Height);
    });

    // a079: the live list's height kept while the picture is hidden comes back as it was, in step with the column's height
    // when the window changed meanwhile (as the splitter moves with the picture shown).
    [Theory]
    [InlineData(427, 900, 900, 427)]
    [InlineData(427, 900, 450, 214)]
    [InlineData(301, 0, 800, 301)] // (no column height known yet)
    [InlineData(301, 900, 0, 301)] // (closed minimized)
    public void TheLiveListsHeightComesBackWithThePicture(int lyrics, int columnThen, int column, int expected) =>
        Assert.Equal(expected, FrmMain.LyricsHeightAt(lyrics, columnThen, column));

    // a066: a press outside an open peek closes it and is swallowed with its release and a double click that follows it,
    // so the closing click picks or sends nothing. Inside the peek, or with no peek open, every click passes.
    [Fact]
    public void APressOutsideThePeekClosesItAndIsSwallowed()
    {
        bool open = true;
        int closed = 0;
        long now = 1000;
        IntPtr inside = 1, outside = 2;
        var filter = new PeekClickFilter(hwnd => open ? hwnd == outside : null, () => { closed++; open = false; }) { Clock = () => now };
        bool Send(int msg, IntPtr hwnd)
        {
            var m = Message.Create(hwnd, msg, IntPtr.Zero, IntPtr.Zero);
            return filter.PreFilterMessage(ref m);
        }
        const int Down = 0x201, Up = 0x202, Double = 0x203, RightDown = 0x204, RightUp = 0x205, TitleDown = 0xA1;

        Assert.False(Send(Down, inside));
        Assert.False(Send(Up, inside));
        Assert.Equal(0, closed);
        Assert.True(Send(Down, outside));
        Assert.Equal(1, closed);
        Assert.True(Send(Up, outside));
        now += 100;
        Assert.True(Send(Double, outside)); // the second press of a double click, the peek already closed
        Assert.True(Send(Up, outside));
        now += SystemInformation.DoubleClickTime;
        Assert.False(Send(Double, outside)); // later: the list's own
        Assert.False(Send(Up, outside));
        Assert.False(Send(Down, outside));
        Assert.False(Send(Up, outside));
        Assert.Equal(1, closed);

        open = true;
        Assert.True(Send(RightDown, outside));
        Assert.True(Send(RightUp, outside));
        Assert.Equal(2, closed);
        open = true;
        Assert.False(Send(TitleDown, outside)); // the title bar: closed, the window can still be moved
        Assert.Equal(3, closed);

        // A swallowed press whose release went elsewhere: the next press and its release are the app's.
        open = true;
        now += 10_000;
        Assert.True(Send(Down, outside));
        open = false;
        now += 10_000;
        Assert.False(Send(Down, inside));
        Assert.False(Send(Up, inside));
        // Only the swallowed button's release is swallowed.
        open = true;
        Assert.True(Send(RightDown, outside));
        Assert.False(Send(Up, inside));
        Assert.True(Send(RightUp, inside));
    }

    // a066: the rails' and headers' buttons take no focus (the live list keeps its keys), and are still pressed by UI
    // Automation or a screen reader (PerformClick does nothing on a control that cannot be selected).
    [Fact]
    public void ARailButtonTakesNoFocusAndIsInvokedByAccessibility()
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            using var button = new RailButton();
            int clicks = 0;
            button.Click += (_, _) => clicks++;
            button.CreateControl();
            Assert.False(button.CanSelect);
            button.AccessibilityObject.DoDefaultAction();
            Assert.Equal(1, clicks);
        });
    }

    // a066: F11 / Shift+F11 send and move on: a double press or a held key sends one item, a press after the window sends.
    [Fact]
    public void ASecondSendWithinHalfASecondOfTheLastIsDropped()
    {
        long now = 1_000;
        var guard = new SendRepeatGuard(() => now);
        int sends = 0;
        bool Send() { sends++; return true; }
        Assert.True(guard.Run(Send));
        now += 100;
        Assert.False(guard.Run(Send));
        now += SendRepeatGuard.Window;
        Assert.True(guard.Run(() => { now += 800; return true; })); // a slow send (a PowerPoint item): the window counts from its end
        now += 300;
        Assert.False(guard.Run(Send));
        now += 300;
        Assert.True(guard.Run(Send));
        Assert.Equal(2, sends);
        // A press that sends nothing (Shift+F11 on the first row) opens no window.
        now += 1_000;
        Assert.False(guard.Run(() => false));
        Assert.True(guard.Run(Send));
        // A send that throws still closes the window.
        now += 1_000;
        Assert.Throws<InvalidOperationException>(() => guard.Run(() => throw new InvalidOperationException()));
        Assert.False(guard.Run(Send));
        Assert.Equal(3, sends);
    }

    // A press while a send runs (a message pumped by a slow PowerPoint send) is dropped too.
    [Fact]
    public void APressDuringASendIsDropped()
    {
        long now = 1_000;
        var guard = new SendRepeatGuard(() => now);
        bool inner = true;
        Assert.True(guard.Run(() => { now += SendRepeatGuard.Window * 4; inner = guard.Run(() => true); return true; }));
        Assert.False(inner);
    }

    [Theory]
    [InlineData(0x100, 0L, false)]
    [InlineData(0x100, 1L << 30, true)]          // WM_KEYDOWN of a held key
    [InlineData(0x104, (1L << 30) | 1, true)]    // WM_SYSKEYDOWN of a held key
    [InlineData(0x101, (1L << 30) | (1L << 31), false)] // a key-up has bit 30 set always
    public void AHeldKeysRepeatIsKnown(int msg, long lParam, bool repeat) =>
        Assert.Equal(repeat, SendRepeatGuard.IsAutoRepeat(Message.Create(IntPtr.Zero, msg, IntPtr.Zero, (IntPtr)lParam)));

    // a066: the next item's slides are drawn from a copy: drawing it changes nothing of the preview item.
    [Fact]
    public void ACopyForDrawingSharesNothingThatDrawingChanges()
    {
        var item = new SongSettings();
        using var rows = item.LyricsAndNotationsList;
        item.Initialise();
        item.Type = "D";
        item.ItemID = "17";
        item.TotalSlides = 1;
        item.Slide = new int[2, 8];
        item.Slide[1, 1] = 3;
        item.Format.ShowFontSize[0] = 40;
        item.Lyrics[0].FS_Top = 12;
        rows.Items.Add(new ListViewItem(["0", "1", "line", "", "1>40>"]));

        var copy = item.CopyForDrawing();
        using var copyRows = copy.LyricsAndNotationsList;
        copy.CurSlide = 1;
        copy.FirstShowing = false;
        copy.Slide[1, 1] = 9;
        copy.Format.ShowFontSize[0] = 20;
        copy.Format.ShowLyrics = 7;
        copy.Lyrics[0].FS_Top = 99;
        copy.Lyrics[2].Text = "heading";
        copy.LyricsAndNotationsList.Items[0].SubItems[4].Text = "2>20>4";

        Assert.Equal(3, item.Slide[1, 1]);
        Assert.Equal(40, item.Format.ShowFontSize[0]);
        Assert.NotEqual(7, item.Format.ShowLyrics);
        Assert.Equal(12, item.Lyrics[0].FS_Top);
        Assert.Equal("", item.Lyrics[2].Text);
        Assert.Equal("1>40>", rows.Items[0].SubItems[4].Text);
        Assert.True(item.FirstShowing);
        Assert.Equal("line", copy.LyricsAndNotationsList.Items[0].SubItems[2].Text);
        Assert.Equal(rows.Columns.Count, copy.LyricsAndNotationsList.Columns.Count);
    }

    // a066: the slides are drawn again when the item's text or format changes, not when another slide is picked.
    [Fact]
    public void TheNextSlidesFollowTheTextAndFormatNotTheSlide()
    {
        var item = new SongSettings();
        using var rows = item.LyricsAndNotationsList;
        item.Initialise();
        item.Type = "D";
        item.ItemID = "17";
        item.TotalSlides = 3;
        item.CompleteLyrics = "one";
        string key = FrmMain.NextSlidesKey(item);

        item.CurSlide = 3;
        Assert.Equal(key, FrmMain.NextSlidesKey(item));
        item.Format.ShowFontSize[0] += 4;
        string sized = FrmMain.NextSlidesKey(item);
        Assert.NotEqual(key, sized);
        item.CompleteLyrics = "two";
        Assert.NotEqual(sized, FrmMain.NextSlidesKey(item));
        // Nothing to show: a video (its one slide is the empty background), no item, or no slides.
        item.Type = "M";
        Assert.Equal("", FrmMain.NextSlidesKey(item));
        item.UseDefaultFormat = false; // (but a media item with a background picture of its own shows it)
        item.Format.BackgroundPicture = @"C:\a078\cover.jpg";
        Assert.NotEqual("", FrmMain.NextSlidesKey(item));
        item.Type = "D";
        item.TotalSlides = 0;
        Assert.Equal("", FrmMain.NextSlidesKey(item));
    }

    [Fact]
    public void TheGuardSaysWhileASendRuns()
    {
        var guard = new SendRepeatGuard(() => 0);
        bool during = false;
        guard.Run(() => { during = guard.Running; return true; });
        Assert.True(during);
        Assert.False(guard.Running);
    }

    [Theory]
    [InlineData(3, 8, "3/8")]
    [InlineData(1, 2, "1/2")]
    [InlineData(9, 8, "8/8")] // (a stale slide past the end shows the last)
    [InlineData(1, 1, "")] // one slide: no position, as the WPF app
    [InlineData(0, 5, "")] // no slide picked yet
    public void TheNextStripShowsThePreviewSlidesPosition(int current, int total, string shown)
        => Assert.Equal(shown, FrmMain.NextSlidePosition(current, total)); // a073 D7

    // a079 2.7: the picture at the open panel's foot.
    [Theory]
    [InlineData(1111, 202)] // the panel's width at the output's shape
    [InlineData(603, 201)] // a third of a low panel
    [InlineData(480, 80)] // what the other rows and the list's three rows leave
    [InlineData(410, 0)] // next to nothing: no picture
    public void ThePanelsPictureGivesWayToTheList(int panel, int height)
        => Assert.Equal(height, FrmMain.NextPictureHeight(360, new Size(1920, 1080), panel, 180, 220));

    [Theory]
    [InlineData(1920, 1080, 359, 202)]
    [InlineData(960, 720, 269, 202)] // a 4:3 deck in the 16:9 box: whole
    [InlineData(200, 100, 200, 100)] // never larger than it is
    public void TheStripsPictureFitsItsBoxPixelForPixel(int width, int height, int shownWidth, int shownHeight)
    {
        using var picture = new Bitmap(width, height);
        using (var g = Graphics.FromImage(picture)) g.Clear(Color.White);
        using var shown = FrmMain.Shrunk(picture, new Size(360, 202));
        Assert.Equal(new Size(shownWidth, shownHeight), shown.Size);
        foreach (var corner in new[] { new Point(0, 0), new Point(shown.Width - 1, shown.Height - 1) })
            Assert.Equal(Color.White.ToArgb(), shown.GetPixel(corner.X, corner.Y).ToArgb()); // no dark or light edge
    }

    // a073 D4 (review): a passage edited from the item settings' edit button goes back to the row the preview came from,
    // whatever row is selected (or none), and to no row when it is gone.
    [Theory]
    [InlineData(2, -1, 1)] // no row selected: the preview's own row
    [InlineData(2, 0, 1)] // another row selected: still the preview's own row, not the selected one
    [InlineData(3, 1, 1)] // its row number stale (a row moved above it), the selected row holds it
    [InlineData(3, 0, -1)] // neither holds it: nothing written
    [InlineData(0, -1, -1)]
    public void AnEditedPassageGoesBackToThePreviewsOwnRow(int curItemNo, int selected, int row)
        => Assert.Equal(row, FrmMain.PreviewOrderRow(["D1", "B1:1:1", "T x"], curItemNo, selected, "B1:1:1"));
}
