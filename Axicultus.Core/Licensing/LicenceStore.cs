using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace Axicultus.Licensing;

/// <summary>What a registered PC keeps between starts.</summary>
/// <param name="LastServerTime">The issued_at of the newest licence ever accepted (Unix seconds).</param>
/// <param name="LatestTime">The furthest time this PC is known to have reached (Unix seconds).</param>
public sealed record LicenceStoreState(
    string DeviceId,
    string DeviceToken,
    string Licence,
    string HardwareSalt,
    long LastServerTime,
    long LatestTime)
{
    // The device token and the salt must not reach a log through a record's printed members.
    public override string ToString() => nameof(LicenceStoreState);
}

/// <summary>
/// The licence state of this PC in one small JSON file. The folder is the caller's choice and there is no default:
/// a fixed place would be the real profile in every test and harness run, and both apps must share one file, or
/// each registration ends the other app's device token.
/// </summary>
// shortcut: the device token is kept as plain text (the server checks the hardware at every renewal, and a changed
// program is the limit the design accepts); protect it with DPAPI in the apps if the operator asks.
public sealed class LicenceStore
{
    public const string FileName = "licence-state.json";
    public const int FormatVersion = 1;

    // The other app, or a scanner, holds the file for a moment only. Without these tries a start at that moment
    // would find "no state" and ask the member to register again, and a renewal would not be kept.
    private const int Tries = 5;
    private static readonly TimeSpan BetweenTries = TimeSpan.FromMilliseconds(20);

    // Two programs write the file: each reads it and writes a changed copy back. The lock keeps one of them from
    // writing back a copy that is older than what the other one wrote. A write under it takes milliseconds.
    // (The tests that are about the order of two programs wait longer: a PC under load can take a second for nothing.)
    internal TimeSpan LockWait { get; init; } = TimeSpan.FromSeconds(1);

    private readonly string _folder;
    private readonly string _path;
    private readonly Action<TimeSpan> _wait;

    /// <param name="wait">How the time between two tries at a held file is spent; the tests give their own.</param>
    public LicenceStore(string folder, Action<TimeSpan>? wait = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        _folder = folder;
        _path = Path.Combine(folder, FileName);
        _wait = wait ?? Thread.Sleep;
    }

    /// <summary>
    /// The kept state. Null when the file is missing or not in this format, and when it still cannot be opened
    /// after a few tries.
    /// </summary>
    public LicenceStoreState? Read()
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                byte[] content;
                // Shared for everything: so a file that another program holds open for writing or deleting is still
                // read. It does not let the other app's write through while this read lasts; the tries of Write do.
                using (var stream = new FileStream(_path, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                {
                    if (stream.Length > Array.MaxLength) return null; // no state file is that long
                    content = new byte[stream.Length];
                    stream.ReadExactly(content);
                }
                var file = JsonSerializer.Deserialize<FileContent>(content);
                if (file is not { Version: FormatVersion }) return null;
                if (string.IsNullOrWhiteSpace(file.DeviceId) || string.IsNullOrWhiteSpace(file.DeviceToken)
                    || string.IsNullOrWhiteSpace(file.Licence) || string.IsNullOrEmpty(file.HardwareSalt))
                    return null;
                return new(file.DeviceId, file.DeviceToken, file.Licence, file.HardwareSalt, file.LastServerTime,
                    file.LatestTime);
            }
            // Waiting does not change these.
            catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException or JsonException
                or NotSupportedException or ArgumentException)
            {
                return null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (attempt == Tries) return null;
                _wait(BetweenTries);
            }
        }
    }

    /// <summary>
    /// Replaces the file as a whole: a new file beside it, flushed to the disk, then moved over the old one, so
    /// a power cut leaves the old state or the new one. False when the file could not be written.
    /// </summary>
    public bool Write(LicenceStoreState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Update(_ => state);
    }

    /// <summary>
    /// Reads the state, makes the next one of it and writes that, all under one hold of the lock: what another program
    /// writes comes before or after, never between. False when the file could not be written.
    /// </summary>
    /// <param name="next">
    /// Is given the kept state, null when there is none. Its answer null keeps the file as it is. It must not throw.
    /// </param>
    internal bool Update(Func<LicenceStoreState?, LicenceStoreState?> next)
    {
        using var held = Enter();
        // Also without the lock: a registration is not dropped because another program is slow. What that program
        // writes between this read and this write is then lost, and with it a later time of the server.
        return next(Read()) is not { } state || WriteFile(state);
    }

    /// <summary>
    /// Writes what a start made of the state it had read, unless another program has registered this PC or taken a
    /// newer licence since: then the file is the newer one and stays, and the answer is true, because the next start
    /// finds a state that is at least as good. False when the file could not be written.
    /// </summary>
    /// <param name="read">The state as the start read it, before it asked the server.</param>
    internal bool WriteUnlessReplaced(LicenceStoreState read, LicenceStoreState next)
    {
        using var held = Enter();
        if (Read() is { } now)
        {
            if (now.DeviceToken != read.DeviceToken || now.LastServerTime > read.LastServerTime) return true;
            // The other program may have counted its open time meanwhile. Only an answer that told the time (a later
            // LastServerTime) may make the latest time smaller.
            if (next.LastServerTime == now.LastServerTime && now.LatestTime > next.LatestTime)
                next = next with { LatestTime = now.LatestTime };
        }
        return WriteFile(next);
    }

    private bool WriteFile(LicenceStoreState state)
    {
        string temp = _path + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(new FileContent
            {
                Version = FormatVersion,
                DeviceId = state.DeviceId,
                DeviceToken = state.DeviceToken,
                Licence = state.Licence,
                HardwareSalt = state.HardwareSalt,
                LastServerTime = state.LastServerTime,
                LatestTime = state.LatestTime,
            });
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(json);
                stream.Flush(flushToDisk: true);
            }
            // Windows refuses the move while any program has the old file open, whatever sharing it asked for.
            for (int attempt = 1; ; attempt++)
            {
                try
                {
                    File.Move(temp, _path, overwrite: true);
                    return true;
                }
                catch (Exception e) when (e is (IOException or UnauthorizedAccessException) && attempt < Tries)
                {
                    _wait(BetweenTries);
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException)
        {
            try { File.Delete(temp); }
            catch (Exception again) when (again is IOException or UnauthorizedAccessException or NotSupportedException
                or ArgumentException) { }
            return false;
        }
    }

    /// <summary>
    /// Moves the latest time forward while a program is open, so that a PC clock set back later is seen. Two programs
    /// that are open together count the same time once: each gives a point in time (its start plus all its open
    /// seconds) and the later one is kept. The PC clock has no part in it: it is judged at a start, and a clock that
    /// is wrong for a moment while a program is open must not stay in the file.
    /// </summary>
    /// <param name="since">The state the caller counts from; null: it has none yet, and nothing is moved.</param>
    /// <param name="secondsOpen">All seconds since the caller read <paramref name="since"/>, from a count that only rises.</param>
    /// <returns>
    /// The state as it is now kept, null when it cannot be read. When its DeviceId or LastServerTime is not that of
    /// <paramref name="since"/>, the server's answer has replaced the state: the caller counts on from the new one.
    /// </returns>
    public LicenceStoreState? MoveLatestTimeForward(LicenceStoreState? since, long secondsOpen)
    {
        using var held = Enter();
        if (Read() is not { } state) return null;
        // Another program is writing. The next call gives a later time, so nothing is lost by leaving this one out. At
        // the close there is no next call: the open time since the last one is lost, as when the program is killed.
        if (held is null) return state;
        // Open time from before a new answer of the server is not added: it would bring back the wrong time that the
        // answer has put right.
        if (since is null || since.DeviceId != state.DeviceId || since.LastServerTime != state.LastServerTime)
            return state;
        long latest = LatestTime(state.LatestTime, since.LatestTime, secondsOpen);
        if (latest == state.LatestTime) return state;
        var moved = state with { LatestTime = latest };
        return WriteFile(moved) ? moved : state;
    }

    /// <summary>The later of the kept time and the time counted from plus the open time. Never earlier than the kept time.</summary>
    public static long LatestTime(long kept, long countedFrom, long secondsOpen)
    {
        long counted = Math.Max(0, secondsOpen);
        return Math.Max(kept, countedFrom > long.MaxValue - counted ? long.MaxValue : countedFrom + counted);
    }

    /// <summary>The name of the lock of the state file in a folder, the same for every way the folder is written.</summary>
    internal static string LockName(string folder) => @"Local\Axicultus.Licence." + Convert.ToHexString(SHA256.HashData(
        Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).ToUpperInvariant())));

    /// <summary>The lock, held until it is disposed on the same thread; null when it was not had in time.</summary>
    private Held? Enter()
    {
        Mutex? mutex = null;
        try
        {
            mutex = new Mutex(false, LockName(_folder));
            if (mutex.WaitOne(LockWait)) return new(mutex);
        }
        // The other program ended inside. The file is whole (a write is one move), and the lock is had.
        catch (AbandonedMutexException)
        {
            return new(mutex!);
        }
        // The start check and the open time count never throw, so neither does this.
        catch (Exception) { }
        mutex?.Dispose();
        return null;
    }

    private sealed class Held(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }

    private sealed class FileContent
    {
        [JsonPropertyName("version")] public int Version { get; init; }
        [JsonPropertyName("device_id")] public string? DeviceId { get; init; }
        [JsonPropertyName("device_token")] public string? DeviceToken { get; init; }
        [JsonPropertyName("licence")] public string? Licence { get; init; }
        [JsonPropertyName("hardware_salt")] public string? HardwareSalt { get; init; }
        [JsonPropertyName("last_server_time")] public long LastServerTime { get; init; }
        [JsonPropertyName("latest_time")] public long LatestTime { get; init; }
    }
}
