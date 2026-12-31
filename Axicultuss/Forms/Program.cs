using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Axicultus.Interop;
using Axicultus.Licensing;
using Axicultus.Util;
using Axicultus.Localization;

namespace Axicultus;

static class Program
{
    // a061: the one UI font every form scales from (AutoScaleMode.Font): Segoe UI 8.25 pt = 11 DIP, as Axicultus.
    internal const string UiFontName = "Segoe UI";
    internal const float UiFontSize = 8.25f;

    /// <summary>Sets the default font of every window; before the first window is made (the splash screen included).</summary>
    internal static void ApplyUiFont() => Application.SetDefaultFont(new System.Drawing.Font(UiFontName, UiFontSize));

    /// <summary>
    /// The licence of this run (a114): the check starts at once, beside the splash screen, and never holds the start up.
    /// The harness starts its own sessions here too.
    /// </summary>
    internal static void StartLicence(LicenceSession session)
    {
        FrmMain.LicenceSession = session;
        _ = session.StartAsync(); // (never fails)
    }

    // The main window, for the unhandled-exception notice (null until it is created).
    private static FrmMain mainForm;

    /// <summary>
    ///  The main entry point for the application
    /// </summary>
    [STAThread]
    static void Main()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            Console.OutputEncoding = Encoding.UTF8;
            Console.InputEncoding = Encoding.UTF8;

            if (CommonUtil.OverlapProcessKill())
            {
                // Stop only hidden PowerPoint instances left by an earlier run; never the user's own PowerPoint.
                CommonUtil.ProcessKill("POWERPNT", OnlyWithoutWindow: true);
                // A PowerPoint with a window stays; a slide show an earlier run made topmost must not keep
                // covering the output monitor (or the operator's screen) after a crash.
                // OfficeLib directly: Gf and FrmMain are not touched before SetHighDpiMode below.
                try
                {
                    int lowered = OfficeLib.PowerPoint.LowerLeftoverTopMostSlideShowWindows();
                    if (lowered > 0)
                    {
                        Console.WriteLine("Program start: " + lowered + " topmost PowerPoint slide show window(s) left from an earlier run were taken off the top");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Program start: leftover slide show windows not checked: " + ex.Message);
                }

                // Installed before any window exists (SetUnhandledExceptionMode requires that). An
                // unhandled exception on a UI thread then goes to OnUiThreadException instead of
                // the default Continue/Quit dialog, which opens over the active window (possibly
                // the show window on the output monitor, behind the PowerPoint slide show) and
                // stops the app there. OnUiThreadException logs it and reports it in the main
                // window's status strip, or with a message box while the main window has not been
                // shown yet. Exceptions on other threads are not covered (they end the process).
                try
                {
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                    Application.ThreadException += OnUiThreadException;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Unhandled exception handler not installed: " + ex.Message);
                }

                try
                {
                    RegUtil.Profile.Initialize();
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.IO.IOException or System.Security.SecurityException or System.Text.Json.JsonException)
                {
                    MessageBox.Show(UiText.Format(nameof(Program), "ProfileLoadFailed", ex.Message),
                        UiText.Get(nameof(Program), "ProfileLoadFailedTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    Environment.ExitCode = 1;
                    return;
                }
                // The menus' language (View > Language), before any window reads its texts. (The constant is inlined:
                // FrmMain is not touched here.)
                Axicultus.Localization.UiLanguage.Apply(RegUtil.GetRegValue("settings", FrmMain.Reg_UiLanguage, Axicultus.Localization.UiLanguage.Korean));
                Application.SetHighDpiMode(HighDpiMode.SystemAware);
                Application.SetCompatibleTextRenderingDefault(false);
                ApplyUiFont();
                StartLicence(new LicenceSession(LicenceCheckOptions.BuiltIn,
                    ProductStorage.LicenceStateDirectory(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
                    HardwareRead.All));
                var task1 = Task.Run(() =>
                {
                    FrmSplashScreen.ShowSplash();
                });
                Task.Run(VlcClip.Load);
                Application.EnableVisualStyles();
                mainForm = new Axicultus.FrmMain();
                Application.Run(mainForm);
            }
        }
        catch (Exception e)
        {
            Console.WriteLine(e.Message);
            Console.WriteLine(e.StackTrace);

            Gf.Startup.SplashCanClose = true;
        }
    }

    private const string DebugLogName = "Axicultus_Debug.log"; // not UI text

    // A start-up message box is open (OnUiThreadException); further start-up errors are only logged.
    private static bool startupMessageBoxOpen;

    private static void OnUiThreadException(object sender, ThreadExceptionEventArgs e)
    {
        // Must never throw: it runs in place of the default dialog, and the app continues.
        try
        {
            Exception ex = e.Exception;
            // Full report the first time; a repeating exception (e.g. from a timer) is only counted.
            if (FrmMain.WriteDebugLogThrottled("UNHANDLED UI-THREAD EXCEPTION", ex) == 1)
            {
                Console.WriteLine("UNHANDLED UI-THREAD EXCEPTION: " + ex);
            }
            FrmMain form = mainForm;
            if (form != null && form.IsDisposed)
            {
                // The app is closing: logged only, nothing may hold up the exit.
                return;
            }
            if (form != null && form.ReadyForErrorNotices)
            {
                // The main window has been shown (whether or not Form1_Load completed): the
                // status strip notice, which never blocks.
                form.ShowErrorNotice(ex?.Message);
                return;
            }
            // Start-up (the main window has not been shown yet): no show window can hide a
            // message box now, and a half-started app must not carry on unnoticed. The app
            // continues after OK. With MessageBoxOptions.DefaultDesktopOnly the box is shown by the
            // system and this thread handles no messages while it is open (measured: no posted
            // call, no WinForms timer tick), so no second error can arrive meanwhile; the guard
            // below (one box at a time, further errors logged only) is a safeguard in case the
            // box ever runs this thread's message loop.
            if (startupMessageBoxOpen)
            {
                return;
            }
            startupMessageBoxOpen = true;
            try
            {
                Gf.Startup.SplashCanClose = true;
                MessageBox.Show(UiText.Format(nameof(Program), "StartupError", ex?.Message, DebugLogName),
                    "Axicultuss", MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1,
                    MessageBoxOptions.DefaultDesktopOnly);
            }
            finally
            {
                startupMessageBoxOpen = false;
            }
        }
        catch
        {
        }
    }
}
