#nullable enable
using System;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Util;
using Axicultus.Licensing;

namespace Axicultus;

/// <summary>
/// The live camera (a069): a USB webcam on the output screen, with the camera captions over it and no lyrics, until it is
/// turned off. Turned on and off from the Output menu (Ctrl+Shift+C, as in Axicultus), the camera button of the output
/// header (a082: on the caption strip's line while there is one); the button's right-click menu and the Output menu choose the camera by name.
/// </summary>
public partial class FrmMain
{
    private ToolStripMenuItem? _liveCameraMenu;
    private CheckBox? _liveCameraButton;

    // From the form's start, after the new look was applied (its toggles' style is copied).
    private void AddLiveCamera()
    {
        _liveCameraMenu = new ToolStripMenuItem(MenuText.Output_ToggleLiveCamera)
        {
            Name = "Menu_LiveCamera",
            ShortcutKeys = Keys.Control | Keys.Shift | Keys.C,
        };
        _liveCameraMenu.Click += (_, _) => Guard("turn the live camera on or off", ToggleLiveCamera);
        var devices = new ToolStripMenuItem(UiText.Get(nameof(FrmMain), "LiveCameraDevice")) { Name = "Menu_LiveCameraDevice" };
        devices.DropDownItems.Add(new ToolStripMenuItem("-")); // (a dropdown arrow; filled when opened)
        devices.DropDownOpening += (_, _) => Guard("list the cameras", () => FillCameraDevices(devices.DropDownItems));
        int at = Menu_MainOutput.DropDownItems.IndexOf(Menu_ClearScreen) + 1;
        Menu_MainOutput.DropDownItems.Insert(at, devices);
        Menu_MainOutput.DropDownItems.Insert(at, _liveCameraMenu);

        var cameras = new ContextMenuStrip();
        cameras.Opening += (_, _) => Guard("list the cameras", () => FillCameraDevices(cameras.Items));
        var button = _liveCameraButton = new CheckBox
        {
            Name = "cbOutputCam",
            Appearance = Appearance.Button,
            Dock = DockStyle.Right,
            ImageList = imageListSys,
            ImageIndex = 30,
            Size = cbOutputBlack.Size,
            TextAlign = System.Drawing.ContentAlignment.MiddleCenter,
            AutoCheck = false,
            TabStop = false,
            ContextMenuStrip = cameras,
        };
        button.Click += (_, _) => Guard("turn the live camera on or off", ToggleLiveCamera);
        toolTip1.SetToolTip(button, UiText.Get(nameof(FrmMain), "LiveCameraTip"));
        panel10.Controls.Add(button);
        panel10.Controls.SetChildIndex(button, 0); // (docked last of the icons: left of the black screen button)
        PlaceLivePictureButton();
        if (modernImageListApplied)
        {
            // (made after the switch to the new list: join it, so the gate's switch back covers it too)
            modernImageListUsers.Add(button);
            SetImageList(button, modernImageList);
        }
        if (IsModernUiActive) StyleLiveToggle(button);

        void StatusChanged() { if (!IsDisposed) SetStatusBarMediaTimings(); }
        CaptureDevices.StatusChanged += StatusChanged;
        Disposed += (_, _) => CaptureDevices.StatusChanged -= StatusChanged;
    }

    // The lists' copy key is Ctrl+C alone: Ctrl+Shift+C is the live camera (its KeyUp still reaches the list).
    internal static bool IsCopyKey(KeyEventArgs e) => e.Modifiers == Keys.Control && e.KeyCode == Keys.C;

    // A camera of a row is on for its switch too, also after the show it was on in (a141, as Axicultus).
    private bool IsCameraOn => Gf.ShowLiveCam || LiveShow is { KeepsCamera: true } || (Gf.Show.Running && LiveShow is { RowsCameraOn: true });

    // A stopped one leaves the player to a sound (a141, as Axicultus).
    private bool CameraHasPlayer => IsCameraOn && LiveShow?.StoppedCamera == null;

    internal void ToggleLiveCamera()
    {
        if (Gf.ShowLiveCam || !IsCameraOn)
        {
            SetLiveCamera(!Gf.ShowLiveCam);
            return;
        }
        LiveShow.LetClipGo();
        RefreshMediaViews();
        SetStatusBarMediaTimings();
        FocusOutputArea();
    }

    /// <summary>
    /// Turns the live camera on or off. With no show running it plays in its own window on the output monitor (a084, as
    /// Axicultus's output window): the show is not started and Live stays off; off closes that window. A running show shows
    /// it instead (off brings the live item back), and a show started while it is on takes it over. The show's end closes its
    /// window and leaves the switch on: the next show has it again (a141, as Axicultus). A single-monitor show is modal and
    /// covers the screen: there the camera still starts the show, and goes with it.
    /// </summary>
    internal void SetLiveCamera(bool on)
    {
        on &= Gf.WMP_Present; // (no DirectShow, no camera window: the cleared show window would show the desktop)
        if (on && !Gf.ShowLiveCam && !Licence.Allows(LicenceAction.SendOutsideOrder)) return;
        if (on && !Gf.ShowLiveCam && !Gf.Show.Running && OutputIsOff()) return;
        if (on != Gf.ShowLiveCam)
        {
            if (on && LiveShow is { KeepsCamera: true }) LiveShow.LetClipGo(); // (one camera at a time)
            Gf.ShowLiveCam = on;
            if (Gf.Show.Running)
                RemoteControlLiveShow(LiveShowAction.Remote_LiveCamStartStop);
            else if (!on)
                CloseCameraWindow();
            else if (!OpenCameraWindow())
            {
                GoLive(InStatus: true); // (a modal show returns when it has ended, the camera off with it)
                if (!Gf.Show.Running) Gf.ShowLiveCam = false;
            }
        }
        if (!Gf.ShowLiveCam) CaptureDevices.Report("", lost: false);
        SyncLiveCameraUi();
        SetStatusBarMediaTimings();
        FocusOutputArea();
    }

    private FrmLaunchMediaPlayer? _cameraWindow;

    /// <summary>The live camera's own window on the output monitor while no show runs (a084; the harness looks at it), or that of a row's camera (a141).</summary>
    internal FrmLaunchMediaPlayer? CameraWindow => _cameraWindow is { IsDisposed: false } window ? window : null;

    // The camera in its own window over the whole output monitor, as the show's player shows it (FrmLaunchShow.
    // Remote_LiveCamStartStop). False when there is no second monitor to put it on (the output is off or the main one).
    private bool OpenCameraWindow()
    {
        DisplayInfo.SizeLaunchDisplay();
        if (!DisplayInfo.Output.Enabled || !Gf.OutputScreen.Dual) return false;
        CloseCameraWindow();
        var window = new FrmLaunchMediaPlayer();
        _cameraWindow = window;
        WatchOnAir(window);
        var rows = Gf.ShowLiveCam ? null : LiveShow?.KeptCamera;
        window.ApplyOutputMonitor(rows is { } own ? FrmLaunchShow.ResolveLiveMedia(own.Options.MediaOutputMonitorName)
            : new MonitorPlacement(DisplayInfo.Output.DeviceName, Gf.OutputScreen.Bounds, Enabled: true));
        window.PreparePlayer();
        if (rows == null) window.ReportCaptureTo(CaptureDevices.Report);
        window.TopMost = true;
        window.Show();
        if (rows is not { } camera)
        {
            window.Remote_LoadLiveCam();
            return true;
        }
        window.PlayCamera(camera.Source, camera.Options, camera.State);
        LiveShow!.KeepCamera(camera.Source, camera.Options, window.CameraPath);
        return true;
    }

    internal void CloseCameraWindow()
    {
        var window = _cameraWindow;
        _cameraWindow = null;
        if (window == null || window.IsDisposed) return;
        try
        {
            window.Remote_StopItem();
            window.Close();
        }
        finally { window.Dispose(); }
    }

    // The camera chosen or set anew while it is on: played at once, in the show or in its own window.
    private void ReloadLiveCamera()
    {
        if (!Gf.ShowLiveCam) return;
        if (Gf.Show.Running) RemoteControlLiveShow(LiveShowAction.Remote_LiveCamStartStop);
        else if (CameraWindow != null) OpenCameraWindow();
    }

    // The menu's and the button's checked state follow IsCameraOn (also after the show ended).
    private void SyncLiveCameraUi()
    {
        if (_liveCameraMenu != null) _liveCameraMenu.Checked = IsCameraOn;
        if (_liveCameraButton != null)
        {
            _liveCameraButton.Checked = IsCameraOn;
            _liveCameraButton.ImageIndex = IsCameraOn ? 31 : 30;
        }
        SyncStripOutputButtons(); // a082: their stand-ins on the caption strip
    }

    // The connected cameras by name, the one on the output checked (a141, as Axicultus); a chosen one that is not connected is listed
    // too (it is the one that plays when it comes back). A choice is remembered by its path and played at once.
    private void FillCameraDevices(ToolStripItemCollection items)
    {
        items.Clear();
        var chosen = Gf.MediaOutput.CamDevicePath;
        var present = CaptureDevices.Lister();
        string on = Gf.ShowLiveCam ? LiveCameraPath(present) : LiveShow?.RowsCameraPath ?? "";
        foreach (var device in present)
            items.Add(LiveCameraChoice(device.Name, device.Path, on));
        if (chosen.Length > 0 && CaptureDevices.Find(present, chosen) == null)
            items.Add(LiveCameraChoice(UiText.Format(nameof(FrmMain), "LiveCameraMissing", Gf.MediaOutput.CamDeviceName), chosen, on));
        if (items.Count == 0)
            items.Add(new ToolStripMenuItem(UiText.Get(nameof(DShowLib), "NoCamera")) { Enabled = false });
    }

    private ToolStripMenuItem LiveCameraChoice(string text, string path, string on)
    {
        var item = new ToolStripMenuItem(text) { Checked = on != "" && string.Equals(path, on, StringComparison.OrdinalIgnoreCase) };
        // (it goes to the output at once, whatever was on, and is the switch's camera: a141, as Axicultus)
        item.Click += (_, _) => Guard("choose the live camera", () =>
        {
            if (!Licence.Allows(LicenceAction.SendOutsideOrder)) return;
            if (!Gf.Show.Running && OutputIsOff()) return;
            Gf.MediaOutput.SaveCameraDevice(path, text);
            if (Gf.ShowLiveCam && !Gf.Show.Running) OpenCameraWindow(); // (also after a show's end, which closed it)
            else if (Gf.ShowLiveCam) ReloadLiveCamera();
            else SetLiveCamera(true);
        });
        return item;
    }
}
