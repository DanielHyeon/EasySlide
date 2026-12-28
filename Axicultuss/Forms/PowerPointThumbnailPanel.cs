using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using OfficeLib;

namespace Axicultus;

internal sealed class PowerPointThumbnailPanel : FlowLayoutPanel
{
    private int selectedSlide;
    private string imagePrefix;
    private int renderedWidth;
    private ToolTip displayToolTip;
    // The slide size of a deck, read once for its prefix (read again while no picture could be read).
    private string sizedPrefix;
    private Size deckSlideSize;

    internal int SelectedSlide => selectedSlide;

    internal ImageCanvas SlideAt(int index) => (ImageCanvas)Controls[index];

    internal void ResetSelection() => selectedSlide = 0;

    internal void SetSlideCount(int count, ToolTip toolTip, Func<int, ImageCanvas> createCanvas)
    {
        count = Math.Max(0, count);
        ResetSelection();
        SuspendLayout();
        try
        {
            while (Controls.Count > count)
            {
                var removed = SlideAt(Controls.Count - 1);
                toolTip.SetToolTip(removed, null);
                removed.Dispose();
            }
            while (Controls.Count < count)
                Controls.Add(createCanvas(Controls.Count));
        }
        finally
        {
            ResumeLayout();
        }
    }

    internal void Display(string prefix, int requestedSlide, ToolTip toolTip)
    {
        int count = Controls.Count;
        if (count == 0)
            return;

        displayToolTip = toolTip;
        int current = requestedSlide < 0 ? count : Math.Clamp(requestedSlide, 1, count);
        int width = FittedWidth();
        int height = width * 3 / 4;
        void Render(int number)
        {
            string path = SlideImageManifest.ImagePath(prefix, number);
            SlideAt(number - 1).BuildImageThumbnail(number - 1, width, height, path, current, BackColor, toolTip, true);
        }

        int previous = selectedSlide;
        bool rebuild = previous == 0 || imagePrefix != prefix || renderedWidth != width;
        // Committed before the layout below: a scroll bar it toggles can resize the panel and re-enter through OnSizeChanged.
        selectedSlide = current;
        imagePrefix = prefix;
        renderedWidth = width;
        if (rebuild)
        {
            // The thumbnails get the deck's slide height before their pictures load, so the rows (and the scroll
            // to the current slide) do not move when the pictures paint. Until a picture of the deck has been
            // exported, they keep the 4:3 placeholder and size themselves as their pictures load.
            if (sizedPrefix != prefix || deckSlideSize.IsEmpty)
            {
                sizedPrefix = prefix;
                deckSlideSize = DeckSlideSize(prefix, current, count);
            }
            if (!deckSlideSize.IsEmpty)
                height = ImageCanvas.PowerPointThumbnailHeight(width, deckSlideSize);
            SuspendLayout();
            try
            {
                for (int slide = 1; slide <= count; slide++)
                    Render(slide);
            }
            finally
            {
                ResumeLayout();
            }
        }
        else if (previous != current)
        {
            SlideAt(previous - 1).UpdateSlideSelection(current);
            SlideAt(current - 1).UpdateSlideSelection(current);
        }
        ScrollControlIntoView(SlideAt(current - 1));
    }

    /// <summary>The picture of a slide has just been made (a138): the first one gives all thumbnails the deck's height.</summary>
    internal void ShowMade(int slide)
    {
        if (selectedSlide == 0 || slide > Controls.Count)
            return;
        if (deckSlideSize.IsEmpty)
        {
            int current = selectedSlide;
            ResetSelection();
            Display(imagePrefix, current, displayToolTip);
            return;
        }
        SlideAt(slide - 1).BuildImageThumbnail(slide - 1, renderedWidth, ImageCanvas.PowerPointThumbnailHeight(renderedWidth, deckSlideSize),
            SlideImageManifest.ImagePath(imagePrefix, slide), selectedSlide, BackColor, displayToolTip, true);
    }

    // Thumbnail width for three per row: the vertical scroll bar's place is always kept (the rows do not change when it
    // comes or goes), then the panel's padding and three thumbnails' margins.
    internal static int ThumbnailWidth(int innerWidth, int scrollBarWidth, int padding, int margins) =>
        Math.Max(1, (innerWidth - scrollBarWidth - padding - 3 * margins) / 3);

    private int FittedWidth()
    {
        int scrollBar = SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi);
        // Without a handle AutoScroll can mark the bar shown while the client width still includes it.
        int inner = ClientSize.Width + (IsHandleCreated && VerticalScroll.Visible ? scrollBar : 0);
        return ThumbnailWidth(inner, scrollBar, Padding.Horizontal, Controls.Count > 0 ? Controls[0].Margin.Horizontal : 0);
    }

    // The panel refits its thumbnails itself when its width changes (a hidden column skips its Resize handler), only
    // while it shows; a size reached while hidden is fitted when it shows again. The refit runs before the base handler,
    // so the layout that the new size starts (and the scroll bars it sets) already has the new thumbnail widths.
    protected override void OnSizeChanged(EventArgs e)
    {
        Refit();
        base.OnSizeChanged(e);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        Refit();
        base.OnVisibleChanged(e);
    }

    private void Refit()
    {
        if (Visible && selectedSlide > 0 && imagePrefix != null && displayToolTip != null && selectedSlide <= Controls.Count
            && FittedWidth() != renderedWidth)
            Display(imagePrefix, selectedSlide, displayToolTip);
    }

    // The slide size of a deck, from the header of one of its exported slide pictures (all are exported at the
    // deck's slide size); empty when none is readable.
    internal static Size DeckSlideSize(string prefix, int current, int count)
    {
        foreach (int number in new[] { current, 1, count }.Distinct())
        {
            string path = SlideImageManifest.ImagePath(prefix, number);
            if (!File.Exists(path))
                continue;
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: false);
                if (image.Width > 0 && image.Height > 0)
                    return image.Size;
            }
            catch (Exception)
            {
                // Still being written, locked or unreadable (GDI+ reports a half-written JPG in several ways):
                // try another slide.
            }
        }
        return Size.Empty;
    }
}
