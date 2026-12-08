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
        // (an earlier phase may have left search results in the songs list)
        if (!await ShowSongFolder(form, 3)) { Ok(false, "a songs folder with three songs or more"); return; }
        var rows = songs.Items.Cast<ListViewItem>().Where(i => i.SubItems.Count > 1 && i.SubItems[1].Text.StartsWith('D'))
            .Select(i => new ServiceListEntry(i.SubItems[1].Text, i.Text, "", "")).DistinctBy(e => e.ItemId).Take(3).ToList();
        if (rows.Count < 3) { Ok(false, $"the songs list has three songs (it has {rows.Count})"); return; }
        // Songs with chords from folders in use (a song of an unused folder is "not found" at show start: a modal dialog),
        // when there are three, so the lyrics monitor shows chord lines.
        using (var withChords = Axicultus.SQLite.DbController.GetDataTable(Gf.Paths.MainDbConnection,
            "select songid, title_1, folderno from SONG where folderno > 0 and msc is not null and msc <> '' order by songid"))
        {
            var chordRows = withChords?.Rows.Cast<System.Data.DataRow>()
                .Where(r => DataUtil.ObjToInt(r["folderno"]) is int folder && folder < Gf.Folders.Length && Gf.Folders[folder].Use > 0)
                .Take(3).Select(r => new ServiceListEntry("D" + r["songid"], r["title_1"].ToString()!, "", "")).ToList() ?? [];
            if (chordRows.Count == 3) rows = chordRows;
            Log("SHOWKEYS", $"NOTE songs with chords in folders in use: {chordRows.Count} of the 3 wanted");
        }
        const string name = "99.showkeys";
        if (!await OpenOwnList(form, name, rows)) { Ok(false, $"the list '{name}' of three songs is open (now '{Gf.OpenLists.WorshipList}', {list.Items.Count} row(s))"); return; }
        list.SelectedItems.Clear();
        list.Items[0].Selected = true;
        Call(form, "WorshipListIndexChanged");
        form.CopyPreviewToOutput();
        await Settle(1000);

        // The lyrics monitor's style for this run only (the copy's settings file is not written): bold, chords at 3/4.
        var monitorStyle = Gf.LyricsMonitor;
        var styleBefore = (monitorStyle.Bold, monitorStyle.NotationsFontSize);
        monitorStyle.Bold = true;
        monitorStyle.NotationsFontSize = Math.Max(8, monitorStyle.FontSize * 3 / 4);
        var goLive = typeof(FrmMain).GetMethod("GoLive", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(bool)])!;
        var moveToItem = typeof(FrmMain).GetMethod("MoveToItem", BindingFlags.Instance | BindingFlags.NonPublic,
            [typeof(SongSettings), typeof(KeyDirection), typeof(int), typeof(bool)])!;
        bool LiveIsOutput() => Gf.LiveItem.CurItemNo == Gf.OutputItem.CurItemNo && Gf.LiveItem.Type == Gf.OutputItem.Type;
        string Where() => $"output item {Gf.OutputItem.CurItemNo} [{Gf.OutputItem.Type}] page {Gf.OutputItem.CurSlide}, live item {Gf.LiveItem.CurItemNo} [{Gf.LiveItem.Type}] page {Gf.LiveItem.CurSlide}";
        try
        {
            Step("showkeys go live");
            goLive.Invoke(form, [true]);
            bool up = await Until(() => Gf.Show.Running && Field<FrmLaunchShow>(form, "LiveShow") is { Visible: true }, 10_000);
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

            Step("showkeys lyrics monitor");
            // The lyrics monitor's lyrics in its font style, and chord lines (" »") in the chord size (Gf refactoring B, (가)).
            if (Application.OpenForms.OfType<FrmLyricsScreen>().FirstOrDefault() is not { } lyricsScreen)
                Log("SHOWKEYS", "NOTE no lyrics monitor window open: its fonts are not checked");
            else
            {
                var monitorLyrics = Field<RichTextBox>(lyricsScreen, "OutputLyrics")!;
                string lyricsText = monitorLyrics.Text;
                Ok(lyricsText.Length > 0 && monitorLyrics.Font.Style == Gf.LyricsMonitor.Style,
                    $"the lyrics monitor shows the live item's lyrics ({lyricsText.Length} characters) in its font style {monitorLyrics.Font.Style} (settings: {Gf.LyricsMonitor.Style})");
                int chordLine = lyricsText.IndexOf(" »", StringComparison.Ordinal);
                if (chordLine < 0) Log("SHOWKEYS", $"NOTE the live item has no chord lines on the lyrics monitor (notations {Gf.LyricsMonitor.ShowNotations}): the chord size is not checked");
                else
                {
                    int lineStart = lyricsText.LastIndexOf('\n', chordLine) + 1;
                    int lyricLine = lyricsText.IndexOf('\n', chordLine) + 1;
                    monitorLyrics.Select(lineStart, 1);
                    float chordSize = monitorLyrics.SelectionFont!.Size;
                    monitorLyrics.Select(lyricLine, 1);
                    float lyricSize = monitorLyrics.SelectionFont!.Size;
                    monitorLyrics.SelectionLength = 0;
                    float expected = lyricSize * Gf.LyricsMonitor.NotationScale;
                    await Settle(1500); // (the window repaints after the font changes: a capture right away can miss text)
                    Picture(lyricsScreen, "lyrics-monitor"); // (the chord lines over their lyrics, for a person to look at)
                    Ok(Math.Abs(chordSize - expected) <= 1f, $"the chord lines are {chordSize:0.0} pt against the lyrics' {lyricSize:0.0} pt (scale {Gf.LyricsMonitor.NotationScale:0.00}: {expected:0.0})");
                }
            }

            Step("showkeys alerts");
            // The three alert styles as loaded at start, against the copy's settings read by the rules the loader had
            // before AlertStyle (Gf refactoring 4a): same keys, defaults, ranges and fall-backs.
            foreach (var (prefix, style, maxDuration, textAlign, verticalAlign, styleFlags) in new[]
            {
                ("ParentalAlert", Gf.ParentalAlert, 60, 3, 2, 3), ("MessageAlert", Gf.MessageAlert, 999, 2, 2, 3), ("ReferenceAlert", Gf.ReferenceAlert, 999, 3, 1, 1),
            })
            {
                int Int(string key, int fallback) => DataUtil.ObjToInt(RegUtil.GetRegValue("options", prefix + key, fallback));
                int duration = Int("Duration", 20), align = Int("TextAlign", textAlign), valign = Int("VerticalAlign", verticalAlign);
                int flags = Int("Style", styleFlags), size = Int("FontSize", 22), format = Int("FontFormat", 0);
                string font = RegUtil.GetRegValue("options", prefix + "FontName", "Microsoft Sans Serif");
                var expected = (Duration: duration is < 1 || duration > maxDuration ? 30 : duration, Align: align is < 1 or > 3 ? textAlign : align,
                    VAlign: valign is < 0 or > 2 ? verticalAlign : valign, Scroll: (flags & 1) != 0, Flash: (flags & 2) != 0, Transparent: (flags & 4) != 0,
                    Font: font == "" ? "Microsoft Sans Serif" : font, Size: size is < 20 or > 50 ? 25 : size, Format: format is < 0 or > 100 ? 0 : format);
                var loaded = (style.Duration, Align: style.TextAlign, VAlign: style.VerticalAlign, style.Scroll, style.Flash, style.Transparent, Font: style.FontName, Size: style.FontSize, Format: style.FontFormat);
                Ok(loaded == expected && style.Bold == ((expected.Format & 1) != 0) && style.Outline == ((expected.Format & 16) != 0),
                    $"{prefix} as loaded {loaded} is what the copy's settings give {expected}");
            }
            Ok(Gf.ParentalAlert.Heading == RegUtil.GetRegValue("options", "ParentalAlertHeading", ""), $"the parental heading as loaded: '{Gf.ParentalAlert.Heading}'");

            // A message alert, and the reference alert, on the running show.
            Gf.Alert.MessageDetails = "harness message";
            form.RemoteControlLiveShow(FrmMain.LiveShowAction.Remote_MessageAlertRequested);
            await Settle(800);
            Ok(Gf.Alert.MessageLive && Gf.Alert.Text == "harness message" && Gf.Alert.TimeRemaining == Gf.MessageAlert.Duration
                && Gf.Alert.TextAlign == Gf.MessageAlert.TextAlign && Gf.Alert.Scroll == Gf.MessageAlert.Scroll,
                $"the message alert runs with the message style (text '{Gf.Alert.Text}', {Gf.Alert.TimeRemaining} s, align {Gf.Alert.TextAlign}, font {Gf.Alert.Font.Name} {Gf.Alert.Font.Size})");
            Gf.Alert.StopLive();
            Gf.Alert.MessageDetails = "";
            form.RemoteControlLiveShow(FrmMain.LiveShowAction.Remote_ReferenceAlertShow);
            await Settle(800);
            form.RemoteControlLiveShow(FrmMain.LiveShowAction.Remote_ReferenceAlertHide);
            await Settle(500);
            Ok(Gf.Show.Running, "the reference alert was shown and hidden on the running show");
        }
        catch (Exception ex) { HarnessError("the showkeys phase", ex); }
        finally
        {
            (monitorStyle.Bold, monitorStyle.NotationsFontSize) = styleBefore;
            Step("showkeys stop");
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
