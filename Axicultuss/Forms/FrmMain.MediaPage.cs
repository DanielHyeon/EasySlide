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
using DirectShowLib;

namespace Axicultus;

/// <summary>
/// a140: the media page over the Preview page (a media item chosen) and the media strip under the live lyrics (the live item
/// has media; with no show the clip on the output or the output item's, a141), as in the WPF app. The two players stay as they are: the app's own (_mediaPlayerWindow) and the show's. While a
/// clip plays or is paused the page is that clip's, whatever row is chosen; else it is the chosen row's. Both are read again on
/// the flasher's tick. No part takes the keyboard.
/// </summary>
public partial class FrmMain
{
    private const int MediaSeekSeconds = 5;

    private Panel _mediaPage, _mediaStrip;
    private Label _mediaStatus, _mediaFile, _mediaTime, _mediaVolumeText, _mediaBalanceText, _mediaFolderLabel, _mediaFolder, _mediaCamera;
    private Label _volumeIcon, _balanceLeft, _balanceRight;
    private Label _stripTitle, _stripSource, _stripStatus;
    private MediaSlider _mediaBar, _mediaVolume, _mediaBalance;
    private Panel _mediaButtons;
    private Button _mediaRewind, _mediaPlay, _mediaRestart, _mediaStop, _mediaForward, _stripPlay;
    private RailToggle _mediaMute, _mediaRepeat;
    private (bool Modern, bool Play)? _mediaLook; // the look the page has now, and whether its play button is on
    private string _mediaShown = ""; // the file the page names
    private string _stripItem = ""; // the clip the strip names (LiveItemKey)
    private object _outputMediaOf; // what _outputMedia was looked up for
    private string _outputMedia = "";
    // The chosen row's clip while it is not loaded: the row's options, then what the page changed. Stored nowhere.
    private string _mediaRow;
    private SongFormat _mediaOptions = new();
    private bool _mediaRowPlayed;
    private double _mediaStart; // where its next play starts, in seconds
    private (string Row, double Start) _kept; // the same for the item on the output, while the page's row has moved on (KeepPlace)
    // The live row's video that another item set aside, paused or moved after its stop: its next play goes on there (a141, as Axicultus,
    // whose one player keeps it loaded). File null: none.
    private (string File, double Start, PlayState State) _aside;
    private (string File, string Text) _failed; // the app's own clip that broke off, and what is told of it
    private MediaLengthReader _lengths;

    // The page's clip: loaded in a player, the show's (Live) or the app's own; Player null: the chosen row's, not loaded.
    // Waits: another clip is loaded; the bar and the switches are off then, so that no one takes them for that clip's.
    // Row: the list's row it was started for (two rows may have one file). Options: the output item's, for a play by the strip.
    private readonly record struct PageClip(string File, FrmLaunchMediaPlayer Player, bool Live, bool Waits, int Row, SongFormat Options = null);

    private static bool SameFile(string one, string other) => string.Equals(one, other, StringComparison.OrdinalIgnoreCase);

    private PageClip ClipOfPage()
    {
        string row = Gf.PreviewItem.Type == "M" ? Gf.PreviewItem.ItemID : "";
        List<PageClip> loaded = [];
        if (_mediaPlayerWindow is { IsDisposed: false, InUse: true } own) loaded.Add(new(own.ClipFile, own, false, false, MediaPlayerRow));
        if (Gf.Show.Running && LiveShow?.MediaPlayer is { } live) loaded.Add(new(live.ClipFile, live, true, false, Gf.LiveItem.CurItemNo));
        var inPlay = loaded.Where(clip => clip.Player.PlayingOrPaused || clip.Player.HasCamera).ToList(); // (a stopped camera has the page until another row is chosen)
        foreach (var clip in inPlay.Where(clip => SameFile(clip.File, row)).Concat(inPlay).Concat(loaded.Where(clip => SameFile(clip.File, row))))
            return clip;
        return new(row, null, false, !IsAside(row) && (loaded.Count > 0 || _aside.File != null), Gf.PreviewItem.CurItemNo);
    }

    private bool IsAside(string file) => _aside.File != null && SameFile(_aside.File, file);

    /// <summary>Another item than a media row is sent: a live row's video that is paused, or stands where it was moved to, waits for its row (a141).</summary>
    internal void SetLiveClipAside(FrmLaunchMediaPlayer clip)
    {
        if (clip == null || Gf.LiveItem.Type != "M" || DShowLib.IsCaptureSource(clip.ClipFile) || Gf.IsAudioFile(clip.ClipFile)) return;
        if (clip.ClipState == PlayState.Paused || (clip.ClipState == PlayState.Stopped && clip.ClipPlace > 0)) _aside = (clip.ClipFile, clip.ClipPlace, clip.ClipState);
    }

    /// <summary>The live camera has the player: the operator's sound ends, and no place is kept (a141, as Axicultus' one player).</summary>
    internal void CameraTakesPlayer()
    {
        EndSound();
        (_kept, _aside, _mediaStart) = (default, default, 0);
    }

    internal static (int, int, int, int, int) MediaOptionsOf(SongFormat format) =>
        format == null ? (100, 0, 0, 0, 0) : (format.MediaVolume, format.MediaBalance, format.MediaMute, format.MediaRepeat, format.MediaWidescreen);

    /// <summary>What the page changed on the chosen row holds for its send too (a141).</summary>
    internal void GivePageOptions(FrmLaunchMediaPlayer player, SongSettings item)
    {
        if (item.Type != "M" || !IsPageRow(RowKey(item.ItemID, item.CurItemNo)) || MediaOptionsOf(_mediaOptions) == MediaOptionsOf(Gf.PreviewItem.Format)) return;
        GiveOptions(player, _mediaOptions);
    }

    private static void GiveOptions(FrmLaunchMediaPlayer player, SongFormat options)
    {
        player.SetClipVolume(options.MediaVolume);
        player.SetClipBalance(options.MediaBalance);
        if (player.ClipMuted != options.MediaMute > 0) player.ToggleStandaloneMute();
        if (player.ClipRepeats != options.MediaRepeat > 0) player.ToggleRepeat();
    }

    /// <summary>Why a clip broke off, for the operator.</summary>
    internal static string ClipErrorText(FrmLaunchMediaPlayer clip) => UiText.Format(nameof(FrmMain), "MediaStateFailed",
        DsError.GetErrorText(clip.ClipError)?.Trim() is { Length: > 0 } text ? text : $"0x{clip.ClipError:X8}");

    // ---- the page ----

    private void BuildMediaPage()
    {
        _mediaPage = new Panel { Name = "mediaPage", Dock = DockStyle.Fill, Visible = false, AutoScroll = true };
        _mediaStatus = MediaLabel("mediaStatus", ellipsis: false);
        _mediaStatus.Font = new Font(Font.FontFamily, Font.Size * 12 / 11, FontStyle.Bold); // (the WPF page's sizes: 12 beside a text of 11)
        _mediaFile = MediaLabel("mediaFile");
        _mediaTime = MediaLabel("mediaTime");
        _mediaTime.Font = new Font(Font.FontFamily, Font.Size * 12 / 11);
        _mediaTime.TextAlign = ContentAlignment.MiddleCenter;
        _mediaBar = new MediaSlider { Name = "mediaBar" };
        _mediaBar.AccessibleName = UiText.Get(nameof(FrmMain), "MediaPosition");
        // The clip moves once, when the hand lets go, and only when it is still the clip the bar was of.
        _mediaBar.Released += seconds => OnPageClip("move the clip", clip => MoveClip(clip, seconds));

        _mediaButtons = new Panel { Name = "mediaButtons" };
        _mediaRewind = PageButton("mediaRewind", "rewind", "\u23EA", "MediaRewindTip", clip => MoveClip(clip, PlaceOf(clip).Position - MediaSeekSeconds));
        _mediaPlay = PageButton("mediaPlay", "play_circle", "\u25B6", "MediaPlayPauseTip", PlayOrPause, "MediaPlayPauseName");
        _mediaRestart = PageButton("mediaRestart", "arrow_counterclockwise", "\u21BA", "MediaRestartTip", clip => PlayFrom(clip, 0));
        _mediaStop = PageButton("mediaStop", "stop", "\u25A0", "MediaStopTip", StopClip, "MediaStopName");
        _mediaForward = PageButton("mediaForward", "fast_forward", "\u23E9", "MediaForwardTip", clip => MoveClip(clip, PlaceOf(clip).Position + MediaSeekSeconds));
        _mediaMute = PageToggle("mediaMute", "MediaMute", "MediaMuteTip", "MediaMuteName", clip =>
        {
            if (clip.Live) LiveShow.ToggleLiveVideoMute();
            else if (clip.Player != null) clip.Player.ToggleStandaloneMute();
            else _mediaOptions.MediaMute = 1 - _mediaOptions.MediaMute;
        });
        _mediaVolume = new MediaSlider { Name = "mediaVolume", Maximum = 100 };
        _mediaVolume.Dragged += volume => OnPageClip("change the volume", clip =>
        {
            if (clip.Player != null) clip.Player.SetClipVolume((int)Math.Round(volume));
            else _mediaOptions.MediaVolume = (int)Math.Round(volume);
        });
        _mediaVolumeText = MediaLabel("mediaVolumeText");
        _mediaBalance = new MediaSlider { Name = "mediaBalance", Minimum = -100, Maximum = 100, Step = 10 };
        _mediaBalance.Dragged += balance => OnPageClip("change the balance", clip =>
        {
            if (clip.Player != null) clip.Player.SetClipBalance((int)Math.Round(balance));
            else _mediaOptions.MediaBalance = (int)Math.Round(balance);
        });
        _mediaBalanceText = MediaLabel("mediaBalanceText");
        _volumeIcon = MediaLabel("mediaVolumeIcon", ellipsis: false);
        _balanceLeft = MediaLabel("mediaBalanceLeft", ellipsis: false);
        _balanceRight = MediaLabel("mediaBalanceRight", ellipsis: false);
        (_balanceLeft.Text, _balanceRight.Text) = (UiText.Get(nameof(FrmMain), "MediaBalanceLeft"), UiText.Get(nameof(FrmMain), "MediaBalanceRight"));
        foreach (var label in new[] { _volumeIcon, _balanceLeft, _balanceRight }) label.TextAlign = label.ImageAlign = ContentAlignment.MiddleCenter;
        foreach (var (part, tip) in new (Control, string)[] { (_volumeIcon, "MediaVolume"), (_mediaVolume, "MediaVolume"), (_mediaVolumeText, "MediaVolume"),
            (_balanceLeft, "MediaBalance"), (_mediaBalance, "MediaBalance"), (_balanceRight, "MediaBalance"), (_mediaBalanceText, "MediaBalance") })
            toolTip1.SetToolTip(part, UiText.Get(nameof(FrmMain), tip));
        (_mediaVolume.AccessibleName, _mediaBalance.AccessibleName) = (UiText.Get(nameof(FrmMain), "MediaVolume"), UiText.Get(nameof(FrmMain), "MediaBalanceName"));
        _mediaVolumeText.TextAlign = _mediaBalanceText.TextAlign = ContentAlignment.MiddleRight;
        void ShowVolumeIcon() => _volumeIcon.Image = ModernIcons.Get("speaker_2", ModernIconStyle.Regular, _volumeIcon.LogicalToDeviceUnits(16), SystemColors.ControlText);
        ShowVolumeIcon();
        _volumeIcon.DpiChangedAfterParent += (_, _) => ShowVolumeIcon();
        _mediaRepeat = PageToggle("mediaRepeat", "MediaLoop", "MediaLoopTip", "MediaLoopName", clip =>
        {
            if (clip.Player != null) clip.Player.ToggleRepeat();
            else _mediaOptions.MediaRepeat = 1 - _mediaOptions.MediaRepeat;
        });
        _mediaButtons.Controls.AddRange([_mediaRewind, _mediaPlay, _mediaRestart, _mediaStop, _mediaForward, _mediaMute, _mediaRepeat,
            _volumeIcon, _mediaVolume, _mediaVolumeText, _balanceLeft, _mediaBalance, _balanceRight, _mediaBalanceText]);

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

    // The rows of controls, none of which wraps: the five buttons, equally wide; mute and repeat; the volume; the balance.
    // The two sliders start and end at the same place.
    private void PlaceMediaButtons(int width)
    {
        int gap = LogicalToDeviceUnits(8), height = LogicalToDeviceUnits(28), top = 0;
        int each = Math.Clamp((width - 4 * gap) / 5, 1, LogicalToDeviceUnits(90)), left = 0;
        foreach (var button in new Control[] { _mediaRewind, _mediaPlay, _mediaRestart, _mediaStop, _mediaForward })
        {
            button.SetBounds(left, top, each, height);
            left += each + gap;
        }
        top += height + gap;
        int half = Math.Max(1, (width - gap) / 2);
        _mediaMute.SetBounds(0, top, Math.Min(half, _mediaMute.PreferredSize.Width), height);
        _mediaRepeat.SetBounds(_mediaMute.Right + gap, top, Math.Min(half, _mediaRepeat.PreferredSize.Width), height);
        int side = LogicalToDeviceUnits(20), number = LogicalToDeviceUnits(36), track = Math.Max(1, width - 2 * side - number);
        foreach (var (before, slider, after, value) in new (Control, Control, Control, Control)[] { (_volumeIcon, _mediaVolume, null, _mediaVolumeText), (_balanceLeft, _mediaBalance, _balanceRight, _mediaBalanceText) })
        {
            top += height + gap;
            before.SetBounds(0, top, side, height);
            slider.SetBounds(side, top, track, height);
            after?.SetBounds(side + track, top, side, height);
            value.SetBounds(2 * side + track, top, number, height);
        }
    }

    // accessible: its name for a screen reader when the tip tells keys too.
    private Button PageButton(string name, string icon, string fallback, string tip, Action<PageClip> act, string accessible = null)
    {
        var button = IconButton(icon, fallback, UiText.Get(nameof(FrmMain), tip), (_, _) => OnPageClip(name, act));
        button.Name = name;
        if (accessible != null) button.AccessibleName = UiText.Get(nameof(FrmMain), accessible);
        button.FlatAppearance.BorderSize = 1;
        return button;
    }

    private RailToggle PageToggle(string name, string text, string tip, string accessible, Action<PageClip> act)
    {
        var toggle = new RailToggle
        {
            Name = name, Text = UiText.Get(nameof(FrmMain), text), FlatStyle = FlatStyle.Flat, UseMnemonic = false,
            TextImageRelation = TextImageRelation.ImageBeforeText, TextAlign = ContentAlignment.MiddleCenter,
        };
        SetTip(toggle, tip);
        toggle.AccessibleName = UiText.Get(nameof(FrmMain), accessible);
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
    // A low pane scrolls: by the wheel and the scroll bar, neither of which takes the keyboard.
    private void PlaceMediaPage()
    {
        int pad = LogicalToDeviceUnits(12), gap = LogicalToDeviceUnits(8), line = _mediaPage.Font.Height + 2, bar = LogicalToDeviceUnits(20);
        int width = _mediaPage.Width - 2 * pad;
        int StatusHeight() => TextRenderer.MeasureText(_mediaStatus.Text + " ", _mediaStatus.Font, new Size(width, 0), TextFormatFlags.WordBreak).Height;
        int buttons = LogicalToDeviceUnits(4 * 28 + 3 * 8);
        int Needed() => pad + StatusHeight() + 2 + line + gap + bar + 2 * line + buttons + 3 * line + 2 * gap + pad;
        int needed = Needed();
        if (needed > _mediaPage.Height)
        {
            width -= SystemInformation.VerticalScrollBarWidth;
            needed = Needed();
        }
        if (width <= 0) return;
        var scroll = needed > _mediaPage.Height ? new Size(0, needed) : Size.Empty;
        if (_mediaPage.AutoScrollMinSize != scroll) _mediaPage.AutoScrollMinSize = scroll;
        int start = _mediaPage.AutoScrollPosition.Y, top = start + pad;
        void Down(Control part, int height, int after)
        {
            part.SetBounds(pad, top, width, height);
            top += height + after;
        }
        Down(_mediaStatus, StatusHeight(), 2);
        Down(_mediaFile, line, gap);
        Down(_mediaBar, bar, 0);
        int foot = start + Math.Max(needed, _mediaPage.Height) - pad;
        _mediaCamera.SetBounds(pad, foot - line, width, line);
        _mediaFolder.SetBounds(pad, foot - 2 * line - gap / 2, width, line);
        _mediaFolderLabel.SetBounds(pad, foot - 3 * line - gap / 2, width, line);
        _mediaButtons.SetBounds(pad, _mediaFolderLabel.Top - gap - buttons, width, buttons);
        PlaceMediaButtons(width);
        _mediaTime.SetBounds(pad, top, width, Math.Max(line, _mediaButtons.Top - top));
    }

    // One command of the page, on the clip it names: a page that named another one (it changed since the last tick) is read again only.
    // (then the keyboard is the preview's, as in Axicultus: no key repeats the click)
    private void OnPageClip(string action, Action<PageClip> act)
    {
        Guard(action, () =>
        {
            var clip = ClipOfPage();
            if (SameFile(clip.File, _mediaShown)) act(clip);
        });
        flowLayoutPreviewLyrics.Focus();
        RefreshMediaViews();
    }

    private void PlayOrPause(PageClip clip)
    {
        if (clip.Player is { PlayingOrPaused: true })
        {
            // (the same as the output's media button and the keys)
            if (clip.Live) RemoteControlLiveShow(LiveShowAction.Remote_MediaItemPausePlay);
            else clip.Player.PausePlayOrRestart();
        }
        else PlayFrom(clip, clip.Player?.NextPlace ?? (IsAside(clip.File) ? _aside.Start : _mediaStart));
    }

    private void PlayFrom(PageClip clip, double start)
    {
        bool sound = clip.Player == null ? !VideoOnScreen && Gf.IsAudioFile(clip.File) : clip.Player.UnseenFile != null;
        // What starts on the output asks as "play on the output monitor", a file from outside the order as its sending; a sound
        // file's own playing asks nothing, as its row's double click.
        // (not a strip's play of a clip that is not loaded: StripPlayOrPause has asked, for the output's item)
        if (clip.Options == null || clip.Player != null)
            if (!sound && !(clip.Player == null ? MaySendPreview() : Licence.Allows(LicenceAction.SendOrderItem))) return;
        if (!Gf.MediaIsThere(clip.File))
        {
            TellMediaMissing(clip.File, clip.Live || clip.Options != null ? "OutputMediaNotFound" : "MediaFileNotFound");
            return;
        }
        if (clip.Player is { BrokenOff: true } && clip.Live)
        {
            LiveShow.PlayLiveMediaAgain(); // (opened anew, and shown)
            return;
        }
        if (clip.Player != null)
        {
            clip.Player.PlayFrom(start);
            if (!clip.Player.PlayingOrPaused) TellNotOpened(clip.File);
            else if (clip.Live) LiveShow.ShowRowsCamera(); // (a stopped one may be hidden)
            return;
        }
        if (IsLiveItemsOwn(clip.File))
        {
            PlayLiveItemsOwn(clip.File, clip.Options ?? _mediaOptions, start);
            return;
        }
        var options = clip.Options ?? _mediaOptions;
        if (sound)
        {
            if (!PlaySoundFile(clip.File, options, start)) TellNotOpened(clip.File);
        }
        else PlayMediaOnOutputMonitor(clip.File, options, start, pages: true);
        // (it did not start: the output is "None", or a file it cannot open; the operator's sound may still play)
        if (_mediaPlayerWindow is not { IsDisposed: false, InUse: true } || !SameFile(_mediaPlayerWindow.ClipFile, clip.File)) return;
        SetMediaPlayerRow(clip.Row);
        if (clip.Options == null) (_mediaRowPlayed, _mediaStart) = (true, 0);
        else TakeMediaStart(Gf.OutputItem);
    }

    private static string RowKey(string file, int row) => $"{file}|{row}|";

    private bool IsPageRow(string key) => key != null && _mediaRow?.StartsWith(key, StringComparison.OrdinalIgnoreCase) == true;

    // Where a media row's next play starts, in seconds: the place the bar shows (a141). It is that of its file's clip in the app's own
    // player, or of the one set aside, whichever row that was; else the place set for a play to come. 0 without one.
    private double PlaceSet(string file, int row)
    {
        if (PlaceOfOwn(file) is { } place) return place;
        if (IsAside(file)) return _aside.Start;
        string key = RowKey(file, row);
        if (IsPageRow(key)) return _mediaStart;
        return SameFile(_kept.Row, key) ? _kept.Start : 0;
    }

    private double? PlaceOfOwn(string file) =>
        _mediaPlayerWindow is { IsDisposed: false, InUse: true, PlayingOrPaused: true } own && SameFile(own.ClipFile, file) ? own.ClipPlace : null;

    /// <summary>Whether the operator's own sound is this file, playing or paused; else Stopped.</summary>
    internal PlayState StateOfSound(string file) => PlaceOfOwn(file) != null ? _mediaPlayerWindow.ClipState : PlayState.Stopped;

    /// <summary>Keeps a media row's place for its next play while the page's row moves on or the player that has it open is closed (a141).</summary>
    internal void KeepPlace(string file, int row)
    {
        string key = RowKey(file, row);
        _kept = (key, PlaceSet(file, row));
        if (IsPageRow(key)) _mediaStart = _kept.Start;
    }

    /// <summary>Where this item's play starts, in seconds; 0 without a place set. It is used up by asking (a141).</summary>
    internal double TakeMediaStart(SongSettings item)
    {
        string own = item.Type == "M" ? "" : Gf.GetMediaLocation(item);
        double start = item.Type == "M" ? PlaceSet(item.ItemID, item.CurItemNo) : PlaceOfOwn(own) ?? (IsAside(own) ? _aside.Start : 0); // (a song's: its sound the operator plays already, or another row's play of it)
        if (IsPageRow(RowKey(item.ItemID, item.CurItemNo))) _mediaStart = 0;
        (_kept, _aside) = (default, default);
        return start;
    }

    private void PlaceUsed(string file, int row)
    {
        string key = RowKey(file, row);
        if (IsPageRow(key)) _mediaStart = 0;
        if (SameFile(_kept.Row, key)) _kept = default;
    }

    // The output item's row has another number after a list edit: its place goes with it, and the row that has the old one gets none.
    private void MoveKeptPlace(int from, int to)
    {
        if (from == to) return;
        var (old, now) = (RowKey(Gf.OutputItem.ItemID, from), RowKey(Gf.OutputItem.ItemID, to));
        if (IsPageRow(old)) _mediaStart = 0;
        if (SameFile(_kept.Row, old)) _kept.Row = now;
        if (IsPageRow(_kept.Row)) _mediaStart = _kept.Start;
    }

    private void StopClip(PageClip clip)
    {
        if (clip.Player == null)
        {
            if (!IsAside(clip.File)) return;
            (_aside, _mediaStart, _mediaRowPlayed) = (default, 0, false);
        }
        else if (!clip.Live) RunMediaKey(VideoOnScreen ? MediaKeyAction.StopPlaying : MediaKeyAction.StopSound);
        else if (clip.Player.Visible || clip.Player.HasCamera) LiveShow.StopLiveVideo();
        else RemoteControlLiveShow(LiveShowAction.Remote_SoundStop);
    }

    private void MoveClip(PageClip clip, double seconds)
    {
        if (!IsOpen(clip))
        {
            // (where its next play starts: nothing is opened or moved for it)
            double start = Math.Clamp(seconds, 0, PlaceOf(clip).Length);
            if (clip.Player != null) clip.Player.NextStart = start;
            if (IsAside(clip.File)) _aside.Start = start;
            _mediaStart = start;
            if (IsPageRow(_kept.Row)) _kept.Start = start;
            return;
        }
        clip.Player.Seek(seconds);
        if (!clip.Live) return;
        // An item that is as long as its clip ends with it, wherever the clip was moved to; slides that change by a gap keep their time.
        // (paused at its very end it still waits: the clip's place is taken when it is played on)
        int last = Math.Max(0, clip.Player.ClipSeconds - (clip.Player.ClipState == PlayState.Paused ? 1 : 0));
        if (Gf.Show.MediaRotates) Gf.Show.MediaMovedTo(Math.Clamp(seconds, 0, last), DateTime.Now);
        else Gf.Show.MediaDoRotate = false;
    }

    // Whether a player has the clip's file open: after a stop it has not.
    private static bool IsOpen(PageClip clip) => clip.Player is { } player && (player.PlayingOrPaused || player.ClipSeconds > 0);

    // The clip's length and place in seconds. Of a file no player has open: read apart from them, and where its next play starts.
    private (int Length, double Position) PlaceOf(PageClip clip)
    {
        if (IsOpen(clip))
        {
            if (_lengths?.Length is { Problem.Length: > 0 }) _lengths.Ask(null); // (read again after its stop: the file may be there now)
            return (clip.Player.ClipSeconds, clip.Player.ClipSeconds > 0 ? clip.Player.ClipPosition : 0);
        }
        if (clip.File == "" || DShowLib.IsCaptureSource(clip.File)) return (0, 0);
        _lengths ??= new MediaLengthReader(MediaLength.Read, RefreshMediaViews);
        _lengths.Ask(clip.File);
        int length = (int)(_lengths.Length?.Seconds ?? 0); // (whole seconds, as the player tells it)
        return (length, length == 0 ? 0 : clip.Player?.NextStart ?? (IsAside(clip.File) ? _aside.Start : _mediaStart));
    }

    // ---- what they show ----

    private void RefreshMediaViews()
    {
        if (_mediaStrip == null || MainFormClosing) return;
        Guard("refresh the media page", RefreshMediaPage);
        Guard("refresh the media strip", RefreshMediaStrip);
        if (_liveCameraMenu != null && _liveCameraMenu.Checked != IsCameraOn) Guard("show the live camera's state", SyncLiveCameraUi); // (a row's camera)
    }

    private (string Item, int Number, ListViewItem Row) _previewRow; // the chosen row at the last tick, of whatever kind

    private void RefreshMediaPage()
    {
        // Another row was chosen: Axicultus' one player goes to it, but from a clip that plays, is paused or stands on the output.
        // (a list edit may give it another number: it is still that row)
        var chosen = (Item: Gf.PreviewItem.Type + Gf.PreviewItem.ItemID, Number: Gf.PreviewItem.CurItemNo, Row: ListRow(Gf.PreviewItem.CurItemNo));
        bool another = chosen.Item != _previewRow.Item || (chosen.Number != _previewRow.Number && (chosen.Row == null || chosen.Row != _previewRow.Row));
        _previewRow = chosen;
        if (another)
        {
            _soundOver = default;
            if (Gf.Show.Running && LiveShow is { HasClipInUse: false, RowsCameraOn: false } && !SameFile(Gf.Show.MediaLocation, Gf.PreviewItem.ItemID)) LiveShow.LetClipGo();
            else if (LiveShow?.StoppedCamera is { } camera && !SameFile(camera, Gf.PreviewItem.ItemID)) LiveShow.LetClipGo();
        }
        // The row's options as they are now: another row, or options changed on it, bring theirs. null: no media row.
        var format = Gf.PreviewItem.Format;
        string row = Gf.PreviewItem.Type != "M" || Gf.PreviewItem.ItemID == "" ? null
            : $"{Gf.PreviewItem.ItemID}|{Gf.PreviewItem.CurItemNo}|{format.MediaVolume}|{format.MediaBalance}|{format.MediaMute}|{format.MediaRepeat}|{format.MediaWidescreen}";
        if (row != _mediaRow)
        {
            (_mediaRow, _mediaRowPlayed, _failed) = (row, false, default);
            if (row != null && !IsAside(Gf.PreviewItem.ItemID)) _aside = default; // (another row takes the player)
            _mediaStart = IsPageRow(_kept.Row) ? _kept.Start : 0; // (back on the output's item: its place is still kept)
            // (a stopped clip's too: its next play, by the strip or a key, would start there with nothing on the page to tell it)
            foreach (var stopped in new[] { _mediaPlayerWindow, LiveShow?.MediaPlayer }) if (stopped != null) stopped.NextStart = SameFile(stopped.ClipFile, Gf.PreviewItem.ItemID) ? _mediaStart : 0;
            _mediaPage.AutoScrollPosition = Point.Empty;
            _lengths?.Ask(null); // (read again: the file may be another one now)
            if (row != null) _mediaOptions = new SongFormat { MediaVolume = format.MediaVolume, MediaBalance = format.MediaBalance, MediaMute = format.MediaMute, MediaRepeat = format.MediaRepeat, MediaWidescreen = format.MediaWidescreen };
        }
        // Whatever started a row's clip, the row's place is used up. (the live one: the row it was loaded for)
        if (_mediaPlayerWindow is { IsDisposed: false, InUse: true, PlayingOrPaused: true } own) PlaceUsed(own.ClipFile, MediaPlayerRow);
        if (LiveShow?.MediaPlayer is { PlayingOrPaused: true } live) PlaceUsed(live.ClipFile, Gf.Show.MediaRow);
        if (_aside.File != null && !WorshipListItems.Items.Cast<ListViewItem>().Any(item => SameFile(item.SubItems[1].Text, "M" + _aside.File))) _aside = default; // (its row is gone)
        if (row == null || !IndradioButtonText.Checked)
        {
            _mediaPage.Visible = false;
            _mediaBar.CancelDrag();
            if (_lengths is { Length: null }) _lengths.Ask(null); // (nothing is read for a page that is not shown)
            return;
        }
        var clip = ClipOfPage();
        var player = clip.Player;
        if (clip.Waits) _mediaStart = 0; // (what is played took its place too)
        if (!SameFile(clip.File, _mediaShown))
        {
            _mediaShown = clip.File;
            _mediaBar.CancelDrag();
            _mediaVolume.CancelDrag();
            _mediaBalance.CancelDrag();
            _mediaPage.AutoScrollPosition = Point.Empty;
        }
        if (player != null && SameFile(clip.File, Gf.PreviewItem.ItemID) && clip.Row == Gf.PreviewItem.CurItemNo)
        {
            // (kept as the page left them for the next play of this row: a sound that ends is no longer loaded)
            (_mediaRowPlayed, _mediaStart) = (true, player.NextStart);
            (_mediaOptions.MediaVolume, _mediaOptions.MediaBalance) = (player.ClipVolume, player.ClipBalance);
            (_mediaOptions.MediaMute, _mediaOptions.MediaRepeat) = (player.ClipMuted ? 1 : 0, player.ClipRepeats ? 1 : 0);
        }
        var (length, position) = PlaceOf(clip);
        // A file that is not there or cannot be opened: a play would only fail, over the output for a video.
        string problem = player == null ? _lengths?.Length?.Problem ?? "" : "";
        bool failed = problem != "", sound = !clip.Waits && !failed;
        string status = player != null ? ClipStatus(player)
            : failed ? UiText.Format(nameof(FrmMain), "MediaStateFailed", problem)
            : SameFile(_failed.File, clip.File) ? _failed.Text
            : IsAside(clip.File) ? StateText(_aside.State)
            : clip.Waits ? StateText(PlayState.Init)
            : StateText(_mediaRowPlayed ? PlayState.Stopped : PlayState.Init);
        if (_mediaStatus.Text != status)
        {
            _mediaStatus.Text = status;
            _mediaPage.PerformLayout(); // (a long one takes more lines)
        }
        SetText(_mediaFile, DShowLib.IsCaptureSource(clip.File) ? CaptureDevices.SlotName(clip.File) : clip.File);
        SetText(_mediaTime, $"{DShowLib.TimeText((int)position)} / {DShowLib.TimeText(length)}");
        (_mediaBar.Maximum, _mediaBar.Value, _mediaBar.Enabled) = (length, position, length > 0 && !clip.Waits);
        _mediaRewind.Enabled = _mediaForward.Enabled = _mediaBar.Enabled;
        _mediaPlay.Enabled = _mediaRestart.Enabled = !failed;
        StyleMediaViews();
        _mediaStop.Enabled = player is { PlayingOrPaused: true } || (player == null && _aside.State == PlayState.Paused && IsAside(clip.File)); // (a camera that is waited for: the waiting)
        ShowPlayIcon(_mediaPlay, player is { ClipState: PlayState.Running });
        (_mediaMute.Enabled, _mediaVolume.Enabled, _mediaBalance.Enabled, _mediaRepeat.Enabled) = (sound, sound, sound, sound);
        _mediaMute.Checked = sound && (player?.ClipMuted ?? _mediaOptions.MediaMute > 0);
        _mediaRepeat.Checked = sound && (player?.ClipRepeats ?? _mediaOptions.MediaRepeat > 0);
        ToggleIcon(_mediaMute, _mediaMute.Checked ? "speaker_mute" : "speaker_2");
        ToggleIcon(_mediaRepeat, "arrow_repeat_all");
        int volume = player?.ClipVolume ?? _mediaOptions.MediaVolume;
        _mediaVolume.Value = sound ? volume : 0;
        SetText(_mediaVolumeText, sound ? volume.ToString() : "");
        int balance = DShowLib.CentredBalance(player?.ClipBalance ?? _mediaOptions.MediaBalance);
        _mediaBalance.Value = sound ? balance : 0;
        SetText(_mediaBalanceText, sound ? balance.ToString() : "");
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

    // A camera that shows nothing says why (a stop clears it, a pause goes before it): neither "playing" nor "stopped" would tell the operator.
    private static string ClipStatus(FrmLaunchMediaPlayer player) => player.BrokenOff ? ClipErrorText(player)
        : player.ClipState == PlayState.Running && player.CameraProblem != "" ? player.CameraProblem : StateText(player.ClipState);

    private static void ShowPlayIcon(Button button, bool playing)
    {
        var icon = playing ? ("pause_circle", "\u2016") : ("play_circle", "\u25B6");
        if (!icon.Equals(button.Tag)) SetIcon(button, icon);
    }

    private void StyleMediaViews()
    {
        bool modern = IsModernUiActive;
        if (_mediaLook == (modern, _mediaPlay.Enabled)) return;
        _mediaLook = (modern, _mediaPlay.Enabled);
        Color back = modern ? ModernUiPalette.Surface : SystemColors.Window, text = modern ? ModernUiPalette.TextPrimary : SystemColors.WindowText,
            second = modern ? ModernUiPalette.TextSecondary : SystemColors.WindowText, line = modern ? ModernUiPalette.Border : SystemColors.ControlDark;
        _mediaPage.BackColor = _mediaStrip.BackColor = back;
        _mediaStatus.ForeColor = _stripTitle.ForeColor = text;
        foreach (var label in new[] { _mediaFile, _mediaTime, _mediaVolumeText, _mediaBalanceText, _balanceLeft, _balanceRight, _mediaFolderLabel, _mediaFolder, _mediaCamera, _stripSource, _stripStatus }) label.ForeColor = second;
        _mediaBar.FillColour = _mediaVolume.FillColour = _mediaBalance.FillColour = modern ? ModernUiPalette.PreviewAccent : SystemColors.Highlight;
        foreach (var button in new ButtonBase[] { _mediaRewind, _mediaPlay, _mediaRestart, _mediaStop, _mediaForward, _mediaMute, _mediaRepeat, _stripPlay })
        {
            button.BackColor = back;
            button.FlatAppearance.BorderColor = line;
            button.FlatAppearance.MouseOverBackColor = modern ? ModernUiPalette.Hover : SystemColors.ControlLight;
            button.FlatAppearance.MouseDownBackColor = modern ? ModernUiPalette.Pressed : SystemColors.ControlLight;
            if (button is RailToggle) button.FlatAppearance.CheckedBackColor = modern ? ModernUiPalette.SelectionTint : SystemColors.ControlLight;
        }
        (_mediaPlay.ForeColor, _mediaPlay.Tag) = (text, null); // (no Tag: its icon is drawn again, in the fill's colour)
        if (!modern || !_mediaPlay.Enabled) return;
        // The page's one filled button while there is something to play, as the next-send button (StyleNextSend).
        _mediaPlay.BackColor = _mediaPlay.FlatAppearance.BorderColor = ModernUiPalette.PreviewAccent;
        _mediaPlay.ForeColor = ModernUiPalette.OnAccent;
        _mediaPlay.FlatAppearance.MouseOverBackColor = _mediaPlay.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(ModernUiPalette.PreviewAccent, 0.1f);
    }

    // ---- the output's media strip ----

    private void BuildMediaStrip()
    {
        _mediaStrip = new Panel { Name = "mediaStrip", Dock = DockStyle.Bottom, Visible = false };
        _mediaStrip.Paint += (_, e) => e.Graphics.DrawLine(SystemPens.ControlDark, 0, 0, _mediaStrip.Width, 0);
        _stripPlay = IconButton("play_circle", "\u25B6", UiText.Get(nameof(FrmMain), "MediaStripTip"), (s, e) =>
        {
            Guard("pause or play the live media", StripPlayOrPause);
            FocusOutputArea(); // (as the live tool row's buttons)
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

    private ListViewItem CamerasRow(string file) => WorshipListItems.Items.Cast<ListViewItem>().FirstOrDefault(row => SameFile(row.SubItems[1].Text, "M" + file));

    private string LiveItemKey(PageClip clip) => $"{clip.Live}|{clip.Row}|{StripTitle(clip)}|{clip.File}";

    private string StripTitle(PageClip clip) => clip.Player != null && clip.Player == LiveShow?.CameraOverItem ? CamerasRow(clip.File)?.Text ?? CaptureDevices.SlotName(clip.File)
        : clip.Live ? Gf.LiveItem.Title
        : clip.Options != null ? Gf.OutputItem.Title
        : Gf.MediaTitle(clip.File) ?? Path.GetFileNameWithoutExtension(clip.File);

    // The live item's clip. Player null: a sound's stop closed it, or the live camera has the window. Without one (a141): the video of the
    // app's own player on the output, else with no show the output item's medium; Player null: it is not loaded.
    private PageClip LiveClip()
    {
        if (Gf.Show.Running && LiveShow?.CameraOverItem is { } camera) return new(camera.ClipFile, camera, true, false, Gf.LiveItem.CurItemNo);
        if (Gf.Show.Running && Gf.Show.MediaLocation is { Length: > 0 } media)
            return new(media, LiveShow?.MediaPlayer is { } live && SameFile(live.ClipFile, media) ? live : null, true, false, Gf.LiveItem.CurItemNo);
        if (VideoOnScreen) return new(_mediaPlayerWindow.ClipFile, _mediaPlayerWindow, false, false, MediaPlayerRow);
        media = Gf.Show.Running ? "" : OutputItemMedia();
        return new(media, SoundFileInUse && SameFile(_mediaPlayerWindow.ClipFile, media) ? _mediaPlayerWindow : null, false, false, Gf.OutputItem.CurItemNo, Gf.OutputItem.Format);
    }

    // Looked up once for an item as it is, not on each tick: a file of its title is searched for in the media folders.
    private string OutputItemMedia()
    {
        var item = Gf.OutputItem;
        if (item.ItemID == "" || item.Type is "P" or "G") return "";
        object key = (item.Type + item.ItemID, item.Title, item.Title2, item.UseDefaultFormat, (item.Format.MediaOption, item.Format.MediaLocation, item.Format.MediaCaptureDeviceNumber),
            (Gf.ListFormat.MediaOption, Gf.ListFormat.MediaLocation, Gf.ListFormat.MediaCaptureDeviceNumber));
        if (!key.Equals(_outputMediaOf)) (_outputMediaOf, _outputMedia) = (key, Gf.GetMediaLocation(item));
        return _outputMedia;
    }

    // The button of the strip, and the tool row's, acts on the clip the strip names, never on the operator's sound, and on none when another item went live since the last tick. After a stop it plays the clip again.
    private void StripPlayOrPause()
    {
        var clip = LiveClip();
        if (clip.File == "" || (clip.Live && Gf.ShowLiveCam) || LiveItemKey(clip) != _stripItem) return;
        if (clip.Player != null) PlayOrPause(clip);
        else if (Licence.Allows(LicenceAction.SendOrderItem))
        {
            if (clip.Live) LiveShow.PlayLiveMediaAgain();
            else if (Licence.AllowsSending(Gf.OutputItem.Source, Gf.OutputItem.CurItemNo)) PlayFrom(clip, PlaceSet(clip.File, clip.Row));
        }
    }

    private void RefreshMediaStrip()
    {
        var clip = LiveClip();
        var (media, player) = (clip.File, clip.Player);
        _stripItem = LiveItemKey(clip);
        if (media == "")
        {
            _mediaStrip.Visible = false;
            return;
        }
        StyleMediaViews();
        bool camera = DShowLib.IsCaptureSource(media);
        string name = camera ? CaptureDevices.SlotName(media) : Path.GetFileName(media);
        SetText(_stripTitle, StripTitle(clip));
        SetText(_stripSource, camera ? name : media);
        string status = player is { CameraProblem.Length: > 0, ClipState: PlayState.Running } ? player.CameraProblem // (it names the camera itself)
            : StripStatus(player != null ? ClipStatus(player)
                    : clip.Live && !Gf.ShowLiveCam && LiveShow.SoundStopped ? StateText(PlayState.Stopped)
                    : SameFile(_failed.File, media) ? _failed.Text
                    : UiText.Get(nameof(FrmMain), "MediaStripReady"), // (it waits for the button, or another clip has the player)
                player?.ClipPosition ?? 0, player?.ClipSeconds ?? 0, name);
        if (_stripStatus.Text != status)
        {
            _stripStatus.Text = status;
            PlaceMediaStrip();
        }
        ShowPlayIcon(_stripPlay, player is { ClipState: PlayState.Running });
        _stripPlay.Enabled = !(clip.Live && Gf.ShowLiveCam); // (the live camera has the window: the item's media waits)
        // Docked before the lists that fill the area (docked from the back; a list sent to the back would take its room).
        if (panelOutputTop.Controls.GetChildIndex(_mediaStrip) != panelOutputTop.Controls.Count - 1)
            panelOutputTop.Controls.SetChildIndex(_mediaStrip, panelOutputTop.Controls.Count - 1);
        _mediaStrip.Visible = true;
    }

    /// <summary>"status pos/length | file": the time only of a clip whose length is known.</summary>
    internal static string StripStatus(string status, int position, int length, string name) =>
        (length > 0 ? $"{status} {DShowLib.TimeText(position)}/{DShowLib.TimeText(length)}" : status) + " | " + name;

    // ---- the cameras' names ----

    private static string LiveCameraPath(CaptureDevice[] present) => Gf.MediaOutput.CamDevicePath is { Length: > 0 } path ? path
        : Gf.MediaOutput.CamNumber is >= 1 and var number && number <= present.Length ? present[number - 1].Path : "";

    // The settings' live camera: its name; unplugged, only while it is on, else its number (a141, as Axicultus).
    private static string LiveCameraName()
    {
        var present = CaptureDevices.Present();
        var chosen = Gf.MediaOutput;
        string path = LiveCameraPath(present);
        string number = chosen.CamNumber.ToString();
        if (!Gf.ShowLiveCam && !present.Any(device => SameFile(device.Path, path))) return number;
        return CaptureDevices.ShownName(path, path != "" && !string.IsNullOrEmpty(chosen.CamDeviceName) ? chosen.CamDeviceName : number);
    }
}
