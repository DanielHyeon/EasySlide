using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Media;
using Microsoft.Extensions.DependencyInjection;

namespace Axicultus.Wpf;

public partial class MainWindow
{
    private readonly DeviceCheckBackend _liveDeviceCatalog = new();
    private readonly LiveMicrophoneRouter _liveMicrophones = new((mic, output) => new LiveSpeakerFeed(mic, output));
    private ContextMenu? _liveDeviceMenu;
    private CancellationTokenSource? _cameraChange, _micChange;
    private bool _liveDevicesClosed, _wasShowRunning;
    private bool _readingCameras, _camerasChanged;

    // a082: the camera button's right click (its click turns the camera on or off).
    private void OutputCameraChoice_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        OutputDevice_Click(sender, e);
    }

    private async void OutputDevice_Click(object sender, RoutedEventArgs e)
    {
        var button = (ButtonBase)sender;
        bool camera = button == OutputCameraDeviceButton;
        _liveDeviceMenu?.IsOpen = false;
        var menu = new ContextMenu { PlacementTarget = button, Placement = PlacementMode.Bottom };

        // The menu can stay open after initial loading; its token also belongs to lazy submenu requests.
        var menuLifetime = new CancellationTokenSource();
        var menuToken = menuLifetime.Token;
        _liveDeviceMenu = menu;
        menu.Closed += (_, _) =>
        {
            menuLifetime.Cancel();
            menuLifetime.Dispose();
            if (_liveDeviceMenu == menu) _liveDeviceMenu = null;
        };
        var loading = Hint(UiText.Get("MainWindow", "LoadingDevices"));
        menu.Items.Add(loading);
        menu.IsOpen = true;
        try
        {
            var ownership = _services.GetRequiredService<CameraOwnership>();
            if (camera && !ownership.ObsOwnsCamera)
            {
                var devices = await Task.Run(_liveDeviceCatalog.Cameras, menuToken);
                menuToken.ThrowIfCancellationRequested();
                _viewModel.Cameras = devices;
                menu.Items.Clear();
                var current = _services.GetRequiredService<MediaPlaybackService>().Current;
                var path = _services.GetRequiredService<MediaPlaybackService>().CurrentCameraPath;
                foreach (var device in devices)
                {
                    bool selected = current.SourceKind == MediaSourceKind.CaptureDevice &&
                        (path == null ? current.Source == MediaPlaybackService.CreateLiveCameraSource(device.CameraNumber)
                        : string.Equals(path, device.Id, StringComparison.OrdinalIgnoreCase));
                    AddChoice(menu, device.Name, selected, button, async change =>
                    {
                        if (ownership.ObsOwnsCamera) throw new MediaPlaybackException(UiText.Get("MainWindow", "SwitchedToObsCameraMode"));
                        if (_viewModel.IsOutputDisabled) throw new MediaPlaybackException(UiText.Get("MainWindow", "OutputMonitorNone"));
                        if (_viewModel.RefuseOutsideSend()) return _viewModel.StatusText; // (the refusal as it is, not "the switch failed: ...")
                        var display = _viewModel.EnsureCameraOutputDisplay();
                        await _services.GetRequiredService<MediaPlaybackService>().SwitchLiveCameraAsync(device, display.Id, change);
                        return UiText.Format("MainWindow", "OutputCameraSet", device.Name);
                    });
                }
                if (devices.Length == 0) menu.Items.Add(Hint(UiText.Get("MainWindow", "NoCameraConnected")));
                return;
            }

            if (camera)
            {
                await PopulateObsInputsAsync(menu, button, true, menuToken);
                menu.Items.Remove(loading);
                return;
            }

            menu.Items.Clear();
            var obs = new MenuItem { Header = UiText.Get("MainWindow", "ObsBroadcast"), IsChecked = _liveMicrophones.HasObsSelection };
            menu.Items.Add(obs);
            LoadOnOpen(obs, () => PopulateObsInputsAsync(obs, button, false, menuToken), menuToken);
            var venue = new MenuItem { Header = UiText.Get("MainWindow", "VenueSpeaker"), IsChecked = _liveMicrophones.LocalSelection != null };
            menu.Items.Add(venue);
            LoadOnOpen(venue, () => PopulateSpeakersAsync(venue, button, menuToken), menuToken);
            if (_liveMicrophones.LocalSelection != null)
                AddChoice(menu, UiText.Get("MainWindow", "TurnOffVenueMic"), false, button, _ =>
                {
                    _liveMicrophones.StopSpeaker();
                    return Task.FromResult(UiText.Get("MainWindow", "VenueMicOff"));
                });
        }
        catch (Exception) when (menuToken.IsCancellationRequested) { }
        catch (Exception ex) { menu.Items.Clear(); menu.Items.Add(Hint(ex.Message)); }
    }

    private async Task PopulateObsInputsAsync(ItemsControl menu, ButtonBase button, bool camera, CancellationToken ct)
    {
        var connection = _services.GetRequiredService<ObsOperator>().Connection;
        if (connection?.IsIdentified != true)
        {
            menu.Items.Add(Hint(UiText.Get("MainWindow", "ConnectObsFirst")));
            return;
        }
        var inputs = await connection.CaptureInputsAsync(camera, ct);
        ct.ThrowIfCancellationRequested();
        foreach (var input in inputs)
        {
            var active = await input.IsActiveAsync(ct);
            ct.ThrowIfCancellationRequested();
            var source = new MenuItem { Header = UiText.Format("MainWindow", active ? "ObsInputActive" : "ObsInputInactive", input.Name),
                IsChecked = !camera && _liveMicrophones.IsSelected(input) };
            menu.Items.Add(source);
            LoadOnOpen(source, async () =>
            {
                var devices = await input.DevicesAsync(ct);
                ct.ThrowIfCancellationRequested();
                foreach (var device in devices)
                    AddChoice(source, device.Name, device.Selected, button, async change =>
                    {
                        if (!camera) return await _liveMicrophones.ToObsAsync(connection, input, device, change);
                        if (!_services.GetRequiredService<CameraOwnership>().ObsOwnsCamera)
                            throw new MediaPlaybackException(UiText.Get("MainWindow", "SwitchedToLocalCameraMode"));
                        await input.SetDeviceAsync(device.Id, change);
                        return UiText.Format("MainWindow", "ObsCameraApplied", input.Name, device.Name);
                    });
                if (devices.Length == 0) source.Items.Add(Hint(UiText.Get("MainWindow", "NoDeviceAvailable")));
            }, ct);
        }
        if (inputs.Length == 0) menu.Items.Add(Hint(UiText.Get("MainWindow", camera ? "AddObsVideoSource" : "AddObsAudioSource")));
    }

    private async Task PopulateSpeakersAsync(MenuItem venue, ButtonBase button, CancellationToken ct)
    {
        var (Speakers, Mics) = await Task.Run(() => (Speakers: DeviceCheckBackend.Speakers(), Mics: _liveDeviceCatalog.Microphones()), ct);
        ct.ThrowIfCancellationRequested();
        if (Speakers.Length == 0 || Mics.Length == 0)
        {
            venue.Items.Add(Hint(UiText.Get("MainWindow", Mics.Length == 0 ? "NoMicConnected" : "NoSpeakerConnected")));
            return;
        }
        foreach (var speaker in Speakers.OrderByDescending(x => x.IsDefault))
        {
            var output = new MenuItem { Header = speaker.DisplayName, IsChecked = _liveMicrophones.LocalSelection?.Speaker == speaker.Id };
            venue.Items.Add(output);
            foreach (var mic in Mics.OrderByDescending(x => x.IsDefault))
                AddChoice(output, mic.DisplayName, _liveMicrophones.LocalSelection == (mic.Id, speaker.Id), button,
                    change => _liveMicrophones.ToSpeakerAsync(mic, speaker, _services.GetRequiredService<ObsOperator>().Connection, change));
        }
    }

    private static MenuItem Hint(string message) => new() { Header = message, IsEnabled = false };

    private static void LoadOnOpen(MenuItem menu, Func<Task> load, CancellationToken ct)
    {
        var placeholder = Hint(UiText.Get("MainWindow", "LoadingDevices"));
        menu.Items.Add(placeholder);
        bool started = false;
        menu.SubmenuOpened += async (_, args) =>
        {
            if (args.OriginalSource != menu || started || ct.IsCancellationRequested) return;
            started = true;
            try { await load(); menu.Items.Remove(placeholder); }
            catch (Exception) when (ct.IsCancellationRequested) { }
            catch (Exception ex) { menu.Items.Clear(); menu.Items.Add(Hint(ex.Message)); }
        };
    }

    private void AddChoice(ItemsControl parent, string name, bool selected, ButtonBase button, Func<CancellationToken, Task<string>> apply)
    {
        var item = new MenuItem { Header = name, IsChecked = selected };
        item.Click += async (_, _) =>
        {
            if (!button.IsEnabled || _liveDevicesClosed) return;
            bool camera = button == OutputCameraDeviceButton;
            using var pending = new CancellationTokenSource();
            if (camera) _cameraChange = pending; else _micChange = pending;
            button.IsEnabled = false;
            _viewModel.StatusText = UiText.Format("MainWindow", "SwitchingDevice", name);
            try
            {
                var result = await apply(pending.Token);
                if (!pending.IsCancellationRequested) _viewModel.StatusText = result;
            }
            catch (OperationCanceledException) { if (!_liveDevicesClosed) _viewModel.StatusText = UiText.Get("MainWindow", "DeviceSwitchCancelled"); }
            catch (Exception ex) { if (!_liveDevicesClosed) _viewModel.StatusText = UiText.Format("MainWindow", "DeviceSwitchFailed", DeviceCheckBackend.Failure(ex)); }
            finally
            {
                if (camera) _cameraChange = null; else _micChange = null;
                button.IsEnabled = true;
            }
        };
        parent.Items.Add(item);
    }

    // a069: the output camera's state (connected, disconnected and waiting, OBS camera mode) in the main window's status line.
    private void WatchCameraStatus()
    {
        var ownership = _services.GetRequiredService<CameraOwnership>();
        ownership.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(CameraOwnership.Status) && !_liveDevicesClosed
                && _services.GetRequiredService<MediaPlaybackService>().Current.SourceKind == MediaSourceKind.CaptureDevice)
            {
                _viewModel.StatusText = ownership.Status;
                ReadCameras();
            }
        };
        SourceInitialized += (_, _) =>
        {
            HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)?.AddHook(DeviceChangeHook);
            ReadCameras();
        };
    }

    private IntPtr DeviceChangeHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_DEVICECHANGE = 0x219; // (every main window gets it when a device came or went)
        if (msg == WM_DEVICECHANGE) ReadCameras();
        return IntPtr.Zero;
    }

    // a140: the names of the cameras for the operator's texts, read off the UI thread when they may have changed.
    private async void ReadCameras()
    {
        _camerasChanged = true;
        if (_readingCameras) return;
        _readingCameras = true;
        try
        {
            while (_camerasChanged && !_liveDevicesClosed)
            {
                _camerasChanged = false;
                _viewModel.Cameras = await Task.Run(_liveDeviceCatalog.Cameras);
            }
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[CAMERA] names not read: {ex.Message}"); } // (the cameras keep their numbers)
        finally { _readingCameras = false; }
    }

    private void StopLocalLiveDevices()
    {
        _cameraChange?.Cancel();
        _micChange?.Cancel();
        _liveMicrophones.StopSpeaker();
    }

    private void CloseLiveDevices()
    {
        _liveDevicesClosed = true;
        _liveDeviceMenu?.IsOpen = false;
        StopLocalLiveDevices();
        _liveMicrophones.Dispose();
    }
}
