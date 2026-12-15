using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;
using System.Xml.Linq;

namespace Axicultus.Module;

public sealed record ServiceListEntry(string ItemId, string Title, string Folder,
    [property: JsonConverter(typeof(ListEntryFormatJsonConverter))] string FormatData)
{
    // Optional fields (version 2 stays: older readers ignore them). An app that rewrites an entry it read keeps them.

    /// <summary>The text of a row that has no file behind it (a typed notice). Null for every other row.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Text { get; init; }

    /// <summary>The row's own format while the operator has switched it off. FormatData is then empty, as FrmMain
    /// keeps a switched-off row; a reader that sets FormatData again ignores this.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    [JsonConverter(typeof(ListEntryFormatJsonConverter))]
    public string? DisabledFormatData { get; init; }

    /// <summary>Fields written by a newer version, kept as they are.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extensions { get; init; }
}

/// <summary>The list file changed on disk after it was read: it is not written over.</summary>
public sealed class ServiceListChangedException(string path)
    : IOException($"The list {Path.GetFileNameWithoutExtension(path)} was changed by another program after it was opened.");

/// <summary>Shared on-disk contract for .esw and .esp. Item order, reference spelling and formatting are significant.</summary>
public sealed record ServiceListDocument(int Version, string? SystemId,
    [property: JsonConverter(typeof(ListFormatJsonConverter))] string? FormatData, string? Notes,
    IReadOnlyList<ServiceListEntry> Items)
{
    public const int CurrentVersion = 2;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyText { get; init; }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    public static bool IsListPath(string path) =>
        Path.GetExtension(path).Equals(".esw", StringComparison.OrdinalIgnoreCase) ||
        Path.GetExtension(path).Equals(".esp", StringComparison.OrdinalIgnoreCase) ||
        Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase);

    public static ServiceListDocument ReadJson(string text)
    {
        var document = JsonSerializer.Deserialize<ServiceListDocument>(text, Options);
        if (document is not { Version: 1 or CurrentVersion, Items: not null } ||
            document.Items.Any(i => i is not { ItemId: not null, Title: not null, Folder: not null, FormatData: not null }))
            throw new InvalidDataException("Unsupported or incomplete service list.");
        return document;
    }

    public static ServiceListDocument ReadXml(string text)
    {
        var root = XDocument.Parse(text).Root;
        if (root is null || !ProductStorage.IsDocumentRoot(root.Name.LocalName) ||
            root.Element("ListItem") is not { } list)
            throw new InvalidDataException("Missing service list header.");
        var header = list.Element("ListHeader");
        return new(1, (string?)header?.Element("SystemID"), (string?)header?.Element("FormatData"),
            (string?)header?.Element("Notes"), list.Elements("Item").Select(i => new ServiceListEntry(
                (string?)i.Element("ItemID") ?? "", (string?)i.Element("Title1") ?? "",
                (string?)i.Element("Folder") ?? "", (string?)i.Element("FormatData") ?? "")).ToArray());
    }

    public static ServiceListDocument Read(string text) =>
        text.AsSpan().TrimStart().StartsWith("{") ? ReadJson(text) : ReadXml(text);

    // Per-source receipts keep deletions and renames in the new app independent of the older installation.
    public static string WorkingDirectory(string legacyDirectory, string extension)
    {
        if (extension is not (".esw" or ".esp")) throw new ArgumentException("Invalid list extension.", nameof(extension));
        string directory = Path.Combine(legacyDirectory, "Json");
        string receipts = Path.Combine(directory, ".imported");
        Directory.CreateDirectory(receipts);
        foreach (string source in Directory.EnumerateFiles(legacyDirectory, "*" + extension))
        {
            string receipt = Path.Combine(receipts, Path.GetFileName(source));
            if (File.Exists(receipt)) continue;
            string destination = Path.Combine(directory, Path.GetFileNameWithoutExtension(source) + ".json");
            try
            {
                if (!File.Exists(destination))
                {
                    string original = File.ReadAllText(source);
                    var start = original.AsSpan().TrimStart();
                    var document = start.StartsWith("<") || start.StartsWith("{") ? Read(original)
                        : new ServiceListDocument(CurrentVersion, null, null, null, []) { LegacyText = original };
                    document.SaveNew(destination);
                }
                using var marker = File.Open(receipt, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException or JsonException)
            {
                System.Diagnostics.Trace.WriteLine($"Cannot import service list {source}: {ex.Message}");
            }
        }
        return directory;
    }

    /// <summary>Writes the file (a damaged or newer one is left alone: InvalidDataException). Returns the stamp of what was written.</summary>
    public string Save(string path) => Write(path, overwrite: true);

    /// <summary>Writes a new file; an existing file of that name is never replaced (IOException).</summary>
    public string SaveNew(string path) => Write(path, overwrite: false);

    /// <summary>
    /// Writes over the file only when it is still as it was read (<paramref name="expectedStamp"/>, null for a file
    /// that did not exist); otherwise throws <see cref="ServiceListChangedException"/>. Returns the stamp of the file written.
    /// </summary>
    public string SaveIfUnchanged(string path, string? expectedStamp) => Write(path, overwrite: true, expectedStamp, check: true);

    /// <summary>A stamp of the file's bytes (null when there is no file), to tell whether it changed since it was read.</summary>
    public static string? Stamp(string path)
    {
        try { return Stamp(File.ReadAllBytes(path)); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    public static string Stamp(byte[] bytes) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));

    /// <summary>The bytes the saving methods write for this document.</summary>
    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this with { Version = CurrentVersion }, Options);

    private string Write(string path, bool overwrite, string? expectedStamp = null, bool check = false)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if (File.Exists(path) && overwrite)
                ReadJson(File.ReadAllText(path)); // Leave damaged or newer documents available for recovery.
            byte[] bytes = ToJson();
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            // shortcut: another program can still write between this check and the move; the window is a few milliseconds.
            if (check && Stamp(path) != expectedStamp) throw new ServiceListChangedException(path);
            File.Move(temp, path, overwrite);
            return Stamp(bytes);
        }
        finally { File.Delete(temp); }
    }
}
