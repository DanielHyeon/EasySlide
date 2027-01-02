using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Axicultus.Wpf.Captions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

/// <summary>a047 Phase 2: the caption tab as Axicultuss hosts it (an ElementHost: no WPF window of its own) and the recovery hint.</summary>
public sealed partial class CaptionConsoleTests
{
    // A visible text block of the tab shows this text.
    private static bool Shows(DependencyObject root, string text) => Descendants(root).OfType<TextBlock>().Any(t => t.IsVisible && t.Text == text);

    // a047 design 2d, 2f.4: an earlier run's recovery is offered until the operator recovers it (or the tab closes): the
    // screen's sync, which clears the status line, does not take the hint away.
    [Fact]
    public Task TheRecoveryHintStaysWhileTheTabFollowsTheScreenUntilRecovered() => WithCollapsedTab("앞선 실행 초안", async (console, store, host, show) =>
    {
        string hint = CaptionText.Get("CaptionConsole", "RecoverableDraft"); // (this host keeps no worship order)
        await show();
        Assert.True(await Until(console, () => Shows(console, hint)));
        host.Show(Verses, ThreeVerses, 0); // the screen's text: the status line is cleared
        await Pump(console, 400);
        Assert.Equal("", console.Status.Text);
        Assert.True(Shows(console, hint), "the hint went with the screen's sync");
        host.Show(Verses, ThreeVerses, 1);
        await Pump(console, 300);
        Assert.True(Shows(console, hint));
        var kept = (CaptionRecovery)typeof(CaptionConsole).GetField("_recoverable", Private)!.GetValue(console)!;
        await console.RestoreAsync(kept);
        await Pump(console, 200);
        Assert.False(Shows(console, hint)); // recovered: no more hint
    });

    // a047 design 2g.9: a host that keeps its own worship order (no queue recovery) offers the draft only, and the hint is
    // read out as the status line is.
    [Fact]
    public Task WithoutAQueueRecoveryTheHintOffersTheDraftOnly() => WithCollapsedTab("앞선 실행 초안", async (console, store, host, show) =>
    {
        await show();
        Assert.True(await Until(console, () => console.RecoveryHint.IsVisible));
        Assert.Null(host.Recovery);
        Assert.Equal(CaptionText.Get("CaptionConsole", "RecoverableDraft"), console.RecoveryHint.Text);
        Assert.DoesNotContain("순서", console.RecoveryHint.Text);
        Assert.Equal(System.Windows.Automation.AutomationLiveSetting.Polite, System.Windows.Automation.AutomationProperties.GetLiveSetting(console.RecoveryHint));
    });

    // a047 design 2g.9: the tab ends while its first read of the recovery is still under way (held here): its last draft
    // is queued at once, so the store's Dispose right after (Axicultuss's closing) waits for it and it is on disk.
    [Fact]
    public async Task ADraftTypedBeforeTheCloseIsSavedThoughTheFirstRecoveryReadIsStillUnderWay()
    {
        using var held = new System.Threading.ManualResetEventSlim();
        int checks = 0;
        try
        {
            await WithCollapsedTab("앞선 실행 초안", async (console, store, host, show) =>
            {
                ((CaptionConsoleViewModel)console.DataContext).DraftText = "닫기 직전 초안";
                await Pump(console, 100);
                console.EndSession(); // the main form closing
                store.Dispose();      // then its store (FrmMain.EndCaptions)
                held.Set();
                Assert.Equal("닫기 직전 초안", store.Read(host.PlanName)?.Draft);
            }, isItem: item =>
            {
                if (System.Threading.Interlocked.Increment(ref checks) == 1) held.Wait(System.TimeSpan.FromSeconds(10)); // (the first read only)
                return true;
            });
        }
        finally { held.Set(); }
    }

    // a047 design 2g.8: never sized by the operator, the camera preview of a wide, short column is no taller than leaves
    // the rest of the tab in view (16:9 of the width pushed the look row out and the column scrolled).
    [Fact]
    public Task InAWideShortColumnTheDefaultPreviewLeavesTheRestOfTheTabInView() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        SizeAsWindow(console, 1600, 760);
        await Pump(console, 800);
        Assert.True(console.PreviewHeight.IsAuto);
        var stageRow = console.Column.RowDefinitions[2];
        Assert.True(console.Body.ScrollableHeight < 1, $"the tab scrolls by {console.Body.ScrollableHeight:0} (preview {console.Stage.ActualHeight:0} high, " +
            $"row {stageRow.ActualHeight:0} max {stageRow.MaxHeight:0}, viewport {console.Body.ViewportHeight:0}, upper min {console.Column.RowDefinitions[0].MinHeight:0}, column min {console.Column.MinHeight:0})");
        Assert.InRange(console.Stage.ActualHeight, 96, console.Stage.ActualWidth * 9 / 16 - 50); // less than 16:9 of the width
        SizeAsWindow(console, 1600, 720); // a little lower (less than the column's slack against a scroll bar loop): still all in view
        await Pump(console, 800);
        Assert.True(console.Body.ScrollableHeight < 1, $"a little lower, the tab scrolls by {console.Body.ScrollableHeight:0}");
        SizeAsWindow(console, 720, 1400); // narrow and tall: 16:9 of the width again
        await Pump(console, 800);
        Assert.True(console.Body.ScrollableHeight < 1);
        double sixteenByNine = (console.Stage.ActualWidth - 16) * 9 / 16 + 16; // (the stage's padding of 8 round the picture)
        Assert.InRange(console.Stage.ActualHeight, sixteenByNine - 2, sixteenByNine + 2);
    });

    // a047 review 2 (turn cost): a tab that is not seen does no visual work on a change (the held preview, the on-air
    // preview's text layout, the steps): the session follows the screen and, on air, publishes as before; shown again,
    // the tab is brought up to date.
    [Fact]
    public Task AHiddenTabDoesNoVisualWorkOnAChangeAndCatchesUpWhenShown() => WithCollapsedTab(null, async (console, store, host, show) =>
    {
        var session = (CaptionSession)typeof(CaptionConsole).GetField("_captions", Private)!.GetValue(console)!;
        var editor = (CaptionConsoleViewModel)console.DataContext;
        host.Show(Verses, ThreeVerses, 0);
        await Pump(console, 400);
        Assert.Equal("첫째 절", session.ReadyText); // following while hidden
        Assert.Null(editor.Held);                  // no held preview made
        Assert.Empty(editor.Steps);                // no steps built
        console.ToggleOnAir();
        host.GoToOutputPage(1);
        await Pump(console, 400);
        Assert.Equal((true, "둘째 절"), (session.Visible, session.PublicText)); // on air while hidden: it follows
        Assert.Equal("", console.PreviewCaption.LowerThirdText.Text);         // the preview not laid out

        await show();
        Assert.Equal(["1/3", "2/3", "3/3"], editor.Steps.Select(step => step.Label));
        Assert.Same(editor.Steps[1], editor.CurrentStep);
        Assert.Contains("둘째", console.PreviewCaption.LowerThirdText.Text);
        console.ToggleOnAir();
        await Pump(console, 200);
        Assert.Equal("둘째 절", editor.Held?.PublicText); // hidden by the operator, seen: the dim preview of what would go out
    });

    // a145: a deck's scores are not read behind the live tab while nothing is live; live they are, before the first caption
    // is put on air from the live tab (else it goes out empty, then with the slide's text, for as long as the deck is read).
    [Fact]
    public Task AHiddenTabReadsTheScreensDeckAsSoonAsTheShowIsLive() => WithCollapsedTab(null, async (console, store, host, show) =>
    {
        var session = (CaptionSession)typeof(CaptionConsole).GetField("_captions", Private)!.GetValue(console)!;
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            string path = CaptionScorePictureTests.LyricsDeck(folder.FullName, CaptionScorePictureTests.SomewhatSmallerLyrics());
            console.ScreenDeck = () => (path, 1);
            host.Raise(CaptionHostChange.Output);
            await Pump(console, 400);
            Assert.Null(session.Deck);

            host.LiveSource.Set(CaptionLiveState.Active, path, 1);
            Assert.True(await Until(console, () => session.Deck?.Path == path));
            await console.ScorePreparation;
            Assert.False(session.Visible);
        }
        finally { folder.Delete(recursive: true); }
    });

    // a047 review 2: the held (dim) preview is made anew only when what it shows changes: a turn raises several of the
    // session's changes, and each new preview laid its text out again (up to 12 fits a turn on a long Bible page).
    [Fact]
    public Task TheHeldPreviewIsKeptWhileWhatItShowsIsTheSame() => FakeCaptionHost.WithConsole(async (console, session, host, _) =>
    {
        var editor = (CaptionConsoleViewModel)console.DataContext;
        host.Show(Verses, ThreeVerses, 0);
        await Pump(console, 300);
        var held = editor.Held;
        Assert.Equal("첫째 절", held?.PublicText);
        session.SetVisible(false); // hidden already: the session tells Visible and ScreenOff again, nothing to show changed
        host.Raise(CaptionHostChange.Output); // the same screen text again
        await Pump(console, 200);
        Assert.Same(held, editor.Held);
        host.GoToOutputPage(1);
        await Pump(console, 300);
        Assert.Equal("둘째 절", editor.Held?.PublicText);
    });

    // a047 review 2: a caption view gives a text it has fitted before the same size and box again (without laying it out).
    [Fact]
    public void ACaptionFittedBeforeGetsTheSameSizeAgain() => StaHelper.RunOnSta(() =>
    {
        string verse = "그러므로 우리가 믿음으로 의롭다 하심을 받았으니 우리 주 예수 그리스도로 말미암아 하나님과 화평을 누리자 ";
        var looks = new[] { "아멘", verse + verse + verse, "주님은 나의 목자시니" }
            .Select(text => new CaptionLook("", null, text, 3, 1, System.Windows.Media.Brushes.Black, System.Windows.Media.Brushes.White)).ToArray();
        (double, double) Shown(CameraCaptionView view, CaptionLook look)
        {
            view.DataContext = look;
            view.Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Background); // (the bindings' transfer)
            Assert.Equal(look.PublicText, view.LowerThirdText.Text.Replace("⁠", ""));
            return (view.LowerThirdText.FontSize, view.LowerThirdArea.Height);
        }
        var reused = new CameraCaptionView();
        reused.Fit(new Size(1920, 1080));
        var first = looks.Select(look => Shown(reused, look)).ToArray();
        var again = looks.Reverse().Select(look => Shown(reused, look)).Reverse().ToArray();
        var fresh = looks.Select(look => { var view = new CameraCaptionView(); view.Fit(new Size(1920, 1080)); return Shown(view, look); }).ToArray();
        Assert.Equal(fresh, first);
        Assert.Equal(fresh, again);
        Assert.True(first[1].Item1 < 54); // (the long one shrank)
    });

    // a047 review 2: the caption's font is found with fewer measurements, the same size as one step at a time.
    [Fact]
    public void TheCaptionFitFindsTheSameSizeAsTryingEverySize() => StaHelper.RunOnSta(() =>
    {
        static double OneByOne(System.Windows.Controls.TextBlock text, double width, double baseSize, int lines)
        {
            double height = baseSize * CaptionFit.Spacing * lines;
            for (double size = baseSize; ; size *= .94)
            {
                text.FontSize = size;
                text.LineHeight = size * CaptionFit.Spacing;
                text.Measure(new Size(width, double.PositiveInfinity));
                if (text.DesiredSize.Height <= height + .5 || size < baseSize * .35) return size;
            }
        }
        string verse = "그러므로 우리가 믿음으로 의롭다 하심을 받았으니 우리 주 예수 그리스도로 말미암아 하나님과 화평을 누리자 ";
        string[] texts = ["아멘", "주님은 나의 목자시니\n내게 부족함 없으리", verse, verse + verse, verse + verse + verse, string.Concat(Enumerable.Repeat(verse, 8)),
            "전능하사 천지를 만드신\n하나님 아버지를\n내가 믿사오며\n그 외아들"];
        foreach (var value in texts)
            foreach (int lines in new[] { 1, 2, 3 })
            {
                var text = new TextBlock { TextWrapping = TextWrapping.Wrap, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Text = value };
                double expected = OneByOne(text, 900, 54, lines);
                CaptionFit.Apply(text, new Border { Child = text }, 900, 54, lines);
                Assert.Equal(expected, text.FontSize);
            }
    });

    // a047 design 2b, 2f.5: the tab hosted in a window of another toolkit (an HWND child of the top-level window, as an
    // ElementHost puts it; no WPF Window around it): the settings window is owned by that top-level window and opens over
    // it, inside the work area of its screen.
    [Fact]
    public Task ATabInAnHwndHostOwnsAndPlacesItsSettingsByItsTopLevelWindow() => StaHelper.RunOnStaAsync(async () =>
    {
        var directory = Directory.CreateTempSubdirectory();
        var top = new Window
        {
            WindowStartupLocation = WindowStartupLocation.Manual, Left = 40, Top = 30, Width = 900, Height = 700,
            ShowActivated = false, ShowInTaskbar = false, Title = "top-level window",
        };
        try
        {
            var host = new FakeCaptionHost();
            using var session = new CaptionSession(host.Live, null, Path.Combine(directory.FullName, "caption-style.json"));
            using var server = new CaptionBroadcastServer(session, 0);
            using var store = new CaptionRecoveryStore(Path.Combine(directory.FullName, "CaptionRecovery"));
            using var obs = new ObsOperator(directory.FullName, Dispatcher.CurrentDispatcher);
            var console = new CaptionConsole(host, session, server, store, obs); // the screens as they are
            top.Show();
            nint topHandle = new WindowInteropHelper(top).Handle;
            DockPanel.SetDock(console.Strip, Dock.Top);
            const int Child = 0x40000000, Visible = 0x10000000;
            using var tab = new HwndSource(new HwndSourceParameters("caption tab") { ParentWindow = topHandle, WindowStyle = Child | Visible, Width = 600, Height = 600 })
            {
                RootVisual = new DockPanel { Children = { console.Strip, console } },
            };
            try
            {
                await Pump(console, 300);
                Assert.Null(Window.GetWindow(console));
                await ClickAsync(console.SettingsButton);
                Assert.True(console.Settings.IsVisible);
                Assert.Equal(topHandle, new WindowInteropHelper(console.Settings).Owner);
                var main = CaptionWindowPlacement.Bounds(top)!.Value;
                var settings = CaptionWindowPlacement.Bounds(console.Settings)!.Value;
                var work = System.Windows.Forms.Screen.FromRectangle(new((int)main.X, (int)main.Y, (int)main.Width, (int)main.Height)).WorkingArea;
                Assert.True(settings.Left >= work.Left - .5 && settings.Top >= work.Top - .5 && settings.Right <= work.Right + .5 && settings.Bottom <= work.Bottom + .5,
                    $"settings at {settings}, work area {work}");
                Assert.True(main.Contains(new Point(settings.Left + settings.Width / 2, settings.Top + settings.Height / 2)), $"settings at {settings}, its window at {main}");
            }
            finally { console.EndSession(); }
        }
        finally
        {
            top.Close();
            directory.Delete(true);
        }
    });
}
