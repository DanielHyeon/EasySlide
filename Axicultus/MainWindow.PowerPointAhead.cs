using System;
using System.Linq;
using System.Windows.Threading;
using Axicultus.Core;
using Axicultus.Interop;
using Axicultus.Wpf.Rendering;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Axicultus.Wpf;

public partial class MainWindow
{
    internal readonly DispatcherTimer SlidesAheadTimer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };

    private void StartSlidesAhead()
    {
        if (_services.GetService<IPowerPointRenderService>() is not { } render) return;
        var ahead = new PowerPointAhead(render, MayRenderAhead);
        SlidesAheadTimer.Tick += async (_, _) => await ahead.RenderNextAsync(
            [.. _viewModel.Queue.Select(item => LiveItemKindMatcher.IsPowerPoint(item.Kind) ? item.ContentPath : null)]);
        SlidesAheadTimer.Start();
    }

    // Only while this window is the active one (not behind a dialog, nor while the operator edits in PowerPoint), with no
    // show running and nothing the operator asked for being rendered.
    private bool MayRenderAhead() => SlidesAheadTimer.IsEnabled && IsActive && !_viewModel.IsShowRunning && !_viewModel.IsSendRunning
        && !_viewModel.PowerPoint.IsLoading && !_viewModel.OutputPowerPoint.IsLoading && !IdleWork.InputWaiting();
}
