using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a067: the WPF lists live in the shared folder in Axicultuss's format; the profile folder's lists move there once.
public sealed class WorshipListMigrationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"Axicultus_WLM_{Guid.NewGuid():N}");
    private string Own => Path.Combine(_root, "Profile", "WorshipLists");
    private string Notes => Path.Combine(_root, "Profile", "SessionNotes");
    private string Shared => Path.Combine(_root, "Shared");

    // The shape older builds wrote (WorshipListStore before a067): a session object of WorshipListItemDto rows.
    private const string OldList = """
        {
          "Items": [
            { "Id": "song:10245", "Title": "우리교회말씀", "Kind": "Song", "SlideNumber": 0, "Lyrics": "가사", "ContentPath": null,
              "FormatData": { "region1FontSize": 55 }, "UseIndividualFormatting": true, "Capo": -1, "SourceFolderNo": 10 },
            { "Id": "esw:T:D:\\a\\광고.txt", "Title": "광고.txt", "Kind": "Notice", "SlideNumber": 0, "Lyrics": "광고", "ContentPath": "D:\\a\\광고.txt" },
            { "Id": "powerpoint:D:\\a\\설교.pptx", "Title": "설교.pptx", "Kind": "PowerPoint", "SlideNumber": 0, "Lyrics": null, "ContentPath": "D:\\a\\설교.pptx",
              "UseIndividualFormatting": false, "FormatData": { "region1FontSize": 40 } },
            { "Id": "0;개역개정.db;;52;5;8;5;12;", "Title": "데살로니가전서 5:8-12", "Kind": "Bible", "SlideNumber": 0, "Lyrics": "본문", "ContentPath": null },
            { "Id": "text:abc", "Title": "직접 쓴 공지", "Kind": "Notice", "SlideNumber": 0, "Lyrics": "직접 쓴 공지\n둘째 줄", "ContentPath": null }
          ],
          "Format": { "region1FontSize": 50 }
        }
        """;

    private void Write(string folder, string name, string text)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, name), text);
    }

    private void Run() => WorshipListMigration.Run(Own, Notes, Shared, () => "7bc46510be87");

    private ServiceListDocument SharedList(string name) => ServiceListDocument.ReadJson(File.ReadAllText(Path.Combine(Shared, name + ".json")));

    [Fact]
    public void AListOfANewNameComesInWithItsNotesAndTheOriginalIsKept()
    {
        Write(Own, "주일.json", OldList);
        Write(Notes, "주일.txt", "첫째: 20분");

        Run();

        var list = SharedList("주일");
        list.SystemId.Should().Be("7bc46510be87");
        list.Notes.Should().Be("첫째: 20분");
        list.FormatData.Should().Be("47=50>");
        list.Items.Select(i => (i.ItemId, i.Title)).Should().Equal(
            ("D10245", "우리교회말씀"), ("T1", @"D:\a\광고.txt"), ("P1", @"D:\a\설교.pptx"),
            ("B0;개역개정.db;;52;5;8;5;12;", "데살로니가전서 5:8-12"), ("T1", "직접 쓴 공지"));
        list.Items[0].FormatData.Should().Be("47=55>");
        list.Items[2].FormatData.Should().BeEmpty("FrmMain shows a switched-off format as none");
        list.Items[2].DisabledFormatData.Should().Be("47=40>");
        list.Items[4].Text.Should().Be("직접 쓴 공지\n둘째 줄", "a typed notice has no file to read again");
        list.Items.Take(4).Should().OnlyContain(i => i.Text == null, "the database and the files give the rest back");
        File.Exists(Path.Combine(Own, "주일.json")).Should().BeFalse();
        File.ReadAllText(Path.Combine(Own, "Migrated", "주일.json")).Should().Be(OldList);
    }

    [Fact]
    public void ANameTheSharedFolderHasStaysAndTheProfileListComesInBesideIt()
    {
        Write(Own, "주일.json", OldList);
        Write(Shared, "주일.json", "{\"version\":2,\"systemId\":\"x\",\"formatData\":{},\"notes\":\"공용\",\"items\":[]}");
        Write(Shared, "주일 (WPF).json", "{\"version\":2,\"systemId\":\"x\",\"formatData\":{},\"notes\":\"\",\"items\":[]}");
        var before = File.ReadAllBytes(Path.Combine(Shared, "주일.json"));

        Run();

        File.ReadAllBytes(Path.Combine(Shared, "주일.json")).Should().Equal(before);
        SharedList("주일 (WPF 2)").Items.Should().HaveCount(5);
        File.Exists(Path.Combine(Own, "Migrated", "주일.json")).Should().BeTrue();
    }

    [Fact]
    public void ASecondRunMovesNothingAgain_AndARunThatStoppedBeforeTheMoveFinishesWithoutASecondCopy()
    {
        Write(Own, "주일.json", OldList);
        Run();
        Run();
        Directory.GetFiles(Shared, "*.json").Should().HaveCount(1);

        // The original came back where it was (a move that failed): the receipt says it is in already.
        File.Copy(Path.Combine(Own, "Migrated", "주일.json"), Path.Combine(Own, "주일.json"));
        Run();
        Directory.GetFiles(Shared, "*.json").Should().HaveCount(1);
        File.Exists(Path.Combine(Own, "주일.json")).Should().BeFalse();
        Directory.GetFiles(Path.Combine(Own, "Migrated"), "*.json").Should().HaveCount(2, "both originals are kept");

        // A list saved again by an older build after the move is not the same file: it comes in too.
        Write(Own, "주일.json", OldList.Replace("우리교회말씀", "새 제목"));
        Run();
        SharedList("주일 (WPF)").Items[0].Title.Should().Be("새 제목");
    }

    [Fact]
    public void ADamagedFileStaysWhereItIsAndTheOthersStillMove()
    {
        Write(Own, "깨짐.json", "{ \"Items\": [ {");
        Write(Own, "주일.json", OldList);

        Run();

        File.ReadAllText(Path.Combine(Own, "깨짐.json")).Should().Be("{ \"Items\": [ {");
        File.Exists(Path.Combine(Shared, "깨짐.json")).Should().BeFalse();
        File.Exists(Path.Combine(Shared, "주일.json")).Should().BeTrue();
    }

    [Fact]
    public void AFolderThatCannotBeWrittenLosesNothingAndTheMoveIsTriedAgain()
    {
        Write(Own, "주일.json", OldList);
        Directory.CreateDirectory(_root);
        File.WriteAllText(Shared, "a file where the folder should be"); // the shared folder cannot be made

        Run();

        File.ReadAllText(Path.Combine(Own, "주일.json")).Should().Be(OldList);
        File.Delete(Shared);
        Run();
        SharedList("주일").Items.Should().HaveCount(5);
        File.Exists(Path.Combine(Own, "주일.json")).Should().BeFalse();
    }

    [Fact]
    public void TrashedListsGoToTheSharedTrash()
    {
        Write(Path.Combine(Own, "Trash"), "지난.json", "[]");
        Run();
        File.Exists(Path.Combine(Shared, "Trash", "지난.json")).Should().BeTrue();
        File.Exists(Path.Combine(Own, "Trash", "Migrated", "지난.json")).Should().BeTrue();
    }

    [Fact]
    public async Task TheStoreMovesTheProfileListsOnFirstUseAndListsTheSharedFolder()
    {
        using var folder = new SettingsFolder();
        var settings = folder.Settings;
        settings.Set(AxicultusSettingKeys.WorkingFolder, Path.Combine(_root, "Work"));
        Write(Own, "주일.json", OldList);
        var shared = Path.Combine(_root, "Work", "Admin", "WorshipLists");
        Write(shared, "수요.esw", "<Axicultus><ListItem><Item><ItemID>D1</ItemID><Title1>찬송</Title1></Item></ListItem></Axicultus>");

        var store = new WorshipListStore(Own, settings, Notes, () => null);

        store.ListNames().Should().Equal("수요", "주일");
        File.Exists(Path.Combine(shared, "Json", "주일.json")).Should().BeTrue();
        (await store.LoadLegacyXmlAsync("주일")).Should().Contain("\"D10245\"");
        File.ReadAllText(Path.Combine(shared, "수요.esw")).Should().Contain("<Title1>찬송", ".esw is read once, never written");
    }

    [Fact]
    public async Task ASaveKeepsWhatAxicultussWroteThatThisAppDoesNotUse()
    {
        var store = new WorshipListStore(Shared);
        Write(Shared, "주일.json", """
            { "version": 2, "systemId": "7bc46510be87", "formatData": { "region1FontSize": 50 }, "notes": "메모",
              "items": [ { "itemId": "D7", "title": "찬송", "folder": "Hymns", "formatData": {}, "newerField": true } ] }
            """);
        (await store.LoadLegacyXmlAsync("주일")).Should().NotBeNull();

        await store.SaveSessionAsync("주일", [new LiveQueueItem("song:7", "찬송", LiveItemKinds.Song), new LiveQueueItem("song:8", "새 곡", LiveItemKinds.Song)], null, null);

        var saved = SharedList("주일");
        saved.SystemId.Should().Be("7bc46510be87");
        saved.FormatData.Should().Be("47=50>");
        saved.Notes.Should().Be("메모");
        saved.Items[0].Folder.Should().Be("Hymns");
        saved.Items[0].Extensions!.Should().ContainKey("newerField");
        saved.Items[1].ItemId.Should().Be("D8");
    }

    [Fact]
    public async Task ASaveOverAFileChangedElsewhereIsRefused()
    {
        var store = new WorshipListStore(Shared);
        await store.SaveAsync("주일", [new LiveQueueItem("song:7", "찬송", LiveItemKinds.Song)]);
        var other = SharedList("주일") with { Notes = "Axicultuss 에서 고침" };
        other.Save(Path.Combine(Shared, "주일.json"));

        await store.Invoking(s => s.SaveAsync("주일", [])).Should().ThrowAsync<ServiceListChangedException>();
        SharedList("주일").Notes.Should().Be("Axicultuss 에서 고침");

        (await store.LoadLegacyXmlAsync("주일")).Should().NotBeNull(); // read again: now it may be written
        await store.SaveAsync("주일", []);
        SharedList("주일").Items.Should().BeEmpty();
    }

    [Fact]
    public async Task AMergeReadOrAFailedTrashDoesNotLetASaveGoOverAChangeMadeElsewhere()
    {
        var store = new WorshipListStore(Shared);
        await store.SaveAsync("주일", [new LiveQueueItem("song:7", "찬송", LiveItemKinds.Song)]);
        (SharedList("주일") with { Notes = "Axicultuss 에서 고침" }).Save(Path.Combine(Shared, "주일.json"));

        (await store.ReadLegacyXmlAsync("주일")).Should().NotBeNull(); // merged into the list on screen, not opened
        await store.Invoking(s => s.SaveAsync("주일", [])).Should().ThrowAsync<ServiceListChangedException>();

        using (new FileStream(Path.Combine(Shared, "주일.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
            store.Invoking(s => s.MoveToTrash("주일")).Should().Throw<IOException>();
        await store.Invoking(s => s.SaveAsync("주일", [])).Should().ThrowAsync<ServiceListChangedException>("the list is still open here");
        SharedList("주일").Notes.Should().Be("Axicultuss 에서 고침");
    }

    [Fact]
    public async Task ASongRowCarriesItsFolderName()
    {
        var store = new WorshipListStore(Shared) { FolderName = no => no == 3 ? "찬송가" : null };
        await store.SaveAsync("주일", [new LiveQueueItem("song:7", "찬송", LiveItemKinds.Song) { SourceFolderNo = 3 },
            new LiveQueueItem("song:8", "새 곡", LiveItemKinds.Song)]);
        SharedList("주일").Items.Select(i => i.Folder).Should().Equal("찬송가", "");
    }

    [Fact]
    public async Task ADamagedListIsNotWrittenOver()
    {
        var store = new WorshipListStore(Shared);
        Write(Shared, "주일.json", "{ \"version\": 2, \"items\": [");
        await store.Invoking(s => s.SaveAsync("주일", [])).Should().ThrowAsync<IOException>();
        File.ReadAllText(Path.Combine(Shared, "주일.json")).Should().Be("{ \"version\": 2, \"items\": [");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch (IOException) { }
    }

    private sealed class SettingsFolder : IDisposable
    {
        private readonly string _path = Path.Combine(Path.GetTempPath(), $"Axicultus_WLMS_{Guid.NewGuid():N}");

        public SettingsFolder()
        {
            Settings = new SettingsService(new SettingsServiceOptions(Path.Combine(_path, "settings.json"), Path.Combine(_path, "Backups")));
        }

        public SettingsService Settings { get; }

        public void Dispose()
        {
            try { Directory.Delete(_path, recursive: true); }
            catch (IOException) { }
        }
    }
}
