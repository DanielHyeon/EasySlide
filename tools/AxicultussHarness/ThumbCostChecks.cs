// a074: the cost of one Axicultuss next-slide thumbnail. Each way NextSlideThumbnail may skip work is switched on alone (and
// together) and the long chapter filled again, its times and its thumbnails' difference to the old way's logged; the
// output pictures (the preview's and the output screen's) are kept as PNG references in logs\a074-reference on the first
// run and compared pixel for pixel on the next (the output must not change); and the thumbnails are compared with the
// output's picture and the old way's on other backgrounds (solid, pattern, picture) and with shadow, outline and chords.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;

namespace Harness;

internal static partial class Program
{
    // a074: the strip's pictures are saved for the cache after its fill: the fill waited for, then those saves.
    private static async Task<bool> NextSlidesFilled(FrmMain form, int milliseconds) =>
        await Until(() => form.NextSlidesFillTime != null, milliseconds) && await Until(() => Field<IList>(form, "_unsavedNextSlides")!.Count == 0, 30_000);

    private static string ReferenceDir => Path.Combine(Path.GetDirectoryName(_logPath)!, "a074-reference");

    // The next slides drawn again from nothing with these ways (the cache emptied; its files stay in the run's temp folder).
    private static async Task<string[]?> RefillNextSlides(FrmMain form, NextSlideWays ways)
    {
        NextSlideThumbnail.Ways = ways;
        Field<IList>(form, "_nextSlidesCache")!.Clear();
        typeof(FrmMain).GetField("_nextSlidesKey", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, null);
        Call(form, "RefreshNextSlides");
        if (!await NextSlidesFilled(form, 60_000)) return null;
        return [.. Field<FlowLayoutPanel>(form, "_nextSlides")!.Controls.OfType<ImageCanvas>().Select(c => c.FileName)];
    }

    // The mean difference per colour (0-255) of two pictures of one size (255 when the sizes differ).
    private static double MeanDifference(Bitmap a, Bitmap b)
    {
        if (a.Size != b.Size) return 255;
        var rect = new Rectangle(Point.Empty, a.Size);
        var da = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        var db = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var ra = new byte[da.Stride];
            var rb = new byte[db.Stride];
            long sum = 0;
            for (int y = 0; y < a.Height; y++)
            {
                Marshal.Copy(da.Scan0 + y * da.Stride, ra, 0, ra.Length);
                Marshal.Copy(db.Scan0 + y * db.Stride, rb, 0, rb.Length);
                for (int i = 0; i < 3 * a.Width; i++) sum += Math.Abs(ra[i] - rb[i]);
            }
            return (double)sum / (3L * a.Width * a.Height);
        }
        finally
        {
            a.UnlockBits(da);
            b.UnlockBits(db);
        }
    }

    // Two fills' thumbnails compared at up to 12 slides spread over the item: the mean of their differences and the largest.
    private static (double Mean, double Most) Differences(string[] before, string[] after)
    {
        if (before.Length != after.Length || before.Length == 0) return (255, 255);
        var at = Enumerable.Range(0, Math.Min(12, before.Length)).Select(n => n * (before.Length - 1) / Math.Max(1, Math.Min(12, before.Length) - 1)).Distinct().ToList();
        var each = at.Select(i =>
        {
            using var a = new Bitmap(before[i]);
            using var b = new Bitmap(after[i]);
            return MeanDifference(a, b);
        }).ToList();
        return (each.Average(), each.Max());
    }

    // The output picture against its reference: saved when there is none (null), else the count of pixels not the same.
    private static long? OutputAgainstReference(string name, Image picture)
    {
        Directory.CreateDirectory(ReferenceDir);
        string path = Path.Combine(ReferenceDir, $"{name}-{picture.Width}x{picture.Height}.png");
        using var now = new Bitmap(picture); // (32-bit ARGB, as the PNG reads back)
        if (!File.Exists(path))
        {
            now.Save(path, ImageFormat.Png);
            Log("LIVEVIEW", $"NOTE a074 reference saved: {path} ({picture.Width}x{picture.Height})");
            return null;
        }
        using var stored = new Bitmap(path);
        if (stored.Size != now.Size) return (long)now.Width * now.Height;
        var rect = new Rectangle(Point.Empty, now.Size);
        var ds = stored.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var dn = now.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var rs = new int[now.Width];
            var rn = new int[now.Width];
            long differ = 0;
            for (int y = 0; y < now.Height; y++)
            {
                Marshal.Copy(ds.Scan0 + y * ds.Stride, rs, 0, rs.Length);
                Marshal.Copy(dn.Scan0 + y * dn.Stride, rn, 0, rn.Length);
                for (int x = 0; x < rs.Length; x++) if (rs[x] != rn[x]) differ++;
            }
            return differ;
        }
        finally
        {
            stored.UnlockBits(ds);
            now.UnlockBits(dn);
        }
    }

    private static string Same(long? differ) => differ switch { null => "reference saved", 0 => "the same", _ => $"{differ} pixels differ" };

    // The long chapter (in the preview, its thumbnails filled) filled again with each way alone and together.
    private static async Task ThumbWaysMatrix(FrmMain form)
    {
        var kept = NextSlideThumbnail.Ways;
        string[]? old = null;
        try
        {
            NextSlideWays[] all = [NextSlideWays.None, NextSlideWays.None, NextSlideWays.BackgroundOnce, NextSlideWays.InkOnly, NextSlideWays.Premultiplied,
                NextSlideWays.BackgroundOnce | NextSlideWays.InkOnly, NextSlideWays.InkOnly | NextSlideWays.ClearInkOnly, NextSlideWays.All, NextSlideWays.Kept];
            foreach (var ways in all)
            {
                await Settle(500);
                var paths = await RefillNextSlides(form, ways);
                if (paths == null)
                {
                    Log("LIVEVIEW", $"NOTE a074 ways {ways}: not filled in 60 s");
                    continue;
                }
                string difference = old == null ? "(the old way's thumbnails)" : $"{Differences(old, paths).Mean:0.00} mean, {Differences(old, paths).Most:0.00} most";
                old ??= paths;
                Log("LIVEVIEW", $"NOTE a074 ways {ways}: '{Gf.PreviewItem.Title}' {paths.Length} slides filled in {form.NextSlidesFillTime?.TotalMilliseconds:0} ms, " +
                    $"the longest slide {form.NextSlidesLongestDraw.TotalMilliseconds:0} ms: {form.NextSlidesTimes.Describe(form.NextSlidesFillTime)}; difference to the old way {difference}");
            }
        }
        finally { NextSlideThumbnail.Ways = kept; }
        await Settle(500);
        await RefillNextSlides(form, kept);
    }

    // a074 3.1, 3.2: the output pictures unchanged (against the references), and the thumbnails the output's picture shrunk
    // on other backgrounds and with shadow, outline and chords: against the output's picture (6 at most, as before) and
    // against the old way's thumbnails.
    private static async Task ThumbPictureChecks(FrmMain form, Action<bool, string> Ok, Action<int> Pick, int click)
    {
        Step("liveview next slides pictures");
        Pick(1);
        await Settle(click);
        Call(form, "RefreshLiveView");
        await NextSlidesFilled(form, 60_000);
        var output = Field<ImageTransitionControl>(form, "OutputScreen")!;
        var preview = Field<ImageTransitionControl>(form, "PreviewScreen")!;
        var results = new List<string>();
        bool pass = true;
        if (output.NewCombinedImage is Image shown)
        {
            long? differ = OutputAgainstReference($"output-{Gf.OutputItem.Type}{Gf.OutputItem.ItemID}-{Gf.OutputItem.CurSlide}", shown);
            pass &= differ is null or 0;
            results.Add($"output screen {Gf.OutputItem.Type}{Gf.OutputItem.ItemID} slide {Gf.OutputItem.CurSlide}: {Same(differ)}");
        }

        var item = Gf.PreviewItem;
        var list = Gf.ListFormat;
        var kept = NextSlideThumbnail.Ways;
        string image = Directory.Exists(Gf.Paths.ImagesDir)
            ? Directory.EnumerateFiles(Gf.Paths.ImagesDir, "*.*", SearchOption.AllDirectories).FirstOrDefault(f => f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) ?? ""
            : "";
        // Saved to put back: the background of the list's format and of the item's own, the toggles, the slide.
        var listBack = (list.BackgroundPicture, list.BackgroundMode, list.ShowScreenStyle, Colour0: list.ShowScreenColour[0], Colour1: list.ShowScreenColour[1]);
        var itemBack = (item.Format.BackgroundPicture, item.Format.BackgroundMode, item.Format.ShowScreenStyle, Colour0: item.Format.ShowScreenColour[0], Colour1: item.Format.ShowScreenColour[1]);
        var toggles = (Gf.Show.ShadowToggled, Gf.Show.OutlineToggled, Gf.Show.NotationsToggled);
        int slide = item.CurSlide;
        void Background(string picture, int style, Color one, Color two)
        {
            list.BackgroundPicture = item.Format.BackgroundPicture = picture;
            list.BackgroundMode = item.Format.BackgroundMode = ImageMode.BestFit;
            list.ShowScreenStyle = item.Format.ShowScreenStyle = style;
            list.ShowScreenColour[0] = one;
            list.ShowScreenColour[1] = two;
            item.Format.ShowScreenColour[0] = one.ToArgb();
            item.Format.ShowScreenColour[1] = two.ToArgb();
        }
        void PutBack()
        {
            (list.BackgroundPicture, list.BackgroundMode, list.ShowScreenStyle, list.ShowScreenColour[0], list.ShowScreenColour[1]) = listBack;
            (item.Format.BackgroundPicture, item.Format.BackgroundMode, item.Format.ShowScreenStyle, item.Format.ShowScreenColour[0], item.Format.ShowScreenColour[1]) = itemBack;
            (Gf.Show.ShadowToggled, Gf.Show.OutlineToggled, Gf.Show.NotationsToggled) = toggles;
        }
        // The preview's picture of the slide, drawn as the preview draws it, its background made again.
        Image? Draw(int at)
        {
            item.CurSlide = at;
            Gf.SetDefaultBackScreen(ref preview);
            Gf.ShowDBSlide(item, ref preview, DoActiveIndicator: false, ImageTransitionControl.TransitionAction.None, RedoBackground: true);
            return preview.NewCombinedImage;
        }
        (string Name, Action Set)[] kinds =
        [
            ("as-is", () => { }),
            ("solid", () => Background("", Patterns.MaxStyleIndex, Color.FromArgb(20, 40, 90), Color.FromArgb(20, 40, 90))),
            ("pattern", () => Background("", 4, Color.DarkRed, Color.Gold)),
            ("picture", () => Background(image, 0, Color.Black, Color.Black)),
            ("shadow", () => Gf.Show.ShadowToggled = 1 - toggles.ShadowToggled),
            ("outline", () => Gf.Show.OutlineToggled = 1 - toggles.OutlineToggled),
            ("chords", () => Gf.Show.NotationsToggled = 1 - toggles.NotationsToggled),
        ];
        int at = Math.Min(2, item.TotalSlides);
        string? withoutChords = null;
        try
        {
            foreach (var (name, set) in kinds)
            {
                if (name == "picture" && image == "")
                {
                    results.Add("picture: no picture in the copy's images folder");
                    continue;
                }
                set();
                var oldWay = await RefillNextSlides(form, NextSlideWays.None);
                var newWay = await RefillNextSlides(form, kept);
                if (oldWay == null || newWay == null)
                {
                    pass = false;
                    results.Add($"{name}: not filled");
                    PutBack();
                    continue;
                }
                var (mean, most) = Differences(oldWay, newWay);
                if (Draw(at) is not Image picture)
                {
                    pass = false;
                    results.Add($"{name}: the preview drew nothing");
                    PutBack();
                    continue;
                }
                double toOutput = PictureDifference(newWay[at - 1], picture);
                long? differ = OutputAgainstReference($"variety-{name}-{item.Type}{item.ItemID}-{at}", picture);
                string pictureHash = Hash(picture);
                if (name == "as-is") withoutChords = pictureHash;
                bool ok = toOutput <= 6 && most <= 1 && differ is null or 0;
                pass &= ok;
                results.Add($"{name}: to the output {toOutput:0.0}, new to old way {mean:0.00} mean {most:0.00} most, output {Same(differ)}" +
                    (name == "chords" ? $" (chords {(pictureHash == withoutChords ? "none in this item: the picture did not change" : "shown")})" : "") + (ok ? "" : " FAILED"));
                PutBack();
            }
        }
        finally
        {
            NextSlideThumbnail.Ways = kept;
            PutBack();
            item.CurSlide = slide;
            Draw(slide);
        }
        await RefillNextSlides(form, kept);
        Ok(pass, $"a074: the output pictures are their references' and the thumbnails the output's ({Gf.PreviewItem.Type}{Gf.PreviewItem.ItemID} " +
            $"'{Gf.PreviewItem.Title}' slide {at}, ways {NextSlideThumbnail.Ways}): {string.Join("; ", results)}");
    }

    private static string Hash(Image picture)
    {
        using var stream = new MemoryStream();
        picture.Save(stream, ImageFormat.Png);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream.ToArray()))[..12];
    }
}
