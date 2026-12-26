using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>The working folder of the app the server serves, and the server's own files under it (Admin\Mcp).
/// <paramref name="machineSettings"/>: the folder was not given with --data-root, so what its settings file leaves open
/// may come from this PC's settings of that app. With --data-root only that folder's settings count, so a rehearsal copy
/// never points at the real library folders. <paramref name="app"/>: <see cref="WinForms"/> or <see cref="Wpf"/> (--app).</summary>
public sealed class DataRoot(string path, bool machineSettings = false, string app = DataRoot.WinForms)
{
    /// <summary>The two apps by their names; each keeps its own settings and its own working folder.</summary>
    public const string WinForms = "Axicultuss", Wpf = "Axicultus";

    public string Path { get; } = System.IO.Path.GetFullPath(path);
    public bool MachineSettings { get; } = machineSettings;
    public string App { get; } = app;

    /// <summary>The WPF app's settings file (another one in tests).</summary>
    internal string WpfSettingsFile { get; init; } = DefaultWpfSettingsFile;

    /// <summary>The working folder Axicultuss saved, null when it saved none (another one in tests).</summary>
    internal Func<string?> WinFormsSavedFolder { get; init; } = () => AppSetting("config", "root_directory");

    /// <summary>Where the apps' default working folders are looked for (other ones in tests).</summary>
    internal string Documents { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    internal string Drive { get; init; } = @"C:\";

    public string OtherApp => App == Wpf ? WinForms : Wpf;

    /// <summary>The working folder of the other app as that app resolves it, asked for each time (its settings may change while the
    /// server runs), or why there is none. With --data-root it is not looked for: nothing outside that folder is read. A
    /// folder off this PC's drives is not used: backup_restore could not put its files back.</summary>
    internal (DataRoot? Root, string? Reason) Other()
    {
        if (!MachineSettings) return (null, $"This server works only on the folder given with --data-root; {OtherApp} is not looked for.");
        // (a folder on the drive may be an earlier install's; which one the app will use is known when it has started)
        if (OtherApp == Wpf && !File.Exists(WpfSettingsFile))
            return (null, $"The working folder of {Wpf} is not known: it has not started on this PC yet ({WpfSettingsFile} is not there).");
        try
        {
            // (named: false: a fallback that is the WPF app's own folder is no folder of Axicultuss)
            string folder = OtherApp == WinForms ? WinFormsWorkingFolder(WinFormsSavedFolder(), Drive, named: false, WpfSettingsFile)
                : WpfWorkingFolder(WpfSettingsFile, Documents, Drive);
            if (LocalPathProblem(folder) is { } problem) return (null, $"The working folder of {OtherApp} is not used: {problem}");
            return Directory.Exists(folder) ? (new(folder, machineSettings: true, OtherApp) { WpfSettingsFile = WpfSettingsFile }, null)
                : (null, $"The working folder of {OtherApp}, {folder}, does not exist.");
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or NotSupportedException)
        {
            return (null, $"The working folder of {OtherApp} is not known: {ex.Message}");
        }
    }

    private static string DefaultWpfSettingsFile => System.IO.Path.Combine(
        ProductStorage.WpfProfileDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)), "settings.json");

    /// <summary>What the Setup recorded on this PC (a113; another file in tests).</summary>
    internal string SetupRecordFile { get; init; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AxicultusSetup", "installed.json");

    /// <summary>The folders the Setup installed the apps into: first the app of the server's own version (the helper
    /// programs beside an app change with the server; an older exe run later, -NoServer or -Downgrade leave an app and
    /// the server at two versions), then the served app's, then the other's. None with --data-root (only that folder
    /// counts then), nor where no Setup recorded any or its record cannot be read.</summary>
    public IReadOnlyList<string> InstallFolders()
    {
        if (!MachineSettings || !File.Exists(SetupRecordFile)) return [];
        try
        {
            var record = JsonNode.Parse(ReadJson(SetupRecordFile)) as JsonObject;
            var apps = record?["apps"] as JsonObject;
            long server = (record?["server"] as JsonObject)?["commitTime"] is JsonValue s && s.TryGetValue(out long at) ? at : 0;
            return [.. new[] { App, App == Wpf ? WinForms : Wpf }
                .Select(name => apps?[name] as JsonObject)
                .Select(app => (
                    Folder: app?["folder"] is JsonValue f && f.TryGetValue(out string? folder) ? folder : null,
                    Time: app?["commitTime"] is JsonValue t && t.TryGetValue(out long time) ? time : 0))
                .Where(app => !string.IsNullOrWhiteSpace(app.Folder) && System.IO.Path.IsPathFullyQualified(app.Folder))
                .OrderByDescending(app => server != 0 && app.Time == server)
                .Select(app => System.IO.Path.GetFullPath(app.Folder!))];
        }
        // (a record of another shape, as after an edit by hand, is none too)
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or NotSupportedException) { return []; }
    }

    /// <summary>The most an HWP section, an HWPX entry or a pptx part may inflate to.</summary>
    public const long InflateLimit = 64L * 1024 * 1024;

    public string ListsFolder => System.IO.Path.Combine(Path, "Admin", "WorshipLists", "Json");
    public string SettingsFile => System.IO.Path.Combine(Path, "Admin", "Mcp", "service-prep.json");
    public string RecipesFolder => System.IO.Path.Combine(Path, "Admin", "Mcp", "recipes");

    /// <summary>
    /// The folder from <c>--data-root</c>; otherwise the one the app of <c>--app</c> saved. Axicultuss (the default), read
    /// the way it reads it (Gf.InitAxicultusDir through RegUtil): the settings file (AXICULTUSS_SETTINGS_FILE or
    /// %APPDATA%\Axicultuss\settings.json), "config" / "root_directory"; with no settings file, the registry the app
    /// imports it from; otherwise the app's default folder. Axicultus: <see cref="WpfWorkingFolder"/>.
    /// </summary>
    public static string Resolve(string[] args)
    {
        var (given, named) = Parse(args);
        if (given is not null) return given;
        if (named == Wpf)
            return WpfWorkingFolder(DefaultWpfSettingsFile, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), @"C:\",
                File.Exists(DefaultWpfSettingsFile) ? null : AppSetting("config", "root_directory"));
        return WinFormsWorkingFolder(AppSetting("config", "root_directory"), @"C:\", named is not null, DefaultWpfSettingsFile);
    }

    /// <summary>Axicultuss' working folder: the one it saved, else its default on the drive (C:\Axicultuss, or the folder
    /// of an earlier install when that one is missing). Not that earlier folder when --app is not given and the WPF app
    /// is on the PC (its settings file, or its exe in that folder): C:\Axicultus is then the WPF app's own, and serving it
    /// as Axicultuss' would be a guess that changes when Axicultuss is installed.</summary>
    internal static string WinFormsWorkingFolder(string? saved, string drive, bool named, string wpfSettingsFile)
    {
        if (!string.IsNullOrEmpty(saved)) return saved;
        string usual = ProductStorage.WinFormsWorkingDirectory(drive);
        bool own = usual.Equals(ProductStorage.WinFormsProfileDirectory(drive), StringComparison.OrdinalIgnoreCase);
        if (!named && !own && (File.Exists(wpfSettingsFile) || File.Exists(System.IO.Path.Combine(usual, Wpf + ".exe"))))
            throw new ArgumentException($"{WinForms} has saved no working folder on this PC and {ProductStorage.WinFormsProfileDirectory(drive)} is not there, " +
                                        $"but {Wpf} is here. Say which app's service lists to serve: --app {Wpf} (or --app {WinForms}, or --data-root <folder>).");
        return usual;
    }

    /// <summary>The WPF app's working folder as its SettingsService gives it: General.WorkingFolder of its settings file;
    /// while that is not saved or is the default (Axicultus under Documents) and the folder on the drive (C:\Axicultus, or
    /// C:\EasiSlides) is there, that one, unless the saved default holds a song database
    /// (ApplyLegacyWorkingFolderFallback; compared as its PathsEqual: full paths, case ignored, nothing trimmed off the end). Without a settings file the app has not started yet: its first start takes
    /// over an earlier profile's file (WpfProfileUpgrade) or the working folder Axicultuss saved, when that folder is there
    /// (<paramref name="winFormsRoot"/>; LegacySettingsBootstrap), so which folder it will use is not known: refused.</summary>
    internal static string WpfWorkingFolder(string settingsFile, string documents, string drive, string? winFormsRoot = null)
    {
        string usual = ProductStorage.WorkingDirectory(documents), onDrive = ProductStorage.WorkingDirectory(drive);
        string? saved = null;
        if (File.Exists(settingsFile))
        {
            // The app does not use a file of another settings version: it starts from its defaults (SettingsService).
            var version = JsonNode.Parse(ReadJson(settingsFile), new JsonNodeOptions { PropertyNameCaseInsensitive = true })?["SchemaVersion"];
            if (version is not null && version.ToJsonString() != "1")
                throw new InvalidOperationException($"{settingsFile} has SchemaVersion {version.ToJsonString()}, which {Wpf} does not use: the app works from its defaults " +
                                                    "and writes them over this file. Start the server again after that (or give --data-root <folder>).");
            saved = WpfSetting(settingsFile, "General", "WorkingFolder");
        }
        else
        {
            string appData = System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(settingsFile))!)!;
            if (Directory.Exists(winFormsRoot) || new[] { "AxicultusNext", "EasiSlidesNext" }.Any(earlier => File.Exists(System.IO.Path.Combine(appData, earlier, "settings.json"))))
                throw new InvalidOperationException($"{Wpf} has not started on this PC yet ({settingsFile} is not there), and on its first start it takes over earlier settings, " +
                                                    $"the working folder with them. Start {Wpf} once and close it, then start the server again (or give --data-root <folder>).");
        }
        saved = string.IsNullOrWhiteSpace(saved) ? usual : saved.Trim();
        bool isUsual = System.IO.Path.GetFullPath(saved).Equals(System.IO.Path.GetFullPath(usual), StringComparison.OrdinalIgnoreCase);
        return isUsual && ProductStorage.DriveFolderReplacesDefault(usual, onDrive, File.Exists(settingsFile)) ? onDrive : saved;
    }

    /// <summary>A string of the WPF app's settings file (plain values under a section); null when it is not there.</summary>
    internal static string? WpfSetting(string file, string section, string name) =>
        JsonNode.Parse(ReadJson(file), new JsonNodeOptions { PropertyNameCaseInsensitive = true })?[section]?[name] is JsonValue v && v.TryGetValue(out string? text) ? text : null;

    /// <summary>The PowerPoint source folder chosen in the served app's options; null or empty when none is.</summary>
    public string? PowerPointSourceFolder() => App == Wpf
        ? File.Exists(WpfSettingsFile) ? WpfSetting(WpfSettingsFile, "PowerPoint", "SourceFolder") : null
        : AppSetting("options", "PowerPointSourceFolder");

    /// <summary>The served app's song database, so a song id means the same song to the server and to the app. The WPF
    /// app shows a list's songs from the database chosen in its settings (Data.AdminDatabasePath) while that file is
    /// there, else from the working folder's own (MainViewModel.ResolveSongDetailDatabasePath). With --data-root only the
    /// folder's own counts.</summary>
    public string SongDatabase()
    {
        string? chosen = App == Wpf && MachineSettings && File.Exists(WpfSettingsFile) ? WpfSetting(WpfSettingsFile, "Data", "AdminDatabasePath") : null;
        return !string.IsNullOrWhiteSpace(chosen) && System.IO.Path.IsPathFullyQualified(chosen) && File.Exists(chosen)
            ? System.IO.Path.GetFullPath(chosen) : ProductStorage.SongDatabase(Path);
    }

    /// <summary>The folder of <c>--data-root</c>, or null when the option is not given (see <see cref="Arguments"/>).</summary>
    public static string? DataRootArgument(string[] args) => Arguments(args).Folder;

    /// <summary>The server's options, each as <c>--name value</c> or <c>--name=value</c>: <c>--data-root &lt;folder&gt;</c>
    /// (Folder is null without it) and <c>--app &lt;Axicultuss|Axicultus&gt;</c> (Axicultuss without it). Anything else
    /// (another argument, a missing value, an option twice) is an ArgumentException: a mistyped option must not quietly
    /// serve the real working folder, or another app's.</summary>
    public static (string? Folder, string App) Arguments(string[] args)
    {
        var (folder, app) = Parse(args);
        return (folder, app ?? WinForms);
    }

    // (App is null when --app is not given)
    private static (string? Folder, string? App) Parse(string[] args)
    {
        const string rootOption = "--data-root", appOption = "--app";
        string? folder = null, app = null;
        for (int i = 0; i < args.Length; i++)
        {
            string option = args[i].Split('=', 2)[0];
            if (option is not (rootOption or appOption))
                throw new ArgumentException($"Unknown argument '{args[i]}'. The arguments are {rootOption} <folder> and {appOption} <{WinForms}|{Wpf}> (or {rootOption}=<folder>, {appOption}=<name>).");
            string value = args[i].Length > option.Length ? args[i][(option.Length + 1)..] : i + 1 < args.Length ? args[++i] : "";
            if ((option == appOption ? app : folder) is not null) throw new ArgumentException($"{option} is given more than once.");
            if (string.IsNullOrWhiteSpace(value) || value.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException(option == appOption ? $"{option} needs an app name ({WinForms} or {Wpf})." : $"{option} needs a folder.");
            if (option == appOption)
                app = new[] { WinForms, Wpf }.FirstOrDefault(name => name.Equals(value, StringComparison.OrdinalIgnoreCase))
                      ?? throw new ArgumentException($"'{value}' is not an app: {appOption} takes {WinForms} or {Wpf}.");
            else folder = value;
        }
        return (folder, app);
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

    /// <summary>How deep an element of a file may stand: PowerPoint and Hangul stay far below it.</summary>
    internal const int MaxDepth = 256;

    /// <summary>Refuses XML whose elements stand in each other without end: whoever loads or walks it calls itself for each level, and a full stack
    /// ends the server without a word. What is no XML is left to its reader.</summary>
    internal static void RefuseDeep(byte[] xml, string what)
    {
        if (TooDeep(xml)) throw new InvalidDataException($"{what} is nested deeper than {MaxDepth} levels, which no program writes; the file is refused.");
    }

    internal static bool TooDeep(byte[] xml)
    {
        try
        {
            using var reader = System.Xml.XmlReader.Create(new MemoryStream(xml), new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null });
            while (reader.Read())
                if (reader.Depth > MaxDepth) return true;
        }
        catch (System.Xml.XmlException) { }
        return false;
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
        using var stream = OpenShared(path);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    /// <summary>The file to read block by block, for one that may be large; shared as <see cref="ReadShared"/> does.</summary>
    public static FileStream OpenShared(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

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

    /// <summary>Whether the server offers design_draft and design_apply: only where service-prep.json has designTools as JSON
    /// true. No file, one that cannot be read and any other value ("true", 1) mean off. Read once, when the server starts;
    /// apart from <see cref="ReadSettings"/>, so a mistyped value never stops the other tools.</summary>
    public bool DesignToolsOn()
    {
        try { return File.Exists(SettingsFile) && JsonSerializer.Deserialize<DesignSwitch>(ReadJson(SettingsFile), McpSettings.Options)?.DesignTools is { ValueKind: JsonValueKind.True }; }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return false; }
    }

    private sealed record DesignSwitch(JsonElement? DesignTools);
}

/// <summary>Admin\Mcp\service-prep.json (names case-insensitive): the hymn folder (<see cref="Library.HymnFolderName"/>, searched by number
/// and title), the song folder (<see cref="Library.SongFolderName"/>, by title only), the Bible version (name or file), how long backups stay,
/// and where the server's PowerPoint runs (powerPointDesktop: "private", the default, or "normal" for a PC where the private desktop misbehaves).</summary>
public sealed record McpSettings(string? HymnFolder, string? SongFolder, string? BibleVersion, int? BackupDays, string? PowerPointDesktop = null)
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
}
