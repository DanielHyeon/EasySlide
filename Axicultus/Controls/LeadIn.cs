using System;
using System.Windows;
using System.Windows.Controls;

namespace Axicultus.Wpf.Controls;

/// <summary>
/// Puts its child below a share of the room the child does not fill, and is as high as that lead and the child, so
/// what follows starts where the child ends. gfDisplay.RenderSongRegions aligns the text of region 1 so in the room
/// above region 2's top (share 0 top, 0.5 centre, 1 bottom) and draws region 2 under the text, not at its own top.
/// </summary>
public sealed class LeadIn : Decorator
{
    public static readonly DependencyProperty RoomProperty = DependencyProperty.Register(nameof(Room), typeof(double), typeof(LeadIn),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));
    public static readonly DependencyProperty ShareProperty = DependencyProperty.Register(nameof(Share), typeof(double), typeof(LeadIn),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>The height the child is aligned in; 0 (the default) gives no lead.</summary>
    public double Room { get => (double)GetValue(RoomProperty); set => SetValue(RoomProperty, value); }
    public double Share { get => (double)GetValue(ShareProperty); set => SetValue(ShareProperty, value); }

    // Whole pixels, as the integer offsets of RenderSongRegions.
    private double Lead(double childHeight) => Math.Floor(Share * Math.Max(0, Room - childHeight));

    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is not { } child) return default;
        child.Measure(constraint);
        return new Size(child.DesiredSize.Width, child.DesiredSize.Height + Lead(child.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size arrangeSize)
    {
        if (Child is { } child)
        {
            double lead = Lead(child.DesiredSize.Height);
            child.Arrange(new Rect(0, lead, arrangeSize.Width, Math.Max(0, arrangeSize.Height - lead)));
        }

        return arrangeSize;
    }
}
