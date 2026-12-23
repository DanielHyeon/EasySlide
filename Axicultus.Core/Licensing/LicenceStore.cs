using System;
using System.IO;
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
// shortcut: no lock between two programs that write the file at once (the later write wins, and the next renewal
// brings back a licence that was lost); add a named mutex when both apps run and count open time together.
public sealed class LicenceStore
{
    public const string FileName = "licence-state.json";
    public const int FormatVersion = 1;

    // The other app, or a scanner, holds the file for a moment only. Without these tries a start at that moment
    // would find "no state" and ask the member to register again, and a renewal would not be kept.
    private const int Tries = 5;
    private static readonly TimeSpan BetweenTries = TimeSpan.FromMilliseconds(20);

    private readonly string _path;
    private readonly Action<TimeSpan> _wait;

    /// <param name="wait">How the time between two tries at a held file is spent; the tests give their own.</param>
    public LicenceStore(string folder, Action<TimeSpan>? wait = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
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
                // Shared for everything, so that this read does not stand in the way of the other app's write.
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
    /// Moves the latest time forward while the program is open, so that a PC clock set back later is seen.
    /// Null when there is no state; else the state as it is now kept.
    /// </summary>
    /// <param name="secondsOpen">Seconds the program was open since the last call, from a count that only rises.</param>
    public LicenceStoreState? MoveLatestTimeForward(DateTimeOffset pcClock, long secondsOpen)
    {
        if (Read() is not { } state) return null;
        long latest = LatestTime(state.LatestTime, pcClock.ToUnixTimeSeconds(), secondsOpen);
        if (latest == state.LatestTime) return state;
        var moved = state with { LatestTime = latest };
        return Write(moved) ? moved : state;
    }

    /// <summary>The later of the PC clock and the kept time plus the open time. Never earlier than the kept time.</summary>
    public static long LatestTime(long latestTime, long pcClock, long secondsOpen)
    {
        long counted = Math.Max(0, secondsOpen);
        long byOpenTime = latestTime > long.MaxValue - counted ? long.MaxValue : latestTime + counted;
        return Math.Max(pcClock, byOpenTime);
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
