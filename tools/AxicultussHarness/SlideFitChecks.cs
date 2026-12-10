// a066: no slide text runs off the slide. With AutoTextOverflow on (the default since a066) one long source line is a screen
// of its own, and it was drawn at a size whose wrapped lines did not fit: cut at the bottom, and with the text centred also at
// the top (the heading). Each slide of each order row is drawn in the preview, the drawn text layer is read, and its text
// may not touch the top or bottom edge of the slide; the first rows also go through the output. Again with "largest font".
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;

namespace Harness;

internal static partial class Program
{
    // The rows that hold text in the middle half of the slide's width (the heading, the footer and the slide numbers sit at
    // the sides), as the first and the last; -1 when there is none.
    private static (int Top, int Bottom, int Height) TextRows(Image? image)
    {
        if (image is not Bitmap bitmap) return (-1, -1, 0);
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int top = -1, bottom = -1, from = bitmap.Width / 4, to = bitmap.Width * 3 / 4;
            var row = new byte[data.Stride];
            for (int y = 0; y < bitmap.Height; y++)
            {
                System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, data.Stride);
                for (int x = from; x < to; x++)
                {
                    if (row[x * 4 + 3] > 32)
                    {
                        if (top < 0) top = y;
                        bottom = y;
                        break;
                    }
                }
            }
            return (top, bottom, bitmap.Height);
        }
        finally { bitmap.UnlockBits(data); }
    }

    private static async Task SlideFitChecks(FrmMain form, ListView list, Action<bool, string> Ok, Action<int> Pick)
    {
        Step("liveview slides fit");
        var preview = Field<ImageTransitionControl>(form, "PreviewScreen")!;
        var output = Field<ImageTransitionControl>(form, "OutputScreen")!;
        bool largestBefore = Gf.TextLayout.UseLargestFontSize;
        int selectedBefore = Gf.GetSelectedIndex(list), outputRowBefore = Gf.OutputItem.CurItemNo - 1;
        try
        {
            foreach (bool largest in new[] { largestBefore, !largestBefore })
            {
                Gf.TextLayout.UseLargestFontSize = largest;
                var cut = new List<string>();
                int slides = 0, rows = Math.Min(list.Items.Count, 8);
                string tightest = "";
                int margin = int.MaxValue;
                void Read(ImageTransitionControl screen, SongSettings item, string where)
                {
                    var (top, bottom, height) = TextRows(screen.NewTextImage);
                    slides++;
                    if (top < 0) return;
                    if (top <= 1 || bottom >= height - 2) cut.Add($"{where} {item.Title} {item.CurSlide}/{item.TotalSlides} (text rows {top}-{bottom} of {height})");
                    int room = Math.Min(top, height - 1 - bottom);
                    if (room < margin) { margin = room; tightest = $"{where} {item.Title} {item.CurSlide}: {top}-{bottom} of {height}"; }
                }
                async Task Walk(ImageTransitionControl screen, SongSettings item, string where)
                {
                    form.MoveToSlide(item, KeyDirection.FirstOne);
                    await Settle(250);
                    Read(screen, item, where);
                    for (int s = 2; s <= Math.Min(item.TotalSlides, 24); s++)
                    {
                        form.MoveToSlide(item, KeyDirection.NextOne);
                        await Settle(120);
                        Read(screen, item, where);
                    }
                }
                for (int row = 0; row < rows; row++)
                {
                    Pick(row);
                    await Settle(SystemInformation.DoubleClickTime + 300);
                    await Walk(preview, Gf.PreviewItem, "preview");
                    if (row < 2)
                    {
                        form.CopyPreviewToOutput();
                        await Settle(500);
                        await Walk(output, Gf.OutputItem, "output");
                    }
                }
                Ok(cut.Count == 0 && slides > rows,
                    $"largest font {largest}: no slide text cut at the top or bottom in {slides} slide(s) of {rows} row(s) in the preview and the output " +
                    $"(tightest: {tightest}){(cut.Count > 0 ? "; CUT: " + string.Join("; ", cut) : "")}");
            }
        }
        finally
        {
            Gf.TextLayout.UseLargestFontSize = largestBefore;
            // The output and the selected row as they were.
            if (outputRowBefore >= 0 && outputRowBefore < list.Items.Count)
            {
                Pick(outputRowBefore);
                await Settle(SystemInformation.DoubleClickTime + 300);
                form.CopyPreviewToOutput();
                await Settle(500);
            }
            Pick(Math.Max(0, selectedBefore));
            await Settle(SystemInformation.DoubleClickTime + 300);
        }
    }
}
