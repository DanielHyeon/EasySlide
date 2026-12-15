// The editopen phase (a089 task 3.0, operator 2026-12-15: let the text boxes be fixed while the app stays open): with the app open and
// not on air, the service preparation server's code refits a "shrink text on overflow" box of a deck copy and draws its
// slide (EditOpenRun: the EditedDecks tool, its PowerPoint on a private desktop; no new PowerPoint window on the normal
// desktop, the app's PowerPoint the same process, its Visible flag and open files the same when the server answered, read
// through the running object table). The app first puts a show copy of the deck into its preview and output columns (the
// output window stays closed: an open output is on air, and the server then refuses PowerPoint), so it holds a PowerPoint
// before the edit; if no PowerPoint of the app's is found then, the output says what was not checked. While the server's
// PowerPoint is still ending the app starts its show (the reverse direction). Then the app opens and shows the refitted
// deck as the editeddeck phase does (its own list 98.editopen). Needs tools\AxicultussHarness\New-EditedDecks.ps1 first.
// Results are [EDITEDDECK] PASS/FAIL lines. No OS input.
using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Threading;
using Axicultus.Module;
using Axicultus.Wpf;
using Microsoft.Extensions.DependencyInjection;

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
            // The deck the app opens first and shows while the server's PowerPoint ends (outside the server's folder).
            string showDeck = Path.Combine(Directory.CreateDirectory(Path.Combine(_work, "editopen-show")).FullName, "editopen 쇼.pptx");
            File.Copy(source, showDeck, true);
            File.SetAttributes(showDeck, FileAttributes.Normal);
            var showItem = new LiveQueueItem("ppt:editopen-show", Path.GetFileNameWithoutExtension(showDeck), LiveItemKinds.PowerPoint) { ContentPath = showDeck };
            Ctx("editopen show deck to the output");
            _vm.LoadQueue([showItem]);
            await Settle(1000);
            showItem = _vm.Queue.First();
            _vm.SelectedItem = showItem;
            bool previewed = await EditedUntil(() => Task.FromResult(EditedSamePath(_vm.PowerPoint.LoadedContentPath, showDeck) && _vm.PowerPoint.SlideCount > 0), 120_000);
            await Exec("CopyPreviewToOutputCommand", null, 2000);
            bool output = previewed && await EditedUntil(() => Task.FromResult(EditedSamePath(_vm.OutputPowerPoint.LoadedContentPath, showDeck) && _vm.OutputPowerPoint.SlideCount > 0), 120_000);
            EditedCheck(output, $"editopen: the show deck is in the output ({_vm.OutputPowerPoint.SlideCount} slides, file {Path.GetFileName(_vm.OutputPowerPoint.LoadedContentPath ?? "")})");

            var show = _sp.GetRequiredService<Axicultus.Wpf.Rendering.IPowerPointSlideShowControl>();
            bool shown = false;
            int? native = null;
            async Task<bool> OnSlide1()
            {
                native = await show.ReadOutputPositionAsync(showDeck);
                return _vm.IsShowRunning && native == 1;
            }
            async Task WhileEnding(int? helpers)
            {
                bool ending = helpers is int p && EditOpenRun.PowerPoints().Contains(p);
                Ctx("editopen show while the server's PowerPoint ends");
                // The output window is opened only now: an open output is on air, and the server refuses PowerPoint then.
                await Exec("OpenOutputCommand", null, 0);
                _vm.SelectedItem = showItem;
                await Exec("GoLiveCommand", null, 0);
                shown = await EditedUntil(OnSlide1, 60_000);
                bool stillEnding = helpers is int q && EditOpenRun.PowerPoints().Contains(q);
                EditedCheck(shown, $"editopen: the app started its show while the server's PowerPoint ended (show slide {native?.ToString() ?? "none"}, show running {_vm.IsShowRunning})");
                EditedCheck(ending, $"editopen: the server's PowerPoint (process {helpers}) was still ending when the show started (still there once the show ran: {stillEnding})");
            }
            var deckNode = await EditOpenRun.RunAsync(tool, sourceCopy, Path.Combine(folder, "made"), (pass, what) => EditedCheck(pass, "editopen: " + what), note => Log("EDITEDDECK", "NOTE editopen: " + note),
                appMustHold: false, whileEnding: WhileEnding);
            if (shown)
            {
                EditedCheck(await OnSlide1(), $"editopen: the app's show still runs after the server's PowerPoint has ended (show slide {native?.ToString() ?? "none"}, show running {_vm.IsShowRunning})");
                Ctx("editopen show stop");
                await OnAirPowerPointStop("editopen show"); // [ONAIR] lines
                if (_vm.IsShowRunning) await Exec("StopLiveCommand", null, 3000);
                EditedCheck(!_vm.IsShowRunning, "editopen: the show stopped");
            }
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
