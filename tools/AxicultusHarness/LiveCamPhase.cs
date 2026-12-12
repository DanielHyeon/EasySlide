// The livecam phase: the live camera on the output, turned on and off with the live header's camera button on the caption
// strip's line (a082), and the caption following the screen over it. It logs where the output is, the camera's
// state and the status line, and saves a picture of each screen. No OS input: the buttons' clicks are called.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Axicultus.Wpf.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private static async Task LiveCamPhase()
    {
        Ctx("livecam");
        var captions = _sp.GetRequiredService<Axicultus.Wpf.Captions.CaptionSession>();
        string State() => $"output={(_vm.SelectedOutputDisplay?.Name ?? "-")} displays=[{string.Join(", ", _vm.OutputDisplays.Select(d => d.Name))}] " +
            $"media={_vm.Media.MediaType}/{_vm.Media.State} player={_vm.Media.PlayerDisplay?.Name ?? "-"} mediaStatus=\"{_vm.Media.StatusText}\" " +
            $"status=\"{_vm.StatusText}\" camera={captions.AudienceEnabled} onAir=\"{captions.PublicText}\" hasAudience={captions.HasAudienceText} visible={captions.Visible} screenOff={captions.ScreenOff} live={_vm.Session.Current.State}";
        Log("LIVECAM", "start " + State());
        void Check(bool pass, string what) => Log("LIVECAM", $"{(pass ? "PASS" : "FAIL")} {what}");
        // A click as the mouse makes it (a toggle button toggles, then its Click and command).
        void Click(System.Windows.Controls.Primitives.ButtonBase button) =>
            typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(button, null);
        var live = (System.Windows.Controls.Primitives.ToggleButton)_main.FindName("OutputCameraDeviceButton");
        try
        {
            // a082: the live header's output buttons on the caption strip's line, on both tabs: the camera's turns it on and off.
            _main.ShowCaptionTab(true);
            await Settle(1500);
            var strip = _main.CaptionTab!.Strip;
            bool OutputShown() => _app.Windows.OfType<Axicultus.Wpf.OutputWindow>().Any(w => w.IsVisible);

            // a083: the output window the camera opened closes with it (nothing went live meanwhile).
            if (_vm.CloseOutputCommand.CanExecute(null)) await _vm.CloseOutputCommand.ExecuteAsync(null);
            await Settle(1000);
            Click(live);
            await Settle(4000);
            Check(_vm.IsOutputCameraOn && OutputShown(), "a083: the camera opens the closed output window " + State());
            Click(live);
            await Settle(2000);
            Check(!_vm.IsOutputCameraOn && !OutputShown(), "a083: and turning it off closes that window " + State());

            Check(live.IsVisible && strip.IsAncestorOf(live) && live.IsChecked == false && !_vm.IsOutputCameraOn,
                "a082: on the caption tab the live header's buttons are on the strip's line, the camera's off " + State());
            Click(live);
            await Settle(4000);
            Check(_vm.IsOutputCameraOn && live.IsChecked == true, "a082: the camera's button turns it on, lit " + State());
            Windows("camera on");
            ScreenPictures("livecam-on");
            SaveWindowPicture(_main, "livecam-strip.png");

            // Following the screen (the tab's start), on air, then a song sent to the output with the camera on.
            captions.SetVisible(true);
            var song = _vm.Queue.First(r => !Axicultus.Wpf.Shell.LiveItemKindMatcher.IsPowerPoint(r.Kind) && !string.IsNullOrWhiteSpace(r.Lyrics));
            _vm.SelectedItem = song;
            await Settle(800);
            _vm.CopyPreviewToOutputCommand.Execute(null);
            await Settle(2000);
            Check(captions.HasAudienceText && captions.PublicText.Length > 0, $"the song '{song.Title}' on air over the camera: \"{captions.PublicText.Replace("\n", "/")}\"");
            ScreenPictures("livecam-follow");
            captions.SetVisible(false);

            Click(live);
            await Settle(2000);
            Check(!_vm.IsOutputCameraOn && live.IsChecked == false, "a082: and off, not lit " + State());
            Check(OutputShown(), "a083: a song went live over the camera: its output window stays " + State());

            // On the live tab: the same buttons, on the same line.
            _main.ShowCaptionTab(false);
            await Settle(1000);
            Check(live.IsVisible && strip.IsAncestorOf(live), "a082: on the live tab the buttons stay on the strip's line");
            Click(live);
            await Settle(4000);
            Check(_vm.IsOutputCameraOn && live.IsChecked == true, "a082: the camera's button turns it on from the live tab " + State());
            Click(live);
            await Settle(2000);
            Check(!_vm.IsOutputCameraOn && live.IsChecked == false, "a082: and off " + State());
        }
        catch (Exception error) { Log("LIVECAM", "FAIL " + error); }
        finally
        {
            if (_vm.IsOutputCameraOn) _vm.ToggleOutputCameraCommand.Execute(null);
            await Settle(1500);
            Log("LIVECAM", "end " + State());
        }
    }

    // This process's shown top-level windows: where each is.
    private static void Windows(string at)
    {
        uint own = (uint)Environment.ProcessId;
        EnumWindows((handle, _) =>
        {
            GetWindowThreadProcessId(handle, out uint pid);
            if (pid == own && IsWindowVisible(handle) && GetWindowRect(handle, out Rect32 r))
            {
                var title = new StringBuilder(200);
                GetWindowText(handle, title, title.Capacity);
                var kind = new StringBuilder(200);
                GetClassName(handle, kind, kind.Capacity);
                Log("LIVECAM", $"{at}: window '{title}' {kind} at {r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}");
            }
            return true;
        }, IntPtr.Zero);
    }

    private static void ScreenPictures(string name)
    {
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
        {
            var area = screen.Bounds;
            using var shot = new Bitmap(area.Width, area.Height);
            using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);
            using var small = new Bitmap(shot, area.Width / 3, area.Height / 3);
            string file = Path.Combine(_logDirectory, $"{name}-{screen.DeviceName.TrimStart('\\', '.')}.png");
            small.Save(file, ImageFormat.Png);
            Log("LIVECAM", $"picture {file} of {screen.DeviceName} {area}");
        }
    }
}
