using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Axicultus.Atem;

namespace Axicultus.Wpf.Captions;

/// <summary>A status chip's colour (a077): grey not used (or on its way), green working, red a problem.</summary>
internal enum ChipState { Unused, Ok, Problem }

/// <summary>A status chip (a077): a dot and a short text (the colour never alone); a click shows its details and fixes.</summary>
internal sealed class StatusChip : Button
{
    private readonly Ellipse _dot = new() { Width = 8, Height = 8, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _text = new() { VerticalAlignment = VerticalAlignment.Center };

    public StatusChip()
    {
        Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { _dot, _text } };
        ToolTip = CaptionText.Get("CaptionConsole", "ChipTip");
    }

    public ChipState State { get; private set; }
    public string Text => _text.Text;
    public string Detail { get; private set; } = "";
    public (string Name, Action Fix)[] Fixes { get; private set; } = [];

    public void Show(ChipState state, string text, string detail, params (string Name, Action Fix)[] fixes)
    {
        (State, Detail, Fixes) = (state, detail, fixes);
        Visibility = state == ChipState.Unused ? Visibility.Collapsed : Visibility.Visible; // a087: one not used says nothing: no chip
        _text.Text = text;
        _dot.SetResourceReference(Shape.FillProperty, state switch
        {
            ChipState.Ok => "Brush.Status.Success",
            ChipState.Problem => "Brush.Status.Danger",
            _ => "Brush.Text.Tertiary",
        });
        _text.SetResourceReference(TextBlock.ForegroundProperty, state switch
        {
            ChipState.Problem => "Brush.Status.Danger",
            ChipState.Unused => "Brush.Text.Secondary",
            _ => "Brush.Text.Primary",
        });
        // (prefixed: the key chip's text is its check box's name too)
        AutomationProperties.SetName(this, CaptionText.Get("CaptionConsole", "ChipsName") + " " + text);
        AutomationProperties.SetHelpText(this, detail);
    }
}

// The status chips over the camera preview, the overlap warning, what Next turns and the "look" fold (a077).
public partial class CaptionConsole
{
    internal StatusChip ObsChip { get; } = new();
    internal StatusChip AtemChip { get; } = new();
    internal StatusChip KeyChip { get; } = new();
    internal StatusChip RecordChip { get; } = new();

    /// <summary>The "ATEM captions" card (the key screen, the media pool): in the ATEM settings window, else in the caption settings window.</summary>
    internal CaptionAtemCard AtemCard { get; } = new();

    private AtemCameraSwitch? _atem; // the host's, while the tab listens to it
    private string? _obsNotice; // why OBS was not connected at the start (its settings not read, none saved)
    private string? _recordProblem; // why following the singing failed (until it is turned on again)

    private void MakeChips()
    {
        foreach (var chip in new[] { ObsChip, AtemChip, KeyChip, RecordChip })
        {
            chip.Style = (Style)FindResource("Chip");
            chip.Click += (_, _) => OpenChip(chip);
            StatusChips.Children.Add(chip);
        }
        // (named while hidden too: without an ATEM switch or a key screen they stay so)
        AtemChip.Show(ChipState.Unused, CaptionText.Get("CaptionConsole", "ChipAtem"), "");
        KeyChip.Show(ChipState.Unused, CaptionText.Get("CaptionConsole", "ToKey"), "");
        ShowRecordChip();
    }

    /// <summary>The chip's details and fixes, under it.</summary>
    internal void OpenChip(StatusChip chip)
    {
        ChipDetailTitle.Text = chip.Text;
        ChipDetailText.Text = chip.Detail;
        ChipFixes.Children.Clear();
        foreach (var (name, fix) in chip.Fixes)
        {
            var button = new Button { Content = name, Margin = new Thickness(0, 0, 8, 0) };
            button.Click += (_, _) =>
            {
                ChipDetail.IsOpen = false;
                fix();
            };
            ChipFixes.Children.Add(button);
        }
        ChipFixes.Visibility = chip.Fixes.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        ChipDetail.PlacementTarget = chip;
        ChipDetail.IsOpen = IsVisible;
    }

    private (string, Action) FixReconnectObs => (CaptionText.Get("CaptionConsole", "ChipReconnect"), () => _ = ConnectAsync());
    private (string, Action) FixCaptionSettings => (CaptionText.Get("CaptionConsole", "ChipCaptionSettings"), () => OpenSettings(this, new RoutedEventArgs()));
    private (string, Action) FixAtemSettings => _atem is { } atem ? (CaptionText.Get("CaptionConsole", "ChipAtemSettings"), (Action)atem.OpenSettings) : FixCaptionSettings;

    // OBS: its connection (not set up or on its way: grey; connected: green; tried and not connected, or its settings not
    // read: red); the camera preview's line in its details.
    private void ShowObsChip()
    {
        var status = _obs.Status;
        string message = status.Message.StartsWith("OBS", StringComparison.Ordinal) ? status.Message : "OBS " + status.Message;
        if (_obsNotice?.StartsWith(message, StringComparison.Ordinal) == true) message = ""; // (the notice says it with what to do)
        string detail = string.Join(Environment.NewLine, new[] { message + (status.Scene.Length > 0 ? " · " + status.Scene : ""), _obsNotice, _camera.Status }
            .Where(line => !string.IsNullOrWhiteSpace(line)));
        string obs = CaptionText.Get("CaptionConsole", "ChipObs");
        if (status.Connected) ObsChip.Show(ChipState.Ok, obs, detail, FixCaptionSettings);
        else if (status.Connecting) ObsChip.Show(ChipState.Unused, CaptionText.Get("CaptionConsole", "ChipObsConnecting"), detail, FixCaptionSettings);
        else if (_obs.Connection != null) ObsChip.Show(ChipState.Problem, CaptionText.Get("CaptionConsole", "ChipObsProblem"), detail, FixReconnectObs, FixCaptionSettings);
        else if (_obsNotice == CaptionText.Get("CaptionConsole", "ObsUnreadConnectSaves")) ObsChip.Show(ChipState.Problem, CaptionText.Get("CaptionConsole", "ChipObsOff"), detail, FixCaptionSettings);
        else ObsChip.Show(ChipState.Unused, CaptionText.Get("CaptionConsole", "ChipObsOff"), detail, FixCaptionSettings);
    }

    // ATEM: none in the app, no chip; not used or connecting grey; connected green; failed or not connected red.
    private void ShowAtemChip()
    {
        if (_closed) return;
        AtemChip.Visibility = _atem == null ? Visibility.Collapsed : Visibility.Visible;
        if (_atem is not { } atem) return;
        var status = atem.Status;
        string detail = AtemCameraRow.Describe(status), name = CaptionText.Get("CaptionConsole", "ChipAtem");
        (string, Action) reconnect = (CaptionText.Get("CaptionConsole", "ChipReconnect"), atem.Reconnect);
        switch (status?.State)
        {
            case AtemState.Connected: AtemChip.Show(ChipState.Ok, name, detail, FixAtemSettings); break;
            case AtemState.Connecting: AtemChip.Show(ChipState.Unused, CaptionText.Get("CaptionConsole", "ChipAtemConnecting"), detail, FixAtemSettings); break;
            case AtemState.Failed or AtemState.NotConnected:
                AtemChip.Show(ChipState.Problem, CaptionText.Get("CaptionConsole", "ChipAtemProblem"), detail,
                    status!.Failure == AtemFailure.InvalidAddress ? [FixAtemSettings] : [reconnect, FixAtemSettings]);
                break;
            default: AtemChip.Show(ChipState.Unused, name, detail, FixAtemSettings); break;
        }
        ShowKeyChip(); // (the media pool's "not connected" is the ATEM chip's)
    }

    // The key screen or the media pool, named as its check box: off grey, as while it is set up; showing (or uploading) green; else red, with why.
    private void ShowKeyChip()
    {
        KeyChip.Visibility = _key == null ? Visibility.Collapsed : Visibility.Visible;
        if (_key == null) return;
        var style = _captions.Style;
        bool pool = _pool != null && style.KeyMethod == CaptionStyle.PoolMethod;
        string name = CaptionText.Get("CaptionConsole", pool ? "ToPool" : "ToKey");
        string problem = pool ? _pool!.Problem : _key.Problem;
        if (!style.Key) KeyChip.Show(ChipState.Unused, name, CaptionText.Get("CaptionConsole", "ChipNotUsed"), FixAtemSettings);
        else if (problem.Length == 0 || pool && _pool!.Status.State == AtemStillState.Uploading)
            KeyChip.Show(ChipState.Ok, name, problem.Length > 0 ? problem : CaptionText.Get("CaptionConsole", "ChipOk"), FixAtemSettings);
        else if (pool && _pool!.Status.State == AtemStillState.SettingUp) KeyChip.Show(ChipState.Unused, name, problem, FixAtemSettings);
        else if (pool && _atem != null) ShowPoolProblem(name, problem, _atem.Status);
        else
        {
            bool missing = !pool && style.KeyMonitor is { } monitor
                && problem == CaptionText.Format("CaptionConsole", "KeyMissing", CaptionKeyScreen.Label(monitor));
            KeyChip.Show(ChipState.Problem, missing ? CaptionText.Get("CaptionConsole", "ChipKeyNoMonitor") : CaptionText.Format("CaptionConsole", "ChipKeyProblem", name),
                problem, FixAtemSettings);
        }
        // The card in the ATEM settings window says the same.
        if (pool) AtemCard.PoolStatus.Text = CaptionText.Format("CaptionSettingsWindow", "PoolStatus", _pool!.Status.State switch
        {
            AtemStillState.Off => CaptionText.Get("CaptionSettingsWindow", "PoolOff"),
            AtemStillState.Ready => CaptionText.Get("CaptionSettingsWindow", "PoolReady"),
            _ => KeyChip.Detail,
        });
    }

    // One problem on one chip (a078): the ATEM not answering is the ATEM chip's, the pool's is grey and waits for it (with
    // what else the pool needs under that). Red on the pool's chip is what the ATEM chip does not show: no ATEM set up, the
    // pool's own connection failed (through its retries), the SDK missing, an upload not taken.
    private void ShowPoolProblem(string name, string problem, AtemStatus? atem)
    {
        var status = _pool!.Status;
        bool notConnected = status.State == AtemStillState.NotConnected;
        if (atem == null)
            KeyChip.Show(ChipState.Problem, CaptionText.Format("CaptionConsole", "ChipPoolSetUp", name), CaptionText.Get("CaptionConsole", "PoolNoAtem"), FixAtemSettings);
        else if (atem.State != AtemState.Connected || notConnected && status.Failure == null)
        {
            string waits = CaptionText.Get("CaptionConsole", "PoolWaits");
            KeyChip.Show(ChipState.Unused, name, notConnected ? waits : waits + Environment.NewLine + problem, FixAtemSettings);
        }
        else
        {
            // (UsbAtemConnection tries again by itself after these, AtemStillOutput after a drop)
            if (notConnected) problem = CaptionText.Get("CaptionConsole", status.Failure is AtemFailure.UsbNoResponse or AtemFailure.UsbConnectTimedOut or AtemFailure.UsbConnectionLost ? "PoolConnectRetrying" : "PoolConnectFailed");
            KeyChip.Show(ChipState.Problem, CaptionText.Format("CaptionConsole", "ChipKeyProblem", name), problem, FixAtemSettings);
        }
    }

    // Recording (following the singing): off grey; listening green; failed red until it is turned on again.
    private void ShowRecordChip()
    {
        string name = CaptionText.Get("CaptionConsole", "ChipRecord");
        if (_recordProblem is { } why)
            RecordChip.Show(ChipState.Problem, CaptionText.Get("CaptionConsole", why == CaptionText.Get("CaptionConsole", "NoRecordingDevice") ? "ChipRecordProblem" : "ChipRecordFailed"), why);
        else if (_singing != null) RecordChip.Show(ChipState.Ok, CaptionText.Get("CaptionConsole", "ChipRecordOn"), CaptionText.Get("CaptionConsole", "SingingOn"));
        else RecordChip.Show(ChipState.Unused, name, CaptionText.Get("CaptionConsole", AutoNext.IsChecked == true ? "SingingStarting" : "ChipNotUsed"));
    }

    // The host's ATEM switch (it may come after the tab): its status on the ATEM chip; the "ATEM captions" card in its
    // settings window (else in the caption settings window).
    private void WireAtem()
    {
        var atem = _host.Atem;
        if (!ReferenceEquals(atem, _atem))
        {
            if (_atem is { } old)
            {
                old.StatusChanged -= ShowAtemChip;
                old.SettingsOpening -= AddAtemCard;
            }
            _atem = atem;
            if (atem != null)
            {
                atem.StatusChanged += ShowAtemChip;
                atem.SettingsOpening += AddAtemCard;
            }
        }
        if (_key != null && atem == null) Settings.AtemSection.Content = AtemCard;
        else if (ReferenceEquals(Settings.AtemSection.Content, AtemCard)) Settings.AtemSection.Content = null;
        if (atem?.SettingsWindow is AtemSettingsWindow { IsVisible: true } open && !ReferenceEquals(open.Section, AtemCard)) AddAtemCard(open); // (opened with the last tab's card)
        ShowAtemChip();
    }

    private void AddAtemCard(AtemSettingsWindow window)
    {
        if (_closed || _key == null) return;
        if (AtemCard.Parent is ContentControl holder) holder.Content = null; // (a window of the last opening still closing)
        window.AddSection(AtemCard);
        FillKeyMonitors(); // (the monitors as they are now)
    }

    // ---- the overlap warning, what Next turns, the look ----

    // The front screen going into the ATEM too: the caption keyed over it would be on air twice. Never blocks.
    private void ShowOverlap() =>
        OverlapWarning.Visibility = _key != null && _captions.AudienceEnabled && _captions.KeyEnabled ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>Next and Previous turn the output screen too (held arrows do not race it): a page, or a deck with "screen too".</summary>
    private bool StepsTurnOutput => !FollowingDeck || _captions.SyncShow;

    private bool FollowingDeck => ScreenMode.IsChecked == true && _captions.Following && _captions.Deck != null;

    // The kept choice on the bar; for a song, passage or text (no deck followed) "screen too", greyed, as Next always turns
    // the screen there: the kept choice stays as it is and comes back with the next deck.
    private void ShowScope()
    {
        bool deck = FollowingDeck;
        (deck && !_captions.SyncShow ? CaptionOnlyStep : ScreenStep).IsChecked = true;
        ScopeTrack.IsEnabled = deck;
        ScopeTrack.Opacity = deck ? 1 : 0.5;
        ScopeTrack.ToolTip = deck ? null : CaptionText.Get("CaptionConsole", "ScopeAlwaysScreen");
        NextText.Text = CaptionText.Get("CaptionConsole", deck && !_captions.SyncShow ? "NextCaption" : "NextScreen");
    }

    private void ScopeChanged(object sender, RoutedEventArgs e)
    {
        if (!IsInitialized || NextText == null || !FollowingDeck) return; // (during InitializeComponent; greyed: shown, not chosen)
        _captions.SyncShow = ScreenStep.IsChecked == true;
    }

    // (on its check, not its click: the toggle pattern of a screen reader opens it too)
    private void LookToggled(object sender, RoutedEventArgs e)
    {
        if (IsInitialized) _captions.SetStyle(_captions.Style with { LookOpen = LookToggle.IsChecked == true });
    }

    // Open or closed as kept, the look in one line on its header.
    private void ShowLook()
    {
        var style = _captions.Style;
        LookToggle.IsChecked = style.LookOpen;
        LookRow.Visibility = style.LookOpen ? Visibility.Visible : Visibility.Collapsed;
        LookArrow.Text = style.LookOpen ? "▾" : "▸";
        if (!style.LookOpen) EndTest();
        string color = Swatches.Children.OfType<Button>().FirstOrDefault(swatch => swatch.Tag is string tag && string.Equals(tag, style.Color, StringComparison.OrdinalIgnoreCase))
            is { } chosen ? AutomationProperties.GetName(chosen) : CaptionText.Get("CaptionConsole", "CustomColorName");
        // a087: first what the fold also holds now: the source, (following) what a deck sends and what Next turns, where it goes.
        bool screen = ScreenMode.IsChecked == true;
        var to = new[] { (style.Camera, ToCamera), (style.Obs, ToObs), (style.Key, ToKey) }.Where(d => d.Item1).Select(d => $"{d.Item2.Content}").ToArray();
        string[] settings = [$"{(screen ? ScreenMode : DirectMode).Content}",
            .. screen ? new[] { $"{DisplayRadio().Content}", $"{(style.Sync ? ScreenStep : CaptionOnlyStep).Content}" } : [],
            to.Length > 0 ? string.Join(", ", to) : CaptionText.Get("CaptionConsole", "NoDestination")];
        LookSummary.Text = string.Join(" · ", [.. settings, CaptionText.Get("CaptionConsole", $"Lines{_captions.CaptionLines}"),
            CaptionText.Get("CaptionConsole", _captions.ScoreSize switch { 0 => "Small", 2 => "Large", _ => "Medium" }),
            .. style.Size == 100 ? Array.Empty<string>() : [CaptionText.Format("CaptionConsole", "TextSizeNow", style.Size)], color,
            CaptionText.Get("CaptionConsole", style.Box ? "Box" : "NoBox")]);
        AutomationProperties.SetHelpText(LookToggle, LookSummary.Text);
    }
}
