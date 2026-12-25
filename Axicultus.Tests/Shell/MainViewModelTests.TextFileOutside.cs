using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Axicultus.Module;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a125: a text file row shows its file as it is now in the preview, the editor and the output, also when another program
// (Axicultuss, Notepad, the service-prep server) wrote the file while the list is open.
public partial class MainViewModelTests
{
    // Three rows: other, the text file, other; opened by the app, the first row selected.
    private static async Task<(string File, MainViewModel Sut)> TextRowBetween(TempSettingsFolder folder, string text, string name = "notice.txt")
    {
        var (settings, lists) = SharedListFolder(folder);
        Directory.CreateDirectory(lists);
        string File(string file, string content)
        {
            var path = Path.Combine(folder.Root, file);
            System.IO.File.WriteAllText(path, content);
            return path;
        }
        var before = File("before.txt", "before");
        var textFile = File(name, text);
        var after = File("after.txt", "after");
        var entries = new[] { before, textFile, after }.Select(path => new ServiceListEntry(path.EndsWith(".esi") ? "I1" : "T1", path, "", "")).ToArray();
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, null, "", entries).Save(Path.Combine(lists, "list.json"));
        var sut = CreateSut(seedSampleQueue: false, settings: settings, worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        await sut.LoadWorshipListAsync("list");
        sut.SelectedItem = sut.Queue[0];
        return (textFile, sut);
    }

    private static string OnAir(MainViewModel sut) => sut.Session.Current.CurrentItemBodyText;

    private static IEnumerable<string> Bodies(IEnumerable<OperatorLyricsPageCard> pages) => pages.Select(page => page.BodyText);

    // The report: the text was edited in Axicultus, and the output showed the file's old text.
    [Theory]
    [InlineData(false)]
    [InlineData(true)] // the row is on the output already
    public async Task TextFileRow_TheOutputShowsTheTextEditedHere(bool onAir)
    {
        using var folder = TempSettingsFolder.Create();
        var (_, sut) = await TextRowBetween(folder, "old");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        if (onAir) await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[1]; // (a send may move on to the next row)

        sut.UpdateSelectedTextQueueItem(null, "new").Should().BeTrue();
        if (!onAir) await sut.GoLiveCommand.ExecuteAsync(null);

        sut.Queue[1].Lyrics.Should().Be("new", "the preview and the editor show the row");
        OnAir(sut).Should().Be("new");
        using var window = new OutputWindowViewModel();
        window.ApplySession(sut.Session.Current);
        window.BodyText.Should().Be("new", "what the audience window draws");
    }

    [Theory]
    [InlineData("pick")]
    [InlineData("click again")]
    public async Task TextFileRow_WrittenOutside_ThePreviewTakesTheFile(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "old");
        using var _s = sut;
        if (how == "click again") sut.SelectedItem = sut.Queue[1];
        File.WriteAllText(file, "new\r\n\r\nsecond");

        if (how == "pick") sut.SelectedItem = sut.Queue[1];
        else sut.ShowWorshipSelectionPreview();

        Bodies(sut.PreviewLyricsPages).Should().Equal("new", "second");
        sut.SelectedItem.Should().BeSameAs(sut.Queue[1]);
        sut.Queue[1].Lyrics.Should().Be("new\n\nsecond");
        sut.WorshipListHasUnsavedChanges.Should().BeFalse("the list keeps only the file's path");
        sut.HasPendingWorshipListSave.Should().BeFalse();
    }

    [Fact]
    public async Task TextFileRow_FileGone_TheRowKeepsItsText()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "old");
        using var _s = sut;
        File.Delete(file);

        sut.SelectedItem = sut.Queue[1];
        Bodies(sut.PreviewLyricsPages).Should().Equal("old");
        await sut.GoLiveCommand.ExecuteAsync(null);
        OnAir(sut).Should().Be("old");
    }

    [Theory]
    [InlineData("go live")]
    [InlineData("copy")]
    [InlineData("send and next")]
    [InlineData("double click")]
    public async Task TextFileRow_WrittenOutsideWhileInThePreview_IsSentAndShownAsItIsNow(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "one\n\ntwo\n\nthree");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        sut.LyricsPageIndex = 1;
        File.WriteAllText(file, "eins\n\nzwei\n\ndrei\n\nvier");

        await (how switch
        {
            "go live" => sut.GoLiveCommand.ExecuteAsync(null),
            "copy" => Run(() => sut.CopyPreviewToOutputCommand.Execute(null)),
            "send and next" => sut.SendToOutputAndNextCommand.ExecuteAsync(null),
            _ => sut.WorshipListDoubleClickCommand.ExecuteAsync(null),
        });

        string sent = how == "double click" ? "eins" : "zwei"; // (a double click starts the item at its first slide)
        if (how == "copy") sut.OutputLyricsText.Should().Be(sent);
        else OnAir(sut).Should().Be(sent);
        Bodies(sut.OutputLyricsPages).Should().Equal("eins", "zwei", "drei", "vier");
        sut.Queue[1].Lyrics.Should().Be("eins\n\nzwei\n\ndrei\n\nvier");
        if (ReferenceEquals(sut.SelectedItem, sut.Queue[1]))
            Bodies(sut.PreviewLyricsPages).Should().Equal("eins", "zwei", "drei", "vier");
        else
            sut.SelectedItem.Should().BeSameAs(sut.Queue[2]);

        static Task Run(System.Action action) { action(); return Task.CompletedTask; }
    }

    // The next item on the output: with the output off only the output panel (and the caption, which follows it) shows it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TextFileRow_WrittenOutside_TheMoveToTheNextItemOpensTheFileAsItIs(bool onAir)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "old");
        using var _s = sut;
        if (onAir) await sut.GoLiveCommand.ExecuteAsync(null);
        else sut.CopyPreviewToOutputCommand.Execute(null);
        File.WriteAllText(file, "new\n\nsecond");

        await sut.NextOutputItemCommand.ExecuteAsync(null);

        if (onAir) OnAir(sut).Should().Be("new");
        sut.OutputLyricsText.Should().Be("new");
        Bodies(sut.OutputLyricsPages).Should().Equal("new", "second");
    }

    [Theory]
    [InlineData("next slide")]
    [InlineData("card")]
    [InlineData("rotation")]
    [InlineData("send again")]
    [InlineData("nothing")]
    public async Task TextFileRow_WrittenOutsideWhileOnTheOutput(string then)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "one\n\ntwo");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[1];
        File.WriteAllText(file, "eins\n\nzwei\n\ndrei");

        string shown = "zwei";
        switch (then)
        {
            case "next slide": await sut.NextOutputSlideCommand.ExecuteAsync(null); break;
            case "card": sut.GoToOutputLyricsPageCommand.Execute(1); break;
            case "rotation": sut.AdvanceAutoRotation(); break;
            case "send again": await sut.GoLiveCommand.ExecuteAsync(null); shown = "eins"; break;
            default:
                sut.ShowWorshipSelectionPreview(); // a look at the row in the preview does not touch the audience
                OnAir(sut).Should().Be("one");
                return;
        }

        OnAir(sut).Should().Be(shown);
        sut.OutputLyricsText.Should().Be(shown);
        Bodies(sut.OutputLyricsPages).Should().Equal("eins", "zwei", "drei");
    }

    // Edited here while the output is black or cleared: the old text must not come back with the picture.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TextFileRow_EditedUnderBlackOrClear_ComesBackAsEdited(bool black)
    {
        using var folder = TempSettingsFolder.Create();
        var (_, sut) = await TextRowBetween(folder, "old");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[1];
        if (black) sut.Session.SetBlackout(true);
        else sut.Session.SetCleared(true);

        sut.UpdateSelectedTextQueueItem(null, "new", "old").Should().BeTrue();
        sut.Session.Current.State.Should().Be(Axicultus.Wpf.Controls.LiveState.Hidden, "an edit does not bring the picture back");
        sut.Session.Restore();

        OnAir(sut).Should().Be("new");
    }

    // The prepared item waits in the output panel with the output off; its pages are turned there, then the show starts.
    [Fact]
    public async Task TextFileRow_WrittenOutsideWhileInTheOutputPanel_ItsPagesAndTheStartAreTheFiles()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "one\n\ntwo");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        sut.CopyPreviewToOutputCommand.Execute(null);
        File.WriteAllText(file, "eins\n\nzwei\n\ndrei");

        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        sut.OutputLyricsText.Should().Be("zwei");
        Bodies(sut.OutputLyricsPages).Should().Equal("eins", "zwei", "drei");

        File.WriteAllText(file, "uno\n\ndos");
        await sut.ToggleOutputLiveCommand.ExecuteAsync(null);
        OnAir(sut).Should().BeOneOf("uno", "dos");
        Bodies(sut.OutputLyricsPages).Should().Equal("uno", "dos");
    }

    [Fact]
    public async Task InfoScreenRow_WrittenOutside_IsShownAndSentAsItIsNow()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, EsiHead + "[1]\r\nold" + EsiTail(""), "notice.esi");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        File.WriteAllText(file, EsiHead + "[1]\r\nnew" + EsiTail(""));

        await sut.GoLiveCommand.ExecuteAsync(null);

        OnAir(sut).Should().Contain("new");
        sut.Queue[1].Lyrics.Should().Contain("new");
    }

    // A preview of something else (a song, a Bible passage) stays when the row on the output takes its file's new text.
    [Fact]
    public async Task TextFileRow_WrittenOutside_AnotherPreviewStays()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "one\n\ntwo");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[1];
        sut.PreviewMediaSource(Path.Combine(folder.Root, "clip.mp4"));
        File.WriteAllText(file, "eins\n\nzwei");

        await sut.NextOutputSlideCommand.ExecuteAsync(null);

        OnAir(sut).Should().Be("zwei");
        sut.PreviewPanelItem!.Title.Should().Be("clip");
        sut.SelectedItem.Should().BeSameAs(sut.Queue[1]);
    }

    // The row object is replaced while the list control reports the pick: the control must end on the new row.
    [Fact]
    public void TextFileRow_WrittenOutside_PickedInAListControl() => StaHelper.RunOnSta(() =>
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = TextRowBetween(folder, "old").GetAwaiter().GetResult();
        using var _s = sut;
        var list = new ListView { SelectionMode = SelectionMode.Extended, DataContext = sut };
        list.SetBinding(ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding(nameof(sut.Queue)));
        list.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new System.Windows.Data.Binding(nameof(sut.SelectedItem)) { Mode = System.Windows.Data.BindingMode.TwoWay });
        list.Measure(new Size(300, 300));
        list.Arrange(new Rect(0, 0, 300, 300));
        list.UpdateLayout();
        list.SelectedIndex.Should().Be(0);
        File.WriteAllText(file, "new");

        list.SelectedIndex = 1;

        sut.Queue[1].Lyrics.Should().Be("new");
        sut.SelectedItem.Should().BeSameAs(sut.Queue[1]);
        list.SelectedItem.Should().BeSameAs(sut.Queue[1]);
        list.SelectedItems.Count.Should().Be(1);
        Bodies(sut.PreviewLyricsPages).Should().Equal("new");

        File.WriteAllText(file, "newer");
        sut.ShowWorshipSelectionPreview();
        list.SelectedItem.Should().BeSameAs(sut.Queue[1]);
        list.SelectedIndex = 2; // the control still works
        sut.SelectedItem.Should().BeSameAs(sut.Queue[2]);
        sut.Queue.Should().HaveCount(3);
    });
}
