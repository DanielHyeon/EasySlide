using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Rendering;

namespace Axicultus.Wpf;

// a079 (Axicultuss: FrmMain.LiveView.Picture.cs): the live tab's big picture hidden and shown by the button at the right end of
// the row over it. Hidden, only the picture and its splitter go; the live list takes the height. The live line stays in view.
public partial class MainWindow
{
    private (GridLength Top, GridLength Bottom)? _livePictureRows; // the split to come back to, while the picture is hidden
    private bool _liveLineQueued;

    private void LivePicture_Loaded()
    {
        _viewModel.OutputLyricsPages.CollectionChanged += (_, _) => QueueLiveLineInView();
        _viewModel.OutputPowerPoint.Thumbnails.CollectionChanged += (_, _) => QueueLiveLineInView();
        _viewModel.OutputPowerPoint.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PowerPointPreviewViewModel.SlideNumber)) QueueLiveLineInView();
        };
        foreach (var part in new FrameworkElement[] { ClassicOutputBottomStripHost, ClassicOutputBottomStrip, flowLayoutPanel2 })
            part.SizeChanged += (_, _) => FitLivePictureButton();
        ApplyLivePicture();
    }

    private void LivePicture_Click(object sender, RoutedEventArgs e) => _viewModel.IsLivePictureShown = !_viewModel.IsLivePictureShown;

    private void ApplyLivePicture()
    {
        bool shown = _viewModel.IsLivePictureShown;
        if (shown != _livePictureRows is null)
        {
            if (_livePictureRows is var (top, bottom))
            {
                (OutputTopControlRow.Height, OutputBottomScreenRow.Height) = (top, bottom);
                _livePictureRows = null;
            }
            else
            {
                _livePictureRows = (OutputTopControlRow.Height, OutputBottomScreenRow.Height);
                (OutputTopControlRow.Height, OutputBottomScreenRow.Height) = (new GridLength(1, GridUnitType.Star), GridLength.Auto);
            }
            ClassicOutputSampleScreenHost.Visibility = OutputSplitter.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            if (shown) RefitOutputPictureIfPending();
            QueueLiveLineInView();
        }
        FitLivePictureButton();
    }

    // What a press does and a fold's mark; beside verse buttons that leave no room for the words, the mark alone (they are
    // its tooltip).
    private void FitLivePictureButton()
    {
        bool shown = _viewModel.IsLivePictureShown;
        string hide = UiText.Get("MainWindow", "LivePictureHide"), show = UiText.Get("MainWindow", "LivePictureShow");
        (livePictureHideWords.Text, livePictureShowWords.Text, livePictureMark.Text) = (hide + " \u25BE", show + " \u25B8", shown ? "\u25BE" : "\u25B8");
        (livePictureHideWords.Visibility, livePictureShowWords.Visibility) = shown ? (Visibility.Visible, Visibility.Hidden) : (Visibility.Hidden, Visibility.Visible);
        livePictureButton.ToolTip = shown ? hide : show;
        AutomationProperties.SetName(livePictureButton, shown ? hide : show);

        double words = 0, row = 0;
        foreach (var text in new[] { livePictureHideWords, livePictureShowWords })
        {
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            words = Math.Max(words, text.DesiredSize.Width);
        }
        foreach (var part in ClassicOutputBottomStrip.Children.OfType<FrameworkElement>().Where(part => part != flowLayoutPanel2).Concat(flowLayoutPanel2.Children.OfType<FrameworkElement>()))
            row += part.DesiredSize.Width;
        const double around = 16 + 2 + 4 + 2 + 1; // (the words' margins, the button's frame, the verse buttons' margin, the strip's padding, rounding)
        bool fits = row + words + around <= ClassicOutputBottomStripHost.ActualWidth;
        livePictureWords.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
        livePictureMark.Visibility = fits ? Visibility.Collapsed : Visibility.Visible;
    }

    // The line or slide on the output in view in the live list: after a turn and after the list's height changed.
    private void QueueLiveLineInView()
    {
        if (_liveLineQueued) return;
        _liveLineQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _liveLineQueued = false;
            var (list, current) = _viewModel.IsOutputPowerPointContext
                ? (ClassicOutputThumbnailGrid, (object?)_viewModel.OutputPowerPoint.Thumbnails.FirstOrDefault(slide => slide.IsCurrent))
                : (flowLayoutOutputLyrics, _viewModel.OutputLyricsPages.FirstOrDefault(page => page.IsCurrent));
            if (current != null && list.ItemContainerGenerator.ContainerFromItem(current) is FrameworkElement container) container.BringIntoView();
        });
    }
}
