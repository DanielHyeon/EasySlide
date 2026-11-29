using System;
using System.IO;
using System.Text.Json;
using System.Threading;

namespace Axicultus.Atem;

public enum AtemMode
{
    NotUsed,
    Usb,
    Network,
}

/// <summary>How an app reaches its ATEM, kept in <c>atem.json</c> in the app's settings folder.</summary>
public sealed record AtemSettings(AtemMode Mode = AtemMode.NotUsed, string Address = "")
{
    public const string FileName = "atem.json";

    private static readonly JsonDocumentOptions Lenient = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>
    /// The folder's settings. A missing or damaged file, or a field of the wrong type, reads as the default per field.
    /// Any text encoding Notepad saves is read; a file another program holds is tried again briefly.
    /// </summary>
    public static AtemSettings Read(string folder)
    {
        string path = Path.Combine(folder, FileName);
        if (!File.Exists(path)) return new(); // (the usual start, without an exception; one removed meanwhile is caught below)
        try
        {
            using var file = JsonDocument.Parse(ReadText(path), Lenient);
            if (file.RootElement.ValueKind != JsonValueKind.Object) return new();
            var mode = Text(file.RootElement, "mode")?.Trim().ToLowerInvariant() switch
            {
                "usb" => AtemMode.Usb,
                "network" => AtemMode.Network,
                _ => AtemMode.NotUsed,
            };
            return new(mode, Text(file.RootElement, "address")?.Trim() ?? "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    /// <summary>
    /// Replaces the file in one step (a temp file moved over it). False when it could not be saved (the folder cannot
    /// be written, or another program holds the file); the old file is then left as it was.
    /// </summary>
    public bool Write(string folder)
    {
        string? temp = null;
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, FileName);
            temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new { mode = JsonNamingPolicy.CamelCase.ConvertName(Mode.ToString()), address = Address }));
            File.Move(temp, path, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        finally
        {
            try { if (temp is not null) File.Delete(temp); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string ReadText(string path)
    {
        for (int tries = 1; ; tries++)
        {
            try { return File.ReadAllText(path); }
            catch (IOException e) when (e is not (FileNotFoundException or DirectoryNotFoundException) && tries < 5) { Thread.Sleep(50); }
        }
    }

    /// <summary>
    /// The connection these settings name, not started; null for <see cref="AtemMode.NotUsed"/>. A network connection
    /// never falls back to USB.
    /// </summary>
    public IAtemConnection? CreateConnection() => Mode switch
    {
        AtemMode.Usb => new UsbAtemConnection(),
        AtemMode.Network => new NetworkAtemConnection(Address),
        _ => null,
    };

    private static string? Text(JsonElement file, string name)
    {
        if (!file.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        try { return value.GetString(); }
        catch (InvalidOperationException) { return null; } // (valid JSON, but a lone surrogate escape: no .NET string)
    }
}
