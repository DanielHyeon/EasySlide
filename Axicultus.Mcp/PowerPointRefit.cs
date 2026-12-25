using DocumentFormat.OpenXml.Packaging;
using A = DocumentFormat.OpenXml.Drawing;
using P = DocumentFormat.OpenXml.Presentation;

namespace Axicultus.Mcp;

/// <summary>
/// The refit through PowerPoint (task 2.7). PowerPoint opens a second temp copy of the edited deck, is told the box's
/// fit again (TextFrame2.AutoSize set to its own value, which marks it changed), saves that copy and closes it; the values
/// it wrote are read from the saved XML. The deck being edited is never opened by PowerPoint.
/// Measured on the sermon deck (a089 task 2.7): a presentation without a window recomputes "resize shape to fit text" but
/// never "shrink text on overflow" (not even when the text is set through PowerPoint's own object model), so a deck with
/// such a box is opened with a window, minimized at once. The work runs on the server's private desktop
/// (<see cref="PowerPointHost.Do"/>); each fit says which PowerPoint computed it.
/// </summary>
public sealed class PowerPointRefit(PowerPointHost host) : IShrinkRefit
{
    public IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes)
    {
        string saved = Path.Combine(Path.GetDirectoryName(deckCopy)!, "refit-" + Path.GetFileName(deckCopy));
        File.Copy(deckCopy, saved);
        PowerPointJobResult done;
        string way;
        try { (done, way) = host.Do(new PowerPointJob("refit", saved, [.. shapes])); }
        catch (PowerPointRefusedException ex) { throw new ShrinkRefitException(ex.Message); }
        var overflowing = (done.Overflowing ?? []).Select(t => (t.Slide, t.ShapeId)).ToHashSet();
        return [.. Noted(Read(saved, shapes), overflowing).Select(fit => fit with { PowerPoint = way })];
    }

    /// <summary>PowerPoint's part, in the helper or in the server: opens the copy, tells each box its fit again, waits for the
    /// shrink, saves; the shrink boxes still overflowing then.</summary>
    internal static List<ShrinkTarget> Work(dynamic app, PowerPointHost.Session session, string saved, IReadOnlyList<ShrinkTarget> shapes)
    {
        bool window = shapes.Any(s => s.Autofit == "normAutofit");
        dynamic presentation = PowerPointHost.Open(app, session, saved, readOnly: false, withWindow: window);
        dynamic slides = session.Hold(presentation.Slides);
        var shrinking = new List<(ShrinkTarget Target, dynamic Shape)>();
        foreach (var target in shapes)
        {
            dynamic shape = FindShape(session, slides, target);
            dynamic frame = session.Hold(shape.TextFrame2);
            int autoSize = frame.AutoSize;
            frame.AutoSize = autoSize;
            if (target.Autofit == "normAutofit") shrinking.Add((target, shape));
        }
        // The shrink is applied in PowerPoint's idle time (one test run in five saved it unapplied): wait until no
        // shrinking box overflows, at most ShrinkWait (text that overflows even at the smallest shrink waits it out).
        var waited = System.Diagnostics.Stopwatch.StartNew();
        while (shrinking.Any(s => Overflows(session, s.Shape)) && waited.Elapsed < ShrinkWait) Thread.Sleep(100);
        var overflowing = new List<ShrinkTarget>();
        foreach (var (target, shape) in shrinking)
            if (Overflows(session, shape)) overflowing.Add(target);
        session.RefuseIfOnAir();
        presentation.Save();
        return overflowing;
    }

    internal const string OverflowNote = "The text still overflows this box after PowerPoint had 3 seconds to shrink it, and PowerPoint saved no shrink for it: " +
                                         "look at the slide with pptx_render.";

    /// <summary>A shrink-on-overflow box whose text still overflowed when the copy was saved, while PowerPoint saved no shrink
    /// for it, gets <see cref="OverflowNote"/> (a box PowerPoint shrank as far as it goes keeps its values and no note).</summary>
    internal static IReadOnlyList<ShrinkFit> Noted(IReadOnlyList<ShrinkFit> fits, IReadOnlySet<(int Slide, uint ShapeId)> overflowing) =>
        [.. fits.Select(fit => fit is { Box: null, FontScale: null, LineSpaceReduction: null } && overflowing.Contains((fit.Slide, fit.ShapeId))
            ? fit with { Note = OverflowNote }
            : fit)];

    private static readonly TimeSpan ShrinkWait = TimeSpan.FromSeconds(3);

    // The text is taller than the room inside the box's margins (1 pt slack for rounding).
    private static bool Overflows(PowerPointHost.Session session, dynamic shape)
    {
        dynamic frame = session.Hold(shape.TextFrame2);
        float text = session.Hold(frame.TextRange).BoundHeight;
        return text > (float)shape.Height - (float)frame.MarginTop - (float)frame.MarginBottom + 1;
    }

    // A box inside a group too, as the editor and the reader find it.
    private static dynamic FindShape(PowerPointHost.Session session, dynamic slides, ShrinkTarget target)
    {
        dynamic slide = session.Hold(slides.Item(target.Slide));
        foreach (dynamic shape in PowerPointHost.AllShapes(session, session.Hold(slide.Shapes)))
            if ((uint)(int)shape.Id == target.ShapeId) return shape;
        throw new PowerPointRefusedException($"PowerPoint does not see shape {target.ShapeId} on slide {target.Slide}.");
    }

    /// <summary>The fit PowerPoint saved for each target: normAutofit's fontScale and lnSpcReduction (absent = 100% and 0),
    /// or the shape's position and size for spAutoFit.</summary>
    internal static IReadOnlyList<ShrinkFit> Read(string saved, IReadOnlyList<ShrinkTarget> shapes)
    {
        using var stream = DataRoot.OpenShared(saved);
        using var document = PresentationDocument.Open(stream, false);
        var presentation = document.PresentationPart!;
        var ids = presentation.Presentation!.SlideIdList!.Elements<P.SlideId>().ToList();
        var fits = new List<ShrinkFit>();
        foreach (var target in shapes)
        {
            if (target.Slide < 1 || target.Slide > ids.Count) throw new ShrinkRefitException($"PowerPoint saved {ids.Count} slides; slide {target.Slide} is missing");
            var part = (SlidePart)presentation.GetPartById(ids[target.Slide - 1].RelationshipId!.Value!);
            var shape = part.Slide!.Descendants<P.Shape>().FirstOrDefault(s => s.NonVisualShapeProperties?.NonVisualDrawingProperties?.Id?.Value == target.ShapeId)
                ?? throw new ShrinkRefitException($"PowerPoint saved slide {target.Slide} without shape {target.ShapeId}");
            if (target.Autofit == "spAutoFit")
            {
                var transform = shape.ShapeProperties?.Transform2D;
                if (transform?.Offset is not { X: not null, Y: not null } offset || transform.Extents is not { Cx: not null, Cy: not null } extents)
                    throw new ShrinkRefitException($"PowerPoint saved no size for slide {target.Slide} shape {target.ShapeId}");
                fits.Add(new(target.Slide, target.ShapeId, null, null, new ShapeBox(offset.X!.Value, offset.Y!.Value, extents.Cx!.Value, extents.Cy!.Value)));
            }
            else
            {
                var fit = shape.TextBody?.BodyProperties?.GetFirstChild<A.NormalAutoFit>();
                fits.Add(new(target.Slide, target.ShapeId, fit?.FontScale?.Value, fit?.LineSpaceReduction?.Value));
            }
        }
        return fits;
    }
}
