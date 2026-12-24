using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Support;
using Axicultus.Module;

namespace Axicultus.Wpf.Library;

public enum PowerPointListingStyle
{
    List = 0,
    Preview = 1,
}

/// <summary>PowerPoint 갤러리 항목 — 파일 경로와 표시용 파일명.</summary>
public sealed partial class PowerPointFileItem(string filePath) : ObservableObject
{
    public string FilePath { get; } = filePath;

    public string FileName { get; } = Path.GetFileName(filePath);

    [ObservableProperty]
    private ImageSource? _thumbnailImage;

    [ObservableProperty]
    private string _thumbnailStatus = UiText.Get("PowerPointLibraryWindow", "PreviewPending");
}

/// <summary>
/// PowerPoint 폴더 브라우저(FrmMain PowerP 탭 포팅) — 폴더의 PPT 덱을 목록으로 보여 주고,
/// 선택한 덱을 예배 순서에 추가한다. 폴더 탐색은 IPowerPointLibraryService, 추가는 주입된 콜백(=MainViewModel).
/// </summary>
public sealed partial class PowerPointLibraryViewModel : ObservableObject
{
    private const int ThumbnailPixelWidth = LegacyPowerPointImageSize.Width;
    private const int ThumbnailPixelHeight = LegacyPowerPointImageSize.Height;

    private readonly IPowerPointLibraryService _service;
    private readonly Action<string> _addToQueue;
    private readonly IPowerPointRenderService? _render;
    private readonly Func<byte[], ImageSource> _decodeThumbnail;
    private readonly Action<PowerPointListingStyle>? _listingStyleChanged;
    private readonly Action<PowerPointSortOrder>? _sortOrderChanged;
    private readonly Func<string, bool> _deleteFile;
    private readonly string _rootFolderPath;
    private bool _suppressSelectedFolderReload;
    private CancellationTokenSource? _thumbnailCts;
    // 폴더에서 읽은 전체 PPT(검색 필터 적용 전 원본). 검색 상자는 이 목록에서 걸러 Presentations 에 보여 준다.
    private readonly List<PowerPointFileItem> _allFiles = [];

    [ObservableProperty]
    private string _folderPath = string.Empty;

    [ObservableProperty]
    private PowerPointFolderItem? _selectedFolder;

    // 검색어 — 파일명에 이 글자가 든 PPT 만 목록에 보인다(대소문자 무시). 비우면 전부. 큰 폴더에서 빠르게 찾는 현대 기능.
    [ObservableProperty]
    private string _filterText = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddSelectedCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeleteSelectedCommand))]
    private PowerPointFileItem? _selectedFile;

    [ObservableProperty]
    private string _statusText = string.Empty;

    // FrmMain ShowPowerpointFolderContents 는 선택 폴더 아래를 재귀로 훑는다. 기본 true 로 맞춘다.
    [ObservableProperty]
    private bool _includeSubfolders = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListStyle))]
    [NotifyPropertyChangedFor(nameof(IsPreviewStyle))]
    [NotifyPropertyChangedFor(nameof(ListingStyleLabel))]
    private PowerPointListingStyle _listingStyle = PowerPointListingStyle.List;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHymnNumberSort))]
    [NotifyPropertyChangedFor(nameof(IsTitleSort))]
    private PowerPointSortOrder _sortOrder;

    public bool IsHymnNumberSort => SortOrder == PowerPointSortOrder.HymnNumber;
    public bool IsTitleSort => SortOrder == PowerPointSortOrder.Title;

    [RelayCommand]
    private void SelectSortOrder(PowerPointSortOrder order) => SortOrder = order;

    public PowerPointLibraryViewModel(
        IPowerPointLibraryService service,
        Action<string> addToQueue,
        string initialFolder,
        IPowerPointRenderService? render = null,
        Func<byte[], ImageSource>? thumbnailDecoder = null,
        PowerPointListingStyle initialListingStyle = PowerPointListingStyle.List,
        Action<PowerPointListingStyle>? listingStyleChanged = null,
        Func<string, bool>? deleteFile = null,
        string? sourceFolder = null,
        PowerPointSortOrder initialSortOrder = PowerPointSortOrder.HymnNumber,
        Action<PowerPointSortOrder>? sortOrderChanged = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _addToQueue = addToQueue ?? throw new ArgumentNullException(nameof(addToQueue));
        _render = render;
        _decodeThumbnail = thumbnailDecoder ?? DecodeImage;
        _listingStyleChanged = listingStyleChanged;
        _sortOrder = initialSortOrder;
        _sortOrderChanged = sortOrderChanged;
        _deleteFile = deleteFile ?? RecycleBinFileDeleter.Delete;
        _rootFolderPath = initialFolder ?? string.Empty;
        _folderPath = _rootFolderPath;
        _listingStyle = initialListingStyle is PowerPointListingStyle.Preview
            ? PowerPointListingStyle.Preview
            : PowerPointListingStyle.List;

        LoadCommand = new RelayCommand(Load);
        AddSelectedCommand = new RelayCommand(AddSelected, () => SelectedFile is not null);
        DeleteSelectedCommand = new RelayCommand(DeleteSelected, () => SelectedFile is not null);
        UseListStyleCommand = new RelayCommand(UseListStyle);
        UsePreviewStyleCommand = new RelayCommand(UsePreviewStyle);

        BuildFolderGroups(sourceFolder);
    }

    public ObservableCollection<PowerPointFolderItem> FolderGroups { get; } = [];

    private readonly PresentationCollection _presentations = [];
    public ObservableCollection<PowerPointFileItem> Presentations => _presentations;

    private sealed class PresentationCollection : ObservableCollection<PowerPointFileItem>
    {
        public void Reorder(IEnumerable<PowerPointFileItem> ordered)
        {
            // Recycling wrap panels need one reset after the final order is installed.
            // Intermediate Move events can leave a recycled cell at the wrong index.
            CheckReentrancy();
            int index = 0;
            foreach (var item in ordered) Items[index++] = item;
            OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        }
    }

    public IRelayCommand LoadCommand { get; }

    public IRelayCommand AddSelectedCommand { get; }

    public IRelayCommand DeleteSelectedCommand { get; }

    public IRelayCommand UseListStyleCommand { get; }

    public IRelayCommand UsePreviewStyleCommand { get; }

    public bool IsListStyle => ListingStyle == PowerPointListingStyle.List;

    public bool IsPreviewStyle => ListingStyle == PowerPointListingStyle.Preview;

    public string ListingStyleLabel => IsPreviewStyle ? "Preview" : "List";

    partial void OnIncludeSubfoldersChanged(bool value) => Load();

    partial void OnSortOrderChanged(PowerPointSortOrder value)
    {
        var ordered = PowerPointSourceFiles.Sort(_allFiles, file => file.FilePath, value).ToArray();
        _allFiles.Clear();
        _allFiles.AddRange(ordered);
        _presentations.Reorder(ordered.Where(file => FileNameFilter.Matches(file.FileName, FilterText)));
        _sortOrderChanged?.Invoke(value);
    }

    partial void OnSelectedFolderChanged(PowerPointFolderItem? value)
    {
        if (value is null)
        {
            return;
        }

        FolderPath = value.FolderPath;
        if (!_suppressSelectedFolderReload)
        {
            Load();
        }
    }

    // 검색어가 바뀌면 다시 읽지 않고(폴더 탐색은 비쌈) 이미 읽어 둔 전체 목록에서 걸러 보여 준다.
    partial void OnFilterTextChanged(string value)
    {
        ApplyFilter();
        if (IsPreviewStyle)
        {
            _ = LoadThumbnailsAsync();
        }
    }

    internal void ChangeSourceFolder(string? sourceFolder)
    {
        BuildFolderGroups(sourceFolder);
        Load();
    }

    private void BuildFolderGroups(string? sourceFolder)
    {
        _suppressSelectedFolderReload = true;
        try
        {
            FolderGroups.Clear();
            foreach (var folder in _service.EnumerateFolders(_rootFolderPath))
            {
                FolderGroups.Add(folder);
            }

            var index = Axicultus.Module.SourceFileFolder.IncludeSelection(FolderGroups, sourceFolder,
                group => group.FolderPath, path => new PowerPointFolderItem(path, path));
            SelectedFolder = index < 0 ? null : FolderGroups[index];
            FolderPath = SelectedFolder?.FolderPath ?? _rootFolderPath;
        }
        finally
        {
            _suppressSelectedFolderReload = false;
        }
    }

    // 현재 폴더의 PPT 파일 목록을 다시 읽는다(전체를 _allFiles 에 담고, 검색어 적용해 화면 목록 구성).
    private void Load()
    {
        _thumbnailCts?.Cancel();
        _thumbnailCts = null;
        _allFiles.Clear();
        foreach (var path in _service.EnumeratePresentations(FolderPath, IncludeSubfolders, SortOrder))
        {
            _allFiles.Add(new PowerPointFileItem(path));
        }

        ApplyFilter();
        if (IsPreviewStyle)
        {
            _ = LoadThumbnailsAsync();
        }
    }

    // 검색어로 _allFiles 를 걸러 Presentations(화면 목록)를 다시 만든다 — 순수 비교는 FileNameFilter 가 맡는다.
    private void ApplyFilter()
    {
        _thumbnailCts?.Cancel();
        Presentations.Clear();
        foreach (var file in _allFiles.Where(f => FileNameFilter.Matches(f.FileName, FilterText)))
        {
            Presentations.Add(file);
        }

        // 선택한 파일이 걸러져 목록에서 빠지면 선택을 해제한다 — 숨은(안 보이는) 항목이 선택된 채 "추가"되는 사고를 막는다.
        // ImageLibraryViewModel 와 동일한 가드: 바인딩된 컬렉션을 다시 만들 때 선택 유효성은 VM 이 직접 책임진다(Selector reset 에 기대지 않음).
        if (SelectedFile is not null && !Presentations.Contains(SelectedFile))
        {
            SelectedFile = null;
        }

        if (_allFiles.Count == 0)
        {
            StatusText = UiText.Get("PowerPointLibraryWindow", "NoFiles");
        }
        else if (Presentations.Count == _allFiles.Count)
        {
            StatusText = UiText.Format("PowerPointLibraryWindow", "FileCount", _allFiles.Count);
        }
        else
        {
            StatusText = UiText.Format("PowerPointLibraryWindow", "FilteredCount", Presentations.Count, _allFiles.Count, FilterText.Trim());
        }
    }

    public async Task LoadThumbnailsAsync(CancellationToken cancellationToken = default)
    {
        _thumbnailCts?.Cancel();
        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _thumbnailCts = linkedCts;
        var token = linkedCts.Token;

        try
        {
            var items = Presentations.ToArray();
            foreach (var item in items)
            {
                item.ThumbnailImage = null;
                item.ThumbnailStatus = _render is null ? UiText.Get("PowerPointLibraryWindow", "NoRenderer") : UiText.Get("PowerPointLibraryWindow", "Rendering");
            }

            if (_render is null)
            {
                return;
            }

            foreach (var item in items)
            {
                token.ThrowIfCancellationRequested();
                var result = await _render.RenderSlideAsync(
                    new PowerPointRenderRequest(item.FilePath, 1, ThumbnailPixelWidth, ThumbnailPixelHeight, TimeSpan.FromSeconds(60)),
                    token).ConfigureAwait(true);

                token.ThrowIfCancellationRequested();

                if (result.Succeeded && result.Slide is { } slide)
                {
                    try
                    {
                        var thumbnail = await Task.Run(() => _decodeThumbnail(slide.ImageBytes), token).ConfigureAwait(true);
                        token.ThrowIfCancellationRequested();
                        item.ThumbnailImage = thumbnail;
                        item.ThumbnailStatus = UiText.Format("PowerPointLibraryWindow", "SlideOf", slide.SlideCount);
                    }
                    catch (Exception ex) when (
                        ex is NotSupportedException or FileFormatException or ArgumentException or OverflowException or IOException)
                    {
                        item.ThumbnailStatus = UiText.Get("PowerPointLibraryWindow", "DecodeFailed");
                    }
                }
                else
                {
                    item.ThumbnailStatus = result.ErrorMessage ?? UiText.Get("PowerPointLibraryWindow", "RenderFailed");
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            StatusText = UiText.Format("PowerPointLibraryWindow", "RenderFailedStatus", ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_thumbnailCts, linkedCts))
            {
                _thumbnailCts = null;
            }

            linkedCts.Dispose();
        }
    }

    private void UseListStyle()
    {
        ListingStyle = PowerPointListingStyle.List;
        _listingStyleChanged?.Invoke(ListingStyle);
        _thumbnailCts?.Cancel();
    }

    private void UsePreviewStyle()
    {
        ListingStyle = PowerPointListingStyle.Preview;
        _listingStyleChanged?.Invoke(ListingStyle);
        _ = LoadThumbnailsAsync();
    }

    // 선택한 덱을 예배 순서에 추가(MainViewModel.AddPowerPoint 위임).
    private void AddSelected()
    {
        if (SelectedFile is null)
        {
            return;
        }

        AddFiles(new[] { SelectedFile });
    }

    /// <summary>True, with the reason shown, when the service order may not be changed (the licence).</summary>
    internal Func<bool>? RefuseAdd { get; set; }

    /// <summary>FrmMain PowerpointList multi-select add: 선택된 모든 PPT 파일을 현재 순서대로 예배 순서에 추가한다.</summary>
    public int AddFiles(IEnumerable<PowerPointFileItem> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        var selection = files.Where(file => file is not null).ToList();
        if (selection.Count == 0)
        {
            return 0;
        }

        if (RefuseAdd?.Invoke() == true) return 0;
        foreach (var file in selection)
        {
            _addToQueue(file.FilePath);
        }

        StatusText = selection.Count == 1
            ? UiText.Format("PowerPointLibraryWindow", "AddedOne", selection[0].FileName)
            : UiText.Format("PowerPointLibraryWindow", "AddedMany", selection.Count);
        return selection.Count;
    }

    private void DeleteSelected()
    {
        if (SelectedFile is not null)
        {
            DeleteFiles([SelectedFile]);
        }
    }

    public int DeleteFiles(IEnumerable<PowerPointFileItem> files)
    {
        ArgumentNullException.ThrowIfNull(files);

        var selection = files
            .Where(file => file is not null)
            .GroupBy(file => file.FilePath, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
        if (selection.Count == 0)
        {
            return 0;
        }

        var deletedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in selection)
        {
            if (_deleteFile(file.FilePath))
            {
                deletedPaths.Add(file.FilePath);
            }
        }

        if (deletedPaths.Count == 0)
        {
            StatusText = UiText.Get("PowerPointLibraryWindow", "NoneDeleted");
            return 0;
        }

        _allFiles.RemoveAll(file => deletedPaths.Contains(file.FilePath));
        if (SelectedFile is not null && deletedPaths.Contains(SelectedFile.FilePath))
        {
            SelectedFile = null;
        }

        ApplyFilter();
        if (IsPreviewStyle)
        {
            _ = LoadThumbnailsAsync();
        }

        StatusText = deletedPaths.Count == 1
            ? UiText.Format("PowerPointLibraryWindow", "DeletedOne", Path.GetFileName(deletedPaths.First()))
            : UiText.Format("PowerPointLibraryWindow", "DeletedMany", deletedPaths.Count);
        return deletedPaths.Count;
    }

    private static BitmapFrame DecodeImage(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes);
        var decoder = BitmapDecoder.Create(
            stream,
            BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile,
            BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        frame.Freeze();
        return frame;
    }
}
