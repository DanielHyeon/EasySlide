// The showkeys phase (Gf refactoring, group 3b): next item, previous item and "restart current item" while the show
// runs. The main window sends each move, with its direction, to the show window, which must then show the output's
// item. A worship list of three songs is made in the copy for it. Dual-monitor output only (a single-monitor show is
// modal); the show is stopped in a finally on every path. No OS input.
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    private static async Task ShowKeysPhase(FrmMain form)
    {
        Stage("showkeys");
        void Ok(bool pass, string what)
        {
            if (!pass) _failed++;
            Log("SHOWKEYS", (pass ? "PASS " : "FAIL ") + what);
        }
        var output = DisplayInfo.ResolveLaunchDisplays().Output;
        if (!output.Enabled || !output.IsDual)
        {
            Log("SHOWKEYS", $"NOTE SKIPPED: no dual-monitor output in the copy ({output})");
            return;
        }
        var songs = Field<ListView>(form, "SongsList")!;
        var list = Field<ListView>(form, "WorshipListItems")!;
        var sessions = Field<ComboBox>(form, "SessionList")!;
        var rows = songs.Items.Cast<ListViewItem>().Where(i => i.SubItems.Count > 1 && i.SubItems[1].Text.StartsWith('D'))
            .Select(i => new ServiceListEntry(i.SubItems[1].Text, i.Text, "", "")).DistinctBy(e => e.ItemId).Take(3).ToList();
        if (rows.Count < 3) { Ok(false, $"the songs list has three songs (it has {rows.Count})"); return; }

        // The list in the copy (CheckIsolation: the root is in iso\work).
        const string name = "99.showkeys";
        new ServiceListDocument(ServiceListDocument.CurrentVersion, Gf.SystemID, Gf.GetListFormat(""), "", rows).Save(Gf.WorshipDir + name + ".json");
        Call(form, "PopulateWorshipList");
        sessions.SelectedItem = name;
        await Until(() => Gf.CurSession == name && list.Items.Count == 3, 15_000);
        await Settle(2000);
        if (Gf.CurSession != name || list.Items.Count != 3) { Ok(false, $"the list '{name}' of three songs is open (now '{Gf.CurSession}', {list.Items.Count} row(s))"); return; }
        list.SelectedItems.Clear();
        list.Items[0].Selected = true;
        Call(form, "WorshipListIndexChanged");
        form.CopyPreviewToOutput();
        await Settle(1000);

        var goLive = typeof(FrmMain).GetMethod("GoLive", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(bool)])!;
        var moveToItem = typeof(FrmMain).GetMethod("MoveToItem", BindingFlags.Instance | BindingFlags.NonPublic,
            [typeof(SongSettings), typeof(KeyDirection), typeof(int), typeof(bool)])!;
        bool LiveIsOutput() => Gf.LiveItem.CurItemNo == Gf.OutputItem.CurItemNo && Gf.LiveItem.Type == Gf.OutputItem.Type;
        string Where() => $"output item {Gf.OutputItem.CurItemNo} [{Gf.OutputItem.Type}] page {Gf.OutputItem.CurSlide}, live item {Gf.LiveItem.CurItemNo} [{Gf.LiveItem.Type}] page {Gf.LiveItem.CurSlide}";
        try
        {
            Step("showkeys go live");
            goLive.Invoke(form, [true]);
            bool up = await Until(() => Gf.ShowRunning && Field<FrmLaunchShow>(form, "LiveShow") is { Visible: true }, 10_000);
            if (!up) { Ok(false, "the show started within 10 s"); return; }
            await Settle(1500);
            Ok(LiveIsOutput() && Gf.OutputItem.CurItemNo == 1, $"the show starts on the list's first item ({Where()})");

            Step("showkeys next");
            moveToItem.Invoke(form, [Gf.OutputItem, KeyDirection.NextOne, 1, true]);
            await Settle(1000);
            Ok(LiveIsOutput() && Gf.OutputItem.CurItemNo == 2, $"next item: the show window follows the output to item 2 ({Where()})");

            Step("showkeys next again");
            moveToItem.Invoke(form, [Gf.OutputItem, KeyDirection.NextOne, 1, true]);
            await Settle(1000);
            Ok(LiveIsOutput() && Gf.OutputItem.CurItemNo == 3, $"next item again: item 3 ({Where()})");

            Step("showkeys previous");
            moveToItem.Invoke(form, [Gf.OutputItem, KeyDirection.PrevOne, 1, true]);
            await Settle(1000);
            Ok(LiveIsOutput() && Gf.OutputItem.CurItemNo == 2, $"previous item: back to item 2 ({Where()})");

            Step("showkeys restart");
            form.MoveToSlide(Gf.OutputItem, KeyDirection.NextOne); // (a later page first, so the restart has somewhere to go back from)
            await Settle(800);
            form.GetType().GetMethod("Menu_RestartCurrentItem_Click", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [null, EventArgs.Empty]);
            await Settle(1000);
            Ok(LiveIsOutput() && Gf.OutputItem.CurItemNo == 2 && Gf.LiveItem.CurSlide == 1, $"restart current item: item 2 from its first page ({Where()})");
        }
        catch (Exception ex) { HarnessError("the showkeys phase", ex); }
        finally
        {
            Step("showkeys stop");
            if (Gf.ShowRunning)
            {
                goLive.Invoke(form, [false]);
                await Until(() => !Gf.ShowRunning, 10_000);
                await Settle(1000);
            }
            Ok(!Gf.ShowRunning, "the show is stopped at the end of the phase");
        }
    }
}
