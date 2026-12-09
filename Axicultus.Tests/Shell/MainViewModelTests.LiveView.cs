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
    public void LiveView_ThePanelAndPreviewStatesAreSaved()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        using (var first = CreateSut(settings: settings))
        {
            first.IsItemSettingsPanelShown.Should().BeTrue("expanded by default");
            first.IsPreviewPaneShown.Should().BeTrue();
            first.IsItemSettingsPanelShown = false;
            first.IsPreviewPaneShown = false;
        }

        using var again = CreateSut(settings: settings);
        again.IsItemSettingsPanelShown.Should().BeFalse();
        again.IsPreviewPaneShown.Should().BeFalse();
        again.IsSessionNotesShown = true;
        again.IsPreviewPaneShown.Should().BeTrue("the memo shows over the preview picture");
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
}
