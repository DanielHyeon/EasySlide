// The editopen phase (a089 task 3.0, operator 2026-12-15: "앱을 켜둔채로 글상자를 수정할수 있게 해줘"): with the app open and
// not on air, the service preparation server's code refits a "shrink text on overflow" box of a deck copy and draws its
// slide (EditOpenRun: the EditedDecks tool, its PowerPoint on a private desktop; no new PowerPoint window on the normal
// desktop, the app's PowerPoint, when it has one, the same process), then the app opens and shows that deck as the
// editeddeck phase does (its own list 98.editopen). The app's PowerPoint lives on its own STA thread, so what is open in
// it is not asked here; that the server never used it shows in the process the helper reported. Needs
// tools\AxicultussHarness\New-EditedDecks.ps1 first. Results are [EDITEDDECK] PASS/FAIL lines. No OS input.
using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Threading;
using Axicultus.Module;
using Axicultus.Wpf;

namespace Harness;

internal static partial class Program
{
    private static async Task EditOpenPhase()
    {
        Ctx("editopen");
        int unhandled = 0;
        void OnUnhandled(object? sender, DispatcherUnhandledExceptionEventArgs e) => unhandled++;
        _app.DispatcherUnhandledException += OnUnhandled;
        using var dialogs = new PowerPointDialogWatch();
        try
        {
            string manifest = EditedManifestPath();
            var root = File.Exists(manifest) ? JsonNode.Parse(File.ReadAllText(manifest)) : null;
            if (root?["tool"]?.GetValue<string>() is not { } tool || root["sourceCopy"]?.GetValue<string>() is not { } source || !File.Exists(tool) || !File.Exists(source))
            {
                EditedCheck(false, $"editopen: the manifest names the tool and the source copy (run tools\\AxicultussHarness\\New-EditedDecks.ps1 again): {manifest}");
                return;
            }
            EditedCheck(!_vm.IsShowRunning && !OnAirMark.Exists(), $"editopen: the app is open and not on air (show {_vm.IsShowRunning}, mark {OnAirMark.Exists()})");
            string folder = Directory.CreateDirectory(Path.Combine(_work, "editopen")).FullName;
            string sourceCopy = Path.Combine(folder, "source.pptx");
            File.Copy(source, sourceCopy, true);
            File.SetAttributes(sourceCopy, FileAttributes.Normal);
            var deckNode = await EditOpenRun.RunAsync(tool, sourceCopy, Path.Combine(folder, "made"), (pass, what) => EditedCheck(pass, "editopen: " + what), note => Log("EDITEDDECK", "NOTE editopen: " + note));
            if (deckNode is null) return;

            string copy = Path.Combine(folder, "편집 확인 editopen.pptx");
            File.Copy(deckNode["path"]!.GetValue<string>(), copy, true);
            var markers = deckNode["markers"]!.AsObject().ToDictionary(p => p.Key, p => p.Value!.AsArray().Select(n => n!.GetValue<int>()).ToArray());
            var deck = new EditedDeck("editopen", copy, deckNode["slides"]!.GetValue<int>(), markers, deckNode["how"]!.GetValue<string>());
            const string name = "98.editopen";
            Ctx("editopen list");
            _vm.LoadQueue([new LiveQueueItem("ppt:editopen-1", Path.GetFileNameWithoutExtension(copy), LiveItemKinds.PowerPoint) { ContentPath = copy }]);
            await _vm.SaveWorshipListAsync(name);
            _vm.LoadQueue([]);
            await _vm.LoadWorshipListAsync(name);
            await Settle(1500);
            var rows = _vm.Queue.ToList();
            bool opened = _vm.CurrentWorshipListName == name && rows.Count == 1 && EditedSamePath(rows[0].ContentPath, copy);
            EditedCheck(opened, $"editopen: the worship list '{name}' with the refitted deck saved and opened again: '{_vm.CurrentWorshipListName}', " +
                string.Join(" | ", rows.Select(r => $"[{r.Kind}] {r.ContentPath}")));
            if (!opened) return;
            await Exec("OpenOutputCommand", null, 2000);
            await EditedDeckRow(rows[0], deck);
        }
        catch (Exception ex) { unhandled++; Log("HARNESS-ERROR", "the editopen phase failed: " + ex); }
        finally
        {
            Ctx("editopen end");
            if (_vm.IsShowRunning) await Exec("StopLiveCommand", null, 3000);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 2500);
            if (_main.CaptionTab is { IsVisible: true }) _main.ShowCaptionTab(false);
            await Settle(1000);
            _app.DispatcherUnhandledException -= OnUnhandled;
            Log("EDITEDDECK", $"NOTE editopen: PowerPoint's visible windows during the phase: {dialogs.Seen}");
            EditedCheck(dialogs.Dialogs.Length == 0, "editopen: no PowerPoint dialog (a repair or error prompt) appeared: " + (dialogs.Dialogs.Length == 0 ? "none" : string.Join(" | ", dialogs.Dialogs)));
            EditedCheck(unhandled == 0, $"editopen: no unhandled exception in the phase ({unhandled})");
        }
    }
}
