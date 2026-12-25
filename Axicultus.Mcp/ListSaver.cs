using System.Text;
using System.Text.Json;
using Axicultus.Module;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Shell;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>A row of service_list_save: either Keep (the index service_list_get gave) or a new row of Kind powerpoint or
/// text (Path), bible (Reference), song (SongId) or media (Path, and only where the operator said so Volume, Repeat, Mute).</summary>
public sealed record ListRowInput(int? Keep = null, string? Kind = null, string? Path = null, string? Reference = null, int? SongId = null,
    int? Volume = null, bool? Repeat = null, bool? Mute = null);

/// <summary>Row is the index in the saved list.</summary>
public sealed record MissingFileRow(int Row, string Path);

/// <summary>MissingFiles: kept rows whose file is not on this PC (saved as they were). Note: an app that has the list
/// open shows it only after reopening it.</summary>
public sealed record ListSaveResult(string Name, int Rows, string Stamp, string? Job, IReadOnlyList<MissingFileRow>? MissingFiles, string? Note);

/// <summary>service_list_save: the rows are built here and saved through ServiceListDocument.SaveIfUnchanged.</summary>
public static class ListSaver
{
    public static ListSaveResult Save(DataRoot root, JobStore jobs, string name, string stamp, IReadOnlyList<ListRowInput> rows, string job)
    {
        string path = System.IO.Path.Combine(root.ListsFolder, DataRoot.CheckName(name) + ".json");
        if (!File.Exists(System.IO.Path.Combine(root.RecipesFolder, name + ".json")))
            throw new McpException($"The list '{name}' has no recipe settings file of its own ({System.IO.Path.Combine(root.RecipesFolder, name + ".json")}), so it is only read, not saved. " +
                                   "The operator must approve one first; this server does not write it.");
        if (!File.Exists(path)) throw new McpException($"There is no list '{name}' ({path}). service_lists gives the names.");
        if (rows.Count == 0) throw new McpException("No rows given; a list is not saved empty.");

        byte[] original = DataRoot.ReadShared(path);
        if (ServiceListDocument.Stamp(original) != stamp)
            throw new McpException($"The list '{name}' changed after it was read (the stamp differs), so it was not saved. Read the list again with service_list_get and build the rows from that.");
        ServiceListDocument document;
        try { document = ServiceListDocument.ReadJson(new StreamReader(new MemoryStream(original), Encoding.UTF8, true).ReadToEnd()); }
        catch (InvalidDataException ex) { throw new JsonException(ex.Message, ex); }

        var items = new List<ServiceListEntry>();
        var kept = new List<(int From, int To)>();
        for (int i = 0; i < rows.Count; i++)
        {
            var row = rows[i] ?? throw new McpException($"Row {i} is empty.");
            if (row.Keep is int keep)
            {
                if (row with { Keep = null } != new ListRowInput())
                    throw new McpException($"Row {i}: give either keep or a new row (kind with path, reference or songId), not both.");
                if (keep < 0 || keep >= document.Items.Count)
                    throw new McpException($"Row {i}: keep {keep} is not a row of '{name}' (0 to {document.Items.Count - 1}).");
                kept.Add((keep, items.Count));
                items.Add(document.Items[keep]);
            }
            else items.Add(NewRow(root, jobs, row, i, ItemMediaOptions.Read(document.FormatData)));
        }

        var missing = kept.Select(k => (k.To, Item: items[k.To])).Select(k => (k.To, File: LegacyListReference.Parse(k.Item.ItemId, k.Item.Title).ContentPath))
            .Where(k => !string.IsNullOrWhiteSpace(k.File) && DataRoot.LocalPathProblem(k.File) is null && !File.Exists(k.File))
            .Select(k => new MissingFileRow(k.To, k.File!)).ToList();
        // Every row kept in its place: nothing to save, so no job, backup or log line.
        if (kept.Count == document.Items.Count && rows.Count == kept.Count && kept.All(k => k.From == k.To))
            return new(name, items.Count, stamp, null, missing.Count > 0 ? missing : null, "The list is already like this; nothing was saved.");

        var updated = document with { Items = items };
        string? format = CheckKept(original, document, updated.ToJson(), kept);
        jobs.Backup(job, path, original);
        jobs.RecordWritten(job, path, updated.ToJson());
        string saved;
        try { saved = updated.SaveIfUnchanged(path, stamp); }
        catch (ServiceListChangedException)
        {
            throw new McpException($"The list '{name}' changed while it was being saved, so it was not saved. Read the list again with service_list_get.");
        }

        string? note = string.Join(" ", new[] { format, RunningNote(RunningApps()) }.OfType<string>()) is { Length: > 0 } both ? both : null;
        return new(name, items.Count, saved, job, missing.Count > 0 ? missing : null, note);
    }

    private static ServiceListEntry NewRow(DataRoot root, JobStore jobs, ListRowInput row, int index, ItemMediaOptions list)
    {
        string Need(string? value, string field) => string.IsNullOrWhiteSpace(value)
            ? throw new McpException($"Row {index}: a {row.Kind} row needs {field}.") : value;
        if (row.Kind != "media" && (row.Volume is not null || row.Repeat is not null || row.Mute is not null))
            throw new McpException($"Row {index}: volume, repeat and mute are only for a media row.");
        switch (row.Kind)
        {
            case "powerpoint" or "text" or "media":
            {
                string file = Need(row.Path, "path");
                DataRoot.CheckLocalPath(file);
                string full = System.IO.Path.GetFullPath(file);
                // Any working folder's Admin\Mcp, not only this server's: a download in quarantine stays out of every list.
                if (JobStore.IsUnder(full, jobs.McpFolder) || JobStore.InServerFolder(full) || LinksIntoServerFolder(full))
                    throw new McpException($"Row {index}: '{file}' is in a server's own folder (Admin\\Mcp: backups, downloads, scores); such a file cannot go into a list.");
                if (row.Kind == "media" && ExternalFileClassifier.Classify(full, root.Path) != ExternalFileKind.Media)
                    throw new McpException($"Row {index}: '{file}' is not a media file the app plays ({string.Join(" ", SourceFileExtensions.Media(root.Path).Order(StringComparer.Ordinal))}). " +
                                           "A picture goes into a list as a one-slide PowerPoint file.");
                bool right = row.Kind switch
                {
                    "powerpoint" => PowerPointSourceFiles.IsSourceFile(full),
                    "text" => System.IO.Path.GetExtension(full).Equals(".txt", StringComparison.OrdinalIgnoreCase),
                    _ => true
                };
                if (!right) throw new McpException($"Row {index}: '{file}' is not a {(row.Kind == "powerpoint" ? ".ppt or .pptx" : ".txt")} file.");
                if (!File.Exists(full))
                    throw new McpException($"Row {index}: there is no file '{file}'. The app would say it cannot find the file when the show starts, so the list is not saved.");
                if (row.Kind == "media" && new FileInfo(full).Length == 0)
                    throw new McpException($"Row {index}: '{file}' is empty (0 bytes; a copy or download that was cut off?), so the list is not saved.");
                if (row.Kind == "media") return new("M1", full, "", MediaFormat(root, row, index, list));
                return new(row.Kind == "powerpoint" ? "P1" : "T1", full, "", "");
            }
            case "bible":
            {
                var found = BibleLookup.Find(root, Need(row.Reference, "reference"));
                if (!found.Found) throw new McpException($"Row {index}: {found.Reason}");
                return new(found.ItemId!, found.Title!, "", "");
            }
            case "song":
            {
                int id = row.SongId is > 0 and int songId ? songId : throw new McpException($"Row {index}: a song row needs songId (library_find gives it).");
                string database = root.SongDatabase();
                if (!File.Exists(database)) throw new McpException($"Row {index}: there is no song database {database}.");
                using var connection = SqliteReadOnly.Open(database);
                using var command = connection.CreateCommand();
                command.CommandText = "select s.TITLE_1, f.Name from SONG s left join FOLDER f on f.FolderNo = s.FOLDERNO where s.SONGID = @id and s.FOLDERNO > 0";
                command.Parameters.AddWithValue("@id", id);
                using var reader = command.ExecuteReader();
                if (!reader.Read()) throw new McpException($"Row {index}: there is no song {id} in {database}.");
                return new("D" + id.ToString(System.Globalization.CultureInfo.InvariantCulture), reader.GetValue(0) as string ?? "", reader.GetValue(1) as string ?? "", "");
            }
            default:
                throw new McpException($"Row {index}: give keep, or kind powerpoint, text, bible, song or media (got '{row.Kind}').");
        }
    }

    // Whether a junction or link on the path leads into a server's own folder (a cloud drive's files are no links).
    private static bool LinksIntoServerFolder(string full)
    {
        for (string at = full; System.IO.Path.GetDirectoryName(at) is { } parent; at = parent)
            if ((File.Exists(at) ? File.ResolveLinkTarget(at, true) : Directory.Exists(at) ? Directory.ResolveLinkTarget(at, true) : null) is { } target
                && JobStore.InServerFolder(target.FullName + full[at.Length..])) return true;
        return false;
    }

    /// <summary>The list's playback flags (1 mute, 2 repeat, 4 widescreen). A list the app saved has them; without them
    /// Axicultus plays a row widescreen and Axicultuss does not.</summary>
    internal static int ListFlags(DataRoot root, ItemMediaOptions list) => list.Flags ?? (root.App == DataRoot.Wpf ? 4 : 0);

    // The given options as the apps write them, laid over the list's own volume, balance, flags and monitor: a row with any
    // option of its own takes none of the list's in Axicultus, and one field holds every flag in both apps. No option: empty,
    // and the row follows the list.
    private static string MediaFormat(DataRoot root, ListRowInput row, int index, ItemMediaOptions list)
    {
        if (row.Volume is < 0 or > 100) throw new McpException($"Row {index}: volume is 0 to 100 (got {row.Volume}).");
        if (row.Volume is null && row.Repeat is null && row.Mute is null) return "";
        int? flags = list.Flags;
        if (row.Repeat is not null || row.Mute is not null)
        {
            int all = ListFlags(root, list);
            int Bit(bool? given, int bit) => given switch { true => bit, false => 0, null => all & bit };
            flags = (all & ~3) | Bit(row.Mute, 1) | Bit(row.Repeat, 2);
        }
        return new ItemMediaOptions(Volume: row.Volume ?? list.Volume, Balance: list.Balance, Flags: flags, Monitor: list.Monitor).ApplyTo("");
    }

    // The fields ServiceListDocument carries at the top of a list file; any other would be lost by saving.
    private static readonly string[] Known = ["version", "systemId", "formatData", "notes", "items", "legacyText"];

    /// <summary>
    /// Kept rows and the list's header must come out as they were. In value always: the new bytes read back by the apps'
    /// reader give each kept row (with its optional and unknown fields) and the header (systemId, notes, formatData as the
    /// reader's string) as the original did. Byte for byte too when the file is already in the writer's form, which is
    /// the case for every list an app saved as version 2. A version 1 file is written in the current form, as the apps do
    /// when they save it; the returned note says so. Internal: tests hand it a bad result, which the list writer does not produce.
    /// </summary>
    internal static string? CheckKept(byte[] original, ServiceListDocument document, byte[] updated, List<(int From, int To)> kept)
    {
        const string again = "Open and save it in the app once, then try again.";
        using var before = JsonDocument.Parse(original.AsMemory(original is [0xEF, 0xBB, 0xBF, ..] ? 3 : 0));
        if (before.RootElement.EnumerateObject().Select(p => p.Name).FirstOrDefault(n => !Known.Contains(n, StringComparer.OrdinalIgnoreCase)) is { } lost)
            throw new McpException($"The list file has a field '{lost}' the apps' list writer does not carry; saving would lose it, so the list was not saved. {again}");
        var reread = ServiceListDocument.ReadJson(Encoding.UTF8.GetString(updated));
        if (reread.SystemId != document.SystemId || reread.Notes != document.Notes || reread.FormatData != document.FormatData || reread.LegacyText != document.LegacyText)
            throw new McpException($"The list's header (systemId, notes or formatData) would not be saved as it is, so the list was not saved. {again}");
        foreach (var (from, to) in kept)
            if (!Same(document.Items[from], reread.Items[to]))
                throw new McpException($"Row {from} would not be saved as it is, so the list was not saved. {again}");

        if (!original.AsSpan().SequenceEqual(document.ToJson()))
            return document.Version == 1
                ? "The list was in the older file format (version 1); it is now written in the current one, as the apps do when they save it."
                : "The list file was not spelled as the apps' list writer spells it; it is now, with the same values.";
        using var after = JsonDocument.Parse(updated);
        var beforeItems = before.RootElement.GetProperty("items");
        var afterItems = after.RootElement.GetProperty("items");
        foreach (var (from, to) in kept)
            if (beforeItems[from].GetRawText() != afterItems[to].GetRawText())
                throw new McpException($"Row {from} would not be saved byte for byte as it is, so the list was not saved. {again}");
        string Header(JsonElement root) => string.Join("\n", root.EnumerateObject().Where(p => p.Name is not ("items" or "version")).Select(p => p.Name + "=" + p.Value.GetRawText()));
        if (Header(before.RootElement) != Header(after.RootElement))
            throw new McpException($"The list's header would not be saved byte for byte as it is, so the list was not saved. {again}");
        return null;
    }

    private static bool Same(ServiceListEntry a, ServiceListEntry b)
    {
        if (a with { Extensions = null } != b with { Extensions = null }) return false;
        var x = a.Extensions ?? [];
        var y = b.Extensions ?? [];
        return x.Count == y.Count && x.All(e => y.TryGetValue(e.Key, out var other) && JsonElement.DeepEquals(e.Value, other));
    }

    /// <summary>The note for the apps that run now (they show a saved list only after reopening it), naming each; null when none runs.</summary>
    internal static string? RunningNote(IReadOnlyList<string> running) => running.Count switch
    {
        0 => null,
        1 => $"{running[0]} is running: reopen the list there to see it.",
        _ => $"{string.Join(" and ", running)} are running: reopen the list in each to see it."
    };

    private static List<string> RunningApps()
    {
        var running = new List<string>();
        foreach (string name in new[] { "Axicultuss", "Axicultus" })
        {
            var processes = System.Diagnostics.Process.GetProcessesByName(name);
            foreach (var process in processes) process.Dispose();
            if (processes.Length > 0) running.Add(name);
        }
        return running;
    }
}
