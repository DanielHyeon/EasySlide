using System.IO.Compression;
using System.Text.Json;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp;

/// <summary>
/// One pptx_edit operation. Op set_text: Slide, ShapeId, Paragraphs (each a string, or an array of segments
/// {"text", "likeRun"} for a paragraph whose runs differ in format). duplicate_slide: Slide, After (0 = before the first).
/// delete_slide: Slide. move_slide: Slide, To. Slide numbers count from 1 as they are after the operations before.
/// set_text options, only when given: BodyUnderFirst puts paragraphs 2 on at the first paragraph's marL with indent 0
/// (refused when the first has no marL written); KeepWords writes latinLnBrk="0" on every paragraph (no wrap inside a word);
/// ShrinkOnOverflow gives a box that does not fit itself to its text "shrink text on overflow" (normAutofit), and PowerPoint
/// then computes its shrink as for any such box; a box with normAutofit or spAutoFit is left as it is.
/// Pictures (a122): insert_picture: Slide, Picture (the file), Box, AltText. replace_picture: Slide, ShapeId, Picture, AltText.
/// move_picture: Slide, ShapeId, Box. remove_picture: Slide, ShapeId. picture_slide: After, Picture, Caption, AltText.
/// Box is in EMU, as the file writes places (360000 = 1 cm).
/// </summary>
public sealed record PptxOperation(string Op, int? Slide = null, uint? ShapeId = null, JsonElement[]? Paragraphs = null, int? After = null, int? To = null,
    bool? BodyUnderFirst = null, bool? KeepWords = null, bool? ShrinkOnOverflow = null,
    string? Picture = null, ShapeBox? Box = null, string? AltText = null, string? Caption = null);

public sealed record ShapeText(uint Id, string Name, IReadOnlyList<string> Paragraphs);

public sealed record SlideText(int Number, IReadOnlyList<ShapeText> Shapes, IReadOnlyList<PptxPicture>? Pictures = null);

/// <summary>The set_text options applied to one shape (slide number as the deck is after the edit), each as what was written.</summary>
public sealed record TextOptions(int Slide, uint ShapeId, IReadOnlyList<string> Applied);

/// <summary>The deck as read back from the saved bytes. Refitted: the shrink values PowerPoint computed for the boxes
/// whose text changed. Options: for which shape which set_text option was applied (null when none was asked).
/// PictureChanges: each picture operation in words, with what was there before and what is there now. Note: where the full copy of
/// a large deck is kept, when this edit made one.</summary>
public sealed record PptxEditResult(string Path, string Job, int SlideCount, IReadOnlyList<SlideText> Slides, IReadOnlyList<ShrinkFit>? Refitted,
    IReadOnlyList<TextOptions>? Options = null, IReadOnlyList<string>? PictureChanges = null, string? Note = null);

/// <summary>
/// pptx_edit without PowerPoint (Open XML SDK). Every operation runs on a copy, a temp file beside the deck: the file is never
/// whole in memory (while the copy is written, about its size of packed media is). The copy is checked (theme,
/// masters, layouts and untouched slides byte for byte, typefaces a subset of those before, the text read back) and only
/// then handed back to replace the file. Only the parts an operation changes are written: the package is opened without
/// auto-save, so a part that is only looked at (a layout, for its autofit) is never re-serialized.
/// </summary>
public static partial class PptxEditor
{
    private static readonly string[] Protected = ["ppt/theme/", "ppt/slideMasters/", "ppt/slideLayouts/", "ppt/notesMasters/", "ppt/handoutMasters/"];

    private sealed class Session(PresentationPart presentation, string? scoresFolder = null)
    {
        public string? ScoresFolder { get; } = scoresFolder;
        public PresentationPart Presentation { get; } = presentation;
        public List<P.SlideId> Ids => [.. Presentation.Presentation!.SlideIdList!.Elements<P.SlideId>()];
        public HashSet<SlidePart> Dirty { get; } = [];
        public bool StructureChanged { get; set; }
        public Dictionary<(SlidePart Slide, uint Shape), List<string>> Expected { get; } = [];
        public Dictionary<(SlidePart Slide, uint Shape), string> Shrink { get; } = [];
        public Dictionary<(SlidePart Slide, uint Shape), List<string>> Options { get; } = [];

        // The picture operations: where each picture must be in the saved deck and the SHA-256 of its bytes (null: as it
        // was), the pictures removed, what was done in words, the SHA-256 of every picture given, and the parts that lost a
        // relationship (a part goes when no other slide uses it).
        public Dictionary<(SlidePart Slide, uint Shape), (string? Sha, ShapeBox Box)> Pictures { get; } = [];
        public HashSet<(SlidePart Slide, uint Shape)> Removed { get; } = [];
        public List<(SlidePart Slide, uint Shape, string Change)> Changes { get; } = [];
        public HashSet<string> Given { get; } = [];
        public HashSet<string> MayGo { get; } = new(StringComparer.OrdinalIgnoreCase);
        public bool SlideDeleted { get; set; }

        public (long Width, long Height) SlideSize => Presentation.Presentation?.SlideSize is { Cx.Value: > 0, Cy.Value: > 0 } size
            ? (size.Cx!.Value, size.Cy!.Value) : throw new McpException("The deck does not say how large its slides are.");

        public SlidePart At(int? number, string field = "slide")
        {
            var ids = Ids;
            if (number is not int n || n < 1 || n > ids.Count) throw new McpException($"{field} {number?.ToString() ?? "(none)"} is not a slide number of this deck (1 to {ids.Count}).");
            return (SlidePart)Presentation.GetPartById(ids[n - 1].RelationshipId!.Value!);
        }

        public int NumberOf(SlidePart part) => Ids.FindIndex(id => id.RelationshipId?.Value == Presentation.GetIdOfPart(part)) + 1;
    }

    /// <summary>Writes the edited deck to <paramref name="edited"/>, a name nothing has yet; the caller deletes it when it is not used,
    /// also after a failure. OriginalSha: the SHA-256 of the deck as it was read. <paramref name="written"/> runs each time the file is
    /// complete and closed, with the SHA-256 of what was written:
    /// after the copy, after the operations (PowerPoint's refit, which can take minutes, comes then) and after the refit.</summary>
    internal static (string OriginalSha, PptxDocument ReadBack, IReadOnlyList<ShrinkFit>? Refitted, IReadOnlyList<TextOptions>? Options) Edit(string path, string edited, IReadOnlyList<PptxOperation> operations, IShrinkRefit refit,
        string? scoresFolder = null, List<string>? pictureChanges = null, DeckLimits? limits = null, Action<string>? written = null)
    {
        if (operations.Count == 0) throw new McpException("No operations given.");
        var untouched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var expected = new List<(int Slide, uint Shape, List<string> Texts)>();
        var shrink = new List<ShrinkTarget>();
        var options = new List<TextOptions>();
        var pictures = new List<ExpectedPicture>();
        HashSet<string> given, mayGo;
        bool slideDeleted;
        int slideCount;
        string originalSha = JobStore.Copy(path, edited), editedSha = "";
        written?.Invoke(originalSha);
        using (var stream = JobStore.OpenOwn(edited))
        {
            PptxReader.CheckPartSizes(stream); // the copy that is edited, not the file, which another program may change meanwhile
            stream.Position = 0;
            using (var document = PresentationDocument.Open(stream, true, new OpenSettings { AutoSave = false }))
            {
                var presentation = document.PresentationPart ?? throw new InvalidDataException("The file has no presentation part.");
                if (presentation.Presentation?.SlideIdList is null) throw new InvalidDataException("The file has no slide list.");
                var session = new Session(presentation, scoresFolder);
                var before = session.Ids.Select(id => (SlidePart)presentation.GetPartById(id.RelationshipId!.Value!)).ToList();
                for (int i = 0; i < operations.Count; i++)
                {
                    try { Apply(session, operations[i]); }
                    catch (McpException ex) { throw new McpException($"Operation {i + 1} ({operations[i].Op}): {ex.Message} Nothing was saved.", ex); }
                }
                var live = session.Ids.Select(id => (SlidePart)presentation.GetPartById(id.RelationshipId!.Value!)).ToList();
                foreach (var part in before.Where(p => live.Contains(p) && !session.Dirty.Contains(p)))
                {
                    untouched.Add(Entry(part.Uri));
                    untouched.Add(RelsEntry(part.Uri));
                    if (part.NotesSlidePart is { } notes) { untouched.Add(Entry(notes.Uri)); untouched.Add(RelsEntry(notes.Uri)); }
                }
                foreach (var part in session.Dirty.Where(live.Contains)) part.Slide!.Save();
                if (session.StructureChanged) presentation.Presentation.Save();
                foreach (var ((part, shape), texts) in session.Expected.Where(e => live.Contains(e.Key.Slide)))
                    expected.Add((session.NumberOf(part), shape, texts));
                shrink.AddRange(session.Shrink.Where(s => live.Contains(s.Key.Slide)).Select(s => new ShrinkTarget(session.NumberOf(s.Key.Slide), s.Key.Shape, s.Value)));
                options.AddRange(session.Options.Where(o => live.Contains(o.Key.Slide))
                    .Select(o => new TextOptions(session.NumberOf(o.Key.Slide), o.Key.Shape, o.Value))
                    .OrderBy(o => o.Slide).ThenBy(o => o.ShapeId));
                pictures.AddRange(session.Pictures.Select(p => new ExpectedPicture(session.NumberOf(p.Key.Slide), p.Key.Shape, false, p.Value.Sha, p.Value.Box)));
                pictures.AddRange(session.Removed.Select(p => new ExpectedPicture(session.NumberOf(p.Slide), p.Shape, true, null, null)));
                pictureChanges?.AddRange(session.Changes.Select(c => $"slide {session.NumberOf(c.Slide)}, shape {c.Shape}: {c.Change}"));
                (given, mayGo, slideDeleted) = (session.Given, session.MayGo, session.SlideDeleted);
                slideCount = live.Count;
            }
            stream.Flush(true);
            if (written is not null) editedSha = JobStore.ShaOf(stream); // while nobody else can write it
        }
        limits ??= new();
        limits.RefuseGrown(path, new FileInfo(edited).Length);
        written?.Invoke(editedSha);

        IReadOnlyList<ShrinkFit>? fits = null;
        if (shrink.Count > 0)
        {
            fits = Refit(path, edited, shrink, refit, limits);
            // Both writes hold about the deck's size; the first is freed before the second (300 MB: a peak of 690 MB without it).
            if (new FileInfo(edited).Length > limits.Large) GC.Collect();
            string refitted = WriteFits(edited, fits);
            written?.Invoke(refitted);
        }
        PptxDocument readBack;
        try { readBack = Check(path, path, edited, untouched, expected, slideCount, pictures, given, slideDeleted ? null : mayGo); }
        catch (Exception ex) when (ex is not OutOfMemoryException && JobStore.ShaOf(path) != originalSha) { throw JobStore.ChangedMeanwhile(path); } // compared with another deck
        return (originalSha, readBack, fits, options.Count > 0 ? options : null);
    }

    private static string Entry(Uri uri) => uri.OriginalString.TrimStart('/');

    private static string RelsEntry(Uri uri)
    {
        string entry = Entry(uri);
        int slash = entry.LastIndexOf('/');
        return $"{entry[..(slash + 1)]}_rels/{entry[(slash + 1)..]}.rels";
    }

    private static void Apply(Session session, PptxOperation op)
    {
        switch (op.Op)
        {
            case "set_text": SetText(session, op); break;
            case "duplicate_slide": Duplicate(session, op); break;
            case "delete_slide": Delete(session, op); break;
            case "move_slide": Move(session, op); break;
            case "insert_picture": InsertPicture(session, op); break;
            case "replace_picture": ReplacePicture(session, op); break;
            case "move_picture": MovePicture(session, op); break;
            case "remove_picture": RemovePicture(session, op); break;
            case "picture_slide": PictureSlide(session, op); break;
            default:
                throw new McpException($"'{op.Op}' is not an operation (set_text, duplicate_slide, delete_slide, move_slide, " +
                                       "insert_picture, replace_picture, move_picture, remove_picture, picture_slide).");
        }
    }

    // Sections and custom shows list slides by id; changing the slide list would leave them pointing at the old order.
    private static void RefuseStructureChange(Session session)
    {
        if (session.Presentation.Presentation!.Descendants().Any(e => e.LocalName is "sectionLst" or "custShowLst"))
            throw new McpException("The deck has sections or custom shows; slides are not added, deleted or moved in such a deck.");
        session.StructureChanged = true;
    }

    private static void Move(Session session, PptxOperation op)
    {
        RefuseStructureChange(session);
        var ids = session.Ids;
        session.At(op.Slide);
        if (op.To is not int to || to < 1 || to > ids.Count) throw new McpException($"to {op.To?.ToString() ?? "(none)"} is not a position in this deck (1 to {ids.Count}).");
        var moving = ids[op.Slide!.Value - 1];
        var list = session.Presentation.Presentation!.SlideIdList!;
        moving.Remove();
        var rest = session.Ids;
        if (to == 1) list.PrependChild(moving);
        else list.InsertAfter(moving, rest[to - 2]);
    }

    private static void Delete(Session session, PptxOperation op)
    {
        RefuseStructureChange(session);
        var part = session.At(op.Slide);
        var ids = session.Ids;
        if (ids.Count == 1) throw new McpException("The deck's only slide is not deleted.");
        if (part.GetParentParts().Any(p => p is SlidePart && p != part))
            throw new McpException($"Slide {op.Slide} is the target of a link on another slide; it is not deleted.");
        ids[op.Slide!.Value - 1].Remove();
        session.Dirty.Remove(part);
        foreach (var key in session.Expected.Keys.Where(k => k.Slide == part).ToList()) session.Expected.Remove(key);
        foreach (var key in session.Shrink.Keys.Where(k => k.Slide == part).ToList()) session.Shrink.Remove(key);
        foreach (var key in session.Options.Keys.Where(k => k.Slide == part).ToList()) session.Options.Remove(key);
        foreach (var key in session.Pictures.Keys.Where(k => k.Slide == part).ToList()) session.Pictures.Remove(key);
        session.Removed.RemoveWhere(k => k.Slide == part);
        session.Changes.RemoveAll(c => c.Slide == part);
        session.SlideDeleted = true;
        if (part.NotesSlidePart is { } notes) part.DeletePart(notes);
        session.Presentation.DeletePart(part);
    }

    private static void Duplicate(Session session, PptxOperation op)
    {
        RefuseStructureChange(session);
        var source = session.At(op.Slide);
        var ids = session.Ids;
        if (op.After is not int after || after < 0 || after > ids.Count) throw new McpException($"after {op.After?.ToString() ?? "(none)"} is not a position in this deck (0 to {ids.Count}).");
        if (source.DataPartReferenceRelationships.Any())
            throw new McpException($"Slide {op.Slide} holds sound or video; such a slide is not duplicated.");

        // The slide as it is now in this call: a slide an earlier operation changed holds its change only in memory until
        // it is saved, so it is saved to its part first (it is saved at the end anyway). An unchanged slide is copied as stored.
        if (session.Dirty.Contains(source)) source.Slide!.Save();
        var copy = session.Presentation.AddNewPart<SlidePart>();
        using (var data = source.GetStream()) copy.FeedData(data);
        CopyRelationships(source, copy, source, copy, $"Slide {op.Slide}");
        foreach (var pair in source.Parts.Where(p => p.OpenXmlPart is NotesSlidePart))
        {
            var notes = (NotesSlidePart)pair.OpenXmlPart;
            var notesCopy = copy.AddNewPart<NotesSlidePart>(pair.RelationshipId);
            using (var data = notes.GetStream()) notesCopy.FeedData(data);
            CopyRelationships(notes, notesCopy, source, copy, $"The notes of slide {op.Slide}");
        }
        // PowerPoint tells slides apart by creationId; the copy gets its own.
        if (copy.Slide!.Descendants<DocumentFormat.OpenXml.Office2010.PowerPoint.CreationId>().FirstOrDefault() is { } creation)
            creation.Val = (uint)Random.Shared.Next(1, int.MaxValue);
        session.Dirty.Add(copy);
        // The copy must read back with the source's texts as they are at this point (a later set_text on the copy replaces
        // its shape's entry).
        foreach (var (shapeId, texts) in Texts(source)) session.Expected[(copy, shapeId)] = texts;
        // A box whose text changed earlier in the call has its stale fit removed; the copy's needs PowerPoint's new fit too.
        foreach (var ((slide, shapeId), autofit) in session.Shrink.Where(s => s.Key.Slide == source).ToList()) session.Shrink[(copy, shapeId)] = autofit;
        foreach (var ((slide, shapeId), applied) in session.Options.Where(s => s.Key.Slide == source).ToList()) session.Options[(copy, shapeId)] = applied;
        foreach (var ((slide, shapeId), picture) in session.Pictures.Where(s => s.Key.Slide == source).ToList()) session.Pictures[(copy, shapeId)] = picture;
        ListSlide(session, copy, after);
    }

    // The new slide part in the presentation's slide list, after slide number after (0: first).
    private static void ListSlide(Session session, SlidePart copy, int after)
    {
        var ids = session.Ids;
        uint id = Math.Max(255u, ids.Max(i => i.Id?.Value ?? 0)) + 1;
        var slideId = new P.SlideId { Id = id, RelationshipId = session.Presentation.GetIdOfPart(copy) };
        var list = session.Presentation.Presentation!.SlideIdList!;
        if (after == 0) list.PrependChild(slideId);
        else list.InsertAfter(slideId, ids[after - 1]);
    }

    // The paragraph texts of each text shape the reader reads, by shape id (ids used twice on the slide are left out), as
    // PptxReader gives them: runs and fields as written, a line break as "\n".
    private static IEnumerable<(uint ShapeId, List<string> Texts)> Texts(SlidePart slide) =>
        (slide.Slide?.CommonSlideData?.ShapeTree?.Descendants<P.Shape>() ?? [])
        .Where(s => s.TextBody is not null && !PptxReader.Skipped(s) && s.NonVisualShapeProperties?.NonVisualDrawingProperties?.Id?.Value is not null)
        .GroupBy(s => s.NonVisualShapeProperties!.NonVisualDrawingProperties!.Id!.Value)
        .Where(g => g.Count() == 1)
        .Select(g => (g.Key, g.Single().TextBody!.Elements<A.Paragraph>().Select(p => string.Concat(p.ChildElements.Select(e => e switch
        {
            A.Run r => r.Text?.Text, A.Field f => f.Text?.Text, A.Break => "\n", _ => ""
        }))).ToList()));

    // The copy points at the same layout, pictures and notes master as its source (shared parts, as PowerPoint shares them),
    // keeps the relationship ids its XML names, and anything that would need its own copy (charts, diagrams, embedded
    // objects, comments) refuses the duplication.
    private static void CopyRelationships(OpenXmlPart from, OpenXmlPart to, SlidePart sourceSlide, SlidePart copySlide, string what)
    {
        foreach (var pair in from.Parts)
        {
            var part = pair.OpenXmlPart;
            if (part is NotesSlidePart) continue;
            if (part == sourceSlide) to.CreateRelationshipToPart(copySlide, pair.RelationshipId);
            else if (part is SlideLayoutPart or ImagePart or SlidePart or NotesMasterPart) to.CreateRelationshipToPart(part, pair.RelationshipId);
            else throw new McpException($"{what} holds a part of type {part.RelationshipType} (a chart, diagram, embedded object or comments); such a slide is not duplicated.");
        }
        foreach (var link in from.HyperlinkRelationships) to.AddHyperlinkRelationship(link.Uri, link.IsExternal, link.Id);
        foreach (var external in from.ExternalRelationships) to.AddExternalRelationship(external.RelationshipType, external.Uri, external.Id);
        if (from.DataPartReferenceRelationships.Any()) throw new McpException($"{what} holds sound or video; such a slide is not duplicated.");
    }

    private static void SetText(Session session, PptxOperation op)
    {
        var part = session.At(op.Slide);
        if (op.ShapeId is not uint shapeId) throw new McpException("set_text needs shapeId (pptx_read gives the ids).");
        if (op.Paragraphs is not { Length: > 0 } paragraphs) throw new McpException("set_text needs at least one paragraph.");
        var shapes = part.Slide!.CommonSlideData?.ShapeTree?.Descendants<P.Shape>()
            .Where(s => s.NonVisualShapeProperties?.NonVisualDrawingProperties?.Id?.Value == shapeId).ToList() ?? [];
        string where = $"Slide {op.Slide}, shape {shapeId}";
        if (shapes.Count == 0) throw new McpException($"{where}: there is no text shape with that id on the slide (pptx_read gives the ids).");
        if (shapes.Count > 1) throw new McpException($"{where}: the id is used by {shapes.Count} shapes on the slide; the shape is not chosen.");
        var shape = shapes[0];
        if (shape.Ancestors<AlternateContent>().Any()) throw new McpException($"{where}: the shape is written twice for different PowerPoint versions (mc:AlternateContent); it is not changed.");
        var body = shape.TextBody ?? throw new McpException($"{where}: the shape has no text.");
        var originals = body.Elements<A.Paragraph>().ToList();
        if (originals.Count == 0) throw new McpException($"{where}: the shape has no paragraph to take the format from.");

        var built = new List<A.Paragraph>();
        var texts = new List<string>();
        for (int i = 0; i < paragraphs.Length; i++)
        {
            var template = originals[Math.Min(i, originals.Count - 1)];
            var (paragraph, text) = BuildParagraph(template, paragraphs[i], $"{where}, paragraph {i + 1}");
            built.Add(paragraph);
            texts.Add(text);
        }
        // The caption picture_slide made, while its picture is there: the panel does not grow with the words.
        if (shape.NonVisualShapeProperties!.NonVisualDrawingProperties!.Name?.Value == $"Caption {shapeId}" && part.Slide.Descendants<P.Picture>().Any() &&
            shape.ShapeProperties?.Transform2D?.Extents?.Cx?.Value is long width)
            CaptionLines(session, texts, width);
        var applied = ApplyOptions(op, built, where);
        body.RemoveAllChildren<A.Paragraph>();
        foreach (var paragraph in built) body.Append(paragraph);

        string? fit = PptxReader.Autofit(shape, part)?.LocalName;
        if (op.ShrinkOnOverflow == true)
        {
            // Only a box that does not fit itself to its text gets "shrink text on overflow"; then it is refitted below,
            // the way a box that had it all along is.
            if (fit is "normAutofit" or "spAutoFit")
                applied.Add($"shrinkOnOverflow: not applied, the box already has {fit} ({(fit == "normAutofit" ? "shrink text on overflow" : "resize shape to fit text")})");
            else
            {
                ShrinkOnOverflow(body);
                applied.Add($"shrinkOnOverflow: autofit {fit ?? "none"} -> normAutofit (shrink text on overflow)");
                fit = "normAutofit";
            }
        }

        // A box that fits itself to its text (its own setting or its layout's and master's placeholder's) is fitted again
        // by PowerPoint: the stored shrink or size belongs to the old text.
        switch (fit)
        {
            case "normAutofit":
                if (body.BodyProperties?.GetFirstChild<A.NormalAutoFit>() is { } own)
                {
                    own.FontScale = null;
                    own.LineSpaceReduction = null;
                }
                session.Shrink[(part, shapeId)] = "normAutofit";
                break;
            case "spAutoFit":
                session.Shrink[(part, shapeId)] = "spAutoFit";
                break;
        }
        session.Dirty.Add(part);
        session.Expected[(part, shapeId)] = texts;
        if (applied.Count > 0) session.Options[(part, shapeId)] = applied;
        else session.Options.Remove((part, shapeId));
    }

    // "Shrink text on overflow" written on the box's own bodyPr, in place of its own noAutofit if any: after prstTxWarp,
    // before scene3d, sp3d, flatTx and extLst (the schema's order). Nothing else of the bodyPr changes.
    private static void ShrinkOnOverflow(P.TextBody body)
    {
        var properties = body.BodyProperties ?? body.PrependChild(new A.BodyProperties());
        properties.RemoveAllChildren<A.NoAutoFit>();
        var after = properties.ChildElements.FirstOrDefault(e => e is A.Scene3DType or A.Shape3DType or A.FlatText or A.ExtensionList);
        if (after is null) properties.Append(new A.NormalAutoFit());
        else properties.InsertBefore(new A.NormalAutoFit(), after);
    }

    // The set_text options, on the paragraphs as built from their templates. Only the attributes named change; a paragraph
    // without pPr gets one as its first child (where a:pPr belongs). The SDK writes attributes in schema order.
    private static List<string> ApplyOptions(PptxOperation op, List<A.Paragraph> built, string where)
    {
        var applied = new List<string>();
        static A.ParagraphProperties Own(A.Paragraph p) => p.ParagraphProperties ?? p.PrependChild(new A.ParagraphProperties());
        if (op.BodyUnderFirst == true)
        {
            // The marL written on the first paragraph; an inherited one (list style, layout, master) is not guessed.
            if (built[0].ParagraphProperties?.LeftMargin?.Value is not int marL)
                throw new McpException($"{where}: bodyUnderFirst needs a marL written on the first paragraph, and it has none; the server does not guess an inherited one.");
            foreach (var paragraph in built.Skip(1))
            {
                var pPr = Own(paragraph);
                pPr.LeftMargin = marL;
                pPr.Indent = 0;
            }
            applied.Add(built.Count > 1 ? $"bodyUnderFirst: paragraphs 2-{built.Count} marL {marL}, indent 0" : "bodyUnderFirst: no paragraph after the first");
        }
        if (op.KeepWords == true)
        {
            foreach (var paragraph in built) Own(paragraph).LatinLineBreak = false;
            applied.Add(built.Count > 1 ? $"keepWords: paragraphs 1-{built.Count} latinLnBrk 0" : "keepWords: paragraph 1 latinLnBrk 0");
        }
        return applied;
    }

    // A paragraph like the template: its pPr, each segment in the rPr of the run it names, its endParaRPr, all copied as
    // they are written. "\n" in a segment is a line break (a:br) in that run's format.
    private static (A.Paragraph Paragraph, string Text) BuildParagraph(A.Paragraph template, JsonElement given, string where)
    {
        if (template.ChildElements.FirstOrDefault(e => e is not (A.ParagraphProperties or A.Run or A.Break or A.EndParagraphRunProperties)) is { } other)
            throw new McpException($"{where}: the paragraph holds a {other.LocalName} (a field such as a slide number or date, or other content); it is not changed.");
        var runs = template.Elements<A.Run>().ToList();
        var segments = new List<(string Text, int Run)>();
        if (given.ValueKind == JsonValueKind.String)
        {
            if (runs.Select(r => PptxReader.Comparable(r.RunProperties)).Distinct().Count() > 1)
                throw new McpException($"{where}: its runs differ in format, so one string is not taken; the server does not choose a format. " +
                                       "Give the paragraph as segments [{\"text\": …, \"likeRun\": n}], each naming the run whose format it takes: " +
                                       string.Join("; ", runs.Select((r, n) => $"run {n} \"{r.Text?.Text}\" {r.RunProperties?.OuterXml ?? "(no rPr)"}")) + ".");
            segments.Add((given.GetString()!, 0));
        }
        else if (given.ValueKind == JsonValueKind.Array)
        {
            foreach (var segment in given.EnumerateArray())
            {
                if (segment.ValueKind != JsonValueKind.Object || !segment.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String
                    || !segment.TryGetProperty("likeRun", out var like) || !like.TryGetInt32(out int run))
                    throw new McpException($"{where}: a segment is {{\"text\": \"…\", \"likeRun\": n}}.");
                if (run < 0 || run >= Math.Max(runs.Count, 1))
                    throw new McpException($"{where}: likeRun {run} is not a run of the paragraph (0 to {Math.Max(runs.Count, 1) - 1}).");
                segments.Add((text.GetString()!, run));
            }
        }
        else throw new McpException($"{where}: a paragraph is a string or an array of segments.");

        var paragraph = new A.Paragraph();
        if (template.ParagraphProperties is { } pPr) paragraph.Append(pPr.CloneNode(true));
        var end = template.GetFirstChild<A.EndParagraphRunProperties>();
        var all = new System.Text.StringBuilder();
        foreach (var (raw, run) in segments)
        {
            string text = raw.ReplaceLineEndings("\n");
            try { XmlConvert.VerifyXmlChars(text); }
            catch (XmlException) { throw new McpException($"{where}: the text holds a control character a slide cannot hold."); }
            all.Append(text);
            var lines = text.Split('\n');
            for (int n = 0; n < lines.Length; n++)
            {
                if (n > 0)
                {
                    var lineBreak = new A.Break();
                    if (Properties(runs, run, end) is { } brProperties) lineBreak.Append(brProperties);
                    paragraph.Append(lineBreak);
                }
                if (lines[n].Length == 0) continue;
                var textRun = new A.Run();
                if (Properties(runs, run, end) is { } properties) textRun.Append(properties);
                textRun.Append(new A.Text(lines[n]));
                paragraph.Append(textRun);
            }
        }
        if (end is not null) paragraph.Append(end.CloneNode(true));
        return (paragraph, all.ToString());
    }

    // The rPr of run n as written; a paragraph without runs gives its endParaRPr's attributes and children, as PowerPoint
    // does when text is typed into an empty paragraph.
    private static A.RunProperties? Properties(List<A.Run> runs, int n, A.EndParagraphRunProperties? end)
    {
        if (runs.Count > 0) return runs[n].RunProperties?.CloneNode(true) as A.RunProperties;
        if (end is null) return null;
        var properties = new A.RunProperties();
        properties.SetAttributes(end.GetAttributes());
        foreach (var child in end.ChildElements) properties.Append(child.CloneNode(true));
        return properties;
    }

    /// <summary>Where the copies for PowerPoint's refit go; a folder older than a day (left by a server that was stopped
    /// during a refit) is removed at the next refit.</summary>
    internal static string RefitRoot => Path.Combine(Path.GetTempPath(), "axicultus-mcp-refit");

    private static IReadOnlyList<ShrinkFit> Refit(string path, string edited, List<ShrinkTarget> targets, IShrinkRefit refit, DeckLimits limits)
    {
        RenderTools.RemoveOld(RefitRoot, "*");
        long length = new FileInfo(edited).Length;
        limits.RefuseNoRoom("the refit by PowerPoint", "Nothing was saved.", length > limits.Large, (RefitRoot, 2 * length)); // this copy and the one PowerPoint saves
        string folder = Path.Combine(RefitRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string copy = Path.Combine(folder, Path.GetFileName(path));
            JobStore.Copy(edited, copy);
            IReadOnlyList<ShrinkFit> fits;
            try { fits = refit.Refit(copy, targets); }
            catch (ShrinkRefitException ex)
            {
                throw new McpException($"{ex.Message}. The edit changes the text of a box that fits itself to its text ({string.Join(", ", targets.Select(t => $"slide {t.Slide} shape {t.ShapeId} {t.Autofit}"))}), " +
                                       "whose shrink or size must be recomputed by PowerPoint, so nothing was saved.");
            }
            foreach (var target in targets)
            {
                var fit = fits.SingleOrDefault(f => f.Slide == target.Slide && f.ShapeId == target.ShapeId)
                    ?? throw new McpException($"PowerPoint gave no fit for slide {target.Slide} shape {target.ShapeId}; nothing was saved.");
                bool possible = target.Autofit == "spAutoFit"
                    ? fit is { FontScale: null, LineSpaceReduction: null, Box: { Width: > 0, Height: > 0 } }
                    : fit.Box is null && fit.FontScale is null or (>= 1 and <= 100000) && fit.LineSpaceReduction is null or (>= 0 and <= 100000);
                if (!possible) throw new McpException($"PowerPoint gave an impossible fit for slide {target.Slide} shape {target.ShapeId} ({target.Autofit}); nothing was saved.");
            }
            return [.. targets.Select(t => fits.Single(f => f.Slide == t.Slide && f.ShapeId == t.ShapeId))];
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static string WriteFits(string edited, IReadOnlyList<ShrinkFit> fits)
    {
        using var stream = JobStore.OpenOwn(edited);
        using (var document = PresentationDocument.Open(stream, true, new OpenSettings { AutoSave = false }))
        {
            var session = new Session(document.PresentationPart!);
            foreach (var group in fits.GroupBy(f => f.Slide))
            {
                var part = session.At(group.Key);
                foreach (var fit in group)
                {
                    var shape = part.Slide!.CommonSlideData!.ShapeTree!.Descendants<P.Shape>().Single(s => s.NonVisualShapeProperties?.NonVisualDrawingProperties?.Id?.Value == fit.ShapeId);
                    if (fit.Box is { } box)
                    {
                        // Resize shape to fit text: the position and size PowerPoint gave; rotation and flips stay.
                        var properties = shape.ShapeProperties ?? shape.InsertAfter(new P.ShapeProperties(), shape.NonVisualShapeProperties);
                        var transform = properties.Transform2D ?? properties.PrependChild(new A.Transform2D());
                        transform.Offset ??= new A.Offset();
                        transform.Extents ??= new A.Extents();
                        (transform.Offset.X, transform.Offset.Y, transform.Extents.Cx, transform.Extents.Cy) = (box.X, box.Y, box.Width, box.Height);
                        continue;
                    }
                    var bodyPr = shape.TextBody!.BodyProperties ?? shape.TextBody.PrependChild(new A.BodyProperties());
                    var own = bodyPr.GetFirstChild<A.NormalAutoFit>();
                    if (own is null && (fit.FontScale is not null || fit.LineSpaceReduction is not null))
                    {
                        own = new A.NormalAutoFit();
                        if (bodyPr.GetFirstChild<A.PresetTextWarp>() is { } warp) bodyPr.InsertAfter(own, warp);
                        else bodyPr.PrependChild(own);
                    }
                    if (own is null) continue;
                    own.FontScale = fit.FontScale;
                    own.LineSpaceReduction = fit.LineSpaceReduction;
                }
                part.Slide!.Save();
            }
        }
        stream.Flush(true);
        return JobStore.ShaOf(stream);
    }

    // The edited copy against the original: theme, masters and layouts (and their relationships) byte for byte, untouched
    // slides and their notes byte for byte, no typeface that was not in the file before, and the text read back; every
    // picture and other binary part as it was (or let go), new ones only as given, relationships and content types that hold
    // together, and each picture where it was put. mayGo null: a slide was deleted, so any part may go with it. Internal:
    // tests hand it a bad copy, which no operation produces.
    internal static PptxDocument Check(string path, string original, string edited, HashSet<string> untouched,
        List<(int Slide, uint Shape, List<string> Texts)> expected, int slideCount,
        IReadOnlyList<ExpectedPicture>? pictures = null, IReadOnlySet<string>? given = null, IReadOnlySet<string>? mayGo = null)
    {
        var before = Entries(original);
        var after = Entries(edited);
        void Fail(string why) => throw new McpException($"The edited copy failed a check ({why}); nothing was saved.");
        foreach (var (name, bytes) in before)
        {
            if (Protected.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) || untouched.Contains(name))
            {
                if (!after.TryGetValue(name, out var now)) Fail($"{name} is gone");
                else if (!now.AsSpan().SequenceEqual(bytes)) Fail($"{name} changed");
            }
        }
        var fontsBefore = Typefaces(before);
        var added = Typefaces(after).Except(fontsBefore).ToList();
        if (added.Count > 0) Fail($"typefaces that were not in the file: {string.Join(", ", added)}");

        CheckBinaries(original, edited, given ?? new HashSet<string>(), mayGo, Fail);
        if (LooseEnds(edited).Except(LooseEnds(original), StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } loose) Fail(loose);

        var readBack = PptxReader.Read(edited, path);
        if (readBack.Slides.Count != slideCount) Fail($"{readBack.Slides.Count} slides read back, {slideCount} expected");
        foreach (var (slide, shapeId, texts) in expected)
        {
            var shape = readBack.Slides[slide - 1].Shapes.FirstOrDefault(s => s.Id == shapeId);
            if (shape is null || !shape.Paragraphs.Select(p => p.Text).SequenceEqual(texts)) Fail($"slide {slide} shape {shapeId} does not read back as written");
        }
        CheckPictures(edited, pictures ?? [], Fail);
        return readBack;
    }

    private static bool IsXml(string name) => name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase);

    private static ZipArchive Zip(string package) => new(DataRoot.OpenShared(package), ZipArchiveMode.Read);

    private static Dictionary<string, byte[]> Entries(string package)
    {
        using var zip = Zip(package);
        var entries = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries.Where(e => IsXml(e.FullName)))
        {
            using var stream = entry.Open();
            entries[entry.FullName] = DataRoot.ReadCapped(stream, entry.FullName);
        }
        return entries;
    }

    /// <summary>Every typeface named anywhere in the package's XML (latin, ea, cs, sym, buFont, theme fonts…).</summary>
    internal static HashSet<string> Typefaces(Dictionary<string, byte[]> entries)
    {
        var faces = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (name, bytes) in entries)
        {
            if (!name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) continue;
            using var reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            while (reader.Read())
                if (reader.NodeType == XmlNodeType.Element && reader.GetAttribute("typeface") is { Length: > 0 } face) faces.Add(face);
        }
        return faces;
    }
}
