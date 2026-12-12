using System;
using System.Windows;
using System.Windows.Controls;

namespace Axicultus.Wpf.Captions;

/// <summary>
/// The live and caption tabs over the main window's output (live) column, with the caption's on-air switch, (a082) the host's output buttons and (a081) its ATEM row. Made by the
/// caption console (its view model is the DataContext); the main window places it and shows the tab picked.
/// </summary>
public partial class CaptionTabStrip : UserControl
{
    public CaptionTabStrip()
    {
        InitializeComponent();
        SizeChanged += (_, _) => FitAtem();
        AtemSlot.SizeChanged += (_, _) => FitAtem(); // (the row asks for more once it knows its names' width)
        OutputSlot.SizeChanged += (_, _) => FitAtem();
    }

    /// <summary>
    /// a082: the host's output buttons (its live header's: camera, black screen, clear, show...), on the tabs' line on both
    /// tabs, left of the ATEM row. Null takes them out (the host puts them back in its header).
    /// </summary>
    public FrameworkElement? Output
    {
        get => OutputSlot.Content as FrameworkElement;
        set => OutputSlot.Content = value;
    }

    /// <summary>
    /// a081: the host's ATEM camera row, on the tabs' line at its end, or on a line of its own under the tabs when the line
    /// is too short for both. Its own bottom line goes while it is here (the strip's is under it). Null takes it out.
    /// </summary>
    public FrameworkElement? Atem
    {
        get => AtemSlot.Content as FrameworkElement;
        set
        {
            if (AtemSlot.Content is Control old) old.ClearValue(Control.BorderThicknessProperty);
            AtemSlot.Content = value;
            if (value is Control row) row.BorderThickness = new Thickness(0);
            FitAtem();
        }
    }

    /// <summary>a081: the strip's height changed with the ATEM row's line (a host of a fixed height fits it again).</summary>
    public event Action? LinesChanged;

    /// <summary>Whether a click came from the ATEM row (its buttons leave the keyboard where it was).</summary>
    public bool InAtem(object source) => source is DependencyObject part && AtemSlot.IsAncestorOf(part);

    private void FitAtem()
    {
        // From the sizes the last layout gave (no Measure here: called from SizeChanged, one would lay out again and again).
        // The row asks for its names' width on either line (AtemCameraRow), so the choice does not flip with the line.
        int line = AtemSlot.Content != null && ActualWidth > 0 && Tabs.DesiredSize.Width + OutputSlot.DesiredSize.Width + AtemSlot.DesiredSize.Width + 8 > ActualWidth ? 1 : 0;
        if (Grid.GetRow(AtemSlot) == line) return;
        Grid.SetRow(AtemSlot, line);
        Grid.SetColumn(AtemSlot, line == 0 ? 3 : 0);
        Grid.SetColumnSpan(AtemSlot, line == 0 ? 1 : 4);
        AtemSlot.HorizontalAlignment = line == 0 ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
        LinesChanged?.Invoke();
    }
}
