using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a120: the edited text of a text file row is written to its .txt file, where both apps read it at every start.
public partial class MainViewModelTests
{
    // A list file with one text file row (no format), and a start of the app that reads everything from disk.
    private static async Task<(string TextFile, Func<Task<MainViewModel>> Start)> TextFileList(
        TempSettingsFolder folder, byte[] file, int rows = 1)
    {
        var (_, lists) = SharedListFolder(folder);
        Directory.CreateDirectory(lists);
        var textFile = Path.Combine(folder.Root, "■제목.txt");
        await File.WriteAllBytesAsync(textFile, file);
        var entries = new ServiceListEntry[rows];
        Array.Fill(entries, new ServiceListEntry("T1", textFile, "", ""));
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, null, "", entries).Save(Path.Combine(lists, "성탄.json"));
        return (textFile, async () =>
        {
            var settings = folder.CreateSettings();
            var sut = CreateSut(seedSampleQueue: false, settings: settings,
                worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
            await sut.LoadWorshipListAsync("성탄");
            sut.SelectedItem = sut.Queue[0];
            return sut;
        });
    }

    private static byte[] Utf8(string text, bool mark = true) => [.. mark ? Encoding.UTF8.Preamble : default, .. Encoding.UTF8.GetBytes(text)];

    private static void NoTempFilesIn(TempSettingsFolder folder) => Directory.GetFiles(folder.Root, "*.tmp").Should().BeEmpty();

    [Theory]
    [InlineData("")] // the file of the report: a byte order mark and nothing else
    [InlineData("옛 글")]
    public async Task TextFileRow_EditedTextIsInItsFileAndThereAfterARestart(string before)
    {
        using var folder = TempSettingsFolder.Create();
        var (textFile, start) = await TextFileList(folder, Utf8(before));
        using (var first = await start())
        {
            first.UpdateSelectedTextQueueItem("other title", "1. 첫 곡 E\r\n2. 둘째 곡 C", before).Should().BeTrue();
            first.Queue[0].Lyrics.Should().Be("1. 첫 곡 E\n2. 둘째 곡 C");
            first.Queue[0].Title.Should().Be("■제목.txt", "the row is named by its file");
            (await first.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        }

        using var second = await start();
        second.Queue[0].Lyrics.Should().Be("1. 첫 곡 E\n2. 둘째 곡 C");
        (await File.ReadAllBytesAsync(textFile)).Should().Equal(Utf8("1. 첫 곡 E\r\n2. 둘째 곡 C"));
        NoTempFilesIn(folder);
    }

    [Fact]
    public async Task TextFileRow_OldKoreanCodePageIsWrittenAsBothAppsReadIt()
    {
        using var folder = TempSettingsFolder.Create();
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var old = Encoding.GetEncoding(949).GetBytes("옛 글");
        var (textFile, start) = await TextFileList(folder, old);
        using var sut = await start();
        MainViewModel.EditTextOf(sut.Queue[0]).Should().Be("옛 글");

        sut.UpdateSelectedTextQueueItem(null, "옛 글", "옛 글").Should().BeTrue();
        (await File.ReadAllBytesAsync(textFile)).Should().Equal(old, "nothing was edited");

        sut.UpdateSelectedTextQueueItem(null, "새 글 ♪", "옛 글").Should().BeTrue();
        (await File.ReadAllBytesAsync(textFile)).Should().Equal(Utf8("새 글 ♪"));
    }

    [Fact]
    public async Task TextFileRow_CanBeEmptiedAndEveryRowOfTheFileFollows()
    {
        using var folder = TempSettingsFolder.Create();
        var (textFile, start) = await TextFileList(folder, Utf8("옛 글"), rows: 2);
        using var sut = await start();

        sut.UpdateSelectedTextQueueItem(null, "", "옛 글").Should().BeTrue();

        sut.Queue.Should().HaveCount(2).And.OnlyContain(row => row.Lyrics == "");
        sut.SelectedItem.Should().BeSameAs(sut.Queue[0]);
        (await File.ReadAllBytesAsync(textFile)).Should().Equal(Utf8(""));
    }

    [Theory]
    [InlineData("read-only")]
    [InlineData("open elsewhere")]
    [InlineData("gone")]
    [InlineData("changed")]
    public async Task TextFileRow_AnEditThatCannotBeWrittenIsToldAndNotShownAsSaved(string why)
    {
        using var folder = TempSettingsFolder.Create();
        var (textFile, start) = await TextFileList(folder, Utf8("옛 글"));
        using var sut = await start();
        var row = sut.Queue[0];
        FileStream? held = null;
        if (why == "read-only") File.SetAttributes(textFile, FileAttributes.ReadOnly);
        if (why == "open elsewhere") held = new FileStream(textFile, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (why == "gone") File.Delete(textFile);
        if (why == "changed") await File.WriteAllTextAsync(textFile, "Axicultuss에서 고친 글");
        try
        {
            sut.UpdateSelectedTextQueueItem(null, "새 글", "옛 글").Should().BeFalse();
        }
        finally
        {
            held?.Dispose();
            if (why == "read-only") File.SetAttributes(textFile, FileAttributes.Normal);
        }

        sut.Queue[0].Should().BeSameAs(row);
        sut.WorshipListHasUnsavedChanges.Should().BeFalse();
        sut.StatusText.Should().Contain(textFile).And.Contain("저장하지 못했습니다");
        if (why == "gone") File.Exists(textFile).Should().BeFalse();
        else (await File.ReadAllTextAsync(textFile)).Should().Be(why == "changed" ? "Axicultuss에서 고친 글" : "옛 글");
        NoTempFilesIn(folder);
    }

    [Fact]
    public async Task TextFileRow_OnAirShowsTheEditedText()
    {
        using var folder = TempSettingsFolder.Create();
        var (_, start) = await TextFileList(folder, Utf8("옛 글"));
        using var sut = await start();
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.Session.Current.CurrentItemBodyText.Should().Be("옛 글");

        sut.UpdateSelectedTextQueueItem(null, "새 글", "옛 글").Should().BeTrue();

        sut.Session.Current.CurrentItemBodyText.Should().Be("새 글");
    }

    [Theory]
    [InlineData(".docx")]
    [InlineData(".esi")]
    public async Task ARowOfAnotherFileIsNeverWrittenAsText(string extension)
    {
        using var folder = TempSettingsFolder.Create();
        var file = Path.Combine(folder.Root, "row" + extension);
        await File.WriteAllTextAsync(file, "as it was");
        using var sut = CreateSut(seedSampleQueue: false);
        sut.LoadQueue([new LiveQueueItem("esw:X:" + file, "row", LiveItemKinds.Notice) { ContentPath = file, Lyrics = "old" }]);
        sut.SelectedItem = sut.Queue[0];

        sut.UpdateSelectedTextQueueItem("row", "new").Should().BeTrue();

        (await File.ReadAllTextAsync(file)).Should().Be("as it was");
    }

    [Fact]
    public async Task TextFileRow_EditedFormatIsThereAfterARestart()
    {
        using var folder = TempSettingsFolder.Create();
        var (_, start) = await TextFileList(folder, Utf8("글"));
        using (var first = await start())
        {
            first.SetSelectedItemTextColorCommand.Execute("#FF112233");
            (await first.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        }

        using var second = await start();
        second.SelectedItemTextColorHex.Should().Be("#FF112233");
    }
}
