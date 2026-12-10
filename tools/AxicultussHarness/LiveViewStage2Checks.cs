// The a073 checks of the liveview phase (live view stage 2: no preview column), after the a066 checks and before the show
// part: no column, the live picture as wide as the output column, the next slides always shown, the three send ways in the
// Output menu and under the strip's ▾ (and F8 in the app), the session notes under the worship order, the edit button, the
// verse marks, the big picture on a hover and the preview slide's position in the strip. The start-the-show way is only
// checked to be there (the show part starts the show). The edit button is not pressed (its editor is a modal dialog).
using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;

namespace Harness;

internal static partial class Program
{
    private static readonly string[] SendWays = ["Menu_CopyToOutput", "Menu_CopyToOutputMoveNext", "Menu_CopyToOutputStartShow"];

    // a073 D1: a send way of the Output menu (the preview column's old buttons), as a click on it.
    private static void SendWay(FrmMain form, string name) =>
        Field<ToolStripMenuItem>(form, "Menu_MainOutput")!.DropDownItems.Find(name, false).OfType<ToolStripMenuItem>().Single().PerformClick();

    private static async Task Stage2Checks(FrmMain form, ListView list, Action<bool, string> Ok, Action<int> Pick, Func<SongSettings, string> Key, Func<int, string> Row)
    {
        var panes = Field<SplitContainer>(form, "splitContainer2")!;
        var holder = Field<Control>(form, "OutputHolder")!;
        var bottom = Field<Control>(form, "panelOutputBottom")!;
        var outputSplit = Field<SplitContainer>(form, "splitContainerOutput")!;
        var slides = Field<FlowLayoutPanel>(form, "_nextSlides")!;
        var strip = Field<Panel>(form, "_nextStrip")!;
        int click = SystemInformation.DoubleClickTime + 300;
        ImageCanvas[] Canvases() => [.. slides.Controls.OfType<ImageCanvas>()];
        async Task<bool> Filled() => await Until(() => form.NextSlidesFillTime != null, 60_000);
        static void Raise(Control target, string handler) =>
            typeof(Control).GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, [EventArgs.Empty]);
        form.SetItemSettingsShown(true);
        form.SetNextSlideRows(1);
        await Settle(500);

        // ---- 2.1: no column; the live picture as wide as the column lets it; the slides under it ----
        Step("liveview stage2 column");
        Pick(1);
        await Settle(click);
        Call(form, "RefreshLiveView");
        bool filled = await Filled();
        bool noColumn = panes.Panel1Collapsed && panes.Panel2.Width == panes.Width && !Field<Control>(form, "PreviewScreen")!.Visible;
        bool wide = holder.Width >= bottom.Width * 18 / 20 - 2 || outputSplit.SplitterDistance <= Math.Max(outputSplit.Panel1MinSize, form.LogicalToDeviceUnits(180)) + 1;
        bool slidesShown = slides.Visible && filled && Canvases().Length == Gf.PreviewItem.TotalSlides;
        // The hidden preview picture keeps a size of its own (the strip's thumbnail under the caption tab is taken from it).
        var previewScreen = Field<Control>(form, "PreviewScreen")!;
        bool previewSized = previewScreen.Width >= form.LogicalToDeviceUnits(240) && previewScreen.Height >= form.LogicalToDeviceUnits(120);
        GalleryShot(form, "FrmMain-a073-live", "a073: no preview column: the output column the whole width, the next slides under the live picture, the item settings panel pinned");
        Ok(noColumn && wide && slidesShown && previewSized,
            $"no preview column ({noColumn}: output column {panes.Panel2.Width} of {panes.Width} px); the live picture fills it ({wide}: {holder.Width} of {bottom.Width} px); " +
            $"the next slides are shown ({slidesShown}: {Canvases().Length} for {Gf.PreviewItem.TotalSlides}); the hidden preview picture " +
            $"{previewScreen.Size}, at least 240x120 DIP ({previewSized})");

        // ---- 1.1 D1: the three send ways in the Output menu after Shift+F11, the same under ▾; they send ----
        Step("liveview stage2 send ways");
        var output = Field<ToolStripMenuItem>(form, "Menu_MainOutput")!.DropDownItems;
        int after = output.IndexOf(output.Find("Menu_SendPreviousItem", false).Single());
        var inMenu = Enumerable.Range(after + 1, 3).Select(i => output[i].Name).ToArray();
        var under = Field<ContextMenuStrip>(form, "_sendWaysMenu")!.Items.Cast<ToolStripItem>().Select(i => i.Name).ToArray();
        bool listed = inMenu.SequenceEqual(SendWays) && under.SequenceEqual(SendWays) && SendWays.All(n => output.Find(n, false).Single().Enabled)
            && ((ToolStripMenuItem)output.Find("Menu_CopyToOutput", false).Single()).ShortcutKeyDisplayString == "F8";
        Pick(0);
        form.CopyPreviewToOutput();
        await Settle(800);
        Pick(1);
        await Settle(click);
        SendWay(form, "Menu_CopyToOutput");
        await Settle(800);
        bool copied = Key(Gf.OutputItem) == Row(1) && Key(Gf.PreviewItem) == Row(1) && !Gf.Show.Running;
        Pick(1);
        await Settle(click);
        await Settle(SendRepeatGuard.Window + 200);
        Field<ContextMenuStrip>(form, "_sendWaysMenu")!.Items.Find("Menu_CopyToOutputMoveNext", false).Single().PerformClick();
        await Settle(click);
        bool movedOn = Key(Gf.OutputItem) == Row(1) && Key(Gf.PreviewItem) == Row(2) && !Gf.Show.Running;
        string f8 = "skipped: F8 is global (the hook's)";
        if (!Gf.Shortcuts.GlobalF8)
        {
            Pick(0);
            await Settle(click);
            bool taken = Command(form, Keys.F8);
            await Settle(800);
            f8 = taken && Key(Gf.OutputItem) == Row(0) && !Gf.Show.Running ? "ok" : $"FAILED (taken {taken}, output {Key(Gf.OutputItem)})";
        }
        Ok(listed && copied && movedOn && !f8.StartsWith("FAILED"),
            $"the Output menu has [{string.Join(", ", inMenu)}] after Shift+F11 and ▾ [{string.Join(", ", under)}], enabled, F8 shown ({listed}); " +
            $"copy to output sends row 2 and keeps it in the preview ({copied}), ▾ copy and move on sends it and picks row 3 ({movedOn}: output {Key(Gf.OutputItem)}, " +
            $"preview {Key(Gf.PreviewItem)}), the show not started; F8 in the app: {f8}");

        // ---- 1.2 D2: the session notes under the worship order ----
        Step("liveview stage2 notes");
        var notesButton = Field<ToolStripButton>(form, "WL_ShowNotes")!;
        var notes = Field<Panel>(form, "panelPreviewSessionNotes2")!;
        var tab = Field<TabPage>(form, "tabWorshipList")!;
        bool notesAtStart = notesButton.Checked;
        int listHeight = list.Height;
        if (!notesAtStart) notesButton.PerformClick();
        await Settle(500);
        string memo = (string)typeof(FrmMain).GetField("CurSessionNotes", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        bool under80 = notes.Height <= form.LogicalToDeviceUnits(80) && notes.Height > 0;
        bool placed = notes.Visible && notes.Parent == tab && notes.Top >= list.Bottom && notes.Left == list.Left && notes.Width == list.Width && under80
            && Field<Control>(form, "PreviewNotes")!.Text == memo;
        GalleryShot(form, "FrmMain-a073-notes", "a073: the session notes under the worship order (the memo button on)");
        int listWithNotes = list.Height;
        notesButton.PerformClick();
        await Settle(500);
        bool off = !notes.Visible && list.Height > listWithNotes;
        if (notesAtStart) notesButton.PerformClick();
        await Settle(300);
        Ok(placed && off,
            $"the memo button shows the notes under the worship order ({placed}: {notes.Bounds} under the list ending at {list.Bottom}, list {listHeight} -> " +
            $"{list.Height} px, 80 DIP at most), its text the session's ('{Trim(memo, 30)}'); off again hides them ({off})");

        // ---- 1.4 D4: the edit button in the item settings header ----
        Step("liveview stage2 edit");
        var edit = Field<Button>(form, "_settingsEdit")!;
        var header = edit.Parent!;
        bool editShown = edit.Visible && edit.Enabled && Gf.PreviewItem.ItemID != "" && header.ClientRectangle.Contains(edit.Bounds)
            && edit.Image != null && (Field<ToolTip>(form, "toolTip1")!.GetToolTip(edit) ?? "").Length > 0;
        Ok(editShown, $"the edit button is in the item settings header, shown and enabled with a preview item ({editShown}: {edit.Bounds} in {header.ClientSize}, " +
            $"tip '{Field<ToolTip>(form, "toolTip1")!.GetToolTip(edit)}'); not pressed (a modal editor)");

        // ---- 1.5-1.7 D5-D7: the verse marks, the big picture, the position ----
        Step("liveview stage2 marks");
        // A song or passage of two sections or more (a responsive reading is one section over all its slides): a worship list
        // row, else a song of the songs list.
        ImageCanvas[] canvases = [];
        string[] marks = [];
        async Task Load(int row)
        {
            Pick(row);
            await Settle(click);
            Call(form, "RefreshLiveView");
            await Filled();
            await Settle(300);
            canvases = Canvases();
            marks = FrmMain.NextSlideMarks(Gf.PreviewItem.Type, Gf.PreviewItem.Slide, canvases.Length);
        }
        int sections = 0;
        foreach (int row in Enumerable.Range(0, list.Items.Count).Where(i => list.Items[i].SubItems[1].Text is { Length: > 0 } id && id[0] is 'D' or 'B'))
        {
            await Load(row);
            sections = marks.Count(m => m.Length > 0);
            if (sections >= 2) break;
        }
        // None in the worship list (the copy's holds readings of one section): a song of the songs list opened in the preview,
        // as its click does (SongsList_MouseUp, left); the next slides show the preview item from either list.
        string source = "worship list";
        if (sections < 2)
        {
            var songs = Field<ListView>(form, "SongsList")!;
            for (int i = 0; i < Math.Min(songs.Items.Count, 40) && sections < 2; i++)
            {
                songs.SelectedItems.Clear();
                songs.Items[i].Selected = true;
                Call(form, "SongsListIndexChanged");
                await Settle(300);
                Call(form, "RefreshLiveView");
                await Filled();
                await Settle(300);
                canvases = Canvases();
                marks = FrmMain.NextSlideMarks(Gf.PreviewItem.Type, Gf.PreviewItem.Slide, canvases.Length);
                sections = marks.Count(m => m.Length > 0);
                source = $"songs list row {i + 1}";
            }
        }
        bool marked = canvases.Length > 1 && canvases.Select(c => c.VerseMark).SequenceEqual(marks) && canvases[0].VerseMark.Length > 0 && sections >= 2;
        var position = Field<Label>(form, "_nextPosition")!;
        var nextTitle = Field<Label>(form, "_nextTitle")!;
        string tip = Field<ToolTip>(form, "toolTip1")!.GetToolTip(nextTitle) ?? "";
        bool positioned = position.Text == $"{Gf.PreviewItem.CurSlide}/{Gf.PreviewItem.TotalSlides}" && tip.Contains(" · ") && tip.Length > 4;
        var second = canvases.Length > 1 ? canvases[1] : null;
        bool zoomed = false;
        string zoomAt = "(no second slide)";
        if (second != null)
        {
            Raise(second, "OnMouseHover");
            await Settle(400);
            var zoom = Field<PictureBox>(form, "_nextSlideZoom");
            zoomAt = $"{zoom?.Bounds} in {form.ClientSize}";
            zoomed = zoom is { Visible: true, Image: not null } && zoom.Width == form.LogicalToDeviceUnits(320) && form.ClientRectangle.Contains(zoom.Bounds);
            GalleryShot(form, "FrmMain-a073-marks-zoom", "a073: verse marks on the next slides, slide 2 big on a hover, n/m in the strip");
            Raise(second, "OnMouseLeave");
            await Settle(300);
            zoomed &= zoom is { Visible: false };
        }
        Ok(marked && positioned && zoomed,
            $"the next slides of {Gf.PreviewItem.Type}{Gf.PreviewItem.ItemID} ({source}) carry their verse marks [{string.Join(",", canvases.Select(c => c.VerseMark))}] ({marked}); the strip shows '{position.Text}' and the tip " +
            $"'{tip}' ({positioned}); a hover on slide 2 shows it 320 DIP wide in the window and a leave hides it ({zoomed}: {zoomAt})");
        Pick(1);
        await Settle(click);
    }
}
