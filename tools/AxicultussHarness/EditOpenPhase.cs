// The editopen phase (a089 task 3.0, operator 2026-12-15: "앱을 켜둔채로 글상자를 수정할수 있게 해줘"): with the app open and
// not on air, the service preparation server's code refits a "shrink text on overflow" box of a deck copy and draws its
// slide (EditOpenRun: the EditedDecks tool, its PowerPoint on a private desktop; no new PowerPoint window on the normal
// desktop, the app's PowerPoint the same process with nothing of the server's open in it), then the app opens and shows
// that deck as the editeddeck phase does (its own list 98.editopen). Needs New-EditedDecks.ps1 first (the manifest names
// the tool and the source copy). Results are [EDITEDDECK] PASS/FAIL lines. No OS input.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;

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

            string[] appBefore = AppPresentations(form);
            var deckNode = await EditOpenRun.RunAsync(tool, sourceCopy, made, (pass, what) => EditedCheck(pass, "editopen: " + what), note => Log("EDITEDDECK", "NOTE editopen: " + note));
            string[] appAfter = AppPresentations(form);
            EditedCheck(!appAfter.Except(appBefore).Any() && !appAfter.Any(p => PathText.Within(p, folder)),
                $"editopen: nothing of the server's is open in the app's PowerPoint (before: {string.Join(" | ", appBefore)}; after: {string.Join(" | ", appAfter)})");
            if (deckNode is null) return;

            string copy = Path.Combine(folder, "편집 확인 editopen.pptx");
            File.Copy(deckNode["path"]!.GetValue<string>(), copy, true);
            var markers = deckNode["markers"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.AsArray().Select(n => n!.GetValue<int>()).ToArray());
            var deck = new EditedDeck("editopen", copy, deckNode["slides"]!.GetValue<int>(), markers, deckNode["how"]!.GetValue<string>());
            const string name = "98.editopen";
            var list = Field<ListView>(form, "WorshipListItems")!;
            if (!await OpenOwnList(form, name, [new ServiceListEntry("P1", deck.Path, "", "")]))
            {
                EditedCheck(false, $"the list '{name}' of the refitted deck is open (now '{Gf.OpenLists.WorshipList}', {list.Items.Count} row(s))");
                return;
            }
            await EditedDeckRow(form, list, 0, deck);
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
