using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>
/// How large a deck may be and the room its work needs on the drives (the user's decision of 2026-12-25: 64 MB is no limit for a
/// deck). A deck is worked on as a file, never whole in memory; what one XML part or one picture may take stays
/// <see cref="DataRoot.InflateLimit"/>. Tests set smaller figures.
/// </summary>
internal sealed record DeckLimits
{
    private const long Mb = 1024 * 1024;

    /// <summary>The largest deck that is edited or drawn. Reading has no limit.</summary>
    public long Edited { get; init; } = 2048 * Mb;

    /// <summary>From here on an answer says what the size of a deck costs.</summary>
    public long Large { get; init; } = 64 * Mb;

    /// <summary>The free bytes of the drive a path is on.</summary>
    public Func<string, long> FreeSpace { get; init; } = path => new DriveInfo(path[..1]).AvailableFreeSpace;

    // Kept free: the apps, the job's backups and PowerPoint's temporary files write on the same drives.
    private const long Margin = 500 * Mb;

    /// <summary>Refuses a deck over <see cref="Edited"/>, the pictures that go into it counted.</summary>
    public void RefuseTooLarge(string path, long length, long pictures = 0)
    {
        if (length + pictures <= Edited) return;
        throw new McpException((pictures > 0 ? $"With the pictures the deck would be up to {Up(length + pictures)} MB" : $"'{path}' is {Up(length)} MB") +
                               $"; a deck over {Edited / Mb} MB is not edited or drawn here, because that takes about the deck's size in memory. " +
                               $"{(pictures > 0 ? "Use fewer or smaller pictures." : "Do it in PowerPoint; pptx_read still reads it.")} Nothing was changed.");
    }

    /// <summary>Refuses work for which a drive has too little room: the bytes each file needs, added up per drive, and the margin.
    /// <paramref name="nothing"/>: the sentence that says what did not happen.</summary>
    public void RefuseNoRoom(string work, string nothing, params (string Path, long Bytes)[] files)
    {
        foreach (var drive in files.GroupBy(f => char.ToUpperInvariant(f.Path[0])))
        {
            long bytes = drive.Sum(f => f.Bytes), free = FreeSpace(drive.First().Path);
            if (free < bytes + Margin)
                throw new McpException($"The drive of {string.Join(" and ", drive.Select(f => f.Path))} has {free / Mb} MB free, and {work} needs {Up(bytes + Margin)} MB there " +
                                       $"({Up(bytes)} MB for its files and {Margin / Mb} MB to spare). The operator has to make room first. {nothing}");
        }
    }

    /// <summary>The size of the picture files named, without opening one or touching a path that is not on this PC's drives.</summary>
    public static long PictureBytes(IEnumerable<string?> pictures) =>
        pictures.Where(p => DataRoot.LocalPathProblem(p) is null && File.Exists(p)).Sum(p => new FileInfo(p!).Length);

    private static long Up(long bytes) => (bytes + Mb - 1) / Mb;
}
