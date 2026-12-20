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

    // The fits made (text, lines, width, base size, how much larger, the most height, font -> font size, area height): a change is told by each of the bindings
    // (a new caption: three fits of one text), and a fit of a long passage costs the UI thread 50-200 ms (a047 review);
    // a text fitted before is given its size again without laying it out. (Cleared when full: pages come back, not all.)
    private readonly System.Collections.Generic.Dictionary<(string Text, int Lines, double Width, double Font, double Scale, double Most, System.Windows.Media.FontFamily Family), (double Size, double Height)> _fits = [];

    private void Refit()
    {
        // Tags carry the caption's lines, text size and score size.
        double chosen = LowerThirdArea.Tag is int size ? size / 100d : 1, scale = Math.Max(1, chosen);
        // A size up to 100 % is fitted to the lines chosen; a larger one is so many times what 100 % shows (CaptionFit.Grow).
        _font = Math.Max(12, _screen.Height * .05 * Math.Min(1, chosen));
        double scoreHeight = _screen.Height * CaptionStyle.ScoreHeight(LowerThirdImage.Tag is int score ? score : 1);
        LowerThirdImage.MaxHeight = scoreHeight;
        ScoreArea.Margin = new Thickness(0, 0, 0, _font * scale * .3);
        double Inside(double font)
        {
            LowerThirdArea.Padding = new Thickness(font * .55, font * .15, font * .55, font * .15);
            return Width - LowerThirdArea.Padding.Left - LowerThirdArea.Padding.Right;
        }
        double width = Inside(_font), most = _screen.Height * .9 - (LowerThirdImage.Source == null ? 0 : scoreHeight);
        var key = (LowerThirdText.Text ?? "", LowerThirdText.Tag is int lines ? lines : 3, width, _font, scale, most, LowerThirdText.FontFamily);
        if (_fits.TryGetValue(key, out var fit))
        {
            LowerThirdText.FontSize = fit.Size;
            LowerThirdText.LineHeight = fit.Size * CaptionFit.Spacing;
            LowerThirdArea.Height = fit.Height;
            Inside(_font * scale);
            return;
        }
        CaptionFit.Apply(LowerThirdText, LowerThirdArea, width, _font, key.Item2);
        if (scale > 1) CaptionFit.Grow(LowerThirdText, LowerThirdArea, Inside(_font * scale), _font, scale, key.Item2, most);
        if (!(width > 0) || !(_font > 0)) return; // (not fitted: nothing to keep)
        if (_fits.Count >= 256) _fits.Clear();
        _fits[key] = (LowerThirdText.FontSize, LowerThirdArea.Height);
    }
}
