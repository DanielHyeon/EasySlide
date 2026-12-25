using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using ModelContextProtocol;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp;

/// <summary>What a draft changed besides its look, found by comparing the two files. Slides: for each slide, in order. Deck: what
/// is the whole deck's. NewFonts: typefaces the deck did not name, all on this PC.</summary>
public sealed record DesignDifferences(IReadOnlyList<IReadOnlyList<string>> Slides, IReadOnlyList<string> Deck, IReadOnlyList<string> NewFonts);

/// <summary>
/// A redesigned deck against the deck it was made from (a122 WP4), both as bytes, without PowerPoint. Refused: another number
/// or order of slides, words that differ, a file PowerPoint may have to repair, a font this PC does not have. Everything else
/// that is gone or different is told, for the operator to judge with the pictures.
///
/// Words: for each slide, and for its notes, the text boxes in the order the file draws them (shapes, shapes in groups, table
/// cells), and in their place the words of a SmartArt or chart. Of a box every character of its runs and fields, a line break and a
/// new paragraph each as one character; runs may be split otherwise. A box without a character does not count, so panels and
/// empty placeholders may come and go. Compared as written, code unit by code unit. No words here, but told when they are gone:
/// bullets written on the slide, and the text the layout or master shows. Not seen at all: words inside a picture, and words
/// that are there but have the colour of what is behind them (the pictures show that).
/// </summary>
public static class DesignDraft
{
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";

    public static DesignDifferences Compare(byte[] original, byte[] draft, Func<string, bool> installed)
    {
        PptxReader.CheckPartSizes(original);
        if (PackageCheck.Check(draft, out string? detail).Problem is { } unsafeFile)
        {
            if (detail is not null) Console.Error.WriteLine($"Axicultus.Mcp: design_draft: {detail}");
            throw new McpException($"The draft is not taken: {unsafeFile} When the deck itself has this, it is not redesigned through this server.");
        }
        PptxReader.CheckPartSizes(draft);
        if (PptxEditor.LooseEnds(draft).Except(PptxEditor.LooseEnds(original), StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } loose)
            throw new McpException($"The draft is damaged ({loose}); PowerPoint would want to repair it.");

        using var before = new Deck(original);
        using var after = new Deck(draft);
        if (after.Slides.Count != before.Slides.Count)
            throw new McpException($"The draft has {after.Slides.Count} slides and the deck has {before.Slides.Count}. A new design keeps every slide, in the same order.");
        if (!after.Ids.SequenceEqual(before.Ids) && after.Ids.Order().SequenceEqual(before.Ids.Order()))
            throw new McpException("The draft has the deck's slides in another order. A new design keeps the order.");
        for (int i = 0; i < before.Slides.Count; i++)
        {
            CheckWords($"Slide {i + 1}", Words(before.Slides[i], before.Slides[i].Slide), Words(after.Slides[i], after.Slides[i].Slide));
            CheckWords($"The notes of slide {i + 1}", Words(before.Slides[i].NotesSlidePart, before.Slides[i].NotesSlidePart?.NotesSlide),
                Words(after.Slides[i].NotesSlidePart, after.Slides[i].NotesSlidePart?.NotesSlide));
        }
        var faults = Faults(after.Document).Except(Faults(before.Document)).ToList();
        if (faults.Count > 0)
            throw new McpException($"The draft has faults the deck does not have, for which PowerPoint may want to repair it: {string.Join(" | ", faults.Take(5))}" +
                                   (faults.Count > 5 ? $" | and {faults.Count - 5} more." : ""));
        var fonts = Fonts(draft).Except(Fonts(original), StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
        if (fonts.Where(f => !installed(f)).ToList() is { Count: > 0 } missing)
            throw new McpException($"The draft uses fonts this PC does not have ({string.Join(", ", missing)}), so its pictures would show another font. Use an installed one, or the operator installs them first.");
        return new(before.Slides.Select((slide, i) => (IReadOnlyList<string>)SlideLosses(before, slide, after, after.Slides[i])).ToList(), DeckLosses(before, after), fonts);
    }

    /// <summary>Whether Windows has a font of this name (as PowerPoint lists it: "한컴 말랑말랑 Bold").</summary>
    internal static bool Installed(string font) => Names.Value.Contains(font);

    // Read once a run: the families under the names Windows' own font list gives them, in every language of the font.
    private static readonly Lazy<HashSet<string>> Names = new(() => System.Windows.Media.Fonts.SystemTypefaces
        .Select(t => t.TryGetGlyphTypeface(out var glyphs) ? glyphs : null).OfType<GlyphTypeface>()
        .SelectMany(g => g.Win32FamilyNames.Values.Concat(g.FamilyNames.Values)).ToHashSet(StringComparer.OrdinalIgnoreCase));

    private sealed class Deck : IDisposable
    {
        private readonly Dictionary<Uri, string> hashes = [];

        public Deck(byte[] bytes)
        {
            Document = PresentationDocument.Open(new MemoryStream(bytes, writable: false), false);
            Part = Document.PresentationPart ?? throw new InvalidDataException("The file has no presentation part.");
            var ids = Part.Presentation?.SlideIdList?.Elements<P.SlideId>().ToList() ?? [];
            Ids = [.. ids.Select(id => id.Id?.Value ?? 0)];
            Slides = [.. ids.Select(id => id.RelationshipId?.Value is { } r && Part.TryGetPartById(r, out var part) && part is SlidePart { Slide: not null } slide
                ? slide : throw new InvalidDataException("The slide list names a slide that is not in the file."))];
        }

        public PresentationDocument Document { get; }
        public PresentationPart Part { get; }
        public List<uint> Ids { get; }
        public List<SlidePart> Slides { get; }

        /// <summary>The SHA-256 of the picture a blip shows; null for none.</summary>
        public string? Picture(OpenXmlPart owner, A.Blip? blip)
        {
            if (blip?.Embed?.Value is not { } id || !owner.TryGetPartById(id, out var part)) return null;
            if (!hashes.TryGetValue(part!.Uri, out string? sha))
                using (var stream = part.GetStream(FileMode.Open, FileAccess.Read)) hashes[part.Uri] = sha = Convert.ToHexString(SHA256.HashData(stream));
            return sha;
        }

        public void Dispose() => Document.Dispose();
    }

    // --- words ---

    private static List<string> Words(OpenXmlPart? part, OpenXmlElement? root)
    {
        var words = new List<string>();
        foreach (var element in root?.Descendants() ?? [])
        {
            string? text = element.LocalName switch
            {
                "txBody" => Box(element),
                "chart" => PartWords(part!, Relation(element, "id")),
                "relIds" => PartWords(part!, Relation(element, "dm")),
                _ => null
            };
            if (text is not null && text.Trim('\n').Length > 0 && !PptxReader.Skipped(element)) words.Add(text);
        }
        return words;
    }

    // t: a run's, a field's and a formula's text.
    private static string Box(OpenXmlElement body) => string.Join("\n", body.ChildElements.Where(p => p.LocalName == "p").Select(p =>
        string.Concat(p.Descendants().Where(e => e.LocalName is "t" or "br" && !PptxReader.Skipped(e)).Select(e => e.LocalName == "br" ? "\v" : e.InnerText))));

    private static string? PartWords(OpenXmlPart owner, string? id)
    {
        if (id is null || !owner.TryGetPartById(id, out var part)) return null;
        var words = new StringBuilder();
        using var stream = part!.GetStream(FileMode.Open, FileAccess.Read);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        for (bool more = reader.Read(); more;)
        {
            if (reader.NodeType == XmlNodeType.Element && (reader.LocalName == "t" && reader.NamespaceURI == Drawing || reader.LocalName == "v")) words.Append(reader.ReadElementContentAsString()).Append('\n');
            else more = reader.Read();
        }
        return words.ToString();
    }

    private static string? Relation(OpenXmlElement element, string name) =>
        element.GetAttributes().FirstOrDefault(a => a.LocalName == name && a.NamespaceUri == Relationships).Value;

    private static void CheckWords(string where, List<string> before, List<string> after)
    {
        if (before.SequenceEqual(after, StringComparer.Ordinal)) return;
        const string rule = "A new design keeps every word as it is.";
        if (before.Order(StringComparer.Ordinal).SequenceEqual(after.Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new McpException($"{where}: the draft has the same text boxes in another order. Keep the deck's order of the boxes that hold text. {rule}");
        int n = before.Zip(after).TakeWhile(pair => string.Equals(pair.First, pair.Second, StringComparison.Ordinal)).Count();
        if (n >= before.Count) throw new McpException($"{where}: the draft has a text box the deck does not have: \"{Part(after[n], 0)}\". {rule}");
        if (n >= after.Count) throw new McpException($"{where}: a text box of the deck is not in the draft: \"{Part(before[n], 0)}\". {rule}");
        int at = before[n].Zip(after[n]).TakeWhile(pair => pair.First == pair.Second).Count();
        throw new McpException($"{where}: the words of text box {n + 1} differ from character {at + 1} on: \"{Part(before[n], at)}\"{Code(before[n], at)} in the deck, " +
                               $"\"{Part(after[n], at)}\"{Code(after[n], at)} in the draft. {rule}");
    }

    private static string Part(string text, int at)
    {
        string part = text.Substring(Math.Max(0, at - 10), Math.Min(30, text.Length - Math.Max(0, at - 10)));
        return part.Replace("\n", "¶").Replace("\v", "↵");
    }

    private static string Code(string text, int at) => at < text.Length ? $" (U+{(int)text[at]:X4})" : " (it ends there)";

    // --- file faults and fonts ---

    private static HashSet<string> Faults(PresentationDocument document) =>
        new OpenXmlValidator(FileFormatVersions.Microsoft365).Validate(document)
            .Select(e => $"{e.Part?.Uri.OriginalString.Split('/')[^2]}: {e.Description}").ToHashSet(StringComparer.Ordinal);

    private static readonly string[] Drawn = ["ppt/slides/", "ppt/slideLayouts/", "ppt/slideMasters/", "ppt/theme/", "ppt/charts/", "ppt/diagrams/"];

    // (not a theme's list of fonts by script, <a:font script="Jpan">: it names fonts nobody has)
    private static HashSet<string> Fonts(byte[] package)
    {
        var fonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var zip = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) && Drawn.Any(d => e.FullName.StartsWith(d, StringComparison.OrdinalIgnoreCase))))
        {
            using var stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            while (reader.Read())
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName is "latin" or "ea" or "cs" or "sym" or "buFont"
                    && reader.GetAttribute("typeface") is { Length: > 0 } face && face[0] != '+') fonts.Add(face);
        }
        return fonts;
    }

    // --- what may be lost ---

    private static List<string> SlideLosses(Deck before, SlidePart old, Deck after, SlidePart now)
    {
        var lost = new List<string>();
        // Whatever is counted: the ones the draft has fewer of.
        void Gone(IEnumerable<string> was, IEnumerable<string> @is, Func<string, string> say)
        {
            var left = @is.ToList();
            lost.AddRange(was.Where(w => !left.Remove(w)).Distinct().Select(say));
        }
        void Differs(string was, string @is, string what)
        {
            if (was == @is) return;
            lost.Add(@is.Length == 0 ? $"{what}: gone" : was.Length == 0 ? $"{what}: new, the deck had none here" : $"{what}: different");
        }

        Differs(Written(old, "transition"), Written(now, "transition"), "transition (and its timing)");
        Differs(Animation(old), Animation(now), "animation");
        var shapes = now.Slide!.Descendants<P.NonVisualDrawingProperties>().Select(p => p.Id?.InnerText).ToHashSet();
        if (Animation(now).Length > 0 && now.Slide.Timing!.Descendants<P.ShapeTarget>().Any(t => !shapes.Contains(t.ShapeId?.Value)))
            lost.Add("animation: it moves a shape that is not on the slide any more");
        Gone(Media(old), Media(now), _ => "sound or video: gone");

        var (was, @is) = (Items(before, old), Items(after, now));
        Gone(Blips(before, old).Select(b => b.Sha), Blips(after, now).Select(b => b.Sha),
            sha => $"picture '{Blips(before, old).First(b => b.Sha == sha).Name}': gone (or written with other bytes)");
        Gone(was.Where(i => i.Shared && i.Picture is not null).Select(i => i.Picture!), @is.Where(i => i.Picture is not null).Select(i => i.Picture!),
            sha => $"picture '{was.First(i => i.Picture == sha).Name}' of the layout or master (a logo?): not shown any more");
        Gone(was.Where(i => i.Shared && i.Text is not null).Select(i => i.Text!), @is.Where(i => i.Shared && i.Text is not null).Select(i => i.Text!),
            text => $"text \"{Part(text, 0)}\" of the layout or master: not shown any more");

        Gone(Covered(@is), Covered(was), what => $"{what}: may be covered by something in front of it");
        Gone(Outside(@is, after), Outside(was, before), what => $"{what}: reaches outside the slide");
        Gone(Hidden(now), Hidden(old), name => $"shape '{name}': hidden");
        Gone(Links(before, old), Links(after, now), link => $"link to {link}: gone");
        Gone(Bullets(old), Bullets(now), mark => $"bullet or number '{mark}': gone from a paragraph");
        if (now.Parts.Count(IsComments) < old.Parts.Count(IsComments)) lost.Add("review comments: gone");
        if (Off(old.Slide!, "show") != Off(now.Slide, "show")) lost.Add(Off(now.Slide, "show") ? "the slide is hidden now" : "the slide was hidden and is shown now");
        return lost;
    }

    private static List<string> DeckLosses(Deck before, Deck after)
    {
        var lost = new List<string>();
        var (old, now) = (before.Part.Presentation!, after.Part.Presentation!);
        static string Size(P.Presentation p) => $"{p.SlideSize?.Cx?.InnerText} x {p.SlideSize?.Cy?.InnerText}";
        if (Size(old) != Size(now)) lost.Add($"slide size: {Size(old)} before, {Size(now)} now (EMU)");
        static HashSet<string> Embedded(P.Presentation p) => [.. p.EmbeddedFontList?.Descendants<P.Font>().Select(f => f.Typeface?.Value ?? "") ?? []];
        lost.AddRange(Embedded(old).Except(Embedded(now)).Select(f => $"embedded font '{f}': gone; a PC without that font shows another"));
        foreach (var (name, what) in new[] { ("sectionLst", "sections"), ("custShowLst", "custom shows") })
            if (old.Descendants().Any(e => e.LocalName == name) && !now.Descendants().Any(e => e.LocalName == name)) lost.Add($"{what}: gone");
        static string Show(Deck d) => d.Part.PresentationPropertiesPart?.PresentationProperties?.ShowProperties?.OuterXml ?? "";
        if (Show(before) != Show(after)) lost.Add("slide show settings (loop, timings, kiosk): different");
        return lost;
    }

    private static bool Off(OpenXmlElement element, string flag) => element.GetAttributes().Any(a => a.LocalName == flag && a.Value is "0" or "false");

    private static string Written(SlidePart slide, string name) =>
        string.Concat(slide.Slide!.Descendants().Where(e => e.LocalName == name && !PptxReader.Skipped(e)).Select(e => e.OuterXml));

    // (PowerPoint and other programs write an empty timing tree: only one with a target moves anything)
    private static string Animation(SlidePart slide) =>
        slide.Slide!.Timing is { } timing && timing.Descendants().Any(e => e.LocalName is "spTgt" or "sldTgt" or "sndTgt" or "inkTgt") ? timing.OuterXml : "";

    private static List<string> Media(SlidePart slide) => [.. slide.DataPartReferenceRelationships.Select(r => r.DataPart).Distinct().Select(part =>
    {
        using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    })];

    private static bool IsComments(IdPartPair pair) => pair.OpenXmlPart.RelationshipType.EndsWith("/comments", StringComparison.OrdinalIgnoreCase);

    // The pictures of the slide itself, also in fills and groups; not its background, which a new design replaces.
    private static List<(string Sha, string Name)> Blips(Deck deck, SlidePart slide) =>
        [.. slide.Slide!.CommonSlideData?.ShapeTree?.Descendants<A.Blip>().Where(b => !PptxReader.Skipped(b)).Select(b => (Sha: deck.Picture(slide, b), Name: NameOf(b)))
            .Where(b => b.Sha is not null).Select(b => (b.Sha!, b.Name)) ?? []];

    private static string NameOf(OpenXmlElement inside) => inside.Ancestors()
        .Select(a => a.FirstChild?.GetFirstChild<P.NonVisualDrawingProperties>()?.Name?.Value).FirstOrDefault(n => n is not null) ?? "";

    private static List<string> Hidden(SlidePart slide) =>
        [.. slide.Slide!.Descendants<P.NonVisualDrawingProperties>().Where(p => p.Hidden?.Value == true).Select(p => p.Name?.Value ?? "")];

    private static List<string> Bullets(SlidePart slide) => [.. slide.Slide!.Descendants().Where(e => !PptxReader.Skipped(e))
        .Select(e => e switch { A.CharacterBullet c => c.Char?.Value, A.AutoNumberedBullet n => n.Type?.InnerText, _ => null }).OfType<string>()];

    private static List<string> Links(Deck deck, SlidePart slide)
    {
        string Target(OpenXmlElement link)
        {
            string? id = Relation(link, "id"), action = link.GetAttributes().FirstOrDefault(a => a.LocalName == "action").Value;
            string to = string.IsNullOrEmpty(id) ? ""
                : slide.HyperlinkRelationships.FirstOrDefault(r => r.Id == id)?.Uri.OriginalString
                  ?? (slide.TryGetPartById(id, out var part) && part is SlidePart other ? $"slide {deck.Slides.IndexOf(other) + 1}" : "");
            return $"{to} {action}".Trim();
        }
        return [.. slide.Slide!.Descendants().Where(e => e.LocalName is "hlinkClick" or "hlinkHover" or "hlinkMouseOver" && !PptxReader.Skipped(e)).Select(Target)];
    }

    // What the slide draws, from the back to the front: the master's shapes, the layout's, its own.
    private sealed record Item(string Name, string? Picture, string? Text, ShapeBox? Box, bool Covers, bool Shared)
    {
        public string Said => Picture is not null ? $"picture '{Name}'{(Shared ? " of the layout or master (a logo?)" : "")}" : $"text \"{Part(Text!, 0)}\"";
    }

    private static List<Item> Items(Deck deck, SlidePart slide)
    {
        var items = new List<Item>();
        void Add(OpenXmlPart? owner, P.CommonSlideData? data, bool shared)
        {
            foreach (var element in data?.ShapeTree?.Descendants().Where(e => e is P.Shape or P.Picture && !PptxReader.Skipped(e)).Cast<OpenXmlCompositeElement>() ?? [])
            {
                // A placeholder of the layout or master shows nothing on the slide.
                if (shared && element.FirstChild?.GetFirstChild<P.ApplicationNonVisualDrawingProperties>()?.GetFirstChild<P.PlaceholderShape>() is not null) continue;
                string? text = element is P.Shape { TextBody: { } body } && Box(body) is var written && written.Trim('\n').Length > 0 ? written : null;
                items.Add(new(element.FirstChild?.GetFirstChild<P.NonVisualDrawingProperties>()?.Name?.Value ?? "", element is P.Picture picture ? deck.Picture(owner!, picture.BlipFill?.Blip) : null,
                    text, PptxReader.Place(element, slide).Box, Covers(element), shared));
            }
        }
        var layout = slide.SlideLayoutPart;
        if (!Off(slide.Slide!, "showMasterSp") && layout?.SlideLayout is { } own)
        {
            if (!Off(own, "showMasterSp")) Add(layout.SlideMasterPart, layout.SlideMasterPart?.SlideMaster?.CommonSlideData, true);
            Add(layout, own.CommonSlideData, true);
        }
        Add(slide, slide.Slide!.CommonSlideData, false);
        return items;
    }

    // Filled, and not more than half transparent.
    private static bool Covers(OpenXmlCompositeElement element)
    {
        static bool Clear(OpenXmlElement e) => e.Descendants().Any(d => d.LocalName is "alpha" or "alphaModFix"
            && int.TryParse(d.GetAttributes().FirstOrDefault(a => a.LocalName is "val" or "amt").Value, out int part) && part < 50_000);
        if (element is P.Picture picture) return picture.BlipFill is not { } fill || !Clear(fill);
        var shape = (P.Shape)element;
        var filled = shape.ShapeProperties?.ChildElements.FirstOrDefault(e => e.LocalName is "solidFill" or "gradFill" or "pattFill" or "blipFill" or "noFill");
        return filled is null ? shape.ShapeStyle?.FillReference?.Index?.Value > 0 : filled.LocalName != "noFill" && !Clear(filled);
    }

    // The pictures and texts of which at least half lies under one thing in front of them.
    private static List<string> Covered(List<Item> items) => [.. items.Where((item, i) => (item.Picture ?? item.Text) is not null && item.Box is { Width: > 0, Height: > 0 } box
        && items.Skip(i + 1).Any(front => front is { Covers: true, Box: { } over }
            && Math.Max(0.0, Math.Min(box.X + box.Width, over.X + over.Width) - Math.Max(box.X, over.X))
             * Math.Max(0.0, Math.Min(box.Y + box.Height, over.Y + over.Height) - Math.Max(box.Y, over.Y)) >= (double)box.Width * box.Height / 2)).Select(i => i.Said)];

    // (0.1 cm is nothing anybody sees)
    private static List<string> Outside(List<Item> items, Deck deck) => deck.Part.Presentation!.SlideSize is not { Cx.Value: var width, Cy.Value: var height } ? []
        : [.. items.Where(i => !i.Shared && (i.Picture ?? i.Text) is not null && i.Box is { } b
            && (b.X < -36_000 || b.Y < -36_000 || b.X + b.Width > width + 36_000 || b.Y + b.Height > height + 36_000)).Select(i => i.Said)];
}
