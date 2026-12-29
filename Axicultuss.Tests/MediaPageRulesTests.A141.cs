#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using DirectShowLib;
using Xunit;
using static Axicultus.Tests.LicenceRefusalTests;

namespace Axicultus.Tests;

// a141: the rules both apps share: the operator's own sound, a missing file, a clip with no show, the place set before a send.
public sealed partial class MediaPageRulesTests
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static void SetOutputItem(string file, int number) => (Gf.OutputItem.Type, Gf.OutputItem.ItemID, Gf.OutputItem.Title, Gf.OutputItem.CurItemNo, Gf.OutputItem.Source, Gf.OutputItem.Format) =
        ("M", file, "on the output", number, ItemSource.WorshipList, new SongFormat { MediaOption = 2, MediaLocation = file });

    private static void PlayOnOutput(Page page, string file) => typeof(FrmMain).GetMethod("PlayMediaOnOutputMonitor", Hidden)!.Invoke(page.Form, [file, null, 0.0]);

    // The status line's messages. A message box would hold the test: the sources are asked first (AskedInTheStatusLine).
    private static List<string> Told(Action act)
    {
        var notice = typeof(FrmMain).GetField("noticeGiven", Hidden)!;
        List<string> told = [];
        notice.SetValue(null, (Action<string>)told.Add);
        try { act(); }
        finally { notice.SetValue(null, null); }
        return told;
    }

    private static void AssertNoBoxFor(string key)
    {
        foreach (string file in Directory.GetFiles(Path.Combine(CompactScaleTests.RepoRoot(), "Axicultuss", "Forms"), "FrmMain*.cs"))
            Assert.DoesNotMatch(@"MessageBox\.Show\(UiText\.\w+\(nameof\(FrmMain\), """ + key, File.ReadAllText(file));
    }

    // An output of 1 px at a screen's edge: a test needs one that is on.
    private static void WithOutput(Action act)
    {
        var set = Gf.Monitors;
        var kept = (set.OutputOption, set.OutputCustomLeft, set.OutputCustomTop, set.OutputCustomWidth);
        var edge = Screen.AllScreens.MinBy(screen => screen.Bounds.Left)!.Bounds;
        try
        {
            (set.OutputOption, set.OutputCustomLeft, set.OutputCustomTop, set.OutputCustomWidth) = (1, edge.Left - 9, edge.Top, 10);
            act();
        }
        finally { (set.OutputOption, set.OutputCustomLeft, set.OutputCustomTop, set.OutputCustomWidth) = kept; }
    }

    // Sends an item to a real show window (made, not shown; its output is off the screens), as the main form does.
    private static void WithShow(Action<Page, FrmLaunchShow, Action<string, int>> exercise, int seconds = 60) => WithPage(page =>
    {
        var main = typeof(FrmMain).GetProperty("frmMain")!;
        var output = typeof(DisplayInfo).GetProperty("Output", Hidden)!;
        var before = (main.GetValue(null), output.GetValue(null), Gf.OutputScreen.Dual, Gf.TotalWorshipListItems, Gf.Show.OutputList, Gf.OpenLists.WorshipList, Gf.Show.RestartItemActioned, Gf.Show.StartPresAt, Gf.Show.AdHocItemPresent, Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight);
        using var show = new FrmLaunchShow();
        var kept = Gf.LiveItem.LyricsAndNotationsList;
        using var lines = new ListView(); // (one of this thread)
        try
        {
            Gf.InitializeVerseHeadings();
            Gf.LiveItem.LyricsAndNotationsList = lines;
            Gf.LiveItem.Initialise();
            main.SetValue(null, page.Form);
            Field(page.Form, "LiveShow").SetValue(page.Form, show);
            output.SetValue(null, new MonitorPlacement("", new(-32000, -32000, 10, 10), Enabled: true));
            (Gf.OutputScreen.Dual, Gf.TotalWorshipListItems, Gf.Show.OutputList, Gf.OpenLists.WorshipList) = (true, 0, "Sunday", "another"); // (the item as it is)
            (Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight) = (640, 360);
            (Gf.Show.Running, Gf.Show.RestartItemActioned, Gf.Show.MediaLocation) = (true, true, "");
            exercise(page, show, (item, row) =>
            {
                SetOutputItem(item[1..], row);
                Gf.OutputItem.Type = item[..1];
                if (item[0] != 'M') Gf.OutputItem.Format = new SongFormat();
                Gf.OutputItem.Format.FormatString = "21=0>"; // (its own format: the list's is not loaded here)
                var drawing = Record.Exception(() => show.Remote_SongChanged(false)); // (its drawing at the end needs a window that is shown)
                Assert.True(Gf.LiveItem.ItemID == item[1..] && (Gf.LiveItem.Type != "M" || !File.Exists(Gf.LiveItem.ItemID) || show.MediaPlayer != null), drawing?.ToString());
                page.Refresh();
            });
        }
        finally
        {
            Gf.Show.Running = false;
            show.MediaPlayer?.Remote_StopItem();
            Gf.LiveItem.LyricsAndNotationsList = kept;
            main.SetValue(null, before.Item1);
            output.SetValue(null, before.Item2);
            (_, _, Gf.OutputScreen.Dual, Gf.TotalWorshipListItems, Gf.Show.OutputList, Gf.OpenLists.WorshipList, Gf.Show.RestartItemActioned, Gf.Show.StartPresAt, Gf.Show.AdHocItemPresent, Gf.OutputScreen.BufferWidth, Gf.OutputScreen.BufferHeight) = before;
        }
    }, seconds);

    // ---- the operator's own sound ----

    [Theory]
    [InlineData("page")]
    [InlineData("play on output")]
    [InlineData("tool row")]
    public void ASoundStartedByAButtonGoesOnOverASendAndOwnMediaTakeOver(string by) => WithShow((page, show, send) => WithOutput(() =>
    {
        Gf.Show.Running = false;
        page.Choose(page.OwnFile, 1);
        if (by == "page") page.Press("_mediaPlay");
        else if (by == "play on output") PlayOnOutput(page, page.OwnFile);
        else
        {
            SetOutputItem(page.OwnFile, 1);
            page.Refresh();
            Call(page.Form, "PausePlayMedia");
        }
        Assert.Equal(page.OwnFile, page.Own.UnseenFile);
        string text = page.OwnFile + ".txt";
        File.WriteAllText(text, "no medium");
        try
        {
            Gf.Show.Running = true;
            send("T" + text, 2);
            Assert.Equal((page.OwnFile, PlayState.Running), (page.Own.UnseenFile, page.Own.ClipState));
            send("M" + page.LiveFile + ".gone", 3);
            Assert.Equal((page.OwnFile, PlayState.Running), (page.Own.UnseenFile, page.Own.ClipState));
            send("M" + page.LiveFile, 4);
            Assert.False(page.Own.InUse);
            Assert.Equal((page.LiveFile, PlayState.Running), (show.MediaPlayer.ClipFile, show.MediaPlayer.ClipState));
        }
        finally { File.Delete(text); }
    }));

    // ---- a file that is missing ----

    [Theory]
    [InlineData(".gone.wav")]
    [InlineData(".gone.mp4")]
    public void AMissingRowIsToldInTheStatusLineAndNothingPlays(string extension) => WithPage(page =>
    {
        AssertNoBoxFor("MediaFileNotFound");
        string gone = page.OwnFile + extension, plain = UiText.Format("FrmMain", "MediaFileNotFound", gone), output = UiText.Format("FrmMain", "OutputMediaNotFound", gone);
        Assert.Contains(gone, output);
        DoubleClick(page, page.OwnFile); // (a sound started by hand plays on)
        var list = page.Part<ListView>("WorshipListItems");
        list.Items.Add(new ListViewItem(["gone", "M" + gone, ""]));
        _ = list.Handle;
        list.Items[0].Selected = true;
        (Gf.PreviewItem.Type, Gf.PreviewItem.Path) = ("M", gone);
        (Gf.PreviewItem.ItemID, Gf.PreviewItem.Source) = (gone, ItemSource.WorshipList);

        Assert.Equal([plain], Told(() => _ = Record.Exception(() => Call(page.Form, "WorshipListItems_DoubleClick", list, EventArgs.Empty))));
        Assert.Equal((false, ""), (Gf.Show.Running, Gf.OutputItem.ItemID)); // (not sent)
        Assert.Equal([plain], Told(() => Call(page.Form, "WorshipListPlay")));
        Assert.Equal([output], Told(() => Call(page.Form, "WorshipListPlayOnOutputMonitor")));
        SetOutputItem(gone, 1);
        page.Refresh();
        Assert.Equal([output], Told(() => page.Press("_stripPlay")));
        Assert.Equal((page.OwnFile, PlayState.Running), (page.Own.UnseenFile, page.Own.ClipState));

        page.Own.Remote_StopItem();
        page.Choose(gone, 1); // (before its length was read, so the button is on)
        Assert.Equal([plain], Told(() => page.Press("_mediaPlay")));
        Assert.True(Until(() => !page.On("_mediaPlay")));
        Assert.Equal((gone, true, false), (page.Text("_mediaFile"), page.Text("_mediaStatus").StartsWith("실패"), page.Own.InUse));
    });

    [Fact]
    public void EachSendOfAMissingRowIsToldAndNothingPlaysInItsPlace() => WithShow((page, show, send) =>
    {
        string gone = page.OwnFile + ".gone.wav";
        var output = UiText.Format("FrmMain", "OutputMediaNotFound", gone);
        var (option, medium) = (Gf.ListFormat.MediaOption, Gf.ListFormat.MediaLocation);
        try
        {
            (Gf.ListFormat.MediaOption, Gf.ListFormat.MediaLocation) = (2, page.OwnFile); // (the list's default)
            send("M" + page.LiveFile, 1);
            Assert.Equal(PlayState.Running, show.MediaPlayer.ClipState);
            Assert.Empty(Told(() => send("M" + page.LiveFile, 1)));
            for (int i = 0; i < 2; i++)
            {
                Assert.Equal([output], Told(() => send("M" + gone, 2)));
                Assert.Null(show.MediaPlayer);
            }
            Assert.True(page.Part<Control>("_mediaStrip").Visible);
            Assert.Equal([output], Told(() => page.Press("_stripPlay")));
            Gf.Show.Black = true;
            Assert.Empty(Told(() => send("M" + gone, 2)));
            (Gf.Show.Black, Gf.Show.Clear) = (false, true);
            Assert.Empty(Told(() => send("M" + gone, 2)));
        }
        finally { (Gf.Show.Black, Gf.Show.Clear, Gf.ListFormat.MediaOption, Gf.ListFormat.MediaLocation) = (false, false, option, medium); }
    });

    // ---- a clip with no show ----

    [Fact]
    public void WithTheOutputMonitorNoneNothingPlaysAndTheStatusLineSaysWhy() => WithPage(page =>
    {
        AssertNoBoxFor("ConfigureOutputMonitor");
        string video = page.OwnFile + ".mp4";
        File.Copy(page.OwnFile, video);
        try
        {
            page.Choose(video, 1);
            Assert.True(Until(() => page.On("_mediaBar")));
            page.Drag("_mediaBar", 0.5);
            Assert.Equal([UiText.Get("FrmMain", "ConfigureOutputMonitor")], Told(() => page.Press("_mediaPlay")));
            Assert.False(page.Own.InUse);
            Assert.Equal((30.0, Word("MediaStateReady")), (Math.Round(page.Part<double>("_mediaStart")), page.Text("_mediaStatus"))); // (not used: nothing played)
        }
        finally { File.Delete(video); }
    });

    [Fact]
    public void TheStripIsTheOwnVideosWithNoShowAndGoesWithIt() => WithPage(page =>
    {
        SetOutputItem(page.LiveFile, 2);
        Page.OffScreen(page.Own, shown: true);
        Assert.NotEqual(0, page.Own.PlayStandaloneFile(page.OwnFile));
        page.Refresh();
        Assert.Equal((Path.GetFileNameWithoutExtension(page.OwnFile), page.OwnFile), (page.Text("_stripTitle"), page.Text("_stripSource")));
        Assert.Contains("/01:00", page.Text("_stripStatus"));
        page.Press("_stripPlay");
        Assert.Equal(PlayState.Paused, page.Own.ClipState);
        Assert.StartsWith(Word("MediaStatePaused"), page.Text("_stripStatus"));

        // Over a show whose item has no medium too; a live item's medium comes first.
        (Gf.Show.Running, Gf.Show.MediaLocation) = (true, "");
        page.Refresh();
        Assert.Equal((true, page.OwnFile), (page.Part<Control>("_mediaStrip").Visible, page.Text("_stripSource")));
        Gf.Show.Running = false;

        page.Key(MediaKeyAction.CloseVideo);
        page.Refresh();
        Assert.Equal(("on the output", page.LiveFile), (page.Text("_stripTitle"), page.Text("_stripSource"))); // (the output item's again)
        Assert.StartsWith(Word("MediaStripReady"), page.Text("_stripStatus"));
        (Gf.OutputItem.Type, Gf.OutputItem.UseDefaultFormat) = ("P", false); // (a deck has no medium, whatever its options say)
        page.Refresh();
        Assert.False(page.Part<Control>("_mediaStrip").Visible);
        (Gf.OutputItem.Type, Gf.OutputItem.UseDefaultFormat, Gf.OutputItem.ItemID) = ("M", true, "");
        page.Refresh();
        Assert.False(page.Part<Control>("_mediaStrip").Visible);
    });

    [Theory]
    [InlineData("_stripPlay")]
    [InlineData("PausePlayMedia")]
    public void WithNoShowTheStripAndTheToolRowPlayTheOutputItemsMedium(string by) => WithPage(page =>
    {
        void Press() { if (by == "_stripPlay") page.Press(by); else { Call(page.Form, by); page.Refresh(); } }
        page.Choose(page.LiveFile, 7, new SongFormat { MediaVolume = 90 });
        SetOutputItem(page.OwnFile, 1);
        Gf.OutputItem.Format.MediaVolume = 40;
        page.Refresh();
        Press();
        Assert.Equal((page.OwnFile, PlayState.Running, 40), (page.Own.UnseenFile, page.Own.ClipState, page.Own.ClipVolume)); // (its own options)
        Assert.Equal(1, page.Part<int>("_mediaPlayerRow")); // (not the chosen row 7)
        Assert.StartsWith(Word("MediaStatePlaying"), page.Text("_stripStatus"));
        Press();
        Assert.Equal(PlayState.Paused, page.Own.ClipState);

        // The licence is asked as for a send.
        page.Own.Remote_StopItem();
        FrmMain.LicenceSession = Axicultus.Licensing.LicenceSession.Fixed(LicenceDeskTests.Gate(Axicultus.Licensing.LicenceGateKind.Locked));
        page.Refresh();
        Press();
        Assert.Equal((1, false), (_told.Count, page.Own.InUse));
    });

    // ---- the place set on the bar ----

    [Fact]
    public void ASentRowStartsAtThePlaceSetOnceAndASecondSendKeepsIt() => WithShow((page, show, send) =>
    {
        void SetPlace()
        {
            page.Choose(page.LiveFile, 1);
            Assert.True(Until(() => page.On("_mediaBar")));
            page.Drag("_mediaBar", 0.5);
        }
        SetPlace();
        send("M" + page.LiveFile, 1);
        Assert.Equal(PlayState.Running, show.MediaPlayer.ClipState);
        Assert.InRange(show.MediaPlayer.ClipPosition, 30, 31);
        send("M" + page.LiveFile, 1);
        Assert.InRange(show.MediaPlayer.ClipPosition, 30, 32);
        show.MediaPlayer.Remote_PausePlayItem();
        send("M" + page.LiveFile, 1);
        Assert.Equal(PlayState.Paused, show.MediaPlayer.ClipState);
        Assert.InRange(show.MediaPlayer.ClipPosition, 30, 32);

        // Another row with that file, while it is paused, is a play of its own.
        send("M" + page.LiveFile, 2);
        Assert.Equal((PlayState.Running, 0), (show.MediaPlayer.ClipState, show.MediaPlayer.ClipPosition));

        // Stopped, the place was used: from the start; a place set after the stop is a new one.
        show.Remote_SoundStop();
        page.Refresh();
        send("M" + page.LiveFile, 1);
        Assert.Equal((PlayState.Running, 0), (show.MediaPlayer.ClipState, show.MediaPlayer.ClipPosition));
        show.MediaPlayer.Remote_StopItem(); // (as a live video's stop: its window stays)
        page.Refresh();
        SetPlace();
        send("M" + page.LiveFile, 1);
        Assert.InRange(show.MediaPlayer.ClipPosition, 30, 31);

        // The place belongs to the row it was set on.
        show.MediaPlayer.Remote_StopItem();
        page.Refresh();
        SetPlace();
        send("M" + page.OwnFile, 5);
        Assert.Equal((page.OwnFile, 0), (show.MediaPlayer.ClipFile, show.MediaPlayer.ClipPosition));
    });

    [Fact]
    public void AnEndedRowSentAgainPlaysFromTheStart() => WithShow((page, show, send) =>
    {
        send("M" + page.LiveFile, 1);
        Assert.True(Until(() => !show.MediaPlayer.PlayingOrPaused));
        send("M" + page.LiveFile, 1);
        Assert.Equal(PlayState.Running, show.MediaPlayer.ClipState);
    }, seconds: 1);

    [Fact]
    public void AnItemThatRotatesWithItsClipCountsFromThePlaceItBegins() => WithPage(page =>
    {
        page.GoLive();
        page.Live.Seek(30);
        (Gf.LiveItem.RotateStyle, Gf.LiveItem.RotateGap, Gf.LiveItem.RotateTotal) = (2, 0, 60);
        Field(page.Show, "TimerRotate").SetValue(page.Show, new System.Windows.Forms.Timer());
        typeof(FrmLaunchShow).GetMethod("Start_ItemRotate", Hidden)!.Invoke(page.Show, [0, "", MediaBackgroundStyle.Video]);
        Get<System.Windows.Forms.Timer>(page.Show, "TimerRotate").Dispose();
        Assert.True(Gf.Show.MediaRotates);
        Assert.InRange((DateTime.Now - Gf.Show.MediaStartTime).TotalSeconds, 29.5, 32);
    });

    // "Send and move on" with no show: the row moves on before the show loads the item.
    [Fact]
    public void ThePlaceIsTakenBeforeTheRowMovesOn() => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1);
        Assert.True(Until(() => page.On("_mediaBar")));
        page.Drag("_mediaBar", 0.5);
        SetOutputItem(page.OwnFile, 1);
        string next = LicenceWiringTests.Method("FrmMain.Show", "Menu_PreviewGoLiveNext_Click(");
        int kept = next.IndexOf("_sendStart = TakeMediaStart(Gf.OutputItem);", StringComparison.Ordinal);
        Assert.InRange(kept, next.IndexOf("CopyPreviewToOutput();", StringComparison.Ordinal), next.IndexOf("MoveOnAfterSend();", StringComparison.Ordinal));
        Assert.True(next.LastIndexOf("_sendStart = 0;", StringComparison.Ordinal) > next.IndexOf("GoLive(InStatus: true);", StringComparison.Ordinal));

        double Take(SongSettings item) => (double)typeof(FrmMain).GetMethod("TakeMediaStart", Hidden)!.Invoke(page.Form, [item])!;
        double start = Take(Gf.OutputItem);
        Assert.InRange(start, 29.0, 31.0);
        Assert.Equal(0.0, Take(Gf.OutputItem)); // (used up, before the page is read again)
        Field(page.Form, "_sendStart").SetValue(page.Form, start);
        page.Choose(page.LiveFile, 2);
        Assert.Equal((start, 0.0), (Take(Gf.OutputItem), Take(Gf.OutputItem)));
    });
}
