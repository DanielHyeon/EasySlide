using System;
using System.Windows;
using System.Windows.Controls;

namespace Axicultus.Wpf.Captions;

/// <summary>
/// The camera lower third as the output screen shows it: 88% of the screen's width, 5% above its foot, text 5% of its
/// height times the chosen size (the area's height and margins follow it), a score row up to the chosen share of it. The
/// caption console draws its previews with the same control.
/// </summary>
public partial class CameraCaptionView : Border
{
    private Size _screen;
    private double _font = 32;

    public CameraCaptionView() => InitializeComponent();

    /// <summary>Sizes the caption for the screen (the area of the output window it sits on).</summary>
    internal void Fit(Size screen)
    {
        _screen = screen;
        Width = screen.Width * .88;
        Margin = new Thickness(0, 0, 0, screen.Height * .05);
        Refit();
    }

    private void Refit(object? sender, System.Windows.Data.DataTransferEventArgs e) => Refit();

    // The fits made (text, lines, width, base size, font -> font size, area height): a change is told by each of the bindings
    // (a new caption: three fits of one text), and a fit of a long passage costs the UI thread 50-200 ms (a047 review);
    // a text fitted before is given its size again without laying it out. (Cleared when full: pages come back, not all.)
    private readonly System.Collections.Generic.Dictionary<(string Text, int Lines, double Width, double Font, System.Windows.Media.FontFamily Family), (double Size, double Height)> _fits = [];

    private void Refit()
    {
        // Tags carry the caption's lines, text size and score size.
        _font = Math.Max(12, _screen.Height * .05 * (LowerThirdArea.Tag is int size ? size : 100) / 100);
        LowerThirdArea.Padding = new Thickness(_font * .55, _font * .15, _font * .55, _font * .15);
        LowerThirdImage.Margin = new Thickness(0, 0, 0, _font * .3);
        LowerThirdImage.MaxHeight = _screen.Height * CaptionStyle.ScoreHeight(LowerThirdImage.Tag is int score ? score : 1);
        double width = Width - LowerThirdArea.Padding.Left - LowerThirdArea.Padding.Right;
        var key = (LowerThirdText.Text ?? "", LowerThirdText.Tag is int lines ? lines : 3, width, _font, LowerThirdText.FontFamily);
        if (_fits.TryGetValue(key, out var fit))
        {
            LowerThirdText.FontSize = fit.Size;
            LowerThirdText.LineHeight = fit.Size * CaptionFit.Spacing;
            LowerThirdArea.Height = fit.Height;
            return;
        }
        CaptionFit.Apply(LowerThirdText, LowerThirdArea, width, _font, key.Item2);
        if (!(width > 0) || !(_font > 0)) return; // (not fitted: nothing to keep)
        if (_fits.Count >= 256) _fits.Clear();
        _fits[key] = (LowerThirdText.FontSize, LowerThirdArea.Height);
    }
}
