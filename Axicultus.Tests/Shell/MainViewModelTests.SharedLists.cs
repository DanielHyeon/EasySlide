using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a067: both apps read and write the same list file (<working folder>\Admin\WorshipLists\Json, ServiceListDocument).
public partial class MainViewModelTests
{
    private const string PassageId = "0;개역개정.db;;52;5;8;5;12;";

    private static (ISettingsService Settings, string Lists) SharedListFolder(TempSettingsFolder folder)
    {
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.WorkingFolder, Path.Combine(folder.Root, "Work"));
        return (settings, Path.Combine(folder.Root, "Work", "Admin", "WorshipLists", "Json"));
    }

    [Fact]
    public async Task SharedList_WhatAxicultusSavesIsWhatAxicultussReads()
    {
        using var folder = TempSettingsFolder.Create();
        var (settings, lists) = SharedListFolder(folder);
        var textFile = Path.Combine(folder.Root, "광고.txt");
        await File.WriteAllTextAsync(textFile, "광고 본문");
        using var sut = CreateSut(seedSampleQueue: false, settings: settings,
            worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        sut.Library.Folders.Add(new Axicultus.Wpf.Data.SongFolderSummary(3, "찬송가", true, 0));
        sut.LoadQueue([
            new LiveQueueItem("song:12", "찬양", LiveItemKinds.Song) { Lyrics = "가사", FormatData = "29=-65536>", SourceFolderNo = 3 },
            new LiveQueueItem(@"powerpoint:D:\a\설교.pptx", "설교", LiveItemKinds.PowerPoint) { ContentPath = @"D:\a\설교.pptx" },
            new LiveQueueItem("text-file:1", "광고.txt", LiveItemKinds.Notice) { ContentPath = textFile, Lyrics = "광고 본문" },
            new LiveQueueItem(PassageId, "데살로니가전서 5:8-12", LiveItemKinds.Bible) { Lyrics = "본문", FormatData = "47=40>", UseIndividualFormatting = false },
        ]);
        sut.SelectedItem = sut.Queue[^1]; // a typed notice goes after the selected row
        sut.AddTextItem("직접 쓴 공지\n둘째 줄");

        await sut.SaveWorshipListAsync("주일");

        // As FrmMain.LoadIndexFile reads it.
        var document = ServiceListDocument.ReadJson(await File.ReadAllTextAsync(Path.Combine(lists, "주일.json")));
        var rows = document.Items.Select(e => (Entry: e, Reference: LegacyListReference.Parse(e.ItemId, e.Title))).ToList();
        rows.Select(r => r.Reference.Kind).Should().Equal(LegacyListItemKind.DatabaseSong, LegacyListItemKind.PowerPoint,
            LegacyListItemKind.TextFile, LegacyListItemKind.BiblePassage, LegacyListItemKind.TextFile);
        rows[0].Reference.SongId.Should().Be(12);
        rows[0].Entry.FormatData.Should().Be("29=-65536>");
        rows[0].Entry.Folder.Should().Be("찬송가", "FrmMain finds a song of another PC's list by title and folder");
        rows[1].Reference.ContentPath.Should().Be(@"D:\a\설교.pptx");
        rows[2].Reference.ContentPath.Should().Be(textFile);
        rows[3].Reference.BibleReference.Should().Be(PassageId);
        rows[3].Entry.FormatData.Should().BeEmpty("a switched-off format is none to FrmMain");
        rows[3].Entry.DisabledFormatData.Should().Be("47=40>");
        rows[4].Entry.Text.Should().Be("직접 쓴 공지\n둘째 줄");
        document.Items.Take(4).Should().OnlyContain(e => e.Text == null, "what the database and the files give back is not stored");
        Directory.Exists(Path.Combine(folder.Root, "Own")).Should().BeFalse("nothing is written to the app's own folder");
    }

    [Fact]
    public async Task SharedList_WhatAxicultussSavesOpensHereInItsOrderWithNoStaleCopyOfOurOwn()
    {
        using var folder = TempSettingsFolder.Create();
        var (settings, lists) = SharedListFolder(folder);
        var own = Path.Combine(folder.Root, "Own");
        var store = new WorshipListStore(own, settings);
        using (var first = CreateSut(seedSampleQueue: false, settings: settings, worshipLists: store))
        {
            first.LoadQueue([new LiveQueueItem("song:1", "처음", LiveItemKinds.Song), new LiveQueueItem("text:1", "공지", LiveItemKinds.Notice) { Lyrics = "공지 글", FormatData = "47=40>", UseIndividualFormatting = false }]);
            await first.SaveWorshipListAsync("주일");
        }

        // Axicultuss reorders the list and adds a row (gfFileHelpers.SaveIndexFile keeps the rows' other fields).
        var path = Path.Combine(lists, "주일.json");
        var saved = ServiceListDocument.ReadJson(await File.ReadAllTextAsync(path));
        (saved with
        {
            Notes = "둘째: 40분",
            Items = [saved.Items[1], new ServiceListEntry("P1", @"D:\a\새 설교.pptx", "", "29=-256>"), saved.Items[0]],
        }).Save(path);

        using var sut = CreateSut(seedSampleQueue: false, settings: settings, worshipLists: new WorshipListStore(own, settings));
        await sut.LoadWorshipListAsync("주일");

        sut.Queue.Select(i => i.Title).Should().Equal("공지", "새 설교.pptx", "처음");
        sut.Queue[0].Lyrics.Should().Be("공지 글");
        sut.Queue[0].UseIndividualFormatting.Should().BeFalse();
        sut.Queue[0].FormatData.Should().Be("47=40>");
        sut.Queue[1].ContentPath.Should().Be(@"D:\a\새 설교.pptx");
        sut.Queue[1].FormatData.Should().Be("29=-256>");
        sut.CurrentSessionNotes.Should().Be("둘째: 40분");
    }

    [Fact]
    public async Task SharedList_ASaveOverAListChangedInAxicultussGoesToACopyAndSaysSo()
    {
        using var folder = TempSettingsFolder.Create();
        var (settings, lists) = SharedListFolder(folder);
        using var sut = CreateSut(seedSampleQueue: false, settings: settings,
            worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        sut.LoadQueue([new LiveQueueItem("song:1", "처음", LiveItemKinds.Song)]);
        await sut.SaveWorshipListAsync("주일");
        await sut.LoadWorshipListAsync("주일");

        var path = Path.Combine(lists, "주일.json");
        var changed = ServiceListDocument.ReadJson(await File.ReadAllTextAsync(path)) with { Notes = "Axicultuss" };
        changed.Save(path);
        var before = await File.ReadAllTextAsync(path);
        sut.AddTextItem("여기서 더한 공지");
        (await sut.SavePendingWorshipListChangesAsync()).Should().BeTrue();

        (await File.ReadAllTextAsync(path)).Should().Be(before, "the other app's change is not written over");
        sut.CurrentWorshipListName.Should().Be("주일 (WPF)");
        sut.StatusText.Should().Contain("주일 (WPF)");
        var copy = ServiceListDocument.ReadJson(await File.ReadAllTextAsync(Path.Combine(lists, "주일 (WPF).json")));
        copy.Items.Should().HaveCount(2);
        sut.HasPendingWorshipListSave.Should().BeFalse("the operator can open another list");
    }

    [Fact]
    public async Task SharedList_NotesEditedHereAreSavedInTheListFile()
    {
        using var folder = TempSettingsFolder.Create();
        var (settings, lists) = SharedListFolder(folder);
        var notes = new WorshipSessionNotesService(Path.Combine(folder.Root, "Notes"));
        using var sut = CreateSut(seedSampleQueue: false, settings: settings, sessionNotes: notes,
            worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        await sut.SaveWorshipListAsync("주일");

        sut.SessionNotesEditor.SetNotes("주일", "첫째: 20분").Should().BeTrue();
        sut.CurrentSessionNotes.Should().Be("첫째: 20분");
        (await sut.SavePendingWorshipListChangesAsync()).Should().BeTrue();

        ServiceListDocument.ReadJson(await File.ReadAllTextAsync(Path.Combine(lists, "주일.json"))).Notes.Should().Be("첫째: 20분");
        Directory.Exists(Path.Combine(folder.Root, "Notes")).Should().BeFalse("a named list's notes are not kept apart");
    }
}
