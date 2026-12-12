#nullable enable
using System;
using System.Windows.Forms;
using Axicultus.Localization;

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

    internal void ToggleLiveCamera() => SetLiveCamera(!Gf.ShowLiveCam);

    /// <summary>
    /// Turns the live camera on or off. On starts the show when it is not running (the camera is shown in it); off brings the
    /// live item back, or ends the show the camera started when nothing else was sent meanwhile (a083). The show's end turns
    /// it off (FrmLaunchShow.FormClosingCleanup).
    /// </summary>
    internal void SetLiveCamera(bool on)
    {
        on &= Gf.WMP_Present; // (no DirectShow, no camera window: the cleared show window would show the desktop)
        if (on != Gf.ShowLiveCam)
        {
            Gf.ShowLiveCam = on;
            var cameraShow = _cameraShowItem == OutputItemKey();
            _cameraShowItem = null;
            if (Gf.Show.Running && !on && cameraShow)
                GoLive(InStatus: false);
            else if (Gf.Show.Running)
                RemoteControlLiveShow(LiveShowAction.Remote_LiveCamStartStop);
            else if (on)
            {
                GoLive(InStatus: true); // (a modal show returns when it has ended, the camera off with it)
                if (!Gf.Show.Running) Gf.ShowLiveCam = false;
                else _cameraShowItem = OutputItemKey();
            }
        }
        if (!Gf.ShowLiveCam) CaptureDevices.Report("", lost: false);
        SyncLiveCameraUi();
        SetStatusBarMediaTimings();
        FocusOutputArea();
    }

    // The show the camera started, by what it showed then (a083): turning the camera off ends it while that is still on.
    private string? _cameraShowItem;
    private static string OutputItemKey() => Gf.OutputItem.Type + Gf.OutputItem.ItemID + "|" + Gf.OutputItem.CurSlide;

    // The menu's and the button's checked state follow Gf.ShowLiveCam (also after the show ended).
    private void SyncLiveCameraUi()
    {
        if (_liveCameraMenu != null) _liveCameraMenu.Checked = Gf.ShowLiveCam;
        if (_liveCameraButton != null)
        {
            _liveCameraButton.Checked = Gf.ShowLiveCam;
            _liveCameraButton.ImageIndex = Gf.ShowLiveCam ? 31 : 30;
        }
        SyncStripOutputButtons(); // a082: their stand-ins on the caption strip
    }

    // The connected cameras by name, the chosen one checked; a chosen one that is not connected is listed too (it is the one
    // that plays when it comes back). A choice is remembered by its path and, while the camera is on, played at once.
    private void FillCameraDevices(ToolStripItemCollection items)
    {
        items.Clear();
        var chosen = Gf.MediaOutput.CamDevicePath;
        var present = CaptureDevices.List();
        foreach (var device in present)
            items.Add(LiveCameraChoice(device.Name, device.Path, chosen));
        if (chosen.Length > 0 && CaptureDevices.Find(present, chosen) == null)
            items.Add(LiveCameraChoice(UiText.Format(nameof(FrmMain), "LiveCameraMissing", Gf.MediaOutput.CamDeviceName), chosen, chosen));
        if (items.Count == 0)
            items.Add(new ToolStripMenuItem(UiText.Get(nameof(DShowLib), "NoCamera")) { Enabled = false });
    }

    private ToolStripMenuItem LiveCameraChoice(string text, string path, string chosen)
    {
        var item = new ToolStripMenuItem(text) { Checked = string.Equals(path, chosen, StringComparison.OrdinalIgnoreCase) };
        if (!item.Checked)
            item.Click += (_, _) => Guard("choose the live camera", () =>
            {
                Gf.MediaOutput.SaveCameraDevice(path, text);
                if (Gf.ShowLiveCam && Gf.Show.Running) RemoteControlLiveShow(LiveShowAction.Remote_LiveCamStartStop);
            });
        return item;
    }
}
