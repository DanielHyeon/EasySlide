using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Shell;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Controls;

/// <summary>a075: the main window's pictures and the next-slide thumbnails are the output's own scene, laid out at the
/// output's logical size and drawn smaller, so their lines break where the output's do.</summary>
[Collection("WPF Application")]
public sealed class OutputSceneSizeTests
{
    private const string LongLine = "주의 친절한 팔에 안기세 우리 맘이 평안하리니 주의 친절한 팔에 안기세 우리 맘이 평안하리니 주의 친절한 팔에 안기세";

    private static OutputWindowViewModel Show(LiveQueueItem item, int width, int height, double dpi)
    {
        var session = new LiveSessionService();
        session.GoLive(item, "projector");
        var view = new OutputWindowViewModel();
        view.ApplyOutput(new(true, new OutputDisplay("projector", "Projector", 0, 0, width, height, dpi), new(0, 0, width, height, false)));
        view.ApplySession(session.Current);
        return view;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Descendants(child)) yield return below;
        }
    }

    // What the scene's body shows: each shown paragraph's rows, and the plain body's laid-out size. (Off screen IsVisible is
    // false: a collapsed element is laid out at no size.)
    private static (List<(double Top, double Height)[]> Rows, Size Plain) Body(FrameworkElement scene)
    {
        var rows = Descendants(scene).OfType<LyricParagraphSurface>().Where(s => s.RenderSize.Height > 0 && s.Paragraph != null)
            .Select(s => s.Rows().ToArray()).ToList();
        var plain = Descendants(scene).OfType<TextBlock>().FirstOrDefault(t => t.RenderSize.Height > 0
            && BindingOperations.GetBindingExpression(t, TextBlock.TextProperty)?.ParentBinding.Path.Path == nameof(OutputWindowViewModel.BodyText));
        return (rows, plain is null ? Size.Empty : new Size(plain.ActualWidth, plain.ActualHeight));
    }

    private static OutputScene LaidOut(OutputWindowViewModel view, FrameworkElement? host = null)
    {
        var scene = new OutputScene { DataContext = view, Width = view.SceneWidth, Height = view.SceneHeight };
        var root = host ?? scene;
        if (host is Viewbox box) box.Child = scene;
        root.Measure(new Size(root.Width is > 0 and var w ? w : view.SceneWidth, root.Height is > 0 and var h ? h : view.SceneHeight));
        root.Arrange(new Rect(root.DesiredSize));
        root.UpdateLayout();
        return scene;
    }

    // a034: the places Axicultuss.Tests TwoRegionPlacementTests measured in gfDisplay (top 10 %, region 2's top 50 %,
    // 1920 x 1080): region 1's text at 131, 131 + (432 - text) / 2 and 131 + 432 - text; region 2 36 under the text.
    [Theory]
    [InlineData("63=0>", 0)]
    [InlineData("63=1>", .5)]
    [InlineData("63=2>", 1)]
    public void TwoRegions_Region1IsAlignedAboveRegion2sTop_AndRegion2FollowsItsText(string format, double share) => StaHelper.RunOnSta(() =>
    {
        (double Top, double Height)[] Places(string lyrics)
        {
            using var view = Show(new LiveQueueItem("song:1", "t", LiveItemKinds.Song)
            {
                Lyrics = lyrics, FormatData = format, SongLayout = LyricRowHeightTests.Folder("Malgun Gothic", 36, 1.0, region2Top: 50) with { TopPercent = 10 },
            }, 1920, 1080, 1);
            var scene = LaidOut(view);
            return [.. Descendants(scene).OfType<LyricParagraphSurface>().Where(s => s.RenderSize.Height > 0 && s.Paragraph != null)
                .Select(s => (s.TransformToAncestor(scene).Transform(new Point()).Y, s.RenderSize.Height))];
        }

        var both = Places("[1]\nAmazing grace\n[region 2]\n놀라운 은혜");
        both.Should().HaveCount(2);
        double text = both[0].Height;
        text.Should().BeInRange(60, 200, "one row of 72 pt");
        both[0].Top.Should().Be(131 + System.Math.Floor(share * (432 - text)));
        both[1].Top.Should().Be(both[0].Top + text + 36);

        // A long verse of region 2 is shrunk into the room under the gap: it ends on the screen at every alignment.
        var full = Places("[1]\nAmazing grace\n[region 2]\n" + string.Join("\n", System.Linq.Enumerable.Range(1, 9).Select(i => $"줄 {i}")));
        full.Should().HaveCount(2);
        full[1].Height.Should().BeLessThan(9 * text, "shrunk");
        (full[1].Top + full[1].Height).Should().BeLessThanOrEqualTo(1080);

        // Region 2 alone on the screen is drawn where region 1 starts.
        var second = Places("[region 2]\n[2]\n둘째 절");
        if (share == 0) second.Should().ContainSingle().Which.Top.Should().Be(131);
    });

    [Theory]
    [InlineData(1920, 1080, 1.0)]
    [InlineData(1920, 1080, 1.25)]
    [InlineData(1280, 1024, 1.5)]
    public void TheScene_DrawnAtAThumbnailsSize_BreaksItsLinesAsTheOutput(int width, int height, double dpi) => StaHelper.RunOnSta(() =>
    {
        // A song of the folder layout with chords (paragraphs), and a plain text item (the plain body wraps at the scene's width).
        var song = new LiveQueueItem("song:1", "t", LiveItemKinds.Song)
        {
            Lyrics = "[1]\n" + LongLine + "\n안기세", Notations = "(1;G;0;Am;3;)(2;D;0;)", ShowNotations = true,
            SongLayout = LyricRowHeightTests.Folder("Malgun Gothic", 40, 1.0),
        };
        var plain = new LiveQueueItem("text:1", "t", LiveItemKinds.Notice) { Lyrics = LongLine, ProjectedTextPage = LongLine };
        foreach (var (item, paragraphs) in new[] { (song, true), (plain, false) })
        {
            using var view = Show(item, width, height, dpi);
            view.SceneWidth.Should().BeApproximately(width / dpi, .01, "the scene is the output window's size in DIP");
            view.SceneHeight.Should().BeApproximately(height / dpi, .01);

            var output = Body(LaidOut(view));
            (output.Rows.Count > 0).Should().Be(paragraphs, item.Kind);
            if (paragraphs) output.Rows[0].Length.Should().BeGreaterThan(2, "the long line wraps, its chords over it");
            else output.Plain.Height.Should().BeGreaterThan(view.BodyFontSize * 1.5, "the long line wraps");

            // In the main window: a Viewbox the size of a pane; for a thumbnail: the main window's own drawing of it, 68 px high.
            var inPane = Body(LaidOut(view, new Viewbox { Stretch = Stretch.Uniform, Width = 320, Height = 180 }));
            var thumbnailScene = MainWindow.NextSlideScene(view);
            MainWindow.LayOutScene(thumbnailScene, view);
            var picture = MainWindow.DrawScene(thumbnailScene, view, 68);
            picture.PixelWidth.Should().Be((int)System.Math.Round(68 * view.SceneWidth / view.SceneHeight), "the thumbnail has the output's shape");
            var inThumbnail = Body(thumbnailScene);

            foreach (var (small, where) in new[] { (inPane, "in the pane"), (inThumbnail, "in the thumbnail") })
            {
                small.Rows.Should().HaveSameCount(output.Rows, where);
                for (int i = 0; i < output.Rows.Count; i++)
                    small.Rows[i].Should().Equal(output.Rows[i], $"{item.Kind} {where}: the same rows at the same places");
                small.Plain.Should().Be(output.Plain, $"{item.Kind} {where}: the plain body wraps at the same width");
            }
            var pixels = new byte[picture.PixelWidth * 68 * 4];
            picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
            pixels.Should().Contain(b => b != 0, "the scene is drawn into the thumbnail's pixels");
        }
    });

    // a078: the next slides' row draws an item's slides in one scene, one after the other: each is drawn whole, whatever the
    // slide before it (a short slide's height was kept around a longer one, and its last lines were cut).
    [Theory]
    [InlineData(LiveItemKinds.Song)]
    [InlineData(LiveItemKinds.Notice)]
    public void ASlideDrawnAfterAnother_IsTheSameAsDrawnAlone(string kind) => StaHelper.RunOnSta(() =>
    {
        using var view = Show(Slide(kind, "신앙 고백\n(사도신경)"), 2560, 1440, 1.25);
        var shared = MainWindow.NextSlideScene(view);
        byte[] Drawn(FrameworkElement scene)
        {
            MainWindow.LayOutScene(scene, view);
            var picture = MainWindow.DrawScene(scene, view, 68);
            var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
            picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
            return pixels;
        }
        var session = new LiveSessionService();
        foreach (var text in new[] { "신앙 고백\n(사도신경)", "나는 전능하신\n아버지 하나님,\n천지의 창조주를\n믿습니다.", "하나\n둘\n셋", "하나", "가\n나\n다\n라" })
        {
            session.GoLive(Slide(kind, text), "projector");
            view.ApplySession(session.Current);
            Drawn(shared).SequenceEqual(Drawn(MainWindow.NextSlideScene(view))).Should().BeTrue($"'{text}' after another slide shows all its lines");
        }
    });

    private static LiveQueueItem Slide(string kind, string text) =>
        new(kind + ":1", "t", kind) { Lyrics = text, ProjectedTextPage = text, SongLayout = LyricRowHeightTests.Folder("Malgun Gothic", 60, 1.0) };
}