using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace Axicultus.Wpf.Captions;

/// <summary>The caption settings files (caption-style.json, obs.json) read item by item (a048 design 12).</summary>
internal static class SettingsJson
{
    /// <summary>
    /// The file's text as read makes it (JsonException: it is no settings). Another program may hold the file for a moment or
    /// be writing it in place (a backup, a virus scanner, a synchronizer), so it is tried again, 50 ms apart. A file that stays
    /// broken is read once more with every writer shut out: an IOException then says that one is still at it, and only a
    /// JsonException or an ArgumentException (a name twice) that the file is broken.
    /// </summary>
    internal static T ReadFile<T>(string path, int tries, Func<string, T> read)
    {
        for (int at = 1; ; at++)
        {
            bool last = at > tries;
            try
            {
                using var file = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, (last ? FileShare.Read : FileShare.ReadWrite) | FileShare.Delete));
                return read(file.ReadToEnd());
            }
            catch (IOException) when (at < tries) { }
            catch (Exception error) when (!last && error is JsonException or ArgumentException) { }
            if (at < tries) Thread.Sleep(50);
        }
    }

    /// <summary>Copies a file that cannot be used beside it, for the next save replaces it. The copy's path, or null when none could be made.</summary>
    internal static string? KeepRejected(string path)
    {
        try
        {
            string kept = Path.ChangeExtension(path, $".invalid-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            File.Copy(path, kept, overwrite: true);
            return kept;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException) { return null; }
    }

    /// <summary>
    /// The file's object as a <typeparamref name="T"/>, each item that cannot be read as T has it (null for a value,
    /// the wrong type, a number out of its type's range) left out, so that item takes its default and the others keep
    /// the file's values. An item named twice is its last value (design 15). Null when the file holds no object; a file
    /// that is not JSON throws <see cref="JsonException"/>.
    /// </summary>
    internal static T? Read<T>(string json) where T : class
    {
        using var file = JsonDocument.Parse(json);
        if (file.RootElement.ValueKind != JsonValueKind.Object) return null;
        var items = new Dictionary<string, string>();
        foreach (var item in file.RootElement.EnumerateObject()) items[item.Name] = item.Value.GetRawText();
        return JsonSerializer.Deserialize<T>(Object(items.Where(item => Readable<T>(Object([item])))));
    }

    private static string Object(IEnumerable<KeyValuePair<string, string>> items) =>
        "{" + string.Join(",", items.Select(item => JsonSerializer.Serialize(item.Key) + ":" + item.Value)) + "}";

    private static bool Readable<T>(string json)
    {
        try { JsonSerializer.Deserialize<T>(json); return true; }
        catch (JsonException) { return false; }
    }
}
