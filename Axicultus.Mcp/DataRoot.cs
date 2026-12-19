using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>The working folder both apps share, and the server's own files under it (Admin\Mcp).
/// <paramref name="machineSettings"/>: the folder was not given with --data-root, so what its settings file leaves open
/// may come from this PC's Axicultuss settings. With --data-root only that folder's settings count, so a rehearsal copy
/// never points at the real library folders.</summary>
public sealed class DataRoot(string path, bool machineSettings = false)
{
    public string Path { get; } = System.IO.Path.GetFullPath(path);
    public bool MachineSettings { get; } = machineSettings;

    /// <summary>The most an HWP section, an HWPX entry or a pptx part may inflate to.</summary>
    public const long InflateLimit = 64L * 1024 * 1024;

    public string ListsFolder => System.IO.Path.Combine(Path, "Admin", "WorshipLists", "Json");
    public string SettingsFile => System.IO.Path.Combine(Path, "Admin", "Mcp", "service-prep.json");
    public string RecipesFolder => System.IO.Path.Combine(Path, "Admin", "Mcp", "recipes");

    /// <summary>
    /// The folder from <c>--data-root</c>; otherwise the one Axicultuss saved, read the way it reads it (Gf.InitAxicultusDir
    /// through RegUtil): the settings file (AXICULTUSS_SETTINGS_FILE or %APPDATA%\Axicultuss\settings.json), "config" /
    /// "root_directory"; with no settings file, the registry the app imports it from; otherwise the app's default folder.
    /// </summary>
    public static string Resolve(string[] args)
    {
        if (DataRootArgument(args) is { } given) return given;
        string? saved = AppSetting("config", "root_directory");
        return string.IsNullOrEmpty(saved) ? ProductStorage.WinFormsWorkingDirectory(@"C:\") : saved;
    }

    /// <summary>The folder of <c>--data-root &lt;folder&gt;</c> or <c>--data-root=&lt;folder&gt;</c>, or null when the option is
    /// not given. Anything else (another argument, a missing folder, the option twice) is an ArgumentException: a mistyped
    /// option must not quietly serve the real working folder.</summary>
    public static string? DataRootArgument(string[] args)
    {
        const string option = "--data-root";
        string? folder = null;
        for (int i = 0; i < args.Length; i++)
        {
            string value;
            if (args[i] == option)
                value = i + 1 < args.Length ? args[++i] : "";
            else if (args[i].StartsWith(option + "=", StringComparison.Ordinal))
                value = args[i][(option.Length + 1)..];
            else
                throw new ArgumentException($"Unknown argument '{args[i]}'. The only argument is {option} <folder> (or {option}=<folder>).");
            if (folder is not null) throw new ArgumentException($"{option} is given more than once.");
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"{option} needs a folder.");
            folder = value;
        }
        return folder;
    }

    /// <summary>A string setting of Axicultuss, read as RegUtil reads it: its settings file, or with no settings file the
    /// registry it imports from. Null when it is not set.</summary>
    public static string? AppSetting(string section, string name)
    {
        string settings = Environment.GetEnvironmentVariable("AXICULTUSS_SETTINGS_FILE") ?? System.IO.Path.Combine(
            ProductStorage.WinFormsProfileDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)), "settings.json");
        return File.Exists(settings) ? FromSettingsFile(settings, section, name) : FromRegistry(section, name);
    }

    internal static string? FromSettingsFile(string file, string section, string name)
    {
        var entry = JsonNode.Parse(ReadJson(file), new JsonNodeOptions { PropertyNameCaseInsensitive = true })?[section]?[name];
        string? value = entry?["value"] is JsonValue v && v.TryGetValue(out string? text) ? text : null;
        return entry?["kind"]?.GetValue<string>() == "ExpandString" && value is not null ? Environment.ExpandEnvironmentVariables(value) : value;
    }

    // Same order as RegistryProfileUpgrade.Read: Axicultuss, then Axicultus and EasiSlides unless an import marker says not to.
    private static string? FromRegistry(string section, string name)
    {
        if (!OperatingSystem.IsWindows()) return null;
        foreach (var (key, stopMarker) in new[] { (@"Software\Axicultuss", "SettingsProfileImportedV2"), (@"Software\Axicultus", "LegacyProfileImported"), (@"Software\EasiSlides", "") })
        {
            using var root = Registry.CurrentUser.OpenSubKey(key);
            using var values = root?.OpenSubKey(section);
            if (values?.GetValue(name) is string value) return value;
            if (stopMarker.Length > 0 && root?.GetValue(stopMarker) is 1) return null;
        }
        return null;
    }

    /// <summary>A list or recipe name as the agent gives it: a plain file name, nothing that climbs out of its folder.</summary>
    public static string CheckName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || name is "." or "..")
            throw new McpException($"'{name}' is not a list name (a file name without folder, as service_lists gives it).");
        return name;
    }

    /// <summary>A file the agent names: a full path on a local drive letter with one of the given extensions. Network paths
    /// (\\server\share), device paths (\\?\, \\.\) and network drives are refused before anything touches the path, so a
    /// path cannot make this PC open a connection elsewhere.</summary>
    public static string CheckFile(string path, params string[] extensions)
    {
        CheckLocalPath(path);
        if (!extensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
            throw new McpException($"'{path}' is not a {string.Join(" or ", extensions)} file.");
        if (!File.Exists(path)) throw new McpException($"There is no file '{path}'.");
        return path;
    }

    public static void CheckLocalPath(string path)
    {
        if (LocalPathProblem(path) is { } problem) throw new McpException(problem);
    }

    /// <summary>Why a path is not a full path on this PC's own drives, or null when it is: first a check of the text alone
    /// (no file-system call), then the type of the drive letter.</summary>
    public static string? LocalPathProblem(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "No path given.";
        if (path.Length >= 2 && path[0] is ('\\' or '/') && path[1] is ('\\' or '/'))
            return $"'{path}' is a network or device path; only a full path on this PC's drives (C:\\…) is read.";
        if (path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] is not ('\\' or '/'))
            return $"'{path}' is not a full path on a drive of this PC (C:\\…).";
        if (path.IndexOf(':', 2) >= 0) return $"'{path}' names an alternate data stream; give a plain file path.";
        if (new DriveInfo(path[..1]).DriveType == DriveType.Network) return $"'{path}' is on a network drive; only this PC's own drives are read.";
        return null;
    }

    /// <summary>All of <paramref name="source"/> (an inflating stream), refused when it grows past <see cref="InflateLimit"/>.
    /// The data is counted as it comes, not allocated first.</summary>
    public static byte[] ReadCapped(Stream source, string what)
    {
        using var copy = new MemoryStream();
        Drain(source, what, copy);
        return copy.ToArray();
    }

    /// <summary>Reads <paramref name="source"/> to its end into <paramref name="destination"/> (Stream.Null only counts).</summary>
    public static void Drain(Stream source, string what, Stream destination)
    {
        var buffer = new byte[81920];
        long total = 0;
        for (int read; (read = source.Read(buffer)) > 0;)
        {
            total += read;
            if (total > InflateLimit) throw new InvalidDataException($"{what} inflates to more than {InflateLimit / (1024 * 1024)} MB; the file is refused.");
            destination.Write(buffer, 0, read);
        }
    }

    /// <summary>The whole file, opened so that an app writing it at the same time is not blocked.</summary>
    public static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>A JSON file's bytes without a UTF-8 BOM (Notepad may write one; the JSON reader does not take it).</summary>
    public static byte[] ReadJson(string path)
    {
        byte[] bytes = ReadShared(path);
        return bytes is [0xEF, 0xBB, 0xBF, ..] ? bytes[3..] : bytes;
    }

    /// <summary>Admin\Mcp\service-prep.json, or null when there is none (package 1 only reads it; nothing creates it).</summary>
    public McpSettings? ReadSettings()
    {
        if (!File.Exists(SettingsFile)) return null;
        try { return JsonSerializer.Deserialize<McpSettings>(ReadJson(SettingsFile), McpSettings.Options); }
        catch (JsonException ex) { throw new McpException($"The settings file {SettingsFile} is not valid JSON: {ex.Message}"); }
    }

}

/// <summary>Admin\Mcp\service-prep.json (names case-insensitive): the hymn folder (<see cref="Library.HymnFolderName"/>, searched by number
/// and title), the song folder (<see cref="Library.SongFolderName"/>, by title only), the Bible version (name or file), how long backups stay,
/// and where the server's PowerPoint runs (powerPointDesktop: "private", the default, or "normal" for a PC where the private desktop misbehaves).</summary>
public sealed record McpSettings(string? HymnFolder, string? SongFolder, string? BibleVersion, int? BackupDays, string? PowerPointDesktop = null)
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
}
