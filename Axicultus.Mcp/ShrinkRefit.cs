namespace Axicultus.Mcp;

/// <summary>A text box whose text an edit changed and whose fit PowerPoint computes: slide number and shape id in the
/// edited copy, and Autofit: "normAutofit" (shrink text on overflow: new fontScale and lnSpcReduction) or "spAutoFit"
/// (resize shape to fit text: new position and size).</summary>
public sealed record ShrinkTarget(int Slide, uint ShapeId, string Autofit);

/// <summary>The shape's position and size in EMU, as PowerPoint places it after fitting the text.</summary>
public sealed record ShapeBox(long X, long Y, long Width, long Height);

/// <summary>What PowerPoint computed for a box. normAutofit: fontScale and lnSpcReduction in thousandths of a percent,
/// null for none (the text fits at 100%); Box null. spAutoFit: Box, the shrink values null. Note: set when the text still
/// overflowed the box and PowerPoint saved no shrink for it. PowerPoint: which PowerPoint computed it (the server's own on a
/// private desktop, or the normal desktop and why).</summary>
public sealed record ShrinkFit(int Slide, uint ShapeId, int? FontScale, int? LineSpaceReduction, ShapeBox? Box = null, string? Note = null, string? PowerPoint = null);

/// <summary>Thrown when the fit of a box cannot be computed; the whole edit is then refused.</summary>
public sealed class ShrinkRefitException(string message) : Exception(message);

/// <summary>
/// The seam where PowerPoint recomputes a text box's fit after its text changed (design.md "맞춤 다시 계산의 이음매"):
/// "shrink text on overflow" and "resize shape to fit text". pptx_edit calls it with a copy of the edited deck whose stale
/// fontScale and lnSpcReduction are already cleared from those boxes, and writes the values it returns into its own
/// copy: the implementation never saves the deck. It throws <see cref="ShrinkRefitException"/> when it cannot compute them
/// (no PowerPoint, a slide show running, on air).
/// </summary>
public interface IShrinkRefit
{
    IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes);
}

/// <summary>Until the PowerPoint implementation exists (task 2.7): an edit of a box that fits itself to its text is refused.</summary>
public sealed class ShrinkRefitUnavailable : IShrinkRefit
{
    public IReadOnlyList<ShrinkFit> Refit(string deckCopy, IReadOnlyList<ShrinkTarget> shapes) =>
        throw new ShrinkRefitException("PowerPoint refit is not available yet");
}
