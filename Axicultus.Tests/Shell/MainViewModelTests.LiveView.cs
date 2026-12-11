using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a065 (a062 in the WinForms app): the live view's rules in the main window's view model.
public partial class MainViewModelTests
{
    private const string ThreePages = "[1]\n하나\n[2]\n둘\n[3]\n셋";

    [Fact]
    public async Task LiveView_AFormatChangeOfTheOutputRowReachesTheShowOnItsPage()
    {
        var session = new LiveSessionService();
        var sut = CreateSut(seedSampleQueue: false, liveSession: session);
        var row = new LiveQueueItem("song:1", "곡 A", LiveItemKinds.Song) { Lyrics = ThreePages };
        sut.LoadQueue([row, new LiveQueueItem("song:2", "곡 B", LiveItemKinds.Song) { Lyrics = ThreePages }]);
        sut.SelectedItem = row;
        sut.GoLiveCommand.Execute(null);
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        session.Current.CurrentLyricsPageIndex.Should().Be(2);

        sut.SelectedItem = sut.Queue[0];
        sut.SetSelectedItemFontSize("72"); // 72 pt = 96 px

        session.Current.OverrideFontSizePx.Should().Be(96, "the output row's own format reaches the show at once");
        session.Current.CurrentLyricsPageIndex.Should().Be(2, "on the page it was on");
        sut.OutputItem!.Title.Should().Be("곡 A");
    }

    [Fact]
    public void LiveView_TheSameSongOnAnotherRowHasAFormatOfItsOwn()
    {
        var session = new LiveSessionService();
        var sut = CreateSut(seedSampleQueue: false, liveSession: session);
        var live = new LiveQueueItem("song:1", "곡 A", LiveItemKinds.Song) { Lyrics = ThreePages };
        var again = new LiveQueueItem("song:1", "곡 A", LiveItemKinds.Song) { Lyrics = ThreePages };
        sut.LoadQueue([live, again]);
        sut.SelectedItem = live;
        sut.GoLiveCommand.Execute(null);
        var before = session.Current.OverrideFontSizePx;

        sut.SelectedItem = sut.Queue[1];
        sut.SetSelectedItemFontSize("72");

        session.Current.OverrideFontSizePx.Should().Be(before, "another row of the same song is not the output's row");
    }

    [Fact]
    public async Task LiveView_ShiftF11SendsTheItemBeforeTheLiveOne_AndNothingOnTheFirst()
    {
        var sut = CreateSut(); // three rows
        var registry = new ShortcutRegistry();
        sut.BindShortcuts(registry);
        registry.All.Should().Contain(s => s.CommandName == MainCommandIds.LiveSendPrevious && s.Key == System.Windows.Input.Key.F11
            && s.Modifiers == System.Windows.Input.ModifierKeys.Shift && !s.IsGlobal);

        sut.SelectedItem = sut.Queue[2];
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        registry.TryInvoke(MainCommandIds.LiveSendPrevious).Should().BeTrue();
        await Task.Yield();
        sut.OutputItem.Should().BeSameAs(sut.Queue[1]);

        sut.SelectedItem = sut.Queue[0];
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        registry.TryInvoke(MainCommandIds.LiveSendPrevious);
        await Task.Yield();
        sut.OutputItem.Should().BeSameAs(sut.Queue[0], "there is no item before the first");
    }

    [Fact]
    public async Task LiveView_TheBadgeSaysWhetherThePickedRowIsLive()
    {
        var sut = CreateSut();
        sut.SelectedItem = sut.Queue[1];
        sut.IsPreviewItemInOutput.Should().BeFalse();
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        sut.IsPreviewItemInOutput.Should().BeTrue();
        sut.LiveBadgeText.Should().Be(UiText.Get("MainWindow", "LiveBadgeOn"));

        sut.SelectedItem = sut.Queue[2];
        sut.IsPreviewItemInOutput.Should().BeFalse("a pick does not send");
        sut.LiveBadgeText.Should().Be(UiText.Get("MainWindow", "LiveBadgeOff"));
    }

    [Fact]
    public void LiveView_TheEditButtonEditsTheSelectedRowOnly_NotALibraryPreview()
    {
        var sut = CreateSut();
        sut.SelectedItem = sut.Queue[1];
        sut.CanEditPreviewItem.Should().BeTrue("the preview is the selected order row");

        using var monitor = sut.Monitor();
        sut.PreviewLibrarySong(new Axicultus.Wpf.Data.SongSummary(42, "다른 곡", "", 1, 0, "", "", "[1]\n라이브러리 가사"));
        sut.CanEditPreviewItem.Should().BeFalse("a library song in the preview is no row of the list (a073 D4)");
        monitor.Should().RaisePropertyChangeFor(vm => vm.CanEditPreviewItem);

        sut.ShowWorshipSelectionPreview();
        sut.CanEditPreviewItem.Should().BeTrue("the selected row is in the preview again");
    }

    [Fact]
    public void LiveView_ThePanelStateIsSaved_AnOldPreviewStateIsKeptButNotRead()
    {
        using var temp = TempSettingsFolder.Create();
        // a073: a settings file from before, the preview column collapsed (a066), is read by a new start.
        temp.CreateSettings().Set(AxicultusSettingKeys.MainPreviewPaneShown, false);
        var settings = temp.CreateSettings();
        settings.Get(AxicultusSettingKeys.MainPreviewPaneShown).Should().BeFalse("the old file holds it");
        using (var first = CreateSut(settings: settings))
        {
            first.IsItemSettingsPanelShown.Should().BeTrue("expanded by default");
            first.IsNextSlidesShown.Should().BeFalse("a077: the slides row is off until the View menu turns it on");
            first.IsItemSettingsPanelShown = false;
        }

        using var again = CreateSut(settings: settings);
        again.IsItemSettingsPanelShown.Should().BeFalse();
        again.IsNextSlidesShown.Should().BeFalse();
        settings.Get(AxicultusSettingKeys.MainPreviewPaneShown).Should().BeFalse("not read, and not deleted");
    }

    [Fact]
    public async Task LiveView_UnifiedSearchFindsRows_EnterPicks_CtrlEnterSends()
    {
        var sut = CreateSut(); // three rows: a notice, a song, a Bible passage
        (await sut.FindUnifiedSearchHitsAsync("  ")).Should().BeEmpty();

        var hits = await sut.FindUnifiedSearchHitsAsync("찬양 #");
        hits.Should().ContainSingle();
        hits[0].Kind.Should().Be(UnifiedSearchHitKind.WorshipRow);
        hits[0].Row.Should().Be(1);

        (await sut.OpenUnifiedSearchHitAsync(hits[0], send: false)).Should().BeTrue();
        sut.SelectedItem.Should().BeSameAs(sut.Queue[1]);
        sut.OutputItem.Should().BeNull("Enter only picks");

        var sermon = (await sut.FindUnifiedSearchHitsAsync("말씀")).Single();
        (await sut.OpenUnifiedSearchHitAsync(sermon, send: true)).Should().BeTrue();
        sut.OutputItem.Should().BeSameAs(sut.Queue[2], "Ctrl+Enter sends");
    }

    [Fact]
    public async Task LiveView_AWorshipRowHitOpensItsRowWhereverItMoved_AndDropsASourcePreview()
    {
        var sut = CreateSut(seedSampleQueue: false);
        var row = new LiveQueueItem("song:1", "예배 곡", LiveItemKinds.Song) { Lyrics = "[1]\n예배 순서 가사" };
        sut.LoadQueue([row, new LiveQueueItem("song:2", "둘째 곡", LiveItemKinds.Song) { Lyrics = "[1]\n둘" }]);
        var hit = (await sut.FindUnifiedSearchHitsAsync("예배 곡")).Single();
        sut.Queue.Move(0, 1);
        sut.PreviewLibrarySong(new Axicultus.Wpf.Data.SongSummary(42, "다른 곡", "", 1, 0, "", "", "[1]\n라이브러리 가사"));
        sut.SelectedItem = row;
        sut.PreviewLyricsText.Should().Be("라이브러리 가사", "the library preview is on the screen, the row selected under it");

        (await sut.OpenUnifiedSearchHitAsync(hit, send: false)).Should().BeTrue();

        sut.SelectedItem.Should().BeSameAs(row, "the hit's row, now the second");
        sut.PreviewLyricsText.Should().Be("예배 순서 가사", "the picked row is what the preview shows, so Ctrl+Enter sends the row");
        sut.Queue.Remove(row);
        (await sut.OpenUnifiedSearchHitAsync(hit, send: false)).Should().BeFalse("a removed row is not opened");
    }

    [Fact]
    public async Task LiveView_AWholeChapterHitOnlyPreviews_AVerseHitIsAddedAndCtrlEnterSendsIt()
    {
        // Operator decision 2026-12-10: "시 23" goes to the preview only, with Enter or Ctrl+Enter; verses as before.
        using var fixture = Axicultus.Wpf.Tests.Library.BibleViewModelTests.TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var repository = new Axicultus.Wpf.Tests.Library.BibleViewModelTests.FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new Axicultus.Wpf.Library.BibleBook(19, "Psalms")],
            LoadedBook = new Axicultus.Wpf.Library.BiblePassageResult(
                "23:1 The LORD is my shepherd\n23:2 He maketh me",
                [new(0, 19, 23, 1, Start: 0, Length: 28), new(0, 19, 23, 2, Start: 29, Length: 14)],
                IsSequential: true,
                WasLimited: false),
            Selection = new Axicultus.Wpf.Library.BibleSelection("0;kjv.db;;19;23;1;23;2;", "Psalms 23 (KJV)"),
        };
        var bible = new Axicultus.Wpf.Library.BibleViewModel(fixture.Settings, repository);
        await bible.LoadAsync();
        var sut = CreateSut(settings: fixture.Settings, bible: bible);
        int rows = sut.Queue.Count;

        var chapter = (await sut.FindUnifiedSearchHitsAsync("시 23")).Single(h => h.Kind == UnifiedSearchHitKind.Bible);
        foreach (bool send in new[] { false, true })
        {
            (await sut.OpenUnifiedSearchHitAsync(chapter, send)).Should().BeTrue();
            sut.Queue.Should().HaveCount(rows, "a whole chapter is not added");
            sut.PreviewPanelItem!.Kind.Should().Be(LiveItemKinds.Bible, "it is shown in the preview");
            sut.Session.Current.State.Should().Be(LiveState.Off, "and not sent, not even with Ctrl+Enter");
        }

        var verses = (await sut.FindUnifiedSearchHitsAsync("시 23:1-2")).Single(h => h.Kind == UnifiedSearchHitKind.Bible);
        (await sut.OpenUnifiedSearchHitAsync(verses, send: false)).Should().BeTrue();
        sut.Queue.Should().HaveCount(rows + 1, "Enter adds verses");
        sut.Session.Current.State.Should().Be(LiveState.Off);
        (await sut.OpenUnifiedSearchHitAsync(verses, send: true)).Should().BeTrue();
        sut.Queue.Should().HaveCount(rows + 2);
        sut.LiveRow!.Kind.Should().Be(LiveItemKinds.Bible, "Ctrl+Enter adds and sends them");
    }

    [Fact]
    public async Task LiveView_AWholeChapterInThePreviewIsPagedAsTheSameChapterInTheOrder()
    {
        // Operator decision 2026-12-10: "시 119" previews as many slides, never one slide holding the chapter.
        using var fixture = Axicultus.Wpf.Tests.Library.BibleViewModelTests.TempBibleSettings.Create();
        fixture.Settings.Set(AxicultusSettingKeys.WorkingFolder, fixture.WorkingFolder);
        var verses = Enumerable.Range(1, 176).Select(n => $"119:{n} Blessed are the undefiled in the way, who walk in the law of the LORD.").ToList();
        var repository = new Axicultus.Wpf.Tests.Library.BibleViewModelTests.FakeBibleRepository
        {
            Versions = [fixture.Kjv],
            Books = [new Axicultus.Wpf.Library.BibleBook(19, "Psalms")],
            LoadedBook = new Axicultus.Wpf.Library.BiblePassageResult(
                string.Join("\n", verses),
                [new(0, 19, 119, 1, Start: 0, Length: 10), new(0, 19, 119, 176, Start: 11, Length: 10)],
                IsSequential: true,
                WasLimited: false),
            Selection = new Axicultus.Wpf.Library.BibleSelection("0;kjv.db;;19;119;1;119;176;", "Psalms 119 (KJV)"),
            ExpandedBody = Axicultus.Wpf.Library.BiblePassageComposer.Compose(verses, []),
        };
        var bible = new Axicultus.Wpf.Library.BibleViewModel(fixture.Settings, repository);
        await bible.LoadAsync();
        var sut = CreateSut(settings: fixture.Settings, bible: bible, seedSampleQueue: false);

        var chapter = (await sut.FindUnifiedSearchHitsAsync("시 119")).Single(h => h.Kind == UnifiedSearchHitKind.Bible);
        (await sut.OpenUnifiedSearchHitAsync(chapter, send: false)).Should().BeTrue();
        int previewPages = sut.PreviewLyricsPages.Count;

        sut.AddBibleSelection(repository.Selection).Should().NotBeNull();
        sut.SelectedItem = sut.Queue.Single();
        previewPages.Should().BeGreaterThan(10, "176 verses do not fit one slide").And.Be(sut.PreviewLyricsPages.Count, "the order's paging");
    }
}
