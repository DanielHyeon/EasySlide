using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Axicultus.Licensing;
using Axicultus.Module;
using Axicultus.Wpf.Data;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a120, after its two reviews: looks for the running show only, the look of an info screen, the list of another working
// folder, and rules that had no test.
public partial class MainViewModelTests
{
    private static string? SavedListFormat(TempSettingsFolder folder, string name)
        => ServiceListDocument.ReadJson(File.ReadAllText(ListFile(folder, name))).FormatData;

    private static async Task ShowWithOneRegionOnly(MainViewModel app)
    {
        app.OpenOutputCommand.Execute(null);
        await app.GoLiveCommand.ExecuteAsync(null);
        app.IsShowRunning.Should().BeTrue();
        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        app.OutputShowKeyCommand(Key.R)!.Execute(null);
        app.ActiveRegionDisplay.Should().NotBe(LyricsRegionDisplay.Both, "the key changes the running show");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ALookForTheRunningShowOnly_IsNotInTheList(bool closeDuringTheShow)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "15=1>25=2>16=9>", new ServiceListEntry("D12", "찬양", "", ""));
        var template = Path.Combine(folder.Root, "look.est");
        using (var app = await RestartedListApp(folder))
        {
            var before = File.ReadAllText(ListFile(folder, "주일"));
            await ShowWithOneRegionOnly(app);
            app.HasPendingWorshipListSave.Should().BeFalse("the key is no edit of the list");
            app.WorshipListHasUnsavedChanges.Should().BeFalse();
            (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
            File.ReadAllText(ListFile(folder, "주일")).Should().Be(before);

            app.AddTextItem("글"); // the list is saved during the show for another reason
            (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
            SavedListFormat(folder, "주일").Should().Contain("25=2>");
            (await app.SaveWorshipListAsTemplateAsync("주일", template)).Should().BeTrue();
            IndividualFormatTemplateFile.LoadFormatData(template).Should().Contain("25=2>");

            if (!closeDuringTheShow)
            {
                await app.ToggleOutputLiveCommand.ExecuteAsync(null);
                app.HasPendingWorshipListSave.Should().BeFalse("nor is the end of the show");
                app.ActiveRegionDisplay.Should().Be(LyricsRegionDisplay.Both);
            }
        }

        using var restarted = await RestartedListApp(folder);
        restarted.ActiveRegionDisplay.Should().Be(LyricsRegionDisplay.Both);
    }

    [Theory]
    [InlineData("25=1>", LyricsRegionDisplay.Region2Only)]
    [InlineData("25=0>", LyricsRegionDisplay.Region1Only)] // the look that the key had made: no setting changes, and it is the list's now
    [InlineData("16=11>", LyricsRegionDisplay.Both)] // it says nothing about the regions
    public async Task ALookForTheRunningShowOnly_IsInNeitherListWhenAnotherIsOpenedDuringTheShow(string otherFormat, LyricsRegionDisplay after)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, otherFormat, new ServiceListEntry("D12", "찬양", "", ""));
        File.Move(ListFile(folder, "주일"), ListFile(folder, "수요"));
        SaveSmallList(folder, "25=2>16=9>", new ServiceListEntry("D12", "찬양", "", ""));
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("주일");
        await ShowWithOneRegionOnly(app);
        await app.LoadWorshipListAsync("수요");
        var other = File.ReadAllText(ListFile(folder, "수요"));
        await app.ToggleOutputLiveCommand.ExecuteAsync(null);
        app.IsShowRunning.Should().BeFalse();
        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();

        app.ActiveRegionDisplay.Should().Be(after);
        File.ReadAllText(ListFile(folder, "수요")).Should().Be(other, "the end of the show is no edit of the list");
        SavedListFormat(folder, "주일").Should().Contain("25=2>");
        app.AddTextItem("글");
        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        SavedListFormat(folder, "수요").Should().Contain(after == LyricsRegionDisplay.Both ? "25=2>" : otherFormat);
    }

    // The operator's own change of the same default, made in the menus while the key's look is on.
    [Fact]
    public async Task ADefaultChangedDuringTheShow_StaysAfterAKeyForTheSameLook()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "25=2>16=9>", new ServiceListEntry("D12", "찬양", "", ""));
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadWorshipListAsync("주일");
        await ShowWithOneRegionOnly(app);
        app.OutputShowKeyCommand(Key.S)!.Execute(null);

        settings.Set(AxicultusSettingKeys.LyricsMonitorRegionDisplay, LyricsRegionDisplay.Region2Only).Succeeded.Should().BeTrue();
        await app.ToggleOutputLiveCommand.ExecuteAsync(null);

        settings.Get(AxicultusSettingKeys.LyricsMonitorRegionDisplay).Should().Be(LyricsRegionDisplay.Region2Only);
        settings.Get(AxicultusSettingKeys.LyricsMonitorShadow).Should().BeFalse("that one was changed by its key only");
        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        SavedListFormat(folder, "주일").Should().Contain("25=1>");
    }

    // The key's look is the default already, so the reset changes nothing of it; the show's end must not bring the old one back.
    [Fact]
    public async Task AResetOfAllSettingsDuringTheShow_StaysAfterItsEnd()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "찬양", "", ""));
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadWorshipListAsync("주일");
        settings.Set(AxicultusSettingKeys.LyricsMonitorShadow, true).Succeeded.Should().BeTrue();
        await ShowWithOneRegionOnly(app);
        app.OutputShowKeyCommand(Key.S)!.Execute(null);
        settings.Get(AxicultusSettingKeys.LyricsMonitorShadow).Should().BeFalse();
        settings.RestoreDefaults().Succeeded.Should().BeTrue();
        await app.ToggleOutputLiveCommand.ExecuteAsync(null);
        settings.Get(AxicultusSettingKeys.LyricsMonitorShadow).Should().BeFalse();
    }

    [Fact]
    public async Task ALookTemplateSavedDuringTheShow_HoldsTheOperatorsLook()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        settings.Set(AxicultusSettingKeys.LyricsMonitorShadow, true).Succeeded.Should().BeTrue();
        var store = new InMemoryAppearanceTemplateStore();
        using var app = CreateSut(settings: settings, appearanceTemplates: store);
        app.OpenOutputCommand.Execute(null);
        await app.GoLiveCommand.ExecuteAsync(null);
        app.OutputShowKeyCommand(Key.S)!.Execute(null);
        settings.Get(AxicultusSettingKeys.LyricsMonitorShadow).Should().BeFalse("precondition: the key's look is on");
        app.NewAppearanceTemplateName = "주일";
        await app.SaveAppearanceTemplateCommand.ExecuteAsync(null);
        (await store.LoadAsync("주일"))!.Shadow.Should().BeTrue();
    }

    // ---- the open list belongs to the working folder it was read from ----

    [Theory]
    [InlineData("colour")]
    [InlineData("row")]
    [InlineData("notes")]
    [InlineData("together")] // a format that comes with the folder, in one change of the options
    public async Task AfterAnotherWorkingFolder_NothingIsSavedOverItsListOfTheSameName(string edit)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "29=-1>", new ServiceListEntry("D12", "찬양", "", ""));
        var other = Path.Combine(folder.Root, "Other");
        var otherList = Path.Combine(other, "Admin", "WorshipLists", "Json", "주일.json");
        Directory.CreateDirectory(Path.GetDirectoryName(otherList)!);
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, "", "", [new("D99", "다른 폴더", "", "")]).Save(otherList);
        string before = File.ReadAllText(otherList), own = File.ReadAllText(ListFile(folder, "주일"));
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadInitialSelectedWorshipListIfQueueEmptyAsync();
        app.CurrentWorshipListName.Should().Be("주일");

        if (edit == "together")
            settings.SetValues(new System.Collections.Generic.Dictionary<string, object>
            {
                [AxicultusSettingKeys.WorkingFolder.Id] = other, [AxicultusSettingKeys.PanelHeightPercent.Id] = 17,
            }).Succeeded.Should().BeTrue();
        else settings.Set(AxicultusSettingKeys.WorkingFolder, other).Succeeded.Should().BeTrue();
        app.StatusText.Should().Be(Axicultus.Wpf.Localization.UiText.Format("MainViewModel", "ListOfAnotherFolder", "주일"));
        app.Queue.Should().ContainSingle("the rows stay on screen");
        if (edit == "colour") app.ApplyTextColorHexCommand.Execute("#123456");
        if (edit == "row") app.AddTextItem("글");
        if (edit == "notes") app.SessionNotesEditor.SetNotes("", "메모");
        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        await app.QuickSaveWorshipListAsync();

        File.ReadAllText(otherList).Should().Be(before);
        File.ReadAllText(ListFile(folder, "주일")).Should().Be(own);
        app.HasUnnamedWorshipListChanges.Should().Be(edit == "row", "closing asks about the rows that no list has");

        await app.SaveWorshipListAsync("새 목록");
        app.CurrentWorshipListName.Should().Be("새 목록");
        File.Exists(Path.Combine(Path.GetDirectoryName(otherList)!, "새 목록.json")).Should().BeTrue();
        await app.LoadWorshipListAsync("주일");
        app.AddTextItem("글");
        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        File.ReadAllText(otherList).Should().NotBe(before, "it is the open list now");
    }

    [Fact]
    public async Task TheSameWorkingFolderWrittenInAnotherWay_LeavesTheOpenListAsItIs()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "찬양", "", ""));
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadWorshipListAsync("주일");
        settings.Set(AxicultusSettingKeys.WorkingFolder, Path.Combine(folder.Root, "WORK") + "\\").Succeeded.Should().BeTrue();
        app.CurrentWorshipListName.Should().Be("주일");
    }

    // ---- the look of an info screen row ----

    private static async Task<(string Esi, InfoScreenStore Store, Func<Task<MainViewModel>> Start)> InfoScreenList(TempSettingsFolder folder, string text = "old")
    {
        var esi = Path.Combine(SharedListFolder(folder).Settings.Get(AxicultusSettingKeys.WorkingFolder), "InfoScreens", "notice.esi");
        Directory.CreateDirectory(Path.GetDirectoryName(esi)!);
        await File.WriteAllBytesAsync(esi, Utf8(EsiHead + text + EsiTail("")));
        var start = await OneRowList(folder, "I1", esi);
        return (esi, new InfoScreenStore(Path.Combine(folder.Root, "profile"), folder.CreateSettings()), start);
    }

    private static async Task SaveListWithANote(MainViewModel sut, string note)
    {
        sut.SessionNotesEditor.SetNotes("", note).Should().BeTrue();
        (await sut.SavePendingWorshipListChangesAsync()).Should().BeTrue();
    }

    private static ServiceListEntry SavedRow(TempSettingsFolder folder)
        => ServiceListDocument.ReadJson(File.ReadAllText(ListFile(folder, "성탄"))).Items.Single();

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, true)]
    [InlineData(true, false)] // the row's look is switched off, which is the operator's choice
    public async Task InfoScreenRow_WithoutALookOfItsOwn_ShowsTheNewLookOfTheLibrary(bool listSavedBefore, bool looksOn)
    {
        using var folder = TempSettingsFolder.Create();
        var (_, store, start) = await InfoScreenList(folder);
        using (var sut = await start())
        {
            sut.Queue[0].FormatData.Should().Contain("29=-256>");
            if (!looksOn) sut.ToggleUseIndividualFormattingCommand.Execute(null);
            if (listSavedBefore) await SaveListWithANote(sut, "memo");
            SavedRow(folder).FormatData.Should().BeEmpty("the look is the file's");

            await store.SaveAsync("notice", (await store.LoadAsync("notice"))! with { ColorArgb = -65536 });
            sut.RereadInfoScreenRows();
            sut.Queue[0].FormatData.Should().Contain("29=-65536>");
            sut.WorshipListHasUnsavedChanges.Should().BeFalse("the list holds only the file's path");
        }

        using var second = await start();
        second.Queue[0].FormatData.Should().Contain("29=-65536>");
        second.Queue[0].UseIndividualFormatting.Should().Be(looksOn);
    }

    [Fact]
    public async Task InfoScreenRow_ALookOfItsOwn_StaysWhenTheLibraryChangesTheFile()
    {
        using var folder = TempSettingsFolder.Create();
        var (esi, store, start) = await InfoScreenList(folder);
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, null, "", [new ServiceListEntry("I1", esi, "", "29=-16711936>")]).Save(ListFile(folder, "성탄"));
        using (var sut = await start())
        {
            await store.SaveAsync("notice", new InfoScreenDto("new words", ColorArgb: -65536));
            sut.RereadInfoScreenRows();
            sut.Queue[0].Lyrics.Should().Be("new words");
            sut.Queue[0].FormatData.Should().Be("29=-16711936>");
            await SaveListWithANote(sut, "memo");
        }

        SavedRow(folder).FormatData.Should().Be("29=-16711936>");
        using var second = await start();
        second.Queue[0].Lyrics.Should().Be("new words");
        second.Queue[0].FormatData.Should().Be("29=-16711936>");
    }

    // A list saved by an earlier build holds a copy of the file's look, and nothing tells it from the operator's own: a copy
    // that is still the file's follows the file from now on; any other stays, so that no chosen look is lost.
    [Theory]
    [InlineData("29=-256>155=2>", "")]
    [InlineData("29=-1>", "29=-1>")]
    public async Task InfoScreenRow_OfAListOfAnEarlierBuild_FollowsTheFileOnlyWhileItsLookIsTheFiles(string inTheList, string savedAfter)
    {
        using var folder = TempSettingsFolder.Create();
        var (esi, _, start) = await InfoScreenList(folder);
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, null, "", [new ServiceListEntry("I1", esi, "", inTheList)]).Save(ListFile(folder, "성탄"));
        using var sut = await start();
        sut.Queue[0].FormatData.Should().Be(inTheList);
        await SaveListWithANote(sut, "memo");
        SavedRow(folder).FormatData.Should().Be(savedAfter);
    }

    [Fact]
    public async Task InfoScreenRow_OnAir_TakesTheLibrarysNewLookAndIsStillTheOutputsRow()
    {
        using var folder = TempSettingsFolder.Create();
        var (_, store, start) = await InfoScreenList(folder);
        using var sut = await start();
        await sut.GoLiveCommand.ExecuteAsync(null);

        await store.SaveAsync("notice", (await store.LoadAsync("notice"))! with { Text = "new words", ColorArgb = -65536 });
        sut.RereadInfoScreenRows();

        sut.OutputItem!.Lyrics.Should().Be("new words");
        sut.OutputItem.FormatData.Should().Contain("29=-65536>");
        sut.IsOutputRow(sut.Queue[0]).Should().BeTrue();
        sut.LiveRow.Should().BeSameAs(sut.Queue[0]);
        sut.Session.Current.CurrentItemBodyText.Should().Contain("new words");
    }

    // The rows of the recovery file, which has the look and not whose it is.
    [Fact]
    public async Task InfoScreenRow_RecoveredAfterACrash_StillFollowsItsFile()
    {
        using var folder = TempSettingsFolder.Create();
        var (_, store, start) = await InfoScreenList(folder);
        using var sut = await start();
        var kept = System.Text.Json.JsonSerializer.Deserialize<LiveQueueItem>(System.Text.Json.JsonSerializer.Serialize(sut.Queue[0]))!;
        kept.FileFormatData.Should().BeNull();
        sut.LoadRecoveredQueue([kept], "성탄").Should().BeTrue();

        await store.SaveAsync("notice", (await store.LoadAsync("notice"))! with { ColorArgb = -65536 });
        sut.RereadInfoScreenRows();

        sut.Queue[0].FormatData.Should().Contain("29=-65536>");
    }

    // ---- the library's info screen window ----

    [Fact]
    public async Task InfoScreenLibrary_DoesNotWriteOverAFileThatChangedAfterItWasOpened()
    {
        using var folder = TempSettingsFolder.Create();
        var (esi, store, _) = await InfoScreenList(folder);
        var vm = new NoticeScreenViewModel((_, _) => true, () => { }, store: store) { SelectedScreen = "notice" };
        await vm.OpenCommand.ExecuteAsync(null);
        vm.Bold = true;
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.Italic = true;
        await vm.SaveAsCommand.ExecuteAsync(null);
        vm.HasChanges.Should().BeFalse("its own saves are no change of another program");

        var elsewhere = Utf8(EsiHead + "from Axicultuss" + EsiTail(""));
        await File.WriteAllBytesAsync(esi, elsewhere);
        vm.Underline = true;
        await vm.SaveAsCommand.ExecuteAsync(null);

        (await File.ReadAllBytesAsync(esi)).Should().Equal(elsewhere);
        vm.StatusText.Should().Contain(Axicultus.Wpf.Localization.UiText.Get("MainViewModel", "TextFileChangedElsewhere"));
        vm.HasChanges.Should().BeTrue("the window stays open and asks at a close");
    }

    [Theory]
    [InlineData("[1]\r\nwords")]
    [InlineData("[1]\r\n\r\nwords")]
    [InlineData("[1]\r\n[2]\r\nwords")]
    [InlineData("[1]\r\n[1]\r\nwords")]
    [InlineData("[1]\r\n[notice] words")]
    [InlineData("[chorus]\r\nwords")]
    [InlineData("[1] words")]
    [InlineData("\r\n[1]\r\nwords")]
    [InlineData("words\r\n")]
    [InlineData("")]
    public async Task InfoScreenLibrary_ANewLookLeavesEveryWordOfTheFile(string body)
    {
        using var folder = TempSettingsFolder.Create();
        var (esi, store, _) = await InfoScreenList(folder);
        await File.WriteAllBytesAsync(esi, Utf8(EsiHead + body + EsiTail("0;0;C")));
        await store.SaveAsync("notice", (await store.LoadAsync("notice"))! with { ColorArgb = -65536 });
        (await File.ReadAllTextAsync(esi)).Should().Contain("<Contents>" + body + "</Contents>");
    }

    [Theory]
    [InlineData("[1]\r\n[2]\r\nwords", "[2]\nnew", "[1]\r\n[2]\r\nnew")]
    [InlineData("[1]\r\n[2]\r\nwords", "[1]\n[2]\nwords", "[1]\r\n[2]\r\nwords")] // the operator typed the heading he does not see
    [InlineData("[1]\r\nwords", "[chorus]\nwords", "[chorus]\r\nwords")]
    public async Task InfoScreenLibrary_NewWordsKeepTheHeadingThatWasNotShown(string body, string typed, string saved)
    {
        using var folder = TempSettingsFolder.Create();
        var (esi, store, _) = await InfoScreenList(folder, body);
        await store.SaveAsync("notice", (await store.LoadAsync("notice"))! with { Text = typed });
        (await File.ReadAllTextAsync(esi)).Should().Contain("<Contents>" + saved + "</Contents>");
    }

    // ---- rules of the first round that had no test ----

    [Fact]
    public async Task ADefaultFormatChangedWhileTheListIsBeingWrittenIsSavedToo()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "16=9>", new ServiceListEntry("D12", "찬양", "", ""));
        using (var app = ListApp(folder, out _, out var store))
        {
            await app.LoadWorshipListAsync("주일");
            app.DefaultPanelHeight = 13;
            var writing = true;
            // The store asks for the folder names once the save has taken the format and before it writes.
            store.FolderName = _ => { if (writing) app.DefaultPanelHeight = 17; writing = false; return ""; };
            await app.SaveWorshipListAsync("주일");
            SavedListFormat(folder, "주일").Should().Contain("16=13>");
            app.HasPendingWorshipListSave.Should().BeTrue("the file holds the format from before");
            (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        }

        using var restarted = await RestartedListApp(folder);
        restarted.DefaultPanelHeight.Should().Be(17);
    }

    // While list A is on screen: what list B sets is no edit of A.
    [Fact]
    public async Task TheFormatsOfAListBeingOpenedAreNoEditOfTheOneOnScreen()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "16=13>", new ServiceListEntry("D12", "찬양", "", ""));
        File.Move(ListFile(folder, "주일"), ListFile(folder, "수요"));
        SaveSmallList(folder, "16=9>", new ServiceListEntry("D12", "찬양", "", ""));
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("주일");
        var pending = false;
        app.PropertyChanged += (_, _) => pending |= app.HasPendingWorshipListSave;
        app.WorshipListSaveScheduler = _ => pending = true;

        await app.LoadWorshipListAsync("수요");

        app.DefaultPanelHeight.Should().Be(13);
        pending.Should().BeFalse();
    }

    [Theory]
    [InlineData(LicenceGateKind.Grace, false)]
    [InlineData(LicenceGateKind.Locked, false)]
    [InlineData(LicenceGateKind.Valid, true)]
    public async Task AChangedDefaultFormatIsAnEditOfTheListOnlyWhereEditsAreAllowed(LicenceGateKind kind, bool saved)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "16=9>", new ServiceListEntry("T1", "글", "", "") { Text = "글" });
        var (settings, _) = SharedListFolder(folder);
        using var app = CreateSut(seedSampleQueue: false, settings: settings, licence: LicenceOf(kind),
            worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        await app.LoadWorshipListAsync("주일");
        app.CurrentWorshipListName.Should().Be("주일");

        app.DefaultPanelHeight = 17;

        app.HasPendingWorshipListSave.Should().Be(saved);
        app.WorshipListHasUnsavedChanges.Should().Be(saved);
    }

    [Fact]
    public async Task PassageRow_InAnotherVersion_HasThePageLayoutOfThatVersion()
    {
        using var folder = TempSettingsFolder.Create();
        using var sut = await (await OneRowList(folder, "B0;kjv.db;" + Passage, "Genesis 1:1-2 (KJV)"))();
        static SongFolderSummary Folder(int no, int points) => new(no, "f" + no, true, 0, SlideLayout: new SongPageLayout(points, "", 0, 0, 0, 0, 1, 100, 0));
        sut.Library.Folders.Add(Folder(1, 31));
        sut.Library.Folders.Add(Folder(2, 57));
        var niv = sut.Bible.Versions.Single(v => v.Name == "NIV");
        sut.Bible.Versions[sut.Bible.Versions.IndexOf(niv)] = niv = niv with { SongFolderNo = 2 };

        sut.ChangeSelectedBibleVersions(niv, null).Should().BeTrue();

        sut.Queue[0].SongLayout!.FontPoints.Should().Be(57);
    }

    [Fact]
    public async Task NotesTypedWhileTheListGoesToACopyStay()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "찬양", "", ""));
        using (var app = ListApp(folder, out _, out var store))
        {
            await app.LoadWorshipListAsync("주일");
            SaveSmallList(folder, "", new ServiceListEntry("D12", "Axicultuss", "", "")); // changed by the other program
            app.SessionNotesEditor.SetNotes("", "처음").Should().BeTrue();
            store.FolderName = _ => { app.SessionNotesEditor.SetNotes("", "나중"); return ""; };
            await app.SaveWorshipListAsync("주일");

            app.CurrentWorshipListName.Should().Be("주일 (WPF)");
            app.CurrentSessionNotes.Should().Be("나중");
            store.FolderName = null;
            (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        }

        ServiceListDocument.ReadJson(File.ReadAllText(ListFile(folder, "주일 (WPF)"))).Notes.Should().Be("나중");
    }

    // ---- a row's editor saves into the row it was opened for ----

    // The rotation goes on to the next row while the window is open.
    [Fact]
    public async Task PassageEditor_SavesIntoItsRow_AfterTheRotationWentOn()
    {
        using var folder = TempSettingsFolder.Create();
        using var sut = await (await OneRowList(folder, "B0;kjv.db;" + Passage, "Genesis 1:1-2 (KJV)"))();
        sut.AddBibleSelection(new BibleSelection("0;kjv.db;;1;1;1;1;2;", "Second (KJV)"));
        sut.OpenOutputCommand.Execute(null);
        sut.SelectedItem = sut.Queue[0];
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.ActiveAutoRotateMode = AutoRotateMode.GroupRepeat;
        sut.SelectedItem = sut.Queue[0];
        var edited = sut.Queue[0];
        for (int i = 0; i < 6 && ReferenceEquals(sut.SelectedItem, sut.Queue[0]); i++) sut.AdvanceAutoRotation();
        sut.SelectedItem.Should().BeSameAs(sut.Queue[1], "precondition");
        var next = sut.Queue[1];
        sut.SelectedBibleVersions(edited).Region1!.Name.Should().Be("KJV");
        sut.SelectedBibleVersions(next).Region1.Should().NotBeNull();

        sut.ChangeSelectedBibleVersions(sut.Bible.Versions.Single(v => v.Name == "NIV"), null, edited).Should().BeTrue();

        sut.Queue[0].Title.Should().Contain("NIV");
        sut.Queue[1].Should().BeSameAs(next);
        sut.SelectedItem.Should().BeSameAs(next, "the selection stays where the rotation put it");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // the row was taken out of the list
    public async Task TextEditor_SavesIntoItsRowOrNotAtAll(bool removed)
    {
        using var folder = TempSettingsFolder.Create();
        var path = Path.Combine(folder.Root, "a.txt");
        await File.WriteAllTextAsync(path, "first");
        using var sut = await (await OneRowList(folder, "T1", path))();
        sut.AddTextItem("other words");
        var edited = sut.Queue[0];
        sut.SelectedItem = sut.Queue[1];
        var other = sut.Queue[1];
        if (removed) sut.Queue.RemoveAt(0);

        sut.UpdateSelectedTextQueueItem(null, "changed", "first", edited).Should().Be(!removed);

        (await File.ReadAllTextAsync(path)).Should().Be(removed ? "first" : "changed");
        sut.Queue[^1].Should().BeSameAs(other);
        sut.SelectedItem.Should().BeSameAs(other);
        if (removed) sut.StatusText.Should().Be(Axicultus.Wpf.Localization.UiText.Get("MainViewModel", "EditedRowGone"));
        else sut.Queue[0].Lyrics.Should().Be("changed");
    }

    [Fact]
    public async Task PassageEditor_OfARowThatIsGone_ChangesNoOther()
    {
        using var folder = TempSettingsFolder.Create();
        using var sut = await (await OneRowList(folder, "B0;kjv.db;" + Passage, "Genesis 1:1-2 (KJV)"))();
        sut.AddBibleSelection(new BibleSelection("0;kjv.db;;1;1;1;1;2;", "Second (KJV)"));
        var edited = sut.Queue[0];
        sut.Queue.RemoveAt(0);
        sut.SelectedItem = sut.Queue[0];
        sut.ChangeSelectedBibleVersions(sut.Bible.Versions.Single(v => v.Name == "NIV"), null, edited).Should().BeFalse();
        sut.Queue.Single().Title.Should().Be("Second (KJV)");
        sut.StatusText.Should().Be(Axicultus.Wpf.Localization.UiText.Get("MainViewModel", "EditedRowGone"));
    }

    // The same song twice: the number of the song does not tell the rows apart.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SongEditor_SavesIntoItsRowOrNotAtAll(bool removed)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "찬양", "", ""), new ServiceListEntry("D12", "찬양", "", ""));
        using var sut = ListApp(folder);
        await sut.LoadWorshipListAsync("주일");
        var edited = sut.Queue[0];
        var other = sut.Queue[1];
        sut.SelectedItem = other;
        if (removed) sut.Queue.RemoveAt(0);

        sut.UpdateSelectedSongQueueItem(SongWithALook with { Lyrics = "[1]\nnew" }, "1", null, edited).Should().Be(!removed);

        sut.Queue[^1].Should().BeSameAs(other);
        sut.SelectedItem.Should().BeSameAs(other);
        if (!removed) sut.Queue[0].Lyrics.Should().Contain("new");
    }

    // The row's editor says so before it opens: the words it shows are the older ones.
    [Theory]
    [InlineData(-1, true)]
    [InlineData(-9, false)]
    [InlineData(null, false)]
    public async Task InfoScreenRow_ANewerEditOfTheLibraryBesideItsFileIsKnown(int? editAge, bool newer)
    {
        using var folder = TempSettingsFolder.Create();
        var (esi, store, _) = await InfoScreenList(folder);
        File.SetLastWriteTimeUtc(esi, DateTime.UtcNow.AddDays(-5));
        var profile = Path.Combine(folder.Root, "profile");
        Directory.CreateDirectory(profile);
        if (editAge is { } days)
        {
            var edit = Path.Combine(profile, "notice.json");
            await File.WriteAllTextAsync(edit, "{\"Text\":\"library edit\"}");
            File.SetLastWriteTimeUtc(edit, DateTime.UtcNow.AddDays(days));
        }

        store.HasNewerEditThan(esi).Should().Be(newer);
        store.HasNewerEditThan(Path.Combine(folder.Root, "elsewhere", "notice.esi")).Should().BeFalse("it is not the library's file");
        store.HasNewerEditThan(null).Should().BeFalse();
    }

    // ---- the text window ----

    [Theory]
    [InlineData("text", false, 1, true)]
    [InlineData("text", true, 1, false)]
    [InlineData("title", false, 1, true)]
    [InlineData("nothing", false, 0, false)]
    public void TextWindow_AsksAboutTypedWordsOnly(string changed, bool lose, int asks, bool staysOpen) => StaHelper.RunOnSta(() =>
    {
        int asked = 0;
        bool closed = false;
        var window = new WorshipTextItemEditorWindow("title", "one\r\ntwo\nthree", (_, _) => null) { ConfirmDiscard = () => { asked++; return lose; } };
        window.Closed += (_, _) => closed = true;
        var boxes = ((System.Windows.Controls.Grid)window.Content).Children.OfType<System.Windows.Controls.TextBox>().ToList();
        if (changed == "title") boxes[0].Text += "!";
        if (changed == "text") boxes[1].Text += "!";
        window.Close();
        (asked, closed).Should().Be((asks, !staysOpen));
        if (!staysOpen) return;
        window.ItemText.Should().Contain("three");
        window.ConfirmDiscard = () => true;
        window.Close();
        closed.Should().BeTrue();
    });

    // ---- one change of all looks ----

    [Fact]
    public async Task OutputLooks_ResetAndTemplate_AreOneChangeAndHoldNoKeyOfTheShow()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "25=2>16=9>", new ServiceListEntry("D12", "찬양", "", ""));
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadWorshipListAsync("주일");
        settings.SetValues(new System.Collections.Generic.Dictionary<string, object>
        {
            [AxicultusSettingKeys.LyricsMonitorFontSize.Id] = 72, [AxicultusSettingKeys.LyricsMonitorBold.Id] = true, [AxicultusSettingKeys.LyricsMonitorShadow.Id] = true,
        }).Succeeded.Should().BeTrue();
        await ShowWithOneRegionOnly(app);
        app.OutputShowKeyCommand(Key.S)!.Execute(null);
        settings.Get(AxicultusSettingKeys.LyricsMonitorShadow).Should().BeFalse("precondition: the key's look is on");
        LyricsAppearanceTemplate.Capture(app.SettingsWithoutShowKeys()).Shadow.Should().BeTrue();
        settings.Get(AxicultusSettingKeys.LyricsMonitorShadow).Should().BeFalse("the show goes on as it is");

        var changes = new System.Collections.Generic.List<SettingsChangedEventArgs>();
        settings.SettingsChanged += (_, args) => changes.Add(args);
        app.ResetOutputAppearanceCommand.Execute(null);

        changes.Count(c => c.ChangedKeys.Contains(AxicultusSettingKeys.LyricsMonitorFontSize.Id) || c.ChangedKeys.Contains(AxicultusSettingKeys.LyricsMonitorBold.Id))
            .Should().Be(1, "the output follows once");
        settings.Get(AxicultusSettingKeys.LyricsMonitorFontSize).Should().Be(AxicultusSettingKeys.LyricsMonitorFontSize.DefaultValue);
        await app.ToggleOutputLiveCommand.ExecuteAsync(null);
        settings.Get(AxicultusSettingKeys.LyricsMonitorShadow).Should().Be(AxicultusSettingKeys.LyricsMonitorShadow.DefaultValue, "the end of the show undoes no reset");
    }

    // The library's list of the folder on screen, when the database cannot be read.
    [Fact]
    public async Task ASongRowWithoutAFormat_ReadFromTheLibrary_HasNotTheSongsOwn()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "찬양", "", ""));
        var (settings, _) = SharedListFolder(folder);
        using var app = CreateSut(seedSampleQueue: false, settings: settings,
            worshipLists: new WorshipListStore(Path.Combine(folder.Root, "Own"), settings));
        app.Library.Songs.Add(SongWithALook);
        await app.LoadWorshipListAsync("주일");
        app.Queue.Single().Lyrics.Should().Be("[1]\n가사", "the song is the library's");
        app.Queue.Single().FormatData.Should().BeNullOrEmpty();
    }
}
