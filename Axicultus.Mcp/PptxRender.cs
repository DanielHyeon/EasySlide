using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Axicultus.Mcp;

public sealed record RenderedSlide(int Slide, string Png, int Width, int Height);

/// <summary>PowerPoint: which PowerPoint drew the pictures (the server's own on a private desktop, or the normal desktop and why).</summary>
public sealed record PptxRenderResult(string Path, string Folder, int SlideCount, IReadOnlyList<RenderedSlide> Slides, string? PicturesNote, string? PowerPoint = null);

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
                 "PowerPoint slide show runs, and on a PC without PowerPoint. .pptm, a deck that needs a password to open, a deck over 2 GB and too little free " +
                 "space for the temp copy (the deck's size, and 500 MB more for a deck over 64 MB) are refused. A deck of some hundred MB takes longer; PowerPoint has 2 minutes, ask for fewer slides then.")]
    public CallToolResult PptxRender(
        [Description("Full path of the .pptx or .ppt file, on a drive of this PC.")] string path,
        [Description(SlideArgument.Help + "; all when left out.")] JsonElement? slides = null) =>
        ReadTools.Answer($"'{path}'", () =>
        {
            var (result, pngs) = Render(host, path, SlideArgument.Text(slides));
            return PictureAnswer.Create(result, pngs);
        }, "cannot be drawn", file: path);

    /// <summary>pptx_render with the slides as text ("3,5-7"), for callers in code.</summary>
    public CallToolResult PptxRender(string path, string slides) => PptxRender(path, JsonSerializer.SerializeToElement(slides));

    internal static (PptxRenderResult Result, IEnumerable<byte[]> Pngs) Render(PowerPointHost host, string path, string? slides, DeckLimits? limits = null)
    {
        DataRoot.CheckFile(path, ".pptx", ".ppt");
        if (!string.IsNullOrWhiteSpace(slides)) Ranges(slides); // the form of the list, before PowerPoint starts
        Refused(host.RefuseNow);
        long length = new FileInfo(path).Length;
        limits ??= new();
        limits.RefuseTooLarge(path, length);

        RemoveOld();
        limits.RefuseNoRoom("the copy PowerPoint draws", "Nothing was drawn.", length > limits.Large, (RenderRoot, length));
        string folder = Path.Combine(RenderRoot, "render-" + Guid.NewGuid().ToString("N")[..8]);
        string copyFolder = Path.Combine(folder, "deck");
        Directory.CreateDirectory(copyFolder);
        string copy = Path.Combine(copyFolder, "deck" + Path.GetExtension(path).ToLowerInvariant());
        try
        {
            JobStore.Copy(path, copy);
            limits.RefuseTooLarge(path, new FileInfo(copy).Length);
            if (Path.GetExtension(path).Equals(".pptx", StringComparison.OrdinalIgnoreCase)) // the copy PowerPoint opens, not the file, which another program may change meanwhile
                using (var deck = DataRoot.OpenShared(copy)) PptxReader.CheckPartSizes(deck);
            PowerPointJobResult done;
            string way;
            try { (done, way) = host.Do(new PowerPointJob("render", copy, Folder: folder, Slides: slides)); }
            catch (PowerPointRefusedException ex) { throw new McpException(ex.Message, ex); }
            var made = (done.Drawn ?? []).Select(n => new RenderedSlide(n, Png(folder, n), Width, done.Height)).ToList();
            var result = new PptxRenderResult(path, folder, done.SlideCount, made,
                PictureAnswer.Note(made.Count, $"Call pptx_render again with slides (e.g. \"{PictureAnswer.Rest(made.Select(m => m.Slide))}\") to see the others."), way);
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

    private static string Png(string folder, int slide) => Path.Combine(folder, $"slide-{slide:000}.png");

    /// <summary>PowerPoint's part, in the helper or in the server: the chosen slides as PNG pictures in the folder.</summary>
    internal static PowerPointJobResult Draw(dynamic app, PowerPointHost.Session session, string copy, string folder, string? slides)
    {
        dynamic presentation = PowerPointHost.Open(app, session, copy, readOnly: true, withWindow: false);
        dynamic setup = session.Hold(presentation.PageSetup);
        int height = (int)Math.Round(Width * (double)(float)setup.SlideHeight / (float)setup.SlideWidth);
        dynamic all = session.Hold(presentation.Slides);
        int count = all.Count;
        var drawn = new List<int>();
        foreach (int number in Choose(slides, count))
        {
            session.RefuseIfOnAir();
            session.Hold(all.Item(number)).Export(Png(folder, number), "PNG", Width, height);
            drawn.Add(number);
        }
        return new(SlideCount: count, Height: height, Drawn: drawn);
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
