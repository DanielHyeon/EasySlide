// a077: Axicultuss's own checks of a077: the View menu's slides row (off at first, saved, nothing drawn while off, the preview
// item drawn first when turned on, the worship list's height kept; the a076 behaviours with it off) and the item settings
// panel's header. Written against main too (new parts found by name), so they can be seen to fail there. The caption tab's
// own a077 checks are shared (HarnessShared\A077CaptionChecks.cs).
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Localization;
using Axicultus.Util;
using Axicultus.Wpf.Captions;

namespace Harness;

internal static partial class Program
{
    private static bool _a077SlidesRowSeen;

    private static void A077(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("A077", (pass ? "PASS " : "FAIL ") + what);
    }

    private static ToolStripMenuItem? SlidesRowMenu(FrmMain form) =>
        Field<ToolStripDropDownButton>(form, "Main_More")!.DropDownItems.OfType<ToolStripMenuItem>().FirstOrDefault(item => item.Name == "Menu_SlidesRow"); // (a087: the View menu's items are under the tool bar's "more")

    // The first phase that shows the slides row: off at first, then on from the View menu. Left on for the a076 checks.
    private static async Task A077SlidesRowOn(FrmMain form)
    {
        if (_a077SlidesRowSeen) return;
        _a077SlidesRowSeen = true;
        Stage("a077 slides row on");
        var view = Field<ToolStripDropDownButton>(form, "Main_More")!;
        var item = SlidesRowMenu(form);
        var slides = Field<FlowLayoutPanel>(form, "_nextSlides")!;
        var grip = Field<Panel>(form, "_nextSlidesGrip")!;
        var timer = Field<System.Windows.Forms.Timer>(form, "_nextSlidesTimer")!;
        var list = Field<ListView>(form, "WorshipListItems")!;
        int listHeight = list.Height;
        string Rows() => $"row {slides.Visible} ({slides.Controls.Count} thumbnail(s), key '{Field<string>(form, "_nextSlidesKey")}'), grip {grip.Visible}, drawing {timer.Enabled}, " +
            $"worship list {list.Height} px (was {listHeight}), preview {Gf.PreviewItem.Type}{Gf.PreviewItem.ItemID}";
        A077(item is { Checked: false } && !slides.Visible && !grip.Visible && !timer.Enabled && slides.Controls.Count == 0
                && string.IsNullOrEmpty(Field<string>(form, "_nextSlidesKey")),
            $"View > '{item?.Text}' is off at first: no slides row, no grip, nothing drawn or drawn ahead: {Rows()}");
        view.ShowDropDown();
        await Settle(500);
        PictureScreen(view.DropDown.Bounds, "a077-view-menu");
        view.HideDropDown();
        GalleryShot(form, "FrmMain-a077-slides-row-off", "a077: the slides row off (the default)");
        if (item == null) return;

        item.PerformClick();
        bool filled = await NextSlidesFilled(form, 60_000);
        await Settle(500);
        Call(form, "SaveLiveViewState");
        A077(item.Checked && slides.Visible && grip.Visible && filled && slides.Controls.Count == Gf.PreviewItem.TotalSlides
                && Field<string>(form, "_nextSlidesKey") == FrmMain.NextSlidesKey(Gf.PreviewItem) && list.Height == listHeight
                && RegUtil.GetRegValue("settings", "SlidesRowShown", 0) == 1,
            $"turned on, the row shows the preview item's slides, drawn first ({filled}, {form.NextSlidesFillTime?.TotalMilliseconds:0} ms), saved " +
            $"({RegUtil.GetRegValue("settings", "SlidesRowShown", -1)}), the worship list's height kept: {Rows()}");
        GalleryShot(form, "FrmMain-a077-slides-row-on", "a077: the slides row turned on from the View menu");
        PutLiveListBack(form);
    }

    // Turning the row on or off fits the live picture, as its row change does (a066): the live list's height is put back to
    // the start's, as after the a076 row changes (the close check compares the splitters saved with those read).
    private static void PutLiveListBack(FrmMain form)
    {
        var split = Field<SplitContainer>(form, "splitContainerOutput")!;
        LiveColumnHeights.Add(split.Height);
        split.SplitterDistance = _splittersBefore[2];
    }

    private static int _a077RowBefore = -1; // the saved slides row value before the main form was made (-1 none)

    // "a077upgrade", a run of its own with nothing done: the first start after the update. The copy's settings are those of
    // the version before (a live list height set by hand, no slides row value): the row is off, and neither the start nor the
    // close changes that height (turning the row on or off fits the picture, starting must not).
    private static void A077Upgrade(FrmMain form)
    {
        Stage("a077 first start after the update");
        var split = Field<SplitContainer>(form, "splitContainerOutput")!;
        LiveColumnHeights.Add(split.Height);
        A077(_a077RowBefore == -1 && _splittersBefore[2] > 0 && !form.SlidesRowOn && !Field<FlowLayoutPanel>(form, "_nextSlides")!.Visible
                && !Field<bool>(form, "_fitOutputWhenShown") && SameLiveList(_splittersBefore[2], split.SplitterDistance) != null,
            $"started on settings without a slides row value ({_a077RowBefore}): the row off ({form.SlidesRowOn}), the live list {split.SplitterDistance} px of {split.Height} as saved by hand " +
            $"({_splittersBefore[2]}: {SameLiveList(_splittersBefore[2], split.SplitterDistance) ?? "another height"})");
    }

    private static void A077AfterUpgrade()
    {
        int[] after = [.. Splitters.Select(name => RegUtil.GetRegValue("settings", name, -1))];
        A077(after[..2].SequenceEqual(_splittersBefore[..2]) && SameLiveList(_splittersBefore[2], after[2]) is not null && RegUtil.GetRegValue("settings", "SlidesRowShown", -1) == 0,
            $"closed with nothing done, the splitters are saved as they were: {string.Join(", ", Splitters.Select((name, i) => $"{name} {_splittersBefore[i]} -> {after[i]}"))} " +
            $"({SameLiveList(_splittersBefore[2], after[2]) ?? "another height"}); the slides row saved as off");
    }

    // "a077kept", a run of its own: the app started with the row saved as on (every run starts from a fresh copy, so the
    // value is written before the main form is made; that a close saves it is checked in A077SlidesRowOn).
    private static async Task A077Kept(FrmMain form)
    {
        Stage("a077 kept after the restart");
        await Settle(1500);
        var slides = Field<FlowLayoutPanel>(form, "_nextSlides")!;
        var grip = Field<Panel>(form, "_nextSlidesGrip")!;
        A077(SlidesRowMenu(form) is { Checked: true } && slides.Visible && grip.Visible,
            $"started with the slides row saved as on: menu {SlidesRowMenu(form)?.Checked}, row {slides.Visible}, grip {grip.Visible}");
        var split = Field<SplitContainer>(form, "splitContainerOutput")!;
        LiveColumnHeights.Add(split.Height);
        A077(SameLiveList(_splittersBefore[2], split.SplitterDistance) != null,
            $"and the live list as saved, not fitted by the start: {split.SplitterDistance} px of {split.Height} (saved {_splittersBefore[2]}: {SameLiveList(_splittersBefore[2], split.SplitterDistance) ?? "another height"})");
        GalleryShot(form, "FrmMain-a077-after-restart", "a077: started with the slides row saved as on");

        // The captions stopped while their tab is shown (as when another worship list's tab cannot be made): the ATEM row's
        // dot, hidden for the tab's chip, comes back with the live column. Last: the captions are gone for this run.
        Stage("a077 captions stopped");
        var row = Field<Axicultus.Atem.AtemCameraSwitch>(form, "_atem")?.Row;
        Field<ToolStripItem[]>(form, "_captionMenu")![1].PerformClick();
        await Settle(1000);
        bool hidden = form.CaptionTabShown && row is { StatusDotShown: false };
        Call(form, "StopCaptions");
        await Settle(800);
        A077(hidden && row is { StatusDotShown: true } && Field<SplitContainer>(form, "splitContainerOutput")!.Visible && form.CaptionTab == null,
            $"the captions stopped under their tab: the live column is back with the ATEM dot (hidden before {hidden}, shown now {row?.StatusDotShown}, tab {form.CaptionTab != null})");
    }

    // The slides row turned off again (the default, as the run leaves it): no row, the live picture fitted again, the worship
    // list's height kept, the strip's picture still shown; and the caption tab with it off.
    private static async Task A077SlidesRowOff(FrmMain form)
    {
        Stage("a077 slides row off");
        if (SlidesRowMenu(form) is not { } item)
        {
            A077(false, "View > slides row: no such menu item");
            return;
        }
        var slides = Field<FlowLayoutPanel>(form, "_nextSlides")!;
        var grip = Field<Panel>(form, "_nextSlidesGrip")!;
        var timer = Field<System.Windows.Forms.Timer>(form, "_nextSlidesTimer")!;
        var list = Field<ListView>(form, "WorshipListItems")!;
        var thumb = Field<PictureBox>(form, "_nextThumb")!;
        var holder = Field<Control>(form, "OutputHolder")!;
        var outputBottom = Field<Control>(form, "panelOutputBottom")!;
        var outputColumn = Field<SplitContainer>(form, "splitContainerOutput")!;
        int listHeight = list.Height;
        if (form.CaptionTabShown) Field<ToolStripItem[]>(form, "_captionMenu")![1].PerformClick(); // (the live tab)
        await Settle(600);
        if (!item.Checked) item.PerformClick(); // (on first, when an earlier stage left it off)
        await Settle(600);
        item.PerformClick();
        await Settle(800);
        bool Picture() => thumb.Visible && (Gf.PreviewItem.ItemID == "" || thumb.Image is Bitmap shown && HasContent(shown, out _));
        bool picture = await Until(Picture, 5000);
        bool fitted = holder.Width >= outputBottom.Width * 18 / 20 - 2
            || outputColumn.SplitterDistance <= Math.Max(outputColumn.Panel1MinSize, form.LogicalToDeviceUnits(180)) + 1;
        await Settle(1500);
        A077(!item.Checked && !slides.Visible && !grip.Visible && !timer.Enabled && list.Height == listHeight && picture && fitted,
            $"turned off: no row, no grip, nothing drawn ({timer.Enabled}), the worship list {list.Height} px (was {listHeight}), the live picture fitted ({fitted}: " +
            $"{holder.Width} of {outputBottom.Width}, lyrics {outputColumn.SplitterDistance}), the strip's picture shown with content ({picture})");
        A077NoPicture(form);
        GalleryShot(form, "FrmMain-a077-slides-row-off-again", "a077: the slides row turned off again, the strip's picture shown");
        if (form.CaptionTab is { } console)
        {
            var tab = Field<ToolStripItem[]>(form, "_captionMenu")![1];
            tab.PerformClick();
            await Settle(1000);
            bool shownThere = await Until(Picture, 5000);
            A077(form.CaptionTabShown && !slides.Visible && !grip.Visible && shownThere,
                $"under the caption tab with the row off: no row, the strip's picture of the preview item shown ({shownThere})");
            GalleryShot(form, "FrmMain-a077-captiontab-slides-row-off", "a077: the caption tab with the slides row off");
            tab.PerformClick(); // (the live tab again)
            await Settle(800);
        }
        PutLiveListBack(form);
    }

    // A deck whose picture never comes (missing, broken: a slide that was never exported): the strip shows its own
    // background, not a black box, and the try of each tick is cheap: no PowerPoint started, no line logged.
    private static void A077NoPicture(FrmMain form)
    {
        var thumb = Field<PictureBox>(form, "_nextThumb")!;
        var strip = Field<Panel>(form, "_nextStrip")!;
        var refresh = typeof(FrmMain).GetMethod("RefreshStripPicture", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        if (refresh == null) { A077(false, "the strip has no picture refresh of its own"); return; }
        var missing = new Axicultus.Module.SongSettings { Type = "P", ItemID = @"P" + Path.Combine(Path.GetTempPath(), "a077-missing.pptx"), Title = "a077 missing", TotalSlides = 9999, CurSlide = 9999 };
        int powerPoints = System.Diagnostics.Process.GetProcessesByName("POWERPNT").Length;
        long logAt = AppLogLength();
        const int tries = 100;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < tries; i++) refresh.Invoke(form, [missing]);
        double each = clock.Elapsed.TotalMilliseconds / tries;
        bool none = thumb.Image == null && Field<string>(form, "_nextKey") == null && thumb.BackColor.ToArgb() == strip.BackColor.ToArgb();
        thumb.Update();
        using var shown = new Bitmap(thumb.Width, thumb.Height);
        thumb.DrawToBitmap(shown, thumb.ClientRectangle);
        Color middle = shown.GetPixel(shown.Width / 2, shown.Height / 2);
        string logged = AppLogSince(logAt);
        int after = System.Diagnostics.Process.GetProcessesByName("POWERPNT").Length;
        refresh.Invoke(form, [Gf.PreviewItem]); // (the preview item's own again)
        A077(none && middle.ToArgb() == strip.BackColor.ToArgb() && each < 5 && logged.Length == 0 && after == powerPoints,
            $"a deck without a picture leaves the strip's background (pixel {middle}, strip {strip.BackColor}), tried again on each tick: {each:0.00} ms a try, " +
            $"{logged.Length} character(s) logged, PowerPoint {powerPoints} -> {after}; the preview item's picture back: {thumb.Image != null}");
    }

    // The item settings panel's header: what its text is of (the next item to send, or the one live now).
    private static void A077Header(FrmMain form, bool live)
    {
        var name = Field<Label>(form, "_settingsItemName")!;
        string expected = UiText.Format(nameof(FrmMain), live ? "SettingsHeadLive" : "SettingsHeadNext", Gf.PreviewItem.Title);
        A077(name.Text == expected && expected.Contains(Gf.PreviewItem.Title) && !expected.StartsWith('['),
            $"the item settings header says '{name.Text}' (expected '{expected}', the preview item {(live ? "live" : "next")})");
    }

    private static void PictureScreen(Rectangle area, string name)
    {
        try
        {
            using var shot = new Bitmap(Math.Max(1, area.Width), Math.Max(1, area.Height));
            using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
            string path = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-" + name + ".png");
            shot.Save(path, ImageFormat.Png);
            Log("PICTURE", path);
        }
        catch (Exception ex) { HarnessError("saving the picture " + name, ex); }
    }

    // The shared caption tab checks with this app's helpers (a text item of three pages or more in the output column).
    private static Task A077CaptionTab(FrmMain form, CaptionConsole console, CaptionSession session) =>
        A077CaptionChecks.Run(new(Check, Note, Settle, PictureElement, async live =>
            {
                if (form.CaptionTabShown == live) Field<ToolStripItem[]>(form, "_captionMenu")![1].PerformClick();
                await Settle(800);
            }),
            console, session, Field<Axicultus.Atem.AtemCameraSwitch>(form, "_atem"), form.AtemPool);
}
