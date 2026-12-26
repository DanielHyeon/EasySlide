using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Settings;

namespace Axicultus.Wpf.Library;

public sealed record BibleSelectionChangedEventArgs(BibleSelection Selection);

public sealed partial class BibleViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly IBibleRepository _repository;
    private BiblePassageResult _currentResult = new("", [], IsSequential: true, WasLimited: false);
    private BiblePassageResult? _searchReferences;
    private bool _changingVersion;
    private Task? _catalogLoad;
    private BibleSelection _baseSelection = new("", "");
    private int? _verseSelectionAnchorIndex;
    private System.Threading.CancellationTokenSource? _search;

    [ObservableProperty] private string _workingFolder = "";
    [ObservableProperty] private BibleVersion? _selectedVersion;
    [ObservableProperty] private BibleBook? _selectedBook;
    [ObservableProperty] private string _searchText = "";
    // 타이핑한 구절 참조(예: "창 1:1-2:3") — 책·검색 콤보 없이 바로 해당 구절로 점프(레거시 인라인 성경 typed-reference).
    [ObservableProperty] private string _typedReference = "";
    // typed-reference 점프가 찾은 본문 범위(시작 오프셋·길이) — 호스트가 본문 박스에서 그 범위를 하이라이트하는 데 쓴다.
    [ObservableProperty] private int _lastReferenceStart;
    [ObservableProperty] private int _lastReferenceLength;
    [ObservableProperty] private BibleSearchMatchMode _matchMode = BibleSearchMatchMode.AllWords;
    [ObservableProperty] private bool _searchSelectedBookOnly;
    [ObservableProperty] private bool _showVerses = true;
    [ObservableProperty] private string _passageText = "";
    [ObservableProperty] private string _selectedPassageId = "";
    [ObservableProperty] private string _selectedPassageTitle = "";
    [ObservableProperty] private BibleSelection _selectedSelection = new("", "");
    [ObservableProperty] private BibleVersion? _previewRegion1Version;
    [ObservableProperty] private BibleVersion? _previewRegion2Version;
    [ObservableProperty] private bool _useRegion2Preview;
    [ObservableProperty] private string _previewPassageId = "";
    [ObservableProperty] private string _previewPassageTitle = "";
    [ObservableProperty] private string _previewRegionSummary = "";
    [ObservableProperty] private string _statusMessage = "";
    [ObservableProperty] private string _validationMessage = "";
    [ObservableProperty] private bool _isBusy;

    internal BibleViewModel ForCatalog(string path) => new(_settings, new BibleRepository(path));
    internal string CatalogRoot => _settings.Current.General.WorkingFolder;

    public BibleViewModel(ISettingsService settings, IBibleRepository repository)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        LoadSelectedBookCommand = new AsyncRelayCommand(LoadSelectedBookAsync, () => !IsBusy && SelectedVersion is not null && SelectedBook is not null);
        SearchCommand = new AsyncRelayCommand(SearchAsync, () => (!IsBusy || _search != null) && SelectedVersion is not null,
            AsyncRelayCommandOptions.AllowConcurrentExecutions);
    }

    public event EventHandler<BibleSelectionChangedEventArgs>? SelectionChanged;

    public ObservableCollection<BibleVersion> Versions { get; } = [];

    public IEnumerable<BibleVersion> Region2VersionOptions => Versions;

    public ObservableCollection<BibleBook> Books { get; } = [];
    private static readonly BibleBook ResultsBook = new(-1, UiText.Get("BibleWindow", "SearchResults"));
    public IEnumerable<BibleBook> BrowserBooks => _currentResult.IsSequential ? Books : Books.Append(ResultsBook);
    public BibleBook? SelectedBrowserBook
    {
        get => _currentResult.IsSequential ? SelectedBook : ResultsBook;
        set
        {
            if (value is null || value == ResultsBook) return;
            if (value == SelectedBook && !_currentResult.IsSequential)
            {
                CancelSearch();
                _ = LoadSelectedBookAsync();
            }
            else SelectedBook = value;
        }
    }

    private void SetPassageResult(BiblePassageResult result)
    {
        var changedMode = _currentResult.IsSequential != result.IsSequential;
        _currentResult = result;
        if (result.IsSequential) _searchReferences = null;
        PassageText = result.Text;
        if (changedMode) OnPropertyChanged(nameof(BrowserBooks));
        OnPropertyChanged(nameof(SelectedBrowserBook));
    }

    public IReadOnlyList<BibleSearchMatchMode> MatchModes { get; } =
        [BibleSearchMatchMode.AllWords, BibleSearchMatchMode.AnyWord, BibleSearchMatchMode.ExactPhrase];

    public IAsyncRelayCommand LoadSelectedBookCommand { get; }

    public IAsyncRelayCommand SearchCommand { get; }

    public Task LoadAsync()
    {
        if (_catalogLoad is { IsCompleted: false }) return _catalogLoad;
        if (IsBusy) return Task.CompletedTask;
        _catalogLoad = LoadCatalogAsync();
        return _catalogLoad;
    }

    private async Task LoadCatalogAsync()
    {
        IsBusy = true;
        try
        {
            ValidationMessage = "";
            WorkingFolder = NormalizePath(_settings.Current.General.WorkingFolder);
            var folder = WorkingFolder;
            var originalVersion = SelectedVersion;
            var versions = await Task.Run(() => _repository.GetVersions(folder));
            while (true)
            {
                var selection = SelectedVersion;
                var bookNumber = SelectedBook?.Number;
                var showVerses = ShowVerses;
                var version = selection != originalVersion
                    ? versions.FirstOrDefault(candidate => candidate.FileName == selection?.FileName)
                    : null;
                version ??= versions.FirstOrDefault();
                var (books, book, passage) = await Task.Run(() =>
                {
                    IReadOnlyList<BibleBook> available = version is null ? [] : _repository.GetBooks(version);
                    var selected = available.FirstOrDefault(candidate => candidate.Number == bookNumber) ?? available.FirstOrDefault();
                    var result = version is not null && selected is not null
                        ? _repository.LoadBook(version, selected.Number, showVerses)
                        : new BiblePassageResult("", [], IsSequential: true, WasLimited: false);
                    return (available, selected, result);
                });

                // A version, book or verse display change may arrive while SQLite is reading.
                if (SelectedVersion != selection || SelectedBook?.Number != bookNumber || ShowVerses != showVerses) continue;

                _changingVersion = true;
                try
                {
                    Versions.ReplaceWith(versions);
                    SelectedVersion = version;
                    Books.ReplaceWith(books);
                    SelectedBook = book;
                }
                finally { _changingVersion = false; }
                ClearSelection();
                SetPassageResult(passage);
                PreviewRegion1Version = version;
                PreviewRegion2Version = versions.FirstOrDefault(candidate => candidate != version);
                break;
            }

            ValidationMessage = Versions.Count == 0
                ? UiText.Get("BibleWindow", "NoCatalog")
                : "";
            StatusMessage = Versions.Count == 0
                ? ""
                : UiText.Format("BibleWindow", "VersionsLoaded", Versions.Count);
        }
        catch (Exception ex) when (IsRecoverableBibleException(ex) || ex is ArgumentException)
        {
            Versions.Clear();
            Books.Clear();
            SelectedVersion = null;
            SelectedBook = null;
            PreviewRegion1Version = null;
            PreviewRegion2Version = null;
            PassageText = "";
            SetPassageResult(new BiblePassageResult("", [], IsSequential: true, WasLimited: false));
            ClearSelection();
            ValidationMessage = UiText.Format("BibleWindow", "LoadFailed", ex.Message);
            StatusMessage = "";
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    /// <summary>
    /// 성경 버전의 표시 이름을 바꾼다(성경 버전 관리 — 레거시 FrmBibleRename 대응).
    /// 이름이 같으면 변경 없이 성공, 다른 버전과 중복(대소문자 무시)이면 거부.
    /// 저장소(Biblefolder.NAME UPDATE) 성공 시 목록을 다시 불러오고 같은 버전을 계속 선택한다.
    /// 반환값: 처리됐으면 true, 입력 오류·중복·저장소 실패면 false.
    /// </summary>
    public bool RenameVersion(BibleVersion version, string newName)
    {
        ArgumentNullException.ThrowIfNull(version);
        var to = (newName ?? "").Trim();
        if (to.Length == 0)
        {
            ValidationMessage = UiText.Get("BibleWindow", "EnterVersionName");
            return false;
        }

        // 이름이 같으면(대소문자 무시) 바꿀 게 없다 — 성공으로 처리.
        if (string.Equals(to, version.Name, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // 다른 버전과 이름이 겹치면 거부(자기 자신은 파일명으로 제외).
        if (Versions.Any(other =>
                !string.Equals(other.FileName, version.FileName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(other.Name, to, StringComparison.OrdinalIgnoreCase)))
        {
            ValidationMessage = UiText.Get("BibleWindow", "DuplicateVersionName");
            return false;
        }

        bool renamed;
        try
        {
            renamed = _repository.RenameVersion(WorkingFolder, version.FileName, to);
        }
        catch (Exception ex) when (ex is IOException or System.Data.SQLite.SQLiteException or UnauthorizedAccessException)
        {
            ValidationMessage = UiText.Format("BibleWindow", "RenameFailed", to);
            return false;
        }

        if (!renamed)
        {
            ValidationMessage = UiText.Format("BibleWindow", "VersionNotFound", version.Name);
            return false;
        }

        // NAME 만 바뀌었으므로 목록을 통째로 재로드하지 않고 해당 레코드만 제자리 교체한다.
        // (전체 재로드는 GetVersions DB 왕복 + 공유 ComboBox 의 선택 널 깜빡임 + 동일 버전 books 재조회를 유발.)
        var renamedVersion = version with { Name = to };
        var index = Versions.IndexOf(version);
        if (index >= 0)
        {
            var wasSelected = ReferenceEquals(SelectedVersion, version);
            Versions[index] = renamedVersion;
            if (wasSelected)
            {
                // 같은 파일(books/passage 불변)이지만 선택 레코드 참조를 새 이름 레코드로 맞춘다.
                SelectedVersion = renamedVersion;
            }

            // 이름이 바뀐 버전이 보조 후보(우클릭 서브메뉴)에 보이므로 갱신한다.
            // (선택 버전이 바뀐 경우는 OnSelectedVersionChanged 가 이미 알리지만, 선택이 아닌 버전 이름 변경도 반영해야 한다.)

        }

        ValidationMessage = "";
        StatusMessage = UiText.Format("BibleWindow", "Renamed", version.Name, to);
        return true;
    }

    public int SelectedFontPercent
    {
        get => SelectedVersion?.Size ?? 100;
        set
        {
            if (SelectedVersion is { } selected && value != selected.Size)
                SetVersionLayout(selected, selected.SongFolderNo, value);
        }
    }

    public int SelectedFolderNumber
    {
        get => SelectedVersion?.SongFolderNo ?? 0;
        set
        {
            if (SelectedVersion is { } selected && value > 0 && value != selected.SongFolderNo)
                SetVersionLayout(selected, value, selected.Size);
        }
    }

    public bool SetVersionLayout(BibleVersion version, int folder, int fontSize)
    {
        var index = Versions.IndexOf(version);
        if (index < 0) return false;
        try
        {
            if (!_repository.SetVersionLayout(WorkingFolder, version.FileName, folder, fontSize))
            {
                ValidationMessage = UiText.Get("BibleWindow", "CheckLayout");
                return false;
            }
            var updated = version with { SongFolderNo = folder, Size = fontSize };
            var region1 = PreviewRegion1Version == version;
            var region2 = PreviewRegion2Version == version;
            Versions[index] = updated;
            SelectedVersion = updated;
            if (region1) PreviewRegion1Version = updated;
            if (region2) PreviewRegion2Version = updated;
            ValidationMessage = "";
            StatusMessage = UiText.Get("BibleWindow", "LayoutSaved");
            return true;
        }
        catch (Exception ex) when (IsRecoverableBibleException(ex))
        {
            ValidationMessage = ex.Message;
            return false;
        }
    }

    /// <summary>선택 버전을 한 칸 위로 올린다(맨 위면 false). 레거시 성경 버전 순서 변경.</summary>
    public bool MoveVersionUp(BibleVersion version) => MoveVersion(version, -1);

    /// <summary>선택 버전을 한 칸 아래로 내린다(맨 아래면 false).</summary>
    public bool MoveVersionDown(BibleVersion version) => MoveVersion(version, +1);

    /// <summary>
    /// 보이는 버전의 표시 순서를 한 칸 옮긴다(delta=-1 위 / +1 아래). 경계를 벗어나면 변경 없이 false.
    /// 저장소가 DISPLAYORDER 를 재기록한 뒤 목록을 다시 불러오고 같은 버전을 계속 선택한다.
    /// </summary>
    private bool MoveVersion(BibleVersion version, int delta)
    {
        ArgumentNullException.ThrowIfNull(version);
        var index = Versions.IndexOf(version);
        if (index < 0)
        {
            // 참조가 달라졌을 수 있어 파일명으로 한 번 더 찾는다(재로드 후 인스턴스 교체 대비).
            index = IndexOfByFile(version.FileName);
        }

        var target = index + delta;
        if (index < 0 || target < 0 || target >= Versions.Count)
        {
            return false; // 목록에 없거나 경계 밖 — 변경 없음.
        }

        var ordered = Versions.Select(v => v.FileName).ToList();
        (ordered[index], ordered[target]) = (ordered[target], ordered[index]);

        bool reordered;
        try
        {
            reordered = _repository.ReorderVersions(WorkingFolder, ordered);
        }
        catch (Exception ex) when (ex is IOException or System.Data.SQLite.SQLiteException or UnauthorizedAccessException)
        {
            ValidationMessage = UiText.Get("BibleWindow", "ReorderFailed");
            return false;
        }

        if (!reordered)
        {
            ValidationMessage = UiText.Get("BibleWindow", "ReorderFailed");
            return false;
        }

        ReloadPreservingSelection(version.FileName);
        ValidationMessage = "";
        StatusMessage = UiText.Format("BibleWindow", "Reordered", version.Name);
        return true;
    }

    /// <summary>
    /// 성경 버전을 삭제한다(저장소는 숨김 처리 — 본문 보존, 되돌릴 수 있음). 삭제 후 인접 버전을 선택한다.
    /// 저장소 실패·없는 버전이면 false.
    /// </summary>
    public bool DeleteVersion(BibleVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);

        // 삭제 후 선택할 인접 버전 파일명을 미리 정한다(다음 것, 없으면 이전 것).
        var index = IndexOfByFile(version.FileName);
        string? nextSelection = null;
        if (index >= 0)
        {
            if (index + 1 < Versions.Count)
            {
                nextSelection = Versions[index + 1].FileName;
            }
            else if (index - 1 >= 0)
            {
                nextSelection = Versions[index - 1].FileName;
            }
        }

        bool deleted;
        try
        {
            deleted = _repository.DeleteVersion(WorkingFolder, version.FileName);
        }
        catch (Exception ex) when (ex is IOException or System.Data.SQLite.SQLiteException or UnauthorizedAccessException)
        {
            ValidationMessage = UiText.Format("BibleWindow", "DeleteFailed", version.Name);
            return false;
        }

        if (!deleted)
        {
            ValidationMessage = UiText.Format("BibleWindow", "DeleteFailed", version.Name);
            return false;
        }

        ReloadPreservingSelection(nextSelection);
        ValidationMessage = "";
        StatusMessage = UiText.Format("BibleWindow", "Deleted", version.Name);
        return true;
    }

    /// <summary>관리 UI 가 "추가" 후보(숨김 + HolyBibles 신규 파일)를 받는 통로.</summary>
    public IReadOnlyList<BibleAddableVersion> GetAddableVersions()
        => _repository.GetAddableVersions(WorkingFolder);

    /// <summary>
    /// 성경 버전을 추가한다(HolyBibles 의 파일을 보이는 버전으로 등록·숨김 복구). 이름이 비거나 보이는 버전과
    /// 겹치면(대소문자 무시) 거부. 성공 시 목록을 다시 불러오고 새 버전을 선택한다.
    /// </summary>
    public bool AddVersion(string fileName, string name)
    {
        var to = (name ?? "").Trim();
        if (string.IsNullOrWhiteSpace(fileName))
        {
            ValidationMessage = UiText.Get("BibleWindow", "SelectFileToAdd");
            return false;
        }

        if (to.Length == 0)
        {
            ValidationMessage = UiText.Get("BibleWindow", "EnterVersionName");
            return false;
        }

        // 보이는 버전과 이름이 겹치면 거부(이름 변경과 동일 규칙).
        if (Versions.Any(other => string.Equals(other.Name, to, StringComparison.OrdinalIgnoreCase)))
        {
            ValidationMessage = UiText.Get("BibleWindow", "DuplicateVersionName");
            return false;
        }

        bool added;
        try
        {
            added = _repository.AddVersion(WorkingFolder, fileName, to);
        }
        catch (Exception ex) when (ex is IOException or System.Data.SQLite.SQLiteException or UnauthorizedAccessException)
        {
            ValidationMessage = UiText.Format("BibleWindow", "AddFailed", to);
            return false;
        }

        if (!added)
        {
            ValidationMessage = UiText.Format("BibleWindow", "AddFailed", to);
            return false;
        }

        ReloadPreservingSelection(fileName);
        ValidationMessage = "";
        StatusMessage = UiText.Format("BibleWindow", "Added", to);
        return true;
    }

    private int IndexOfByFile(string fileName)
    {
        for (var i = 0; i < Versions.Count; i++)
        {
            if (string.Equals(Versions[i].FileName, fileName, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    // 저장소가 진실의 원천이므로 추가·삭제·순서 변경 후엔 목록을 통째로 다시 불러온다(인덱스·순서 정합).
    // 그런 다음 주어진 파일명의 버전을 다시 선택해 운영자의 맥락을 보존한다(없으면 첫 버전).
    private void ReloadPreservingSelection(string? selectFileName)
    {
        Versions.ReplaceWith(_repository.GetVersions(WorkingFolder));
        var match = selectFileName is null
            ? null
            : Versions.FirstOrDefault(v => string.Equals(v.FileName, selectFileName, StringComparison.OrdinalIgnoreCase));
        SelectedVersion = match ?? (Versions.Count > 0 ? Versions[0] : null);
        // 목록 내용이 바뀌었으므로 보조 버전 후보도 갱신(SelectedVersion 이 값-동일이라 변경 이벤트가 안 날 수 있어 명시적으로).

    }

    public Task LoadSelectedBookAsync()
    {
        if (SelectedVersion is null || SelectedBook is null)
        {
            ValidationMessage = UiText.Get("BibleWindow", "SelectVersionAndBook");
            NotifyCommands();
            return Task.CompletedTask;
        }

        return ExecuteOperationAsync(() =>
        {
            LoadSelectedBookCore();
            StatusMessage = UiText.Format("BibleWindow", "VersesLoaded", _currentResult.Locations.Count);
        });
    }

    internal IReadOnlyList<BibleBook> SearchBooksFor(BibleVersion version)
    {
        try { return _repository.GetBooks(version); }
        catch (Exception ex) when (IsRecoverableBibleException(ex))
        {
            ValidationMessage = ex.Message;
            return [];
        }
    }

    public Task SearchAsync() => SearchAsync(SearchText, MatchMode, SearchSelectedBookOnly);

    internal Task QuickFindAsync(string phrase)
        => SearchAsync(phrase, BibleSearchMatchMode.ExactPhrase, selectedBookOnly: false);

    private async Task SearchAsync(string query, BibleSearchMatchMode mode, bool selectedBookOnly)
    {
        CancelSearch();
        if (IsBusy) return;
        var version = SelectedVersion;
        var book = selectedBookOnly ? SelectedBook?.Number : null;
        if (version is null || string.IsNullOrWhiteSpace(query) || (selectedBookOnly && book is null))
        {
            ValidationMessage = version is null ? UiText.Get("BibleWindow", "SelectVersion") :
                string.IsNullOrWhiteSpace(query) ? UiText.Get("BibleWindow", "EnterSearchText") : UiText.Get("BibleWindow", "SelectBookToSearch");
            NotifyCommands();
            return;
        }
        var books = Books.ToArray();
        bool showVerses = ShowVerses;
        await RunVerseSearchAsync(token => _repository.Search(version, books, query, mode, showVerses,
            bookNumber: book, cancellationToken: token), rememberReferences: true);
    }

    private Task RefreshSearchVersesAsync(BibleVersion version, BiblePassageResult original)
    {
        var books = Books.ToArray();
        bool showVerses = ShowVerses;
        return RunVerseSearchAsync(token => _repository.RefreshSearchVerses(version, books, original, showVerses, token),
            rememberReferences: false);
    }

    private async Task RunVerseSearchAsync(Func<System.Threading.CancellationToken, BiblePassageResult> load, bool rememberReferences)
    {
        using var search = new System.Threading.CancellationTokenSource();
        _search = search;
        IsBusy = true;
        ValidationMessage = "";
        try
        {
            var result = await Task.Run(() => load(search.Token), search.Token);
            if (search.IsCancellationRequested) return;
            if (rememberReferences) _searchReferences = result;
            SetPassageResult(result);
            ClearSelection();
            var suffix = result.WasLimited ? UiText.Get("BibleWindow", "ResultsLimited") : "";
            StatusMessage = UiText.Format("BibleWindow", "VersesFound", result.Locations.Count, suffix);
        }
        catch (OperationCanceledException) when (search.IsCancellationRequested) { }
        catch (Exception ex) when (IsRecoverableBibleException(ex))
        {
            if (!search.IsCancellationRequested) StatusMessage = UiText.Format("BibleWindow", "LoadFailed", ex.Message);
        }
        finally
        {
            if (ReferenceEquals(_search, search)) { _search = null; IsBusy = false; }
        }
    }

    private void CancelSearch()
    {
        if (_search is null) return;
        _search.Cancel();
        _search = null;
        IsBusy = false;
    }

    partial void OnSearchTextChanged(string value) => CancelSearch();
    partial void OnMatchModeChanged(BibleSearchMatchMode value) => CancelSearch();
    partial void OnSearchSelectedBookOnlyChanged(bool value) => CancelSearch();

    /// <summary>
    /// 타이핑한 구절(<see cref="TypedReference"/>)을 파싱·해석해 그 범위를 본문에서 선택한다
    /// (레거시 인라인 성경의 typed-reference "Go" 대응 — "창 1:1-2:3" 같은 입력으로 즉시 점프).
    /// 성공하면 추가용 <see cref="BibleSelection"/> 을 돌려주고 SelectionChanged 를 알린다(드래그 선택과 동일 경로).
    /// 실패하면 ValidationMessage 를 채우고 빈 선택을 반환한다.
    /// </summary>
    public BibleSelection JumpToReference()
    {
        CancelSearch();
        if (SelectedVersion is null)
        {
            ValidationMessage = UiText.Get("BibleWindow", "SelectVersion");
            NotifyCommands();
            return new BibleSelection("", "");
        }

        // 이전 오류 메시지를 먼저 비운다 — 성공 경로가 BuildSelection 의 내부 동작에 기대지 않고 스스로 깨끗한 상태를 만든다
        // (다른 VM 작업 ExecuteOperationAsync 와 동일 규칙, 메서드 간 암묵 결합 제거).
        ValidationMessage = "";

        if (!BibleReferenceParser.TryParse(TypedReference, out var reference))
        {
            ValidationMessage = UiText.Get("BibleWindow", "BadReference");
            return new BibleSelection("", "");
        }

        var book = BibleReferenceParser.ResolveBook(Books, reference.BookToken);
        if (book is null)
        {
            ValidationMessage = UiText.Format("BibleWindow", "BookNotFound", reference.BookToken);
            return new BibleSelection("", "");
        }

        // 해당 책 본문을 불러온다(구절별 위치 정보 포함). DB/IO 실패는 복구 가능한 예외로 안내만 한다.
        try
        {
            SelectedBook = book;
            SetPassageResult(_repository.LoadBook(SelectedVersion, book.Number, ShowVerses));
        }
        catch (Exception ex) when (IsRecoverableBibleException(ex))
        {
            StatusMessage = UiText.Format("BibleWindow", "LoadFailed", ex.Message);
            return new BibleSelection("", "");
        }

        // 시작·끝 절의 본문 위치를 찾아 그 사이 전체를 선택 범위로 만든다.
        var start = FindLocation(reference.StartChapter, reference.StartVerse);
        var end = reference.EndVerse == BibleReference.ChapterEnd
            ? _currentResult.Locations.LastOrDefault(location => location.Chapter == reference.EndChapter)
            : FindLocation(reference.EndChapter, reference.EndVerse);
        if (start is null || end is null)
        {
            ValidationMessage = UiText.Format("BibleWindow", "VerseNotFound", reference.BookToken, reference.StartChapter, reference.StartVerse);
            ClearSelection();
            return new BibleSelection("", "");
        }

        var selectionStart = start.Start;
        // Without the blank line that closes the last verse: a range reaching the next verse's start selects that verse too.
        var selectionLength = (end.Start + end.Length) - selectionStart - 2;
        if (selectionLength <= 0)
        {
            ValidationMessage = UiText.Get("BibleWindow", "BadRange");
            ClearSelection();
            return new BibleSelection("", "");
        }

        // 호스트가 본문 박스에서 이 범위를 하이라이트하도록 기록한다.
        LastReferenceStart = selectionStart;
        LastReferenceLength = selectionLength;
        return BuildSelection(selectionStart, selectionLength);
    }

    /// <summary>The same passage in other versions, with their names in the title (FrmEditBibleItem).</summary>
    internal BibleSelection ChangeVersions(string title, string idString, BibleVersion region1, BibleVersion? region2)
        => _repository.ChangeSelectionVersions(title, idString, region1, region2);

    // 현재 불러온 본문(_currentResult)에서 (장,절)에 해당하는 구절 위치를 찾는다. 없으면 null.
    private BibleVerseLocation? FindLocation(int chapter, int verse)
    {
        foreach (var location in _currentResult.Locations)
        {
            if (location.Chapter == chapter && location.Verse == verse)
            {
                return location;
            }
        }

        return null;
    }

    /// <summary>
    /// 성경 선택(IdString)을 회중 화면 출력 본문(절 단위 페이지·이중 언어면 보조 언어까지) 가사로 확장한다.
    /// 예전엔 성경 항목이 제목만 송출하고 실제 구절 본문이 화면에 안 나왔다 — 이 메서드가 그 본문을 만들어 준다.
    /// IdString 은 자기완결적이라 드래그·typed-reference·모달 어느 경로로 만든 선택이든 같은 통로로 확장된다.
    /// DB/IO 실패는 복구 가능한 예외로 삼켜 빈 본문(제목만)으로 폴백한다.
    /// </summary>
    public string ExpandSelectionBody(string idString)
    {
        if (string.IsNullOrWhiteSpace(idString))
        {
            return "";
        }

        try
        {
            return _repository.ExpandSelection(WorkingFolder, idString);
        }
        // 복구 가능한 DB/IO 예외에 더해, 잘못된 작업 폴더 경로(Path.GetFullPath 의 ArgumentException)도
        // 빈 본문(제목만)으로 우아하게 폴백한다 — 본문 확장 실패가 예배 순서 추가를 막아선 안 된다.
        catch (Exception ex) when (IsRecoverableBibleException(ex) || ex is ArgumentException)
        {
            return "";
        }
    }

    /// <summary>
    /// 드래그 선택한 구절을 주 버전(SelectedVersion)으로 만든 뒤, 고른 보조 버전(region2)을 합쳐
    /// 이중 언어 선택을 돌려준다(레거시 인라인 성경 우클릭 "Add Region 2" 대응 — 회중 화면에 한/영 동시 송출).
    /// </summary>
    public BibleSelection BuildSelectionWithRegion2(int selectionStart, int selectionLength, BibleVersion? region2)
    {
        if (SelectedVersion is null)
        {
            ValidationMessage = UiText.Get("BibleWindow", "SelectVersion");
            return new BibleSelection("", "");
        }

        // 주 버전 기준 단일 선택을 먼저 만든다(드래그 범위 → 구절 IdString).
        var baseSelection = _repository.BuildSelection(
            SelectedVersion,
            Books,
            _currentResult,
            selectionStart,
            selectionLength,
            _settings.Get(AxicultusSettingKeys.BibleSequentialLimit),
            _settings.Get(AxicultusSettingKeys.BibleAdHocLimit));
        if (string.IsNullOrWhiteSpace(baseSelection.IdString))
        {
            ValidationMessage = UiText.Get("BibleWindow", "NoVerseSelected");
            return new BibleSelection("", "");
        }

        _baseSelection = baseSelection;
        PreviewRegion1Version = SelectedVersion;
        PreviewRegion2Version = region2;
        UseRegion2Preview = region2 is not null;
        UpdatePreviewSelection();
        ValidationMessage = "";
        StatusMessage = region2 is null ? UiText.Get("BibleWindow", "PassageSelected") : UiText.Format("BibleWindow", "DualLanguage", PreviewRegionSummary);
        return SelectedSelection;
    }

    public BibleSelection BuildSelection(int selectionStart, int selectionLength)
    {
        if (SelectedVersion is null)
        {
            ValidationMessage = UiText.Get("BibleWindow", "SelectVersion");
            NotifyCommands();
            return new BibleSelection("", "");
        }

        var selection = _repository.BuildSelection(
            SelectedVersion,
            Books,
            _currentResult,
            selectionStart,
            selectionLength,
            _settings.Get(AxicultusSettingKeys.BibleSequentialLimit),
            _settings.Get(AxicultusSettingKeys.BibleAdHocLimit));

        _baseSelection = selection;
        UpdatePreviewSelection();

        var selected = SelectedSelection;
        ValidationMessage = string.IsNullOrWhiteSpace(selected.IdString)
            ? UiText.Get("BibleWindow", "NoVerseSelected")
            : "";
        if (!string.IsNullOrWhiteSpace(selected.IdString))
        {
            StatusMessage = UiText.Get("BibleWindow", "PassageSelected");
            SelectionChanged?.Invoke(this, new BibleSelectionChangedEventArgs(selected));
        }

        NotifyCommands();
        return selected;
    }

    public bool TrySelectVerseAtOffset(int charIndex, bool extendSelection, out int selectionStart, out int selectionLength)
    {
        selectionStart = 0;
        selectionLength = 0;

        if (string.IsNullOrEmpty(PassageText) || _currentResult.Locations.Count == 0)
        {
            ValidationMessage = UiText.Get("BibleWindow", "NoVerseSelected");
            NotifyCommands();
            return false;
        }

        var clickedIndex = FindVerseLocationIndexAtOffset(charIndex);
        if (clickedIndex < 0)
        {
            ValidationMessage = UiText.Get("BibleWindow", "NoVerseSelected");
            NotifyCommands();
            return false;
        }

        if (!extendSelection ||
            _verseSelectionAnchorIndex is not { } anchorIndex ||
            anchorIndex < 0 ||
            anchorIndex >= _currentResult.Locations.Count)
        {
            _verseSelectionAnchorIndex = clickedIndex;
        }

        var firstIndex = Math.Min(_verseSelectionAnchorIndex.Value, clickedIndex);
        var lastIndex = Math.Max(_verseSelectionAnchorIndex.Value, clickedIndex);
        var first = _currentResult.Locations[firstIndex];
        var last = _currentResult.Locations[lastIndex];

        selectionStart = Math.Max(0, Math.Min(first.Start, PassageText.Length));
        var selectionEnd = Math.Max(selectionStart, Math.Min(last.Start + last.Length, PassageText.Length));
        selectionLength = selectionEnd - selectionStart;
        while (selectionLength > 0 && IsLineBreak(PassageText[selectionStart + selectionLength - 1]))
        {
            selectionLength--;
        }

        if (selectionLength <= 0)
        {
            ValidationMessage = UiText.Get("BibleWindow", "NoVerseSelected");
            NotifyCommands();
            return false;
        }

        var selection = BuildSelection(selectionStart, selectionLength);
        return !string.IsNullOrWhiteSpace(selection.IdString);
    }

    private int FindVerseLocationIndexAtOffset(int charIndex)
    {
        if (_currentResult.Locations.Count == 0 || string.IsNullOrEmpty(PassageText))
        {
            return -1;
        }

        var maxIndex = Math.Max(PassageText.Length - 1, 0);
        var boundedIndex = Math.Max(0, Math.Min(charIndex, maxIndex));
        for (var i = 0; i < _currentResult.Locations.Count; i++)
        {
            var location = _currentResult.Locations[i];
            var start = Math.Max(0, Math.Min(location.Start, PassageText.Length));
            var end = Math.Max(start + 1, Math.Min(location.Start + location.Length, PassageText.Length));
            if (boundedIndex >= start && boundedIndex < end)
            {
                return i;
            }
        }

        for (var i = _currentResult.Locations.Count - 1; i >= 0; i--)
        {
            if (_currentResult.Locations[i].Start <= boundedIndex)
            {
                return i;
            }
        }

        return 0;
    }

    private static bool IsLineBreak(char value)
        => value is '\r' or '\n';

    partial void OnSelectedVersionChanged(BibleVersion? value)
    {
        OnPropertyChanged(nameof(SelectedFontPercent));
        OnPropertyChanged(nameof(SelectedFolderNumber));
        if (_changingVersion || _catalogLoad is { IsCompleted: false }) return;
        CancelSearch();
        var original = _searchReferences;
        _changingVersion = true;
        try { LoadBooksForSelectedVersion(); }
        finally { _changingVersion = false; }
        if (original is not null && value is not null && !IsBusy) _ = RefreshSearchVersesAsync(value, original);
        else _ = ReloadSelectedBookAfterSelectionChangeAsync();
        PreviewRegion1Version = value;
        if (PreviewRegion2Version is null || Equals(PreviewRegion2Version, value))
        {
            PreviewRegion2Version = Versions.FirstOrDefault(version => !Equals(version, value));
        }

        UpdatePreviewSelection();

        NotifyCommands();
    }

    partial void OnSelectedBookChanged(BibleBook? value)
    {
        OnPropertyChanged(nameof(SelectedBrowserBook));
        if (_changingVersion) return;
        CancelSearch();
        NotifyCommands();
        _ = ReloadSelectedBookAfterSelectionChangeAsync();
    }

    partial void OnShowVersesChanged(bool value)
    {
        if (_catalogLoad is { IsCompleted: false }) return;
        CancelSearch();
        if (_searchReferences is { } original && SelectedVersion is { } version) _ = RefreshSearchVersesAsync(version, original);
        else _ = ReloadSelectedBookAfterSelectionChangeAsync();
    }

    partial void OnPreviewRegion1VersionChanged(BibleVersion? value)
        => UpdatePreviewSelection();

    partial void OnPreviewRegion2VersionChanged(BibleVersion? value)
        => UpdatePreviewSelection();

    partial void OnUseRegion2PreviewChanged(bool value)
        => UpdatePreviewSelection();

    partial void OnIsBusyChanged(bool value)
        => NotifyCommands();

    private Task ExecuteOperationAsync(Action operation)
    {
        if (IsBusy)
        {
            return Task.CompletedTask;
        }

        IsBusy = true;
        try
        {
            ValidationMessage = "";
            operation();
        }
        catch (Exception ex) when (IsRecoverableBibleException(ex))
        {
            StatusMessage = UiText.Format("BibleWindow", "LoadFailed", ex.Message);
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }

        return Task.CompletedTask;
    }

    private Task ReloadSelectedBookAfterSelectionChangeAsync()
    {
        if (IsBusy || SelectedVersion is null || SelectedBook is null)
        {
            return Task.CompletedTask;
        }

        return LoadSelectedBookAsync();
    }

    private void LoadSelectedBookCore()
    {
        if (SelectedVersion is null || SelectedBook is null)
        {
            return;
        }

        SetPassageResult(_repository.LoadBook(SelectedVersion, SelectedBook.Number, ShowVerses));
        ClearSelection();
    }

    private void LoadBooksForSelectedVersion()
    {
        var previousBookNumber = SelectedBook?.Number;
        if (SelectedVersion is null)
        {
            Books.Clear();
            SelectedBook = null;
            SetPassageResult(new("", [], IsSequential: true, WasLimited: false));
            ClearSelection();
            return;
        }

        Books.ReplaceWith(_repository.GetBooks(SelectedVersion));
        SelectedBook = Books.FirstOrDefault(book => book.Number == previousBookNumber) ?? Books.FirstOrDefault();
        if (SelectedBook is null)
        {
            SetPassageResult(new("", [], IsSequential: true, WasLimited: false));
            ClearSelection();
        }
    }

    internal void ClearSelection()
    {
        _baseSelection = new BibleSelection("", "");
        _verseSelectionAnchorIndex = null;
        SelectedSelection = new BibleSelection("", "");
        SelectedPassageId = "";
        SelectedPassageTitle = "";
        PreviewPassageId = "";
        PreviewPassageTitle = "";
        PreviewRegionSummary = BuildPreviewRegionSummary();
    }

    private void UpdatePreviewSelection()
    {
        PreviewRegionSummary = BuildPreviewRegionSummary();
        if (string.IsNullOrWhiteSpace(_baseSelection.IdString))
        {
            SelectedSelection = new BibleSelection("", "");
            SelectedPassageId = "";
            SelectedPassageTitle = "";
            PreviewPassageId = "";
            PreviewPassageTitle = "";
            return;
        }

        var region1 = PreviewRegion1Version ?? SelectedVersion;
        if (region1 is null)
        {
            SelectedSelection = new BibleSelection("", "");
            SelectedPassageId = "";
            SelectedPassageTitle = "";
            PreviewPassageId = "";
            PreviewPassageTitle = "";
            return;
        }

        var region2 = UseRegion2Preview ? PreviewRegion2Version : null;

        var preview = _repository.ChangeSelectionVersions(_baseSelection.Title, _baseSelection.IdString, region1, region2);
        SelectedSelection = preview;
        SelectedPassageId = preview.IdString;
        SelectedPassageTitle = preview.Title;
        PreviewPassageId = preview.IdString;
        PreviewPassageTitle = preview.Title;
        PreviewRegionSummary = BuildPreviewRegionSummary(region1, region2);
    }

    private string BuildPreviewRegionSummary()
        => BuildPreviewRegionSummary(PreviewRegion1Version ?? SelectedVersion, UseRegion2Preview ? PreviewRegion2Version : null);

    private static string BuildPreviewRegionSummary(BibleVersion? region1, BibleVersion? region2)
    {
        if (region1 is null)
        {
            return "";
        }


        return region2 is null ? region1.Name : $"{region1.Name} / {region2.Name}";
    }

    private void NotifyCommands()
    {
        LoadSelectedBookCommand.NotifyCanExecuteChanged();
        SearchCommand.NotifyCanExecuteChanged();
    }

    private static string NormalizePath(string? path)
        => string.IsNullOrWhiteSpace(path) ? "" : Path.GetFullPath(path);

    private static bool IsRecoverableBibleException(Exception ex)
        => ex is IOException
            or UnauthorizedAccessException
            or InvalidOperationException
            or NotSupportedException
            or System.Data.SQLite.SQLiteException;
}
