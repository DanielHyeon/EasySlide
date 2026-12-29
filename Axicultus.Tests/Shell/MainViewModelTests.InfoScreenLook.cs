using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a120 and a125 joined: a row of an info screen takes the look of its file (a120) as it takes its text (a125): in place, at
// the same moment, on the page that is shown.
public partial class MainViewModelTests
{
    private const int Yellow = -256, Red = -65536;

    private static string EsiPages(int colour, string text = "[1]\r\none\r\n[2]\r\ntwo\r\n[3]\r\nthree")
        => (EsiHead + text + EsiTail("")).Replace("29=-256&gt;", $"29={colour}&gt;");

    // The three rows of TextRowBetween, the info screen in the middle.
    private static async Task<(string File, MainViewModel Sut)> InfoRowBetween(TempSettingsFolder folder)
    {
        var (file, sut) = await TextRowBetween(folder, EsiPages(Yellow), "notice.esi");
        sut.Queue[1].FormatData.Should().Contain("29=-256>", "precondition");
        sut.SelectedItem = sut.Queue[1];
        return (file, sut);
    }

    [Theory]
    [InlineData("on air")]
    [InlineData("black")]
    [InlineData("off")]
    public async Task InfoScreenRow_OnTheOutputAtPage2_StaysThereWhenOnlyTheLookChanges(string output)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await InfoRowBetween(folder);
        using var _s = sut;
        var row = sut.Queue[1];
        if (output == "off") sut.CopyPreviewToOutputCommand.Execute(null);
        else await sut.GoLiveCommand.ExecuteAsync(null);
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        if (output == "black") sut.Session.SetBlackout(true);
        sut.SelectedItem = sut.Queue[2];
        bool unsaved = sut.WorshipListHasUnsavedChanges;

        File.WriteAllText(file, EsiPages(Red));
        sut.RereadInfoScreenRows();

        sut.OutputItem!.FormatData.Should().Contain("29=-65536>");
        if (output == "off") sut.OutputItem.LyricsPageIndex.Should().Be(1);
        if (output == "black") sut.Session.Restore();
        if (output == "off") await sut.ToggleOutputLiveCommand.ExecuteAsync(null);
        OnAir(sut).Should().Be("two");
        sut.Session.Current.CurrentLyricsPageIndex.Should().Be(1);
        sut.Session.Current.OverrideTextColorArgb.Should().Be(Red);
        sut.Queue[1].Should().BeSameAs(row, "the row takes the look in place");
        sut.LiveRow.Should().BeSameAs(row);
        sut.SelectedItem.Should().BeSameAs(sut.Queue[2]);
        sut.WorshipListHasUnsavedChanges.Should().Be(unsaved);
    }

    [Theory]
    [InlineData("pick")]
    [InlineData("step")]
    public async Task InfoScreenRow_WrittenOutside_TheTextAndTheLookComeTogether(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await InfoRowBetween(folder);
        using var _s = sut;
        if (how == "step") await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[2];
        File.WriteAllText(file, EsiPages(Red, "[1]\r\na\r\n[2]\r\nb"));

        if (how == "step") await sut.NextOutputSlideCommand.ExecuteAsync(null);
        else sut.SelectedItem = sut.Queue[1];

        sut.Queue[1].Lyrics.Should().Contain("b").And.NotContain("two");
        sut.Queue[1].FormatData.Should().Contain("29=-65536>");
        if (how == "pick") return;
        OnAir(sut).Should().Be("b");
        sut.Session.Current.OverrideTextColorArgb.Should().Be(Red);
    }

    // Another program empties the file before it writes it, and can be half way when the row is read.
    [Theory]
    [InlineData(0)]
    [InlineData(120)]
    public async Task InfoScreenRow_FileOnlyPartlyWritten_KeepsItsTextAndItsLook(int written)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await InfoRowBetween(folder);
        using var _s = sut;
        await sut.GoLiveCommand.ExecuteAsync(null);
        File.WriteAllText(file, EsiPages(Red)[..written]);

        sut.SelectedItem = sut.Queue[0];
        sut.SelectedItem = sut.Queue[1];
        await sut.NextOutputSlideCommand.ExecuteAsync(null);

        OnAir(sut).Should().Be("two");
        sut.Session.Current.OverrideTextColorArgb.Should().Be(Yellow);
        sut.Queue[1].FormatData.Should().Contain("29=-256>");
    }

    // What is kept for a row by its object must see a look that came in place: the recovery file and the slides under the preview.
    [Fact]
    public async Task InfoScreenRow_ANewLookInPlace_ReachesTheRecoveryAndTheNextSlides()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await InfoRowBetween(folder);
        using var _s = sut;
        string Key() => MainWindow.NextSlidesKey(sut.Queue[1], sut.PreviewLyricsPages, 0, new System.Windows.Size(1920, 1080), 540);
        MainViewModelCaptionHost.ToRecovery(sut.Queue[1]);
        var key = Key();
        Key().Should().Be(key, "precondition");
        File.WriteAllText(file, EsiPages(Red));
        sut.SelectedItem = sut.Queue[0];
        sut.SelectedItem = sut.Queue[1];

        MainViewModelCaptionHost.FromRecovery(MainViewModelCaptionHost.ToRecovery(sut.Queue[1])).FormatData.Should().Contain("29=-65536>");
        Key().Should().NotBe(key);
    }

    // A screen of a picture alone: nothing but the look changes in its row.
    [Fact]
    public async Task InfoScreenRow_WithoutWords_ItsNewLookReachesTheRecovery()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, EsiPages(Yellow, ""), "notice.esi");
        using var _s = sut;
        MainViewModelCaptionHost.ToRecovery(sut.Queue[1]);
        File.WriteAllText(file, EsiPages(Red, ""));

        sut.SelectedItem = sut.Queue[1];

        MainViewModelCaptionHost.FromRecovery(MainViewModelCaptionHost.ToRecovery(sut.Queue[1])).FormatData.Should().Contain("29=-65536>");
    }

    // The rotation or a phone selected another row while the editor was open: its preview stays, at its page.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TextEditor_SavesItsRow_AndThePreviewOfAnotherStays(bool file)
    {
        using var folder = TempSettingsFolder.Create();
        var (_, sut) = await InfoRowBetween(folder);
        using var _s = sut;
        if (!file) sut.Queue[0] = new LiveQueueItem("typed", "before", LiveItemKinds.Notice) { Lyrics = "before" };
        var (edited, shown) = (sut.Queue[0], sut.Queue[1]);
        sut.LyricsPageIndex = 1;

        sut.UpdateSelectedTextQueueItem("typed", "changed", "before", edited).Should().BeTrue();

        sut.Queue[0].Lyrics.Should().Be("changed");
        sut.SelectedItem.Should().BeSameAs(shown);
        sut.LyricsPageIndex.Should().Be(1);
    }

    [Fact]
    public Task TextEditor_Opens_AndThePreviewTakesTheFileToo() => StaHelper.RunOnStaAsync(async () =>
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "old");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        File.WriteAllText(file, "new");

        MainWindow.TextEditorOf(sut, sut.Queue[1]).ItemText.Should().Be("new");

        Bodies(sut.PreviewLyricsPages).Should().Equal("new");
    });

    // The library gives the file another look twice, the words staying: the preview is told each time, the row still
    // follows the file, and the list holds no copy.
    [Fact]
    public async Task InfoScreenRow_LookChangedTwiceInItsFile_FollowsBothTimes()
    {
        using var folder = TempSettingsFolder.Create();
        var (esi, _, start) = await InfoScreenList(folder);
        File.WriteAllText(esi, EsiPages(Yellow));
        using (var sut = await start())
        {
            sut.SelectedItem = sut.Queue[0];
            var told = new List<string?>();
            sut.PropertyChanged += (_, e) => told.Add(e.PropertyName);
            foreach (int colour in new[] { Red, -3 })
            {
                told.Clear();
                File.WriteAllText(esi, EsiPages(colour));
                sut.RereadInfoScreenRows();
                sut.Queue[0].FormatData.Should().Contain($"29={colour}>");
                told.Should().Contain(nameof(sut.SelectedItemFormatData));
            }
            await SaveListWithANote(sut, "m");
        }
        SavedRow(folder).FormatData.Should().BeEmpty();
    }

    // A crash draft whose file changed again before it is taken back: the words and the look are both the file's of now. A
    // look of the row's own stays.
    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(true, "29=-1>")]
    public async Task InfoScreenRow_ComesBackFromADraft_WithTheWordsAndTheLookOfItsFile(bool changedAgain, string? own)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await InfoRowBetween(folder);
        using var _s = sut;
        if (own != null) sut.Queue[1] = sut.Queue[1] with { FormatData = own };
        MainViewModelCaptionHost.ToRecovery(sut.Queue[1]);
        File.WriteAllText(file, EsiPages(Red, "[1]\r\nnew"));
        sut.SelectedItem = sut.Queue[0];
        sut.SelectedItem = sut.Queue[1];
        LiveQueueItem Kept(int row) => MainViewModelCaptionHost.FromRecovery(MainViewModelCaptionHost.ToRecovery(sut.Queue[row]));
        var (first, kept) = (Kept(0), Kept(1));
        kept.Lyrics.Should().Be("new", "precondition");
        if (changedAgain) File.WriteAllText(file, EsiPages(-3, "[1]\r\nnewer"));

        sut.LoadRecoveredQueue([first, kept], "list").Should().BeTrue();

        sut.Queue[1].Lyrics.Should().Be(changedAgain ? "newer" : "new");
        sut.Queue[1].FormatData.Should().Contain(own ?? (changedAgain ? "29=-3>" : "29=-65536>"));
    }
}
