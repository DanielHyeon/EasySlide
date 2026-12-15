using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp;

/// <summary>A text colour as the file writes it: the element (srgbClr, schemeClr, prstClr, sysClr…) and its val, with
/// its modifiers (lumMod=75000…); for a fill that is not one colour, the fill element (gradFill, noFill…).</summary>
public sealed record PptxColor(string Form, string? Value, IReadOnlyList<string>? Modifiers);

/// <summary>
/// The character format that applies: Size is sz as written (hundredths of a point, 2800 = 28 pt). Each value comes from
/// the run itself or, when the run does not set it, from the first place PowerPoint inherits it from (paragraph, the
/// shape's list style, the layout and master placeholder, the master's text styles, the presentation's default style);
/// Inherited names the values that did not come from the run. A theme font (+mn-lt…) is given with its theme name.
/// </summary>
public sealed record PptxFormat(string? Latin, string? EastAsian, int? Size, bool Bold, bool Italic, PptxColor? Color, IReadOnlyList<string>? Inherited);

public sealed record PptxRun(int Index, string Text, PptxFormat Format);

/// <summary>Text has a line break (a:br) as "\n". Format is set when every run has the same run properties (lang, altLang,
/// dirty, err, smtClean not counted); otherwise Runs lists each run (a:r, a:fld) with its own format.</summary>
public sealed record PptxParagraph(string Text, PptxFormat? Format, IReadOnlyList<PptxRun>? Runs);

/// <summary>Autofit: normAutofit (shrink text on overflow), spAutoFit (resize shape) or none, with the shrink PowerPoint
/// stored (fontScale, lnSpcReduction, in thousandths of a percent: 92500 = 92.5%).</summary>
public sealed record PptxShape(uint Id, string Name, string? Placeholder, string Autofit, int? FontScale, int? LineSpaceReduction, IReadOnlyList<PptxParagraph> Paragraphs);

/// <summary>Content on a slide whose text pptx_read does not give: Kind is table, chart, diagram (SmartArt) or the graphic's
/// URI for anything else in a graphic frame.</summary>
public sealed record PptxUnread(string Kind, uint ShapeId, string Name);

/// <summary>Unread lists what the slide holds beyond its text shapes, so nothing is hidden; null when there is nothing.</summary>
public sealed record PptxSlide(int Number, IReadOnlyList<PptxShape> Shapes, IReadOnlyList<PptxUnread>? Unread);

public sealed record PptxDocument(string Path, IReadOnlyList<PptxSlide> Slides);

/// <summary>The text of a .pptx, slide by slide, without PowerPoint (Open XML SDK, read-only).</summary>
public static class PptxReader
{
    private static readonly string[] Ignored = ["lang", "altLang", "dirty", "err", "smtClean"];

    private static readonly Dictionary<string, string> GraphicKinds = new()
    {
        ["http://schemas.openxmlformats.org/drawingml/2006/table"] = "table",
        ["http://schemas.openxmlformats.org/drawingml/2006/chart"] = "chart",
        ["http://schemas.openxmlformats.org/drawingml/2006/diagram"] = "diagram",
    };

    public static PptxDocument Read(string path) => Read(DataRoot.ReadShared(path), path);

    /// <summary>A deck's bytes (read back after an edit, before they replace the file at <paramref name="path"/>).</summary>
    public static PptxDocument Read(byte[] bytes, string path)
    {
        CheckPartSizes(bytes);
        using var document = PresentationDocument.Open(new MemoryStream(bytes, writable: false), false);
        var presentation = document.PresentationPart ?? throw new InvalidDataException("The file has no presentation part.");
        var slides = new List<PptxSlide>();
        foreach (var id in presentation.Presentation?.SlideIdList?.Elements<P.SlideId>() ?? [])
        {
            int number = slides.Count + 1;
            if (id.RelationshipId?.Value is not { } relationship || !presentation.TryGetPartById(relationship, out var found) || found is not SlidePart part)
            {
                slides.Add(new(number, [], [new("missing slide part", 0, $"slide {number} names no slide part")]));
                continue;
            }
            var tree = part.Slide?.CommonSlideData?.ShapeTree;
            var shapes = tree?.Descendants<P.Shape>().Where(s => s.TextBody is not null && !Skipped(s)).Select(s => ReadShape(s, part, presentation)).ToList() ?? [];
            var unread = tree?.Descendants<P.GraphicFrame>().Where(f => !Skipped(f)).Select(frame =>
            {
                var drawing = frame.NonVisualGraphicFrameProperties?.NonVisualDrawingProperties;
                string uri = frame.Graphic?.GraphicData?.Uri?.Value ?? "";
                return new PptxUnread(GraphicKinds.GetValueOrDefault(uri, uri), drawing?.Id?.Value ?? 0, drawing?.Name?.Value ?? "");
            }).ToList();
            slides.Add(new(number, shapes, unread is { Count: > 0 } ? unread : null));
        }
        return new(path, slides);
    }

    // A shape written twice in an mc:AlternateContent (a Choice for newer PowerPoint, a Fallback for older readers) is read
    // once, as PowerPoint 365 shows it: the first Choice whose required namespaces are all Office's own extensions
    // (http://schemas.microsoft.com/office/…, which it understands), else the Fallback. The SDK's own processing is not
    // used: in 3.5.1 it takes the Fallback for p14 with any version but Office2010.
    internal static bool Skipped(OpenXmlElement element)
    {
        for (var parent = element.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is AlternateContentChoice choice && Chosen(choice.Parent as AlternateContent) != choice) return true;
            if (parent is AlternateContentFallback fallback && Chosen(fallback.Parent as AlternateContent) is not null) return true;
        }
        return false;
    }

    private static AlternateContentChoice? Chosen(AlternateContent? content) =>
        content?.Elements<AlternateContentChoice>().FirstOrDefault(choice =>
            (choice.Requires?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).All(prefix =>
                choice.LookupNamespace(prefix)?.StartsWith("http://schemas.microsoft.com/office/", StringComparison.Ordinal) == true));

    // The parts the SDK may parse (XML and relationships) are inflated and counted before it loads any. Pictures, sound,
    // video and embedded objects are never inflated: their size does not matter to the reader. A part counts as XML when
    // its content type says so, or when it has none, so a slide renamed to another extension is still counted.
    internal static void CheckPartSizes(byte[] bytes)
    {
        // A .pptx with an open password is an encrypted OLE compound file, not a zip; PowerPoint would ask for the password.
        if (bytes.AsSpan().StartsWith((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]))
            throw new InvalidDataException("This .pptx is protected with a password (encrypted); it is not opened.");
        System.IO.Compression.ZipArchive zip;
        try { zip = new(new MemoryStream(bytes, writable: false), System.IO.Compression.ZipArchiveMode.Read); }
        catch (InvalidDataException ex) { throw new InvalidDataException("This is not a .pptx (not a zip package).", ex); }
        using (zip)
        {
            var defaults = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var overrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (zip.GetEntry("[Content_Types].xml") is { } types)
            {
                using var stream = types.Open();
                using var reader = System.Xml.XmlReader.Create(new MemoryStream(DataRoot.ReadCapped(stream, types.FullName)),
                    new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null });
                while (reader.Read())
                    if (reader.NodeType == System.Xml.XmlNodeType.Element && reader.GetAttribute("ContentType") is { } type)
                    {
                        if (reader.LocalName == "Default" && reader.GetAttribute("Extension") is { } extension) defaults[extension] = type;
                        else if (reader.LocalName == "Override" && reader.GetAttribute("PartName") is { } name) overrides[name.TrimStart('/')] = type;
                    }
            }
            foreach (var entry in zip.Entries)
            {
                string? type = overrides.GetValueOrDefault(entry.FullName) ?? defaults.GetValueOrDefault(Path.GetExtension(entry.FullName).TrimStart('.'));
                if (type is not null && !type.Contains("xml", StringComparison.OrdinalIgnoreCase)) continue;
                using var stream = entry.Open();
                DataRoot.Drain(stream, entry.FullName, Stream.Null);
            }
        }
    }

    private static PptxShape ReadShape(P.Shape shape, SlidePart slide, PresentationPart presentation)
    {
        var drawing = shape.NonVisualShapeProperties?.NonVisualDrawingProperties;
        var placeholder = shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.GetFirstChild<P.PlaceholderShape>();
        var master = slide.SlideLayoutPart?.SlideMasterPart;
        // Where the shape inherits from: the layout's and the master's placeholder, then the master's text style.
        var layoutShape = placeholder is null ? null : FindPlaceholder(slide.SlideLayoutPart?.SlideLayout?.CommonSlideData, placeholder, matchIndex: true);
        var masterShape = placeholder is null ? null : FindPlaceholder(master?.SlideMaster?.CommonSlideData, placeholder, matchIndex: false);
        string type = placeholder?.Type?.InnerText ?? "obj";
        var textStyles = master?.SlideMaster?.TextStyles;
        OpenXmlElement? masterStyle = placeholder is null ? null
            : type is "title" or "ctrTitle" ? textStyles?.TitleStyle
            : type is "body" or "obj" or "subTitle" ? textStyles?.BodyStyle : textStyles?.OtherStyle;
        var fontScheme = master?.ThemePart?.Theme?.ThemeElements?.FontScheme;
        OpenXmlElement?[] listStyles = [shape.TextBody!.ListStyle, layoutShape?.TextBody?.ListStyle, masterShape?.TextBody?.ListStyle,
            masterStyle, presentation.Presentation?.DefaultTextStyle];
        // The shape style's font reference (p:style/a:fontRef: a theme font and a colour) comes after what the shape itself
        // sets and before what it inherits (layout and master placeholders, the master's text styles, the presentation's
        // default), as a run default of its own.
        var styleDefaults = StyleDefaults(shape.ShapeStyle?.FontReference);

        var autofit = Autofit(shape, layoutShape, masterShape);
        var paragraphs = shape.TextBody.Elements<A.Paragraph>().Select(p => ReadParagraph(p, listStyles, styleDefaults, fontScheme)).ToList();
        return new(drawing?.Id?.Value ?? 0, drawing?.Name?.Value ?? "", placeholder is null ? null : type,
            autofit?.LocalName is "normAutofit" or "spAutoFit" ? autofit.LocalName : "none",
            Int(autofit, "fontScale"), Int(autofit, "lnSpcReduction"), paragraphs);
    }

    /// <summary>The autofit element that applies to a shape (normAutofit, spAutoFit or noAutofit): its own, else its layout's
    /// or master's placeholder's. Null when none says.</summary>
    internal static OpenXmlElement? Autofit(P.Shape shape, SlidePart slide)
    {
        var placeholder = shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.GetFirstChild<P.PlaceholderShape>();
        if (placeholder is null) return Autofit(shape, null, null);
        return Autofit(shape, FindPlaceholder(slide.SlideLayoutPart?.SlideLayout?.CommonSlideData, placeholder, matchIndex: true),
            FindPlaceholder(slide.SlideLayoutPart?.SlideMasterPart?.SlideMaster?.CommonSlideData, placeholder, matchIndex: false));
    }

    private static OpenXmlElement? Autofit(P.Shape shape, P.Shape? layoutShape, P.Shape? masterShape) =>
        new[] { shape.TextBody?.BodyProperties, layoutShape?.TextBody?.BodyProperties, masterShape?.TextBody?.BodyProperties }
            .Select(b => b?.ChildElements.FirstOrDefault(e => e.LocalName is "normAutofit" or "spAutoFit" or "noAutofit"))
            .FirstOrDefault(e => e is not null);

    private static P.Shape? FindPlaceholder(P.CommonSlideData? data, P.PlaceholderShape wanted, bool matchIndex)
    {
        string Kind(P.PlaceholderShape p) => p.Type?.InnerText switch { null or "obj" or "subTitle" => "body", "ctrTitle" => "title", var t => t };
        var shapes = data?.ShapeTree?.Descendants<P.Shape>().Where(s => !Skipped(s))
            .Select(s => (Shape: s, Placeholder: s.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.GetFirstChild<P.PlaceholderShape>()))
            .Where(s => s.Placeholder is not null).ToList() ?? [];
        if (matchIndex && wanted.Index is not null && shapes.FirstOrDefault(s => s.Placeholder!.Index?.Value == wanted.Index.Value).Shape is { } byIndex)
            return byIndex;
        return shapes.FirstOrDefault(s => Kind(s.Placeholder!) == Kind(wanted)).Shape;
    }

    // <a:fontRef idx="minor"><a:schemeClr val="lt1"/></a:fontRef> as run defaults: the theme's minor (or major) fonts and the colour.
    private static A.DefaultRunProperties? StyleDefaults(A.FontReference? reference)
    {
        if (reference is null) return null;
        var defaults = new A.DefaultRunProperties();
        if (reference.ChildElements.FirstOrDefault(e => e.LocalName is "srgbClr" or "schemeClr" or "prstClr" or "sysClr" or "scrgbClr" or "hslClr") is { } color)
            defaults.AppendChild(new A.SolidFill(color.CloneNode(true)));
        string? font = Attribute(reference, "idx") switch { "minor" => "+mn", "major" => "+mj", _ => null };
        if (font is not null)
        {
            defaults.AppendChild(new A.LatinFont { Typeface = font + "-lt" });
            defaults.AppendChild(new A.EastAsianFont { Typeface = font + "-ea" });
        }
        return defaults;
    }

    private static PptxParagraph ReadParagraph(A.Paragraph paragraph, OpenXmlElement?[] listStyles, A.DefaultRunProperties? styleDefaults, A.FontScheme? fonts)
    {
        int level = paragraph.ParagraphProperties?.Level?.Value ?? 0;
        // Inherited run defaults, nearest first: the paragraph, the shape's own list style, the shape style, then the rest.
        var levels = listStyles.Select(style => (OpenXmlElement?)style?.ChildElements.FirstOrDefault(e => e.LocalName == $"lvl{level + 1}pPr")?.GetFirstChild<A.DefaultRunProperties>()).ToList();
        var defaults = new List<OpenXmlElement?> { paragraph.ParagraphProperties?.GetFirstChild<A.DefaultRunProperties>(), levels[0], styleDefaults };
        defaults.AddRange(levels.Skip(1));

        var runs = paragraph.ChildElements.Where(e => e is A.Run or A.Field).ToList();
        string text = string.Concat(paragraph.ChildElements.Select(e => e switch { A.Run r => r.Text?.Text, A.Field f => f.Text?.Text, A.Break => "\n", _ => "" }));
        if (runs.Count == 0)
            return new(text, Format(paragraph.GetFirstChild<A.EndParagraphRunProperties>(), defaults, fonts), null);
        var properties = runs.Select(r => r.GetFirstChild<A.RunProperties>()).ToList();
        if (properties.Select(Comparable).Distinct().Count() == 1)
            return new(text, Format(properties[0], defaults, fonts), null);
        return new(text, null, runs.Select((r, i) => new PptxRun(i, (r as A.Run)?.Text?.Text ?? (r as A.Field)?.Text?.Text ?? "",
            Format(properties[i], defaults, fonts))).ToList());
    }

    /// <summary>A run's properties as text to compare formats by: lang, altLang, dirty, err and smtClean not counted.</summary>
    internal static string Comparable(A.RunProperties? properties)
    {
        if (properties is null) return "";
        var copy = (A.RunProperties)properties.CloneNode(true);
        foreach (var name in Ignored)
            if (copy.GetAttributes().Any(a => a.LocalName == name && a.NamespaceUri.Length == 0)) copy.RemoveAttribute(name, "");
        return copy.OuterXml;
    }

    private static PptxFormat Format(OpenXmlElement? run, List<OpenXmlElement?> defaults, A.FontScheme? fonts)
    {
        var inherited = new List<string>();
        T? Pick<T>(string name, Func<OpenXmlElement, T?> read)
        {
            if (run is not null && read(run) is { } own) return own;
            inherited.Add(name);
            return defaults.Select(d => d is null ? default : read(d)).FirstOrDefault(v => v is not null);
        }
        string? latin = Pick("latin", e => Typeface(e, "latin", fonts));
        string? eastAsian = Pick("ea", e => Typeface(e, "ea", fonts));
        int? size = Pick("size", e => Int(e, "sz"));
        bool bold = Pick("bold", e => Flag(e, "b")) ?? false;
        bool italic = Pick("italic", e => Flag(e, "i")) ?? false;
        var color = Pick("color", Color);
        return new(latin, eastAsian, size, bold, italic, color, inherited.Count > 0 ? inherited : null);
    }

    private static string? Typeface(OpenXmlElement properties, string element, A.FontScheme? fonts)
    {
        string? face = Attribute(properties.ChildElements.FirstOrDefault(e => e.LocalName == element), "typeface");
        if (face is null || !face.StartsWith('+')) return face;
        // +mj-lt, +mn-ea…: the theme's major (headings) or minor (body) font.
        OpenXmlCompositeElement? scheme = face.StartsWith("+mj") ? fonts?.MajorFont : fonts?.MinorFont;
        string slot = face.EndsWith("-ea") ? "ea" : face.EndsWith("-cs") ? "cs" : "latin";
        string? themeFace = Attribute(scheme?.ChildElements.FirstOrDefault(e => e.LocalName == slot), "typeface");
        if (!string.IsNullOrEmpty(themeFace)) return $"{themeFace} ({face})";
        // An empty theme ea font falls to the theme's font for the script: Korean text uses its "Hang" entry.
        string? hangul = slot == "ea" ? Attribute(scheme?.ChildElements.FirstOrDefault(e => e.LocalName == "font" && Attribute(e, "script") == "Hang"), "typeface") : null;
        return string.IsNullOrEmpty(hangul) ? face : $"{hangul} ({face}, Hang)";
    }

    private static PptxColor? Color(OpenXmlElement properties)
    {
        var fill = properties.ChildElements.FirstOrDefault(e => e.LocalName is "solidFill" or "gradFill" or "noFill" or "pattFill" or "blipFill" or "grpFill");
        if (fill is null) return null;
        if (fill.LocalName != "solidFill" || fill.FirstChild is not { } color) return new(fill.LocalName, null, null);
        var modifiers = color.ChildElements.Select(m => Attribute(m, "val") is { } v ? $"{m.LocalName}={v}" : m.LocalName).ToList();
        return new(color.LocalName, Attribute(color, "val"), modifiers.Count > 0 ? modifiers : null);
    }

    private static bool? Flag(OpenXmlElement element, string name) => Attribute(element, name) switch { "1" or "true" => true, "0" or "false" => false, _ => null };

    private static int? Int(OpenXmlElement? element, string name) => int.TryParse(Attribute(element, name), out int value) ? value : null;

    private static string? Attribute(OpenXmlElement? element, string name) =>
        element?.GetAttributes().FirstOrDefault(a => a.LocalName == name && a.NamespaceUri.Length == 0).Value;
}
