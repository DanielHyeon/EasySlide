using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Xml;
using System.Xml.Linq;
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
/// A redesigned deck against the deck it was made from (a122 WP4), without PowerPoint; neither is ever whole in memory. Refused: another number
/// or order of slides, words that differ, a file PowerPoint may have to repair, a font this PC does not have. Everything else
/// that is gone, new or not to be seen any more is told, for the operator to judge with the pictures.
///
/// Words: for each slide, and for its notes, the text boxes in the order the file draws them (shapes, shapes in groups, table
/// cells), and in their place the words of a SmartArt (its data and its drawing) or chart. Of a box every character of its runs,
/// a line break and a new paragraph each as one character, and which characters are a field (slide number, date) of which kind;
/// runs may be split otherwise. A box without a character or field does not count, so panels and empty placeholders may come and
/// go. Compared as written, code unit by code unit. Words in an extension list are nobody's. The layout's and master's words a slide shows
/// may be gone (told), never new. A number of a numbered paragraph starts where it did, and so does the deck's slide number. No words
/// here, but told: bullets.
///
/// PowerPoint works out mc:AlternateContent and mc:Ignorable before it shows a word, by what it knows, which the names of the elements
/// do not tell. So these are not judged but kept: in every part whose words count the draft has the deck's blocks, each as often, marks
/// no other namespace as one to skip, and has no element this server does not know which the deck does not have.
///
/// Not to be decided from the file: words inside a picture, letters in the colour of what is behind them, text that runs out of
/// its box. The answer says so, and the pictures show it.
/// </summary>
public static class DesignDraft
{
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main",
        Presentation = "http://schemas.openxmlformats.org/presentationml/2006/main", Rule = "A new design keeps every word as it is.";

    /// <summary>Both paths are the caller's own copies, which nobody changes meanwhile. <paramref name="most"/>: what the draft may inflate to.</summary>
    public static DesignDifferences Compare(string original, string draft, Func<string, bool> installed, long most)
    {
        using var deckFile = DataRoot.OpenShared(original);
        using var draftFile = DataRoot.OpenShared(draft);
        PptxReader.CheckPartSizes(deckFile);
        if (PackageCheck.Check(draftFile, out string? detail, most).Problem is { } unsafeFile)
        {
            if (detail is not null) Console.Error.WriteLine($"Axicultus.Mcp: design_draft: {detail}");
            throw new McpException($"The draft is not taken: {unsafeFile} When the deck itself has this, it is not redesigned through this server.");
        }
        draftFile.Position = 0;
        PptxReader.CheckPartSizes(draftFile);
        if (PptxEditor.LooseEnds(draft).Except(PptxEditor.LooseEnds(original), StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } loose)
            throw new McpException($"The draft is damaged ({loose}); PowerPoint would want to repair it.");

        using var before = Deck.Open(deckFile, "The deck");
        using var after = Deck.Open(draftFile, "The draft");
        if (before.Slides.Count == 0) throw new McpException("The deck has no slide, so there is nothing to redesign.");
        if (after.Slides.Count != before.Slides.Count)
            throw new McpException($"The draft has {after.Slides.Count} slides and the deck has {before.Slides.Count}. A new design keeps every slide, in the same order.");
        if (!after.Ids.SequenceEqual(before.Ids) && after.Ids.Order().SequenceEqual(before.Ids.Order()))
            throw new McpException("The draft has the deck's slides in another order. A new design keeps the order.");
        if (after.FirstNumber != before.FirstNumber)
            throw new McpException($"The first slide number is {after.FirstNumber} in the draft and {before.FirstNumber} in the deck. {Rule}");
        var numbers = new List<List<string>>();
        for (int i = 0; i < before.Slides.Count; i++)
        {
            var (old, now) = (before.Slides[i], after.Slides[i]);
            CheckMarkup(i + 1, before, old, after, now);
            var (was, @is) = (Words(old, old.Slide), Words(now, now.Slide));
            CheckWords($"Slide {i + 1}", was, @is);
            CheckWords($"The notes of slide {i + 1}", Words(old.NotesSlidePart, old.NotesSlidePart?.NotesSlide), Words(now.NotesSlidePart, now.NotesSlidePart?.NotesSlide));
            var shown = SharedWords(before, old);
            if (SharedWords(after, now).FirstOrDefault(w => !shown.Remove(w)) is { } added)
                throw new McpException($"Slide {i + 1}: the layout or master shows text the deck does not show there: \"{Part(added.Text, 0)}\". {Rule}");
            numbers.Add(Numbers(i + 1, before, old, was, after, now, @is));
        }
        var faults = Faults(after.Document).Except(Faults(before.Document)).ToList();
        if (faults.Count > 0)
            throw new McpException($"The draft has faults the deck does not have, for which PowerPoint may want to repair it: {string.Join(" | ", faults.Take(5))}" +
                                   (faults.Count > 5 ? $" | and {faults.Count - 5} more." : ""));
        var fonts = after.Fonts.Except(before.Fonts, StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToList();
        if (fonts.Where(f => !installed(f)).ToList() is { Count: > 0 } missing)
            throw new McpException($"The draft uses fonts this PC does not have ({string.Join(", ", missing)}), so its pictures would show another font. Use an installed one, or the operator installs them first.");
        return new(before.Slides.Select((slide, i) => (IReadOnlyList<string>)[.. SlideLosses(before, slide, after, after.Slides[i]), .. numbers[i]]).ToList(), DeckLosses(before, after), fonts);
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
        private readonly Dictionary<Uri, Markup> markups = [];

        public static Deck Open(Stream file, string what)
        {
            try { return new(file); }
            catch (RingException ex) { throw new McpException($"{what} is not taken: {ex.Message}"); }
            catch (XmlException) { throw new McpException($"{what} is not taken: one of its XML parts is not well-formed or declares a DTD."); }
        }

        private Deck(Stream file)
        {
            Document = PresentationDocument.Open(file, false);
            Fonts = ReadFonts(Document); // (reads every XML part, before anything loads one)
            Part = Document.PresentationPart ?? throw new InvalidDataException("The file has no presentation part.");
            var ids = Part.Presentation?.SlideIdList?.Elements<P.SlideId>().ToList() ?? [];
            Ids = [.. ids.Select(id => id.Id?.Value ?? 0)];
            Slides = [.. ids.Select(id => id.RelationshipId?.Value is { } r && Part.TryGetPartById(r, out var part) && part is SlidePart { Slide: not null } slide
                ? slide : throw new InvalidDataException("The slide list names a slide that is not in the file."))];
            foreach (var slide in Slides)
                foreach (var (_, owner) in Owners(slide)) Frames(owner).Count(); // (a ring among them is refused here, before a word is read)
            Size = Part.Presentation!.SlideSize is { Cx.Value: var width, Cy.Value: var height } ? new(0, 0, width, height) : null;
        }

        public PresentationDocument Document { get; }
        public PresentationPart Part { get; }
        public HashSet<string> Fonts { get; }
        public List<uint> Ids { get; }
        public List<SlidePart> Slides { get; }
        public Area? Size { get; }
        public int FirstNumber => Part.Presentation!.FirstSlideNum?.Value ?? 1;

        /// <summary>What a part has of markup PowerPoint works out first, read once.</summary>
        public Markup Markup(OpenXmlPart part) => markups.TryGetValue(part.Uri, out var read) ? read : markups[part.Uri] = ReadMarkup(part);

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

    // --- what PowerPoint works out before it shows a word ---

    private const string Compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Blocks: the outermost mc:AlternateContent elements, each as one text that is the same when they say the same. Skips: the namespaces
    /// mc:Ignorable names, with their prefix.</summary>
    private sealed record Markup(List<string> Blocks, HashSet<(string Prefix, string? Namespace)> Skips);

    private static Markup ReadMarkup(OpenXmlPart part)
    {
        var markup = new Markup([], []);
        using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
        using var reader = XmlReader.Create(stream, Safe);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element) continue;
            foreach (string prefix in (reader.GetAttribute("Ignorable", Compatibility) ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) markup.Skips.Add((prefix, reader.LookupNamespace(prefix)));
            if (reader.LocalName != "AlternateContent" || reader.NamespaceURI != Compatibility) continue;
            using var block = reader.ReadSubtree();
            markup.Blocks.Add(Canonical(block));
        }
        return markup;
    }

    // An element as one text whatever prefixes, order of attributes, quotes, comments and line ends between elements it is written with. A prefix that a
    // value names (Requires="p14") counts as its namespace. (U+0001 is in no XML, so nothing in the file looks like the marks here.)
    private static string Canonical(XmlReader reader)
    {
        var text = new StringBuilder();
        bool inText = false; // right after <a:t>: there a space is a word
        while (reader.Read())
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    bool empty = reader.IsEmptyElement;
                    inText = reader.LocalName == "t";
                    text.Append(CultureInfo.InvariantCulture, $"\u0001<{{{reader.NamespaceURI}}}{reader.LocalName}");
                    var attributes = new List<string>();
                    for (bool more = reader.MoveToFirstAttribute(); more; more = reader.MoveToNextAttribute())
                        if (reader.NamespaceURI != "http://www.w3.org/2000/xmlns/")
                            attributes.Add($"\u0001 {{{reader.NamespaceURI}}}{reader.LocalName}={(reader.NamespaceURI == Compatibility || reader.LocalName == "Requires" ? Named(reader.Value) : reader.Value)}");
                    text.AppendJoin("", attributes.Order(StringComparer.Ordinal)).Append("\u0001>");
                    if (empty) text.Append("\u0001/");
                    break;
                case XmlNodeType.EndElement:
                    text.Append("\u0001/");
                    inText = false;
                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                case XmlNodeType.Whitespace when inText:
                    text.Append(reader.Value);
                    break;
            }
        return text.ToString();

        string Named(string value) => string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(name => name.Split(':') is var parts && reader.LookupNamespace(parts[0]) is { } space ? string.Join(':', parts.Skip(1).Prepend(space)) : name));
    }

    // The parts of a slide that hold words: its own, its layout's and master's (whether it shows them or not), its notes'.
    private static IEnumerable<(string What, OpenXmlPart Part)> Owners(SlidePart slide)
    {
        yield return ("", slide);
        if (slide.SlideLayoutPart is { } layout) yield return ("layout", layout);
        if (slide.SlideLayoutPart?.SlideMasterPart is { } master) yield return ("master", master);
        if (slide.NotesSlidePart is { } notes) yield return ("notes", notes);
    }

    private static void CheckMarkup(int slide, Deck before, SlidePart old, Deck after, SlidePart now)
    {
        var (was, @is) = (Owners(old).ToDictionary(o => o.What, o => o.Part), Owners(now).ToDictionary(o => o.What, o => o.Part));
        foreach (string what in new[] { "", "layout", "master", "notes" })
        {
            var (first, second) = (was.GetValueOrDefault(what), @is.GetValueOrDefault(what));
            string where = what.Length == 0 ? $"slide {slide}" : $"the {what} of slide {slide}";
            Check(where, first is null ? [] : [first], second is null ? [] : [second]);
            var known = Strangers(first?.RootElement).ToHashSet(StringComparer.Ordinal);
            if (second?.RootElement is { } root && root.Descendants<OpenXmlUnknownElement>().FirstOrDefault(e => e.Parent is not OpenXmlUnknownElement && !AddedByASave(e) && !known.Contains(Canonical(e))) is { } added)
                throw new McpException($"{Start(where)} ({second.Uri}): an element this server does not know ({added.Prefix}:{added.LocalName}) was added or changed, so nobody can say here what PowerPoint shows of it. " +
                                       $"Leave it exactly as the deck has it, or build the shape without it. {Rule}");
            Check($"a SmartArt or chart of {where}", first is null ? [] : [.. Frames(first)], second is null ? [] : [.. Frames(second)]);
        }

        static string Start(string where) => char.ToUpperInvariant(where[0]) + where[1..];

        void Check(string where, List<OpenXmlPart> deck, List<OpenXmlPart> draft)
        {
            var left = deck.SelectMany(p => before.Markup(p).Blocks).ToList();
            var strange = draft.FirstOrDefault(p => after.Markup(p).Blocks.Any(b => !left.Remove(b)));
            if (strange is not null || left.Count > 0)
                throw new McpException($"{Start(where)} ({(strange ?? draft.FirstOrDefault() ?? deck[0]).Uri}): a block that newer and older PowerPoint read differently (mc:AlternateContent) was added, changed or taken out. " +
                                       $"Leave such a block exactly as the deck has it, or build the shape without it. {Rule}");
            var skips = deck.SelectMany(p => before.Markup(p).Skips).ToHashSet();
            foreach (var part in draft)
                if (after.Markup(part).Skips.Except(skips).ToList() is { Count: > 0 } more)
                    throw new McpException($"{Start(where)} ({part.Uri}): the draft marks a namespace as one that a program may skip (mc:Ignorable {string.Join(' ', more.Select(m => m.Prefix))}), which the deck does not. " +
                                           $"Leave these marks exactly as the deck has them. {Rule}");
        }
    }

    // The outermost elements the reader has no class for.
    private static IEnumerable<string> Strangers(OpenXmlElement? root) => root?.Descendants<OpenXmlUnknownElement>().Where(e => e.Parent is not OpenXmlUnknownElement).Select(Canonical) ?? [];

    // The only two elements unknown here that PowerPoint adds when it saves a deck another program made (measured, a122): the number it gives a table's column
    // and row. Only in that very form and place: a number says nothing, and one element, attribute or letter more could.
    private static bool AddedByASave(OpenXmlUnknownElement element)
    {
        const string numbers = "http://schemas.microsoft.com/office/drawing/2014/main";
        var (name, uri) = element.Parent?.Parent?.Parent switch
        {
            A.GridColumn => ("colId", "{9D8B030D-6E8A-4147-A177-3AD203B41FA5}"),
            A.TableRow => ("rowId", "{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}"),
            _ => ("", "")
        };
        if (name.Length == 0) return false;
        using var reader = XmlReader.Create(new StringReader(element.Parent!.OuterXml), Safe);
        var written = XElement.Load(reader, LoadOptions.PreserveWhitespace);
        return Only(written, "uri") == uri && written.Nodes().ToList() is [XElement id] && id.Name == XName.Get(name, numbers) && !id.Nodes().Any() &&
               uint.TryParse(Only(id, "val"), NumberStyles.None, CultureInfo.InvariantCulture, out _);

        // The value of the element's one attribute; null when it has another, or more.
        static string? Only(XElement element, string name) => element.Attributes().Where(a => !a.IsNamespaceDeclaration).ToList() is [var one] && one.Name == name ? one.Value : null;
    }

    private static string Canonical(OpenXmlElement element)
    {
        using var reader = XmlReader.Create(new StringReader(element.OuterXml), Safe);
        return Canonical(reader);
    }

    // --- words ---

    /// <summary>Marks: the form of the shape the words are in, and the fields among them. Body: the text body; null for a chart or SmartArt.</summary>
    private sealed record Word(string Text, string Marks, OpenXmlElement? Body)
    {
        public bool Equals(Word? other) => other is not null && Text == other.Text && Marks == other.Marks;
        public override int GetHashCode() => HashCode.Combine(Text, Marks);
    }

    private static List<Word> Words(OpenXmlPart? part, OpenXmlElement? root, Func<OpenXmlElement, bool>? counts = null)
    {
        var words = new List<Word>();
        foreach (var element in root?.Descendants() ?? [])
        {
            var (text, fields) = element.LocalName switch
            {
                "txBody" when element.NamespaceUri is Presentation or Drawing => Box(element, everyForm: true),
                "chart" or "relIds" => Box(Frame(part!, element).Select(p => p.RootElement).OfType<OpenXmlElement>(), everyForm: true),
                _ => ("", "")
            };
            if (text.Trim('\n').Length == 0 && fields.Length == 0 || element.Ancestors().Any(a => a.LocalName == "extLst") || counts?.Invoke(element) == false) continue;
            words.Add(new(text, string.Concat(element.Ancestors().Select(Form).OfType<string>()) + fields, element.LocalName == "txBody" ? element : null));
        }
        return words;
    }

    // One of the forms a shape is written in for programs that know a namespace, or for the others; null for anything else.
    private static string? Form(OpenXmlElement element) => element switch
    {
        AlternateContentChoice choice => $"[for {string.Join(' ', (choice.Requires?.Value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(choice.LookupNamespace))}]",
        AlternateContentFallback => "[for others]",
        _ => null
    };

    // The letters of a text body, or of all text bodies of a chart's or SmartArt's part, run by run, with the breaks: t is a run's, a field's and a
    // formula's text. Of a chart its values and labels too (v; pt in a newer chart), each as a line.
    private static IEnumerable<(string Text, OpenXmlElement Element, OpenXmlElement Paragraph)> Letters(OpenXmlElement body, bool everyForm = false)
    {
        static bool Value(OpenXmlElement e) => e.LocalName == "v" || e.LocalName == "pt" && e.NamespaceUri == NewerChart;
        bool first = true;
        foreach (var paragraph in body.Descendants().Where(e => (e.LocalName == "p" && e.NamespaceUri == Drawing || Value(e)) && (everyForm || !PptxReader.Skipped(e))))
        {
            if (!first) yield return ("\n", paragraph, paragraph);
            first = false;
            if (Value(paragraph)) yield return (paragraph.InnerText, paragraph, paragraph);
            else foreach (var e in paragraph.Descendants().Where(e => e.LocalName is "t" or "br" && (everyForm || !PptxReader.Skipped(e))))
                yield return (e.LocalName == "br" ? "\v" : e.InnerText, e, paragraph);
        }
    }

    private static (string Text, string Fields) Box(OpenXmlElement body, bool everyForm = false) => Box([body], everyForm);

    // The text and its fields, the one way for a shape, a table cell, a SmartArt and a chart.
    private static (string Text, string Fields) Box(IEnumerable<OpenXmlElement> bodies, bool everyForm = false)
    {
        var (text, fields) = (new StringBuilder(), new StringBuilder());
        foreach (var body in bodies)
        {
            if (text.Length > 0) text.Append('\n');
            foreach (var (letters, element, _) in Letters(body, everyForm))
            {
                if (element.Parent is { LocalName: "fld" } field) fields.Append(CultureInfo.InvariantCulture, $"[{Attribute(field, "type")} at {text.Length}, {letters.Length}]");
                text.Append(letters);
            }
        }
        return (text.ToString(), fields.ToString());
    }

    private const string NewerChart = "http://schemas.microsoft.com/office/drawing/2014/chartex";

    private sealed class RingException(string message) : Exception(message);

    // The parts whose words a chart or SmartArt shows: a chart and its own shapes; a SmartArt's data, which PowerPoint shows, and the drawing the data names, for
    // programs that show that. One step each: what a drawing names is not followed but refused, so nothing here can go round.
    private static List<OpenXmlPart> Frame(OpenXmlPart owner, OpenXmlElement frame)
    {
        var parts = new List<OpenXmlPart>();
        OpenXmlPart? Take(string? id)
        {
            if (id is null || !owner.TryGetPartById(id, out var part)) return null;
            parts.Add(part!);
            return part;
        }
        RingException Ring(OpenXmlPart part) => new($"a SmartArt or chart of {owner.Uri} names a part that is in it already, so its words have no end ({part.Uri}). PowerPoint writes no such file; when the deck itself has this, it is not redesigned through this server.");

        if (frame.LocalName == "chart")
        {
            if (Take(Relation(frame, "id")) is { } chart) foreach (var shapes in chart.Parts.Select(p => p.OpenXmlPart).OfType<ChartDrawingPart>()) parts.Add(shapes);
        }
        else if (Take(Relation(frame, "dm")) is { } data && Take(DrawingOf(data)) is { } drawing && DrawingOf(drawing) is not null) throw Ring(drawing);
        return parts;
    }

    // The relationship under which a SmartArt's data names its drawing.
    private static string? DrawingOf(OpenXmlPart part)
    {
        using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
        using var reader = XmlReader.Create(stream, Safe);
        while (reader.Read())
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "dataModelExt" && reader.GetAttribute("relId") is { } id) return id;
        return null;
    }

    private static IEnumerable<OpenXmlPart> Frames(OpenXmlPart owner) =>
        (owner.RootElement?.Descendants().Where(e => e.LocalName is "chart" or "relIds").SelectMany(e => Frame(owner, e)) ?? []).DistinctBy(p => p.Uri);

    private static readonly XmlReaderSettings Safe = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    private static string? Relation(OpenXmlElement element, string name) =>
        element.GetAttributes().FirstOrDefault(a => a.LocalName == name && a.NamespaceUri == Relationships).Value;

    private static void CheckWords(string where, List<Word> before, List<Word> after)
    {
        if (before.SequenceEqual(after)) return;
        int n = before.Zip(after).TakeWhile(pair => pair.First == pair.Second).Count();
        if (n < before.Count && n < after.Count && before[n].Text == after[n].Text)
            throw new McpException($"{where}: text box {n + 1} (\"{Part(before[n].Text, 0)}\") holds the same letters, but not the same fields (slide number, date): " +
                                   $"{Said(before[n])} in the deck, {Said(after[n])} in the draft. PowerPoint writes its own text into a field. {Rule}");
        if (before.Select(w => w.Text).Order(StringComparer.Ordinal).SequenceEqual(after.Select(w => w.Text).Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new McpException($"{where}: the draft has the same text boxes in another order. Keep the deck's order of the boxes that hold text. {Rule}");
        if (n >= before.Count) throw new McpException($"{where}: the draft has a text box the deck does not have: \"{Part(after[n].Text, 0)}\". {Rule}");
        if (n >= after.Count) throw new McpException($"{where}: a text box of the deck is not in the draft: \"{Part(before[n].Text, 0)}\". {Rule}");
        var (old, now) = (before[n].Text, after[n].Text);
        int at = old.Zip(now).TakeWhile(pair => pair.First == pair.Second).Count();
        throw new McpException($"{where}: the words of text box {n + 1} differ from character {at + 1} on: \"{Part(old, at)}\"{Code(old, at)} in the deck, " +
                               $"\"{Part(now, at)}\"{Code(now, at)} in the draft. {Rule}");

        static string Said(Word word) => word.Marks.Length > 0 ? word.Marks : "none";
    }

    private static string Part(string text, int at)
    {
        string part = text.Substring(Math.Max(0, at - 10), Math.Min(30, text.Length - Math.Max(0, at - 10)));
        return part.Replace("\n", "¶").Replace("\v", "↵");
    }

    private static string Code(string text, int at) => at < text.Length ? $" (U+{(int)text[at]:X4})" : " (it ends there)";

    // What the layout and the master put on the slide, from the back to the front (not their placeholders, which show nothing there).
    private static List<(OpenXmlPart Part, P.CommonSlideData? Data)> Shared(SlidePart slide)
    {
        if (Off(slide.Slide!, "showMasterSp") || slide.SlideLayoutPart is not { SlideLayout: { } layout } owner) return [];
        var shared = new List<(OpenXmlPart, P.CommonSlideData?)> { (owner, layout.CommonSlideData) };
        if (!Off(layout, "showMasterSp") && owner.SlideMasterPart is { } master) shared.Insert(0, (master, master.SlideMaster?.CommonSlideData));
        return shared;
    }

    private static List<Word> SharedWords(Deck deck, SlidePart slide)
    {
        var seen = Items(deck, slide).Where(i => i.Shared && !i.Unseen).Select(i => i.Element).ToHashSet();
        return [.. Shared(slide).SelectMany(owner => Words(owner.Part, owner.Data, word => word.Ancestors().FirstOrDefault(a => a is P.Shape or P.GraphicFrame) is { } shape
            && (seen.Contains(shape) || PptxReader.Skipped(shape) && !IsPlaceholder(shape))))];
    }

    private static bool IsPlaceholder(OpenXmlElement shape) => shape.FirstChild?.GetFirstChild<P.ApplicationNonVisualDrawingProperties>()?.GetFirstChild<P.PlaceholderShape>() is not null;

    // --- how the words are shown ---

    // Where a paragraph's and a run's format comes from when they do not say: the shape's list style, its placeholders', the
    // master's text styles, the presentation's default (as PptxReader reads formats).
    private static List<OpenXmlElement?> Styles(Deck deck, SlidePart slide, OpenXmlElement body)
    {
        var styles = new List<OpenXmlElement?> { body.ChildElements.FirstOrDefault(e => e.LocalName == "lstStyle") };
        if (body.Parent is P.Shape shape && shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.GetFirstChild<P.PlaceholderShape>() is { } placeholder)
        {
            var master = slide.SlideLayoutPart?.SlideMasterPart?.SlideMaster;
            styles.Add(PptxReader.FindPlaceholder(slide.SlideLayoutPart?.SlideLayout?.CommonSlideData, placeholder, matchIndex: true)?.TextBody?.ListStyle);
            styles.Add(PptxReader.FindPlaceholder(master?.CommonSlideData, placeholder, matchIndex: false)?.TextBody?.ListStyle);
            styles.Add(placeholder.Type?.InnerText switch
            {
                "title" or "ctrTitle" => master?.TextStyles?.TitleStyle,
                null or "body" or "obj" or "subTitle" => master?.TextStyles?.BodyStyle,
                _ => master?.TextStyles?.OtherStyle
            });
        }
        styles.Add(deck.Part.Presentation!.DefaultTextStyle);
        return styles;
    }

    private static int Level(OpenXmlElement paragraph) => (paragraph as A.Paragraph)?.ParagraphProperties?.Level?.Value ?? 0;

    // The nearest of them that says: the run or paragraph itself first.
    private static T? Nearest<T>(OpenXmlElement? own, OpenXmlElement paragraph, List<OpenXmlElement?> styles, bool ofRuns, Func<OpenXmlElement, T?> read)
    {
        string level = $"lvl{Level(paragraph) + 1}pPr";
        var levels = styles.Select(s => s?.ChildElements.FirstOrDefault(e => e.LocalName == level)).Prepend((paragraph as A.Paragraph)?.ParagraphProperties);
        return levels.Select(l => ofRuns ? l?.GetFirstChild<A.DefaultRunProperties>() : l).Prepend(own).Select(e => e is null ? default : read(e)).FirstOrDefault(v => v is not null);
    }

    private static string? Attribute(OpenXmlElement element, string name) => element.GetAttributes().FirstOrDefault(a => a.LocalName == name && a.NamespaceUri.Length == 0).Value;

    // Bullets and numbers, and letters struck through or shown in capitals: compared character by character, as the words are the same.
    private static List<string> Numbers(int slide, Deck before, SlidePart old, List<Word> was, Deck after, SlidePart now, List<Word> @is)
    {
        var told = new List<string>();
        foreach (var (first, second) in was.Zip(@is).Where(p => p.First.Body is not null && p.Second.Body is not null))
        {
            var (a, b) = (Shown(before, old, first.Body!), Shown(after, now, second.Body!));
            string text = $"text \"{Part(first.Text, 0)}\"";
            void Flag(Func<Letter, bool> set, string added, string gone)
            {
                if (a.Letters.Zip(b.Letters).Any(p => !set(p.First) && set(p.Second))) told.Add($"{text}: {added}");
                if (a.Letters.Zip(b.Letters).Any(p => set(p.First) && !set(p.Second))) told.Add($"{text}: {gone}");
            }
            Flag(l => l.Struck, "struck through", "not struck through any more");
            Flag(l => l.Capital, "shown in capitals", "not shown in capitals any more");
            foreach (var (x, y) in a.Marks.Zip(b.Marks).Where(p => p.First != p.Second))
            {
                if (x is { Start: { } from } && y is { Start: { } to } && from != to)
                    throw new McpException($"Slide {slide}: a number starts at {to} in the draft and at {from} in the deck ({text}). {Rule}");
                told.Add(y is null ? $"bullet or number '{x!.Said}': gone from a paragraph" : x is null ? $"bullet or number '{y.Said}': new, the paragraph had none" : $"bullet or number '{x.Said}': '{y.Said}' now, or on another level");
            }
        }
        return [.. told.Distinct()];
    }

    private sealed record Mark(string Said, int? Start, int Level);
    private readonly record struct Letter(bool Struck, bool Capital);

    // Marks: of each paragraph with a character in it, its bullet or number (null for none).
    private static (List<Mark?> Marks, List<Letter> Letters) Shown(Deck deck, SlidePart slide, OpenXmlElement body)
    {
        var styles = Styles(deck, slide, body);
        var (marks, letters) = (new List<Mark?>(), new List<Letter>());
        foreach (var paragraph in Letters(body, everyForm: true).Where(l => l.Text.Trim('\n', '\v').Length > 0).Select(l => l.Paragraph).Distinct())
            marks.Add(Nearest(null, paragraph, styles, ofRuns: false, p => p.ChildElements.FirstOrDefault(e => e.LocalName is "buNone" or "buChar" or "buAutoNum" or "buBlip")) switch
            {
                A.CharacterBullet mark => new(mark.Char?.Value ?? "", null, 0),
                A.AutoNumberedBullet number => new($"{number.StartAt?.Value ?? 1}. ({number.Type?.InnerText})", number.StartAt?.Value ?? 1, Level(paragraph)),
                A.PictureBullet => new("a picture", null, 0),
                _ => null
            });
        foreach (var (text, element, paragraph) in Letters(body, everyForm: true))
        {
            string? Of(string name) => Nearest(RunProperties(element), paragraph, styles, ofRuns: true, e => Attribute(e, name));
            var (struck, capital) = (Of("strike") is "sngStrike" or "dblStrike", Of("cap") is "all" or "small");
            letters.AddRange(text.Select(c => new Letter(struck && !char.IsWhiteSpace(c), capital && char.IsLower(c))));
        }
        return (marks, letters);
    }

    private static OpenXmlElement? RunProperties(OpenXmlElement text) => text.Parent?.ChildElements.FirstOrDefault(e => e.LocalName == "rPr");

    // Letters nobody reads from their seat, though they are there: the file says it of a run.
    private static IEnumerable<string> LetterFlaws(Deck deck, SlidePart slide, OpenXmlElement body)
    {
        var styles = Styles(deck, slide, body);
        double scale = body.ChildElements.FirstOrDefault(e => e.LocalName == "bodyPr")?.GetFirstChild<A.NormalAutoFit>()?.FontScale?.Value / 100_000.0 ?? 1;
        foreach (var (text, element, paragraph) in Letters(body).Where(l => l.Text.Trim().Length > 0))
        {
            double size = Nearest(RunProperties(element), paragraph, styles, ofRuns: true, e => int.TryParse(Attribute(e, "sz"), out int sz) ? sz : (int?)null) ?? 1800;
            if (size * scale < 800) yield return string.Create(CultureInfo.InvariantCulture, $"text \"{Part(text, 0)}\": very small letters ({size * scale / 100:0.#} pt)");
            if (Nearest(RunProperties(element), paragraph, styles, ofRuns: true, e => e.ChildElements.FirstOrDefault(IsFill)) is { } fill && (fill.LocalName == "noFill" || Clear(fill)))
                yield return $"text \"{Part(text, 0)}\": letters one can see through";
        }
    }

    // --- file faults and fonts ---

    private static HashSet<string> Faults(PresentationDocument document) =>
        new OpenXmlValidator(FileFormatVersions.Microsoft365).Validate(document)
            .Select(e => $"{e.Part?.Uri.OriginalString.Split('/')[^2]}: {e.Description}").ToHashSet(StringComparer.Ordinal);

    // Every typeface an XML part names, whatever folder it is in; not the notes' and handouts', which no audience sees, and not a
    // theme's list of fonts by script (<a:font script="Jpan">: it names fonts nobody has).
    private static HashSet<string> ReadFonts(PresentationDocument document)
    {
        static bool Unshown(OpenXmlPart part) => part is NotesSlidePart or NotesMasterPart or HandoutMasterPart
            || part is ThemePart && part.GetParentParts().ToList() is { Count: > 0 } users && users.All(u => u is NotesMasterPart or HandoutMasterPart);
        var fonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in document.GetAllParts().Where(p => p.ContentType.EndsWith("xml", StringComparison.OrdinalIgnoreCase)))
        {
            bool shown = !Unshown(part);
            using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
            using var reader = XmlReader.Create(stream, Safe);
            while (reader.Read())
                if (shown && reader.NodeType == XmlNodeType.Element && reader.LocalName is "latin" or "ea" or "cs" or "sym" or "buFont"
                    && reader.GetAttribute("typeface") is { Length: > 0 } face && face[0] != '+') fonts.Add(face);
        }
        return fonts;
    }

    // --- what may be lost, and what is new ---

    private const string New = "new; words in it are not read";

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
        Differs(Animation(before, old), Animation(after, now), "animation");
        Differs(Above(old, p => Written(p, "transition")), Above(now, p => Written(p, "transition")), "transition of the layout or master (and its timing)");
        Differs(Above(old, p => Animation(before, p)), Above(now, p => Animation(after, p)), "animation of the layout or master");
        var shapes = now.Slide!.Descendants<P.NonVisualDrawingProperties>().Select(p => p.Id?.InnerText).ToHashSet();
        if (Moves(now) && now.Slide.Timing!.Descendants<P.ShapeTarget>().Any(t => !shapes.Contains(t.ShapeId?.Value)))
            lost.Add("animation: it moves a shape that is not on the slide any more");
        Gone(Media(old), Media(now), _ => "sound or video: gone");
        Gone(Media(now), Media(old), _ => "sound or video: new, the deck had none like it here");

        var (was, @is) = (Items(before, old), Items(after, now));
        static IEnumerable<string> Logos(List<Item> items) => items.Where(i => i.Shared && !i.Unseen && i.Picture is not null).Select(i => i.Picture!);
        static IEnumerable<string> Lines(List<Item> items) => items.Where(i => i.Shared && !i.Unseen && i.Text is not null).Select(i => i.Text!);
        Gone(Blips(before, old).Select(b => b.Sha), Blips(after, now).Select(b => b.Sha),
            sha => $"picture '{Blips(before, old).First(b => b.Sha == sha).Name}': gone (or written with other bytes)");
        Gone(Blips(after, now).Select(b => b.Sha), Blips(before, old).Select(b => b.Sha), sha => $"picture '{Blips(after, now).First(b => b.Sha == sha).Name}': {New}");
        Gone(Logos(was), Logos(@is), sha => $"{was.First(i => i.Picture == sha).Said}: not shown any more");
        Gone(Logos(@is), Logos(was), sha => $"{@is.First(i => i.Picture == sha).Said}: {New}");
        Gone(Lines(was), Lines(@is), text => $"text \"{Part(text, 0)}\" of the layout or master: not shown any more");
        if (Background(after, now) is { } background && background != Background(before, old)) lost.Add($"background picture: {New}");

        Gone(@is.SelectMany(i => i.Flaws), was.SelectMany(i => i.Flaws), flaw => flaw);
        foreach (var seen in @is.Where(i => !i.Shared && !i.Unseen && was.Any(w => w.Unseen && w.Said == i.Said))) lost.Add($"{seen.Said}: could not be seen in the deck and can be now");
        Gone(Covered(@is), Covered(was), what => $"{what}: may be covered by something in front of it");
        Gone(Mirrored(@is), Mirrored(was), name => $"table '{name}': its columns stand from right to left now");
        Gone(Mirrored(was), Mirrored(@is), name => $"table '{name}': its columns stand from left to right now");
        Gone(Hidden(now), Hidden(old), name => $"shape '{name}': hidden");
        Gone(Hidden(old), Hidden(now), name => $"shape '{name}': was hidden and is shown now");
        Gone(Links(before, old), Links(after, now), link => $"link to {link}: gone");
        Gone(Links(after, now), Links(before, old), link => $"link to {link}: new");
        if (Comments(now) < Comments(old)) lost.Add("review comments: gone");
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

    private static bool Off(OpenXmlElement element, string flag) => Attribute(element, flag) is "0" or "false";

    // What a slide's layout and master have of something.
    private static string Above(SlidePart slide, Func<OpenXmlPart, string> read) => string.Concat(Owners(slide).Where(o => o.What is "layout" or "master").Select(o => read(o.Part)));

    // A table drawn from right to left shows the same cells in another order.
    private static IEnumerable<string> Mirrored(List<Item> items) => items.Select(i => i.Element).OfType<P.GraphicFrame>()
        .Where(f => f.Descendants<A.TableProperties>().Any(t => t.RightToLeft?.Value == true)).Select(f => f.NonVisualGraphicFrameProperties?.NonVisualDrawingProperties?.Name?.Value ?? "");

    private static string Written(OpenXmlPart part, string name) =>
        string.Concat(part.RootElement!.Descendants().Where(e => e.LocalName == name && !PptxReader.Skipped(e)).Select(e => e.OuterXml));

    // (PowerPoint and other programs write an empty timing tree: only one with a target moves anything)
    private static bool Moves(OpenXmlPart part) => part.RootElement!.GetFirstChild<P.Timing>()?.Descendants().Any(e => e.LocalName is "spTgt" or "sldTgt" or "sndTgt" or "inkTgt") == true;

    // The animation, each shape by what it holds: another program numbers the shapes anew, and a number may be another shape's.
    private static string Animation(Deck deck, OpenXmlPart part)
    {
        if (!Moves(part)) return "";
        var timing = part.RootElement!.GetFirstChild<P.Timing>()!.CloneNode(true);
        foreach (var element in timing.Descendants().Where(e => Attribute(e, "spid") is not null))
            element.SetAttribute(new OpenXmlAttribute("spid", "", Holds(Attribute(element, "spid")!)));
        return timing.OuterXml;

        string Holds(string id)
        {
            var named = part.RootElement.Descendants<P.NonVisualDrawingProperties>().FirstOrDefault(p => p.Id?.InnerText == id && !PptxReader.Skipped(p));
            if (named?.Parent?.Parent is not { } shape) return id;
            string holds = string.Join('\n', Words(part, shape).Select(w => w.Text).Concat(shape.Descendants<A.Blip>().Select(b => deck.Picture(part, b) ?? "")));
            return holds.Length > 0 ? holds : named.Name?.Value ?? id;
        }
    }

    // The sounds and videos something on the slide plays (a relationship nobody names plays nothing).
    private static List<string> Media(SlidePart slide)
    {
        var named = slide.Slide!.Descendants().Where(e => !PptxReader.Skipped(e)).SelectMany(e => e.GetAttributes()).Where(a => a.NamespaceUri == Relationships).Select(a => a.Value).ToHashSet();
        return [.. slide.DataPartReferenceRelationships.Where(r => named.Contains(r.Id)).Select(r => r.DataPart).Distinct().Select(part =>
        {
            using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
            return Convert.ToHexString(SHA256.HashData(stream));
        })];
    }

    private static int Comments(SlidePart slide) => slide.Parts.Where(p => p.OpenXmlPart.RelationshipType.EndsWith("/comments", StringComparison.OrdinalIgnoreCase)).Sum(pair =>
    {
        int count = 0;
        using var stream = pair.OpenXmlPart.GetStream(FileMode.Open, FileAccess.Read);
        using var reader = XmlReader.Create(stream, Safe);
        while (reader.Read()) if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "cm") count++;
        return count;
    });

    // The pictures of the slide itself, also in fills and groups; not its background, which a new design replaces.
    private static List<(string Sha, string Name)> Blips(Deck deck, SlidePart slide) =>
        [.. slide.Slide!.CommonSlideData?.ShapeTree?.Descendants<A.Blip>().Where(b => !PptxReader.Skipped(b)).Select(b => (Sha: deck.Picture(slide, b), Name: NameOf(b)))
            .Where(b => b.Sha is not null).Select(b => (b.Sha!, b.Name)) ?? []];

    private static string? Background(Deck deck, SlidePart slide) => PptxReader.Background(slide) is ({ } background, { } owner)
        ? deck.Picture(owner, background.BackgroundProperties?.GetFirstChild<A.BlipFill>()?.Blip) : null;

    private static string NameOf(OpenXmlElement inside) => inside.Ancestors()
        .Select(a => a.FirstChild?.GetFirstChild<P.NonVisualDrawingProperties>()?.Name?.Value).FirstOrDefault(n => n is not null) ?? "";

    // The hidden shapes that hold something to read or see.
    private static List<string> Hidden(SlidePart slide) => [.. slide.Slide!.Descendants<P.NonVisualDrawingProperties>()
        .Where(p => p.Hidden?.Value == true && p.Parent?.Parent is { } shape && (shape is P.GraphicFrame || shape.Descendants().Any(e => e is A.Blip or P.GraphicFrame || e.LocalName == "t" && e.InnerText.Length > 0)))
        .Select(p => p.Name?.Value ?? "")];

    private static List<string> Links(Deck deck, SlidePart slide)
    {
        string Target(OpenXmlElement link)
        {
            string? id = Relation(link, "id"), action = Attribute(link, "action");
            string to = string.IsNullOrEmpty(id) ? ""
                : slide.HyperlinkRelationships.FirstOrDefault(r => r.Id == id)?.Uri.OriginalString
                  ?? (slide.TryGetPartById(id, out var part) && part is SlidePart other ? $"slide {deck.Slides.IndexOf(other) + 1}" : "");
            return $"{to} {action}".Trim();
        }
        return [.. slide.Slide!.Descendants().Where(e => e.LocalName is "hlinkClick" or "hlinkHover" or "hlinkMouseOver" && !PptxReader.Skipped(e)).Select(Target)];
    }

    // --- what is where ---

    // EMU; the box around a thing as it is turned.
    private readonly record struct Area(double Left, double Top, double Right, double Bottom)
    {
        public double Width => Right - Left;
        public double Height => Bottom - Top;
        public Area Cut(Area by) => new(Math.Max(Left, by.Left), Math.Max(Top, by.Top), Math.Min(Right, by.Right), Math.Min(Bottom, by.Bottom));
        public bool Empty => Width <= 0 || Height <= 0;
    }

    // What the slide draws, from the back to the front: the master's shapes, the layout's, its own; no hidden ones. Unseen: it is there
    // and nobody sees it. Flaws: whole lines of the answer.
    private sealed record Item(OpenXmlElement Element, string Said, string? Picture, string? Text, Area? Box, bool Covers, bool Shared, bool Unseen, List<string> Flaws);

    private const double Thin = 36_000, NoLine = 100_000; // 0.1 cm is nothing anybody sees; a line of 8 pt is as high as this

    private static List<Item> Items(Deck deck, SlidePart slide)
    {
        var items = new List<Item>();
        void Add(OpenXmlPart owner, P.CommonSlideData? data, bool shared)
        {
            foreach (var element in data?.ShapeTree?.Descendants().Where(e => e is P.Shape or P.Picture or P.GraphicFrame or P.ConnectionShape && !PptxReader.Skipped(e)).Cast<OpenXmlCompositeElement>() ?? [])
            {
                if (shared && IsPlaceholder(element) || element.Ancestors().Prepend(element).Any(a => a.FirstChild?.GetFirstChild<P.NonVisualDrawingProperties>()?.Hidden?.Value == true)) continue;
                string name = element.FirstChild?.GetFirstChild<P.NonVisualDrawingProperties>()?.Name?.Value ?? "", ours = shared ? " of the layout or master (a logo?)" : "";
                string? picture = element is P.Picture p ? deck.Picture(owner, p.BlipFill?.Blip) : null;
                string? text = element is P.Shape { TextBody: { } body } && Box(body).Text is var written && written.Trim('\n').Length > 0 ? written : null;
                string? said = picture is not null ? $"picture '{name}'{ours}" : text is not null ? $"text \"{Part(text, 0)}\"" : element is P.GraphicFrame frame ? $"{Kind(frame)} '{name}'" : null;
                var (flaws, box) = (new List<string>(), Place(element, slide));
                bool unseen = false;
                if (said is not null)
                {
                    void Flaw(bool there, string what)
                    {
                        if (!there) return;
                        flaws.Add($"{said}: {what}");
                        unseen = true;
                    }
                    if (box is { } at)
                    {
                        double least = picture is null ? NoLine : Thin;
                        Flaw(at.Width < least || at.Height < least, "it has (nearly) no size");
                        if (deck.Size is { } sheet && !unseen)
                        {
                            unseen = at.Cut(sheet).Empty;
                            if (at.Left < -Thin || at.Top < -Thin || at.Right > sheet.Right + Thin || at.Bottom > sheet.Bottom + Thin) flaws.Add($"{said}: reaches outside the slide");
                        }
                    }
                    else flaws.Add($"{said}: the file does not say where it is");
                    if (picture is not null)
                    {
                        var fill = ((P.Picture)element).BlipFill!;
                        var cut = fill.SourceRectangle;
                        Flaw((cut?.Left?.Value ?? 0) + (cut?.Right?.Value ?? 0) >= 95_000 || (cut?.Top?.Value ?? 0) + (cut?.Bottom?.Value ?? 0) >= 95_000, "cropped away");
                        Flaw(Clear(fill), "one can see through it");
                    }
                    foreach (var letters in element is P.Shape ? element.ChildElements.Where(e => e.LocalName == "txBody") : element.Descendants<A.TextBody>())
                        foreach (string flaw in LetterFlaws(deck, slide, letters))
                        {
                            flaws.Add(flaw);
                            unseen |= element is P.Shape;
                        }
                    if (text is not null && Depth(element) is { Length: > 0 } depth) flaws.Add($"{said}: set in 3D ({depth}), so it may be turned away or stand behind");
                    foreach (var cell in element.Descendants<A.TableCell>().Where(c => c.HorizontalMerge?.Value == true || c.VerticalMerge?.Value == true))
                        if (cell.TextBody is { } gone && Box(gone).Text is var hidden && hidden.Trim('\n').Length > 0) flaws.Add($"text \"{Part(hidden, 0)}\": in a table cell merged away");
                }
                // A line covers what is as wide as it is itself: a line, not a frame round something.
                double line = Line(element);
                bool stroke = line >= NoLine && box is { } about && line >= Math.Min(about.Width, about.Height);
                if (stroke) box = new(box!.Value.Left - line / 2, box.Value.Top - line / 2, box.Value.Right + line / 2, box.Value.Bottom + line / 2);
                items.Add(new(element, said ?? "", picture, text, box, stroke || Covers(owner, element), shared, unseen, flaws));
            }
        }
        foreach (var (part, data) in Shared(slide)) Add(part, data, true);
        Add(slide, slide.Slide!.CommonSlideData, false);
        return items;
    }

    // How wide the line of a shape is that says so itself; 0 for one without, or one that is see-through.
    private static double Line(OpenXmlElement element) => element.GetFirstChild<P.ShapeProperties>()?.GetFirstChild<A.Outline>() is { Width.Value: var width } line
        && line.ChildElements.FirstOrDefault(IsFill) is var fill && fill?.LocalName != "noFill" && (fill is null || !Clear(fill)) ? width : 0;

    // The turn and depth a shape with words, its letters or a group round it are set in.
    private static string Depth(OpenXmlElement shape) => string.Join("; ", shape.ChildElements.Where(e => e.LocalName is "spPr" or "txBody").SelectMany(e => e.LocalName == "txBody" ? e.ChildElements.Where(b => b.LocalName == "bodyPr") : [e])
        .Concat(shape.Ancestors<P.GroupShape>().Select(g => g.GroupShapeProperties).OfType<OpenXmlElement>())
        .SelectMany(e => e.ChildElements).Where(e => e.LocalName is "scene3d" or "sp3d").Select(e => e.LocalName == "sp3d" ? "depth " + string.Join(' ', e.GetAttributes().Select(a => a.Value))
            : string.Join(' ', e.Descendants().Where(d => d.LocalName is "camera" or "rot" && d.Ancestors().All(a => a.LocalName != "lightRig")).SelectMany(d => d.GetAttributes()).Select(a => a.Value))));

    private static string Kind(P.GraphicFrame frame) => frame.Graphic?.GraphicData?.Uri?.Value?.Split('/')[^1] switch { "table" => "table", "chart" or "chartex" => "chart", "diagram" => "SmartArt", _ => "object" };

    // Where a thing is on the slide with every turn and mirroring, its own and its groups'; null when the file does not say.
    private static Area? Place(OpenXmlCompositeElement element, SlidePart slide)
    {
        OpenXmlElement? frame = element is P.GraphicFrame graphic ? graphic.Transform : element.GetFirstChild<P.ShapeProperties>()?.Transform2D;
        if (frame is null) return PptxReader.Place(element, slide).Box is { } b ? new(b.X, b.Y, b.X + b.Width, b.Y + b.Height) : null; // its placeholder's
        static Area? Of(OpenXmlElement? transform, string offset, string extent)
        {
            var (at, size) = (transform?.ChildElements.FirstOrDefault(e => e.LocalName == offset), transform?.ChildElements.FirstOrDefault(e => e.LocalName == extent));
            static long? Emu(OpenXmlElement? e, string name) => e is null ? null : PptxReader.Emu(new StringValue(Attribute(e, name)));
            return (Emu(at, "x"), Emu(at, "y"), Emu(size, "cx"), Emu(size, "cy")) is (long x, long y, long width, long height) ? new(x, y, x + width, y + height) : null;
        }
        if (Of(frame, "off", "ext") is not { } own) return null;
        // (mirroring a thing by itself changes nothing about its place)
        var corners = Turn([(own.Left, own.Top), (own.Right, own.Top), (own.Right, own.Bottom), (own.Left, own.Bottom)], own, frame);
        foreach (var group in element.Ancestors<P.GroupShape>().Select(g => g.GroupShapeProperties?.TransformGroup))
        {
            if (Of(group, "off", "ext") is not { } to || Of(group, "chOff", "chExt") is not { Empty: false } from) return null;
            corners = Turn([.. corners.Select(c =>
            {
                double x = to.Left + (c.X - from.Left) * to.Width / from.Width, y = to.Top + (c.Y - from.Top) * to.Height / from.Height;
                return (group!.HorizontalFlip?.Value == true ? to.Left + to.Right - x : x, group.VerticalFlip?.Value == true ? to.Top + to.Bottom - y : y);
            })], to, group!);
        }
        return new(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y));

        static List<(double X, double Y)> Turn(List<(double X, double Y)> corners, Area about, OpenXmlElement transform)
        {
            if (!int.TryParse(Attribute(transform, "rot"), out int turn) || turn == 0) return corners;
            var (sin, cos) = Math.SinCos(turn / 60_000.0 * Math.PI / 180);
            double x = (about.Left + about.Right) / 2, y = (about.Top + about.Bottom) / 2;
            return [.. corners.Select(c => (x + (c.X - x) * cos - (c.Y - y) * sin, y + (c.X - x) * sin + (c.Y - y) * cos))];
        }
    }

    private static bool IsFill(OpenXmlElement e) => e.LocalName is "solidFill" or "gradFill" or "pattFill" or "blipFill" or "grpFill" or "noFill";

    // More than half transparent: a colour's alpha, as the changes it names one after another make it; a picture's.
    private static bool Clear(OpenXmlElement e) => e.Descendants().Where(d => d.LocalName is "alpha" or "alphaMod" or "alphaOff" or "alphaModFix").GroupBy(d => d.Parent)
        .Any(colour => colour.Aggregate(1.0, (part, change) => (change.LocalName, Percent(Attribute(change, change.LocalName == "alphaModFix" ? "amt" : "val"))) switch
        {
            (_, null) => part,
            ("alpha", { } to) => to,
            ("alphaOff", { } by) => part + by,
            (_, { } by) => part * by
        }) < 0.5);

    // (another way to write a percentage is a fault of the draft)
    private static double? Percent(string? value) => int.TryParse(value, out int part) ? part / 100_000.0 : null;

    // Filled, and not more than half transparent.
    private static bool Covers(OpenXmlPart owner, OpenXmlCompositeElement element)
    {
        static bool Filled(OpenXmlElement fill) => fill.LocalName != "noFill" && !Clear(fill);
        switch (element)
        {
            case P.Picture picture: return picture.BlipFill is not { } blip || !Clear(blip);
            case P.ConnectionShape: return false; // (nothing but its line)
            case P.Shape { UseBackgroundFill.Value: true }: return true; // filled with the slide's background
            case P.Shape shape:
                var fill = shape.ShapeProperties?.ChildElements.FirstOrDefault(IsFill);
                if (fill?.LocalName == "grpFill") fill = shape.Ancestors<P.GroupShape>().Select(g => g.GroupShapeProperties?.ChildElements.FirstOrDefault(IsFill)).FirstOrDefault(f => f is not null && f.LocalName != "grpFill");
                return fill is null ? shape.ShapeStyle?.FillReference?.Index?.Value > 0 : Filled(fill);
            case P.GraphicFrame frame when Kind(frame) == "table":
                // (the two table styles without a fill, by the ids PowerPoint gives them)
                return frame.Descendants<A.TableCellProperties>().Any(c => c.ChildElements.FirstOrDefault(IsFill) is { } cell && Filled(cell))
                    || frame.Descendants<A.TableStyleId>().FirstOrDefault()?.InnerText is { Length: > 0 } style && style is not ("{2D5ABB26-0587-4C30-8999-92F81FD0307C}" or "{5940675A-B579-460E-94D1-54222C63F5DA}");
            case P.GraphicFrame frame when Kind(frame) == "chart":
                return !(frame.Descendants().FirstOrDefault(e => e.LocalName == "chart") is { } chart && Relation(chart, "id") is { } id && owner.TryGetPartById(id, out var part)
                    && part is ChartPart { ChartSpace: { } space } && space.ChildElements.FirstOrDefault(e => e.LocalName == "spPr")?.ChildElements.FirstOrDefault(IsFill) is { } back && !Filled(back));
            default: return true;
        }
    }

    // What holds something and of which at least half lies under the things in front of it, all of them together.
    private static List<string> Covered(List<Item> items) => [.. items.Where((item, i) => item is { Said.Length: > 0, Box: { Empty: false } box }
        && Together([.. items.Skip(i + 1).Where(front => front is { Covers: true, Box: not null }).Select(front => front.Box!.Value.Cut(box)).Where(a => !a.Empty)]) >= box.Width * box.Height / 2).Select(i => i.Said)];

    private static double Together(List<Area> areas)
    {
        var edges = areas.SelectMany(a => new[] { a.Left, a.Right }).Distinct().Order().ToList();
        double sum = 0;
        foreach (var (left, right) in edges.Zip(edges.Skip(1)))
        {
            double down = double.NegativeInfinity;
            foreach (var a in areas.Where(a => a.Left <= left && a.Right >= right).OrderBy(a => a.Top))
            {
                sum += (right - left) * Math.Max(0, a.Bottom - Math.Max(down, a.Top));
                down = Math.Max(down, a.Bottom);
            }
        }
        return sum;
    }
}
