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