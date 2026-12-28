using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using Axicultus.Module;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Shell;

// a120, after the review of its first fixes: the end of a show by the close of the output, a change of the working folder
// while something is being kept, and a start with a settings file that is held.
public partial class MainViewModelTests
{
    // ---- looks for the running show only ----

    public static TheoryData<Key> ShowKeys() => [Key.D, Key.H, Key.R, Key.S, Key.O, Key.I, Key.V, Key.N];

    [Theory]
    [MemberData(nameof(ShowKeys))]
    public async Task TheCloseOfTheOutput_EndsTheLooksOfTheShowKeys(Key key)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "25=2>16=9>", new ServiceListEntry("D12", "찬양", "", ""));
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadWorshipListAsync("주일");
        app.OpenOutputCommand.Execute(null);
        await app.GoLiveCommand.ExecuteAsync(null);
        var before = System.Text.Json.JsonSerializer.Serialize(settings.Current);
        app.OutputShowKeyCommand(key)!.Execute(null);
        System.Text.Json.JsonSerializer.Serialize(settings.Current).Should().NotBe(before, "precondition");

        await app.CloseOutputCommand.ExecuteAsync(null);

        app.IsShowRunning.Should().BeFalse();
        System.Text.Json.JsonSerializer.Serialize(settings.Current).Should().Be(before);
    }

    // The key's look is for the running show, so its end is no choice of the default that was in use since the held start.
    [Theory]
    [InlineData(false)]
    [InlineData(true)] // the operator chose the look himself, for the show and after it
    public async Task AfterAHeldStart_AShowKeyChoosesNothing(bool chosen)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        folder.CreateSettings().Set(AxicultusSettingKeys.LyricsMonitorRegionDisplay, LyricsRegionDisplay.Region1Only);
        var hold = HoldTheSettings(folder);
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadWorshipListAsync("주일");
        hold.Dispose();
        app.OpenOutputCommand.Execute(null);
        await app.GoLiveCommand.ExecuteAsync(null);
        app.OutputShowKeyCommand(Key.R)!.Execute(null);
        folder.CreateSettings().Get(AxicultusSettingKeys.LyricsMonitorRegionDisplay).Should().Be(LyricsRegionDisplay.Region1Only, "the key's look is in no file");
        if (chosen) settings.Set(AxicultusSettingKeys.LyricsMonitorRegionDisplay, LyricsRegionDisplay.Both);

        await app.ToggleOutputLiveCommand.ExecuteAsync(null);
        settings.Set(AxicultusSettingKeys.JumpToB, 6);

        var expected = chosen ? LyricsRegionDisplay.Both : LyricsRegionDisplay.Region1Only;
        settings.Get(AxicultusSettingKeys.LyricsMonitorRegionDisplay).Should().Be(expected);
        folder.CreateSettings().Get(AxicultusSettingKeys.LyricsMonitorRegionDisplay).Should().Be(expected);
    }

    // The window keeps its place and columns by itself, also during the show.
    [Fact]
    public async Task WhatTheProgramSavesDuringTheShow_LeavesTheLooksOfTheShowKeysToItsEnd()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "25=2>16=9>", new ServiceListEntry("D12", "찬양", "", ""));
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadWorshipListAsync("주일");
        app.OpenOutputCommand.Execute(null);
        await app.GoLiveCommand.ExecuteAsync(null);
        var before = settings.Get(AxicultusSettingKeys.LyricsMonitorShadow);
        app.OutputShowKeyCommand(Key.S)!.Execute(null);
        settings.Get(AxicultusSettingKeys.LyricsMonitorShadow).Should().Be(!before, "precondition");

        settings.Set(AxicultusSettingKeys.MainWindowWidth, 1234, SettingsChangeSource.App).Succeeded.Should().BeTrue();
        await app.CloseOutputCommand.ExecuteAsync(null);

        settings.Get(AxicultusSettingKeys.LyricsMonitorShadow).Should().Be(before);
    }

    // ---- another working folder ----

    // The same name in the other folder, with other rows.
    private static (string Folder, string List) OtherFolderWithTheSameName(TempSettingsFolder folder)
    {
        string other = Path.Combine(folder.Root, "Other"), list = Path.Combine(other, "Admin", "WorshipLists", "Json", "주일.json");
        Directory.CreateDirectory(Path.GetDirectoryName(list)!);
        new ServiceListDocument(ServiceListDocument.CurrentVersion, null, "", "", [new("D99", "다른 폴더", "", "")]).Save(list);
        return (other, list);
    }

    // Settings whose working folder changes at the moment a save asks for them from its worker thread.
    public class FolderChangesUnderTheWorker : System.Reflection.DispatchProxy
    {
        private readonly int _operator = Environment.CurrentManagedThreadId;
        private SettingsService _settings = null!;
        private string _other = "";

        internal static ISettingsService Create(string own, string other)
        {
            var proxy = Create<ISettingsService, FolderChangesUnderTheWorker>();
            var changes = (FolderChangesUnderTheWorker)(object)proxy;
            changes._settings = new SettingsService(new SettingsServiceOptions(Path.Combine(own, "none.json"), own) { Persist = false });
            changes._settings.Set(AxicultusSettingKeys.WorkingFolder, own);
            changes._other = other;
            return proxy;
        }

        protected override object? Invoke(System.Reflection.MethodInfo? method, object?[]? args)
        {
            if (Environment.CurrentManagedThreadId != _operator) _settings.Set(AxicultusSettingKeys.WorkingFolder, _other);
            return method!.Invoke(_settings, args);
        }
    }

    [Fact]
    public async Task ASaveOnItsWayWhenTheWorkingFolderChanges_GoesToTheFolderItWasMadeFor()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "29=-1>", new ServiceListEntry("D12", "x", "", ""));
        var (other, otherList) = OtherFolderWithTheSameName(folder);
        string before = File.ReadAllText(otherList), mine = File.ReadAllText(ListFile(folder, "주일"));
        var store = new WorshipListStore(Path.Combine(folder.Root, "Own"), FolderChangesUnderTheWorker.Create(Path.Combine(folder.Root, "Work"), other));

        await store.SaveSessionAsync("주일", [new LiveQueueItem("t", "new row", LiveItemKinds.Song)], "29=-9>", "");

        File.ReadAllText(otherList).Should().Be(before);
        File.ReadAllText(ListFile(folder, "주일")).Should().NotBe(mine);
    }

    [Fact]
    public async Task APraiseBookOnItsWayWhenTheWorkingFolderChanges_GoesToTheFolderItWasMadeFor()
    {
        using var folder = TempSettingsFolder.Create();
        string own = Path.Combine(folder.Root, "Work"), other = Path.Combine(folder.Root, "Other");
        Directory.CreateDirectory(own);
        Directory.CreateDirectory(other);

        await new PraiseBookStore(Path.Combine(folder.Root, "Own"), FolderChangesUnderTheWorker.Create(own, other)).SaveAsync("book", []);

        Directory.GetFiles(own, "book.json", SearchOption.AllDirectories).Should().ContainSingle();
        Directory.GetFiles(other, "book.json", SearchOption.AllDirectories).Should().BeEmpty();
    }

    // A name that is none is an answer of the save, as before, and no error where it is called.
    [Fact]
    public async Task ASaveUnderANameThatIsNone_FailsInItsTask()
    {
        using var folder = TempSettingsFolder.Create();
        var store = new WorshipListStore(Path.Combine(folder.Root, "Own"), folder.CreateSettings());
        Task save = null!;
        ((Action)(() => save = store.SaveSessionAsync("a\0b", [], null, null))).Should().NotThrow();
        await ((Func<Task>)(() => save)).Should().ThrowAsync<ArgumentException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("old unnamed notes")]
    public async Task NotesTypedJustBeforeTheWorkingFolderChanges_AreKeptAndTold(string unnamed)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        var (other, _) = OtherFolderWithTheSameName(folder);
        using var app = ListApp(folder, out var settings, out _);
        if (unnamed.Length > 0) app.SessionNotesEditor.SetNotes("", unnamed).Should().BeTrue();
        (await app.LoadInitialSelectedWorshipListIfQueueEmptyAsync()).Should().BeTrue();
        app.SessionNotesEditor.SetNotes("", "typed now").Should().BeTrue();

        settings.Set(AxicultusSettingKeys.WorkingFolder, other).Succeeded.Should().BeTrue();

        app.CurrentSessionNotes.Should().StartWith(unnamed).And.EndWith("typed now");
        app.HasPendingWorshipListSave.Should().BeFalse("there is no list to save into");
        app.StatusText.Should().Contain(Axicultus.Wpf.Localization.UiText.Get("MainViewModel", "NotesKeptUnnamed"));
    }

    [Fact]
    public async Task NotesTypedJustBeforeTheWorkingFolderChanges_ThatCannotBeKept_AreInTheStatusLine()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        var (other, _) = OtherFolderWithTheSameName(folder);
        using var app = ListApp(folder, out var settings, out _);
        app.SessionNotesEditor.SetNotes("", "old unnamed notes").Should().BeTrue();
        var notes = (string)typeof(WorshipSessionNotesService).GetField("_directory", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(app.SessionNotes)!;
        using var held = new FileStream(Directory.GetFiles(notes).Should().ContainSingle().Subject, FileMode.Open, FileAccess.Read, FileShare.Read);
        (await app.LoadInitialSelectedWorshipListIfQueueEmptyAsync()).Should().BeTrue();
        app.SessionNotesEditor.SetNotes("", "typed now").Should().BeTrue();

        settings.Set(AxicultusSettingKeys.WorkingFolder, other).Succeeded.Should().BeTrue();

        app.StatusText.Should().Contain("typed now");
        app.CurrentSessionNotes.Should().Be("old unnamed notes");
    }

    [Fact]
    public async Task NotesThatAreInTheListsFile_AreNotCopiedWhenTheWorkingFolderChanges()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        var (other, _) = OtherFolderWithTheSameName(folder);
        using var app = ListApp(folder, out var settings, out _);
        (await app.LoadInitialSelectedWorshipListIfQueueEmptyAsync()).Should().BeTrue();
        app.SessionNotesEditor.SetNotes("", "saved notes").Should().BeTrue();
        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
        settings.Set(AxicultusSettingKeys.WorkingFolder, other).Succeeded.Should().BeTrue();
        app.CurrentSessionNotes.Should().BeEmpty();
        app.StatusText.Should().Be(Axicultus.Wpf.Localization.UiText.Format("MainViewModel", "ListOfAnotherFolder", "주일"));
    }

    // ---- a start with a settings file that is held ----

    private static string SettingsFileOf(TempSettingsFolder folder) => Directory.GetFiles(folder.Root, "settings.json", SearchOption.AllDirectories).Single();

    // The church's settings: the list "Christmas" was open, song folder 4.
    private static FileStream HoldTheSettings(TempSettingsFolder folder)
    {
        var before = folder.CreateSettings();
        before.SetValues(new Dictionary<string, object>
        {
            [AxicultusSettingKeys.CurrentWorshipListName.Id] = "Christmas", [AxicultusSettingKeys.SelectedSongFolderNo.Id] = 4,
            [AxicultusSettingKeys.MainWindowWidth.Id] = 1234, [AxicultusSettingKeys.MainLiveListPercent.Id] = 33,
            [AxicultusSettingKeys.WorkingFolder.Id] = Path.Combine(folder.Root, "Work"),
        }).Succeeded.Should().BeTrue();
        return new FileStream(SettingsFileOf(folder), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Theory]
    [InlineData(false, "Christmas")]
    [InlineData(true, "주일")] // the operator opened that list
    public async Task AfterAHeldStart_WhatTheProgramOpenedByItselfIsNoChoiceOfTheOperator(bool byHand, string name)
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        var hold = HoldTheSettings(folder);
        using var app = ListApp(folder, out var settings, out _);
        if (byHand) await app.LoadWorshipListAsync("주일");
        else (await app.LoadInitialSelectedWorshipListIfQueueEmptyAsync()).Should().BeTrue();
        app.CurrentWorshipListName.Should().Be("주일");
        MainWindow.SaveSplits(settings, source: 0, both: 0, panel: 0, (new(70, System.Windows.GridUnitType.Star), new(30, System.Windows.GridUnitType.Star)));
        hold.Dispose();

        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();

        var again = folder.CreateSettings();
        again.Get(AxicultusSettingKeys.CurrentWorshipListName).Should().Be(name);
        again.Get(AxicultusSettingKeys.MainLiveListPercent).Should().Be(33);
        again.Get(AxicultusSettingKeys.MediaMuted).Should().BeTrue();
    }

    // Closed after such a start, the file free again and nothing set by the operator.
    [Fact]
    public void AfterAHeldStart_TheWindowPlaceAtTheCloseIsTheFilesAsAWhole()
    {
        using var folder = TempSettingsFolder.Create();
        var hold = HoldTheSettings(folder);
        var settings = folder.CreateSettings();
        hold.Dispose();

        MainWindow.SaveSplits(settings, source: 0, both: 0, panel: 0, (new(70, System.Windows.GridUnitType.Star), new(30, System.Windows.GridUnitType.Star)),
            new() { [AxicultusSettingKeys.MainWindowLeft.Id] = 40, [AxicultusSettingKeys.MainWindowWidth.Id] = 1500 });

        var again = folder.CreateSettings();
        (again.Get(AxicultusSettingKeys.MainWindowLeft), again.Get(AxicultusSettingKeys.MainWindowWidth), again.Get(AxicultusSettingKeys.MainLiveListPercent))
            .Should().Be((AxicultusSettingKeys.MainWindowLeft.DefaultValue, 1234, 33));
    }

    [Fact]
    public async Task AListWithALookOpens_WhileTheSettingsFileIsHeld()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "16=13>199=x>", new ServiceListEntry("D12", "x", "", ""));
        using var hold = HoldTheSettings(folder);
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("주일");
        app.Queue.Should().ContainSingle();
        app.DefaultPanelHeight.Should().Be(13);
        app.GetSessionFormat().Should().Contain("199=x>", "the next save of the list keeps what this program does not know");
    }

    [Fact]
    public void ADefaultMediaChosenWhileTheSettingsFileIsHeld_IsShown()
    {
        using var folder = TempSettingsFolder.Create();
        using var hold = HoldTheSettings(folder);
        using var app = ListApp(folder);
        var shown = false;
        app.PropertyChanged += (_, args) => shown |= args.PropertyName == nameof(app.DefaultMediaPath);
        app.SetDefaultMedia(@"C:\media\a.mp4");
        app.DefaultMediaPath.Should().EndWith("a.mp4");
        shown.Should().BeTrue();
    }

    [Fact]
    public async Task ALookTemplate_IsOneChange()
    {
        using var folder = TempSettingsFolder.Create();
        var settings = folder.CreateSettings();
        var store = new InMemoryAppearanceTemplateStore();
        await store.SaveAsync("주일", LyricsAppearanceTemplate.Defaults with { FontSize = 71, Bold = !LyricsAppearanceTemplate.Defaults.Bold });
        using var app = CreateSut(settings: settings, appearanceTemplates: store);
        app.SelectedAppearanceTemplate = "주일";
        var changes = 0;
        settings.SettingsChanged += (_, _) => changes++;
        await app.ApplyAppearanceTemplateCommand.ExecuteAsync(null);
        settings.Get(AxicultusSettingKeys.LyricsMonitorFontSize).Should().Be(71);
        changes.Should().Be(1, "the output follows once, and a save that fails leaves no half of it");
    }

    // ---- rows and info screens ----

    // The words the audience reads stay where they are when the library changes the look only.
    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 1)] // (a125: the page stays while the file has it)
    public async Task InfoScreenRow_OnAirAtItsSecondPage_StaysThereWhenOnlyTheLookChanges(bool words, int page)
    {
        using var folder = TempSettingsFolder.Create();
        var (_, store, start) = await InfoScreenList(folder, "[1]\r\none\r\n[2]\r\ntwo");
        using var sut = await start();
        sut.OpenOutputCommand.Execute(null);
        await sut.GoLiveCommand.ExecuteAsync(null);
        sut.OutputItem = sut.OutputItem! with { LyricsPageIndex = 1 };

        var screen = (await store.LoadAsync("notice"))!;
        await store.SaveAsync("notice", screen with { ColorArgb = -65536, Text = words ? "[1]\nnew\n[2]\ntwo" : screen.Text });
        sut.RereadInfoScreenRows();

        sut.OutputItem!.FormatData.Should().Contain("29=-65536>");
        sut.OutputItem.LyricsPageIndex.Should().Be(page);
    }

    // The media dialog of the library gives the screen it opened; whatever changed in the file since is not written over.
    [Theory]
    [InlineData("words")]
    [InlineData("look")]
    [InlineData("media")]
    public async Task InfoScreen_ChangedInAnyPartSinceItWasOpened_IsNotWrittenOver(string part)
    {
        using var folder = TempSettingsFolder.Create();
        var (esi, store, _) = await InfoScreenList(folder);
        var opened = (await store.LoadAsync("notice"))!;
        await store.SaveAsync("notice", part switch
        {
            "words" => opened with { Text = "elsewhere" },
            "look" => opened with { ColorArgb = -65536 },
            _ => opened with { MediaPath = @"C:\media\a.mp4", LegacyFormatData = new Axicultus.Wpf.Media.ItemMediaOptions { Mode = 2, FileName = @"C:\media\a.mp4" }.ApplyTo(opened.LegacyFormatData) },
        });
        (await store.LoadAsync("notice")).Should().NotBe(opened, "precondition");
        var bytes = await File.ReadAllBytesAsync(esi);

        var save = () => store.SaveAsync("notice", opened with { Text = "mine" }, opened: opened);

        await save.Should().ThrowAsync<IOException>();
        (await File.ReadAllBytesAsync(esi)).Should().Equal(bytes);
    }

    // OK of a window that is not shown as a dialog: it saves, and only its result cannot be set.
    private static void PressOk(System.Windows.Window window)
    {
        static IEnumerable<System.Windows.DependencyObject> All(System.Windows.DependencyObject at)
            => System.Windows.LogicalTreeHelper.GetChildren(at).OfType<System.Windows.DependencyObject>().SelectMany(child => All(child).Prepend(child));
        var ok = All(window).OfType<System.Windows.Controls.Button>().Single(button => button.IsDefault);
        ok.Invoking(button => button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)))
            .Should().Throw<InvalidOperationException>("the edit was saved and the window would close");
    }

    // Both rows are passages (or texts) and the other one is selected by the time the window shows and saves.
    [Fact]
    public Task PassageEditor_ShowsAndSavesTheRowItWasOpenedFor() => StaHelper.RunOnStaAsync(async () =>
    {
        using var folder = TempSettingsFolder.Create();
        using var sut = await (await OneRowList(folder, "B0;kjv.db;" + Passage, "Genesis 1:1-2 (KJV)"))();
        sut.AddBibleSelection(new BibleSelection("0;niv.db;;1;1;1;1;2;", "Second (NIV)"));
        var (edited, other) = (sut.Queue[0], sut.Queue[1]);
        sut.SelectedItem = other;

        var window = MainWindow.PassageEditorOf(sut, edited);
        var version = ((System.Windows.Controls.StackPanel)window.Content).Children.OfType<System.Windows.Controls.ComboBox>().First();
        ((BibleVersion)((System.Windows.Controls.ComboBoxItem)version.SelectedItem).Tag).Name.Should().Be("KJV");
        version.SelectedItem = version.Items.Cast<System.Windows.Controls.ComboBoxItem>().Single(item => ((BibleVersion)item.Tag).Name == "NIV");
        PressOk(window);

        sut.Queue[0].Title.Should().Contain("NIV").And.StartWith("Genesis");
        sut.Queue[1].Should().BeSameAs(other);
    });

    [Fact]
    public Task TextEditor_ShowsAndSavesTheRowItWasOpenedFor() => StaHelper.RunOnStaAsync(async () =>
    {
        using var folder = TempSettingsFolder.Create();
        var path = Path.Combine(folder.Root, "a.txt");
        File.WriteAllText(path, "first");
        using var sut = await (await OneRowList(folder, "T1", path))();
        sut.AddTextItem("other words");
        var (edited, other) = (sut.Queue[0], sut.Queue[1]);
        sut.SelectedItem = other;

        var window = MainWindow.TextEditorOf(sut, edited);
        window.ItemText.Should().Be("first");
        ((System.Windows.Controls.Grid)window.Content).Children.OfType<System.Windows.Controls.TextBox>().Last().Text = "changed";
        PressOk(window);

        File.ReadAllText(path).Should().Be("changed");
        sut.Queue[1].Should().BeSameAs(other);
    });

    [Theory]
    [InlineData(true, System.Windows.MessageBoxResult.OK, true)]
    [InlineData(true, System.Windows.MessageBoxResult.Cancel, false)]
    [InlineData(true, System.Windows.MessageBoxResult.None, false)]
    [InlineData(false, System.Windows.MessageBoxResult.Cancel, true)] // nothing newer: not asked
    public async Task InfoScreenRow_WithANewerEditInTheLibrary_OpensOnlyWhenTheOperatorSaysSo(bool newer, System.Windows.MessageBoxResult answer, bool opens)
    {
        using var folder = TempSettingsFolder.Create();
        var (esi, store, start) = await InfoScreenList(folder);
        using var sut = await start();
        if (newer)
        {
            var edit = Path.Combine(folder.Root, "profile", "notice.json");
            Directory.CreateDirectory(Path.GetDirectoryName(edit)!);
            await File.WriteAllTextAsync(edit, "{\"Text\":\"library edit\"}");
            File.SetLastWriteTimeUtc(esi, DateTime.UtcNow.AddDays(-5));
        }
        var asked = new List<(string Question, System.Windows.MessageBoxResult Otherwise)>();

        MainWindow.MayEditText(store, sut.Queue[0], (question, otherwise) => { asked.Add((question, otherwise)); return answer; }).Should().Be(opens);

        if (!newer) asked.Should().BeEmpty();
        else asked.Should().Equal((Axicultus.Wpf.Localization.UiText.Format("MainWindow", "InfoScreenHasNewerEdit", sut.Queue[0].Title), System.Windows.MessageBoxResult.Cancel));
    }

    [Fact]
    public async Task TheDisplayDialogOfAnItem_StartsFromTheOperatorsLookDuringTheShow()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "25=2>16=9>", new ServiceListEntry("D12", "찬양", "", ""));
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadWorshipListAsync("주일");
        settings.Set(AxicultusSettingKeys.LyricsMonitorShadow, true);
        var before = app.ItemLookDefaults();
        await ShowWithOneRegionOnly(app);
        foreach (var key in new[] { Key.S, Key.N }) app.OutputShowKeyCommand(key)!.Execute(null);
        settings.Get(AxicultusSettingKeys.LyricsMonitorShadow).Should().BeFalse("precondition");
        app.ItemLookDefaults().Should().BeEquivalentTo(before);
    }

    // ---- a recovery draft ----

    // The same list name in two working folders, the app ended without a save in each: each folder gets its own rows back, and
    // the other folder's list and draft stay as they are.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ACrashInTwoWorkingFolders_LeavesEachItsOwnDraft(bool otherFirst) => StaHelper.RunOnStaAsync(async () =>
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        string work = Path.Combine(folder.Root, "Work"), other = Path.Combine(folder.Root, "Other");
        string ListIn(string root) => Path.Combine(root, "Admin", "WorshipLists", "Json", "주일.json");
        Directory.CreateDirectory(Path.GetDirectoryName(ListIn(other))!);
        File.Copy(ListIn(work), ListIn(other));
        string saved = File.ReadAllText(ListIn(work)), drafts = Path.Combine(folder.Root, "Recovery");
        MainViewModel StartIn(string root)
        {
            var app = ListApp(folder, out var settings, out _);
            settings.Set(AxicultusSettingKeys.WorkingFolder, root);
            return app;
        }
        string[] order = otherFirst ? [other, work] : [work, other];
        using (var store = new CaptionRecoveryStore(drafts, MainViewModelCaptionHost.IsRecoverableItem))
        {
            foreach (var root in order)
            {
                using var app = StartIn(root);
                await app.LoadWorshipListAsync("주일");
                using (new QueueRecoveryJournal(app, store)) app.AddTextItem("row of " + Path.GetFileName(root)); // (the list's own save never comes)
            }
        }
        (File.ReadAllText(ListIn(work)), File.ReadAllText(ListIn(other))).Should().Be((saved, saved), "precondition");

        using (var store = new CaptionRecoveryStore(drafts, MainViewModelCaptionHost.IsRecoverableItem))
        {
            foreach (var root in order)
            {
                using var app = StartIn(root);
                await app.LoadWorshipListAsync("주일");
                ICaptionQueueRecovery host = new MainViewModelCaptionHost(app, null, null);
                var draft = store.Read("주일", host.Folder)!;
                host.Restore(draft.Items, draft.Plan, 0);
                app.CurrentWorshipListName.Should().Be("주일");
                app.Queue.Select(row => row.Title).Should().Contain("row of " + Path.GetFileName(root)).And.HaveCount(2);
                string elsewhere = File.ReadAllText(ListIn(root == work ? other : work));
                (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();
                File.ReadAllText(ListIn(root)).Should().NotBe(saved);
                File.ReadAllText(ListIn(root == work ? other : work)).Should().Be(elsewhere);
            }
        }
    });

    [Fact]
    public async Task ADraftComesBackUnderItsListsName()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("주일");
        var before = File.ReadAllText(ListFile(folder, "주일"));
        ICaptionQueueRecovery host = new MainViewModelCaptionHost(app, null, null);
        host.Folder.Should().Be(Path.Combine(folder.Root, "Work"));

        host.Restore([MainViewModelCaptionHost.ToRecovery(new LiveQueueItem("t", "draft row", LiveItemKinds.Song))], "주일", 0);
        (await app.SavePendingWorshipListChangesAsync()).Should().BeTrue();

        app.Queue.Single().Title.Should().Be("draft row");
        app.CurrentWorshipListName.Should().Be("주일");
        File.ReadAllText(ListFile(folder, "주일")).Should().NotBe(before);
        app.WorshipListHasUnsavedChanges.Should().BeFalse();
    }

    [Fact]
    public Task TheJournalOfTheList_NamesTheWorkingFolder() => StaHelper.RunOnStaAsync(async () =>
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        using var app = ListApp(folder);
        await app.LoadWorshipListAsync("주일");
        using var store = new CaptionRecoveryStore(Path.Combine(folder.Root, "Recovery"));
        using (new QueueRecoveryJournal(app, store)) app.AddTextItem("new"); // (its end writes what waits)
        await store.SaveAsync(new CaptionRecovery(1, 0, "end", "", null, 1, "", [], [], [])); // (after the one before)
        store.Read("주일", Path.Combine(folder.Root, "Work"))!.Folder.Should().Be(Path.Combine(folder.Root, "Work"));
    });

    // ---- the file is read during a show ----

    [Fact]
    public async Task ASettingsFileReadAtLastDuringAShow_IsWritten_AndItsLookComesInAfterTheShow()
    {
        using var folder = TempSettingsFolder.Create();
        SaveSmallList(folder, "", new ServiceListEntry("D12", "x", "", ""));
        folder.CreateSettings().Set(AxicultusSettingKeys.LyricsMonitorFontSize, 90);
        var hold = HoldTheSettings(folder);
        using var app = ListApp(folder, out var settings, out _);
        await app.LoadWorshipListAsync("주일");
        app.OpenOutputCommand.Execute(null);
        await app.GoLiveCommand.ExecuteAsync(null);
        app.IsShowRunning.Should().BeTrue();
        hold.Dispose();

        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        settings.Set(AxicultusSettingKeys.JumpToB, 9).Succeeded.Should().BeTrue();

        settings.Get(AxicultusSettingKeys.LyricsMonitorFontSize).Should().Be(AxicultusSettingKeys.LyricsMonitorFontSize.DefaultValue, "the audience's picture stays");
        var kept = folder.CreateSettings();
        kept.Get(AxicultusSettingKeys.LyricsMonitorFontSize).Should().Be(90);
        (kept.Get(AxicultusSettingKeys.MediaMuted), kept.Get(AxicultusSettingKeys.JumpToB)).Should().Be((true, 9));

        await app.ToggleOutputLiveCommand.ExecuteAsync(null);
        settings.Set(AxicultusSettingKeys.JumpToA, 5).Succeeded.Should().BeTrue();
        settings.Get(AxicultusSettingKeys.LyricsMonitorFontSize).Should().Be(90);
        settings.Get(AxicultusSettingKeys.JumpToB).Should().Be(9);
    }

    [Fact]
    public void ABrokenSettingsFileFoundAfterAHeldStart_IsToldInTheStatusLine()
    {
        using var folder = TempSettingsFolder.Create();
        folder.CreateSettings().Set(AxicultusSettingKeys.JumpToA, 7);
        string file = SettingsFileOf(folder);
        File.WriteAllText(file, File.ReadAllText(file)[..200]);
        var hold = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var settings = folder.CreateSettings();
        using var app = CreateSut(settings: settings);
        hold.Dispose();
        settings.Set(AxicultusSettingKeys.MediaMuted, true).Succeeded.Should().BeTrue();
        app.StatusText.Should().Contain(Directory.GetFiles(folder.Root, "settings.invalid-*.json", SearchOption.AllDirectories).Single()).And.NotContain("\n");
        app.StatusText = "";
        settings.Set(AxicultusSettingKeys.JumpToA, 5).Succeeded.Should().BeTrue();
        app.StatusText.Should().BeEmpty("told once");
    }
}
