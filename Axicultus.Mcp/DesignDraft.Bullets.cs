using System.Globalization;
using System.Text;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp;

/// <summary>Bullets and numbers (a122, fifth review). What PowerPoint draws before a paragraph is shown like a word, so it is decided here the way PowerPoint was
/// measured to decide it, or the draft is refused: every paragraph counts, also an empty one, and every style a bullet may come from is read or may not change.</summary>
public static partial class DesignDraft
{
    // Measured in PowerPoint (a122): in these fonts a bullet is drawn as a sign whatever character it is, by the name of the font alone (not its charset, panose or pitchFamily). Of
    // each the characters that are drawn as a digit or letter, plain or in a circle or other frame; seen on sheets of all from 0x20 to 0xFF, where U+F020 to U+F0FF and the
    // characters of Windows-1252 give the same pictures.
    private static readonly Dictionary<string, HashSet<int>> Letterlike = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Wingdings"] = [0x5C, 0x6A, 0x6B, .. Enumerable.Range(0x80, 0x16)],                    // om, and-signs; 0 to 10 in a white and in a black circle
        ["Wingdings 2"] = [.. Enumerable.Range(0x59, 4), .. Enumerable.Range(0x69, 0x16), 0x84], // and-signs; 0 to 10 in circles; a struck C
        ["Wingdings 3"] = [],
        ["Webdings"] = [0x3E, 0x69, 0xA6, 0xE8],                                                 // AA, i in a circle, 1 on a calendar, P in a circle
        // In Symbol the letters are Greek and the digits digits: there the pure signs are listed (* + -, the card suits and arrows, dots, a diamond) and the rest is read.
        ["Symbol"] = [.. Enumerable.Range(0x20, 0xE0).Except([0x2A, 0x2B, 0x2D, .. Enumerable.Range(0xA7, 9), 0xB7, 0xD7, .. Enumerable.Range(0xDB, 5), 0xE0])]
    };

    private const string Latin = "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F\u0090‘’“”•–—˜™š›œ\u009DžŸ"; // Windows-1252, 0x80 to 0x9F

    // The place in a symbol font of a character; null for one outside the sheets, of which nobody here knows what is drawn.
    private static int? Place(Rune rune) => rune.Value is >= 0x20 and <= 0xFF ? rune.Value : rune.Value is >= 0xF020 and <= 0xF0FF ? rune.Value - 0xF000
        : rune.IsBmp && Latin.IndexOf((char)rune.Value) is >= 0 and var at ? 0x80 + at : null;

    // Letters and digits, also in a circle, a bracket or a square, and what a font of its own may draw as anything.
    private static bool IsRead(Rune rune) => Rune.IsLetter(rune) || Rune.IsNumber(rune) || Rune.GetUnicodeCategory(rune) == UnicodeCategory.PrivateUse
        || rune.Value is >= 0x2100 and <= 0x214F or >= 0x2460 and <= 0x24FF or >= 0x3200 and <= 0x33FF or >= 0x1F100 and <= 0x1F2FF or >= 0x1F51F and <= 0x1F524;

    /// <summary>A paragraph's bullet or number. Said: as the operator reads it. Tag: the same for two that PowerPoint draws alike. Read: the audience reads it like a word. Symbol: of a symbol font.</summary>
    private sealed record Mark(string Said, string Tag, bool Number = false, bool Read = false, bool Symbol = false);

    private static Mark? MarkOf(Deck deck, OpenXmlElement paragraph, List<OpenXmlElement?> styles)
    {
        OpenXmlElement? Of(params string[] names) => Levels(paragraph, styles).Select(l => l.ChildElements.FirstOrDefault(e => names.Contains(e.LocalName))).FirstOrDefault(e => e is not null);
        var bullet = Of("buNone", "buChar", "buAutoNum", "buBlip");
        switch (bullet?.LocalName)
        {
            case "buAutoNum":
                string number = $"{(int.TryParse(Attribute(bullet, "startAt"), out int start) ? start : 1)}. ({Attribute(bullet, "type")})";
                return new(number, number, Number: true);
            case "buBlip":
                string which = (bullet.Ancestors().LastOrDefault() as OpenXmlPartRootElement)?.OpenXmlPart is { } owner && deck.Picture(owner, bullet.GetFirstChild<A.Blip>()) is { } sha ? $"a picture ({sha[..8]})" : "a picture";
                return new(which, which);
            case "buChar":
                string sign = Attribute(bullet, "char") ?? "", codes = string.Join(' ', sign.EnumerateRunes().Select(r => $"U+{r.Value:X4}"));
                if (Of("buFont", "buFontTx") is not { LocalName: "buFont" } font || !Letterlike.TryGetValue(Attribute(font, "typeface") ?? "", out var letters))
                    return new($"{sign} ({codes})", $"\"{sign}\" ({codes})", Read: sign.EnumerateRunes().Any(IsRead));
                string name = Letterlike.Keys.First(k => k.Equals(Attribute(font, "typeface"), StringComparison.OrdinalIgnoreCase));
                var places = sign.EnumerateRunes().Select(r => (Rune: r, Place: Place(r))).ToList();
                return new($"{sign} ({codes}, {name})", $"{string.Join(' ', places.Select(p => $"U+{(p.Place is { } at ? 0xF000 + at : p.Rune.Value):X4}"))} of {name}",
                    Read: places.Any(p => p.Place is not { } at || letters.Contains(at)), Symbol: true);
            default:
                return null;
        }
    }

    private static int Level(OpenXmlElement paragraph) => paragraph.ChildElements.FirstOrDefault(e => e.LocalName == "pPr") is { } own && int.TryParse(Attribute(own, "lvl"), out int level) ? level : 0;

    // What says how a paragraph looks, the nearest first: its own, and its level in each style.
    private static IEnumerable<OpenXmlElement> Levels(OpenXmlElement paragraph, List<OpenXmlElement?> styles)
    {
        string level = $"lvl{Level(paragraph) + 1}pPr";
        return styles.Select(s => s?.ChildElements.FirstOrDefault(e => e.LocalName == level)).Prepend(paragraph.ChildElements.FirstOrDefault(e => e.LocalName == "pPr")).OfType<OpenXmlElement>();
    }

    private static OpenXmlElement? ListStyle(OpenXmlElement? text) => text?.ChildElements.FirstOrDefault(e => e.LocalName == "lstStyle");

    // The styles PowerPoint was measured to take a bullet, a number and a bullet's font from, each source alone at a level of its own (a122, fifth review):
    //   text of a table cell                 its own list style, the master's otherStyle
    //   text box, shape, shape in a group    its own, the presentation's default text style
    //   placeholder with one of its number   its own, the layout's, the master's, and by the LAYOUT's type titleStyle, bodyStyle or (date, footer, slide number) the default
    //   placeholder with none                its own, and by its own type the same style; not the master's placeholder
    //   chart, SmartArt                      its own
    // Never the theme's object defaults. The notes cannot be drawn here: their sources are guessed, and may not change (Unread).
    private static List<OpenXmlElement?> BulletStyles(Deck deck, OpenXmlElement text)
    {
        var root = text.Ancestors().LastOrDefault() ?? text;
        var (own, usual) = (ListStyle(text), deck.Part.Presentation!.DefaultTextStyle);
        var holder = (text.Parent as P.Shape) is { } shape ? PlaceholderOf(shape) : null;
        if (root is P.NotesSlide notes)
        {
            var above = notes.NotesSlidePart?.NotesMasterPart?.NotesMaster;
            return [own, holder is null ? null : PptxReader.FindPlaceholder(above?.CommonSlideData, holder, matchIndex: false)?.TextBody?.ListStyle, above?.NotesStyle, usual];
        }
        if (root is not (P.Slide or P.SlideLayout or P.SlideMaster)) return [own];
        var layout = (root as P.Slide)?.SlidePart?.SlideLayoutPart ?? (root as P.SlideLayout)?.SlideLayoutPart;
        var master = layout?.SlideMasterPart?.SlideMaster ?? root as P.SlideMaster;
        if (text.Parent?.LocalName == "tc") return [own, master?.TextStyles?.OtherStyle];
        if (holder is null) return [own, usual];
        var its = root is P.Slide ? layout?.SlideLayout?.CommonSlideData?.ShapeTree?.Descendants<P.Shape>().FirstOrDefault(s => PlaceholderOf(s) is { } p && (p.Index?.Value ?? 0) == (holder.Index?.Value ?? 0)) : null;
        if (its is not null) holder = PlaceholderOf(its)!;
        static string Kind(P.PlaceholderShape holder) => holder.Type?.InnerText switch { "title" or "ctrTitle" => "title", "dt" or "ftr" or "sldNum" => holder.Type.InnerText, _ => "body" };
        string kind = Kind(holder);
        OpenXmlElement? style = kind switch { "title" => master?.TextStyles?.TitleStyle, "body" => master?.TextStyles?.BodyStyle, _ => usual };
        return its is null ? [own, style] : [own, ListStyle(its.TextBody), ListStyle(master?.CommonSlideData?.ShapeTree?.Descendants<P.Shape>().FirstOrDefault(s => PlaceholderOf(s) is { } p && Kind(p) == kind)?.TextBody), style];
    }

    // PowerPoint draws the bullet of a paragraph that holds a letter, a blank, a line break or a field (also an empty one), and of no other; but it counts them all.
    private static bool Draws(OpenXmlElement paragraph) => paragraph.Descendants().Any(e => e.LocalName is "br" or "fld" || e.LocalName == "t" && e.InnerText.Length > 0);

    /// <summary>Every paragraph of the text bodies in <paramref name="body"/>, body by body: its line, what stands before it, and whether PowerPoint draws that.</summary>
    private static IEnumerable<List<(OpenXmlElement Paragraph, int Line, Mark? Mark, bool Drawn)>> Bulleted(Deck deck, OpenXmlElement body)
    {
        foreach (var text in Paragraphs(body, everyForm: true).Select((p, i) => (Paragraph: p, Line: i + 1)).Where(p => p.Paragraph.LocalName == "p").GroupBy(p => p.Paragraph.Parent!, ReferenceEqualityComparer.Instance))
        {
            var styles = BulletStyles(deck, (OpenXmlElement)text.Key!);
            var all = new List<(OpenXmlElement, int, Mark?, bool)>();
            foreach (var (paragraph, line) in text)
            {
                stop.ThrowIfCancellationRequested();
                all.Add((paragraph, line, MarkOf(deck, paragraph, styles), Draws(paragraph)));
            }
            yield return all;
        }
    }

    private const string Numbered = "[line ", Lettered = "[bullet ";

    // The bullets that count as words. In a text with a number anywhere every paragraph's bullet and level: each of them can start the numbers anew or let them go on.
    private static string BulletWords(Deck deck, OpenXmlElement body)
    {
        var words = new StringBuilder();
        bool chart = (body.Ancestors().LastOrDefault() ?? body).NamespaceUri != Presentation; // (or SmartArt: there a sign stays too)
        foreach (var text in Bulleted(deck, body))
        {
            if (!text.Any(p => p.Drawn)) continue;
            bool numbered = text.Any(p => p.Mark?.Number == true);
            foreach (var (paragraph, line, mark, drawn) in text)
                if (numbered) words.Append(CultureInfo.InvariantCulture, $"{Numbered}{line}: {mark?.Tag ?? "no bullet"}, level {Level(paragraph) + 1}]");
                else if (drawn && mark is not null && (mark.Read || chart && mark.Symbol)) words.Append(CultureInfo.InvariantCulture, $"{Lettered}{mark.Tag} in line {line}]");
        }
        return words.ToString();
    }

    // --- the styles this server does not read, or reads without knowing ---

    private static bool IsBulletStyle(OpenXmlElement e) => e.LocalName is "buNone" or "buChar" or "buAutoNum" or "buBlip" or "buFont" or "buFontTx";

    // All that says something of bullets in these styles, each with its place, and what of it cannot be read plainly.
    private static string Unread(Deck deck, OpenXmlPart? part, IEnumerable<OpenXmlElement?> styles, bool strangeOnly = false)
    {
        var said = new StringBuilder();
        foreach (var e in styles.OfType<OpenXmlElement>().SelectMany(s => s.Descendants()).Where(e => e is OpenXmlUnknownElement || e.LocalName == "AlternateContent" || !strangeOnly && IsBulletStyle(e)))
        {
            stop.ThrowIfCancellationRequested();
            foreach (var above in e.Ancestors()) said.Append(above.LocalName).Append(above is P.Shape shape && PlaceholderOf(shape) is { } holder ? Canonical(holder) : "").Append('/');
            said.Append(Canonical(e));
        }
        if (part is null) return said.ToString();
        var markup = deck.Markup(part);
        return said.AppendJoin(' ', markup.Blocks.Where(b => b.Contains($"{{{Drawing}}}bu", StringComparison.Ordinal))).AppendJoin(' ', markup.Skips.Where(s => s.Namespace is Drawing or Presentation).Select(s => s.Mark).Order(StringComparer.Ordinal)).ToString();
    }

    private static void CheckUnread(string where, string was, string now)
    {
        if (was != now) throw new McpException($"{where} say something else about bullets and numbers, and this server cannot tell what PowerPoint shows then. Leave the bullets there exactly as the deck has them; set a bullet in the paragraph, the shape's list style, the layout or the master. {Rule}");
    }

    private static void CheckDefaultStyle(Deck before, Deck after)
    {
        static string Of(Deck deck) => Unread(deck, deck.Part, [deck.Part.Presentation!.DefaultTextStyle], strangeOnly: true);
        CheckUnread("Blocks or unknown elements in the presentation's default text style", Of(before), Of(after));
    }

    private static void CheckUnreadStyles(string where, string what, Deck before, OpenXmlPart? first, Deck after, OpenXmlPart? second)
    {
        if (what == "master") CheckUnread($"The object defaults of the theme (of {where})", Defaults(before, first), Defaults(after, second));
        if (what == "notes") CheckUnread($"The styles of the notes master or the default text style, which {where} may take its bullets from,", Notes(before, first), Notes(after, second));

        static string Defaults(Deck deck, OpenXmlPart? master) => (master as SlideMasterPart)?.ThemePart is { } theme ? Unread(deck, theme, [theme.Theme?.ObjectDefaults]) : "";
        static string Notes(Deck deck, OpenXmlPart? part)
        {
            if (part is not NotesSlidePart notes || Words(deck, notes, notes.NotesSlide) is not { Count: > 0 } words) return "";
            var master = notes.NotesMasterPart?.NotesMaster;
            string said = Unread(deck, notes.NotesMasterPart, [.. master?.Descendants().Where(e => e.LocalName == "lstStyle") ?? [], master?.NotesStyle, deck.Part.Presentation!.DefaultTextStyle]);
            return said.Length == 0 ? "" : said + string.Concat(words.Select(w => w.Body?.Parent is P.Shape shape && PlaceholderOf(shape) is { } holder ? Canonical(holder) : "-"));
        }
    }
}
