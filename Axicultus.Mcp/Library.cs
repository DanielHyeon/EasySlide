using System.Data.SQLite;
using System.Globalization;
using Axicultus.Core;
using Axicultus.Module;

namespace Axicultus.Mcp;

/// <summary>A PowerPoint file found: Folder is "hymn" (the folder named <see cref="Library.HymnFolderName"/>) or "song"
/// (<see cref="Library.SongFolderName"/>).</summary>
public sealed record LibraryFile(string Path, string Folder, int? HymnNumber);

/// <summary>A song of the song database (a "D" row of a service list: itemId "D" + SongId, folder = Folder).</summary>
public sealed record LibrarySong(int SongId, string Title, int? Number, string? Folder);

/// <summary>Every match, best first; Missing says which library folder could not be searched and why; Note says why a
/// query was not searched at all.</summary>
public sealed record LibraryResult(string Query, IReadOnlyList<LibraryFile> Files, IReadOnlyList<LibrarySong> Songs, IReadOnlyList<string> Missing, string? Note = null);

public static class Library
{
    public const string HymnFolderName = "새찬송가-wide", SongFolderName = "복음성가-wide";
    private const string OldHymnal = "통일찬송가";

    /// <summary>
    /// A hymn number is looked up only in the hymn folder (the song folder has unrelated names that start with digits) and
    /// as a database song's number; a title in both folders and the song database (title or first line), white space and
    /// "_" ignored. Nothing is chosen among several matches.
    /// </summary>
    public static LibraryResult Find(DataRoot root, string query)
    {
        var missing = new List<string>();
        var settings = root.ReadSettings();
        string? hymnFolder = Folder(root, settings?.HymnFolder, "hymnFolder", HymnFolderName, missing);
        string? songFolder = Folder(root, settings?.SongFolder, "songFolder", SongFolderName, missing);
        string key = Key(query);
        if (key.Length == 0) throw new ModelContextProtocol.McpException("The query is empty.");
        // The whole query a hymn number as a bulletin writes it (the number, with or without the hymnal's name and the
        // hymn suffix); a number followed by more text is a title.
        int? hymnNumber = PowerPointSourceFiles.WholeHymnNumber(query);
        bool number = hymnNumber is not null;
        int wanted = hymnNumber ?? 0;
        // The old unified hymnal numbers its hymns differently: its number would find a different hymn of the new one.
        if (number && query.TrimStart().StartsWith(OldHymnal, StringComparison.Ordinal))
            return new(query, [], [], missing, $"'{query}' is a number of the old hymnal ({OldHymnal}); only numbers of the new hymnal (새찬송가) are searched. Search by the title instead.");

        var files = new List<LibraryFile>();
        foreach (var (folder, kind) in new[] { (hymnFolder, "hymn"), (songFolder, "song") })
        {
            if (folder is null || (number && kind == "song")) continue;
            foreach (string path in FilesIn(folder, kind, missing))
            {
                int? hymn = kind == "hymn" ? PowerPointSourceFiles.HymnNumber(path) : null;
                if (number ? hymn == wanted : Key(Path.GetFileNameWithoutExtension(path)).Contains(key, StringComparison.Ordinal))
                    files.Add(new(path, kind, hymn));
            }
        }
        List<LibrarySong> songs;
        try { songs = FindSongs(root, number ? wanted.ToString(CultureInfo.InvariantCulture) : query, number); }
        catch (SQLiteException ex)
        {
            songs = [];
            missing.Add($"The song database {root.SongDatabase()} cannot be read: {ex.Message}");
        }
        return new(query, files, songs, missing);
    }

    // Titles in these folders use "_" for a space.
    private static string Key(string text) => UnifiedSearch.Key(text.Replace('_', ' '));

    /// <summary>The song folder (<see cref="SongFolderName"/>) as library_find finds it, or null with the reason in <paramref name="missing"/>.</summary>
    internal static string? SongFolder(DataRoot root, List<string> missing) => Folder(root, root.ReadSettings()?.SongFolder, "songFolder", SongFolderName, missing);

    /// <summary>The hymn and song folders that are known on this PC.</summary>
    internal static IEnumerable<string> Folders(DataRoot root)
    {
        var settings = root.ReadSettings();
        return new[] { Folder(root, settings?.HymnFolder, "hymnFolder", HymnFolderName, []), Folder(root, settings?.SongFolder, "songFolder", SongFolderName, []) }.OfType<string>();
    }

    private static string? Folder(DataRoot root, string? configured, string setting, string name, List<string> missing)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (Directory.Exists(configured)) return configured;
            missing.Add($"The {setting} in {root.SettingsFile} is {configured}, which does not exist.");
            return null;
        }
        if (!root.MachineSettings)
        {
            missing.Add($"No {setting} in {(File.Exists(root.SettingsFile) ? root.SettingsFile : $"a settings file (there is no {root.SettingsFile})")}. " +
                        "The working folder was given with --data-root, so only its own settings are used, not this PC's.");
            return null;
        }
        // The PowerPoint tab's folders in the served app: <working folder>\Powerpoint and the source folder chosen in its
        // options. A folder of that name is one of them, inside one of them, or next to the chosen one.
        string? chosen = root.PowerPointSourceFolder();
        var places = new[] { Path.Combine(root.Path, "Powerpoint"), chosen }.Where(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p))
            .Select(p => Path.TrimEndingDirectorySeparator(p!)).ToList();
        var candidates = places.SelectMany(p => new[] { p, Path.Combine(p, name) })
            .Concat(places.Skip(1).Select(p => Path.GetDirectoryName(p)).OfType<string>().Select(p => Path.Combine(p, name)));
        string? found = candidates.FirstOrDefault(p => Path.GetFileName(p).Equals(name, StringComparison.OrdinalIgnoreCase) && Directory.Exists(p));
        if (found is null)
            missing.Add($"No {setting} in {(File.Exists(root.SettingsFile) ? root.SettingsFile : $"a settings file (there is no {root.SettingsFile})")}, " +
                        $"and no folder named {name} in or next to the PowerPoint folders ({string.Join(", ", places)}).");
        return found;
    }

    /// <summary>The PowerPoint files under a library folder, as the apps list them (PowerPointSourceFiles.ListFiles), but a
    /// folder that cannot be read is named in <paramref name="missing"/> with the reason instead of looking empty.</summary>
    internal static List<string> FilesIn(string folder, string kind, List<string> missing)
    {
        var files = new List<string>();
        var options = new EnumerationOptions { RecurseSubdirectories = false, IgnoreInaccessible = false, AttributesToSkip = FileAttributes.ReparsePoint };
        var pending = new Stack<string>([folder]);
        while (pending.TryPop(out string? current))
        {
            try
            {
                foreach (var entry in new DirectoryInfo(current).EnumerateFileSystemInfos("*", options))
                    if (entry is DirectoryInfo sub) pending.Push(sub.FullName);
                    else if (PowerPointSourceFiles.IsSourceFile(entry.FullName)) files.Add(entry.FullName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                missing.Add($"The {kind} folder {current} cannot be read: {ex.Message}");
            }
        }
        return PowerPointSourceFiles.Sort(files, path => path, PowerPointSortOrder.HymnNumber).ToList();
    }

    private static int? Int(object? value)
    {
        if (value is null or DBNull) return null;
        try { return Convert.ToInt32(value, CultureInfo.InvariantCulture); }
        catch (Exception ex) when (ex is FormatException or InvalidCastException or OverflowException) { return null; }
    }

    /// <summary>Every song of the song database with its lyrics; none without a database.</summary>
    internal static IReadOnlyList<(string Title, string Lyrics)> Lyrics(DataRoot root)
    {
        string database = root.SongDatabase();
        var songs = new List<(string, string)>();
        if (!File.Exists(database)) return songs;
        using var connection = SqliteReadOnly.Open(database);
        using var command = connection.CreateCommand();
        command.CommandText = "select TITLE_1, LYRICS from SONG where FOLDERNO > 0 and LYRICS <> ''";
        using var reader = command.ExecuteReader();
        while (reader.Read()) if (reader["LYRICS"] is string lyrics) songs.Add((reader["TITLE_1"] as string ?? "", lyrics));
        return songs;
    }

    private static List<LibrarySong> FindSongs(DataRoot root, string query, bool byNumber)
    {
        string database = root.SongDatabase();
        if (!File.Exists(database)) return [];
        using var connection = SqliteReadOnly.Open(database);
        using var command = connection.CreateCommand();
        command.CommandText = "select s.SONGID, s.TITLE_1, s.SONG_NUMBER, substr(s.LYRICS, 1, 300) as LYRICS, f.Name as FOLDER " +
                              "from SONG s left join FOLDER f on f.FolderNo = s.FOLDERNO where s.FOLDERNO > 0";
        var hits = new List<(LibrarySong Song, int Rank)>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            string title = reader["TITLE_1"] as string ?? "";
            // INTEGER columns come as Int64, INT and SMALLINT ones as Int32 and Int16 (System.Data.SQLite): as the apps read them.
            int number = Int(reader["SONG_NUMBER"]) ?? 0;
            int rank = UnifiedSearch.SongRank(query, title, reader["LYRICS"] as string, number);
            // A number is a hymn number: only a song with that number, not every title or first line that has the digits.
            if (Int(reader["SONGID"]) is not int songId) continue;
            if (rank == 0 || (rank > 0 && !byNumber)) hits.Add((new(songId, title, number > 0 ? number : null, reader["FOLDER"] as string), rank));
        }
        return hits.OrderBy(h => h.Rank).ThenBy(h => h.Song.Title, StringComparer.Create(CultureInfo.GetCultureInfo("ko-KR"), false)).Select(h => h.Song).ToList();
    }
}

/// <summary>Every SQLite connection the server opens: read-only, and never creates a file.</summary>
internal static class SqliteReadOnly
{
    public static SQLiteConnection Open(string path)
    {
        var connection = new SQLiteConnection(new SQLiteConnectionStringBuilder { DataSource = path, Version = 3, ReadOnly = true, FailIfMissing = true }.ConnectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
