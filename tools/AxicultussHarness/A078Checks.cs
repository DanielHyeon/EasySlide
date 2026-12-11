// a078: a slide that cannot be drawn. Forced: the preview item's lyrics regions are taken away while it is drawn (its key does
// not change), and put back at once. The strip's small picture and the thumbnails are tried again so many times, then left;
// an item or slide picked after that is tried again. The media item's strip and row are pictured for a person. Compiles and
// runs on the code before a078 too (new parts are found by name), to be seen to fail there. Results are [A078] lines.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;

namespace Harness;

internal static partial class Program
{
    private static void A078(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("A078", (pass ? "PASS " : "FAIL ") + what);
    }

    private static void SetField(object owner, string name, object? value) =>
        owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(owner, value);

    // How often drawing (what) has failed, as the app's throttled log counts it.
    private static int Failures(string what)
    {
        var counts = (Dictionary<string, int>)typeof(FrmMain).GetField("repeatedErrorCounts", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        return counts.Where(count => count.Key.StartsWith(what, StringComparison.Ordinal)).Sum(count => count.Value);
    }

    // (run) with the preview item's slides not to be drawn; nothing else runs meanwhile (no message pumped here).
    private static void Undrawable(Action run)
    {
        var lyrics = (SongLyrics[])Gf.PreviewItem.Lyrics.Clone();
        Array.Clear(Gf.PreviewItem.Lyrics);
        try { run(); }
        finally { lyrics.CopyTo(Gf.PreviewItem.Lyrics, 0); }
    }

    private static async Task A078FailedDrawings(FrmMain form)
    {
        Stage("a078 failed drawings");
        var list = Field<ListView>(form, "WorshipListItems")!;
        var thumb = Field<PictureBox>(form, "_nextThumb")!;
        var slides = Field<FlowLayoutPanel>(form, "_nextSlides")!;
        void Pick(int index)
        {
            list.SelectedItems.Clear();
            list.Items[index].Selected = true;
            list.Items[index].Focused = true;
            var bounds = list.Items[index].Bounds;
            typeof(Control).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(list, [new MouseEventArgs(MouseButtons.Left, 1, bounds.X + 4, bounds.Y + 2, 0)]);
        }
        bool Picture() => thumb.Image is Bitmap shown && HasContent(shown, out _);
        void RefreshStrip() => Call(form, "RefreshStripPicture", Gf.PreviewItem);
        const string strip = "draw the next strip's picture", row = "draw a next slide";
        string Item() => $"{Gf.PreviewItem.Type}{Gf.PreviewItem.ItemID} slide {Gf.PreviewItem.CurSlide}/{Gf.PreviewItem.TotalSlides}";

        // The row off: the strip draws its picture itself.
        bool wasOn = form.SlidesRowOn;
        form.SetSlidesRowShown(false);
        Pick(1);
        await Settle(1200);
        bool before = await Until(Picture, 5000);
        int failed = Failures(strip);
        SetField(form, "_nextKey", null);
        SetField(form, "_stripShown", null); // (a079: the same slide's picture is kept while it is drawn again; here none is to keep)
        Undrawable(RefreshStrip);
        bool empty = thumb.Image == null;
        int once = Failures(strip) - failed;
        GalleryShot(form, "FrmMain-a078-strip-not-drawn", "a078: the strip's picture could not be drawn: the strip's background");
        bool again = await Until(Picture, 3000);
        GalleryShot(form, "FrmMain-a078-strip-drawn-again", "a078: the strip a moment later, nothing done by the operator");
        A078(before && empty && once == 1 && again,
            $"the slides row off: the strip's picture ({Item()}) there ({before}), its drawing failed {once} time(s) and left it empty ({empty}); drawn again by itself ({again})");

        // It never can be drawn: three tries, one log entry, no more on the ticks that follow.
        failed = Failures(strip);
        long logAt = AppLogLength();
        SetField(form, "_nextKey", null);
        SetField(form, "_stripShown", null);
        Undrawable(() => { for (int tick = 0; tick < 20; tick++) RefreshStrip(); });
        int tries = Failures(strip) - failed;
        bool background = thumb.Image == null;
        await Settle(2000); // (its ticks, the item as it was: not tried again)
        bool left = thumb.Image == null;
        int slide = Gf.PreviewItem.CurSlide;
        Call(form, "MoveToSlide", Gf.PreviewItem, slide == 1 ? KeyDirection.NextOne : KeyDirection.PrevOne);
        await Settle(600);
        bool other = Gf.PreviewItem.CurSlide != slide && await Until(Picture, 3000);
        A078(tries == 3 && background && left && AppLogSince(logAt).Split("failed: ").Length <= 2 && other,
            $"a picture that cannot be drawn is tried {tries} time(s) (3) over 20 ticks, then the strip's background ({background}), left so ({left}); " +
            $"{AppLogSince(logAt).Split("failed: ").Length - 1} report(s) logged; another slide picked is drawn ({other}: {Item()})");

        // The row on: all its slides fail while drawn from a broken copy; three rounds, then black thumbnails; the strip draws
        // its own picture again; the item picked again has its slides.
        form.SetSlidesRowShown(true);
        await NextSlidesFilled(form, 60_000);
        await Settle(500);
        int count = Gf.PreviewItem.TotalSlides;
        failed = Failures(row);
        Undrawable(() =>
        {
            Field<IList>(form, "_nextSlidesCache")!.Clear();
            SetField(form, "_nextSlidesKey", null);
            SetField(form, "_nextKey", null); // (the strip's picture from before is not kept)
            Call(form, "RefreshNextSlides"); // (the job copies the item now; it is drawn on the ticks that follow)
        });
        await NextSlidesFilled(form, 60_000);
        await Settle(300);
        int rounds = Failures(row) - failed;
        int none = Field<string[]>(form, "_nextSlidePaths")!.Count(path => path == "");
        bool stripDrawn = await Until(Picture, 4000);
        GalleryShot(form, "FrmMain-a078-row-not-drawn", "a078: the row's slides could not be drawn; the strip drew its own picture");
        Pick(2);
        await Settle(800);
        await NextSlidesFilled(form, 60_000);
        Pick(1);
        await Settle(800);
        await NextSlidesFilled(form, 60_000);
        await Settle(500);
        int still = Field<string[]>(form, "_nextSlidePaths")!.Count(string.IsNullOrEmpty);
        GalleryShot(form, "FrmMain-a078-row-drawn-again", "a078: the same item picked again: its slides drawn");
        A078(rounds == 3 * count && none == count && stripDrawn && still == 0 && Gf.PreviewItem.TotalSlides == slides.Controls.Count,
            $"the slides row on, its {count} slides not to be drawn: {rounds} tries (three each), {none} left without a picture; the strip drew its own ({stripDrawn}); " +
            $"the item picked again: {still} slide(s) without a picture ({Item()})");

        // A video has no picture: no thumbnail of its empty background, and the strip's own background.
        string video = Path.Combine(Path.GetTempPath(), "a078 no picture.mp4");
        object?[] load = [Gf.PreviewItem, "M" + video, "", 1, "a078 no picture", false];
        var loadItem = typeof(FrmMain).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic).First(m => m.Name == "LoadItem" && m.GetParameters().Length == load.Length);
        loadItem.Invoke(form, load);
        await Settle(1500);
        await NextSlidesFilled(form, 60_000);
        var tile = slides.Controls.OfType<ImageCanvas>().FirstOrDefault();
        string shownAs = tile == null ? "no thumbnail" : File.Exists(tile.FileName) ? Describe(tile.FileName) : "no file";
        A078(slides.Controls.Count == 0 && thumb.Image == null,
            $"a video without a picture: {slides.Controls.Count} thumbnail(s) (0), {shownAs}; the strip's picture {(thumb.Image is Bitmap small ? (HasContent(small, out string how) ? "content " : "one colour ") + how : "none")} (none)");
        GalleryShot(form, "FrmMain-a078-video", "a078: a video in the preview with the slides row on");
        Pick(1);
        await Settle(1000);
        form.SetSlidesRowShown(wasOn);
        await Settle(600);
        PutLiveListBack(form);

        static string Describe(string path)
        {
            using var picture = new Bitmap(path);
            return $"{Path.GetFileName(path)} {(HasContent(picture, out string how) ? "content " : "one colour ")}{how}";
        }
    }
}
