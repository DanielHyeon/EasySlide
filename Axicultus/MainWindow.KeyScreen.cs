using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using Axicultus.Wpf.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Axicultus.Wpf;

// a053: the captions' key screen (Axicultus.Captions' CaptionKeyScreen), made once with the caption session when the first
// caption tab opens, so it outlives the tab of each worship list; it ends with the main window. It looks again when the main
// window moves, resizes or is minimized or restored, when the app's outputs change (FollowKeyScreen), and after the app has
// read the displays again following a change of the display settings (RefreshAfterDisplayChange).
public partial class MainWindow
{
    private Captions.CaptionKeyScreen? _keyScreen;

    /// <summary>The key screen once the caption tab has opened (the harness reads it).</summary>
    internal Captions.CaptionKeyScreen? KeyScreen => _keyScreen;

    private Captions.CaptionKeyScreen? OpenKeyScreen()
    {
        if (_keyScreen != null) return _keyScreen;
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            var key = new Captions.CaptionKeyScreen(_services.GetRequiredService<Captions.CaptionSession>(),
                () => Captions.CaptionWindowPlacement.Main(handle), () => _viewModel.OutputAreas,
                (action, error) => OperationalErrorLog.Default.Write("Captions: " + action, error),
                line => OperationalErrorLog.Default.Write("Captions", line)); // (a line each time a decision changes: a064)
            _keyScreen = key;
            var follow = FollowKeyScreen(this, _viewModel, key);
            Closed += (_, _) =>
            {
                follow.Dispose();
                key.Dispose();
            };
            return key;
        }
        catch (Exception ex)
        {
            OperationalErrorLog.Default.Write("Captions: make the key screen", ex);
            return null;
        }
    }

    // a068: the captions' ATEM media pool destination, made with the key screen and ended with the main window; it uses the
    // ATEM camera switch's media pool output once that is made (StartAtem), whichever comes first.
    private Captions.CaptionAtemPool? _atemPool;

    /// <summary>The ATEM media pool destination once the caption tab has opened (the harness reads it).</summary>
    internal Captions.CaptionAtemPool? AtemPool => _atemPool;

    private Captions.CaptionAtemPool? OpenAtemPool()
    {
        if (_atemPool != null) return _atemPool;
        try
        {
            var pool = new Captions.CaptionAtemPool(_services.GetRequiredService<Captions.CaptionSession>(),
                (action, error) => OperationalErrorLog.Default.Write("Captions: " + action, error)) { Output = Atem?.Stills };
            _atemPool = pool;
            Closed += (_, _) => pool.Dispose();
            return pool;
        }
        catch (Exception ex)
        {
            OperationalErrorLog.Default.Write("Captions: make the ATEM media pool destination", ex);
            return null;
        }
    }

    /// <summary>
    /// The key screen looks again when the window moves, resizes or changes state, and when the view model's outputs change
    /// (judged at once and again once the change has settled); disposing the result stops it.
    /// </summary>
    internal static IDisposable FollowKeyScreen(Window window, Shell.MainViewModel viewModel, Captions.CaptionKeyScreen key)
    {
        EventHandler moved = (_, _) => key.Update();
        SizeChangedEventHandler resized = (_, _) => key.Update();
        PropertyChangedEventHandler outputs = (_, e) =>
        {
            if (e.PropertyName is nameof(Shell.MainViewModel.AudiencePlacement) or nameof(Shell.MainViewModel.SelectedOutputDisplay)
                or nameof(Shell.MainViewModel.OutputMonitorCaption) or nameof(Shell.MainViewModel.SelectedPreviewDisplay)
                or nameof(Shell.MainViewModel.IsStageMonitorOpen))
                key.OutputChanged();
        };
        EventHandler shown = (_, _) => viewModel.KeyScreenShown = key.Shown; // (a089: the key screen is on air)
        window.LocationChanged += moved;
        window.SizeChanged += resized;
        window.StateChanged += moved;
        viewModel.PropertyChanged += outputs;
        key.ShownChanged += shown;
        viewModel.KeyScreenShown = key.Shown;
        return new Unfollow(() =>
        {
            window.LocationChanged -= moved;
            window.SizeChanged -= resized;
            window.StateChanged -= moved;
            viewModel.PropertyChanged -= outputs;
            key.ShownChanged -= shown;
            viewModel.KeyScreenShown = false;
        });
    }

    private sealed class Unfollow(Action stop) : IDisposable
    {
        private Action? _stop = stop;

        public void Dispose()
        {
            _stop?.Invoke();
            _stop = null;
        }
    }
}
