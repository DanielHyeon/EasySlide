using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Library;

/// <summary>
/// 찬양집 색인 + 명명 저장/관리 뷰모델(FrmMain PraiseBook 포팅).
/// 현재 곡 목록을 머리글자별 색인으로 보여 주고(IPraiseBookIndexService),
/// 그 목록을 이름 붙여 저장하거나 저장된 찬양집을 다시 불러온다(IPraiseBookStore).
/// </summary>
public sealed partial class PraiseBookIndexViewModel : ObservableObject
{
    private readonly IPraiseBookIndexService _indexService;
    private readonly IPraiseBookStore _store;
    private readonly PraiseBookIndexExporter _exporter = new();
    private readonly Action<bool>? _wordCountSortChanged;

    // 현재 색인 대상 곡 목록(라이브러리에서 받았거나, 저장된 찬양집을 연 결과). 저장 시 이 목록을 쓴다.
    private List<PraiseBookIndexEntry> _currentEntries;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _currentBookName = string.Empty;

    [ObservableProperty]
    private bool _isWordCountSortEnabled;

    public PraiseBookIndexViewModel(
        IPraiseBookIndexService indexService,
        IPraiseBookStore store,
        IEnumerable<PraiseBookIndexEntry> songs,
        bool initialWordCountSort = false,
        Action<bool>? wordCountSortChanged = null)
    {
        _indexService = indexService ?? throw new ArgumentNullException(nameof(indexService));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        ArgumentNullException.ThrowIfNull(songs);

        _currentEntries = [.. songs];
        _wordCountSortChanged = wordCountSortChanged;
        _isWordCountSortEnabled = initialWordCountSort;

        SaveAsCommand = new AsyncRelayCommand<string>(SaveAsAsync);
        OpenBookCommand = new AsyncRelayCommand<string>(OpenBookAsync);
        DeleteBookCommand = new RelayCommand<string>(DeleteBook);

        RebuildIndex();
        RefreshSavedBooks();
    }

    public ObservableCollection<PraiseBookIndexGroup> Groups { get; } = [];

    public ObservableCollection<PraiseBookIndexEntry> Entries { get; } = [];

    public ObservableCollection<string> SavedBooks { get; } = [];

    public IAsyncRelayCommand<string> SaveAsCommand { get; }

    public IAsyncRelayCommand<string> OpenBookCommand { get; }

    public IRelayCommand<string> DeleteBookCommand { get; }

    /// <summary>현재 색인을 인쇄용 HTML 문서 문자열로 만든다(호출부가 파일로 저장). 파일 I/O 없음 → 테스트 가능.</summary>
    public string BuildIndexHtml()
    {
        var title = string.IsNullOrWhiteSpace(CurrentBookName) ? "찬양집 색인" : $"찬양집 — {CurrentBookName}"; // not UI text
        return _exporter.BuildHtml(title, Groups);
    }

    /// <summary>현재 색인을 RTF(Word 편집·인쇄용) 문서 문자열로 만든다(레거시 "Listing of Selected Folder" 형식). 파일 I/O 없음 → 테스트 가능.</summary>
    public string BuildIndexRtf()
    {
        var title = string.IsNullOrWhiteSpace(CurrentBookName) ? "찬양집 색인" : $"찬양집 — {CurrentBookName}"; // not UI text
        return _exporter.BuildRtf(title, Groups);
    }

    // 현재 목록을 머리글자 그룹 색인으로 다시 만든다.
    private void RebuildIndex()
    {
        Groups.Clear();
        var groups = _indexService.BuildIndex(
            _currentEntries,
            IsWordCountSortEnabled ? PraiseBookSortMode.WordCount : PraiseBookSortMode.Alpha);
        foreach (var group in groups)
        {
                Groups.Add(group);
        }

        Entries.Clear();
        foreach (var entry in groups.SelectMany(group => group.Entries))
        {
            Entries.Add(entry);
        }

        _currentEntries = [.. Entries];

        var total = groups.Sum(group => group.Entries.Count);
        StatusText = total == 0
            ? UiText.Get("PraiseBookIndexWindow", "NoSongs")
            : UiText.Format("PraiseBookIndexWindow", "IndexSummary", total, groups.Count);
    }

    public void ToggleWordCountSort()
    {
        IsWordCountSortEnabled = !IsWordCountSortEnabled;
        RebuildIndex();
        _wordCountSortChanged?.Invoke(IsWordCountSortEnabled);
        StatusText = IsWordCountSortEnabled
            ? UiText.Get("PraiseBookIndexWindow", "SortWordCount")
            : UiText.Get("PraiseBookIndexWindow", "SortAlpha");
    }

    // 저장된 찬양집 이름 목록을 새로고침(저장/삭제/이름변경 후 호출).
    private void RefreshSavedBooks()
    {
        var names = _store.ListNames();
        for (int i = SavedBooks.Count - 1; i >= 0; i--)
        {
            if (!names.Contains(SavedBooks[i])) SavedBooks.RemoveAt(i);
        }
        for (int i = 0; i < names.Count; i++)
        {
            if (i < SavedBooks.Count && SavedBooks[i] == names[i]) continue;
            var previous = SavedBooks.IndexOf(names[i]);
            if (previous < 0) SavedBooks.Insert(i, names[i]);
            else SavedBooks.Move(previous, i);
        }
    }

    /// <summary>Books another window saved through the same store (FrmManageItemLists sets PraiseBooksListChanged):
    /// the names are listed again, and the open book is read again when it is one of them.</summary>
    public async Task ShowBooksSavedElsewhereAsync(IReadOnlyCollection<string> books)
    {
        ArgumentNullException.ThrowIfNull(books);
        if (books.Count == 0) return;
        RefreshSavedBooks();
        if (books.Contains(CurrentBookName, StringComparer.OrdinalIgnoreCase)) await OpenBookAsync(CurrentBookName).ConfigureAwait(true);
    }

    // 현재 목록을 이름 붙여 저장. 이름이 비면 아무것도 안 한다(호출부가 취소).
    private async Task SaveAsAsync(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var entries = _currentEntries.ToArray();
        try
        {
            try
            {
                await _store.SaveAsync(name, entries).ConfigureAwait(true);
                StatusText = UiText.Format("PraiseBookIndexWindow", "Saved", name, entries.Length);
            }
            catch (Axicultus.Module.ServiceListChangedException)
            {
                // Axicultuss changed the book after it was opened here: this one goes beside it, neither is lost.
                var names = _store.ListNames().ToHashSet(StringComparer.OrdinalIgnoreCase);
                var copy = Axicultus.Wpf.Shell.WorshipListStore.FreeCopyName(name.Trim(), names.Contains);
                await _store.SaveAsync(copy, entries).ConfigureAwait(true);
                StatusText = UiText.Format("PraiseBookIndexWindow", "SavedAsCopy", name, copy);
                name = copy;
            }
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText = UiText.Format("PraiseBookIndexWindow", "Failed", name, ex.Message);
            return;
        }

        RefreshSavedBooks();
        CurrentBookName = name;
    }

    // 저장된 찬양집을 불러와 현재 목록·색인을 교체.
    private async Task OpenBookAsync(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        IReadOnlyList<PraiseBookIndexEntry> entries;
        try { entries = await _store.LoadAsync(name).ConfigureAwait(true); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText = UiText.Format("PraiseBookIndexWindow", "Failed", name, ex.Message);
            return;
        }

        _currentEntries = [.. entries];
        CurrentBookName = name;
        RebuildIndex();
        StatusText = UiText.Format("PraiseBookIndexWindow", "Opened", name, entries.Count);
    }

    // 저장된 찬양집을 삭제.
    private void DeleteBook(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        try { _store.Delete(name); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            StatusText = UiText.Format("PraiseBookIndexWindow", "Failed", name, ex.Message);
            return;
        }

        if (string.Equals(CurrentBookName, name, StringComparison.OrdinalIgnoreCase))
        {
            CurrentBookName = string.Empty;
        }

        RefreshSavedBooks();
        StatusText = UiText.Format("PraiseBookIndexWindow", "Deleted", name);
    }

    public bool AddEntry(PraiseBookIndexEntry? entry)
    {
        if (entry is null || string.IsNullOrWhiteSpace(entry.Title))
        {
            return false;
        }

        _currentEntries.Add(entry);
        RebuildIndex();
        StatusText = UiText.Format("PraiseBookIndexWindow", "EntryAdded", entry.Title);
        return true;
    }

    public int RemoveEntries(IEnumerable<PraiseBookIndexEntry>? entries)
    {
        if (entries is null)
        {
            return 0;
        }

        var counts = entries.Where(entry => entry is not null).CountBy(entry => entry).ToDictionary();
        int removed = _currentEntries.RemoveAll(entry =>
        {
            if (!counts.TryGetValue(entry, out int left) || left == 0) return false;
            counts[entry] = left - 1;
            return true;
        });
        if (removed == 0) return 0;
        RebuildIndex();
        StatusText = UiText.Format("PraiseBookIndexWindow", "EntriesRemoved", removed);
        return removed;
    }

    public int ClearEntries()
    {
        var removed = _currentEntries.Count;
        if (removed == 0)
        {
            return 0;
        }

        _currentEntries = [];
        RebuildIndex();
        StatusText = UiText.Get("PraiseBookIndexWindow", "Cleared");
        return removed;
    }
}
