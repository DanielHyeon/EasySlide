using System.ComponentModel;
using System.Globalization;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Axicultus.Mcp;

public sealed record RenderedSlide(int Slide, string Png, int Width, int Height);

public sealed record PptxRenderResult(string Path, string Folder, int SlideCount, IReadOnlyList<RenderedSlide> Slides, string? PicturesNote);

/// <summary>
/// pptx_render (task 2.8): slide pictures drawn by PowerPoint, so an agent can see whether text overflows. The deck is
/// copied to a temp folder first and PowerPoint opens the copy read-only without a window: no lock file ever appears
/// beside the user's deck. Pictures go to %TEMP%\Axicultus.Mcp\render-&lt;id&gt;\; folders older than a day are removed
/// at the next render. Changes no file of the user's.
/// </summary>
[McpServerToolType]
public sealed class RenderTools(PowerPointHost host)
{
    public const int Width = 1920;

    public static string RenderRoot => Path.Combine(Path.GetTempPath(), "Axicultus.Mcp");

    [McpServerTool(Name = "pptx_render", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Draws slides of a .pptx or .ppt as PNG pictures with PowerPoint (1920 px wide), to see whether text fits its box. " +
                 "PowerPoint opens a temp copy read-only without a window; the deck itself is never opened. The answer has the picture " +
                 "files and shows up to 8 of them; for more, call again with slides. Refused while a show is on air, while a " +
                 "PowerPoint slide show runs, and on a PC without PowerPoint. .pptm and a deck that needs a password to open are refused.")]
    public CallToolResult PptxRender(
        [Description("Full path of the .pptx or .ppt file, on a drive of this PC.")] string path,
        [Description("Which slides, e.g. \"3,5-7\"; all when left out.")] string? slides = null) =>
        ReadTools.Answer($"'{path}'", () =>
        {
            var (result, pngs) = Render(host, path, slides);
            return PictureAnswer.Create(result, pngs);
        }, "cannot be drawn", file: path);

    internal static (PptxRenderResult Result, IEnumerable<byte[]> Pngs) Render(PowerPointHost host, string path, string? slides)
    {
        DataRoot.CheckFile(path, ".pptx", ".ppt");
        if (!string.IsNullOrWhiteSpace(slides)) Ranges(slides); // the form of the list, before PowerPoint starts
        Refused(host.RefuseNow);
        if (new FileInfo(path).Length > DataRoot.InflateLimit)
            throw new McpException($"'{path}' is larger than {DataRoot.InflateLimit / (1024 * 1024)} MB; it is not drawn.");
        byte[] bytes = DataRoot.ReadShared(path);
        if (Path.GetExtension(path).Equals(".pptx", StringComparison.OrdinalIgnoreCase)) PptxReader.CheckPartSizes(bytes);

        RemoveOld();
        string folder = Path.Combine(RenderRoot, "render-" + Guid.NewGuid().ToString("N")[..8]);
        string copyFolder = Path.Combine(folder, "deck");
        Directory.CreateDirectory(copyFolder);
        string copy = Path.Combine(copyFolder, "deck" + Path.GetExtension(path).ToLowerInvariant());
        File.WriteAllBytes(copy, bytes);
        try
        {
            var made = new List<RenderedSlide>();
            int count = 0;
            Refused(() => host.Run((app, session) =>
            {
                dynamic presentation = PowerPointHost.Open(app, session, copy, readOnly: true, withWindow: false);
                dynamic setup = session.Hold(presentation.PageSetup);
                int height = (int)Math.Round(Width * (double)(float)setup.SlideHeight / (float)setup.SlideWidth);
                dynamic all = session.Hold(presentation.Slides);
                count = all.Count;
                foreach (int number in Choose(slides, count))
                {
                    session.RefuseIfOnAir();
                    string png = Path.Combine(folder, $"slide-{number:000}.png");
                    session.Hold(all.Item(number)).Export(png, "PNG", Width, height);
                    made.Add(new(number, png, Width, height));
                }
                return true;
            }));
            var result = new PptxRenderResult(path, folder, count, made,
                PictureAnswer.Note(made.Count, "Call pptx_render again with slides (e.g. \"9-16\") to see the others."));
            return (result, made.Select(m => File.ReadAllBytes(m.Png)));
        }
        catch
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
        finally
        {
            try { Directory.Delete(copyFolder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void Refused(Action check)
    {
        try { check(); }
        catch (PowerPointRefusedException ex) { throw new McpException(ex.Message, ex); }
    }

    /// <summary>The slide numbers "3,5-7" names, in order, each once; every number must be a slide of the deck.</summary>
    internal static IReadOnlyList<int> Choose(string? slides, int count)
    {
        if (string.IsNullOrWhiteSpace(slides)) return [.. Enumerable.Range(1, count)];
        var chosen = new SortedSet<int>();
        foreach (var (part, from, to) in Ranges(slides))
        {
            if (from < 1 || to > count || from > to)
                throw new McpException($"slides \"{slides}\": {part} is not a range of slides of this deck (1 to {count}).");
            for (int n = from; n <= to; n++) chosen.Add(n);
        }
        return [.. chosen];
    }

    /// <summary>The ranges of a list like "3,5-7", read for their form only.</summary>
    internal static List<(string Part, int From, int To)> Ranges(string slides)
    {
        var ranges = new List<(string, int, int)>();
        foreach (string part in slides.Split(',', StringSplitOptions.TrimEntries))
        {
            var ends = part.Split('-', StringSplitOptions.TrimEntries);
            var numbers = ends.Select(e => int.TryParse(e, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : -1).ToArray();
            if (ends.Length > 2 || numbers.Contains(-1)) throw new McpException($"slides \"{slides}\" is not a list like \"3,5-7\".");
            ranges.Add((part, numbers[0], numbers[^1]));
        }
        return ranges;
    }

    internal static void RemoveOld(string pattern = "render-*") => RemoveOld(RenderRoot, pattern);

    // shortcut: age by the folder's creation time; a folder in use by another server is skipped when it cannot be deleted.
    internal static void RemoveOld(string root, string pattern)
    {
        if (!Directory.Exists(root)) return;
        foreach (string old in Directory.EnumerateDirectories(root, pattern))
        {
            if (Directory.GetCreationTimeUtc(old) >= DateTime.UtcNow.AddDays(-1)) continue;
            try { Directory.Delete(old, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
