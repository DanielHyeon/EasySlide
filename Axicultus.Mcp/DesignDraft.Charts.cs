using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>A chart's part and a SmartArt's order of points (a122, third review). Of a chart everything but its look has to stay: what it shows of its
/// words and numbers is set in many places (labels, axes, number formats, ranges), so what may change is listed, not what may not.</summary>
public static partial class DesignDraft
{
    private const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart", UniqueId = "{C3380CC4-5D6E-409C-BE32-E72D297353CC}";

    private static readonly HashSet<string> TextLook = ["bodyPr", "lstStyle", "pPr", "rPr", "defRPr", "endParaRPr"];

    // The look of a chart: how its shapes are filled and drawn, the format of its letters (never the letters), the number of its style.
    private static bool IsLook(XElement e) => e.Name.NamespaceName is ChartNamespace or NewerChart ? e.Name.LocalName is "spPr" or "style" || e.Name.LocalName == "txPr" && !e.Descendants().Any(IsLetters)
        : e.Name.NamespaceName == Drawing && TextLook.Contains(e.Name.LocalName);

    private static bool IsLetters(XElement e) => e.Name.NamespaceName == Drawing && e.Name.LocalName is "t" or "r" or "fld" or "br";

    // The id PowerPoint gives a series, a point and a label when it saves a chart another program made (measured): in that very form and place, a number and nothing else.
    private static bool IsUniqueId(XElement e) => e.Name == XName.Get("ext", ChartNamespace) && (string?)e.Attribute("uri") == UniqueId && Plain(e).Count() == 1
        && e.Parent?.Name == XName.Get("extLst", ChartNamespace) && e.Parent.Parent?.Name is { NamespaceName: ChartNamespace, LocalName: "ser" or "dPt" or "dLbl" }
        && e.Nodes().ToList() is [XElement id] && id.Name == XName.Get("uniqueId", "http://schemas.microsoft.com/office/drawing/2014/chart") && !id.Nodes().Any()
        && Plain(id).ToList() is [{ Name: { LocalName: "val", NamespaceName: "" } } value] && Guid.TryParseExact(value.Value, "B", out _);

    private static IEnumerable<XAttribute> Plain(XElement e) => e.Attributes().Where(a => !a.IsNamespaceDeclaration);

    /// <summary>A chart's part as one text that is the same when only its look differs.</summary>
    internal static string ChartContent(OpenXmlPart part)
    {
        XDocument chart;
        using (var stream = part.GetStream(FileMode.Open, FileAccess.Read))
        using (var reader = XmlReader.Create(stream, Safe)) chart = XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        var root = chart.Root!;
        root.DescendantNodes().Where(n => n is XComment or XProcessingInstruction || n is XText text && string.IsNullOrWhiteSpace(text.Value) && text.Parent!.Name.LocalName is not ("t" or "v" or "pt" or "f" or "formatCode")).ToList().ForEach(n => n.Remove());
        stop.ThrowIfCancellationRequested();
        root.Descendants().Where(IsUniqueId).ToList().ForEach(e => { var list = e.Parent!; e.Remove(); if (!list.HasElements) list.Remove(); });
        root.Descendants().Where(IsLook).ToList().ForEach(e => { if (e.Parent is not null) e.Remove(); });
        // Runs may be split otherwise, as everywhere.
        foreach (var run in root.Descendants(XName.Get("r", Drawing)).Where(IsPlainRun).ToList())
            if (run.PreviousNode is XElement before && before.Name == run.Name && IsPlainRun(before))
            {
                ((XElement)run.FirstNode!).Value = ((XElement)before.FirstNode!).Value + ((XElement)run.FirstNode!).Value;
                before.Remove();
            }
        var kinds = part.Parts.ToDictionary(p => p.RelationshipId, p => p.OpenXmlPart.RelationshipType);
        foreach (var id in root.DescendantsAndSelf().Attributes().Where(a => a.Name.NamespaceName == Relationships)) id.Value = kinds.GetValueOrDefault(id.Value, id.Value);
        stop.ThrowIfCancellationRequested();
        using var written = root.CreateReader();
        return Canonical(written);

        static bool IsPlainRun(XElement run) => run.Nodes().ToList() is [XElement { Name.LocalName: "t" }];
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
        throw new McpException($"{where}: the content of a chart changed{at}; only its look may change: colours, fills, lines and the format of its letters. Labels, axes, titles, number formats and data stay as the deck has them. " +
                               "PowerPoint writes the chart of another program anew when it saves it for the first time: then let the operator open and save the deck itself in PowerPoint first, and make the draft from that. " + Rule);

        // The element where the two texts part.
        static string Place(string a, string b)
        {
            int n = a.AsSpan().CommonPrefixLength(b), from = a.LastIndexOf("\u0001<{", Math.Min(n, a.Length - 1), StringComparison.Ordinal);
            string name = from < 0 ? "" : a[(from + 3)..].Split('\u0001', 2)[0];
            return name[(name.IndexOf('}') + 1)..];
        }
    }

    // --- SmartArt ---

    /// <summary>The words of each SmartArt in the order its connections give its points, with their level. PowerPoint draws the words where they were when
    /// only this changes (measured), so it is told, not refused.</summary>
    private static List<string> Orders(Deck deck, SlidePart slide) => [.. Frames(deck, slide).OfType<DiagramDataPart>().Select(data =>
    {
        var root = data.RootElement!;
        static string Id(OpenXmlElement e, string name) => Attribute(e, name) ?? "";
        var points = root.Descendants().Where(e => e.LocalName == "pt" && Attribute(e, "modelId") is not null).ToList();
        var below = root.Descendants().Where(e => e.LocalName == "cxn" && Attribute(e, "type") is null or "parOf")
            .ToLookup(e => Id(e, "srcId"), e => (To: Id(e, "destId"), Order: long.TryParse(Id(e, "srcOrd"), out long n) ? n : 0));
        var texts = points.DistinctBy(p => Id(p, "modelId")).ToDictionary(p => Id(p, "modelId"), p => string.Concat(p.ChildElements.Where(c => c.LocalName == "t").SelectMany(t => Letters(t, everyForm: true)).Select(l => l.Text)));
        var (order, visited) = (new StringBuilder(), new HashSet<string>());
        var next = new Stack<(string Id, int Level)>(points.Where(p => Attribute(p, "type") == "doc").Select(p => (Id(p, "modelId"), 0)));
        while (next.TryPop(out var point))
        {
            if (!visited.Add(point.Id)) continue;
            if (texts.GetValueOrDefault(point.Id) is { Length: > 0 } text) order.Append(CultureInfo.InvariantCulture, $"\u0001{point.Level} {text}");
            foreach (var (to, _) in below[point.Id].OrderByDescending(b => b.Order)) next.Push((to, point.Level + 1));
        }
        return order.ToString();
    })];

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
