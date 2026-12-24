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
    /// <summary>Whole chapters ("시 23"): shown in the preview only, and the keyboard stays where it is (a066).</summary>
    public bool IsChapterOnly => Kind == UnifiedSearchHitKind.Bible && UnifiedSearch.IsChapterOnly(Reference);

    public override string ToString() => Text;
}

/// <summary>
/// The live view of the main window (a065; a062 in the WinForms app): the item settings panel (collapsible, the state
/// saved), the panel's live badge, the next-item strip and the unified search (Ctrl+K). a073: no preview column.
/// </summary>
public sealed partial class MainViewModel
{
    [ObservableProperty] private bool _isItemSettingsPanelShown = true;
    // a118: the open panel's width as dragged (DIP, saved); 0 = never dragged. The window shows what fits of it.
    [ObservableProperty] private int _itemSettingsPanelWidth;
    // The worship-order memo under the worship order (the button in the worship-order header).
    [ObservableProperty] private bool _isSessionNotesShown;

    private Task<IReadOnlyList<Data.SongSummary>>? _unifiedSearchSongs; // read once per opening of the box, off the UI thread

    // a066: the collapsed panel opens over the live view (peek) from its rail, without moving the live view.
    [ObservableProperty] private bool _isItemSettingsPeekOpen;
    // a066: under the live picture, the next item's slides in one row (the default) or two.
    [ObservableProperty] private int _nextSlideRows = 1;
    // a077: View > slides row (off at first, saved): off, no row, no grip, nothing drawn.
    [ObservableProperty] private bool _isSlidesRowOn;

    // a079: the live tab's big picture (shown at first, saved), hidden and shown by the button over it.
    [ObservableProperty] private bool _isLivePictureShown = true;

    partial void OnIsLivePictureShownChanged(bool value)
    {
        if (!_isApplyingOperationalSettings) _settings.Set(AxicultusSettingKeys.MainLivePictureShown, value);
    }

    partial void OnIsSlidesRowOnChanged(bool value)
    {
        if (!_isApplyingOperationalSettings) _settings.Set(AxicultusSettingKeys.MainSlidesRowShown, value);
        OnPropertyChanged(nameof(IsNextSlidesShown));
    }

    partial void OnIsItemSettingsPanelShownChanged(bool value)
    {
        if (!_isApplyingOperationalSettings) _settings.Set(AxicultusSettingKeys.MainItemSettingsPanelShown, value);
        IsItemSettingsPeekOpen = false;
        OnPropertyChanged(nameof(IsItemSettingsBodyShown));
    }

    partial void OnItemSettingsPanelWidthChanged(int value)
    {
        if (!_isApplyingOperationalSettings) _settings.Set(AxicultusSettingKeys.MainItemSettingsPanelWidth, value);
    }

    partial void OnIsItemSettingsPeekOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(IsItemSettingsBodyShown));
        OnPropertyChanged(nameof(IsPeekOpen));
    }

    // One row or two, no more (the grip, MainWindow.LiveView.NextSlides.cs).
    partial void OnNextSlideRowsChanged(int value)
    {
        if (value is < 1 or > 2) NextSlideRows = Math.Clamp(value, 1, 2);
        else if (!_isApplyingOperationalSettings) _settings.Set(AxicultusSettingKeys.MainNextSlideRows, value);
    }

    /// <summary>The panel's pages are on screen: pinned open, or opened over the live view.</summary>
    public bool IsItemSettingsBodyShown => IsItemSettingsPanelShown || IsItemSettingsPeekOpen;

    public bool IsPeekOpen => IsItemSettingsPeekOpen;

    /// <summary>The next item's slides under the live picture: always (a073, no preview column).</summary>
    public bool IsNextSlidesShown => IsSlidesRowOn;

    /// <summary>Opens the collapsed panel over the live view, on the given page when one is given (the rail's buttons).</summary>
    public void OpenItemSettingsPeek(PreviewPanelMode? page = null)
    {
        if (page is { } mode) ShowPreviewPanelMode(mode);
        if (!IsItemSettingsPanelShown) IsItemSettingsPeekOpen = true;
    }

    /// <summary>The peek's pin: the panel stays open in its place (pinned, the state saved).</summary>
    public void PinPeek()
    {
        if (IsItemSettingsPeekOpen) IsItemSettingsPanelShown = true;
    }

    public void ClosePeek() => IsItemSettingsPeekOpen = false;

    /// <summary>Ctrl+] and the View menu: the panel pinned open or collapsed. An open peek closes.</summary>
    public void ToggleItemSettingsPanel()
    {
        bool shown = IsItemSettingsPanelShown;
        ClosePeek();
        IsItemSettingsPanelShown = !shown;
    }

    // a066: one send per press of F11, Shift+F11 and their buttons (SendRepeatGuard). The window turns it on; tests
    // that press twice in a row keep it off unless they test it.
    internal bool IsSendRepeatGuarded { get; set; }
    internal Func<long> SendGuardClock { get; set; } = () => Environment.TickCount64;
    private SendRepeatGuard? _nextSendGuard, _previousSendGuard;

    /// <summary>An F11 or Shift+F11 send is running (the next slides' drawing waits).</summary>
    internal bool IsSendRunning => _nextSendGuard?.Running == true || _previousSendGuard?.Running == true;

    private async Task GuardedSendAsync(bool next, Func<Task> send)
    {
        if (!IsSendRepeatGuarded)
        {
            await send().ConfigureAwait(true);
            return;
        }
        var guard = next ? _nextSendGuard ??= new(() => SendGuardClock()) : _previousSendGuard ??= new(() => SendGuardClock());
        await guard.RunAsync(async () =>
        {
            var before = (OutputItem, PreviewItem, SelectedItem, _session.Current);
            await send().ConfigureAwait(true);
            return !Equals(before, (OutputItem, PreviewItem, SelectedItem, _session.Current));
        }).ConfigureAwait(true);
    }

    private void ApplyLiveViewSettings()
    {
        IsItemSettingsPanelShown = _settings.Get(AxicultusSettingKeys.MainItemSettingsPanelShown);
        ItemSettingsPanelWidth = _settings.Get(AxicultusSettingKeys.MainItemSettingsPanelWidth);
        NextSlideRows = _settings.Get(AxicultusSettingKeys.MainNextSlideRows);
        IsSlidesRowOn = _settings.Get(AxicultusSettingKeys.MainSlidesRowShown);
        IsLivePictureShown = _settings.Get(AxicultusSettingKeys.MainLivePictureShown);
    }

    /// <summary>
    /// Whether the preview item is the output's own row (or source item): its format changes then reach the output at once
    /// (ReplacePreviewFormatting). The same song on another row is not.
    /// </summary>
    public bool IsPreviewItemInOutput => PreviewItem is { } item && OutputItem is { } output
        && (ReferenceEquals(item, _outputFormatSource) || ReferenceEquals(item, output));

    public string LiveBadgeText => UiText.Get("MainWindow", IsPreviewItemInOutput ? "LiveBadgeOn" : "LiveBadgeOff");

    /// <summary>
    /// The next-item strip's heading: "Next", or "Live now" when the preview item is already live (a066), and the
    /// preview row's place in the worship order.
    /// </summary>
    public string NextStripHeading
    {
        get
        {
            int row = IndexOfReference(PreviewItem);
            return UiText.Get("MainWindow", IsPreviewItemInOutput ? "NowLiveLabel" : "NextLabel") + (row >= 0 ? $" · {row + 1}/{Queue.Count}" : "");
        }
    }

    /// <summary>a077: the item settings panel's heading: "Send next (F11) · name", or "Live now · name" when the preview item
    /// is live.</summary>
    public string ItemSettingsHeading => PreviewItem is null ? string.Empty
        : UiText.Format("MainWindow", IsPreviewItemInOutput ? "SettingsHeadLive" : "SettingsHeadNext", PreviewPanelTitleText);

    /// <summary>The strip's F11 button: "Send again (F11)" when the preview item is already live, else "Next send (F11)".</summary>
    public string NextSendButtonText => UiText.Get("MainWindow", IsPreviewItemInOutput ? "SendAgainButton" : "NextSendButton");

    /// <summary>a079: its icon (ModernIcons): the live item sent again looks different from the next one.</summary>
    public string NextSendButtonIcon => IsPreviewItemInOutput ? "arrow_repeat_all" : "next";

    /// <summary>a073 D4: the item settings header's edit button edits the selected order row only (as the worship order's
    /// edit button); a preview from the library, a search or the Bible tab is no row of the list.</summary>
    public bool CanEditPreviewItem => _sourcePreviewItem is null && SelectedItem is not null;

    private void NotifyLiveViewProperties()
    {
        OnPropertyChanged(nameof(IsPreviewItemInOutput));
        OnPropertyChanged(nameof(CanEditPreviewItem));
        OnPropertyChanged(nameof(LiveBadgeText));
        OnPropertyChanged(nameof(NextStripHeading));
        OnPropertyChanged(nameof(ItemSettingsHeading));
        OnPropertyChanged(nameof(NextSendButtonText));
        OnPropertyChanged(nameof(NextSendButtonIcon));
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
                if (hit.IsChapterOnly)
                    return selection.IdString.Length > 0 && PreviewBibleSelection(selection) is not null;
                opened = selection.IdString.Length > 0 && AddBibleSelection(selection) is not null;
                break;
        }

        if (opened && send && PreviewToLiveCommand.CanExecute(null)) await PreviewToLiveCommand.ExecuteAsync(null).ConfigureAwait(true);
        return opened;
    }
}
