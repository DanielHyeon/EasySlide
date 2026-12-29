using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Axicultus.Licensing;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

/// <summary>
/// a140: the media page over the Preview page (a media item chosen) and the media strip under the live lyrics (the live item
/// has media), as in the WPF app. The two players stay as they are: the app's own (_mediaPlayerWindow) and the show's. While a
/// clip plays or is paused the page is that clip's, whatever row is chosen; else it is the chosen row's. Both are read again on
/// the flasher's tick. No part takes the keyboard.
/// </summary>
public partial class FrmMain
{
    private const int MediaSeekSeconds = 5;

    private Panel _mediaPage, _mediaStrip;
    private Label _mediaStatus, _mediaFile, _mediaTime, _mediaVolumeText, _mediaFolderLabel, _mediaFolder, _mediaCamera;
    private Label _stripTitle, _stripSource, _stripStatus;
    private MediaSlider _mediaBar, _mediaVolume;
    private FlowLayoutPanel _mediaButtons;
    private Button _mediaRewind, _mediaPlay, _mediaRestart, _mediaStop, _mediaForward, _stripPlay;
    private RailToggle _mediaMute, _mediaRepeat;
    private bool? _mediaModern; // the look the page has now
    private string _mediaShown = ""; // the file the page names
    // The chosen row's clip while it is not loaded: the row's options, then what the page changed. Stored nowhere.
    private string _mediaRow;
    private SongFormat _mediaOptions = new();
    private bool _mediaRowPlayed;
    private double _mediaStart; // where its next play starts, in seconds
    private MediaLengthReader _lengths;

    private CaptureDevice[] _cameras = [];
    private bool _camerasRead; // (WM_DEVICECHANGE: read again)
    private readonly Dictionary<string, string> _cameraNames = new(StringComparer.OrdinalIgnoreCase); // the last name of each

    // The page's clip: loaded in a player, the show's (Live) or the app's own; Player null: the chosen row's, not loaded.
    // Waits: another clip is loaded; the switches for the sound are off then, so that no one takes them for that clip's.
    private readonly record struct PageClip(string File, FrmLaunchMediaPlayer Player, bool Live, bool Waits);

    private static bool SameFile(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    private PageClip ClipOfPage()
    {
        string row = Gf.PreviewItem.Type == "M" ? Gf.PreviewItem.ItemID : "";
        List<PageClip> loaded = [];
        if (_mediaPlayerWindow is { IsDisposed: false, InUse: true } own) loaded.Add(new(own.ClipFile, own, false, false));
        if (Gf.Show.Running && Gf.Show.MediaLocation != "" && LiveShow?.MediaPlayer is { } live) loaded.Add(new(live.ClipFile, live, true, false));
        var inPlay = loaded.Where(clip => clip.Player.PlayingOrPaused).ToList();
        foreach (var clip in inPlay.Where(clip => SameFile(clip.File, row)).Concat(inPlay).Concat(loaded.Where(clip => SameFile(clip.File, row))))
            return clip;
        return new(row, null, false, loaded.Count > 0);
    }

    // ---- the page ----

    private void BuildMediaPage()
    {
        _mediaPage = new Panel { Name = "mediaPage", Dock = DockStyle.Fill, Visible = false };
        _mediaStatus = MediaLabel("mediaStatus", ellipsis: false);
        _mediaStatus.Font = new Font(Font.FontFamily, Font.Size * 1.3f, FontStyle.Bold);
        _mediaFile = MediaLabel("mediaFile");
        _mediaTime = MediaLabel("mediaTime");
        _mediaTime.TextAlign = ContentAlignment.MiddleCenter;
        _mediaBar = new MediaSlider { Name = "mediaBar" };
        SetTip(_mediaBar, "MediaPosition");
        // The clip moves once, when the hand lets go, and only when it is still the clip the bar was of.
        _mediaBar.Released += seconds => OnPageClip("move the clip", clip => MoveClip(clip, seconds));

        _mediaButtons = new FlowLayoutPanel { Name = "mediaButtons", WrapContents = true };
        _mediaRewind = PageButton("mediaRewind", "rewind", "\u23EA", "MediaRewindTip", clip => MoveClip(clip, PlaceOf(clip).Position - MediaSeekSeconds));
        _mediaPlay = PageButton("mediaPlay", "play_circle", "\u25B6", "MediaPlayPauseTip", PlayOrPause);
        _mediaRestart = PageButton("mediaRestart", "arrow_counterclockwise", "\u21BA", "MediaRestartTip", clip => PlayFrom(clip, 0));
        _mediaStop = PageButton("mediaStop", "stop", "\u25A0", "MediaStopTip", StopClip);
        _mediaForward = PageButton("mediaForward", "fast_forward", "\u23E9", "MediaForwardTip", clip => MoveClip(clip, PlaceOf(clip).Position + MediaSeekSeconds));
        _mediaMute = PageToggle("mediaMute", "MediaMute", "MediaMuteTip", clip =>
        {
            if (clip.Live) LiveShow.ToggleLiveVideoMute();
            else if (clip.Player != null) clip.Player.ToggleStandaloneMute();
            else _mediaOptions.MediaMute = 1 - _mediaOptions.MediaMute;
        });
        _mediaVolume = new MediaSlider { Name = "mediaVolume", Maximum = 100, Size = new Size(LogicalToDeviceUnits(74), LogicalToDeviceUnits(28)), Margin = Padding.Empty };
        SetTip(_mediaVolume, "MediaVolume");
        _mediaVolume.Dragged += volume => OnPageClip("change the volume", clip =>
        {
            if (clip.Player != null) clip.Player.SetClipVolume((int)Math.Round(volume));
            else _mediaOptions.MediaVolume = (int)Math.Round(volume);
        });
        _mediaVolumeText = MediaLabel("mediaVolumeText");
        _mediaVolumeText.Size = new Size(LogicalToDeviceUnits(28), LogicalToDeviceUnits(28));
        _mediaVolumeText.TextAlign = ContentAlignment.MiddleLeft;
        _mediaVolumeText.Margin = new Padding(LogicalToDeviceUnits(4), 0, LogicalToDeviceUnits(8), LogicalToDeviceUnits(8));
        _mediaRepeat = PageToggle("mediaRepeat", "MediaLoop", "MediaLoopTip", clip =>
        {
            if (clip.Player != null) clip.Player.ToggleRepeat();
            else _mediaOptions.MediaRepeat = 1 - _mediaOptions.MediaRepeat;
        });
        _mediaButtons.Controls.AddRange([_mediaRewind, _mediaPlay, _mediaRestart, _mediaStop, _mediaForward, _mediaMute, _mediaVolume, _mediaVolumeText, _mediaRepeat]);

        _mediaFolderLabel = MediaLabel("mediaFolderLabel");
        _mediaFolderLabel.Text = UiText.Get(nameof(FrmMain), "MediaFolder");
        _mediaFolder = MediaLabel("mediaFolder");
        _mediaCamera = MediaLabel("mediaCamera");
        _mediaPage.Controls.AddRange([_mediaStatus, _mediaFile, _mediaBar, _mediaTime, _mediaButtons, _mediaFolderLabel, _mediaFolder, _mediaCamera]);
        _mediaPage.Layout += (_, _) => PlaceMediaPage();
        panelPreviewTop.Controls.Add(_mediaPage);
    }

    private static Label MediaLabel(string name, bool ellipsis = true) =>
        new() { Name = name, AutoSize = false, AutoEllipsis = ellipsis, UseMnemonic = false, BackColor = Color.Transparent };

    private Button PageButton(string name, string icon, string fallback, string tip, Action<PageClip> act)
    {
        var button = IconButton(icon, fallback, UiText.Get(nameof(FrmMain), tip), (_, _) => OnPageClip(name, act));
        button.Name = name;
        button.Size = new Size(LogicalToDeviceUnits(36), LogicalToDeviceUnits(28));
        button.Margin = new Padding(0, 0, LogicalToDeviceUnits(8), LogicalToDeviceUnits(8));
        button.FlatAppearance.BorderSize = 1;
        return button;
    }

    private RailToggle PageToggle(string name, string text, string tip, Action<PageClip> act)
    {
        var toggle = new RailToggle
        {
            Name = name, Text = UiText.Get(nameof(FrmMain), text), FlatStyle = FlatStyle.Flat, UseMnemonic = false, AutoSize = true,
            MinimumSize = new Size(0, LogicalToDeviceUnits(28)), TextImageRelation = TextImageRelation.ImageBeforeText, TextAlign = ContentAlignment.MiddleCenter,
            Margin = new Padding(0, 0, LogicalToDeviceUnits(8), LogicalToDeviceUnits(8)),
        };
        SetTip(toggle, tip);
        toggle.Click += (_, _) => OnPageClip(name, act);
        toggle.DpiChangedAfterParent += (_, _) => toggle.Tag = null; // (its icon again: ToggleIcon)
        toggle.SystemColorsChanged += (_, _) => toggle.Tag = null;
        return toggle;
    }

    private static void ToggleIcon(RailToggle toggle, string icon)
    {
        if (toggle.Tag as string == icon) return;
        toggle.Tag = icon;
        toggle.Image = ModernIcons.Get(icon, ModernIconStyle.Regular, toggle.LogicalToDeviceUnits(16), SystemColors.ControlText);
    }

    // From the top: status, file, bar; from the foot: camera, folder, the buttons over them; the time in the room between.
    private void PlaceMediaPage()
    {
        int pad = LogicalToDeviceUnits(12), gap = LogicalToDeviceUnits(8), width = _mediaPage.ClientSize.Width - 2 * pad, line = _mediaPage.Font.Height + 2;
        if (width <= 0) return;
        int top = pad;
        void Down(Control part, int height, int after)
        {
            part.SetBounds(pad, top, width, height);
            top += height + after;
        }
        Down(_mediaStatus, TextRenderer.MeasureText(_mediaStatus.Text + " ", _mediaStatus.Font, new Size(width, 0), TextFormatFlags.WordBreak).Height, 2);
        Down(_mediaFile, line, gap);
        Down(_mediaBar, LogicalToDeviceUnits(20), 0);
        var buttons = _mediaButtons.GetPreferredSize(new Size(width, 0));
        int foot = Math.Max(top + 2 * line + buttons.Height + 3 * line + gap, _mediaPage.ClientSize.Height - pad); // (a low pane: the last lines are cut, not the buttons)
        _mediaCamera.SetBounds(pad, foot - line, width, line);
        _mediaFolder.SetBounds(pad, foot - 2 * line - gap / 2, width, line);
        _mediaFolderLabel.SetBounds(pad, foot - 3 * line - gap / 2, width, line);
        int row = Math.Min(width, buttons.Width);
        _mediaButtons.SetBounds(pad + (width - row) / 2, _mediaFolderLabel.Top - gap / 2 - buttons.Height, row, buttons.Height);
        _mediaTime.SetBounds(pad, top, width, Math.Max(line, _mediaButtons.Top - top));
    }

    // One command of the page, on the clip it names: a page that named another one (it changed since the last tick) is read again only.
    private void OnPageClip(string action, Action<PageClip> act)
    {
        Guard(action, () =>
        {
            var clip = ClipOfPage();
            if (SameFile(clip.File, _mediaShown)) act(clip);
        });
        RefreshMediaViews();
    }

    private void PlayOrPause(PageClip clip)
    {
        if (clip.Player is { PlayingOrPaused: true })
        {
            // (the same as the output's media button and the keys; the app's own player goes before the show's there)
            if (clip.Live) RemoteControlLiveShow(LiveShowAction.Remote_MediaItemPausePlay);
            else PausePlayMedia();
        }
        else PlayFrom(clip, clip.Player?.NextStart ?? _mediaStart);
    }

    private void PlayFrom(PageClip clip, double start)
    {
        bool sound = clip.Player == null ? !VideoOnScreen && Gf.IsAudioFile(clip.File) : clip.Player.UnseenFile != null;
        // What starts on the output asks as "play on the output monitor"; a sound file's own playing as its row's double click.
        if (!sound && !Licence.Allows(LicenceAction.SendOrderItem)) return;
        if (clip.Player != null)
        {
            clip.Player.PlayFrom(start);
            if (clip.Live) Gf.Show.MediaDoRotate = false; // (as a pause: the operator has the clip)
        }
        else if (sound) PlaySoundFile(clip.File, _mediaOptions, start);
        else if (!DShowLib.IsCaptureSource(clip.File) && !File.Exists(clip.File)) MessageBox.Show(UiText.Format(nameof(FrmMain), "MediaFileNotFound", clip.File));
        else
        {
            PlayMediaOnOutputMonitor(clip.File, _mediaOptions, start);
            Activate(); // (the video's window took the keyboard; it stays on top)
        }
        (_mediaRowPlayed, _mediaStart) = (true, 0);
    }

    private void StopClip(PageClip clip)
    {
        if (clip.Player == null) return;
        if (!clip.Live) RunMediaKey(VideoOnScreen ? MediaKeyAction.StopPlaying : MediaKeyAction.StopSound);
        else if (clip.Player.Visible) LiveShow.StopLiveVideo();
        else RemoteControlLiveShow(LiveShowAction.Remote_SoundStop);
    }

    private void MoveClip(PageClip clip, double seconds)
    {
        if (!IsOpen(clip))
        {
            // (where its next play starts: nothing is opened or moved for it)
            double start = Math.Clamp(seconds, 0, PlaceOf(clip).Length);
            if (clip.Player != null) clip.Player.NextStart = start;
            else _mediaStart = start;
            return;
        }
        clip.Player.Seek(seconds);
        if (clip.Live) Gf.Show.MediaDoRotate = false;
    }

    // Whether a player has the clip's file open: after a stop it has not.
    private static bool IsOpen(PageClip clip) => clip.Player is { } player && (player.PlayingOrPaused || player.ClipSeconds > 0);

    // The clip's length and place in seconds. Of a file no player has open: read apart from them, and where its next play starts.
    private (int Length, double Position) PlaceOf(PageClip clip)
    {
        if (IsOpen(clip)) return (clip.Player.ClipSeconds, clip.Player.ClipSeconds > 0 ? clip.Player.ClipPosition : 0);
        if (clip.File == "" || DShowLib.IsCaptureSource(clip.File)) return (0, 0);
        _lengths ??= new MediaLengthReader(MediaLength.Read, RefreshMediaViews);
        _lengths.Ask(clip.File);
        int length = (int)(_lengths.Length?.Seconds ?? 0); // (whole seconds, as the player tells it)
        return (length, length > 0 ? clip.Player?.NextStart ?? _mediaStart : 0);
    }

    // ---- what they show ----

    private void RefreshMediaViews()
    {
        if (_mediaStrip == null || MainFormClosing) return;
        Guard("refresh the media page", RefreshMediaPage);
        Guard("refresh the media strip", RefreshMediaStrip);
    }

    private void RefreshMediaPage()
    {
        bool shown = Gf.PreviewItem.Type == "M" && Gf.PreviewItem.ItemID != "" && IndradioButtonText.Checked;
        if (!shown)
        {
            _mediaPage.Visible = false;
            _mediaBar.CancelDrag();
            if (Gf.PreviewItem.Type != "M") _mediaRow = null; // (the row chosen again has its own options again)
            if (_lengths is { Length: null }) _lengths.Ask(null); // (nothing is read for a page that is not shown)
            return;
        }
        // The row's options as they are now: another row, or options changed on it, bring theirs.
        var format = Gf.PreviewItem.Format;
        string row = $"{Gf.PreviewItem.ItemID}|{Gf.PreviewItem.CurItemNo}|{format.MediaVolume}|{format.MediaBalance}|{format.MediaMute}|{format.MediaRepeat}|{format.MediaWidescreen}";
        if (row != _mediaRow)
        {
            (_mediaRow, _mediaRowPlayed, _mediaStart) = (row, false, 0);
            _lengths?.Ask(null); // (read again: the file may be another one now)
            _mediaOptions = new SongFormat { MediaVolume = format.MediaVolume, MediaBalance = format.MediaBalance, MediaMute = format.MediaMute, MediaRepeat = format.MediaRepeat, MediaWidescreen = format.MediaWidescreen };
        }
        var clip = ClipOfPage();
        var player = clip.Player;
        if (!SameFile(clip.File, _mediaShown))
        {
            _mediaShown = clip.File;
            _mediaBar.CancelDrag();
            _mediaVolume.CancelDrag();
        }
        if (player != null && SameFile(clip.File, Gf.PreviewItem.ItemID))
        {
            // (kept as the page left them for the next play of this row: a sound that ends is no longer loaded)
            _mediaRowPlayed = true;
            (_mediaOptions.MediaVolume, _mediaOptions.MediaMute, _mediaOptions.MediaRepeat) = (player.ClipVolume, player.ClipMuted ? 1 : 0, player.ClipRepeats ? 1 : 0);
        }
        StyleMediaViews();
        bool sound = !clip.Waits;
        var (length, position) = PlaceOf(clip);
        SetText(_mediaStatus, player != null ? ClipStatus(player)
            : _lengths?.Length is { Problem.Length: > 0 } failed ? UiText.Format(nameof(FrmMain), "MediaStateFailed", failed.Problem)
            : StateText(_mediaRowPlayed ? PlayState.Stopped : PlayState.Init));
        SetText(_mediaFile, DShowLib.IsCaptureSource(clip.File) ? SlotCameraName(clip.File) : clip.File);
        SetText(_mediaTime, $"{DShowLib.TimeText((int)position)} / {DShowLib.TimeText(length)}");
        (_mediaBar.Maximum, _mediaBar.Value, _mediaBar.Enabled) = (length, position, length > 0);
        _mediaRewind.Enabled = _mediaForward.Enabled = length > 0;
        _mediaStop.Enabled = player is { PlayingOrPaused: true };
        ShowPlayIcon(_mediaPlay, player is { ClipState: PlayState.Running });
        (_mediaMute.Enabled, _mediaVolume.Enabled, _mediaRepeat.Enabled) = (sound, sound, sound);
        _mediaMute.Checked = sound && (player?.ClipMuted ?? _mediaOptions.MediaMute > 0);
        _mediaRepeat.Checked = sound && (player?.ClipRepeats ?? _mediaOptions.MediaRepeat > 0);
        ToggleIcon(_mediaMute, _mediaMute.Checked ? "speaker_mute" : "speaker_2");
        ToggleIcon(_mediaRepeat, "arrow_repeat_all");
        int volume = player?.ClipVolume ?? _mediaOptions.MediaVolume;
        _mediaVolume.Value = sound ? volume : 0;
        SetText(_mediaVolumeText, sound ? volume.ToString() : "");
        SetText(_mediaFolder, Gf.Paths.MediaDir);
        SetText(_mediaCamera, UiText.Get(nameof(FrmMain), "LiveCamera") + " " + LiveCameraName());
        if (_mediaPage.Visible) return;
        _mediaPage.Visible = true;
        _mediaPage.BringToFront();
    }

    private static void SetText(Label label, string text)
    {
        if (label.Text != text) label.Text = text;
    }

    private static string StateText(PlayState state) => UiText.Get(nameof(FrmMain), state switch
    {
        PlayState.Running => "MediaStatePlaying",
        PlayState.Paused => "MediaStatePaused",
        PlayState.Stopped => "MediaStateStopped",
        _ => "MediaStateReady",
    });

    // A camera that shows nothing says why: it is not playing, whatever the player calls it.
    private static string ClipStatus(FrmLaunchMediaPlayer player) => CameraProblem(player) ?? StateText(player.ClipState);

    // (The operator's own pause or stop comes before it.)
    private static string CameraProblem(FrmLaunchMediaPlayer player) =>
        player is { CameraProblem.Length: > 0, ClipState: not (PlayState.Paused or PlayState.Stopped) } ? player.CameraProblem : null;

    private static void ShowPlayIcon(Button button, bool playing)
    {
        var icon = playing ? ("pause_circle", "\u2016") : ("play_circle", "\u25B6");
        if (!icon.Equals(button.Tag)) SetIcon(button, icon);
    }

    private void StyleMediaViews()
    {
        bool modern = IsModernUiActive;
        if (_mediaModern == modern) return;
        _mediaModern = modern;
        Color back = modern ? ModernUiPalette.Surface : SystemColors.Window, text = modern ? ModernUiPalette.TextPrimary : SystemColors.WindowText,
            second = modern ? ModernUiPalette.TextSecondary : SystemColors.WindowText, line = modern ? ModernUiPalette.Border : SystemColors.ControlDark;
        _mediaPage.BackColor = _mediaStrip.BackColor = back;
        _mediaStatus.ForeColor = _stripTitle.ForeColor = text;
        foreach (var label in new[] { _mediaFile, _mediaTime, _mediaVolumeText, _mediaFolderLabel, _mediaFolder, _mediaCamera, _stripSource, _stripStatus }) label.ForeColor = second;
        _mediaBar.FillColour = _mediaVolume.FillColour = modern ? ModernUiPalette.PreviewAccent : SystemColors.Highlight;
        foreach (var button in new ButtonBase[] { _mediaRewind, _mediaPlay, _mediaRestart, _mediaStop, _mediaForward, _mediaMute, _mediaRepeat, _stripPlay })
        {
            button.BackColor = back;
            button.FlatAppearance.BorderColor = line;
            button.FlatAppearance.MouseOverBackColor = modern ? ModernUiPalette.Hover : SystemColors.ControlLight;
            button.FlatAppearance.MouseDownBackColor = modern ? ModernUiPalette.Pressed : SystemColors.ControlLight;
            if (button is RailToggle) button.FlatAppearance.CheckedBackColor = modern ? ModernUiPalette.SelectionTint : SystemColors.ControlLight;
        }
        if (!modern) return;
        // The page's one filled button, as the next-send button (StyleNextSend).
        _mediaPlay.BackColor = _mediaPlay.FlatAppearance.BorderColor = ModernUiPalette.PreviewAccent;
        _mediaPlay.ForeColor = ModernUiPalette.OnAccent;
        _mediaPlay.FlatAppearance.MouseOverBackColor = _mediaPlay.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(ModernUiPalette.PreviewAccent, 0.1f);
        _mediaPlay.Tag = null; // (its icon in the fill's colour)
    }

    // ---- the output's media strip ----

    private void BuildMediaStrip()
    {
        _mediaStrip = new Panel { Name = "mediaStrip", Dock = DockStyle.Bottom, Visible = false };
        _mediaStrip.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlDark, 0, 0, _mediaStrip.Width, 0);
        // The live tool row's media button itself, with the clip's state for a picture.
        _stripPlay = IconButton("play_circle", "\u25B6", UiText.Get(nameof(FrmMain), "MediaStripTip"), (s, e) =>
        {
            Guard("pause or play the live media", () => OutputBtnMedia_Click(s, e));
            RefreshMediaViews();
        });
        _stripPlay.Name = "mediaStripPlay";
        _stripPlay.FlatAppearance.BorderSize = 1;
        _stripTitle = MediaLabel("mediaStripTitle");
        _stripTitle.Font = new Font(Font, FontStyle.Bold);
        _stripSource = MediaLabel("mediaStripSource");
        _stripStatus = MediaLabel("mediaStripStatus");
        _stripStatus.TextAlign = ContentAlignment.MiddleRight;
        _mediaStrip.Controls.AddRange([_stripPlay, _stripTitle, _stripSource, _stripStatus]);
        _mediaStrip.Layout += (_, _) => PlaceMediaStrip();
        panelOutputTop.Controls.Add(_mediaStrip);
    }

    private void PlaceMediaStrip()
    {
        int side = LogicalToDeviceUnits(6), pad = LogicalToDeviceUnits(5), line = _stripTitle.Font.Height + 1, width = _mediaStrip.ClientSize.Width;
        int height = 2 * line + 2 * pad;
        if (_mediaStrip.Height != height) _mediaStrip.Height = height;
        _stripPlay.SetBounds(side, (height - LogicalToDeviceUnits(26)) / 2, LogicalToDeviceUnits(30), LogicalToDeviceUnits(26));
        int left = _stripPlay.Right + side, room = Math.Max(0, width - left - side);
        // (its words as far as they need, at most half: a long file name must not push the title out)
        int status = Math.Min(room / 2, TextRenderer.MeasureText(_stripStatus.Text, _stripStatus.Font).Width + side);
        _stripTitle.SetBounds(left, pad, room - status, line);
        _stripSource.SetBounds(left, pad + line, room - status, line);
        _stripStatus.SetBounds(left + room - status, pad, status, 2 * line);
    }

    private void RefreshMediaStrip()
    {
        string media = Gf.Show.Running ? Gf.Show.MediaLocation : "";
        if (media == "")
        {
            _mediaStrip.Visible = false;
            return;
        }
        StyleMediaViews();
        bool camera = DShowLib.IsCaptureSource(media);
        string name = camera ? SlotCameraName(media) : Path.GetFileName(media);
        var player = LiveShow?.MediaPlayer is { } live && SameFile(live.ClipFile, media) ? live : null;
        SetText(_stripTitle, DShowLib.IsCaptureSource(Gf.LiveItem.Title) ? name : Gf.LiveItem.Title); // (a media row's title is its file's name)
        SetText(_stripSource, camera ? name : media);
        string status = StripStatus(player == null ? UiText.Get(nameof(FrmMain), "MediaStripReady") : ClipStatus(player), player?.ClipPosition ?? 0, player?.ClipSeconds ?? 0, name);
        if (CameraProblem(player) is { } problem) status = problem; // (it names the camera itself)
        if (_stripStatus.Text != status)
        {
            _stripStatus.Text = status;
            PlaceMediaStrip();
        }
        // The button pauses the app's own player before the show's (PausePlayMedia): its picture is of the one it acts on.
        ShowPlayIcon(_stripPlay, (_mediaPlayerWindow is { IsDisposed: false, InUse: true } own ? own : player) is { ClipState: PlayState.Running });
        // Docked before the lists that fill the area (docked from the back; a list sent to the back would take its room).
        if (panelOutputTop.Controls.GetChildIndex(_mediaStrip) != panelOutputTop.Controls.Count - 1)
            panelOutputTop.Controls.SetChildIndex(_mediaStrip, panelOutputTop.Controls.Count - 1);
        _mediaStrip.Visible = true;
    }

    /// <summary>"status pos/length | file": the time only of a clip whose length is known.</summary>
    internal static string StripStatus(string status, int position, int length, string name) =>
        (length > 0 ? $"{status} {DShowLib.TimeText(position)}/{DShowLib.TimeText(length)}" : status) + " | " + name;

    // ---- the cameras' names ----

    // Windows' list of the cameras, read when a name is first shown and after a device came or went.
    private CaptureDevice[] CamerasNow()
    {
        if (_camerasRead) return _cameras;
        _cameras = CaptureDevices.List();
        _camerasRead = true;
        foreach (var camera in _cameras) _cameraNames[camera.Path] = CaptureDevices.DisplayName(_cameras, camera.Path);
        return _cameras;
    }

    // The settings' live camera: its name, also while it is unplugged; its number while no name is known.
    private string LiveCameraName()
    {
        var present = CamerasNow();
        var chosen = Gf.MediaOutput;
        string path = !string.IsNullOrEmpty(chosen.CamDevicePath) ? chosen.CamDevicePath
            : chosen.CamNumber >= 1 && chosen.CamNumber <= present.Length ? present[chosen.CamNumber - 1].Path : "";
        if (_cameraNames.TryGetValue(path, out string name) && name != "") return name;
        return path != "" && !string.IsNullOrEmpty(chosen.CamDeviceName) ? chosen.CamDeviceName : chosen.CamNumber.ToString();
    }

    // The camera "<<Capture>>n" means: the device bound to that number (nothing is bound here, as CaptureDevices.ForSlot does).
    private string SlotCameraName(string media)
    {
        int slot = Math.Clamp(DataUtil.StringToInt(DataUtil.Mid(media, "<<Capture>>".Length)), 1, CaptureDevices.Slots);
        var bound = Gf.MediaOutput.CaptureSlotPaths;
        string path = CaptureDevices.SlotDevices(CamerasNow(), bound)[slot - 1]?.Path ?? bound[slot - 1] ?? "";
        return _cameraNames.TryGetValue(path, out string name) && name != "" ? name : CaptureDevices.UnknownName(slot);
    }
}
