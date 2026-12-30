#nullable enable
using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Axicultus.Licensing;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using DirectShowLib;
using Xunit;
using static Axicultus.Tests.LicenceRefusalTests;

namespace Axicultus.Tests;

// a140: the rules of the media page and strip, on their real controls (in a window off the screens) and the real players.
[Collection("Global presentation hooks")]
public sealed partial class MediaPageRulesTests : IDisposable
{
    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    private static extern nint GetFocus();

    private readonly LicenceSession _session = FrmMain.LicenceSession;
    private readonly string _output = Gf.Monitors.OutputName;
    private readonly Axicultus.Global.MediaExtension[] _extensions = [.. Gf.MediaFileExtensions];
    private readonly List<string> _told = [];
    private readonly (string, string, int, ItemSource, SongFormat) _row = (Gf.PreviewItem.Type, Gf.PreviewItem.ItemID, Gf.PreviewItem.CurItemNo, Gf.PreviewItem.Source, Gf.PreviewItem.Format);
    private readonly (string, string, string, int, SongFormat) _live = (Gf.LiveItem.Type, Gf.LiveItem.ItemID, Gf.LiveItem.Title, Gf.LiveItem.CurItemNo, Gf.LiveItem.Format);
    private readonly (string, string, string, int, ItemSource, SongFormat) _outputItem = (Gf.OutputItem.Type, Gf.OutputItem.ItemID, Gf.OutputItem.Title, Gf.OutputItem.CurItemNo, Gf.OutputItem.Source, Gf.OutputItem.Format);
    private readonly string[] _slots = (string[])Gf.MediaOutput.CaptureSlotPaths.Clone();
    private readonly (int, int, int) _rotation = (Gf.LiveItem.RotateStyle, Gf.LiveItem.RotateGap, Gf.LiveItem.RotateTotal);
    private readonly (bool, string, bool, bool, bool) _show = (Gf.Show.Running, Gf.Show.MediaLocation, Gf.Show.MediaDoRotate, Gf.Show.MediaRotates, Gf.ShowLiveCam);

    private readonly Xunit.Abstractions.ITestOutputHelper _log;

    public MediaPageRulesTests(Xunit.Abstractions.ITestOutputHelper log)
    {
        _log = log;
        FrmMain.Licence.Refused += _told.Add;
        Gf.MediaFileExtensions.Clear();
        Gf.MediaFileExtensions.Add(new() { Extension = ".wav", TypeName = nameof(MediaBackgroundStyle.Audio) });
        Gf.OutputItem.ItemID = "";
        Gf.Monitors.OutputName = MonitorLayout.None; // (a test that fails must not play on this PC's output)
    }

    public void Dispose()
    {
        FrmMain.Licence.Refused -= _told.Add;
        FrmMain.LicenceSession = _session;
        Gf.MediaFileExtensions.Clear();
        Gf.MediaFileExtensions.AddRange(_extensions);
        Gf.Monitors.OutputName = _output;
        (Gf.PreviewItem.Type, Gf.PreviewItem.ItemID, Gf.PreviewItem.CurItemNo, Gf.PreviewItem.Source, Gf.PreviewItem.Format) = _row;
        (Gf.LiveItem.Type, Gf.LiveItem.ItemID, Gf.LiveItem.Title, Gf.LiveItem.CurItemNo, Gf.LiveItem.Format) = _live;
        (Gf.OutputItem.Type, Gf.OutputItem.ItemID, Gf.OutputItem.Title, Gf.OutputItem.CurItemNo, Gf.OutputItem.Source, Gf.OutputItem.Format) = _outputItem;
        (Gf.Show.Running, Gf.Show.MediaLocation, Gf.Show.MediaDoRotate, Gf.Show.MediaRotates, Gf.ShowLiveCam) = _show;
        (Gf.LiveItem.RotateStyle, Gf.LiveItem.RotateGap, Gf.LiveItem.RotateTotal) = _rotation;
        _slots.CopyTo(Gf.MediaOutput.CaptureSlotPaths, 0);
        CaptureDevices.Lister = CaptureDevices.List;
        CaptureDevices.DevicesChanged();
    }

    // The page and the strip of a main form that is only made, not loaded, with the two players.
    private sealed class Page : IDisposable
    {
        internal readonly FrmMain Form = Bare<FrmMain>();
        internal readonly FrmLaunchShow Show = (FrmLaunchShow)RuntimeHelpers.GetUninitializedObject(typeof(FrmLaunchShow));
        internal readonly FrmLaunchMediaPlayer Own, Live = new();
        internal readonly string OwnFile, LiveFile;
        internal readonly Form Host = new() { StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(-20000, -20000, 420, 700), ShowInTaskbar = false, FormBorderStyle = FormBorderStyle.None };
        internal readonly TextBox Other = new() { Dock = DockStyle.Bottom };

        internal Page(FrmLaunchMediaPlayer own, string file)
        {
            MediaPageTests.KeepContext();
            (Own, OwnFile, LiveFile) = (own, file, file + ".live.wav");
            File.Copy(file, LiveFile);
            GC.SuppressFinalize(Show);
            Field(Form, "_mediaPlayerWindow").SetValue(Form, own);
            Field(Form, "LiveShow").SetValue(Form, Show);
            Field(Form, "_mediaOptions").SetValue(Form, new SongFormat());
            foreach (string text in new[] { "_mediaShown", "_stripItem" }) Field(Form, text).SetValue(Form, "");
            Field(Form, "_isMediaPlayerHookActive").SetValue(Form, true); // (no keyboard hook of a test)
            for (int i = 0; i < 4; i++) Part<StatusStrip>("statusStripMain").Items.Add("");
            Part<RadioButton>("IndradioButtonText").Checked = true;
            Call(Form, "BuildMediaPage");
            Call(Form, "BuildMediaStrip");
            var (preview, output) = (Part<Control>("panelPreviewTop"), Part<Control>("panelOutputTop"));
            (preview.Dock, output.Dock, output.Height) = (DockStyle.Fill, DockStyle.Bottom, 100);
            Host.Controls.AddRange([preview, output, Other]);
            Host.Show();
            Other.Focus();
            Gf.PreviewItem.Format = new SongFormat();
        }

        internal T Part<T>(string field) => Get<T>(Form, field);
        internal string Text(string field) => Part<Control>(field).Text;
        internal bool On(string field) => Part<Control>(field).Enabled;
        internal MediaSlider Slider(string field) => Part<MediaSlider>(field);
        internal void Refresh() => Call(Form, "RefreshMediaViews");
        internal void Key(MediaKeyAction action) => Call(Form, "RunMediaKey", action);

        internal void Press(string field)
        {
            Assert.True(On(field), field + " is off");
            Part<Control>(field).AccessibilityObject.DoDefaultAction();
        }

        internal void Drag(string field, double share)
        {
            var slider = Slider(field);
            int half = slider.LogicalToDeviceUnits(12) / 2, at = half + (int)Math.Round(share * (slider.Width - 2 * half));
            foreach (var (message, buttons) in new[] { (0x201, 1), (0x200, 1), (0x202, 0) }) SendMessage(slider.Handle, message, buttons, at | 10 << 16);
        }

        internal void Choose(string file, int number, SongFormat? format = null)
        {
            (Gf.PreviewItem.Type, Gf.PreviewItem.ItemID, Gf.PreviewItem.CurItemNo, Gf.PreviewItem.Source, Gf.PreviewItem.Format) = ("M", file, number, ItemSource.WorshipList, format ?? new SongFormat());
            Refresh();
        }

        // The show runs with this file as its item; the player's window is out of sight, shown for a "video".
        internal void GoLive(bool video = true)
        {
            (Gf.LiveItem.Type, Gf.LiveItem.ItemID, Gf.LiveItem.Title, Gf.LiveItem.CurItemNo) = ("M", LiveFile, "live", 2);
            Gf.LiveItem.Format = new SongFormat { MediaOption = 2, MediaLocation = LiveFile };
            (Gf.Show.Running, Gf.Show.MediaLocation, Gf.ShowLiveCam) = (true, LiveFile, false);
            Field(Show, "liveMediaWindow").SetValue(Show, Live);
            OffScreen(Live, video);
            Assert.NotEqual(0, Live.Remote_PlayItem());
            Refresh();
        }

        internal static void OffScreen(FrmLaunchMediaPlayer player, bool shown)
        {
            player.ApplyOutputMonitor(new MonitorPlacement("", new(-32000, -32000, 10, 10), Enabled: true));
            player.PreparePlayer();
            if (shown) player.Show();
        }

        public void Dispose()
        {
            Until(() => Get<object>(Form, "_lengths") is not { } lengths || Get<HashSet<string>>(lengths, "_reading").Count == 0); // (a read holds its file)
            Assert.Equal(Other.Handle, GetFocus()); // (no part took the keyboard)
            Gf.Show.Running = false;
            Live.Remote_StopItem();
            Live.Dispose();
            Host.Dispose();
            File.Delete(LiveFile);
        }
    }

    private static void WithPage(Action<Page> exercise, int seconds = 60) => MediaClipTests.WithPlayer((player, file) =>
    {
        if (player.PlayStandaloneFile(file, unseen: true) == 0) return; // (no sound device here)
        player.Remote_StopItem();
        using var page = new Page(player, file);
        exercise(page);
    }, seconds);

    private static bool Until(Func<bool> done)
    {
        for (var end = DateTime.Now.AddSeconds(8); DateTime.Now < end && !done(); Thread.Sleep(5)) Application.DoEvents();
        return done();
    }

    private static string Word(string key) => UiText.Get("FrmMain", key);

    // ---- the page ----

    [Fact]
    public void ACommandActsOnlyOnTheClipThePageNames() => WithPage(page =>
    {
        page.Choose(page.LiveFile, 1);
        Gf.PreviewItem.ItemID = page.OwnFile; // (another row since the last tick)
        page.Press("_mediaPlay");
        Assert.False(page.Own.InUse);
        Assert.Equal(page.OwnFile, page.Text("_mediaFile")); // (read again)
        page.Press("_mediaPlay");
        Assert.Equal(page.OwnFile, page.Own.UnseenFile);
    });

    [Theory]
    [InlineData(LicenceGateKind.Locked, ItemSource.WorshipList, 1)]
    [InlineData(LicenceGateKind.Grace, ItemSource.ExternalFileMedia, 0)] // (in the last days the order may be sent, nothing else)
    public void AVideoAsksTheLicenceForWhereItComesFrom(LicenceGateKind kind, ItemSource source, int number) => WithPage(page =>
    {
        FrmMain.LicenceSession = LicenceSession.Fixed(LicenceDeskTests.Gate(kind));
        string video = page.OwnFile + ".mp4";
        File.Copy(page.OwnFile, video);
        try
        {
            page.Choose(video, number);
            Gf.PreviewItem.Source = source;
            page.Press("_mediaPlay");
            page.Press("_mediaRestart");
            Assert.Equal((2, false), (_told.Count, page.Own.InUse));
            page.Choose(page.OwnFile, number);
            page.Press("_mediaPlay"); // (a sound asks nothing, as the double click)
            Assert.Equal((2, true), (_told.Count, page.Own.InUse));
        }
        finally { page.Own.Remote_StopItem(); File.Delete(video); }
    });

    [Fact]
    public void TheSoundsSwitchesAreOffAndEmptyWhileTheRowWaits() => WithPage(page =>
    {
        page.GoLive();
        page.Choose(page.LiveFile, 2);
        page.Press("_mediaMute");
        page.Live.SetClipVolume(40);
        page.Live.SetClipBalance(-30);
        page.Show.StopLiveVideo();
        page.Choose(page.OwnFile, 1, new SongFormat { MediaVolume = 70, MediaBalance = 50, MediaMute = 1, MediaRepeat = 1 });
        foreach (string part in new[] { "_mediaMute", "_mediaVolume", "_mediaBalance", "_mediaRepeat" }) Assert.False(page.On(part), part);
        Assert.Equal((0.0, 0.0, "", ""), (page.Slider("_mediaVolume").Value, page.Slider("_mediaBalance").Value, page.Text("_mediaVolumeText"), page.Text("_mediaBalanceText")));
        Assert.False(page.Part<CheckBox>("_mediaMute").Checked);
        page.Drag("_mediaVolume", 0.9);
        page.Drag("_mediaBalance", 0.9);
        Assert.Equal((40, -30, true), (page.Live.ClipVolume, page.Live.ClipBalance, page.Live.ClipMuted));
        Gf.Show.Running = false;
        page.Refresh();
        Assert.Equal((true, 70.0, 50.0, "50"), (page.On("_mediaBalance"), page.Slider("_mediaVolume").Value, page.Slider("_mediaBalance").Value, page.Text("_mediaBalanceText")));
    });

    [Fact]
    public void TheBarIsOffWithoutALength() => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1); // (its length is still being read)
        foreach (string part in new[] { "_mediaBar", "_mediaRewind", "_mediaForward" }) Assert.False(page.On(part), part);
        Assert.True(Until(() => page.On("_mediaBar")));
        Assert.True(page.On("_mediaRewind") && page.On("_mediaForward"));
        Assert.Equal("00:00 / 01:00", page.Text("_mediaTime"));
        page.Drag("_mediaBar", 0.5);
        page.Choose("<<Capture>>3", 2);
        foreach (string part in new[] { "_mediaBar", "_mediaRewind", "_mediaForward" }) Assert.False(page.On(part), part);
        Assert.Equal(0, page.Slider("_mediaBar").Value);
        Assert.InRange(ThumbLeft(page.Slider("_mediaBar")), 0, 3); // (its thumb is at the left end, round)
        var balance = page.Slider("_mediaBalance");
        balance.Enabled = false; // (off too, its thumb is in the middle)
        Assert.InRange(ThumbLeft(balance), balance.Width / 2 - balance.LogicalToDeviceUnits(8), balance.Width / 2 - balance.LogicalToDeviceUnits(3)); // (left of the middle's mark)
        page.Choose(page.OwnFile + ".gone", 3);
        Assert.True(Until(() => page.Text("_mediaStatus").Contains("wav.gone"))); // (told when it is chosen)
        Assert.False(page.On("_mediaBar"));
    });

    // Where the thumb is drawn: the first column with its colour a little over the line.
    private static int ThumbLeft(MediaSlider slider)
    {
        using var picture = new Bitmap(slider.Width, slider.Height);
        slider.DrawToBitmap(picture, new Rectangle(Point.Empty, slider.Size));
        int row = slider.Height / 2 - slider.LogicalToDeviceUnits(4), back = picture.GetPixel(slider.Width / 4, row).ToArgb();
        return Enumerable.Range(0, slider.Width).First(x => picture.GetPixel(x, row).ToArgb() != back);
    }

    [Fact]
    public void ForwardAndRewindGoTheirWay() => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1);
        Assert.True(Until(() => page.On("_mediaBar")));
        page.Drag("_mediaBar", 0.5);
        page.Press("_mediaForward");
        Assert.Equal(35, page.Slider("_mediaBar").Value, 0.5);
        page.Press("_mediaPlay"); // (it starts there)
        page.Press("_mediaPlay");
        int at = page.Own.ClipPosition;
        Assert.InRange(at, 34, 37);
        page.Press("_mediaForward");
        Assert.Equal(at + 5, page.Own.ClipPosition);
        page.Press("_mediaRewind");
        page.Press("_mediaRewind");
        Assert.Equal((at - 5, PlayState.Paused), (page.Own.ClipPosition, page.Own.ClipState));
    });

    // The options are the row's; what the page changed on them goes to the row's next play and to no other row's.
    [Fact]
    public void ANewRowBringsItsOwnOptionsAlsoOneOfTheSameFile() => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1, new SongFormat { MediaVolume = 30, MediaBalance = -20 });
        Assert.Equal((30.0, -20.0, "-20"), (page.Slider("_mediaVolume").Value, page.Slider("_mediaBalance").Value, page.Text("_mediaBalanceText")));
        page.Drag("_mediaBalance", 0.76);
        page.Press("_mediaRepeat");
        page.Choose(page.LiveFile, 2, new SongFormat { MediaVolume = 80 });
        Assert.Equal((80.0, 0.0, false), (page.Slider("_mediaVolume").Value, page.Slider("_mediaBalance").Value, page.Part<CheckBox>("_mediaRepeat").Checked));

        // Row 2 is live and stopped, with other settings than row 5's of the same file.
        page.GoLive();
        page.Live.SetClipVolume(10);
        page.Live.SetClipBalance(-100);
        page.Show.StopLiveVideo();
        page.Choose(page.LiveFile, 5, new SongFormat { MediaVolume = 90, MediaBalance = 40 });
        var options = page.Part<SongFormat>("_mediaOptions");
        Assert.Equal((90, 40), (options.MediaVolume, options.MediaBalance));
        page.Choose(page.LiveFile, 2, new SongFormat { MediaVolume = 80 });
        options = page.Part<SongFormat>("_mediaOptions");
        Assert.Equal((10, -100), (options.MediaVolume, options.MediaBalance)); // (its own row's)
    });

    [Fact]
    public void TheBalanceOfAPlayingClipChangesAtOnceAndBeforeThePlayItIsKeptForIt() => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1, new SongFormat { MediaBalance = 20 });
        page.Drag("_mediaBalance", 0);
        Assert.Equal("-100", page.Text("_mediaBalanceText"));
        page.Press("_mediaPlay");
        Assert.Equal((-100, -10000), (page.Own.ClipBalance, Graph(page.Own)));
        page.Drag("_mediaBalance", 1);
        Assert.Equal(("100", 10000), (page.Text("_mediaBalanceText"), Graph(page.Own)));
        page.Drag("_mediaBalance", 0.51); // (near the middle is the middle)
        Assert.Equal(("0", 0), (page.Text("_mediaBalanceText"), Graph(page.Own)));
        page.Drag("_mediaVolume", 0.2);
        Assert.InRange(page.Own.ClipVolume, 15, 25);
        page.Own.Remote_StopItem();
        page.Choose(page.LiveFile, 2);
        page.Choose(page.OwnFile, 1, new SongFormat { MediaBalance = 20 });
        Assert.Equal("20", page.Text("_mediaBalanceText")); // (stored nowhere)
    });

    // The place set for the next play belongs to the row it was set on: neither that row chosen again nor the strip's button,
    // with another row on the page, starts there.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnotherRowDropsTheStartPlace(bool stoppedLiveClip) => WithPage(page =>
    {
        var (file, number) = stoppedLiveClip ? (page.LiveFile, 2) : (page.OwnFile, 1);
        if (stoppedLiveClip)
        {
            page.GoLive();
            page.Show.StopLiveVideo();
        }
        void SetPlace()
        {
            page.Choose(file, number);
            Assert.True(Until(() => page.On("_mediaBar")));
            page.Drag("_mediaBar", 0.5);
            Assert.StartsWith("00:30", page.Text("_mediaTime"));
        }
        SetPlace();
        page.Choose(page.OwnFile, 7);
        page.Choose(file, number);
        Assert.True(Until(() => page.On("_mediaBar")));
        Assert.Equal((0.0, "00:00 / 01:00"), (page.Slider("_mediaBar").Value, page.Text("_mediaTime")));

        // A row chosen while Set or Info has the preview pane: the page does not show it.
        SetPlace();
        page.Part<RadioButton>("IndradioButtonText").Checked = false;
        page.Choose(page.OwnFile, 7);
        page.Part<RadioButton>("IndradioButtonText").Checked = true;
        Assert.Equal((0.0, 0.0), (page.Live.NextStart, page.Part<double>("_mediaStart")));

        SetPlace();
        Gf.PreviewItem.Type = "D"; // (a song's row, which has no page)
        page.Refresh();
        if (stoppedLiveClip)
        {
            page.Press("_stripPlay");
            Assert.Equal((PlayState.Running, 0), (page.Live.ClipState, page.Live.ClipPosition));
            return;
        }
        page.Choose(file, number);
        page.Press("_mediaPlay");
        Assert.Equal((PlayState.Running, 0), (page.Own.ClipState, page.Own.ClipPosition));
    });

    // Its length was known: the file may be another one by the time its row is chosen again.
    [Fact]
    public void ARowChosenAgainHasItsFilesLengthReadAgain() => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1);
        Assert.True(Until(() => page.On("_mediaBar")));
        page.Choose("<<Capture>>3", 2); // (nothing is read for it)
        UnseenAudioTests.WriteSilence(page.OwnFile, halfSeconds: 80);
        page.Choose(page.OwnFile, 1);
        Assert.True(Until(() => page.On("_mediaBar")));
        Assert.Equal("00:00 / 00:40", page.Text("_mediaTime"));
    });

    [Fact]
    public void AFileThatIsNotThereHasNothingToPressAndIsNoLongerMissingOnceItPlayed() => WithPage(page =>
    {
        string away = page.OwnFile + ".away";
        string[] parts = ["_mediaBar", "_mediaRewind", "_mediaPlay", "_mediaRestart", "_mediaStop", "_mediaForward", "_mediaMute", "_mediaVolume", "_mediaBalance", "_mediaRepeat"];
        File.Move(page.OwnFile, away);
        page.Choose(page.OwnFile, 1, new SongFormat { MediaVolume = 70, MediaBalance = 40, MediaMute = 1, MediaRepeat = 1 });
        Assert.True(Until(() => page.Text("_mediaStatus").Contains(Path.GetFileName(page.OwnFile))));
        Assert.Empty(parts.Where(page.On));
        Assert.Equal(page.Part<Control>("_mediaStop").BackColor, page.Part<Control>("_mediaPlay").BackColor); // (not filled as a button to press)
        Assert.Equal((0.0, 0.0, "", ""), (page.Slider("_mediaVolume").Value, page.Slider("_mediaBalance").Value, page.Text("_mediaVolumeText"), page.Text("_mediaBalanceText")));

        // It came back and was played by its row's double click.
        File.Move(away, page.OwnFile);
        page.Own.PlayStandaloneFile(page.OwnFile, unseen: true);
        Field(page.Form, "_mediaPlayerRow").SetValue(page.Form, 1);
        page.Refresh();
        Assert.Equal((true, true), (page.On("_mediaPlay"), page.On("_mediaBalance")));
        page.Press("_mediaStop");
        Assert.Equal(Word("MediaStateStopped"), page.Text("_mediaStatus"));
        Assert.True(page.On("_mediaPlay"));

        // A file that is there and cannot be opened is the same: a play would only fail, over the output for a video.
        File.WriteAllText(page.LiveFile, "no sound");
        page.Choose(page.LiveFile, 2);
        Assert.True(Until(() => page.Text("_mediaStatus").StartsWith(UiText.Format("FrmMain", "MediaStateFailed", ""))), page.Text("_mediaStatus"));
        Assert.Contains(Path.GetFileName(page.LiveFile), page.Text("_mediaStatus"));
        Assert.Empty(parts.Where(page.On));
        Assert.Equal(("", ""), (page.Text("_mediaVolumeText"), page.Text("_mediaBalanceText")));

        // Repaired: its row chosen again reads it anew.
        File.Copy(page.OwnFile, page.LiveFile, overwrite: true);
        page.Choose(page.OwnFile, 1);
        page.Choose(page.LiveFile, 2);
        Assert.True(Until(() => page.On("_mediaBar")));
        Assert.Equal((true, true, Word("MediaStateReady")), (page.On("_mediaPlay"), page.On("_mediaVolume"), page.Text("_mediaStatus")));
    });

    // The hand still holds a thumb when another clip comes under it: letting go changes nothing there.
    [Fact]
    public void ADragDoesNotGoToAnotherClip() => WithPage(page =>
    {
        foreach (string field in new[] { "_mediaVolume", "_mediaBalance", "_mediaBar" })
        {
            page.Choose(page.OwnFile, 1);
            Assert.True(Until(() => page.On("_mediaBar")));
            var slider = page.Slider(field);
            int at = slider.Width * 9 / 10 | 10 << 16;
            SendMessage(slider.Handle, 0x201, 1, at);
            SendMessage(slider.Handle, 0x200, 1, at);
            page.Choose(page.LiveFile, 2, new SongFormat { MediaVolume = 50 });
            Assert.True(Until(() => page.On("_mediaBar")));
            SendMessage(slider.Handle, 0x202, 0, at);
            Assert.Equal((50.0, 0.0, 0.0), (page.Slider("_mediaVolume").Value, page.Slider("_mediaBalance").Value, page.Slider("_mediaBar").Value));
        }
    });

    // The video's window takes the keyboard when it opens; the page gives it back to the main window.
    [Fact]
    public void AVideoPlayedFromThePageLeavesTheKeyboardWithTheMainWindow() =>
        Assert.Matches(@"PlayMediaOnOutputMonitor\([^\n]*\);\s*Activate\(\);", LicenceWiringTests.Method("FrmMain.MediaPage", "PlayFrom(PageClip"));

    // A row without a balance of its own read "-1" (a missing number), which the page showed and the player played.
    [Theory]
    [InlineData("", 30)]
    [InlineData("52=30>", 30)]
    [InlineData("52=30>53=>", 30)]
    [InlineData("53=-1>", -1)]
    [InlineData("53=-5>", -5)]
    public void ARowWithoutABalanceHasTheLists(string options, int balance)
    {
        var item = new SongSettings { Type = "M", ItemID = "a.mp3" };
        int list = Gf.ListFormat.MediaBalance;
        try
        {
            Gf.ListFormat.MediaBalance = 30;
            Gf.LoadIndividualFormatData(item, options);
            Assert.Equal(balance, item.Format.MediaBalance);
        }
        finally { Gf.ListFormat.MediaBalance = list; }
    }

    // -1 is an old "no balance" in a saved list: heard and shown as the middle, and kept as it is stored.
    [Fact]
    public void ASavedBalanceOfMinusOneIsTheMiddle() => WithPage(page =>
    {
        var row = new SongSettings { Type = "M", ItemID = page.OwnFile };
        int list = Gf.ListFormat.MediaBalance;
        try
        {
            Gf.ListFormat.MediaBalance = 30;
            Gf.LoadIndividualFormatData(row, "53=-1>");
            page.Choose(page.OwnFile, 1, row.Format);
            Assert.Equal((0.0, "0"), (page.Slider("_mediaBalance").Value, page.Text("_mediaBalanceText")));
            page.Press("_mediaPlay");
            Assert.Equal((0, "0"), (Graph(page.Own), page.Text("_mediaBalanceText")));
            Assert.Equal(-1, row.Format.MediaBalance);
            page.Press("_mediaStop");

            Gf.ListFormat.MediaBalance = -1; // (the list's own)
            Gf.LoadIndividualFormatData(row, "52=30>");
            page.Choose(page.OwnFile, 3, row.Format);
            Assert.Equal((0.0, "0", -1), (page.Slider("_mediaBalance").Value, page.Text("_mediaBalanceText"), Gf.ListFormat.MediaBalance));
        }
        finally { Gf.ListFormat.MediaBalance = list; }
    });

    // As in Axicultus: a control is called by what it is, without the keys its tip tells.
    [Fact]
    public void EveryControlHasItsPlainName() => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1);
        string[] names = [.. new[] { "_mediaRewind", "_mediaPlay", "_mediaRestart", "_mediaStop", "_mediaForward", "_mediaMute", "_mediaRepeat", "_mediaBar", "_mediaVolume", "_mediaBalance" }
            .Select(field => page.Part<Control>(field).AccessibilityObject.Name ?? "")];
        Assert.Equal(["되감기", "재생/일시정지", "처음부터 다시 재생", "정지", "빨리감기", "음소거 토글", "반복 토글", "재생 위치", "음량", "균형"], names);
        string Tip(string field) => page.Part<ToolTip>("toolTip1").GetToolTip(page.Part<Control>(field));
        foreach (string field in new[] { "_volumeIcon", "_mediaVolume", "_mediaVolumeText" }) Assert.Equal("음량", Tip(field));
        foreach (string field in new[] { "_balanceLeft", "_mediaBalance", "_balanceRight", "_mediaBalanceText" }) Assert.Equal("좌우 균형", Tip(field));
        Assert.Equal("", Tip("_mediaBar"));
        Assert.Contains("Ctrl+M", Tip("_mediaPlay"));
        Assert.Equal(page.Text("_mediaVolumeText"), page.Part<Control>("_mediaVolumeText").AccessibilityObject.Name);
    });

    [Fact]
    public void TheStopButtonIsOnWhileAClipPlaysOrIsPaused() => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1);
        Assert.False(page.On("_mediaStop"));
        page.Press("_mediaPlay");
        Assert.True(page.On("_mediaStop"));
        page.Press("_mediaPlay");
        Assert.True(page.On("_mediaStop"));
        page.Press("_mediaStop");
        Assert.False(page.On("_mediaStop"));
    });

    [Fact]
    public void ALoadedClipPlaysFromThePlaceAskedFor() => WithPage(page =>
    {
        Assert.NotEqual(0, page.Own.PlayStandaloneFile(page.OwnFile, unseen: true));
        page.Own.PlayFrom(20);
        Assert.Equal(20, page.Own.ClipPosition);
    });

    // The file went away between the setting of the place and the play: the player's next item starts at its own start.
    [Fact]
    public void APlaceThatFailedToStartIsNotTheNextItemsStart() => WithPage(page =>
    {
        page.GoLive();
        page.Live.Remote_StopItem();
        File.Move(page.LiveFile, page.LiveFile + ".away");
        page.Live.PlayFrom(40);
        Assert.False(page.Live.PlayingOrPaused);
        File.Move(page.LiveFile + ".away", page.LiveFile);
        Assert.NotEqual(0, page.Live.Remote_PlayItem());
        Assert.Equal(0, page.Live.ClipPosition);
    });

    private static int Graph(FrmLaunchMediaPlayer player)
    {
        ((IBasicAudio)Get<object>(Get<object>(player, "DShowPlayer"), "basicAudio")).get_Balance(out int balance);
        return balance;
    }

    [Fact]
    public void TheMuteIsTheLiveClipsWhenThePageIsIts() => WithPage(page =>
    {
        page.GoLive();
        page.Choose(page.LiveFile, 2);
        page.Press("_mediaMute");
        Assert.True(page.Live.ClipMuted);
        page.Drag("_mediaBalance", 1);
        Assert.Equal((100, 10000), (page.Live.ClipBalance, Graph(page.Live)));
        page.Press("_mediaMute");
        Assert.Equal((false, 0), (page.Live.ClipMuted, page.Own.ClipBalance));
    });

    [Fact]
    public void ThePageIsThePreviewPagesOnly() => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1);
        Assert.True(page.Part<Control>("_mediaPage").Visible);
        page.Part<RadioButton>("IndradioButtonText").Checked = false; // (Set or Info)
        page.Refresh();
        Assert.False(page.Part<Control>("_mediaPage").Visible);
        page.Part<RadioButton>("IndradioButtonText").Checked = true;
        Gf.PreviewItem.Type = "D";
        page.Refresh();
        Assert.False(page.Part<Control>("_mediaPage").Visible);
    });

    // On a low window every part is reached by the wheel, which changes no slider and takes no keyboard.
    [Theory]
    [InlineData(700, false)]
    [InlineData(230, true)]
    public void ALowPageScrolls(int height, bool scrolls) => WithPage(page =>
    {
        page.Host.Height = height;
        page.Choose(page.OwnFile, 1, new SongFormat { MediaVolume = 50 });
        Assert.True(Until(() => page.On("_mediaBar")));
        var panel = page.Part<Panel>("_mediaPage");
        Assert.Equal((scrolls, false), (panel.VerticalScroll.Visible, panel.HorizontalScroll.Visible));
        var parts = panel.Controls.Cast<Control>().ToList();
        Assert.True(parts.All(part => part.Left >= 0 && part.Right <= panel.ClientSize.Width));
        Assert.Equal(!scrolls, parts.All(part => part.Bottom <= panel.ClientSize.Height));
        foreach (string slider in new[] { "_mediaBar", "_mediaVolume", "_mediaBalance" })
            for (int i = 0; i < 5; i++) SendMessage(page.Slider(slider).Handle, 0x20A, -120 << 16, 0);
        Assert.Equal((0.0, 50.0, 0.0), (page.Slider("_mediaBar").Value, page.Slider("_mediaVolume").Value, page.Slider("_mediaBalance").Value));
        Assert.Equal(scrolls, panel.AutoScrollPosition.Y < 0);
        page.Refresh();
        Assert.InRange(page.Part<Control>("_mediaCamera").Bottom, 1, panel.ClientSize.Height); // (the last line)
        page.Choose(page.LiveFile, 2);
        Assert.True(Until(() => page.On("_mediaBar")));
        Assert.Equal(0, panel.AutoScrollPosition.Y); // (another row's page opens at its top)
        Assert.True(page.Part<Control>("_mediaStatus").Top > 0);
    });

    [Theory]
    [InlineData(170)]
    [InlineData(260)]
    [InlineData(420)]
    [InlineData(1000)]
    public void TheRowsOfControlsNeverWrap(int width) => WithPage(page =>
    {
        page.Host.Width = width;
        page.Choose(page.OwnFile, 1);
        string[][] rows = [["_mediaRewind", "_mediaPlay", "_mediaRestart", "_mediaStop", "_mediaForward"], ["_mediaMute", "_mediaRepeat"],
            ["_volumeIcon", "_mediaVolume", "_mediaVolumeText"], ["_balanceLeft", "_mediaBalance", "_balanceRight", "_mediaBalanceText"]];
        int bottom = 0, room = page.Part<Control>("_mediaButtons").Width;
        foreach (var row in rows.Select(names => names.Select(page.Part<Control>).ToList()))
        {
            Assert.True(row.All(part => part.Top == row[0].Top && part.Top >= bottom && part.Width > 0));
            for (int i = 1; i < row.Count; i++) Assert.True(row[i].Left >= row[i - 1].Right);
            Assert.InRange(row[^1].Right, 1, room);
            bottom = row[0].Bottom;
        }
        var number = page.Part<Control>("_mediaBalanceText");
        Assert.True(number.Width >= TextRenderer.MeasureText("-100", number.Font).Width);
        Assert.Single(rows[0].Select(name => page.Part<Control>(name).Width).Distinct());
        var (volume, balance) = (page.Slider("_mediaVolume"), page.Slider("_mediaBalance"));
        Assert.Equal((volume.Left, volume.Right), (balance.Left, balance.Right));
    });

    // ---- a sound started by its row (a126) ----

    // The page is its page, whatever row is chosen, alone and beside a show whose item has no medium: every control acts on it and
    // leaves it the operator's own. The page's stop ends it as the keys do; the keyboard hook goes with it unless a show runs.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASoundStartedByItsRowIsThePagesClipAndItsStopEndsIt(bool show) => WithPage(page =>
    {
        (Gf.Show.Running, Gf.Show.MediaLocation) = (show, "");
        page.Choose(page.OwnFile, 1, new SongFormat { MediaVolume = 50, MediaBalance = 20 });
        DoubleClick(page, page.OwnFile);
        page.Choose(page.LiveFile, 2, new SongFormat { MediaVolume = 90 });
        Assert.Equal((page.OwnFile, 50.0, 20.0), (page.Text("_mediaFile"), page.Slider("_mediaVolume").Value, page.Slider("_mediaBalance").Value));
        Assert.False(page.Part<Control>("_mediaStrip").Visible);
        page.Drag("_mediaVolume", 0.2);
        page.Drag("_mediaBalance", 1);
        page.Press("_mediaMute");
        page.Press("_mediaRepeat");
        page.Drag("_mediaBar", 0.5);
        Assert.InRange(page.Own.ClipVolume, 15, 25);
        Assert.Equal((10000, true, true), (Graph(page.Own), page.Own.ClipMuted, page.Own.ClipRepeats));
        Assert.InRange(page.Own.ClipPosition, 30, 31);
        page.Press("_mediaPlay");
        Assert.Equal((PlayState.Paused, PlayState.Stopped), (page.Own.ClipState, page.Live.ClipState));
        page.Press("_mediaPlay");
        page.Press("_mediaRestart");
        Assert.Equal((PlayState.Running, 0), (page.Own.ClipState, page.Own.ClipPosition));
        page.Form.CloseMediaPlayer(); // (a send, the show's end)
        Assert.Equal((page.OwnFile, true), (page.Own.UnseenFile, page.Own.PlayingOrPaused));

        page.Press("_mediaStop");
        Assert.Equal((false, show), (page.Own.InUse, page.Part<bool>("_isMediaPlayerHookActive")));
        Assert.Equal((page.LiveFile, 90.0), (page.Text("_mediaFile"), page.Slider("_mediaVolume").Value)); // (the chosen row's page again)
    });

    // What the page's play button starts is the operator's as well (a141): a send and the show's end leave it, playing or paused.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASoundThePagePlaysGoesOnOverTheShow(bool paused) => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1, new SongFormat { MediaVolume = 50 });
        page.Press("_mediaPlay");
        if (paused) page.Press("_mediaPlay");
        page.Form.CloseMediaPlayer();
        Assert.Equal((page.OwnFile, paused ? PlayState.Paused : PlayState.Running), (page.Own.UnseenFile, page.Own.ClipState));
        page.Press("_mediaStop");
        Assert.False(page.Own.InUse);
    });

    // The place set on the page is for the page's own play: a double click or the menu starts at the beginning, also of that very sound.
    [Fact]
    public void ADoubleClickStartsAtTheBeginningWhateverPlaceThePageHas() => WithPage(page =>
    {
        page.Choose(page.OwnFile, 1);
        Assert.True(Until(() => page.On("_mediaBar")));
        page.Drag("_mediaBar", 0.5);
        DoubleClick(page, page.OwnFile);
        Assert.Equal((PlayState.Running, 0, 0.0), (page.Own.ClipState, page.Own.ClipPosition, page.Part<double>("_mediaStart")));
        page.Drag("_mediaBar", 0.5);
        page.Press("_mediaPlay");
        Assert.InRange(page.Own.ClipPosition, 30, 31);
        DoubleClick(page, page.OwnFile);
        Assert.Equal((PlayState.Running, 0), (page.Own.ClipState, page.Own.ClipPosition));
    });

    // Beside a live clip: the page is the chosen row's of the two, the strip's button and the page's stop each act on their own clip.
    [Fact]
    public void ASoundStartedByItsRowAndTheLiveClipAreActedOnApart() => WithPage(page =>
    {
        page.GoLive();
        page.Choose(page.OwnFile, 1);
        DoubleClick(page, page.OwnFile);
        page.Press("_stripPlay");
        Assert.Equal((PlayState.Running, PlayState.Paused), (page.Own.ClipState, page.Live.ClipState));
        page.Choose(page.LiveFile, 2);
        Assert.Equal((page.LiveFile, Word("MediaStatePaused")), (page.Text("_mediaFile"), page.Text("_mediaStatus")));
        page.Choose(page.OwnFile, 1);
        page.Press("_mediaStop");
        Assert.Equal((false, PlayState.Paused, true), (page.Own.InUse, page.Live.ClipState, page.Part<bool>("_isMediaPlayerHookActive")));
        page.Press("_stripPlay");
        Assert.Equal(PlayState.Running, page.Live.ClipState);
    });

    [Fact]
    public void WithBothInPlayThePageIsTheChosenRowsClipAndItsStopEndsThatOne() => WithPage(page =>
    {
        page.GoLive();
        page.Choose(page.OwnFile, 1);
        DoubleClick(page, page.OwnFile);
        page.Choose(page.OwnFile + ".other", 3);
        Assert.Equal(page.OwnFile, page.Text("_mediaFile")); // (neither: the sound started by hand)
        page.Choose(page.LiveFile, 2);
        Assert.Equal(page.LiveFile, page.Text("_mediaFile"));
        page.Press("_mediaStop");
        Assert.Equal((PlayState.Stopped, PlayState.Running, page.OwnFile), (page.Live.ClipState, page.Own.ClipState, page.Own.UnseenFile));
    });

    // A file the player cannot open: the page and "play on output" tell it and start no other program (its row's double click does).
    [Fact]
    public void ASoundThePageCannotPlayIsTold() => WithPage(page =>
    {
        var tell = Field(page.Form, "tellMediaProblem");
        object? told = tell.GetValue(null);
        List<string> messages = [];
        File.WriteAllText(page.OwnFile, "no sound");
        var set = Gf.Monitors;
        var kept = (set.OutputOption, set.OutputCustomLeft, set.OutputCustomTop, set.OutputCustomWidth);
        var edge = Screen.AllScreens.MinBy(screen => screen.Bounds.Left)!.Bounds; // (an output must touch a screen: 1 px of it does)
        try
        {
            (set.OutputOption, set.OutputCustomLeft, set.OutputCustomTop, set.OutputCustomWidth) = (1, edge.Left - 9, edge.Top, 10);
            tell.SetValue(null, (Action<string>)messages.Add);
            page.Choose(page.OwnFile, 1); // (its length is not read yet, so the button is on)
            page.Press("_mediaPlay");
            Assert.Equal([UiText.Format("FrmMain", "MediaLoadFailed", page.OwnFile)], messages);
            Assert.False(page.Own.InUse);

            messages.Clear();
            Field(page.Form, "_isMediaPlayerHookActive").SetValue(page.Form, true); // (no keyboard hook of a test)
            typeof(FrmMain).GetMethod("PlayMediaOnOutputMonitor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page.Form, [page.OwnFile, null, 0.0]);
            Assert.Equal([UiText.Format("FrmMain", "MediaLoadFailed", page.OwnFile)], messages);
            Assert.False(page.Own.InUse);
        }
        finally
        {
            tell.SetValue(null, told);
            (set.OutputOption, set.OutputCustomLeft, set.OutputCustomTop, set.OutputCustomWidth) = kept;
        }
    });

    private static void DoubleClick(Page page, string file)
    {
        Assert.Equal(true, typeof(FrmMain).GetMethod("PlaySoundRow", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page.Form, [file]));
        page.Refresh();
    }

    // ---- a clip over a show ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheAppsOwnVideoWindowGoesWithItsVideo(bool show) => WithPage(page =>
    {
        Field(page.Form, "_mediaPlayerWindow").SetValue(page.Form, null);
        Call(page.Form, "EnsureMediaPlayerWindow");
        using var own = page.Part<FrmLaunchMediaPlayer>("_mediaPlayerWindow");
        Page.OffScreen(own, shown: true);
        Gf.Show.Running = show;
        Assert.NotEqual(0, own.PlayStandaloneFile(page.OwnFile));
        page.Key(MediaKeyAction.StopPlaying);
        Assert.False(own.Visible);

        own.Show();
        own.PlayStandaloneFile(page.OwnFile);
        Assert.True(Until(() => !own.PlayingOrPaused)); // (played to its end)
        for (int i = 0; i < 20; i++, Thread.Sleep(5)) Application.DoEvents();
        Assert.False(own.Visible);

        // With repeat on it begins again in its window.
        own.Show();
        own.PlayStandaloneFile(page.OwnFile, format: new SongFormat { MediaRepeat = 1 });
        for (var end = DateTime.Now.AddSeconds(1.5); DateTime.Now < end; Thread.Sleep(5)) Application.DoEvents();
        Assert.True(own.Visible && own.PlayingOrPaused);
        own.Remote_StopItem();
    }, seconds: 1);

    // A clip that was started again right at its end keeps its window: the call posted at the end comes late.
    [Fact]
    public void AVideoStartedAgainAtItsEndIsNotCalledEnded() => WithPage(page =>
    {
        int ended = 0, clipEnds = 0;
        page.Own.VideoEnded += (_, _) => ended++;
        ((DShowLib)Get<object>(page.Own, "DShowPlayer")).ClipEnded += (_, _) => { if (++clipEnds == 1) page.Own.PlayFrom(0); };
        Page.OffScreen(page.Own, shown: true);
        Assert.NotEqual(0, page.Own.PlayStandaloneFile(page.OwnFile));
        Assert.True(Until(() => clipEnds == 1));
        for (int i = 0; i < 20; i++, Thread.Sleep(5)) Application.DoEvents();
        Assert.Equal((0, true, PlayState.Running), (ended, page.Own.Visible, page.Own.ClipState));
        Assert.True(Until(() => ended == 1)); // (its second end)
        page.Own.Remote_StopItem();
        page.Own.Hide();
        page.Other.Focus();
    }, seconds: 1);

    // The message would open on the output, over a black window there.
    [Fact]
    public void AVideoThatCannotBeOpenedTakesItsWindowDownBeforeTheMessage() => WithPage(page =>
    {
        var set = Gf.Monitors;
        var kept = (set.OutputOption, set.OutputCustomLeft, set.OutputCustomTop, set.OutputCustomWidth);
        var tell = Field(page.Form, "tellMediaProblem");
        object? told = tell.GetValue(null);
        string video = page.OwnFile + ".broken.mp4";
        File.WriteAllText(video, "no video");
        List<(string, bool)> messages = [];
        var edge = Screen.AllScreens.MinBy(screen => screen.Bounds.Left)!.Bounds; // (an output must touch a screen: 1 px of it does)
        try
        {
            (set.OutputOption, set.OutputCustomLeft, set.OutputCustomTop, set.OutputCustomWidth) = (1, edge.Left - 9, edge.Top, 10);
            tell.SetValue(null, (Action<string>)(text => messages.Add((text, page.Own.Visible))));
            bool shown = false;
            page.Own.VisibleChanged += (_, _) => shown |= page.Own.Visible;
            typeof(FrmMain).GetMethod("PlayMediaOnOutputMonitor", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page.Form, [video, null, 0.0]);
            Assert.True(shown);
            Assert.Equal([(UiText.Format("FrmMain", "MediaLoadFailed", video), false)], messages);
        }
        finally
        {
            tell.SetValue(null, told);
            (set.OutputOption, set.OutputCustomLeft, set.OutputCustomTop, set.OutputCustomWidth) = kept;
            File.Delete(video);
            page.Other.Focus();
        }
    });

    // An item that rotates with its clip (as long as it) ends with it: after the page moved it, through a pause, and when it
    // is played again after a stop.
    [Fact]
    public void ARotatingShowFollowsTheMovedClip() => WithPage(page =>
    {
        double Clock() => (DateTime.Now - Gf.Show.MediaStartTime).TotalSeconds;
        page.GoLive();
        page.Choose(page.LiveFile, 2);
        Rotate(page, style: 2);
        Assert.True(Gf.Show.MediaDoRotate);
        (Gf.Show.MediaStartTime, Gf.Show.MediaPlayedTime) = (DateTime.Now.AddSeconds(-3), TimeSpan.FromSeconds(3));
        page.Drag("_mediaBar", 0.5);
        Assert.True(Gf.Show.MediaDoRotate);
        Assert.Equal(30, Clock(), 1.0);
        Assert.Equal(30, Gf.Show.MediaPlayedTime.TotalSeconds, 1.0);
        page.Press("_mediaRestart");
        Assert.True(Gf.Show.MediaDoRotate);
        Assert.Equal((0, 0), ((int)Clock(), (int)Gf.Show.MediaPlayedTime.TotalSeconds));

        // Paused, the item waits with its clip, however long; moved meanwhile, it goes on from there.
        page.Press("_mediaPlay");
        Gf.Show.MediaStartTime = DateTime.Now.AddSeconds(-500);
        Call(page.Show, "TimerRotate_Tick", page.Show, EventArgs.Empty);
        Assert.InRange(Gf.Show.MediaPlayedTime.TotalSeconds, 0, 2);
        page.Drag("_mediaBar", 0.8);
        Assert.Equal(48, Gf.Show.MediaPlayedTime.TotalSeconds, 1.0);
        page.Press("_mediaPlay");
        Assert.Equal((true, 48.0), (Gf.Show.MediaDoRotate, Math.Round(Clock())));
        page.Drag("_mediaBar", 0);
        Assert.Equal(0, Clock(), 1.0);

        // Stopped, the item's own clock goes on from where the clip was; played again, it is the clip's again.
        page.Drag("_mediaBar", 0.5);
        page.Press("_mediaPlay");
        Gf.Show.MediaStartTime = DateTime.Now.AddSeconds(-500);
        page.Press("_mediaStop");
        Assert.False(Gf.Show.MediaDoRotate);
        Assert.Equal(30, Clock(), 1.0);
        page.Press("_mediaPlay");
        Assert.True(Gf.Show.MediaDoRotate);
        Assert.Equal(page.Live.ClipPosition, Clock(), 1.0);

        // The live camera has the window: its start says nothing of the item's clip.
        Gf.Show.MediaStartTime = DateTime.Now.AddSeconds(-20);
        Gf.ShowLiveCam = true;
        page.Live.Remote_PausePlayItem();
        page.Live.Remote_PausePlayItem();
        Assert.Equal(20, Clock(), 1.0);
        Gf.ShowLiveCam = false;

        page.Live.Remote_PlayItem(); // (the next item: it says itself whether it rotates with its clip)
        Assert.False(Gf.Show.MediaRotates);
    });

    // Its bar pulled to the very end while it is paused: the item waits all the same, and goes when the clip is played on.
    [Fact]
    public void APausedClipMovedToItsEndKeepsItsItem() => WithPage(page =>
    {
        page.GoLive();
        page.Choose(page.LiveFile, 2);
        Rotate(page, style: 2);
        page.Press("_mediaPlay");
        page.Drag("_mediaBar", 1);
        Assert.Equal((PlayState.Paused, 60), (page.Live.ClipState, page.Live.ClipPosition));
        Assert.Equal(59, Gf.Show.MediaPlayedTime.TotalSeconds);
        page.Press("_mediaPlay");
        Assert.InRange(Gf.Show.MediaPlayedTime.TotalSeconds, 60, 61);
        page.Drag("_mediaBar", 0.5);
        page.Drag("_mediaBar", 1); // (playing, it is at its end)
        Assert.Equal(60, Gf.Show.MediaPlayedTime.TotalSeconds);
    });

    // A sound's stop closes its player; the strip plays it in a new one, and the item is as long as that one's clip again.
    [Fact]
    public void AStoppedLiveSoundPlayedAgainHasItsItemsClockAgain() => WithPage(page =>
    {
        var output = DisplayInfo.Output;
        page.GoLive(video: false);
        Rotate(page, style: 2);
        Gf.Show.MediaPlayedTime = TimeSpan.FromSeconds(20);
        page.Show.Remote_SoundStop();
        Assert.False(Gf.Show.MediaDoRotate); // (the item's own clock goes on, from the clip's place)
        Assert.Equal(20, (DateTime.Now - Gf.Show.MediaStartTime).TotalSeconds, 1.0);
        typeof(DisplayInfo).GetProperty("Output", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!
            .SetValue(null, new MonitorPlacement("", new(-32000, -32000, 10, 10), Enabled: true)); // (its player's window is never shown)
        try
        {
            page.Refresh();
            page.Press("_stripPlay");
            var again = page.Show.MediaPlayer;
            Assert.True(again.PlayingOrPaused && !again.Visible);
            Assert.True(Gf.Show.MediaRotates && Gf.Show.MediaDoRotate);
            Assert.Equal(0, (DateTime.Now - Gf.Show.MediaStartTime).TotalSeconds, 1.0);
            page.Press("_stripPlay");
            Gf.Show.MediaStartTime = DateTime.Now.AddSeconds(-500); // (a long pause)
            Call(page.Show, "TimerRotate_Tick", page.Show, EventArgs.Empty);
            Assert.InRange(Gf.Show.MediaPlayedTime.TotalSeconds, 0, 2);
        }
        finally
        {
            Call(page.Show, "CloseLiveMediaWindow");
            typeof(DisplayInfo).GetProperty("Output", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.SetValue(null, output);
        }
    });

    // An item with a length of its own (not its clip's) has its own clock, whatever is done to the clip, as before a140.
    [Fact]
    public void AnItemWithItsOwnLengthKeepsItsOwnClock() => WithPage(page =>
    {
        page.GoLive();
        page.Choose(page.LiveFile, 2);
        Rotate(page, style: 2, total: 45);
        Assert.Equal((false, false), (Gf.Show.MediaRotates, Gf.Show.MediaDoRotate));
        var start = Gf.Show.MediaStartTime = DateTime.Now.AddSeconds(-25);
        page.Drag("_mediaBar", 0.1);
        page.Press("_mediaPlay");
        Call(page.Show, "TimerRotate_Tick", page.Show, EventArgs.Empty);
        Assert.Equal(25, Gf.Show.MediaPlayedTime.TotalSeconds, 1.0); // (paused, it goes on)
        page.Press("_mediaPlay");
        Assert.Equal((false, start), (Gf.Show.MediaDoRotate, Gf.Show.MediaStartTime));
    });

    // A sound file played by its row's double click, under a live video that its item follows.
    [Fact]
    public void AClipOfTheAppsOwnPlayerLeavesTheLiveItemsClockAlone() => WithPage(page =>
    {
        page.GoLive();
        Rotate(page, style: 2);
        var start = Gf.Show.MediaStartTime;
        Assert.NotEqual(0, page.Own.PlayStandaloneFile(page.OwnFile, unseen: true));
        page.Own.Remote_PausePlayItem();
        page.Own.Remote_PausePlayItem();
        Assert.Equal((true, true, start), (Gf.Show.MediaRotates, Gf.Show.MediaDoRotate, Gf.Show.MediaStartTime));
    });

    // An item whose slides change by a gap is not its clip's: its slides keep their own time whatever the hand does to the
    // clip (a jump forward ran through them, one back held them).
    [Fact]
    public void SlidesThatChangeByAGapKeepTheirTimeWhenTheClipIsMoved() => WithPage(page =>
    {
        page.GoLive();
        page.Choose(page.LiveFile, 2);
        Rotate(page, style: 1);
        var start = Gf.Show.MediaStartTime;
        page.Drag("_mediaBar", 0.8);
        Assert.Equal((false, start), (Gf.Show.MediaDoRotate, Gf.Show.MediaStartTime));
        Rotate(page, style: 1);
        start = Gf.Show.MediaStartTime;
        page.Press("_mediaPlay");
        Assert.Equal((false, start), (Gf.Show.MediaDoRotate, Gf.Show.MediaStartTime));
    });

    // The show's own start of a rotation, with the live clip playing.
    private static void Rotate(Page page, int style, int total = 0)
    {
        Field(page.Show, "TimerRotate").SetValue(page.Show, new System.Windows.Forms.Timer());
        (Gf.LiveItem.RotateStyle, Gf.LiveItem.RotateGap, Gf.LiveItem.RotateTotal) = (style, 10, total > 0 ? total : page.Live.ClipSeconds);
        Call(page.Show, "Start_ItemRotate", 10, "", MediaBackgroundStyle.Audio);
    }

    [Fact]
    public void AMovedClipsClockCountsFromItsPlace()
    {
        var state = new LiveShowState();
        var now = new DateTime(2026, 12, 27, 11, 0, 0);
        state.MediaMovedTo(180, now);
        Assert.Equal((now.AddSeconds(-180), TimeSpan.FromSeconds(180)), (state.MediaStartTime, state.MediaPlayedTime));
        Assert.Equal(200, (now.AddSeconds(20) - state.MediaStartTime).TotalSeconds); // (20 s later, as the rotation's timer reads it)
        state.MediaMovedTo(0, now);
        Assert.Equal((now, TimeSpan.Zero), (state.MediaStartTime, state.MediaPlayedTime));
    }

    // Without a row change too: the live item's clip came under the page.
    [Fact]
    public void AnotherClipOpensThePageAtItsTop() => WithPage(page =>
    {
        page.Host.Height = 230;
        page.Choose(page.OwnFile, 1);
        Assert.True(Until(() => page.On("_mediaBar")));
        var panel = page.Part<Panel>("_mediaPage");
        panel.AutoScrollPosition = new Point(0, 500);
        Assert.True(panel.AutoScrollPosition.Y < 0);
        page.GoLive();
        Assert.Equal((page.LiveFile, 0), (page.Text("_mediaFile"), panel.AutoScrollPosition.Y));
    });

    // ---- the strip ----

    [Fact]
    public void TheStripIsThereForALiveItemsMediaAndWithNoShowForTheOutputItems() => WithPage(page =>
    {
        page.GoLive();
        var strip = page.Part<Control>("_mediaStrip");
        Assert.True(strip.Visible);
        Assert.Same(page.Live, page.Show.MediaPlayer);
        Gf.ShowLiveCam = true;
        Assert.Null(page.Show.MediaPlayer); // (the window is the camera's now)
        Gf.ShowLiveCam = false;
        Gf.Show.MediaLocation = "";
        page.Refresh();
        Assert.False(strip.Visible);
        Gf.Show.MediaLocation = page.LiveFile;
        Gf.Show.Running = false;
        page.Refresh();
        Assert.False(strip.Visible); // (no output item)
        SetOutputItem(page.LiveFile, 2);
        page.Refresh();
        Assert.True(strip.Visible);
        Gf.OutputItem.Type = "P"; // (a deck has no medium, whatever the list's default is)
        page.Refresh();
        Assert.False(strip.Visible);
    });

    [Fact]
    public void TheStripsButtonActsOnTheLiveClipItNamesAndNoOther() => WithPage(page =>
    {
        page.GoLive();
        page.Own.PlayStandaloneFile(page.OwnFile, unseen: true);
        page.Refresh();
        object? playing = page.Part<Control>("_stripPlay").Tag;
        page.Press("_stripPlay");
        Assert.Equal((PlayState.Paused, PlayState.Running), (page.Live.ClipState, page.Own.ClipState));
        Assert.NotEqual(playing, page.Part<Control>("_stripPlay").Tag); // (the live clip's picture)
        Assert.StartsWith(Word("MediaStatePaused"), page.Text("_stripStatus"));
        page.Press("_stripPlay");
        Assert.Equal(PlayState.Running, page.Live.ClipState);

        Gf.LiveItem.CurItemNo++; // (another item went live since the last tick)
        page.Press("_stripPlay");
        Assert.Equal(PlayState.Running, page.Live.ClipState);
        page.Press("_stripPlay"); // (the strip names it now)
        Assert.Equal(PlayState.Paused, page.Live.ClipState);

        page.Show.StopLiveVideo();
        page.Refresh();
        Assert.StartsWith(Word("MediaStateStopped"), page.Text("_stripStatus"));
        FrmMain.LicenceSession = LicenceSession.Fixed(LicenceDeskTests.Gate(LicenceGateKind.Locked));
        page.Press("_stripPlay");
        Assert.Equal((1, PlayState.Stopped), (_told.Count, page.Live.ClipState));
        FrmMain.LicenceSession = _session;
        page.Press("_stripPlay");
        Assert.Equal((PlayState.Running, 0), (page.Live.ClipState, page.Live.ClipPosition));
    });

    // A live sound's stop closes its player.
    [Fact]
    public void AStoppedLiveSoundIsCalledStoppedAndTheStripsButtonPlaysItAgain() => WithPage(page =>
    {
        page.GoLive(video: false);
        page.Show.Remote_SoundStop();
        page.Refresh();
        Assert.Null(page.Show.MediaPlayer);
        Assert.StartsWith(Word("MediaStateStopped"), page.Text("_stripStatus"));
        FrmMain.LicenceSession = LicenceSession.Fixed(LicenceDeskTests.Gate(LicenceGateKind.Locked));
        page.Press("_stripPlay");
        Assert.Single(_told);
        FrmMain.LicenceSession = _session;
        Assert.Contains("LiveShow.PlayLiveMediaAgain();", LicenceWiringTests.Method("FrmMain.MediaPage", "StripPlayOrPause()")); // (a player over this PC's output: the harness plays it)
        Gf.ShowLiveCam = true;
        page.Refresh();
        Assert.False(page.On("_stripPlay"));
    });

    // ---- the cameras' names ----

    [Fact]
    public void EveryTextHasTheCamerasNameOfOneListReadOnceAChange()
    {
        int reads = 0;
        CaptureDevice[] present = [new("HD Webcam", "a")];
        CaptureDevices.Lister = () => { reads++; return present; };
        CaptureDevices.DevicesChanged();
        var player = new DShowLib { CaptureDevicePath = "A", CaptureDeviceName = "HD Webcam" };
        player.CaptureReport = CaptureDevices.Report;
        try
        {
            Call(player, "ReportCapture", "CameraConnected", false);
            Assert.EndsWith(": HD Webcam", player.CaptureStatus);
            Assert.Equal(player.CaptureStatus, CaptureDevices.StatusText);
            present = [.. present, new("HD Webcam", "b")];
            CaptureDevices.DevicesChanged();
            Assert.EndsWith(": HD Webcam (1)", player.CaptureStatus);
            Assert.Equal(player.CaptureStatus, CaptureDevices.StatusText);
            Gf.MediaOutput.CaptureSlotPaths[2] = "b";
            Assert.Equal("HD Webcam (2)", CaptureDevices.SlotName("<<Capture>>3"));
            Assert.Equal(2, reads);

            // Windows fails to list them: the old names stay and it is not asked again at each tick.
            CaptureDevices.Lister = () => { reads++; throw new COMException("no list"); };
            CaptureDevices.DevicesChanged();
            Assert.Equal("HD Webcam (2)", CaptureDevices.SlotName("<<Capture>>3"));
            Assert.EndsWith(": HD Webcam (1)", CaptureDevices.StatusText);
            Assert.Equal(3, reads);
        }
        finally { player.Dispose(); CaptureDevices.Report("", lost: false); }
    }

    [Fact]
    public void AMissingCameraSaysWhyOnThePageTheStripAndTheStatusLine() => WithPage(page =>
    {
        Gf.MediaOutput.CaptureSlotPaths[4] = "no-such-device";
        page.GoLive();
        (Gf.LiveItem.ItemID, Gf.LiveItem.Format.MediaLocation, Gf.Show.MediaLocation) = ("<<Capture>>5", "<<Capture>>5", "<<Capture>>5");
        page.Live.Remote_PlayItem();
        page.Choose("<<Capture>>5", 2);
        string why = page.Live.CameraProblem;
        Assert.EndsWith(CaptureDevices.UnknownName(5), why);
        Assert.Equal((why, why), (page.Text("_mediaStatus"), page.Text("_stripStatus")));
        Assert.Equal("", page.Show.Remote_GetMediaTimings()); // (a camera has no times)
        Call(page.Form, "SetStatusBarMediaTimings");
        Assert.EndsWith(why, page.Part<StatusStrip>("statusStripMain").Items[2].Text);
        page.Press("_mediaStop"); // (it ends the waiting for it)
        Assert.Equal((Word("MediaStateStopped"), "", false), (page.Text("_mediaStatus"), page.Live.CameraProblem, page.On("_mediaStop")));
        Assert.False(Get<System.Windows.Forms.Timer>(Get<object>(page.Live, "DShowPlayer"), "reconnectTimer")?.Enabled ?? false);
    });

    // Windows tells the main window of a camera that came or went: its name is asked for again.
    [Fact]
    public void ACameraThatIsPluggedInHasItsNameAtOnce() => WithPage(page =>
    {
        CaptureDevice[] present = [];
        CaptureDevices.Lister = () => present;
        CaptureDevices.DevicesChanged();
        Gf.MediaOutput.CaptureSlotPaths[4] = "usb-5";
        page.Choose("<<Capture>>5", 2);
        Assert.Equal(CaptureDevices.UnknownName(5), page.Text("_mediaFile"));
        present = [new("USB Capture HDMI", "usb-5")];
        page.Refresh();
        Assert.Equal(CaptureDevices.UnknownName(5), page.Text("_mediaFile"));
        typeof(FrmMain).GetMethod("WndProc", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page.Form, [Message.Create(0, DiNative.WM_DEVICECHANGE, 0, 0)]);
        page.Refresh();
        Assert.Equal("USB Capture HDMI", page.Text("_mediaFile"));
    });

    // A camera's media row is shown by its number's name; the list file keeps the path.
    [Fact]
    public void ACameraRowsTitleIsReadableAndItsListFileStaysAsItWas() => MonitorPresentationTests.RunOnSta(() =>
    {
        var item = new SongSettings { Source = ItemSource.WorshipList };
        Gf.LoadIndividualData(item, "M<<Capture>>2", "", 1);
        Assert.Equal((CaptureDevices.UnknownName(2), "<<Capture>>2"), (item.Title, item.ItemID));
        Gf.LoadIndividualData(item, @"MC:\media\a song.mp4", "", 1);
        Assert.Equal("a song", item.Title);

        using var form = Bare<FrmMain>();
        var entry = new ServiceListEntry("M1", "<<Capture>>2", "", "52=40>");
        var write = typeof(FrmMain).GetMethod("WriteItemtoWorshipList", All)!;
        var reference = LegacyListReference.FromFields("M", "1", entry.Title);
        write.Invoke(form, [null, reference, "<<Capture>>2", "", entry.FormatData, -1, entry]);
        var rows = Get<ListView>(form, "WorshipListItems");
        Assert.Equal((CaptureDevices.UnknownName(2), "M<<Capture>>2"), (rows.Items[0].Text, rows.Items[0].SubItems[1].Text));
        string list = Path.Combine(Path.GetTempPath(), $"axicultuss-list-{Guid.NewGuid():N}.json");
        try
        {
            Assert.True(gfFileHelpers.SaveIndexFile(list, rows, UsageMode.Worship, SaveAllItems: true, "", ""));
            var saved = Assert.Single(ServiceListDocument.Read(File.ReadAllText(list)).Items);
            Assert.Equal(("M1", "<<Capture>>2", "52=40>"), (saved.ItemId, saved.Title, saved.FormatData));
        }
        finally { File.Delete(list); }
    });
}
