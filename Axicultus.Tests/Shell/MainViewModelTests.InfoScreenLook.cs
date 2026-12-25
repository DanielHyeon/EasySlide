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
}
