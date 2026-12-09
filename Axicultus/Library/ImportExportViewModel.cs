using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Axicultus.Wpf.Data;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Settings;

namespace Axicultus.Wpf.Library;

public sealed partial class SelectableImportSourceFolder(ImportSourceFolder folder) : ObservableObject
{
    [ObservableProperty] private bool _isSelected = true;

    public string Name { get; } = folder.Name;

    public int SongCount { get; } = folder.SongCount;
}

public sealed partial class SelectableExportSongCandidate(ExportSongCandidate song) : ObservableObject
{
    [ObservableProperty] private bool _isSelected = true;

    public int SongId { get; } = song.SongId;

    public string Title { get; } = song.Title;

    public int FolderNo { get; } = song.FolderNo;

    public string FolderName { get; } = song.FolderName;

    public int SongNumber { get; } = song.SongNumber;
}

public sealed partial class ImportExportViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly IImportExportService _service;

    [ObservableProperty] private string _workingFolder = "";
    [ObservableProperty] private string _databasePath = "";
    [ObservableProperty] private string _backupRoot = "";
    [ObservableProperty] private string _importSourcePath = "";
    [ObservableProperty] private string _exportOutputPath = "";
    [ObservableProperty] private string _statusMessage = "";
    [ObservableProperty] private string _validationMessage = "";
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private SongFolderSummary? _selectedTargetFolder;
    [ObservableProperty] private SongFolderSummary? _selectedExportFolder;
    [ObservableProperty] private ImportDuplicatePolicy _importDuplicatePolicy = ImportDuplicatePolicy.KeepExisting;
    [ObservableProperty] private ExportFormat _selectedExportFormat = ExportFormat.Xml;
    [ObservableProperty] private bool _exportIncludeSongNumber;
    [ObservableProperty] private bool _exportIncludeTitle = true;
    [ObservableProperty] private bool _exportIncludeCopyright;
    [ObservableProperty] private bool _exportIncludeBookReference = true;
    [ObservableProperty] private bool _exportIncludeUserReference = true;
    [ObservableProperty] private bool _exportIncludeKey;
    [ObservableProperty] private bool _exportIncludeCapo;
    [ObservableProperty] private bool _exportIncludeTiming;
    [ObservableProperty] private bool _exportIncludeNotations;
    [ObservableProperty] private bool _exportIncludeIndex;
    [ObservableProperty] private bool _exportOneSongPerPage;

    public ImportExportViewModel(ISettingsService settings, IImportExportService service)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _service = service ?? throw new ArgumentNullException(nameof(service));

        LoadCommand = new AsyncRelayCommand(LoadAsync);
        PreviewImportCommand = new AsyncRelayCommand(PreviewImportAsync, () => !IsBusy);
        ImportCommand = new AsyncRelayCommand(ImportAsync, () => !IsBusy);
        RefreshExportCandidatesCommand = new AsyncRelayCommand(RefreshExportCandidatesAsync, () => !IsBusy);
        ExportCommand = new AsyncRelayCommand(ExportAsync, () => !IsBusy);
    }

    public ObservableCollection<SongFolderSummary> Folders { get; } = [];

    public ObservableCollection<SelectableImportSourceFolder> ImportSourceFolders { get; } = [];

    public ObservableCollection<SelectableExportSongCandidate> ExportCandidates { get; } = [];

    public IReadOnlyList<ImportDuplicatePolicy> DuplicatePolicies { get; } =
    [
        ImportDuplicatePolicy.KeepExisting,
        ImportDuplicatePolicy.SkipExisting,
        ImportDuplicatePolicy.ReplaceExisting,
    ];

    public IReadOnlyList<ExportFormat> ExportFormats { get; } =
    [
        ExportFormat.Xml,
        ExportFormat.Json,
        ExportFormat.AxicultusText,
        ExportFormat.AxicultusDatabase,
        ExportFormat.Html,
        ExportFormat.Rtf,
    ];

    public IAsyncRelayCommand LoadCommand { get; }

    public IAsyncRelayCommand PreviewImportCommand { get; }

    public IAsyncRelayCommand ImportCommand { get; }

    public IAsyncRelayCommand RefreshExportCandidatesCommand { get; }

    public IAsyncRelayCommand ExportCommand { get; }

    partial void OnIsBusyChanged(bool value)
    {
        PreviewImportCommand.NotifyCanExecuteChanged();
        ImportCommand.NotifyCanExecuteChanged();
        RefreshExportCandidatesCommand.NotifyCanExecuteChanged();
        ExportCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedExportFormatChanged(ExportFormat value)
    {
        if (!string.IsNullOrWhiteSpace(WorkingFolder))
        {
            ExportOutputPath = _service.GetDefaultExportPath(WorkingFolder, DateOnly.FromDateTime(DateTime.Today), value);
        }
    }

    public async Task LoadAsync()
    {
        WorkingFolder = NormalizePath(_settings.Current.General.WorkingFolder);
        DatabasePath = ResolveDatabasePath();
        BackupRoot = ResolveBackupRoot();
        ExportOutputPath = _service.GetDefaultExportPath(WorkingFolder, DateOnly.FromDateTime(DateTime.Today), SelectedExportFormat);

        await RunBusyAsync(async () =>
        {
            var folders = (await _service.GetFoldersAsync(DatabasePath).ConfigureAwait(true))
                .Where(folder => folder.IsEnabled)
                .OrderBy(folder => folder.FolderNo)
                .ToArray();
            Folders.ReplaceWith(folders);
            SelectedTargetFolder = Folders.FirstOrDefault();
            SelectedExportFolder = Folders.FirstOrDefault();
            StatusMessage = UiText.Format(nameof(ImportExportViewModel), "FoldersLoaded", Folders.Count);
        }).ConfigureAwait(true);
    }

    public async Task PreviewImportAsync()
    {
        ValidationMessage = "";
        if (string.IsNullOrWhiteSpace(ImportSourcePath))
        {
            ValidationMessage = UiText.Get(nameof(ImportExportViewModel), "SourcePathEmpty");
            return;
        }

        await RunBusyAsync(async () =>
        {
            var preview = await _service.PreviewImportAsync(ImportSourcePath).ConfigureAwait(true);
            ImportSourceFolders.ReplaceWith(preview.Folders.Select(folder => new SelectableImportSourceFolder(folder)));
            StatusMessage = preview.Succeeded
                ? UiText.Format(nameof(ImportExportViewModel), "ImportItemsFound", preview.TotalSongs)
                : FormatIssues(preview.Issues, UiText.Get(nameof(ImportExportViewModel), "PreviewFailed"));
        }).ConfigureAwait(true);
    }

    public async Task ImportAsync()
    {
        ValidationMessage = "";
        if (SelectedTargetFolder is null)
        {
            ValidationMessage = UiText.Get(nameof(ImportExportViewModel), "TargetFolderNotSelected");
            return;
        }

        if (ImportSourceFolders.Count == 0)
        {
            await PreviewImportAsync().ConfigureAwait(true);
        }

        var selectedFolders = ImportSourceFolders
            .Where(folder => folder.IsSelected)
            .Select(folder => folder.Name)
            .ToArray();
        if (selectedFolders.Length == 0)
        {
            ValidationMessage = UiText.Get(nameof(ImportExportViewModel), "NoSourceFolders");
            return;
        }

        await RunBusyAsync(async () =>
        {
            var report = await _service.ImportAsync(new ImportRequest(
                DatabasePath,
                BackupRoot,
                ImportSourcePath,
                SelectedTargetFolder.FolderNo,
                selectedFolders,
                ImportDuplicatePolicy)).ConfigureAwait(true);
            StatusMessage = report.Succeeded
                ? UiText.Format(nameof(ImportExportViewModel), "Imported", report.ImportedNew + report.Replaced, report.Skipped)
                : FormatIssues(report.Issues, UiText.Format(nameof(ImportExportViewModel), "ImportFailed", report.ImportedNew + report.Replaced, report.Failed));
        }).ConfigureAwait(true);
    }

    public async Task RefreshExportCandidatesAsync()
    {
        ValidationMessage = "";
        if (SelectedExportFolder is null)
        {
            ValidationMessage = UiText.Get(nameof(ImportExportViewModel), "ExportFolderNotSelected");
            return;
        }

        await RunBusyAsync(async () =>
        {
            var candidates = await _service.GetExportCandidatesAsync(
                DatabasePath,
                [SelectedExportFolder.FolderNo]).ConfigureAwait(true);
            ExportCandidates.ReplaceWith(candidates.Select(candidate => new SelectableExportSongCandidate(candidate)));
            StatusMessage = UiText.Format(nameof(ImportExportViewModel), "ExportItemsFound", ExportCandidates.Count);
        }).ConfigureAwait(true);
    }

    public async Task ExportAsync()
    {
        ValidationMessage = "";
        if (string.IsNullOrWhiteSpace(ExportOutputPath))
        {
            ValidationMessage = UiText.Get(nameof(ImportExportViewModel), "ExportPathEmpty");
            return;
        }

        if (ExportCandidates.Count == 0)
        {
            await RefreshExportCandidatesAsync().ConfigureAwait(true);
        }

        var selectedSongs = ExportCandidates
            .Where(candidate => candidate.IsSelected)
            .Select(candidate => candidate.SongId)
            .ToArray();
        if (selectedSongs.Length == 0)
        {
            ValidationMessage = UiText.Get(nameof(ImportExportViewModel), "NoExportSongs");
            return;
        }

        await RunBusyAsync(async () =>
        {
            var report = await _service.ExportAsync(new ExportRequest(
                DatabasePath,
                ExportOutputPath,
                SelectedExportFormat,
                selectedSongs,
                SelectedExportFolder is null ? [] : [SelectedExportFolder.FolderNo],
                BuildPraiseBookOptions())).ConfigureAwait(true);
            StatusMessage = report.Succeeded
                ? UiText.Format(nameof(ImportExportViewModel), "Exported", report.ExportedSongs)
                : FormatIssues(report.Issues, UiText.Get(nameof(ImportExportViewModel), "ExportFailed"));
        }).ConfigureAwait(true);
    }

    private PraiseBookExportOptions BuildPraiseBookOptions()
        => new(
            IncludeSongNumber: ExportIncludeSongNumber,
            IncludeTitle: ExportIncludeTitle,
            IncludeCopyright: ExportIncludeCopyright,
            IncludeBookReference: ExportIncludeBookReference,
            IncludeUserReference: ExportIncludeUserReference,
            IncludeKey: ExportIncludeKey,
            IncludeCapo: ExportIncludeCapo,
            IncludeTiming: ExportIncludeTiming,
            IncludeNotations: ExportIncludeNotations,
            IncludeIndex: ExportIncludeIndex,
            OneSongPerPage: ExportOneSongPerPage);

    private async Task RunBusyAsync(Func<Task> work)
    {
        IsBusy = true;
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException
            or System.Data.Common.DbException) // a locked or unreadable database
        {
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private string ResolveDatabasePath()
    {
        var explicitPath = NormalizePath(_settings.Current.Data.AdminDatabasePath);
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return explicitPath;
        }

        return string.IsNullOrWhiteSpace(WorkingFolder)
            ? ""
            : NormalizePath(ProductStorage.SongDatabase(WorkingFolder));
    }

    private string ResolveBackupRoot()
    {
        var explicitPath = NormalizePath(_settings.Current.Data.BackupRoot);
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return explicitPath;
        }

        return string.IsNullOrWhiteSpace(DatabasePath)
            ? ""
            : NormalizePath(Path.Combine(Path.GetDirectoryName(DatabasePath) ?? WorkingFolder, "Backups"));
    }

    private static string NormalizePath(string path)
        => string.IsNullOrWhiteSpace(path) ? "" : Path.GetFullPath(path);

    private static string FormatIssues(IReadOnlyList<ImportExportIssue> issues, string fallback)
    {
        var detail = string.Join("; ", issues.Select(issue => issue.Message));
        return string.IsNullOrWhiteSpace(detail) ? fallback : $"{fallback}: {detail}";
    }
}
