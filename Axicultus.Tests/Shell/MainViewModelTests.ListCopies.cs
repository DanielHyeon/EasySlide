using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a034: the two save buttons of FrmManageItemLists (SaveToBtn, SaveTemplateBtn) in the list management window.
public partial class MainViewModelTests
{
    [Fact]
    public async Task ASavedListBecomesAPraiseBookOfItsSongs_AndAListWithoutSongsMakesNoBook()
    {
        using var temp = TempSettingsFolder.Create();
        var store = new WorshipListStore(Path.Combine(temp.Root, "lists"));
        var books = new PraiseBookStore(Path.Combine(temp.Root, "books"));
        using var sut = CreateSut(settings: temp.CreateSettings(), worshipLists: store, seedSampleQueue: false);
        sut.LoadQueue([
            new LiveQueueItem("song:7", "Second in the book", LiveItemKinds.Song) { Lyrics = "a" },
            new LiveQueueItem("text:1", "A notice", LiveItemKinds.Notice) { Lyrics = "b" },
            new LiveQueueItem("song:3", "Last in the book", LiveItemKinds.Song) { Lyrics = "c" }]);
        await sut.SaveWorshipListAsync("Sunday");
        sut.LoadQueue([new LiveQueueItem("text:2", "Only a notice", LiveItemKinds.Notice) { Lyrics = "d" }]);
        await sut.SaveWorshipListAsync("Notices");

        (await sut.SaveWorshipListAsPraiseBookAsync("Sunday", "Book", books)).Should().BeTrue(sut.StatusText);
        (await books.LoadAsync("Book")).Select(entry => (entry.Title, entry.SongId))
            .Should().Equal(("Second in the book", 7), ("Last in the book", 3));

        (await sut.SaveWorshipListAsPraiseBookAsync("Notices", "Empty", books)).Should().BeFalse();
        books.ListNames().Should().Equal("Book");
        sut.Queue.Should().ContainSingle("the current list is not touched");
    }

    [Fact]
    public async Task ASavedListsFormatBecomesATemplateBothAppsRead()
    {
        using var temp = TempSettingsFolder.Create();
        var store = new WorshipListStore(Path.Combine(temp.Root, "lists"));
        using var sut = CreateSut(settings: temp.CreateSettings(), worshipLists: store, seedSampleQueue: false);
        sut.LoadQueue([new LiveQueueItem("song:7", "A song", LiveItemKinds.Song) { Lyrics = "a" }]);
        await sut.SaveWorshipListAsync("Sunday");
        var (_, saved) = await store.LoadSessionAsync("Sunday");
        saved.Should().NotBeNullOrEmpty();
        var path = Path.Combine(temp.Root, "templates", "Sunday.est");

        (await sut.SaveWorshipListAsTemplateAsync("Sunday", path)).Should().BeTrue(sut.StatusText);

        IndividualFormatTemplateFile.LoadFormatData(path).Should().Be(saved);
    }
}
