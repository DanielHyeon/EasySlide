using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Interop;

namespace Axicultus.Wpf.Captions;

public sealed record CaptionRecovery(int Version, long Revision, string Plan, string Draft, string? DeckPath,
    int Slide, string Box, Dictionary<int, string> Overrides, CaptionTake[] History, JsonElement[] Items, int SelectedIndex = -1,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Folder = null);

/// <summary>
/// One writer per editor. Each submitted snapshot owns its collections. The worship order's items are kept as the host
/// wrote them (<see cref="ICaptionQueueRecovery"/>); isItem is the host's check of one (a file with a damaged item is
/// not used: its backup is). Without it any JSON object is an item.
/// A draft belongs to a list's name (its plan) in a working folder: the host's folder is part of the file's name. Without a
/// folder (a host that names none, and every draft before a120) the file is the name's alone; <see cref="Claim"/> takes such a one over.
/// </summary>
public sealed class CaptionRecoveryStore(string directory, Func<JsonElement, bool>? isItem = null) : IDisposable
{
    private readonly string _directory = directory;
    private readonly Func<JsonElement, bool> _isItem = isItem ?? (item => item.ValueKind == JsonValueKind.Object);
    private readonly Lock _sync = new();
    private Task _tail = Task.CompletedTask;

    private readonly Lock _files = new(); // a read may move an older draft

    private string PathFor(string plan, string? folder) => Path.Combine(_directory, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.IsNullOrWhiteSpace(folder) ? plan : plan + "\n" + FolderIdentity(folder, DriveTargets.Of)))) + ".json");

    /// <summary>One text for one folder, however it is written: letter case, a last separator, "..", a mapped or substituted
    /// drive. By the text and the drive table alone, so a folder that is gone keeps its own.</summary>
    internal static string FolderIdentity(string folder, Func<string, string?> driveTarget)
    {
        try
        {
            string full = Path.GetFullPath(folder.Trim());
            for (int hop = 0; hop < 5 && full is [_, ':', ..] && driveTarget(full[..2]) is { Length: > 0 } target; hop++)
                full = Path.GetFullPath(target.TrimEnd('\\') + full[2..]);
            return Path.TrimEndingDirectorySeparator(full).ToUpperInvariant();
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return folder.Trim().ToUpperInvariant(); }
    }

    // A draft without a folder in its file name (an earlier build's) goes to the first folder in which its list's name is open:
    // moved, so no second folder has it, and never deleted. One that names another folder stays for that one. A newer one than
    // the folder's own (the earlier build ran in between) comes before it, which stays as the backup.
    // Returns the file to read: the old one when it is damaged (told, as ever) or cannot be moved.
    private string Claim(string plan, string? folder)
    {
        string own = PathFor(plan, folder), old = PathFor(plan, null);
        if (own == old || !File.Exists(old) && !File.Exists(old + ".bak")) return own;
        bool has = File.Exists(own) || File.Exists(own + ".bak");
        try
        {
            if (has && Written(old) <= Written(own)) return own;
            var latest = TryRead(old, plan, out _);
            if ((latest ?? TryRead(old + ".bak", plan, out _)) is not { } entry) return has ? own : old;
            if (entry.Folder is { } other && FolderIdentity(other, DriveTargets.Of) != FolderIdentity(folder!, DriveTargets.Of)) return own;
            if (!has)
            {
                if (File.Exists(old + ".bak")) File.Move(old + ".bak", own + ".bak");
                if (File.Exists(old)) File.Move(old, own);
                return own;
            }
            string from = latest != null ? old : old + ".bak";
            if (File.Exists(own)) File.Replace(from, own, own + ".bak");
            else File.Move(from, own);
            File.Delete(old); // (what is left is the same draft, damaged or one save older)
            File.Delete(old + ".bak");
            return own;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.WriteLine(ex);
            return File.Exists(old) || File.Exists(old + ".bak") ? old : own;
        }
    }

    private static DateTime Written(string path) => File.GetLastWriteTimeUtc(File.Exists(path) ? path : path + ".bak");

    /// <summary>The draft of a list's name in a working folder (null: the host names none).</summary>
    public CaptionRecovery? Read(string plan, string? folder = null)
    {
        lock (_files) return ReadFile(Claim(plan, folder), plan);
    }

    private CaptionRecovery? ReadFile(string path, string plan)
    {
        var current = TryRead(path, plan, out var error);
        if (current != null) return current;
        var backup = TryRead(path + ".bak", plan, out var backupError);
        if (backup == null && (error ?? backupError) is { } cause)
            throw new InvalidDataException(CaptionText.Get("CaptionConsole", "RecoveryUnreadable"), cause);
        return backup;
    }

    private CaptionRecovery? TryRead(string path, string plan, out Exception? error)
    {
        error = null;
        if (!File.Exists(path)) return null;
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var entry = JsonSerializer.Deserialize<CaptionRecovery>(input);
            if (entry is not { Version: 1, Draft: not null, Overrides: not null, History: not null, Items: not null } || entry.Plan != plan)
                throw new InvalidDataException(CaptionText.Get("CaptionConsole", "RecoveryUnsupported"));
            if (entry.Items.Any(item => !_isItem(item)) ||
                entry.History.Any(take => take?.Text is null) || entry.Overrides.ContainsValue(null!))
                throw new InvalidDataException(CaptionText.Get("CaptionConsole", "RecoveryDamaged"));
            return entry;
        }
        catch (Exception ex) when (ex is JsonException or IOException or InvalidDataException)
        {
            error = ex;
            return null;
        }
    }

    public Task SaveAsync(CaptionRecovery snapshot)
    {
        lock (_sync) return _tail = _tail.ContinueWith(_ => Write(snapshot),
            default, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    internal Task SaveQueueAsync(string plan, JsonElement[] items, int selected, string? folder = null)
    {
        lock (_sync) return _tail = _tail.ContinueWith(_ =>
        {
            var previous = Read(plan, folder) ?? new CaptionRecovery(1, 0, plan, "", null, 1, "", [], [], []);
            Write(previous with { Revision = previous.Revision + 1, Items = items, SelectedIndex = selected, Folder = folder });
        }, default, TaskContinuationOptions.None, TaskScheduler.Default);
    }

    public void Dispose()
    {
        Task last;
        lock (_sync) last = _tail;
        try { last.GetAwaiter().GetResult(); }
        catch (Exception error) { System.Diagnostics.Trace.WriteLine(error); }
    }

    private void Write(CaptionRecovery snapshot)
    {
        lock (_files) WriteFile(snapshot);
    }

    private void WriteFile(CaptionRecovery snapshot)
    {
        Directory.CreateDirectory(_directory);
        Claim(snapshot.Plan, snapshot.Folder); // (what the folder has before this one is then the backup)
        var path = PathFor(snapshot.Plan, snapshot.Folder);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var previous = TryRead(path, snapshot.Plan, out _);
            var lastGood = previous ?? TryRead(path + ".bak", snapshot.Plan, out _);
            if (lastGood != null && snapshot.Revision <= lastGood.Revision)
                snapshot = snapshot with { Revision = lastGood.Revision + 1 };
            using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, snapshot);
                output.Flush(true);
            }
            if (previous != null) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path, overwrite: true);
        }
        finally { File.Delete(temp); }
    }
}
