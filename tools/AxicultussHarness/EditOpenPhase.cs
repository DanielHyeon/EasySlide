// The editopen phase (a089 task 3.0, operator 2026-12-15: let the text boxes be fixed while the app stays open): with the app open and
// not on air, the service preparation server's code refits a "shrink text on overflow" box of a deck copy and draws its
// slide (EditOpenRun: the EditedDecks tool, its PowerPoint on a private desktop; no new PowerPoint window on the normal
// desktop, the app's PowerPoint the same process with nothing of the server's open in it, its Visible flag and open files
// the same when the server answered), the app starts a show while the server's PowerPoint is still ending (the reverse
// direction), then the app opens and shows the refitted deck as the editeddeck phase does (its own list 98.editopen).
// Needs New-EditedDecks.ps1 first (the manifest names the tool and the source copy). Results are [EDITEDDECK] PASS/FAIL
// lines. No OS input.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;
using Axicultus.Util;

namespace Harness;

internal static partial class Program
{
    // The files open in the app's PowerPoint (MainPPT, made on this thread).
    private static string[] AppPresentations(FrmMain form)
    {
        if (Field<OfficeLib.PowerPoint>(form, "MainPPT")?.prePowerPointApp is not { } app) return [];
        using var presentations = app.Presentations;
        var names = new List<string>();
        for (int i = 1; i <= presentations.Count; i++)
        {
            using var presentation = presentations[i];
            names.Add(presentation.FullName);
        }
        return [.. names];
    }

    private static async Task EditOpenPhase(FrmMain form)
    {
        Stage("editopen");
        int unhandledAtStart = _unhandled;
        using var dialogs = new PowerPointDialogWatch();
        try
        {
            string manifest = EditedManifestPath();
            var root = File.Exists(manifest) ? JsonNode.Parse(File.ReadAllText(manifest)) : null;
            if (root?["tool"]?.GetValue<string>() is not { } tool || root["sourceCopy"]?.GetValue<string>() is not { } source || !File.Exists(tool) || !File.Exists(source))
            {
                EditedCheck(false, $"editopen: the manifest names the tool and the source copy (run New-EditedDecks.ps1 again): {manifest}");
                return;
            }
            EditedCheck(!Gf.Show.Running && !OnAirMarkThere(), $"editopen: the app is open and not on air (show {Gf.Show.Running}, mark {OnAirMarkThere()})");
            string folder = Directory.CreateDirectory(Path.Combine(Gf.Paths.Root, "editopen")).FullName;
            string sourceCopy = Path.Combine(folder, "source.pptx");
            File.Copy(source, sourceCopy, true);
            File.SetAttributes(sourceCopy, FileAttributes.Normal);
            string made = Path.Combine(folder, "made");
            // The deck the app shows while the server's PowerPoint ends (outside the server's folder).
            string showDeck = Path.Combine(Directory.CreateDirectory(Path.Combine(Gf.Paths.Root, "editopen-show")).FullName, "editopen 쇼.pptx");
            File.Copy(source, showDeck, true);
            File.SetAttributes(showDeck, FileAttributes.Normal);
            const string name = "98.editopen";
            var list = Field<ListView>(form, "WorshipListItems")!;
            if (!await OpenOwnList(form, name, [new ServiceListEntry("P1", showDeck, "", "")]))
            {
                EditedCheck(false, $"editopen: the list '{name}' is open (now '{Gf.OpenLists.WorshipList}', {list.Items.Count} row(s))");
                return;
            }
            Step("editopen show deck to the output");
            list.SelectedItems.Clear();
            list.Items[0].Selected = list.Items[0].Focused = true;
            Call(form, "WorshipListIndexChanged");
            bool previewed = await Until(() => SamePath(Gf.PreviewItem.Path, showDeck) && Gf.PreviewItem.TotalSlides > 0, 120_000);
            form.CopyPreviewToOutput();
            bool output = previewed && await Until(() => SamePath(Gf.OutputItem.Path, showDeck) && Gf.OutputItem.TotalSlides > 0, 120_000);
            EditedCheck(output, $"editopen: the show deck is in the output column ({Gf.OutputItem.TotalSlides} slides)");
            EditedCheck(Field<OfficeLib.PowerPoint>(form, "MainPPT")?.prePowerPointApp is not null, "editopen: the app holds its PowerPoint object (MainPPT) before the edit");
            var display = DisplayInfo.ResolveLaunchDisplays();
            bool dual = display.Enabled && display.IsDual;

            string[] appBefore = AppPresentations(form);
            bool shown = false;
            async Task WhileEnding(int? helpers)
            {
                string[] appAtAnswer = AppPresentations(form);
                EditedCheck(!appAtAnswer.Except(appBefore).Any() && !appAtAnswer.Any(p => PathText.Within(p, folder)),
                    $"editopen: nothing of the server's is open in the app's PowerPoint when it answered (before: {string.Join(" | ", appBefore)}; at the answer: {string.Join(" | ", appAtAnswer)})");
                if (!dual)
                {
                    Log("EDITEDDECK", $"NOTE SKIPPED editopen: the show while the server's PowerPoint ends: no dual-monitor output in the copy ({display})");
                    return;
                }
                bool ending = helpers is int p && EditOpenRun.PowerPoints().Contains(p);
                Step("editopen show while the server's PowerPoint ends");
                GoLiveMethod().Invoke(form, [true]);
                shown = await Until(() => Gf.Show.Running && SamePath(Gf.LiveItem.Path, showDeck) && Gf.LivePP.ReadRunSlideNumber() == 1, 60_000);
                bool stillEnding = helpers is int q && EditOpenRun.PowerPoints().Contains(q);
                EditedCheck(shown, $"editopen: the app started its show while the server's PowerPoint ended (show slide {Gf.LivePP.ReadRunSlideNumber()?.ToString() ?? "none"})");
                EditedCheck(ending, $"editopen: the server's PowerPoint (process {helpers}) was still ending when the show started (still there once the show ran: {stillEnding})");
            }
            var deckNode = await EditOpenRun.RunAsync(tool, sourceCopy, made, (pass, what) => EditedCheck(pass, "editopen: " + what), note => Log("EDITEDDECK", "NOTE editopen: " + note),
                appMustHold: true, whileEnding: WhileEnding);
            if (shown)
            {
                EditedCheck(Gf.Show.Running && Gf.LivePP.ReadRunSlideNumber() == 1, $"editopen: the app's show still runs after the server's PowerPoint has ended (show slide {Gf.LivePP.ReadRunSlideNumber()?.ToString() ?? "none"})");
                Step("editopen show stop");
                await OnAirPowerPointStop(form, "editopen show"); // [ONAIR] lines
                await OnAirShowStop(form);
                EditedCheck(!Gf.Show.Running, "editopen: the show stopped");
            }
            if (deckNode is null) return;

            string copy = Path.Combine(folder, "편집 확인 editopen.pptx");
            File.Copy(deckNode["path"]!.GetValue<string>(), copy, true);
            var markers = deckNode["markers"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.AsArray().Select(n => n!.GetValue<int>()).ToArray());
            var deck = new EditedDeck("editopen", copy, deckNode["slides"]!.GetValue<int>(), markers, deckNode["how"]!.GetValue<string>());
            if (!await OpenOwnList(form, name, [new ServiceListEntry("P1", showDeck, "", ""), new ServiceListEntry("P1", deck.Path, "", "")]))
            {
                EditedCheck(false, $"the list '{name}' with the refitted deck is open (now '{Gf.OpenLists.WorshipList}', {list.Items.Count} row(s))");
                return;
            }
            await EditedDeckRow(form, list, 1, deck);
        }
        catch (Exception ex) { HarnessError("the editopen phase", ex); }
        finally
        {
            if (Gf.Show.Running) await OnAirShowStop(form);
            if (form.CaptionTabShown) form.ShowCaptionTab(false);
            await Settle(1000);
            Log("EDITEDDECK", $"NOTE editopen: PowerPoint's visible windows during the phase: {dialogs.Seen}");
            EditedCheck(dialogs.Dialogs.Length == 0, "editopen: no PowerPoint dialog (a repair or error prompt) appeared: " + (dialogs.Dialogs.Length == 0 ? "none" : string.Join(" | ", dialogs.Dialogs)));
            EditedCheck(_unhandled == unhandledAtStart, $"editopen: no unhandled exception in the phase ({_unhandled - unhandledAtStart})");
        }
    }
}
