// The ATEM camera row's checks in the captiontab phase (a052 Phase 2 review: H1 the keyboard after a click on a camera,
// H2 the settings window, H3 the row's width). ATEM is not used in the copy: no connection exists, so a camera cannot send
// anything; the settings window is closed with Cancel (OK is never pressed, nothing is saved).
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Atem;
using Axicultus.Captions;
using Sw = System.Windows;
using SwInput = System.Windows.Input;

namespace Harness;

internal static partial class Program
{
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [DllImport("user32.dll")] private static extern IntPtr GetParent(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(IntPtr window, ref POINT point);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    private static IntPtr MakeLong(int low, int high) => (IntPtr)((high << 16) | (low & 0xFFFF));

    // A left click's messages as Windows gives them for a real one, sent (a posted click is dropped by the InputFilter) to
    // the WPF window under the element: the mouse activation, the parent notifications up to the top-level window, the
    // button down and up at the element's centre.
    private static void ClickWithMessages(Sw.FrameworkElement element)
    {
        var source = (Sw.Interop.HwndSource)Sw.PresentationSource.FromVisual(element)!;
        var centre = element.PointToScreen(new Sw.Point(element.ActualWidth / 2, element.ActualHeight / 2));
        var screen = new POINT { X = (int)centre.X, Y = (int)centre.Y };
        IntPtr window = source.Handle, top = GetAncestor(window, 2);
        SendMessage(window, 0x0021, top, MakeLong(1, 0x0201)); // WM_MOUSEACTIVATE (HTCLIENT, WM_LBUTTONDOWN)
        for (IntPtr child = window; child != top && GetParent(child) is var parent && parent != IntPtr.Zero; child = parent)
        {
            var at = screen;
            ScreenToClient(parent, ref at);
            SendMessage(parent, 0x0210, MakeLong(0x0201, 0), MakeLong(at.X, at.Y)); // WM_PARENTNOTIFY
        }
        var client = screen;
        ScreenToClient(window, ref client);
        SendMessage(window, 0x0201, 1, MakeLong(client.X, client.Y)); // WM_LBUTTONDOWN (MK_LBUTTON)
        SendMessage(window, 0x0202, 0, MakeLong(client.X, client.Y)); // WM_LBUTTONUP
    }

    // A WPF element as WPF draws it, next to the log.
    private static void PictureWpf(Sw.FrameworkElement element, string name)
    {
        try
        {
            var dpi = Sw.Media.VisualTreeHelper.GetDpi(element);
            var bitmap = new Sw.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(element.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(element.ActualHeight * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, Sw.Media.PixelFormats.Pbgra32);
            bitmap.Render(element);
            var encoder = new Sw.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(Sw.Media.Imaging.BitmapFrame.Create(bitmap));
            string path = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-" + name + ".png");
            using (var file = File.Create(path)) encoder.Save(file);
            Log("PICTURE", $"{path} ({element.ActualWidth:0.#}x{element.ActualHeight:0.#} DIP)");
        }
        catch (Exception ex) { HarnessError("saving the picture " + name, ex); }
    }

    // A top-level window as the screen shows it (PrintWindow with the full content).
    private static void PictureWindow(IntPtr window, string name)
    {
        try
        {
            Axicultus.Interop.DesktopWindows.GetWindowRect(window, out var bounds);
            using var bitmap = new Bitmap(bounds.Width, bounds.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                IntPtr dc = graphics.GetHdc();
                try { PrintWindow(window, dc, 2); }
                finally { graphics.ReleaseHdc(dc); }
            }
            string path = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-" + name + ".png");
            bitmap.Save(path, ImageFormat.Png);
            Log("PICTURE", $"{path} ({bounds.Width}x{bounds.Height} at {bounds.Location})");
        }
        catch (Exception ex) { HarnessError("saving the picture " + name, ex); }
    }

    private static async Task AtemKeyboardChecks(FrmMain form, ListView list, AtemCameraRow row)
    {
        var lyrics = Field<ScrollableControl>(form, "flowLayoutOutputLyrics")!;
        var quickFind = Field<ToolStripComboBox>(form, "Main_QuickFind")!;
        string Output() => $"{Gf.OutputItem.Type}{Gf.OutputItem.ItemID} slide {Gf.OutputItem.CurSlide} scroll {lyrics.VerticalScroll.Value}";
        Sw.Controls.Button Button(string name) => Field<Sw.Controls.Button>(row, name)!;

        // H1: a click on a camera leaves the keyboard where it was, and the live output and its scroll as they were.
        Stage("captiontab atem keyboard");
        foreach (var (keyboard, where) in new (Control, string)[] { (list, "the worship list"), (quickFind.Control, "the search box") })
        {
            keyboard.Focus();
            await Settle(300);
            IntPtr before = GetFocus();
            bool had = keyboard.ContainsFocus;
            string output = Output();
            ClickWithMessages(Button("Camera2"));
            await Settle(600);
            IntPtr after = GetFocus();
            Check(had && after == before && keyboard.ContainsFocus && Output() == output && form.ActiveControl != Field<Control>(form, "_atemHost"),
                $"a click on a camera with the keyboard in {where} leaves it there (focus {before} {Native.ClassOf(before)} -> {after} {Native.ClassOf(after)}, " +
                $"active control {form.ActiveControl?.Name}) and the live output as it was ({output} -> {Output()})");
        }

        // H2: the settings window, from its button.
        Stage("captiontab atem settings");
        // The operator works in this app (the focus return on Cancel is Windows activating the owner, which needs the
        // foreground): another app holding the foreground made the Cancel check fail without a fault of the app.
        bool foreground = Native.BringToForeground(form.Handle);
        Log("CAPTIONTAB", $"NOTE the main form is {(foreground ? "" : "NOT ")}the foreground window for the settings window checks");
        list.Focus();
        await Settle(300);
        var atem = Field<AtemCameraSwitch>(form, "_atem")!;
        ((Sw.Automation.Provider.IInvokeProvider)new Sw.Automation.Peers.ButtonAutomationPeer(Button("SettingsButton"))).Invoke();
        if (!await Until(() => atem.SettingsWindow is { IsVisible: true }, 5000)) { Check(false, "the ATEM settings window opens from its button"); return; }
        var settings = atem.SettingsWindow!;
        var helper = new Sw.Interop.WindowInteropHelper(settings);
        await Settle(500);
        Check(helper.Owner == form.Handle && Screen.FromHandle(helper.Handle).DeviceName == Screen.FromControl(form).DeviceName,
            $"the ATEM settings window opens from its button, owned by the main form ({helper.Owner} / {form.Handle}), on its screen " +
            $"({Screen.FromHandle(helper.Handle).DeviceName}, main form {Screen.FromControl(form).DeviceName}, show screen {Gf.OutputScreen.Bounds.Left},{Gf.OutputScreen.Bounds.Top} {Gf.OutputScreen.Bounds.Width}x{Gf.OutputScreen.Bounds.Height})");
        PictureWindow(helper.Handle, "atem-settings");

        // The settings window active, its keys are its own: in the address box (digits typed, arrows not the hook's) and on a
        // choice (where an arrow moves the choice), the arrow hook leaves the live output alone (InAtemSettings).
        var router = Field<GlobalShortcutRouter>(form, "_globalShortcuts")!;
        var box = Field<Sw.Controls.TextBox>(settings, "AddressBox")!;
        var choice = Field<Sw.Controls.RadioButton>(settings, "NetworkChoice")!;
        choice.IsChecked = true;
        await Settle(200);
        box.Focus();
        await Settle(300);
        string beforeTyping = Output();
        SwInput.TextCompositionManager.StartComposition(new SwInput.TextComposition(SwInput.InputManager.Current, box, "192"));
        bool hookWas = Gf.Shortcuts.GlobalArrow;
        Gf.Shortcuts.GlobalArrow = true; // (the flag only: this run installs no hook; the router is called as the hook calls it)
        try
        {
            foreach (var key in new[] { Keys.Down, Keys.Down, Keys.Up }) router.OnArrowKey(router, new KeyEventArgs(key));
            await Settle(1000);
            Check(ReferenceEquals(SwInput.Keyboard.FocusedElement, box) && box.Text.Contains("192", StringComparison.Ordinal) && Output() == beforeTyping,
                $"in the address box (keyboard {(SwInput.Keyboard.FocusedElement as Sw.FrameworkElement)?.Name}) the digits are typed ('{box.Text}') and the arrows are " +
                $"not the hook's: the live output did not move ({beforeTyping} -> {Output()})");
            PictureWindow(helper.Handle, "atem-settings-typed");
            choice.Focus();
            await Settle(300);
            string beforeChoice = Output();
            foreach (var key in new[] { Keys.Down, Keys.Down, Keys.Up }) router.OnArrowKey(router, new KeyEventArgs(key));
            await Settle(1000);
            Check(ReferenceEquals(SwInput.Keyboard.FocusedElement, choice) && settings.IsActive && Output() == beforeChoice,
                $"on a choice of the settings window (keyboard {(SwInput.Keyboard.FocusedElement as Sw.FrameworkElement)?.Name}, window active {settings.IsActive}) " +
                $"the arrows are not the hook's: the live output did not move ({beforeChoice} -> {Output()})");
        }
        finally { Gf.Shortcuts.GlobalArrow = hookWas; }

        // Cancel: closed, nothing saved, the keyboard back on the worship list.
        string Foreground() { IntPtr f = GetForegroundWindow(); return f == helper.Handle ? "the settings window" : f == form.Handle ? "the main form" : $"{f} '{Native.ClassOf(f)}'"; }
        string foregroundBefore = Foreground();
        ((Sw.Automation.Provider.IInvokeProvider)new Sw.Automation.Peers.ButtonAutomationPeer(Field<Sw.Controls.Button>(settings, "CancelButton")!)).Invoke();
        bool closed = await Until(() => atem.SettingsWindow == null && !settings.IsVisible, 5000);
        await Settle(600);
        Check(closed && !File.Exists(Path.Combine(CaptionStorage.Folder(), AtemSettings.FileName)) && list.ContainsFocus,
            $"Cancel closes the ATEM settings window, nothing is saved (no atem.json), and the keyboard is back on the worship list ({form.ActiveControl?.Name}, " +
            $"focus {Native.ClassOf(GetFocus())}; foreground before Cancel {foregroundBefore}, after {Foreground()}, active form {Form.ActiveForm?.Name})");
    }

    // H3: the row at the form's least width, and at a width where names and numbers were decided by the status before the
    // review (360 DIP), not used and as a failure with "reconnect" shown (the display only: nothing is clicked).
    private static async Task AtemWidthPictures(AtemCameraRow row, string name)
    {
        PictureWpf(row, "atem-row-" + name);
        if (name != "default") return;
        var show = typeof(AtemCameraRow).GetMethod("Show", BindingFlags.Instance | BindingFlags.NonPublic)!;
        row.Width = 360;
        row.HorizontalAlignment = Sw.HorizontalAlignment.Left; // (at the host's left: a picture of an element is taken at its offset)
        try
        {
            await Settle(500);
            PictureWpf(row, "atem-row-360");
            show.Invoke(row, [new AtemStatus(AtemState.Failed, AtemFailure.UsbConnectionLost)]);
            await Settle(500);
            PictureWpf(row, "atem-row-360-reconnect");
        }
        finally
        {
            show.Invoke(row, [null]);
            row.Width = double.NaN;
            row.HorizontalAlignment = Sw.HorizontalAlignment.Stretch;
        }
        await Settle(300);
    }
}
