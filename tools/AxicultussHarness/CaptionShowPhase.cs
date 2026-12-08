// The captionshow phase (a047 Phase 2b): the camera caption over the show window, with the show running. The show is
// started through the app's own go-live path (GoLive(true), what F12 and the Go Live button call) and ONLY on a worship
// list whose rows are all text (song, Bible, text file): no PowerPoint item is ever on it, so no slide show can start and
// nothing is pre-loaded into PowerPoint. Songs and a Bible passage go on air as the operator sends them (the songs list's
// and the Bible panel's preview, then the preview's "send to output"). Only a dual-monitor (modeless) show is run: a
// single-monitor show is modal and would block the driver, so the phase is skipped then. The show is stopped in a finally
// on every path, and the phase's last line says whether it still runs. No OS input: the app's handlers are called.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Captions;
using Axicultus.Util;
using Axicultus.Wpf.Captions;
using Sw = System.Windows;

namespace Harness;

internal static partial class Program
{
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtrW(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();

    // The copy's worship list with text rows only (a Bible passage): the show is started on it.
    private const string ShowList = "여름성경";
    private static IntPtr _cameraCaptionHandle; // (AfterShowClose: gone with the main form)

    private static void ShowCheck(bool pass, string what)
    {
        if (!pass) _failed++;
        Log("CAPTIONSHOW", (pass ? "PASS " : "FAIL ") + what);
    }

    private static void ShowNote(string what) => Log("CAPTIONSHOW", "NOTE " + what);

    private static string PicturePath(string name) =>
        Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-" + name + ".png");

    // What the screen shows on the area (a screen capture: blank or stale while the displays sleep).
    private static Bitmap? ScreenShot(Rectangle area, string name)
    {
        try
        {
            var shot = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb);
            using (var graphics = Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, Point.Empty, area.Size);
            string path = PicturePath(name + "-screen");
            shot.Save(path, ImageFormat.Png);
            Log("PICTURE", $"{path} (screen capture of the congregation area {area}{(OneColour(shot) ? "; ONE COLOUR: the display may be asleep, or the screen black" : "")})");
            return shot;
        }
        catch (Exception ex) { HarnessError("capturing the screen " + name, ex); return null; }
    }

    // How many pixels differ (in the region, else all over), and whether the first is one colour there.
    private static (int Differ, bool OneColour) Compare(Bitmap a, Bitmap b, Rectangle? region = null)
    {
        if (a.Size != b.Size) return (-1, false);
        var rect = new Rectangle(Point.Empty, a.Size);
        var within = region ?? rect;
        var da = a.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        var db = b.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var pa = new int[a.Width * a.Height];
            var pb = new int[pa.Length];
            Marshal.Copy(da.Scan0, pa, 0, pa.Length);
            Marshal.Copy(db.Scan0, pb, 0, pb.Length);
            int differ = 0, first = pa[within.Top * a.Width + within.Left];
            bool one = true;
            for (int y = within.Top; y < within.Bottom; y++)
                for (int i = y * a.Width + within.Left, end = i + within.Width; i < end; i++)
                {
                    if (pa[i] != pb[i]) differ++;
                    if (pa[i] != first) one = false;
                }
            return (differ, one);
        }
        finally
        {
            a.UnlockBits(da);
            b.UnlockBits(db);
        }
    }

    private static bool OneColour(Bitmap shot)
    {
        using var copy = new Bitmap(shot); // (the same bitmap cannot be locked twice)
        return Compare(shot, copy).OneColour;
    }
    // The caption window's content as WPF renders it (right while the displays sleep).
    private static void RenderCaption(CameraCaptionWindow window, string name)
    {
        try
        {
            var root = window.Root;
            var dpi = Sw.Media.VisualTreeHelper.GetDpi(root);
            var bitmap = new Sw.Media.Imaging.RenderTargetBitmap((int)(root.ActualWidth * dpi.DpiScaleX), (int)(root.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, Sw.Media.PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new Sw.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(Sw.Media.Imaging.BitmapFrame.Create(bitmap));
            string path = PicturePath(name + "-wpf");
            using (var file = File.Create(path)) encoder.Save(file);
            Log("PICTURE", $"{path} (WPF's own render of the caption window, {root.ActualWidth:0}x{root.ActualHeight:0} DIP, transparent around the caption)");
        }
        catch (Exception ex) { HarnessError("rendering the caption window " + name, ex); }
    }

    private static int ZIndex(IntPtr window)
    {
        int index = -1, at = 0;
        Axicultus.Interop.DesktopWindows.EnumWindows((w, _) => { if (w == window) index = at; at++; return index < 0; }, 0);
        return index;
    }

    private static async Task CaptionShowPhase(FrmMain form)
    {
        Step("captionshow");
        if (!await Until(() => form.CaptionTab != null, 15_000)) { ShowCheck(false, "the caption tab was made within 15 s"); return; }
        var output = DisplayInfo.ResolveLaunchDisplays().Output;
        if (!output.Enabled || !output.IsDual)
        {
            ShowNote($"SKIPPED: the copy's settings give no dual-monitor output ({output}): the show would be modal or not run at all, which the driver cannot drive. A person checks the single-monitor show.");
            return;
        }
        var list = Field<ListView>(form, "WorshipListItems")!;
        var sessions = Field<ComboBox>(form, "SessionList")!;
        var songs = Field<ListView>(form, "SongsList")!;
        var host = form.CaptionHost!;
        var session = Field<CaptionSession>(form, "_captionSession")!;
        var commands = (ICaptionCommands)form;
        var menu = Field<ToolStripItem[]>(form, "_captionMenu")!;
        var onAirItem = (ToolStripMenuItem)menu[2];
        var black = Field<ToolStripMenuItem>(form, "Menu_BlackScreen")!;
        var clear = Field<ToolStripMenuItem>(form, "Menu_ClearScreen")!;
        var goLive = typeof(FrmMain).GetMethod("GoLive", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(bool)])!;
        var timer = (System.Windows.Forms.Timer)typeof(WinFormsCaptionHost).GetField("_timer", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
        var dispatcher = Sw.Threading.Dispatcher.CurrentDispatcher;
        FrmLaunchShow ShowWindow() => Field<FrmLaunchShow>(form, "LiveShow")!;
        CameraCaptionWindow? Window() => form.CameraCaption;
        bool CaptionShown() => Window() is { } w && Native.IsWindowVisible(w.Handle);
        string Text(CameraCaptionWindow w) => (w.View.LowerThirdText.Text ?? "").Replace("⁠", "");
        Rectangle Rect(IntPtr window) { Axicultus.Interop.DesktopWindows.GetWindowRect(window, out var r); return r; }
        string State() => $"show={Gf.Show.Running} black={Gf.Show.Black} clear={Gf.Show.Clear} live='{Trim(Gf.LiveItem.Title, 30)}' [{Gf.LiveItem.Type}] " +
            $"{Gf.LiveItem.CurSlide}/{Gf.LiveItem.TotalSlides} output='{Trim(Gf.OutputItem.Title, 30)}' [{Gf.OutputItem.Type}] {Gf.OutputItem.CurSlide}/{Gf.OutputItem.TotalSlides} " +
            $"hostLive={host.Live.Current.State} hostText='{Trim(host.OutputText)}' onAir={session.Visible} camera={session.AudienceEnabled} public='{Trim(session.PublicText)}' " +
            $"window={(Window() is { } w ? $"{(Native.IsWindowVisible(w.Handle) ? "shown" : "hidden")} at {Rect(w.Handle)} text '{Trim(Text(w))}'" : "not made")}";
        double Drain()
        {
            var watch = Stopwatch.StartNew();
            dispatcher.Invoke(() => { }, Sw.Threading.DispatcherPriority.Background);
            Application.DoEvents();
            return watch.Elapsed.TotalMilliseconds;
        }
        // ms until done (or -1 past the limit)
        async Task<long> Within(Func<bool> done, int milliseconds)
        {
            var watch = Stopwatch.StartNew();
            while (!done())
            {
                if (watch.ElapsedMilliseconds > milliseconds) return -1;
                await Settle(20);
            }
            return watch.ElapsedMilliseconds;
        }

        bool cameraBefore = session.AudienceEnabled;
        int regionBefore = Gf.ListFormat.ShowLyrics;
        string[] regionItems = ["Def_ShowRegion1", "Def_ShowRegion2", "Def_ShowRegionBoth"];
        void Region(int mode) => form.GetType().GetMethod("Def_Region_DropDownItemClicked", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(form, [Field<ToolStripDropDownButton>(form, "Def_Region"), new ToolStripItemClickedEventArgs(Field<ToolStripMenuItem>(form, regionItems[mode]))]);
        var showClock = new Stopwatch();
        try
        {
            // ---- the list: text rows only ----
            Step("captionshow list");
            if (!sessions.Items.Cast<object>().Any(item => item?.ToString() == ShowList)) { ShowCheck(false, $"the copy has the text-only worship list '{ShowList}'"); return; }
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
                ShowCheck(false, $"the worship list '{Gf.OpenLists.WorshipList}' has text rows only (song, Bible, text file): {string.Join(" | ", ids)}; the show is not started");
                return;
            }
            ShowNote($"worship list '{Gf.OpenLists.WorshipList}': {string.Join(" | ", ids)}");
            list.SelectedItems.Clear();
            list.Items[0].Selected = true;
            form.GetType().GetMethod("WorshipListIndexChanged", BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!.Invoke(form, null);
            form.CopyPreviewToOutput();
            await Settle(1000);
            if (session.Visible) session.SetVisible(false);
            // The copy has no saved caption style (it came from the real profile, which has none): the "camera" destination starts off (2i.1).
            bool styleSaved = File.Exists(Path.Combine(host.StorageFolder, "caption-style.json"));
            ShowCheck(form.CaptionTab!.ToCamera.Visibility == Sw.Visibility.Visible && form.CaptionTab.ToCamera.IsChecked == false && !cameraBefore,
                $"the destination \"카메라\" is offered in the caption tab and starts off with no caption style saved before this run (saved now: {styleSaved})");
            session.AudienceEnabled = true; // the "camera" destination on, as its check box does (it is bound to it)
            await Settle(300);
            ShowCheck(form.CaptionTab.ToCamera.IsChecked == true, "\"카메라\" turned on");

            // ---- go live (dual monitor: modeless) ----
            Step("captionshow go live");
            var started = Stopwatch.StartNew();
            showClock.Start();
            goLive.Invoke(form, [true]);
            bool up = await Until(() => Gf.Show.Running && ShowWindow() is { Visible: true, IsHandleCreated: true }, 10_000);
            Log("CAPTIONSHOW", $"NOTE go live: {started.ElapsedMilliseconds} ms, show window {(up ? Rect(ShowWindow().Handle).ToString() : "not up")}, LS area {Gf.OutputScreen.Bounds.Left},{Gf.OutputScreen.Bounds.Top} {Gf.OutputScreen.Bounds.Width}x{Gf.OutputScreen.Bounds.Height}");
            if (!up) { ShowCheck(false, "the show started within 10 s: " + State()); return; }
            await Settle(1500);
            var show = ShowWindow();
            var area = Gf.OutputScreen.Bounds;
            ShowCheck(Rect(show.Handle) == area, $"the show window covers the congregation area {area}: {Rect(show.Handle)}");

            // ---- a song, sent as the operator sends it (songs list -> preview -> send to output) ----
            Step("captionshow song");
            var songsIndexChanged = form.GetType().GetMethod("SongsListIndexChanged", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(int)])!;
            int song = -1;
            string songId = "";
            for (int i = 0; i < Math.Min(songs.Items.Count, 40) && song < 0; i++)
            {
                songs.SelectedItems.Clear();
                songs.Items[i].Selected = true;
                songsIndexChanged.Invoke(form, [1]);
                if (Gf.PreviewItem.Type == "D" && Gf.PreviewItem.TotalSlides >= 3) (song, songId) = (i, Gf.PreviewItem.ItemID);
            }
            if (song < 0) { ShowCheck(false, $"a song of three pages or more in the first {Math.Min(songs.Items.Count, 40)} of the songs list"); return; }
            form.CopyPreviewToOutput();
            bool onSong = await Until(() => Gf.LiveItem.Type == "D" && Gf.LiveItem.ItemID == Gf.PreviewItem.ItemID && host.OutputText.Length > 0, 5000);
            await Settle(1500);
            ShowCheck(onSong, "the song sent to output is on the congregation screen: " + State());
            using var offBefore = ScreenShot(area, "off-before");
            if (Window() != null) ShowNote("a caption window was made before this capture: it is not a capture without any caption window");
            // The screen captures can judge only while the displays are awake (asleep, a capture is one colour).
            bool awake = offBefore != null && !OneColour(offBefore);
            if (!awake) ShowNote("the congregation capture is ONE COLOUR: the display may be asleep; the screen-capture checks below are NOT CHECKED");

            // ---- F6: on air ----
            Step("captionshow F6 on");
            IntPtr foreground = GetForegroundWindow(), focus = GetFocus();
            var active = Form.ActiveForm;
            IntPtr aboveShow = GetWindow(show.Handle, 3); // GW_HWNDPREV: the window directly above the show window before the caption is first shown
            onAirItem.PerformClick(); // (the menu item's handler, not the key)
            long shownMs = await Within(CaptionShown, 1000);
            await Settle(800);
            var window = Window();
            ShowCheck(shownMs >= 0 && window != null && session.PublicText == host.OutputText && Text(window).Length > 0 && Text(window) == session.PublicText,
                $"F6's handler while the show runs: the caption window is shown within {shownMs} ms over the congregation screen with the output's text: " + State());
            if (window == null) return;
            _cameraCaptionHandle = window.Handle;
            ShowCheck(Rect(window.Handle) == Rect(show.Handle) && Rect(window.Handle) == area,
                $"its bounds are the show window's congregation area: caption {Rect(window.Handle)}, show window {Rect(show.Handle)}, area {area}");
            ShowCheck(GetForegroundWindow() == foreground && GetFocus() == focus && Form.ActiveForm == active && GetForegroundWindow() != window.Handle,
                $"the keyboard focus and the foreground window are as before it appeared: foreground {foreground}->{GetForegroundWindow()}, focus {focus}->{GetFocus()}, " +
                $"active form {active?.Name}->{Form.ActiveForm?.Name}, caption {window.Handle}");
            IntPtr aboveCaption = GetWindow(window.Handle, 3), belowCaption = GetWindow(window.Handle, 2); // GW_HWNDPREV, GW_HWNDNEXT
            ShowCheck(belowCaption == show.Handle && aboveCaption == aboveShow,
                $"the first reveal put the caption directly above the show window and left the show window where it was (above the caption {aboveCaption}, " +
                $"above the show window before {aboveShow}; below the caption {belowCaption} = show window {show.Handle})");
            long style = GetWindowLongPtrW(window.Handle, -20).ToInt64();
            IntPtr owner = GetWindow(window.Handle, 4); // GW_OWNER
            ShowCheck((style & 0x08000000) != 0 && (style & 0x20) != 0 && (style & 0x80) != 0 && (style & 0x08) != 0 && (style & 0x40000) == 0 && owner == show.Handle,
                $"never active, mouse through, not in the taskbar or Alt+Tab, owned by the show window: ex style 0x{style:X} (NOACTIVATE {(style & 0x08000000) != 0}, " +
                $"TRANSPARENT {(style & 0x20) != 0}, TOOLWINDOW {(style & 0x80) != 0}, TOPMOST {(style & 0x08) != 0}, APPWINDOW {(style & 0x40000) != 0}), owner {owner} = show window {show.Handle}");
            int zCaption = ZIndex(window.Handle), zShow = ZIndex(show.Handle);
            ShowCheck(zCaption >= 0 && zCaption < zShow, $"above the show window in the z-order (top-level order: caption {zCaption}, show window {zShow})");
            var box = window.View.LowerThirdArea;
            var inside = box.PointToScreen(new Sw.Point(box.ActualWidth / 2, box.ActualHeight / 2));
            var point = new Point((int)inside.X, (int)inside.Y);
            IntPtr under = WindowFromPoint(point);
            ShowCheck(under != IntPtr.Zero && GetAncestor(under, 2) == show.Handle,
                $"a click in the middle of the caption box {point} reaches the show window under it (WindowFromPoint: {under} '{Native.ClassOf(under)}', its top window {GetAncestor(under, 2)}; no click injected)");
            using var onShot = ScreenShot(area, "on");
            RenderCaption(window, "on");
            // the caption box on the screen, in the capture's pixels
            var boxTop = box.PointToScreen(new Sw.Point(0, 0));
            var boxEnd = box.PointToScreen(new Sw.Point(box.ActualWidth, box.ActualHeight));
            var boxRect = Rectangle.Intersect(new Rectangle(0, 0, area.Width, area.Height),
                Rectangle.FromLTRB((int)boxTop.X - area.X, (int)boxTop.Y - area.Y, (int)boxEnd.X - area.X, (int)boxEnd.Y - area.Y));
            int boxPixels = Math.Max(1, boxRect.Width * boxRect.Height);
            int BoxDiffer(Bitmap a, Bitmap b) => Compare(a, b, boxRect).Differ;
            ShowCheck(!awake || onShot != null && offBefore != null && BoxDiffer(offBefore, onShot) > boxPixels / 5,
                awake ? $"on the screen the caption box {boxRect} is drawn over the show ({(onShot == null || offBefore == null ? -1 : BoxDiffer(offBefore, onShot))} of {boxPixels} pixels differ from the capture without it)"
                    : "on the screen: NOT CHECKED (display asleep)");
            // Hidden: the screen's caption box is not the caption any more; back: it is the same caption again.
            async Task ScreenGone(string name, Bitmap? same = null)
            {
                await Settle(400);
                using var shot = ScreenShot(area, name);
                if (!awake || shot == null || onShot == null) { ShowNote($"{name} on the screen: NOT CHECKED (display asleep or no capture)"); return; }
                int differ = BoxDiffer(onShot, shot);
                int whole = same == null ? 0 : Compare(same, shot).Differ;
                ShowCheck(differ > boxPixels / 5 && whole == 0,
                    $"{name} on the screen (capture): the caption is gone ({differ} of {boxPixels} pixels of its box differ from the shown caption" +
                    (same == null ? ")" : $"; the whole area against the capture without any caption window: {whole} pixels differ)"));
            }
            async Task ScreenBack(string name)
            {
                await Settle(400);
                using var shot = ScreenShot(area, name);
                if (!awake || shot == null || onShot == null) { ShowNote($"{name} on the screen: NOT CHECKED (display asleep or no capture)"); return; }
                int differ = BoxDiffer(onShot, shot);
                ShowCheck(differ <= boxPixels / 100, $"{name} on the screen (capture): the same caption is back ({differ} of {boxPixels} pixels of its box differ from the first)");
            }

            // ---- black (F9) and back ----
            Step("captionshow black");
            black.PerformClick(); // (Menu_BlackScreen's handler: LiveBlack)
            long hidMs = await Within(() => !CaptionShown(), 1000);
            ShowCheck(Gf.Show.Black && hidMs >= 0 && session.PublicText.Length == 0, $"the black screen (F9's handler): the caption window hides within {hidMs} ms, nothing published: " + State());
            await ScreenGone("black");
            black.PerformClick();
            long backMs = await Within(CaptionShown, 1000);
            ShowCheck(!Gf.Show.Black && backMs >= 0 && Text(window) == host.OutputText, $"black off again: the caption is back within {backMs} ms with the output's text: " + State());
            await ScreenBack("black-off");

            // ---- clear (F3) and back ----
            Step("captionshow clear");
            clear.PerformClick();
            hidMs = await Within(() => !CaptionShown(), 1000);
            ShowCheck(Gf.Show.Clear && hidMs >= 0 && session.PublicText.Length == 0, $"the text cleared (F3's handler): the caption window hides within {hidMs} ms (the clear is Hidden, design 4): " + State());
            await ScreenGone("clear");
            clear.PerformClick();
            backMs = await Within(CaptionShown, 1000);
            ShowCheck(!Gf.Show.Clear && backMs >= 0 && Text(window) == host.OutputText, $"clear off again: the caption is back within {backMs} ms: " + State());
            await ScreenBack("clear-off");

            // ---- the "camera" destination off and on (OBS keeps the caption) ----
            Step("captionshow camera");
            session.AudienceEnabled = false;
            hidMs = await Within(() => !CaptionShown(), 1000);
            ShowCheck(hidMs >= 0 && session.ForObs.Text.Length > 0, $"\"카메라\" off: the caption window hides within {hidMs} ms, OBS keeps '{Trim(session.ForObs.Text)}': " + State());
            await ScreenGone("camera-off", offBefore);
            session.AudienceEnabled = true;
            backMs = await Within(CaptionShown, 1000);
            ShowCheck(backMs >= 0, $"\"카메라\" on again: the caption is back within {backMs} ms: " + State());
            await ScreenBack("camera-on");

            // ---- no old caption when shown again (design 2i.2): off air, the page turned, on air: the screen right after ----
            Step("captionshow reveal");
            {
                string first = host.OutputText;
                onAirItem.PerformClick(); // off air
                await Within(() => !CaptionShown(), 1000);
                commands.StepOutput(1); // page 2, off air
                await Until(() => host.OutputText != first && host.OutputText.Length > 0, 2000);
                await Settle(400);
                string second = host.OutputText;
                onAirItem.PerformClick(); // on air: the window is shown in this call
                DwmFlush();
                DwmFlush();
                using var instant = ScreenShot(area, "reveal-instant"); // (no message handled since the reveal)
                await Settle(800);
                using var settled = ScreenShot(area, "reveal-settled");
                ShowCheck(CaptionShown() && Text(window) == second && session.PublicText == second && second != first,
                    $"on air again on page 2: the caption window shows page 2's text '{Trim(second)}': " + State());
                if (!awake || instant == null || settled == null || onShot == null) ShowNote("the screen right after the reveal: NOT CHECKED (display asleep or no capture)");
                else
                {
                    ShowCheck(BoxDiffer(onShot, instant) > boxPixels / 5,
                        $"right after the reveal (two DwmFlush, nothing handled) the screen does not show the caption it had before it was hidden: " +
                        $"{BoxDiffer(onShot, instant)} of {boxPixels} pixels of the box differ from page 1's caption");
                    ShowCheck(BoxDiffer(onShot, settled) > boxPixels / 50 && BoxDiffer(offBefore!, settled) > boxPixels / 5,
                        $"then the screen shows the new caption: {BoxDiffer(onShot, settled)} pixels differ from page 1's caption, {BoxDiffer(offBefore!, settled)} from no caption");
                }
                commands.StepOutput(-1); // page 1 again
                await Settle(800);
            }

            // ---- a pick while the show runs (the caption tab shown) is not sent; the re-check right before a send ----
            Step("captionshow pick");
            form.ShowCaptionTab(true);
            await Settle(800);
            {
                string outputBefore = Gf.OutputItem.Type + Gf.OutputItem.ItemID, liveBefore = Gf.LiveItem.Type + Gf.LiveItem.ItemID, textBefore = session.PublicText;
                list.SelectedItems.Clear();
                list.Items[0].Selected = true;
                list.Items[0].Focused = true;
                var bounds = list.Items[0].Bounds;
                typeof(Control).GetMethod("OnMouseUp", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .Invoke(list, [new MouseEventArgs(MouseButtons.Left, 1, bounds.X + 4, bounds.Y + 2, 0)]);
                await Settle(SystemInformation.DoubleClickTime + 1200);
                ShowCheck(host.Picked?.Id == ids[0] && Gf.OutputItem.Type + Gf.OutputItem.ItemID == outputBefore && Gf.LiveItem.Type + Gf.LiveItem.ItemID == liveBefore
                        && session.PublicText == textBefore && Text(window) == textBefore,
                    $"a pick of row 1 ({ids[0]}) while the show runs is not sent: output '{outputBefore}', live '{liveBefore}', caption '{Trim(textBefore)}' kept; picked {host.Picked?.Id}: " + State());
                string? refused = null;
                try { commands.SendPickedToOutput(); }
                catch (InvalidOperationException ex) { refused = ex.Message; }
                ShowCheck(refused != null && refused.Contains("show", StringComparison.OrdinalIgnoreCase) && Gf.OutputItem.Type + Gf.OutputItem.ItemID == outputBefore,
                    $"the re-check right before a send (2g.6, the send called directly while the show runs) refuses it: '{refused}'; output '{Gf.OutputItem.Type}{Gf.OutputItem.ItemID}'");
            }
            form.ShowCaptionTab(false);
            await Settle(800);

            // ---- the region display changed while the show runs ----
            Step("captionshow regions");
            foreach (int mode in new[] { 0, 1, 2 })
            {
                Region(mode);
                await Settle(1200);
                int slide = Gf.LiveItem.CurSlide;
                string one = Gf.GetSlideContents(Gf.LiveItem, slide, 0, form.Font, false), two = Gf.GetSlideContents(Gf.LiveItem, slide, 1, form.Font, false);
                string expected = mode == 0 ? one : mode == 1 ? two : one + two;
                bool followed = Squeeze(host.OutputText) == Squeeze(expected) && session.PublicText == host.OutputText
                    && (host.OutputText.Length == 0 ? !CaptionShown() : CaptionShown() && Text(window) == host.OutputText);
                ShowCheck(Gf.ListFormat.ShowLyrics == mode && followed,
                    $"region display {mode} while the show runs: the caption is the screen's region text (region 1 '{Trim(one, 20)}', region 2 '{Trim(two, 20)}'; an empty region hides it): " + State());
            }
            if (Gf.ListFormat.ShowLyrics != regionBefore) Region(Math.Clamp(regionBefore, 0, 2));
            await Settle(1000);

            // ---- the page-turn cost on the longest Bible passage of the copy, while the show runs ----
            Step("captionshow turn cost");
            {
                string passage = "0;개역개정-20131025.db;;48;2;11;2;21;", title = "갈라디아서 2:11-21 (개역개정)";
                var parameters = new object[] { passage, title };
                form.GetType().GetMethod("HB_SelectedPassagesChanged", BindingFlags.Instance | BindingFlags.NonPublic, [typeof(string), typeof(string).MakeByRefType()])!
                    .Invoke(form, parameters);
                form.CopyPreviewToOutput();
                bool onBible = await Until(() => Gf.LiveItem.Type == "B" && Gf.LiveItem.TotalSlides >= 5 && host.OutputText.Length > 0, 6000);
                await Settle(1500);
                ShowCheck(onBible && CaptionShown() && Text(window) == host.OutputText && Regex.IsMatch(host.OutputText, @"^(\d+:)?\d+ \S", RegexOptions.Multiline),
                    $"the Bible passage '{title}' sent from the Bible panel is on the screen and its caption over it ({Gf.LiveItem.TotalSlides} pages): " + State());
                if (onBible)
                {
                    int direction = 1;
                    async Task<(double[] App, double[] Caption)> Turns(string what)
                    {
                        var app = new List<double>();
                        var caption = new List<double>();
                        var lines = new List<string>();
                        bool kept = true;
                        for (int i = 0; i < 20; i++)
                        {
                            int total = Gf.OutputItem.TotalSlides, at = Gf.OutputItem.CurSlide;
                            if (at >= total && direction > 0 || at <= 1 && direction < 0) direction = -direction;
                            timer.Stop();
                            try
                            {
                                var watch = Stopwatch.StartNew();
                                commands.StepOutput(direction);
                                double turn = watch.Elapsed.TotalMilliseconds, appQueued = Drain();
                                app.Add(turn + appQueued);
                                watch.Restart();
                                host.Poll();
                                double poll = watch.Elapsed.TotalMilliseconds, queued = Drain();
                                caption.Add(poll + queued);
                                lines.Add($"{Gf.LiveItem.CurSlide}: app {turn:0.0}+{appQueued:0.0} caption {poll:0.0}+{queued:0.0}");
                                if (session.Visible && session.AudienceEnabled && CaptionShown() && Text(window) != host.OutputText) kept = false;
                            }
                            finally { timer.Start(); }
                            await Settle(250);
                        }
                        Log("CAPTIONSHOW", $"TURNCOST Bible ({Gf.LiveItem.TotalSlides} pages) | {what} | app turn ms avg {app.Average():0.0} max {app.Max():0.0} | " +
                            $"caption work ms avg {caption.Average():0.0} max {caption.Max():0.0} | per turn: {string.Join("; ", lines)}");
                        if (!kept) ShowCheck(false, $"{what}: the caption window kept the page on every turn");
                        return ([.. app], [.. caption]);
                    }
                    var shownCost = await Turns("show running, caption on air over the show window (\"카메라\" on)");
                    ShowCheck(CaptionShown() && Text(window) == host.OutputText && host.OutputText.Length > 0,
                        $"after the turns the caption window shows the page on the screen ({Gf.LiveItem.CurSlide}/{Gf.LiveItem.TotalSlides}): " + State());
                    onAirItem.PerformClick(); // off air
                    await Settle(600);
                    var hiddenCost = await Turns("show running, caption off air (window hidden)");
                    ShowNote($"turn cost while the show runs: caption work avg {shownCost.Caption.Average():0.0} ms (max {shownCost.Caption.Max():0.0}) with the caption on the screen, " +
                        $"{hiddenCost.Caption.Average():0.0} ms (max {hiddenCost.Caption.Max():0.0}) off air; the app's own turn avg {shownCost.App.Average():0.0} / {hiddenCost.App.Average():0.0} ms");
                    ShowCheck(hiddenCost.Caption.Average() <= HiddenAverageLimit && hiddenCost.Caption.Max() <= HiddenMaxLimit,
                        $"off air, the captions' work on a turn while the show runs is negligible (avg {hiddenCost.Caption.Average():0.0} <= {HiddenAverageLimit}, max {hiddenCost.Caption.Max():0.0} <= {HiddenMaxLimit})");
                    onAirItem.PerformClick(); // on air again for the off-air comparison below
                    await Settle(800);
                }
            }

            // ---- F6 off: hidden, and the screen as without any caption window ----
            Step("captionshow F6 off");
            // the screen as it was for the first capture: the same song, its first page
            if (!(Gf.LiveItem.Type == "D" && Gf.LiveItem.ItemID == songId && Gf.LiveItem.CurSlide == 1))
            {
                songs.SelectedItems.Clear();
                songs.Items[song].Selected = true;
                songsIndexChanged.Invoke(form, [1]);
                form.CopyPreviewToOutput();
                await Until(() => Gf.LiveItem.Type == "D", 5000);
            }
            await Settle(800);
            if (!session.Visible) onAirItem.PerformClick();
            await Settle(800);
            onAirItem.PerformClick();
            hidMs = await Within(() => !CaptionShown(), 1000);
            await Settle(1500);
            ShowCheck(!session.Visible && hidMs >= 0 && Window() != null, $"F6's handler again: off air, the caption window hidden within {hidMs} ms (kept, not destroyed): " + State());
            using (var offAfter = ScreenShot(area, "off-after"))
            {
                if (!awake || offBefore == null || offAfter == null || OneColour(offAfter))
                    ShowNote("with the caption off, the screen against the capture without any caption window: NOT CHECKED (display asleep, a one-colour capture, or no capture)");
                else
                {
                    int differ = Compare(offBefore, offAfter).Differ;
                    ShowCheck(differ == 0 && Gf.LiveItem.CurSlide == 1,
                        $"with the caption off the congregation screen is the same as before any caption window was made: {differ} pixel(s) differ (page {Gf.LiveItem.CurSlide})");
                }
            }

            // ---- the show ends with the caption on the screen: it goes at once, before the show's clean-up (2i.3) ----
            Step("captionshow show end");
            onAirItem.PerformClick(); // on air again
            if (await Within(CaptionShown, 1000) < 0) ShowCheck(false, "on air again before the show end: " + State());
            else
            {
                await Settle(800);
                var goLiveBox = Field<CheckBox>(form, "cbGoLive")!;
                bool? atUncheck = null, atShowHidden = null;
                EventHandler unchecked_ = (_, _) => { if (!goLiveBox.Checked) atUncheck ??= CaptionShown(); };
                EventHandler hidden = (_, _) => { if (!show.Visible) atShowHidden ??= CaptionShown(); };
                goLiveBox.CheckedChanged += unchecked_; // (after the app's own: it runs first)
                show.VisibleChanged += hidden;
                var stopping = Stopwatch.StartNew();
                try { goLive.Invoke(form, [false]); }
                finally
                {
                    goLiveBox.CheckedChanged -= unchecked_;
                    show.VisibleChanged -= hidden;
                }
                bool rightAfter = CaptionShown();
                ShowCheck(atUncheck == false && atShowHidden == false && !rightAfter && !Gf.Show.Running && !show.Visible,
                    $"the show stopped (GoLive(false), the Stop path, {stopping.ElapsedMilliseconds} ms): the caption window was hidden already when the Go Live box was " +
                    $"unchecked (before the show's clean-up: shown {atUncheck}), when the show window hid (shown {atShowHidden}), and right after (shown {rightAfter}): " + State());
            }        }
        catch (Exception ex) { HarnessError("the captionshow phase", ex); }
        finally
        {
            // ---- the end of the show, on every path ----
            Step("captionshow stop");
            try
            {
                if (Gf.Show.Running)
                {
                    var stopping = Stopwatch.StartNew();
                    goLive.Invoke(form, [false]);
                    long goneMs = await Within(() => !CaptionShown(), 2000);
                    ShowCheck(!Gf.Show.Running && goneMs >= 0 && !ShowWindow().Visible,
                        $"the show stopped (GoLive(false), the Stop path) in {stopping.ElapsedMilliseconds} ms; the caption window hidden within {goneMs} ms: " + State());
                }
            }
            catch (Exception ex) { HarnessError("stopping the show", ex); }
            showClock.Stop();
            try
            {
                if (session.Visible) session.SetVisible(false);
                session.AudienceEnabled = cameraBefore;
                if (Gf.ListFormat.ShowLyrics != regionBefore) Region(Math.Clamp(regionBefore, 0, 2));
            }
            catch (Exception ex) { HarnessError("restoring the caption and region", ex); }
            await Settle(500);
            ShowCheck(!Gf.Show.Running && !CaptionShown(), $"END: the show is not running ({Gf.Show.Running}), no caption window shown; the show was up {showClock.ElapsedMilliseconds} ms in all");
        }
    }

    // After the main form closed: the caption window went with it.
    private static void AfterShowClose(FrmMain form)
    {
        Step("captionshow after close");
        if (_cameraCaptionHandle == IntPtr.Zero) { ShowNote("no caption window was made: nothing to check after close"); return; }
        ShowCheck(!IsWindow(_cameraCaptionHandle) && form.CameraCaption == null,
            $"the caption window is gone with the main form (window {_cameraCaptionHandle} exists {IsWindow(_cameraCaptionHandle)})");
    }
}
