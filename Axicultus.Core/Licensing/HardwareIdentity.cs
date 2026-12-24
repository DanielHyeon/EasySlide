using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace Axicultus.Licensing;

/// <summary>
/// What was read from the PC, as it was read. The Windows calls are the apps' part; nothing is read here.
/// A class and not a record, so that no ToString prints the values.
/// </summary>
public sealed class HardwareReads
{
    /// <summary>
    /// The bytes GetSystemFirmwareTable('RSMB') gave, with its 8-byte header (calling method, major, minor, DMI
    /// revision, 4-byte length) before the table. Null when the read gave nothing: the board then has no value,
    /// whatever the network addresses are.
    /// </summary>
    public byte[]? SmbiosTable { get; init; }

    /// <summary>The serial text of the disk Windows is on.</summary>
    public string? DiskSerial { get; init; }

    /// <summary>MachineGuid of HKLM\SOFTWARE\Microsoft\Cryptography (64-bit view).</summary>
    public string? MachineGuid { get; init; }

    /// <summary>
    /// The permanent addresses of the network cards on the mainboard, 6 bytes each. The lowest one is the board
    /// value only when the table was read and holds neither a usable serial nor a usable UUID.
    /// </summary>
    public IReadOnlyList<byte[]> OnboardNetworkAddresses { get; init; } = [];
}

/// <summary>
/// The three hardware hashes of a PC (mainboard, system disk, operating system) that the accounts service knows
/// the PC by.
///
/// FROZEN: the server keeps the hashes of the day a PC was registered and never updates them. Any change here
/// (a trim, the case, a text on the refuse lists, the byte order of the UUID, the message of the hash) gives
/// every registered PC other hashes, and the churches must release and register each PC again.
/// HardwareIdentityTests pins the recipe with fixed values.
/// </summary>
public sealed class HardwareIdentity
{
    public const string Board = "board";
    public const string Disk = "disk";
    public const string Os = "os";

    // Calling method, major, minor, DMI revision and the 4-byte length before the table.
    private const int SmbiosHeader = 8;

    private static readonly string[] RefusedSerialParts = ["o.e.m", "default", "serial number", "to be filled"];

    private static readonly string[] RefusedSerials =
    [
        "none", "unknown", "invalid", "n/a", "na", "not applicable", "not available", "not specified", "oem",
        "serial", "0123456789", "123456789", "1234567890", "12345678", "bsn12345678901234567", "mb-1234567890",
    ];

    // Firmware defaults as they lie in the table: the AMI one, and 12345678-1234-5678-90AB-CDDEEFAABBCC in both
    // byte orders (a firmware before SMBIOS 2.6 may store the fields in the order of the text).
    private static readonly byte[][] RefusedUuids =
    [
        [0x00, 0x02, 0x00, 0x03, 0x00, 0x04, 0x00, 0x05, 0x00, 0x06, 0x00, 0x07, 0x00, 0x08, 0x00, 0x09],
        [0x78, 0x56, 0x34, 0x12, 0x34, 0x12, 0x78, 0x56, 0x90, 0xAB, 0xCD, 0xDE, 0xEF, 0xAA, 0xBB, 0xCC],
        [0x12, 0x34, 0x56, 0x78, 0x12, 0x34, 0x56, 0x78, 0x90, 0xAB, 0xCD, 0xDE, 0xEF, 0xAA, 0xBB, 0xCC],
    ];

    private HardwareIdentity(IReadOnlyList<string> hashes, IReadOnlyList<string> readHashes,
        IReadOnlyList<string> missingKinds) =>
        (Hashes, ReadHashes, MissingKinds) = (hashes, readHashes, missingKinds);

    /// <summary>
    /// The hashes in the order board, disk, os. Empty unless all three kinds have a value: these are what is sent,
    /// and the server is never called with fewer than three.
    /// </summary>
    public IReadOnlyList<string> Hashes { get; }

    /// <summary>
    /// The hashes of the kinds that have a value, in the order board, disk, os. For the comparison with a held
    /// licence on this PC only: most of the registered hashes can still be there when one kind has no value.
    /// </summary>
    public IReadOnlyList<string> ReadHashes { get; }

    /// <summary>
    /// The kinds with no usable value. When there is one, the server must not be called: it refuses fewer than
    /// three hashes, and a stand-in value would be shared by PCs.
    /// </summary>
    public IReadOnlyList<string> MissingKinds { get; }

    public bool Ok => MissingKinds.Count == 0;

    /// <summary>The kinds with no usable value. Needs no salt, so it can be asked before a sign-in.</summary>
    public static IReadOnlyList<string> MissingKindsOf(HardwareReads? reads) => Missing(Values(reads));

    /// <param name="hardwareSalt">The church's hardware_salt, the text as the server gave it.</param>
    public static HardwareIdentity From(HardwareReads? reads, string hardwareSalt)
    {
        var values = Values(reads);
        var missing = Missing(values);
        var read = new List<string>();
        foreach (var (kind, value) in values)
            if (value is not null) read.Add(Hash(hardwareSalt, kind, value));
        return new(missing.Count > 0 ? [] : read, read, missing);
    }

    private static List<string> Missing((string Kind, string? Value)[] values)
    {
        var missing = new List<string>();
        foreach (var (kind, value) in values)
            if (value is null) missing.Add(kind);
        return missing;
    }

    /// <summary>Lower-case hex of HMAC-SHA256(key = the salt text in UTF-8, message = kind, a line feed, value).</summary>
    public static string Hash(string hardwareSalt, string kind, string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(hardwareSalt);
        return Convert.ToHexStringLower(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(hardwareSalt), Encoding.UTF8.GetBytes(kind + "\n" + value)));
    }

    private static (string Kind, string? Value)[] Values(HardwareReads? reads)
    {
        reads ??= new HardwareReads(); // nothing was read: all three kinds are missing
        return [(Board, BoardValue(reads)), (Disk, DiskValue(reads.DiskSerial)), (Os, OsValue(reads.MachineGuid))];
    }

    private static string? BoardValue(HardwareReads reads)
    {
        // A read that failed is not a PC without a serial: the network address in its place would be another board
        // value for the same PC on that start, and at a registration it would be kept for ever.
        if (reads.SmbiosTable is not { Length: >= SmbiosHeader } table) return null;
        ReadSmbios(table, out string? serial, out string? uuid);
        serial = UsableSerial(serial);
        // A default serial that is on no list is still told apart by a real UUID, so both go into one value.
        if (serial is not null || uuid is not null) return "serial:" + serial + "|uuid:" + uuid;
        return LowestAddress(reads.OnboardNetworkAddresses) is { } address ? "lan:" + address : null;
    }

    private static string? DiskValue(string? serial)
    {
        if (serial is null) return null;
        string value = UpperAscii(serial.Trim(' ', '\0'));
        return value.Length == 0 || IsOneCharacter(value) ? null : value;
    }

    private static string? OsValue(string? machineGuid) =>
        Guid.TryParse(machineGuid, out var guid) && guid != Guid.Empty ? guid.ToString("D") : null;

    /// <summary>
    /// The serial text of the first type 2 structure and the UUID of the first type 1. A structure that does not
    /// fit in the buffer ends the walk; what was read before it counts.
    /// </summary>
    private static void ReadSmbios(byte[] raw, out string? serial, out string? uuid)
    {
        serial = uuid = null;
        uint declared = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(4));
        var table = raw.AsSpan(SmbiosHeader, (int)Math.Min(declared, (uint)(raw.Length - SmbiosHeader)));
        bool boardSeen = false, systemSeen = false;
        int at = 0;
        while (at + 4 <= table.Length)
        {
            byte type = table[at];
            int length = table[at + 1];
            if (length < 4 || at + length > table.Length) return;
            var strings = table[(at + length)..];
            int end = strings.IndexOf("\0\0"u8);
            if (end < 0) return;
            if (type == 2 && !boardSeen)
            {
                boardSeen = true;
                if (length > 7) serial = StringOf(strings[..end], table[at + 7]);
            }
            else if (type == 1 && !systemSeen)
            {
                systemSeen = true;
                if (length >= 0x19) uuid = UsableUuid(table.Slice(at + 8, 16));
            }
            if (type == 127) return;
            at += length + end + 2;
        }
    }

    // The strings of a structure are numbered from 1; 0 means "no string".
    private static string? StringOf(ReadOnlySpan<byte> strings, int index)
    {
        if (index == 0) return null;
        for (int number = 1; ; number++)
        {
            int nul = strings.IndexOf((byte)0);
            // One byte is one character: a byte that is not ASCII stays what it is and never fails.
            if (number == index) return Encoding.Latin1.GetString(nul < 0 ? strings : strings[..nul]);
            if (nul < 0) return null;
            strings = strings[(nul + 1)..];
        }
    }

    private static string? UsableSerial(string? raw)
    {
        if (raw is null) return null;
        string serial = UpperAscii(raw.Trim(' ', '\0'));
        if (serial.Length < 4 || IsOneCharacter(serial)) return null;
        foreach (string part in RefusedSerialParts)
            if (serial.Contains(part, StringComparison.OrdinalIgnoreCase)) return null;
        foreach (string whole in RefusedSerials)
            if (serial.Equals(whole, StringComparison.OrdinalIgnoreCase)) return null;
        return serial;
    }

    // In table order, which is not the order of the text Windows shows (its first three fields are swapped).
    private static string? UsableUuid(ReadOnlySpan<byte> uuid)
    {
        if (uuid.IndexOfAnyExcept(uuid[0]) < 0) return null;
        foreach (byte[] refused in RefusedUuids)
            if (uuid.SequenceEqual(refused)) return null;
        return Convert.ToHexString(uuid);
    }

    private static string? LowestAddress(IReadOnlyList<byte[]>? addresses)
    {
        byte[]? lowest = null;
        foreach (byte[] address in addresses ?? [])
        {
            if (address is not { Length: 6 }) continue;
            if (address.AsSpan().IndexOfAnyExcept((byte)0x00) < 0 || address.AsSpan().IndexOfAnyExcept((byte)0xFF) < 0)
                continue;
            if (lowest is null || address.AsSpan().SequenceCompareTo(lowest) < 0) lowest = address;
        }
        return lowest is null ? null : Convert.ToHexString(lowest);
    }

    private static bool IsOneCharacter(string text) => text.AsSpan().IndexOfAnyExcept(text[0]) < 0;

    // Only a to z. What ToUpperInvariant does with other letters depends on the globalization mode .NET runs in
    // (ICU or NLS: U+00B5 differs), and one PC must give one value under both.
    private static string UpperAscii(string text) =>
        string.Create(text.Length, text, static (upper, source) =>
        {
            for (int at = 0; at < source.Length; at++)
                upper[at] = source[at] is >= 'a' and <= 'z' ? (char)(source[at] - ('a' - 'A')) : source[at];
        });
}
