using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Axicultus.Module;
using Microsoft.Win32.SafeHandles;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>One file in a job's backup: where it came from, the copy's file name in the job folder, and the original's
/// SHA-256, length and last write time when it was copied (the first time the job changed it). Written: the SHA-256 of each
/// state the job wrote since (null in a manifest of an older server). Real: where the path led then, its links followed (null as
/// before). AddedIn: in the job a restore made, the job whose service_file_add made the file: undoing the restore asks that job.
/// Between: the copies in the job folder of states somebody else wrote between two writes of the job.</summary>
public sealed record BackupEntry(string Path, string Backup, string Sha256, long Length, DateTime LastWriteUtc, DateTime BackedUp, List<string>? Written = null,
    string? Real = null, string? AddedIn = null, List<string>? Between = null);

/// <summary>A new file library_add or service_file_add made: never deleted by a restore. List: the list whose service
/// folder service_file_add put it into (null for library_add). Edits: the SHA-256 after each change this server made to it in
/// the same job, as long as nobody else had changed it before.</summary>
public sealed record AddedFile(string Path, string Sha256, string Source, DateTime Added, string? List = null, List<string>? Edits = null);

public sealed record BackupManifest(string Job, DateTime Created, string? Note, List<BackupEntry> Files, List<AddedFile>? Added = null);

/// <summary>A file of a job as backups() gives it: CurrentMatchesBackup is whether the file is now byte for byte the
/// backup (null when the file is gone or cannot be read now; Problem says which).</summary>
public sealed record BackupFile(string Path, string Sha256, long Length, bool? CurrentMatchesBackup, string? Problem = null);

/// <summary>Added: the new files library_add and service_file_add made in this job (a restore leaves them there). Problem: why
/// the job's manifest cannot be read now. LeftOver: temp files (".tmp") beside the job's files that a server which ended in the middle of a
/// change left there; null when there are none.</summary>
public sealed record BackupJob(string Id, string Folder, DateTime Created, string? Note, IReadOnlyList<BackupFile> Files, IReadOnlyList<string>? Added, string? Problem = null,
    IReadOnlyList<string>? LeftOver = null);

/// <summary>
/// The rules every writing tool shares (design.md "쓰는 도구의 공통 규칙"): which files may change (the recipes'
/// editableFiles), nothing while a show is on air, a backup of each file's state before the job (one folder per job,
/// the first copy only), replacement through a temp file in the same folder, the log, and the purge of old backups.
/// One instance per server run.
/// </summary>
public sealed class JobStore
{
    private static readonly Regex JobFolder = new(@"^(?<time>\d{8}-\d{6})-(?<id>[0-9a-f]{8})$", RegexOptions.CultureInvariant);
    private static readonly Regex JobId = new("^[0-9a-f]{8}$", RegexOptions.CultureInvariant);
    internal static readonly Regex DownloadFolder = new(@"^(?<time>\d{8}-\d{6})-[0-9a-f]{6}$", RegexOptions.CultureInvariant);
    private static readonly JsonSerializerOptions ManifestJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };
    public const int DefaultBackupDays = 90;
    private const int EditDays = 30; // the user's decision, 2026-12-25

    private readonly DataRoot root;
    private readonly Func<bool> onAir;
    private bool purged;

    /// <summary>Writing tools run one at a time.</summary>
    public object Gate { get; } = new();

    /// <summary>Set by <see cref="Backup"/>, which runs before every change: whether the running tool got that far.</summary>
    public bool Touched { get; set; }

    public JobStore(DataRoot root) : this(root, OnAirMark.Exists) { }

    internal JobStore(DataRoot root, Func<bool> onAir, TimeSpan? writeWait = null)
    {
        this.root = root;
        this.onAir = onAir;
        this.writeWait = writeWait ?? TimeSpan.FromSeconds(5);
    }

    // One name per working folder, however its path is written (a share of its drive, a link, another case), shared by every server on this
    // PC session. Asked for each time: the folder may have been put aside and made again since this server started.
    private string WriteName => @"Local\Axicultus.Mcp.Write." + NameOf(FolderId(root.Path) ?? Path.TrimEndingDirectorySeparator(root.Path));

    // The drive's serial number and the folder's number on it; null when Windows does not give them (the path is used then).
    private static string? FolderId(string folder)
    {
        using var handle = CreateFile(folder, 0, FileShare.ReadWrite | FileShare.Delete, 0, FileMode.Open, 0x02000000, 0); // FILE_FLAG_BACKUP_SEMANTICS: a folder
        return !handle.IsInvalid && GetFileInformationByHandle(handle, out var about) ? $"{about.Volume:X8}:{about.IndexHigh:X8}{about.IndexLow:X8}" : null;
    }

    /// <summary>Whether two paths lead to one folder (the two apps may share a working folder, or one reach it through a link).</summary>
    internal static bool SameFolder(string a, string b) => string.Equals(FolderId(a) ?? a, FolderId(b) ?? b, StringComparison.OrdinalIgnoreCase);

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    private struct HandleInformation
    {
        public uint Attributes;
        public long Created, Accessed, Written;
        public uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, FileShare share, nint security, FileMode mode, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out HandleInformation about);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle, int kind, in byte delete, uint size);

    private static string NameOf(string path) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..32];

    private readonly TimeSpan writeWait;

    /// <summary>
    /// Held for the whole of a writing tool call: two servers on one working folder (Claude Code and Claude Desktop) never
    /// change files at the same time. The other one waits a few seconds, then is refused. Dispose on the same thread.
    /// </summary>
    public IDisposable EnterWrite() => new Held(Take(WriteName,
        "Another Axicultus.Mcp server (Claude Code or Claude Desktop) is changing files in this working folder now; " +
        "nothing was changed. Try again in a moment."));

    private Mutex Take(string name, string refusal)
    {
        var mutex = new Mutex(false, name);
        try
        {
            if (!mutex.WaitOne(writeWait)) throw new McpException(refusal);
        }
        catch (AbandonedMutexException) { } // the other server died while writing; the wait still took the mutex
        catch
        {
            mutex.Dispose();
            throw;
        }
        return mutex;
    }

    // The files the running tool changes, each held across the servers of this PC session until the tool ends (Run).
    // The write lock is one per working folder, and two servers on different folders (one for each app, a112) may both
    // be allowed the same file by their recipes. Null outside a writing tool: nothing is held then.
    // shortcut: the name is the full path as written, so another spelling of one file (a mapped drive, a link) is
    // another name; upgrade when the recipes of one PC name a file in two ways.
    private List<Mutex>? heldFiles;

    /// <summary>Holds <paramref name="full"/> for the running writing tool, or refuses when another server changes it now.</summary>
    internal string HoldFile(string full)
    {
        heldFiles?.Add(Take(@"Local\Axicultus.Mcp.File." + NameOf(full),
            $"Another Axicultus.Mcp server is changing '{full}' now; nothing was changed. Try again in a moment."));
        return full;
    }

    private sealed class Held(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }

    public string McpFolder => Path.Combine(root.Path, "Admin", "Mcp");
    public string BackupFolder => Path.Combine(McpFolder, "backup");
    public string LogFolder => Path.Combine(McpFolder, "log");
    public string DownloadsFolder => Path.Combine(McpFolder, "downloads");

    // The job the running writing tool used, for its log line.
    private string? runJob;

    // What the running tool removed (RemoveLeftOver): also said when the call is refused after it.
    private string? removedLeftOver;

    /// <summary>Runs a writing tool: one at a time in this server (Gate) and across servers (EnterWrite), its outcome
    /// logged (never text content). A failure reaches the agent as "<file> <failure>: reason".</summary>
    public T Run<T>(string tool, string? job, string? file, Func<T> work, string failure = "was not changed")
    {
        lock (Gate)
        {
            (runJob, Touched, removedLeftOver) = (job, false, null);
            var outer = heldFiles;
            var files = heldFiles = [];
            try
            {
                T result;
                using (EnterWrite()) result = work();
                if (Touched) Log(tool, runJob, file, "ok", change: true); // nothing changed: no log line
                return result;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log(tool, runJob, file, (Touched ? "failed after the backup: " : "refused: ") + ex.GetType().Name, change: Touched);
                try { return ReadTools.Answer<T>(file is null ? tool : $"'{file}'", () => throw ex, failure); }
                catch (McpException answer) when (removedLeftOver is not null) { throw new McpException($"{answer.Message} {removedLeftOver}", answer); }
            }
            finally
            {
                heldFiles = outer;
                foreach (var held in files)
                {
                    held.ReleaseMutex();
                    held.Dispose();
                }
            }
        }
    }

    /// <summary>The job of the running tool (as <see cref="JobOf"/>), remembered for its log line.</summary>
    public string UseJob(string? job) => runJob = JobOf(job);

    /// <summary>Whether a show is on air now (the apps' on-air mark; a test's own mark in tests).</summary>
    public bool OnAir() => onAir();

    public void RefuseOnAir()
    {
        if (OnAir())
            throw new McpException("A show is on air (Axicultuss or Axicultus has its output on), so nothing is changed now. " +
                                   "Try again after the show has ended.");
    }

    /// <summary>The full path of a file a recipe lets the tools change, or one service_file_add or picture_deck_create put into its list's service
    /// folder in the same <paramref name="job"/> not 30 days ago yet (the user's decisions, 2026-12-25). Refused: a path that is not a full local
    /// path, the server's own folder (Admin\Mcp), the hymn and song library folders, and anything else.</summary>
    public string Editable(string path, string? job = null)
    {
        DataRoot.CheckLocalPath(path);
        string full = Path.GetFullPath(path);
        RefuseClosedFolder(path, full);

        var problems = new List<string>();
        foreach (string recipe in Directory.Exists(root.RecipesFolder) ? Directory.EnumerateFiles(root.RecipesFolder, "*.json") : [])
        {
            // Whatever is wrong with one recipe or one entry (no object, half a character, a path no path can be, held by another program): the others count.
            bool open = false;
            try
            {
                using var document = JsonDocument.Parse(DataRoot.ReadJson(recipe), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                if (!document.RootElement.TryGetProperty("editableFiles", out var files) || files.ValueKind != JsonValueKind.Array) continue;
                foreach (var file in files.EnumerateArray())
                {
                    bool isPath = false;
                    try
                    {
                        if (file.ValueKind == JsonValueKind.String && file.GetString() is { } listed && !listed.Contains('\0') && DataRoot.LocalPathProblem(listed) is null)
                        {
                            open |= Path.GetFullPath(listed).Equals(full, StringComparison.OrdinalIgnoreCase);
                            isPath = true;
                        }
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { }
                    if (!isPath) problems.Add($"{recipe}: {(file.GetRawText() is { Length: > 200 } raw ? raw[..200] + "…" : file.GetRawText())} is no full path of this PC");
                }
            }
            catch (JsonException ex) { problems.Add($"{recipe} is not valid JSON ({ex.Message})"); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { problems.Add($"{recipe} cannot be read as a recipe ({(ex is InvalidOperationException ? "it holds no object" : ex.Message)})"); }
            if (open) return HoldFile(full);
        }
        if (AddedInJob(full, job, out string? why)) return HoldFile(full);
        why ??= AdderOf(full) is not var (added, adder) ? null
            : Expired(added, adder) ?? $" picture_deck_create or service_file_add put it there in job {adder}: if this is the same preparation, call again with that job id.";
        throw new McpException($"'{path}' is not in the editableFiles of any recipe ({root.RecipesFolder}\\*.json), so it is not changed." + why +
                               " To change it, the operator approves the file in the list's recipe (editableFiles), or service_file_add copies it into the service " +
                               "folder and the copy is edited with the job id of that answer." +
                               (problems.Count > 0 ? " Not read: " + string.Join("; ", problems) + "." : ""));
    }

    // Whether service_file_add made the file in this very job, less than 30 days ago, and it is still in a year folder of that
    // list's service folder with the bytes the server gave it: the copy, or a change recorded since. Why: what a file of the job lacks (null when the job made no such file).
    private bool AddedInJob(string full, string? job, out string? why)
    {
        why = null;
        if (job is null || !JobId.IsMatch(job) || FindJobFolder(job) is not { } jobFolder || Path.Combine(jobFolder, "manifest.json") is var manifest && !File.Exists(manifest)) return false;
        if (LastAdded(ReadManifest(manifest), full) is not { } added) return false;
        why = Expired(added, job);
        if (why is not null) return false;
        string folder;
        try { folder = ServiceFolder(added.List!); }
        catch (McpException ex)
        {
            why = " " + ex.Message;
            return false;
        }
        if (!IsUnder(full, folder) || LinkUnder(full, folder) is not null)
            why = $" Job {job} put it there, but it is not in the service folder of '{added.List}' ({folder}) now, or it is reached through a link.";
        else if (YearFolderProblem(full, folder, added.Added) is { } problem) why = $" Job {job} put it there. {problem}";
        else if (!File.Exists(full)) why = $" Job {job} put it there, but it is not there any more.";
        else if (!Wrote(added, ShaOf(full)))
            why = $" Job {job} put it there, but it was changed or replaced outside this server since.";
        return why is null;
    }

    private static bool Wrote(AddedFile added, string sha) => sha == added.Sha256 || added.Edits?.Contains(sha) == true;

    // (a clock set back would never end the 30 days; a day is left for a time change or a small correction)
    private string? Expired(AddedFile added, string job) =>
        Now() < added.Added.AddDays(-1) ? $" It was added on {added.Added:yyyy-MM-dd} in job {job}, but the clock of this PC says {Now():yyyy-MM-dd}: " +
                                          "the operator corrects the date, or editableFiles opens the file."
        : Now() < added.Added.AddDays(EditDays) ? null
        : $" It was added on {added.Added:yyyy-MM-dd} in job {job}, and the {EditDays} days are over in which that job may change it: only editableFiles opens it now.";

    /// <summary>Null when the first folder of <paramref name="full"/> in the service folder is the year of <paramref name="day"/> or
    /// the next one (the user's decision, 2026-12-25), else what to say; <paramref name="what"/> begins it.</summary>
    internal static string? YearFolderProblem(string full, string folder, DateTime day, string what = "A new file goes into the folder of its year")
    {
        string[] parts = Path.GetRelativePath(folder, full).Split(Path.DirectorySeparatorChar), years = [$"{day.Year:0000}", $"{day.Year + 1:0000}"];
        return parts.Length > 1 && years.Contains(parts[0]) ? null
            : $"{what}: {Path.Combine(folder, years[0])} (this year) or {Path.Combine(folder, years[1])} (next year), " +
              $"but '{full}' is in neither.";
    }

    // The newest job in which service_file_add made the file, for the refusal and for the restore of another job.
    private (AddedFile Added, string Job)? AdderOf(string full)
    {
        if (!Directory.Exists(BackupFolder)) return null;
        foreach (string manifest in Directory.EnumerateDirectories(BackupFolder).Where(d => JobFolder.IsMatch(Path.GetFileName(d))).OrderDescending(StringComparer.Ordinal)
                     .Select(d => Path.Combine(d, "manifest.json")).Where(File.Exists))
        {
            try
            {
                if (ReadManifest(manifest) is var job && LastAdded(job, full) is { } added) return (added, job.Job);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException) { }
        }
        return null;
    }

    private static AddedFile? LastAdded(BackupManifest manifest, string path) =>
        manifest.Added?.LastOrDefault(a => a.List is not null && a.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Changes a file <see cref="Editable"/> gave: its bytes as they are go into the job's backup, then the new ones
    /// replace them. For a file the job added, the new bytes are recorded first, so the job may change it again; not when
    /// <paramref name="original"/> was somebody else's state (edited under an editableFiles entry). Refused when another program
    /// changed the file since <paramref name="original"/> was read: its bytes would be lost.</summary>
    public void Change(string job, string path, byte[] original, byte[] bytes)
    {
        string temp = TempOf(path);
        try
        {
            WriteNew(temp, stream => stream.Write(bytes));
            Change(job, path, Sha(original), temp, Sha(bytes));
        }
        finally { File.Delete(temp); }
    }

    /// <summary>The same for a file of any size, nothing of it whole in memory: <paramref name="read"/> is the SHA-256 of what was
    /// read, <paramref name="temp"/> the complete new file (<see cref="TempOf"/>), which is moved over the old one, <paramref name="written"/> its
    /// SHA-256 as this server wrote it. The caller deletes it when that did not happen. Gives the copy the backup made, null when the job had one of this state.</summary>
    internal string? Change(string job, string path, string read, string temp, string written)
    {
        if (ShaOf(path) != read) throw ChangedMeanwhile(path);
        string? kept = Backup(job, path, read);
        RecordWritten(job, path, written);
        var (_, manifestPath, manifest) = OpenJob(job, null);
        if (LastAdded(manifest, path) is { } added && Wrote(added, read))
        {
            manifest.Added![manifest.Added.LastIndexOf(added)] = added with { Edits = [.. added.Edits ?? [], written] };
            Replace(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest, ManifestJson));
        }
        MoveOver(temp, path, read, () => ChangedMeanwhile(path));
        return kept;
    }

    internal static McpException ChangedMeanwhile(string path) =>
        new($"'{path}' was changed by another program during the edit, so nothing was written; its new content is as that program left it. Read it again first.");

    /// <summary>Refuses a path in the server's own folder (Admin\Mcp) or in a hymn or song library folder.</summary>
    internal void RefuseClosedFolder(string path, string full)
    {
        if (IsUnder(full, McpFolder))
            throw new McpException($"'{path}' is in the server's own folder {McpFolder}; it is never changed by a tool.");
        var settings = root.ReadSettings();
        var segments = full.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        if (segments.Any(s => s.Equals(Library.HymnFolderName, StringComparison.OrdinalIgnoreCase) || s.Equals(Library.SongFolderName, StringComparison.OrdinalIgnoreCase))
            || new[] { settings?.HymnFolder, settings?.SongFolder }.Any(folder => !string.IsNullOrWhiteSpace(folder) && IsUnder(full, folder!)))
            throw new McpException($"'{path}' is in a hymn or song library folder; library files are never changed.");
    }

    /// <summary>The folder the operator named as serviceFolder in the list's own recipe .json: where service_file_add may put new
    /// files. Refused: none, a whole drive, and a folder that is, holds or lies in a closed one, its links followed (the working
    /// folder's Admin, any app's Admin, any Admin\Mcp, the hymn and song library folders).</summary>
    internal string ServiceFolder(string list)
    {
        string recipe = Path.Combine(root.RecipesFolder, DataRoot.CheckName(list) + ".json");
        const string ask = "The operator must set the folder first; this server does not write it.";
        if (!File.Exists(recipe)) throw new McpException($"The list '{list}' has no recipe settings file of its own ({recipe}), so it has no serviceFolder. {ask}");
        JsonElement settings;
        try { settings = JsonSerializer.Deserialize<JsonElement>(DataRoot.ReadJson(recipe), McpSettings.Options); }
        catch (JsonException ex) { throw new McpException($"{recipe} is not valid JSON ({ex.Message}), so its serviceFolder cannot be read. The operator must correct the file first."); }
        if (settings.ValueKind != JsonValueKind.Object || !settings.TryGetProperty("serviceFolder", out var set))
            throw new McpException($"{recipe} has no serviceFolder, the folder new files of this service may go into. {ask}");
        string? given = set.ValueKind == JsonValueKind.String ? set.GetString() : null;
        if (DataRoot.LocalPathProblem(given) is { } problem) throw new McpException($"The serviceFolder in {recipe} cannot be used: {problem} {ask}");
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(given!));
        if (folder == Path.GetPathRoot(folder) || !Directory.Exists(folder))
            throw new McpException($"The serviceFolder in {recipe} ({given}) is a whole drive or is not a folder on this PC. {ask}");
        string real = RealPath(folder);
        if (InAppAdmin(real) || Library.Folders(root).Append(Path.Combine(root.Path, "Admin")).Select(f => RealPath(Path.GetFullPath(f))).Any(closed => IsUnder(real, closed) || IsUnder(closed, real)))
            throw new McpException($"The serviceFolder in {recipe} ({given}) is, holds or lies in a hymn or song library folder or an app's Admin folder; no file is put there. {ask}");
        return folder;
    }

    internal static bool IsUnder(string full, string folder)
    {
        string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
        return full.StartsWith(parent, StringComparison.OrdinalIgnoreCase) || (full + Path.DirectorySeparatorChar).Equals(parent, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The first junction or link from <paramref name="full"/> up to <paramref name="folder"/> (itself too), or null:
    /// it may point anywhere. What is not there yet is no link.</summary>
    internal static string? LinkUnder(string full, string folder)
    {
        folder = Path.TrimEndingDirectorySeparator(folder);
        for (string? at = full; at is not null && at.Length >= folder.Length; at = Path.GetDirectoryName(at))
        {
            try
            {
                if (File.GetAttributes(at).HasFlag(FileAttributes.ReparsePoint)) return at;
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
        }
        return null;
    }

    /// <summary>Whether an Admin\Mcp folder (any working folder's: backups, downloads, drawn scores) is on the path, compared
    /// on the normalized full path (short 8.3 names expanded, trailing dots and spaces of a folder name ignored as Windows
    /// ignores them), case-insensitive.</summary>
    internal static bool InServerFolder(string path)
    {
        string[] segments = Path.GetFullPath(path).Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.TrimEnd('.', ' ')).ToArray();
        for (int i = 0; i + 1 < segments.Length; i++)
            if (segments[i].Equals("Admin", StringComparison.OrdinalIgnoreCase) && segments[i + 1].Equals("Mcp", StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    /// <summary>Whether a path lies in the Admin folder of an app's working folder, this server's or another's (Admin\Mcp by its
    /// name; else a folder Admin with the lists or the database in it: a user may be named Admin).</summary>
    internal static bool InAppAdmin(string full)
    {
        if (InServerFolder(full)) return true;
        for (string? at = full; at is not null; at = Path.GetDirectoryName(at))
            if (Path.GetFileName(at).Equals("Admin", StringComparison.OrdinalIgnoreCase) && new[] { "Mcp", "WorshipLists", "Database" }.Any(part => Directory.Exists(Path.Combine(at, part))))
                return true;
        return false;
    }

    /// <summary>Where a full path leads: every junction and link on it followed, also those a link's own target goes through (a
    /// cloud drive's files are no links). What is not there yet stays as written.</summary>
    internal static string RealPath(string full)
    {
        for (string at = full; Path.GetDirectoryName(at) is { } parent; at = parent)
            if ((File.Exists(at) ? File.ResolveLinkTarget(at, true) : Directory.Exists(at) ? Directory.ResolveLinkTarget(at, true) : null) is { } target)
                return Path.TrimEndingDirectorySeparator(target.FullName) + full[at.Length..];
        return full;
    }

    /// <summary>The one rule for a file reached through a link (a source to copy, a new row of a list): fine, unless the link leads
    /// into a server's own folder or off this PC's drives. Null when it is fine.</summary>
    internal static string? LinkProblem(string full)
    {
        string real = RealPath(full);
        if (real == full) return null;
        if (InServerFolder(real)) return $"goes through a link into a server's own folder (Admin\\Mcp: backups, downloads, scores)";
        // (a drive mounted in a folder has no letter there)
        return real.StartsWith(@"\\?\Volume{", StringComparison.OrdinalIgnoreCase) || DataRoot.LocalPathProblem(real) is not { } problem ? null : $"goes through a link to another place: {problem}";
    }

    /// <summary>Refuses a file another program holds open (PowerPoint with the deck open) or that cannot be written. Nothing
    /// is closed for it.</summary>
    public static void RefuseHeldOpen(string path)
    {
        try
        {
            using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (Exception ex) when (ex is IOException and not (FileNotFoundException or DirectoryNotFoundException))
        {
            throw new McpException($"'{path}' is open in another program (PowerPoint, an editor or an app), so it is not changed. " +
                                   "Close it there and call again; the server never closes it.");
        }
        catch (UnauthorizedAccessException)
        {
            throw new McpException($"'{path}' cannot be written (read-only or no access), so it is not changed.");
        }
    }

    /// <summary>The job of a call: the given one (it must exist: an id a writing tool returned) or a new id.</summary>
    public string JobOf(string? job)
    {
        while (string.IsNullOrWhiteSpace(job))
        {
            string id = Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
            if (FindJobFolder(id) is null) return id; // a new job never shares an old one's folder
        }
        if (!JobId.IsMatch(job) || FindJobFolder(job) is null)
            throw new McpException($"There is no job '{job}'. Give the job id a writing tool returned, or leave job out to start a new job.");
        return job;
    }

    private string? FindJobFolder(string job) =>
        Directory.Exists(BackupFolder)
            ? Directory.EnumerateDirectories(BackupFolder).FirstOrDefault(d => JobFolder.Match(Path.GetFileName(d)) is { Success: true } m && m.Groups["id"].Value == job)
            : null;

    /// <summary>Keeps <paramref name="current"/> (the bytes of <paramref name="path"/> now) in the job's backup, unless the
    /// job already has a copy of that file: a backup is the state before the job. A state that is neither that one nor one the job
    /// wrote is somebody's work between two writes of the job: a copy is kept too, once for each version, and the restore names it.</summary>
    public string? Backup(string job, string path, byte[] current, string? note = null, string? addedIn = null) =>
        Backup(job, path, Sha(current), note, addedIn, copy => WriteNew(copy, stream => stream.Write(current)));

    /// <summary>The same from the file itself, block by block: <paramref name="sha"/> is what its SHA-256 must be. Refused when the
    /// copy is of another state; a copy that is not complete is deleted.</summary>
    internal string? Backup(string job, string path, string sha, string? note = null, string? addedIn = null) =>
        Backup(job, path, sha, note, addedIn, copy =>
        {
            // (a second copy in the job, of somebody's state between two writes, is not known before)
            if (new FileInfo(path).Length is var length && length > Limits.Large) Limits.RefuseNoRoom("the backup", "Nothing was changed.", large: true, (copy, length));
            if (Copy(path, copy, DuringBackup) == sha) return;
            File.Delete(copy);
            throw ChangedMeanwhile(path);
        });

    private string? Backup(string job, string path, string sha, string? note, string? addedIn, Action<string> write)
    {
        Touched = true;
        var (folder, manifestPath, manifest) = OpenJob(job, note);
        int at = manifest.Files.FindIndex(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        // (no Written: a job an older server began; what it wrote is not known, and the restore says so)
        if (at >= 0 && (manifest.Files[at] is not { Written: { } written } known || sha == known.Sha256 || written.Contains(sha))) return null;
        // This very version was kept before (a try that was refused after the backup).
        if (at >= 0 && (manifest.Files[at].Between ?? []).Select(b => Path.Combine(folder, b)).FirstOrDefault(b => File.Exists(b) && ShaOf(b) == sha) is { } same) return same;
        // A copy left by an interrupted backup is not in the manifest; it is left alone and the next free number is taken.
        int number = manifest.Files.Count + 1;
        while (File.Exists(Path.Combine(folder, $"{number}-{Path.GetFileName(path)}"))) number++;
        string copy = $"{number}-{Path.GetFileName(path)}", full = Path.Combine(folder, copy);
        write(full);
        try
        {
            if (at >= 0) manifest.Files[at] = manifest.Files[at] with { Between = [.. (manifest.Files[at].Between ?? []).Where(b => b != copy), copy] }; // (one that was gone is made again under its name)
            else manifest.Files.Add(new(path, copy, sha, new FileInfo(full).Length, File.GetLastWriteTimeUtc(path), DateTime.Now, Real: RealPath(path), AddedIn: addedIn));
            Replace(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest, ManifestJson), createNew: !File.Exists(manifestPath));
        }
        catch
        {
            File.Delete(full); // no manifest names it: nobody would find it, and it can be as large as the deck
            throw;
        }
        return full;
    }

    /// <summary>Whether the job has a copy of the file as it was before the job (a change then makes no other full copy).</summary>
    internal bool HasBackup(string job, string path) =>
        FindJobFolder(job) is { } folder && Path.Combine(folder, "manifest.json") is var manifest && File.Exists(manifest)
        && ReadManifest(manifest).Files.Any(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Notes what the job is about to write over a file it backed up, so a restore can tell a later change by others.</summary>
    public void RecordWritten(string job, string path, byte[] bytes) => RecordWritten(job, path, Sha(bytes));

    private void RecordWritten(string job, string path, string sha)
    {
        var (_, manifestPath, manifest) = OpenJob(job, null);
        int at = manifest.Files.FindIndex(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        manifest.Files[at] = manifest.Files[at] with { Written = [.. manifest.Files[at].Written ?? [], sha] };
        Replace(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest, ManifestJson));
    }

    /// <summary>What the job holds of a file now, null when nothing: for <see cref="TakeOut"/>, asked before the backup.</summary>
    internal BackupEntry? EntryOf(string job, string path) =>
        FindJobFolder(job) is { } folder && Path.Combine(folder, "manifest.json") is var manifest && File.Exists(manifest)
            ? ReadManifest(manifest).Files.Find(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) : null;

    /// <summary>For a file that was backed up and then not written: the job holds of it what it held before
    /// (<paramref name="before"/>) again, so a restore does not undo what others do to that file. An error here is not thrown:
    /// the caller tells of the write that failed.</summary>
    internal void TakeOut(string job, string path, BackupEntry? before)
    {
        try
        {
            if (EntryOf(job, path) is not { } now) return;
            var (folder, manifestPath, manifest) = OpenJob(job, null);
            manifest.Files.RemoveAll(f => f.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
            if (before is not null) manifest.Files.Add(before);
            if (manifest.Files.Count > 0 || manifest.Added is { Count: > 0 }) Replace(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest, ManifestJson));
            else File.Delete(manifestPath);
            static IEnumerable<string> Copies(BackupEntry? entry) => entry is null ? [] : [entry.Backup, .. entry.Between ?? []];
            foreach (string copy in Copies(now).Except(Copies(before))) File.Delete(Path.Combine(folder, copy));
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
    }

    /// <summary>Notes in the job that library_add or service_file_add created <paramref name="path"/> (already written): a restore of the job
    /// leaves it and says it is still there. <paramref name="list"/>: the list whose service folder it went into.</summary>
    public void RecordAdded(string job, string path, string sha256, string source, string? list = null)
    {
        Touched = true;
        var (_, manifestPath, manifest) = OpenJob(job, null);
        var added = (manifest.Added ?? []).Append(new AddedFile(path, sha256, source, Now(), list)).ToList();
        Replace(manifestPath, JsonSerializer.SerializeToUtf8Bytes(manifest with { Added = added }, ManifestJson), createNew: !File.Exists(manifestPath));
    }

    /// <summary>Reads the job's manifest when it has one: a change the job could not record is refused before anything is written.</summary>
    public void CheckJob(string job)
    {
        if (FindJobFolder(job) is { } folder && Path.Combine(folder, "manifest.json") is var manifest && File.Exists(manifest)) ReadManifest(manifest);
    }

    private (string Folder, string ManifestPath, BackupManifest Manifest) OpenJob(string job, string? note)
    {
        PurgeOld(FindJobFolder(job)); // the job being written to is never purged
        string folder = FindJobFolder(job) ?? Path.Combine(BackupFolder, $"{DateTime.Now:yyyyMMdd-HHmmss}-{job}");
        Directory.CreateDirectory(folder);
        string manifestPath = Path.Combine(folder, "manifest.json");
        return (folder, manifestPath, File.Exists(manifestPath) ? ReadManifest(manifestPath) : new BackupManifest(job, DateTime.Now, note, []));
    }

    /// <summary>The job's folder, made when the job has none yet: a design draft is kept there before the job changes anything.</summary>
    internal string FolderOf(string job) => OpenJob(job, null).Folder;

    /// <summary>The job's folder, or null; nothing is made or purged for the question.</summary>
    internal string? FolderFound(string job) => FindJobFolder(job);

    private static BackupManifest ReadManifest(string path) =>
        JsonSerializer.Deserialize<BackupManifest>(DataRoot.ReadJson(path), ManifestJson) ?? throw new InvalidDataException($"{path} is empty.");

    internal static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>The SHA-256 of a file of any size, never whole in memory.</summary>
    internal static string ShaOf(string path)
    {
        using var stream = DataRoot.OpenShared(path);
        return ShaOf(stream);
    }

    /// <summary>The same of a file that is open already, from its start.</summary>
    internal static string ShaOf(Stream stream)
    {
        stream.Position = 0;
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    /// <summary>A name for a file that is written completely beside <paramref name="path"/> and then moved over it.</summary>
    internal static string TempOf(string path) => path + "." + Guid.NewGuid().ToString("N") + ".tmp";

    /// <summary>Copies a file of any size to a name nothing has yet, block by block, and gives the SHA-256 of what was copied. Nothing
    /// is left when it fails.</summary>
    internal static string Copy(string source, string target, Action? afterBlock = null)
    {
        using var from = DataRoot.OpenShared(source);
        string sha = "";
        WriteNew(target, to => sha = CopyBlocks(from, to, long.MaxValue, afterBlock).Sha);
        return sha;
    }

    // Stops after the block that passes most: a source that grows does not fill the drive.
    private static (long Length, string Sha) CopyBlocks(Stream from, Stream to, long most, Action? afterBlock)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var block = new byte[1024 * 1024];
        long length = 0;
        for (int read; length <= most && (read = from.Read(block)) > 0;)
        {
            to.Write(block, 0, read);
            hash.AppendData(block, 0, read);
            length += read;
            afterBlock?.Invoke();
        }
        return (length, Convert.ToHexString(hash.GetHashAndReset()));
    }

    /// <summary>Writes <paramref name="bytes"/> to a temp file in the same folder and moves it over <paramref name="path"/>.
    /// When anything fails the temp file is deleted and the file is as it was. <paramref name="createNew"/>: only when nothing
    /// has that name.</summary>
    public static void Replace(string path, byte[] bytes, bool createNew = false)
    {
        string temp = TempOf(path);
        try
        {
            WriteNew(temp, stream => stream.Write(bytes));
            if (createNew) File.Move(temp, path);
            else
            {
                RefuseGone(path);
                File.Move(temp, path, overwrite: true);
            }
        }
        finally { File.Delete(temp); }
    }

    private static void RefuseGone(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"'{path}' is gone; it is not created again.", path);
    }

    // The complete temp file over the church's file, when that is still the bytes of sha and no show is on air. The hash of a large deck takes
    // seconds: what another program writes meanwhile shows in the length and the time of the last write, which are read before the
    // hash and again right before the move. What is written between that second look and the move (well under a second) is still lost.
    private void MoveOver(string temp, string path, string sha, Func<Exception> changed)
    {
        static (long, DateTime) State(string path) => new FileInfo(path) is var file ? (file.Length, file.LastWriteTimeUtc) : default;
        RefuseGone(path);
        BeforeReplace?.Invoke(path);
        OpenOwn(temp).Dispose();
        var before = State(path);
        if (ShaOf(path) != sha) throw changed();
        AfterLastHash?.Invoke(path);
        RefuseOnAir();
        RefuseHeldOpen(path); // a program that has written and not closed yet
        if (State(path) != before) throw changed();
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>Opens a file this server just wrote, for it alone. A virus scanner or a cloud client may hold a new file for a moment: tried
    /// again for up to two seconds.</summary>
    internal static FileStream OpenOwn(string path)
    {
        for (int attempt = 1; ; attempt++)
        {
            try { return new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) == 32 && attempt < 10) { Thread.Sleep(200); } // ERROR_SHARING_VIOLATION
        }
    }

    // A temp file beside a church file can be as large as the deck, and a server that is killed leaves it. So its full path is written to a
    // record in the working folder before it exists, then what the complete file is like (MarkTemp), and the record goes when the file is gone.
    private string TempFolder => Path.Combine(McpFolder, "temp");

    private string RecordOf(string temp) => Path.Combine(TempFolder, temp[^36..^4] + ".txt");

    /// <summary>A new temp name beside <paramref name="path"/>, recorded as this server's; <see cref="EndTemp"/> ends it.</summary>
    internal string BeginTemp(string path)
    {
        string temp = TempOf(path);
        Directory.CreateDirectory(TempFolder);
        File.WriteAllText(RecordOf(temp), temp);
        return temp;
    }

    /// <summary>Notes the length, the times and the SHA-256 (<paramref name="sha"/>, of what this server wrote, not of what is there now) of a
    /// complete temp file: only a file that is still exactly this may be removed later. Without the note the file is never removed, so a
    /// failure here stops nothing.</summary>
    internal void MarkTemp(string temp, string sha)
    {
        try
        {
            var file = new FileInfo(temp);
            File.WriteAllText(RecordOf(temp), RecordText(temp, file.CreationTimeUtc, file.LastWriteTimeUtc, file.Length) + sha);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"Axicultus.Mcp: {temp} is not recorded: {ex.Message}"); }
    }

    /// <summary>What a record says before the SHA-256.</summary>
    internal static string RecordText(string temp, DateTime created, DateTime written, long length) =>
        string.Create(CultureInfo.InvariantCulture, $"{temp}\n{created.Ticks}\n{written.Ticks}\n{length}\n");

    /// <summary>Whether a file is certainly one a server of this working folder wrote and nobody changed since: no folder, no link of any
    /// kind and not read-only, written before <paramref name="started"/>, the start of this server, the length and both times exactly as
    /// <paramref name="record"/> has them, and its bytes: length and times also stay the same when a program changes it through a mapping
    /// or sets them back. <paramref name="sha"/> reads the whole file, so it is asked for last.</summary>
    internal static bool CertainlyOurs(string record, string temp, FileAttributes attributes, DateTime created, DateTime written, long length, DateTime started, Func<string> sha) =>
        (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.ReadOnly)) == 0
        && written < started
        && RecordText(temp, created, written, length) is var figures && record.StartsWith(figures, StringComparison.Ordinal)
        && record[figures.Length..] == sha();

    /// <summary>Deletes the temp file when it is still there, and its record. One that cannot be deleted now keeps its record.</summary>
    internal void EndTemp(string temp)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Delete(temp);
                File.Delete(RecordOf(temp));
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt >= 10) { Console.Error.WriteLine($"Axicultus.Mcp: could not delete {temp}: {ex.Message}"); return; }
                Thread.Sleep(200);
            }
        }
    }

    /// <summary>Set by tests: runs when a left-over temp file has been hashed (seconds for a large one), before it is deleted.</summary>
    internal Action<string>? AfterLeftOverHash { get; set; }

    /// <summary>Removes from <paramref name="folder"/> the temp files servers that ended in the middle of a change left, and says what it did
    /// (null: nothing there). Removed is only a file whose name ends in a guid and ".tmp", that the record of that guid names with its full
    /// path, that nobody has open and that is <see cref="CertainlyOurs"/>; the write lock (Run) lets no other server of the folder write now.
    /// Any other file with such a name stays; it is named when it is older than this server.</summary>
    internal string? RemoveLeftOver(string folder)
    {
        var removed = new List<string>();
        try
        {
            foreach (string record in Directory.Exists(TempFolder) ? Directory.GetFiles(TempFolder, "*.txt") : [])
            {
                string text = File.ReadAllText(record), temp = text.Split('\n')[0];
                if (!TempName.IsMatch(temp) || RecordOf(temp) != record || !folder.Equals(Path.GetDirectoryName(temp), StringComparison.OrdinalIgnoreCase)) continue;
                if (File.Exists(temp))
                {
                    try
                    {
                        // Read and delete rights, a link itself and not where it leads. Nobody reads, writes or moves it until it is closed.
                        using var own = CreateFile(temp, 0x80010000, FileShare.None, 0, FileMode.Open, 0x00200000, 0);
                        if (own.IsInvalid) continue;
                        using var alone = new FileStream(own, FileAccess.Read);
                        var file = new FileInfo(temp);
                        if (!CertainlyOurs(text, temp, file.Attributes, file.CreationTimeUtc, file.LastWriteTimeUtc, file.Length, Started, () =>
                        {
                            string sha = ShaOf(alone);
                            AfterLeftOverHash?.Invoke(temp);
                            return sha;
                        })) continue;
                        // Through the handle, not by name: what goes is the file that was hashed.
                        if (!SetFileInformationByHandle(own, 4, 1, 1)) continue; // FileDispositionInfo: deleted when it is closed
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                    removed.Add(temp);
                    Log("pptx_edit", null, temp, "left-over temp file removed", change: true);
                }
                if (!Path.Exists(temp)) File.Delete(record);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Console.Error.WriteLine($"Axicultus.Mcp: left-over temp files: {ex.Message}"); }
        if (removed.Count > 0) removedLeftOver = $"Removed: temp files this server had left when it ended in the middle of a change: {string.Join(", ", removed)}.";
        var left = LeftOver(folder);
        string? others = left.Count == 0 ? null
            : $"Left over from a copy or an edit that was cut off, and not removed because it is not certain whose they are or what is in them: {string.Join(", ", left)}. The operator may delete them.";
        return removedLeftOver is null ? others : others is null ? removedLeftOver : $"{removedLeftOver} {others}";
    }

    private static readonly Regex TempName = new(@"\.[0-9a-f]{32}\.tmp$", RegexOptions.CultureInvariant);

    /// <summary>When this server started; a test sets its own.</summary>
    internal DateTime Started { get; set; } = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime();

    /// <summary>Copies <paramref name="source"/> to a name nothing has yet, block by block through a temp file in the same folder,
    /// and gives the length and SHA-256 of what was written. Refused, with nothing left: a source that changed meanwhile, or
    /// that is not the file <paramref name="checkedSha"/> was made from. The temp file is recorded, as those of <see cref="Change(string, string, string, string, string)"/>.</summary>
    internal (long Length, string Sha) CopyNew(string source, string target, string? checkedSha, Action? afterBlock)
    {
        string temp = BeginTemp(target);
        try
        {
            var before = new FileInfo(source);
            long expected = before.Length, length = 0;
            var time = before.LastWriteTimeUtc;
            string sha = "";
            using (var from = OpenComplete(source)) WriteNew(temp, to => (length, sha) = CopyBlocks(from, to, expected, afterBlock));
            MarkTemp(temp, sha);
            afterBlock?.Invoke();
            var after = new FileInfo(source);
            if (!after.Exists || length != expected || after.Length != expected || after.LastWriteTimeUtc != time || checkedSha is not null && sha != checkedSha)
                throw new McpException($"'{source}' changed while it was copied (is another program still writing it?). Nothing was added. Try again when it is complete.");
            if (ShaOf(temp) != sha) throw new IOException("the copy on the disk differs from the source.");
            File.Move(temp, target);
            return (length, sha);
        }
        finally { EndTemp(temp); }
    }

    // Nobody may be writing it, also not one that shares it: its length may be there before its bytes are.
    private static FileStream OpenComplete(string source)
    {
        try { return new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete); }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) == 32) // ERROR_SHARING_VIOLATION
        {
            throw new McpException($"'{source}' is open in another program that may still be writing it (a download, a recording, PowerPoint). Nothing was added. Try again when that program has finished with it or has closed it.");
        }
    }

    /// <summary>The temp files a server that ended in mid-write left in <paramref name="folder"/>; one that somebody has open, or that is
    /// younger than this server (which may be writing it now), is none.</summary>
    internal List<string> LeftOver(string folder)
    {
        bool Abandoned(string temp)
        {
            if (File.GetLastWriteTimeUtc(temp) >= Started) return false;
            try { using var probe = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete); return true; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.tmp").Where(f => TempName.IsMatch(f) && Abandoned(f)).ToList() : [];
    }

    // A new file, complete on the disk or not there at all (a full disk: half a copy would keep it full).
    private static void WriteNew(string path, Action<Stream> write)
    {
        var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                write(stream);
                stream.Flush(true);
            }
        }
        catch
        {
            File.Delete(path); // this call created it
            throw;
        }
    }

    /// <summary>One line in Admin\Mcp\log\&lt;date&gt;.log: time, tool, job, file, result. Never text content. A refusal
    /// is written only when the log already exists (the log starts with the first change).</summary>
    public void Log(string tool, string? job, string? file, string result, bool change)
    {
        if (!change && !Directory.Exists(LogFolder)) return;
        try
        {
            Directory.CreateDirectory(LogFolder);
            string line = string.Join('\t', DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture), tool, job ?? "-", file ?? "-",
                result.ReplaceLineEndings(" ")) + Environment.NewLine;
            File.AppendAllText(Path.Combine(LogFolder, $"{DateTime.Now:yyyy-MM-dd}.log"), line);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Axicultus.Mcp: the log cannot be written: {ex.Message}");
        }
    }

    /// <summary>The detail behind a refusal whose answer holds only the server's own sentence (a reader's exception may quote
    /// a downloaded file's text): into the log when it exists, and always to the server's error output. Never an answer.</summary>
    public void LogDetail(string tool, string? file, string detail)
    {
        detail = detail.ReplaceLineEndings(" ");
        if (detail.Length > 1000) detail = detail[..1000] + "…";
        Log(tool, null, file, "detail: " + detail, change: false);
        Console.Error.WriteLine($"Axicultus.Mcp: {tool} {file}: {detail}");
    }

    internal int BackupDays => root.ReadSettings()?.BackupDays is int set && set >= 1 ? set : DefaultBackupDays;

    /// <summary>At the first change of a server run: job folders and downloads (the quarantine) whose last change is older
    /// than backupDays (settings, default 90) are deleted. The last change is the newest write of a file in the folder (the
    /// manifest, a backup copy, a download), never earlier than the time in the folder's name, so a preparation that spans
    /// days keeps its originals. <paramref name="keep"/> (the job being written to or restored) is never deleted. Drawn
    /// scores (Admin\Mcp\scores) and their check records (Admin\Mcp\scores\checks) are kept: they are drawn again from.
    /// backupDays below 1 counts as the default; any larger value only keeps more (ages are compared in days, so no value
    /// overflows a date). A purge that fails is logged and never refuses the write that started it.</summary>
    private void PurgeOld(string? keep)
    {
        if (purged) return;
        purged = true;
        try
        {
            int days = BackupDays;
            var folders = new[] { (BackupFolder, JobFolder), (DownloadsFolder, DownloadFolder) }.Where(f => Directory.Exists(f.Item1))
                .SelectMany(f => Directory.EnumerateDirectories(f.Item1).Select(folder => (Folder: folder, Pattern: f.Item2))).ToList();
            var now = DateTime.Now;
            foreach (var (folder, pattern) in folders)
            {
                if (keep is not null && Path.GetFullPath(folder).Equals(Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase)) continue;
                if (pattern.Match(Path.GetFileName(folder)) is not { Success: true } match
                    || !DateTime.TryParseExact(match.Groups["time"].Value, "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var time)
                    || (now - LastChange(folder, time)).TotalDays <= days)
                    continue;
                try { Directory.Delete(folder, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"Axicultus.Mcp: the old folder {folder} cannot be deleted: {ex.Message}");
                }
            }
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or OperationCanceledException))
        {
            Log("purge", null, null, $"failed, nothing more purged in this run ({ex.GetType().Name}: {ex.Message})", change: true);
        }
    }

    private static DateTime LastChange(string folder, DateTime named)
    {
        var last = named;
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)) // (a design draft is in a folder of the job)
                if (File.GetLastWriteTime(file) is var written && written > last) last = written;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return DateTime.MaxValue; } // not read: kept
        return last;
    }

    /// <summary>Every job with a manifest, newest first. A file that cannot be read now (open in another program without
    /// sharing, no access) or a manifest that cannot be read is listed with its Problem; it never hides the other jobs.</summary>
    public IReadOnlyList<BackupJob> List()
    {
        if (!Directory.Exists(BackupFolder)) return [];
        var jobs = new List<BackupJob>();
        var beside = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase); // the temp files of a folder, looked for once
        List<string>? Left(BackupManifest manifest)
        {
            var left = new List<string>();
            foreach (string folder in manifest.Files.Select(f => f.Path).Concat(manifest.Added?.Select(a => a.Path) ?? []).Where(p => DataRoot.LocalPathProblem(p) is null)
                         .Select(p => Path.GetDirectoryName(p)!).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!beside.TryGetValue(folder, out var there))
                {
                    try { there = LeftOver(folder); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { there = []; }
                    beside[folder] = there;
                }
                left.AddRange(there);
            }
            return left.Count > 0 ? left : null;
        }
        foreach (string folder in Directory.EnumerateDirectories(BackupFolder).Where(d => JobFolder.IsMatch(Path.GetFileName(d))).OrderDescending(StringComparer.Ordinal))
        {
            string manifestPath = Path.Combine(folder, "manifest.json");
            if (!File.Exists(manifestPath)) continue;
            BackupManifest manifest;
            try { manifest = ReadManifest(manifestPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                jobs.Add(new(JobFolder.Match(Path.GetFileName(folder)).Groups["id"].Value, folder, Directory.GetCreationTime(folder), null, [], null,
                    $"Its manifest cannot be read now ({ex.GetType().Name}); it cannot be restored until it can."));
                continue;
            }
            jobs.Add(new(manifest.Job, folder, manifest.Created, manifest.Note, manifest.Files.Select(Current).ToList(), manifest.Added?.Select(a => a.Path).ToList(), LeftOver: Left(manifest)));
        }
        return jobs;
    }

    private static BackupFile Current(BackupEntry entry)
    {
        if (DataRoot.LocalPathProblem(entry.Path) is not null || !File.Exists(entry.Path)) return new(entry.Path, entry.Sha256, entry.Length, null);
        try
        {
            using var file = DataRoot.OpenShared(entry.Path); // another length is another file: not read
            return new(entry.Path, entry.Sha256, entry.Length, file.Length == entry.Length && Convert.ToHexString(SHA256.HashData(file)) == entry.Sha256);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new(entry.Path, entry.Sha256, entry.Length, null, "The file is not readable now (open in another program without sharing, or no access).");
        }
    }

    /// <summary>
    /// Puts every file of a job back to its bytes before the job. First every backup copy is checked against its hash and
    /// every file for being writable: one problem and nothing changes. Then the files as they are now go into a new job
    /// (so the restore can be undone the same way), and each file is replaced. Files the job added stay (StillThere: those that are there now);
    /// with nothing else in the job nothing is changed and no backup is made (Backup is null). Skipped, with the reason, and no
    /// hindrance for the others: an added file this job may not change now (<see cref="Editable"/>: replaced by the operator, 30
    /// days old…), and a file whose path leads to another place than when it was backed up. Note: what somebody else wrote over
    /// the job's files, after the job or between two of its writes, and where it is kept; null when nothing is to say.
    /// </summary>
    public (IReadOnlyList<string> Restored, string? Backup, IReadOnlyList<string>? StillThere, string? Note, IReadOnlyList<string> Skipped) Restore(string job)
    {
        if (!JobId.IsMatch(job) || FindJobFolder(job) is not { } folder || !File.Exists(Path.Combine(folder, "manifest.json")))
            throw new McpException($"There is no job '{job}' with a backup. backups() lists them.");
        var manifest = ReadManifest(Path.Combine(folder, "manifest.json"));
        var plan = new List<(string Path, string Copy, BackupEntry Entry, string? AddedIn)>();
        var skipped = new List<string>();
        foreach (var entry in manifest.Files)
        {
            if (DataRoot.LocalPathProblem(entry.Path) is { } problem) throw new McpException($"The backup names '{entry.Path}': {problem}");
            HoldFile(Path.GetFullPath(entry.Path));
            // (another job edited the file under an editableFiles entry: the job that added it still decides)
            string? addedIn = LastAdded(manifest, entry.Path) is null ? entry.AddedIn ?? AdderOf(entry.Path)?.Job : job;
            try
            {
                if (addedIn is not null) Editable(entry.Path, addedIn);
                if (entry.Real is { } then && RealPath(entry.Path) is var leads && !leads.Equals(then, StringComparison.OrdinalIgnoreCase))
                    throw new McpException($"'{entry.Path}' leads through a link to {leads} now, not to {then} as when it was backed up.");
            }
            catch (McpException ex)
            {
                skipped.Add(ex.Message);
                continue;
            }
            string copy = Path.Combine(folder, entry.Backup);
            if (!IsUnder(Path.GetFullPath(copy), folder) || !File.Exists(copy))
                throw new McpException($"The backup copy of '{entry.Path}' ({copy}) is missing; nothing was restored.");
            if (ShaOf(copy) != entry.Sha256) throw new McpException($"The backup copy of '{entry.Path}' does not match its hash; nothing was restored.");
            if (File.Exists(entry.Path)) RefuseHeldOpen(entry.Path);
            else throw new McpException($"'{entry.Path}' no longer exists; nothing was restored. The backup copy is {copy}.");
            plan.Add((entry.Path, copy, entry, addedIn));
        }
        var stillThere = manifest.Added?.Select(a => a.Path).Where(File.Exists).ToList();
        var notes = new List<string>();
        var between = manifest.Files.SelectMany(f => (f.Between ?? []).Select(copy => $"{f.Path} (kept in {Path.Combine(folder, copy)})")).ToList();
        if (between.Count > 0) notes.Add($"Changed outside job {job} between two of its writes; that version is kept: {string.Join(", ", between)}. Tell the operator.");
        string? Note() => notes.Count > 0 ? string.Join(" ", notes) : null;
        if (plan.Count == 0) return ([], null, stillThere, Note(), skipped);
        // The copies of the files as they are now, all of them; what each restored file is larger than the one it replaces; and one temp file at a time. A restore of small files is never held up by a full drive.
        long current = plan.Sum(p => new FileInfo(p.Path).Length);
        if (current + plan.Sum(p => p.Entry.Length) > Limits.Large)
            Limits.RefuseNoRoom("this restore", "Nothing was restored.", large: true,
                [(BackupFolder, current), .. plan.GroupBy(p => Limits.Drive(p.Path)).Select(d => (string.Join(" and ", d.Select(p => p.Path)),
                    d.Sum(p => Math.Max(0, p.Entry.Length - new FileInfo(p.Path).Length)) + d.Max(p => p.Entry.Length)))]);
        PurgeOld(folder); // the first change of a run purges; never the job being restored
        string undo = JobOf(null);
        var changedSince = new List<string>();
        var notKnown = new List<string>();
        var shas = new List<string>();
        foreach (var (path, _, entry, addedIn) in plan)
        {
            RefuseOnAir(); // each copy of a large deck takes seconds
            string sha = ShaOf(path);
            shas.Add(sha);
            Backup(undo, path, sha, $"before restoring job {job}", addedIn);
            if (sha == entry.Sha256) continue;
            if (entry.Real is null) notKnown.Add(path);
            else if (entry.Written?.Contains(sha) != true) changedSince.Add(path);
        }
        var restored = new List<string>();
        for (int i = 0; i < plan.Count; i++)
        {
            var (path, copy, entry, _) = plan[i];
            try
            {
                RefuseOnAir();
                string sha = shas[i], temp = BeginTemp(path);
                try
                {
                    if (Copy(copy, temp) != entry.Sha256) throw new IOException("its backup copy changed during the restore");
                    MarkTemp(temp, entry.Sha256);
                    RecordWritten(undo, path, entry.Sha256);
                    MoveOver(temp, path, sha, () => new IOException("it was changed by another program during the restore"));
                }
                finally { EndTemp(temp); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or McpException)
            {
                // Stopped part-way: each file is either restored or exactly as it was before this restore (Replace moves a
                // complete temp file over it or leaves it); the answer names both groups and the job that undoes the first.
                throw new McpException($"Restoring job {job} stopped at '{path}' ({(ex is McpException ? "" : ex.GetType().Name + ": ")}{ex.Message}). " +
                                       $"Restored: {(restored.Count > 0 ? string.Join(", ", restored) : "none")}. " +
                                       $"Not restored, still as they were before this restore: {string.Join(", ", plan.Skip(i).Select(p => p.Path))}. " +
                                       $"Job {undo} holds every file of job {job} as it was before this restore (backup_restore {undo} undoes the part that was restored); " +
                                       $"backup_restore {job} can be called again once the cause is gone.");
            }
            restored.Add(path);
        }
        if (changedSince.Count > 0)
            notes.Insert(0, $"Changed after job {job} last wrote them (by hand, in an app or by another job), and put back too: {string.Join(", ", changedSince)}. " +
                            $"That later state is kept in backupOfCurrent (job {undo}); tell the operator.");
        if (notKnown.Count > 0)
            notes.Add($"Job {job} was begun by an older server: it is not known whether somebody else changed these files too: {string.Join(", ", notKnown)}. " +
                      $"Their state before this restore is kept in backupOfCurrent (job {undo}).");
        return (restored, undo, stillThere, Note(), skipped);
    }

    /// <summary>Set by tests: runs before the last check of a file that is replaced (its new bytes are in the temp file), in a change and for each file of a restore, and before each list of service_list_save is written.</summary>
    internal Action<string>? BeforeReplace { get; set; }

    /// <summary>Set by tests: runs when the last hash of a file that is replaced is made, before the last look at it.</summary>
    internal Action<string>? AfterLastHash { get; set; }

    /// <summary>Set by tests: runs after each block of a backup copied from the file.</summary>
    internal Action? DuringBackup { get; set; }

    /// <summary>The sizes and the free space the tools go by; a test sets its own.</summary>
    internal DeckLimits Limits { get; set; } = new();

    /// <summary>The clock of the year folder and of the 30 days; a test sets its own.</summary>
    internal Func<DateTime> Now { get; set; } = () => DateTime.Now;
}
