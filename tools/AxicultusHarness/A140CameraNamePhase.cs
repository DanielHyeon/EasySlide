using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Axicultus.Wpf;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Media;
using Axicultus.Wpf.Settings;
using Axicultus.Wpf.Shell;

namespace Harness;

// a140: a camera row on the output names the device that Windows names, on the strip, in its status, on the media page and in the
// status line; a number with no camera keeps its number. Then the media page's bar, with the silent sound file of a130.
// No OS input: the bar's thumb gets the events the mouse makes. Results are [A140] PASS/FAIL/NOTE lines.
internal static partial class Program
{
    private static void A140(bool pass, string what) => Log("A140", (pass ? "PASS " : "FAIL ") + what);

    private static async Task A140Phase()
    {
        Ctx("a140 cameras");
        var queue = _vm.Queue.ToList();
        var cameras = new DeviceCheckBackend().Cameras();
        Log("A140", $"NOTE Windows names {cameras.Length} camera(s): {string.Join(", ", cameras.Select(c => $"{c.CameraNumber} \"{c.Name}\""))}");
        LiveQueueItem Camera(int number) => new("a140:" + number, "a140 camera row " + number, LiveItemKinds.Song)
            { Lyrics = "a140 words", UseIndividualFormatting = true, FormatData = $"50=3>55={number}>" };
        string numbered = UiText.Get("MainWindow", "LiveCamera") + " ";
        var said = new List<string>();
        void Heard(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(_vm.StatusText)) said.Add(_vm.StatusText); }
        _vm.PropertyChanged += Heard;
        using var settings = new A124Settings();
        settings.Set(AxicultusSettingKeys.LiveCameraPath, ""); // (each row's own number, not the device chosen earlier)
        try
        {
            async Task Send(int number, string name, bool connected)
            {
                string what = $"camera {number} ({(connected ? "connected" : "not connected")})";
                Ctx("a140 " + what);
                _vm.LoadQueue([Camera(number)]);
                _vm.SelectedItem = _vm.Queue[0];
                await Settle(500);
                await Exec("GoLiveCommand", null, 1500);
                said.Clear();
                await Exec("PlayOutputMediaCommand", null, 4000);
                A140(_vm.OutputMediaSourceText == name, $"{what}: the strip's source is \"{_vm.OutputMediaSourceText}\"");
                A140(_vm.OutputMediaStatusText.Contains(name), $"{what}: the strip's status is \"{_vm.OutputMediaStatusText}\"");
                A140(said.Any(s => s.Contains(name)), $"{what}: the status line said {string.Join(" | ", said.Select(s => $"\"{s}\""))}");
                A140(!said.Append(_vm.OutputMediaSourceText).Append(_vm.OutputMediaStatusText).Append(_vm.Media.PageStatusText).Any(s => s.Contains("<<")), $"{what}: no inner token in any of them");
                Log("A140", $"NOTE {what}: player {_vm.Media.State}, media page \"{_vm.Media.PageStatusText}\", bar on: {_vm.Media.CanSeekPage}");
                SaveWindowPicture(_main, $"a140-camera-{number}.png");
                A140(!_vm.Media.CanSeekPage, $"{what}: the page's bar is off");
                _vm.Media.Unload();
                await Exec("StopLiveCommand", null, 1500);
            }
            if (cameras.Length == 0) A140(false, "NOT CHECKED: no camera is connected, so no device name could be shown");
            else await Send(cameras[0].CameraNumber, cameras[0].Name, connected: true);
            int gone = cameras.Length == 0 ? 1 : cameras.Max(c => c.CameraNumber) + 1;
            await Send(gone, numbered + gone, connected: false);
            settings.Set(AxicultusSettingKeys.LiveCameraNumber, gone);
            await Idle(300);
            A140(_vm.LiveCameraName == gone.ToString(), $"the media page's live camera line: \"{numbered}{_vm.LiveCameraName}\" with no such camera");
            if (cameras.Length > 0)
            {
                settings.Set(AxicultusSettingKeys.LiveCameraNumber, cameras[0].CameraNumber);
                await Idle(300);
                A140(_vm.LiveCameraName == cameras[0].Name, $"the media page's live camera line: \"{_vm.LiveCameraName}\"");
            }

            Ctx("a140 bar");
            var (_, sound) = A130Media(Directory.CreateDirectory(Path.Combine(_work, "a140")).FullName);
            _vm.LoadQueue([new("a140:sound", "a140 sound", LiveItemKinds.Media) { ContentPath = sound }]);
            _vm.SelectedItem = _vm.Queue[0];
            await Settle(1000);
            var bar = Descendants(_main).OfType<Slider>().SingleOrDefault(s => AutomationProperties.GetName(s) == "재생 위치");
            if (bar is not { IsVisible: true }) { A140(false, "the media page's bar is not shown"); return; }
            _vm.Media.PagePlayCommand.Execute(null);
            await Idle(2500);
            var media = _vm.Media;
            string Bar() => $"{media.State} {media.PagePositionText}/{media.PageDurationText}, bar {bar.Value:0.0} of {bar.Maximum:0.0}";
            A140(media.State == MediaPlaybackState.Playing && bar.IsEnabled && bar.Value > 0.5 && Math.Abs(bar.Value - media.Position.TotalSeconds) < 0.1, "it follows the sound: " + Bar());
            var page = (FrameworkElement)bar.Parent;
            A140(bar.ActualWidth > page.ActualWidth - 1 && bar.ActualHeight > 0, $"it is {bar.ActualWidth:0} wide, the page {page.ActualWidth:0}");

            // The thumb gets the events of a drag, through the slider's own handlers.
            var track = (Track)bar.Template.FindName("PART_Track", bar);
            double middle = bar.Maximum / 2;
            double Pixels(double seconds) => seconds / track.ValueFromDistance(1, 0);
            track.Thumb.RaiseEvent(new DragStartedEventArgs(0, 0));
            track.Thumb.RaiseEvent(new DragDeltaEventArgs(Pixels(middle - bar.Value), 0));
            double held = bar.Value, before = media.Position.TotalSeconds;
            await Idle(1500); // (the player reports its place about three times)
            A140(Math.Abs(held - middle) < 0.5 && bar.Value == held && media.Position.TotalSeconds > before && media.Position.TotalSeconds < middle - 5,
                $"held in the middle for 1.5 s: the thumb stays at {bar.Value:0.0}, the sound goes on at {media.Position.TotalSeconds:0.0}");
            SaveWindowPicture(_main, "a140-bar-held.png");
            track.Thumb.RaiseEvent(new DragCompletedEventArgs(0, 0, false));
            await Idle(300);
            double let = media.Position.TotalSeconds;
            A140(Math.Abs(let - middle) < 1.5, "released: the sound is in the middle: " + Bar());
            await Idle(2000);
            A140(media.State == MediaPlaybackState.Playing && media.Position.TotalSeconds > let + 1 && Math.Abs(bar.Value - media.Position.TotalSeconds) < 0.1, "and goes on from there: " + Bar());

            media.PagePlayCommand.Execute(null);
            await Idle(800);
            // A click on the track writes the bar's value once, as this does.
            bar.SetCurrentValue(RangeBase.ValueProperty, bar.Maximum / 4);
            bar.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent });
            await Idle(1500);
            A140(media.State == MediaPlaybackState.Paused && Math.Abs(media.Position.TotalSeconds - bar.Maximum / 4) < 0.6 && Math.Abs(bar.Value - media.Position.TotalSeconds) < 0.1, "moved to a quarter while paused, it stays there paused: " + Bar());
            // The keyboard goes where the page's buttons put it.
            string Focused() => (Keyboard.FocusedElement as FrameworkElement)?.Name + "/" + (FocusManager.GetFocusedElement(_main) as FrameworkElement)?.Name;
            string byBar = Focused();
            Keyboard.ClearFocus();
            Descendants(_main).OfType<Button>().First(b => b.Command == media.PagePlayCommand).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            string byButton = Focused();
            A140(!bar.Focusable && !bar.IsKeyboardFocusWithin && byBar == byButton,
                $"the bar takes no keyboard focus: it is at {byBar}, by the play button at {byButton} (preview shown: {((UIElement)_main.FindName("ClassicPreviewInfo")).IsVisible}, window active: {_main.IsActive})");
            media.PagePlayCommand.Execute(null);
            await Idle(1500);
            A140(media.State == MediaPlaybackState.Playing && media.Position.TotalSeconds > bar.Maximum / 4 + 0.5 && media.Position.TotalSeconds < bar.Maximum / 2, "played again, it goes on from there: " + Bar());
            media.Unload();
            await Idle(300);
            A140(!bar.IsEnabled, "nothing loaded: the bar is off");
        }
        finally
        {
            _vm.PropertyChanged -= Heard;
            _vm.Media.Unload();
            await Exec("StopLiveCommand", null, 1500);
            if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 1500);
            _vm.OutputItem = null;
            _vm.LoadQueue(queue);
        }
    }
}
