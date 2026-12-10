// The a066 checks of the liveview phase (collapsed-state usability), after the a062 panel checks and before the show part:
// the rails (the header's pictures, nothing clipped, the icons), the live picture refitted on a collapse, the preview title's
// column, the strip's buttons, Ctrl+[ / Ctrl+] from a text box, the peek (opened over the live area without moving it,
// closed by Esc and by a press outside that picks nothing, pinned and saved), the rail's live mark and the strip's
// "live now", the next item's slides under the live picture (NextSlidesChecks.cs), and the live line's bar. No OS input: the
// press outside goes straight to the peek's message filter, the grip and the thumbnails get their mouse events as they raise them.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    // A mouse message to the control's window as the peek's filter gets it (the harness's own input filter drops every real
    // or posted mouse message before the app's filters see it). True when the peek's filter swallows it.
    private static bool PeekFilter(FrmMain form, Control target, int message)
    {
        var filter = Field<IMessageFilter>(form, "_peekClicks")!;
        var m = Message.Create(target.Handle, message, message == 0x202 ? IntPtr.Zero : 1, (IntPtr)((target.Height / 2 << 16) | 12));
        return filter.PreFilterMessage(ref m);
    }

    // A mouse event as the control raises it.
    private static void Mouse(Control target, string handler, int clicks, int x, int y) =>
        typeof(Control).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(target, [new MouseEventArgs(MouseButtons.Left, clicks, x, y, 0)]);

    private static async Task CollapsedChecks(FrmMain form, ListView list, Action<bool, string> Ok, Action<int> Pick, Func<SongSettings, string> Key, Func<int, string> Row)
    {
        var panel = Field<Panel>(form, "_settingsPanel")!;
        var settingsRail = Field<Panel>(form, "_settingsRail")!;
        var previewRail = Field<Panel>(form, "_previewRail")!;
        var panes = Field<SplitContainer>(form, "splitContainer2")!;
        var outputSplit = Field<SplitContainer>(form, "splitContainerOutput")!;
        var previewSplit = Field<SplitContainer>(form, "splitContainerPreview")!;
        var holder = Field<Control>(form, "OutputHolder")!;
        var bottom = Field<Control>(form, "panelOutputBottom")!;
        var lyrics = Field<LyricsSlidePanel>(form, "flowLayoutOutputLyrics")!;
        var previewLyrics = Field<LyricsSlidePanel>(form, "flowLayoutPreviewLyrics")!;
        var title = Field<ListView>(form, "PreviewPanelDisplayName")!;
        var strip = Field<Panel>(form, "_nextStrip")!;
        var thumb = Field<PictureBox>(form, "_nextThumb")!;
        var nextHead = Field<Label>(form, "_nextHead")!;
        var nextSend = Field<Button>(form, "_nextSend")!;
        var previousSend = Field<Button>(form, "_previousSend")!;
        var previewToggle = Field<Button>(form, "_previewToggle")!;
        var settingsToggle = Field<Button>(form, "_settingsToggle")!;
        var router = Field<GlobalShortcutRouter>(form, "_globalShortcuts")!;
        var tips = Field<ToolTip>(form, "toolTip1")!;
        int click = SystemInformation.DoubleClickTime + 300;
        bool modern = Gf.OperatorScreen.UseModernMainUi && !SystemInformation.HighContrast;
        Rectangle OnScreen(Control c) => c.RectangleToScreen(c.ClientRectangle);
        Button RailButton(Panel rail, string name) => (Button)rail.Controls.Find(name, true).Single();
        bool TitleFits() => title.Columns[0].Width == Math.Max(0, title.Width - 5);
        string Icon(Button button) => button.Tag is ValueTuple<string, string> icon ? icon.Item1 : "(none)";
        // The picture as wide as the column lets it (90 %), or the live lyrics list at its least height.
        bool Fitted() => holder.Width >= bottom.Width * 18 / 20 - 2 || outputSplit.SplitterDistance <= Math.Max(outputSplit.Panel1MinSize, form.LogicalToDeviceUnits(180)) + 1;
        async Task Layout(bool preview, bool settings)
        {
            form.SetPreviewShown(preview);
            form.SetItemSettingsShown(settings);
            await Settle(500);
        }

        // The output on row 1, the preview on row 2, both pinned; one row of slides under the live picture when collapsed (the default).
        form.SetNextSlideRows(1);
        await Layout(true, true);
        Pick(0);
        form.CopyPreviewToOutput();
        await Settle(800);
        Pick(1);
        await Settle(click);

        // ---- 1.1-1.4, 1.6: the rails, the refitted picture, the title's column, the icons, the strip's buttons ----
        Step("liveview rails");
        bool titleBoth = TitleFits();
        int pictureBoth = holder.Width;
        bool floorBoth = holder.Width < bottom.Width * 18 / 20 - 2; // (fitted at the pin above) the list at its least height
        await Layout(true, false);
        int picturePanel = holder.Width;
        bool fittedPanel = Fitted(), titlePanel = TitleFits();
        await Layout(false, false);
        int pictureNone = holder.Width;
        bool fittedNone = Fitted();
        Call(form, "RefreshLiveView");
        GalleryShot(form, "FrmMain-a066-both-collapsed", "a066: preview and item settings both collapsed to their rails");
        Ok((picturePanel > pictureBoth || floorBoth) && fittedPanel && fittedNone,
            $"a collapse refits the live picture: {pictureBoth} px pinned, {picturePanel} with the panel collapsed, {pictureNone} with both " +
            $"(fitted {fittedPanel}, {fittedNone}; list least-height bound before {floorBoth}; list {outputSplit.SplitterDistance} px)");

        var headers = new[] { "btnToOutput", "btnToOutputMoveNext", "btnToLive" }.Select(name => Field<Button>(form, name)!).ToArray();
        var wrongSends = headers.Where(header => RailButton(previewRail, "previewRail" + header.Name) is var rail
            && (rail.Text.Length > 0 || rail.ImageList != header.ImageList || rail.ImageIndex != header.ImageIndex)).Select(h => h.Name).ToList();
        var clipped = new List<string>();
        foreach (var button in new[] { previewRail, settingsRail }.SelectMany(Descendants).OfType<Button>())
        {
            Size room = button.ClientSize;
            Size picture = button.Image?.Size ?? button.ImageList?.ImageSize ?? Size.Empty;
            if (picture.IsEmpty && button.Text.Length == 0) clipped.Add($"{button.Name}: nothing shown");
            if (picture.Width > room.Width || picture.Height > room.Height) clipped.Add($"{button.Name}: picture {picture} in {room}");
            if (button.Text.Length > 0 && TextRenderer.MeasureText(button.Text, button.Font, Size.Empty, TextFormatFlags.NoPadding).Width > room.Width - 2)
                clipped.Add($"{button.Name}: '{button.Text}' wider than {room.Width}");
            if (button.Right > button.Parent!.ClientSize.Width || button.Bottom > button.Parent.ClientSize.Height) clipped.Add($"{button.Name}: outside its parent");
        }
        Ok(wrongSends.Count == 0 && clipped.Count == 0 && settingsRail.Width == form.LogicalToDeviceUnits(32) && previewRail.Width == form.LogicalToDeviceUnits(32),
            $"the rails are 32 DIP ({previewRail.Width}, {settingsRail.Width} px); the rail's send buttons have the header's pictures and no text " +
            $"(wrong: {string.Join(", ", wrongSends)}); nothing clipped ({string.Join("; ", clipped)})");

        int buttonHeight = form.LogicalToDeviceUnits(26);
        int stripMiddle = OnScreen(strip).Top + strip.Height / 2;
        var offCentre = new[] { nextSend, previousSend }.Where(b => b.Height != buttonHeight || Math.Abs(OnScreen(b).Top + b.Height / 2 - stripMiddle) > 1
                || b.Parent!.Width < b.Width || b.Width < TextRenderer.MeasureText(b.Text, b.Font).Width || !OnScreen(strip).Contains(OnScreen(b)))
            .Select(b => $"{b.Name} {b.Size} at {OnScreen(b)} in a {b.Parent!.Width} px host (strip {OnScreen(strip)}, middle {stripMiddle})").ToList();
        bool stripCollapsed = strip.Height == form.LogicalToDeviceUnits(56) && !thumb.Visible; // the slides under the live picture: no thumbnail
        bool icons = Icon(previewToggle) == "chevron_left" && Icon(settingsToggle) == "panel_right_contract"
            && Icon(RailButton(previewRail, "previewExpand")) == "chevron_right" && Icon(RailButton(settingsRail, "itemSettingsRailOpen")) == "panel_right_expand"
            && new[] { previewToggle, settingsToggle, RailButton(previewRail, "previewExpand"), RailButton(settingsRail, "itemSettingsRailOpen") }.All(b => b.Image != null && b.Text.Length == 0);
        await Layout(true, true);
        bool stripBack = strip.Height == form.LogicalToDeviceUnits(56) && thumb.Visible && thumb.Width == (strip.Height - strip.Padding.Vertical) * 16 / 9;
        Ok(offCentre.Count == 0 && stripCollapsed && stripBack && icons && titleBoth && titlePanel && TitleFits(),
            $"the strip's buttons are 26 DIP, whole and shown, in its middle ({string.Join("; ", offCentre)}); the strip is 56 DIP with its 16:9 thumbnail, the preview " +
            $"collapsed without its thumbnail ({stripCollapsed}) and shown ({stripBack}); the toggles are Fluent icons ({icons}); the preview title's column fills it " +
            $"({titleBoth}, {titlePanel}, {TitleFits()}: {title.Columns[0].Width} of {title.Width})");

        // ---- the next item's slides under the live picture while the preview is collapsed (NextSlidesChecks.cs) ----
        await NextSlidesChecks(form, list, Ok, Pick, Key, Fitted);
        Pick(1);
        await Settle(click);

        // ---- 1.5: Ctrl+[ and Ctrl+] from a text box ----
        Step("liveview ctrl+brackets");
        var search = Field<ToolStripTextBox>(form, "Main_UnifiedSearch")!;
        var previewMenu = Field<ToolStripMenuItem>(form, "Menu_PreviewPane")!;
        var settingsMenu = Field<ToolStripMenuItem>(form, "Menu_ItemSettingsPanel")!;
        search.Focus();
        await Settle(200);
        bool inText = search.Focused;
        bool tookPreview = Command(form, Keys.Control | Keys.OemOpenBrackets);
        await Settle(400);
        bool previewOff = !form.PreviewShown;
        bool tookPanel = Command(form, Keys.Control | Keys.OemCloseBrackets);
        await Settle(400);
        bool panelOff = !form.ItemSettingsShown;
        Command(form, Keys.Control | Keys.OemOpenBrackets);
        Command(form, Keys.Control | Keys.OemCloseBrackets);
        await Settle(500);
        bool shown = (tips.GetToolTip(previewToggle) ?? "").Contains("Ctrl+[") && (tips.GetToolTip(settingsToggle) ?? "").Contains("Ctrl+]")
            && previewMenu.ShortcutKeyDisplayString == "Ctrl+[" && settingsMenu.ShortcutKeyDisplayString == "Ctrl+]";
        Ok(inText && tookPreview && previewOff && tookPanel && panelOff && form.PreviewShown && form.ItemSettingsShown && search.Text.Length == 0 && shown,
            $"from the search box ({inText}) Ctrl+[ collapses the preview ({tookPreview}, {previewOff}) and Ctrl+] the item settings ({tookPanel}, {panelOff}), " +
            $"both back after again ({form.PreviewShown}, {form.ItemSettingsShown}), nothing typed ('{search.Text}'); shown in the menu and tooltips ({shown})");
        list.Focus();
        await Settle(200);

        // ---- 2.1-2.3: the item settings peek: over the live area, Esc, a press outside ----
        Step("liveview peek panel");
        await Layout(true, false);
        list.Focus();
        await Settle(200);
        Rectangle pictureAt = OnScreen(holder), lyricsAt = OnScreen(lyrics);
        bool listFocused = list.Focused;
        Press(RailButton(settingsRail, "itemSettingsRailFormat"));
        await Settle(500);
        bool opened = form.PeekOpen && panel.Visible && panel.Dock == DockStyle.None && panel.Right == settingsRail.Left
            && Field<RadioButton>(form, "IndradioButtonFormat")!.Checked && Icon(settingsToggle) == "pin"
            && (router.InPeek() || Form.ActiveForm != form); // (the hook's guard holds while the main window is the active one)
        bool unmoved = OnScreen(holder) == pictureAt && OnScreen(lyrics) == lyricsAt;
        GalleryShot(form, "FrmMain-a066-peek-panel", "a066: item settings opened over the live area (peek) on the Format tab");
        Field<RadioButton>(form, "IndradioButtonText")!.PerformClick();
        await Settle(300);
        bool taken = Command(form, Keys.Escape);
        await Settle(300);
        bool escClosed = taken && !form.PeekOpen && !panel.Visible && !router.InPeek() && settingsRail.Visible;
        bool focusBack = !listFocused || list.Focused;
        Ok(opened && unmoved && escClosed && focusBack,
            $"a rail tab opens the panel over the live area on its tab ({opened}) without moving the live picture or list ({unmoved}); while it is open " +
            $"the media hook leaves Esc alone; Esc closes it ({escClosed}) and the keyboard is back in the worship list ({focusBack}, focused before {listFocused})");

        Step("liveview peek outside press");
        if (Gf.OutputItem.CurSlide != 1)
        {
            form.MoveToSlide(Gf.OutputItem, KeyDirection.FirstOne);
            await Settle(300);
        }
        Press(RailButton(settingsRail, "itemSettingsRailOpen"));
        await Settle(400);
        bool reopened = form.PeekOpen;
        int slideBefore = Gf.OutputItem.CurSlide;
        string outputBefore = Key(Gf.OutputItem), previewBefore = Key(Gf.PreviewItem);
        var box = lyrics.Controls.OfType<RichTextBox>().FirstOrDefault(b => b.Tag is int n && n != slideBefore && lyrics.ClientRectangle.IntersectsWith(b.Bounds));
        bool swallowed = false, real = false;
        int target = box?.Tag is int number ? number : -1;
        if (box != null)
        {
            bool down = PeekFilter(form, box, 0x201), up = PeekFilter(form, box, 0x202);
            await Settle(click);
            swallowed = down && up && !form.PeekOpen && Gf.OutputItem.CurSlide == slideBefore && Key(Gf.OutputItem) == outputBefore && Key(Gf.PreviewItem) == previewBefore;
            // With no peek open the same press passes (it reaches the line, which moves the output).
            real = !PeekFilter(form, box, 0x201) && !PeekFilter(form, box, 0x202);
        }
        Ok(reopened && swallowed && real,
            $"a press on line {target} of the live lyrics list while the peek is open closes it and changes nothing ({swallowed}: output {Key(Gf.OutputItem)} " +
            $"slide {Gf.OutputItem.CurSlide}, was {outputBefore} slide {slideBefore}; preview {Key(Gf.PreviewItem)}); the same press with no peek open passes to the line ({real})");

        // ---- the preview peek, and both pins (saved) ----
        Step("liveview peek preview");
        await Layout(false, false);
        pictureAt = OnScreen(holder);
        lyricsAt = OnScreen(lyrics);
        Press(RailButton(previewRail, "previewExpand"));
        await Settle(500);
        bool previewOpen = form.PeekOpen && previewSplit.Parent?.Name == "previewPeek" && Field<Control>(form, "PreviewScreen")!.Visible
            && !form.PreviewShown && Icon(previewToggle) == "pin" && OnScreen(holder) == pictureAt && OnScreen(lyrics) == lyricsAt;
        GalleryShot(form, "FrmMain-a066-peek-preview", "a066: preview opened over the live area (peek), its pin in the header");
        Press(previewToggle);
        await Settle(500);
        Call(form, "SaveLiveViewState");
        bool previewPinned = form.PreviewShown && !form.PeekOpen && previewSplit.Parent == panes.Panel1 && RegUtil.GetRegValue("settings", "PreviewPaneShown", 0) == 1;
        Press(RailButton(settingsRail, "itemSettingsRailOpen"));
        await Settle(400);
        Press(settingsToggle);
        await Settle(500);
        Call(form, "SaveLiveViewState");
        var area = panel.Parent!;
        bool panelPinned = form.ItemSettingsShown && !form.PeekOpen && panel.Visible && panel.Dock == DockStyle.Right && panel.Right == area.ClientSize.Width
            && panes.Right <= panel.Left && RegUtil.GetRegValue("settings", "ItemSettingsPanelShown", 0) == 1;
        GalleryShot(form, "FrmMain-a066-pinned", "a066: both pinned again from their peeks");
        Ok(previewOpen && previewPinned && panelPinned,
            $"the preview opens over the live area without moving it ({previewOpen}); its pin pins it, saved ({previewPinned}); the panel's pin docks it at the " +
            $"right edge again, saved ({panelPinned}: panel {panel.Left}-{panel.Right} of {area.ClientSize.Width}, panes end {panes.Right})");

        // ---- 3.1, 4.1, 4.2: the live mark on the rail and "live now" in the strip; the thumbnail while the preview is hidden ----
        Step("liveview live now");
        await Layout(false, false);
        Pick(0);
        await Settle(click);
        Call(form, "RefreshLiveView");
        bool railLive = Field<bool>(form, "_previewIsLive");
        bool liveNow = nextHead.Text.StartsWith("지금 송출 중") && nextSend.Text == "다시 송출 (F11)" && railLive;
        GalleryShot(form, "FrmMain-a066-live-collapsed", "a066: the preview item is live: band and word on the rail, 'live now' in the strip (both collapsed, one row)");
        string slidesLive = Field<string>(form, "_nextSlidesKey") ?? "";
        Pick(2);
        await Settle(click + 500);
        Call(form, "RefreshLiveView");
        string slidesNext = Field<string>(form, "_nextSlidesKey") ?? "";
        bool next = nextHead.Text.StartsWith("다음") && nextSend.Text == "다음 송출 (F11)" && !Field<bool>(form, "_previewIsLive");
        GalleryShot(form, "FrmMain-a066-next-collapsed", "a066: another item picked: 'next' in the strip, no live mark (both collapsed, one row)");
        Ok(liveNow && next && slidesLive.Length > 0 && slidesNext.Length > 0 && slidesNext != slidesLive,
            $"the live item: '{(liveNow ? "지금 송출 중" : nextHead.Text)}', the rail marked ({railLive}); another item: '{nextHead.Text}' '{nextSend.Text}' ({next}); " +
            $"the slides under the live picture follow the preview while it is hidden ({slidesLive} -> {slidesNext})");

        // ---- 5.1: the live line's bar, the picked line light ----
        Step("liveview live line");
        await Layout(true, true);
        Pick(1);
        await Settle(click);
        form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
        await Settle(500);
        var liveBox = lyrics.Controls.OfType<RichTextBox>().FirstOrDefault(b => Equals(b.Tag, Gf.OutputItem.CurSlide));
        var pickedBox = previewLyrics.Controls.OfType<RichTextBox>().FirstOrDefault(b => Equals(b.Tag, Gf.PreviewItem.CurSlide));
        bool bar = !modern || liveBox?.Left == form.LogicalToDeviceUnits(4);
        bool light = !modern || !Gf.OperatorScreen.SlideColoursAreDefault || pickedBox == null || pickedBox.BackColor == ModernUiPalette.SelectionTint;
        GalleryShot(form, "FrmMain-a066-live-line", "a066: the live line's bar (live lyrics list) and the light picked line (item settings)");
        Ok(bar && light, $"the live line has its bar (new look {modern}: line at {liveBox?.Left}) and the picked line is light ({pickedBox?.BackColor})");
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var grandchild in Descendants(child)) yield return grandchild;
        }
    }
}
