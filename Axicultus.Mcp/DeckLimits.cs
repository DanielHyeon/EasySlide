using System.Runtime.InteropServices;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>
/// How large a deck may be and the room its work needs on the drives (the user's decision of 2026-12-25: 64 MB is no limit for a
/// deck). A deck is worked on as a file, never whole in memory; what one XML part or one picture may take stays
/// <see cref="DataRoot.InflateLimit"/>. Tests set smaller figures.
/// </summary>
internal sealed partial record DeckLimits
{
    private const long Mb = 1024 * 1024;

    /// <summary>The largest deck that is edited or drawn. Reading has no limit.</summary>
    public long Edited { get; init; } = 2048 * Mb;

    /// <summary>From here on an answer says what the size of a deck costs.</summary>
    public long Large { get; init; } = 64 * Mb;

    /// <summary>The free bytes where a path is or will be: a drive, a drive mounted in a folder, a share. Null when it cannot be learned.</summary>
    public Func<string, long?> FreeSpace { get; init; } = path =>
        Folder(path) is { } folder && GetDiskFreeSpaceEx(folder, out ulong free, out _, out _) ? (long)Math.Min(free, long.MaxValue) : null;

    /// <summary>What tells one drive from another: two paths with the same answer share their free bytes (also a share of a drive and its letter).</summary>
    public Func<string, string> Drive { get; init; } = path =>
    {
        if (Folder(path) is not { } folder) return path;
        var root = new char[folder.Length + 2];
        if (!GetVolumePathName(folder, root, (uint)root.Length)) return Path.GetPathRoot(path) ?? path;
        return GetVolumeInformation(root, null, 0, out uint serial, out _, out _, null, 0) && serial != 0 ? serial.ToString("X8") : new string(root).TrimEnd('\0').ToUpperInvariant();
    };

    // Kept free when a large deck is worked on: the apps, the job's backups and PowerPoint's temporary files write on the same drives.
    private const long Margin = 500 * Mb;

    /// <summary>Refuses a deck over <see cref="Edited"/>, the pictures that go into it counted.</summary>
    public void RefuseTooLarge(string path, long length, long pictures = 0)
    {
        if (length + pictures <= Edited) return;
        throw new McpException((pictures > 0 ? $"With the pictures the deck would be up to {Up(length + pictures)} MB" : $"'{path}' is {Up(length)} MB") +
                               $"; a deck over {Edited / Mb} MB is not edited or drawn here, because that takes about the deck's size in memory. " +
                               $"{(pictures > 0 ? "Use fewer or smaller pictures." : path.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase) ? "Do it in PowerPoint; pptx_read still reads it." : "Do it in PowerPoint.")} Nothing was changed.");
    }

    /// <summary>Refuses the finished deck when it is over <see cref="Edited"/>: a picture can take more room in the deck than its file.</summary>
    public void RefuseGrown(string path, long length)
    {
        if (length > Edited)
            throw new McpException($"With this edit '{path}' would be {Up(length)} MB; a deck over {Edited / Mb} MB is not edited or drawn here (a picture can take more room in " +
                                   "the deck than its file has). Use fewer or smaller pictures. Nothing was changed.");
    }

    /// <summary>Refuses work for which a drive has too little room: the bytes each file needs, added up per drive, and for
    /// <paramref name="large"/> work the margin. Where the free space cannot be learned small work goes on (a full drive then fails while a temp
    /// file is written, and nothing is changed) and large work is refused. <paramref name="nothing"/>: the sentence that says what did not happen.</summary>
    public void RefuseNoRoom(string work, string nothing, bool large, params (string Path, long Bytes)[] files)
    {
        foreach (var drive in files.GroupBy(f => Drive(f.Path)))
        {
            string where = string.Join(" and ", drive.Select(f => f.Path));
            long bytes = drive.Sum(f => f.Bytes), needed = large ? bytes + Margin : bytes;
            if (FreeSpace(drive.First().Path) is not long free)
            {
                if (!large) continue;
                throw new McpException($"The free space of the drive of {where} cannot be learned, and {work} needs {Up(needed)} MB there. {nothing}");
            }
            if (free < needed)
                throw new McpException($"The drive of {where} has {free / Mb} MB free, and {work} needs {Up(needed)} MB there" +
                                       $"{(large ? $" ({Up(bytes)} MB for its files and {Margin / Mb} MB to spare)" : "")}. The operator has to make room first. {nothing}");
        }
    }

    /// <summary>The size of the picture files named, without opening one; a path that is not on this PC's drives, or goes through a link the
    /// picture is refused for (PictureFile.Load), counts nothing.</summary>
    public static long PictureBytes(IEnumerable<string?> pictures) =>
        pictures.Where(p => DataRoot.LocalPathProblem(p) is null && JobStore.LinkProblem(Path.GetFullPath(p!)) is null && File.Exists(p)).Sum(p => new FileInfo(p!).Length);

    // The folder of the path that is there already, with a backslash at its end, as Windows takes it at any length.
    private static string? Folder(string path)
    {
        string? at = path;
        while (at is not null && !Directory.Exists(at)) at = Path.GetDirectoryName(at);
        if (at is null) return null;
        at = Path.GetFullPath(at);
        if (!Path.EndsInDirectorySeparator(at)) at += "\\";
        if (at.Length < 248) return at;
        return at.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + at[2..] : @"\\?\" + at;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetDiskFreeSpaceEx(string folder, out ulong free, out ulong size, out ulong allFree);

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumePathNameW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetVolumePathName(string path, [Out] char[] root, uint length);

    [LibraryImport("kernel32.dll", EntryPoint = "GetVolumeInformationW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetVolumeInformation([In] char[] root, [Out] char[]? name, uint nameLength, out uint serial, out uint longest, out uint flags, [Out] char[]? system, uint systemLength);

    private static long Up(long bytes) => (bytes + Mb - 1) / Mb;
}
