using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>A chart's part (a122, third and fourth review). Of a chart everything but its look has to stay: what it shows of its
/// words and numbers is set in many places (labels, axes, number formats, ranges), so what may change is listed, not what may not.</summary>
public static partial class DesignDraft
{
    private const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart", UniqueId = "{C3380CC4-5D6E-409C-BE32-E72D297353CC}";

    private static readonly HashSet<string> TextLook = ["bodyPr", "lstStyle", "pPr", "rPr", "defRPr", "endParaRPr"];

    private static bool IsTextLook(XElement e) => e.Name.NamespaceName == Drawing && TextLook.Contains(e.Name.LocalName) && !HoldsLetters(e);

    // The look of a chart: how its shapes are filled and drawn, the format of its letters (never the letters), the number of its style.
    private static bool IsChartLook(XElement e) => e.Name.NamespaceName is ChartNamespace or NewerChart ? e.Name.LocalName is "spPr" or "style" or "txPr" && !HoldsLetters(e) : IsTextLook(e);

    private static bool HoldsLetters(XElement e) => e.Descendants().Any(d => d.Name.NamespaceName == Drawing && d.Name.LocalName is "t" or "r" or "fld" or "br");

    // The id PowerPoint gives a series, a point and a label when it saves a chart another program made (measured): in that very form and place, a number and nothing else.
    private static bool IsUniqueId(XElement e) => e.Name == XName.Get("ext", ChartNamespace) && (string?)e.Attribute("uri") == UniqueId && Plain(e).Count() == 1
        && e.Parent?.Name == XName.Get("extLst", ChartNamespace) && e.Parent.Parent?.Name is { NamespaceName: ChartNamespace, LocalName: "ser" or "dPt" or "dLbl" }
        && e.Nodes().ToList() is [XElement id] && id.Name == XName.Get("uniqueId", "http://schemas.microsoft.com/office/drawing/2014/chart") && !id.Nodes().Any()
        && Plain(id).ToList() is [{ Name: { LocalName: "val", NamespaceName: "" } } value] && Guid.TryParseExact(value.Value, "B", out _);

    private static IEnumerable<XAttribute> Plain(XElement e) => e.Attributes().Where(a => !a.IsNamespaceDeclaration);

    /// <summary>A chart's part as one text that is the same when only its look differs, and with it everything its own drawing names.</summary>
    internal static string ChartContent(OpenXmlPart part) =>
        Written(part, Kept(Read(part), e => IsChartLook(e) || IsUniqueId(e) || e.Name == XName.Get("extLst", ChartNamespace) && e.HasElements && e.Elements().All(IsUniqueId)))
        + string.Concat(part.Parts.Select(p => p.OpenXmlPart).OfType<ChartDrawingPart>().Select(Whole));

    // --- a part as one text ---

    private static XElement Read(OpenXmlPart part)
    {
        using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
        using var reader = XmlReader.Create(stream, Safe);
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace).Root!;
    }

    private static readonly HashSet<string> Bullets = ["buChar", "buAutoNum", "buBlip"];
    private static bool IsBullet(XElement e) => e.Name.NamespaceName == Drawing && Bullets.Contains(e.Name.LocalName);

    // A copy without comments, blanks between elements and what counts as look; runs that are split otherwise are one, as everywhere. Of a text body that has a bullet
    // or a number its bullets, their fonts, numbers and levels stay. (Made anew and in one go: taking a node out of an XElement goes through all before it.)
    private static XElement Kept(XElement from, Func<XElement, bool> look, bool bullets = false)
    {
        stop.ThrowIfCancellationRequested();
        var kept = new XElement(from.Name, from.Attributes());
        bool words = !from.HasElements && from.Name.LocalName is "t" or "v" or "pt" or "f" or "formatCode";
        if (from.Element(XName.Get("p", Drawing)) is not null) bullets = from.Descendants().Any(IsBullet);
        StringBuilder? letters = null; // of the plain runs since the last other element
        void End()
        {
            if (letters is not null) kept.Add(new XElement(XName.Get("r", Drawing), new XElement(XName.Get("t", Drawing), letters.ToString())));
            letters = null;
        }
        foreach (var node in from.Nodes())
        {
            if (node is XText text && (words || !string.IsNullOrWhiteSpace(text.Value))) kept.Add(new XText(text.Value));
            if (node is not XElement child) continue;
            var one = !look(child) ? Kept(child, look, bullets) : bullets ? OnlyBullets(child) : null;
            if (one is null) continue;
            if (one.Name == XName.Get("r", Drawing) && !Plain(one).Any() && one.Nodes().Take(2).ToList() is [XElement { HasElements: false } t] && t.Name == XName.Get("t", Drawing) && !Plain(t).Any())
            {
                (letters ??= new()).Append(t.Value);
                continue;
            }
            End();
            kept.Add(one);
        }
        End();
        return kept;
    }

    private static XElement? OnlyBullets(XElement look)
    {
        var inside = look.Elements().Select(e => IsBullet(e) || e.Name.NamespaceName == Drawing && e.Name.LocalName is "buNone" or "buFont" or "buFontTx" ? new XElement(e) : OnlyBullets(e)).OfType<XElement>().ToList();
        var level = look.Attribute("lvl") is { Value: not "0" } lvl ? new XAttribute(lvl) : null;
        return inside.Count == 0 && level is null ? null : new XElement(look.Name, level, inside);
    }

    // The numbers of relationships are only names: each stands as its kind, or as <paramref name="names"/> says.
    private static string Written(OpenXmlPart part, XElement root, Func<string, string?>? names = null)
    {
        var kinds = part.Parts.ToDictionary(p => p.RelationshipId, p => p.OpenXmlPart.RelationshipType);
        foreach (var id in root.DescendantsAndSelf().Attributes().Where(a => a.Name.NamespaceName == Relationships)) id.Value = names?.Invoke(id.Value) ?? kinds.GetValueOrDefault(id.Value, id.Value);
        foreach (var id in root.Descendants().Where(e => e.Name.LocalName == "dataModelExt").Attributes("relId")) id.Value = "";
        using var reader = root.CreateReader();
        return Canonical(reader);
    }

    // A part and every part it leads to, each once, as one text: nothing in them may differ but the way it is written.
    private static string Whole(OpenXmlPart first)
    {
        var (text, numbers, next) = (new StringBuilder(), new Dictionary<Uri, int> { [first.Uri] = 0 }, new Queue<OpenXmlPart>([first]));
        while (next.TryDequeue(out var part))
        {
            stop.ThrowIfCancellationRequested();
            var parts = part.Parts.ToDictionary(p => p.RelationshipId, p => p.OpenXmlPart);
            var links = part.ExternalRelationships.Cast<ReferenceRelationship>().Concat(part.HyperlinkRelationships).ToDictionary(r => r.Id, r => r.Uri.OriginalString);
            string Number(OpenXmlPart to)
            {
                if (numbers.TryAdd(to.Uri, numbers.Count)) next.Enqueue(to);
                return $"{to.RelationshipType} {numbers[to.Uri]}";
            }
            text.Append("\u0001|");
            if (part.ContentType.EndsWith("xml", StringComparison.OrdinalIgnoreCase)) text.Append(Written(part, Kept(Read(part), _ => false), id => parts.TryGetValue(id, out var to) ? Number(to) : links.GetValueOrDefault(id)));
            else text.Append(Hash(part));
            foreach (var other in parts.Values.Where(p => !numbers.ContainsKey(p.Uri)).Select(p => (Part: p, Hash: Hash(p))).OrderBy(p => p.Part.RelationshipType, StringComparer.Ordinal).ThenBy(p => p.Hash, StringComparer.Ordinal).ToList()) text.Append(Number(other.Part));
        }
        return text.ToString();
    }

    private static string Hash(OpenXmlPart part)
    {
        using var stream = part.GetStream(FileMode.Open, FileAccess.Read);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    // Every chart of a part: whether it is hidden or stands in something, and what it holds.
    private static List<(string Key, string Content)> Charts(Deck deck, OpenXmlPart? owner) =>
        [.. (owner?.RootElement?.Descendants().Where(e => e.LocalName == "chart") ?? []).Select(frame => (deck.Of(frame), Part: Frame(deck, owner!, frame).FirstOrDefault())).Where(c => c.Part is not null)
            .Select(c => ($"{c.Item1.Hidden} {c.Item1.Around}", deck.Content(c.Part!)))];

    private static void CheckCharts(string where, Deck before, OpenXmlPart? old, Deck after, OpenXmlPart? now)
    {
        var (gone, added) = Unmatched(Charts(before, old), Charts(after, now));
        if (gone.Count == 0 && added.Count == 0) return;
        string at = gone.Count == 1 && added.Count == 1 && gone[0].Key == added[0].Key ? $" (first at {Place(gone[0].Content, added[0].Content)})" : "";
        throw new McpException($"{where}: the content of a chart changed{at}; only its look may change: colours, fills, lines and the format of its letters. Labels, axes, titles, number formats, bullets, the shapes drawn in it and data stay as the deck has them. " +
                               $"(One bar in its own colour and another marker count as content.) {InPowerPoint}" +
                               "PowerPoint writes the chart of another program anew when it saves it for the first time: then let the operator open and save the deck itself in PowerPoint first, and make the draft from that. " + Rule);

        // The element where the two texts part.
        static string Place(string a, string b)
        {
            int n = a.AsSpan().CommonPrefixLength(b), from = a.LastIndexOf("\u0001<{", Math.Min(n, a.Length - 1), StringComparison.Ordinal);
            string name = from < 0 ? "" : a[(from + 3)..].Split('\u0001', 2)[0];
            return name[(name.IndexOf('}') + 1)..];
        }
    }

    // What the first list has more of than the second, and the second more than the first; each as often as it is so.
    private static (List<T> Gone, List<T> Added) Unmatched<T>(IEnumerable<T> was, IEnumerable<T> now) where T : notnull
    {
        var left = new Dictionary<T, int>();
        var first = was.ToList();
        foreach (var one in first) left[one] = left.GetValueOrDefault(one) + 1;
        var added = new List<T>();
        foreach (var one in now)
            if (left.GetValueOrDefault(one) > 0) left[one]--; else added.Add(one);
        var gone = new List<T>();
        foreach (var one in Enumerable.Reverse(first))
            if (left[one] > 0) { left[one]--; gone.Add(one); }
        gone.Reverse();
        return (gone, added);
    }
}
