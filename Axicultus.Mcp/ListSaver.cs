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
public sealed record ListSaveResult(string Name, int Rows, string Stamp, string? Job, IReadOnlyList<MissingFileRow>? MissingFiles, string? Note, OtherAppSave OtherApp);

/// <summary>What became of the other app's list of the same name (a132). Stamp: of its file as it is now, null when there is none or
/// it is not known. Reason: why it was not written. Note: as the list's own. MediaDiffers: the media rows that still play in another
/// way there, null when there are none or the lists were not both looked at.</summary>
public sealed record OtherAppSave(string App, bool Saved, string? Path, string? Stamp, string? Reason, string? Note = null, IReadOnlyList<MediaRowDifference>? MediaDiffers = null);

/// <summary>A media row both lists have, with another volume, repeat or mute: Index in this list, OtherIndex in the other app's.</summary>
public sealed record MediaRowDifference(int Index, int OtherIndex, string Title, IReadOnlyList<string> Differs);

/// <summary>The other app's list of the same name: Document with Root and Bytes when it can be read, else Reason. Unreadable: the
/// file is there and only cannot be read, so it is not passed over as one that is not there.</summary>
internal sealed record OtherList(string App, string? Path, string? Reason, bool Unreadable = false, DataRoot? Root = null, byte[]? Bytes = null, ServiceListDocument? Document = null);

/// <summary>service_list_save: the rows are built here and saved through ServiceListDocument.SaveIfUnchanged.</summary>
public static class ListSaver
{
    internal static OtherList FindOther(DataRoot root, string name)
    {
        var (other, reason) = root.Other();
        if (other is null) return new(root.OtherApp, null, reason);
        string path = System.IO.Path.Combine(other.ListsFolder, name + ".json");
        if (JobStore.SameFolder(root.ListsFolder, other.ListsFolder)) return new(other.App, null, $"{other.App} has the same list folder, so this list is its list too.");
        if (!File.Exists(path)) return new(other.App, null, $"{other.App} has no list '{name}' ({path}). It is made in the app; this server does not make it.");
        try
        {
            byte[] bytes = DataRoot.ReadShared(path);
            return new(other.App, path, null, Root: other, Bytes: bytes, Document: ReadTools.ParseList(bytes));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return new(other.App, path, $"The list '{name}' of {other.App} ({path}) cannot be read: {ex.Message}", Unreadable: true); }
    }

    /// <summary>Saves the list, then the other app's list of the same name: its own header, and the new rows as <see cref="OtherRows"/> gives them (a132). Everything that can
    /// be refused is refused before either file changes, and the old bytes of both are in the job's backup by then; a list that is then not written is taken out of the job again.
    /// <paramref name="otherApp"/>: "skip" leaves the other app's list alone.</summary>
    public static ListSaveResult Save(DataRoot root, JobStore jobs, string name, string stamp, IReadOnlyList<ListRowInput> rows, string job, string? otherStamp = null, string? otherApp = null)
    {
        string path = System.IO.Path.Combine(root.ListsFolder, DataRoot.CheckName(name) + ".json");
        if (!File.Exists(System.IO.Path.Combine(root.RecipesFolder, name + ".json")))
            throw new McpException($"The list '{name}' has no recipe settings file of its own ({System.IO.Path.Combine(root.RecipesFolder, name + ".json")}), so it is only read, not saved. " +
                                   "The operator must approve one first; this server does not write it.");
        if (!File.Exists(path)) throw new McpException($"There is no list '{name}' ({path}). service_lists gives the names.");
        if (rows is not { Count: > 0 }) throw new McpException("No rows given; a list is not saved empty.");

        if (otherApp is not (null or "skip")) throw new McpException($"otherApp takes only \"skip\" (got '{otherApp}'); leave it out to save the list in both apps.");
        var other = otherApp is null ? FindOther(root, name) : new(root.OtherApp, null, "Skipped, as otherApp \"skip\" says.");
        // The other app's server writes these two files too: both held, in one order for both servers, before what is in them is looked at.
        foreach (string file in new[] { path, other.Path }.OfType<string>().Order(StringComparer.OrdinalIgnoreCase)) jobs.HoldFile(file);

        byte[] original = DataRoot.ReadShared(path);
        if (ServiceListDocument.Stamp(original) != stamp)
            throw new McpException($"The list '{name}' changed after it was read (the stamp differs), so it was not saved. Read the list again with service_list_get and build the rows from that.");
        RefuseUnseen(other, name, otherApp is null ? otherStamp : null);
        var document = ReadTools.ParseList(original);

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
            else items.Add(NewRow(root, jobs, row, i, document));
        }

        var missing = kept.Select(k => (k.To, Item: items[k.To])).Select(k => (k.To, File: LegacyListReference.Parse(k.Item.ItemId, k.Item.Title).ContentPath))
            .Where(k => !string.IsNullOrWhiteSpace(k.File) && DataRoot.LocalPathProblem(k.File) is null && !File.Exists(k.File))
            .Select(k => new MissingFileRow(k.To, k.File!)).ToList();
        // Every row kept in its place: this list is not written (the other app's may still have other rows).
        bool same = kept.Count == document.Items.Count && rows.Count == kept.Count && kept.All(k => k.From == k.To);
        var updated = document with { Items = items };
        string? format = same ? "The list is already like this; nothing was saved." : CheckKept(original, document, updated.ToJson(), kept);
        var otherResult = new OtherAppSave(other.App, false, other.Path, null, other.Reason);
        ServiceListDocument? updatedOther = null;
        if (other.Document is { } there)
        {
            var (otherItems, taken) = OtherRows(other.Root!, there, items, rows);
            RefuseAnotherMeaning(root, other.Root!, items, taken);
            var untouched = taken.Where(k => ReferenceEquals(otherItems[k.To], there.Items[k.From])).ToList(); // (the others got media options)
            var media = MediaDifferences(root, updated, other.Root!, there with { Items = otherItems });
            otherResult = otherResult with { Stamp = otherStamp, MediaDiffers = media, Reason = media is null ? "The list is already like this there; nothing was written."
                : "The rows are the same there and nothing was written, but media rows have another volume, repeat or mute (mediaDiffers): tell the operator." };
            if (untouched.Count != there.Items.Count || untouched.Count != items.Count || untouched.Any(k => k.From != k.To))
            {
                updatedOther = there with { Items = otherItems };
                try
                {
                    otherResult = otherResult with { Note = CheckKept(other.Bytes!, there, updatedOther.ToJson(), untouched) };
                    if (taken.Where(k => there.Items[k.From] is { FormatData: "", DisabledFormatData: not null } && otherItems[k.To].FormatData != "").Select(k => k.To).ToList() is { Count: > 0 } on)
                        otherResult = otherResult with { Note = $"{otherResult.Note} Row {string.Join(", ", on)}: its own format was switched off in {other.App}; the media option given switches it on, and {other.App} does not use the switched-off look any more.".TrimStart() };
                    JobStore.RefuseHeldOpen(other.Path!);
                }
                catch (McpException ex) { throw new McpException($"The list '{name}' of {other.App} ({other.Path}): {ex.Message} Nothing was saved in either app.", ex); }
            }
        }
        // Nothing to save: no job, backup or log line.
        if (same && updatedOther is null) return new(name, items.Count, stamp, null, missing.Count > 0 ? missing : null, format, otherResult);

        if (!same) JobStore.RefuseHeldOpen(path);

        var held = new List<(string Path, BackupEntry? Before)>();
        void Hold(string file, byte[] old, ServiceListDocument list)
        {
            held.Add((file, jobs.EntryOf(job, file)));
            jobs.Backup(job, file, old);
            jobs.RecordWritten(job, file, list.ToJson());
        }
        string saved = stamp;
        try
        {
            if (!same) Hold(path, original, updated);
            if (updatedOther is not null) Hold(other.Path!, other.Bytes!, updatedOther);
            if (!same)
            {
                jobs.BeforeReplace?.Invoke(path);
                saved = updated.SaveIfUnchanged(path, stamp);
            }
        }
        catch (Exception ex)
        {
            foreach (var (file, before) in held) jobs.TakeOut(job, file, before);
            if (ex is ServiceListChangedException)
                throw new McpException($"The list '{name}' changed while it was being saved, so it was not saved. Read the list again with service_list_get.");
            throw;
        }
        if (updatedOther is not null)
        {
            if (same) format = $"The list is already like this in {root.App}; only {other.App} was behind.";
            // From here the first list may be saved, so whatever goes wrong is told in the answer, not as a refusal.
            try
            {
                jobs.BeforeReplace?.Invoke(other.Path!);
                otherResult = otherResult with { Saved = true, Stamp = updatedOther.SaveIfUnchanged(other.Path!, otherStamp), Reason = null };
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                jobs.TakeOut(job, other.Path!, held[^1].Before);
                otherResult = new(other.App, false, other.Path, null,
                    (ex is ServiceListChangedException ? "It was changed by another program while the lists were being saved, so it was not written and is as that program left it."
                        : $"It could not be written ({ex.GetType().Name}: {ex.Message}); it is as it was.") +
                    $" The list of {root.App} is {(same ? "as asked already" : "saved")}. Call service_list_get again, show the operator the rows that differ and save again.");
            }
        }

        string? note = string.Join(" ", new[] { format, RunningNote(RunningApps()) }.OfType<string>()) is { Length: > 0 } both ? both : null;
        return new(name, items.Count, saved, same && !otherResult.Saved ? null : job, missing.Count > 0 ? missing : null, note, otherResult);
    }

    // The other app's list is written over only as service_list_get showed it. One that was there then and is not now is a change too.
    private static void RefuseUnseen(OtherList other, string name, string? otherStamp)
    {
        const string again = "Nothing was saved in either app. Call service_list_get again and show the operator the rows that differ.";
        const string skip = "Only when the operator says to leave the other app's list alone, give otherApp \"skip\".";
        if (other.Unreadable) throw new McpException($"{other.Reason} Nothing was saved in either app. The operator opens and saves the list in {other.App} first. {skip}");
        if (other.Document is null)
        {
            if (!string.IsNullOrWhiteSpace(otherStamp)) throw new McpException($"otherStamp was given, but there is no such list now: {other.Reason} {again}");
        }
        else if (string.IsNullOrWhiteSpace(otherStamp))
            throw new McpException($"{other.App} has the list '{name}' too ({other.Path}), and its rows are replaced with this save: give otherStamp, the stamp of otherApp in service_list_get. {again} {skip}");
        // (the file as well: it may have changed between the reading and the hold)
        else if (ServiceListDocument.Stamp(other.Bytes!) != otherStamp || ServiceListDocument.Stamp(DataRoot.ReadShared(other.Path!)) != otherStamp)
            throw new McpException($"The list '{name}' of {other.App} ({other.Path}) changed after it was read (otherStamp differs). {again}");
    }

    /// <summary>What makes two rows of two lists the same item: a file's path in any letter case, and the words of a typed notice, which are
    /// in no file (its title is only their first line). Not the format: each app's list has its own for a row.</summary>
    internal static bool SameItem(ServiceListEntry a, ServiceListEntry b) =>
        (a.ItemId, a.Folder, a.Text?.Replace("\r\n", "\n")) == (b.ItemId, b.Folder, b.Text?.Replace("\r\n", "\n")) &&
        a.Title.Equals(b.Title, a.Text is null && KindOf(a) is LegacyListItemKind.PowerPoint or LegacyListItemKind.TextFile or LegacyListItemKind.Media or LegacyListItemKind.InfoScreen or LegacyListItemKind.WordDocument
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static LegacyListItemKind KindOf(ServiceListEntry row) => LegacyListReference.Parse(row.ItemId, row.Title).Kind;

    // Each row of the new list with the other list's own row of the same item: each of those once, the first one first.
    private static List<(int From, int To)> Pairs(IReadOnlyList<ServiceListEntry> there, IReadOnlyList<ServiceListEntry> items)
    {
        var taken = new List<(int From, int To)>();
        for (int i = 0; i < items.Count; i++)
            if (Enumerable.Range(0, there.Count).FirstOrDefault(n => SameItem(there[n], items[i]) && taken.All(k => k.From != n), -1) is >= 0 and var own) taken.Add((own, i));
        return taken;
    }

    /// <summary>The rows of the other app's list after the save: its own row, format and unknown fields with it, where it has the same item
    /// (Taken: its index there and in the new list), and the media options this save gives laid on it. A row it does not have comes as the
    /// server writes a new one for that list: without the format it has in this app's list, but with the text of a typed notice, which is
    /// nowhere else, and with a media row's own volume, repeat and mute.</summary>
    private static (List<ServiceListEntry> Rows, List<(int From, int To)> Taken) OtherRows(DataRoot other, ServiceListDocument there, List<ServiceListEntry> items, IReadOnlyList<ListRowInput> given)
    {
        var taken = Pairs(there.Items, items);
        var list = ItemMediaOptions.Read(there.FormatData);
        var rows = items.Select((item, i) =>
        {
            var own = taken.Where(k => k.To == i).Select(k => there.Items[k.From]).FirstOrDefault();
            var options = given[i];
            if (own is null && options.Keep is not null && KindOf(item) == LegacyListItemKind.Media)
            {
                var row = ItemMediaOptions.Read(item.FormatData);
                options = new(Volume: row.Volume, Repeat: row.Flags is int r ? (r & 2) != 0 : null, Mute: row.Flags is int m ? (m & 1) != 0 : null);
            }
            string format = MediaFormat(other, options, list, own?.FormatData ?? "");
            return own is null ? new(item.ItemId, item.Title, item.Folder, format) { Text = item.Text } : format == own.FormatData ? own : own with { FormatData = format };
        }).ToList();
        return (rows, taken);
    }

    /// <summary>The media rows both lists have that do not play with the same volume, repeat and mute; null when there are none. A value
    /// neither the row nor its list gives is a setting of Axicultus this server does not read: named only against a row's own option.</summary>
    internal static List<MediaRowDifference>? MediaDifferences(DataRoot root, ServiceListDocument here, DataRoot otherRoot, ServiceListDocument there)
    {
        var found = new List<MediaRowDifference>();
        foreach (var (from, to) in Pairs(there.Items, here.Items).Where(k => KindOf(here.Items[k.To]) == LegacyListItemKind.Media))
        {
            var differs = Playback(root, here, to).Zip(Playback(otherRoot, there, from))
                .Where(p => p.First.Value != p.Second.Value && (p.First.Value is not null || p.Second.Own) && (p.Second.Value is not null || p.First.Own))
                .Select(p => $"{p.First.Name} {p.First.Value ?? "the app's own setting"} here, {p.Second.Value ?? "the app's own setting"} in {otherRoot.App}").ToList();
            if (differs.Count > 0) found.Add(new(to, from, here.Items[to].Title, differs));
        }
        return found.Count > 0 ? found : null;
    }

    // What a media row plays with. Axicultus takes nothing from the list for a row with any option of its own; Axicultuss takes each one the row
    // does not have, and its defaults for a list without them are fixed (ListDefaultFormat).
    private static (string Name, string? Value, bool Own)[] Playback(DataRoot root, ServiceListDocument document, int index)
    {
        bool wpf = root.App == DataRoot.Wpf;
        var row = ItemMediaOptions.Read(document.Items[index].FormatData);
        var list = wpf && row != new ItemMediaOptions() ? new() : ItemMediaOptions.Read(document.FormatData);
        int? volume = row.Volume ?? list.Volume ?? (wpf ? null : 50), flags = row.Flags ?? list.Flags ?? (wpf ? null : 0);
        string? Flag(int bit) => flags is int all ? (all & bit) != 0 ? "true" : "false" : null;
        return [("volume", volume?.ToString(System.Globalization.CultureInfo.InvariantCulture), row.Volume is not null),
            ("repeat", Flag(2), row.Flags is not null), ("mute", Flag(1), row.Flags is not null)];
    }

    // A song or passage that is new in the other app's list (also a row kept here) must be the same one there; a row taken from that list
    // is its own. A row is held against what it is in this app; against its own title and folder where this app has no such song.
    private static void RefuseAnotherMeaning(DataRoot root, DataRoot other, List<ServiceListEntry> items, List<(int From, int To)> taken)
    {
        string songs = root.SongDatabase(), otherSongs = other.SongDatabase();
        var bible = new BibleRepository();
        var bibles = new Lazy<HashSet<string>>(() => bible.GetVersions(other.Path).Select(v => v.FileName).ToHashSet(StringComparer.OrdinalIgnoreCase));
        var problems = new List<string>();
        for (int i = 0; i < items.Count; i++)
        {
            if (taken.Any(k => k.To == i)) continue;
            var reference = LegacyListReference.Parse(items[i].ItemId, items[i].Title);
            string row = $"Row {i} ('{items[i].Title}')";
            if (reference.Kind == LegacyListItemKind.DatabaseSong && !songs.Equals(otherSongs, StringComparison.OrdinalIgnoreCase))
            {
                var here = reference.SongId is int own ? Song(songs, own) ?? (items[i].Title, items[i].Folder) : default;
                var there = reference.SongId is int id ? Song(otherSongs, id) : null;
                if (there is null) problems.Add($"{row}: there is no song {reference.Id} in {otherSongs}.");
                else if (there != here) problems.Add($"{row}: song {reference.Id} is '{here.Title}' ({here.Folder}) here and '{there.Value.Title}' ({there.Value.Folder}) in {otherSongs}.");
            }
            else if (reference.Kind == LegacyListItemKind.BiblePassage)
            {
                if (!BibleSelectionId.TryParse(reference.Id, out var passage)) problems.Add($"{row}: '{items[i].ItemId}' cannot be read as a passage, so it cannot be compared.");
                else if (new[] { passage.Region1FileName, passage.Region2FileName }.FirstOrDefault(f => f.Length > 0 && !bibles.Value.Contains(f)) is { } missing)
                    problems.Add($"{row}: the Bible {missing} is not among those of {other.App} ({other.Path}).");
                else
                {
                    string here = bible.ExpandSelection(root.Path, reference.Id), there = bible.ExpandSelection(other.Path, reference.Id);
                    if (there.Length == 0 || here.Length > 0 && here != there) problems.Add($"{row}: its verses are not the same in the Bible of {other.App} ({other.Path}).");
                }
            }
        }
        if (problems.Count > 0)
            throw new McpException($"These rows would not be the same in {other.App}: {string.Join(" ", problems)} Nothing was saved in either app. Tell the operator; " +
                                   "only when the operator says to leave the other app's list alone, give otherApp \"skip\".");
    }

    // The title and folder name of a song that is in a folder; null when the database has none.
    private static (string Title, string Folder)? Song(string database, int id)
    {
        if (!File.Exists(database)) return null;
        using var connection = SqliteReadOnly.Open(database);
        using var command = connection.CreateCommand();
        command.CommandText = "select s.TITLE_1, f.Name from SONG s left join FOLDER f on f.FolderNo = s.FOLDERNO where s.SONGID = @id and s.FOLDERNO > 0";
        command.Parameters.AddWithValue("@id", id);
        using var reader = command.ExecuteReader();
        return reader.Read() ? (reader.GetValue(0) as string ?? "", reader.GetValue(1) as string ?? "") : null;
    }

    private static ServiceListEntry NewRow(DataRoot root, JobStore jobs, ListRowInput row, int index, ServiceListDocument document)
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
                if (JobStore.IsUnder(full, jobs.McpFolder) || JobStore.InServerFolder(full))
                    throw new McpException($"Row {index}: '{file}' is in a server's own folder (Admin\\Mcp: backups, downloads, scores); such a file cannot go into a list.");
                if (JobStore.LinkProblem(full) is { } link) throw new McpException($"Row {index}: '{file}' {link}; such a file cannot go into a list.");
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
                if (row.Kind == "media")
                {
                    if (row.Volume is < 0 or > 100) throw new McpException($"Row {index}: volume is 0 to 100 (got {row.Volume}).");
                    return new("M1", full, "", MediaFormat(root, row, ItemMediaOptions.Read(document.FormatData)));
                }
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
                var song = Song(database, id) ?? throw new McpException($"Row {index}: there is no song {id} in {database}.");
                return new("D" + id.ToString(System.Globalization.CultureInfo.InvariantCulture), song.Title, song.Folder, "");
            }
            default:
                throw new McpException($"Row {index}: give keep, or kind powerpoint, text, bible, song or media (got '{row.Kind}').");
        }
    }

    /// <summary>The list's playback flags (1 mute, 2 repeat, 4 widescreen). A list the app saved has them; without them
    /// Axicultus plays a row widescreen and Axicultuss does not.</summary>
    internal static int ListFlags(DataRoot root, ItemMediaOptions list) => list.Flags ?? (root.App == DataRoot.Wpf ? 4 : 0);

    // The given options as the apps write them, laid over the list's own volume, balance, flags and monitor: a row with any
    // option of its own takes none of the list's in Axicultus, and one field holds every flag in both apps. No option: empty,
    // and the row follows the list. Own: the format of a row that is there already; its media options, if it has any, are laid
    // over instead of the list's, and the rest of it stays.
    private static string MediaFormat(DataRoot root, ListRowInput row, ItemMediaOptions list, string own = "")
    {
        if (row.Volume is null && row.Repeat is null && row.Mute is null) return own;
        var before = ItemMediaOptions.Read(own);
        bool none = before == new ItemMediaOptions();
        var under = none ? new(Volume: list.Volume, Balance: list.Balance, Flags: list.Flags, Monitor: list.Monitor) : before;
        int? flags = under.Flags;
        if (row.Repeat is not null || row.Mute is not null)
        {
            int all = ListFlags(root, none || root.App == DataRoot.Wpf || under.Flags is not null ? under : list); // (Axicultuss takes a missing one from the list)
            int Bit(bool? given, int bit) => given switch { true => bit, false => 0, null => all & bit };
            flags = (all & ~3) | Bit(row.Mute, 1) | Bit(row.Repeat, 2);
        }
        var after = under with { Volume = row.Volume ?? under.Volume, Flags = flags };
        return after == before ? own : after.ApplyTo(own);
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
