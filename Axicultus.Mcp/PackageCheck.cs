using System.IO.Compression;
using System.Xml;
using DocumentFormat.OpenXml.Packaging;

namespace Axicultus.Mcp;

/// <summary>
/// The verdict on a downloaded file, from its bytes only (never its name, Content-Disposition or Content-Type): a zip
/// package whose main part is a PowerPoint presentation (.pptx), with no macros, OLE objects, embedded packages, ActiveX
/// controls, and nothing that points outside the file but a web hyperlink. The zip reader is guarded first: entry count,
/// inflated size and ratio counted as the entries inflate, no entry name that climbs out of the package or appears twice,
/// XML read without DTDs. Nothing is extracted to disk.
/// </summary>
public static class PackageCheck
{
    public const int MaxEntries = 10_000, MaxRatio = 100;
    public const long MaxInflated = 512L * 1024 * 1024;

    public static readonly IReadOnlyList<string> Passed =
    [
        "a zip package whose main part is a PowerPoint presentation (.pptx), judged from the bytes",
        "no macros (no vbaProject, no macro-enabled content type)",
        "no OLE objects, embedded packages or ActiveX controls",
        "nothing linked from outside the file (no remote or linked pictures, media, objects or templates); web hyperlinks only",
        $"at most {MaxEntries} entries, inflating to at most {MaxInflated / (1024 * 1024)} MB and {MaxRatio} times its size; no entry name that climbs out",
        "every XML part read without DTDs; the package opens as a presentation"
    ];

    private static readonly byte[] OleHeader = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];
    private const string PresentationMain = "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml";
    private const string OfficeDocument = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument";
    private const string Macros = "It contains macros (VBA); only a .pptx without macros is taken.";
    private const string Objects = "It contains OLE objects or embedded packages (files inside the slides that run in other programs).";

    // Relationship types (their last segment) that are refused wherever they appear.
    private static readonly Dictionary<string, string> RefusedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["vbaProject"] = Macros, ["vbaProjectSignature"] = Macros, ["wordVbaData"] = Macros,
        ["oleObject"] = Objects, ["package"] = Objects,
        ["control"] = "It contains ActiveX controls.", ["activeXControl"] = "It contains ActiveX controls.", ["activeXControlBinary"] = "It contains ActiveX controls.",
        ["attachedTemplate"] = "It is attached to a template outside the file."
    };

    /// <summary>Null and the slide count when the file passes; otherwise the reason, one plain sentence.</summary>
    public static (string? Problem, int Slides) Check(string path)
    {
        long length = new FileInfo(path).Length;
        var head = new byte[512];
        int got;
        using (var stream = File.OpenRead(path)) got = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
        if (head.AsSpan(0, got).StartsWith(OleHeader))
            return ("It is an old binary PowerPoint file (.ppt) or another OLE compound file; only .pptx is taken.", 0);
        if (!head.AsSpan(0, got).StartsWith("PK\u0003\u0004"u8))
        {
            var text = head.AsSpan(0, got);
            if (text.StartsWith("\uFEFF"u8)) text = text[3..];
            text = text.TrimStart(" \t\r\n"u8);
            return (text.StartsWith("<"u8) ? "It is a web page or other text (HTML or XML), not a PowerPoint file." : "It is not a .pptx (not a zip package).", 0);
        }
        try
        {
            using var zip = ZipFile.OpenRead(path);
            return Inspect(zip, length) is { } problem ? (problem, 0) : (null, SlideCount(path));
        }
        catch (InvalidDataException) { return ("It is not a readable zip package or one of its entries is damaged.", 0); }
        catch (XmlException) { return ("One of its XML parts is not well-formed XML or declares a DTD.", 0); }
        catch (OpenXmlPackageException) { return ("It is not a presentation the Open XML reader can open.", 0); }
    }

    private static string? Inspect(ZipArchive zip, long length)
    {
        if (zip.Entries.Count > MaxEntries) return $"The package has more than {MaxEntries} entries.";
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName.Replace('\\', '/');
            string[] segments = name.Split('/');
            if (name.StartsWith('/') || name.Contains(':') || segments.Contains(".."))
                return "An entry of the package has a path that climbs out of it (\"..\", a drive or a leading slash).";
            if (!names.Add(name)) return "An entry name appears twice in the package.";
            if (segments[^1].Equals("vbaProject.bin", StringComparison.OrdinalIgnoreCase)) return Macros;
            if (segments.Any(s => s.Equals("embeddings", StringComparison.OrdinalIgnoreCase))) return Objects;
            if (segments.Any(s => s.Equals("activeX", StringComparison.OrdinalIgnoreCase))) return "It contains ActiveX controls.";
        }

        // Every entry is inflated and counted (not trusting the sizes the zip declares); the XML the check reads is kept.
        long limit = Math.Min(MaxInflated, Math.Max(length, 1) * MaxRatio + 1024 * 1024), inflated = 0;
        if (zip.Entries.Sum(e => e.Length) > limit) return Inflates(limit);
        var xml = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var buffer = new byte[81920];
        foreach (var entry in zip.Entries)
        {
            bool keep = entry.FullName == "[Content_Types].xml" || entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
            using var copy = keep ? new MemoryStream() : null;
            using var stream = entry.Open();
            for (int read; (read = stream.Read(buffer)) > 0;)
            {
                if ((inflated += read) > limit) return Inflates(limit);
                copy?.Write(buffer, 0, read);
                if (copy?.Length > DataRoot.InflateLimit) return $"An XML part of the package inflates to more than {DataRoot.InflateLimit / (1024 * 1024)} MB.";
            }
            if (copy is not null) xml[entry.FullName.Replace('\\', '/')] = copy.ToArray();
        }

        if (!xml.TryGetValue("[Content_Types].xml", out var typesXml)) return "It has no [Content_Types].xml, so it is not an Office package.";
        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in Elements(typesXml))
        {
            if (element.Name == "Default" && element.Get("Extension") is { } extension && element.Get("ContentType") is { } type) defaults[extension] = type;
            else if (element.Name == "Override" && element.Get("PartName") is { } part && element.Get("ContentType") is { } over) overrides[part.TrimStart('/')] = over;
        }
        string? TypeOf(string name) => overrides.GetValueOrDefault(name) ?? defaults.GetValueOrDefault(Path.GetExtension(name).TrimStart('.'));
        // Only the types of parts that are there count: a generator may declare a default it never uses.
        foreach (string name in names)
        {
            string type = TypeOf(name) ?? "";
            if (type.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase) || type.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)) return Macros;
            if (type.Contains("oleObject", StringComparison.OrdinalIgnoreCase)) return Objects;
            if (type.Contains("activeX", StringComparison.OrdinalIgnoreCase)) return "It contains ActiveX controls.";
        }

        if (!xml.TryGetValue("_rels/.rels", out var packageRels)) return "It has no package relationships (_rels/.rels), so it is not an Office package.";
        var main = Elements(packageRels).FirstOrDefault(r => r.Name == "Relationship" && r.Get("Type") == OfficeDocument && r.Get("TargetMode") is null or "Internal");
        if (main?.Get("Target") is not { } target) return "It has no main document, so it is not a PowerPoint presentation.";
        if (!names.Contains(target.TrimStart('/')) || TypeOf(target.TrimStart('/')) != PresentationMain) return "Its main document is not a PowerPoint presentation (.pptx).";

        foreach (var (part, bytes) in xml.Where(x => x.Key.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)))
            foreach (var relationship in Elements(bytes).Where(r => r.Name == "Relationship"))
            {
                string kind = (relationship.Get("Type") ?? "").Split('/')[^1];
                if (RefusedTypes.TryGetValue(kind, out var reason)) return reason;
                if (!string.Equals(relationship.Get("TargetMode"), "External", StringComparison.OrdinalIgnoreCase)) continue;
                if (!kind.Equals("hyperlink", StringComparison.OrdinalIgnoreCase))
                    return "It points to something outside the file (a linked or remote picture, sound, video, object or master).";
                // A web link opens only when clicked in a show; a file:, share or program link would run or reach something on this PC.
                if (!Uri.TryCreate(relationship.Get("Target"), UriKind.Absolute, out var link) || link.Scheme is not ("http" or "https" or "mailto"))
                    return "It has a link to a local file, a network share or a program (only web and mail links are taken).";
            }
        return null;
    }

    private static string Inflates(long limit) =>
        $"The package inflates to more than {limit / (1024 * 1024)} MB or more than {MaxRatio} times its size (a zip bomb, or not a normal deck).";

    private static int SlideCount(string path)
    {
        using var document = PresentationDocument.Open(path, false);
        var presentation = document.PresentationPart?.Presentation ?? throw new OpenXmlPackageException("No presentation part.");
        return presentation.SlideIdList?.ChildElements.Count ?? 0;
    }

    private sealed record Element(string Name, Dictionary<string, string> Attributes)
    {
        public string? Get(string name) => Attributes.GetValueOrDefault(name);
    }

    private static List<Element> Elements(byte[] bytes)
    {
        var list = new List<Element>();
        using var reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element) continue;
            var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
            for (bool more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute()) attributes[reader.LocalName] = reader.Value;
            reader.MoveToElement();
            list.Add(new(reader.LocalName, attributes));
        }
        return list;
    }
}
