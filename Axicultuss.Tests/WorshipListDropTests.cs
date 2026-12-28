using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Axicultus.Licensing;
using Axicultus.Module;
using Axicultus.Util;
using Xunit;
using static Axicultus.Tests.LicenceRefusalTests;
using Timer = System.Windows.Forms.Timer;

namespace Axicultus.Tests;

/// <summary>
/// a117: a drop on the worship list goes to the nearest gap, and the drag shows that gap. The real handlers of the main
/// form are called with made events, on a form without a window (see LicenceRefusalTests); the list files are temporary.
/// </summary>
public sealed class WorshipListDropTests : IDisposable
{
    private readonly LicenceSession _session = FrmMain.LicenceSession;
    private readonly (string, string, int, bool) _paths = (Gf.Paths.WorshipDir, Gf.OpenLists.WorshipList, Gf.TotalMusicFiles, Gf.Show.Running);
    private long _now = 1000; // the clock of the drag: a test does not wait
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("worship-list-drop-");

    public WorshipListDropTests()
    {
        FrmMain.LicenceSession = LicenceSession.Fixed(LicenceDeskTests.Gate(LicenceGateKind.Valid));
        Gf.Paths.WorshipDir = _folder.FullName + Path.DirectorySeparatorChar;
        Gf.TotalMusicFiles = 0; // (no scan of the media folder)
    }

    public void Dispose()
    {
        FrmMain.LicenceSession = _session;
        (Gf.Paths.WorshipDir, Gf.OpenLists.WorshipList, Gf.TotalMusicFiles, Gf.Show.Running) = _paths;
        Gf.OutputItem.CurItemNo = Gf.PreviewItem.CurItemNo = Gf.Show.StartPresAt = 0;
        Gf.PreviewItem.Source = default;
        Gf.PreviewItem.ItemID = "";
        _folder.Delete(recursive: true);
    }

    // The same table is in Axicultus.Tests: both apps drop at the same place.
    [Theory]
    [InlineData(1, 3, 22, 20, 1)]  // upper half
    [InlineData(1, 3, 30, 20, 2)]  // the exact middle
    [InlineData(1, 3, 39, 20, 2)]  // lower half
    [InlineData(2, 3, 59, 40, 3)]  // lower half of the last row
    [InlineData(-1, 3, 200, 0, 3)] // below the last row
    [InlineData(-1, 0, 5, 0, 0)]   // empty list
    [InlineData(0, 3, 0, 0, 0)]    // top of the first row
    public void TheNearestGapIsTaken(int row, int count, double y, double rowTop, int gap) =>
        Assert.Equal(gap, FrmMain.InsertIndex(row, count, y, rowTop, 20));

    // The same table is in Axicultus.Tests (the rows with one moved item).
    public static TheoryData<string, int, string> Moves => new()
    {
        { "A", 2, "BACD" }, { "A", 4, "BCDA" }, { "C", 0, "CABD" }, { "B", 1, "ABCD" }, { "B", 2, "ABCD" },
        { "AB", 4, "CDAB" }, { "BD", 0, "BDAC" }, { "BC", 1, "ABCD" }, { "BC", 2, "ABCD" }, { "BC", 3, "ABCD" },
    };

    [Theory]
    [MemberData(nameof(Moves))]
    public void AMoveGivesThisOrder(string moved, int gap, string order) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order("ABCD");
        Select(list, moved);
        Assert.Equal(order != "ABCD", form.GetType().GetMethod("WorshipListMoveChangesOrder", All, [typeof(int)])!.Invoke(form, [gap]));
        if (order == "ABCD") return;
        Call(form, "MoveSelectedWorshipListRows", gap);
        Assert.Equal(order, Text(list));
        Assert.Equal(moved, string.Concat(list.SelectedItems.Cast<ListViewItem>().Select(row => row.Text)));
        Assert.Equal(order, Saved());
    });

    // The whole way: the drop event at the pointer. A drop that leaves the order writes no file and keeps the row objects.
    [Theory]
    [MemberData(nameof(Moves))]
    public void ARowDroppedAtAGapGoesThere(string moved, int gap, string order) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order("ABCD");
        Select(list, moved);
        var rows = list.Items.Cast<ListViewItem>().ToList();
        var e = Event(form, list, Rows("WorshipList"), YOfGap(list, gap));
        Call(form, "WorshipList_DragOver", list, e);
        Assert.Equal(order == "ABCD" ? -1 : gap, Shown(form));
        Assert.Equal(DragDropEffects.Link, e.Effect);
        Drop(form, list, e);
        Assert.Equal(order, Text(list));
        Assert.Equal(order == "ABCD" ? null : order, Saved());
        if (order == "ABCD") Assert.Equal(rows, list.Items.Cast<ListViewItem>());
        Assert.Equal((-1, Rectangle.Empty), (Shown(form), Mark(form)));
    });

    // row: the row the pointer is level with; part: how far down in it. 9 = far below the last row.
    [Theory]
    [InlineData("ABC", 1, 0.2, 5, 1)]
    [InlineData("ABC", 1, 0.8, 5, 2)]
    [InlineData("ABC", 1, 0.8, 195, 2)] // right of the row
    [InlineData("ABC", 0, 0.2, 5, 0)]
    [InlineData("ABC", 0, -0.1, 5, 0)]  // above the first row
    [InlineData("ABC", 0, -0.5, 5, 0)]  // the top border
    [InlineData("ABC", 2, 0.8, 5, 3)]
    [InlineData("ABC", 9, 0, 5, 3)]
    [InlineData("", 0, 0, 5, 0)]
    [InlineData("", 9, 0, 5, 0)]
    public void TheLineIsAtTheGap(string rows, int row, double part, int x, int gap) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order(rows);
        var (top, height) = rows == "" ? (0, 10) : (list.Items[0].Bounds.Top, list.Items[0].Bounds.Height);
        var e = Event(form, list, Rows("SongsList"), (int)Math.Floor(top + (row + part) * height), x);
        Call(form, "WorshipList_DragOver", list, e);
        Assert.Equal((gap, DragDropEffects.Link), (Shown(form), e.Effect));
        Assert.Equal(new Rectangle(0, rows == "" ? 0 : top + gap * height, list.Columns[0].Width, list.LogicalToDeviceUnits(3)), Mark(form));
        Call(form, "WorshipList_DragLeave", list, EventArgs.Empty);
        Assert.Equal((-1, Rectangle.Empty), (Shown(form), Mark(form)));
    });

    // No empty space below the last row: the end is its lower half, and the line is still inside the list.
    [Fact]
    public void AFullListTakesADropAtItsEnd() => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order("ABCD");
        list.ClientSize = new Size(list.ClientSize.Width, list.Items[3].Bounds.Bottom);
        Call(form, "WorshipList_DragOver", list, Event(form, list, Rows("SongsList"), list.ClientSize.Height - 1));
        Assert.Equal((4, list.ClientSize.Height), (Shown(form), Mark(form).Bottom));
    });

    // At the edge the list scrolls; the place is that of the row that is under the pointer after it.
    [Fact]
    public void TheListScrollsAndTheGapIsFoundAgain() => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order("ABCDEFGHIJ");
        list.ClientSize = new Size(list.ClientSize.Width, list.Items[3].Bounds.Bottom);
        var e = Event(form, list, Rows("SongsList"), list.ClientSize.Height - 2);
        OverAfter(0, form, list, e);
        OverAfter(300, form, list, e);
        Assert.Equal((1, 5), (list.TopItem.Index, Shown(form)));
        OverAfter(300, form, list, e);
        Assert.Equal((2, 6), (list.TopItem.Index, Shown(form)));
        e = Event(form, list, Rows("SongsList"), list.TopItem.Bounds.Top + 1);
        OverAfter(0, form, list, e);
        OverAfter(300, form, list, e);
        Assert.Equal((1, 1), (list.TopItem.Index, Shown(form)));
        // The top border of a scrolled list: the first row that is seen.
        Assert.Equal(1, form.GetType().GetMethod("WorshipListDropPlace", All, [typeof(DragEventArgs)])!.Invoke(form, [Event(form, list, Rows("SongsList"), -1)]));
    });

    // A click that Windows takes for a drag: the pointer stays on the dragged row, at an edge where a drag scrolls.
    // Order and file stay as they are, however often DragOver comes.
    [Theory]
    [MemberData(nameof(Edges))]
    public void AClickAtTheEdgeMovesNothing(bool bottom, int cutOff, double part, int overs) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order("ABCDEFGHIJ");
        list.ClientSize = new Size(list.ClientSize.Width, list.Items[3].Bounds.Bottom + cutOff);
        if (!bottom) list.Items[8].EnsureVisible();
        int row = bottom ? (cutOff > 0 ? 4 : 3) : list.TopItem.Index;
        int y = Math.Min(list.Items[row].Bounds.Top + (int)(part * list.Items[row].Bounds.Height), list.ClientSize.Height - 1);
        list.Items[row].Selected = true;
        int top = list.TopItem.Index;
        var e = Event(form, list, Rows("WorshipList"), y);
        for (int i = 0; i < overs; i++) OverAfter(300, form, list, e);
        Assert.Equal((top, -1), (list.TopItem.Index, overs == 0 ? -1 : Shown(form)));
        Drop(form, list, e);
        Assert.Equal(("ABCDEFGHIJ", null), (Text(list), Saved()));
    });

    public static IEnumerable<object[]> Edges() =>
        from edge in new (bool Bottom, int CutOff)[] { (true, 0), (true, 6), (false, 0) }
        from part in new[] { 0.2, 0.8 }
        from overs in new[] { 0, 1, 2 }
        select new object[] { edge.Bottom, edge.CutOff, part, overs };

    // The pointer was on another row, or outside the list: this is a drag, and it reaches the rows out of sight.
    [Theory]
    [InlineData("C", false, "ABDEFGHIJC")]
    [InlineData("D", true, "ABCEFGHIJD")]
    public void ARealDragStillScrollsToTheEnd(string moved, bool leaves, string order) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order("ABCDEFGHIJ");
        list.ClientSize = new Size(list.ClientSize.Width, list.Items[3].Bounds.Bottom);
        Select(list, moved);
        var e = Event(form, list, Rows("WorshipList"), list.ClientSize.Height - 1);
        if (leaves)
        {
            Call(form, "WorshipList_DragOver", list, e);
            Call(form, "WorshipList_DragLeave", list, EventArgs.Empty);
        }
        for (int i = 0; i < 12; i++) OverAfter(300, form, list, e);
        Assert.Equal(10, Shown(form));
        Drop(form, list, e);
        Assert.Equal((order, order), (Text(list), Saved()));
    });

    // C is pressed and the hand slips into the upper half of D, the lowest row that is seen: nothing scrolls, nothing moves.
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void ASlipIntoTheNextRowMovesNothing(int overs) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list, e) = AtTheEdge("WorshipList");
        OverAfter(0, form, list, e);
        for (int i = 1; i < overs; i++) OverAfter(i == 1 ? 299 : 0, form, list, e);
        Assert.Equal((0, -1), (list.TopItem.Index, Shown(form)));
        Drop(form, list, e);
        Assert.Equal(("ABCDEFGHIJ", null), (Text(list), Saved()));
        Assert.False(Get<Timer>(form, "worshipListDragTimer").Enabled);
    });

    // Held there: one step each 300 ms, however often DragOver comes; the gap is that of the row under the pointer then.
    [Theory]
    [InlineData("WorshipList")]
    [InlineData("SongsList")]
    public void TheListScrollsOneStepEach300Ms(string from) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list, e) = AtTheEdge(from);
        for (int ms = 0; ms <= 1000; ms += 10)
        {
            OverAfter(ms == 0 ? 0 : 10, form, list, e);
            int steps = ms / 300;
            Assert.Equal((ms, steps, steps > 0 || from != "WorshipList" ? 3 + steps : -1), (ms, list.TopItem.Index, Shown(form)));
        }
    });

    // The pointer comes onto another row, or the drag leaves the list: the wait starts again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnotherRowStartsTheWaitAgain(bool leaves) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list, e) = AtTheEdge("SongsList");
        OverAfter(0, form, list, e);
        if (leaves) Call(form, "WorshipList_DragLeave", list, EventArgs.Empty);
        else OverAfter(200, form, list, Event(form, list, Rows("SongsList"), list.Items[1].Bounds.Top + 1));
        OverAfter(200, form, list, e);
        OverAfter(299, form, list, e);
        Assert.Equal(0, list.TopItem.Index);
        OverAfter(1, form, list, e);
        Assert.Equal(1, list.TopItem.Index);
    });

    // Windows promises a DragOver only while the pointer moves: a timer goes on from the last one while it rests.
    [Fact]
    public void ARestingPointerScrollsWithoutDragOver() => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list, e) = AtTheEdge("SongsList");
        var timer = Get<Timer>(form, "worshipListDragTimer");
        OverAfter(0, form, list, e);
        Assert.True(timer.Enabled);
        _now += 300;
        Call(form, "ShowWorshipListDragPlace");
        Assert.Equal((1, 4), (list.TopItem.Index, Shown(form)));
        Call(form, "WorshipList_DragLeave", list, EventArgs.Empty);
        Assert.False(timer.Enabled);
        Call(form, "WorshipList_DragOver", list, e);
        Call(form, "WorshipList_DragOver", list, Event(form, list, Files("x.zip"), 5));
        Assert.False(timer.Enabled);
        string source = File.ReadAllText(Path.Combine(CompactScaleTests.RepoRoot(), "Axicultuss", "Forms", "FrmMain.cs"));
        Assert.Contains("worshipListDragTimer.Tick += (_, _) => Guard(\"show the place of the drag\", ShowWorshipListDragPlace);", source);
        Assert.Contains("Disposed += (_, _) => worshipListDragTimer.Dispose();", source);
    });

    // The dragged data fails at the drop: the list does not go on scrolling by itself.
    [Fact]
    public void ADropThatFailsEndsTheTimer() => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list, e) = AtTheEdge("SongsList");
        OverAfter(0, form, list, e);
        Assert.ThrowsAny<Exception>(() => Call(form, "WorshipList_DragDrop", list, Event(form, list, Files(), 5)));
        Assert.False(Get<Timer>(form, "worshipListDragTimer").Enabled);
    });

    // Ten rows, four are seen; C is selected, the pointer is in the upper half of D.
    private (FrmMain, ListView, DragEventArgs) AtTheEdge(string from)
    {
        var (form, list) = Order("ABCDEFGHIJ");
        list.ClientSize = new Size(list.ClientSize.Width, list.Items[3].Bounds.Bottom);
        Select(list, "C");
        return (form, list, Event(form, list, Rows(from), list.Items[3].Bounds.Top + 2));
    }

    // What comes from outside scrolls on a selected row too.
    [Fact]
    public void ADragFromOutsideScrollsOnASelectedRow() => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order("ABCDEFGHIJ");
        list.ClientSize = new Size(list.ClientSize.Width, list.Items[3].Bounds.Bottom);
        Select(list, "D");
        var e = Event(form, list, Rows("SongsList"), list.ClientSize.Height - 1);
        OverAfter(0, form, list, e);
        OverAfter(300, form, list, e);
        Assert.Equal((1, 5), (list.TopItem.Index, Shown(form)));
    });

    // The last row is cut off by the lower edge: the drag shows it whole, so its lower half can be reached.
    [Theory]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(12)]
    public void ACutOffLastRowIsShownWhole(int visible) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order("ABCD");
        list.ClientSize = new Size(list.ClientSize.Width, list.Items[3].Bounds.Top + visible);
        var e = Event(form, list, Rows("SongsList"), list.ClientSize.Height - 1);
        OverAfter(0, form, list, e);
        OverAfter(300, form, list, e);
        Assert.Equal(4, Shown(form));
        Assert.True(list.Items[3].Bounds.Bottom <= list.ClientSize.Height);
    });

    // Rows that are not next to each other are dragged. On one of them nothing happens; on another row they are gathered at
    // the gap of the original order. The space below the last row is no other row: a slip from the last row into it does
    // nothing either, until the pointer has been on a row that is not dragged (over).
    [Theory]
    [InlineData("ABCD", "AC", 0, false, null, "ABCD")]
    [InlineData("ABCD", "AC", 0, true, null, "ABCD")]
    [InlineData("ABCD", "AC", 1, false, null, "ACBD")] // gap 1
    [InlineData("ABCD", "AC", 1, true, null, "BACD")]  // gap 2
    [InlineData("ABCD", "AC", 2, false, null, "ABCD")]
    [InlineData("ABCD", "AC", 2, true, null, "ABCD")]
    [InlineData("ABCD", "AC", 3, false, null, "BACD")] // gap 3
    [InlineData("ABCD", "AC", 3, true, null, "BDAC")]  // gap 4
    [InlineData("ABC", "AC", 3, false, null, "ABC")]   // 3 rows: below the last one
    [InlineData("ABCDE", "BE", 5, false, null, "ABCDE")]
    [InlineData("ABC", "AC", 3, false, 1, "BAC")]
    [InlineData("ABCDE", "BE", 5, false, 2, "ACDBE")]
    [InlineData("ABCD", "AC", 4, false, null, "BDAC")] // the last row is not dragged
    public void ADropOnADraggedRowDoesNothing(string before, string dragged, int row, bool lowerHalf, int? over, string order) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order(before);
        Select(list, dragged);
        var rows = list.Items.Cast<ListViewItem>().ToList();
        if (over is { } other) Call(form, "WorshipList_DragOver", list, Event(form, list, Rows("WorshipList"), list.Items[other].Bounds.Top + 1));
        int y = row == before.Length ? list.Items[row - 1].Bounds.Bottom + 3 : lowerHalf ? list.Items[row].Bounds.Bottom - 1 : list.Items[row].Bounds.Top + 1;
        var e = Event(form, list, Rows("WorshipList"), y);
        Call(form, "WorshipList_DragOver", list, e);
        Assert.Equal((order == before ? -1 : row + (lowerHalf ? 1 : 0), DragDropEffects.Link), (Shown(form), e.Effect));
        Drop(form, list, e);
        Assert.Equal((order, order == before ? null : order), (Text(list), Saved()));
        if (order == before) Assert.Equal(rows, list.Items.Cast<ListViewItem>());
    });

    [Theory]
    [InlineData("x.txt", true)]
    [InlineData("x.pptx", true)]
    [InlineData("x.zip", false)]
    [InlineData("x", false)]
    public void WhatCannotBeTakenShowsNoLine(string file, bool taken) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order("ABC");
        var e = Event(form, list, Files(file), YOfGap(list, 1));
        Call(form, "WorshipList_DragOver", list, e);
        Assert.Equal((taken ? 1 : -1, taken ? DragDropEffects.Link : DragDropEffects.None), (Shown(form), e.Effect));
        Assert.All(list.Items.Cast<ListViewItem>(), row => Assert.NotEqual(Color.Yellow, row.BackColor));
    });

    // A picture becomes the background of the row it is on: the whole row is marked, in both halves; below the rows nothing.
    [Theory]
    [InlineData(1.2, 1)]
    [InlineData(1.8, 1)]
    [InlineData(5, -1)]
    public void APictureMarksTheRow(double at, int row) => MonitorPresentationTests.RunOnSta(() =>
    {
        var (form, list) = Order("ABC");
        var (top, height) = (list.Items[0].Bounds.Top, list.Items[0].Bounds.Height);
        Call(form, "WorshipList_DragOver", list, Event(form, list, Files("x.jpg"), (int)(top + at * height)));
        Assert.Equal(row, Shown(form));
        Assert.Equal(row < 0 ? Rectangle.Empty : new Rectangle(0, top + row * height, list.Columns[0].Width, height), Mark(form));
    });

    // A list file puts in several rows; the next file goes after them.
    [Fact]
    public void AFileAfterAListFileGoesBehindItsRows() => MonitorPresentationTests.RunOnSta(() =>
    {
        string File(string name, string text = "x") { string path = Path.Combine(_folder.FullName, name); System.IO.File.WriteAllText(path, text); return path; }
        string rows = string.Join(",", new[] { "1", "2", "3" }.Select(n => $$"""{"itemId":"T1","title":{{System.Text.Json.JsonSerializer.Serialize(File(n + ".txt"))}},"folder":"","formatData":""}"""));
        string inner = File("L.json", $$"""{"version":2,"items":[{{rows}}]}""");
        string none = File("N.json", """{"version":2,"items":[]}""");
        var (form, list) = Order("AB");
        Drop(form, list, Event(form, list, Files(inner, none, File("P.txt")), YOfGap(list, 1)));
        Assert.Equal("A123PB", Text(list));
        Assert.Equal("123P", string.Concat(list.SelectedItems.Cast<ListViewItem>().Select(row => row.Text)));
        Assert.Equal("A123PB", Saved());
    });

    // a122: Axicultus.Mcp.Tests\MediaRows.json is the list the service preparation server saves (MediaRowTests there holds
    // it against the server): a text row, a clip without options, the clip with volume 60 and repeat, a sound that is
    // muted; the list has a volume, a balance, widescreen and a media monitor of its own. MediaRowCases.json: options over
    // lists of other settings, and what plays. Axicultus.Tests holds the same files against the WPF app.
    [Fact]
    public void AMediaRowOfTheServerIsTheRowOfADroppedFileAndIsReadWithItsOptions() => MonitorPresentationTests.RunOnSta(() =>
    {
        string File(string name) { string path = Path.Combine(_folder.FullName, name); Directory.CreateDirectory(Path.GetDirectoryName(path)!); System.IO.File.WriteAllText(path, "x"); return path; }
        File(@"송구영신\■찬송.txt");
        var (clip, sound) = (File(@"영상\새해 영상.mp4"), File(@"영상\종소리.mp3"));
        string escaped = System.Text.Json.JsonSerializer.Serialize(_folder.FullName, new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }).Trim('"');
        string server = Path.Combine(_folder.FullName, "server.json"), saved = Path.Combine(_folder.FullName, "order.json");
        System.IO.File.WriteAllText(server, System.IO.File.ReadAllText(Path.Combine(CompactScaleTests.RepoRoot(), "Axicultus.Mcp.Tests", "MediaRows.json")).Replace("{folder}", escaped));
        var document = ServiceListDocument.Read(System.IO.File.ReadAllText(server));

        var extensions = Gf.MediaFileExtensions.ToArray();
        string[] header = [.. Gf.HeaderData];
        string listFormat = Gf.GetListFormat("");
        try
        {
            Gf.MediaFileExtensions.Clear();
            Gf.MediaFileExtensions.AddRange([new() { Extension = ".mp4" }, new() { Extension = ".mp3" }]);

            // The row this app writes for a file dropped on the list.
            var (form, list) = Order("");
            Drop(form, list, Event(form, list, Files(clip), 5));
            Assert.Equal(document.Items[1], Assert.Single(ServiceListDocument.Read(System.IO.File.ReadAllText(saved)).Items));

            // The server's list, read by the app's own reader and saved again: the same rows.
            (form, list) = Order("");
            Drop(form, list, Event(form, list, Files(server), 5));
            Assert.Equal(document.Items, ServiceListDocument.Read(System.IO.File.ReadAllText(saved)).Items);

            // What it plays: the list's header first (as LoadIndexFile), then the row's own format.
            Gf.LoadHeaderData(document.FormatData, Gf.HeaderData, '>');
            Gf.ApplyHeaderData();
            // (FrmLaunchShow takes the list's monitor where the row names none)
            (string, string, int, int, bool, bool, bool, string) Read(string id, string format)
            {
                var item = new SongSettings();
                Gf.LoadIndividualData(item, id, format, 1);
                Gf.LoadIndividualFormatData(item, item.Format.FormatString);
                return (item.Type, item.Format.MediaLocation, item.Format.MediaVolume, item.Format.MediaBalance, item.Format.MediaMute == 1, item.Format.MediaRepeat == 1,
                    item.Format.MediaWidescreen == 1, item.Format.MediaOutputMonitorName is { Length: > 0 } own ? own : Gf.ListFormat.MediaOutputMonitorName);
            }
            (string, string, int, int, bool, bool, bool, string) Row(int row) => Read(list.Items[row].SubItems[1].Text, list.Items[row].SubItems[2].Text);
            const string monitor = @"\\.\DISPLAY3";
            // Without a field 53 of its own the app reads a row's balance as -1, not as the list's (as for any dropped file).
            Assert.Equal(("M", clip, 70, -1, false, false, true, monitor), Row(1));
            Assert.Equal(("M", clip, 60, 20, false, true, true, monitor), Row(2));
            Assert.Equal(("M", sound, 70, 20, true, false, true, monitor), Row(3));

            using var cases = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(Path.Combine(CompactScaleTests.RepoRoot(), "Axicultus.Mcp.Tests", "MediaRowCases.json")));
            foreach (var c in cases.RootElement.EnumerateArray())
            {
                if (c.TryGetProperty("app", out var app) && app.GetString() != "Axicultuss") continue;
                Gf.LoadHeaderData(c.GetProperty("header").GetString(), Gf.HeaderData, '>');
                Gf.ApplyHeaderData();
                int balance = c.GetProperty("format").GetString()!.Contains("53=") ? c.GetProperty("balance").GetInt32() : -1;
                Assert.Equal(("M", clip, c.GetProperty("volume").GetInt32(), balance, c.GetProperty("mute").GetBoolean(),
                    c.GetProperty("repeat").GetBoolean(), c.GetProperty("widescreen").GetBoolean(), c.GetProperty("monitor").GetString()), Read("M" + clip, c.GetProperty("format").GetString()));
            }
        }
        finally
        {
            Gf.MediaFileExtensions.Clear();
            Gf.MediaFileExtensions.AddRange(extensions);
            Gf.LoadHeaderData(listFormat, Gf.HeaderData, '>');
            Gf.ApplyHeaderData();
            header.CopyTo(Gf.HeaderData, 0);
        }
    });

    private (FrmMain, ListView) Order(string rows)
    {
        var form = Bare<FrmMain>();
        // (field initializers did not run)
        Field(form, "_listStamps").SetValue(form, new Dictionary<string, string>());
        Field(form, "worshipListScrollRow").SetValue(form, -1);
        Field(form, "WorshipListDragClock").SetValue(form, () => _now);
        Get<Control>(form, "SessionList").Text = "order";
        var list = Get<ListView>(form, "WorshipListItems");
        foreach (char row in rows) list.Items.Add(new ListViewItem([row.ToString(), "T" + row + ".txt", "", "", "", "", "", ""]));
        list.View = View.Details;
        list.HeaderStyle = ColumnHeaderStyle.None;
        list.FullRowSelect = true;
        list.Size = new Size(230, 400);
        list.Columns.Add("", 200);
        _ = list.Handle;
        return (form, list);
    }

    // The order is changed and saved before the preview is loaded, which needs the whole main window: it ends there.
    private static void Drop(FrmMain form, ListView list, DragEventArgs e)
    {
        try { Call(form, "WorshipList_DragDrop", list, e); }
        catch (TargetInvocationException ex) when (ex.InnerException!.StackTrace!.Contains("FrmMain.LoadItem(")) { }
    }

    // The pointer rests this long, then comes the next DragOver.
    private void OverAfter(int ms, FrmMain form, ListView list, DragEventArgs e)
    {
        _now += ms;
        Call(form, "WorshipList_DragOver", list, e);
    }

    private static void Select(ListView list, string rows)
    {
        foreach (ListViewItem row in list.Items) row.Selected = rows.Contains(row.Text);
    }

    private static string Text(ListView list) => string.Concat(list.Items.Cast<ListViewItem>().Select(row => row.Text));

    // The titles in the saved list file; null when it was not written.
    private string Saved()
    {
        string path = Path.Combine(_folder.FullName, "order.json");
        return File.Exists(path) ? string.Concat(ServiceListDocument.Read(File.ReadAllText(path)).Items.Select(item => Path.GetFileNameWithoutExtension(item.Title))) : null;
    }

    private static int Shown(FrmMain form) => (int)form.GetType().GetProperty("WorshipListInsertAt", All)!.GetValue(form)!;
    private static Rectangle Mark(FrmMain form) => Get<Rectangle>(form, "worshipListDropMark");

    // Just below the line between two rows, or just above the end.
    private static int YOfGap(ListView list, int gap) => gap < list.Items.Count ? list.Items[gap].Bounds.Top + 1 : list.Items[gap - 1].Bounds.Bottom - 1;

    private static (string, DataObject) Rows(string from) => (from, new DataObject("System.Windows.Forms.ListView+SelectedListViewItemCollection", "x"));
    private static (string, DataObject) Files(params string[] files) => ("", new DataObject(DataFormats.FileDrop, files));

    private static DragEventArgs Event(FrmMain form, ListView list, (string From, DataObject Data) what, int y, int x = 5)
    {
        Field(form, "DragListView").SetValue(form, what.From);
        var at = list.PointToScreen(new Point(x, y));
        return new DragEventArgs(what.Data, 0, at.X, at.Y, DragDropEffects.All, DragDropEffects.None);
    }
}
