using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using OfficeLib;
using Xunit;

namespace Axicultus.Tests;

public class PowerPointThumbnailPanelTests
{
    // a138: the pictures of a deck come one after another; the others keep theirs.
    [Fact]
    public void APictureMadeLaterIsShownAndTheFirstOneGivesAllThumbnailsTheDecksHeight()
    {
        using var session = new Global.SessionTempDirectory();
        string prefix = Path.Combine(session.PathWithSeparator, "work-");
        void Make(int slide, Color colour)
        {
            using var image = new Bitmap(160, 90);
            using (var graphics = Graphics.FromImage(image)) graphics.Clear(colour);
            image.Save(SlideImageManifest.ImagePath(prefix, slide), ImageFormat.Png);
        }
        MonitorPresentationTests.RunOnSta(() =>
        {
            using var panel = new PowerPointThumbnailPanel { Width = 515 };
            using var tip = new ToolTip();
            panel.SetSlideCount(3, tip, _ => new ImageCanvas { PowerPoint = true });
            panel.Display(prefix, 2, tip);
            int placeholder = panel.SlideAt(2).Height;

            Make(1, Color.Blue);
            panel.ShowMade(1);
            Assert.True(panel.SlideAt(0).CalculateImage());
            Assert.All(panel.Controls.Cast<ImageCanvas>(), slide => Assert.Equal(panel.SlideAt(0).Height, slide.Height));
            Assert.NotEqual(placeholder, panel.SlideAt(2).Height);
            Assert.Equal(2, panel.SelectedSlide);

            Make(2, Color.Green);
            panel.ShowMade(2);
            Assert.True(panel.SlideAt(0).IsImageReady); // (not read again)
            Assert.True(panel.SlideAt(1).CalculateImage());
            panel.ShowMade(4); // (a slide the panel does not have)
        });
    }

    [Fact]
    public void SlideClicksRedrawSelectionFromTheLoadedPicturesUntilTheDeckIsReloaded()
    {
        using var session = new Global.SessionTempDirectory();
        string prefix = Path.Combine(session.PathWithSeparator, "live-");
        static void WriteSlide(string path, Color colour)
        {
            using var image = new Bitmap(160, 90);
            using var graphics = Graphics.FromImage(image);
            graphics.Clear(colour);
            image.Save(path, ImageFormat.Png);
        }
        MonitorPresentationTests.RunOnSta(() =>
        {
            using var panel = new PowerPointThumbnailPanel { Width = 515 };
            using var tip = new ToolTip();
            panel.SetSlideCount(2, tip, _ => new ImageCanvas
                { PowerPoint = true, ThinSelectedBorder = true, SelectedBorderColor = Color.Magenta });
            string first = SlideImageManifest.ImagePath(prefix, 1);
            string second = SlideImageManifest.ImagePath(prefix, 2);
            WriteSlide(first, Color.Blue);
            WriteSlide(second, Color.Green);
            panel.Display(prefix, 1, tip);
            foreach (var slide in panel.Controls.Cast<ImageCanvas>())
                Assert.True(slide.CalculateImage());

            File.Delete(first);
            File.Delete(second);
            foreach (int selected in new[] { 2, 1, 2 })
            {
                panel.Display(prefix, selected, tip);
                for (int i = 0; i < 2; i++)
                {
                    var cell = panel.SlideAt(i);
                    using var painted = new Bitmap(cell.Width, cell.Height);
                    cell.DrawToBitmap(painted, cell.ClientRectangle);
                    Assert.True(cell.IsImageReady);
                    Assert.Equal(i + 1 == selected, cell.IsDrawnSelected);
                    Assert.Equal((i == 0 ? Color.Blue : Color.Green).ToArgb(),
                        painted.GetPixel(cell.Width / 2, cell.Height / 2).ToArgb());
                    bool hasSelectionBorder = Enumerable.Range(0, cell.Width / 2)
                        .Select(x => painted.GetPixel(x, cell.Height / 2))
                        .Any(pixel => pixel.R > 180 && pixel.B > 180 && pixel.G < 100);
                    Assert.Equal(i + 1 == selected, hasSelectionBorder);
                }
            }
            WriteSlide(second, Color.Purple);
            File.SetLastWriteTimeUtc(second, DateTime.UtcNow.AddMinutes(1));
            panel.ResetSelection();
            panel.Display(prefix, 2, tip);
            var current = panel.SlideAt(1);
            Assert.True(current.CalculateImage());
            using var updated = new Bitmap(current.Width, current.Height);
            current.DrawToBitmap(updated, current.ClientRectangle);
            Assert.Equal(Color.Purple.ToArgb(), updated.GetPixel(current.Width / 2, current.Height / 2).ToArgb());
        });
    }

    [Fact]
    public void ClosingOneSessionPreservesTheOtherSessionsSlideWithTheSameName()
    {
        using var active = new Global.SessionTempDirectory();
        string activeSlide = SlideImageManifest.ImagePath(Path.Combine(active.PathWithSeparator, "live-"), 1);
        File.WriteAllText(activeSlide, "in use");
        string otherPath;
        using (var other = new Global.SessionTempDirectory())
        {
            otherPath = other.PathWithSeparator;
            Assert.NotEqual(active.PathWithSeparator, otherPath);
            File.WriteAllText(Path.Combine(otherPath, Path.GetFileName(activeSlide)), "other");
        }
        Assert.False(Directory.Exists(otherPath));
        Assert.Equal("in use", File.ReadAllText(activeSlide));
    }

    [Fact]
    public void PowerPointListSortMovesTheSameSelectedFilesBetweenBothOrders()
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            using var list = new ListView { View = View.Details };
            list.Columns.Add("곡");
            _ = list.Handle;
            string[] names = ["1장_다시", "2장_가을", "찬100장_나무"];
            foreach (var name in names)
                list.Items.Add(name).SubItems.Add(@"PC:\찬송\" + name + ".pptx");
            list.Items[0].Selected = list.Items[2].Selected = true;
            FrmMain.SortPowerPointList(list, Module.PowerPointSortOrder.Title);
            Assert.Equal([names[1], names[2], names[0]], list.Items.Cast<ListViewItem>().Select(item => item.Text));
            Assert.Equal([names[2], names[0]], list.SelectedItems.Cast<ListViewItem>().Select(item => item.Text));
            FrmMain.SortPowerPointList(list, Module.PowerPointSortOrder.HymnNumber);
            Assert.Equal(names, list.Items.Cast<ListViewItem>().Select(item => item.Text));
            Assert.Equal([names[0], names[2]], list.SelectedItems.Cast<ListViewItem>().Select(item => item.Text));
        });
    }

    [Fact]
    public void PowerPointFileThumbnailsFollowHymnNumbersInsteadOfAlphabeticalOrder()
    {
        var folder = Directory.CreateTempSubdirectory("axicultuss-numbered-ppt-");
        try
        {
            string[] names = ["1장.pptx", "2장.pptx", "6장.pptx", "7장.ppt", "10장.pptx", "60장.pptx", "100장.pptx"];
            foreach (var name in names.Reverse()) File.WriteAllText(Path.Combine(folder.FullName, name), "");
            MonitorPresentationTests.RunOnSta(() =>
            {
                var files = Module.PowerPointSourceFiles.ListFiles(folder.FullName, includeSubfolders: true);
                using var panel = new FileThumbnailPanel { Size = new Size(420, 420) };
                using var tip = new ToolTip();
                panel.Display(files, 0, tip, null, null, true);
                var cells = panel.Controls.OfType<ImageCanvas>().OrderBy(cell => (int)cell.Tag);
                Assert.Equal(names, cells.Select(cell => Path.GetFileName(tip.GetToolTip(cell))));
            });
        }
        finally { folder.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(2, 1, 1, 2, true)]
    [InlineData(2, 2, 1, 2, true)]
    [InlineData(2, 2, 2, 2, false)]
    [InlineData(null, 1, 1, 1, false)]
    [InlineData(4, 1, 1, 1, false)]
    public void NativeSlideUpdatesOutputAndRepairsStaleThumbnail(int? native, int outputSlide,
        int selectedThumbnail, int expected, bool redraw)
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            var live = new Module.SongSettings { CurSlide = outputSlide };
            var output = new Module.SongSettings { CurSlide = outputSlide, TotalSlides = 3 };
            using var liveList = live.LyricsAndNotationsList;
            using var outputList = output.LyricsAndNotationsList;

            Assert.Equal(redraw, FrmMain.ApplyNativeSlidePosition(live, output, native, selectedThumbnail));
            Assert.Equal(expected, live.CurSlide);
            Assert.Equal(expected, output.CurSlide);
        });
    }

    [Theory]
    [InlineData(320, 180, 180)]
    [InlineData(320, 240, 240)]
    public void UpperThumbnailsKeepAllFourSlideEdgesVisible(int sourceWidth, int sourceHeight, int width)
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-frame-");
        try
        {
            MonitorPresentationTests.RunOnSta(() =>
            {
                string prefix = Path.Combine(directory.FullName, "slide-");
                using var source = new Bitmap(sourceWidth, sourceHeight);
                using (var g = Graphics.FromImage(source))
                {
                    g.Clear(Color.White);
                    g.FillRectangle(Brushes.Magenta, 0, 0, sourceWidth, 4);
                    g.FillRectangle(Brushes.Cyan, 0, sourceHeight - 4, sourceWidth, 4);
                    g.FillRectangle(Brushes.Lime, 0, 0, 4, sourceHeight);
                    g.FillRectangle(Brushes.Blue, sourceWidth - 4, 0, 4, sourceHeight);
                }
                for (int slide = 1; slide <= 2; slide++)
                    source.Save(SlideImageManifest.ImagePath(prefix, slide), ImageFormat.Png);

                using var tip = new ToolTip();
                foreach (bool output in new[] { false, true })
                {
                    using var panel = new PowerPointThumbnailPanel { Width = PanelWidthFor(width) };
                    panel.SetSlideCount(2, tip, i => new ImageCanvas
                        { PowerPoint = true, ThinSelectedBorder = output, IsNextSlide = output && i == 1 });
                    foreach (int selected in new[] { 1, 2 })
                    {
                        panel.Display(prefix, selected, tip);
                        for (int index = 0; index < 2; index++)
                        {
                            var canvas = panel.SlideAt(index);
                            Assert.True(canvas.CalculateImage());
                            var raster = (Bitmap)canvas.Image;
                            int x = raster.Width / 2;
                            int y = raster.Height / 2;
                            bool HasColour(Color colour, int length, Func<int, Color> pixel) =>
                                Enumerable.Range(0, length).Any(n => pixel(n).ToArgb() == colour.ToArgb());
                            Assert.True(HasColour(Color.Magenta, y, n => raster.GetPixel(x, n)), "top edge");
                            Assert.True(HasColour(Color.Cyan, raster.Height - y, n => raster.GetPixel(x, y + n)), "bottom edge");
                            Assert.True(HasColour(Color.Lime, x, n => raster.GetPixel(n, y)), "left edge");
                            Assert.True(HasColour(Color.Blue, raster.Width - x, n => raster.GetPixel(x + n, y)), "right edge");
                        }
                        panel.Width += 120;
                    }
                }
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void PreviewAndOutputTrackTheirOwnDeckAndRenderTheLastSlide()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnails-");
        try
        {
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var preview = new PowerPointThumbnailPanel { AutoScroll = true, Size = new Size(PanelWidthFor(100), 220) };
                preview.CreateControl();
                using var output = new PowerPointThumbnailPanel { Width = PanelWidthFor(100) };
                using var tip = new ToolTip();
                string previewPrefix = Path.Combine(directory.FullName, "preview-");
                string outputPrefix = Path.Combine(directory.FullName, "output-");
                void Display(PowerPointThumbnailPanel panel, string prefix, int count)
                {
                    panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                    panel.Display(prefix, -1, tip);
                    Assert.Equal(count, panel.Controls.Count);
                    if (count == 0)
                        return;
                    var last = panel.SlideAt(count - 1);
                    Assert.True(last.IsDrawnSelected);
                    Assert.Equal(count, last.SlideNumber);
                    Assert.Equal(count.ToString(), tip.GetToolTip(last));
                    Assert.Equal(SlideImageManifest.ImagePath(prefix, count), last.FileName);
                }

                Display(preview, previewPrefix, 1024);
                Display(output, outputPrefix, 1024);
                var first = preview.SlideAt(0);
                Display(preview, previewPrefix, 1025);
                Display(output, outputPrefix, 1025);
                var lastPreview = preview.SlideAt(1024);
                var lastOutput = output.SlideAt(1024);
                Assert.True(preview.IsHandleCreated);
                Assert.True(preview.VerticalScroll.Value > 0);
                Assert.True(preview.ClientRectangle.IntersectsWith(lastPreview.Bounds));
                using (var jpg = new Bitmap(160, 90))
                    jpg.Save(lastPreview.FileName, ImageFormat.Jpeg);
                using (var jpg = new Bitmap(160, 120))
                    jpg.Save(lastOutput.FileName, ImageFormat.Jpeg);
                Assert.True(lastPreview.CalculateImage());
                Assert.Equal(60, lastPreview.Height); // framed 16:9 at width 100
                Assert.True(lastOutput.CalculateImage());
                Assert.Equal(77, lastOutput.Height); // framed 4:3 at width 100
                preview.Display(previewPrefix, 1, tip);
                Assert.True(first.IsDrawnSelected);
                Assert.True(preview.ClientRectangle.IntersectsWith(first.Bounds));
                Assert.False(lastPreview.IsDrawnSelected);
                Assert.True(lastOutput.IsDrawnSelected);

                Display(preview, previewPrefix, 3);
                Assert.True(lastPreview.IsDisposed);
                Assert.Empty(tip.GetToolTip(lastPreview));
                Assert.Same(first, preview.SlideAt(0));
                Assert.False(lastOutput.IsDisposed);
                Display(output, outputPrefix, 3);
                Assert.True(lastOutput.IsDisposed);
                preview.Display(outputPrefix, 0, tip);
                Assert.Equal(SlideImageManifest.ImagePath(outputPrefix, 3), preview.SlideAt(2).FileName);
                Assert.True(first.IsDrawnSelected);
                preview.Display(outputPrefix, 1025, tip);
                Assert.True(preview.SlideAt(2).IsDrawnSelected);
                Display(preview, previewPrefix, 0);
                Assert.True(first.IsDisposed);
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // The thumbnails get the deck's framed slide height before their pictures load, so rows and the scroll to
    // the current slide do not move when the pictures paint. Without an exported picture the 4:3 cell is kept.
    [Fact]
    public void ThumbnailsGetTheirSlideHeightBeforeThePicturesLoad()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-layout-");
        try
        {
            const int count = 12;
            string deck = Path.Combine(directory.FullName, "deck-");
            using (var slide = new Bitmap(160, 90))
            {
                for (int number = 1; number <= count; number++)
                    slide.Save(SlideImageManifest.ImagePath(deck, number), ImageFormat.Png);
            }
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var panel = new PowerPointThumbnailPanel { AutoScroll = true, Size = new Size(PanelWidthFor(100), 150) };
                panel.CreateControl();
                using var tip = new ToolTip();
                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                panel.Display(deck, count, tip);
                Rectangle[] Layout() => Enumerable.Range(0, count).Select(i => panel.SlideAt(i).Bounds).ToArray();

                Rectangle[] before = Layout();
                Assert.All(before, bounds => Assert.Equal(new Size(100, 60), bounds.Size)); // framed 16:9
                int scroll = panel.VerticalScroll.Value;
                Assert.True(scroll > 0);
                for (int i = 0; i < count; i++)
                    Assert.True(panel.SlideAt(i).CalculateImage());
                Assert.Equal(before, Layout());
                Assert.Equal(scroll, panel.VerticalScroll.Value);
                Assert.True(panel.ClientRectangle.IntersectsWith(panel.SlideAt(count - 1).Bounds));

                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                panel.Display(Path.Combine(directory.FullName, "not-exported-"), 1, tip);
                Assert.All(Layout(), bounds => Assert.Equal(new Size(100, 75), bounds.Size));
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // A slide picture still being written (a cut-off JPG makes GDI+ throw) does not break the display: the
    // slide size comes from another slide.
    [Fact]
    public void HalfWrittenSlidePictureIsSkipped()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-layout-");
        try
        {
            const int count = 3;
            string deck = Path.Combine(directory.FullName, "deck-");
            using (var picture = new Bitmap(160, 90))
            {
                picture.Save(SlideImageManifest.ImagePath(deck, 1), ImageFormat.Png);
                using var jpeg = new MemoryStream();
                picture.Save(jpeg, ImageFormat.Jpeg);
                File.WriteAllBytes(SlideImageManifest.ImagePath(deck, count), jpeg.ToArray()[..20]);
            }
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var panel = new PowerPointThumbnailPanel { Width = PanelWidthFor(100) };
                using var tip = new ToolTip();
                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                panel.Display(deck, count, tip);
                Assert.All(Enumerable.Range(0, count), i => Assert.Equal(new Size(100, 60), panel.SlideAt(i).Size));
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // The deck's slide size is read once per deck (again while no picture could be read): kept across widths and
    // reloads of the same deck (its pictures may be gone or re-exported), read for another deck (the 4:3
    // placeholder when it has no picture yet).
    [Fact]
    public void DeckSlideSizeIsReadOncePerDeck()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-layout-");
        try
        {
            const int count = 4;
            string deck = Path.Combine(directory.FullName, "deck-");
            void Export(int width, int height)
            {
                using var slide = new Bitmap(width, height);
                for (int number = 1; number <= count; number++)
                    slide.Save(SlideImageManifest.ImagePath(deck, number), ImageFormat.Png);
            }
            void Remove()
            {
                for (int number = 1; number <= count; number++)
                    File.Delete(SlideImageManifest.ImagePath(deck, number));
            }
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var panel = new PowerPointThumbnailPanel { Width = PanelWidthFor(100) };
                using var tip = new ToolTip();
                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                // No picture exported yet: the 4:3 placeholder, and the size is read again on the next display.
                panel.Display(deck, 1, tip);
                Assert.All(Enumerable.Range(0, count), i => Assert.Equal(new Size(100, 75), panel.SlideAt(i).Size));
                Export(160, 90);
                panel.Width = PanelWidthFor(120);
                panel.Display(deck, 1, tip);
                Assert.All(Enumerable.Range(0, count), i => Assert.Equal(new Size(120, 72), panel.SlideAt(i).Size));

                Remove();
                panel.Width = PanelWidthFor(140);
                panel.Display(deck, 1, tip);
                Assert.All(Enumerable.Range(0, count), i => Assert.Equal(new Size(140, 84), panel.SlideAt(i).Size));

                // Reloaded with another slide size: not read again (the cells size themselves as pictures load).
                Export(160, 120);
                panel.ResetSelection();
                panel.Display(deck, 1, tip);
                Assert.All(Enumerable.Range(0, count), i => Assert.Equal(new Size(140, 84), panel.SlideAt(i).Size));

                panel.Display(Path.Combine(directory.FullName, "other-"), 1, tip);
                Assert.All(Enumerable.Range(0, count), i => Assert.Equal(new Size(140, 105), panel.SlideAt(i).Size));
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static int ScrollBar => SystemInformation.VerticalScrollBarWidth;

    // A panel width whose thumbnails are this wide: three cells (thumbnail and its 3-px margins) and the scroll bar's place.
    private static int PanelWidthFor(int thumbnail) => thumbnail * 3 + 18 + ScrollBar;

    // Null when the first row holds exactly the first three thumbnails, the third ending before the vertical scroll
    // bar's place (kept whether or not the bar shows); otherwise what is wrong.
    private static string RowProblem(PowerPointThumbnailPanel panel)
    {
        var first = panel.SlideAt(0);
        var third = panel.SlideAt(2);
        int room = panel.ClientSize.Width + (panel.VerticalScroll.Visible ? ScrollBar : 0) - ScrollBar - panel.Padding.Right;
        int cell = first.Width + first.Margin.Horizontal;
        if (panel.SlideAt(1).Top != first.Top || third.Top != first.Top)
            return $"the third thumbnail is not on the first row (tops {first.Top}, {panel.SlideAt(1).Top}, {third.Top})";
        if (panel.Controls.Count > 3 && panel.SlideAt(3).Top <= first.Top)
            return "the fourth thumbnail is on the first row";
        if (third.Right + third.Margin.Right > room)
            return $"the third thumbnail's cell ends at {third.Right + third.Margin.Right}, past {room}";
        if (4 * cell <= room - panel.Padding.Left)
            return $"four {cell}-px cells would fit in {room - panel.Padding.Left}";
        return null;
    }

    private static void WriteDeck(string deck, int count)
    {
        using var slide = new Bitmap(160, 90);
        for (int number = 1; number <= count; number++)
            slide.Save(SlideImageManifest.ImagePath(deck, number), ImageFormat.Png);
    }

    // a055: at 125% (a 21-px scroll bar) a deck re-laid out at a new width while its scroll bar showed went two per row.
    // Widths up by one pixel with Display (as the columns' Resize handlers call it), then down again with no Display
    // (the panel refits itself), then a few wide ones.
    [Fact]
    public void ThreeThumbnailsShareTheFirstRowAtEveryWidth()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-rows-");
        try
        {
            const int count = 18;
            string deck = Path.Combine(directory.FullName, "deck-");
            WriteDeck(deck, count);
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var panel = new PowerPointThumbnailPanel { AutoScroll = true, Size = new Size(300, 400) };
                panel.CreateControl();
                using var tip = new ToolTip();
                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                var problems = new System.Collections.Generic.List<string>();
                void Check(string pass, int width)
                {
                    if (RowProblem(panel) is { } problem)
                        problems.Add($"{pass} {width} (scroll bar {panel.VerticalScroll.Visible}): {problem}");
                }
                foreach (int width in Enumerable.Range(300, 1001).Concat([1500, 1800, 2200, 2500, 2800]))
                {
                    panel.Width = width;
                    panel.Display(deck, 1, tip);
                    Check("up, Display at", width);
                }
                foreach (int width in Enumerable.Range(300, 1001).Reverse())
                {
                    panel.Width = width;
                    Check("down, no Display at", width);
                }
                Assert.True(problems.Count == 0, $"{problems.Count} widths ({problems.Count(p => p.Contains("not on the first row"))} " +
                    "two per row): " + string.Join(" | ", problems.Where(p => p.Contains("not on the first row")).Concat(problems).Take(5)));
            }, 120);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void ThreeSlidesWithoutAScrollBarShareTheFirstRow()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-rows-");
        try
        {
            string deck = Path.Combine(directory.FullName, "deck-");
            WriteDeck(deck, 3);
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var panel = new PowerPointThumbnailPanel { AutoScroll = true, Size = new Size(300, 1000) };
                panel.CreateControl();
                using var tip = new ToolTip();
                panel.SetSlideCount(3, tip, _ => new ImageCanvas { PowerPoint = true });
                foreach (int width in Enumerable.Range(0, 51).Select(i => 300 + i * 50))
                {
                    panel.Width = width;
                    panel.Display(deck, 1, tip);
                    Assert.False(panel.VerticalScroll.Visible);
                    Assert.Null(RowProblem(panel));
                }
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // The column hidden (the caption tab) while the window changes: shown again, its thumbnails fit its new width.
    [Fact]
    public void ThumbnailsFitAWidthReachedWhileTheColumnWasHidden()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-rows-");
        try
        {
            const int count = 18;
            string deck = Path.Combine(directory.FullName, "deck-");
            WriteDeck(deck, count);
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var column = new Panel { Size = new Size(PanelWidthFor(200), 400) };
                column.CreateControl();
                var panel = new PowerPointThumbnailPanel { AutoScroll = true, Dock = DockStyle.Fill };
                column.Controls.Add(panel);
                using var tip = new ToolTip();
                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                panel.Display(deck, 1, tip);
                Assert.Equal(200, panel.SlideAt(0).Width);
                column.Visible = false;
                column.Width = PanelWidthFor(300);
                column.Visible = true;
                Assert.Equal(300, panel.SlideAt(0).Width);
                Assert.Null(RowProblem(panel));
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // The scroll bar at 100%, 125%, 150% and 200%: three cells fit beside its place and four do not.
    [Theory]
    [InlineData(17)]
    [InlineData(21)]
    [InlineData(26)]
    [InlineData(34)]
    public void ThumbnailWidthFitsThreeBesideTheScrollBar(int scrollBar)
    {
        foreach (int inner in Enumerable.Range(0, 3001))
        {
            int width = PowerPointThumbnailPanel.ThumbnailWidth(inner, scrollBar, 0, 6);
            Assert.True(width >= 1);
            int room = inner - scrollBar;
            if (room >= 3 * (1 + 6))
            {
                Assert.True(3 * (width + 6) <= room, $"three {width}-px thumbnails in {room}");
                Assert.True(4 * (width + 6) > room, $"four {width}-px thumbnails in {room}");
            }
        }
        Assert.Equal(98, PowerPointThumbnailPanel.ThumbnailWidth(335, 21, 0, 6));
        Assert.Equal(96, PowerPointThumbnailPanel.ThumbnailWidth(335, 21, 6, 6)); // the panel's padding too
    }

    [Fact]
    public void ATinyPanelKeepsThumbnailsAtLeastOnePixelWide()
    {
        MonitorPresentationTests.RunOnSta(() =>
        {
            using var panel = new PowerPointThumbnailPanel { AutoScroll = true, Size = new Size(10, 10) };
            panel.CreateControl();
            using var tip = new ToolTip();
            panel.SetSlideCount(4, tip, _ => new ImageCanvas { PowerPoint = true });
            panel.Display(Path.Combine(Path.GetTempPath(), "a055-not-exported-"), 1, tip);
            Assert.All(panel.Controls.Cast<ImageCanvas>(), canvas => Assert.Equal(1, canvas.Width));
            panel.Width = 1;
            Assert.All(panel.Controls.Cast<ImageCanvas>(), canvas => Assert.Equal(1, canvas.Width));
        });
    }

    // A form shown off the screens without taking activation: the panel's scroll bars behave as in the app's shown window
    // (a panel that only has a handle does not always toggle them the same way).
    private sealed class OffScreenHost : Form
    {
        public OffScreenHost()
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = new Rectangle(-21000, -21000, 300, 200);
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
        }
        protected override bool ShowWithoutActivation => true;
    }

    // a055 review: one large size step (maximize, restore, a splitter dragged far) while the vertical scroll bar comes or
    // goes. After the panel's own refit, and again after the column's Resize handler calls Display: three per row, no
    // horizontal scroll bar, the vertical one shown when the rows are taller than the panel, the last slide reachable.
    [Theory]
    [InlineData("700,2800")]
    [InlineData("2800,600")]
    [InlineData("1078,316")]
    [InlineData("1078,236,1078")]
    public void OneLargeSizeStepKeepsThreePerRowAndTheScrollBars(string steps)
    {
        int[] widths = steps.Split(',').Select(int.Parse).ToArray();
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-rows-");
        try
        {
            const int count = 18;
            string deck = Path.Combine(directory.FullName, "deck-");
            WriteDeck(deck, count);
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var host = new OffScreenHost();
                var panel = new PowerPointThumbnailPanel { AutoScroll = true, Bounds = new Rectangle(0, 0, widths[0], 600) };
                host.Controls.Add(panel);
                host.Show();
                using var tip = new ToolTip();
                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                panel.Display(deck, 1, tip);
                void Check(string when)
                {
                    string problem = RowProblem(panel);
                    Assert.True(problem == null, $"{when}: {problem}");
                    Assert.False(panel.HorizontalScroll.Visible, $"{when}: a horizontal scroll bar");
                    var last = panel.SlideAt(count - 1);
                    int extent = last.Bottom + last.Margin.Bottom - panel.AutoScrollPosition.Y;
                    Assert.True(extent <= panel.ClientSize.Height || panel.VerticalScroll.Visible,
                        $"{when}: rows {extent} high in a {panel.ClientSize.Height}-px panel with no vertical scroll bar");
                    panel.ScrollControlIntoView(last);
                    Assert.True(last.Bottom <= panel.ClientSize.Height, $"{when}: the last slide cannot be scrolled into view ({last.Bounds})");
                }
                foreach (int width in widths.Skip(1))
                {
                    panel.Width = width;
                    Check($"{steps} at {width}, refitted by the panel");
                    panel.Display(deck, 1, tip);
                    Check($"{steps} at {width}, then Display");
                }
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // Hidden by its own Visible flag (another kind of item in the column), the panel does no refit work for size changes;
    // shown again, it fits the size it has then.
    [Fact]
    public void APanelHiddenByItsOwnFlagIsRefittedWhenShown()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-rows-");
        try
        {
            const int count = 18;
            string deck = Path.Combine(directory.FullName, "deck-");
            WriteDeck(deck, count);
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var tip = new ToolTip();
                using var panel = new PowerPointThumbnailPanel { AutoScroll = true, Size = new Size(PanelWidthFor(200), 400) };
                panel.CreateControl();
                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                panel.Display(deck, 1, tip);
                panel.Visible = false;
                panel.Width = PanelWidthFor(300);
                Assert.Equal(200, panel.SlideAt(0).Width);
                panel.Visible = true;
                Assert.Equal(300, panel.SlideAt(0).Width);
                Assert.Null(RowProblem(panel));

                using var column = new Panel { Size = new Size(PanelWidthFor(200), 400) };
                column.CreateControl();
                var docked = new PowerPointThumbnailPanel { AutoScroll = true, Dock = DockStyle.Fill };
                column.Controls.Add(docked);
                docked.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                docked.Display(deck, 1, tip);
                docked.Visible = false;
                column.Width = PanelWidthFor(300);
                Assert.Equal(200, docked.SlideAt(0).Width);
                docked.Visible = true;
                Assert.Equal(300, docked.SlideAt(0).Width);
                Assert.Null(RowProblem(docked));
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // Without a window handle AutoScroll can mark the vertical scroll bar shown while the client width still includes it.
    [Fact]
    public void AHandlelessPanelKeepsTheScrollBarsPlaceOnce()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-rows-");
        try
        {
            const int count = 18;
            string deck = Path.Combine(directory.FullName, "deck-");
            WriteDeck(deck, count);
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var tip = new ToolTip();
                using var panel = new PowerPointThumbnailPanel { AutoScroll = true, Size = new Size(PanelWidthFor(100), 150) };
                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                panel.Display(deck, 1, tip);
                panel.ResetSelection();
                panel.Display(deck, 1, tip);
                Assert.False(panel.IsHandleCreated);
                Assert.Equal(100, panel.SlideAt(0).Width);
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void ThePanelsPaddingAndTheThumbnailsMarginsAreLeftOut()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-rows-");
        try
        {
            const int count = 18;
            string deck = Path.Combine(directory.FullName, "deck-");
            WriteDeck(deck, count);
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var tip = new ToolTip();
                using var panel = new PowerPointThumbnailPanel
                    { AutoScroll = true, Padding = new Padding(5, 0, 7, 0), Size = new Size(300 + 3 * 10 + 12 + ScrollBar, 400) };
                panel.CreateControl();
                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true, Margin = new Padding(4, 3, 6, 3) });
                panel.Display(deck, 1, tip);
                Assert.Equal(100, panel.SlideAt(0).Width);
                Assert.Null(RowProblem(panel));
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // After a width change and a selection change every number has the same on-screen size, about 16 px high.
    [Fact]
    public void EveryBadgeHasTheSameScreenSizeAfterAWidthChange()
    {
        var directory = Directory.CreateTempSubdirectory("axicultus-thumbnail-layout-");
        try
        {
            const int count = 6;
            string deck = Path.Combine(directory.FullName, "deck-");
            using (var slide = new Bitmap(1920, 1080))
            {
                for (int number = 1; number <= count; number++)
                    slide.Save(SlideImageManifest.ImagePath(deck, number), ImageFormat.Png);
            }
            MonitorPresentationTests.RunOnSta(() =>
            {
                using var panel = new PowerPointThumbnailPanel { Width = PanelWidthFor(240) };
                using var tip = new ToolTip();
                panel.SetSlideCount(count, tip, _ => new ImageCanvas { PowerPoint = true });
                panel.Display(deck, 1, tip);
                void PaintAll()
                {
                    for (int i = 0; i < count; i++)
                    {
                        var slide = panel.SlideAt(i);
                        using var painted = new Bitmap(slide.Width, slide.Height);
                        slide.DrawToBitmap(painted, slide.ClientRectangle);
                    }
                }
                PaintAll();
                panel.Width = PanelWidthFor(320);
                panel.Display(deck, 1, tip);
                PaintAll();
                panel.Display(deck, 2, tip);
                PaintAll();
                double[] heights = Enumerable.Range(0, count)
                    .Select(i => PowerPointThumbnailNumberTests.BadgeHeightOnScreen(panel.SlideAt(i))).ToArray();
                Assert.All(heights, height => Assert.InRange(height, 15, 17));
                Assert.InRange(heights.Max() - heights.Min(), 0, 0.5);
                Assert.All(Enumerable.Range(0, count), i => Assert.Equal(320, panel.SlideAt(i).Width));
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
