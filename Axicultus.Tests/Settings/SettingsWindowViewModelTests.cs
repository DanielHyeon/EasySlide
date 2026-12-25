using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Wpf.Data;
using Axicultus.Wpf.Input;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Axicultus.Wpf.Theme;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Settings;

public class SettingsWindowViewModelTests
{
    [Fact]
    public void Constructor_BuildsOptionsDecompositionSections()
    {
        using var fixture = SettingsFixture.Create();

        var sut = fixture.CreateViewModel();

        sut.Sections.Select(section => section.Kind).Should().Equal(
            SettingsSectionKind.MainWindow,
            SettingsSectionKind.Show,
            SettingsSectionKind.Monitors,
            SettingsSectionKind.Alerts,
            SettingsSectionKind.Folders,
            SettingsSectionKind.Bibles,
            SettingsSectionKind.Licence,
            SettingsSectionKind.Shortcuts,
            SettingsSectionKind.WpfTools,
            SettingsSectionKind.DeviceCheck);
        sut.SelectedSection.Kind.Should().Be(SettingsSectionKind.MainWindow);
    }

    [Fact]
    public void Constructor_LoadsCurrentSettingsAndAppliesAppearance()
    {
        using var fixture = SettingsFixture.Create();
        fixture.Settings.Set(AxicultusSettingKeys.Language, "en-US");
        fixture.Settings.Set(AxicultusSettingKeys.Theme, ColorTheme.Dark);
        fixture.Settings.Set(AxicultusSettingKeys.InterfaceSize, InterfaceSize.Senior);
        fixture.Settings.Set(AxicultusSettingKeys.MediaVolume, 0.35);

        var sut = fixture.CreateViewModel();

        sut.Language.Should().Be("en-US");
        sut.Theme.Should().Be(ColorTheme.Dark);
        sut.InterfaceSize.Should().Be(InterfaceSize.Senior);
        sut.MediaVolume.Should().Be(0.35);
        fixture.Theme.AppliedThemes.Should().Contain(ColorTheme.Dark);
        fixture.Theme.AppliedSizes.Should().Contain(InterfaceSize.Senior);
    }

    [Fact]
    public void Constructor_LoadsOperationalSettings()
    {
        using var fixture = SettingsFixture.Create();
        fixture.Settings.Set(AxicultusSettingKeys.ShowLyricsMonitorAlertBox, true);
        fixture.Settings.Set(AxicultusSettingKeys.AdvanceNextItem, true);
        fixture.Settings.Set(AxicultusSettingKeys.GapItemOption, GapItemMode.User);
        fixture.Settings.Set(AxicultusSettingKeys.GapItemLogoFile, @"C:\Axicultus\gap.png");
        fixture.Settings.Set(AxicultusSettingKeys.GapItemUseFade, false);
        fixture.Settings.Set(AxicultusSettingKeys.DisplayAlwaysUseSecondaryMonitor, false);
        fixture.Settings.Set(AxicultusSettingKeys.DisplayCustomTop, 120);
        fixture.Settings.Set(AxicultusSettingKeys.DisplayCustomLeft, -240);
        fixture.Settings.Set(AxicultusSettingKeys.DisplayCustomWidth, 1920);
        fixture.Settings.Set(AxicultusSettingKeys.LyricsMonitorTextColorArgb, -65536);
        fixture.Settings.Set(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb, -1);
        fixture.Settings.Set(AxicultusSettingKeys.LyricsMonitorShowNotations, false);
        fixture.Settings.Set(AxicultusSettingKeys.UsePowerPointTab, true);
        fixture.Settings.Set(AxicultusSettingKeys.NoPowerPointPanelOverlay, true);
        fixture.Settings.Set(AxicultusSettingKeys.PowerPointMaxFiles, 80);
        fixture.Settings.Set(AxicultusSettingKeys.UseMediaTab, true);
        fixture.Settings.Set(AxicultusSettingKeys.NoMediaPanelOverlay, true);
        fixture.Settings.Set(AxicultusSettingKeys.MediaDirectory, @"C:\Axicultus\Media");
        fixture.Settings.Set(AxicultusSettingKeys.LiveCameraNumber, 3);

        var sut = fixture.CreateViewModel();

        sut.ShowLyricsMonitorAlertBox.Should().BeTrue();
        sut.AdvanceNextItem.Should().BeTrue();
        sut.GapItemOption.Should().Be(GapItemMode.User);
        sut.GapItemLogoFile.Should().Be(@"C:\Axicultus\gap.png");
        sut.GapItemUseFade.Should().BeFalse();
        sut.DisplayAlwaysUseSecondaryMonitor.Should().BeFalse();
        sut.DisplayCustomTop.Should().Be(120);
        sut.DisplayCustomLeft.Should().Be(-240);
        sut.DisplayCustomWidth.Should().Be(1920);
        sut.LyricsMonitorTextColorArgb.Should().Be(-65536);
        sut.LyricsMonitorBackgroundColorArgb.Should().Be(-1);
        sut.LyricsMonitorShowNotations.Should().BeFalse();
        sut.UsePowerPointTab.Should().BeTrue();
        sut.NoPowerPointPanelOverlay.Should().BeTrue();
        sut.PowerPointMaxFiles.Should().Be(80);
        sut.UseMediaTab.Should().BeTrue();
        sut.NoMediaPanelOverlay.Should().BeTrue();
        sut.MediaDirectory.Should().Be(@"C:\Axicultus\Media");
        sut.LiveCameraNumber.Should().Be(3);
        sut.GapItemModeOptions.Should().Contain(GapItemMode.Default);
    }

    [Fact]
    public void ChangingOperationalSettings_PersistsTypedValues()
    {
        using var fixture = SettingsFixture.Create();
        var sut = fixture.CreateViewModel();

        sut.ShowLyricsMonitorAlertBox = true;
        sut.AdvanceNextItem = true;
        sut.GapItemOption = GapItemMode.Default;
        sut.GapItemLogoFile = @"C:\Axicultus\gap.png";
        sut.GapItemUseFade = false;
        sut.DisplayAlwaysUseSecondaryMonitor = false;
        sut.DisplayCustomTop = 120;
        sut.DisplayCustomLeft = -240;
        sut.DisplayCustomWidth = 1920;
        sut.LyricsMonitorTextColorArgb = -65536;
        sut.LyricsMonitorBackgroundColorArgb = -1;
        sut.LyricsMonitorShowNotations = false;
        sut.UsePowerPointTab = true;
        sut.NoPowerPointPanelOverlay = true;
        sut.PowerPointMaxFiles = 80;
        sut.UseMediaTab = true;
        sut.NoMediaPanelOverlay = true;
        sut.MediaDirectory = @"C:\Axicultus\Media";
        sut.LiveCameraNumber = 3;

        fixture.Settings.Get(AxicultusSettingKeys.ShowLyricsMonitorAlertBox).Should().BeTrue();
        fixture.Settings.Get(AxicultusSettingKeys.AdvanceNextItem).Should().BeTrue();
        fixture.Settings.Get(AxicultusSettingKeys.GapItemOption).Should().Be(GapItemMode.Default);
        fixture.Settings.Get(AxicultusSettingKeys.GapItemLogoFile).Should().Be(@"C:\Axicultus\gap.png");
        fixture.Settings.Get(AxicultusSettingKeys.GapItemUseFade).Should().BeFalse();
        fixture.Settings.Get(AxicultusSettingKeys.DisplayAlwaysUseSecondaryMonitor).Should().BeFalse();
        fixture.Settings.Get(AxicultusSettingKeys.DisplayCustomTop).Should().Be(120);
        fixture.Settings.Get(AxicultusSettingKeys.DisplayCustomLeft).Should().Be(-240);
        fixture.Settings.Get(AxicultusSettingKeys.DisplayCustomWidth).Should().Be(1920);
        fixture.Settings.Get(AxicultusSettingKeys.LyricsMonitorTextColorArgb).Should().Be(-65536);
        fixture.Settings.Get(AxicultusSettingKeys.LyricsMonitorBackgroundColorArgb).Should().Be(-1);
        fixture.Settings.Get(AxicultusSettingKeys.LyricsMonitorShowNotations).Should().BeFalse();
        fixture.Settings.Get(AxicultusSettingKeys.UsePowerPointTab).Should().BeTrue();
        fixture.Settings.Get(AxicultusSettingKeys.NoPowerPointPanelOverlay).Should().BeTrue();
        fixture.Settings.Get(AxicultusSettingKeys.PowerPointMaxFiles).Should().Be(80);
        fixture.Settings.Get(AxicultusSettingKeys.UseMediaTab).Should().BeTrue();
        fixture.Settings.Get(AxicultusSettingKeys.NoMediaPanelOverlay).Should().BeTrue();
        fixture.Settings.Get(AxicultusSettingKeys.MediaDirectory).Should().Be(@"C:\Axicultus\Media");
        fixture.Settings.Get(AxicultusSettingKeys.LiveCameraNumber).Should().Be(3);
        sut.StatusMessage.Should().Contain("저장");
        sut.ValidationMessages.Should().BeEmpty();
    }

    [Fact]
    public void InvalidOperationalSetting_RevertsPropertyAndReportsIssue()
    {
        using var fixture = SettingsFixture.Create();
        var sut = fixture.CreateViewModel();

        sut.PowerPointMaxFiles = 0;

        sut.PowerPointMaxFiles.Should().Be(AxicultusSettingKeys.PowerPointMaxFiles.DefaultValue);
        fixture.Settings.Get(AxicultusSettingKeys.PowerPointMaxFiles).Should().Be(AxicultusSettingKeys.PowerPointMaxFiles.DefaultValue);
        sut.ValidationMessages.Should().Contain(message => message.Contains(AxicultusSettingKeys.PowerPointMaxFiles.Id));
        sut.StatusMessage.Should().Contain("실패");
    }

    [Fact]
    public void ChangingThemeAndSize_PersistsAndAppliesThemeService()
    {
        using var fixture = SettingsFixture.Create();
        var sut = fixture.CreateViewModel();

        sut.Theme = ColorTheme.Dark;
        sut.InterfaceSize = InterfaceSize.Large;

        fixture.Settings.Get(AxicultusSettingKeys.Theme).Should().Be(ColorTheme.Dark);
        fixture.Settings.Get(AxicultusSettingKeys.InterfaceSize).Should().Be(InterfaceSize.Large);
        fixture.Theme.AppliedThemes.Last().Should().Be(ColorTheme.Dark);
        fixture.Theme.AppliedSizes.Last().Should().Be(InterfaceSize.Large);
        sut.StatusMessage.Should().Contain("저장");
        sut.ValidationMessages.Should().BeEmpty();
    }

    [Theory]
    [InlineData(InterfaceSize.Small)]
    [InlineData(InterfaceSize.Large)]
    public void InterfaceSizeInOptions_IsAppliedAndSavedOnlyAfterConfirmation(InterfaceSize size)
    {
        using var fixture = SettingsFixture.Create();
        var cancelled = fixture.CreateViewModel();
        cancelled.BeginOptionsEdit();
        cancelled.InterfaceSize = InterfaceSize.Senior;
        fixture.Settings.Current.Appearance.InterfaceSize.Should().Be(InterfaceSize.Standard);
        fixture.Theme.AppliedSizes.Should().NotContain(InterfaceSize.Senior);

        var confirmed = fixture.CreateViewModel();
        confirmed.BeginOptionsEdit();
        confirmed.InterfaceSize.Should().Be(InterfaceSize.Standard);
        confirmed.InterfaceSize = size;
        confirmed.ConfirmOptions().Should().BeTrue();
        fixture.Theme.AppliedSizes.Last().Should().Be(size);
        var reopened = new SettingsService(new SettingsServiceOptions(
            Path.Combine(fixture.Root, "settings.json"), Path.Combine(fixture.Root, "Backups")));
        reopened.Current.Appearance.InterfaceSize.Should().Be(size);
    }

    // The options are in use though the file could not be written (the status line tells it): the window closes as it does
    // after a save, and does not leave a Cancel that would undo nothing.
    [Fact]
    public void OptionsThatCouldNotBeWritten_AreInUseAndConfirmed()
    {
        using var fixture = SettingsFixture.Create();
        fixture.Settings.Set(AxicultusSettingKeys.JumpToA, 3).Succeeded.Should().BeTrue();
        var editor = fixture.CreateViewModel();
        editor.BeginOptionsEdit();
        editor.InterfaceSize = InterfaceSize.Large;
        using (new FileStream(Path.Combine(fixture.Root, "settings.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
            editor.ConfirmOptions().Should().BeTrue();
        fixture.Settings.Current.Appearance.InterfaceSize.Should().Be(InterfaceSize.Large);
        fixture.Theme.AppliedSizes.Last().Should().Be(InterfaceSize.Large);
    }

    [Fact]
    public void InvalidSetting_RevertsPropertyAndReportsIssue()
    {
        using var fixture = SettingsFixture.Create();
        var sut = fixture.CreateViewModel();
        var original = sut.WorkingFolder;

        sut.WorkingFolder = "";

        sut.WorkingFolder.Should().Be(original);
        fixture.Settings.Get(AxicultusSettingKeys.WorkingFolder).Should().Be(original);
        sut.ValidationMessages.Should().Contain(message => message.Contains("general.workingFolder"));
        sut.StatusMessage.Should().Contain("실패");
    }

    [Fact]
    public void RestoreDefaults_RefreshesPropertiesAndAppliesAppearance()
    {
        using var fixture = SettingsFixture.Create();
        var sut = fixture.CreateViewModel();
        sut.Language = "en-US";
        sut.Theme = ColorTheme.Dark;
        sut.InterfaceSize = InterfaceSize.Senior;

        sut.RestoreDefaults();

        sut.Language.Should().Be("en-US", "a reset keeps the menus' language");
        sut.Theme.Should().Be(AxicultusSettingKeys.Theme.DefaultValue);
        sut.InterfaceSize.Should().Be(AxicultusSettingKeys.InterfaceSize.DefaultValue);
        fixture.Theme.AppliedThemes.Last().Should().Be(AxicultusSettingKeys.Theme.DefaultValue);
        fixture.Theme.AppliedSizes.Last().Should().Be(AxicultusSettingKeys.InterfaceSize.DefaultValue);
    }

    [Fact]
    public void RestoreDefaultsCommand_WhenTheOperatorDeclines_ChangesNothing()
    {
        using var fixture = SettingsFixture.Create();
        var sut = fixture.CreateViewModel();
        sut.Theme = ColorTheme.Dark;
        sut.ConfirmRestoreDefaults = () => false;

        sut.RestoreDefaultsCommand.Execute(null);

        sut.Theme.Should().Be(ColorTheme.Dark);

        sut.ConfirmRestoreDefaults = () => true;
        sut.RestoreDefaultsCommand.Execute(null);

        sut.Theme.Should().Be(AxicultusSettingKeys.Theme.DefaultValue);
    }

    [Fact]
    public void OptionsDialog_WorkingFolderAndMaxFilesBoxesCanBeTyped()
    {
        var xaml = File.ReadAllText(Path.Combine(
            Axicultus.Wpf.Tests.Accessibility.XamlAccessibilityScanner.FindRepoRoot(), "Axicultus", "SettingsWindow.xaml"));

        // Per-keystroke updates made the dialog re-read every setting while the folder was half typed.
        xaml.Should().Contain("Text=\"{Binding WorkingFolder}\"");
        // The setting is valid from 1 to 100.
        xaml.Should().Contain("Minimum=\"1\" Maximum=\"100\" AutomationProperties.Name=\"Power Point Max Files\"");
        // "No output" is offered for the audience monitor only, not for the stage monitor.
        System.Text.RegularExpressions.Regex.IsMatch(xaml, "ItemsSource=\"\\{Binding StageDisplayChoices, ElementName=OptionsWindow\\}\"\\s+DisplayMemberPath=\"Name\" SelectedValuePath=\"Id\"\\s+SelectedValue=\"\\{Binding PreviewMonitorId")
            .Should().BeTrue();
    }

    [Fact]
    public async Task AnalyzeDatabaseAsync_WhenDatabaseIsValid_ReportsVersionAndTables()
    {
        using var fixture = SettingsFixture.Create();
        fixture.Database.Analysis = new DatabaseMigrationAnalysis(
            Succeeded: true,
            DatabasePath: "AdminDB.sqlite",
            SchemaVersion: 4,
            Tables: [new DatabaseTable("Items", "CREATE TABLE Items (Id INTEGER);")],
            Issues: []);
        var sut = fixture.CreateViewModel();
        sut.AdminDatabasePath = "AdminDB.sqlite";

        await sut.AnalyzeDatabaseAsync();

        fixture.Database.LastAnalyzedPath.Should().Be("AdminDB.sqlite");
        sut.DatabaseAnalysisSummary.Should().Be(Axicultus.Wpf.Localization.UiText.Format("SettingsWindow", "DbSummary", 4, 1));
        sut.DatabaseTables.Should().ContainSingle(table => table.Name == "Items");
        sut.ValidationMessages.Should().BeEmpty();
    }

    [Fact]
    public async Task ImportSettingsAsync_WhenImportSucceeds_RefreshesAndAppliesAppearance()
    {
        using var fixture = SettingsFixture.Create();
        var importPath = Path.Combine(fixture.Root, "settings.import.json");
        await File.WriteAllTextAsync(
            importPath,
            """
            {
              "schemaVersion": 1,
              "general": { "language": "en-US", "workingFolder": "C:\\Axicultus" },
              "appearance": { "theme": "Dark", "interfaceSize": "Large" },
              "liveOutput": { "defaultOutputMonitorId": "", "useSafetyConfirmations": true },
              "powerPoint": { "renderTimeoutSeconds": 60, "thumbnailCacheMegabytes": 256 },
              "media": { "volume": 0.8, "balance": 0.0, "muted": false },
              "data": { "adminDatabasePath": "", "backupRoot": "" },
              "shortcuts": {},
              "advanced": { "enableDiagnostics": false }
            }
            """);
        var sut = fixture.CreateViewModel();
        sut.SettingsTransferPath = importPath;

        await sut.ImportSettingsAsync();

        sut.Language.Should().Be("en-US");
        sut.Theme.Should().Be(ColorTheme.Dark);
        sut.InterfaceSize.Should().Be(InterfaceSize.Large);
        fixture.Theme.AppliedThemes.Last().Should().Be(ColorTheme.Dark);
        fixture.Theme.AppliedSizes.Last().Should().Be(InterfaceSize.Large);
    }

    [Fact]
    public async Task BrowseWorkingFolderAsync_WhenFolderSelected_PersistsWorkingFolder()
    {
        using var fixture = SettingsFixture.Create();
        var selected = Path.Combine(fixture.Root, "SelectedWork");
        Directory.CreateDirectory(selected);
        fixture.PathPicker.WorkingFolderResult = selected;
        var sut = fixture.CreateViewModel();
        var original = sut.WorkingFolder;

        await sut.BrowseWorkingFolderAsync();

        fixture.PathPicker.LastWorkingFolderInitialPath.Should().Be(original);
        sut.WorkingFolder.Should().Be(selected);
        fixture.Settings.Get(AxicultusSettingKeys.WorkingFolder).Should().Be(selected);
        sut.StatusMessage.Should().Contain("선택");
        sut.ValidationMessages.Should().BeEmpty();
    }

    [Fact]
    public async Task BrowseAdminDatabaseAsync_WhenFileSelected_PersistsPathAndEnablesAnalysis()
    {
        using var fixture = SettingsFixture.Create();
        var selected = Path.Combine(fixture.Root, "AdminDB.sqlite");
        await File.WriteAllTextAsync(selected, "");
        fixture.PathPicker.AdminDatabasePathResult = selected;
        var sut = fixture.CreateViewModel();

        await sut.BrowseAdminDatabaseAsync();

        fixture.PathPicker.LastAdminDatabaseInitialPath.Should().Be("");
        sut.AdminDatabasePath.Should().Be(selected);
        fixture.Settings.Get(AxicultusSettingKeys.AdminDatabasePath).Should().Be(selected);
        sut.AnalyzeDatabaseCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task BrowseDataBackupRootAsync_WhenFolderSelected_PersistsBackupRoot()
    {
        using var fixture = SettingsFixture.Create();
        var selected = Path.Combine(fixture.Root, "Backups2");
        Directory.CreateDirectory(selected);
        fixture.PathPicker.DataBackupRootResult = selected;
        var sut = fixture.CreateViewModel();

        await sut.BrowseDataBackupRootAsync();

        fixture.PathPicker.LastDataBackupRootInitialPath.Should().Be("");
        sut.DataBackupRoot.Should().Be(selected);
        fixture.Settings.Get(AxicultusSettingKeys.DataBackupRoot).Should().Be(selected);
        sut.ValidationMessages.Should().BeEmpty();
    }

    [Fact]
    public async Task BrowseSettingsImportAsync_WhenFileSelected_SetsTransferPathAndEnablesImport()
    {
        using var fixture = SettingsFixture.Create();
        var selected = Path.Combine(fixture.Root, "settings.import.json");
        await File.WriteAllTextAsync(selected, "{}");
        fixture.PathPicker.SettingsImportPathResult = selected;
        var sut = fixture.CreateViewModel();

        await sut.BrowseSettingsImportAsync();

        fixture.PathPicker.LastSettingsImportInitialPath.Should().Be("");
        sut.SettingsTransferPath.Should().Be(selected);
        sut.ImportSettingsCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task BrowseSettingsExportAsync_WhenFileSelected_SetsTransferPathAndEnablesExport()
    {
        using var fixture = SettingsFixture.Create();
        var selected = Path.Combine(fixture.Root, "settings.export.json");
        fixture.PathPicker.SettingsExportPathResult = selected;
        var sut = fixture.CreateViewModel();

        await sut.BrowseSettingsExportAsync();

        fixture.PathPicker.LastSettingsExportInitialPath.Should().Be("");
        sut.SettingsTransferPath.Should().Be(selected);
        sut.ExportSettingsCommand.CanExecute(null).Should().BeTrue();
    }

    [Fact]
    public async Task BrowseWorkingFolderAsync_WhenPickerCancelled_KeepsCurrentValue()
    {
        using var fixture = SettingsFixture.Create();
        fixture.PathPicker.WorkingFolderResult = null;
        var sut = fixture.CreateViewModel();
        var original = sut.WorkingFolder;

        await sut.BrowseWorkingFolderAsync();

        sut.WorkingFolder.Should().Be(original);
        fixture.Settings.Get(AxicultusSettingKeys.WorkingFolder).Should().Be(original);
        sut.StatusMessage.Should().Contain("취소");
    }

    [Fact]
    public async Task RunOperationalDataRehearsalAsync_WhenServiceSucceeds_ReportsSummaryAndUsesCurrentPaths()
    {
        using var fixture = SettingsFixture.Create();
        fixture.Rehearsal.Report = CreateRehearsalReport(
            succeeded: true,
            assetCount: 2,
            tableCount: 1,
            issues: []);
        var sut = fixture.CreateViewModel();
        sut.WorkingFolder = Path.Combine(fixture.Root, "Work");
        sut.AdminDatabasePath = Path.Combine(fixture.Root, "Admin", "AxicultusDb.db");
        sut.DataBackupRoot = Path.Combine(fixture.Root, "Backups");

        await sut.RunOperationalDataRehearsalAsync();

        fixture.Rehearsal.LastRequest.Should().NotBeNull();
        fixture.Rehearsal.LastRequest!.SourceRoot.Should().Be(sut.WorkingFolder);
        fixture.Rehearsal.LastRequest.AdminDatabasePath.Should().Be(sut.AdminDatabasePath);
        fixture.Rehearsal.LastRequest.BackupRoot.Should().Be(sut.DataBackupRoot);
        sut.OperationalRehearsalSummary.Should().Contain("파일 2개");
        sut.OperationalRehearsalSummary.Should().Contain("테이블 1개");
        sut.StatusMessage.Should().Contain("리허설");
        sut.ValidationMessages.Should().BeEmpty();
        sut.DatabaseTables.Should().ContainSingle(table => table.Name == "FOLDER");
    }

    [Fact]
    public async Task RunOperationalDataRehearsalAsync_WhenServiceReportsError_ShowsIssueAndFailureStatus()
    {
        using var fixture = SettingsFixture.Create();
        fixture.Rehearsal.Report = CreateRehearsalReport(
            succeeded: false,
            assetCount: 0,
            tableCount: 0,
            issues:
            [
                new OperationalDataRehearsalIssue(
                    OperationalDataRehearsalIssueKind.WorkingFolderMissing,
                    OperationalDataRehearsalIssueSeverity.Error,
                    @"C:\Missing",
                    "Working folder does not exist."),
            ]);
        var sut = fixture.CreateViewModel();

        await sut.RunOperationalDataRehearsalAsync();

        sut.StatusMessage.Should().Contain("실패");
        sut.OperationalRehearsalSummary.Should().Contain("오류 1개");
        sut.ValidationMessages.Should().Contain(message => message.Contains(nameof(OperationalDataRehearsalIssueKind.WorkingFolderMissing)));
    }

    [Fact]
    public void Constructor_BuildsShortcutEditorItemsFromCommandCatalog()
    {
        using var fixture = SettingsFixture.Create();
        var defaults = fixture.CommandCatalog.GetDefaultShortcuts();

        var sut = fixture.CreateViewModel();

        sut.ShortcutItems.Select(item => item.SlotId)
            .Should()
            .BeEquivalentTo(defaults.Select(ShortcutSettings.GetSlotId).Distinct());
        sut.ShortcutItems.Should().Contain(item =>
            item.CommandId == MainCommandIds.LiveNext &&
            item.IsGlobal &&
            item.DefaultGesture == "None" &&
            item.EffectiveGesture == "None");
    }

    [Theory]
    [InlineData(MainCommandIds.LiveGo, "Ctrl+L / F12", "F12")]
    [InlineData(MainCommandIds.LiveBlack, "Ctrl+B / F9", "F9")]
    [InlineData(MainCommandIds.LiveRestart, "F5 / Ctrl+R", "Ctrl+R")]
    public void ShortcutAliasesShareOneEditorAndKeepAllDefaultsAfterReset(string command, string label, string alias)
    {
        using var fixture = SettingsFixture.Create();
        var vm = fixture.CreateViewModel();
        var item = vm.ShortcutItems.Single(row => row.CommandId == command && !row.IsGlobal);
        item.DefaultGesture.Should().Be(label);
        var other = vm.ShortcutItems.Single(row => row.CommandId == MainCommandIds.LiveNext && row.IsGlobal);
        other.CustomGesture = alias;
        vm.SaveShortcut(other).Succeeded.Should().BeFalse();

        item.CustomGesture = "Ctrl+F6";
        vm.SaveShortcut(item).Succeeded.Should().BeTrue();
        var reopened = fixture.CreateViewModel();
        var saved = reopened.ShortcutItems.Single(row => row.SlotId == item.SlotId);
        saved.EffectiveGesture.Should().Be("Ctrl+F6");
        reopened.ResetShortcut(saved).Succeeded.Should().BeTrue();
        saved.EffectiveGesture.Should().Be(label);
        var effective = ShortcutSettings.ApplyOverrides(fixture.CommandCatalog.GetDefaultShortcuts(), fixture.Settings.Current.Shortcuts);
        effective.Where(s => ShortcutSettings.GetSlotId(s) == item.SlotId).Select(s => s.DisplayText)
            .Should().Equal(label.Split(" / "));
    }

    [Fact]
    public void SaveShortcut_WhenGestureIsValid_PersistsOverrideAndUpdatesEffectiveGesture()
    {
        using var fixture = SettingsFixture.Create();
        var sut = fixture.CreateViewModel();
        var item = sut.ShortcutItems.Single(item => item.CommandId == MainCommandIds.LiveNext && item.IsGlobal);
        item.CustomGesture = "Ctrl+F6";

        var result = sut.SaveShortcut(item);

        result.Succeeded.Should().BeTrue();
        item.CustomGesture.Should().Be("Ctrl+F6");
        item.EffectiveGesture.Should().Be("Ctrl+F6");
        fixture.Settings.Current.Shortcuts[item.SlotId].Should().Be("Ctrl+F6");
        sut.StatusMessage.Should().Contain("단축키");
    }

    [Fact]
    public void SaveShortcut_WhenGestureCollidesWithAnotherShortcut_RejectsOverride()
    {
        using var fixture = SettingsFixture.Create();
        var sut = fixture.CreateViewModel();
        var item = sut.ShortcutItems.Single(item => item.CommandId == MainCommandIds.LiveNext && item.IsGlobal);
        item.CustomGesture = "Ctrl+L";

        var result = sut.SaveShortcut(item);

        result.Succeeded.Should().BeFalse();
        fixture.Settings.Current.Shortcuts.Should().NotContainKey(item.SlotId);
        sut.ValidationMessages.Should().Contain(message => message.Contains("충돌"));
    }

    [Fact]
    public void ResetShortcut_WhenOverrideExists_RemovesOverrideAndRestoresDefault()
    {
        using var fixture = SettingsFixture.Create();
        var sut = fixture.CreateViewModel();
        var item = sut.ShortcutItems.Single(item => item.CommandId == MainCommandIds.LiveNext && item.IsGlobal);
        item.CustomGesture = "Ctrl+F6";
        sut.SaveShortcut(item);

        var result = sut.ResetShortcut(item);

        result.Succeeded.Should().BeTrue();
        item.CustomGesture.Should().BeEmpty();
        item.EffectiveGesture.Should().Be("None");
        fixture.Settings.Current.Shortcuts.Should().NotContainKey(item.SlotId);
    }

    [Fact]
    public void SourceFoldersAndTabVisibilityAreOnlySavedWhenOptionsAreConfirmed()
    {
        using var fixture = SettingsFixture.Create();
        var editor = fixture.CreateViewModel();
        editor.BeginOptionsEdit();
        editor.MediaSourceFolder = Path.Combine(fixture.Root, "discard");
        editor.BeginOptionsEdit();
        editor.MediaSourceFolder.Should().BeEmpty();
        editor.MediaSourceFolder = fixture.Root;
        editor.PowerPointSourceFolder = fixture.Root;
        editor.UseMediaTab = editor.UsePowerPointTab = true;
        editor.ConfirmOptions().Should().BeTrue();

        var reopened = new SettingsService(new SettingsServiceOptions(
            Path.Combine(fixture.Root, "settings.json"), Path.Combine(fixture.Root, "Backups")));
        reopened.Current.Media.SourceFolder.Should().Be(fixture.Root);
        reopened.Current.PowerPoint.SourceFolder.Should().Be(fixture.Root);
        reopened.Current.Media.UseMediaTab.Should().BeTrue();
        reopened.Current.PowerPoint.UsePowerPointTab.Should().BeTrue();
    }

    // A public-domain song shows no licence line on the output (as one with none), and the options preview says so.
    [Fact]
    public void APublicDomainSongShowsNoLicenceLine()
    {
        var general = new GeneralSettings { LicenceNumberSymbol = "#", LicenceNumber3 = "345" };
        general.FormatLicence("Public Domain").Should().BeEmpty();
        general.FormatLicence("None").Should().BeEmpty();
        general.FormatLicence("CCLI").Should().Be("CCLI#345");
        using var fixture = SettingsFixture.Create();
        var options = fixture.CreateViewModel();
        options.BeginOptionsEdit();
        options.LicenceRows[1].Name.Should().Be("Public Domain");
        options.LicenceRows[1].Preview.Should().BeEmpty();
    }

    [Fact]
    public void DialogEdits_AreDiscardedOnCloseAndMergedOnConfirmation()
    {
        using var fixture = SettingsFixture.Create();
        var first = fixture.CreateViewModel();
        first.BeginOptionsEdit();
        first.BibleSequentialLimit = 219;
        first.LicenceRows[2].Number = "120";
        fixture.Settings.Get(AxicultusSettingKeys.LicenceNumber3).Should().BeEmpty();
        var reopened = fixture.CreateViewModel();
        reopened.BeginOptionsEdit();
        reopened.BibleSequentialLimit.Should().Be(AxicultusSettingKeys.BibleSequentialLimit.DefaultValue);
        reopened.BibleSequentialLimit = 150;
        reopened.LicenceRows[2].Number = "345";
        reopened.LicenceRows[2].Preview.Should().Be("CCLI#345");
        fixture.Settings.Set(AxicultusSettingKeys.ReferenceAlertFlash, true);
        reopened.ConfirmOptions().Should().BeTrue();

        var reloaded = new SettingsService(new SettingsServiceOptions(
            Path.Combine(fixture.Root, "settings.json"), Path.Combine(fixture.Root, "Backups")));
        reloaded.Get(AxicultusSettingKeys.BibleSequentialLimit).Should().Be(150);
        reloaded.Get(AxicultusSettingKeys.LicenceNumber3).Should().Be("345");
        reloaded.Get(AxicultusSettingKeys.ReferenceAlertFlash).Should().BeTrue();
    }

    [Fact]
    public void OperatorControls_MergeOnlyEditedPreferencesAndImportLicenceNamesOnce()
    {
        using var fixture = SettingsFixture.Create();
        var editor = fixture.CreateViewModel();
        editor.BeginOptionsEdit();
        editor.WriteOperatorOption(OperatorOptionCatalog.ById["operator.PreviewFontPoints"], 16);
        editor.WriteOperatorOption(OperatorOptionCatalog.ById["operator.ParentalBold"], true);
        editor.WriteOperatorOption(OperatorOptionCatalog.ById["operator.GlobalArrow"], true);
        editor.WriteOperatorOption(OperatorOptionCatalog.ById["operator.GlobalCtrlArrow"], true);
        fixture.Settings.SetValues(new Dictionary<string,object>{ ["operator.MessageItalic"] = true });
        fixture.Settings.Current.Operator.PreviewFontPoints.Should().Be(8);
        editor.ImportLicenceNames("fixture.db", new Dictionary<int, string> { [4] = "사용자 관리자" });
        editor.ConfirmOptions().Should().BeTrue();
        var result = fixture.Settings.Current.Operator;
        result.PreviewFontPoints.Should().Be(16);
        result.Parental.Bold.Should().BeTrue();
        result.Message.Italic.Should().BeTrue();
        result.GlobalArrow.Should().BeFalse();
        result.GlobalCtrlArrow.Should().BeTrue();
        fixture.Settings.Get(AxicultusSettingKeys.LicenceName4).Should().Be("사용자 관리자");
        editor.BeginOptionsEdit();
        editor.LicenceRows[3].Name = "";
        editor.ImportLicenceNames("fixture.db", new Dictionary<int, string> { [4] = "사용자 관리자" });
        editor.LicenceRows[3].Name.Should().BeEmpty();
    }

    private sealed class SettingsFixture : IDisposable
    {
        private SettingsFixture(string root)
        {
            Root = root;
            Settings = new SettingsService(new SettingsServiceOptions(
                Path.Combine(root, "settings.json"),
                Path.Combine(root, "Backups")));
            Theme = new RecordingThemeService();
            Database = new RecordingDatabaseMigrationService();
            PathPicker = new RecordingSettingsPathPicker();
            CommandCatalog = new CommandCatalog();
            Rehearsal = new RecordingOperationalDataRehearsalService();
        }

        public string Root { get; }

        public SettingsService Settings { get; }

        public RecordingThemeService Theme { get; }

        public RecordingDatabaseMigrationService Database { get; }

        public RecordingSettingsPathPicker PathPicker { get; }

        public CommandCatalog CommandCatalog { get; }

        public RecordingOperationalDataRehearsalService Rehearsal { get; }

        public static SettingsFixture Create()
        {
            var root = Path.Combine(Path.GetTempPath(), $"Axicultus_SettingsWindow_{Guid.NewGuid():N}");
            Directory.CreateDirectory(root);
            return new SettingsFixture(root);
        }

        public SettingsWindowViewModel CreateViewModel()
            => new(Settings, Theme, Database, PathPicker, CommandCatalog, Rehearsal);

        public void Dispose()
        {
            try
            {
                Directory.Delete(Root, recursive: true);
            }
            catch
            {
            }
        }
    }

    private sealed class RecordingThemeService : IThemeService
    {
        public ColorTheme CurrentTheme { get; private set; } = ColorTheme.Light;

        public InterfaceSize CurrentSize { get; private set; } = InterfaceSize.Standard;

        public double ScaleFactor => CurrentSize switch
        {
            InterfaceSize.Standard => 1.0,
            InterfaceSize.Large => 1.2,
            InterfaceSize.Senior => 1.4,
            _ => 1.0,
        };

        public string LastDiagnostic { get; private set; } = "";

        public List<ColorTheme> AppliedThemes { get; } = new();

        public List<InterfaceSize> AppliedSizes { get; } = new();

        public event EventHandler? ThemeChanged;

        public event EventHandler? SizeChanged;

        public void ApplyTheme(ColorTheme theme)
        {
            CurrentTheme = theme;
            AppliedThemes.Add(theme);
            LastDiagnostic = $"theme:{theme}";
            ThemeChanged?.Invoke(this, EventArgs.Empty);
        }

        public void ApplyInterfaceSize(InterfaceSize size)
        {
            CurrentSize = size;
            AppliedSizes.Add(size);
            LastDiagnostic = $"size:{size}";
            SizeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class RecordingDatabaseMigrationService : IDatabaseMigrationService
    {
        public DatabaseMigrationAnalysis Analysis { get; set; } = new(
            Succeeded: false,
            DatabasePath: "",
            SchemaVersion: 0,
            Tables: [],
            Issues: [new DatabaseMigrationIssue(DatabaseMigrationIssueKind.SourceMissing, DatabaseMigrationIssueSeverity.Error, "missing")]);

        public string? LastAnalyzedPath { get; private set; }

        public Task<DatabaseMigrationAnalysis> AnalyzeAsync(string databasePath)
        {
            LastAnalyzedPath = databasePath;
            return Task.FromResult(Analysis);
        }

        public Task<DatabaseMigrationReport> MigrateAsync(DatabaseMigrationRequest request)
            => throw new NotSupportedException();
    }

    private sealed class RecordingSettingsPathPicker : ISettingsPathPicker
    {
        public string? WorkingFolderResult { get; set; }

        public string? AdminDatabasePathResult { get; set; }

        public string? DataBackupRootResult { get; set; }

        public string? SettingsImportPathResult { get; set; }

        public string? SettingsExportPathResult { get; set; }

        public string? LastWorkingFolderInitialPath { get; private set; }

        public string? LastAdminDatabaseInitialPath { get; private set; }

        public string? LastDataBackupRootInitialPath { get; private set; }

        public string? LastSettingsImportInitialPath { get; private set; }

        public string? LastSettingsExportInitialPath { get; private set; }

        public Task<string?> PickWorkingFolderAsync(string initialPath)
        {
            LastWorkingFolderInitialPath = initialPath;
            return Task.FromResult(WorkingFolderResult);
        }

        public Task<string?> PickAdminDatabaseAsync(string initialPath)
        {
            LastAdminDatabaseInitialPath = initialPath;
            return Task.FromResult(AdminDatabasePathResult);
        }

        public Task<string?> PickDataBackupRootAsync(string initialPath)
        {
            LastDataBackupRootInitialPath = initialPath;
            return Task.FromResult(DataBackupRootResult);
        }

        public Task<string?> PickSettingsImportAsync(string initialPath)
        {
            LastSettingsImportInitialPath = initialPath;
            return Task.FromResult(SettingsImportPathResult);
        }

        public Task<string?> PickSettingsExportAsync(string initialPath)
        {
            LastSettingsExportInitialPath = initialPath;
            return Task.FromResult(SettingsExportPathResult);
        }
    }

    private sealed class RecordingOperationalDataRehearsalService : IOperationalDataRehearsalService
    {
        public OperationalDataRehearsalReport Report { get; set; } = CreateRehearsalReport(
            succeeded: true,
            assetCount: 0,
            tableCount: 0,
            issues: []);

        public OperationalDataRehearsalRequest? LastRequest { get; private set; }

        public Task<OperationalDataRehearsalReport> RunAsync(
            OperationalDataRehearsalRequest? request = null,
            CancellationToken cancellationToken = default)
        {
            LastRequest = request;
            return Task.FromResult(Report);
        }
    }

    private static OperationalDataRehearsalReport CreateRehearsalReport(
        bool succeeded,
        int assetCount,
        int tableCount,
        IReadOnlyList<OperationalDataRehearsalIssue> issues)
    {
        var assetItems = Enumerable
            .Range(1, assetCount)
            .Select(index => new AssetMigrationItem(
                $@"C:\Source\file{index}.png",
                $@"C:\Destination\file{index}.png",
                $"file{index}.png",
                10,
                "hash",
                AssetMigrationItemStatus.Planned))
            .ToArray();
        var tables = Enumerable
            .Range(1, tableCount)
            .Select(index => new DatabaseTable(index == 1 ? "FOLDER" : $"TABLE_{index}", "CREATE TABLE T (Id INTEGER);"))
            .ToArray();

        return new OperationalDataRehearsalReport(
            succeeded,
            AxicultusSettingsSnapshot.CreateDefault(),
            @"C:\Source",
            @"C:\Destination",
            @"C:\Backup",
            @"C:\Source\Admin\Database\AxicultusDb.db",
            new AssetMigrationReport(
                succeeded,
                IsDryRun: true,
                @"C:\Source",
                @"C:\Destination",
                @"C:\Backup",
                BackupDirectory: null,
                assetItems,
                []),
            new AdminDatabaseSchemaInventory(
                Succeeded: succeeded,
                @"C:\Source\Admin\Database\AxicultusDb.db",
                SchemaVersion: 4,
                tables,
                new Dictionary<string, IReadOnlyList<DatabaseColumn>>(),
                []),
            issues);
    }
}
