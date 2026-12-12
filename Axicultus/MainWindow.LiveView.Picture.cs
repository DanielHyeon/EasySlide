using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Shell;

namespace Axicultus.Wpf;

// a079 (Axicultuss: FrmMain.LiveView.Picture.cs): the live tab's big picture hidden and shown by the button in the live item's
// title band, which does not move. Hidden, only the picture and its splitter go; the live list takes the height. The live line
// stays in view.
public partial class MainWindow
{
    private (GridLength Top, GridLength Bottom)? _livePictureRows; // the split to come back to, while the picture is hidden
    // One live list, one preview list: whether a look is queued, and the line last put in view (the list is left as the operator
    // scrolled it until it turns).
    private sealed class LineInView { public bool Queued; public (string? Item, int At) Shown; }
    private readonly LineInView _liveLine = new(), _previewLine = new();

    private void LivePicture_Loaded()
    {
        _viewModel.OutputLyricsPages.CollectionChanged += (_, _) => QueueLiveLineInView();
        _viewModel.OutputPowerPoint.Thumbnails.CollectionChanged += (_, _) => QueueLiveLineInView();
        _viewModel.OutputPowerPoint.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PowerPointPreviewViewModel.SlideNumber)) QueueLiveLineInView();
        };
        // (the preview's highlighted line too: the slides row, the keys and the strip's large picture may be at one out of view)
        _viewModel.PreviewLyricsPages.CollectionChanged += (_, _) => QueuePreviewLineInView();
        _viewModel.PowerPoint.Thumbnails.CollectionChanged += (_, _) => QueuePreviewLineInView();
        _viewModel.PowerPoint.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PowerPointPreviewViewModel.SlideNumber)) QueuePreviewLineInView();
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
            _liveLine.Shown = default;
            QueueLiveLineInView();
        }
        string name = UiText.Get("MainWindow", shown ? "LivePictureHide" : "LivePictureShow"); // (what a press does)
        livePictureMark.Text = shown ? "▾" : "▸";
        livePictureButton.ToolTip = name;
        AutomationProperties.SetName(livePictureButton, name);
        livePictureStripText.Text = (shown ? "▾ " : "▸ ") + UiText.Get("MainWindow", shown ? "LivePictureFold" : "LivePictureUnfold"); // a080
        livePictureStripButton.ToolTip = name;
        AutomationProperties.SetName(livePictureStripButton, name);
    }

    // The line or slide on the output in view in the live list: after a turn and after the list's height changed (the cards are
    // made again for a black screen or a format too: nothing turned, nothing scrolled).
    private void QueueLiveLineInView() => QueueLineInView(_liveLine, () => _viewModel.IsOutputPowerPointContext, _viewModel.OutputPowerPoint, _viewModel.OutputLyricsPages,
        ClassicOutputThumbnailGrid, flowLayoutOutputLyrics, () => _viewModel.OutputItem?.Id);

    private void QueuePreviewLineInView() => QueueLineInView(_previewLine, () => _viewModel.PreviewPanelItem?.Kind == LiveItemKinds.PowerPoint, _viewModel.PowerPoint, _viewModel.PreviewLyricsPages,
        ClassicPreviewPowerPointThumbnailGrid, flowLayoutPreviewLyrics, () => _viewModel.PreviewPanelItem?.Id);

    private void QueueLineInView(LineInView line, Func<bool> isDeck, PowerPointPreviewViewModel deck, ObservableCollection<OperatorLyricsPageCard> pages,
        ItemsControl slides, ItemsControl lyrics, Func<string?> item)
    {
        if (line.Queued) return;
        line.Queued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            line.Queued = false;
            var slide = isDeck() ? deck.Thumbnails.FirstOrDefault(slide => slide.IsCurrent) : null;
            var page = isDeck() ? null : pages.FirstOrDefault(page => page.IsCurrent);
            var at = (item(), slide?.SlideNumber ?? page?.PageIndex ?? -1);
            object? current = (object?)slide ?? page;
            if (current == null || at == line.Shown) return;
            if ((slide != null ? slides : lyrics).ItemContainerGenerator.ContainerFromItem(current) is not FrameworkElement container) return;
            container.BringIntoView();
            line.Shown = at;
        });
    }
}
