using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Axicultus.Core;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Settings;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Axicultus.Wpf.Shell;

public enum UnifiedSearchHitKind
{
    WorshipRow,
    Song,
    Bible,
}

/// <summary>A unified search result: a worship-order row, a song of a folder in use, or Bible verses.</summary>
/// <remarks>Reference: the verses for a Bible hit, the song's title for a song hit. Item: a worship-order hit's row.</remarks>
public sealed record UnifiedSearchHit(UnifiedSearchHitKind Kind, string Text, int Row = -1, int SongId = 0, string Reference = "", LiveQueueItem? Item = null)
{
    public override string ToString() => Text;
}

/// <summary>
/// The live view of the main window (a065; a062 in the WinForms app): the item settings panel and the preview column
/// (collapsible, the state saved), the panel's live badge, the next-item strip and the unified search (Ctrl+K).
/// </summary>
public sealed partial class MainViewModel
{
    [ObservableProperty] private bool _isItemSettingsPanelShown = true;
    [ObservableProperty] private bool _isPreviewPaneShown = true;
    // The worship-order memo over the preview picture (the button in the worship-order header).
    [ObservableProperty] private bool _isSessionNotesShown;

    private Task<IReadOnlyList<Data.SongSummary>>? _unifiedSearchSongs; // read once per opening of the box, off the UI thread

    partial void OnIsItemSettingsPanelShownChanged(bool value)
    {
        if (!_isApplyingOperationalSettings) _settings.Set(AxicultusSettingKeys.MainItemSettingsPanelShown, value);
    }

    partial void OnIsPreviewPaneShownChanged(bool value)
    {
        if (!_isApplyingOperationalSettings) _settings.Set(AxicultusSettingKeys.MainPreviewPaneShown, value);
    }

    // The notes are shown over the preview picture: the column opens with them.
    partial void OnIsSessionNotesShownChanged(bool value)
    {
        if (value) IsPreviewPaneShown = true;
    }

    private void ApplyLiveViewSettings()
    {
        IsItemSettingsPanelShown = _settings.Get(AxicultusSettingKeys.MainItemSettingsPanelShown);
        IsPreviewPaneShown = _settings.Get(AxicultusSettingKeys.MainPreviewPaneShown);
    }

    /// <summary>
    /// Whether the preview item is the output's own row (or source item): its format changes then reach the output at once
    /// (ReplacePreviewFormatting). The same song on another row is not.
    /// </summary>
    public bool IsPreviewItemInOutput => PreviewItem is { } item && OutputItem is { } output
        && (ReferenceEquals(item, _outputFormatSource) || ReferenceEquals(item, output));

    public string LiveBadgeText => UiText.Get("MainWindow", IsPreviewItemInOutput ? "LiveBadgeOn" : "LiveBadgeOff");

    /// <summary>The next-item strip's heading: "Next", and the preview row's place in the worship order.</summary>
    public string NextStripHeading
    {
        get
        {
            int row = IndexOfReference(PreviewItem);
            return UiText.Get("MainWindow", "NextLabel") + (row >= 0 ? $" · {row + 1}/{Queue.Count}" : "");
        }
    }

    private void NotifyLiveViewProperties()
    {
        OnPropertyChanged(nameof(IsPreviewItemInOutput));
        OnPropertyChanged(nameof(LiveBadgeText));
        OnPropertyChanged(nameof(NextStripHeading));
    }

    /// <summary>The songs are read again at the next search (the search box opened anew).</summary>
    internal void ForgetUnifiedSearchSongs() => _unifiedSearchSongs = null;

    /// <summary>
    /// The unified search's results, grouped: worship-order rows, songs of the folders in use (best first, at most 15),
    /// then Bible verses. An empty query has none.
    /// </summary>
    public async Task<IReadOnlyList<UnifiedSearchHit>> FindUnifiedSearchHitsAsync(string query)
    {
        var hits = new List<UnifiedSearchHit>();
        if (UnifiedSearch.Key(query).Length == 0) return hits;

        string order = UiText.Get("MainWindow", "SearchGroupOrder");
        for (int i = 0; i < Queue.Count; i++)
            if (UnifiedSearch.RowMatches(query, Queue[i].Title))
                hits.Add(new(UnifiedSearchHitKind.WorshipRow, $"{order} · {i + 1}. {Queue[i].Title}", Row: i, Item: Queue[i]));

        hits.AddRange(await FindSongHitsAsync(query).ConfigureAwait(true));
        if (FindBibleHit(query) is { } verses) hits.Add(verses);
        return hits;
    }

    private async Task<IEnumerable<UnifiedSearchHit>> FindSongHitsAsync(string query)
    {
        string database = SongDatabasePath;
        if (database.Length == 0) return [];
        IReadOnlyList<Data.SongSummary> songs;
        try
        {
            songs = await (_unifiedSearchSongs ??= Task.Run(() => Library.ReadSongsAsync(database))).ConfigureAwait(true);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Data.Common.DbException or InvalidOperationException)
        {
            _unifiedSearchSongs = null; // the next keystroke reads again
            StatusText = ex.Message;
            return [];
        }

        var inUse = Library.Folders.Where(folder => folder.IsEnabled).Select(folder => folder.FolderNo).ToHashSet();
        string group = UiText.Get("MainWindow", "SearchGroupSong");
        return songs
            .Where(song => song.FolderNo > 0 && (inUse.Count == 0 || inUse.Contains(song.FolderNo)))
            .Select(song => (Song: song, Rank: UnifiedSearch.SongRank(query, song.Title, song.Lyrics, song.SongNumber)))
            .Where(hit => hit.Rank >= 0)
            .OrderBy(hit => hit.Rank).ThenBy(hit => hit.Song.Title, StringComparer.CurrentCulture)
            .Take(15)
            .Select(hit => new UnifiedSearchHit(UnifiedSearchHitKind.Song,
                $"{group} · {hit.Song.Title}{(hit.Song.SongNumber > 0 ? $" ({hit.Song.SongNumber})" : "")}", SongId: hit.Song.SongId, Reference: hit.Song.Title))
            .ToList();
    }

    // A reference with verses ("Ps 23:1-6") or whole chapters ("Ps 23", "Ps 23-24"), as FrmMain takes it.
    private UnifiedSearchHit? FindBibleHit(string query)
    {
        if (Bible.Books.Count == 0) return null;
        var names = Enumerable.Range(1, 66).Select(number => Bible.Books.FirstOrDefault(book => book.Number == number)?.Name ?? "").ToList();
        if (UnifiedSearch.ParseBibleReference(query, names) is not var (book, reference) || names[book - 1].Length == 0)
            return null;
        return new UnifiedSearchHit(UnifiedSearchHitKind.Bible, $"{UiText.Get("MainWindow", "SearchGroupBible")} · {names[book - 1]} {reference}",
            Row: book, Reference: reference);
    }

    /// <summary>
    /// Enter: the row picked, or the song or verses added to the worship order after the selected row and picked.
    /// Ctrl+Enter (<paramref name="send"/>): the same, then sent live as the preview's → button sends. A whole-chapter
    /// Bible hit is only shown in the preview, with either key. False when nothing was picked, added or shown.
    /// </summary>
    public async Task<bool> OpenUnifiedSearchHitAsync(UnifiedSearchHit hit, bool send)
    {
        ArgumentNullException.ThrowIfNull(hit);
        bool opened;
        switch (hit.Kind)
        {
            case UnifiedSearchHitKind.WorshipRow:
                // the row itself, wherever it is now (rows can move between the search and Enter)
                var row = Queue.FirstOrDefault(item => ReferenceEquals(item, hit.Item));
                opened = row is not null;
                if (row is null) break;
                SelectedItem = row;
                await ShowWorshipSelectionPreviewAsync().ConfigureAwait(true); // a source preview on the screen gives way to the row
                break;
            case UnifiedSearchHitKind.Song:
                int count = Queue.Count;
                await AddSongByIdAsync(hit.SongId, hit.Reference, databasePath: SongDatabasePath).ConfigureAwait(true);
                opened = Queue.Count > count;
                break;
            default:
                // Through the Bible tab's own lookup, as FrmMain does: the tab then shows that book and passage.
                Bible.TypedReference = $"{hit.Row} {hit.Reference}";
                var selection = Bible.JumpToReference();
                // Whole chapters ("시 23") are only shown in the preview, with Enter or Ctrl+Enter (operator decision
                // 2026-12-10); verses ("요 3:16", "23-24:3") are added like a song.
                if (!hit.Reference.Contains(':'))
                    return selection.IdString.Length > 0 && PreviewBibleSelection(selection) is not null;
                opened = selection.IdString.Length > 0 && AddBibleSelection(selection) is not null;
                break;
        }

        if (opened && send && PreviewToLiveCommand.CanExecute(null)) await PreviewToLiveCommand.ExecuteAsync(null).ConfigureAwait(true);
        return opened;
    }
}
