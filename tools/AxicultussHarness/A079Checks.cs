// a079: the live tab's big picture hidden and shown by its button: at once, the list taking the height, the rows over the
// picture kept, the keyboard and the front screen untouched, the height back, the fit that waits, the caption tab, the saved
// height; the reference alert (its button and Z) with the picture hidden and under the caption tab; the item settings panel
// between the worship list and the live column, its two icons at one place; the strip's send buttons side by side. New parts
// are found by name, so the checks run on the code before a079 too and fail there.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private static void A079(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("A079", (pass ? "PASS " : "FAIL ") + what);
    }

    private static Button? LivePictureButton(FrmMain form) => Field<Button>(form, "_livePictureButton");

    private static Rectangle OnScreen(Control control) => control.RectangleToScreen(control.ClientRectangle);

    private static bool PictureHidden(FrmMain form) => !Field<Control>(form, "panelOutputBottom")!.Visible;

    // How many parts side by side, with at least 2 px between them, a button's drawing has.
    private static int InkRuns(Button button)
    {
        using var bitmap = new Bitmap(button.Width, button.Height);
        button.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        int runs = 0, blank = 2;
        for (int x = 0; x < bitmap.Width; x++)
        {
            bool ink = Enumerable.Range(0, bitmap.Height).Any(y => Math.Abs(bitmap.GetPixel(x, y).GetBrightness() - button.BackColor.GetBrightness()) > .25);
            if (ink && blank >= 2) runs++;
            blank = ink ? 0 : blank + 1;
        }
        return runs;
    }

    // a079 2.7: the strip at the foot of the open item settings panel, its picture over the row; else the row alone at the
    // foot of the live column.
    private static bool StripInPlace(FrmMain form)
    {
        if (Field<Panel>(form, "_nextRow") is not { } row) return false; // (the code before)
        var strip = Field<Panel>(form, "_nextStrip")!;
        var thumb = Field<PictureBox>(form, "_nextThumb")!;
        Control home = form.ItemSettingsShown ? Field<Panel>(form, "_settingsPanel")! : Field<SplitContainer>(form, "splitContainer2")!.Panel2;
        return strip.Visible && strip.Parent == home && OnScreen(strip).Bottom == OnScreen(home).Bottom && OnScreen(row).Bottom == OnScreen(strip).Bottom
            && OnScreen(strip).Contains(OnScreen(thumb)) && (form.ItemSettingsShown ? OnScreen(thumb).Bottom <= OnScreen(row).Top : thumb.Parent == row);
    }

    // The live column as it should be: the button in the title band between the title and the icons, the rows whole under the
    // list and (shown) over the picture, nothing left between or under them.
    private static string LiveColumnFault(FrmMain form)
    {
        var split = Field<SplitContainer>(form, "splitContainerOutput")!;
        var rows = Field<Control>(form, "panel2")!;
        var status = Field<Control>(form, "panel8")!;
        var list = Field<Control>(form, "panelOutputTop")!;
        var picture = Field<Control>(form, "panelOutputBottom")!;
        var button = LivePictureButton(form)!;
        bool hidden = PictureHidden(form);
        string word = UiText.Get(nameof(FrmMain), hidden ? "LivePictureShow" : "LivePictureHide");
        var band = Field<Control>(form, "panel10")!;
        var title = Field<ListView>(form, "OutputPanelDisplayName")!;
        int icons = band.Controls.Cast<Control>().Where(control => control != button && control != title && control.Visible).Min(control => OnScreen(control).Left);
        var faults = new List<string>();
        void Must(bool ok, string fault) { if (!ok) faults.Add(fault); }
        Must(button.Visible && OnScreen(band).Contains(OnScreen(button)) && OnScreen(button).Right == icons && title.Bounds.Right == button.Left && title.Width > form.LogicalToDeviceUnits(30)
                && title.Columns[0].Width < title.Width, $"the button {OnScreen(button)} between the title (to {OnScreen(title).Right}, its column {title.Columns[0].Width} of {title.Width}) and the icons (from {icons})");
        Must(button.Image != null && button.Text == (hidden ? "▸" : "▾") && Field<ToolTip>(form, "toolTip1")!.GetToolTip(button) == word, $"the button shows {button.Image?.Size} '{button.Text}', tip '{Field<ToolTip>(form, "toolTip1")!.GetToolTip(button)}'");
        Must(InkRuns(button) == 2, $"the icon and the arrow are drawn in {InkRuns(button)} part(s), not two apart");
        Must(button.AccessibleName == word, $"the button's name is '{button.AccessibleName}'");
        Must(rows.Visible && status.Visible && OnScreen(rows).Top >= OnScreen(list).Bottom && OnScreen(status).Top == OnScreen(rows).Bottom,
            $"the rows {OnScreen(rows)} and {OnScreen(status)} under the list {OnScreen(list)}");
        if (hidden) Must(split.Panel2Collapsed && OnScreen(status).Bottom == OnScreen(split).Bottom && OnScreen(rows).Top == OnScreen(list).Bottom, $"hidden: the status row {OnScreen(status)} at the foot of {OnScreen(split)}");
        else Must(picture.Visible && OnScreen(picture).Top == OnScreen(status).Bottom && OnScreen(picture).Bottom == OnScreen(split).Bottom, $"shown: the picture {OnScreen(picture)} under the rows, to the foot of {OnScreen(split)}");
        return string.Join("; ", faults);
    }

    // The live line (or deck slide) is marked in the live list and whole in view.
    private static bool LiveLineInView(FrmMain form, out string how)
    {
        int slide = Gf.OutputItem.CurSlide;
        var deck = Field<PowerPointThumbnailPanel>(form, "flowLayoutOutputPowerPoint")!;
        if (deck.Visible)
        {
            bool there = deck.SelectedSlide == slide && slide >= 1 && slide <= deck.Controls.Count;
            var tile = there ? deck.SlideAt(slide - 1) : null;
            how = $"slide {slide} of {deck.Controls.Count}, marked {deck.SelectedSlide}, at {tile?.Bounds} of {deck.ClientSize}";
            return tile != null && tile.Top >= 0 && (tile.Bottom <= deck.ClientSize.Height || tile.Height > deck.ClientSize.Height);
        }
        var list = Field<LyricsSlidePanel>(form, "flowLayoutOutputLyrics")!;
        var line = list.Controls.OfType<RichTextBox>().FirstOrDefault(box => Equals(box.Tag, slide));
        how = $"line {slide} of {Gf.OutputItem.TotalSlides} ({Gf.OutputItem.Type}), back {line?.BackColor} on {list.BackColor}, at {line?.Bounds} of {list.ClientSize}";
        return line != null && line.BackColor.ToArgb() != list.BackColor.ToArgb() && line.Top >= 0
            && (line.Bottom <= list.ClientSize.Height || line.Height > list.ClientSize.Height);
    }

    private static string FrontPicture(Control screen)
    {
        using var bitmap = new Bitmap(Math.Max(1, screen.Width), Math.Max(1, screen.Height));
        screen.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        return Hash(bitmap);
    }

    // The mean difference per colour (0-255) of two pictures of about one size.
    private static double Apart(Bitmap one, Bitmap other)
    {
        long sum = 0;
        for (int y = 0; y < one.Height; y++)
            for (int x = 0; x < one.Width && x < other.Width; x++)
            {
                Color a = one.GetPixel(x, y), b = other.GetPixel(x, Math.Min(y, other.Height - 1));
                sum += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
            }
        return (double)sum / (3L * one.Width * one.Height);
    }

    // The large picture against the output of the same slide, sent, shrunk to the same size: the same picture, the text as far
    // from the left edge. The first rows of each kind, their first and last slide; both saved side by side.
    private static async Task A079SameAsOutput(FrmMain form)
    {
        Stage("a079 same as the output");
        var order = Field<ListView>(form, "WorshipListItems")!;
        var thumb = Field<PictureBox>(form, "_nextThumb")!;
        var output = Field<ImageTransitionControl>(form, "OutputScreen")!;
        form.SetItemSettingsShown(true);
        EnsureGalleryDir();
        // How far in the text starts, in % of the width: the first column with ink away from the middle colour.
        static double Margin(Bitmap picture)
        {
            Color ground = picture.GetPixel(picture.Width / 2, picture.Height - picture.Height / 12);
            for (int x = 1; x < picture.Width - 1; x++)
                for (int y = 1; y < picture.Height * 9 / 10; y++) // (not the licence line at the foot: shown on the first showing only)
                {
                    Color at = picture.GetPixel(x, y);
                    if (Math.Abs(at.R - ground.R) + Math.Abs(at.G - ground.G) + Math.Abs(at.B - ground.B) > 200) return 100.0 * x / picture.Width;
                }
            return -1;
        }
        var rows = order.Items.Cast<ListViewItem>().Where(item => item.SubItems.Count > 1 && item.SubItems[1].Text is { Length: > 1 } id && id[0] is 'D' or 'B' or 'T')
            .GroupBy(item => item.SubItems[1].Text[0]).SelectMany(kind => kind.Take(3)).ToList();
        foreach (var item in rows)
        {
            string id = item.SubItems[1].Text;
            order.SelectedItems.Clear();
            item.Selected = item.Focused = true;
            Mouse(order, "OnMouseUp", 1, item.Bounds.X + 4, item.Bounds.Y + 2);
            if (!await Until(() => Gf.PreviewItem.Type + Gf.PreviewItem.ItemID == id && Gf.PreviewItem.TotalSlides > 0, 5000)) { A079(false, $"'{item.Text}' did not load"); continue; }
            foreach (int slide in new[] { 1, Gf.PreviewItem.TotalSlides }.Distinct())
            {
                Gf.PreviewItem.CurSlide = slide;
                form.MoveToSlide(Gf.PreviewItem, KeyDirection.Refresh);
                form.CopyPreviewToOutput();
                await Settle(1500);
                if (thumb.Image is not Bitmap large || output.NewCombinedImage is not Image sent) { A079(false, $"'{item.Text}' slide {slide}: no picture"); continue; }
                using var shrunk = FrmMain.Shrunk(sent, large.Size);
                double off = Apart(large, shrunk), left = Margin(large), outputLeft = Margin(shrunk);
                using (var both = new Bitmap(2 * large.Width + 10, large.Height))
                {
                    using (var g = Graphics.FromImage(both)) { g.Clear(Color.White); g.DrawImageUnscaled(large, 0, 0); g.DrawImageUnscaled(shrunk, large.Width + 10, 0); }
                    both.Save(Path.Combine(_galleryDir, $"a079-same-{id[0]}{rows.IndexOf(item)}-{slide}.png"), System.Drawing.Imaging.ImageFormat.Png);
                }
                A079(Gf.OutputItem.CurSlide == slide && off < 4 && Math.Abs(left - outputLeft) < .6,
                    $"'{item.Text}' ({id[0]}) slide {slide}: the large picture {large.Size} and the output of the same slide at that size {off:0.00} apart; the text starts {left:0.0} % in, the output's {outputLeft:0.0} %");
            }
        }
    }

    // 2.7: the strip's picture and n/m are those of the preview's slide at once, however it was picked (a click in the list, the
    // keys, the slides row, a verse button), for each kind of item, with the slides row on and off; a slide not drawn yet
    // leaves the strip's background; turning the live slide of the same item leaves both; a send starts at that slide.
    private static async Task A079Picks(FrmMain form)
    {
        Stage("a079 picks");
        if (Field<Panel>(form, "_nextRow") == null) { A079(false, "no strip of a079"); return; }
        var order = Field<ListView>(form, "WorshipListItems")!;
        var thumb = Field<PictureBox>(form, "_nextThumb")!;
        var position = Field<Label>(form, "_nextPosition")!;
        var slides = Field<FlowLayoutPanel>(form, "_nextSlides")!;
        var lyrics = Field<LyricsSlidePanel>(form, "flowLayoutPreviewLyrics")!;
        var deck = Field<PowerPointThumbnailPanel>(form, "flowLayoutPreviewPowerPoint")!;
        bool rowAtStart = form.SlidesRowOn, pinned = form.ItemSettingsShown;
        form.SetItemSettingsShown(true);
        if (form.CaptionTabShown) form.ShowCaptionTab(false);
        string[] pictures = [];
        // The slide whose picture (the slides row's own) is nearest to the strip's.
        int Nearest(out double off)
        {
            off = 255;
            if (thumb.Image == null) return 0;
            double[] differences = [.. pictures.Select(path => PictureDifference(path, thumb.Image))];
            off = differences.Min();
            return Array.IndexOf(differences, off) + 1;
        }
        bool Shows(int slide) => Gf.PreviewItem.CurSlide == slide && position.Text == $"{slide}/{Gf.PreviewItem.TotalSlides}" && thumb.Image != null && Nearest(out double off) == slide && off < 12;
        // (finer than Until's 250 ms: the flasher's tick is 600)
        async Task<bool> Soon(Func<bool> done, int milliseconds)
        {
            var watch = Stopwatch.StartNew();
            while (!done() && watch.ElapsedMilliseconds < milliseconds) await Task.Delay(10);
            return done();
        }
        void Go(int slide)
        {
            Gf.PreviewItem.CurSlide = slide;
            form.MoveToSlide(Gf.PreviewItem, KeyDirection.Refresh);
        }
        try
        {
            foreach (var (kind, type) in new[] { ("a song", 'D'), ("a Bible passage", 'B'), ("a text", 'T'), ("a PowerPoint deck", 'P') })
            {
                form.SetSlidesRowShown(true);
                int row = -1;
                for (int i = 0; i < order.Items.Count && row < 0; i++)
                {
                    string id = order.Items[i].SubItems.Count > 1 ? order.Items[i].SubItems[1].Text : "";
                    if (id.Length == 0 || id[0] != type || type == 'P' && !(id.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase) && File.Exists(id[1..]))) continue;
                    order.SelectedItems.Clear();
                    order.Items[i].Selected = order.Items[i].Focused = true;
                    Mouse(order, "OnMouseUp", 1, order.Items[i].Bounds.X + 4, order.Items[i].Bounds.Y + 2);
                    bool loaded = await Until(() => Gf.PreviewItem.Type + Gf.PreviewItem.ItemID == id && Gf.PreviewItem.TotalSlides > 0, type == 'P' ? 60_000 : 3000);
                    if (loaded && Gf.PreviewItem.TotalSlides >= 3) row = i;
                }
                if (row < 0) { Log("A079", $"NOTE no {kind} of three slides or more in the copy's worship list"); continue; }
                bool filled = await NextSlidesFilled(form, 120_000);
                int count = Gf.PreviewItem.TotalSlides;
                await Until(() => slides.Controls.Count == count && slides.Controls.OfType<ImageCanvas>().All(canvas => File.Exists(canvas.FileName) && !canvas.FileName.Contains("Blank")), 60_000);
                pictures = [.. slides.Controls.OfType<ImageCanvas>().Select(canvas => canvas.FileName)];
                // The Set and Info pages show for every kind of item (a deck's thumbnails stood over them; operator 2026-12-13).
                var top = Field<Control>(form, "panelPreviewTop")!;
                var pages = new List<string>();
                foreach (string tab in new[] { "Format", "Info", "Text" })
                {
                    Field<RadioButton>(form, "IndradioButton" + tab)!.PerformClick();
                    await Settle(200);
                    pages.Add(top.GetChildAtPoint(new Point(top.Width / 2, top.Height / 2), GetChildAtPointSkip.Invisible)?.Name ?? "none");
                }
                A079(pages.SequenceEqual(["IndPanel", "PreviewInfo", (type == 'P' ? (Control)deck : lyrics).Name]), $"{kind}: the Set, Info and Preview tabs show {string.Join(", ", pages)}");
                foreach (bool rowOn in new[] { true, false })
                {
                    form.SetSlidesRowShown(rowOn);
                    await Settle(500);
                    var ways = new List<(string Way, Action<int> Pick)>
                    {
                        ("a click in the list", slide =>
                        {
                            // (the list has a box for each line in view only: scrolled to it, as the operator would)
                            if (type != 'P' && !lyrics.Controls.OfType<RichTextBox>().Any(box => Equals(box.Tag, slide))) Call(lyrics, "SetScroll", (int)Call(lyrics, "TopOf", slide - 1)!);
                            Control at = type == 'P' ? deck.SlideAt(slide - 1) : lyrics.Controls.OfType<RichTextBox>().First(box => Equals(box.Tag, slide));
                            Mouse(at, "OnMouseUp", 1, 3, 3);
                        }),
                        ("the keys", slide =>
                        {
                            if (slide == count) { form.MoveToSlide(Gf.PreviewItem, KeyDirection.LastOne); return; }
                            form.MoveToSlide(Gf.PreviewItem, KeyDirection.FirstOne);
                            for (int n = 1; n < slide; n++) form.MoveToSlide(Gf.PreviewItem, KeyDirection.NextOne);
                        }),
                    };
                    if (rowOn) ways.Add(("the slides row", slide => Mouse(slides.Controls[slide - 1], "OnMouseUp", 1, 3, 3)));
                    if (type == 'D') ways.Add(("its verse button", slide =>
                        typeof(FrmMain).GetMethod("PreviewBtnVerse_Click", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [new Button { Tag = Gf.PreviewItem.Slide[slide, 0] }, EventArgs.Empty])));
                    foreach (var (way, pick) in ways)
                    {
                        var said = new List<string>();
                        bool right = true;
                        long slowest = 0;
                        foreach (int slide in new[] { 1, 3, count })
                        {
                            if (way == "its verse button" && (Gf.PreviewItem.Slide[slide, 0] is not > 0 || Enumerable.Range(1, slide - 1).Any(n => Gf.PreviewItem.Slide[n, 0] == Gf.PreviewItem.Slide[slide, 0]))) continue; // (no mark of its own)
                            Go(slide == 1 ? 2 : slide - 1); // (beside it: in view in the list)
                            await Until(() => Shows(Gf.PreviewItem.CurSlide), 3000);
                            await Settle(100);
                            Image was = thumb.Image!;
                            var watch = Stopwatch.StartNew();
                            pick(slide);
                            await Soon(() => thumb.Image is { } now && now != was && position.Text.StartsWith($"{slide}/"), 3000);
                            watch.Stop();
                            slowest = Math.Max(slowest, watch.ElapsedMilliseconds);
                            bool shown = Shows(slide);
                            right &= shown;
                            int near = Nearest(out double off);
                            said.Add($"{slide}: picture of {near} ({off:0.0} off) '{position.Text}' in {watch.ElapsedMilliseconds} ms");
                        }
                        A079(right && slowest < 300, $"{kind}, the slides row {(rowOn ? "on" : "off")}, slide 1, 3 and the last picked by {way}: {string.Join("; ", said)} (filled {filled})");
                    }
                }
                if (type == 'P') continue;

                // A slide that cannot be drawn yet: the background with its n/m, not the slide before; then its picture.
                Go(1);
                await Until(() => Shows(1), 3000);
                SetField(form, "_drawingNextSlide", true);
                Go(3);
                await Settle(200);
                bool none = thumb.Image == null && position.Text == $"3/{count}";
                SetField(form, "_drawingNextSlide", false);
                bool then = await Until(() => Shows(3), 2500);
                // The same item live, its slide turned: the preview stays. A send starts at the slide shown.
                form.CopyPreviewToOutput();
                await Settle(500);
                int sent = Gf.OutputItem.CurSlide;
                double asSent = 255; // (what goes out looks like the picture)
                if (Field<ImageTransitionControl>(form, "OutputScreen")!.NewCombinedImage is Image output && thumb.Image is Bitmap large)
                {
                    using var shrunk = FrmMain.Shrunk(output, large.Size);
                    asSent = Apart(large, shrunk);
                }
                Go(count);
                await Until(() => Shows(count), 3000);
                string picture = Hash(thumb.Image!);
                form.MoveToSlide(Gf.OutputItem, KeyDirection.FirstOne);
                form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
                await Settle(1500);
                A079(none && then && sent == 3 && asSent < 4 && Gf.OutputItem.CurSlide == 2 && Gf.PreviewItem.CurSlide == count && Shows(count) && Hash(thumb.Image!) == picture,
                    $"{kind}: slide 3 not drawn yet leaves the background beside '3/{count}' ({none}), then its picture ({then}); sent, the output starts at slide {sent}, its picture {asSent:0.0} off the panel's; " +
                    $"slide {count} picked and the live one turned to {Gf.OutputItem.CurSlide}: the preview on {Gf.PreviewItem.CurSlide}, '{position.Text}', its picture the same ({Hash(thumb.Image!) == picture})");
                // A double click on the order row: its first click loads the preview again at slide 1, which is what the double click sends.
                var rowAt = order.Items[row].Bounds;
                Mouse(order, "OnMouseUp", 1, rowAt.X + 4, rowAt.Y + 2);
                bool first = await Soon(() => Shows(1), 3000);
                form.CopyPreviewToOutput();
                await Settle(500);
                A079(first && Gf.OutputItem.CurSlide == 1, $"{kind}: a click on its order row (a double click's first) takes the preview and its picture to slide 1 ({first}); sent, the output starts at slide {Gf.OutputItem.CurSlide}");
            }
        }
        finally
        {
            SetField(form, "_drawingNextSlide", false);
            form.SetSlidesRowShown(rowAtStart);
            form.SetItemSettingsShown(pinned);
            await Settle(500);
        }
    }

    // Run in the liveview phase's own list of three songs, with the slides row on.
    private static async Task A079LivePicture(FrmMain form)
    {
        Stage("a079 live picture");
        if (LivePictureButton(form) is not { } button) { A079(false, "no button to hide the live picture"); return; }
        var split = Field<SplitContainer>(form, "splitContainerOutput")!;
        var rows = Field<Control>(form, "panel2")!;
        var list = Field<LyricsSlidePanel>(form, "flowLayoutOutputLyrics")!;
        var order = Field<ListView>(form, "WorshipListItems")!;
        var output = Field<ImageTransitionControl>(form, "OutputScreen")!;
        int start = split.SplitterDistance;
        if (form.CaptionTabShown) form.ShowCaptionTab(false);
        order.SelectedItems.Clear();
        order.Items[0].Selected = order.Items[0].Focused = true;
        Mouse(order, "OnMouseUp", 1, order.Items[0].Bounds.X + 4, order.Items[0].Bounds.Y + 2);
        form.CopyPreviewToOutput();
        await Settle(800);
        form.MoveToSlide(Gf.OutputItem, KeyDirection.LastOne);
        await Settle(800);
        try
        {
            // At once; the height to the list; the button in its place; the keyboard where it was (the live list, the order).
            string shownFault = LiveColumnFault(form);
            var place = OnScreen(button);
            int listHeight = list.Height, picture = Field<Control>(form, "panelOutputBottom")!.Height;
            A079(shownFault == "" && !PictureHidden(form), $"the picture shown, '{button.Text}' in the live title's band: {(shownFault == "" ? "all in place" : shownFault)}");
            GalleryShot(form, "FrmMain-a079-shown", "a079: the live picture shown");
            list.Controls.OfType<RichTextBox>().First(box => Equals(box.Tag, Gf.OutputItem.CurSlide)).Focus();
            await Settle(200);
            bool inList = list.ContainsFocus;
            var watch = Stopwatch.StartNew();
            Press(button);
            long took = watch.ElapsedMilliseconds;
            string hiddenFault = LiveColumnFault(form);
            int lines = split.SplitterDistance;
            A079(PictureHidden(form) && hiddenFault == "" && list.Height == listHeight + picture + split.SplitterWidth && OnScreen(button) == place,
                $"one press hides it in {took} ms: the list {listHeight} -> {list.Height} px (the picture was {picture}, the splitter {split.SplitterWidth}), the button where it was, {place} -> {OnScreen(button)}; {(hiddenFault == "" ? "all in place" : hiddenFault)}");
            A079(inList && list.ContainsFocus && LiveLineInView(form, out string how), $"the keyboard stays in the live list ({inList}, {list.ContainsFocus}), the live line in view: {(LiveLineInView(form, out how), how)}");
            GalleryShot(form, "FrmMain-a079-hidden", "a079: the live picture hidden, a song in the output");
            form.MoveToSlide(Gf.OutputItem, KeyDirection.FirstOne);
            await Settle(400);
            bool first = LiveLineInView(form, out string firstHow);
            form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
            await Settle(400);
            A079(first && Gf.OutputItem.CurSlide == 2 && LiveLineInView(form, out how), $"hidden, the slides turn and the live line follows: {firstHow}; then {(LiveLineInView(form, out how), how)}");
            order.Focus();
            await Settle(200);
            Press(button);
            string againFault = LiveColumnFault(form);
            A079(!PictureHidden(form) && againFault == "" && OnScreen(button) == place && split.SplitterDistance == lines && order.Focused && output.Visible && LiveLineInView(form, out how),
                $"a press shows it again at the height before: the list {split.SplitterDistance} (was {lines}), the button where it was ({OnScreen(button)}), the keyboard in the worship list ({order.Focused}), {(againFault == "" ? "all in place" : againFault)}");

            // A height set by hand: back after hiding, and the one saved by a close while hidden.
            split.SplitterDistance = lines - form.LogicalToDeviceUnits(90);
            int byHand = split.SplitterDistance;
            Press(button);
            await Settle(300);
            int saved = (int)typeof(FrmMain).GetMethod("OutputLyricsToSave", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null)!;
            Call(form, "SaveLiveViewState");
            int savedState = RegUtil.GetRegValue("settings", "LivePictureShown", -1);
            Press(button);
            await Settle(300);
            Call(form, "SaveLiveViewState");
            A079(saved == byHand && split.SplitterDistance == byHand && savedState == 0 && RegUtil.GetRegValue("settings", "LivePictureShown", -1) == 1,
                $"the list at {byHand} by hand: a close while hidden saves {saved}, shown again {split.SplitterDistance}; the state saved {savedState} hidden, {RegUtil.GetRegValue("settings", "LivePictureShown", -1)} shown");
            for (int i = 0; i < 10; i++) Press(button);
            A079(split.SplitterDistance == byHand && !PictureHidden(form), $"ten presses on: still {split.SplitterDistance} (no drift)");

            // The window made lower while hidden: the height goes with the column's, as the splitter's does.
            Press(button);
            var bounds = form.Bounds;
            var state = form.WindowState;
            int column = split.Height;
            form.WindowState = FormWindowState.Normal;
            form.Bounds = new Rectangle(bounds.X, bounds.Y, bounds.Width, bounds.Height - form.LogicalToDeviceUnits(150));
            await Settle(600);
            string lowFault = LiveColumnFault(form);
            int lowColumn = split.Height;
            Press(button);
            int low = split.SplitterDistance;
            form.Bounds = bounds;
            form.WindowState = state;
            await Settle(600);
            A079(lowFault == "" && lowColumn < column && Math.Abs(low - (double)byHand * lowColumn / column) <= 1,
                $"the window lower while hidden (the column {column} -> {lowColumn}): the list comes back at {low}, in step with it; {(lowFault == "" ? "all in place" : lowFault)}");

            // The slides row and its rows changed while hidden: the list takes the rest, the fit waits for the picture.
            split.SplitterDistance = byHand;
            Press(button);
            bool rowOn = form.SlidesRowOn;
            form.SetSlidesRowShown(!rowOn);
            await Settle(600);
            form.SetSlidesRowShown(rowOn);
            await Settle(600);
            bool waits = Field<bool>(form, "_fitOutputWhenShown"), stillHidden = PictureHidden(form);
            string rowFault = LiveColumnFault(form);
            int toSave = (int)typeof(FrmMain).GetMethod("OutputLyricsToSave", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, null)!;
            GalleryShot(form, "FrmMain-a079-hidden-slides-row", "a079: the live picture hidden with the slides row on");
            Press(button);
            await Settle(300);
            int fitted = split.SplitterDistance;
            Call(form, "FitOutputPicture");
            A079(waits && stillHidden && rowFault == "" && fitted == split.SplitterDistance && toSave == fitted && !Field<bool>(form, "_fitOutputWhenShown"),
                $"the slides row off and on while hidden: the picture stays hidden and its fit waits ({waits}); shown, it is fitted once: {fitted} (the fit itself {split.SplitterDistance}, a close would save {toSave}); {(rowFault == "" ? "all in place" : rowFault)}");

            // The caption tab over it and back: still hidden, in place; the strip's picture is there.
            split.SplitterDistance = byHand;
            Press(button);
            if (form.CaptionTab != null)
            {
                form.ShowCaptionTab(true);
                await Settle(800);
                var thumb = Field<PictureBox>(form, "_nextThumb")!;
                bool strip = thumb.Visible && thumb.Image is Bitmap small && HasContent(small, out _);
                GalleryShot(form, "FrmMain-a079-hidden-captiontab", "a079: the caption tab with the live picture hidden");
                form.ShowCaptionTab(false);
                await Settle(800);
                string backFault = LiveColumnFault(form);
                A079(strip && PictureHidden(form) && backFault == "" && split.SplitterDistance == byHand,
                    $"the caption tab over it and back: the strip's picture there ({strip}), still hidden, the list's height kept ({split.SplitterDistance}); {(backFault == "" ? "all in place" : backFault)}");
            }
            Press(button);

            await A079Show(form, button, output);
        }
        finally
        {
            if (PictureHidden(form)) Press(button);
            split.SplitterDistance = start;
            await Settle(300);
        }
    }

    // The columns by their places on the screen: worship list, item settings panel (or its rail), live column; the fold and
    // the unfold icon at one place, the panel back at its width, the worship list's column and the live column's left edge as
    // they should be; the peek over the live column, which does not move. Sets the panel as it was.
    private static async Task A079Columns(FrmMain form)
    {
        Stage("a079 columns");
        bool pinned = form.ItemSettingsShown;
        var main = Field<SplitContainer>(form, "splitContainerMain")!;
        var live = Field<SplitContainer>(form, "splitContainer2")!;
        var panel = Field<Panel>(form, "_settingsPanel")!;
        var rail = Field<Panel>(form, "_settingsRail")!;
        var fold = Field<Button>(form, "_settingsToggle")!;
        var unfold = (Button)rail.Controls.Find("itemSettingsRailOpen", true).Single();
        if (form.CaptionTabShown) form.ShowCaptionTab(false);
        form.SetItemSettingsShown(true);
        await Settle(500);
        int width = panel.Width, listColumn = main.Panel1.Width;
        Rectangle foldAt = OnScreen(fold), liveAt = OnScreen(live);
        // 2.7: the strip with the panel; the send buttons at one place open and folded; the picture's size and the list's.
        var thumb = Field<PictureBox>(form, "_nextThumb")!;
        // a088: copy and start the show stand on the open panel's tab row, right of the tabs; folded, in the strip's row.
        (Rectangle, Rectangle) Sends() => (OnScreen(Field<Button>(form, "_previousSend")!), OnScreen(Field<Button>(form, "_nextSend")!));
        Rectangle CopyAt() => OnScreen(Field<Button>(form, "_copySend")!);
        Rectangle ShowAt() => OnScreen(Field<Button>(form, "_showSend")!);
        bool WaysOnTabs() => OnScreen(Field<Panel>(form, "_settingsTabs")!) is var row && row.Contains(CopyAt()) && row.Contains(ShowAt())
            && OnScreen(Field<RadioButton>(form, "IndradioButtonInfo")!).Right <= CopyAt().Left && CopyAt().Right <= ShowAt().Left;
        var sendsOpen = Sends();
        bool waysOpen = WaysOnTabs();
        bool stripOpen = StripInPlace(form);
        await Until(() => thumb.Image != null, 3000);
        Rectangle large = OnScreen(thumb);
        Size drawn = thumb.Image?.Size ?? Size.Empty;
        int listHeight = Field<Control>(form, "panelPreviewTop")!.Height;
        bool largeOk = large.Width > panel.Width * 3 / 4 && large.Height <= panel.Height / 3 && (drawn.Width == large.Width || drawn.Height == large.Height) && listHeight >= form.LogicalToDeviceUnits(170);
        string Places() => $"worship list's column to {OnScreen(main.Panel1).Right}, panel {OnScreen(panel.Visible ? panel : rail)}, live {OnScreen(live)}, window to {OnScreen(form).Right}";
        bool OrderIs(Control middle) => OnScreen(main.Panel1).Right <= OnScreen(middle).Left && OnScreen(middle).Right <= OnScreen(live).Left && OnScreen(middle).Left == OnScreen(main.Panel2).Left
            && OnScreen(live).Right == OnScreen(main.Panel2).Right && OnScreen(middle).Height == OnScreen(main.Panel2).Height;
        string open = Places();
        bool openOk = OrderIs(panel);
        Press(fold);
        await Settle(500);
        string folded = Places();
        Rectangle unfoldAt = OnScreen(unfold);
        bool foldedOk = !form.ItemSettingsShown && OrderIs(rail) && main.Panel1.Width == listColumn;
        var sendsFolded = Sends();
        bool stripFolded = StripInPlace(form);
        bool waysFolded = OnScreen(Field<Panel>(form, "_nextRow")!) is var nextRow && nextRow.Contains(CopyAt()) && nextRow.Contains(ShowAt()) && sendsFolded.Item2.Right <= CopyAt().Left && CopyAt().Right <= ShowAt().Left;
        Press(unfold); // (the same place, the mouse not moved)
        await Settle(500);
        A079(openOk && foldedOk && foldAt == unfoldAt && form.ItemSettingsShown && !form.PeekOpen && panel.Width == width && OnScreen(fold) == foldAt && OnScreen(live) == liveAt && main.Panel1.Width == listColumn,
            $"worship list | item settings | live: {open}; folded: {folded}; the fold icon at {foldAt}, the unfold icon at {unfoldAt}; pressed again the panel is back, " +
            $"{panel.Width} px (was {width}), not floating ({!form.PeekOpen}), the live column {OnScreen(live)}; the worship list's column {main.Panel1.Width} (was {listColumn})");
        A079(stripOpen && stripFolded && StripInPlace(form) && sendsOpen == sendsFolded && Sends() == sendsOpen && largeOk && waysOpen && waysFolded && WaysOnTabs(),
            $"the next strip at the open panel's foot ({stripOpen}) and under the live column folded ({stripFolded}); previous and next at one place: open {sendsOpen}, folded {sendsFolded}, open again {Sends()}; " +
            $"copy and start the show on the open panel's tab row ({waysOpen}, again {WaysOnTabs()}: {CopyAt()} {ShowAt()}) and in the row folded ({waysFolded}); " +
            $"the large picture {large.Size} of the panel's {panel.Size}, drawn at {drawn} ({largeOk}), the list over it {listHeight} px");
        // The first tab's word, and its row whole with the word of either language.
        var tabs = new[] { "IndradioButtonText", "IndradioButtonFormat", "IndradioButtonInfo" }.Select(name => Field<RadioButton>(form, name)!).ToArray();
        string word = tabs[0].Text, railTip = Field<ToolTip>(form, "toolTip1")!.GetToolTip(rail.Controls.Find("itemSettingsRailText", true).Single()) ?? "";
        var rows = new List<string>();
        bool tabsWhole = true;
        foreach (string text in new[] { "Preview", word })
        {
            tabs[0].Text = text;
            await Settle(200);
            tabsWhole &= tabs.All(tab => OnScreen(panel).Contains(OnScreen(tab)) && tab.Width >= TextRenderer.MeasureText(tab.Text, tab.Font).Width)
                && OnScreen(tabs[0]).Right <= OnScreen(tabs[1]).Left && OnScreen(tabs[1]).Right <= OnScreen(tabs[2]).Left;
            rows.Add(string.Join(" ", tabs.Select(tab => $"'{tab.Text}' {tab.Bounds}")));
            GalleryCrop(form, Field<Panel>(form, "_settingsTabs")!, "crop-tabs-" + (text == word ? "ko" : "en"), "a079: the item settings' tabs twice their size");
        }
        A079(word == "미리보기" && railTip == word && tabsWhole, $"the first tab says '{word}', the rail's button '{railTip}'; the row in {OnScreen(panel).Width} px: {string.Join("; ", rows)}");
        Press(fold);
        await Settle(400);
        liveAt = OnScreen(live);
        Press(Field<Panel>(form, "_settingsRailTitle")!);
        await Settle(400);
        bool over = form.PeekOpen && OnScreen(panel).Left == OnScreen(rail).Right && OnScreen(panel).Width == width && OnScreen(live) == liveAt;
        string peek = OnScreen(panel).ToString();
        Control strip = Field<Panel>(form, "_nextStrip")!;
        bool free = OnScreen(panel).Bottom == OnScreen(strip).Top && new[] { "_nextSend", "_previousSend", "_showSend" }.All(name => !PeekFilter(form, Field<Button>(form, name)!, 0x201)) && form.PeekOpen;
        Command(form, Keys.Escape);
        await Settle(400);
        A079(over && free && !form.PeekOpen && !form.ItemSettingsShown, $"the rail's title floats the panel right of the rail ({OnScreen(rail)}) at {peek}, the live column not moved ({liveAt}), down to the strip at {OnScreen(strip).Top}, whose buttons take a press ({free}); Esc closes it ({!form.PeekOpen})");
        form.SetItemSettingsShown(pinned);
        await Settle(500);
    }

    // The strip's two send buttons: side by side at its left, at the same places whatever the title, the picture or F11's
    // meaning (next, again); the gap between them small, and wider than any other.
    private static async Task A079Strip(FrmMain form, string where)
    {
        var strip = Field<Panel>(form, "_nextStrip")!;
        var previous = Field<Button>(form, "_previousSend")!;
        var next = Field<Button>(form, "_nextSend")!;
        var ways = Field<Button>(form, "_showSend")!; // a081: the row's last icon (copy, then start the show, after next)
        var copy = Field<Button>(form, "_copySend")!;
        var thumb = Field<PictureBox>(form, "_nextThumb")!;
        var title = Field<Label>(form, "_nextTitle")!;
        var position = Field<Label>(form, "_nextPosition")!;
        var refresh = typeof(FrmMain).GetMethod("RefreshNextStrip", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var tips = Field<ToolTip>(form, "toolTip1")!;
        string longTitle = string.Concat(Enumerable.Repeat("아주 긴 예배 항목의 제목 ", 30));
        // (a deck whose picture never comes, at a slide no other deck left a picture of: the strip without a picture)
        SongSettings Item(string name) => new() { Type = "P", ItemID = "P" + Path.Combine(Path.GetTempPath(), "a079-missing.pptx"), Title = name, TotalSlides = 99, CurSlide = 99 };
        var seen = new List<string>();
        var places = new HashSet<(Rectangle, Rectangle)>();
        var faults = new List<string>();
        bool withoutPicture = false;
        string nextTip = "", againTip = "";
        (int, int) nextIcon = default, againIcon = default;
        (int, int) Ink(Button button) { if (button.Image == null) return default; using var icon = new Bitmap(button.Image); return (icon.Width, Hash(icon).GetHashCode()); }
        foreach (var (name, item, live) in new[] { ("as it is", Gf.PreviewItem, false), ("short", Item("짧음"), false), ("long", Item(longTitle), false), ("long, live", Item(longTitle), true) })
        {
            refresh.Invoke(form, [item, live]);
            await Settle(100);
            places.Add((OnScreen(previous), OnScreen(next)));
            if (live) (againTip, againIcon) = (next.AccessibleName, Ink(next)); else (nextTip, nextIcon) = (next.AccessibleName, Ink(next));
            // a088: copy and start the show on the open panel's tab row
            var waysHome = OnScreen(form.ItemSettingsShown ? Field<Panel>(form, "_settingsTabs")! : strip);
            if (!OnScreen(strip).Contains(OnScreen(previous)) || !OnScreen(strip).Contains(OnScreen(next)) || !waysHome.Contains(OnScreen(ways)) || !waysHome.Contains(OnScreen(copy))) faults.Add(name + ": a button not whole in its place");
            if (OnScreen(position).Right > OnScreen(strip).Right || position.Left != title.Right) faults.Add($"{name}: the position {OnScreen(position)} after the title {OnScreen(title)}");
            if (tips.GetToolTip(title) is not { } tip || !tip.Contains(item.Title)) faults.Add(name + ": the title's tooltip has not the whole title");
            withoutPicture |= thumb.Image == null;
            seen.Add($"{name} (picture {thumb.Image != null}): {OnScreen(previous)} {OnScreen(next)}");
            if (name == "long") GalleryShot(form, "FrmMain-a079-strip-long-" + where, "a079: the strip with a long title and no picture, " + where);
        }
        SetField(form, "_liveViewKey", null);
        Call(form, "RefreshLiveView");
        await Settle(300);
        // (the picture after the buttons, or over them at the open panel's foot: then the words come next)
        Control after = form.ItemSettingsShown && Field<Panel>(form, "_nextRow") != null ? Field<Control>(form, "_nextText")! : thumb;
        // a088: with the panel open the row is previous, next and the words; copy and start the show stand right of the tabs.
        bool onTabs = form.ItemSettingsShown;
        int gap = OnScreen(next).Left - OnScreen(previous).Right, waysGap = onTabs ? 0 : Math.Max(OnScreen(copy).Left - OnScreen(next).Right, OnScreen(ways).Left - OnScreen(copy).Right),
            thumbGap = OnScreen(after).Left - OnScreen(onTabs ? next : ways).Right;
        bool order = OnScreen(previous).Right < OnScreen(next).Left && OnScreen(copy).Right <= OnScreen(ways).Left && (onTabs
            ? OnScreen(next).Right <= OnScreen(after).Left && OnScreen(Field<RadioButton>(form, "IndradioButtonInfo")!).Right <= OnScreen(copy).Left
            : OnScreen(next).Right <= OnScreen(copy).Left && OnScreen(ways).Right <= OnScreen(after).Left);
        A079(places.Count == 1 && faults.Count == 0 && withoutPicture && order && gap is > 0 and < 40 && gap > waysGap && gap > thumbGap && previous.Size == next.Size && next.Size == copy.Size && copy.Size == ways.Size && next.Width >= 28
                && previous.Text == "" && next.Text == "" && nextTip == "다음 송출: 출력으로 복사하고 다음으로" && againTip == "다시 송출: 출력으로 복사하고 다음으로" && nextIcon != againIcon && previous.AccessibleName == "이전 송출 (Shift+F11)"
                && tips.GetToolTip(previous) == previous.AccessibleName && tips.GetToolTip(next) == next.AccessibleName,
            $"{where}, the strip: previous, next, {(onTabs ? "the words (copy and start the show on the tab row)" : "copy, start the show, the picture")} from the left, the four icons of {next.Size} at one place: {string.Join("; ", seen)}; " +
            $"apart {gap} px (the others at most {waysGap}, to the picture {thumbGap}); '{previous.AccessibleName}', '{nextTip}', '{againTip}' with another icon ({nextIcon != againIcon}); {string.Join("; ", faults)}");
    }

    // A part of the main form twice its size, for the icons.
    private static void GalleryCrop(FrmMain form, Control part, string name, string note)
    {
        try
        {
            EnsureGalleryDir();
            Axicultus.Interop.DesktopWindows.GetWindowRect(form.Handle, out var bounds);
            using var whole = new Bitmap(bounds.Width, bounds.Height);
            using (var graphics = Graphics.FromImage(whole))
            {
                IntPtr dc = graphics.GetHdc();
                try { PrintWindow(form.Handle, dc, 2); }
                finally { graphics.ReleaseHdc(dc); }
            }
            var at = OnScreen(part);
            at.Offset(-bounds.X, -bounds.Y);
            at.Intersect(new Rectangle(0, 0, whole.Width, whole.Height));
            using var twice = new Bitmap(at.Width * 2, at.Height * 2);
            using (var graphics = Graphics.FromImage(twice))
            {
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                graphics.DrawImage(whole, new Rectangle(Point.Empty, twice.Size), at, GraphicsUnit.Pixel);
            }
            twice.Save(Path.Combine(_galleryDir, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
            GalleryManifest.AppendLine($"{name}.png\t{name}\t{twice.Width}x{twice.Height}\t{note}");
        }
        catch (Exception ex) { HarnessError("the gallery crop " + name, ex); }
    }

    // The whole main window on both tabs with the panel open, folded and floating, at the gallery's and the least width.
    private static async Task A079Windows(FrmMain form)
    {
        Stage("a079 windows");
        bool pinned = form.ItemSettingsShown;
        var bounds = form.Bounds;
        try
        {
            foreach (bool least in new[] { false, true })
            {
                foreach (string panel in new[] { "open", "folded", "floating" })
                {
                    form.SetItemSettingsShown(panel == "open");
                    await Settle(300);
                    form.Width = least ? 1 : bounds.Width; // (1: the form takes its least)
                    await Settle(700);
                    foreach (bool captions in form.CaptionTab == null ? new[] { false } : [false, true])
                    {
                        form.ShowCaptionTab(captions);
                        await Settle(700);
                        if (panel == "floating") Press(Field<Panel>(form, "_settingsRailTitle")!);
                        await Settle(500);
                        string where = $"{(captions ? "captions" : "live")}-{panel}{(least ? "-least" : "")}";
                        GalleryShot(form, "FrmMain-a079-window-" + where, $"a079: the {(captions ? "caption" : "live")} tab, the item settings {panel}, {(least ? "the least width" : "the gallery's width")} ({form.Width} px)");
                        if (panel == "floating") Command(form, Keys.Escape);
                        if (panel != "floating") await A079Strip(form, where);
                        if (panel == "open")
                        {
                            GalleryCrop(form, Field<Panel>(form, "_nextStrip")!, "crop-strip-" + where, "a079: the next strip twice its size");
                            if (!captions) GalleryCrop(form, Field<Control>(form, "panel10")!, "crop-band-" + where, "a079: the live title's band twice its size");
                        }
                    }
                    form.ShowCaptionTab(false);
                }
                await A079Columns(form);
            }
        }
        finally
        {
            form.ShowCaptionTab(false);
            form.Bounds = bounds;
            form.SetItemSettingsShown(pinned);
            await Settle(500);
        }
    }

    // With the show on: the front screen the same hidden as shown, the slides turning, and the reference alert.
    private static async Task A079Show(FrmMain form, Button button, ImageTransitionControl output)
    {
        var display = DisplayInfo.ResolveLaunchDisplays();
        if (!display.Enabled || !display.IsDual) { Log("A079", $"NOTE SKIPPED the show part: no dual-monitor output in the copy ({display})"); return; }
        var goLive = typeof(FrmMain).GetMethod("GoLive", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(bool)])!;
        int duration = Gf.ReferenceAlert.Duration;
        try
        {
            Step("a079 go live");
            goLive.Invoke(form, [true]);
            if (!await Until(() => Gf.Show.Running && Field<FrmLaunchShow>(form, "LiveShow") is { Visible: true }, 10_000)) { A079(false, "the show started within 10 s"); return; }
            await Settle(2000);
            var show = Field<FrmLaunchShow>(form, "LiveShow")!;
            var front = Field<ImageTransitionControl>(show, "LiveScreen")!;
            form.MoveToSlide(Gf.OutputItem, KeyDirection.FirstOne);
            form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
            await Settle(2500);
            string before = FrontPicture(front);
            using var screenBefore = ScreenShot(show.Bounds, "a079-front-shown");
            Press(button);
            string at = FrontPicture(front);
            await Settle(800);
            using var screenAfter = ScreenShot(show.Bounds, "a079-front-hidden");
            string screens = screenBefore == null || screenAfter == null ? "not captured" : OneColour(screenBefore) ? "NOT CHECKED: one colour (the display asleep?)" : $"{Compare(screenBefore, screenAfter).Differ} pixel(s) differ";
            A079(before == at && before == FrontPicture(front) && (screens.StartsWith('0') || screens.StartsWith("NOT")) && Gf.LiveItem.CurSlide == 2,
                $"hidden on air: the front screen's picture unchanged ({before}, {at}); on the screen {screens}; slide {Gf.LiveItem.CurSlide}");
            GalleryShot(form, "FrmMain-a079-hidden-on-air", "a079: the live picture hidden while the song is on air");
            form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
            await Settle(2500);
            string hiddenNext = FrontPicture(front);
            int hiddenSlide = Gf.LiveItem.CurSlide;
            Press(button);
            form.MoveToSlide(Gf.OutputItem, KeyDirection.PrevOne);
            await Settle(2500);
            form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
            await Settle(2500);
            A079(hiddenSlide == 3 && hiddenNext != before && hiddenNext == FrontPicture(front),
                $"the next slide goes out hidden as shown: slide {hiddenSlide}, the front screen {before} -> {hiddenNext}, shown {FrontPicture(front)}");

            // The reference alert: what the button and Z do is what the front screen has.
            Gf.ReferenceAlert.Duration = 3;
            async Task<bool> PressAlert()
            {
                form.QueryShowActive();
                await Settle(700);
                return front.RefStatus();
            }
            async Task AlertRounds(string where)
            {
                if (front.RefStatus()) { form.QueryShowActive(); await Settle(500); }
                bool on = await PressAlert();
                form.MoveToSlide(Gf.OutputItem, Gf.OutputItem.CurSlide > 1 ? KeyDirection.PrevOne : KeyDirection.NextOne); // (a slide turned meanwhile)
                await Settle(400);
                bool off = !await PressAlert(), again = await PressAlert();
                await Settle(3500);
                bool over = !front.RefStatus(), next = await PressAlert();
                form.QueryShowActive();
                await Settle(500);
                A079(on && off && again && over && next && !front.RefStatus(),
                    $"{where}, the reference alert: a press shows it ({on}), one after a slide was turned hides it ({off}), one shows it ({again}), its time runs out ({over}), the next press shows it ({next}), one hides it ({!front.RefStatus()})");
            }
            await AlertRounds("the picture shown");
            Press(button);
            await AlertRounds("the picture hidden");
            Press(button);
            if (form.CaptionTab != null)
            {
                // The bug of before a079: it runs, the caption tab opens over the picture, its time runs out.
                bool on = await PressAlert();
                form.ShowCaptionTab(true);
                await Settle(4000);
                bool over = !front.RefStatus(), next = await PressAlert();
                A079(on && over && next, $"it runs ({on}), the caption tab opens, its time runs out ({over}): the next press shows it ({next})");
                await AlertRounds("under the caption tab");
                form.ShowCaptionTab(false);
                await Settle(500);
            }
        }
        catch (Exception ex) { HarnessError("the a079 show part", ex); }
        finally
        {
            Gf.ReferenceAlert.Duration = duration;
            Step("a079 stop");
            if (Gf.Show.Running)
            {
                goLive.Invoke(form, [false]);
                await Until(() => !Gf.Show.Running, 10_000);
                await Settle(1000);
            }
            A079(!Gf.Show.Running, "the show is stopped");
        }
    }

    // In the gallery phase (its window size and the copy's own list): hidden with a passage or text, a PowerPoint deck and a
    // video in the output column, and at the window's least width. No show.
    private static async Task A079Kinds(FrmMain form)
    {
        Stage("a079 kinds");
        if (LivePictureButton(form) is not { } button) return;
        var split = Field<SplitContainer>(form, "splitContainerOutput")!;
        var order = Field<ListView>(form, "WorshipListItems")!;
        int start = split.SplitterDistance;
        async Task Show(string kind, string name, Func<string, bool> row)
        {
            int index = order.Items.Cast<ListViewItem>().ToList().FindIndex(item => item.SubItems.Count > 1 && row(item.SubItems[1].Text));
            if (index < 0) { Log("A079", $"NOTE no {kind} in the copy's worship list"); return; }
            order.SelectedItems.Clear();
            order.Items[index].Selected = order.Items[index].Focused = true;
            Mouse(order, "OnMouseUp", 1, order.Items[index].Bounds.X + 4, order.Items[index].Bounds.Y + 2);
            await Settle(1500);
            form.CopyPreviewToOutput();
            await Until(() => Gf.OutputItem.ItemID == Gf.PreviewItem.ItemID, 60_000);
            await Settle(2500);
            if (!PictureHidden(form)) Press(button);
            form.MoveToSlide(Gf.OutputItem, KeyDirection.LastOne);
            await Settle(1500);
            bool hidden = PictureHidden(form);
            bool whole = LiveLineInView(form, out string how);
            string fault = LiveColumnFault(form);
            GalleryShot(form, "FrmMain-a079-hidden-" + name, $"a079: the live picture hidden, {kind} in the output");
            Press(button);
            await Settle(500);
            bool shown = LiveLineInView(form, out string shownHow);
            string shownFault = LiveColumnFault(form);
            GalleryShot(form, "FrmMain-a079-shown-" + name, $"a079: the live picture shown again, {kind} in the output");
            A079(hidden && !PictureHidden(form) && whole && shown && fault == "" && shownFault == "", $"{kind}: hidden, the live line marked and in view ({how}){(fault == "" ? "" : "; " + fault)}; shown again ({shownHow}){(shownFault == "" ? "" : "; " + shownFault)}");
        }
        try
        {
            await Show("a Bible passage", "bible", id => id.StartsWith('B'));
            await Show("a text", "text", id => id.StartsWith('T'));
            await Show("a PowerPoint deck", "ppt", id => id.StartsWith('P') && id.EndsWith(".pptx", StringComparison.OrdinalIgnoreCase) && File.Exists(id[1..]));

            // A video in the output column (no file: nothing plays; the show is off).
            string video = Path.Combine(Path.GetTempPath(), "a079 video.mp4");
            object?[] load = [Gf.PreviewItem, "M" + video, "", 1, "a079 video", false];
            typeof(FrmMain).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic).First(m => m.Name == "LoadItem" && m.GetParameters().Length == load.Length).Invoke(form, load);
            await Settle(1000);
            form.CopyPreviewToOutput();
            await Settle(1500);
            Press(button);
            await Settle(500);
            string fault = LiveColumnFault(form);
            A079(fault == "" && PictureHidden(form) && Gf.OutputItem.Type == "M", $"a video in the output ('{Gf.OutputItem.Title}'): hidden, {(fault == "" ? "all in place" : fault)}; {(LiveLineInView(form, out string how), how)}");
            GalleryShot(form, "FrmMain-a079-hidden-video", "a079: the live picture hidden, a video in the output");

            // The least width, hidden and shown, a song with its verse buttons in the output.
            await Show("a song", "song", id => id.StartsWith('D'));
            var bounds = form.Bounds;
            if (!PictureHidden(form)) Press(button);
            form.Width = form.MinimumSize.Width;
            await Settle(800);
            string narrow = LiveColumnFault(form), says = button.Text;
            GalleryShot(form, "FrmMain-a079-narrow-hidden", "a079: the least window width, the live picture hidden");
            Press(button);
            await Settle(500);
            string narrowShown = LiveColumnFault(form);
            GalleryShot(form, "FrmMain-a079-narrow-shown", "a079: the least window width, the live picture shown");
            A079(narrow == "" && narrowShown == "", $"at the least width ({form.Width} px) the button says '{says}' and covers nothing: {narrow}{narrowShown}");
            form.Bounds = bounds;
            await Settle(500);
        }
        finally
        {
            if (PictureHidden(form)) Press(button);
            split.SplitterDistance = start;
            await Settle(300);
        }
    }

    // "a079kept", a run of its own: the app started with the picture saved as hidden (every run starts from a fresh copy, so the
    // value is written before the main form is made; that a close saves it is checked in A079LivePicture and after this close).
    private static async Task A079Kept(FrmMain form)
    {
        Stage("a079 kept after the restart");
        await Settle(1500);
        var split = Field<SplitContainer>(form, "splitContainerOutput")!;
        if (LivePictureButton(form) is not { } button) { A079(false, "no button to hide the live picture"); return; }
        string fault = LiveColumnFault(form);
        GalleryShot(form, "FrmMain-a079-after-restart", "a079: started with the live picture hidden");
        A079(PictureHidden(form) && fault == "" && button.AccessibleName == UiText.Get(nameof(FrmMain), "LivePictureShow"), $"started hidden, '{button.Text}': {(fault == "" ? "all in place" : fault)}");
        Press(button);
        await Settle(800);
        string shownFault = LiveColumnFault(form);
        LiveColumnHeights.Add(split.Height);
        GalleryShot(form, "FrmMain-a079-after-restart-shown", "a079: started hidden, then shown");
        A079(!PictureHidden(form) && shownFault == "" && SameLiveList(_splittersBefore[2], split.SplitterDistance) != null,
            $"shown, the list is at the height saved before: {split.SplitterDistance} px of {split.Height} (saved {_splittersBefore[2]}: {SameLiveList(_splittersBefore[2], split.SplitterDistance) ?? "another height"}); {(shownFault == "" ? "all in place" : shownFault)}");
        Press(button); // (closed hidden)
        await Settle(500);
    }

    private static void A079AfterClose()
    {
        int lyrics = RegUtil.GetRegValue("settings", Splitters[2], -1), state = RegUtil.GetRegValue("settings", "LivePictureShown", -1);
        A079(state == 0 && SameLiveList(_splittersBefore[2], lyrics) != null, $"closed hidden: saved hidden ({state}) with the list's height of the picture shown, {_splittersBefore[2]} -> {lyrics} ({SameLiveList(_splittersBefore[2], lyrics) ?? "another height"})");
    }
}
