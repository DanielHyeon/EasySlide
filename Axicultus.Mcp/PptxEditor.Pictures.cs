using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ModelContextProtocol;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp;

/// <summary>
/// The picture operations of pptx_edit (a122): insert_picture, replace_picture, move_picture, remove_picture and
/// picture_slide. A picture always goes in as a part of its own, because a duplicated slide shares its picture part with
/// its source; it is never stretched: a box is where it must fit, centred, with its own proportions.
/// </summary>
public static partial class PptxEditor
{
    private const string RelationshipIds = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const int Quarter = 5_400_000; // 90 degrees in the file's 1/60000 degree

    // nvPr children that make a p:pic the still picture of a sound or a video.
    private static readonly string[] MediaElements = ["videoFile", "audioFile", "wavAudioFile", "audioCd", "quickTimeFile", "media"];

    private static void InsertPicture(Session session, PptxOperation op)
    {
        var part = session.At(op.Slide);
        var given = PictureFile.Load(op.Picture, session.ScoresFolder);
        AddPicture(session, part, given, op.Box is { } box ? OnSlide(session, box) : Within(session, 0), op.AltText);
    }

    private static void ReplacePicture(Session session, PptxOperation op)
    {
        var part = session.At(op.Slide);
        var (picture, id, box) = FindPicture(session, part, op);
        var given = PictureFile.Load(op.Picture, session.ScoresFolder);
        string before = Now(part, picture, box);

        // The old picture's crop, colour changes and other effects on its pixels (and an SVG twin, which PowerPoint would
        // show instead) go with it; the frame line, shadow, outline shape, link and animation belong to the shape and stay.
        var old = picture.BlipFill;
        string[] released = old is null ? [] : [.. RelationshipIdsIn(old)];
        var fill = Fill(session, part, given);
        if (old is null) picture.InsertAfter(fill, picture.NonVisualPictureProperties);
        else picture.ReplaceChild(fill, old);
        Release(session, part, released);

        // A quarter turn or a mirror put the old pixels upright; the new ones are upright already. A tilt stays.
        var frame = Frame(picture);
        if ((frame.Rotation?.Value ?? 0) % Quarter == 0) frame.Rotation = null;
        (frame.HorizontalFlip, frame.VerticalFlip) = (null, null);
        var now = Fit(box, given.Width, given.Height);
        SetBox(frame, now);
        var drawing = picture.NonVisualPictureProperties!.NonVisualDrawingProperties!;
        drawing.Description = AltText(op.AltText); // the old words described the old picture
        drawing.Title = null;
        Placed(session, part, id, given, $"replaced; before: {before}; after: {Words(given)} at {Words(now)}", now);
    }

    private static void MovePicture(Session session, PptxOperation op)
    {
        var part = session.At(op.Slide);
        var (picture, id, box) = FindPicture(session, part, op);
        if (op.Box is not { } wanted) throw new McpException("move_picture needs box {\"x\", \"y\", \"width\", \"height\"} in EMU.");
        var now = Fit(OnSlide(session, wanted), box.Width, box.Height);
        SetBox(Frame(picture), now);
        session.Dirty.Add(part);
        if (session.Pictures.TryGetValue((part, id), out var known)) session.Pictures[(part, id)] = known with { Box = now };
        else session.Pictures[(part, id)] = (null, now);
        session.Changes.Add((part, id, $"moved; before: {Words(box)}; after: {Words(now)}"));
    }

    private static void RemovePicture(Session session, PptxOperation op)
    {
        var part = session.At(op.Slide);
        var (picture, id, box) = FindPicture(session, part, op);
        if (part.Slide!.Descendants().Any(e => e.LocalName is "spTgt" or "bldP" or "bldSub" or "bldGraphic" && e.GetAttributes().Any(a => a.LocalName == "spid" && a.Value == id.ToString())))
            throw new McpException($"Slide {op.Slide}, shape {id}: the slide's animation uses this picture; it is not removed. Take its animation off in PowerPoint first.");
        string before = Now(part, picture, box);
        string[] released = [.. RelationshipIdsIn(picture)];
        // A connector glued to the picture comes loose, as when PowerPoint deletes the shape.
        foreach (var glued in part.Slide!.Descendants().Where(e => e is A.StartConnection s && s.Id?.Value == id || e is A.EndConnection t && t.Id?.Value == id).ToList()) glued.Remove();
        picture.Remove();
        Release(session, part, released);
        session.Dirty.Add(part);
        session.Pictures.Remove((part, id));
        session.Removed.Add((part, id));
        session.Changes.Add((part, id, $"removed; before: {before}"));
    }

    private static void PictureSlide(Session session, PptxOperation op)
    {
        RefuseStructureChange(session);
        var ids = session.Ids;
        if (op.After is not int after || after < 0 || after > ids.Count) throw new McpException($"after {op.After?.ToString() ?? "(none)"} is not a position in this deck (0 to {ids.Count}).");
        if (op.Box is not null) throw new McpException("picture_slide takes no box: the picture fills the slide with a margin. Use move_picture for another place.");
        var beside = session.At(Math.Max(after, 1), "after");
        var given = PictureFile.Load(op.Picture, session.ScoresFolder);
        var layout = PictureLayout(beside);
        // What the neighbour shows behind its shapes, written on the new slide unless the layout gives the same; when no
        // background is written for it, PowerPoint paints the first background colour: written too, against the layout's own.
        var (background, owner) = PptxReader.Background(beside);
        if (owner == layout || owner is SlideMasterPart or null && layout.SlideLayout?.CommonSlideData?.Background is null) background = null;
        else background ??= new P.Background(new P.BackgroundProperties(new A.SolidFill(new A.SchemeColor { Val = A.SchemeColorValues.Background1 }), new A.EffectList()));
        var shown = beside.SlideLayoutPart!.SlideLayout;

        var data = new P.CommonSlideData(new P.ShapeTree(
            new P.NonVisualGroupShapeProperties(new P.NonVisualDrawingProperties { Id = 1, Name = "" }, new P.NonVisualGroupShapeDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()),
            new P.GroupShapeProperties(new A.TransformGroup(new A.Offset { X = 0, Y = 0 }, new A.Extents { Cx = 0, Cy = 0 }, new A.ChildOffset { X = 0, Y = 0 }, new A.ChildExtents { Cx = 0, Cy = 0 }))));
        if (background is not null) data.PrependChild(background.CloneNode(true));
        var slide = session.Presentation.AddNewPart<SlidePart>();
        slide.Slide = new P.Slide(data, ColorMap(beside, layout))
        {
            ShowMasterShapes = shown?.ShowMasterShapes?.Value == false ? false : beside.Slide!.ShowMasterShapes?.Value
        };
        foreach (string id in background is null ? [] : RelationshipIdsIn(background).Distinct())
        {
            if (owner!.TryGetPartById(id, out var picture)) slide.CreateRelationshipToPart(picture, id);
            else if (owner.ExternalRelationships.FirstOrDefault(r => r.Id == id) is { } external) slide.AddExternalRelationship(external.RelationshipType, external.Uri, id);
        }
        slide.AddPart(layout);
        ListSlide(session, slide, after);
        session.Dirty.Add(slide);

        string? caption = Words(op.Caption, "caption");
        long captionHeight = string.IsNullOrWhiteSpace(caption) ? 0 : AddCaption(session, slide, after, caption);
        AddPicture(session, slide, given, Within(session, captionHeight), op.AltText, $"new slide with the layout \"{layout.SlideLayout?.CommonSlideData?.Name?.Value}\"{(captionHeight > 0 ? " and a caption" : "")}; ");
    }

    // The colour map the neighbour is shown with: its own, else its layout's, else the master's, which is written out when the
    // new slide's layout has another.
    private static P.ColorMapOverride ColorMap(SlidePart beside, SlideLayoutPart layout)
    {
        var map = beside.Slide!.ColorMapOverride?.OverrideColorMapping ?? beside.SlideLayoutPart!.SlideLayout?.ColorMapOverride?.OverrideColorMapping;
        if (map is not null) return new((A.OverrideColorMapping)map.CloneNode(true));
        if (layout.SlideLayout?.ColorMapOverride?.OverrideColorMapping is null || layout.SlideMasterPart?.SlideMaster?.ColorMap is not { } masters) return new(new A.MasterColorMapping());
        var written = new A.OverrideColorMapping();
        written.SetAttributes(masters.GetAttributes());
        return new(written);
    }

    // The layout of a picture slide, from the neighbour's master: one with nothing on it but date, footer and slide number,
    // first of all one the deck calls blank (PowerPoint calls a decorated copy of that so too). Another layout may have a
    // closing line or a picture of its own, so none is guessed.
    private static SlideLayoutPart PictureLayout(SlidePart beside)
    {
        var layouts = beside.SlideLayoutPart?.SlideMasterPart?.SlideLayoutParts.OrderBy(l => l.Uri.OriginalString, StringComparer.Ordinal).ToList()
            ?? throw new McpException("The slide before has no layout, so a new slide cannot be made like it.");
        static bool Small(OpenXmlElement e) => e is P.NonVisualGroupShapeProperties or P.GroupShapeProperties or P.ExtensionListWithModification
            || e is P.Shape && e.Descendants<P.PlaceholderShape>().FirstOrDefault()?.Type?.InnerText is "dt" or "ftr" or "sldNum";
        var empty = layouts.Where(l => l.SlideLayout?.CommonSlideData?.ShapeTree?.All(Small) == true).ToList();
        return empty.FirstOrDefault(l => l.SlideLayout!.Type?.InnerText == "blank") ?? empty.FirstOrDefault()
            ?? throw new McpException("The deck has no empty layout for a picture slide; its layouts are " +
                string.Join(", ", layouts.Select(l => $"\"{l.SlideLayout?.CommonSlideData?.Name?.Value}\"")) +
                ". Use duplicate_slide on a slide with a picture and replace_picture on the copy, or add an empty layout in PowerPoint.");
    }

    // The caption: one paragraph of at most two lines under the picture, white on a half-dark panel so that it is read on
    // any background, in the first typeface written on the nearest slide before that has one (else after, else the theme's: a photo slide
    // without a caption has none). Returns the height it takes.
    private static long AddCaption(Session session, SlidePart slide, int after, string caption)
    {
        if (caption.Contains('\n')) throw new McpException("The caption is one line of text without line breaks.");
        var area = Within(session, 0);
        long slideHeight = session.SlideSize.Height, inset = slideHeight / 60;
        long letter = slideHeight * 5 / 100; // 27 pt on a 16:9 slide 540 pt high
        double perLine = PerLine(session, area.Width);
        int lines = Lines(caption, perLine);
        if (lines > 2) throw new McpException($"The caption is too long: it would take more than two lines under the picture (about {(int)(2 * perLine)} Korean letters fit). Shorten it.");
        long height = (long)(letter * 1.2 * lines) + 2 * inset;

        var properties = new A.RunProperties { Language = "ko-KR", FontSize = (int)(letter / 127), Dirty = false }; // 12700 EMU a point, sz in 1/100
        properties.Append(new A.SolidFill(new A.RgbColorModelHex { Val = "FFFFFF" }));
        int slides = session.Ids.Count; // the new slide is number after + 1
        var near = Enumerable.Range(1, after).Reverse().Concat(Enumerable.Range(after + 2, slides - after - 1));
        if (near.Select(n => session.At(n, "after").Slide!.Descendants<A.RunProperties>().FirstOrDefault(r => r.GetFirstChild<A.LatinFont>() is not null)).FirstOrDefault(r => r is not null) is { } written)
            foreach (var face in written.ChildElements.Where(e => e is A.LatinFont or A.EastAsianFont)) properties.Append(face.CloneNode(true));
        var tree = slide.Slide!.CommonSlideData!.ShapeTree!;
        uint id = FreeId(slide);
        tree.Append(new P.Shape(
            new P.NonVisualShapeProperties(new P.NonVisualDrawingProperties { Id = id, Name = $"Caption {id}" }, new P.NonVisualShapeDrawingProperties { TextBox = true }, new P.ApplicationNonVisualDrawingProperties()),
            new P.ShapeProperties(
                new A.Transform2D(new A.Offset { X = area.X, Y = area.Y + area.Height - height }, new A.Extents { Cx = area.Width, Cy = height }),
                new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle },
                new A.SolidFill(new A.RgbColorModelHex(new A.Alpha { Val = 50000 }) { Val = "000000" })),
            new P.TextBody(
                new A.BodyProperties(new A.NoAutoFit()) { Wrap = A.TextWrappingValues.Square, LeftInset = (int)inset, RightInset = (int)inset, TopInset = (int)inset, BottomInset = (int)inset, Anchor = A.TextAnchoringTypeValues.Center },
                new A.ListStyle(),
                new A.Paragraph(new A.ParagraphProperties { Alignment = A.TextAlignmentTypeValues.Center, LeftMargin = 0, Indent = 0 }, new A.Run(properties, new A.Text(caption))))));
        session.Expected[(slide, id)] = [caption];
        return height + inset;
    }

    // The Korean letters of a line in a caption's box of that width, in the size AddCaption gives them: one at least, as PowerPoint puts
    // one letter in a line of a box too narrow for any.
    private static double PerLine(Session session, long width) => Math.Max(1, (width - 2 * (session.SlideSize.Height / 60)) * 0.95 / (session.SlideSize.Height * 5 / 100));

    // New words for a caption picture_slide made: no more lines than its box is high for (AddCaption's own measure; one line at least, two at most),
    // because the panel does not grow with them.
    private static void CheckCaption(Session session, IReadOnlyList<string> paragraphs, long width, long height)
    {
        long slideHeight = session.SlideSize.Height;
        double perLine = PerLine(session, width);
        int made = (height - 2 * (slideHeight / 60)) / (slideHeight * 5 / 100 * 1.2) >= 1.99 ? 2 : 1;
        if (paragraphs.SelectMany(p => p.Split('\n')).Sum(line => Lines(line, perLine)) > made)
            throw new McpException($"The caption is too long: its box was made for {(made == 1 ? "one line" : "two lines")} (about {(int)(made * perLine)} Korean letters fit). " +
                                   "Shorten it. Or: Delete the slide and make it again with picture_slide and the new caption (at most two lines).");
    }

    // How many lines a caption takes at most, without the font: a Korean letter, a capital and a wide small letter count as
    // a whole letter height, any other as 0.6 of it, and a word that does not fit goes to the next line whole.
    private static int Lines(string caption, double perLine)
    {
        // The last loop takes perLine away until nothing is left: without a real width it would never end. PerLine gives one letter at least.
        if (!(perLine >= 1)) throw new McpException("The lines of the caption cannot be measured: its box or the slide has no size a letter fits in.");
        static double Width(string word) => word.Sum(c => c >= 0x1100 || char.IsUpper(c) || "mw@%&".Contains(c) ? 1.0 : 0.6);
        int lines = 1;
        double used = 0;
        foreach (double word in caption.Split(' ').Select(Width))
        {
            if (used > 0 && used + 0.6 + word > perLine) (lines, used) = (lines + 1, 0);
            else if (used > 0) used += 0.6;
            for (used += word; used > perLine; used -= perLine) lines++; // a word longer than a line is broken
        }
        return lines;
    }

    private static void AddPicture(Session session, SlidePart part, PictureFile given, ShapeBox within, string? altText, string how = "")
    {
        var tree = part.Slide!.CommonSlideData?.ShapeTree ?? throw new McpException("The slide has no shape tree.");
        uint id = FreeId(part);
        var box = Fit(within, given.Width, given.Height);
        var picture = new P.Picture(
            new P.NonVisualPictureProperties(
                new P.NonVisualDrawingProperties { Id = id, Name = $"Picture {id}", Description = AltText(altText) },
                new P.NonVisualPictureDrawingProperties(new A.PictureLocks { NoChangeAspect = true }),
                new P.ApplicationNonVisualDrawingProperties()),
            Fill(session, part, given),
            new P.ShapeProperties(
                new A.Transform2D(new A.Offset { X = box.X, Y = box.Y }, new A.Extents { Cx = box.Width, Cy = box.Height }),
                new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle }));
        // On top of the slide's other shapes; an extension list stays the tree's last child.
        if (tree.GetFirstChild<P.ExtensionListWithModification>() is { } last) tree.InsertBefore(picture, last);
        else tree.Append(picture);
        Placed(session, part, id, given, $"{how}inserted: {Words(given)} at {Words(box)}", box);
    }

    private static void Placed(Session session, SlidePart part, uint id, PictureFile given, string change, ShapeBox box)
    {
        session.Dirty.Add(part);
        session.Removed.Remove((part, id)); // the id of a picture removed earlier in the call may be used again
        session.Pictures[(part, id)] = (JobStore.Sha(given.Bytes), box);
        session.Changes.Add((part, id, change));
    }

    private static P.BlipFill Fill(Session session, SlidePart part, PictureFile given)
    {
        var image = part.AddNewPart<ImagePart>(given.ContentType, null);
        using (var data = new MemoryStream(given.Bytes, writable: false)) image.FeedData(data);
        session.Given.Add(JobStore.Sha(given.Bytes));
        return new P.BlipFill(new A.Blip { Embed = part.GetIdOfPart(image) }, new A.Stretch(new A.FillRectangle()));
    }

    // The picture an operation names, its id and the box it is seen in.
    private static (P.Picture Picture, uint Id, ShapeBox Box) FindPicture(Session session, SlidePart part, PptxOperation op)
    {
        if (op.ShapeId is not uint id) throw new McpException($"{op.Op} needs shapeId (pptx_read gives the ids of a slide's pictures).");
        string where = $"Slide {op.Slide}, shape {id}";
        if (id == 0) throw new McpException($"{where}: a background picture is not a picture object; {op.Op} does not change it. Change it in PowerPoint (Format Background).");
        var found = part.Slide!.Descendants<P.NonVisualDrawingProperties>().Where(d => d.Id?.Value == id).ToList();
        if (found.Count == 0) throw new McpException($"{where}: there is no shape with that id on the slide (pptx_read gives the ids).");
        if (found.Count > 1) throw new McpException($"{where}: the id is used by {found.Count} shapes on the slide; the shape is not chosen.");
        if (found[0].Parent?.Parent is { } filled && PptxReader.PictureFilled(filled))
            throw new McpException($"{where}: it is a shape filled with a picture, not a picture object; {op.Op} does not change it. Change its fill in PowerPoint (Format Shape, Fill).");
        if (found[0].Parent?.Parent is not P.Picture picture || picture.Ancestors<P.GraphicFrame>().Any())
            throw new McpException($"{where}: it is not a picture; only pictures are changed by {op.Op}.");
        if (picture.Ancestors<AlternateContent>().Any()) throw new McpException($"{where}: the picture is written twice for different PowerPoint versions (mc:AlternateContent); it is not changed.");
        if (IsMedia(picture)) throw new McpException($"{where}: it is a sound or video, not a picture; it is not changed.");
        if (picture.Ancestors<P.GroupShape>().Any()) throw new McpException($"{where}: the picture is in a group; it is not changed. Ungroup it in PowerPoint first.");
        if (PptxReader.Place(picture, part).Box is not { Width: > 0, Height: > 0 } box) throw new McpException($"{where}: the picture has no place and size written; it is not changed.");
        return (picture, id, box);
    }

    internal static bool IsMedia(P.Picture picture) =>
        picture.NonVisualPictureProperties?.ApplicationNonVisualDrawingProperties?.Descendants().Any(e => MediaElements.Contains(e.LocalName)) == true;

    private static A.Transform2D Frame(P.Picture picture)
    {
        var properties = picture.ShapeProperties ??= new P.ShapeProperties();
        return properties.Transform2D ??= new A.Transform2D();
    }

    // The file stores the box before the turn: for a picture turned by about a quarter, width and height change places.
    private static void SetBox(A.Transform2D frame, ShapeBox seen)
    {
        var box = PptxReader.Turned(frame.Rotation?.Value) ? PptxReader.Swap(seen) : seen;
        frame.Offset = new A.Offset { X = box.X, Y = box.Y };
        frame.Extents = new A.Extents { Cx = box.Width, Cy = box.Height };
    }

    private static ShapeBox Fit(ShapeBox box, double width, double height)
    {
        double scale = Math.Min(box.Width / width, box.Height / height);
        long w = Math.Clamp((long)Math.Round(width * scale), 1, box.Width), h = Math.Clamp((long)Math.Round(height * scale), 1, box.Height);
        return new(box.X + (box.Width - w) / 2, box.Y + (box.Height - h) / 2, w, h);
    }

    private static ShapeBox OnSlide(Session session, ShapeBox box)
    {
        var (width, height) = session.SlideSize;
        if (box.Width <= 0 || box.Height <= 0 || box.X < 0 || box.Y < 0 || box.Width > width - box.X || box.Height > height - box.Y)
            throw new McpException($"The box ({Words(box)}) is not on the slide; the slide is {width} x {height} EMU (360000 EMU = 1 cm) and a box has x, y, width and height.");
        return box;
    }

    // The slide with a margin of 5% of its height, less what a caption takes at the bottom.
    private static ShapeBox Within(Session session, long below)
    {
        var (width, height) = session.SlideSize;
        long margin = height / 20;
        if (width <= 2 * margin || height <= 2 * margin + below)
            throw new McpException($"The slide ({width} x {height} EMU) has no room for {(below > 0 ? "a picture above the caption" : "a picture")} inside its margins.");
        return new(margin, margin, width - 2 * margin, height - 2 * margin - below);
    }

    // The lowest free shape id: no shape has it, and no animation still names it (an animation of a shape long gone).
    private static uint FreeId(SlidePart part)
    {
        var used = part.Slide!.Descendants().SelectMany(e => e.GetAttributes()).Where(a => a.LocalName is "id" or "spid" && a.NamespaceUri.Length == 0)
            .Select(a => a.Value).ToHashSet();
        uint id = 2;
        while (used.Contains(id.ToString())) id++;
        return id;
    }

    private static IEnumerable<string> RelationshipIdsIn(OpenXmlElement element) =>
        element.Descendants().Prepend(element).SelectMany(e => e.GetAttributes()).Where(a => a.NamespaceUri == RelationshipIds).Select(a => a.Value).OfType<string>();

    // Relationships the slide's XML no longer names go; a part goes with its last relationship, one another slide uses stays.
    private static void Release(Session session, SlidePart part, string[] ids)
    {
        foreach (string id in ids.Except(RelationshipIdsIn(part.Slide!)).Distinct())
        {
            if (part.TryGetPartById(id, out var target))
            {
                session.MayGo.Add(Entry(target.Uri));
                part.DeletePart(id);
            }
            else if (part.HyperlinkRelationships.Any(r => r.Id == id) || part.ExternalRelationships.Any(r => r.Id == id)) part.DeleteReferenceRelationship(id);
        }
    }

    private static string? Words(string? text, string field)
    {
        if (text is null) return null;
        try { XmlConvert.VerifyXmlChars(text); }
        catch (XmlException) { throw new McpException($"{field} holds a control character a slide cannot hold."); }
        return text.ReplaceLineEndings("\n");
    }

    // Null, not "": an empty descr would be written.
    private static StringValue? AltText(string? text) => Words(text, "altText") is { Length: > 0 } words ? new StringValue(words) : null;

    private static string Words(ShapeBox box) => $"x {box.X}, y {box.Y}, width {box.Width}, height {box.Height} EMU";

    private static string Words(PictureFile given) => $"{given.Name} ({given.Width} x {given.Height} pixels{(given.Note is { } note ? ", " + note : "")})";

    private static string Now(SlidePart part, P.Picture picture, ShapeBox box) =>
        $"{(picture.BlipFill?.Blip?.Embed?.Value is { } id && part.TryGetPartById(id, out var image) ? Path.GetFileName(image.Uri.OriginalString) : "a linked picture")}"
        + $"{(picture.BlipFill?.SourceRectangle is { HasAttributes: true } ? " (cropped)" : "")} at {Words(box)}";

    // Every shape a picture operation placed, moved or removed, in the saved file: one shape with that id, at its box, with
    // the picture given.
    private static void CheckPictures(string edited, IReadOnlyList<ExpectedPicture> expected, Action<string> fail)
    {
        if (expected.Count == 0) return;
        using var stream = DataRoot.OpenShared(edited);
        using var document = PresentationDocument.Open(stream, false);
        var session = new Session(document.PresentationPart!);
        foreach (var (slide, id, gone, sha, box) in expected)
        {
            var part = session.At(slide);
            var shapes = part.Slide!.Descendants<P.NonVisualDrawingProperties>().Where(d => d.Id?.Value == id).ToList();
            if (gone && shapes.Any(s => s.Parent?.Parent is P.Picture)) fail($"slide {slide} still has the removed picture {id}");
            if (gone) continue;
            if (shapes.Count != 1 || shapes[0].Parent?.Parent is not P.Picture picture) { fail($"slide {slide} has not exactly one picture {id}"); continue; }
            if (PptxReader.Place(picture, part).Box != box) fail($"slide {slide} picture {id} is not at its place");
            if (sha is null) continue;
            if (picture.BlipFill?.Blip?.Embed?.Value is not { } embed || !part.TryGetPartById(embed, out var image)) { fail($"slide {slide} picture {id} has no picture part"); continue; }
            using var data = image.GetStream(FileMode.Open, FileAccess.Read);
            if (Convert.ToHexString(SHA256.HashData(data)) != sha) fail($"slide {slide} picture {id} is not the picture given");
        }
    }

    // The parts that are not XML (pictures, sound, video, fonts, embedded files): what was there is byte for byte as it was,
    // or gone when an operation let it go; what is new is a picture given.
    private static void CheckBinaries(string original, string edited,IReadOnlySet<string> given, IReadOnlySet<string>? mayGo, Action<string> fail)
    {
        var before = Binaries(original);
        var after = Binaries(edited);
        foreach (var (name, sha) in before)
        {
            if (!after.TryGetValue(name, out var now)) { if (mayGo is not null && !mayGo.Contains(name)) fail($"{name} is gone"); }
            else if (now != sha) fail($"{name} changed");
        }
        foreach (var (name, sha) in after)
            if (!before.ContainsKey(name) && !given.Contains(sha)) fail($"{name} is new and is not a picture given");
    }

    private static Dictionary<string, string> Binaries(string package)
    {
        using var zip = Zip(package);
        var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries.Where(e => !IsXml(e.FullName) && !e.FullName.EndsWith('/')))
        {
            using var stream = entry.Open();
            hashes[entry.FullName] = Convert.ToHexString(SHA256.HashData(stream));
        }
        return hashes;
    }

    /// <summary>What does not hold together in a package: a relationship inside the file whose target is not there, a part
    /// without a content type. Empty for a sound one. Internal: tests check decks with it too.</summary>
    internal static HashSet<string> LooseEnds(string package)
    {
        var problems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var zip = Zip(package);
        var names = zip.Entries.Select(e => Uri.UnescapeDataString(e.FullName)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var types = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries.Where(e => e.FullName == "[Content_Types].xml" || e.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase)))
        {
            using var stream = entry.Open();
            using var reader = XmlReader.Create(new MemoryStream(DataRoot.ReadCapped(stream, entry.FullName)), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            // ppt/slides/_rels/slide1.xml.rels: targets are relative to ppt/slides/.
            var folder = new Uri(new Uri("http://package/"), entry.FullName.Replace("_rels/", "", StringComparison.OrdinalIgnoreCase));
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element) continue;
                if (reader.LocalName == "Default") types.Add("." + reader.GetAttribute("Extension"));
                else if (reader.LocalName == "Override") types.Add(Uri.UnescapeDataString(reader.GetAttribute("PartName")?.TrimStart('/') ?? ""));
                else if (reader.LocalName == "Relationship" && reader.GetAttribute("TargetMode") != "External" && reader.GetAttribute("Target") is { } target
                         && !target.StartsWith('#') && Uri.TryCreate(folder, target, out var to) && !names.Contains(Uri.UnescapeDataString(to.AbsolutePath.TrimStart('/'))))
                    problems.Add($"{entry.FullName} points to {target}, which is not in the file");
            }
        }
        foreach (string name in names.Where(n => n != "[Content_Types].xml" && !n.EndsWith('/') && !types.Contains(n) && !types.Contains(Path.GetExtension(n))))
            problems.Add($"{name} has no content type");
        return problems;
    }
}

/// <summary>A picture as the saved deck must have it: Gone when it was removed; Sha256 null when only its place changed.</summary>
internal sealed record ExpectedPicture(int Slide, uint ShapeId, bool Gone, string? Sha256, ShapeBox? Box);
