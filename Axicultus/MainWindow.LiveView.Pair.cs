using System.Windows;
using System.Windows.Input;

namespace Axicultus.Wpf;

// a066 (a065 mirror): with the preview column collapsed, the bottom of the live column is one line (the next strip; the
// live picture keeps the room) or two (the preview picture beside the live one, as a video switcher's PVW/PGM pair). Only
// these two: the grip snaps after 12 DIP (up opens, down closes) and a double click toggles. Saved (PreviewPairShown).
public partial class MainWindow
{
    internal const double PairGripSnap = 12;
    private double? _gripFrom;

    // From OnViewModelPropertyChanged and at load: the left column of the pair, the live picture refitted.
    private void ApplyPreviewPair(bool refit)
    {
        PreviewPairColumn.Width = _viewModel.IsPreviewPairVisible ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        if (refit) RefitOutputPictureSoon();
    }

    private void PreviewPairGrip_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true; // not the output pane's keyboard surface
        _gripFrom = null;
        if (e.ClickCount > 1)
        {
            _viewModel.IsPreviewPairShown = !_viewModel.IsPreviewPairShown;
            return;
        }
        if (previewPairGrip.CaptureMouse()) _gripFrom = e.GetPosition(this).Y;
    }

    // The snap is on the move; the release decides nothing (a drag may go on past a snap).
    private void PreviewPairGrip_MouseMove(object sender, MouseEventArgs e)
    {
        if (_gripFrom is not double from) return;
        double y = e.GetPosition(this).Y;
        if (NextPairState(_viewModel.IsPreviewPairShown, from, y) is not bool open) return;
        _gripFrom = y;
        _viewModel.IsPreviewPairShown = open;
    }

    /// <summary>The grip dragged from <paramref name="from"/> to <paramref name="y"/>: two lines after 12 DIP up, one line
    /// after 12 DIP down; null while it stays.</summary>
    internal static bool? NextPairState(bool open, double from, double y)
        => open ? (y >= from + PairGripSnap ? false : null) : (y <= from - PairGripSnap ? true : null);

    private void PreviewPairGrip_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _gripFrom = null;
        previewPairGrip.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void PreviewPairGrip_LostMouseCapture(object sender, MouseEventArgs e) => _gripFrom = null;
}
