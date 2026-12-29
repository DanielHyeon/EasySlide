using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Module;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;

namespace Axicultus.Wpf.Library;

/// <summary>찬양집 항목의 영속 DTO — 곡 제목, 번호와 DB 식별자. 구형 JSON에서 생략된 식별자는 0이다.</summary>
public sealed record PraiseBookEntryDto(string Title, int Number, int SongId = 0);

/// <summary>
/// 명명 찬양집(곡 모음)을 이름으로 저장/불러오기/삭제/이름변경한다(레거시 PraiseBookDir 대응).
/// 예배 순서 스토어(IWorshipListStore)와 동일한 JSON 파일·경로 안전 규약을 따른다.
/// </summary>
public interface IPraiseBookStore
{
    Task SaveAsync(string name, IReadOnlyList<PraiseBookIndexEntry> entries, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PraiseBookIndexEntry>> LoadAsync(string name, CancellationToken cancellationToken = default);

    IReadOnlyList<string> ListNames();

    void Delete(string name);

    void Rename(string oldName, string newName);
}

/// <summary>
/// Praise books in the folder Axicultuss uses, in its format: &lt;working folder&gt;\Admin\PraiseBooks\Json\{name}.json
/// (<see cref="ServiceListDocument"/>: a song is "D" + its id, its displayed number is the entry's format data). The .esp
/// files there are imported once by <see cref="ServiceListDocument.WorkingDirectory"/> and never written. Without settings
/// (tests) <paramref name="directory"/> is that folder itself; with settings it is the folder older builds kept their own
/// books in (%AppData%\Axicultus\PraiseBooks), moved into the shared folder once as the worship lists are
/// (<see cref="WorshipListMigration"/>: a name already there gets " (WPF)", the originals go to Migrated\).
/// A book changed on disk since it was read here is not written over (<see cref="ServiceListChangedException"/>).
/// 경로 안전(무효 문자·예약명·경로 탈출 차단)은 WorshipListStore 와 공유하는 StoreFileNaming 에 위임한다.
/// </summary>
public sealed class PraiseBookStore(string directory, ISettingsService? settings, Func<string?>? systemId = null) : IPraiseBookStore
{
    private readonly string _directory = directory ?? throw new ArgumentNullException(nameof(directory));
    private readonly ISettingsService? _settings = settings;
    private readonly Func<string?> _systemId = systemId ?? WorshipListStore.AxicultussSystemId;

    // The bytes of each book file as this app last read or wrote it (FullPath -> stamp).
    private readonly Dictionary<string, string> _stamps = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sharedLock = new();
    private (string WorkingFolder, string Directory)? _shared;

    public PraiseBookStore()
        : this(DefaultDirectory())
    {
    }

    public PraiseBookStore(ISettingsService settings)
        : this(DefaultDirectory(), settings)
    {
    }

    public PraiseBookStore(string directory)
        : this(directory, settings: null)
    {
    }

    private static string DefaultDirectory() => Path.Combine(ProductStorage.WpfProfileDirectory(UserFolders.Get(Environment.SpecialFolder.ApplicationData)),
        "PraiseBooks");

    /// <summary>The folder the books are in (created when missing). Throws IOException when the working folder cannot be reached.</summary>
    public string ListDirectory() => ListDirectory(_settings?.Current.General.WorkingFolder);

    private string ListDirectory(string? workingFolder)
    {
        if (_settings is null)
        {
            Directory.CreateDirectory(_directory);
            return _directory;
        }

        if (string.IsNullOrWhiteSpace(workingFolder)) throw new IOException(UiText.Get("PraiseBookStore", "NoWorkingFolder"));
        // Once per working folder, as Axicultuss sets Gf.Paths.PraiseBookDir at start.
        lock (_sharedLock)
        {
            if (_shared is { } known && string.Equals(known.WorkingFolder, workingFolder, StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(known.Directory)) return known.Directory;
            var shared = ServiceListDocument.WorkingDirectory(Path.Combine(workingFolder, "Admin", "PraiseBooks"), ".esp");
            WorshipListMigration.MoveAll(_directory, shared, ConvertOwnBook);
            _shared = (workingFolder, shared);
            return shared;
        }
    }

    public Task SaveAsync(string name, IReadOnlyList<PraiseBookIndexEntry> entries, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var rows = entries.ToArray();
        // The folder this book belongs to: the operator may choose another one before the write begins.
        var workingFolder = _settings?.Current.General.WorkingFolder;
        // The file work (a working folder on a NAS too) stays off the UI thread.
        return Task.Run(() =>
        {
            var path = StoreFileNaming.ResolveJsonPath(ListDirectory(workingFolder), name, UiText.Get("PraiseBookStore", "Kind"));
            try
            {
                var existing = File.Exists(path) ? ServiceListDocument.ReadJson(File.ReadAllText(path)) : null;
                // What this app does not keep (the header, the notes, folder names, newer fields) stays as the file has it.
                var document = new ServiceListDocument(ServiceListDocument.CurrentVersion, existing?.SystemId ?? _systemId(),
                    existing?.FormatData, existing?.Notes ?? "", [.. rows.Select(row => ToEntry(row, existing))]);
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
                throw new IOException(UiText.Format("PraiseBookStore", "FormatUnreadable", name), ex);
            }
        }, cancellationToken);
    }

    // FrmMain writes a book entry as ItemID "D" + song id, Title1 the title, FormatData the number it shows.
    private static ServiceListEntry ToEntry(PraiseBookIndexEntry row, ServiceListDocument? existing)
    {
        var itemId = "D" + row.SongId.ToString(CultureInfo.InvariantCulture);
        var number = row.Number.ToString(CultureInfo.InvariantCulture);
        var kept = existing?.Items.FirstOrDefault(e => e.ItemId == itemId && (row.SongId != 0 || e.Title == row.Title));
        return kept is null ? new ServiceListEntry(itemId, row.Title, "", number) : kept with { Title = row.Title, FormatData = number };
    }

    public async Task<IReadOnlyList<PraiseBookIndexEntry>> LoadAsync(string name, CancellationToken cancellationToken = default)
    {
        var path = ResolvePath(name);
        byte[] bytes;
        try { bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false); }
        catch (FileNotFoundException) { return Array.Empty<PraiseBookIndexEntry>(); }
        catch (DirectoryNotFoundException) { return Array.Empty<PraiseBookIndexEntry>(); }
        lock (_stamps) _stamps[path] = ServiceListDocument.Stamp(bytes);
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return ParseBook(text);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or System.Xml.XmlException)
        {
            // A damaged file opens empty (a save will not write over it).
            return Array.Empty<PraiseBookIndexEntry>();
        }
    }

    public IReadOnlyList<string> ListNames()
    {
        string directory;
        // A working folder on a dropped USB/NAS drive must not take the window down with it.
        try { directory = ListDirectory(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
        return [.. Directory.GetFiles(directory, "*.json").Select(f => Path.GetFileNameWithoutExtension(f)).Order(StringComparer.OrdinalIgnoreCase)];
    }

    public void Delete(string name)
    {
        var path = ResolvePath(name);
        if (File.Exists(path)) File.Delete(path);
        lock (_stamps) _stamps.Remove(path);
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

    private string ResolvePath(string name) => StoreFileNaming.ResolveJsonPath(ListDirectory(), name, UiText.Get("PraiseBookStore", "Kind"));

    // The shared format, an .esp text or XML (EswWorshipListParser reads all of them).
    private static IReadOnlyList<PraiseBookIndexEntry> ParseBook(string? text)
    {
        return EswWorshipListParser.ReadItems<PraiseBookIndexEntry>(text, static (reference, title, _, format) =>
        {
            title = title.Trim();
            if (title.Length == 0) return null;
            // The WinForms ESP writer puts the displayed song number in FormatData (subitem 5).
            int.TryParse(format, CultureInfo.InvariantCulture, out var songNumber);
            return new PraiseBookIndexEntry(title, songNumber, reference.SongId ?? 0);
        }, out _, out _);
    }

    // A book an older build kept in the profile folder: an array of { Title, Number, SongId }.
    private ServiceListDocument ConvertOwnBook(byte[] bytes, string name)
    {
        using var json = JsonDocument.Parse(bytes);
        if (WorshipListMigration.SharedFormat(json.RootElement) is { } shared) return shared;
        var rows = json.RootElement.Deserialize<PraiseBookEntryDto[]>() ?? [];
        return new ServiceListDocument(ServiceListDocument.CurrentVersion, _systemId(), null, "",
            [.. rows.Select(d => ToEntry(new PraiseBookIndexEntry(d.Title, d.Number, d.SongId), null))]);
    }
}
