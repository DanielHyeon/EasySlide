// The livecam phase (a069): the live camera on the congregation screen with the camera captions over it, with no ATEM or OBS.
// Like captionshow, the show is started only on the text-only worship list (no PowerPoint) and only on a dual-monitor
// (modeless) show; it is stopped in a finally. The camera is the copy's own setting (RegUtil.Profile: the copy's settings
// file, never the real registry): a connected webcam is preferred, else the first capture device (the OBS Virtual Camera on
// the dev PC). No OS input: the app's handlers are called. The camera's picture moves, so the pixel checks on it allow a
// tolerance and save the pictures for a person.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Captions;
using Axicultus.Util;
using Axicultus.Wpf.Captions;
using DirectShowLib;
using Sw = System.Windows;

namespace Harness;

internal static partial class Program
{
    // A path no device has: the "remembered camera missing" case.
    private const string MissingCameraPath = @"@device:pnp:\\?\usb#vid_0000&pid_0000&mi_00#a069-harness-missing#{65e8773d-8f56-11d0-a3b9-00a0c9223196}\global";

    private static void CamCheck(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("LIVECAM", (pass ? "PASS " : "FAIL ") + what);
    }

    private static void CamNote(string what) => Log("LIVECAM", "NOTE " + what);

    // Pixels in the region that differ by more than the tolerance on any channel (the camera's noise is under it).
    private static int NearDiffer(Bitmap a, Bitmap b, Rectangle region, int tolerance = 40)
    {
        if (a.Size != b.Size) return -1;
        var rect = new Rectangle(Point.Empty, a.Size);
        region = Rectangle.Intersect(region, rect);
        var da = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var db = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var pa = new int[a.Width * a.Height];
            var pb = new int[pa.Length];
            Marshal.Copy(da.Scan0, pa, 0, pa.Length);
            Marshal.Copy(db.Scan0, pb, 0, pb.Length);
            int differ = 0;
            for (int y = region.Top; y < region.Bottom; y++)
                for (int i = y * a.Width + region.Left, end = i + region.Width; i < end; i++)
                    if (Math.Abs((pa[i] & 0xFF) - (pb[i] & 0xFF)) > tolerance || Math.Abs((pa[i] >> 8 & 0xFF) - (pb[i] >> 8 & 0xFF)) > tolerance
                        || Math.Abs((pa[i] >> 16 & 0xFF) - (pb[i] >> 16 & 0xFF)) > tolerance)
                        differ++;
            return differ;
        }
        finally
        {
            a.UnlockBits(da);
            b.UnlockBits(db);
        }
    }

    // Pixels in the region brighter than near-black.
    private static int NotBlack(Bitmap shot, Rectangle region)
    {
        using var black = new Bitmap(shot.Width, shot.Height, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(black)) graphics.Clear(Color.Black);
        return NearDiffer(shot, black, region, 24);
    }

    private static async Task LiveCamPhase(FrmMain form)
    {
        Step("livecam");
        if (!await Until(() => form.CaptionTab != null, 15_000)) { CamCheck(false, "the caption tab was made within 15 s"); return; }
        var output = DisplayInfo.ResolveLaunchDisplays();
        if (!output.Enabled || !output.IsDual)
        {
            CamNote($"SKIPPED: the copy's settings give no dual-monitor output ({output}): a single-monitor show is modal. A person checks it.");
            return;
        }
        var devices = CaptureDevices.List();
        CamNote("capture devices: " + (devices.Length == 0 ? "none" : string.Join(" | ", devices.Select(d => $"'{d.Name}' {d.Path}"))));
        CaptureDevice? camera = devices.Cast<CaptureDevice?>().FirstOrDefault(d => !d!.Value.Name.Contains("OBS", StringComparison.OrdinalIgnoreCase))
            ?? devices.Cast<CaptureDevice?>().FirstOrDefault();
        CamNote(camera is { } c ? $"the camera of this run: '{c.Name}'" : "no capture device: only the missing-camera checks run");

        var list = Field<ListView>(form, "WorshipListItems")!;
        var sessions = Field<ComboBox>(form, "SessionList")!;
        var host = form.CaptionHost!;
        var session = Field<CaptionSession>(form, "_captionSession")!;
        var commands = (ICaptionCommands)form;
        var onAirItem = (ToolStripMenuItem)Field<ToolStripItem[]>(form, "_captionMenu")![2];
        var black = Field<ToolStripMenuItem>(form, "Menu_BlackScreen")!;
        var status = Field<StatusStrip>(form, "statusStripMain")!;
        var goLive = typeof(FrmMain).GetMethod("GoLive", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(bool)])!;
        FrmLaunchShow ShowWindow() => Field<FrmLaunchShow>(form, "LiveShow")!;
        FrmLaunchMediaPlayer? Player() => Gf.Show.Running ? Field<FrmLaunchMediaPlayer>(ShowWindow(), "liveMediaWindow") : null;
        bool PlayerShown() => Player() is { IsDisposed: false, Visible: true };
        bool CaptionShown() => form.CameraCaption is { } w && Native.IsWindowVisible(w.Handle);
        Rectangle Rect(IntPtr window) { Axicultus.Interop.DesktopWindows.GetWindowRect(window, out var r); return r; }
        string StatusBar() => status.Items[2].Text ?? "";
        bool MenuChecked() => Field<ToolStripMenuItem>(form, "_liveCameraMenu")?.Checked == true;
        bool ButtonChecked() => Field<CheckBox>(form, "_liveCameraButton")?.Checked == true;
        // a082: the live header's camera button on the caption strip's line (a stand-in; the header's own hidden meanwhile):
        // pressed as a click does it, lit while the camera is on
        Sw.Controls.Primitives.ToggleButton? StripCamera() => Field<CaptionConsole>(form, "_captionConsole")?.Strip is { } strip
            ? Sw.LogicalTreeHelper.FindLogicalNode(strip, "cbOutputCam") as Sw.Controls.Primitives.ToggleButton : null;
        bool StripLit() => StripCamera() is { IsChecked: true, Tag: true }; // (lit, its icon the one for on)
        void PressStripCamera() =>
            typeof(Sw.Controls.Primitives.ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(StripCamera(), null);
        string State() => $"show={Gf.Show.Running} black={Gf.Show.Black} cam={Gf.ShowLiveCam} menu={MenuChecked()} button={ButtonChecked()} " +
            $"player={(Player() is { } p ? (p.Visible ? $"shown at {Rect(p.Handle)}" : "hidden") : "none")} status='{CaptureDevices.StatusText}' lost={CaptureDevices.Lost} " +
            $"owned={CaptureDevices.Ownership.HasLocalCapture} live='{Trim(Gf.LiveItem.Title, 30)}' [{Gf.LiveItem.Type}] {Gf.LiveItem.CurSlide}/{Gf.LiveItem.TotalSlides} " +
            $"caption={(CaptionShown() ? "shown" : "hidden")} statusBar='{Trim(StatusBar(), 60)}'";
        void SendRowOne()
        {
            list.SelectedItems.Clear();
            list.Items[0].Selected = true;
            form.GetType().GetMethod("WorshipListIndexChanged", BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!.Invoke(form, null);
            form.CopyPreviewToOutput();
        }

        string pathBefore = Gf.MediaOutput.CamDevicePath, nameBefore = Gf.MediaOutput.CamDeviceName;
        bool audienceBefore = session.AudienceEnabled;
        var showClock = new Stopwatch();
        try
        {
            // ---- the list (text rows only) and the show ----
            Step("livecam list");
            if (!sessions.Items.Cast<object>().Any(item => item?.ToString() == ShowList)) { CamCheck(false, $"the copy has the text-only worship list '{ShowList}'"); return; }
            if (Gf.OpenLists.WorshipList != ShowList)
            {
                var before = form.CaptionTab;
                sessions.SelectedItem = ShowList;
                await Until(() => Gf.OpenLists.WorshipList == ShowList && form.CaptionTab is { } tab && tab != before && tab.IsLoaded, 15_000);
                await Settle(1000);
            }
            string[] ids = [.. list.Items.Cast<ListViewItem>().Select(row => row.SubItems[1].Text)];
            if (Gf.OpenLists.WorshipList != ShowList || ids.Length == 0 || ids.Any(id => id.Length == 0 || id[0] is not ('B' or 'D' or 'T')))
            {
                CamCheck(false, $"the worship list '{Gf.OpenLists.WorshipList}' has text rows only: {string.Join(" | ", ids)}; the show is not started");
                return;
            }
            SendRowOne();
            await Settle(1000);
            if (session.Visible) session.SetVisible(false);

            Step("livecam go live");
            showClock.Start();
            goLive.Invoke(form, [true]);
            if (!await Until(() => Gf.Show.Running && ShowWindow() is { Visible: true, IsHandleCreated: true }, 10_000)) { CamCheck(false, "the show started within 10 s: " + State()); return; }
            await Settle(1500);
            var show = ShowWindow();
            var area = Gf.OutputScreen.Bounds;
            var whole = new Rectangle(0, 0, area.Width, area.Height);
            using var itemShot = ScreenShot(area, "livecam-item");
            bool awake = itemShot != null && !OneColour(itemShot);
            if (!awake) CamNote("the congregation capture is ONE COLOUR: the display may be asleep; the screen-capture checks below are NOT CHECKED");

            // ---- the remembered camera is missing: reported, black, no other camera (spec: no silent fallback) ----
            Step("livecam missing");
            Gf.MediaOutput.SaveCameraDevice(MissingCameraPath, "a069 harness missing camera");
            form.SetLiveCamera(true);
            await Until(() => CaptureDevices.Lost, 5000);
            await Settle(1500);
            CamCheck(Gf.ShowLiveCam && PlayerShown() && CaptureDevices.Lost && CaptureDevices.StatusText.Contains("a069 harness missing camera")
                    && !CaptureDevices.Ownership.HasLocalCapture && StatusBar().Contains(CaptureDevices.StatusText),
                "the remembered camera is not connected: the status bar says so, the camera window is up, no camera is opened: " + State());
            using (var missingShot = ScreenShot(area, "livecam-missing"))
                if (awake && missingShot != null)
                    CamCheck(NotBlack(missingShot, whole) == 0, $"with the camera missing the congregation screen is black ({NotBlack(missingShot, whole)} pixels are not)");
            form.SetLiveCamera(false);
            await Settle(1500);
            CamCheck(!Gf.ShowLiveCam && !PlayerShown() && CaptureDevices.StatusText.Length == 0 && !CaptureDevices.Lost && !MenuChecked() && !ButtonChecked(),
                "off again: the camera window closed, the status cleared, the menu and the button unchecked: " + State());

            if (camera is not { } device) return;

            // ---- on: the camera fills the screen under the show window, no lyrics ----
            Step("livecam on");
            Gf.MediaOutput.SaveCameraDevice(device.Path, device.Name);
            var started = Stopwatch.StartNew();
            bool stripShown = StripCamera() is { IsVisible: true } && !StripLit() && Field<CheckBox>(form, "_liveCameraButton") is { Visible: false };
            PressStripCamera(); // a082: the caption strip's camera switch
            bool playing = await Until(() => CaptureDevices.Ownership.HasLocalCapture && CaptureDevices.StatusText.Contains(device.Name) && !CaptureDevices.Lost, 8000);
            CamNote($"camera on: {started.ElapsedMilliseconds} ms");
            await Settle(2000);
            var player = Player();
            CamCheck(playing && player != null && Gf.ShowLiveCam && MenuChecked() && ButtonChecked() && stripShown && StripLit() && StatusBar().Contains(device.Name),
                $"the live camera turned on by its button on the caption strip's line (a082; shown and off before, the header's hidden: {stripShown}): the camera opened by its path, the status bar names it, the menu, the button and the switch checked: " + State());
            GalleryShot(form, "FrmMain-a082-strip", "a082: the live header's output buttons on the caption strip's line, the camera on");
            if (player == null) return;
            int zShow = ZIndex(show.Handle), zPlayer = ZIndex(player.Handle);
            CamCheck(Rect(player.Handle) == area && player.TopMost && zShow >= 0 && zShow < zPlayer,
                $"the camera window covers the congregation area {area} ({Rect(player.Handle)}), under the show window (z show {zShow}, camera {zPlayer})");

            // the picture keeps its aspect (the video window in the player, against the video's own aspect)
            var dshow = Field<DShowLib>(player, "DShowPlayer")!;
            var videoWindow = Field<IVideoWindow>(dshow, "videoWindow");
            var basicVideo = Field<IBasicVideo2>(dshow, "basicVideo2");
            Rectangle picture = Rectangle.Empty;
            if (videoWindow == null || basicVideo == null) CamCheck(false, "the camera's graph has a video window: " + State());
            else
            {
                videoWindow.GetWindowPosition(out int left, out int top, out int width, out int height);
                basicVideo.GetVideoSize(out int videoWidth, out int videoHeight);
                basicVideo.GetPreferredAspectRatio(out int aspectX, out int aspectY);
                // (measured: the position comes in screen pixels here; taken back to the player's own)
                var origin = dshow.PointToScreen(Point.Empty);
                (left, top) = (left - origin.X, top - origin.Y); // (a monitor left of the first one has negative places)
                picture = new Rectangle(left, top, width, height);
                double aspect = aspectX > 0 && aspectY > 0 ? (double)aspectX / aspectY : (double)videoWidth / Math.Max(1, videoHeight);
                double shown = (double)width / Math.Max(1, height);
                // (2 px: the player's area is one line short of its height, an old rule of SetDefaultSize)
                CamCheck(Math.Abs(shown - aspect) < 0.01 && (Math.Abs(width - dshow.Width) <= 2 || Math.Abs(height - dshow.Height) <= 2)
                        && Math.Abs(left - (dshow.Width - width) / 2) <= 1,
                    $"the picture keeps its aspect: video {videoWidth}x{videoHeight} (preferred {aspectX}:{aspectY}), shown {picture} in the player's {dshow.Size}, centred across");
            }
            using var camShot = ScreenShot(area, "livecam-on");
            if (awake && camShot != null && itemShot != null)
            {
                CamCheck(NearDiffer(itemShot, camShot, whole) > whole.Width * whole.Height / 10,
                    $"the screen is not the item any more ({NearDiffer(itemShot, camShot, whole)} pixels differ from it); a person checks the picture -livecam-on for no lyrics");
                // A blank camera picture (the OBS Virtual Camera with OBS not running) makes "no lyrics" checkable: one colour.
                if (OneColour(camShot)) CamCheck(true, "the camera's picture is blank and the screen one colour over it: no lyrics are drawn");
                if (picture.Width > 0 && picture.Width < area.Width - 4)
                {
                    var bar = new Rectangle(0, 0, picture.Left - 1, area.Height);
                    CamCheck(NotBlack(camShot, bar) == 0, $"the bars at the sides are black ({NotBlack(camShot, bar)} pixels of {bar} are not)");
                }
                else CamNote($"the picture fills the width ({picture}): no side bars on this camera");
            }

            // ---- the camera caption over the camera ----
            Step("livecam caption");
            session.AudienceEnabled = false; // a083: the destination "camera" off, Axicultuss's default: over the live camera it shows anyway
            onAirItem.PerformClick();
            bool captionUp = await Until(CaptionShown, 2000);
            await Settle(800);
            var window = form.CameraCaption;
            CamCheck(captionUp && window != null && session.PublicText.Length > 0, "a083: the caption is on air over the camera with \"카메라\" off: " + State());
            if (window != null && camShot != null && awake)
            {
                int zCaption = ZIndex(window.Handle);
                zShow = ZIndex(show.Handle);
                zPlayer = ZIndex(player.Handle);
                CamCheck(zCaption >= 0 && zCaption < zShow && zShow < zPlayer, $"z-order caption {zCaption} < show window {zShow} < camera {zPlayer}");
                var box = window.View.LowerThirdArea;
                var boxTop = box.PointToScreen(new Sw.Point(0, 0));
                var boxEnd = box.PointToScreen(new Sw.Point(box.ActualWidth, box.ActualHeight));
                var boxRect = Rectangle.Intersect(whole, Rectangle.FromLTRB((int)boxTop.X - area.X, (int)boxTop.Y - area.Y, (int)boxEnd.X - area.X, (int)boxEnd.Y - area.Y));
                int boxPixels = Math.Max(1, boxRect.Width * boxRect.Height);
                using var captionShot = ScreenShot(area, "livecam-caption");
                RenderCaption(window, "livecam-caption");
                int onDiffer = captionShot == null ? -1 : NearDiffer(camShot, captionShot, boxRect);
                onAirItem.PerformClick();
                await Until(() => !CaptionShown(), 1000);
                await Settle(600);
                using var captionOffShot = ScreenShot(area, "livecam-caption-off");
                int offDiffer = captionShot == null || captionOffShot == null ? -1 : NearDiffer(captionShot, captionOffShot, boxRect);
                // The caption's change is in its box and the picture's own change (noise, motion) is not: the box differs by 5% or
                // more of its pixels, and by at least four times the share that differs outside it.
                int wholePixels = whole.Width * whole.Height;
                double outside = captionShot == null ? 1 : (double)Math.Max(0, NearDiffer(camShot, captionShot, whole) - onDiffer) / Math.Max(1, wholePixels - boxPixels);
                double inside = (double)onDiffer / boxPixels, back = (double)offDiffer / boxPixels;
                CamCheck(inside >= 0.05 && back >= 0.05 && inside > 4 * outside,
                    $"task 1.2: the caption box {boxRect} is visible over the camera's picture ({onDiffer} of {boxPixels} pixels of the box differ from the camera alone, " +
                    $"{inside:P1} against {outside:P2} outside it; {offDiffer} differ once the caption is off again)");
            }
            else if (CaptionShown())
            {
                CamNote("the caption over the camera on the screen: NOT CHECKED (display asleep or no capture)");
                onAirItem.PerformClick();
                await Until(() => !CaptionShown(), 1000);
            }

            // ---- item changes keep the camera ----
            Step("livecam item change");
            var handle = player.Handle;
            commands.StepOutput(1);
            await Settle(1200);
            if (ids.Length > 1)
            {
                list.SelectedItems.Clear();
                list.Items[1].Selected = true;
                form.GetType().GetMethod("WorshipListIndexChanged", BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!.Invoke(form, null);
                form.CopyPreviewToOutput();
                await Settle(1500);
            }
            CamCheck(Gf.ShowLiveCam && Player() is { } same && same.Handle == handle && same.Visible && CaptureDevices.Ownership.HasLocalCapture && !CaptureDevices.Lost,
                $"a page turn and {(ids.Length > 1 ? "the next row" : "no next row (one row)")} sent: the same camera window plays on: " + State());
            using (var changedShot = ScreenShot(area, "livecam-item-change"))
                if (awake && changedShot != null && camShot != null && OneColour(camShot))
                    CamCheck(NearDiffer(camShot, changedShot, whole) == 0, $"after the item change the screen is still the blank camera, no lyrics ({NearDiffer(camShot, changedShot, whole)} pixels differ)");
                else if (awake && changedShot != null && camShot != null)
                    CamNote($"after the item change {NearDiffer(camShot, changedShot, whole)} of {whole.Width * whole.Height} pixels differ from the camera before it " +
                        "(the picture moves; a person checks -livecam-item-change for no lyrics)");

            // ---- black covers the camera ----
            Step("livecam black");
            black.PerformClick();
            await Settle(800);
            using (var blackShot = ScreenShot(area, "livecam-black"))
                CamCheck(Gf.Show.Black && (!awake || blackShot != null && NotBlack(blackShot, whole) == 0),
                    $"the black screen covers the camera ({(blackShot == null ? -1 : NotBlack(blackShot, whole))} pixels not black{(camShot != null && OneColour(camShot) ? "; NOT CHECKED against a picture: the camera gives one colour" : "")}): " + State());
            black.PerformClick();
            await Settle(800);

            // ---- off: the item comes back ----
            Step("livecam off");
            PressStripCamera(); // a082
            await Settle(1500);
            CamCheck(!Gf.ShowLiveCam && !PlayerShown() && !CaptureDevices.Ownership.HasLocalCapture && CaptureDevices.StatusText.Length == 0 && !MenuChecked() && !ButtonChecked() && !StripLit(),
                "off by its button on the caption strip's line: the camera closed and was let go, the status cleared, the menu, the button and the switch unchecked: " + State());
            SendRowOne();
            await Settle(1500);
            using (var backShot = ScreenShot(area, "livecam-off"))
                if (awake && backShot != null && itemShot != null)
                    CamCheck(Compare(itemShot, backShot).Differ == 0, $"row 1 sent again shows as before the camera: {Compare(itemShot, backShot).Differ} pixel(s) differ");

            // ---- OBS takes the camera: the live camera goes off (the caption tab's rule, as in Axicultus); it cannot start while OBS has it ----
            Step("livecam obs");
            form.SetLiveCamera(true);
            await Until(() => CaptureDevices.Ownership.HasLocalCapture, 8000);
            await Settle(1000);
            CaptureDevices.Ownership.ObsOwnsCamera = true;
            await Settle(1500);
            CamCheck(!CaptureDevices.Ownership.HasLocalCapture && !Gf.ShowLiveCam && !PlayerShown() && !MenuChecked() && !ButtonChecked(),
                "OBS camera mode turned on while the camera plays: the live camera goes off and lets the camera go: " + State());
            form.SetLiveCamera(true);
            await Settle(1500);
            CamCheck(!CaptureDevices.Ownership.HasLocalCapture && Gf.ShowLiveCam && CaptureDevices.StatusText.Contains("OBS") && StatusBar().Contains(CaptureDevices.StatusText),
                "the live camera turned on while OBS owns the camera: the camera is not opened and the status bar says why: " + State());
            CaptureDevices.Ownership.ObsOwnsCamera = false;
            CamCheck(await Until(() => CaptureDevices.Ownership.HasLocalCapture && !CaptureDevices.Lost, 6000),
                "OBS camera mode off again: the waiting live camera opens by itself: " + State());
            form.SetLiveCamera(false);
            await Settle(1000);

            // ---- the show ends with the camera on: its window goes, its switch stays on for the next show (a141, as Axicultus) ----
            Step("livecam show end");
            form.SetLiveCamera(true);
            await Until(() => CaptureDevices.Ownership.HasLocalCapture, 8000);
            await Settle(1000);
            goLive.Invoke(form, [false]);
            await Settle(1000);
            CamCheck(!Gf.Show.Running && Gf.ShowLiveCam && form.CameraWindow == null && !CaptureDevices.Ownership.HasLocalCapture && MenuChecked() && ButtonChecked() && CaptureDevices.StatusText.Length == 0,
                "the show stopped with the camera on: the camera is let go, its status cleared, the menu and the button still checked: " + State());
            goLive.Invoke(form, [true]);
            await Until(() => Gf.Show.Running && PlayerShown() && CaptureDevices.Ownership.HasLocalCapture, 10_000);
            await Settle(1000);
            CamCheck(Gf.Show.Running && Gf.ShowLiveCam && PlayerShown() && CaptureDevices.Ownership.HasLocalCapture, "the next show has it again: " + State());
            goLive.Invoke(form, [false]);
            await Settle(1000);
            form.SetLiveCamera(false);
            await Settle(500);
            CamCheck(!Gf.ShowLiveCam && !MenuChecked() && !ButtonChecked(), "its switch ends it, with no show too: " + State());

            // ---- a084: with no show the camera plays in its own window on the output monitor, Live off ----
            Step("livecam own window");
            bool LiveOff() => Field<CheckBox>(form, "cbGoLive")?.Checked == false;
            bool OwnWindow() => form.CameraWindow is { Visible: true } own && own.Bounds == Gf.OutputScreen.Bounds;
            form.SetLiveCamera(true);
            await Until(() => CaptureDevices.Ownership.HasLocalCapture, 8000);
            await Settle(1500);
            CamCheck(!Gf.Show.Running && LiveOff() && Gf.ShowLiveCam && OwnWindow() && ButtonChecked() && StripLit(),
                $"a084: the camera turned on with no show: its own window over the output monitor {Gf.OutputScreen.Bounds}, the show not started, Live off: " + State());
            using (ScreenShot(Gf.OutputScreen.Bounds, "livecam-own-window")) { }
            onAirItem.PerformClick();
            await Until(CaptionShown, 2000);
            await Settle(800);
            CamCheck(CaptionShown() && form.CameraCaption?.OwnerHandle == form.CameraWindow?.Handle && session.PublicText.Length > 0,
                "a084: the caption on air goes over the camera's own window: " + State());
            using (ScreenShot(Gf.OutputScreen.Bounds, "livecam-own-window-caption")) { }
            onAirItem.PerformClick();
            await Until(() => !CaptionShown(), 1000);
            form.SetLiveCamera(false);
            await Settle(1500);
            CamCheck(!Gf.ShowLiveCam && form.CameraWindow == null && !Gf.Show.Running && !CaptureDevices.Ownership.HasLocalCapture && !ButtonChecked(),
                "a084: and off: its window closed, the camera let go, still no show: " + State());

            // A show started while it is on takes it over (the show window's player).
            form.SetLiveCamera(true);
            await Until(() => CaptureDevices.Ownership.HasLocalCapture, 8000);
            await Settle(1000);
            goLive.Invoke(form, [true]);
            await Until(() => Gf.Show.Running && PlayerShown(), 10_000);
            await Settle(1500);
            CamCheck(Gf.Show.Running && Gf.ShowLiveCam && PlayerShown() && form.CameraWindow == null && CaptureDevices.Ownership.HasLocalCapture,
                "a084: Live started with the camera on: the show plays it, its own window closed: " + State());
            form.SetLiveCamera(false);
            await Settle(1500);
            CamCheck(Gf.Show.Running && !Gf.ShowLiveCam && !PlayerShown(), "a084: the camera off in the show: the show goes on with the live item: " + State());
            goLive.Invoke(form, [false]);
            await Settle(1000);
        }
        catch (Exception ex) { HarnessError("the livecam phase", ex); }
        finally
        {
            Step("livecam stop");
            try
            {
                if (Gf.ShowLiveCam) form.SetLiveCamera(false);
                CaptureDevices.Ownership.ObsOwnsCamera = false;
                if (Gf.Show.Running) goLive.Invoke(form, [false]);
            }
            catch (Exception ex) { HarnessError("stopping the camera and the show", ex); }
            showClock.Stop();
            try
            {
                if (session.Visible) session.SetVisible(false);
                session.AudienceEnabled = audienceBefore;
                Gf.MediaOutput.SaveCameraDevice(pathBefore, nameBefore);
            }
            catch (Exception ex) { HarnessError("restoring the caption and the camera setting", ex); }
            await Settle(500);
            CamCheck(!Gf.Show.Running && !Gf.ShowLiveCam && !CaptureDevices.Ownership.HasLocalCapture,
                $"END: the show is not running, the camera off and let go; the show was up {showClock.ElapsedMilliseconds} ms in all");
        }
    }
}
