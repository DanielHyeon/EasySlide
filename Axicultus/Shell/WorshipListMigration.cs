using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axicultus.Module;

namespace Axicultus.Wpf.Shell;

/// <summary>
/// Moves the lists older builds kept in the profile folder (%APPDATA%\Axicultus\WorshipLists, their own format) into
/// the shared list folder once. A name the shared folder already has stays as it is there (Axicultuss is the app in
/// main use) and the profile copy comes in as "name (WPF)". The originals go to Migrated\, never deleted. A receipt
/// per file (Migrated\.receipts) makes a run that stopped halfway finish without a second copy; a file that cannot be
/// read stays where it is and is tried again at the next start.
/// </summary>
internal static class WorshipListMigration
{
    private sealed record SavedSession(WorshipListItemDto[]? Items,
        [property: JsonConverter(typeof(ListFormatJsonConverter))] string? Format);

    public static void Run(string ownDirectory, string? notesDirectory, string sharedDirectory, Func<string?> systemId)
    {
        Move(ownDirectory, notesDirectory, sharedDirectory, systemId);
        Move(Path.Combine(ownDirectory, "Trash"), null, Path.Combine(sharedDirectory, "Trash"), systemId);
    }

    private static void Move(string source, string? notesDirectory, string target, Func<string?> systemId)
    {
        string[] files;
        try { files = Directory.Exists(source) ? Directory.GetFiles(source, "*.json") : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Trace.WriteLine($"Cannot list the worship lists in {source}: {ex.Message}");
            return;
        }

        foreach (var file in files)
        {
            try { MoveOne(file, notesDirectory, target, systemId); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException)
            {
                Trace.WriteLine($"Cannot move the worship list {file}: {ex.Message}");
            }
        }
    }

    private static void MoveOne(string file, string? notesDirectory, string target, Func<string?> systemId)
    {
        var name = Path.GetFileNameWithoutExtension(file);
        var migrated = Path.Combine(Path.GetDirectoryName(file)!, "Migrated");
        var receipt = Path.Combine(migrated, ".receipts", Path.GetFileName(file));
        var bytes = File.ReadAllBytes(file);
        var stamp = ServiceListDocument.Stamp(bytes);
        var done = File.Exists(receipt) && File.ReadAllLines(receipt) is [var read, var written] && read == stamp ? written : null;
        if (done is null || !File.Exists(Path.Combine(target, done)))
        {
            var document = Convert(bytes, name, notesDirectory, systemId); // a file that cannot be read stays where it is
            Directory.CreateDirectory(target);
            bool Taken(string candidate) => File.Exists(Path.Combine(target, candidate + ".json"));
            var listName = done is not null && !Taken(Path.GetFileNameWithoutExtension(done)) ? Path.GetFileNameWithoutExtension(done)
                : Taken(name) ? WorshipListStore.FreeCopyName(name, Taken) : name;
            // The receipt first: a run that stops after the copy is written finds it and does not write a second one.
            Directory.CreateDirectory(Path.GetDirectoryName(receipt)!);
            File.WriteAllLines(receipt, [stamp, listName + ".json"]);
            document.SaveNew(Path.Combine(target, listName + ".json"));
        }

        var kept = Path.Combine(migrated, Path.GetFileName(file));
        if (File.Exists(kept)) kept = Path.Combine(migrated, $"{name}_{DateTime.Now:yyyyMMdd_HHmmss}_{Guid.NewGuid():N}.json");
        File.Move(file, kept);
    }

    private static ServiceListDocument Convert(byte[] bytes, string name, string? notesDirectory, Func<string?> systemId)
    {
        using var json = JsonDocument.Parse(bytes);
        var root = json.RootElement;
        if (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("version", out _))
            return ServiceListDocument.ReadJson(root.GetRawText()); // already the shared format

        var session = root.ValueKind == JsonValueKind.Object ? root.Deserialize<SavedSession>() : null;
        var rows = session is not null ? session.Items : root.Deserialize<WorshipListItemDto[]>();
        var notes = "";
        try { if (notesDirectory is not null) notes = new WorshipSessionNotesService(notesDirectory).GetNotes(name); }
        catch (ArgumentException) { } // a name the notes store refuses has no notes
        return new ServiceListDocument(ServiceListDocument.CurrentVersion, systemId(), session?.Format, notes,
            [.. (rows ?? []).Select(d => WorshipListEntries.ToEntry(new LiveQueueItem(d.Id, d.Title, d.Kind)
            {
                Lyrics = d.Lyrics,
                ContentPath = d.ContentPath,
                FormatData = d.FormatData,
                UseIndividualFormatting = d.UseIndividualFormatting,
            }))]);
    }
}
