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
}
