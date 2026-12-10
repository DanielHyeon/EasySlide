// a066 (a065 mirror): no slide text is cut. The pages are cut with GDI+ measures (SongPageLayout.Paginate) and drawn
// with WPF's wrapping, which can need a line more: a page cut by measurement is drawn smaller when it does not fit
// (LyricParagraphSurface ShrinkToFit), never clipped at the bottom of its room nor run off the slide. Each slide of each
// order row is drawn in the preview, with "largest font" off and on; every line the body lays out must be inside its
// room and the slide. Results are [LIVEVIEW] PASS/FAIL lines.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Axicultus.Wpf;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private static IEnumerable<DependencyObject> VisualDescendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in VisualDescendants(child)) yield return below;
        }
    }

    private static async Task SlideFitChecks()
    {
        Ctx("liveview slides fit");
        var settings = _sp.GetRequiredService<ISettingsService>();
        var largestKey = new SettingKey<bool>("operator.LargestFont", false);
        bool largestBefore = settings.Get(largestKey);
        var scene = (FrameworkElement)_main.FindName("ClassicPreviewScene");
        var selectedBefore = _vm.SelectedItem;
        try
        {
            foreach (bool largest in new[] { largestBefore, !largestBefore })
            {
                settings.Set(largestKey, largest);
                await Settle(800);
                var cut = new List<string>();
                int slides = 0;
                double margin = double.MaxValue;
                string tightest = "";
                void Read(LiveQueueItem row, int page)
                {
                    slides++;
                    foreach (var surface in VisualDescendants(scene).OfType<LyricParagraphSurface>().Where(s => s.IsVisible && s.Paragraph != null))
                    {
                        var rows = surface.Rows().ToList();
                        if (rows.Count == 0) continue;
                        double bottom = rows[^1].Top + rows[^1].Height;
                        double sceneBottom = surface.TranslatePoint(new Point(0, Math.Min(bottom, surface.ActualHeight)), scene).Y;
                        double sceneTop = surface.TranslatePoint(new Point(0, 0), scene).Y;
                        string where = $"{row.Title} {page + 1}/{_vm.PreviewLyricsPages.Count}";
                        if (bottom > surface.ActualHeight + .5 || sceneTop < -.5 || sceneBottom > scene.ActualHeight + .5)
                            cut.Add($"{where} (lines to {bottom:0} of a {surface.ActualHeight:0} DIP room, at {sceneTop:0}-{sceneBottom:0} of {scene.ActualHeight:0})");
                        double room = Math.Min(surface.ActualHeight - bottom, scene.ActualHeight - sceneBottom);
                        if (room < margin) { margin = room; tightest = $"{where}: {room:0.0} DIP"; }
                    }
                    // The plain text block (no paragraph): the text it would need at its width against what it has. (a075: the
                    // output's own scene, its region 1 body.)
                    if (VisualDescendants(scene).OfType<TextBlock>().FirstOrDefault(t => t.IsVisible
                            && System.Windows.Data.BindingOperations.GetBindingExpression(t, TextBlock.TextProperty)?.ParentBinding.Path.Path == "BodyText") is { } block
                        && !VisualDescendants(scene).OfType<LyricParagraphSurface>().Any(s => s.IsVisible && s.Paragraph != null))
                    {
                        var copy = new TextBlock
                        {
                            Text = block.Text, FontSize = block.FontSize, FontFamily = block.FontFamily, FontWeight = block.FontWeight,
                            FontStyle = block.FontStyle, LineHeight = block.LineHeight, LineStackingStrategy = block.LineStackingStrategy,
                            TextWrapping = TextWrapping.Wrap,
                        };
                        copy.Measure(new Size(block.ActualWidth, double.PositiveInfinity));
                        if (copy.DesiredSize.Height > block.ActualHeight + .5)
                            cut.Add($"{row.Title} {page + 1} (plain text needs {copy.DesiredSize.Height:0} of {block.ActualHeight:0} DIP)");
                    }
                }
                foreach (var row in _vm.Queue.Where(r => LiveItemKindMatcher.IsSong(r.Kind) || LiveItemKindMatcher.IsBible(r.Kind) || r.Kind == LiveItemKinds.Notice).Take(12))
                {
                    _vm.SelectedItem = row;
                    await Settle(800);
                    int pages = Math.Min(_vm.PreviewLyricsPages.Count, 24);
                    for (int page = 0; page < pages; page++)
                    {
                        _vm.GoToPreviewLyricsPageCommand.Execute(page);
                        await Settle(250);
                        Read(row, page);
                    }
                }
                Log("LIVEVIEW", $"{(cut.Count == 0 && slides > 0 ? "PASS" : "FAIL")} largest font {(largest ? "on" : "off")}: {slides} slides drawn, "
                    + (cut.Count == 0 ? $"no text cut (tightest {tightest})" : $"{cut.Count} cut: {string.Join(" | ", cut.Take(6))}"));
            }
        }
        finally
        {
            settings.Set(largestKey, largestBefore);
            if (selectedBefore != null && _vm.Queue.Contains(selectedBefore)) _vm.SelectedItem = selectedBefore;
        }
    }
}
