using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Shell;

/// <summary>워십 리스트 항목의 영속 DTO — LiveQueueItem 의 직렬화 가능 필드만(ImageSource 등 런타임 상태 제외).
/// The lists themselves are shared ServiceListDocument files now; this shape remains for the caption recovery file and
/// for the lists older builds kept in the profile folder (moved once by <see cref="WorshipListStore"/>).</summary>
public sealed record WorshipListItemDto(
    string Id,
    string Title,
    string Kind,
    int SlideNumber,
    string? Lyrics,
    string? ContentPath,
    // 곡별 서식·개별 서식 사용 — 저장/불러오기 시 보존. 구버전 JSON(이 필드 없음)은 기본값(FormatData null, 개별 서식 true)으로 안전 복원.
    [property: JsonConverter(typeof(ListFormatJsonConverter))] string? FormatData = null,
    bool UseIndividualFormatting = true,
    string? Sequence = null,
    Data.SongPageLayout? SongLayout = null,
    int? SourceFolderNo = null,
    int Capo = 0,
    // The stored chords of a song (MSC). A list saved before this field has none until the song is read again.
    string? Notations = null,
    // The format is the .esi file's, not the row's own: a row taken back follows its file's look (a120).
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool FormatIsFiles = false);

/// <summary>예배 순서(워십 리스트)를 이름으로 저장/불러오기/삭제한다(레거시 FrmManageItemLists 대응 — G2).</summary>
public interface IWorshipListStore
{
    Task SaveAsync(string name, IReadOnlyList<LiveQueueItem> items, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LiveQueueItem>> LoadAsync(string name, CancellationToken cancellationToken = default);

    Task SaveSessionAsync(string name, IReadOnlyList<LiveQueueItem> items, string? format, CancellationToken cancellationToken = default)
        => SaveAsync(name, items, cancellationToken);

    /// <summary>Saves the list with its session notes (FrmMain keeps them in the list header). Stores that keep no
    /// notes drop them. Throws <see cref="ServiceListChangedException"/> when another program changed the file since it
    /// was read here.</summary>
    Task SaveSessionAsync(string name, IReadOnlyList<LiveQueueItem> items, string? format, string? notes, CancellationToken cancellationToken = default)
        => SaveSessionAsync(name, items, format, cancellationToken);

    async Task<(IReadOnlyList<LiveQueueItem> Items, string? Format)> LoadSessionAsync(string name, CancellationToken cancellationToken = default)
        => (await LoadAsync(name, cancellationToken).ConfigureAwait(false), null);

    /// <summary>A saved list read to copy it elsewhere (a template, a praise book); null when there is no such list.
    /// The list on screen is not this file: the read does not count as "read here" for a later save.</summary>
    async Task<(IReadOnlyList<LiveQueueItem> Items, string? Format)?> ReadSessionAsync(string name, CancellationToken cancellationToken = default)
        => await LoadSessionAsync(name, cancellationToken).ConfigureAwait(false);

    IReadOnlyList<string> ListNames();

    /// <summary>The saved list a save under <paramref name="name"/> would write over, by its name in the folder; null: none.</summary>
    string? SavedName(string name) => ListNames().FirstOrDefault(saved => string.Equals(saved, name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>What the next save under the name may find: the list as it is now, which it then replaces, or no file. Anything
    /// else there is another program's (<see cref="ServiceListChangedException"/>). Stores without files do not check.</summary>
    void ExpectAtNextSave(string name, bool replace) { }

    void Delete(string name);

    void MoveToTrash(string name);

    // The Trash view of FrmManageItemLists. The defaults serve stores that keep no trash.

    /// <summary>Names of the lists in Trash.</summary>
    IReadOnlyList<string> ListTrashNames() => [];

    /// <summary>Moves a list out of Trash and returns the name it now has: when a list of that name exists,
    /// the restored one gets a time stamp instead of replacing it.</summary>
    string RestoreFromTrash(string name) => name;

    /// <summary>Deletes a list in Trash for good.</summary>
    void DeleteFromTrash(string name) { }

    /// <summary>저장된 예배 순서의 이름을 바꾼다. 새 이름이 이미 있으면 덮어쓰지 않고 예외(호출자가 고유성 검증).</summary>
    void Rename(string oldName, string newName);
}

public interface ILegacyWorshipListStore
{
    /// <summary>The text of the list file (XML or JSON), null when there is none. The list read becomes the one
    /// on screen: a later save checks that the file is still as it was read here.</summary>
    Task<string?> LoadLegacyXmlAsync(string name, CancellationToken cancellationToken = default);

    /// <summary>The text of a list file read only for its rows (a merge); the list on screen is not this file.</summary>
    Task<string?> ReadLegacyXmlAsync(string name, CancellationToken cancellationToken = default)
        => LoadLegacyXmlAsync(name, cancellationToken);

    bool IsLegacyWorshipListPath(string path);
}

/// <summary>
/// Worship lists in the folder Axicultuss uses, in its format: &lt;working folder&gt;\Admin\WorshipLists\Json\{name}.json
/// (<see cref="ServiceListDocument"/>). The .esw files there are imported once by <see cref="ServiceListDocument.WorkingDirectory"/>
/// and never written. Without settings (tests) <paramref name="directory"/> is that folder itself; with settings it is
/// the folder older builds kept their own lists in, which are moved into the shared folder once (<see cref="WorshipListMigration"/>).
/// 이름은 파일명으로 쓰이므로 무효 문자/경로 구분자를 막아 경로 탈출을 방지한다.
/// </summary>
public sealed class WorshipListStore(string directory, ISettingsService? settings, string? notesDirectory = null, Func<string?>? systemId = null)
    : IWorshipListStore, ILegacyWorshipListStore
{
    private readonly string _directory = directory ?? throw new ArgumentNullException(nameof(directory));
    private readonly ISettingsService? _settings = settings;
    private readonly Func<string?> _systemId = systemId ?? AxicultussSystemId;

    // The bytes of each list file as this window last read or wrote it (FullPath -> stamp; null: there was no file).
    private readonly Dictionary<string, string?> _stamps = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sharedLock = new();
    private (string WorkingFolder, string Directory)? _shared;

    /// <summary>The name of a song folder (FrmMain writes it beside each song so another PC finds the song by
    /// title and folder). Set by the view model, which has the library's folders.</summary>
    public Func<int, string?>? FolderName { get; set; }

    public WorshipListStore(string directory)
        : this(directory, settings: null)
    {
    }

    /// <summary>The folder the lists are in (created when missing). Throws IOException when the working folder cannot be reached.</summary>
    public string ListDirectory() => ListDirectory(_settings?.Current.General.WorkingFolder);

    private string ListDirectory(string? workingFolder)
    {
        if (_settings is null)
        {
            Directory.CreateDirectory(_directory);
            return _directory;
        }

        if (string.IsNullOrWhiteSpace(workingFolder)) throw new IOException(UiText.Get("WorshipListStore", "NoWorkingFolder"));
        // As Axicultuss sets its list folder once at start (Gf.Paths.WorshipDir): the .esw import and the move of the
        // profile's lists run once per working folder, not at every save.
        lock (_sharedLock)
        {
            if (_shared is { } known && string.Equals(known.WorkingFolder, workingFolder, StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(known.Directory)) return known.Directory;
            var shared = ServiceListDocument.WorkingDirectory(Path.Combine(workingFolder, "Admin", "WorshipLists"), ".esw");
            WorshipListMigration.Run(_directory, notesDirectory, shared, _systemId);
            _shared = (workingFolder, shared);
            return shared;
        }
    }

    public Task SaveAsync(string name, IReadOnlyList<LiveQueueItem> items, CancellationToken cancellationToken = default)
        => SaveSessionAsync(name, items, null, null, cancellationToken);

    public Task SaveSessionAsync(string name, IReadOnlyList<LiveQueueItem> items, string? format, CancellationToken cancellationToken = default)
        => SaveSessionAsync(name, items, format, null, cancellationToken);

    public Task SaveSessionAsync(string name, IReadOnlyList<LiveQueueItem> items, string? format, string? notes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(items);
        var rows = items.ToArray();
        // Read on the caller's thread: the library's folders belong to the UI.
        var folders = rows.Select(item => item.SourceFolderNo).OfType<int>().Distinct()
            .ToDictionary(no => no, no => FolderName?.Invoke(no) ?? "");
        // The folder this list belongs to: the operator may choose another one before the write begins.
        var workingFolder = _settings?.Current.General.WorkingFolder;
        // The file work (a working folder on a NAS too) stays off the UI thread.
        return Task.Run(() =>
        {
            var path = ResolvePath(name, ListDirectory(workingFolder));
            try
            {
                var existing = File.Exists(path) ? ServiceListDocument.ReadJson(File.ReadAllText(path)) : null;
                // What this app does not keep (the header, the notes, Axicultuss's folder names) stays as the file has it.
                var document = new ServiceListDocument(ServiceListDocument.CurrentVersion, existing?.SystemId ?? _systemId(),
                    format ?? existing?.FormatData, notes ?? existing?.Notes ?? "",
                    [.. rows.Select(item => WorshipListEntries.ToEntry(item, existing,
                        item.SourceFolderNo is int no ? folders[no] : ""))]);
                lock (_stamps)
                {
                    _stamps[path] = _stamps.TryGetValue(path, out var read)
                        ? document.SaveIfUnchanged(path, read)
                        : document.Save(path); // never opened here: an explicit save under this name
                }
            }
            catch (Exception ex) when (ex is InvalidDataException or JsonException)
            {
                // A damaged or newer file is left for recovery, not written over.
                throw new IOException(UiText.Format("WorshipListStore", "FormatUnreadable", name), ex);
            }
        }, cancellationToken);
    }

    public async Task<IReadOnlyList<LiveQueueItem>> LoadAsync(string name, CancellationToken cancellationToken = default)
        => (await LoadSessionAsync(name, cancellationToken).ConfigureAwait(false)).Items;

    // The app opens lists through LoadLegacyXmlAsync (rows rebuilt from the database and the files, as FrmMain does);
    // this reads the rows as the file names them.
    public async Task<(IReadOnlyList<LiveQueueItem> Items, string? Format)> LoadSessionAsync(string name, CancellationToken cancellationToken = default)
        => await ReadSessionAsync(name, remember: true, cancellationToken).ConfigureAwait(false) ?? (Array.Empty<LiveQueueItem>(), null);

    public Task<(IReadOnlyList<LiveQueueItem> Items, string? Format)?> ReadSessionAsync(string name, CancellationToken cancellationToken = default)
        => ReadSessionAsync(name, remember: false, cancellationToken);

    private async Task<(IReadOnlyList<LiveQueueItem> Items, string? Format)?> ReadSessionAsync(string name, bool remember, CancellationToken cancellationToken)
    {
        var text = await ReadListTextAsync(name, remember, cancellationToken).ConfigureAwait(false);
        if (text is null) return null;
        ServiceListDocument document;
        try { document = ServiceListDocument.Read(text); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or System.Xml.XmlException)
        {
            // A cut-off file is not an empty list: the caller keeps its queue.
            throw new IOException(UiText.Format("WorshipListStore", "Corrupt", name), ex);
        }
        return ([.. document.Items.Select(WorshipListEntries.FromEntry)], document.FormatData);
    }

    public IReadOnlyList<string> ListNames()
    {
        string directory;
        // A working folder on a dropped USB/NAS drive must not take the session list (or app start) down with it.
        try { directory = ListDirectory(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
        return [.. Directory.GetFiles(directory, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.OrdinalIgnoreCase)];
    }

    // The file system says what is the same name. A name or a folder that cannot be used is told by the save itself.
    public string? SavedName(string name)
    {
        try
        {
            var path = ResolvePath(name);
            if (!File.Exists(path)) return null;
            var typed = Path.GetFileNameWithoutExtension(path);
            return ListNames().FirstOrDefault(saved => string.Equals(saved, typed, StringComparison.OrdinalIgnoreCase)) ?? typed;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { return null; }
    }

    public void ExpectAtNextSave(string name, bool replace)
    {
        try
        {
            var path = ResolvePath(name);
            string? stamp = null;
            try { if (replace) stamp = ServiceListDocument.Stamp(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { stamp = ""; } // (not known, so no file is that one)
            lock (_stamps) _stamps[path] = stamp;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { } // (as above)
    }

    public Task<string?> LoadLegacyXmlAsync(string name, CancellationToken cancellationToken = default)
        => ReadListTextAsync(name, remember: true, cancellationToken);

    public Task<string?> ReadLegacyXmlAsync(string name, CancellationToken cancellationToken = default)
        => ReadListTextAsync(name, remember: false, cancellationToken);

    private async Task<string?> ReadListTextAsync(string name, bool remember, CancellationToken cancellationToken)
    {
        var path = ResolvePath(name);
        byte[] bytes;
        try { bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        if (remember) lock (_stamps) _stamps[path] = ServiceListDocument.Stamp(bytes);
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }

    public bool IsLegacyWorshipListPath(string path)
    {
        return !string.IsNullOrWhiteSpace(path)
            && (string.Equals(Path.GetExtension(path), ".esw", StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
            && File.Exists(path);
    }

    // FrmManageItemLists files a list under "Trash" in the same folder.
    public void MoveToTrash(string name)
    {
        var path = ResolvePath(name);
        Archive(path);
        Forget(path);
    }

    // A list that has left its name is new to this window when a list of that name comes back. Only once it has
    // left: a list whose move failed is still open and its saves still check the file.
    private void Forget(string path)
    {
        lock (_stamps) _stamps.Remove(path);
    }

    private static void Archive(string source)
    {
        if (!File.Exists(source)) return;
        var trash = Path.Combine(Path.GetDirectoryName(source)!, "Trash");
        Directory.CreateDirectory(trash);
        var destination = Path.Combine(trash, Path.GetFileName(source));
        try { File.Move(source, destination); }
        catch (IOException) when (File.Exists(destination) && File.Exists(source))
        {
            File.Move(source, Path.Combine(trash, $"{Path.GetFileNameWithoutExtension(source)}_{Guid.NewGuid():N}{Path.GetExtension(source)}"));
        }
    }

    private string TrashFile(string name)
    {
        // A trash name is a file name taken from the folder listing; anything else is refused.
        if (string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name)
        {
            throw new ArgumentException(UiText.Format("WorshipListStore", "NameInvalid", name), nameof(name));
        }

        return Path.Combine(ListDirectory(), "Trash", name + ".json");
    }

    public IReadOnlyList<string> ListTrashNames()
    {
        string trash;
        try { trash = Path.Combine(ListDirectory(), "Trash"); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
        return Directory.Exists(trash)
            ? [.. Directory.GetFiles(trash, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.OrdinalIgnoreCase)]
            : [];
    }

    public string RestoreFromTrash(string name)
    {
        var from = TrashFile(name); // refuses a name that is not a file name before anything is looked up
        // FrmManageItemLists.RestoreBtn_Click: a list of the same name stays; the restored one gets a time stamp.
        var restored = File.Exists(Path.Combine(ListDirectory(), name + ".json")) ? $"{name}_{DateTime.Now:yyyyMMdd_HHmmss}" : name;
        var to = Path.Combine(ListDirectory(), restored + ".json");
        if (File.Exists(from))
        {
            File.Move(from, to);
            Forget(to);
        }
        return restored;
    }

    public void DeleteFromTrash(string name)
    {
        var file = TrashFile(name);
        if (File.Exists(file)) File.Delete(file);
    }

    public void Delete(string name)
    {
        var path = ResolvePath(name);
        if (File.Exists(path)) File.Delete(path);
        Forget(path);
    }

    public void Rename(string oldName, string newName)
    {
        string from = ResolvePath(oldName), to = ResolvePath(newName);
        StoreFileNaming.RenameList(from, to, null, null);
        lock (_stamps)
        {
            if (!string.Equals(from, to, StringComparison.OrdinalIgnoreCase) && _stamps.Remove(from, out var stamp)) _stamps[to] = stamp;
        }
    }

    private string ResolvePath(string name) => ResolvePath(name, ListDirectory());

    private static string ResolvePath(string name, string directory) => StoreFileNaming.ResolveJsonPath(directory, name, UiText.Get("WorshipListStore", "Kind"));

    /// <summary>"name (WPF)", then "name (WPF 2)"...: the first name <paramref name="taken"/> does not hold.</summary>
    internal static string FreeCopyName(string name, Func<string, bool> taken)
    {
        var prefix = name.Length > 85 ? name[..85].TrimEnd() : name; // StoreFileNaming allows 100 characters
        for (var n = 1; ; n++)
        {
            var candidate = n == 1 ? $"{prefix} (WPF)" : $"{prefix} (WPF {n.ToString(CultureInfo.InvariantCulture)})";
            if (!taken(candidate)) return candidate;
        }
    }

    // Axicultuss writes its registration id into every list and finds songs by id only in lists that carry it
    // (FrmMain.WorshipListIDOK); a list without it is matched by title and folder.
    internal static Func<string?> AxicultussSystemId { get; set; } = ReadAxicultussSystemId; // (the tests set it: they read no registry)

    private static string? ReadAxicultussSystemId()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Axicultuss\config");
            return key?.GetValue("ID") is string { Length: 12 } id ? id : null;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }
}

/// <summary>A worship-list row as the shared list file names it (FrmMain: ItemID, Title1, Folder, FormatData).</summary>
internal static class WorshipListEntries
{
    public static ServiceListEntry ToEntry(LiveQueueItem item, ServiceListDocument? existing = null, string folder = "")
    {
        var (itemId, title, text) = Reference(item);
        var format = item.FormatData == item.FileFormatData ? "" : item.FormatData ?? ""; // (the .esi file's look is not the row's own)
        var entry = new ServiceListEntry(itemId, title, itemId.StartsWith('D') ? folder : "", item.UseIndividualFormatting ? format : "")
        {
            Text = text,
            // FrmMain has no switched-off format: the row's FormatData is empty, and the format waits here.
            DisabledFormatData = item.UseIndividualFormatting ? null : format,
        };
        // The same row as the file has it keeps Axicultuss's folder name and fields this app does not use.
        var kept = existing?.Items.FirstOrDefault(e => e.ItemId == itemId && (itemId.StartsWith('D') || e.Title == title));
        return kept is null ? entry
            : kept with
            {
                Title = title, Folder = kept.Folder is { Length: > 0 } ? kept.Folder : entry.Folder,
                FormatData = entry.FormatData, Text = entry.Text, DisabledFormatData = entry.DisabledFormatData,
            };
    }

    // FrmMain writes a song as D + id, a passage as B + reference and a file as its type code + "1" with the path as
    // the title. A row with no file (a typed notice, a Word text) carries its text.
    private static (string ItemId, string Title, string? Text) Reference(LiveQueueItem item)
    {
        if (LiveItemKindMatcher.IsSong(item.Kind) && item.Id.StartsWith("song:", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(item.Id.AsSpan("song:".Length), NumberStyles.Integer, CultureInfo.InvariantCulture, out var songId))
            return ("D" + songId.ToString(CultureInfo.InvariantCulture), item.Title, null);
        if (LiveItemKindMatcher.IsBible(item.Kind))
        {
            var reference = item.Id.StartsWith("bible:", StringComparison.OrdinalIgnoreCase) ? item.Id["bible:".Length..]
                : item.Id.StartsWith('B') ? item.Id[1..] : item.Id;
            return ("B" + reference, item.Title, null);
        }

        if (item.ContentPath is { Length: > 0 } path)
        {
            var code = LiveItemKindMatcher.IsPowerPoint(item.Kind) ? "P"
                : LiveItemKindMatcher.IsMedia(item.Kind) ? "M"
                : Path.GetExtension(path).ToLowerInvariant() switch
                {
                    ".esi" => "I",
                    ".doc" or ".docx" => "W",
                    _ => LiveItemKindMatcher.ResolveLegacyTypeCode(item) is "I" or "W" ? LiveItemKindMatcher.ResolveLegacyTypeCode(item) : "T",
                };
            return (code + "1", path, null);
        }

        var typed = item.Id.StartsWith("word:", StringComparison.OrdinalIgnoreCase) ? "W1" : "T1";
        return (typed, item.Title, item.Lyrics ?? "");
    }

    /// <summary>A row as the file names it, without the database or the files (the app rebuilds them as FrmMain does).</summary>
    public static LiveQueueItem FromEntry(ServiceListEntry entry)
    {
        var reference = LegacyListReference.Parse(entry.ItemId, entry.Title);
        var format = string.IsNullOrEmpty(entry.FormatData) ? null : entry.FormatData;
        var item = entry.Text is { } text
            ? new LiveQueueItem($"{(reference.Code == "W" ? "word" : "text")}:{Guid.NewGuid():N}", entry.Title, LiveItemKinds.Notice) { Lyrics = text }
            : reference.Kind switch
            {
                LegacyListItemKind.DatabaseSong => new LiveQueueItem($"song:{reference.Id}", entry.Title, LiveItemKinds.Song),
                LegacyListItemKind.BiblePassage => new LiveQueueItem($"bible:{reference.Id}", entry.Title, LiveItemKinds.Bible),
                LegacyListItemKind.PowerPoint => new LiveQueueItem($"powerpoint:{reference.ContentPath}", Path.GetFileName(reference.ContentPath) ?? entry.Title, LiveItemKinds.PowerPoint) { ContentPath = reference.ContentPath },
                LegacyListItemKind.Media => new LiveQueueItem($"media:{reference.ContentPath}", Media.MediaPlaybackService.HideCameraToken(Path.GetFileName(reference.ContentPath) ?? entry.Title), LiveItemKinds.Media) { ContentPath = reference.ContentPath },
                _ => new LiveQueueItem($"esw:{reference.Code.ToUpperInvariant()}:{reference.ContentPath ?? reference.Id}", entry.Title, LiveItemKinds.Notice) { ContentPath = reference.ContentPath },
            };
        return format is null && entry.DisabledFormatData is { } off
            ? item with { FormatData = off.Length == 0 ? null : off, UseIndividualFormatting = false }
            : item with { FormatData = format };
    }
}
