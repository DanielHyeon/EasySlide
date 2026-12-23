using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a065: long text flows over more slides as it does in FrmMain (gfSlides.BuildSlides, GetOneScreen), never squeezed
// onto one: info-screen and Word rows, and songs that came without a layout.
public partial class MainViewModelTests
{
    private static readonly string LongParagraph = string.Join("\n", Enumerable.Range(1, 60).Select(i => $"줄 {i}"));

    [Fact]
    public async Task Paging_ALongInfoScreenRowFlowsOverSlides_ABlankLineEndsAScreen_AndTheOutputHasTheSamePages()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        using var sut = CreateSut(settings: settings, seedSampleQueue: false);

        sut.AddTextItem(LongParagraph + "\n\n아멘").Should().NotBeNull();

        sut.PreviewLyricsPages.Count.Should().BeGreaterThan(2, "60 lines do not fit one slide");
        sut.PreviewLyricsPages[^1].BodyText.Should().Be("아멘", "a blank line ends a screen");
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        sut.OutputLyricsPages.Count.Should().Be(sut.PreviewLyricsPages.Count);
        sut.Session.Current.CurrentItemBodyText.Should().Be(sut.PreviewLyricsPages[0].BodyText);
        await sut.NextOutputSlideCommand.ExecuteAsync(null);
        sut.Session.Current.CurrentItemBodyText.Should().Be(sut.PreviewLyricsPages[1].BodyText);
    }

    [Fact]
    public async Task Paging_AnInfoScreenRowOfAWorshipListShowsItsFileText_AndFlowsOverSlides()
    {
        // FrmMain loads an I row's .esi file (gfFileHelpers.LoadInfoFile); the row showed only its file name before.
        using var temp = TempSettingsFolder.Create();
        var esi = Path.Combine(temp.Root, "광고.esi");
        File.WriteAllText(esi, $"<EasiSlides><Item><Contents>[1]\n{LongParagraph}\n\n아멘</Contents><FormatData /></Item></EasiSlides>");
        using var sut = CreateSut(settings: temp.CreateSettings(), worshipLists: new InMemoryWorshipListStore(), seedSampleQueue: false);
        string xml = $"<EasiSlides><ListItem><Item><ItemID>I1</ItemID><Title1>{esi}</Title1><Folder /></Item></ListItem></EasiSlides>";

        await sut.OpenLegacySessionAsync("광고 순서", xml, importCopy: true);

        var row = sut.Queue.Single();
        row.Lyrics.Should().Be(LongParagraph + "\n\n아멘");
        sut.SelectedItem = row;
        sut.PreviewLyricsPages.Count.Should().BeGreaterThan(2);
        sut.PreviewLyricsPages[^1].BodyText.Should().Be("아멘");
    }

    [Fact]
    public async Task Paging_ATextRowOfASavedListReadsItsFileWhenTheListOpens_AndThePreviewAndTheOutputPageIt()
    {
        // The real lists are JSON since 2026-11-21: their text rows are Notice rows with a ContentPath to a .txt file.
        // FrmMain reads the file each time; the saved copy is used only when the file is gone.
        using var temp = TempSettingsFolder.Create();
        var txt = Path.Combine(temp.Root, "공지사항.txt");
        File.WriteAllText(txt, LongParagraph + "\n\n아멘");
        var esi = Path.Combine(temp.Root, "광고.esi");
        File.WriteAllText(esi, "<EasiSlides><Item><Contents>광고 1\n\n광고 2</Contents><FormatData /></Item></EasiSlides>");
        var gone = Path.Combine(temp.Root, "없는 파일.txt");
        var store = new InMemoryWorshipListStore();
        await store.SaveAsync("주일예배",
        [
            new LiveQueueItem($"esw:T:{txt}", "공지사항", LiveItemKinds.Notice) { ContentPath = txt, Lyrics = "지난주 공지" },
            new LiveQueueItem($"esw:I:{esi}", "광고", LiveItemKinds.Notice) { ContentPath = esi, Lyrics = "광고" },
            new LiveQueueItem($"esw:T:{gone}", "없는 파일", LiveItemKinds.Notice) { ContentPath = gone, Lyrics = "저장된 글" },
        ]);
        using var sut = CreateSut(settings: temp.CreateSettings(), worshipLists: store, seedSampleQueue: false);

        await sut.LoadWorshipListAsync("주일예배");

        sut.Queue.Select(row => row.Lyrics).Should().Equal(LongParagraph + "\n\n아멘", "광고 1\n\n광고 2", "저장된 글");
        sut.SelectedItem = sut.Queue[0];
        int pages = sut.PreviewLyricsPages.Count;
        pages.Should().Be(2, "a text file keeps its paragraph whole by default (Fit Text File Paragraphs)");
        sut.PreviewLyricsPages[0].BodyText.Should().Be(LongParagraph);
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        sut.OutputLyricsPages.Should().HaveCount(pages);
        sut.SelectedItem = sut.Queue[1];
        sut.PreviewLyricsPages.Select(page => page.BodyText).Should().Equal("광고 1", "광고 2");
    }

    [Fact]
    public Task Paging_AWordRowOfAnEswListReadsItsDocumentWhenPreviewed_NeverAtLoad_AndOnlyOnce()
        // On a dispatcher, as in the app: the selection's own load and this call wait on one read, and resume in turn.
        => StaHelper.RunOnStaAsync(async () =>
        {
            // FrmMain reads a W row through Word (GetOfficeDocContents). Word is slow, so the row reads it when it is
            // first previewed or sent, not when the list opens.
            using var temp = TempSettingsFolder.Create();
            var doc = Path.Combine(temp.Root, "설교.docx");
            File.WriteAllText(doc, "not a real document: the extractor is a fake");
            var extractor = new CountingExtractor(LongParagraph);
            var store = new InMemoryWorshipListStore();
            using var sut = CreateSut(settings: temp.CreateSettings(), worshipLists: store, seedSampleQueue: false);
            sut.DocumentTextExtractor = extractor;
            string xml = "<EasiSlides><ListItem>"
                + "<Item><ItemID>T1</ItemID><Title1>없음.txt</Title1><Folder /></Item>"
                + $"<Item><ItemID>W1</ItemID><Title1>{doc}</Title1><Folder /></Item></ListItem></EasiSlides>";

            await sut.OpenLegacySessionAsync("설교 순서", xml, importCopy: true);
            extractor.Calls.Should().Be(0, "the list opens without starting Word");
            (await sut.SavePendingWorshipListChangesAsync()).Should().BeTrue();
            sut.HasPendingWorshipListSave.Should().BeFalse();

            var row = sut.Queue[1];
            row.Kind.Should().Be(LiveItemKinds.Notice);
            sut.SelectedItem = row;
            await sut.ApplySelectedItemContentAsync(row);

            extractor.Calls.Should().Be(1);
            sut.Queue[1].Lyrics.Should().Be(LongParagraph);
            sut.SelectedItem.Should().BeSameAs(sut.Queue[1]);
            sut.PreviewLyricsPages.Count.Should().BeGreaterThan(1, "the document pages as any notice");
            sut.HasPendingWorshipListSave.Should().BeFalse("reading the document is not an edit of the list");
            await sut.PreviewToLiveCommand.ExecuteAsync(null);
            sut.OutputLyricsPages.Should().HaveCount(sut.PreviewLyricsPages.Count);
            extractor.Calls.Should().Be(1, "a document is read once");
    
        });

    [Fact]
    public async Task Paging_ATextRowReadsAVerticalTabAsANewLine_AsFrmMainDoes()
    {
        using var temp = TempSettingsFolder.Create();
        var txt = Path.Combine(temp.Root, "광고.txt");
        File.WriteAllText(txt, "첫 줄\v둘째 줄\r\n셋째 줄");
        using var sut = CreateSut(settings: temp.CreateSettings(), worshipLists: new InMemoryWorshipListStore(), seedSampleQueue: false);

        await sut.OpenLegacySessionAsync("광고 순서", $"<EasiSlides><ListItem><Item><ItemID>T1</ItemID><Title1>{txt}</Title1><Folder /></Item></ListItem></EasiSlides>", importCopy: true);

        sut.Queue.Single().Lyrics.Should().Be("첫 줄\n둘째 줄\n셋째 줄");
    }

    private sealed class CountingExtractor(string text) : IDocumentTextExtractor
    {
        public int Calls { get; private set; }

        public string ExtractText(string path)
        {
            Calls++;
            return text;
        }
    }

    [Fact]
    public void Paging_AShortInfoScreenRowIsSplitOnlyAtItsBlankLine()
    {
        using var sut = CreateSut(seedSampleQueue: false);

        sut.AddTextItem("광고 1\n\n광고 2").Should().NotBeNull();

        sut.PreviewLyricsPages.Select(page => page.BodyText).Should().Equal("광고 1", "광고 2");
    }

    [Fact]
    public void Paging_AWordRowOfAWorshipListFlowsOverSlides()
    {
        using var sut = CreateSut(seedSampleQueue: false);
        var word = new LiveQueueItem(@"esw:W:C:\docs\sermon.docx", "sermon", LiveItemKinds.Notice) { Lyrics = LongParagraph };
        sut.LoadQueue([word]);
        sut.SelectedItem = word;

        sut.PreviewLyricsPages.Count.Should().BeGreaterThan(1);
        string.Join("\n", sut.PreviewLyricsPages.Select(page => page.BodyText)).Should().Be(LongParagraph, "no line is lost");
    }

    [Fact]
    public void Paging_FitTextFileParagraphsKeepsOnlyATextFileParagraphWhole()
    {
        // gfSlides.FitWholeLyricPage: the switch is for type T; an info screen flows over as lyrics do.
        using var sut = CreateSut(seedSampleQueue: false);

        sut.AddTextFileItem("creed.txt", LongParagraph);
        sut.PreviewLyricsPages.Should().HaveCount(1);
        sut.AddTextItem(LongParagraph);
        sut.PreviewLyricsPages.Count.Should().BeGreaterThan(1);
    }

    [Fact]
    public void Paging_ALineOfSpacesEndsATextFileParagraphOnlyWhileParagraphsAreKeptWhole_AsFrmMainDoes()
    {
        // gfSlides.FormatDisplayLyrics: a row of only spaces is made empty for type T with FitTextFileParagraphs alone.
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        using var sut = CreateSut(settings: settings, seedSampleQueue: false);

        sut.AddTextFileItem("creed.txt", "첫 문단\n  \n둘째 문단\n\n셋째 문단");
        sut.PreviewLyricsPages.Select(page => page.BodyText).Should().Equal("첫 문단", "둘째 문단", "셋째 문단");

        settings.Set(AxicultusSettingKeys.FitTextFileParagraphs, false).Succeeded.Should().BeTrue();
        sut.PreviewLyricsPages.Should().HaveCount(2, "the line of spaces is a line of the first screen now");
        sut.PreviewLyricsPages[0].BodyText.Should().StartWith("첫 문단").And.EndWith("둘째 문단");
        sut.PreviewLyricsPages[1].BodyText.Should().Be("셋째 문단");
    }

    [Fact]
    public void Paging_WithAutoTextOverflowOffAnInfoScreenRowKeepsOneScreenPerBlock()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        settings.Set(AxicultusSettingKeys.AutoTextOverflow, false).Succeeded.Should().BeTrue();
        using var sut = CreateSut(settings: settings, seedSampleQueue: false);

        sut.AddTextItem(LongParagraph + "\n\n아멘");

        sut.PreviewLyricsPages.Select(page => page.BodyText).Should().Equal(LongParagraph, "아멘");
    }

    [Fact]
    public async Task Paging_ASongWithoutALayoutFlowsOverSlides_AndIsDrawnByTheLayoutItWasPagedBy()
    {
        // A list saved before rows kept their layout reloads its songs without one (WorshipListStore).
        using var sut = CreateSut(seedSampleQueue: false);
        var song = new LiveQueueItem("song:old", "옛 곡", LiveItemKinds.Song) { Lyrics = "[1]\n" + LongParagraph };
        sut.LoadQueue([song]);
        sut.SelectedItem = song;

        sut.PreviewLyricsPages.Count.Should().BeGreaterThan(1);
        await sut.PreviewToLiveCommand.ExecuteAsync(null);
        sut.OutputLyricsPages.Count.Should().Be(sut.PreviewLyricsPages.Count);
        sut.Session.Current.CurrentItemBodyText.Should().Be(sut.PreviewLyricsPages[0].BodyText);
        sut.ProjectLyricsPage(song, 0).SongLayout.Should().NotBeNull("the page is drawn by the layout it was cut by");
    }

    [Fact]
    public void Paging_WithAutoTextOverflowOffASongWithoutALayoutKeepsOneScreenPerVerse()
    {
        using var temp = TempSettingsFolder.Create();
        var settings = temp.CreateSettings();
        settings.Set(AxicultusSettingKeys.AutoTextOverflow, false).Succeeded.Should().BeTrue();
        using var sut = CreateSut(settings: settings, seedSampleQueue: false);
        var song = new LiveQueueItem("song:old", "옛 곡", LiveItemKinds.Song) { Lyrics = "[1]\n" + LongParagraph };
        sut.LoadQueue([song]);
        sut.SelectedItem = song;

        sut.PreviewLyricsPages.Should().HaveCount(1);
    }

    [Fact]
    public void Paging_TheLeftPreviewAndTheOrderRowGiveTheSameSlides()
    {
        using var sut = CreateSut(seedSampleQueue: false);
        string text = LongParagraph + "\n\n아멘";

        sut.PreviewInfoScreenSource(new InfoScreenSelection("Notice", text, new NoticeOptions()));
        var previewed = sut.PreviewLyricsPages.Select(page => page.BodyText).ToList();
        sut.AddTextItem(text, new NoticeOptions());
        sut.ShowWorshipSelectionPreview();

        previewed.Count.Should().BeGreaterThan(2);
        sut.PreviewLyricsPages.Select(page => page.BodyText).Should().Equal(previewed);
    }
}
