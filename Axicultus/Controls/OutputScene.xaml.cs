using System.Windows.Controls;

namespace Axicultus.Wpf.Controls;

/// <summary>
/// The output's picture (a075): the output window shows it, and the main window's live and preview pictures and the next
/// slides' thumbnails draw it at the output window's size, smaller. Its data context is an <see cref="Shell.OutputWindowViewModel"/>.
/// </summary>
public partial class OutputScene : Grid
{
    public OutputScene()
    {
        InitializeComponent();
        // The caption follows the caption session the output window gives it; a sample picture has none.
        CameraCaption.DataContext = null;
        ContentArea.SizeChanged += (_, e) => CameraCaption.Fit(e.NewSize);
    }

    private MediaElement? _media;

    /// <summary>The output window's media player, made when first asked for: a MediaElement holds a native player, and the
    /// main window's pictures and every thumbnail job draw a scene of their own.</summary>
    internal MediaElement OutputMediaElement => _media ??= (MediaElement)(MediaHost.Child = (MediaElement)FindResource("OutputMedia"));
}
