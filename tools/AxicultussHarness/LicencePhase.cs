// The licence phase (a114): what each licence state lets the main window do. The states are set, not checked: no server, no
// state file (LicenceSession.Fixed). In every state but Off and Warning a refused action must open no window (a modal one ends
// the run with exit 6), change no row and not write the list file; the banner tells it. With a dual-monitor copy a show is
// started from the order in the grace period (allowed) and refused things are tried on it. Ends in the state Off.
// Results are [LICENCE] PASS/FAIL lines. No OS input.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Captions;
using Axicultus.Licensing;
using Axicultus.Module;
using Axicultus.Wpf.Captions;

namespace Harness;

internal static partial class Program
{
    private static async Task LicencePhase(FrmMain form)
    {
        Stage("licence");
        void Ok(bool pass, string what)
        {
            if (!pass) _failed++;
            Log("LICENCE", (pass ? "PASS " : "FAIL ") + what);
        }
        var list = Field<ListView>(form, "WorshipListItems")!;
        var songs = Field<ListView>(form, "SongsList")!;
        var sessions = Field<ComboBox>(form, "SessionList")!;
        Panel? Banner() => Field<Panel>(form, "_licenceBanner");
        string BannerText() => Banner() is { Visible: true } ? Field<Label>(form, "_licenceBannerText")!.Text : "";
        void State(LicenceGate gate)
        {
            Axicultus.Program.StartLicence(LicenceSession.Fixed(gate));
            form.ApplyLicence();
        }
        static LicenceGate Gate(LicenceCheckKind kind, int days = 0) => LicenceGate.Of(new LicenceCheckResult(kind) { DaysLeft = days, Plan = "standard", ServerAnswered = true });
        string ListFile() => Gf.Paths.WorshipDir + Gf.OpenLists.WorshipList + ".json";
        string Rows() => string.Join("|", list.Items.Cast<ListViewItem>().Select(row => string.Join(";", row.SubItems.Cast<ListViewItem.ListViewSubItem>().Take(3).Select(part => part.Text))));
        string Kept() => Rows() + File.GetLastWriteTimeUtc(ListFile()).Ticks;
        int[] Splits() => [.. new[] { "splitContainerMain", "splitContainer1", "splitContainer2", "splitContainerOutput" }.Select(name => Field<SplitContainer>(form, name)!.SplitterDistance)];
        void Pick(int row)
        {
            list.SelectedItems.Clear();
            list.Items[row].Selected = true;
            Call(form, "WorshipListIndexChanged");
        }

        // Every part of the two format panels in the worship mode that is not as the licence and the previewed item say ("" when none).
        string WrongParts(bool edits)
        {
            bool takes = Field<bool>(form, "_itemTakesFormat"), own = Field<bool>(form, "_itemHasFormat");
            return string.Join(", ", new (string Name, bool On)[]
            {
                ("DefgroupBox1", edits), ("DefgroupBox2", edits), ("DefgroupBox3", edits), ("DefApplyDefaultsBtn", edits), ("Def_LoadTemplate", edits), ("Def_SaveTemplate", true),
                ("Ind_checkBox", edits && takes), ("IndgroupBox1", edits && own), ("IndgroupBox2", edits && own), ("IndgroupBox3", edits && own), ("IndgroupBox4", edits && own),
                ("Ind_LoadTemplate", edits && own), ("Ind_SaveTemplate", own),
            }.Where(part => (Field<object>(form, part.Name) is ToolStripItem item ? item.Enabled : Field<Control>(form, part.Name)!.Enabled) != part.On)
                .Select(part => $"{part.Name} is {(part.On ? "off" : "on")}"));
        }

        if (!sessions.Items.Cast<object>().Any(item => item?.ToString() == ShowList)) { Ok(false, $"the copy has the text-only worship list '{ShowList}'"); return; }
        if (!await ShowSongFolder(form, 3)) { Ok(false, "a songs folder with three songs or more"); return; }
        sessions.SelectedItem = ShowList;
        await Until(() => Gf.OpenLists.WorshipList == ShowList && list.Items.Count > 0, 15_000);
        await Settle(1000);
        if (Gf.OpenLists.WorshipList != ShowList || list.Items.Count == 0) { Ok(false, $"the worship list '{ShowList}' is open"); return; }
        try
        {
            State(LicenceGate.Off);
            await Settle(500);
            var splitsBefore = Splits();
            Ok(BannerText() == "" && Field<Control>(form, "DefPanel")!.Enabled, "off: no banner, the format panels are on");
            Picture(form, "licence-Off");

            Step("licence banners");
            foreach (var (gate, banner, edits) in new[]
            {
                (LicenceGate.Checking, false, true), (Gate(LicenceCheckKind.Valid, 90), false, true), (Gate(LicenceCheckKind.Warning, 9), true, true),
                (Gate(LicenceCheckKind.Grace, 5), true, false), (Gate(LicenceCheckKind.Locked), true, false), (Gate(LicenceCheckKind.NotRegistered), true, true),
                (Gate(LicenceCheckKind.NotThisPc), true, true), (Gate(LicenceCheckKind.HardwareUnreadable), true, true),
            })
            {
                State(gate);
                await Settle(300);
                Ok(BannerText() == LicenceText.Banner(gate) && BannerText() != "" == banner, $"{gate.Kind}: the banner is '{BannerText()}'");
                Ok(gate.DaysLeft == 0 || !banner || BannerText().Contains(gate.DaysLeft.ToString()), $"{gate.Kind}: the banner has the days left ({gate.DaysLeft})");
                Picture(form, $"licence-{gate.Kind}");
                string wrong = WrongParts(edits);
                Ok(wrong == "", $"{gate.Kind}: the format panels are {(edits ? "on" : "off")}, the save of a template is on; wrong parts: '{wrong}'");
                Call(form, "ApplyPraisebookMode");
                Call(form, "ApplyWorshipMode");
                await Settle(300);
                wrong = WrongParts(edits);
                Ok(wrong == "", $"{gate.Kind}: and the same after the praise book mode; wrong parts: '{wrong}'");
            }

            Step("licence format panels"); // (shown, with a row that has a format of its own: only the two saves of a template are left on)
            State(LicenceGate.Off);
            Pick(0);
            var source = Field<TabControl>(form, "tabControlSource")!;
            var tabBefore = source.SelectedTab;
            source.SelectedTab = Field<TabPage>(form, "tabDefault")!;
            Field<RadioButton>(form, "IndradioButtonFormat")!.PerformClick();
            string keptBefore = Kept();
            static IEnumerable<string> On(Control owner) => owner is ToolStrip strip
                ? strip.Items.Cast<ToolStripItem>().Where(item => item is not ToolStripSeparator && item.Enabled).Select(item => item.Name ?? "")
                : owner is ButtonBase or NumericUpDown or ComboBox or TextBox ? owner.Enabled ? [owner.Name] : []
                : owner.Controls.Cast<Control>().SelectMany(On);
            foreach (var gate in new[] { LicenceGate.Off, Gate(LicenceCheckKind.Valid, 90), Gate(LicenceCheckKind.Warning, 9), Gate(LicenceCheckKind.Grace, 5), Gate(LicenceCheckKind.Locked) })
            {
                State(gate);
                foreach (var (takes, own) in new[] { (false, false), (true, false), (true, true) }) // (the last one stays for the list and the picture)
                {
                    Call(form, "AllowIndividualFormat", takes, own);
                    string wrong = WrongParts(gate.Allows(LicenceAction.EditLists));
                    Ok(wrong == "", $"{gate.Kind}: every part, the item takes a format={takes}, has its own={own}; wrong parts: '{wrong}'");
                }
                await Settle(500);
                string[] on = [.. On(Field<Control>(form, "DefPanel")!), .. On(Field<Control>(form, "IndPanel")!)];
                bool edits = gate.Allows(LicenceAction.EditLists);
                Ok(edits ? on.Length > 20 && on.Contains("Ind_LoadTemplate") : on.SequenceEqual(["Def_SaveTemplate", "Ind_SaveTemplate"]),
                    $"{gate.Kind}: on in the two format panels ({on.Length}): {string.Join(", ", on)}");
                Picture(form, $"licence-panels-{gate.Kind}");
            }
            Call(form, "AllowIndividualFormat", true, false);
            Field<RadioButton>(form, "IndradioButtonText")!.PerformClick();
            source.SelectedTab = tabBefore;
            Ok(Kept() == keptBefore, "the look at the format panels changed no row and no file");

            Step("licence refused edits");
            foreach (var gate in new[] { Gate(LicenceCheckKind.Grace, 5), Gate(LicenceCheckKind.Locked) })
            {
                State(gate);
                Pick(0);
                await Settle(300);
                string before = Kept(), why = LicenceText.Refusal(gate, LicenceAction.EditLists)!;
                songs.SelectedItems.Clear();
                songs.Items[0].Selected = true;
                foreach (var (what, act) in new (string, Action)[]
                {
                    ("a song added", () => Call(form, "AddFromSongsList", 0)),
                    ("a file added", () => Call(form, "AddExternalFileToWorshipList", ListFile(), 0)),
                    ("row up", () => Call(form, "MoveSongUp")),
                    ("row down", () => Call(form, "MoveSongDown")),
                    ("row removed", () => Call(form, "RemoveWorshipListSong")),
                    ("Open file", () => Call(form, "LocateFileWorshipList")),
                    ("notes", () => Call(form, "EditSessionNotes")),
                    ("list cleared", () => Call(form, "CMenuWorship_Clear_Click", form, EventArgs.Empty)),
                    ("the media settings (A2)", () => Call(form, "Main_Media_Click", form, EventArgs.Empty)),
                    ("a media row edited (A3)", () => Call(form, "Edit_Item", @"MC:\none\none.mp4")),
                    ("a template applied", () => Call(form, "LoadIndividualTemplate")),
                    ("a template of the order applied", () => Call(form, "LoadWorshipListTemplate")),
                })
                {
                    form.ApplyLicence(); // (takes the refusal before off the banner)
                    act();
                    Ok(Kept() == before && BannerText() == why, $"{gate.Kind}: {what}: refused, rows and file as before, the banner is '{BannerText()}'");
                }
                if (Gf.PreviewItem is { Type: "B", Source: ItemSource.WorshipList })
                {
                    foreach (string name in new[] { "Edit_WorshipListSong", "PreviewScreen_DoubleClick" })
                    {
                        form.ApplyLicence();
                        if (name == "Edit_WorshipListSong") Call(form, name); else Call(form, name, form, EventArgs.Empty);
                        Ok(Kept() == before && BannerText() == why, $"{gate.Kind}: {name} on a passage of the order (A1): refused without its window");
                    }
                }
                else Log("LICENCE", $"NOTE the first row of '{ShowList}' is no Bible passage: A1 not tried");
            }

            Step("licence refused sends");
            foreach (var gate in new[] { LicenceGate.Checking, Gate(LicenceCheckKind.Grace, 5), Gate(LicenceCheckKind.Locked), Gate(LicenceCheckKind.NotRegistered) })
            {
                State(gate);
                string why = LicenceText.Refusal(gate, LicenceAction.SendOutsideOrder)!;
                songs.SelectedItems.Clear();
                songs.Items[1].Selected = true;
                Call(form, "SongsListIndexChanged");
                Call(form, "PreviewItemToLive");
                Ok(!Gf.Show.Running && BannerText() == why && !Field<CheckBox>(form, "cbGoLive")!.Checked, $"{gate.Kind}: a song outside the order does not go live: '{BannerText()}'");
                Call(form, "AlertWindow_OnMessage", 0, "");
                Ok(!Gf.Show.Running && !Gf.Alert.MessageRequested, $"{gate.Kind}: no alert, and none waits for the next show");
                using (var alert = new FrmShowAlert())
                {
                    string kept = File.Exists(Gf.Paths.AlertsFile) ? File.ReadAllText(Gf.Paths.AlertsFile) : "";
                    alert.OnMessage += (code, text) => Call(form, "AlertWindow_OnMessage", code, text);
                    Field<ComboBox>(alert, "cbMessageAlert")!.Text = "harness refused alert";
                    Call(alert, "MessageShow_Click", alert, EventArgs.Empty);
                    Ok(!Gf.Show.Running && kept == (File.Exists(Gf.Paths.AlertsFile) ? File.ReadAllText(Gf.Paths.AlertsFile) : ""), $"{gate.Kind}: the text of a refused alert is not in the history file");
                }
                // The song is on the output (no show: allowed), nothing in the preview, no row selected: "go live, next".
                form.CopyPreviewToOutput();
                list.SelectedItems.Clear();
                Gf.PreviewItem.ItemID = "";
                form.ApplyLicence();
                Call(form, "Menu_PreviewGoLiveNext_Click", form, EventArgs.Empty);
                Ok(!Gf.Show.Running && list.SelectedItems.Count == 0 && Gf.PreviewItem.ItemID == "" && BannerText() == why, $"{gate.Kind}: 'go live, next' with a song on the output: refused, the selection and the preview stay: '{BannerText()}'");
                form.SetLiveCamera(true);
                Ok(!Gf.ShowLiveCam && form.CameraWindow == null, $"{gate.Kind}: the live camera stays off (DirectShow there: {Gf.WMP_Present})");
                if (gate.Allows(LicenceAction.SendOrderItem)) continue;
                Pick(0);
                GoLiveMethod().Invoke(form, [true]);
                Ok(!Gf.Show.Running && !Field<CheckBox>(form, "cbGoLive")!.Checked, $"{gate.Kind}: Go Live starts no show and its button is out");
            }
            if (Field<CaptionSession>(form, "_captionSession") is { } captions && Field<CaptionConsoleViewModel>(form.CaptionTab!, "_editor") is { } editor)
            {
                State(Gate(LicenceCheckKind.Grace, 5));
                string draft = editor.DraftText;
                editor.DraftText = "harness caption";
                editor.TakeAndClear();
                Ok(!captions.HasText && editor.DraftText == "harness caption" && BannerText() != "" && BannerText() == LicenceText.Refusal(FrmMain.Licence.Gate, LicenceAction.SendOutsideOrder),
                    $"Grace: a caption is refused, its text stays in the box ('{editor.DraftText}'), the banner is '{BannerText()}'");
                form.ApplyLicence();
                Field<ToolStripItem[]>(form, "_captionMenu")![2].PerformClick();
                Ok(!captions.HasText && BannerText() == LicenceText.Refusal(FrmMain.Licence.Gate, LicenceAction.SendOutsideOrder), $"Grace: F6 shows no caption: '{BannerText()}'");
                editor.DraftText = draft;
            }
            else Ok(false, "the caption tab is there");

            Step("licence show");
            State(Gate(LicenceCheckKind.Grace, 5));
            try
            {
                if (await OnAirShowStart(form)) // (a row of the order, by CopyPreviewToOutput and GoLive)
                {
                    Ok(Gf.Show.Running, "Grace: an item of the order goes live");
                    var audience = Field<FrmLaunchShow>(form, "LiveShow")!.Bounds;
                    using var showBefore = ScreenShot(audience, "licence-show-grace");
                    string output = Gf.OutputItem.Type + Gf.OutputItem.ItemID;
                    form.LiveBlack(Gf.Show.Black = true);
                    await Settle(500);
                    songs.SelectedItems.Clear();
                    songs.Items[1].Selected = true;
                    Call(form, "SongsListIndexChanged");
                    Gf.Shortcuts.GlobalF7 = true; // (no hook is there: the handler is called)
                    form.ApplyLicence();
                    try { Field<KeyboardActionHandler>(form, "_keyboardHandler")!.HandleGlobalFunctionKey(Keys.F7); }
                    finally { Gf.Shortcuts.GlobalF7 = false; }
                    await Settle(500);
                    Ok(Gf.Show.Black && Gf.OutputItem.Type + Gf.OutputItem.ItemID == output && BannerText() == LicenceText.Refusal(FrmMain.Licence.Gate, LicenceAction.SendOutsideOrder),
                        $"Grace: F7 with a song outside the order sends nothing and the black screen stays: '{BannerText()}'");
                    form.LiveBlack(Gf.Show.Black = false);
                    await Settle(1000);
                    Picture(form, "licence-show-refused");
                    using (var refusedShot = ScreenShot(audience, "licence-show-refused"))
                    {
                        if (showBefore == null || refusedShot == null || OneColour(showBefore)) Log("LICENCE", "NOTE NOT CHECKED: the audience screen could not be captured");
                        else Ok(Compare(showBefore, refusedShot).Differ == 0, "Grace: the audience screen is the same, to the pixel, while the main window tells the refusal");
                    }
                    // A song dropped on an order without rows (the rows are taken out for the drop only).
                    var rows = list.Items.Cast<ListViewItem>().ToArray();
                    var place = (Gf.OutputItem.CurItemNo, Gf.Show.StartPresAt);
                    list.Items.Clear();
                    try
                    {
                        typeof(FrmMain).GetField("DragListView", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, "SongsList");
                        var at = list.PointToScreen(new System.Drawing.Point(5, 5));
                        Call(form, "WorshipList_DragDrop", list, new DragEventArgs(new DataObject("System.Windows.Forms.ListView+SelectedListViewItemCollection", "x"), 0, at.X, at.Y, DragDropEffects.Copy, DragDropEffects.Copy));
                        Ok(Gf.Show.Running && list.Items.Count == 0 && place == (Gf.OutputItem.CurItemNo, Gf.Show.StartPresAt), "Grace: a refused drop on an empty order leaves the show on and its place");
                    }
                    finally
                    {
                        typeof(FrmMain).GetField("DragListView", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, "");
                        if (list.Items.Count == 0) list.Items.AddRange(rows);
                    }
                    State(Gate(LicenceCheckKind.Locked));
                    await Settle(500);
                    Ok(Gf.Show.Running, "a change of the state does not touch the running show");
                    using var lockedShot = ScreenShot(audience, "licence-show-locked");
                    if (showBefore != null && lockedShot != null && !OneColour(showBefore)) Ok(Compare(showBefore, lockedShot).Differ == 0, "Locked: the audience screen is the same, to the pixel");
                }
            }
            finally { await OnAirShowStop(form); }

            Step("licence window");
            State(Gate(LicenceCheckKind.Locked));
            Ok(!Application.OpenForms.OfType<FrmLicence>().Any(), "the licence window never opened by itself");
            Field<Button>(form, "_licenceBannerButton")!.PerformClick();
            await Settle(500);
            var window = Application.OpenForms.OfType<FrmLicence>().SingleOrDefault();
            Ok(window is { Visible: true, Modal: false } && form.Enabled, "the banner's button opens the licence window, not modal");
            if (window != null)
            {
                Ok(Field<Label>(window, "_daysLeft")!.Text == "", $"Locked: the days left are empty in the licence window: '{Field<Label>(window, "_daysLeft")!.Text}'");
                Picture(window, "licence-window");
            }
            Picture(form, "licence-banner");
            window?.Close();

            State(LicenceGate.Off);
            await Settle(500);
            var splitsAfter = Splits();
            Ok(BannerText() == "" && splitsBefore.Zip(splitsAfter, (a, b) => Math.Abs(a - b)).Max() <= 2,
                $"off again: no banner, the splitters are where they were ({string.Join(",", splitsBefore)} -> {string.Join(",", splitsAfter)})");

            // The longest sentence of the banner in the narrowest window.
            Step("licence narrow window");
            State(Gate(LicenceCheckKind.Locked));
            FrmMain.Licence.Allows(LicenceAction.SendOutsideOrder); // (asks and is refused: the banner tells it)
            form.WindowState = FormWindowState.Normal;
            form.Size = new System.Drawing.Size(form.MinimumSize.Width, 900);
            await Settle(1000);
            var text = Field<Label>(form, "_licenceBannerText")!;
            var needs = TextRenderer.MeasureText(text.Text, text.Font, new System.Drawing.Size(text.ClientSize.Width, int.MaxValue), TextFormatFlags.WordBreak);
            Ok(needs.Height <= text.ClientSize.Height, $"the longest sentence is whole in the narrowest window ({form.Width} px): needs {needs.Height} px of {text.ClientSize.Height}: '{text.Text}'");
            Picture(form, "licence-narrow");
            form.WindowState = FormWindowState.Maximized;
            await Settle(500);
        }
        finally { State(LicenceGate.Off); }
    }
}
