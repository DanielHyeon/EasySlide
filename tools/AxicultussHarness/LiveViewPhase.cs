// The liveview phase (a062, Live view stage 1): a format change of the item in the output reaches the output at once on
// the same slide (1.1), a pick in the worship list does not send and a double click does (2.1). A worship list of three
// songs is made in the copy. The show part (dual-monitor output only) starts the show and stops it in a finally on every
// path. No OS input.
using System;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    // The checks start from both panels pinned; the copy's own state (the operator's: maybe collapsed) and the live list's
    // split are put back at the end (the smoke phase compares the splitters saved at close with those read at the start).
    private static async Task LiveViewPhase(FrmMain form)
    {
        var outputSplit = Field<SplitContainer>(form, "splitContainerOutput")!;
        bool previewAtStart = form.PreviewShown, panelAtStart = form.ItemSettingsShown;
        int splitAtStart = outputSplit.SplitterDistance;
        form.SetPreviewShown(true, refit: false);
        form.SetItemSettingsShown(true);
        outputSplit.SplitterDistance = splitAtStart;
        await Settle(500);
        try { await LiveViewChecks(form); }
        finally
        {
            form.SetPreviewShown(previewAtStart, refit: false);
            form.SetItemSettingsShown(panelAtStart);
            outputSplit.SplitterDistance = splitAtStart;
            Call(form, "SaveLiveViewState");
            Log("LIVEVIEW", $"NOTE the copy's layout put back: preview {previewAtStart}, item settings {panelAtStart}, live list {outputSplit.SplitterDistance} px (was {splitAtStart})");
        }
    }

    private static async Task LiveViewChecks(FrmMain form)
    {
        Stage("liveview");
        void Ok(bool pass, string what)
        {
            if (!pass) _failed++;
            Log("LIVEVIEW", (pass ? "PASS " : "FAIL ") + what);
        }
        // a066: long text goes on to more slides by default: the copy's profile (saved off by the operator's defaults) has it on
        // once, with the marker written.
        Step("liveview text overflow default");
        Ok(Gf.TextLayout.AutoTextOverflow && RegUtil.GetRegValue("options", "AutoTextOverflow", 0) == 1
                && RegUtil.GetRegValue("options", TextLayoutOptions.AutoTextOverflowDefaultOnMarker, 0) == 1,
            $"'텍스트 넘침 자동 처리' is on in the isolated profile ({Gf.TextLayout.AutoTextOverflow}; saved {RegUtil.GetRegValue("options", "AutoTextOverflow", -1)}, " +
            $"marker {RegUtil.GetRegValue("options", TextLayoutOptions.AutoTextOverflowDefaultOnMarker, -1)})");
        var songs = Field<ListView>(form, "SongsList")!;
        var list = Field<ListView>(form, "WorshipListItems")!;
        if (!await ShowSongFolder(form, 3)) { Ok(false, "a songs folder with three songs or more"); return; }
        var rows = songs.Items.Cast<ListViewItem>().Where(i => i.SubItems.Count > 1 && i.SubItems[1].Text.StartsWith('D'))
            .Select(i => new ServiceListEntry(i.SubItems[1].Text, i.Text, "", "")).DistinctBy(e => e.ItemId).Take(3).ToList();
        // Songs of three pages or more from folders in use, when there are three (the format check moves to page 3).
        using (var long3 = Axicultus.SQLite.DbController.GetDataTable(Gf.Paths.MainDbConnection,
            "select songid, title_1, folderno, lyrics, sequence from SONG where folderno > 0 order by songid"))
        {
            var longRows = long3?.Rows.Cast<System.Data.DataRow>()
                .Where(r => DataUtil.ObjToInt(r["folderno"]) is int folder && folder < Gf.Folders.Length && Gf.Folders[folder].Use > 0
                    && r["lyrics"].ToString()!.Replace("\r", "") is string words
                    && (words.Split("\n\n").Length >= 4 || System.Text.RegularExpressions.Regex.Matches(words, @"(?m)^\[").Count >= 4)
                    && r["sequence"].ToString() is not { Length: > 0 and < 3 }) // (a sequence of one or two sections: as many pages)
                .Take(3).Select(r => new ServiceListEntry("D" + r["songid"], r["title_1"].ToString()!, "", "")).ToList() ?? [];
            if (longRows.Count == 3) rows = longRows;
        }
        if (rows.Count < 3) { Ok(false, $"the songs list has three songs (it has {rows.Count})"); return; }
        const string name = "99.liveview";
        if (!await OpenOwnList(form, name, rows)) { Ok(false, $"the list '{name}' is open (now '{Gf.OpenLists.WorshipList}', {list.Items.Count} row(s))"); return; }

        // A pick of a row, as the mouse makes it: the row selected, then the list's MouseUp.
        void Pick(int index)
        {
            list.SelectedItems.Clear();
            list.Items[index].Selected = true;
            list.Items[index].Focused = true;
            var bounds = list.Items[index].Bounds;
            typeof(Control).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(list, [new MouseEventArgs(MouseButtons.Left, 1, bounds.X + 4, bounds.Y + 2, 0)]);
        }
        void DoubleClick(int index)
        {
            Pick(index);
            typeof(Control).GetMethod("OnDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(list, [EventArgs.Empty]);
        }
        string Key(SongSettings item) => $"{item.CurItemNo}:{item.Type}{item.ItemID}";
        string Row(int index) => $"{index + 1}:{list.Items[index].SubItems[1].Text}";
        var outputScreen = Field<Control>(form, "OutputScreen")!;
        string Rendered()
        {
            using var bitmap = new Bitmap(Math.Max(1, outputScreen.Width), Math.Max(1, outputScreen.Height));
            outputScreen.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            using var stream = new System.IO.MemoryStream();
            bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            return Convert.ToHexString(SHA256.HashData(stream.ToArray()))[..12];
        }
        var size = Field<NumericUpDown>(form, "Ind_Reg1SizeUpDown")!;
        var individual = Field<CheckBox>(form, "Ind_checkBox")!;
        // The preview item's own format on, its region 1 font size set, as the size box's mouse release makes it.
        int SetSize(int value)
        {
            if (!individual.Checked)
            {
                individual.Checked = true;
                Call(form, "Ind_checkBox_Action");
            }
            value = (int)Math.Clamp(value, size.Minimum, size.Maximum);
            size.Value = value;
            form.GetType().GetMethod("Ind_FontSizeUpDown_MouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(form, [size, new MouseEventArgs(MouseButtons.Left, 1, 1, 1, 0)]);
            return value;
        }
        void IndividualOff()
        {
            individual.Checked = false;
            Call(form, "Ind_checkBox_Action");
        }

        // ---- 2.1: a pick does not send ----
        Step("liveview pick");
        Pick(0);
        form.CopyPreviewToOutput();
        await Settle(800);
        string outputBefore = Key(Gf.OutputItem);
        Pick(1);
        await Settle(SystemInformation.DoubleClickTime + 500);
        Ok(Key(Gf.OutputItem) == outputBefore && outputBefore == Row(0) && Key(Gf.PreviewItem) == Row(1),
            $"a pick of row 2 puts it in the preview only: output {Key(Gf.OutputItem)} (was {outputBefore}), preview {Key(Gf.PreviewItem)}");

        // ---- 1.1: the output's item's own format reaches the output at once, on its slide ----
        Step("liveview format");
        Pick(0);
        await Settle(500);
        form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
        form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
        await Settle(800);
        int slide = Gf.OutputItem.CurSlide, sizeBefore = Gf.OutputItem.Format.ShowFontSize[0];
        string pictureBefore = Rendered();
        int sizeNow = SetSize(sizeBefore + 12 <= (int)size.Maximum ? sizeBefore + 12 : sizeBefore - 12);
        await Settle(1000);
        string pictureAfter = Rendered();
        Ok(Gf.OutputItem.Format.ShowFontSize[0] == sizeNow && !Gf.OutputItem.UseDefaultFormat && Gf.OutputItem.CurSlide == slide && slide >= 2
                && pictureAfter != pictureBefore && Key(Gf.OutputItem) == Row(0),
            $"the region 1 size of the output's item set to {sizeNow} in the preview: the output has it ({Gf.OutputItem.Format.ShowFontSize[0]}, was {sizeBefore}), " +
            $"on its slide {Gf.OutputItem.CurSlide} (was {slide}, of {Gf.OutputItem.TotalSlides}, output style {Gf.OutputItem.OutputStyleScreen}), the output picture redrawn ({pictureBefore} -> {pictureAfter})");
        IndividualOff();
        await Settle(1000);
        Ok(Gf.OutputItem.UseDefaultFormat && Gf.OutputItem.CurSlide == slide && Key(Gf.OutputItem) == Row(0),
            $"the item's own format off again: the output is back on the list's format (default {Gf.OutputItem.UseDefaultFormat}), on slide {Gf.OutputItem.CurSlide}, item {Key(Gf.OutputItem)}");
        // Another row's format change leaves the output alone.
        Pick(1);
        await Settle(500);
        int outputSize = Gf.OutputItem.Format.ShowFontSize[0];
        SetSize(Gf.PreviewItem.Format.ShowFontSize[0] + 6);
        await Settle(800);
        Ok(Gf.OutputItem.Format.ShowFontSize[0] == outputSize && Key(Gf.OutputItem) == Row(0),
            $"a format change of row 2 (not in the output) leaves the output's format alone ({Gf.OutputItem.Format.ShowFontSize[0]}, was {outputSize})");
        IndividualOff();
        await Settle(500);

        // ---- 3: the item settings panel, the rails, the next strip, Shift+F11, Ctrl+K and the search (no show) ----
        await PanelChecks(form, list, Ok, Pick, Key, Row);
        // ---- a066: the collapsed states, the peek, Ctrl+[ / Ctrl+], the live marks (no show) ----
        await CollapsedChecks(form, list, Ok, Pick, Key, Row);
        // ---- a066: no slide text runs off the slide (AutoTextOverflow on) ----
        await SlideFitChecks(form, list, Ok, Pick);

        // ---- the show part: a double click sends, the format reaches the show on its slide ----
        var output = DisplayInfo.ResolveLaunchDisplays();
        if (!output.Enabled || !output.IsDual)
        {
            Log("LIVEVIEW", $"NOTE SKIPPED the show part: no dual-monitor output in the copy ({output})");
            return;
        }
        var goLive = typeof(FrmMain).GetMethod("GoLive", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(bool)])!;
        string Live() => $"{Gf.LiveItem.CurItemNo}:{Gf.LiveItem.Type}{Gf.LiveItem.ItemID}";
        try
        {
            Step("liveview go live");
            goLive.Invoke(form, [true]);
            if (!await Until(() => Gf.Show.Running && Field<FrmLaunchShow>(form, "LiveShow") is { Visible: true }, 10_000)) { Ok(false, "the show started within 10 s"); return; }
            await Settle(1500);
            Step("liveview show pick");
            string liveBefore = Live();
            Pick(2);
            await Settle(SystemInformation.DoubleClickTime + 500);
            Ok(Live() == liveBefore && Key(Gf.OutputItem) == outputBefore,
                $"while the show runs a pick of row 3 sends nothing: live {Live()} (was {liveBefore}), output {Key(Gf.OutputItem)}");
            Step("liveview show double click");
            DoubleClick(2);
            await Settle(1500);
            Ok(Key(Gf.OutputItem) == Row(2) && Live() == Row(2), $"a double click on row 3 sends it: output {Key(Gf.OutputItem)}, live {Live()}");

            Step("liveview show format");
            form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
            await Settle(1000);
            int liveSlide = Gf.LiveItem.CurSlide, liveSize = Gf.LiveItem.Format.ShowFontSize[0];
            int set = SetSize(liveSize + 12 <= (int)size.Maximum ? liveSize + 12 : liveSize - 12);
            await Settle(1500);
            Ok(Gf.LiveItem.Format.ShowFontSize[0] == set && Gf.LiveItem.CurSlide == liveSlide && liveSlide >= 2 && Live() == Row(2),
                $"the show's item gets the new size {set} at once ({Gf.LiveItem.Format.ShowFontSize[0]}, was {liveSize}) on its slide {Gf.LiveItem.CurSlide} (was {liveSlide})");
            IndividualOff();
            await Settle(1000);
            Ok(Gf.LiveItem.UseDefaultFormat && Gf.LiveItem.CurSlide == liveSlide, $"the show's item back on the list's format, slide {Gf.LiveItem.CurSlide}");

            // 5.1: the next strip's send button is F11: the preview item sent live, the preview on the next row.
            Step("liveview show next strip");
            Pick(0);
            await Settle(SystemInformation.DoubleClickTime + 300);
            Field<Button>(form, "_nextSend")!.PerformClick();
            await Settle(1500);
            Ok(Key(Gf.OutputItem) == Row(0) && Live() == Row(0) && Key(Gf.PreviewItem) == Row(1),
                $"the next strip's send button sends the preview item and previews the next: output {Key(Gf.OutputItem)}, live {Live()}, preview {Key(Gf.PreviewItem)}");
            // Shift+F11 on the first row: nothing to go back to.
            Command(form, Keys.Shift | Keys.F11);
            await Settle(1000);
            Ok(Key(Gf.OutputItem) == Row(0) && Live() == Row(0), $"Shift+F11 on the first row sends nothing: output {Key(Gf.OutputItem)}, live {Live()}");
            // a066: F11 pressed twice at once and held sends one item; the next press after the window sends the next.
            Step("liveview show f11 once");
            Command(form, Keys.F11);
            Command(form, Keys.F11);
            Command(form, Keys.F11, repeat: true);
            Field<Button>(form, "_nextSend")!.PerformClick();
            await Settle(1500);
            string onceOut = Key(Gf.OutputItem), onceLive = Live(), oncePreview = Key(Gf.PreviewItem);
            Command(form, Keys.F11);
            await Settle(1500);
            Ok(onceOut == Row(1) && onceLive == Row(1) && oncePreview == Row(2) && Key(Gf.OutputItem) == Row(2) && Live() == Row(2),
                $"F11 twice at once, held, and the strip's button with it send one item: output {onceOut}, live {onceLive}, preview {oncePreview} " +
                $"(row 2 sent, row 3 previewed); a press after that sends the next: output {Key(Gf.OutputItem)}, live {Live()}");
            // 4.2: Ctrl+Enter on a search result: picked, then sent live.
            Step("liveview show search send");
            var search = Field<ToolStripTextBox>(form, "Main_UnifiedSearch")!;
            search.Text = list.Items[2].Text;
            await Settle(300);
            Field<ListBox>(form, "_searchResults")!.SelectedIndex = 0;
            form.OpenSearchHit(send: true);
            await Settle(1500);
            Ok(Key(Gf.OutputItem) == Row(2) && Live() == Row(2), $"Ctrl+Enter on the order row's result sends it live: output {Key(Gf.OutputItem)}, live {Live()}");
        }
        catch (Exception ex) { HarnessError("the liveview phase", ex); }
        finally
        {
            Step("liveview stop");
            if (Gf.Show.Running)
            {
                goLive.Invoke(form, [false]);
                await Until(() => !Gf.Show.Running, 10_000);
                await Settle(1000);
            }
            Ok(!Gf.Show.Running, "the show is stopped at the end of the phase");
        }
    }

    // A click as the button raises it (the rails' and headers' buttons take no focus, so PerformClick does nothing on them).
    private static void Press(Control button) =>
        typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, [EventArgs.Empty]);

    // A command key as the form gets it (menu shortcuts and Ctrl+K go through ProcessCmdKey). True when it was taken.
    // repeat: the key-down Windows repeats while the key is held (lParam bit 30).
    private static bool Command(FrmMain form, Keys keys, bool repeat = false)
    {
        var message = Message.Create(form.Handle, 0x100, (IntPtr)(int)(keys & Keys.KeyCode), repeat ? (IntPtr)(1 << 30) : IntPtr.Zero);
        object[] args = [message, keys];
        return (bool)typeof(FrmMain).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, args)!;
    }

    private static async Task PanelChecks(FrmMain form, ListView list, Action<bool, string> Ok, Action<int> Pick, Func<SongSettings, string> Key, Func<int, string> Row)
    {
        bool Inside(Control control, Control root) { for (var c = control; c != null; c = c.Parent) if (c == root) return true; return false; }
        var panel = Field<Panel>(form, "_settingsPanel")!;
        var panes = Field<SplitContainer>(form, "splitContainer2")!;
        var previewSplit = Field<SplitContainer>(form, "splitContainerPreview")!;
        var settingsMenu = Field<ToolStripMenuItem>(form, "Menu_ItemSettingsPanel")!;
        var previewMenu = Field<ToolStripMenuItem>(form, "Menu_PreviewPane")!;
        var rail = Field<Panel>(form, "_previewRail")!;
        var badge = Field<Label>(form, "_liveBadge")!;
        var settingsRail = Field<Panel>(form, "_settingsRail")!;
        int railWidth = form.LogicalToDeviceUnits(32);

        // 3.1: the Text, Set and Info tabs and their pages in the panel; the preview keeps its header and picture.
        Step("liveview panel");
        string[] moved = ["IndradioButtonText", "IndradioButtonFormat", "IndradioButtonInfo", "flowLayoutPreviewLyrics", "IndPanel", "PreviewInfo"];
        var outside = moved.Where(name => !Inside(Field<Control>(form, name)!, panel)).ToList();
        Ok(outside.Count == 0 && Field<Panel>(form, "panel9")!.Parent == previewSplit.Panel2 && previewSplit.Panel1Collapsed && panel.Width > railWidth
                && typeof(FrmMain).GetField("PreviewBtnItemUp", BindingFlags.Instance | BindingFlags.NonPublic) == null,
            $"the slide list, format and info and their tabs are in the item settings panel (outside: {string.Join(", ", outside)}), the preview header " +
            $"over its picture, no preview item buttons; panel width {panel.Width}");
        GalleryShot(form, "FrmMain-a066-panel", "a066: item settings panel expanded (pinned)");

        // 3.3: collapsed to a rail by its own icon (a066: the icon collapses; the rail's icon opens the peek, its pin pins), back
        // by the View menu, and off and on again by the menu; the preview keeps its width.
        Step("liveview panel collapse");
        int previewWidth = panes.SplitterDistance, panelWidth = panel.Width;
        Press(Field<Button>(form, "_settingsToggle")!);
        await Settle(500);
        bool railOk = !panel.Visible && settingsRail.Visible && settingsRail.Width == railWidth && !Field<Control>(form, "IndPanel")!.Visible
            && !form.ItemSettingsShown && !settingsMenu.Checked;
        Call(form, "SaveLiveViewState");
        int savedCollapsed = RegUtil.GetRegValue("settings", "ItemSettingsPanelShown", 1);
        GalleryShot(form, "FrmMain-a066-panel-collapsed", "a066: item settings panel collapsed to its rail");
        settingsMenu.PerformClick();
        await Settle(500);
        bool backOk = panel.Visible && !settingsRail.Visible && panel.Width == panelWidth && form.ItemSettingsShown && settingsMenu.Checked && panes.SplitterDistance == previewWidth;
        settingsMenu.PerformClick();
        await Settle(300);
        bool menuOff = !form.ItemSettingsShown;
        settingsMenu.PerformClick();
        await Settle(300);
        Call(form, "SaveLiveViewState");
        int savedShown = RegUtil.GetRegValue("settings", "ItemSettingsPanelShown", 0);
        Ok(railOk && backOk && menuOff && form.ItemSettingsShown && panes.SplitterDistance == previewWidth && savedCollapsed == 0 && savedShown == 1,
            $"the panel collapses to a {railWidth} px rail by its icon and comes back by the View menu ({railOk}, {backOk}), off and on again by the menu ({menuOff}, {form.ItemSettingsShown}); " +
            $"the preview width kept ({panes.SplitterDistance}, was {previewWidth}); saved state {savedCollapsed} then {savedShown}");

        // 5.2: the preview collapses to its rail (expand, title, F8 · F11 · →) and comes back at its width.
        Step("liveview preview collapse");
        Press(Field<Button>(form, "_previewToggle")!);
        await Settle(500);
        bool collapsed = panes.Panel1Collapsed && rail.Visible && !form.PreviewShown && !previewMenu.Checked
            && new[] { "previewRailbtnToOutput", "previewRailbtnToOutputMoveNext", "previewRailbtnToLive", "previewExpand" }.All(name => rail.Controls.Find(name, true).Length == 1);
        Call(form, "SaveLiveViewState");
        int savedPreview = RegUtil.GetRegValue("settings", "PreviewPaneShown", 1);
        int savedWidth = (int)typeof(FrmMain).GetProperty("SavedPreviewWidth", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(form)!;
        GalleryShot(form, "FrmMain-a066-preview-collapsed", "a066: preview collapsed to its rail");
        previewMenu.PerformClick();
        await Settle(500);
        Call(form, "SaveLiveViewState");
        Ok(collapsed && savedPreview == 0 && savedWidth == previewWidth && form.PreviewShown && !rail.Visible && previewMenu.Checked && panes.SplitterDistance == previewWidth
                && RegUtil.GetRegValue("settings", "PreviewPaneShown", 0) == 1,
            $"the preview collapses to its rail with the send buttons ({collapsed}), saved collapsed ({savedPreview}) with its width ({savedWidth}), " +
            $"and the View menu brings it back at {panes.SplitterDistance} (was {previewWidth})");

        // 3.2: the badge follows whether the picked item is the output's.
        Step("liveview badge");
        Pick(0);
        form.CopyPreviewToOutput();
        await Settle(800);
        Call(form, "RefreshLiveView");
        string on = badge.Text;
        GalleryShot(form, "FrmMain-a066-live-badge", "a066: the picked item is in the output (live badge)");
        Pick(1);
        await Settle(SystemInformation.DoubleClickTime + 300);
        Call(form, "RefreshLiveView");
        Ok(on.Contains("라이브에 바로 반영") && badge.Text.Contains("송출 중 아님") && Key(Gf.OutputItem) == Row(0),
            $"the badge: '{on}' on the output's row, '{badge.Text}' on another row");
        // 5.1: the strip shows the preview item (what F11 sends) with the preview picture.
        var nextTitle = Field<Label>(form, "_nextTitle")!;
        var nextHead = Field<Label>(form, "_nextHead")!;
        Ok(nextTitle.Text.Contains(Gf.PreviewItem.Title) && nextHead.Text.Contains($"2/{list.Items.Count}") && Field<PictureBox>(form, "_nextThumb")!.Image != null,
            $"the next strip shows the preview item: '{nextHead.Text}' '{nextTitle.Text}', thumbnail {Field<PictureBox>(form, "_nextThumb")!.Image?.Size}");

        // 5.1: Shift+F11 sends the item before the output's.
        // a066: pressed twice at once, or held (its repeats), it sends one item.
        Step("liveview previous item");
        Pick(2);
        form.CopyPreviewToOutput();
        await Settle(800);
        string from = Key(Gf.OutputItem);
        bool taken = Command(form, Keys.Shift | Keys.F11);
        Command(form, Keys.Shift | Keys.F11);
        Command(form, Keys.Shift | Keys.F11, repeat: true);
        await Settle(1000);
        string once = Key(Gf.OutputItem);
        Command(form, Keys.Shift | Keys.F11, repeat: true);
        await Settle(600);
        bool heldNothing = Key(Gf.OutputItem) == once;
        Command(form, Keys.Shift | Keys.F11);
        await Settle(1000);
        string after = Key(Gf.OutputItem);
        Command(form, Keys.Shift | Keys.F11);
        await Settle(1000);
        Ok(taken && from == Row(2) && once == Row(1) && heldNothing && after == Row(0) && Key(Gf.OutputItem) == Row(0),
            $"Shift+F11 sends the previous item: pressed twice at once and held it sends one ({from} -> {once}), a held key's repeat later nothing ({heldNothing}), " +
            $"a new press the next ({after}), nothing before the first ({Key(Gf.OutputItem)})");

        // 4.2: Ctrl+K opens the search, but not from a text being typed (the caption's direct input, a number box).
        Step("liveview ctrl+k");
        var search = Field<ToolStripTextBox>(form, "Main_UnifiedSearch")!;
        list.Focus();
        await Settle(200);
        bool opened = Command(form, Keys.Control | Keys.K) && search.Focused;
        list.Focus();
        await Settle(200);
        var format = Field<RadioButton>(form, "IndradioButtonFormat")!;
        format.PerformClick();
        await Settle(200);
        var sizeBox = Field<NumericUpDown>(form, "Ind_Reg1SizeUpDown")!;
        var individual = Field<CheckBox>(form, "Ind_checkBox")!;
        individual.Checked = true; // (the format's boxes are enabled with the item's own format)
        Call(form, "Ind_checkBox_Action");
        await Settle(300);
        sizeBox.Focus();
        await Settle(200);
        bool inNumber = sizeBox.ContainsFocus;
        bool numberKept = inNumber && !Command(form, Keys.Control | Keys.K) && !search.Focused;
        individual.Checked = false;
        Call(form, "Ind_checkBox_Action");
        var quickFind = Field<ToolStripComboBox>(form, "Main_QuickFind")!;
        quickFind.Focus();
        await Settle(200);
        bool inFind = quickFind.Focused;
        bool findKept = inFind && !Command(form, Keys.Control | Keys.K) && !search.Focused;
        numberKept = numberKept && findKept;
        Field<RadioButton>(form, "IndradioButtonText")!.PerformClick();
        bool captionKept = true;
        string captionNote = "no caption tab";
        if (form.CaptionTab is { } console)
        {
            form.ShowCaptionTab(true);
            await Settle(300);
            console.DirectMode.IsChecked = true;
            await Settle(300);
            Field<System.Windows.Forms.Integration.ElementHost>(form, "_captionTabHost")!.Focus();
            console.Draft.Focus();
            await Settle(300);
            bool typing = Field<GlobalShortcutRouter>(form, "_globalShortcuts")!.TypingInCaptions();
            captionKept = typing && !Command(form, Keys.Control | Keys.K) && !search.Focused;
            captionNote = $"typing {typing}";
            console.ScreenMode.IsChecked = true;
            await Settle(300);
            console.ReleaseFocus();
            form.ShowCaptionTab(false);
            await Settle(300);
        }
        Ok(opened && numberKept && captionKept,
            $"Ctrl+K opens the search from the worship list ({opened}), not from a number box nor the search-phrase box ({numberKept}: focus {inNumber}, {inFind}) " +
            $"nor the caption's direct input ({captionKept}, {captionNote})");

        // 4.1, 4.2: results grouped worship order, song, Bible; Enter picks a row or adds a song or verses after the selected row.
        Step("liveview search");
        var results = Field<ListBox>(form, "_searchResults")!;
        string title = list.Items[0].Text;
        Pick(1); // (first: the list's focus hides the results)
        await Settle(SystemInformation.DoubleClickTime + 300);
        form.OpenUnifiedSearch();
        search.Text = title;
        await Settle(400);
        var texts = form.SearchResultTexts;
        GalleryShot(form, "FrmMain-a066-search", "a066: unified search open");
        int firstSong = texts.ToList().FindIndex(t => t.StartsWith("곡"));
        bool grouped = texts.Count > 0 && texts[0].StartsWith("예배 순서") && firstSong > 0 && form.SearchResultsShown;
        results.SelectedIndex = 0;
        form.OpenSearchHit(send: false);
        await Settle(800);
        bool picked = Key(Gf.PreviewItem) == Row(0) && Gf.GetSelectedIndex(list) == 0 && !form.SearchResultsShown;
        int rows = list.Items.Count;
        Pick(rows - 1);
        await Settle(SystemInformation.DoubleClickTime + 300);
        search.Text = title;
        await Settle(400);
        results.SelectedIndex = Math.Max(0, form.SearchResultTexts.ToList().FindIndex(t => t.StartsWith("곡")));
        form.OpenSearchHit(send: false);
        await Settle(800);
        bool added = list.Items.Count == rows + 1 && list.Items[rows].SubItems[1].Text.StartsWith('D') && Gf.GetSelectedIndex(list) == rows && Gf.PreviewItem.CurItemNo == rows + 1;
        Ok(grouped && picked && added,
            $"the search for '{title}': {string.Join(" | ", texts.Take(4))} (grouped {grouped}); Enter on the order row picks it ({picked}); " +
            $"Enter on a song adds it after the selected row ({added}, rows {list.Items.Count})");
        string bible = "";
        if (Field<ComboBox>(form, "BookLookup")!.Items.Count >= 66)
        {
            search.Text = "요 3:16";
            await Settle(400);
            bible = form.SearchResultTexts.FirstOrDefault(t => t.StartsWith("성경")) ?? "";
            results.SelectedIndex = form.SearchResultTexts.ToList().IndexOf(bible);
            form.OpenSearchHit(send: false);
            await Settle(1500);
            Ok(bible.Contains("3:16") && list.Items.Count == rows + 2 && list.Items[rows + 1].SubItems[1].Text.StartsWith('B') && Gf.PreviewItem.Type == "B",
                $"'요 3:16' finds '{bible}' and Enter adds the verse after the selected row (rows {list.Items.Count}, preview type {Gf.PreviewItem.Type} {Gf.PreviewItem.Title})");
            // a066: a whole chapter goes to the preview only, with Enter and with Ctrl+Enter: nothing added, nothing sent; it is
            // paged as an order's Bible item ("Ps 119", 176 verses: more than one slide). Enter's key-up goes to the control that
            // has the focus after it: it must not load the selected order row over the chapter.
            async Task<(string Hit, bool Kept, int Slides, string Title)> Chapter(string query, bool send)
            {
                int rowsBefore = list.Items.Count;
                string outputBefore = Key(Gf.OutputItem);
                search.Focus();
                search.Text = query;
                await Settle(400);
                string hit = form.SearchResultTexts.FirstOrDefault(t => t.StartsWith("성경")) ?? "";
                results.SelectedIndex = form.SearchResultTexts.ToList().IndexOf(hit);
                form.OpenSearchHit(send);
                await Settle(1500);
                Control? focused = form.ActiveControl;
                while (focused is ContainerControl { ActiveControl: { } inner }) focused = inner;
                if (focused != null) typeof(Control).GetMethod("OnKeyUp", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(focused, [new KeyEventArgs(Keys.Enter)]);
                await Settle(SystemInformation.DoubleClickTime + 300);
                bool kept = list.Items.Count == rowsBefore && Key(Gf.OutputItem) == outputBefore && Gf.PreviewItem is { Type: "B", Source: ItemSource.HolyBible };
                return (hit, kept, Gf.PreviewItem.TotalSlides, $"{Gf.PreviewItem.Title}, key-up in {focused?.Name ?? "nothing"}");
            }
            var psalm23 = await Chapter("시 23", send: false);
            GalleryShot(form, "FrmMain-a066-chapter-preview", "a066: '시 23' from the search: in the preview only, paged, not in the order");
            var psalm119 = await Chapter("시 119", send: true);
            Ok(psalm23.Hit.EndsWith(" 23") && psalm23.Kept && psalm119.Hit.EndsWith(" 119") && psalm119.Kept && psalm119.Slides > 1,
                $"Enter on '{psalm23.Hit}' puts the chapter in the preview only ({psalm23.Kept}: '{psalm23.Title}', {psalm23.Slides} slide(s)); Ctrl+Enter on " +
                $"'{psalm119.Hit}' too, nothing added nor sent ({psalm119.Kept}), paged: {psalm119.Slides} slides");
            // F11 on it sends the chapter and brings the selected order row back to the preview (the row after it would skip it).
            int selected = Gf.GetSelectedIndex(list), rowsNow = list.Items.Count;
            await Settle(SendRepeatGuard.Window + 200);
            Call(form, "btnToOutputMoveNext_Click", form, EventArgs.Empty);
            await Settle(SystemInformation.DoubleClickTime + 1200);
            bool sentChapter = Gf.OutputItem is { Type: "B", Source: ItemSource.HolyBible }, rowBack = selected >= 0 && Key(Gf.PreviewItem) == Row(selected);
            Ok(sentChapter && rowBack && list.Items.Count == rowsNow,
                $"F11 on the chapter sends it ({sentChapter}: {Gf.OutputItem.Title}) and the selected row {selected + 1} comes back to the preview " +
                $"({rowBack}: {Key(Gf.PreviewItem)}), rows {list.Items.Count}");
        }
        else Log("LIVEVIEW", "NOTE SKIPPED the Bible search: no Bible open in the copy");
        Call(form, "CloseUnifiedSearch");
        await Settle(300);
    }
}
