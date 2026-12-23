using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Data;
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
        // Song 9 is in the list and not in the database (deleted since): the book takes the songs the database has.
        var songs = new StubSongDetailRepository(new Dictionary<int, SongDetail>
        {
            [7] = SampleSongDetail(7, "Second in the book", "a"),
            [3] = SampleSongDetail(3, "Last in the book", "c"),
        });
        using var sut = CreateSut(settings: SettingsWithSongDatabase(temp), worshipLists: store, songDetail: songs, seedSampleQueue: false);
        sut.LoadQueue([
            new LiveQueueItem("song:7", "Second in the book", LiveItemKinds.Song) { Lyrics = "a" },
            new LiveQueueItem("text:1", "A notice", LiveItemKinds.Notice) { Lyrics = "b" },
            new LiveQueueItem("song:9", "Deleted from the database", LiveItemKinds.Song) { Lyrics = "x" },
            new LiveQueueItem("song:3", "Last in the book", LiveItemKinds.Song) { Lyrics = "c" }]);
        await sut.SaveWorshipListAsync("Sunday");
        sut.LoadQueue([new LiveQueueItem("text:2", "Only a notice", LiveItemKinds.Notice) { Lyrics = "d" }]);
        await sut.SaveWorshipListAsync("Notices");

        (await sut.SaveWorshipListAsPraiseBookAsync("Sunday", "Book", books)).Should().BeTrue(sut.StatusText);
        (await books.LoadAsync("Book")).Select(entry => (entry.Title, entry.SongId))
            .Should().Equal(("Second in the book", 7), ("Last in the book", 3));
        sut.StatusText.Should().EndWith(Axicultus.Wpf.Localization.UiText.Format("MainViewModel", "PraiseBookSongsLeftOut", 1), "the song that is gone is named in the result");

        // Axicultuss changed the book after it was read here: the new one goes beside it.
        string bookFile = Path.Combine(temp.Root, "books", "Book.json");
        (ServiceListDocument.ReadJson(File.ReadAllText(bookFile)) with { Notes = "Axicultuss" }).Save(bookFile);
        (await sut.SaveWorshipListAsPraiseBookAsync("Sunday", "Book", books)).Should().BeTrue(sut.StatusText);
        books.ListNames().Should().HaveCount(2).And.Contain("Book");
        ServiceListDocument.ReadJson(File.ReadAllText(bookFile)).Notes.Should().Be("Axicultuss");
        books.Delete(books.ListNames().Single(book => book != "Book"));

        (await sut.SaveWorshipListAsPraiseBookAsync("Notices", "Empty", books)).Should().BeFalse();
        books.ListNames().Should().Equal("Book");
        sut.Queue.Should().ContainSingle("the current list is not touched");

        (await sut.SaveWorshipListAsPraiseBookAsync("No such list", "Gone", books)).Should().BeFalse();
        books.ListNames().Should().Equal("Book");

        // A list whose songs are all gone from the database: no book, and the message is not "no songs".
        await store.SaveAsync("Old", [new LiveQueueItem("song:9", "Deleted from the database", LiveItemKinds.Song) { Lyrics = "x" }]);
        (await sut.SaveWorshipListAsPraiseBookAsync("Old", "Gone", books)).Should().BeFalse();
        sut.StatusText.Should().Be(Axicultus.Wpf.Localization.UiText.Format("MainViewModel", "ListSongsNotInDatabase", "Old", 1));
    }

    [Fact]
    public async Task TheOpenListIsCopiedAsItIsOnScreen()
    {
        using var temp = TempSettingsFolder.Create();
        var store = new WorshipListStore(Path.Combine(temp.Root, "lists"));
        var books = new PraiseBookStore(Path.Combine(temp.Root, "books"));
        var songs = new StubSongDetailRepository(new Dictionary<int, SongDetail>
        {
            [7] = SampleSongDetail(7, "First", "a"),
            [3] = SampleSongDetail(3, "Added a moment ago", "c"),
        });
        using var sut = CreateSut(settings: SettingsWithSongDatabase(temp), worshipLists: store, songDetail: songs, seedSampleQueue: false);
        sut.LoadQueue([new LiveQueueItem("song:7", "First", LiveItemKinds.Song) { Lyrics = "a" }]);
        await sut.SaveWorshipListAsync("Sunday");
        sut.Queue.Add(new LiveQueueItem("song:3", "Added a moment ago", LiveItemKinds.Song) { Lyrics = "c" }); // its save is on its way

        (await sut.SaveWorshipListAsPraiseBookAsync("Sunday", "Book", books)).Should().BeTrue(sut.StatusText);

        (await books.LoadAsync("Book")).Select(entry => entry.SongId).Should().Equal(7, 3);
    }

    [Fact]
    public async Task APraiseBookIsNotWrittenWhileTheSongDatabaseCannotBeRead()
    {
        using var temp = TempSettingsFolder.Create();
        var store = new WorshipListStore(Path.Combine(temp.Root, "lists"));
        var books = new PraiseBookStore(Path.Combine(temp.Root, "books"));
        await books.SaveAsync("Hymns", [new PraiseBookIndexEntry("Kept", 21, 7)]);
        using var sut = CreateSut(settings: SettingsWithSongDatabase(temp), worshipLists: store,
            songDetail: new UnreadableSongDetailRepository(), seedSampleQueue: false);
        await store.SaveAsync("Sunday", [new LiveQueueItem("song:7", "Kept", LiveItemKinds.Song) { Lyrics = "a" }]);

        (await sut.SaveWorshipListAsPraiseBookAsync("Sunday", "Hymns", books)).Should().BeFalse();

        (await books.LoadAsync("Hymns")).Should().Equal(new PraiseBookIndexEntry("Kept", 21, 7));
    }

    [Fact]
    public async Task CopyingAListDoesNotHideThatAnotherProgramChangedIt_AndAListThatIsGoneMakesNoTemplate()
    {
        using var temp = TempSettingsFolder.Create();
        var store = new WorshipListStore(Path.Combine(temp.Root, "lists"));
        using var sut = CreateSut(settings: temp.CreateSettings(), worshipLists: store, seedSampleQueue: false);
        LiveQueueItem[] rows = [new LiveQueueItem("song:7", "A song", LiveItemKinds.Song) { Lyrics = "a" }];
        await store.SaveSessionAsync("Sunday", rows, "63=1>");
        string file = Path.Combine(temp.Root, "lists", "Sunday.json");
        File.WriteAllText(file, File.ReadAllText(file).Replace("A song", "Another program's song")); // Axicultuss saved it
        var template = Path.Combine(temp.Root, "templates", "Sunday.est");

        (await sut.SaveWorshipListAsTemplateAsync("Sunday", template)).Should().BeTrue(sut.StatusText);

        await FluentActions.Awaiting(() => store.SaveAsync("Sunday", rows)).Should().ThrowAsync<ServiceListChangedException>();

        File.Delete(file);
        string before = File.ReadAllText(template);
        (await sut.SaveWorshipListAsTemplateAsync("Sunday", template)).Should().BeFalse();
        File.ReadAllText(template).Should().Be(before, "a list that is gone does not empty the template");

        await store.SaveAsync("Bare", rows); // a list without a format (an older build's)
        (await sut.SaveWorshipListAsTemplateAsync("Bare", template)).Should().BeFalse();
        File.ReadAllText(template).Should().Be(before, "nor does a list without a format");
    }

    [Fact]
    public async Task AnOpenListThatWentToACopyIsNotCopiedFromTheOtherProgramsFile()
    {
        using var temp = TempSettingsFolder.Create();
        var store = new WorshipListStore(Path.Combine(temp.Root, "lists"));
        var books = new PraiseBookStore(Path.Combine(temp.Root, "books"));
        var songs = new StubSongDetailRepository(new Dictionary<int, SongDetail>
        {
            [7] = SampleSongDetail(7, "First", "a"),
            [3] = SampleSongDetail(3, "Added here", "c"),
        });
        using var sut = CreateSut(settings: SettingsWithSongDatabase(temp), worshipLists: store, songDetail: songs, seedSampleQueue: false);
        sut.LoadQueue([new LiveQueueItem("song:7", "First", LiveItemKinds.Song) { Lyrics = "a" }]);
        await sut.SaveWorshipListAsync("Sunday");
        await sut.SavePendingWorshipListChangesAsync();
        string file = Path.Combine(temp.Root, "lists", "Sunday.json");
        var other = ServiceListDocument.ReadJson(File.ReadAllText(file)) with { Notes = "Axicultuss" };
        other.Save(file); // Axicultuss saved the list
        sut.Queue.Add(new LiveQueueItem("song:3", "Added here", LiveItemKinds.Song) { Lyrics = "c" });

        (await sut.SaveWorshipListAsPraiseBookAsync("Sunday", "Book", books)).Should().BeFalse();

        sut.CurrentWorshipListName.Should().NotBe("Sunday", "the list on screen went to a copy");
        books.ListNames().Should().BeEmpty();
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
        IndividualFormatTemplateFile.LoadFormatData(path).Should().Be(sut.GetSessionFormat(), "the open list: the look on screen");
    }
}
