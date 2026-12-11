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

// a079 (Axicultuss: FrmMain.LiveView.Picture.cs): the live tab's big picture hidden and shown by the button in the live item's
// title band, which does not move. Hidden, only the picture and its splitter go; the live list takes the height. The live line
// stays in view.
public partial class MainWindow
{
    private (GridLength Top, GridLength Bottom)? _livePictureRows; // the split to come back to, while the picture is hidden
    private bool _liveLineQueued;
    private (string? Item, int At) _liveLineShown; // the line last put in view: the list is left as the operator scrolled it until it turns

    private void LivePicture_Loaded()
    {
        _viewModel.OutputLyricsPages.CollectionChanged += (_, _) => QueueLiveLineInView();
        _viewModel.OutputPowerPoint.Thumbnails.CollectionChanged += (_, _) => QueueLiveLineInView();
        _viewModel.OutputPowerPoint.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PowerPointPreviewViewModel.SlideNumber)) QueueLiveLineInView();
        };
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
            _liveLineShown = default;
            QueueLiveLineInView();
        }
        string name = UiText.Get("MainWindow", shown ? "LivePictureHide" : "LivePictureShow"); // (what a press does)
        livePictureMark.Text = shown ? "▾" : "▸";
        livePictureButton.ToolTip = name;
        AutomationProperties.SetName(livePictureButton, name);
    }

    // The line or slide on the output in view in the live list: after a turn and after the list's height changed (the cards are
    // made again for a black screen or a format too: nothing turned, nothing scrolled).
    private void QueueLiveLineInView()
    {
        if (_liveLineQueued) return;
        _liveLineQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            _liveLineQueued = false;
            var slide = _viewModel.IsOutputPowerPointContext ? _viewModel.OutputPowerPoint.Thumbnails.FirstOrDefault(slide => slide.IsCurrent) : null;
            var page = _viewModel.IsOutputPowerPointContext ? null : _viewModel.OutputLyricsPages.FirstOrDefault(page => page.IsCurrent);
            var line = (_viewModel.OutputItem?.Id, slide?.SlideNumber ?? page?.PageIndex ?? -1);
            object? current = (object?)slide ?? page;
            if (current == null || line == _liveLineShown) return;
            if ((slide != null ? ClassicOutputThumbnailGrid : flowLayoutOutputLyrics).ItemContainerGenerator.ContainerFromItem(current) is not FrameworkElement container) return;
            container.BringIntoView();
            _liveLineShown = line;
        });
    }
}
