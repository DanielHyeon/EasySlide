// The licence phase (a114): every state of the licence, put into the session of the app and shown through
// MainViewModel.ApplyLicence, as the app does it after its check. No server, no hardware and no state file: the check
// itself is not run here. Checked in each state: the banner (also with the status bar hidden), a row of the order and what
// is not of the order (a Bible lookup, a notice, a message over the show, the camera, a caption), the edits of the order
// and of the list files, and the licence window from the menu and from the banner. The phase ends with a change that is
// not saved yet and the state Locked; RunAsync closes the app then and AfterLicenceClose looks for the change on the disk,
// so give this phase last. Results are [LICENCE] PASS/FAIL lines. No OS input. The camera is turned on for a moment.
using System;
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
            _ => LicenceGate.Of(new(Enum.Parse<LicenceCheckKind>(kind.ToString()))),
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
            await LicenceBetterDuringShow();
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
        _vm.OutputLiveMessage = "car 1234";
        await Exec("SendLiveMessageCommand", null, 500);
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
        SetLicence(LicenceGateKind.Valid);
        await Idle(500);
        LicenceCheckLine(running && _vm.IsShowRunning && LicenceShow() == before && !_main.LicenceBanner.IsVisible, $"Grace to Valid during the show: the show stays: {before} -> {LicenceShow()}");
        await LicenceEndShow();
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
