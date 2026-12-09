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
    private static async Task LiveViewPhase(FrmMain form)
    {
        Stage("liveview");
        void Ok(bool pass, string what)
        {
            if (!pass) _failed++;
            Log("LIVEVIEW", (pass ? "PASS " : "FAIL ") + what);
        }
        var songs = Field<ListView>(form, "SongsList")!;
        var list = Field<ListView>(form, "WorshipListItems")!;
        if (!await ShowSongFolder(form, 3)) { Ok(false, "a songs folder with three songs or more"); return; }
        var rows = songs.Items.Cast<ListViewItem>().Where(i => i.SubItems.Count > 1 && i.SubItems[1].Text.StartsWith('D'))
            .Select(i => new ServiceListEntry(i.SubItems[1].Text, i.Text, "", "")).DistinctBy(e => e.ItemId).Take(3).ToList();
        // Songs of three pages or more from folders in use, when there are three (the format check moves to page 3).
        using (var long3 = Axicultus.SQLite.DbController.GetDataTable(Gf.Paths.MainDbConnection,
            "select songid, title_1, folderno, lyrics from SONG where folderno > 0 order by songid limit 400"))
        {
            var longRows = long3?.Rows.Cast<System.Data.DataRow>()
                .Where(r => DataUtil.ObjToInt(r["folderno"]) is int folder && folder < Gf.Folders.Length && Gf.Folders[folder].Use > 0
                    && r["lyrics"].ToString()!.Replace("\r", "").Split("\n\n").Length >= 4)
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
            $"on its slide {Gf.OutputItem.CurSlide} (was {slide}), the output picture redrawn ({pictureBefore} -> {pictureAfter})");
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
}
