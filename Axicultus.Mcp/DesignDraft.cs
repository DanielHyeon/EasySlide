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
/// or order of slides, a word or field that differs or changes its visibility class, other content of a chart or SmartArt, a file PowerPoint may have to repair,
/// a font this PC does not have. Everything else that is gone or new is told, and so is what can cover or replace words in the picture: that is never
/// proven here. The drawn before and after pictures are the proof of what the audience sees, and the operator approves them.
///
/// The visibility class of words: whether the element that holds them or any round it is hidden, and the wrappers round it in order: the forms of an
/// mc:AlternateContent (by the namespaces they ask for), elements this server does not know or a program may skip, extensions, a merge that covers a table's cell. Found by going up
/// from the words, never by a name.
///
/// Words: for each slide, and for its notes, the text boxes in the order the file draws them (shapes, shapes in groups, table
/// cells), and in their place the words of a SmartArt (its data and its drawing) or chart. Of a box every character of its runs,
/// a line break and a new paragraph each as one character, and which characters are a field (slide number, date) of which kind;
/// runs may be split otherwise. A box without a character or field does not count, so panels and empty placeholders may come and
/// go. Compared as written, code unit by code unit. Words in an extension list may change their place only. The layout's and master's words stay too, except their
/// placeholders', which no slide shows. A number of a numbered paragraph starts where it did, and so does the deck's slide number. A bullet that
/// is a letter or a digit is a word too, but in a symbol font (Wingdings: an arrow, a check mark) it is a sign; another sign is told.
///
/// PowerPoint works out mc:AlternateContent and mc:Ignorable before it shows a word, by what it knows, which the names of the elements
/// do not tell. So these are not judged but kept: in every part whose words count the draft has the deck's blocks, each as often and at its place, marks
/// no other namespace as one to skip, and has the elements this server does not know that the deck has, no other and no less.
///
/// Not to be decided from the file: words inside a picture, letters in the colour of what is behind them, text that runs out of
/// its box, letters pressed together, a thick outline over words. Of a chart or SmartArt the answer says only that its look changed. The answer says so, and the pictures show it.
/// </summary>
public static partial class DesignDraft
{
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", Drawing = "http://schemas.openxmlformats.org/drawingml/2006/main",
        Presentation = "http://schemas.openxmlformats.org/presentationml/2006/main", Rule = "A new design keeps every word as it is.",
        InPowerPoint = "To change it, change it in PowerPoint, in the deck before design_draft or after design_apply. ";

    /// <summary>Both paths are the caller's own copies, which nobody changes meanwhile. <paramref name="most"/>: what the draft may inflate to; <paramref name="limit"/>: a minute.</summary>
    public static DesignDifferences Compare(string original, string draft, Func<string, bool> installed, long most, TimeSpan? limit = null) =>
        Within(limit ?? Limit, () => Compared(original, draft, installed, most));

    private static DesignDifferences Compared(string original, string draft, Func<string, bool> installed, long most)
    {
        using var deckFile = DataRoot.OpenShared(original);
        using var draftFile = DataRoot.OpenShared(draft);
        PptxReader.CheckPartSizes(deckFile);
        CheckParts(deckFile, "The deck");
        if (PackageCheck.Check(draftFile, out string? detail, most).Problem is { } unsafeFile)
        {
            if (detail is not null) Console.Error.WriteLine($"Axicultus.Mcp: design_draft: {detail}");
            throw new McpException($"The draft is not taken: {unsafeFile} When the deck itself has this, it is not redesigned through this server.");
        }
        draftFile.Position = 0;
        PptxReader.CheckPartSizes(draftFile);
        CheckParts(draftFile, "The draft");
        if (PptxEditor.LooseEnds(draft).Except(PptxEditor.LooseEnds(original), StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } loose)
            throw new McpException($"The draft is damaged ({loose}); PowerPoint would want to repair it.");

        using var before = Deck.Open(deckFile, "The deck");
        using var after = Deck.Open(draftFile, "The draft");
        if (after.Doubled is { } doubled)
            throw new McpException($"The draft is damaged ({doubled}: an extension list holds two extensions of one uri); PowerPoint does not open such a file. When the deck itself has this, it is not redesigned through this server.");
        if (before.Slides.Count == 0) throw new McpException("The deck has no slide, so there is nothing to redesign.");
        if (after.Slides.Count != before.Slides.Count)
            throw new McpException($"The draft has {after.Slides.Count} slides and the deck has {before.Slides.Count}. A new design keeps every slide, in the same order.");
        if (!after.Ids.SequenceEqual(before.Ids) && after.Ids.Order().SequenceEqual(before.Ids.Order()))
            throw new McpException("The draft has the deck's slides in another order. A new design keeps the order.");
        if (after.FirstNumber != before.FirstNumber)
            throw new McpException($"The first slide number is {after.FirstNumber} in the draft and {before.FirstNumber} in the deck. {Rule}");
        var numbers = new List<List<string>>();
        var compared = new HashSet<(Uri?, Uri?)>(); // layouts and masters, which many slides share
        for (int i = 0; i < before.Slides.Count; i++)
        {
            var (old, now) = (before.Slides[i], after.Slides[i]);
            var pairs = Pairs(old, now).Where(p => p.What is not ("layout" or "master") || compared.Add((p.First?.Uri, p.Second?.Uri))).ToList();
            foreach (var (what, first, second) in pairs) CheckMarkup(what.Length == 0 ? $"slide {i + 1}" : $"the {what} of slide {i + 1}", before, first, after, second);
            var (was, @is) = (Words(before, old, old.Slide), Words(after, now, now.Slide));
            CheckWords($"Slide {i + 1}", was, @is);
            CheckWords($"The notes of slide {i + 1}", Words(before, old.NotesSlidePart, old.NotesSlidePart?.NotesSlide), Words(after, now.NotesSlidePart, now.NotesSlidePart?.NotesSlide));
            var shown = SharedWords(before, old);
            if (SharedWords(after, now).FirstOrDefault(w => !shown.Remove(w)) is { } added)
                throw new McpException($"Slide {i + 1}: the layout or master shows text the deck does not show there: \"{Part(added.Text, 0)}\". {InPowerPoint}{Rule}");
            foreach (var (what, first, second) in pairs)
            {
                string where = what.Length == 0 ? $"Slide {i + 1}" : $"The {what} of slide {i + 1}";
                if (what is "layout" or "master") CheckSameWords(where, Words(before, first, first?.RootElement, OfNoPlaceholder), Words(after, second, second?.RootElement, OfNoPlaceholder), InPowerPoint);
                CheckPlaces(where, before, first, after, second);
                CheckCharts(where, before, first, after, second);
                CheckSmartArts(where, before, first, after, second);
            }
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
            catch (NotTakenException ex) { throw new McpException($"{what} is not taken: {ex.Message}"); }
            catch (XmlException) { throw new McpException($"{what} is not taken: one of its XML parts is not well-formed or declares a DTD."); }
        }

        private Deck(Stream file)
        {
            Document = PresentationDocument.Open(file, false);
            (Fonts, Doubled) = ReadParts(Document); // (reads every XML part, before anything loads one)
            Part = Document.PresentationPart ?? throw new InvalidDataException("The file has no presentation part.");
            var ids = Part.Presentation?.SlideIdList?.Elements<P.SlideId>().ToList() ?? [];
            Ids = [.. ids.Select(id => id.Id?.Value ?? 0)];
            Slides = [.. ids.Select(id => id.RelationshipId?.Value is { } r && Part.TryGetPartById(r, out var part) && part is SlidePart { Slide: not null } slide
                ? slide : throw new InvalidDataException("The slide list names a slide that is not in the file."))];
            foreach (var slide in Slides)
                foreach (var (_, owner) in Owners(slide)) Frames(this, owner).Count(); // (a ring among them is refused here, before a word is read)
            Size = Part.Presentation!.SlideSize is { Cx.Value: var width, Cy.Value: var height } ? new(0, 0, width, height) : null;
        }

        public PresentationDocument Document { get; }
        public PresentationPart Part { get; }
        public HashSet<string> Fonts { get; }
        public string? Doubled { get; }
        public List<uint> Ids { get; }
        public List<SlidePart> Slides { get; }
        public Area? Size { get; }
        public int FirstNumber => Part.Presentation!.FirstSlideNum?.Value ?? 1;

        /// <summary>What a part has of markup PowerPoint works out first, read once.</summary>
        public Markup Markup(OpenXmlPart part) => markups.TryGetValue(part.Uri, out var read) ? read : markups[part.Uri] = ReadMarkup(part);

        /// <summary>The SHA-256 of the picture a blip shows; null for none.</summary>
        public string? Picture(OpenXmlPart owner, A.Blip? blip) => blip?.Embed?.Value is { } id && owner.TryGetPartById(id, out var part) ? Sha(part!) : null;

        public string Sha(OpenXmlPart part) => Once(hashes, part.Uri, () => Hash(part));

        // Many slides may name one part, and one slide the same part a thousand times: everything read from a part is read once.
        private readonly Dictionary<Uri, string?> drawings = [];
        private readonly Dictionary<Uri, string> contents = [], wholes = [];
        private readonly Dictionary<(Uri, Uri?), SmartArt> smartArts = [];
        private readonly Dictionary<string, (string Text, string Fields, string Around)> boxes = [];
        private readonly Dictionary<OpenXmlElement, Seen> seen = new(ReferenceEqualityComparer.Instance);
        private readonly Dictionary<OpenXmlElement, string> places = new(ReferenceEqualityComparer.Instance);

        private static TValue Once<TKey, TValue>(Dictionary<TKey, TValue> known, TKey key, Func<TValue> read) where TKey : notnull
        {
            stop.ThrowIfCancellationRequested();
            return known.TryGetValue(key, out var value) ? value : known[key] = read();
        }

        /// <summary>The relationship under which a SmartArt's data names its drawing.</summary>
        public string? DrawingOf(OpenXmlPart part) => Once(drawings, part.Uri, () => ReadDrawingOf(part));

        /// <summary>What a chart's part holds besides its look.</summary>
        public string Content(OpenXmlPart part) => Once(contents, part.Uri, () => ChartContent(part));

        /// <summary>A part and all it leads to, as one text.</summary>
        public string Whole(OpenXmlPart part) => Once(wholes, part.Uri, () => DesignDraft.Whole(part));

        public SmartArt? SmartArt(OpenXmlPart owner, OpenXmlElement frame) => Related(owner, frame, "dm") is not { } data ? null
            : Related(owner, frame, "lo") is var layout ? Once(smartArts, (data.Uri, layout?.Uri), () => ReadSmartArt(data, layout)) : null;

        /// <summary>The words a chart or SmartArt shows.</summary>
        public (string Text, string Fields, string Around) Words(OpenXmlPart owner, OpenXmlElement frame)
        {
            var parts = Frame(this, owner, frame);
            return Once(boxes, string.Join('|', parts.Select(p => p.Uri)), () => Box(this, parts.Select(p => p.RootElement).OfType<OpenXmlElement>()));
        }

        /// <summary>Whether and how PowerPoint may leave an element out, by everything round it.</summary>
        public Seen Of(OpenXmlElement element) => seen.TryGetValue(element, out var known) ? known
            : seen[element] = See(this, element, element.Parent is { } parent ? Of(parent) : new(false, "", false, [], []));

        private readonly Dictionary<OpenXmlElement, Dictionary<OpenXmlElement, string>> merges = new(ReferenceEqualityComparer.Instance);

        /// <summary>The cells of a table that a merge covers, or may.</summary>
        public Dictionary<OpenXmlElement, string> Merges(OpenXmlElement table) => Once(merges, table, () => DesignDraft.Merges(table));

        /// <summary>The way from the part's root to an element, each shape and group on it by its words and its class, so that a shape more beside them changes nothing.</summary>
        public string Place(OpenXmlPart part, OpenXmlElement? element)
        {
            if (element is null) return "";
            if (places.TryGetValue(element, out string? known)) return known;
            stop.ThrowIfCancellationRequested();
            string holds = "";
            if (element.LocalName is "sp" or "grpSp" or "graphicFrame" or "pic" or "cxnSp")
            {
                var (text, fields, around) = Box(this, [element]);
                var frames = element.Descendants().Where(e => e.LocalName is "chart" or "relIds").Select(e => Words(part, e));
                holds = $" {Of(element).Hidden} {Convert.ToHexString(SHA256.HashData(Encoding.Unicode.GetBytes(string.Join('\u0001', frames.Prepend((text, fields, around))))))}";
            }
            return places[element] = $"{Place(part, element.Parent)}/{element.LocalName}{(element.LocalName == "ext" ? Attribute(element, "uri") : "")}{holds}";
        }

        public void Dispose() => Document.Dispose();
    }

    // --- what PowerPoint works out before it shows a word ---

    private const string Compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Blocks: the outermost mc:AlternateContent elements, each as one text that is the same when they say the same. Skips: the names
    /// mc:Ignorable and the other marks of that kind hold, with their namespace.</summary>
    private sealed record Markup(List<string> Blocks, HashSet<(string Mark, string? Namespace)> Skips);

    private static readonly string[] Marks = ["Ignorable", "ProcessContent", "MustUnderstand", "PreserveElements", "PreserveAttributes"];

    /// <summary>What PowerPoint may do with an element because of what is round it. Hidden: it or an element round it is a hidden shape or group. Around: the
    /// wrappers from the outside in. Loose: in an extension. Skips, Reads: what mc:Ignorable and mc:ProcessContent name there.</summary>
    private sealed record Seen(bool Hidden, string Around, bool Loose, HashSet<string> Skips, HashSet<string> Reads);

    private static Seen See(Deck deck, OpenXmlElement element, Seen above)
    {
        var (skips, reads) = (above.Skips, above.Reads);
        if (element.MCAttributes is { } marks)
        {
            static string[] Split(StringValue? value) => value?.Value?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
            if (Split(marks.Ignorable) is { Length: > 0 } ignorable) skips = [.. skips, .. ignorable.Select(p => element.LookupNamespace(p) ?? p)];
            if (Split(marks.ProcessContent) is { Length: > 0 } read) reads = [.. reads, .. read.Select(n => n.Split(':') is [var p, var name] ? $"{{{element.LookupNamespace(p)}}}{name}" : n)];
        }
        string space = element.NamespaceUri, around = "";
        bool extension = element.LocalName == "ext" && element.Parent?.LocalName == "extLst";
        if (space == Compatibility)
            around = element.LocalName switch
            {
                "Choice" => $"[mc:Choice for {string.Join(' ', (Attribute(element, "Requires") ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(p => element.LookupNamespace(p) ?? p))}]",
                "Fallback" => "[mc:Fallback]",
                _ => ""
            };
        else if (extension) around = $"[extension {Attribute(element, "uri")}]";
        else if (skips.Contains(space)) around = $"[{element.LocalName} of {space}, {(reads.Contains($"{{{space}}}{element.LocalName}") || reads.Contains($"{{{space}}}*") ? "mc:ProcessContent" : "mc:Ignorable")}]";
        else if (element is OpenXmlUnknownElement && (element.Parent is not OpenXmlUnknownElement || !space.StartsWith("http://schemas.openxmlformats.org/", StringComparison.Ordinal))) around = $"[{element.LocalName} of {space}]";
        else if (element.LocalName == "tc" && space == Drawing)
            around = element.Parent?.Parent is { LocalName: "tbl" } table && deck.Merges(table).TryGetValue(element, out string? merge) ? merge : On(element, "hMerge") || On(element, "vMerge") ? Marked : "";
        return new(above.Hidden || IsHidden(element), above.Around + around, above.Loose || extension, skips, reads);
    }

    private const string Merged = "[covered by a merge]", Marked = "[marked as merged away, but no merge covers it]", Crossed = "[in a span that crosses another]";

    // Measured in PowerPoint (a122, fourth review): a cell is covered when the gridSpan and rowSpan of a cell before it reach it, whether it says hMerge or vMerge or not;
    // with these marks alone it is shown. In a table of one column no rowSpan counts. What a span reaches that begins under another or runs into one is a class of its
    // own, so nobody has to know what PowerPoint makes of it.
    private static Dictionary<OpenXmlElement, string> Merges(OpenXmlElement table)
    {
        var rows = table.ChildElements.Where(e => e.LocalName == "tr").Select(r => r.ChildElements.Where(e => e.LocalName == "tc").ToList()).ToList();
        bool oneColumn = rows.All(r => r.Count <= 1);
        var covered = new Dictionary<OpenXmlElement, string>(ReferenceEqualityComparer.Instance);
        for (int row = 0; row < rows.Count; row++)
            for (int column = 0; column < rows[row].Count; column++)
            {
                var cell = rows[row][column];
                static int Span(OpenXmlElement cell, string name) => int.TryParse(Attribute(cell, name), out int span) ? Math.Clamp(span, 1, 100_000) : 1;
                var (wide, high) = (Span(cell, "gridSpan"), oneColumn ? 1 : Span(cell, "rowSpan"));
                if (wide == 1 && high == 1) continue;
                IEnumerable<OpenXmlElement> Reached() => rows.Skip(row).Take(high).SelectMany(r => r.Skip(column).Take(wide));
                string how = Reached().Any(c => covered.GetValueOrDefault(c) == Merged) ? Crossed : Merged;
                foreach (var other in Reached().Where(other => other != cell && covered.GetValueOrDefault(other) != Merged))
                {
                    stop.ThrowIfCancellationRequested();
                    covered[other] = how;
                }
            }
        return covered;
    }

    private static bool On(OpenXmlElement element, string flag) => Attribute(element, flag)?.Trim() is "1" or "true";

    // A shape, group, picture or frame of a slide, a chart or a SmartArt's drawing that says it is hidden.
    private static bool IsHidden(OpenXmlElement element) => element.ChildElements.Where(c => c.LocalName.StartsWith("nv", StringComparison.Ordinal)).SelectMany(c => c.ChildElements)
        .Any(c => c.LocalName == "cNvPr" && On(c, "hidden"));

    private static Markup ReadMarkup(OpenXmlPart part)
    {
        var markup = new Markup([], []);
        using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
        using var reader = XmlReader.Create(stream, Safe);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element) continue;
            stop.ThrowIfCancellationRequested();
            foreach (string mark in Marks)
                foreach (string name in (reader.GetAttribute(mark, Compatibility) ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) markup.Skips.Add(($"mc:{mark} {name}", reader.LookupNamespace(name.Split(':')[0])));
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
        {
            stop.ThrowIfCancellationRequested();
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

    private static IEnumerable<(string What, OpenXmlPart? First, OpenXmlPart? Second)> Pairs(SlidePart old, SlidePart now)
    {
        var (was, @is) = (Owners(old).ToDictionary(o => o.What, o => o.Part), Owners(now).ToDictionary(o => o.What, o => o.Part));
        return new[] { "", "layout", "master", "notes" }.Select(what => (what, was.GetValueOrDefault(what), @is.GetValueOrDefault(what)));
    }

    private const string Block = "a block that newer and older PowerPoint read differently (mc:AlternateContent)";

    private static void CheckMarkup(string where, Deck before, OpenXmlPart? first, Deck after, OpenXmlPart? second)
    {
        Check(where, first is null ? [] : [first], second is null ? [] : [second]);
        CheckStrangers(where, second?.Uri ?? first?.Uri, [first?.RootElement], [second?.RootElement]);
        string inside = $"a SmartArt or chart of {where}";
        List<OpenXmlPart> frames = first is null ? [] : [.. Frames(before, first)], now = second is null ? [] : [.. Frames(after, second)];
        Check(inside, frames, now);
        // (of a chart's own part nothing but its look may change, which says more)
        static bool Drawn(OpenXmlPart part) => part is not (ChartPart or ExtendedChartPart);
        CheckStrangers(inside, now.Concat(frames).FirstOrDefault(Drawn)?.Uri, frames.Where(Drawn).Select(p => p.RootElement), now.Where(Drawn).Select(p => p.RootElement));

        void Check(string where, List<OpenXmlPart> deck, List<OpenXmlPart> draft)
        {
            var (gone, added) = Unmatched(deck.SelectMany(p => before.Markup(p).Blocks), draft.SelectMany(p => after.Markup(p).Blocks));
            if (gone.Count > 0 || added.Count > 0)
            {
                var strange = added.Count > 0 ? draft.First(p => after.Markup(p).Blocks.Contains(added[0])) : draft.FirstOrDefault() ?? deck[0];
                throw new McpException($"{Start(where)} ({strange.Uri}): {Block} was added, changed or taken out. " +
                                       $"Leave such a block exactly as the deck has it, or build the shape without it. {Transition(gone.Concat(added))}{Rule}");
            }
            var skips = deck.SelectMany(p => before.Markup(p).Skips).ToHashSet();
            foreach (var part in draft)
                if (after.Markup(part).Skips.Except(skips).ToList() is { Count: > 0 } more)
                    throw new McpException($"{Start(where)} ({part.Uri}): the draft marks a namespace as one that a program may skip ({string.Join(' ', more.Select(m => m.Mark))}), which the deck does not. " +
                                           $"Leave these marks exactly as the deck has them. {Rule}");
        }
    }

    private static string Start(string where) => char.ToUpperInvariant(where[0]) + where[1..];

    // PowerPoint writes a transition with a duration, and every newer one, as such a block.
    private static string Transition(IEnumerable<string> blocks) => !blocks.Any(b => b.Contains($"{{{Presentation}}}transition", StringComparison.Ordinal)) ? ""
        : "It holds a transition, which this server cannot change: change the transition in PowerPoint, in the deck before design_draft or after design_apply. ";

    // Every element the reader has no class for, the outermost ones: the deck's, each as often.
    private static void CheckStrangers(string where, Uri? part, IEnumerable<OpenXmlElement?> deck, IEnumerable<OpenXmlElement?> draft)
    {
        static List<(string Written, OpenXmlUnknownElement Element)> Strangers(IEnumerable<OpenXmlElement?> roots) => [.. roots.OfType<OpenXmlElement>()
            .SelectMany(r => r.Descendants<OpenXmlUnknownElement>()).Where(e => e.Parent is not OpenXmlUnknownElement && !AddedByASave(e)).Select(e => (Canonical(e), e))];
        var (was, @is) = (Strangers(deck), Strangers(draft));
        var (gone, added) = Unmatched(was.Select(s => s.Written), @is.Select(s => s.Written));
        if (gone.Count == 0 && added.Count == 0) return;
        var (_, element) = added.Count > 0 ? @is.First(s => s.Written == added[0]) : was.First(s => s.Written == gone[0]);
        string words = Box(element).Text.Trim('\n');
        throw new McpException($"{Start(where)} ({part}): an element this server does not know ({element.Prefix}:{element.LocalName}{(words.Length > 0 ? $", with the words \"{Part(words, 0)}\"" : "")}) was " +
                               $"{(added.Count == 0 ? "taken out" : gone.Count == 0 ? "added" : "added or changed")}, so nobody can say here what PowerPoint shows of it. Leave it exactly as the deck has it, or build the shape without it. {Rule}");
    }

    // The deck's blocks at their places (called when they are the deck's, and the words too).
    private static void CheckPlaces(string where, Deck before, OpenXmlPart? first, Deck after, OpenXmlPart? second)
    {
        var (gone, added) = Unmatched(Blocks(before, first), Blocks(after, second));
        if (gone.Count + added.Count > 0)
            throw new McpException($"{where} ({second?.Uri}): {Block} stands at another place than in the deck. Leave it in the shape, group and paragraph it is in. {Transition(gone.Select(b => b.Written))}{Rule}");

        static IEnumerable<(string Written, string Place)> Blocks(Deck deck, OpenXmlPart? owner)
        {
            foreach (var part in owner is null ? [] : Frames(deck, owner).Prepend(owner))
            {
                var written = deck.Markup(part).Blocks;
                if (written.Count == 0) continue;
                static bool IsBlock(OpenXmlElement e) => e.LocalName == "AlternateContent" && e.NamespaceUri == Compatibility;
                var places = part.RootElement?.Descendants().Where(e => IsBlock(e) && !e.Ancestors().Any(IsBlock)).Select(e => deck.Place(part, e.Parent)).ToList() ?? [];
                if (places.Count != written.Count) throw new McpException($"{part.Uri}: the place of {Block} cannot be read, so the draft is not taken. {Rule}");
                foreach (var block in written.Zip(places)) yield return block;
            }
        }
    }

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

    /// <summary>Fields: the fields among them. Hidden, Around, Loose: their visibility class (<see cref="Seen"/>), of the shape they are in and of parts of the text.
    /// Body: the text body; null for a chart or SmartArt.</summary>
    private sealed record Word(string Text, string Fields, bool Hidden, string Around, bool Loose, OpenXmlElement? Body)
    {
        public bool Equals(Word? other) => other is not null && (Text, Fields, Hidden, Around, Loose) == (other.Text, other.Fields, other.Hidden, other.Around, other.Loose);
        public override int GetHashCode() => HashCode.Combine(Text, Fields, Hidden, Around);
    }

    private static List<Word> Words(Deck deck, OpenXmlPart? part, OpenXmlElement? root, Func<OpenXmlElement, bool>? counts = null)
    {
        var words = new List<Word>();
        foreach (var element in root?.Descendants() ?? [])
        {
            stop.ThrowIfCancellationRequested();
            var (text, fields, around) = element.LocalName switch
            {
                "txBody" when element.NamespaceUri is Presentation or Drawing => Box(deck, [element]),
                "chart" or "relIds" => deck.Words(part!, element),
                _ => ("", "", "")
            };
            if (text.Trim('\n').Length == 0 && fields.Length == 0 || counts?.Invoke(element) == false) continue;
            var seen = deck.Of(element);
            words.Add(new(text, fields, seen.Hidden, seen.Around + around, seen.Loose, element.LocalName == "txBody" ? element : null));
        }
        return words;
    }

    private static bool OfNoPlaceholder(OpenXmlElement word) => word.Ancestors().FirstOrDefault(a => a is P.Shape or P.GraphicFrame) is not { } shape || !IsPlaceholder(shape);

    // The letters of a text body, or of all text bodies of a chart's or SmartArt's part, run by run, with the breaks: t is a run's, a field's and a
    // formula's text. Of a chart its values and labels too (v; pt in a newer chart), each as a line; not the empty paragraph that only holds the format of an axis' letters (txPr).
    private static IEnumerable<(string Text, OpenXmlElement Element, OpenXmlElement Paragraph)> Letters(OpenXmlElement body, bool everyForm = false)
    {
        static bool Value(OpenXmlElement e) => e.LocalName == "v" || e.LocalName == "pt" && e.NamespaceUri == NewerChart;
        static bool Format(OpenXmlElement p) => p.Parent?.LocalName == "txPr" && !p.Descendants().Any(e => e.LocalName is "t" or "br");
        bool first = true;
        foreach (var paragraph in body.Descendants().Where(e => (e.LocalName == "p" && e.NamespaceUri == Drawing && !Format(e) || Value(e)) && (everyForm || !PptxReader.Skipped(e))))
        {
            if (!first) yield return ("\n", paragraph, paragraph);
            first = false;
            if (Value(paragraph)) yield return (paragraph.InnerText, paragraph, paragraph);
            else foreach (var e in paragraph.Descendants().Where(e => e.LocalName is "t" or "br" && (everyForm || !PptxReader.Skipped(e))))
                yield return (e.LocalName == "br" ? "\v" : e.InnerText, e, paragraph);
        }
    }

    // The text of one body, as PowerPoint shows it.
    private static (string Text, OpenXmlElement Body) Box(OpenXmlElement body) => (string.Concat(Letters(body).Select(l => l.Text)), body);

    // The text in every form, its fields, and what of it is hidden or in a wrapper that the whole is not in: the one way for a shape, a table cell, a SmartArt and a chart.
    private static (string Text, string Fields, string Around) Box(Deck deck, IEnumerable<OpenXmlElement> bodies)
    {
        var (text, fields, around) = (new StringBuilder(), new StringBuilder(), new StringBuilder());
        string last = "";
        foreach (var body in bodies)
        {
            if (text.Length > 0) text.Append('\n');
            var whole = deck.Of(body);
            var root = body.Ancestors().LastOrDefault() ?? body;
            var slide = (root as P.Slide)?.SlidePart;
            OpenXmlElement? marked = null, styled = null;
            List<OpenXmlElement?> styles = [], fonts = [];
            foreach (var (letters, element, paragraph) in Letters(body, everyForm: true))
            {
                stop.ThrowIfCancellationRequested();
                // A bullet of letters is read like a word; one of a symbol font is a sign, and only in a chart or SmartArt it stays with its font.
                if (paragraph != marked && paragraph is A.Paragraph && element != paragraph && (letters.Trim('\v').Length > 0 || element.Parent is A.Field))
                {
                    marked = paragraph;
                    if (paragraph.Parent != styled) fonts = FontStyles(slide, styled = paragraph.Parent!, styles = Styles(deck, slide, styled));
                    if (Bullet(paragraph, styles) is A.CharacterBullet { Char.Value: { } sign } && sign.EnumerateRunes().Any(r => Rune.IsLetter(r) || Rune.IsNumber(r))
                        && SymbolFont(paragraph, fonts) is var font && (font is null or "Symbol" || root.NamespaceUri != Presentation))
                        fields.Append(CultureInfo.InvariantCulture, $"[bullet \"{sign}\"{(font is null ? "" : $" in {font}")} at {text.Length}]");
                }
                var seen = deck.Of(element);
                string here = (seen.Hidden && !whole.Hidden ? "[hidden]" : "") + seen.Around[whole.Around.Length..];
                if (here != last) around.Append(CultureInfo.InvariantCulture, $"{(here.Length > 0 ? here : "[nothing]")} from {text.Length}");
                last = here;
                if (element.Parent is { LocalName: "fld" } field) fields.Append(CultureInfo.InvariantCulture, $"[{Attribute(field, "type")} at {text.Length}, {letters.Length}]");
                text.Append(letters);
            }
        }
        return (text.ToString(), fields.ToString(), around.ToString());
    }

    private const string NewerChart = "http://schemas.microsoft.com/office/drawing/2014/chartex";

    // (a file that is not taken, whatever it says: rings of parts, too many runs or letters)
    private sealed class NotTakenException(string message) : Exception(message);

    // The parts whose words a chart or SmartArt shows: a chart and its own shapes; a SmartArt's data, which PowerPoint shows, and the drawing the data names, for
    // programs that show that. One step each: what a drawing names is not followed but refused, so nothing here can go round.
    private static List<OpenXmlPart> Frame(Deck deck, OpenXmlPart owner, OpenXmlElement frame)
    {
        var parts = new List<OpenXmlPart>();
        OpenXmlPart? Take(string? id)
        {
            if (id is null || !owner.TryGetPartById(id, out var part)) return null;
            parts.Add(part!);
            return part;
        }
        NotTakenException Ring(OpenXmlPart part) => new($"a SmartArt or chart of {owner.Uri} names a part that is in it already, so its words have no end ({part.Uri}). PowerPoint writes no such file; when the deck itself has this, it is not redesigned through this server.");

        if (frame.LocalName == "chart")
        {
            if (Take(Relation(frame, "id")) is { } chart) foreach (var shapes in chart.Parts.Select(p => p.OpenXmlPart).OfType<ChartDrawingPart>()) parts.Add(shapes);
        }
        else if (Take(Relation(frame, "dm")) is { } data && Take(deck.DrawingOf(data)) is { } drawing && deck.DrawingOf(drawing) is not null) throw Ring(drawing);
        return parts;
    }

    private static string? ReadDrawingOf(OpenXmlPart part)
    {
        using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
        using var reader = XmlReader.Create(stream, Safe);
        while (reader.Read())
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "dataModelExt" && reader.GetAttribute("relId") is { } id) return id;
        return null;
    }

    private static IEnumerable<OpenXmlPart> Frames(Deck deck, OpenXmlPart owner) =>
        (owner.RootElement?.Descendants().Where(e => e.LocalName is "chart" or "relIds").SelectMany(e => Frame(deck, owner, e)) ?? []).DistinctBy(p => p.Uri);

    private static readonly XmlReaderSettings Safe = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    private static string? Relation(OpenXmlElement element, string name) =>
        element.GetAttributes().FirstOrDefault(a => a.LocalName == name && a.NamespaceUri == Relationships).Value;

    private static void CheckWords(string where, List<Word> deck, List<Word> draft)
    {
        CheckSameWords(where, deck.Where(w => w.Loose), draft.Where(w => w.Loose)); // (what no program shows stands where it likes)
        List<Word> before = [.. deck.Where(w => !w.Loose)], after = [.. draft.Where(w => !w.Loose)];
        if (before.SequenceEqual(after)) return;
        int n = before.Zip(after).TakeWhile(pair => pair.First == pair.Second).Count();
        if (n < before.Count && n < after.Count && before[n].Text == after[n].Text) throw Otherwise(where, $"text box {n + 1}", before[n], after[n]);
        if (before.Select(w => w.Text).Order(StringComparer.Ordinal).SequenceEqual(after.Select(w => w.Text).Order(StringComparer.Ordinal), StringComparer.Ordinal))
            throw new McpException($"{where}: the draft has the same text boxes in another order. Keep the deck's order of the boxes that hold text. {Rule}");
        if (n >= before.Count) throw new McpException($"{where}: the draft has a text box the deck does not have: \"{Part(after[n].Text, 0)}\". {Rule}");
        if (n >= after.Count) throw new McpException($"{where}: a text box of the deck is not in the draft: \"{Part(before[n].Text, 0)}\". {Rule}");
        var (old, now) = (before[n].Text, after[n].Text);
        int at = old.Zip(now).TakeWhile(pair => pair.First == pair.Second).Count();
        throw new McpException($"{where}: the words of text box {n + 1} differ from character {at + 1} on: \"{Part(old, at)}\"{Code(old, at)} in the deck, " +
                               $"\"{Part(now, at)}\"{Code(now, at)} in the draft. {Rule}");
    }

    // The same words, each as often, wherever they stand.
    private static void CheckSameWords(string where, IEnumerable<Word> deck, IEnumerable<Word> draft, string how = "")
    {
        var (gone, added) = Unmatched(deck, draft);
        if (gone.Select(g => (Was: g, Now: added.FirstOrDefault(a => a.Text == g.Text))).FirstOrDefault(p => p.Now is not null) is { Now: { } now, Was: var was }) throw Otherwise(where, "text", was, now, how);
        if (added.Count > 0) throw new McpException($"{where}: the draft has text the deck does not have: \"{Part(added[0].Text, 0)}\". {how}{Rule}");
        if (gone.Count > 0) throw new McpException($"{where}: text of the deck is not in the draft: \"{Part(gone[0].Text, 0)}\". {how}{Rule}");
    }

    // Two that hold the same letters.
    private static McpException Otherwise(string where, string what, Word was, Word now, string how = "")
    {
        string start = $"{where}: {what} (\"{Part(was.Text, 0)}\")";
        static string Said(string marks) => marks.Length > 0 ? marks : "none";
        if (was.Fields != now.Fields && (was.Fields + now.Fields).Contains("[bullet ", StringComparison.Ordinal))
            return new($"{start} holds the same letters, but not the same bullets of letters or digits (or fields): {Said(was.Fields)} in the deck, {Said(now.Fields)} in the draft. " +
                       $"The audience reads such a bullet as a word; for a new bullet take a sign (•, –, ■) or one of Wingdings, Wingdings 2, Wingdings 3 or Webdings, with that font named in the paragraph. {how}{Rule}");
        if (was.Fields != now.Fields)
            return new($"{start} holds the same letters, but not the same fields (slide number, date): " +
                       $"{Said(was.Fields)} in the deck, {Said(now.Fields)} in the draft. PowerPoint writes its own text into a field. {how}{Rule}");
        if (was.Hidden != now.Hidden)
            return new($"{start} {(was.Hidden ? "was hidden and is shown in the draft" : "is hidden in the draft and was shown")}, by itself or by a group it is in. {how}{Rule} Keep shown what is shown and hidden what is hidden.");
        if (was.Around.Contains(Merged, StringComparison.Ordinal) != now.Around.Contains(Merged, StringComparison.Ordinal))
            return new($"{start} {(now.Around.Contains(Merged, StringComparison.Ordinal) ? "is covered by a merge of table cells in the draft and was shown" : "was covered by a merge of table cells and is shown in the draft")}. {how}{Rule} Merge cells only when the covered ones hold no text.");
        if ((was.Around + now.Around).Split('[').Any(a => $"[{a}" is Marked or Crossed))
            return new($"{start} is in a table cell whose merge says something else: in the deck {Said(was.Around)}, in the draft {Said(now.Around)}. {how}{Rule} Leave the merges of cells with text as they are.");
        return new($"{start} stands in another wrapper, so PowerPoint may show it otherwise or not at all: in the deck {Said(was.Around)}, in the draft {Said(now.Around)}. Leave such wrappers exactly as the deck has them. {how}{Rule}");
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
        return [.. Shared(slide).SelectMany(owner => Words(deck, owner.Part, owner.Data, word => word.Ancestors().FirstOrDefault(a => a is P.Shape or P.GraphicFrame) is { } shape
            && (seen.Contains(shape) || PptxReader.Skipped(shape) && !IsPlaceholder(shape))))];
    }

    private static bool IsPlaceholder(OpenXmlElement shape) => shape.FirstChild?.GetFirstChild<P.ApplicationNonVisualDrawingProperties>()?.GetFirstChild<P.PlaceholderShape>() is not null;

    // --- how the words are shown ---

    // Where a paragraph's and a run's format comes from when they do not say: the shape's list style, its placeholders', the
    // master's text styles, the presentation's default (as PptxReader reads formats).
    private static List<OpenXmlElement?> Styles(Deck deck, SlidePart? slide, OpenXmlElement body)
    {
        var styles = new List<OpenXmlElement?> { body.ChildElements.FirstOrDefault(e => e.LocalName == "lstStyle") };
        if (body.Parent is P.Shape shape && shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.GetFirstChild<P.PlaceholderShape>() is { } placeholder)
        {
            var master = slide?.SlideLayoutPart?.SlideMasterPart?.SlideMaster;
            styles.Add(PptxReader.FindPlaceholder(slide?.SlideLayoutPart?.SlideLayout?.CommonSlideData, placeholder, matchIndex: true)?.TextBody?.ListStyle);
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

    // The bullet or number a paragraph has, its own or from its styles.
    private static OpenXmlElement? Bullet(OpenXmlElement paragraph, List<OpenXmlElement?> styles) =>
        Nearest(null, paragraph, styles, ofRuns: false, p => p.ChildElements.FirstOrDefault(e => e.LocalName is "buNone" or "buChar" or "buAutoNum" or "buBlip"));

    // Measured in PowerPoint (a122): in these fonts a bullet is drawn as a sign whatever character it is, by the name of the font alone (not its charset, panose or pitchFamily), and
    // never in another font. But in Symbol the letters are Greek ones and the digits are digits, so there a letter is a word all the same.
    private static readonly HashSet<string> SymbolFonts = new(StringComparer.OrdinalIgnoreCase) { "Wingdings", "Wingdings 2", "Wingdings 3", "Webdings", "Symbol" };

    // The symbol font a paragraph's bullet is drawn in; null for any other font, and when it is not certain which.
    private static string? SymbolFont(OpenXmlElement paragraph, List<OpenXmlElement?> fonts) =>
        Nearest(null, paragraph, fonts, ofRuns: false, p => p.ChildElements.FirstOrDefault(e => e.LocalName is "buFont" or "buFontTx")) is A.BulletFont { Typeface.Value: { } face }
        && SymbolFonts.TryGetValue(face, out string? font) ? font : null;

    // Of a body's styles those a bullet's font certainly comes from (measured): the shape's own; on a slide, of a placeholder its layout has under the same number and type, the layout's and the master's too.
    private static List<OpenXmlElement?> FontStyles(SlidePart? slide, OpenXmlElement body, List<OpenXmlElement?> styles) =>
        body.Parent is P.Shape shape && PlaceholderOf(shape) is { } placeholder && PptxReader.FindPlaceholder(slide?.SlideLayoutPart?.SlideLayout?.CommonSlideData, placeholder, matchIndex: true) is { } layout
        && PlaceholderOf(layout) is { } its && (its.Index?.Value ?? 0, its.Type?.InnerText) == (placeholder.Index?.Value ?? 0, placeholder.Type?.InnerText) ? styles[..^1] : styles[..1];

    private static P.PlaceholderShape? PlaceholderOf(P.Shape shape) => shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.GetFirstChild<P.PlaceholderShape>();

    private static string? Attribute(OpenXmlElement element, string name) => element.GetAttributes().FirstOrDefault(a => a.LocalName == name && a.NamespaceUri.Length == 0).Value;

    // Bullets and numbers, and letters struck through or shown in capitals: compared character by character, as the words are the same.
    private static List<string> Numbers(int slide, Deck before, SlidePart old, List<Word> was, Deck after, SlidePart now, List<Word> @is)
    {
        var told = new List<string>();
        var signs = new List<(string Text, Mark? Was, Mark? Now)>();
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
                if (x?.Symbol == true || y?.Symbol == true) signs.Add((first.Text, x, y));
                else told.Add(y is null ? $"bullet or number '{x!.Said}': gone from a paragraph" : x is null ? $"bullet or number '{y.Said}': new, the paragraph had none" : $"bullet or number '{x.Said}': '{y.Said}' now, or on another level");
            }
        }
        Signs("", signs);
        // (nothing else tells of these bullets; their words are the same, and of a layout or master they may stand in another order)
        foreach (var (what, one, other) in Pairs(old, now).Where(p => p.What.Length > 0))
            Signs($" in the {what}", Marks(before, one, what).Zip(Marks(after, other, what), (a, b) => (a.Text, a.Mark, b.Mark)).Where(p => p.Item2 != p.Item3 && (p.Item2?.Symbol == true || p.Item3?.Symbol == true)));
        return [.. told.Distinct()];

        void Signs(string there, IEnumerable<(string Text, Mark? Was, Mark? Now)> changed)
        {
            if (changed.ToList() is { Count: > 0 and var n } all)
                told.Add($"bullets changed: {n}{there}, to or from a sign of a symbol font (text \"{Part(all[0].Text, 0)}\": {Said(all[0].Was)} before, {Said(all[0].Now)} now)");
            static string Said(Mark? mark) => mark is null ? "none" : $"'{mark.Said}'";
        }

        static IEnumerable<(string Text, Mark? Mark)> Marks(Deck deck, OpenXmlPart? part, string what) => Words(deck, part, part?.RootElement, what == "notes" ? null : OfNoPlaceholder)
            .Where(w => w.Body is not null).OrderBy(w => w.Text, StringComparer.Ordinal).SelectMany(w => Shown(deck, null, w.Body!).Marks.Select(m => (w.Text, m)));
    }

    // Symbol: a sign of a symbol font.
    private sealed record Mark(string Said, int? Start, int Level, bool Symbol = false);
    private readonly record struct Letter(bool Struck, bool Capital);

    // Marks: of each paragraph with a character in it, its bullet or number (null for none).
    private static (List<Mark?> Marks, List<Letter> Letters) Shown(Deck deck, SlidePart? slide, OpenXmlElement body)
    {
        var styles = Styles(deck, slide, body);
        var fonts = FontStyles(slide, body, styles);
        var (marks, letters) = (new List<Mark?>(), new List<Letter>());
        foreach (var paragraph in Letters(body, everyForm: true).Where(l => l.Text.Trim('\n', '\v').Length > 0).Select(l => l.Paragraph).Distinct())
            marks.Add(Bullet(paragraph, styles) switch
            {
                A.CharacterBullet mark when SymbolFont(paragraph, fonts) is { } font => new($"{mark.Char?.Value} ({font})", null, 0, Symbol: true),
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
        new OpenXmlValidator(FileFormatVersions.Microsoft365).Validate(document, stop)
            .Select(e => $"{e.Part?.Uri.OriginalString.Split('/')[^2]}: {e.Description}").ToHashSet(StringComparer.Ordinal);

    // Every typeface an XML part names, whatever folder it is in; not the notes' and handouts', which no audience sees, and not a
    // theme's list of fonts by script (<a:font script="Jpan">: it names fonts nobody has). Doubled: the first part and uri of two extensions of one uri in one list.
    private static (HashSet<string> Fonts, string? Doubled) ReadParts(PresentationDocument document)
    {
        static bool Unshown(OpenXmlPart part) => part is NotesSlidePart or NotesMasterPart or HandoutMasterPart
            || part is ThemePart && part.GetParentParts().ToList() is { Count: > 0 } users && users.All(u => u is NotesMasterPart or HandoutMasterPart);
        var fonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? doubled = null;
        var lists = new HashSet<string>?[DataRoot.MaxDepth + 1]; // the extension list open at each depth, by the uris in it
        long letters = 0;
        foreach (var part in document.GetAllParts().Where(p => p.ContentType.EndsWith("xml", StringComparison.OrdinalIgnoreCase)))
        {
            bool shown = !Unshown(part), inWords = false;
            int runs = 0;
            using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
            using var reader = XmlReader.Create(stream, Safe);
            while (reader.Read())
            {
                if (inWords && reader.HasValue && (letters += reader.Value.Length) > MostLetters)
                    throw new NotTakenException($"its words have more than {MostLetters} letters, which nobody shows in a service.");
                if (reader.NodeType != XmlNodeType.Element) continue;
                stop.ThrowIfCancellationRequested();
                inWords = reader.LocalName is "t" or "v" or "pt" && !reader.IsEmptyElement;
                if (reader is { LocalName: "r" or "fld" or "br", NamespaceURI: Drawing } && ++runs > MostRuns)
                    throw new NotTakenException($"{part.Uri} has more than {MostRuns} runs of text, which no presentation has.");
                lists[reader.Depth] = reader.LocalName == "extLst" ? new(StringComparer.OrdinalIgnoreCase) : null;
                if (reader is { LocalName: "ext", Depth: > 0, NamespaceURI: Drawing or Presentation } && lists[reader.Depth - 1] is { } uris && reader.GetAttribute("uri") is { } uri && !uris.Add(uri.Trim()))
                    doubled ??= $"{part.Uri}, {uri}";
                if (shown && reader.LocalName is "latin" or "ea" or "cs" or "sym" or "buFont"
                    && reader.GetAttribute("typeface") is { Length: > 0 } face && face[0] != '+') fonts.Add(face);
            }
        }
        return (fonts, doubled);
    }

    // --- what may be lost, and what is new ---

    private const string New = "new; words in it are not read";

    private static List<string> SlideLosses(Deck before, SlidePart old, Deck after, SlidePart now)
    {
        var lost = new List<string>();
        // Whatever is counted: the ones the draft has fewer of.
        void Gone(IEnumerable<string> was, IEnumerable<string> @is, Func<string, string> say)
        {
            lost.AddRange(Unmatched(was, @is).Gone.Distinct().Select(one =>
            {
                stop.ThrowIfCancellationRequested();
                return say(one);
            }));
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
        // Whatever is told of one thing: its key says which thing by what it holds, never by its name, which copies share.
        void Told(IEnumerable<(string Key, string Line)> was, IEnumerable<(string Key, string Line)> @is)
        {
            var known = was.GroupBy(w => w.Key).ToDictionary(g => g.Key, g => g.Count());
            lost.AddRange(@is.GroupBy(i => i.Key).Where(g => g.Count() > known.GetValueOrDefault(g.Key)).Select(g => g.First().Line).Distinct());
        }
        var (blips, newBlips) = (Blips(before, old), Blips(after, now));
        Gone(blips.Select(b => b.Sha), newBlips.Select(b => b.Sha), sha => $"picture '{blips.First(b => b.Sha == sha).Name}': gone (or written with other bytes)");
        Gone(newBlips.Select(b => b.Sha), blips.Select(b => b.Sha), sha => $"picture '{newBlips.First(b => b.Sha == sha).Name}': {New}");
        if (Changed(before, PictureParts(before, old), after, PictureParts(after, now)) is > 0 and var pictures) lost.Add($"pictures changed: {pictures}; words in them are not read");
        if (Changed(before, Upper(old), after, Upper(now)) is > 0 and var upper) lost.Add($"pictures of the layout or master changed: {upper}; words in them are not read");
        IEnumerable<OpenXmlPart> Upper(SlidePart slide) => Owners(slide).Where(o => o.What is "layout" or "master").SelectMany(o => PictureParts(slide == old ? before : after, o.Part));
        Gone(Logos(was), Logos(@is), sha => $"{was.First(i => i.Picture == sha).Said}: not shown any more");
        Gone(Logos(@is), Logos(was), sha => $"{@is.First(i => i.Picture == sha).Said}: {New}");
        Gone(Lines(was), Lines(@is), text => $"text \"{Part(text, 0)}\" of the layout or master: not shown any more");
        if (Background(after, now) is { } background && background != Background(before, old)) lost.Add($"background picture: {New}");

        Told(was.SelectMany(i => i.Flaws), @is.SelectMany(i => i.Flaws));
        foreach (var seen in @is.Where(i => !i.Shared && !i.Unseen && was.Any(w => w.Unseen && w.Holds == i.Holds))) lost.Add($"{seen.Said}: could not be seen in the deck and can be now");
        Told(Covered(was), Covered(@is));
        lost.AddRange(WordsCovered(was, @is));
        Told(Mirrored(was, "right to left"), Mirrored(@is, "right to left"));
        Told(Mirrored(@is, "left to right"), Mirrored(was, "left to right"));
        Told(Unshown(before, old, "hidden"), Unshown(after, now, "hidden"));
        Told(Unshown(after, now, "was hidden and is shown now"), Unshown(before, old, "was hidden and is shown now"));
        Gone(SmartArts(before, old).Select(a => a.Art.Order), SmartArts(after, now).Select(a => a.Art.Order), _ => "SmartArt: its points are connected in another order; PowerPoint draws the words where they were, but its colours may stand otherwise");
        List<(string Look, string Said)> Frames(Deck deck, SlidePart slide) => [.. Owners(slide).Where(o => o.What != "notes").SelectMany(o => Looks(deck, o.Part, o.What.Length > 0 ? $" of the {o.What}" : ""))];
        var (drawn, redrawn) = (Frames(before, old), Frames(after, now));
        Gone(redrawn.Select(l => l.Look), drawn.Select(l => l.Look), look => $"{redrawn.First(l => l.Look == look).Said}: its look changed; compare its pictures");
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
    private static IEnumerable<(string, string)> Mirrored(List<Item> items, string way) => items.Where(i => i.Element is P.GraphicFrame frame && frame.Descendants<A.TableProperties>().Any(t => t.RightToLeft?.Value == true))
        .Select(i => (i.Holds, $"{i.Said}: its columns stand from {way} now"));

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
            stop.ThrowIfCancellationRequested();
            var named = part.RootElement.Descendants<P.NonVisualDrawingProperties>().FirstOrDefault(p => p.Id?.InnerText == id && !PptxReader.Skipped(p));
            if (named?.Parent?.Parent is not { } shape) return id;
            string holds = string.Join('\n', Words(deck, part, shape).Select(w => w.Text).Concat(shape.Descendants<A.Blip>().Select(b => deck.Picture(part, b) ?? "")));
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
    private static List<(string Sha, string Name, bool Hidden)> Blips(Deck deck, SlidePart slide) =>
        [.. slide.Slide!.CommonSlideData?.ShapeTree?.Descendants<A.Blip>().Where(b => !PptxReader.Skipped(b)).Select(b => (Sha: deck.Picture(slide, b), Name: NameOf(b), deck.Of(b).Hidden))
            .Where(b => b.Sha is not null).Select(b => (b.Sha!, b.Name, b.Hidden)) ?? []];

    // Every picture file a part names, whatever for: of a slide also its SmartArts' and charts', of a master its theme's. (An SVG stands beside the PNG for older programs, and PowerPoint draws the SVG.)
    private static IEnumerable<OpenXmlPart> PictureParts(Deck deck, OpenXmlPart owner) => Frames(deck, owner).Concat(owner.Parts.Select(p => p.OpenXmlPart).Where(p => p is ThemePart or ThemeOverridePart)).Prepend(owner)
        .SelectMany(p => p.Parts).Select(p => p.OpenXmlPart).Where(p => p.RelationshipType.EndsWith("/image", StringComparison.Ordinal) || p.RelationshipType.EndsWith("/hdphoto", StringComparison.Ordinal));

    private static int Changed(Deck before, IEnumerable<OpenXmlPart> old, Deck after, IEnumerable<OpenXmlPart> now)
    {
        var (was, @is) = (old.Select(before.Sha).ToHashSet(), now.Select(after.Sha).ToHashSet());
        return Math.Max(was.Except(@is).Count(), @is.Except(was).Count());
    }

    private static string? Background(Deck deck, SlidePart slide) => PptxReader.Background(slide) is ({ } background, { } owner)
        ? deck.Picture(owner, background.BackgroundProperties?.GetFirstChild<A.BlipFill>()?.Blip) : null;

    private static string NameOf(OpenXmlElement inside) => inside.Ancestors()
        .Select(a => a.FirstChild?.GetFirstChild<P.NonVisualDrawingProperties>()?.Name?.Value).FirstOrDefault(n => n is not null) ?? "";

    // The hidden pictures and frames that hold no words (hidden words are compared with the words).
    private static List<(string, string)> Unshown(Deck deck, SlidePart slide, string said) =>
        [.. Blips(deck, slide).Where(b => b.Hidden).Select(b => (b.Sha, $"picture '{b.Name}': {said}")),
         .. slide.Slide!.Descendants<P.GraphicFrame>().Where(f => deck.Of(f).Hidden && !PptxReader.Skipped(f) && Words(deck, slide, f).Count == 0)
             .Select(f => (Kind(f), $"{Kind(f)} '{f.NonVisualGraphicFrameProperties?.NonVisualDrawingProperties?.Name?.Value}': {said}"))];

    private static List<string> Links(Deck deck, SlidePart slide)
    {
        string Target(OpenXmlElement link)
        {
            stop.ThrowIfCancellationRequested();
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
        public bool Touches(Area other) => Left < other.Right && other.Left < Right && Top < other.Bottom && other.Top < Bottom; // (a box without a height, which grows with its words, too)
    }

    // What the slide draws, from the back to the front: the master's shapes, the layout's, its own; no hidden ones. Holds: its words, or its picture:
    // what tells it from others. Unseen: it is there and nobody sees it. Flaws: whole lines of the answer. Fill: what it is filled with, however thin; null for nothing. Covers: filled and not see-through.
    private sealed record Item(OpenXmlElement Element, string Name, string Said, string Holds, bool Words, string? Picture, string? Text, Area? Box, string? Fill, bool Covers, bool Shared, bool Unseen, List<(string Key, string Line)> Flaws);

    private const double Thin = 36_000, NoLine = 100_000; // 0.1 cm is nothing anybody sees; a line of 8 pt is as high as this

    private static List<Item> Items(Deck deck, SlidePart slide)
    {
        var items = new List<Item>();
        void Add(OpenXmlPart owner, P.CommonSlideData? data, bool shared)
        {
            foreach (var element in data?.ShapeTree?.Descendants().Where(e => e is P.Shape or P.Picture or P.GraphicFrame or P.ConnectionShape && !PptxReader.Skipped(e)).Cast<OpenXmlCompositeElement>() ?? [])
            {
                stop.ThrowIfCancellationRequested();
                if (shared && IsPlaceholder(element) || deck.Of(element).Hidden) continue;
                string name = element.FirstChild?.GetFirstChild<P.NonVisualDrawingProperties>()?.Name?.Value ?? "", ours = shared ? " of the layout or master (a logo?)" : "";
                string? picture = element is P.Picture p ? deck.Picture(owner, p.BlipFill?.Blip) : null;
                string? text = element is P.Shape { TextBody: { } body } && Box(body).Text is var written && written.Trim('\n').Length > 0 ? written : null;
                string held = string.Join('\n', Words(deck, owner, element).Select(w => w.Text));
                string holds = picture ?? (held.Length > 0 ? held : element is P.GraphicFrame wordless ? Kind(wordless) : "");
                string? said = picture is not null ? $"picture '{name}'{ours}" : text is not null ? $"text \"{Part(text, 0)}\"" : element is P.GraphicFrame frame ? $"{Kind(frame)} '{name}'" : null;
                var (flaws, box) = (new List<(string, string)>(), Place(element, slide));
                void Flawed(string what) => flaws.Add(($"{holds}\u0001{what}", $"{said}: {what}"));
                bool unseen = false;
                if (said is not null)
                {
                    void Flaw(bool there, string what)
                    {
                        if (!there) return;
                        Flawed(what);
                        unseen = true;
                    }
                    if (box is { } at)
                    {
                        double least = picture is null ? NoLine : Thin;
                        Flaw(at.Width < least || at.Height < least, "it has (nearly) no size");
                        if (deck.Size is { } sheet && !unseen)
                        {
                            unseen = at.Cut(sheet).Empty;
                            if (at.Left < -Thin || at.Top < -Thin || at.Right > sheet.Right + Thin || at.Bottom > sheet.Bottom + Thin) Flawed("reaches outside the slide");
                        }
                    }
                    else Flawed("the file does not say where it is");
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
                            flaws.Add((flaw, flaw));
                            unseen |= element is P.Shape;
                        }
                    if (text is not null && Depth(element) is { Length: > 0 } depth) Flawed($"set in 3D ({depth}), so it may be turned away or stand behind");
                }
                // A line covers what is as wide as it is itself: a line, not a frame round something.
                double line = Line(element);
                bool stroke = line >= NoLine && box is { } about && line >= Math.Min(about.Width, about.Height);
                if (stroke) box = new(box!.Value.Left - line / 2, box.Value.Top - line / 2, box.Value.Right + line / 2, box.Value.Bottom + line / 2);
                var (filled, covers) = stroke ? ("a line", true) : Filled(deck, owner, slide, element);
                items.Add(new(element, name, said ?? "", holds, said is not null && held.Length > 0, picture, text, box, filled, covers, shared, unseen, flaws));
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

    // What a thing is filled with (null for nothing), and whether one cannot see through it: more than half, and of a gradient at any of its colours.
    private static (string? Fill, bool Covers) Filled(Deck deck, OpenXmlPart owner, SlidePart slide, OpenXmlCompositeElement element)
    {
        static bool Opaque(OpenXmlElement fill) => fill.Descendants<A.GradientStop>().ToList() is { Count: > 0 } stops ? !stops.All(Clear) : !Clear(fill);
        (string?, bool) Of(OpenXmlElement? fill) => fill is null or { LocalName: "noFill" } ? (null, false) : (string.Concat(fill.Descendants<A.Blip>().Select(b => deck.Picture(owner, b))) + Look(fill), Opaque(fill));
        switch (element)
        {
            case P.Picture picture: return picture.BlipFill is { } blip ? Of(blip) : ("a picture", true);
            case P.ConnectionShape: return (null, false); // (nothing but its line)
            case P.Shape { UseBackgroundFill.Value: true }: return ("the slide's background", true);
            case P.Shape shape:
                var fill = shape.ShapeProperties?.ChildElements.FirstOrDefault(IsFill);
                if (fill?.LocalName == "grpFill") fill = shape.Ancestors<P.GroupShape>().Select(g => g.GroupShapeProperties?.ChildElements.FirstOrDefault(IsFill)).FirstOrDefault(f => f is not null && f.LocalName != "grpFill");
                if (fill is null && shape.NonVisualShapeProperties?.ApplicationNonVisualDrawingProperties?.GetFirstChild<P.PlaceholderShape>() is { } placeholder)
                    fill = new[] { PptxReader.FindPlaceholder(slide.SlideLayoutPart?.SlideLayout?.CommonSlideData, placeholder, matchIndex: true), PptxReader.FindPlaceholder(slide.SlideLayoutPart?.SlideMasterPart?.SlideMaster?.CommonSlideData, placeholder, matchIndex: false) }
                        .Select(p => p?.ShapeProperties?.ChildElements.FirstOrDefault(IsFill)).FirstOrDefault(f => f is not null);
                return fill is null && shape.ShapeStyle?.FillReference is { Index.Value: > 0 } style ? (Look(style), true) : Of(fill);
            case P.GraphicFrame frame when Kind(frame) == "table":
                var cells = frame.Descendants<A.TableCellProperties>().Select(c => c.ChildElements.FirstOrDefault(IsFill)).Select(Of).Where(c => c.Item1 is not null).ToList();
                // (the two table styles without a fill, by the ids PowerPoint gives them)
                if (frame.Descendants<A.TableStyleId>().FirstOrDefault()?.InnerText is { Length: > 0 } id && id is not ("{2D5ABB26-0587-4C30-8999-92F81FD0307C}" or "{5940675A-B579-460E-94D1-54222C63F5DA}")) cells.Add((id, true));
                return cells.Count == 0 ? (null, false) : (string.Concat(cells.Select(c => c.Item1)), cells.Any(c => c.Item2));
            case P.GraphicFrame frame when Kind(frame) == "chart":
                var back = Frame(deck, owner, frame.Descendants().FirstOrDefault(e => e.LocalName == "chart") ?? frame).OfType<ChartPart>().FirstOrDefault()?.ChartSpace?.ChildElements.FirstOrDefault(e => e.LocalName == "spPr")?.ChildElements.FirstOrDefault(IsFill);
                return back is null ? ("a chart", true) : Of(back);
            default: return (Kind((P.GraphicFrame)element), true);
        }
    }

    // An element's look as one text, without the numbers of its relationships.
    private static string Look(OpenXmlElement element) => string.Join('\u0001', Canonical(element).Split('\u0001').Where(p => !p.StartsWith($" {{{Relationships}}}", StringComparison.Ordinal)));

    // Pictures, and frames without words, of which at least half lies under the things in front of them, all of them together.
    private static List<(string, string)> Covered(List<Item> items) => [.. items.Where((item, i) => item is { Said.Length: > 0, Words: false, Box: { Empty: false } box }
        && Together([.. items.Skip(i + 1).Where(front => front is { Covers: true, Box: not null }).Select(front => front.Box!.Value.Cut(box)).Where(a => !a.Empty)]) >= box.Width * box.Height / 2)
        .Select(i => (i.Holds, $"{i.Said}: may be covered by something in front of it"))];

    // For each thing with words, what lies in front of it, touches its box and is filled in any way, when the deck does not have the two so: nothing here says that the
    // words are covered, and nothing is left out because it looks too thin to.
    private static IEnumerable<string> WordsCovered(List<Item> old, List<Item> now)
    {
        var known = Pairs(old).GroupBy(p => p.Key).ToDictionary(g => g.Key, g => g.Count());
        foreach (var fronts in Pairs(now).Where(p => known.GetValueOrDefault(p.Key) is var n && (known[p.Key] = n - 1) < 0).GroupBy(p => p.Item, p => p.Front, ReferenceEqualityComparer.Instance))
        {
            var names = fronts.Select(f => $"'{f.Name}'").Distinct().ToList();
            yield return $"{((Item)fronts.Key!).Said}: may be covered by {string.Join(", ", names.Take(3))}{(names.Count > 3 ? $" and {names.Count - 3} more" : "")}, in front of it";
        }

        static IEnumerable<((string, Area?, string, Area?) Key, Item Item, Item Front)> Pairs(List<Item> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                stop.ThrowIfCancellationRequested();
                if (!items[i].Words) continue;
                for (int j = i + 1; j < items.Count; j++)
                    if (items[j].Fill is { } fill && (items[i].Box is not { } a || items[j].Box is not { } b || a.Touches(b))) yield return ((items[i].Holds, items[i].Box, fill, items[j].Box), items[i], items[j]);
            }
        }
    }

    private static double Together(List<Area> areas)
    {
        var edges = areas.SelectMany(a => new[] { a.Left, a.Right }).Distinct().Order().ToList();
        double sum = 0;
        foreach (var (left, right) in edges.Zip(edges.Skip(1)))
        {
            stop.ThrowIfCancellationRequested();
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
