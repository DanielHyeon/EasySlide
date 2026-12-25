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
        using var file = DataRoot.OpenShared(path);
        return Check(file, out _);
    }

    /// <summary>The verdict on exactly these bytes.</summary>
    public static (string? Problem, int Slides) Check(byte[] bytes) => Check(bytes, out _);

    /// <summary>
    /// The verdict on exactly these bytes. The problem is always one of this class's own sentences, never text from the
    /// file; <paramref name="detail"/> (a reader's exception, which may quote part names or values from the file) is for
    /// the server's log only, never for an answer.
    /// </summary>
    public static (string? Problem, int Slides) Check(byte[] bytes, out string? detail) => Check(new MemoryStream(bytes, writable: false), out detail);

    /// <summary>The same of a package of any size, never whole in memory. <paramref name="most"/>: what it may inflate to.</summary>
    internal static (string? Problem, int Slides) Check(Stream package, out string? detail, long most = MaxInflated)
    {
        detail = null;
        var start = new byte[512];
        package.Position = 0;
        ReadOnlySpan<byte> head = start.AsSpan(0, package.ReadAtLeast(start, start.Length, throwOnEndOfStream: false));
        if (head.StartsWith(OleHeader))
            return ("It is an old binary PowerPoint file (.ppt) or another OLE compound file; only .pptx is taken.", 0);
        if (!head.StartsWith("PK\u0003\u0004"u8))
        {
            var text = head;
            if (text.StartsWith("\uFEFF"u8)) text = text[3..];
            text = text.TrimStart(" \t\r\n"u8);
            return (text.StartsWith("<"u8) ? "It is a web page or other text (HTML or XML), not a PowerPoint file." : "It is not a .pptx (not a zip package).", 0);
        }
        try
        {
            using (var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true))
                if (Inspect(zip, package.Length, most) is { } problem) return (problem, 0);
            if (ReaderProblem(package) is { } readerProblem) return (readerProblem, 0);
            return (null, SlideCount(package));
        }
        catch (Exception ex) when (ex is not (OutOfMemoryException or InsufficientExecutionStackException))
        {
            detail = $"{ex.GetType().Name}: {ex.Message}";
            return (ex switch
            {
                InvalidDataException => "It is not a readable zip package or one of its entries is damaged.",
                XmlException => "One of its XML parts is not well-formed XML, declares a DTD, or has a relationship the package format does not have.",
                _ => "It is not a presentation the Open XML reader can open (a part name, content type or relationship is malformed)."
            }, 0);
        }
    }

    // A part name as the package reader and PowerPoint take it: forward slashes, percent-encoding undone, no leading slash.
    private static string Normalize(string name) => Uri.UnescapeDataString(name.Replace('\\', '/')).TrimStart('/');

    // TargetMode as System.IO.Packaging reads it (Enum.Parse, which ignores surrounding white space and takes a number):
    // false for absent or "Internal", true for "External", null for anything else (the reader refuses it, and so does the check).
    private static bool? External(string? mode) => mode?.Trim() switch
    {
        null or "Internal" => false,
        "External" => true,
        _ => null
    };

    // A target with a scheme (http:, file:, C:), or a network path: never inside the package, whatever its TargetMode says.
    private static readonly System.Text.RegularExpressions.Regex Outside =
        new(@"^\s*([A-Za-z][A-Za-z0-9+.\-]*:|[\\/]{2})", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    private static readonly string[] HyperlinkTypes =
    [
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink",
        "http://purl.oclc.org/ooxml/officeDocument/relationships/hyperlink"
    ];

    private const string LeadsOutside = "It points to something outside the file (a linked or remote picture, sound, video, object or master).";

    // One relationship, as the package's raw XML or the reader gives it.
    private static string? RelationshipProblem(string? type, bool external, string? target)
    {
        string kind = (type ?? "").Trim().Split('/')[^1];
        if (RefusedTypes.TryGetValue(kind, out var reason)) return reason;
        if (!external) return target is not null && Outside.IsMatch(target) ? LeadsOutside : null;
        if (!HyperlinkTypes.Contains(type, StringComparer.Ordinal)) return LeadsOutside;
        // A web link opens only when clicked in a show; a file:, share or program link would run or reach something on this PC.
        if (!Uri.TryCreate(target?.Trim(), UriKind.Absolute, out var link) || link.Scheme is not ("http" or "https" or "mailto"))
            return "It has a link to a local file, a network share or a program (only web and mail links are taken).";
        return null;
    }

    // Every relationship as the Open XML SDK's own package reader (System.IO.Packaging) reads it: the answer the SDK and
    // the apps that use it act on. Internal: tests check it on its own, as the raw pass below refuses the same packages.
    internal static string? ReaderProblem(byte[] bytes) => ReaderProblem(new MemoryStream(bytes, writable: false));

    private static string? ReaderProblem(Stream bytes)
    {
        using var package = System.IO.Packaging.Package.Open(bytes, FileMode.Open, FileAccess.Read);
        var relationships = package.GetRelationships().Concat(package.GetParts()
            .Where(p => !System.IO.Packaging.PackUriHelper.IsRelationshipPartUri(p.Uri)).SelectMany(p => p.GetRelationships()));
        foreach (var relationship in relationships)
            if (RelationshipProblem(relationship.RelationshipType, relationship.TargetMode == System.IO.Packaging.TargetMode.External,
                    relationship.TargetUri.OriginalString) is { } problem)
                return problem;
        return null;
    }

    /// <summary>The raw pass alone (entries, content types, relationships as written), for tests: the reader pass refuses
    /// many of the same packages, so each pass is tested on its own.</summary>
    internal static string? RawProblem(byte[] bytes)
    {
        using var zip = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
        return Inspect(zip, bytes.LongLength, MaxInflated);
    }

    private static string? Inspect(ZipArchive zip, long length, long most)
    {
        if (zip.Entries.Count > MaxEntries) return $"The package has more than {MaxEntries} entries.";
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            string name = Normalize(entry.FullName);
            string[] segments = name.Split('/');
            if (entry.FullName.Replace('\\', '/').StartsWith('/') || name.Contains(':') || segments.Contains(".."))
                return "An entry of the package has a path that climbs out of it (\"..\", a drive or a leading slash).";
            if (!names.Add(name)) return "An entry name appears twice in the package.";
            if (segments[^1].Equals("vbaProject.bin", StringComparison.OrdinalIgnoreCase)) return Macros;
            if (segments.Any(s => s.Equals("embeddings", StringComparison.OrdinalIgnoreCase))) return Objects;
            if (segments.Any(s => s.Equals("activeX", StringComparison.OrdinalIgnoreCase))) return "It contains ActiveX controls.";
        }

        // Every entry is inflated and counted (not trusting the sizes the zip declares); the XML the check reads is kept.
        long limit = Math.Min(most, Math.Max(length, 1) * MaxRatio + 1024 * 1024), inflated = 0;
        if (zip.Entries.Sum(e => e.Length) > limit) return Inflates(limit);
        var xml = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        var buffer = new byte[81920];
        foreach (var entry in zip.Entries)
        {
            string name = Normalize(entry.FullName);
            bool keep = name.Equals("[Content_Types].xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);
            using var copy = keep ? new MemoryStream() : null;
            using var stream = entry.Open();
            for (int read; (read = stream.Read(buffer)) > 0;)
            {
                if ((inflated += read) > limit) return Inflates(limit);
                copy?.Write(buffer, 0, read);
                if (copy?.Length > DataRoot.InflateLimit) return $"An XML part of the package inflates to more than {DataRoot.InflateLimit / (1024 * 1024)} MB.";
            }
            if (copy is not null) xml[name] = copy.ToArray();
        }

        if (!xml.TryGetValue("[Content_Types].xml", out var typesXml)) return "It has no [Content_Types].xml, so it is not an Office package.";
        var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var element in Elements(typesXml))
        {
            if (element.Name == "Default" && element.Get("Extension") is { } extension && element.Get("ContentType") is { } type) defaults[extension.Trim()] = type;
            else if (element.Name == "Override" && element.Get("PartName") is { } part && element.Get("ContentType") is { } over) overrides[Normalize(part.Trim())] = over;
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
        var main = Elements(packageRels).FirstOrDefault(r => r.Name == "Relationship" && r.Get("Type") == OfficeDocument && External(r.Get("TargetMode")) == false);
        if (main?.Get("Target") is not { } target) return "It has no main document, so it is not a PowerPoint presentation.";
        string mainPart = Normalize(target.Trim());
        if (!names.Contains(mainPart) || !(TypeOf(mainPart) ?? "").Split(';')[0].Trim().Equals(PresentationMain, StringComparison.OrdinalIgnoreCase))
            return "Its main document is not a PowerPoint presentation (.pptx).";
        // The one part this check loads (the slide count): one nested without end would end the server.
        using (var stream = zip.Entries.First(e => Normalize(e.FullName).Equals(mainPart, StringComparison.OrdinalIgnoreCase)).Open())
            if (DataRoot.TooDeep(DataRoot.ReadCapped(stream, mainPart))) return $"Its main document is nested deeper than {DataRoot.MaxDepth} levels, which PowerPoint never writes.";

        // The raw relationships too, for what PowerPoint may read and the SDK's reader skips (a relationships part under a
        // percent-encoded name, or one without a content type).
        foreach (var (_, bytes) in xml.Where(x => x.Key.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)))
            foreach (var relationship in Elements(bytes).Where(r => r.Name == "Relationship"))
            {
                if (relationship.Attributes.Keys.Any(k => k is not ("Id" or "Type" or "Target" or "TargetMode")))
                    return "A relationship of the package has an attribute the package format does not have.";
                if (External(relationship.Get("TargetMode")) is not { } external)
                    return "A relationship of the package has a target mode that is neither Internal nor External.";
                if (RelationshipProblem(relationship.Get("Type"), external, relationship.Get("Target")) is { } problem) return problem;
            }
        return null;
    }

    private static string Inflates(long limit) =>
        $"The package inflates to more than {limit / (1024 * 1024)} MB or more than {MaxRatio} times its size (a zip bomb, or not a normal deck).";

    private static int SlideCount(Stream package)
    {
        using var document = PresentationDocument.Open(package, false);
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
            // Attributes without a namespace by their name (as the package reader takes them); one of another namespace
            // (z:TargetMode) under its full name, so it never stands in for the real one. Namespace declarations are left out.
            var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
            for (bool more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
                if (reader.NamespaceURI != "http://www.w3.org/2000/xmlns/")
                    attributes[reader.NamespaceURI.Length == 0 ? reader.LocalName : $"{{{reader.NamespaceURI}}}{reader.LocalName}"] = reader.Value;
            reader.MoveToElement();
            list.Add(new(reader.LocalName, attributes));
        }
        return list;
    }
}
