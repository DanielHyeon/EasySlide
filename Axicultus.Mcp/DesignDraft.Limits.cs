using System.IO.Compression;
using System.Runtime.ExceptionServices;
using System.Xml;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>What keeps a comparison from ending the server or holding it (a122, third review): how many parts a file may have and how deep one may name
/// another, how many runs and letters it may hold, a thread with room for whatever the reader still calls itself for, and an end after a time.</summary>
public static partial class DesignDraft
{
    private const int MostParts = 20_000, DeepestPart = 256, Stack = 256 << 20, MostRuns = 100_000, MostLetters = 5_000_000;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    /// <summary>Asked wherever a file decides how often something is done.</summary>
    [ThreadStatic] private static CancellationToken stop;

    private static T Within<T>(TimeSpan limit, Func<T> work)
    {
        var cancel = new CancellationTokenSource(); // (never disposed: a thread that is late still asks it)
        T result = default!;
        ExceptionDispatchInfo? failure = null;
        var thread = new Thread(() =>
        {
            stop = cancel.Token;
            try { result = work(); }
            catch (Exception ex) { failure = ExceptionDispatchInfo.Capture(ex); }
        }, Stack) { IsBackground = true, Name = "Axicultus.Mcp design_draft" };
        thread.Start();
        if (!thread.Join(limit))
        {
            cancel.Cancel();
            thread.Join(TimeSpan.FromSeconds(5)); // (one step of the Open XML reader cannot be stopped in its middle: it ends in the background)
            throw new McpException($"The deck and the draft are too large to compare: it was not done after {limit.TotalSeconds:0.#} seconds, and nothing was drafted. " +
                                   "Look for what makes them so large (one SmartArt or chart copied very often, thousands of shapes), or split the deck.");
        }
        failure?.Throw();
        return result;
    }

    // How many parts, and over how many relationships the farthest one is reached: counted with a queue, before anything that calls itself for each step.
    private static void CheckParts(Stream package, string what)
    {
        package.Position = 0;
        var names = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        using (var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true))
        {
            static bool Relations(ZipArchiveEntry entry) => entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
            if (zip.Entries.Count(e => !Relations(e)) is > MostParts and var count)
                throw new McpException($"{what} is not taken: it has {count} parts, more than {MostParts}, which no presentation has.");
            foreach (var entry in zip.Entries.Where(Relations))
            {
                string source = entry.FullName[..^".rels".Length].Replace("_rels/", "", StringComparison.OrdinalIgnoreCase);
                if (!Uri.TryCreate("http://package/" + source, UriKind.Absolute, out var from)) continue;
                if (!names.TryGetValue(Name(from), out var targets)) targets = names[Name(from)] = [];
                using var stream = entry.Open();
                using var reader = XmlReader.Create(stream, Safe);
                try
                {
                    while (reader.Read())
                        if (reader.NodeType == XmlNodeType.Element && reader.GetAttribute("Target") is { } target && reader.GetAttribute("TargetMode") != "External" && Uri.TryCreate(from, target, out var to))
                            targets.Add(Name(to));
                }
                catch (XmlException) { } // (said when the file is opened)
            }
        }
        // One name for a part, however the file writes it: "p%20.bin" and "p .bin", "a/../b" and "b".
        static string Name(Uri uri) => Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/');

        var steps = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [""] = 0 };
        var next = new Queue<string>([""]);
        while (next.TryDequeue(out string? part))
            foreach (string target in names.GetValueOrDefault(part) ?? [])
            {
                if (!steps.TryAdd(target, steps[part] + 1)) continue;
                if (steps[target] > DeepestPart)
                    throw new McpException($"{what} is not taken: its parts name one another over more than {DeepestPart} steps (to {target}), which no program writes. When the deck itself has this, it is not redesigned through this server.");
                next.Enqueue(target);
            }
    }
}
