// The paging phase (a065, Ps 119 parity with Axicultuss): a whole chapter opened in the preview from the unified
// search; the inputs its pages are measured with (SongPageLayout.Paginate) and how each page was cut are logged as
// [PAGING] lines, to be set beside the Axicultuss harness's paging phase. Reads only.
using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Axicultus.Wpf;
using Axicultus.Wpf.Data;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private static async Task PagingPhase()
    {
        Ctx("paging");
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        object? Call(object target, string name, params object?[] args) => target.GetType().GetMethod(name, Any)!.Invoke(target, args);
        var settings = _sp.GetRequiredService<ISettingsService>();
        foreach (string query in new[] { "시 119", "시 23" })
        {
            var hit = (await _vm.FindUnifiedSearchHitsAsync(query)).FirstOrDefault(h => h.Kind == UnifiedSearchHitKind.Bible && h.IsChapterOnly);
            if (hit is null) { Log("PAGING", $"FAIL no Bible chapter hit for '{query}'"); continue; }
            await _vm.OpenUnifiedSearchHitAsync(hit, send: false);
            await Settle(1000);
            if (_vm.PreviewPanelItem is not { } item || !LiveItemKindMatcher.IsBible(item.Kind)) { Log("PAGING", $"FAIL '{query}' did not reach the preview"); continue; }

            // As MainViewModel.GetSongPages.
            item = (LiveQueueItem)Call(_vm, "RestoreBibleLayout", item)!;
            var layout = (SongPageLayout?)Call(_vm, "CurrentSongLayout", item) ?? (SongPageLayout)Call(_vm, "DefaultBibleLayout")!;
            string? format = item.UseIndividualFormatting ? item.FormatData : null;
            int panel = settings.Get(AxicultusSettingKeys.PanelHeightPercent);
            int? top = ItemDisplayFormat.Read(format)?.Top1;
            double notationFactor = ItemDisplayFormat.Read(format)?.Flag(4) ?? settings.Get(AxicultusSettingKeys.LyricsMonitorShowNotations)
                ? settings.Current.Operator.NotationPercent / 100d : 0;
            var measureType = typeof(SongPageLayout).GetNestedType("Measure", Any)!;
            using var measure = (IDisposable)Activator.CreateInstance(measureType, Any, null,
                [layout, SongFormatData.Parse(format), _vm.SampleScreenHeight, panel, top, null, false, notationFactor], null)!;
            T Get<T>(string name) => (T)(measureType.GetField(name, Any)?.GetValue(measure) ?? measureType.GetProperty(name, Any)!.GetValue(measure)!);
            var font = Get<System.Drawing.Font>("_font");
            double lineHeight = Get<double>("_lineHeight"), available = Get<double>("AvailableHeight");
            double Lines(string line) => (double)measureType.GetMethod("Required", Any)!.Invoke(measure, [line])! / lineHeight;

            Log("PAGING", $"NOTE '{query}' -> '{item.Title}': {_vm.PreviewLyricsPages.Count} pages; screen 960x{_vm.SampleScreenHeight}; layout {layout with { Fields = null }}; " +
                $"item format {(format is null ? "none (list/folder)" : format)}; panel {panel}%; top {top?.ToString() ?? "layout"}; notation factor {notationFactor}");
            Log("PAGING", $"NOTE measured with: font '{font.Name}' {font.Size:0.##}pt, text width {Get<float>("_textWidth"):0}, line height {lineHeight:0.#}, " +
                $"available {available:0.#} ({available / lineHeight:0.##} lines), line spacing {layout.LineSpacing} (+0.05)");
            foreach (var page in _vm.PreviewLyricsPages.Take(4))
                Log("PAGING", $"NOTE page {page.PageIndex + 1}: " + string.Join(" ; ", page.BodyText.Split('\n').Select(line => $"[{Lines(line):0.#} lines] {(line.Length > 24 ? line[..24] + "…" : line)}")));
        }
    }
}
