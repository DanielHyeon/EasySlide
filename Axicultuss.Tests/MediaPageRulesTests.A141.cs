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

    private static string _songMedium = ""; // what the sent song's own format says of its medium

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
                Gf.OutputItem.Format.FormatString = "21=0>" + _songMedium; // (its own format: the list's is not loaded here)
                var drawing = Record.Exception(() => show.Remote_SongChanged(false)); // (its drawing at the end needs a window that is shown)
                Assert.True(Gf.LiveItem.ItemID == item[1..] && (Gf.LiveItem.Type != "M" || Gf.ShowLiveCam || !File.Exists(Gf.LiveItem.ItemID) || show.MediaPlayer != null), drawing?.ToString());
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

    // "To the output and next" and "send and next" bring the next row to the preview: the item keeps its place until it plays, by a
    // show that starts later or when the live camera goes off. Another item on the output drops it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnItemSentWithNextKeepsItsPlaceUntilItPlays(bool camera) => WithShow((page, show, send) =>
    {
        void SendWithNext()
        {
            Gf.Show.Running = Gf.ShowLiveCam = camera;
            SetPlace(page, page.LiveFile, 1);
            SetOutputItem(page.LiveFile, 1);
            if (camera) send("M" + page.LiveFile, 1);
            _ = Record.Exception(() => Call(page.Form, "MoveOnAfterSend")); // (the list is not there to move in)
            page.Choose(page.OwnFile, 2);
            (Gf.Show.Running, Gf.ShowLiveCam) = (true, false);
        }
        SendWithNext();
        send("M" + page.LiveFile, 1);
        Assert.Equal(PlayState.Running, show.MediaPlayer.ClipState);
        Assert.InRange(show.MediaPlayer.ClipPosition, 30, 31);
        show.Remote_SoundStop();
        send("M" + page.LiveFile, 1);
        Assert.Equal(0, show.MediaPlayer.ClipPosition); // (used up)
        show.Remote_SoundStop();

        SendWithNext();
        page.Choose(page.LiveFile, 1); // (back by hand: the bar shows the place that is kept)
        Assert.Equal(30.0, Math.Round(page.Part<double>("_mediaStart")));
        page.Choose(page.OwnFile, 2);
        send("M" + page.OwnFile, 5);
        Assert.Equal(0, show.MediaPlayer.ClipPosition);
        send("M" + page.LiveFile, 1);
        Assert.Equal(0, show.MediaPlayer.ClipPosition);
        show.Remote_SoundStop();

        // A row the operator leaves by hand before the send loses its place.
        SetPlace(page, page.LiveFile, 1);
        page.Choose(page.OwnFile, 2);
        send("M" + page.LiveFile, 1);
        Assert.Equal(0, show.MediaPlayer.ClipPosition);
    });

    private static void SetPlace(Page page, string file, int row)
    {
        page.Choose(file, row);
        Assert.True(Until(() => page.On("_mediaBar")));
        page.Drag("_mediaBar", 0.5);
        page.Refresh();
    }

    [Theory]
    [InlineData("plays")]
    [InlineData("is paused")]
    [InlineData("is a video")]
    public void ARowThatIsOpenInTheAppsOwnPlayerIsSentFromThePlaceTheBarShows(string own) => WithShow((page, show, send) =>
    {
        page.Choose(page.OwnFile, 1);
        if (own == "is a video")
        {
            Page.OffScreen(page.Own, shown: true);
            Field(page.Form, "_mediaPlayerRow").SetValue(page.Form, 1);
            Assert.NotEqual(0, page.Own.PlayStandaloneFile(page.OwnFile));
            page.Refresh();
        }
        else page.Press("_mediaPlay");
        if (own == "is paused") page.Press("_mediaPlay");
        page.Drag("_mediaBar", 0.5);
        page.Refresh();
        Assert.InRange(page.Own.ClipPosition, 29, 31);
        send("M" + page.OwnFile, 1);
        Assert.Equal((false, PlayState.Running), (page.Own.InUse, show.MediaPlayer.ClipState));
        Assert.InRange(show.MediaPlayer.ClipPosition, 29, 32);
        show.Remote_SoundStop();
        page.Refresh();
        send("M" + page.OwnFile, 1);
        Assert.Equal(0, show.MediaPlayer.ClipPosition); // (used up)

        // While the live clip is kept as it is, the place of the own player is not left for a later send.
        page.Choose(page.LiveFile, 9);
        Assert.NotEqual(0, page.Own.PlayStandaloneFile(page.OwnFile, unseen: true, start: 30));
        send("M" + page.OwnFile, 1);
        Assert.False(page.Own.InUse);
        show.Remote_SoundStop();
        send("M" + page.OwnFile, 1);
        Assert.Equal(0, show.MediaPlayer.ClipPosition);

        // Another row with that file is a play of its own.
        show.Remote_SoundStop();
        Assert.NotEqual(0, page.Own.PlayStandaloneFile(page.OwnFile, unseen: true, start: 30));
        send("M" + page.OwnFile, 2);
        Assert.Equal(0, show.MediaPlayer.ClipPosition);

        // Another file in the row of that number too (another list was opened).
        show.Remote_SoundStop();
        Assert.NotEqual(0, page.Own.PlayStandaloneFile(page.OwnFile, unseen: true, start: 30));
        send("M" + page.LiveFile, 1);
        Assert.Equal((page.LiveFile, 0), (show.MediaPlayer.ClipFile, show.MediaPlayer.ClipPosition));
    });

    [Theory]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void AnEndedClipsPlaceIsNotAnotherRows(int row, bool otherFile) => WithShow((page, show, send) =>
    {
        send("M" + page.LiveFile, 1);
        Assert.True(Until(() => !show.MediaPlayer.PlayingOrPaused));
        page.Choose(page.LiveFile, 1);
        page.Drag("_mediaBar", 0.5);
        page.Choose(page.OwnFile, 9);
        send("M" + (otherFile ? page.OwnFile : page.LiveFile), row);
        Assert.Equal((PlayState.Running, 0), (show.MediaPlayer.ClipState, show.MediaPlayer.ClipPosition));
    }, seconds: 4);

    // Sent with "next" it plays on from its place; stopped then, that place was used.
    [Fact]
    public void AnEndedClipsPlaceIsUsedOnce() => WithShow((page, show, send) =>
    {
        send("M" + page.LiveFile, 1);
        Assert.True(Until(() => !show.MediaPlayer.PlayingOrPaused));
        page.Choose(page.LiveFile, 1);
        page.Drag("_mediaBar", 0.5);
        send("M" + page.LiveFile, 1);
        _ = Record.Exception(() => Call(page.Form, "MoveOnAfterSend"));
        page.Choose(page.OwnFile, 2);
        show.Remote_SoundStop();
        send("M" + page.LiveFile, 1);
        Assert.Equal((PlayState.Running, 0), (show.MediaPlayer.ClipState, show.MediaPlayer.ClipPosition));
    }, seconds: 4);

    [Fact]
    public void AnotherItemSentToTheOutputDropsThePlaceThatWasKept() => WithPage(page =>
    {
        SetPlace(page, page.OwnFile, 1);
        SetOutputItem(page.OwnFile, 1);
        _ = Record.Exception(() => Call(page.Form, "MoveOnAfterSend"));
        page.Choose(page.LiveFile, 2);
        _ = Record.Exception(() => page.Form.CopyPreviewToOutput()); // (its lists are not there)
        page.Choose(page.OwnFile, 1);
        Assert.Equal(0.0, page.Part<double>("_mediaStart"));
    });

    // (before the page is read again)
    [Fact]
    public void ThePlaceIsUsedUpByTheFirstPlay() => WithPage(page =>
    {
        SetPlace(page, page.OwnFile, 1);
        SetOutputItem(page.OwnFile, 1);
        double Take() => (double)typeof(FrmMain).GetMethod("TakeMediaStart", Hidden)!.Invoke(page.Form, [Gf.OutputItem])!;
        Assert.Equal((30.0, 0.0), (Math.Round(Take()), Take()));
    });

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.02)]
    public void AnEndedRowThatWasMovedAndIsSentAgainPlaysFromThere(double share) => WithShow((page, show, send) =>
    {
        void EndAndMove()
        {
            Assert.True(Until(() => !show.MediaPlayer.PlayingOrPaused));
            page.Choose(page.LiveFile, 1);
            page.Drag("_mediaBar", share);
            Assert.Equal(PlayState.Paused, show.MediaPlayer.ClipState);
        }
        send("M" + page.LiveFile, 1);
        EndAndMove();
        send("M" + page.LiveFile, 1);
        int place = (int)(4 * share);
        Assert.Equal(PlayState.Running, show.MediaPlayer.ClipState);
        Assert.InRange(show.MediaPlayer.ClipPosition, place, place + 1);

        // Played on and paused by the operator, it stays paused.
        EndAndMove();
        page.Press("_mediaPlay");
        page.Press("_mediaPlay");
        send("M" + page.LiveFile, 1);
        Assert.Equal(PlayState.Paused, show.MediaPlayer.ClipState);
    }, seconds: 4);

    // ---- repairs after the review ----

    [Fact]
    public void AMissingRowAfterAPlayingOneShowsNoTimes() => WithShow((page, show, send) =>
    {
        send("M" + page.LiveFile, 1);
        Assert.Contains("[01:00]", show.Remote_GetMediaTimings());
        send("M" + page.OwnFile + ".gone.wav", 2);
        Assert.Equal("", show.Remote_GetMediaTimings());
    });

    // In the last days of the licence the order may be sent, nothing else: the strip plays the output's item, whatever the preview has.
    [Fact]
    public void TheStripAsksTheLicenceForTheOutputItem() => WithPage(page =>
    {
        FrmMain.LicenceSession = Axicultus.Licensing.LicenceSession.Fixed(LicenceDeskTests.Gate(Axicultus.Licensing.LicenceGateKind.Grace));
        string video = page.OwnFile + ".mp4";
        File.Copy(page.OwnFile, video);
        try
        {
            page.Choose(page.LiveFile, 0);
            Gf.PreviewItem.Source = ItemSource.ExternalFileMedia;
            SetOutputItem(video, 1);
            page.Refresh();
            Assert.Equal([UiText.Get("FrmMain", "ConfigureOutputMonitor")], Told(() => page.Press("_stripPlay"))); // (it came as far as the monitor)
            Assert.Empty(_told);
            (Gf.OutputItem.Source, Gf.OutputItem.CurItemNo) = (ItemSource.ExternalFileMedia, 0);
            page.Refresh();
            Assert.Empty(Told(() => page.Press("_stripPlay")));
            Assert.Single(_told);
        }
        finally { File.Delete(video); }
    });

    [Fact]
    public void AStripPlayThatDoesNotStartMarksNoRowAndKeepsThePlace() => WithPage(page =>
    {
        string video = page.OwnFile + ".mp4";
        File.Copy(page.OwnFile, video);
        try
        {
            SetPlace(page, video, 3);
            SetOutputItem(video, 3);
            Assert.NotEqual(0, page.Own.PlayStandaloneFile(page.OwnFile, unseen: true)); // (the operator's, of row 1)
            Field(page.Form, "_mediaPlayerRow").SetValue(page.Form, 1);
            page.Refresh();
            Assert.Equal([UiText.Get("FrmMain", "ConfigureOutputMonitor")], Told(() => page.Press("_stripPlay")));
            Assert.Equal((page.OwnFile, 1, 30.0), (page.Own.UnseenFile, page.Part<int>("_mediaPlayerRow"), Math.Round(page.Part<double>("_mediaStart"))));
        }
        finally { page.Own.Remote_StopItem(); File.Delete(video); }
    });

    [Fact]
    public void TheStripsPlayUsesTheOutputItemsPlaceAndLeavesTheChosenRowsOwn() => WithPage(page =>
    {
        SetPlace(page, page.LiveFile, 7);
        SetOutputItem(page.OwnFile, 1);
        page.Refresh();
        page.Press("_stripPlay");
        Assert.Equal((page.OwnFile, 0), (page.Own.UnseenFile, page.Own.ClipPosition));
        Assert.Equal((30.0, false), (Math.Round(page.Part<double>("_mediaStart")), page.Part<bool>("_mediaRowPlayed")));
        page.Own.Remote_StopItem();

        SetPlace(page, page.OwnFile, 1);
        page.Press("_stripPlay");
        Assert.InRange(page.Own.ClipPosition, 29, 31);
        page.Own.Remote_StopItem();
        page.Press("_stripPlay");
        Assert.Equal(0, page.Own.ClipPosition); // (used up)
        page.Own.Remote_StopItem();

        // Sent with "next": the place that is kept is used up too.
        SetPlace(page, page.OwnFile, 1);
        _ = Record.Exception(() => Call(page.Form, "MoveOnAfterSend"));
        page.Choose(page.LiveFile, 7);
        page.Press("_stripPlay");
        Assert.InRange(page.Own.ClipPosition, 29, 31);
        page.Own.Remote_StopItem();
        page.Press("_stripPlay");
        Assert.Equal(0, page.Own.ClipPosition);
    });

    [Fact]
    public void TheStripPlaysWithNoShowWhileTheLiveCameraIsOn() => WithPage(page =>
    {
        Gf.ShowLiveCam = true; // (in its own window, a084)
        SetOutputItem(page.OwnFile, 1);
        page.Refresh();
        page.Press("_stripPlay");
        Assert.Equal(page.OwnFile, page.Own.UnseenFile);
    });

    [Fact]
    public void TheStripFollowsTheOutputItemsMediaOptions() => WithPage(page =>
    {
        SetOutputItem("1", 1);
        (Gf.OutputItem.Type, Gf.OutputItem.UseDefaultFormat, Gf.OutputItem.Format.MediaLocation) = ("T", false, page.OwnFile);
        page.Refresh();
        Assert.Equal(page.OwnFile, page.Text("_stripSource"));
        Gf.OutputItem.Format.MediaLocation = page.LiveFile;
        page.Refresh();
        Assert.Equal(page.LiveFile, page.Text("_stripSource"));
        Gf.OutputItem.Format.MediaOption = 0;
        page.Refresh();
        Assert.False(page.Part<Control>("_mediaStrip").Visible);
    });

    [Fact]
    public void ARotatingItemPlayedAgainByTheStripCountsFromItsPlace() => WithShow((page, show, send) =>
    {
        send("M" + page.LiveFile, 1);
        (Gf.LiveItem.RotateStyle, Gf.LiveItem.RotateGap, Gf.LiveItem.RotateTotal, Gf.Show.MediaRotates) = (2, 0, 60, true);
        show.Remote_SoundStop();
        page.Refresh();
        SetPlace(page, page.LiveFile, 1);
        page.Press("_stripPlay");
        Assert.InRange(show.MediaPlayer.ClipPosition, 29, 31);
        Assert.True(Gf.Show.MediaRotates && Gf.Show.MediaDoRotate);
        Assert.InRange((DateTime.Now - Gf.Show.MediaStartTime).TotalSeconds, 28.5, 32);
    });

    // The sent item's own medium ends the operator's sound, unless its file is missing or the live camera has the output.
    [Theory]
    [InlineData("there", false)]
    [InlineData("missing", true)]
    [InlineData("none", true)]
    [InlineData("under the camera", true)]
    public void ASongsOwnMediumEndsTheOperatorsSoundOnlyWhenItPlays(string medium, bool playsOn) => WithShow((page, show, send) =>
    {
        string text = page.OwnFile + ".txt";
        File.WriteAllText(text, "a song");
        try
        {
            DoubleClick(page, page.OwnFile);
            if (medium != "none") _songMedium = $"50=2>51={page.LiveFile}{(medium == "missing" ? ".gone.wav" : "")}>";
            Gf.ShowLiveCam = medium == "under the camera";
            send("T" + text, 2);
            if (medium == "there") Assert.Equal((page.LiveFile, PlayState.Running), (show.MediaPlayer.ClipFile, show.MediaPlayer.ClipState));
            Assert.Equal(playsOn, page.Own is { InUse: true, ClipState: PlayState.Running });
        }
        finally
        {
            _songMedium = "";
            File.Delete(text);
        }
    });

    // "Play" from the menu opens files; a camera is told by its name, never by the number it is stored under.
    [Fact]
    public void PlayFromTheMenuNamesACameraAsItsDevice() => WithPage(page =>
    {
        CaptureDevices.Lister = () => [new("USB Capture HDMI", "usb-5")];
        CaptureDevices.DevicesChanged();
        Gf.MediaOutput.CaptureSlotPaths[4] = "usb-5";
        var list = page.Part<ListView>("WorshipListItems");
        list.Items.Add(new ListViewItem(["camera", "M<<Capture>>5", ""]));
        _ = list.Handle;
        list.Items[0].Selected = true;
        string told = Assert.Single(Told(() => Call(page.Form, "WorshipListPlay")));
        Assert.Contains("USB Capture HDMI", told);
        Assert.DoesNotContain("<<", told);
        Assert.False(page.Own.InUse);
    });

    [Fact]
    public void AVideoThatBreaksOffIsToldWhenItsWindowCloses() => WithPage(page =>
    {
        Field(page.Form, "_mediaPlayerWindow").SetValue(page.Form, null);
        Call(page.Form, "EnsureMediaPlayerWindow");
        using var own = page.Part<FrmLaunchMediaPlayer>("_mediaPlayerWindow");
        List<string> End(bool breaks) => Told(() =>
        {
            Page.OffScreen(own, shown: true);
            Assert.NotEqual(0, own.PlayStandaloneFile(page.OwnFile));
            var graph = (IMediaEventSink)Get<object>(Get<object>(own, "DShowPlayer"), "graphBuilder");
            graph.Notify(breaks ? EventCode.ErrorAbort : EventCode.Complete, breaks ? unchecked((int)0x80004005) : 0, IntPtr.Zero);
            Assert.True(Until(() => !own.Visible));
        });
        Assert.Contains(page.OwnFile, Assert.Single(End(breaks: true)));
        Assert.Empty(End(breaks: false)); // (played to its end)
        page.Other.Focus();
    });
}
