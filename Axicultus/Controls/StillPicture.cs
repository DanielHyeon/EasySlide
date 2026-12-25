using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Axicultus.Wpf.Controls;

/// <summary>
/// a124: what parts of a scene drew last, kept while the parts themselves go on to the next scene. It draws the same drawings
/// again at the same places, so making it costs no copy of the screen's pixels. The parts and this element have the same origin.
/// </summary>
internal sealed class StillPicture : FrameworkElement
{
    private readonly ContainerVisual _root = new();

    internal StillPicture(params UIElement[] parts)
    {
        IsHitTestVisible = false;
        foreach (var part in parts) Add(_root, part);
        AddVisualChild(_root);
    }

    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => _root;

    private static void Add(ContainerVisual parent, Visual part)
    {
        // (the drawing of a player is its video as it runs, not the frame it showed)
        if (part is UIElement { Visibility: not Visibility.Visible } or MediaElement) return;
        var copy = new DrawingVisual
        {
            Offset = VisualTreeHelper.GetOffset(part),
            Transform = Still(VisualTreeHelper.GetTransform(part)),
            Clip = Still(VisualTreeHelper.GetClip(part)),
            Opacity = VisualTreeHelper.GetOpacity(part),
            OpacityMask = Still(VisualTreeHelper.GetOpacityMask(part)),
            Effect = Still(VisualTreeHelper.GetEffect(part)),
        };
        using (var drawing = copy.RenderOpen())
        {
            // (a slide's picture was decoded on another thread: an Image shows it, but its drawing cannot be read back)
            if (part is Image image) { if (image.Source is not null) drawing.DrawImage(image.Source, new Rect(image.RenderSize)); }
            else if (VisualTreeHelper.GetDrawing(part) is { } drawn) drawing.DrawDrawing(drawn);
        }
        parent.Children.Add(copy);
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
            if (VisualTreeHelper.GetChild(part, i) is Visual child) Add(copy, child);
    }

    // The value now, not the one an animation or a binding gives it later.
    private static T? Still<T>(T? value) where T : Freezable => value is null or { IsFrozen: true } ? value : (T)value.GetCurrentValueAsFrozen();
}
