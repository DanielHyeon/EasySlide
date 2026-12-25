using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Axicultus.Module;
using Axicultus.Wpf.Rendering;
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
                Bodies(sut.OutputLyricsPages).Should().Equal(["one", "two"], "the output's cards are those of the screen");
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
        int pages = sut.LyricsPageCount;
        File.WriteAllText(file, "eins\n\nzwei\n\ndrei");

        await sut.NextOutputSlideCommand.ExecuteAsync(null);

        OnAir(sut).Should().Be("zwei");
        sut.PreviewPanelItem!.Title.Should().Be("clip");
        sut.LyricsPageCount.Should().Be(pages);
        sut.SelectedItem.Should().BeSameAs(sut.Queue[1]);
    }

    // The row takes its file's text while the list control reports the pick: the control keeps the row.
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

    private static async Task<(string File, MainViewModel Sut)> TextRowOnAir(TempSettingsFolder folder, string text)
    {
        var (file, sut) = await TextRowBetween(folder, text);
        sut.SelectedItem = sut.Queue[1];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[1]; // (a send may move on to the next row)
        return (file, sut);
    }

    // Two rows of one file have the same id.
    private static async Task<(string File, MainViewModel Sut)> TextRowTwice(TempSettingsFolder folder, string text)
    {
        var (settings, lists) = SharedListFolder(folder);
        Directory.CreateDirectory(lists);
        var file = Path.Combine(folder.Root, "notice.txt");
        File.WriteAllText(file, text);
        var other = Path.Combine(folder.Root, "other.txt");
        File.WriteAllText(other, "other");
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, null, "",
            [new("T1", file, "", ""), new("T1", other, "", ""), new("T1", file, "", "")]).Save(Path.Combine(lists, "list.json"));
        var sut = CreateSut(seedSampleQueue: false, settings: settings, worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        await sut.LoadWorshipListAsync("list");
        return (file, sut);
    }

    private static ListView BoundList(MainViewModel sut)
    {
        var list = new ListView { SelectionMode = SelectionMode.Extended, DataContext = sut };
        list.SetBinding(ItemsControl.ItemsSourceProperty, new System.Windows.Data.Binding(nameof(sut.Queue)));
        list.SetBinding(System.Windows.Controls.Primitives.Selector.SelectedItemProperty, new System.Windows.Data.Binding(nameof(sut.SelectedItem)) { Mode = System.Windows.Data.BindingMode.TwoWay });
        list.Measure(new Size(300, 300));
        list.Arrange(new Rect(0, 0, 300, 300));
        list.UpdateLayout();
        return list;
    }

    // A deck has no text to draw again: brought back at the list row's slide, it started again before the audience.
    [Theory]
    [InlineData("transpose", true)]
    [InlineData("chords", true)]
    [InlineData("edit another row", true)]
    [InlineData("transpose", false)]
    [InlineData("chords", false)]
    [InlineData("edit another row", false)]
    public async Task DeckOnAir_KeepsItsSlideWhenATextChanges(string what, bool black)
    {
        using var folder = TempSettingsFolder.Create();
        string deck = Path.Combine(folder.Root, "service.pptx");
        File.WriteAllText(deck, "slides");
        string text = Path.Combine(folder.Root, "notice.txt");
        File.WriteAllText(text, "old");
        var show = new RecordingPowerPointSlideShowControl { ActualSlide = 1 };
        var renderer = new FixedSlideCountPowerPointRenderService(3);
        var settings = TempSettingsFolder.CreateDetachedSettings();
        using var sut = CreateSut(seedSampleQueue: false, settings: settings, powerPointSlideShow: show,
            powerPoint: new PowerPointPreviewViewModel(renderer, _ => Frozen()), outputPowerPoint: new PowerPointPreviewViewModel(renderer, _ => Frozen()));
        sut.LoadQueue([new LiveQueueItem("deck", "Service", LiveItemKinds.PowerPoint) { ContentPath = deck },
            new LiveQueueItem("t", "notice.txt", LiveItemKinds.Notice) { ContentPath = text, Lyrics = "old" }]);
        await sut.GoLiveCommand.ExecuteAsync(null);
        await sut.GoToOutputSlideCommand.ExecuteAsync(3);
        sut.SelectedItem = sut.Queue[1];
        if (black) await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
        int starts = show.StartRequests.Count;

        var chords = Axicultus.Wpf.Settings.AxicultusSettingKeys.LyricsMonitorShowNotations;
        if (what == "chords") settings.Set(chords, !settings.Get(chords));
        else if (what == "transpose") sut.TransposeLiveUpCommand.Execute(null);
        else sut.UpdateSelectedTextQueueItem(null, "changed").Should().BeTrue();

        sut.Session.Current.PptSlideNumber.Should().Be(3);
        if (black) await sut.ToggleOutputBlackCommand.ExecuteAsync(null);
        sut.Session.Current.PptSlideNumber.Should().Be(3);
        show.StartRequests.Should().HaveCount(starts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TextFileRow_ShorterThanThePageOnAir_AStepShowsAPageOfTheFile(bool card)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowOnAir(folder, "1\n\n2\n\n3\n\n4\n\n5");
        using var _s = sut;
        sut.GoToOutputLyricsPageCommand.Execute(4);
        OnAir(sut).Should().Be("5");
        File.WriteAllText(file, "a\n\nb");

        // (Next is off on the last page; Previous is what the operator can press)
        if (card) sut.GoToOutputLyricsPageCommand.Execute(1);
        else await sut.PreviousOutputSlideCommand.ExecuteAsync(null);

        OnAir(sut).Should().Be("b");
        if (card) return;
        await sut.PreviousOutputSlideCommand.ExecuteAsync(null);
        OnAir(sut).Should().Be("a");
    }

    // A program that writes a file empties it first; the step in between must not take that.
    [Theory]
    [InlineData("next")]
    [InlineData("card")]
    [InlineData("rotation")]
    public async Task TextFileRow_EmptyForAMoment_AStepKeepsTheTextAndTheNextOneWorks(string step)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowOnAir(folder, "1\n\n2\n\n3\n\n4");
        using var _s = sut;
        File.WriteAllText(file, "");
        await Step(1);
        OnAir(sut).Should().Be("2");
        sut.Queue[1].Lyrics.Should().Be("1\n\n2\n\n3\n\n4");

        File.WriteAllText(file, "a\n\nb\n\nc");
        await Step(2);
        OnAir(sut).Should().Be("c");

        async Task Step(int page)
        {
            if (step == "rotation") { sut.AdvanceAutoRotation(); return; }
            if (step == "card") { sut.GoToOutputLyricsPageCommand.Execute(page); return; }
            sut.NextOutputSlideCommand.CanExecute(null).Should().BeTrue();
            await sut.NextOutputSlideCommand.ExecuteAsync(null);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // edited here first
    public async Task TextFileRow_WrittenOutsideWhileOnAir_ItsFormatStillReachesTheOutput(bool editedHere)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowOnAir(folder, "1\n\n2");
        using var _s = sut;
        if (editedHere) sut.UpdateSelectedTextQueueItem(null, "x\n\ny").Should().BeTrue();
        File.WriteAllText(file, "a\n\nb");
        if (editedHere) sut.ShowWorshipSelectionPreview();

        sut.SetSelectedItemTextColor("#FFFF0000");
        sut.Session.Current.OverrideTextColorArgb.Should().Be(unchecked((int)0xFFFF0000));
        sut.SetSelectedItemTextColor("#FF00FF00");
        sut.Session.Current.OverrideTextColorArgb.Should().Be(unchecked((int)0xFF00FF00));
    }

    // The LIVE mark is a binding on LiveRow: it must name the row on air whenever it is told.
    [Theory]
    [InlineData("pick the other row of the file")]
    [InlineData("next slide")]
    [InlineData("edit the other row of the file")]
    public async Task TextFileRow_TwiceInTheList_TheMarkStaysOnTheRowOnAir(string then)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowTwice(folder, "1\n\n2");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[2];
        await sut.GoLiveCommand.ExecuteAsync(null);
        var mark = sut.LiveRow;
        mark.Should().BeSameAs(sut.Queue[2]);
        sut.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(sut.LiveRow)) mark = sut.LiveRow; };
        sut.SelectedItem = sut.Queue[1];
        if (then != "edit the other row of the file") File.WriteAllText(file, "a\n\nb");

        if (then == "next slide") await sut.NextOutputSlideCommand.ExecuteAsync(null);
        else sut.SelectedItem = sut.Queue[0];
        if (then == "edit the other row of the file") sut.UpdateSelectedTextQueueItem(null, "a\n\nb").Should().BeTrue();

        sut.Queue.IndexOf(mark!).Should().Be(2);
        sut.Queue.Select(row => row.Lyrics).Should().Equal("a\n\nb", "other", "a\n\nb");
    }

    // The two assignments of WorshipListPanel.QueueList_PreviewMouseRightButtonDown.
    [Fact]
    public void TextFileRow_WrittenOutside_RightClickedInAListControl() => StaHelper.RunOnSta(() =>
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = TextRowBetween(folder, "old").GetAwaiter().GetResult();
        using var _s = sut;
        var list = BoundList(sut);
        var item = sut.Queue[1];
        File.WriteAllText(file, "new");

        list.SelectedItem = item;
        sut.SelectedItem = item;

        sut.SelectedItem.Should().BeSameAs(sut.Queue[1]);
        list.SelectedIndex.Should().Be(1);
        Bodies(sut.PreviewLyricsPages).Should().Equal("new");
    });

    [Fact]
    public void TextFileRow_WrittenOutside_TwoSelectedRowsStaySelected() => StaHelper.RunOnSta(() =>
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = TextRowBetween(folder, "old").GetAwaiter().GetResult();
        using var _s = sut;
        var list = BoundList(sut);
        list.SelectedIndex = 1;
        list.SelectedItems.Add(sut.Queue[2]);
        File.WriteAllText(file, "new");

        sut.ShowWorshipSelectionPreview();

        sut.Queue[1].Lyrics.Should().Be("new");
        list.SelectedItems.Cast<LiveQueueItem>().Should().Equal(sut.Queue[1], sut.Queue[2]);
    });

    [Theory]
    [InlineData("old")]
    [InlineData("1\n\n2")]
    public async Task TextFileRow_RepeatOneRotation_ShowsAFileOfOnePage(string before)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowOnAir(folder, before);
        using var _s = sut;
        sut.AutoRotateModeInput = Axicultus.Wpf.Settings.AutoRotateMode.OneRepeat;
        File.WriteAllText(file, "new");

        sut.AdvanceAutoRotation();

        OnAir(sut).Should().Be("new");
        Bodies(sut.OutputLyricsPages).Should().Equal("new");
    }

    // The read is on the UI thread, and a network folder can be slow.
    [Theory]
    [InlineData("next", false)]
    [InlineData("previous", false)]
    [InlineData("card", false)]
    [InlineData("rotation", false)]
    [InlineData("next", true)]
    public async Task TextFileRow_AStepReadsItsFileOnce(string step, bool black)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowOnAir(folder, "1\n\n2\n\n3");
        using var _s = sut;
        sut.GoToOutputLyricsPageCommand.Execute(1);
        if (black) sut.Session.SetBlackout(true);
        File.WriteAllText(file, "a\n\nb\n\nc");

        int before = MainViewModel.TextFileReads;
        if (step == "rotation") sut.AdvanceAutoRotation();
        else if (step == "card") sut.GoToOutputLyricsPageCommand.Execute(2);
        else (step == "next" ? sut.NextOutputSlideCommand : sut.PreviousOutputSlideCommand).Execute(null);
        int reads = MainViewModel.TextFileReads - before;

        if (black) sut.Session.Restore();
        OnAir(sut).Should().Be(step == "previous" ? "a" : "c");
        reads.Should().Be(1);
    }

    // The other ways to a row on the output: the row itself and the output's cards take the file too.
    [Theory]
    [InlineData("first")]
    [InlineData("last")]
    [InlineData("next non-rotating")]
    public async Task TextFileRow_WrittenOutside_JumpsOpenTheFileAsItIs(string jump)
    {
        using var folder = TempSettingsFolder.Create();
        var (_, sut) = await TextRowBetween(folder, "between");
        using var _s = sut;
        int target = jump == "first" ? 0 : 2;
        sut.SelectedItem = sut.Queue[jump == "first" ? 2 : 0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        if (jump == "next non-rotating") File.WriteAllText(sut.Queue[1].ContentPath!, "between\n\nnow two pages: it rotates");
        else File.WriteAllText(sut.Queue[target].ContentPath!, "new\n\nsecond");

        await (jump switch
        {
            "first" => sut.FirstOutputItemCommand,
            "last" => sut.LastOutputItemCommand,
            _ => sut.JumpToNextNonRotateOutputItemCommand,
        }).ExecuteAsync(null);

        OnAir(sut).Should().Be(jump == "next non-rotating" ? "after" : "new");
        if (jump == "next non-rotating") return;
        sut.Queue[target].Lyrics.Should().Be("new\n\nsecond");
        Bodies(sut.OutputLyricsPages).Should().Equal("new", "second");
    }

    // With the output off, the panel's page stays within the file.
    [Fact]
    public async Task TextFileRow_ShorterWhileInTheOutputPanel_ThePanelShowsAPageOfTheFile()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "1\n\n2\n\n3");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        sut.CopyPreviewToOutputCommand.Execute(null);
        sut.GoToOutputLyricsPageCommand.Execute(2);
        File.WriteAllText(file, "a\n\nb");

        sut.ShowWorshipSelectionPreview();

        sut.OutputLyricsText.Should().Be("b");
        sut.OutputLyricsPages.Single(page => page.IsCurrent).PageIndex.Should().Be(1);
        sut.OutputItem!.LyricsPageIndex.Should().Be(1);
    }

    [Fact]
    public async Task TextFileRow_WrittenOutside_TheEditorAndThePreviewOpenTheFileAsItIs()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "old");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        File.WriteAllText(file, "new");

        sut.OpenEditText(sut.SelectedItem!).Should().Be("new");

        Bodies(sut.PreviewLyricsPages).Should().Equal("new");
    }

    [Fact]
    public async Task TextFileRow_WrittenOutside_TheRecoveryKeepsTheNewText()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "old");
        using var _s = sut;
        Axicultus.Wpf.Captions.MainViewModelCaptionHost.RecoveryRow(sut.Queue[1]);
        File.WriteAllText(file, "new");
        sut.SelectedItem = sut.Queue[1];

        Axicultus.Wpf.Captions.MainViewModelCaptionHost.FromRecovery(Axicultus.Wpf.Captions.MainViewModelCaptionHost.ToRecovery(sut.Queue[1]))
            .Lyrics.Should().Be("new");
    }

    // The preview took the new text already; the audience has not seen it.
    [Theory]
    [InlineData("notice.txt")]
    [InlineData("notice.esi")]
    public async Task TextFileRow_OfOnePagePickedAfterAChange_TheRepeatOneRotationShowsIt(string name)
    {
        using var folder = TempSettingsFolder.Create();
        string Content(string text) => name.EndsWith(".esi") ? EsiHead + "[1]\r\n" + text + EsiTail("") : text;
        var (file, sut) = await TextRowBetween(folder, Content("old"), name);
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.AutoRotateModeInput = Axicultus.Wpf.Settings.AutoRotateMode.OneRepeat;
        File.WriteAllText(file, Content("new"));
        sut.SelectedItem = sut.Queue[0];
        sut.SelectedItem = sut.Queue[1];
        OnAir(sut).Should().Contain("old");

        sut.AdvanceAutoRotation();

        OnAir(sut).Should().Contain("new");
        Bodies(sut.OutputLyricsPages).Should().ContainSingle().Which.Should().Contain("new");
    }

    [Theory]
    [InlineData("send")]
    [InlineData("pick")]
    public async Task TextFileRow_SentOrPickedWhileItsFileIsEmpty_NextWorksOnceTheFileIsWhole(string how)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowOnAir(folder, "1\n\n2\n\n3");
        using var _s = sut;
        File.WriteAllText(file, "");
        if (how == "send") await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[0];
        sut.SelectedItem = sut.Queue[1];
        if (how == "send")
        {
            OnAir(sut).Should().Be("notice.txt");
            await sut.NextOutputSlideCommand.ExecuteAsync(null); // (still empty: the screen stays)
            OnAir(sut).Should().Be("notice.txt");
        }
        File.WriteAllText(file, "1\n\n2\n\n3");

        sut.NextOutputSlideCommand.CanExecute(null).Should().BeTrue();
        await sut.NextOutputSlideCommand.ExecuteAsync(null);

        OnAir(sut).Should().Be("2");
        Bodies(sut.OutputLyricsPages).Should().Equal("1", "2", "3");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task TextFileRow_ShorterThanThePageInTheOutputPanel_PreviousShowsTheLastPage(int page)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "1\n\n2\n\n3\n\n4\n\n5");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        sut.CopyPreviewToOutputCommand.Execute(null);
        sut.GoToOutputLyricsPageCommand.Execute(page);
        File.WriteAllText(file, "a\n\nb");

        await sut.PreviousOutputSlideCommand.ExecuteAsync(null);

        sut.OutputLyricsText.Should().Be("b");
    }

    // "next item" with the output off puts the row itself in the output panel.
    [Fact]
    public async Task TextFileRow_InTheOutputPanelAsItself_ThePanelTakesTheFileWhenTheRowIsPicked()
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "old");
        using var _s = sut;
        sut.CopyPreviewToOutputCommand.Execute(null);
        await sut.NextOutputItemCommand.ExecuteAsync(null);
        sut.OutputLyricsText.Should().Be("old");
        File.WriteAllText(file, "new");
        var told = new List<string?>();
        sut.SelectedItem = sut.Queue[0];
        sut.SelectedItem = sut.Queue[1];
        sut.OutputLyricsText.Should().Be("new");

        File.WriteAllText(file, "newer");
        sut.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        sut.ShowWorshipSelectionPreview();
        told.Should().Contain(nameof(sut.PreviewPanelItem), "the sample picture is drawn again on it");
    }

    [Fact]
    public async Task TextFileRow_EditedOnAnotherPage_ThePreviewStartsAtTheFirst()
    {
        using var folder = TempSettingsFolder.Create();
        var (_, sut) = await TextRowBetween(folder, "1\n\n2");
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        sut.LyricsPageIndex = 1;
        sut.UpdateSelectedTextQueueItem(null, "a\n\nb").Should().BeTrue();
        sut.LyricsPageIndex.Should().Be(0);
    }

    // Another program (a virus scanner, a backup) holds the file right after the save. Here the saved file takes a deny of
    // reading from its folder, which is the same to the reader and does not depend on time.
    [Theory]
    [InlineData("notice.txt")]
    [InlineData("notice.esi")]
    public async Task TextFileRow_SavedButNotReadableAfterwards_TheRowTakesWhatWasWritten(string name)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, name.EndsWith(".esi") ? EsiHead + "[1]\r\nold" + EsiTail("") : "old", name);
        using var _s = sut;
        sut.SelectedItem = sut.Queue[1];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[1];
        var info = new DirectoryInfo(folder.Root);
        var access = info.GetAccessControl();
        var deny = new System.Security.AccessControl.FileSystemAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User!,
            System.Security.AccessControl.FileSystemRights.ReadData, System.Security.AccessControl.InheritanceFlags.ObjectInherit,
            System.Security.AccessControl.PropagationFlags.InheritOnly, System.Security.AccessControl.AccessControlType.Deny);
        var own = new FileInfo(file).GetAccessControl();
        own.SetAccessRuleProtection(isProtected: true, preserveInheritance: true);
        new FileInfo(file).SetAccessControl(own); // (the file as it is now stays readable)
        access.AddAccessRule(deny);
        info.SetAccessControl(access);
        try
        {
            sut.UpdateSelectedTextQueueItem(null, "[1]\nnew").Should().BeTrue(sut.StatusText);
            new Action(() => File.ReadAllText(file)).Should().Throw<UnauthorizedAccessException>();

            sut.Queue[1].Lyrics.Should().Be(name.EndsWith(".esi") ? "new" : "[1]\nnew", "as a read of the file gives it");
            OnAir(sut).Should().Contain("new");
        }
        finally
        {
            access.RemoveAccessRule(deny);
            info.SetAccessControl(access);
        }
    }

    // A clip on the air must not be sent, and so started, again because the text of another row changed. (Its snapshot differs
    // when the title of the next row does; the same snapshot is not sent twice anyway.)
    [Fact]
    public async Task MediaOnAir_IsNotSentAgainWhenTheNextRowIsEdited()
    {
        using var folder = TempSettingsFolder.Create();
        var clip = Path.Combine(folder.Root, "clip.mp4");
        File.WriteAllText(clip, "clip");
        using var sut = CreateSut(seedSampleQueue: false);
        sut.LoadQueue([new LiveQueueItem("clip", "clip", LiveItemKinds.Media) { ContentPath = clip },
            new LiveQueueItem("n", "old", LiveItemKinds.Notice) { Lyrics = "old" }]);
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.LiveRow.Should().BeSameAs(sut.Queue[0]);
        sut.SelectedItem = sut.Queue[1];
        int sent = 0;
        sut.Session.SessionChanged += (_, _) => sent++;

        sut.UpdateSelectedTextQueueItem("new", "new").Should().BeTrue();

        sent.Should().Be(0);
    }

    // The text whose bytes the case names, or a part of it, and how it is read.
    [Theory]
    [MemberData(nameof(TextFileBytes))]
    public async Task TextFileRow_IsReadInItsEncoding(string name, byte[] bytes, string expected)
    {
        using var folder = TempSettingsFolder.Create();
        var (file, sut) = await TextRowBetween(folder, "old");
        using var _s = sut;
        File.WriteAllBytes(file, bytes);
        sut.SelectedItem = sut.Queue[1];
        sut.Queue[1].Lyrics.Should().Be(expected, name);
    }

    public static TheoryData<string, byte[], string> TextFileBytes()
    {
        var korean = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(949)!;
        var utf8 = new System.Text.UTF8Encoding(false);
        const string Text = "\uC8FC\uB2D8\uC758 \uC740\uD61C\uAC00 \uD568\uAED8";
        return new()
        {
            { "UTF-8", utf8.GetBytes(Text), Text },
            { "UTF-8 cut in its last character", utf8.GetBytes(Text)[..^1], Text[..^1] + "\uFFFD" },
            { "UTF-8 of two syllables cut in the second: as likely a short 949 file, so it is read as one", utf8.GetBytes("\uCC2C\uC591")[..^2], korean.GetString(utf8.GetBytes("\uCC2C\uC591")[..^2]) },
            { "UTF-8 with one bad byte", [.. utf8.GetBytes(Text), 0xA0, .. utf8.GetBytes(Text)], Text + "\uFFFD" + Text },
            { "UTF-8 with a real replacement character", utf8.GetBytes(Text + "\uFFFD"), Text + "\uFFFD" },
            { "949", korean.GetBytes(Text), Text },
            { "949 with a bad last byte", [.. korean.GetBytes(Text), 0xB1], Text + "?" },
            { "UTF-16 with its mark", [.. System.Text.Encoding.Unicode.GetPreamble(), .. System.Text.Encoding.Unicode.GetBytes(Text + "\uFFFD")], Text + "\uFFFD" },
            { "UTF-16 big-endian with its mark", [.. System.Text.Encoding.BigEndianUnicode.GetPreamble(), .. System.Text.Encoding.BigEndianUnicode.GetBytes("caf\u00E9")], "caf\u00E9" },
            { "949 whose bytes form a UTF-8 character", korean.GetBytes("\uAE30\uB3C4"), "\uAE30\uB3C4" },
            { "949 whose bytes are all valid UTF-8", korean.GetBytes("\uD654\uD658"), "\uD654\uD658" },
            { "UTF-8 with accents only", utf8.GetBytes("caf\u00E9 25\u00B0"), "caf\u00E9 25\u00B0" },
            { "UTF-8 with a multiplication sign", utf8.GetBytes("3 \u00D7 4"), "3 \u00D7 4" },
            { "UTF-8 with a multiplication sign between digits", utf8.GetBytes("1920\u00D71080"), "1920\u00D71080" },
            { "UTF-8 of a Cyrillic word in capitals", utf8.GetBytes("\u041C\u0418\u0420"), "\u041C\u0418\u0420" },
            { "UTF-8 with an accented capital as a word", utf8.GetBytes("\u00C0 la carte"), "\u00C0 la carte" },
            { "empty", [], "" },
        };
    }
}
