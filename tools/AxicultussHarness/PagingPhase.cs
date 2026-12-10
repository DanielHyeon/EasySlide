// The paging phase (a065, Ps 119 parity with the WPF app): a whole chapter opened in the preview from the unified
// search; the inputs the slides are measured with and how each slide was cut are logged as [PAGING] lines, to be set
// beside the WPF harness's paging phase. Reads only; no OS input.
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Module;

namespace Harness;

internal static partial class Program
{
    private static async Task PagingPhase(FrmMain form)
    {
        Step("paging");
        try
        {
            foreach (string query in new[] { "시 119", "시 23" })
            {
                form.OpenUnifiedSearch();
                Field<ToolStripTextBox>(form, "Main_UnifiedSearch")!.Text = query;
                await Settle(500);
                string hit = form.SearchResultTexts.FirstOrDefault(t => t.StartsWith("성경")) ?? "";
                if (hit.Length == 0) { Log("PAGING", $"FAIL no Bible hit for '{query}': {string.Join(" | ", form.SearchResultTexts)}"); continue; }
                Field<ListBox>(form, "_searchResults")!.SelectedIndex = form.SearchResultTexts.ToList().IndexOf(hit);
                form.OpenSearchHit(send: false);
                if (!await Until(() => Gf.PreviewItem is { Type: "B" } item && item.Title.Contains(query[2..].Split(' ')[0]), 10_000))
                {
                    Log("PAGING", $"FAIL '{query}' did not reach the preview: {Gf.PreviewItem?.Type} '{Gf.PreviewItem?.Title}'");
                    continue;
                }
                await Settle(800);
                LogPaging(query, Gf.PreviewItem);
            }
        }
        catch (Exception ex) { HarnessError("the paging phase", ex); }
    }

    private static void LogPaging(string query, SongSettings item)
    {
        var region = item.Lyrics[0];
        var folder = Gf.Folders[item.FolderNo];
        int notations = item.UseDefaultFormat ? Gf.ListFormat.ShowNotations : item.Format.ShowNotations;
        double spacing = folder.FontSpacingFactor[0] + (notations > 0 ? Gf.TextLayout.NotationFontFactor : 0);
        Log("PAGING", $"NOTE '{query}' -> '{item.Title}' type {item.Type} folder {item.FolderNo}: {item.TotalSlides} slides; " +
            $"output buffer {Gf.OutputScreen.BufferWidth}x{Gf.OutputScreen.BufferHeight}; list format shows notations {Gf.ListFormat.ShowNotations}, " +
            $"item {(item.UseDefaultFormat ? "uses the list format" : $"own format, notations {item.Format.ShowNotations}")}, toggled {Gf.Show.NotationsToggled}; " +
            $"notation factor {Gf.TextLayout.NotationFontFactor}; panel {Gf.ListFormat.BottomBorderFactor}; split screens {item.SplitScreens}");
        Log("PAGING", $"NOTE measured with: count font '{region.Font?.Name}' {region.Font?.Size:0.##}pt, line-height font '{region.FS_Font?.Name}' " +
            $"{region.FS_Font?.Size:0.##}pt, area {region.FS_Width}x{region.FS_Height} at top {region.FS_Top}; folder line spacing {folder.LineSpacing[0]}, " +
            $"spacing factor {folder.FontSpacingFactor[0]} -> {spacing} with notations; available {(int)(region.FS_Height / spacing)} px");
        var lines = item.LyricsAndNotationsList.Items;
        for (int slide = 1; slide <= Math.Min(4, item.TotalSlides); slide++)
        {
            int start = item.Slide[slide, 1], end = item.Slide[slide, 2];
            string rows = start < 0 ? "(none)" : string.Join(" ; ", Enumerable.Range(start, Math.Max(0, end - start + 1)).Where(i => i < lines.Count)
                .Select(i => $"[{Counted(lines[i].SubItems[4].Text)}] {Short(lines[i].SubItems[2].Text)}"));
            Log("PAGING", $"NOTE slide {slide}: rows {start}-{end}: {rows}");
        }
    }

    // The row's count column: "lines>font size>breaks" (GetLinesRequiredAndAddBreakPlusFont).
    private static string Counted(string column) => column.Split('>') is [var count, var size, ..] ? $"{count} lines at {size}pt" : "not counted";

    private static string Short(string text) => text.Length > 24 ? text[..24] + "…" : text;
}
