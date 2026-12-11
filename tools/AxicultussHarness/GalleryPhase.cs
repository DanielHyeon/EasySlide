// The gallery phase (a061): every window of the app it can open, one PNG each (and one per tab page), for a person to
// compare before and after a layout change. Pictures go to logs\<Name>-gallery\ with a manifest.txt (file, window, size,
// note) beside them; windows it cannot open are listed there and in the log with the reason. Sizable windows are set to
// one fixed size so two runs compare like with like; fixed dialogs keep their own size (that size is what is compared).
// Each window is shown modeless and closed again; nothing is pressed, typed or saved. The show is not started: the
// output screens (show window, media player window) are not opened.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus;
using Axicultus.Atem;
using Axicultus.Wpf.Captions;
using Sw = System.Windows;

namespace Harness;

internal static partial class Program
{
    private static string _galleryDir = "";
    private static readonly StringBuilder GalleryManifest = new();
    private static readonly Size GalleryMainSize = new(1600, 1000);
    private static readonly Size GalleryDialogSize = new(1200, 820);

    // The run's picture folder, emptied once per run: an earlier phase (liveview) may take pictures before this one.
    private static void EnsureGalleryDir()
    {
        if (_galleryDir.Length > 0) return;
        _galleryDir = Path.Combine(Path.GetDirectoryName(_logPath)!, Path.GetFileNameWithoutExtension(_logPath) + "-gallery");
        if (Directory.Exists(_galleryDir))
            foreach (string old in Directory.GetFiles(_galleryDir)) File.Delete(old);
        Directory.CreateDirectory(_galleryDir);
        GalleryManifest.Clear();
    }

    private static async Task GalleryPhase(FrmMain form)
    {
        Stage("gallery");
        EnsureGalleryDir();
        var openBefore = Application.OpenForms.Cast<Form>().ToHashSet(); // (an earlier phase may leave a window of its own)
        Log("GALLERY", $"pictures in {_galleryDir}; screen DPI {form.DeviceDpi}");

        // The main window at one size on the primary screen, then with the caption tab shown.
        Step("gallery:FrmMain");
        var work = Screen.PrimaryScreen!.WorkingArea;
        // (put back at the end: the close check compares the splitters saved at close with those read at the start)
        var startState = form.WindowState;
        var startBounds = form.WindowState == FormWindowState.Normal ? form.Bounds : form.RestoreBounds;
        form.WindowState = FormWindowState.Normal;
        form.Bounds = new Rectangle(work.Left + 20, work.Top + 20, form.LogicalToDeviceUnits(GalleryMainSize.Width), form.LogicalToDeviceUnits(GalleryMainSize.Height));
        await Settle(2500);
        GalleryShot(form, "FrmMain", "main window, fixed size");
        await GalleryCaptions(form);
        await A079Kinds(form);
        await A079Windows(form);
        await A079SameAsOutput(form);
        await A079Picks(form); // (the copy's own list: every kind)

        var bible = Gf.BibleVersions.Count > 0 ? Gf.BibleVersions[0] : null;
        string bibleVersion = bible?.Name ?? "", bibleFile = bible?.FileName ?? "";
        // (name, factory, note). A null factory: listed as not opened, with the note as the reason.
        var windows = new (string Name, Func<Form>? Make, string Note)[]
        {
            ("FrmOptions", () => new FrmOptions(), "Options (every tab)"),
            ("FrmFind", () => new FrmFind(false), "Find"),
            ("FrmFind-bible", () => new FrmFind(true), "Find, Bible verses"),
            ("FrmEditItem", () => new FrmEditItem(), "song editor, new song"),
            ("FrmInfoScreen", () => new FrmInfoScreen(), "info screen editor, new file"),
            ("FrmEditBibleItem", () => new FrmEditBibleItem("B1;" + bibleFile + ";", "요한복음 3:16"), "Bible item versions"),
            ("FrmEditNotes", () => new FrmEditNotes("예배 메모", "메모 한 줄\r\n두 번째 줄"), "worship list notes"),
            ("FrmShowAlert", () => new FrmShowAlert(), "alerts"),
            ("FrmSingleMonitorAlert", () => new FrmSingleMonitorAlert(), "alert bar of the single-monitor show"),
            ("FrmExport", () => new FrmExport(), "export"),
            ("FrmImport", () => new FrmImport(), "import"),
            ("FrmImportFolder", () => new FrmImportFolder(), "import a folder"),
            ("FrmGenerateHtml", () => new FrmGenerateHtml(), "make HTML"),
            ("FrmManageItemLists", () => new FrmManageItemLists(), "manage worship lists"),
            ("FrmUpdateFileName", () => new FrmUpdateFileName(FrmUpdateFileName.ListAction.Add), "new worship list name"),
            ("FrmUsages", () => new FrmUsages(), "usage records"),
            ("FrmRecoverDeleted", () => new FrmRecoverDeleted(), "recover deleted songs"),
            ("FrmSmartMerge", () => new FrmSmartMerge(), "merge songs"),
            ("FrmCopy", () => new FrmCopy(2), "copy songs"),
            ("FrmMove", () => new FrmMove(2), "move songs"),
            ("FrmCopyMoveExternal", () => new FrmCopyMoveExternal(true, "P", 2), "copy external files"),
            ("FrmRearrangeFolderPositions", () => new FrmRearrangeFolderPositions(), "folder order"),
            ("FrmBibleRename", () => new FrmBibleRename(bibleVersion, ["다른 성경"]), "Bible version name"),
            ("FrmLookupTitles", () => new FrmLookupTitles("주"), "title lookup"),
            ("FrmPopupText", () => new FrmPopupText("한 줄 글", 100), "text pop-up of the editors"),
            ("FrmBackground", () => new FrmBackground(Color.Navy, Color.Black, 1, false), "background colours"),
            ("FrmMediaPlayerControl", () => new FrmMediaPlayerControl(new MediaPlayerSettings()), "media settings"),
            ("FrmGetWorkingFolder", () => new FrmGetWorkingFolder(), "working folder missing"),
            ("FrmRegister", () => new FrmRegister(), "registration"),
            ("FrmAbout", () => new FrmAbout(), "about"),
            ("FrmHelp", () => new FrmHelp(), "keys help (its Load moves the mouse pointer: put back after)"),
            ("FrmSplashScreen", () => new FrmSplashScreen(), "start-up splash (its close timer stopped)"),
            ("FrmGenerateDoc", null, "not opened: it needs a praise book prepared for the document by the main window's command, and its Load builds the document from it"),
            ("FrmLaunchShow", null, "not opened: the show window on the output monitor (an operator output screen, its sizes are the operator's)"),
            ("FrmLaunchMediaPlayer", null, "not opened: the media window on the output monitor (an operator output screen)"),
            ("FrmSplashScreenOld", null, "not opened: not used by the app (nothing makes it)"),
        };
        foreach (var (name, make, note) in windows)
        {
            Step("gallery:" + name);
            if (make == null)
            {
                Log("GALLERY", $"SKIP {name}: {note}");
                GalleryManifest.AppendLine($"-\t{name}\t\t{note}");
                continue;
            }
            Point pointer = Cursor.Position;
            Form? window = null;
            try
            {
                window = make();
                if (window is FrmSplashScreen) Field<System.Windows.Forms.Timer>(window, "TimerCheckClose")!.Enabled = false;
                window.StartPosition = FormStartPosition.Manual;
                window.Location = new Point(work.Left + 40, work.Top + 40);
                window.Show(form);
                await Settle(800);
                if (window.FormBorderStyle is FormBorderStyle.Sizable or FormBorderStyle.SizableToolWindow && window.WindowState == FormWindowState.Normal)
                {
                    window.Size = new Size(window.LogicalToDeviceUnits(GalleryDialogSize.Width), window.LogicalToDeviceUnits(GalleryDialogSize.Height));
                    await Settle(500);
                }
                await GalleryWindow(window, name, note);
            }
            catch (Exception ex)
            {
                Log("GALLERY", $"SKIP {name}: could not be opened: {ex.GetType().Name}: {ex.Message}");
                GalleryManifest.AppendLine($"-\t{name}\t\tcould not be opened: {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                if (window != null && !window.IsDisposed)
                {
                    window.Close();
                    window.Dispose();
                }
                Cursor.Position = pointer;
                await Settle(300);
            }
        }
        form.Bounds = startBounds;
        form.WindowState = startState;
        await Settle(1000);
        File.WriteAllText(Path.Combine(_galleryDir, "manifest.txt"), GalleryManifest.ToString(), new UTF8Encoding(false));
        int shots = Directory.GetFiles(_galleryDir, "*.png").Length;
        Log("GALLERY", $"{shots} picture(s), manifest {Path.Combine(_galleryDir, "manifest.txt")}");
        var left = Application.OpenForms.Cast<Form>().Where(f => !openBefore.Contains(f)).Select(f => f.Name).ToList();
        Check(shots > 0 && left.Count == 0, $"the gallery took {shots} picture(s) and closed every window it opened (left open: {string.Join(", ", left)})");
    }

    // A window and each page of its tab controls (those not inside another tab control).
    private static async Task GalleryWindow(Form window, string name, string note)
    {
        GalleryShot(window, name, note);
        var tabs = new List<TabControl>();
        var pending = new Stack<Control>([window]);
        while (pending.Count > 0)
        {
            foreach (Control child in pending.Pop().Controls)
            {
                if (child is TabControl tab) tabs.Add(tab);
                else pending.Push(child);
            }
        }
        foreach (var tab in tabs.Where(t => t.Visible))
        {
            int selected = tab.SelectedIndex;
            for (int i = 0; i < tab.TabPages.Count; i++)
            {
                if (i == selected) continue;
                tab.SelectedIndex = i;
                await Settle(400);
                string page = tab.TabPages[i].Name is { Length: > 0 } pageName ? pageName : "tab" + i;
                GalleryShot(window, $"{name}-{page}", $"{note}: tab '{tab.TabPages[i].Text}'");
            }
            tab.SelectedIndex = selected;
        }
    }

    // The caption tab in the main window, its settings window and the ATEM settings window (WPF windows of this app).
    private static async Task GalleryCaptions(FrmMain form)
    {
        Step("gallery:captions");
        if (!await Until(() => form.CaptionTab != null, 15_000))
        {
            Log("GALLERY", "SKIP FrmMain-captiontab: the caption tab was not made within 15 s");
            GalleryManifest.AppendLine("-\tFrmMain-captiontab\t\tthe caption tab was not made within 15 s");
            return;
        }
        var tabItem = (ToolStripMenuItem)Field<ToolStripItem[]>(form, "_captionMenu")![1];
        tabItem.PerformClick();
        await Settle(1500);
        GalleryShot(form, "FrmMain-captiontab", "main window, caption tab shown (F2)");
        var console = form.CaptionTab!;
        typeof(CaptionConsole).GetMethod("OpenSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(console, [console, new Sw.RoutedEventArgs()]);
        await Settle(1200);
        GalleryShotWindow(new Sw.Interop.WindowInteropHelper(console.Settings).Handle, "CaptionSettingsWindow", "caption settings (WPF, shared with Axicultus)");
        console.Settings.Hide();
        tabItem.PerformClick(); // the live tab again
        await Settle(800);

        var atem = Field<AtemCameraSwitch>(form, "_atem");
        if (atem == null)
        {
            Log("GALLERY", "SKIP AtemSettingsWindow: the main window has no ATEM camera row");
            GalleryManifest.AppendLine("-\tAtemSettingsWindow\t\tthe main window has no ATEM camera row");
            return;
        }
        atem.OpenSettings();
        if (!await Until(() => atem.SettingsWindow is { IsVisible: true }, 5000))
        {
            Log("GALLERY", "SKIP AtemSettingsWindow: it did not open within 5 s");
            GalleryManifest.AppendLine("-\tAtemSettingsWindow\t\tit did not open within 5 s");
            return;
        }
        var settings = atem.SettingsWindow!;
        await Settle(600);
        GalleryShotWindow(new Sw.Interop.WindowInteropHelper(settings).Handle, "AtemSettingsWindow", "ATEM settings (WPF, shared with Axicultus)");
        // Cancel: nothing saved.
        ((Sw.Automation.Provider.IInvokeProvider)new Sw.Automation.Peers.ButtonAutomationPeer(Field<Sw.Controls.Button>(settings, "CancelButton")!)).Invoke();
        await Until(() => atem.SettingsWindow == null, 5000);
    }

    private static void GalleryShot(Form window, string name, string note)
    {
        EnsureGalleryDir();
        GalleryShotWindow(window.Handle, name, note);
        string clipped = ClippedTexts(window);
        if (clipped.Length > 0) Log("GALLERY", $"NOTE {name}: text wider than its control: {clipped}");
    }

    private static void GalleryShotWindow(IntPtr handle, string name, string note)
    {
        try
        {
            Axicultus.Interop.DesktopWindows.GetWindowRect(handle, out var bounds);
            using var bitmap = new Bitmap(bounds.Width, bounds.Height);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                IntPtr dc = graphics.GetHdc();
                try { PrintWindow(handle, dc, 2); } // PW_RENDERFULLCONTENT
                finally { graphics.ReleaseHdc(dc); }
            }
            string file = name + ".png";
            bitmap.Save(Path.Combine(_galleryDir, file), ImageFormat.Png);
            GalleryManifest.AppendLine($"{file}\t{name}\t{bounds.Width}x{bounds.Height}\t{note}");
            Log("GALLERY", $"SHOT {name} {bounds.Width}x{bounds.Height}");
        }
        catch (Exception ex) { HarnessError("the gallery picture " + name, ex); }
    }

    // Labels, check boxes, radio buttons and buttons shown with a fixed size whose text is wider than they are.
    private static string ClippedTexts(Control root)
    {
        var found = new List<string>();
        var pending = new Stack<Control>([root]);
        while (pending.Count > 0)
        {
            Control control = pending.Pop();
            foreach (Control child in control.Controls) pending.Push(child);
            if (!control.Visible || control.AutoSize || string.IsNullOrEmpty(control.Text) || control.Text.Contains('\n')) continue;
            if (control is not (Label or CheckBox or RadioButton or Button)) continue;
            int room = control.ClientSize.Width - (control is CheckBox or RadioButton ? control.LogicalToDeviceUnits(18) : control is Button ? control.LogicalToDeviceUnits(8) : 0);
            int width = TextRenderer.MeasureText(control.Text.Replace("&", ""), control.Font).Width;
            if (width > room + 2 && (control is not Label label || !label.AutoEllipsis) && control.Height < control.Font.Height * 2)
                found.Add($"{control.Name} '{control.Text}' {width}>{room}");
        }
        return string.Join("; ", found);
    }
}
