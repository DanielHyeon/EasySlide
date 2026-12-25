using System.Globalization;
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
/// stored (fontScale, lnSpcReduction, in thousandths of a percent: 92500 = 92.5%). Box and Rotation: see <see cref="PptxPicture"/>.</summary>
public sealed record PptxShape(uint Id, string Name, string? Placeholder, string Autofit, int? FontScale, int? LineSpaceReduction, IReadOnlyList<PptxParagraph> Paragraphs,
    ShapeBox? Box = null, double? Rotation = null);

/// <summary>A picture on a slide. Box is where it is on the slide in EMU (its own place, else its layout's or master's
/// placeholder's; a group's scale applied; for a quarter turn the box as it is seen); null when the file writes no place or
/// the picture is in a turned or mirrored group. Rotation: degrees clockwise, null when not turned. Media: the still picture
/// of a sound or video, which is not a picture to replace.</summary>
public sealed record PptxPicture(uint ShapeId, string Name, ShapeBox? Box, double? Rotation = null, string? AltText = null, bool? Media = null);

/// <summary>In EMU, as the file writes it: 12192000 x 6858000 is the usual 16:9 slide, 360000 is 1 cm.</summary>
public sealed record PptxSlideSize(long Width, long Height);

/// <summary>Content on a slide whose text pptx_read does not give: Kind is table, chart, diagram (SmartArt) or the graphic's
/// URI for anything else in a graphic frame; also a picture that is no picture object: picture fill (of the shape named) and
/// background picture (ShapeId 0; Name says whose: slide, layout or master).</summary>
public sealed record PptxUnread(string Kind, uint ShapeId, string Name);

/// <summary>Unread lists what the slide holds beyond its text shapes, so nothing is hidden; null when there is nothing.</summary>
public sealed record PptxSlide(int Number, IReadOnlyList<PptxShape> Shapes, IReadOnlyList<PptxUnread>? Unread, IReadOnlyList<PptxPicture>? Pictures = null);

public sealed record PptxDocument(string Path, IReadOnlyList<PptxSlide> Slides, PptxSlideSize? SlideSize = null);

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

    public static PptxDocument Read(string path) => Read(path, path);

    /// <summary>The deck in <paramref name="file"/> (read back after an edit, before it replaces the one at <paramref name="path"/>).
    /// Of any size: only the parts that are looked at are inflated.</summary>
    internal static PptxDocument Read(string file, string path)
    {
        using var stream = DataRoot.OpenShared(file);
        CheckPartSizes(stream);
        using var document = PresentationDocument.Open(stream, false);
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
            }).ToList() ?? [];
            foreach (var shape in tree?.Descendants().Where(e => PictureFilled(e) && !Skipped(e)) ?? [])
            {
                var drawing = shape.FirstChild?.GetFirstChild<P.NonVisualDrawingProperties>();
                unread.Add(new("picture fill", drawing?.Id?.Value ?? 0, drawing?.Name?.Value ?? ""));
            }
            var (background, owner) = Background(part);
            if (background?.BackgroundProperties?.GetFirstChild<A.BlipFill>() is not null)
                unread.Add(new("background picture", 0, owner is SlidePart ? "slide" : owner is SlideLayoutPart ? "layout" : "master"));
            // The preview picture of an embedded object is inside its graphic frame; it is not a picture of the slide.
            var pictures = tree?.Descendants<P.Picture>().Where(p => !Skipped(p) && !p.Ancestors<P.GraphicFrame>().Any()).Select(p =>
            {
                var drawing = p.NonVisualPictureProperties?.NonVisualDrawingProperties;
                var (box, rotation) = Place(p, part);
                return new PptxPicture(drawing?.Id?.Value ?? 0, drawing?.Name?.Value ?? "", box, rotation, drawing?.Description?.Value, PptxEditor.IsMedia(p) ? true : null);
            }).ToList();
            slides.Add(new(number, shapes, unread.Count > 0 ? unread : null, pictures is { Count: > 0 } ? pictures : null));
        }
        var size = presentation.Presentation?.SlideSize;
        return new(path, slides, size is { Cx.Value: var width, Cy.Value: var height } ? new(width, height) : null);
    }

    /// <summary>A shape or group filled with a picture: it shows one but is not a picture object.</summary>
    internal static bool PictureFilled(OpenXmlElement e) => e is P.Shape { ShapeProperties: { } s } && s.GetFirstChild<A.BlipFill>() is not null
        || e is P.GroupShape { GroupShapeProperties: { } g } && g.GetFirstChild<A.BlipFill>() is not null;

    /// <summary>The background a slide shows and the part it is written in: its own, else its layout's, else its master's.</summary>
    internal static (P.Background? Background, OpenXmlPart? Owner) Background(SlidePart slide)
    {
        var (layout, master) = (slide.SlideLayoutPart, slide.SlideLayoutPart?.SlideMasterPart);
        if (slide.Slide?.CommonSlideData?.Background is { } own) return (own, slide);
        if (layout?.SlideLayout?.CommonSlideData?.Background is { } layouts) return (layouts, layout);
        return (master?.SlideMaster?.CommonSlideData?.Background, master);
    }

    /// <summary>A place as the file may write it, in EMU: a whole number, or a number with a unit ("0.5in"); null when it is
    /// neither. The SDK's own Value throws for a unit.</summary>
    internal static long? Emu(OpenXmlSimpleType? value)
    {
        string text = value?.InnerText?.Trim() ?? "";
        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long whole)) return whole;
        double unit = text.Length < 3 ? 0 : text[^2..] switch { "mm" => 36_000, "cm" => 360_000, "in" => 914_400, "pt" => 12_700, "pc" or "pi" => 152_400, _ => 0 };
        return unit > 0 && double.TryParse(text[..^2], NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number)
            && Math.Abs(number * unit) < 1e15 ? (long)Math.Round(number * unit) : null;
    }

    /// <summary>Where a shape or picture is on the slide, as <see cref="PptxPicture"/> says.</summary>
    internal static (ShapeBox? Box, double? Rotation) Place(OpenXmlCompositeElement shape, SlidePart slide)
    {
        static A.Transform2D? Own(OpenXmlElement? e) => e?.GetFirstChild<P.ShapeProperties>()?.Transform2D;
        var transform = Own(shape);
        if (transform is null && shape.FirstChild?.GetFirstChild<P.ApplicationNonVisualDrawingProperties>()?.GetFirstChild<P.PlaceholderShape>() is { } placeholder)
            transform = Own(FindPlaceholder(slide.SlideLayoutPart?.SlideLayout?.CommonSlideData, placeholder, matchIndex: true))
                        ?? Own(FindPlaceholder(slide.SlideLayoutPart?.SlideMasterPart?.SlideMaster?.CommonSlideData, placeholder, matchIndex: false));
        if ((Emu(transform?.Offset?.X), Emu(transform?.Offset?.Y), Emu(transform?.Extents?.Cx), Emu(transform?.Extents?.Cy)) is not (long x, long y, long width, long height)) return (null, null);
        double? rotation = (transform!.Rotation?.Value ?? 0) is var turn && turn != 0 ? turn / 60000.0 : null;
        var box = new ShapeBox(x, y, width, height);
        if (Turned(turn)) box = Swap(box);
        foreach (var group in shape.Ancestors<P.GroupShape>())
        {
            var frame = group.GroupShapeProperties?.TransformGroup;
            if ((Emu(frame?.Offset?.X), Emu(frame?.Offset?.Y), Emu(frame?.Extents?.Cx), Emu(frame?.Extents?.Cy)) is not (long atX, long atY, long wide, long high)
                || (Emu(frame?.ChildOffset?.X), Emu(frame?.ChildOffset?.Y), Emu(frame?.ChildExtents?.Cx), Emu(frame?.ChildExtents?.Cy)) is not (long fromX, long fromY, > 0 and long innerWide, > 0 and long innerHigh)
                || (frame!.Rotation?.Value ?? 0) != 0 || frame.HorizontalFlip?.Value == true || frame.VerticalFlip?.Value == true) return (null, rotation);
            double across = (double)wide / innerWide, down = (double)high / innerHigh;
            box = new(atX + (long)Math.Round((box.X - fromX) * across), atY + (long)Math.Round((box.Y - fromY) * down),
                (long)Math.Round(box.Width * across), (long)Math.Round(box.Height * down));
        }
        return (box, rotation);
    }

    // PowerPoint's own rule: from 45 to 135 and from 225 to 315 degrees the seen width is the stored height.
    internal static bool Turned(int? rotation) => Math.Abs((rotation ?? 0) % 10_800_000) is >= 2_700_000 and < 8_100_000;

    /// <summary>The box with width and height changed over, about its middle.</summary>
    internal static ShapeBox Swap(ShapeBox box) => new(box.X + (box.Width - box.Height) / 2, box.Y + (box.Height - box.Width) / 2, box.Height, box.Width);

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

    // The parts the SDK may parse (XML and relationships) are inflated, counted and looked at for their depth before it loads any. Pictures, sound,
    // video and embedded objects are never inflated: their size does not matter to the reader. A part counts as XML when
    // its content type says so, or when it has none, so a slide renamed to another extension is still counted.
    internal static void CheckPartSizes(Stream package)
    {
        // A .pptx with an open password is an encrypted OLE compound file, not a zip; PowerPoint would ask for the password.
        Span<byte> head = stackalloc byte[8];
        if (package.ReadAtLeast(head, 8, throwOnEndOfStream: false) == 8 && head.SequenceEqual((ReadOnlySpan<byte>)[0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]))
            throw new InvalidDataException("This .pptx is protected with a password (encrypted); it is not opened.");
        System.IO.Compression.ZipArchive zip;
        try { zip = new(package, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true); }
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
                DataRoot.RefuseDeep(DataRoot.ReadCapped(stream, entry.FullName), entry.FullName);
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
        var (box, rotation) = Place(shape, slide);
        return new(drawing?.Id?.Value ?? 0, drawing?.Name?.Value ?? "", placeholder is null ? null : type,
            autofit?.LocalName is "normAutofit" or "spAutoFit" ? autofit.LocalName : "none",
            Int(autofit, "fontScale"), Int(autofit, "lnSpcReduction"), paragraphs, box, rotation);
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

    internal static P.Shape? FindPlaceholder(P.CommonSlideData? data, P.PlaceholderShape wanted, bool matchIndex)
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
