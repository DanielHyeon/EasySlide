using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a120 round 2: an edit of any other row that names something (a passage, an info screen, a Word document) goes where
// Axicultuss puts it, or is refused; each test reads the list and the files again as the next start does.
public partial class MainViewModelTests
{
    private const string Passage = ";1;1;1;1;2;"; // book 1, 1:1-2

    private static async Task<Func<Task<MainViewModel>>> OneRowList(TempSettingsFolder folder, string itemId, string title,
        Func<string, bool>? launcher = null)
    {
        var (settings, lists) = SharedListFolder(folder);
        Directory.CreateDirectory(lists);
        var work = settings.Get(AxicultusSettingKeys.WorkingFolder);
        Directory.CreateDirectory(Path.Combine(work, "HolyBibles"));
        Directory.CreateDirectory(Path.Combine(work, "Admin", "Database"));
        Sql(Path.Combine(work, "Admin", "Database", "EsBiblesList.db"),
            "CREATE TABLE Biblefolder (NAME TEXT, FILENAME TEXT, DESCRIPTION TEXT, COPYRIGHT TEXT, SONGFOLDER INTEGER, SIZE INTEGER, DISPLAYORDER INTEGER)",
            "INSERT INTO Biblefolder VALUES ('KJV','kjv.db','','',1,100,0),('NIV','niv.db','','',1,100,1),('NEW','new.db','','',1,100,2)");
        foreach (var (name, words) in new[] { ("kjv", "light"), ("niv", "day"), ("new", null) })
            Sql(Path.Combine(work, "HolyBibles", name + ".db"),
                "CREATE TABLE Bible (book INTEGER, chapter INTEGER, verse INTEGER, bibletext TEXT)",
                "INSERT INTO Bible VALUES (0,10,1,'Genesis')",
                words is null ? "SELECT 1" : $"INSERT INTO Bible VALUES (1,1,1,'{words} one'),(1,1,2,'{words} two')");
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, null, "", [new ServiceListEntry(itemId, title, "", "")])
            .Save(Path.Combine(lists, "성탄.json"));
        return async () =>
        {
            var fresh = folder.CreateSettings();
            var sut = CreateSut(seedSampleQueue: false, settings: fresh, worshipItemEditLauncher: launcher,
                worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), fresh));
            sut.DocumentTextExtractor = new FileTextExtractor(); // never Word
            await sut.Bible.LoadAsync();
            await sut.LoadWorshipListAsync("성탄");
            sut.SelectedItem = sut.Queue[0];
            return sut;
        };

        static void Sql(string file, params string[] commands)
        {
            using var connection = new SQLiteConnection($"Data Source={file};Pooling=False");
            connection.Open();
            foreach (var text in commands)
            {
                using var command = connection.CreateCommand();
                command.CommandText = text;
                command.ExecuteNonQuery();
            }
        }
    }

    [Theory]
    [InlineData("B0;kjv.db;" + Passage, "Genesis 1:1-2 (KJV)")]
    [InlineData("W1", "sermon.docx")]
    [InlineData("T1", "sermon.rtf")]
    public async Task RowWithNoTextOfItsOwn_IsNeverShownAsEditedWhenNothingKeepsIt(string itemId, string title)
    {
        using var folder = TempSettingsFolder.Create();
        var file = Path.Combine(folder.Root, title);
        if (itemId[0] != 'B') await File.WriteAllTextAsync(title = file, "as it was");
        var start = await OneRowList(folder, itemId, title);
        bool shown;
        using (var first = await start())
        {
            first.UpdateSelectedTextQueueItem("other", "new words");
            shown = first.Queue[0].Lyrics == "new words";
            (await first.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        }

        using var second = await start();
        (second.Queue[0].Lyrics == "new words").Should().Be(shown);
        if (itemId[0] != 'B') (await File.ReadAllTextAsync(file)).Should().Be("as it was");
    }

    [Fact]
    public async Task PassageRow_OtherVersionsAreInTheListAndThereAfterARestart()
    {
        using var folder = TempSettingsFolder.Create();
        var start = await OneRowList(folder, "B0;kjv.db;" + Passage, "Genesis 1:1-2 (KJV)");
        using (var first = await start())
        {
            var niv = first.Bible.Versions.Single(v => v.Name == "NIV");
            var (kjv, none) = first.SelectedBibleVersions();
            (kjv!.Name, none).Should().Be(("KJV", null));
            await first.GoLiveCommand.ExecuteAsync(null);
            first.SelectedItem = first.Queue[0];

            first.ChangeSelectedBibleVersions(niv, kjv).Should().BeTrue();

            first.Queue[0].Title.Should().Be("Genesis 1:1-2 (NIV/KJV)");
            first.Session.Current.CurrentItemBodyText.Should().Contain("day one", "the row on air stays on air in its new version");
            first.LiveRow.Should().BeSameAs(first.Queue[0]);
            (await first.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        }

        using var second = await start();
        second.Queue[0].Title.Should().Be("Genesis 1:1-2 (NIV/KJV)");
        second.Queue[0].Lyrics.Should().Contain("day one").And.Contain("light two");
        var saved = ServiceListDocument.ReadJson(await File.ReadAllTextAsync(Directory.GetFiles(folder.Root, "성탄.json", SearchOption.AllDirectories).Single()));
        saved.Items.Single().ItemId.Should().Be("B0;niv.db;kjv.db" + Passage, "as Axicultuss writes it");
    }

    [Fact]
    public async Task PassageRow_AVersionWithoutThePassageIsRefused()
    {
        using var folder = TempSettingsFolder.Create();
        using var sut = await (await OneRowList(folder, "B0;kjv.db;" + Passage, "Genesis 1:1-2 (KJV)"))();
        var row = sut.Queue[0];

        sut.ChangeSelectedBibleVersions(sut.Bible.Versions.Single(v => v.Name == "NEW"), null).Should().BeFalse();

        sut.Queue[0].Should().BeSameAs(row);
        sut.StatusText.Should().Contain("NEW");
    }

    private const string EsiHead = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<Axicultus>\r\n  <Item>\r\n    <Title1>광고</Title1>\r\n    <Contents>";
    private static string EsiTail(string notations) => $"</Contents>\r\n    <Notations>{notations}</Notations>\r\n    <Sequence>1 2</Sequence>\r\n"
        + "    <FormatData>29=-256&gt;155=2&gt;</FormatData>\r\n    <Settings>9=x&gt;</Settings>\r\n    <Image>QUJD</Image>\r\n  </Item>\r\n</Axicultus>";

    [Fact]
    public async Task InfoScreenRow_EditedTextIsInItsFileWithEverythingElseKeptAndThereAfterARestart()
    {
        using var folder = TempSettingsFolder.Create();
        var esi = Path.Combine(folder.Root, "광고.esi");
        await File.WriteAllBytesAsync(esi, Utf8(EsiHead + "[1]\r\n옛 글\r\n[2]\r\n끝" + EsiTail("")));
        var start = await OneRowList(folder, "I1", esi);
        string shown;
        using (var first = await start())
        {
            first.UpdateSelectedTextQueueItem("other title", "[1]\r\n새 글 & <b>\r\n[2]\r\n끝", "[1]\n옛 글\n[2]\n끝").Should().BeTrue();
            shown = first.Queue[0].Lyrics!;
            shown.Should().Contain("새 글 & <b>");
            first.UpdateSelectedTextQueueItem(null, " ").Should().BeFalse("an info screen has text, as in Axicultuss' editor");
            (await first.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        }

        (await File.ReadAllBytesAsync(esi)).Should().Equal(Utf8(EsiHead + "[1]\r\n새 글 &amp; &lt;b&gt;\r\n[2]\r\n끝" + EsiTail("")));
        NoTempFilesIn(folder);
        using var second = await start();
        second.Queue[0].Lyrics.Should().Be(shown);
        second.Queue[0].FormatData.Should().Be("29=-256>155=2>");
        MainViewModel.EditTextOf(second.Queue[0]).Should().Be("[1]\n새 글 & <b>\n[2]\n끝");
    }

    [Theory]
    [InlineData("chords")]
    [InlineData("version 3.2")]
    [InlineData("character")]
    public async Task InfoScreenRow_AFileThatCannotKeepTheEditIsLeftAndTheOperatorIsTold(string why)
    {
        using var folder = TempSettingsFolder.Create();
        var esi = Path.Combine(folder.Root, "광고.esi");
        var bytes = Utf8(why == "version 3.2" ? "[320*1*2]옛 글" : EsiHead + "옛 글" + EsiTail(why == "chords" ? "0;0;C" : ""));
        await File.WriteAllBytesAsync(esi, bytes);
        using var sut = await (await OneRowList(folder, "I1", esi))();
        var row = sut.Queue[0];

        sut.UpdateSelectedTextQueueItem(null, why == "character" ? "새\u0001 글" : "새 글").Should().BeFalse();

        sut.Queue[0].Should().BeSameAs(row);
        sut.StatusText.Should().Contain(esi);
        (await File.ReadAllBytesAsync(esi)).Should().Equal(bytes);
        NoTempFilesIn(folder);
    }

    [Fact]
    public async Task InfoScreenRow_ShowsWhatTheLibrarySaved_WithoutTheListBeingOpenedAgain()
    {
        using var folder = TempSettingsFolder.Create();
        var esi = Path.Combine(SharedListFolder(folder).Settings.Get(AxicultusSettingKeys.WorkingFolder), "InfoScreens", "notice.esi");
        Directory.CreateDirectory(Path.GetDirectoryName(esi)!);
        await File.WriteAllBytesAsync(esi, Utf8(EsiHead + "[1]\r\nold" + EsiTail("")));
        var start = await OneRowList(folder, "I1", esi);
        using var sut = await start();
        var store = new InfoScreenStore(Path.Combine(folder.Root, "profile"), folder.CreateSettings());
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.SelectedItem = sut.Queue[0];

        await store.SaveAsync("notice", (await store.LoadAsync("notice"))! with { Text = "new words" });
        sut.RereadInfoScreenRows();

        sut.Queue[0].Lyrics.Should().Be("new words");
        sut.SelectedItem.Should().BeSameAs(sut.Queue[0]);
        sut.LiveRow.Should().BeSameAs(sut.Queue[0]);
        sut.Session.Current.CurrentItemBodyText.Should().Contain("new words", "as after an edit of the row itself");
        sut.WorshipListHasUnsavedChanges.Should().BeFalse("the list holds only the file's path");
        using var second = await start();
        second.Queue[0].Lyrics.Should().Be("new words");
    }

    private sealed class FileTextExtractor : IDocumentTextExtractor
    {
        public string ExtractText(string path) => File.ReadAllText(path);
    }

    [Fact]
    public Task WordRow_OpensInWord_AndTheRowReadsWhatWordSaved() => StaHelper.RunOnStaAsync(async () =>
    {
        using var folder = TempSettingsFolder.Create();
        var doc = Path.Combine(folder.Root, "설교.docx");
        File.WriteAllText(doc, "옛 글");
        var launched = new List<string>();
        using var sut = await (await OneRowList(folder, "W1", doc, path => { launched.Add(path); return true; }))();
        await sut.ApplySelectedItemContentAsync(sut.SelectedItem);

        MainViewModel.HasOwnText(sut.SelectedItem!).Should().BeFalse("the text editor is not offered");
        sut.CanEditSelectedExternalWorshipItem.Should().BeTrue();
        sut.EditSelectedExternalWorshipItem().Should().BeTrue();
        launched.Should().Equal(doc);

        File.WriteAllText(doc, ""); // Word is writing it: nothing can be read
        File.SetLastWriteTimeUtc(doc, DateTime.UtcNow.AddMinutes(1));
        await sut.ApplySelectedItemContentAsync(sut.SelectedItem);
        sut.Queue[0].Lyrics.Should().Be("옛 글");
        File.WriteAllText(doc, "새 글");
        File.SetLastWriteTimeUtc(doc, DateTime.UtcNow.AddMinutes(1));
        await sut.ApplySelectedItemContentAsync(sut.SelectedItem);
        sut.Queue[0].Lyrics.Should().Be("새 글");
        sut.WorshipListHasUnsavedChanges.Should().BeFalse();
    });

    [Fact]
    public Task PassageEditorWindow_StartsAtTheRowsVersions() => StaHelper.RunOnStaAsync(() =>
    {
        BibleVersion Version(string name) => new(0, name, "", "", name + ".db", "", 1, 100, false);
        var (kjv, niv) = (Version("KJV"), Version("NIV"));
        (BibleVersion, BibleVersion?)? saved = null;
        var window = new WorshipPassageEditorWindow("Genesis 1:1", [kjv, niv], niv, null, (first, second) => { saved = (first, second); return "stay"; });
        var boxes = ((System.Windows.Controls.StackPanel)window.Content).Children.OfType<System.Windows.Controls.ComboBox>().ToList();
        boxes.Select(box => ((System.Windows.Controls.ComboBoxItem)box.SelectedItem).Tag).Should().Equal(niv, null);
        boxes.Select(box => box.Items.Count).Should().Equal(2, 3);
        saved.Should().BeNull();
        return Task.CompletedTask;
    });
}
