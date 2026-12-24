using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a066 mirrored in a065: the collapsed panel (peek, pin, Ctrl+]; a073: no preview column), the next strip's "live now",
// the preview picture beside the live one, one send per F11 press, and F11 after a preview that is no order row.
public partial class MainViewModelTests
{
    [Fact]
    public void Collapsed_TheRailOpensThePanelOverTheLiveView_OnItsPage_AndThePinKeepsItOpen()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        using var sut = CreateSut(settings: settings);
        sut.OpenItemSettingsPeek();
        sut.IsItemSettingsPeekOpen.Should().BeFalse("a pinned panel has no peek");

        sut.ToggleItemSettingsPanel(); // Ctrl+]
        sut.IsItemSettingsPanelShown.Should().BeFalse();
        sut.OpenItemSettingsPeek(PreviewPanelMode.Format);
        sut.IsItemSettingsPeekOpen.Should().BeTrue();
        sut.IsItemSettingsBodyShown.Should().BeTrue();
        sut.IsPreviewFormatMode.Should().BeTrue("the rail's 서식 button opens that page");
        settings.Get(AxicultusSettingKeys.MainItemSettingsPanelShown).Should().BeFalse("a peek is not saved");

        sut.ClosePeek();
        sut.IsItemSettingsBodyShown.Should().BeFalse();
        sut.OpenItemSettingsPeek(PreviewPanelMode.Text);
        sut.PinPeek();
        sut.IsItemSettingsPanelShown.Should().BeTrue();
        sut.IsPeekOpen.Should().BeFalse();
        settings.Get(AxicultusSettingKeys.MainItemSettingsPanelShown).Should().BeTrue("pinned is saved");
    }

    // a077: a deck or a video without a picture (missing, broken, not exported yet) leaves the strip's own background; its
    // scene is a black box. Text draws its own scene.
    [Fact]
    public void Collapsed_TheStripsPicture_IsNotShownForAnItemThatHasNone()
    {
        using var sut = CreateSut();
        var told = new System.Collections.Generic.List<string?>();
        sut.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        sut.SelectedItem = new LiveQueueItem("ppt:missing", "missing", LiveItemKinds.PowerPoint) { ContentPath = @"C:\a077-missing\missing.pptx" };
        sut.HasNextPicture.Should().BeFalse();
        sut.SelectedItem = new LiveQueueItem("song:1", "song", LiveItemKinds.Song) { Lyrics = "[1]\nline" };
        sut.HasNextPicture.Should().BeTrue();
        sut.SelectedItem = new LiveQueueItem("media:1", "video", LiveItemKinds.Media);
        sut.HasNextPicture.Should().BeFalse();
        // (a078) but one with a background picture of its own shows that, while its own format is on.
        var own = new LiveQueueItem("media:2", "music", LiveItemKinds.Media) { FormatData = Axicultus.Wpf.Library.SongFormatData.WithBackgroundPath(null, @"C:\a078\cover.jpg") };
        sut.SelectedItem = own;
        sut.HasNextPicture.Should().BeTrue();
        sut.SelectedItem = own with { UseIndividualFormatting = false };
        sut.HasNextPicture.Should().BeFalse();
        told.Should().Contain(nameof(sut.HasNextPicture));
    }

    // a078: while another deck is being read its title is there already; the last deck's slide must not stand beside it.
    [Fact]
    public async Task Collapsed_TheStripsPicture_IsNeverTheLastDecksWhileAnotherIsRead()
    {
        var render = new HeldDeckRender();
        using var sut = CreateSut(powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()));
        sut.SelectedItem = new LiveQueueItem("ppt:a", "Deck A", LiveItemKinds.PowerPoint) { ContentPath = "deckA.pptx" };
        sut.HasNextPicture.Should().BeTrue();
        var slideOfA = sut.PreviewVisualSource;
        sut.PreviewNavigationPositionLabel.Should().Be("1/3");

        render.Held = new();
        bool? shown = null; // what the window's binding reads when it is told
        sut.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(sut.HasNextPicture)) shown = sut.HasNextPicture; };
        sut.SelectedItem = new LiveQueueItem("ppt:b", "Deck B", LiveItemKinds.PowerPoint) { ContentPath = "deckB.pptx" };
        sut.PreviewPanelTitleText.Should().Contain("Deck B");
        shown.Should().BeFalse("deck B has no picture yet, and deck A's is not its");
        sut.PreviewVisualSource.Should().BeNull();
        sut.PreviewNavigationPositionLabel.Should().BeEmpty("nor deck A's slide count");

        var held = render.Held;
        render.Held = null;
        held.SetResult();
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready);
        shown.Should().BeTrue("deck B's own slide is ready");
        sut.PreviewVisualSource.Should().NotBeNull().And.NotBeSameAs(slideOfA);
        sut.PreviewNavigationPositionLabel.Should().Be("1/3");
    }

    private sealed class HeldDeckRender : IPowerPointRenderService
    {
        public TaskCompletionSource? Held { get; set; }

        public async Task<PowerPointRenderResult> RenderSlideAsync(PowerPointRenderRequest request, System.Threading.CancellationToken cancellationToken = default)
        {
            if (Held is { } held) await held.Task;
            return SuccessResult(request);
        }

        public void ClearCache() { }
    }

    // a079: the live tab's big picture is shown at first (a file of before has no value), hidden it stays so at the next start.
    [Fact]
    public void Collapsed_TheLivePicture_IsShownAtFirst_AndStaysHiddenOnceHidden()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        using (var first = CreateSut(settings: settings))
        {
            first.IsLivePictureShown.Should().BeTrue();
            first.IsLivePictureShown = false;
        }
        settings.Get(AxicultusSettingKeys.MainLivePictureShown).Should().BeFalse();
        using (var again = CreateSut(settings: settings))
        {
            again.IsLivePictureShown.Should().BeFalse();
            again.IsLivePictureShown = true;
        }
        settings.Get(AxicultusSettingKeys.MainLivePictureShown).Should().BeTrue();
    }

    [Fact]
    public void ThePanelsDraggedWidth_IsSaved_AndFollowsAReset()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        using (var first = CreateSut(settings: settings))
        {
            first.ItemSettingsPanelWidth.Should().Be(0, "never dragged");
            first.ItemSettingsPanelWidth = 500;
        }
        using var again = CreateSut(settings: temp.CreateSettings());
        again.ItemSettingsPanelWidth.Should().Be(500);
        using var open = CreateSut(settings: settings);
        settings.Set(AxicultusSettingKeys.MainItemSettingsPanelWidth, 0);
        open.ItemSettingsPanelWidth.Should().Be(0);
    }

    [Fact]
    public void Collapsed_TheNextSlides_ShowWithTheSlidesRowOn_InOneRowOrTwo_Saved()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        using (var first = CreateSut(settings: settings))
        {
            first.NextSlideRows.Should().Be(1, "one row by default");
            first.IsSlidesRowOn.Should().BeFalse("a077: View > slides row is off at first");
            first.IsNextSlidesShown.Should().BeFalse();
            first.IsSlidesRowOn = true;
            first.IsNextSlidesShown.Should().BeTrue();
            first.NextSlideRows = 3;
            first.NextSlideRows.Should().Be(2, "two rows at most");
        }
        settings.Get(AxicultusSettingKeys.MainSlidesRowShown).Should().BeTrue();

        using var again = CreateSut(settings: settings);
        again.NextSlideRows.Should().Be(2);
        again.IsNextSlidesShown.Should().BeTrue("the slides row stays on");
        settings.Set(AxicultusSettingKeys.MainNextSlideRows, 0);
        using var low = CreateSut(settings: settings);
        low.NextSlideRows.Should().Be(1, "one row at least");
    }

    [Fact]
    public async Task Collapsed_TheGuardSaysWhileASendRuns()
    {
        var guard = new SendRepeatGuard(() => 0);
        bool during = false;
        await guard.RunAsync(() => { during = guard.Running; return Task.FromResult(true); });
        during.Should().BeTrue();
        guard.Running.Should().BeFalse();
    }

    [Fact]
    public async Task Collapsed_TheNextStripSaysLiveNow_AndSendAgain_WhenThePreviewItemIsLive()
    {
        var sut = CreateSut();
        sut.SelectedItem = sut.Queue[1];
        sut.NextStripHeading.Should().Be(UiText.Get("MainWindow", "NextLabel") + $" · 2/{sut.Queue.Count}");
        sut.NextSendButtonText.Should().Be(UiText.Get("MainWindow", "NextSendButton"));
        sut.NextSendButtonIcon.Should().Be("next");
        // a077: the item settings panel says what its text is of
        sut.ItemSettingsHeading.Should().Be(UiText.Format("MainWindow", "SettingsHeadNext", sut.Queue[1].Title));

        await sut.PreviewToLiveCommand.ExecuteAsync(null);

        sut.NextStripHeading.Should().Be(UiText.Get("MainWindow", "NowLiveLabel") + $" · 2/{sut.Queue.Count}");
        sut.NextSendButtonText.Should().Be(UiText.Get("MainWindow", "SendAgainButton"));
        sut.NextSendButtonIcon.Should().Be("arrow_repeat_all");
        sut.ItemSettingsHeading.Should().Be(UiText.Format("MainWindow", "SettingsHeadLive", sut.Queue[1].Title));
    }

    [Fact]
    public async Task Collapsed_OneSendPerPress_PerDirection_TimedFromASendThatSentSomething()
    {
        var sut = CreateSut(seedSampleQueue: false);
        var rows = Enumerable.Range(1, 5).Select(i => new LiveQueueItem($"song:{i}", $"곡 {i}", LiveItemKinds.Song) { Lyrics = "[1]\n가사" }).ToList();
        sut.LoadQueue(rows);
        sut.OpenOutputCommand.Execute(null);
        long now = 0;
        sut.SendGuardClock = () => now;
        sut.IsSendRepeatGuarded = true;
        sut.SelectedItem = rows[0];

        await sut.SendToOutputAndNextCommand.ExecuteAsync(null); // F11
        sut.OutputItem!.Id.Should().Be("song:1");
        sut.SelectedItem.Should().BeSameAs(rows[1]);
        now = 300;
        await sut.SendToOutputAndNextCommand.ExecuteAsync(null); // a second press 300 ms later
        sut.OutputItem!.Id.Should().Be("song:1", "a second press within 500 ms is dropped");
        sut.CopyPreviewToOutputAndNextCommand.Execute(null); // the F11 button of the preview: the same direction
        sut.OutputItem!.Id.Should().Be("song:1");

        await sut.PreviousOutputItemCommand.ExecuteAsync(null); // Shift+F11 right after: the other direction
        sut.OutputItem!.Id.Should().Be("song:1", "there is nothing before the first item");
        sut.SelectedItem = rows[2];
        await sut.PreviewToLiveCommand.ExecuteAsync(null); // → still inside the window
        sut.OutputItem!.Id.Should().Be("song:1");

        now = 900;
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        sut.OutputItem!.Id.Should().Be("song:3");
        now = 950;
        await sut.PreviousOutputItemCommand.ExecuteAsync(null);
        sut.OutputItem!.Id.Should().Be("song:2", "the previous press sent nothing, so it opened no window");
    }

    [Fact]
    public async Task Collapsed_F11OnAPreviewThatIsNoOrderRow_SendsIt_AndBringsTheSelectedRowBack()
    {
        var sut = CreateSut(seedSampleQueue: false);
        var rows = Enumerable.Range(1, 4).Select(i => new LiveQueueItem($"song:{i}", $"곡 {i}", LiveItemKinds.Song) { Lyrics = "[1]\n가사" }).ToList();
        sut.LoadQueue(rows);
        sut.OpenOutputCommand.Execute(null);
        sut.SelectedItem = rows[2];

        sut.PreviewInfoScreenSource(new InfoScreenSelection("광고", "광고 글", new NoticeOptions()));
        await sut.SendToOutputAndNextCommand.ExecuteAsync(null); // F11
        sut.OutputItem!.Title.Should().Be("광고");
        sut.SelectedItem.Should().BeSameAs(rows[2], "the picked row is not skipped");
        sut.PreviewPanelItem.Should().BeSameAs(rows[2]);

        sut.PreviewInfoScreenSource(new InfoScreenSelection("광고 2", "광고 글 2", new NoticeOptions()));
        await sut.PreviewToLiveCommand.ExecuteAsync(null); // →
        sut.OutputItem!.Title.Should().Be("광고 2");
        sut.PreviewPanelItem.Should().BeSameAs(rows[2]);

        sut.PreviewInfoScreenSource(new InfoScreenSelection("광고 3", "광고 글 3", new NoticeOptions()));
        sut.CopyPreviewToOutputAndNextCommand.Execute(null); // the preview's F11 button
        sut.OutputItem!.Title.Should().Be("광고 3");
        sut.SelectedItem.Should().BeSameAs(rows[2]);
        sut.PreviewPanelItem.Should().BeSameAs(rows[2]);

        await sut.SendToOutputAndNextCommand.ExecuteAsync(null); // an order row moves on as before
        sut.SelectedItem.Should().BeSameAs(rows[3]);
    }

    // a079: the large picture over "next" shows the preview's highlighted slide, so every way to send starts there
    // (but a double click on an order row, below): for a song
    // of the library (its row is copied with the folder's layout), a song without one, and a preview that is no order row.
    [Theory]
    [InlineData("F8", "library song")]
    [InlineData("F11", "library song")]
    [InlineData("F11 button of the preview", "library song")]
    [InlineData("send and start", "library song")]
    [InlineData("F8", "song")]
    [InlineData("F11", "song")]
    [InlineData("F8", "no order row")]
    [InlineData("F11", "no order row")]
    [InlineData("F11 button of the preview", "no order row")]
    [InlineData("send and start", "no order row")]
    public async Task Collapsed_WhatIsSent_StartsAtTheSlideThePictureShows(string way, string what)
    {
        foreach (bool black in new[] { false, true })
        {
            var sut = CreateSut(seedSampleQueue: false);
            var first = new LiveQueueItem("song:0", "먼저", LiveItemKinds.Song) { Lyrics = "[1]\n먼저" };
            var song = new LiveQueueItem("song:1", "곡", LiveItemKinds.Song)
            {
                Lyrics = "[1]\n첫째 절\n[2]\n둘째 절\n[3]\n셋째 절", SourceFolderNo = what == "library song" ? 1 : null,
            };
            sut.LoadQueue([first, song]);
            sut.OpenOutputCommand.Execute(null);
            sut.SelectedItem = first;
            await sut.GoLiveCommand.ExecuteAsync(null);
            sut.SelectedItem = song;
            if (what == "no order row") sut.PreviewInfoScreenSource(new InfoScreenSelection("광고", "[1]\n첫째 절\n[2]\n둘째 절\n[3]\n셋째 절", new NoticeOptions()));
            sut.LyricsPageCount.Should().Be(3);
            sut.GoToPreviewLyricsPageCommand.Execute(2);
            if (black) await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
            sut.Session.Current.State.Should().Be(black ? LiveState.Hidden : LiveState.Active);
            string shown = sut.PreviewLyricsText;

            switch (way)
            {
                case "F8": sut.CopyPreviewToOutputShortcutCommand.Execute(null); break;
                case "F11": await sut.SendToOutputAndNextCommand.ExecuteAsync(null); break;
                case "F11 button of the preview": sut.CopyPreviewToOutputAndNextCommand.Execute(null); break;
                case "send and start": await sut.PreviewToLiveCommand.ExecuteAsync(null); break;
            }

            sut.Session.Current.CurrentLyricsPageIndex.Should().Be(2, $"{way}, a {what}, black {black}");
            shown.Should().Contain("셋째 절");
            sut.OutputLyricsText.Should().Be(shown);
        }
    }

    // a079: a double click on an order row starts the item: at its first slide, whatever slide was picked in the preview, which
    // goes there with it (as Axicultuss, whose preview is loaded again on the row's click).
    [Theory]
    [InlineData(LiveItemKinds.Song, true)]
    [InlineData(LiveItemKinds.Song, false)]
    [InlineData(LiveItemKinds.Bible, false)]
    [InlineData(LiveItemKinds.Notice, false)]
    public async Task Collapsed_ADoubleClickOnTheRow_StartsTheItem_AndThePreviewGoesWithIt(string kind, bool library)
    {
        var sut = CreateSut(seedSampleQueue: false);
        var item = new LiveQueueItem("item:1", "항목", kind)
        {
            Lyrics = "[1]\n첫째 절\n[2]\n둘째 절\n[3]\n셋째 절", SourceFolderNo = library ? 1 : null,
        };
        sut.LoadQueue([item]);
        sut.OpenOutputCommand.Execute(null);
        sut.SelectedItem = item;
        sut.LyricsPageCount.Should().Be(3);
        sut.GoToPreviewLyricsPageCommand.Execute(2);

        await sut.WorshipListDoubleClickCommand.ExecuteAsync(null);

        sut.Session.Current.State.Should().Be(LiveState.Active);
        sut.Session.Current.CurrentLyricsPageIndex.Should().Be(0);
        sut.LyricsPageIndex.Should().Be(0);
        sut.PreviewLyricsText.Should().Contain("첫째 절").And.Be(sut.OutputLyricsText);
    }

    [Fact]
    public async Task Collapsed_ADoubleClickOnADecksRow_StartsAtItsFirstSlide_AndThePreviewGoesWithIt()
    {
        var sut = CreateSut(seedSampleQueue: false, powerPoint: new PowerPointPreviewViewModel(new SuccessPowerPointRenderService(), _ => Frozen()),
            outputPowerPoint: new PowerPointPreviewViewModel(new SuccessPowerPointRenderService(), _ => Frozen()));
        sut.LoadQueue([new LiveQueueItem("ppt:1", "덱", LiveItemKinds.PowerPoint) { ContentPath = "deck.pptx" }]);
        sut.OpenOutputCommand.Execute(null);
        sut.SelectedItem = sut.Queue[0];
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready);
        await sut.GoToSlideCommand.ExecuteAsync(3);
        sut.PowerPoint.SlideNumber.Should().Be(3);

        await sut.WorshipListDoubleClickCommand.ExecuteAsync(null);

        (sut.PowerPoint.SlideNumber, sut.OutputPowerPoint.SlideNumber).Should().Be((1, 1));
        sut.Session.Current.PptSlideNumber.Should().Be(1);
    }

    // a079: with the output off, F8 and the other ways put the slide shown in the output panel, where the show then starts.
    [Theory]
    [InlineData("F8")]
    [InlineData("F11 button of the preview")]
    public async Task Collapsed_WithTheOutputOff_TheOutputPanelTakesTheSlideShown(string way)
    {
        var sut = CreateSut(seedSampleQueue: false);
        var song = new LiveQueueItem("song:1", "곡", LiveItemKinds.Song) { Lyrics = "[1]\n첫째 절\n[2]\n둘째 절\n[3]\n셋째 절", SourceFolderNo = 1 };
        sut.LoadQueue([song, new LiveQueueItem("song:2", "다음", LiveItemKinds.Song) { Lyrics = "[1]\n다음" }]);
        sut.SelectedItem = song;
        sut.GoToPreviewLyricsPageCommand.Execute(2);

        if (way == "F8") sut.CopyPreviewToOutputShortcutCommand.Execute(null);
        else sut.CopyPreviewToOutputAndNextCommand.Execute(null);

        sut.OutputLyricsText.Should().Contain("셋째 절");
        sut.OutputLyricsPages.Single(page => page.IsCurrent).PageIndex.Should().Be(2);
        if (way == "F8") sut.IsPreviewItemInOutput.Should().BeTrue("the output is still this row's");
        sut.OpenOutputCommand.Execute(null);
        await sut.ToggleOutputLiveCommand.ExecuteAsync(null); // the show starts with what the panel has
        sut.Session.Current.State.Should().Be(LiveState.Active);
        sut.Session.Current.CurrentLyricsPageIndex.Should().Be(2);
    }

    // a079: a deck's slide picked and sent before it is drawn: n/m is its own at once, the picture its thumbnail's (or none, not
    // the slide's before), and it goes out at that slide.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Collapsed_ADecksSlideSentBeforeItIsDrawn_GoesOutAsPicked(bool thumbnails)
    {
        var render = new HeldDeckRender();
        var sut = CreateSut(seedSampleQueue: false, powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()),
            outputPowerPoint: new PowerPointPreviewViewModel(new SuccessPowerPointRenderService(), _ => Frozen()));
        sut.LoadQueue([new LiveQueueItem("ppt:1", "덱", LiveItemKinds.PowerPoint) { ContentPath = "deck.pptx" }]);
        sut.OpenOutputCommand.Execute(null);
        sut.SelectedItem = sut.Queue[0];
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready && sut.PowerPoint.Thumbnails.Count == 3);
        if (!thumbnails) sut.PowerPoint.Thumbnails.Clear(); // (not read yet)
        var first = sut.PreviewVisualSource;
        var held = render.Held = new();

        var going = sut.GoToSlideCommand.ExecuteAsync(3);

        sut.PreviewNavigationPositionLabel.Should().Be("3/3");
        if (thumbnails) sut.PreviewVisualSource.Should().BeSameAs(sut.PowerPoint.Thumbnails[2].Image);
        else sut.PreviewVisualSource.Should().BeNull("not the slide before");
        first.Should().NotBeNull();
        sut.CopyPreviewToOutputShortcutCommand.Execute(null); // F8
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        sut.Session.Current.PptSlideNumber.Should().Be(3);

        render.Held = null;
        held.SetResult();
        await going;
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready);
        (sut.PowerPoint.SlideNumber, sut.PreviewNavigationPositionLabel).Should().Be((3, "3/3"));
        sut.PreviewVisualSource.Should().NotBeNull();
    }

    // a079: F8 on a deck's slide still being drawn, the output off: the output panel draws it itself, as picked.
    [Fact]
    public async Task Collapsed_WithTheOutputOff_ADecksSlideNotDrawnYet_IsDrawnInTheOutputPanel()
    {
        var render = new HeldDeckRender();
        var sut = CreateSut(seedSampleQueue: false, powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()),
            outputPowerPoint: new PowerPointPreviewViewModel(new SuccessPowerPointRenderService(), _ => Frozen()));
        sut.LoadQueue([new LiveQueueItem("ppt:1", "덱", LiveItemKinds.PowerPoint) { ContentPath = "deck.pptx" }]);
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready && sut.PowerPoint.Thumbnails.Count == 3);
        sut.PowerPoint.Thumbnails.Clear(); // (not read yet)
        var held = render.Held = new();
        var going = sut.GoToSlideCommand.ExecuteAsync(3);

        sut.CopyPreviewToOutputShortcutCommand.Execute(null);

        await Until(() => sut.OutputPowerPoint.State == PowerPointPreviewState.Ready);
        (sut.OutputPowerPoint.SlideNumber, sut.OutputNavigationPositionLabel).Should().Be((3, "3/3"));
        render.Held = null;
        held.SetResult();
        await going;
    }

    // a079: F11 that opens the output itself (the show off before) starts a deck at the slide picked, and the preview keeps it.
    [Fact]
    public async Task Collapsed_AFirstSendThatOpensTheOutput_StartsTheDeckAtThePickedSlide()
    {
        var render = new HeldDeckRender();
        var sut = CreateSut(seedSampleQueue: false, powerPoint: new PowerPointPreviewViewModel(render, _ => Frozen()),
            outputPowerPoint: new PowerPointPreviewViewModel(new SuccessPowerPointRenderService(), _ => Frozen()));
        sut.LoadQueue([new LiveQueueItem("ppt:1", "덱", LiveItemKinds.PowerPoint) { ContentPath = "deck.pptx" }]);
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready && sut.PowerPoint.Thumbnails.Count == 3);
        await sut.GoToSlideCommand.ExecuteAsync(3);
        var held = render.Held = new(); // (the output's opening draws the preview again)

        await sut.SendToOutputAndNextCommand.ExecuteAsync(null); // F11

        sut.Session.Current.PptSlideNumber.Should().Be(3);
        render.Held = null;
        held.SetResult();
        await Until(() => sut.PowerPoint.State == PowerPointPreviewState.Ready);
        sut.PowerPoint.SlideNumber.Should().Be(3);
    }

    // a079 (operator 2026-12-11): the preview stays on the slide picked in it, whatever the live one does, for the same item too.
    [Fact]
    public async Task Collapsed_TurningTheLiveSlide_LeavesThePreviewsSlide()
    {
        var sut = CreateSut(seedSampleQueue: false);
        var song = new LiveQueueItem("song:1", "곡", LiveItemKinds.Song) { Lyrics = string.Join("\n", Enumerable.Range(1, 5).Select(n => $"[{n}]\n{n}절")) };
        sut.LoadQueue([song]);
        sut.OpenOutputCommand.Execute(null);
        sut.SelectedItem = song;
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.GoToPreviewLyricsPageCommand.Execute(3);
        sut.IsPreviewItemInOutput.Should().BeTrue();

        await sut.NextOutputSlideCommand.ExecuteAsync(null); // Space

        sut.Session.Current.CurrentLyricsPageIndex.Should().Be(1);
        (sut.LyricsPageIndex, sut.PreviewNavigationPositionLabel).Should().Be((3, "4/5"));
        sut.PreviewLyricsText.Should().Contain("4절");
    }

    [Fact]
    public void Collapsed_AChapterHitKeepsTheKeyboard_AVerseHitDoesNot()
    {
        new UnifiedSearchHit(UnifiedSearchHitKind.Bible, "시 23", Row: 19, Reference: "23").IsChapterOnly.Should().BeTrue();
        new UnifiedSearchHit(UnifiedSearchHitKind.Bible, "시 23-24", Row: 19, Reference: "23-24").IsChapterOnly.Should().BeTrue();
        new UnifiedSearchHit(UnifiedSearchHitKind.Bible, "요 3:16", Row: 43, Reference: "3:16").IsChapterOnly.Should().BeFalse();
        new UnifiedSearchHit(UnifiedSearchHitKind.WorshipRow, "1. 곡", Row: 0).IsChapterOnly.Should().BeFalse();
    }

    [Fact]
    public void Collapsed_APickedPreviewSlide_IsLight_WithTheDefaultColours_NotInHighContrast_NorWithTheOperatorsOwn()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        using var sut = CreateSut(settings: settings);
        bool highContrast = false;
        sut.IsHighContrast = () => highContrast;
        static string Colour(System.Windows.Media.Brush brush) => ((System.Windows.Media.SolidColorBrush)brush).Color.ToString();

        Colour(sut.PreviewPickedBackground).Should().Be("#FFCCE4F7", "SelectionTint: the filled colour is the live line's only");
        Colour(sut.PreviewPickedForeground).Should().Be("#FF000000");

        highContrast = true;
        Colour(sut.PreviewPickedBackground).Should().Be(Colour(sut.PreviewSelectionBackground), "high contrast keeps the slide colours");
        highContrast = false;

        var raised = new System.Collections.Generic.List<string?>();
        sut.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        settings.Set(new SettingKey<int>("operator.PreviewSelectionBackgroundArgb", -256), unchecked((int)0xFF336699));
        raised.Should().Contain(nameof(MainViewModel.PreviewPickedBackground));
        Colour(sut.PreviewPickedBackground).Should().Be("#FF336699", "the operator's own colours are kept");
        Colour(sut.PreviewPickedForeground).Should().Be(Colour(sut.PreviewSelectionForeground));
    }
}
