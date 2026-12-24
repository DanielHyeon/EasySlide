// The licence phase (a114): every state of the licence, put into the session of the app and shown through
// MainViewModel.ApplyLicence, as the app does it after its check. No server, no hardware and no state file: the check
// itself is not run here. Checked in each state: the banner (also with the status bar hidden), a row of the order and what
// is not of the order (a Bible lookup, a notice, a message over the show, the camera, a caption), the edits of the order
// and of the list files, and the licence window from the menu and from the banner. The phase ends with a change that is
// not saved yet and the state Locked; RunAsync closes the app then and AfterLicenceClose looks for the change on the disk,
// so give this phase last. Results are [LICENCE] PASS/FAIL lines. No OS input. The camera is turned on for a moment.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Axicultus.Licensing;
using Axicultus.Wpf;
using Axicultus.Wpf.Captions;
using Axicultus.Wpf.Controls;
using Axicultus.Wpf.Library;
using Axicultus.Wpf.Shell;
using Axicultus.Wpf.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Harness;

internal static partial class Program
{
    private const string LicenceList = "zz-harness-licence", LicenceCopy = "zz-harness-licence-copy";

    private static string _licenceFolder = "";

    private static void LicenceCheckLine(bool pass, string what) => Log("LICENCE", $"{(pass ? "PASS" : "FAIL")} {what}");

    // The state folder of the licence for this run, or null when it is not in the isolated copy (then the run is refused).
    private static string? LicenceFolderOf(string profile, string? given)
    {
        string root = Path.GetDirectoryName(Path.GetFullPath(profile).TrimEnd('\\'))!;
        string folder = Path.GetFullPath(given ?? Path.Combine(root, "licence"));
        return folder.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase) ? folder : null;
    }

    private static void SetLicence(LicenceGateKind kind)
    {
        var gate = kind switch
        {
            LicenceGateKind.Off => LicenceGate.Off,
            LicenceGateKind.Checking => LicenceGate.Checking,
            // (days and a plan as a real check gives them; the server did not answer: the longest sentences)
            _ => LicenceGate.Of(new(Enum.Parse<LicenceCheckKind>(kind.ToString()))
            {
                DaysLeft = kind switch { LicenceGateKind.Valid => 90, LicenceGateKind.Warning => 9, LicenceGateKind.Grace => 5, _ => 0 },
                Plan = kind is LicenceGateKind.Valid or LicenceGateKind.Warning or LicenceGateKind.Grace or LicenceGateKind.Locked ? "standard" : null,
            }),
        };
        typeof(LicenceSession).GetField("_gate", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(_sp.GetRequiredService<LicenceSession>(), gate);
        _vm.ApplyLicence();
    }

    private static LiveQueueItem LicenceRow(int n) => new("lic:" + n, "Licence row " + n, LiveItemKinds.Song) { Lyrics = "row " + n };

    // The files of the two lists of this phase, with what is in them.
    private static string LicenceFiles() => string.Join("\n", Directory.GetFiles(Path.GetDirectoryName(_work)!, LicenceList + "*.json", SearchOption.AllDirectories)
        .Order().Select(file => file + "\n" + File.ReadAllText(file)));

    // What the audience sees (the status text at the end holds the reason of a refusal).
    private static string LicenceShow() => Snap().Split(" status=")[0];

    private static async Task LicenceEndShow()
    {
        if (_vm.IsShowRunning) await Exec("StopLiveCommand", null, 700);
        if (_vm.CloseOutputCommand.CanExecute(null)) await Exec("CloseOutputCommand", null, 700);
    }

    private static async Task LicencePhase()
    {
        try
        {
            Ctx("licence off");
            var session = _sp.GetRequiredService<LicenceSession>();
            LicenceCheckLine(session.Gate.Kind == LicenceGateKind.Off && !_main.LicenceBanner.IsVisible, $"with the check off: state {session.Gate.Kind}, banner shown={_main.LicenceBanner.IsVisible}");
            foreach (var kind in Enum.GetValues<LicenceGateKind>()) await LicenceState(kind, session);
            await LicenceRefusalGoes();
            await LicenceCaptionTab();
            await LicenceBetterDuringShow();
            await LicenceNarrow();
            await LicenceSignInPart();
            LicenceCheckLine(!Path.Exists(_licenceFolder), "the licence folder of this run was not made");
            await LicencePendingChange();
        }
        finally
        {
            _main.ShowStatusMenu.IsChecked = true;
            await LicenceEndShow();
        }
    }

    private static async Task LicenceState(LicenceGateKind kind, LicenceSession session)
    {
        Ctx($"licence {kind}");
        SetLicence(LicenceGateKind.Off);
        _vm.DeleteWorshipList(LicenceCopy);
        _vm.LoadQueue([LicenceRow(1), LicenceRow(2), LicenceRow(3)]);
        await _vm.SaveWorshipListAsync(LicenceList);
        _vm.SelectedItem = _vm.Queue[0];
        await Settle(600);
        SetLicence(kind);
        await Idle(300);
        var gate = session.Gate;
        bool order = gate.Allows(LicenceAction.SendOrderItem), outside = gate.Allows(LicenceAction.SendOutsideOrder), edit = gate.Allows(LicenceAction.EditLists);

        // the banner
        bool banner = gate.Banner != LicenceBannerKind.None;
        LicenceCheckLine(_main.LicenceBanner.IsVisible == banner && (!banner || _main.LicenceBannerLine.Text == LicenceText.Banner(gate)),
            $"banner (expected {banner}): shown={_main.LicenceBanner.IsVisible} \"{_main.LicenceBannerLine.Text}\"");
        _main.ShowStatusMenu.IsChecked = false;
        await Idle(200);
        LicenceCheckLine(!_main.StatusBar.IsVisible && _main.LicenceBanner.IsVisible == banner, "the banner is the same with the status bar hidden");
        SaveWindowPicture(_main, $"licence-{kind}.png");
        _main.ShowStatusMenu.IsChecked = true;

        // the licence window
        await LicenceWindowFrom("the menu", () => _main.Menu_Licence.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)), gate);
        if (banner)
            await LicenceWindowFrom("the banner", () => Logical(_main.LicenceBanner).OfType<Button>().First()
                .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)), gate);

        // sends
        await LicenceSend("a row of the order", order, LicenceAction.SendOrderItem, () => Exec("GoLiveCommand", null, 900), "row 1");
        _vm.PreviewBibleSelection(LicencePassage());
        await Idle(300);
        await LicenceSend("a Bible lookup", outside, LicenceAction.SendOutsideOrder, () => Exec("GoLiveCommand", null, 900));
        await LicenceSend("a notice", outside, LicenceAction.SendOutsideOrder, () => { _vm.PublishNotice("harness notice"); return Settle(900); }, "harness notice");
        await LicenceCamera(outside, gate);
        await LicenceCaption(outside, gate);
        if (order) await LicenceMessage(outside, gate);

        // edits
        await LicenceEdit("add", edit, gate, () => { _vm.AddTextItem("harness text", null); return Task.CompletedTask; });
        await LicenceEdit("move", edit, gate, () => { _vm.MoveQueueItem(_vm.Queue[0], 2); return Task.CompletedTask; });
        await LicenceEdit("remove", edit, gate, () => { _vm.SelectedItem = _vm.Queue[0]; _vm.RemoveSelectedItemCommand.Execute(null); return Task.CompletedTask; });
        await LicenceEdit("save as", edit, gate, () => _vm.SaveWorshipListAsync(LicenceCopy));
    }

    private static BibleSelection LicencePassage()
    {
        string file = Path.GetFileName(Directory.GetFiles(Path.Combine(_work, "HolyBibles"), "*.db").First());
        return new($"0;{file};;43;3;16;3;16;", "John 3:16");
    }

    private static async Task LicenceWindowFrom(string from, Action open, LicenceGate gate)
    {
        open();
        var window = _app.Windows.OfType<LicenceWindow>().FirstOrDefault();
        if (window == null) { LicenceCheckLine(false, $"the licence window from {from}: not opened"); return; }
        Hold(window, true); // (the watchdog would close it)
        try
        {
            await Idle(300);
            LicenceCheckLine(window.IsVisible && _main.IsEnabled && window.StateText.Text == LicenceText.State(gate), $"the licence window from {from}: \"{window.StateText.Text}\"");
            open();
            LicenceCheckLine(_app.Windows.OfType<LicenceWindow>().Count() == 1, $"asked for again from {from}: one window");
            string days = gate.Kind is LicenceGateKind.Valid or LicenceGateKind.Warning or LicenceGateKind.Grace ? gate.DaysLeft.ToString() : "";
            LicenceCheckLine(window.DaysLeftText.Text == days, $"the days left in the licence window: \"{window.DaysLeftText.Text}\" (expected \"{days}\")");
            if (from == "the menu") SaveWindowPicture(window, $"licence-window-{gate.Kind}.png");
        }
        finally { window.Close(); Hold(window, false); }
        await Idle(200);
    }

    // text: a part of what the audience sees then.
    private static async Task LicenceSend(string what, bool allowed, LicenceAction action, Func<Task> send, string? text = null)
    {
        _vm.ApplyLicence(); // (takes the reason of the check before away)
        string before = LicenceShow();
        await send();
        var now = _vm.Session.Current;
        string? why = LicenceText.Refusal(_sp.GetRequiredService<LicenceSession>().Gate, action);
        bool pass = allowed ? _vm.IsShowRunning && _vm.LicenceRefusalText.Length == 0 && (text == null || (now.CurrentItemBodyText ?? "").Contains(text, StringComparison.Ordinal))
            : !_vm.IsShowRunning && OutputWin() == null && _vm.LicenceRefusalText == why && _main.LicenceBanner.IsVisible && LicenceShow() == before;
        LicenceCheckLine(pass, $"{what} (expected {(allowed ? "live" : "refused")}): show={_vm.IsShowRunning} refusal=\"{_vm.LicenceRefusalText}\" {Snap()}");
        await LicenceEndShow();
    }

    private static async Task LicenceCamera(bool allowed, LicenceGate gate)
    {
        _vm.ApplyLicence();
        var before = _vm.Media.State;
        await Exec("ToggleOutputCameraCommand", null, 1500);
        // (allowed: a PC without a camera says so in the status text, which is no refusal)
        LicenceCheckLine(allowed ? _vm.LicenceRefusalText.Length == 0
                : _vm.Media.State == before && OutputWin() == null && _vm.LicenceRefusalText == LicenceText.Refusal(gate, LicenceAction.SendOutsideOrder),
            $"the camera (expected {(allowed ? "on" : "refused")}): media={_vm.Media.State} refusal=\"{_vm.LicenceRefusalText}\" status=\"{_vm.StatusText}\"");
        if (_vm.Media.State != before) await Exec("ToggleOutputCameraCommand", null, 1000);
        await LicenceEndShow();
    }

    private static async Task LicenceCaption(bool allowed, LicenceGate gate)
    {
        var captions = _sp.GetRequiredService<CaptionSession>();
        captions.SetVisible(true);
        await Idle(300);
        LicenceCheckLine(captions.Visible == allowed && captions.Refusal() == LicenceText.Refusal(gate, LicenceAction.SendOutsideOrder),
            $"a caption (expected {(allowed ? "on" : "refused")}): on={captions.Visible} refusal=\"{captions.Refusal()}\"");
        captions.SetVisible(false);
        await Idle(300);
    }

    private static async Task LicenceMessage(bool allowed, LicenceGate gate)
    {
        _vm.SelectedItem = _vm.Queue[0];
        _vm.ShowWorshipSelectionPreview(); // (a lookup of the step before may still be in the preview of the same row)
        await Settle(500);
        await Exec("GoLiveCommand", null, 900);
        await Idle(1000);
        using var before = LicenceAudience($"licence-show-{gate.Kind}-before");
        _vm.OutputLiveMessage = "car 1234";
        _vm.ApplyLicence(); // (takes the reason of the caption before away: the check is on the message's own)
        await Exec("SendLiveMessageCommand", null, 500);
        if (!allowed)
        {
            await Idle(1000);
            SaveWindowPicture(_main, $"licence-show-{gate.Kind}-refused.png");
            using var after = LicenceAudience($"licence-show-{gate.Kind}-refused");
            LicenceSameScreen(before, after, $"{gate.Kind}: the audience screen while the main window tells the refusal");
        }
        bool shown = _vm.Session.Current.LyricsAlertMessage == "car 1234";
        LicenceCheckLine(_vm.IsShowRunning && shown == allowed && (_vm.LicenceRefusalText.Length > 0) != allowed,
            $"a message over the show (expected {(allowed ? "shown" : "refused")}): shown={shown} show={_vm.IsShowRunning} refusal=\"{_vm.LicenceRefusalText}\"");
        _vm.OutputLiveMessage = "";
        await LicenceEndShow();
    }

    private static async Task LicenceEdit(string what, bool allowed, LicenceGate gate, Func<Task> edit)
    {
        await Idle(1500); // (the save of the edit before)
        _vm.ApplyLicence();
        var rows = _vm.Queue.ToArray();
        string files = LicenceFiles(), list = _vm.CurrentWorshipListName;
        await edit();
        await Idle(1500); // (a change of the rows is saved by itself)
        bool same = _vm.Queue.SequenceEqual(rows) && LicenceFiles() == files && _vm.CurrentWorshipListName == list;
        LicenceCheckLine(allowed ? !same && _vm.LicenceRefusalText.Length == 0 : same && _vm.LicenceRefusalText == LicenceText.Refusal(gate, LicenceAction.EditLists),
            $"{what} (expected {(allowed ? "done" : "refused")}): order and files unchanged={same} refusal=\"{_vm.LicenceRefusalText}\"");
    }

    // In a state without a banner of its own the reason goes by itself, and the banner with it.
    private static async Task LicenceRefusalGoes()
    {
        Ctx("licence refusal goes");
        SetLicence(LicenceGateKind.Checking);
        _vm.PublishNotice("harness notice");
        await Idle(300);
        bool shown = _main.LicenceBanner.IsVisible && _main.LicenceRefusalLine.IsVisible;
        await Idle(5000);
        await Idle(6000);
        LicenceCheckLine(shown && !_main.LicenceBanner.IsVisible, $"the reason of a refusal: shown={shown}, after 11 s shown={_main.LicenceBanner.IsVisible}");
    }

    // A caption refused by the console's own button: told in the console and, for 10 seconds, at the place of the banner.
    private static async Task LicenceCaptionTab()
    {
        Ctx("licence caption tab");
        var captions = _sp.GetRequiredService<CaptionSession>();
        _main.ShowCaptionTab(true);
        try
        {
            await Idle(1000);
            foreach (var kind in new[] { LicenceGateKind.Locked, LicenceGateKind.Checking })
            {
                SetLicence(kind);
                await Idle(300);
                bool before = _main.LicenceRefusalLine.IsVisible;
                _main.CaptionTab!.AirButton.Command.Execute(null);
                await Idle(500);
                string why = LicenceText.Refusal(_sp.GetRequiredService<LicenceSession>().Gate, LicenceAction.SendOutsideOrder)!;
                LicenceCheckLine(!before && !captions.Visible && _main.LicenceRefusalLine.IsVisible && _main.LicenceRefusalLine.Text == why && _main.CaptionTab.Status.Text == why,
                    $"{kind}: the console's on-air button: on={captions.Visible} at the banner=\"{_main.LicenceRefusalLine.Text}\" in the console=\"{_main.CaptionTab.Status.Text}\"");
                SaveWindowPicture(_main, $"licence-caption-refused-{kind}.png");
            }
            await Idle(5000);
            bool still = _main.LicenceRefusalLine.IsVisible;
            await Idle(6000);
            LicenceCheckLine(still && !_main.LicenceBanner.IsVisible, $"the reason of the refused caption: after 5 s shown={still}, after 11 s shown={_main.LicenceBanner.IsVisible}");
        }
        finally { _main.ShowCaptionTab(false); }
    }

    private static async Task LicenceBetterDuringShow()
    {
        Ctx("licence better during the show");
        SetLicence(LicenceGateKind.Grace);
        _vm.LoadQueue([LicenceRow(1), LicenceRow(2)]);
        _vm.SelectedItem = _vm.Queue[0];
        await Settle(600);
        await Exec("GoLiveCommand", null, 900);
        string before = LicenceShow();
        bool running = _vm.IsShowRunning;
        SetLicence(LicenceGateKind.Locked); // (a worse state does not touch it either)
        await Idle(1000);
        using (var locked = LicenceAudience("licence-show-Locked"))
        {
            SetLicence(LicenceGateKind.Valid);
            await Idle(1000);
            using var valid = LicenceAudience("licence-show-Valid");
            LicenceSameScreen(locked, valid, "Locked, then Valid, during the show: the audience screen");
        }
        LicenceCheckLine(running && _vm.IsShowRunning && LicenceShow() == before && !_main.LicenceBanner.IsVisible, $"Grace to Valid during the show: the show stays: {before} -> {LicenceShow()}");
        await LicenceEndShow();
    }

    // What the screen shows on the output window only (beside it stand the operator's own windows), or null without one.
    private static System.Drawing.Bitmap? LicenceAudience(string name)
    {
        if (OutputWin() is not { } output) { LicenceCheckLine(false, $"{name}: the output window is there"); return null; }
        GetWindowRect(new System.Windows.Interop.WindowInteropHelper(output).Handle, out Rect32 rect);
        var area = System.Drawing.Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        var shot = new System.Drawing.Bitmap(area.Width, area.Height);
        using (var graphics = System.Drawing.Graphics.FromImage(shot)) graphics.CopyFromScreen(area.Location, System.Drawing.Point.Empty, area.Size);
        string file = Path.Combine(_logDirectory, name + "-screen.png");
        shot.Save(file, System.Drawing.Imaging.ImageFormat.Png);
        Log("PICTURE", $"{file} (screen capture {area})");
        return shot;
    }

    private static void LicenceSameScreen(System.Drawing.Bitmap? a, System.Drawing.Bitmap? b, string what)
    {
        if (a == null || b == null) return; // (told already)
        int differ = 0;
        bool oneColour = true;
        var first = a.GetPixel(0, 0);
        for (int y = 0; y < a.Height; y += 3)
        {
            for (int x = 0; x < a.Width; x += 3)
            {
                var pixel = a.GetPixel(x, y);
                if (pixel != b.GetPixel(x, y)) differ++;
                if (pixel != first) oneColour = false;
            }
        }
        if (oneColour) Log("LICENCE", $"NOTE NOT CHECKED: {what}: one colour, the display may be asleep");
        else LicenceCheckLine(differ == 0, $"{what} is the same ({differ} of every ninth pixel differ)");
    }

    // Both lines of the banner at once in the narrowest window: whole, or cut.
    private static async Task LicenceNarrow()
    {
        var (state, width, culture) = (_main.WindowState, _main.Width, CultureInfo.CurrentUICulture);
        try
        {
            _main.WindowState = WindowState.Normal;
            _main.Width = _main.MinWidth;
            foreach (string language in new[] { "en", "ko" })
            {
                Ctx("licence narrow " + language);
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
                foreach (var kind in new[] { LicenceGateKind.Grace, LicenceGateKind.Locked })
                {
                    SetLicence(kind);
                    _vm.PublishNotice("harness notice");
                    await Idle(500);
                    foreach (var line in new[] { _main.LicenceBannerLine, _main.LicenceRefusalLine })
                    {
                        var whole = new TextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap, FontFamily = line.FontFamily, FontSize = line.FontSize, FontWeight = line.FontWeight };
                        whole.Measure(new Size(line.ActualWidth, double.PositiveInfinity));
                        LicenceCheckLine(line.IsVisible && whole.DesiredSize.Height <= line.MaxHeight,
                            $"{kind}: {line.Name} is whole in a window of {_main.ActualWidth:0}: needs {whole.DesiredSize.Height:0} of at most {line.MaxHeight:0}: \"{line.Text}\"");
                    }
                    SaveWindowPicture(_main, $"licence-narrow-{language}-{kind}.png");
                }
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
            _main.Width = width;
            _main.WindowState = state;
            SetLicence(LicenceGateKind.Off);
            await Idle(300);
        }
    }

    // The licence window with its sign-in part: a session that could register and is never started (no hardware, no server, no file).
    private static async Task LicenceSignInPart()
    {
        Ctx("licence sign-in part");
        const string testKey = "BB4YUy_UdUwC8wQdnHXOszuD_9gax85P6ILMscmLxYlupGwxHE4v9A3ZajZT5uRURdMt_khuztdcepDGoYiBwKM";
        using var session = new LicenceSession(new LicenceCheckOptions(new Uri("http://127.0.0.1:9/"), new Dictionary<string, string> { ["test-1"] = testKey }),
            _licenceFolder, () => null);
        var window = new LicenceWindow(session) { Owner = _main };
        Hold(window, true);
        try
        {
            window.Show();
            await Idle(500);
            LicenceCheckLine(window.Password.IsVisible, "the licence window has its sign-in part when there is a server");
            SaveWindowPicture(window, "licence-window-signin.png");
            bool empty = window.Register.IsEnabled;
            (window.Email.Text, window.Password.Password) = ("a@example.org", "x");
            await Idle(200);
            LicenceCheckLine(!empty && window.Register.IsEnabled, $"the register button: with empty boxes on={empty}, filled on={window.Register.IsEnabled} (it is not pressed)");
        }
        finally { window.Close(); Hold(window, false); }
    }

    private static async Task LicencePendingChange()
    {
        Ctx("licence pending change");
        SetLicence(LicenceGateKind.Off);
        _vm.LoadQueue([LicenceRow(1)]);
        await _vm.SaveWorshipListAsync(LicenceList);
        await Idle(1500);
        _vm.AddTextItem("last change", null);
        SetLicence(LicenceGateKind.Locked);
        LicenceCheckLine(_vm.HasPendingWorshipListSave && !LicenceFiles().Contains("last change", StringComparison.Ordinal), "a change waits for its save when the state becomes Locked");
    }

    // After the main window has closed (RunAsync).
    private static void AfterLicenceClose() => LicenceCheckLine(!_main.IsVisible && LicenceFiles().Contains("last change", StringComparison.Ordinal), "closing the app in the state Locked saved the change that waited");
}
