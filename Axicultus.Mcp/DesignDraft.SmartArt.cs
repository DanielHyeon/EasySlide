using System.Xml.Linq;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>A SmartArt (a122, fourth review). Which words it draws is decided by its layout and by its points, so both stay as the deck has them and what
/// counts as look is listed, as for a chart. Its colours and style may change; its stored drawing is compared as every other part that holds words.</summary>
public static partial class DesignDraft
{
    private const string Diagram = "http://schemas.openxmlformats.org/drawingml/2006/diagram";

    // The look of a SmartArt's data: how a point's shape and the ground are filled and drawn, the format of the letters (never the letters).
    private static bool IsSmartArtLook(XElement e) => e.Name.NamespaceName == Diagram ? e.Name.LocalName is "spPr" or "bg" or "whole" or "style" && !HoldsLetters(e) : IsTextLook(e);

    // And of a point: the names of its style and colours, and that its letters have a size of their own. (Not its places and scales: they can take its shape away.)
    private static readonly HashSet<string> PointLook = ["qsTypeId", "qsCatId", "csTypeId", "csCatId", "custT"];

    /// <summary>Order: which point follows which, which is told only. First: both parts without what PowerPoint adds when it saves a SmartArt of another program for the
    /// first time; Fresh: nothing of that is there yet.</summary>
    private sealed record SmartArt(string Content, string Order, string First, bool Fresh);

    private static SmartArt ReadSmartArt(OpenXmlPart data, OpenXmlPart? layout)
    {
        static XName Name(string name) => XName.Get(name, Diagram);
        var root = Kept(Read(data), IsSmartArtLook);
        root.Descendants(Name("prSet")).Attributes().Where(a => PointLook.Contains(a.Name.LocalName)).Remove();
        var connections = root.Descendants(Name("cxn")).ToList();
        var below = connections.Where(c => (string?)c.Attribute("type") is null or "parOf").ToList();
        string order = string.Join('|', below.OrderBy(c => (string?)c.Attribute("srcId"), StringComparer.Ordinal).ThenBy(c => long.TryParse((string?)c.Attribute("srcOrd"), out long n) ? n : 0)
            .Select(c => $"{(string?)c.Attribute("srcId")} {(string?)c.Attribute("destId")}"));
        below.Attributes("srcOrd").Remove();
        string content = (layout is null ? "" : Whole(layout)) + "\u0001|" + Written(data, root);

        // Measured, in this form only: an empty point for the way to and from a node, named by its connection; the layout under a name of its own, with three empty
        // samples; the connections in another order in the file; the numbers that choose a point's colour counted anew.
        var drawn = layout is null ? new XElement("none") : Kept(Read(layout), _ => false);
        string? id = (string?)drawn.Attribute("uniqueId");
        bool fresh = id?.Contains('#') != true;
        int before = drawn.Nodes().Count();
        drawn.ReplaceNodes(drawn.Nodes().Where(n => n is not XElement e || !IsEmptySample(e)).ToList());
        fresh &= drawn.Nodes().Count() == before;
        drawn.Attributes("uniqueId").Remove();
        var ways = connections.SelectMany(c => new[] { "parTransId", "sibTransId" }.Select(name => c.Attribute(name)).OfType<XAttribute>()).GroupBy(a => (a.Name.LocalName, a.Value)).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var list in root.Descendants(Name("ptLst")).ToList())
            list.ReplaceNodes(list.Nodes().Where(n => n is not XElement point || !IsEmptyWay(point)).ToList());
        foreach (var list in root.Descendants(Name("cxnLst")).ToList()) list.ReplaceNodes(list.Elements().OrderBy(c => (string?)c.Attribute("modelId"), StringComparer.Ordinal).ToList());
        root.Descendants(Name("prSet")).Attributes().Where(a => a.Name.LocalName is "presStyleIdx" or "presStyleCnt").Remove();
        foreach (var named in root.Descendants().Attributes().Where(a => id is not null && a.Name.LocalName is "loTypeId" or "presId" && a.Value == id)) named.Value = "";
        return new(content, order, Written(data, drawn) + "\u0001|" + Written(data, root), fresh);

        bool IsEmptyWay(XElement point)
        {
            string? type = (string?)point.Attribute("type");
            if (point.Name != Name("pt") || type is not ("parTrans" or "sibTrans") || point.Nodes().ToList() is not [XElement set] || set.Name != Name("prSet") || Plain(set).Any() || set.HasElements
                || Plain(point).Count() != 3 || !ways.TryGetValue((type + "Id", (string?)point.Attribute("modelId") ?? ""), out var named) || named is not [var one] || one.Parent!.Attribute("modelId")?.Value != (string?)point.Attribute("cxnId")) return false;
            one.Remove();
            fresh = false;
            return true;
        }

        static bool IsEmptySample(XElement e) => e.Name.NamespaceName == Diagram && e.Name.LocalName is "sampData" or "styleData" or "clrData" && Plain(e).ToList() is [{ Name.LocalName: "useDef", Value: "1" }]
            && e.Elements().ToList() is [var model] && model.Name == Name("dataModel") && !model.Descendants().Any(d => d.HasElements || Plain(d).Any()) && model.Elements().Select(m => m.Name.LocalName).SequenceEqual(["ptLst", "bg", "whole"]);
    }

    private static List<(string Key, SmartArt Art)> SmartArts(Deck deck, OpenXmlPart? owner) => [.. (owner?.RootElement?.Descendants().Where(e => e.LocalName == "relIds") ?? [])
        .Select(frame => (Seen: deck.Of(frame), Art: deck.SmartArt(owner!, frame))).Where(a => a.Art is not null).Select(a => ($"{a.Seen.Hidden} {a.Seen.Around}", a.Art!))];

    private static void CheckSmartArts(string where, Deck before, OpenXmlPart? old, Deck after, OpenXmlPart? now)
    {
        var (was, @is) = (SmartArts(before, old), SmartArts(after, now));
        var (gone, added) = Unmatched(was.Select(a => (a.Key, a.Art.Content)), @is.Select(a => (a.Key, a.Art.Content)));
        if (gone.Count == 0 && added.Count == 0) return;
        // PowerPoint's first save of it?
        var (deck, draft) = (was.Where(a => gone.Contains((a.Key, a.Art.Content))).ToList(), @is.Where(a => added.Contains((a.Key, a.Art.Content))).ToList());
        if (deck.All(a => a.Art.Fresh) && Unmatched(deck.Select(a => (a.Key, a.Art.First)), draft.Select(a => (a.Key, a.Art.First))) is ({ Count: 0 }, { Count: 0 })) return;
        throw new McpException($"{where}: the SmartArt's content or layout changed; only its look may change (the fills and lines of its shapes, the format of its letters, its colours and style). Change the layout in PowerPoint before design_draft or after design_apply. " +
                               "PowerPoint writes a SmartArt of another program or an older version anew when it saves it for the first time: then let the operator open and save the deck itself in PowerPoint first, and make the draft from that. " + Rule);
    }

    // Every chart and SmartArt with all that says how it looks.
    private static List<(string Look, string Said)> Looks(Deck deck, OpenXmlPart owner, string ours) => [.. (owner.RootElement?.Descendants().Where(e => e.LocalName is "chart" or "relIds") ?? [])
        .Select(frame => (Look: string.Concat(LookParts(deck, owner, frame).Select(deck.Whole)), Said: $"{(frame.LocalName == "chart" ? "chart" : "SmartArt")} '{NameOf(frame)}'{ours}")).Where(l => l.Look.Length > 0)];

    private static IEnumerable<OpenXmlPart> LookParts(Deck deck, OpenXmlPart owner, OpenXmlElement frame) => frame.LocalName == "chart" ? Frame(deck, owner, frame).Take(1)
        : Frame(deck, owner, frame).Concat(new[] { "qs", "cs" }.Select(name => Related(owner, frame, name)).OfType<OpenXmlPart>());

    private static OpenXmlPart? Related(OpenXmlPart owner, OpenXmlElement frame, string name) => Relation(frame, name) is { } id && owner.TryGetPartById(id, out var part) ? part : null;
}
