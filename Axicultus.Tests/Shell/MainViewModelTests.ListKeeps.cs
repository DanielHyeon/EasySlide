using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a120: what the operator does to the worship list and its rows is there after a restart: every check opens the list with
// new objects from the files on disk.
public partial class MainViewModelTests
{
    private static MainViewModel ListApp(TempSettingsFolder folder) => ListApp(folder, out _, out _);

    private static MainViewModel ListApp(TempSettingsFolder folder, out ISettingsService settings, out WorshipListStore store)
    {
        settings = folder.CreateSettings();
        if (settings.Current.General.WorkingFolder != Path.Combine(folder.Root, "Work"))
            settings.Set(AxicultusSettingKeys.WorkingFolder, Path.Combine(folder.Root, "Work"));
        var database = Path.Combine(folder.Root, "Work", "Admin", "Database", "AxicultusDb.db");
        Directory.CreateDirectory(Path.GetDirectoryName(database)!);
        File.WriteAllText(database, "");
        var songs = new StubSongDetailRepository(SampleSongDetail(12, "찬양", "[1]\n가사", formatData: "47=60>"));
        store = new WorshipListStore(Path.Combine(folder.Root, "Own"), settings);
        var app = CreateSut(seedSampleQueue: false, settings: settings, songDetail: songs, worshipLists: store);
        app.Library.DatabasePath = database;
        return app;
    }

    private static async Task<MainViewModel> RestartedListApp(TempSettingsFolder folder)
    {
        var app = ListApp(folder);
        (await app.LoadInitialSelectedWorshipListIfQueueEmptyAsync()).Should().BeTrue("the last list opens at the start");
        return app;
    }

    private static string ListFile(TempSettingsFolder folder, string name)
        => Path.Combine(folder.Root, "Work", "Admin", "WorshipLists", "Json", name + ".json");

    private static void SaveSmallList(TempSettingsFolder folder, string format, params ServiceListEntry[] rows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ListFile(folder, "주일"))!);
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, format, "", rows).Save(ListFile(folder, "주일"));
    }

    private static readonly Axicultus.Wpf.Data.SongSummary SongWithALook = new(12, "찬양", "", 1, 0, "", "", "[1]\n가사", FormatData: "47=60>");

    private static readonly Dictionary<string, Func<MainViewModel, string, Task>> RowEdits = new()
    {
        ["add song"] = (sut, _) => Done(sut.AddSong(SongWithALook)),
        ["add song at a row"] = (sut, _) => Done(sut.AddSongRelativeTo(SongWithALook, sut.Queue[0])),
        ["add passage"] = (sut, _) => Done(sut.AddBibleSelection(new BibleSelection("0;kjv.db;;1;1;1;1;1;", "Genesis 1:1"))),
        ["add typed text"] = (sut, _) => Done(sut.AddTextItem("text", null)),
        ["add dropped files"] = (sut, folder) => Done(sut.AddExternalFilesRelativeTo(
            [Path.Combine(folder, "a.pptx"), Path.Combine(folder, "a.mp4"), Path.Combine(folder, "a.txt")], sut.Queue[0])),
        ["move down"] = (sut, _) => Done(sut.MoveSelectedItemDownCommand),
        ["move to a row"] = (sut, _) => { sut.MoveQueueItem(sut.Queue[0], 2); return Task.CompletedTask; },
        ["duplicate"] = (sut, _) => Done(sut.DuplicateSelectedItem()),
        ["remove"] = (sut, _) => Done(sut.RemoveSelectedItemCommand),
        ["clear"] = (sut, _) => Done(sut.ClearWorshipListCommand),
        ["clear and put back"] = (sut, _) =>
        {
            sut.RemoveSelectedItemCommand.Execute(null);
            sut.ClearWorshipListCommand.Execute(null);
            return Done(sut.RestoreClearedWorshipListCommand);
        },
        ["merge"] = (sut, _) => sut.MergeWorshipListAsync("후보"),
        ["import as a new list"] = (sut, _) => sut.OpenLegacySessionAsync("가져온 목록",
            "<Axicultus><ListItem><Item><ItemID>D12</ItemID><Title1>찬양</Title1><FormatData>29=-9&gt;</FormatData></Item></ListItem></Axicultus>", importCopy: true),
        ["one look"] = (sut, _) => { sut.ToggleSelectedItemBoldCommand.Execute(null); return Task.CompletedTask; },
        ["text colour"] = (sut, _) => { sut.SetSelectedItemTextColor("#FF00FF00"); return Task.CompletedTask; },
        ["look of the display dialog or a template"] = (sut, _) => Done(sut.ApplySelectedItemFormatDataTemplate("29=-256>9999=x>")),
        ["own look off"] = (sut, _) => Done(sut.ToggleUseIndividualFormattingCommand),
        ["look cleared"] = (sut, _) => { sut.ClearSelectedItemFormatting(); return Task.CompletedTask; },
        ["look to all"] = (sut, _) => { sut.CopySelectedItemFormattingCommand.Execute(null); sut.ApplyCopiedFormatToAll(); return Task.CompletedTask; },
        ["default look to all"] = (sut, _) => sut.ApplyGlobalFormatToAllCommand.ExecuteAsync(null),
        ["background"] = (sut, folder) => { sut.SetSelectedItemBackgroundImage(Path.Combine(folder, "a.png")); return Task.CompletedTask; },
        ["background from the gallery"] = (sut, folder) => sut.ApplyPreviewBackgroundAsync(Path.Combine(folder, "a.png"), [sut.Queue[0], sut.Queue[1]]),
        ["media"] = (sut, folder) => { sut.SetSelectedItemMedia(Path.Combine(folder, "a.mp4")); return Task.CompletedTask; },
        ["media options"] = (sut, folder) => Done(sut.ApplySelectedItemFormatDataTemplate(
            new ItemMediaOptions { Mode = 2, FileName = Path.Combine(folder, "a.mp4"), Volume = 30, Balance = -5, Flags = 3 }.ApplyTo("29=-65536>"))),
    };

    public static TheoryData<string> RowEditNames() => [.. RowEdits.Keys];

    [Theory]
    [MemberData(nameof(RowEditNames))]
    public async Task ARowEditIsThereAfterARestart(string edit)
    {
        using var folder = TempSettingsFolder.Create();
        foreach (var name in new[] { "a.pptx", "a.mp4", "a.png", "a.txt", "row.txt" }) File.WriteAllText(Path.Combine(folder.Root, name), "글");
        SaveSmallList(folder, "29=-1>",
            new("D12", "찬양", "", "29=-65536>"), new("T" + Path.Combine(folder.Root, "row.txt"), "row.txt", "", ""), new("P" + Path.Combine(folder.Root, "a.pptx"), "a.pptx", "", ""));
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, "", "", [new("D12", "찬양", "", "47=33>")]).Save(ListFile(folder, "후보"));
        static object[] Rows(MainViewModel app) => [.. app.Queue.Select(row => (object)(row.ContentPath is null ? row.Title : Path.GetFileNameWithoutExtension(row.Title), row.Kind, row.ContentPath, row.FormatData ?? "", row.UseIndividualFormatting))];

        object[] edited, opened;
        using (var app = await RestartedListApp(folder))
        {
            opened = Rows(app);
            await RowEdits[edit](app, folder.Root);
            edited = Rows(app);
            edited.Should().NotEqual(opened, "the edit works");
            // What the window runs once the UI is idle, or when it closes.
            (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
            app.WorshipListHasUnsavedChanges.Should().BeFalse();
        }

        using var restarted = await RestartedListApp(folder);
        Rows(restarted).Should().Equal(edited);
        restarted.WorshipListHasUnsavedChanges.Should().BeFalse("opening is no edit");
    }

    [Theory]
    [InlineData("29=-1>47=30>", false)] // the list has formats of its own
    [InlineData("", false)]             // it has none
    [InlineData("", true)]              // it was made in this session
    public async Task AChangedDefaultFormatIsSavedInTheOpenList(string format, bool madeNow)
    {
        using var folder = TempSettingsFolder.Create();
        if (!madeNow) SaveSmallList(folder, format, new ServiceListEntry("D12", "찬양", "", ""));
        using (var app = ListApp(folder))
        {
            if (madeNow)
            {
                app.AddTextItem("글");
                await app.SaveWorshipListAsync("주일");
            }
            else (await app.LoadInitialSelectedWorshipListIfQueueEmptyAsync()).Should().BeTrue();
            app.HasPendingWorshipListSave.Should().BeFalse("opening a list is no edit");

            app.ApplyTextColorHexCommand.Execute("#123456");
            app.DefaultPanelHeight = 13;
            app.WorshipListHasUnsavedChanges.Should().BeTrue();
            (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        }

        ServiceListDocument.ReadJson(await File.ReadAllTextAsync(ListFile(folder, "주일"))).FormatData
            .Should().Contain("16=13>", "FrmMain reads the panel height there");
        using var restarted = await RestartedListApp(folder);
        restarted.ActiveTextColorHex.Should().EndWith("123456");
        restarted.DefaultPanelHeight.Should().Be(13);
    }

    // As FrmMain: a song row without a format shows in the default look; the song's own look is copied when it is added.
    [Fact]
    public async Task ASongRowWithoutAFormatOpensWithoutTheSongsOwn()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "찬양", "", ""));
        using var app = await RestartedListApp(folder);
        app.Queue.Single().Lyrics.Should().Be("[1]\n가사", "the song was read from the database");
        app.Queue.Single().FormatData.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task OpeningAListAndSettingsThatAreNoFormatsAndTheResetLeaveTheListFileAlone()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "16=13>", new ServiceListEntry("D12", "찬양", "", ""));
        File.Copy(ListFile(folder, "주일"), ListFile(folder, "수요"));
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadWorshipListAsync("주일");
        var scheduled = 0;
        app.WorshipListSaveScheduler = _ => scheduled++;

        app.DefaultPanelHeight.Should().Be(13);
        settings.Set(AxicultusSettingKeys.BibleSequentialLimit, 7).Succeeded.Should().BeTrue();
        await app.LoadWorshipListAsync("수요");
        app.ResetAllSettingsToDefaults().Should().BeTrue();

        scheduled.Should().Be(0);
        app.HasPendingWorshipListSave.Should().BeFalse();
        app.WorshipListHasUnsavedChanges.Should().BeFalse();
    }

    [Fact]
    public async Task NotesTypedWhileTheListIsBeingWrittenAreSavedToo()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "찬양", "", ""));
        using (var app = ListApp(folder, out _, out var store))
        {
            await app.LoadWorshipListAsync("주일");
            app.SessionNotesEditor.SetNotes("", "처음").Should().BeTrue();
            // The store asks for the folder names once the save has taken the notes and before it writes.
            store.FolderName = _ => { app.SessionNotesEditor.SetNotes("", "나중"); return ""; };
            await app.SaveWorshipListAsync("주일");

            app.CurrentSessionNotes.Should().Be("나중");
            app.HasPendingWorshipListSave.Should().BeTrue("the file holds the notes from before");
            (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        }

        using var restarted = await RestartedListApp(folder);
        restarted.CurrentSessionNotes.Should().Be("나중");
    }

    [Fact]
    public async Task AListWithAnotherName_ARename_AndADeletedList_AreSoAfterARestart()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "찬양", "", ""));
        using (var app = await RestartedListApp(folder))
        {
            app.SessionNotesEditor.SetNotes("", "메모").Should().BeTrue();
            await app.SaveWorshipListAsync("사본");
            app.CurrentWorshipListName.Should().Be("사본");
            app.RenameWorshipList("사본", "새 이름").Should().BeTrue();
            app.DeleteWorshipList("주일");
        }

        using var restarted = await RestartedListApp(folder);
        restarted.CurrentWorshipListName.Should().Be("새 이름");
        restarted.CurrentSessionNotes.Should().Be("메모");
        restarted.Queue.Should().ContainSingle();
        restarted.GetSavedWorshipLists().Should().Equal("새 이름");
        restarted.GetTrashedWorshipLists().Should().Equal("주일");
        restarted.RestoreWorshipLists(["주일"]).Should().Be(1);
        using var again = ListApp(folder);
        again.GetSavedWorshipLists().Should().BeEquivalentTo("새 이름", "주일");
    }

    [Theory]
    [InlineData("16=17>", 17)]
    [InlineData("16=9>", 9)] // the settings have its values already: no change of a setting asks for the save
    public async Task ATemplateOnTheListIsKeptEvenWhenItsFirstSaveFails(string template, int height)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "16=9>", new ServiceListEntry("D12", "찬양", "", ""));
        using (var app = await RestartedListApp(folder))
        {
            using (File.Open(ListFile(folder, "주일"), FileMode.Open, FileAccess.Read, FileShare.Read))
                (await app.ApplySessionTemplateAsync(template)).Should().BeFalse();
            app.HasPendingWorshipListSave.Should().BeTrue("closing saves it, or says that it cannot");
            (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        }

        using var restarted = await RestartedListApp(folder);
        restarted.DefaultPanelHeight.Should().Be(height);
    }
}
