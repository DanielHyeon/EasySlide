using static Axicultus.Interop.DesktopWindows;
using Windows.Win32;
using Axicultus.Properties;
using OfficeLib;
using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using System.Linq;
using System.Data;
using System.Threading.Tasks;
using Axicultus.Util;
using Axicultus.Localization;
using System.Threading;
using Axicultus.SQLite;
using Axicultus.Module;
using MethodInvoker = System.Windows.Forms.MethodInvoker;
using Type = System.Type;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Resources;
using System.Collections;
using System.Collections.Generic;
using System.Drawing.Imaging;

using System.ComponentModel.Design;
using Axicultus.Licensing;




#if SQLite
using DbConnection = System.Data.SQLite.SQLiteConnection;
using DbCommand = System.Data.SQLite.SQLiteCommand;
using DbDataReader = System.Data.SQLite.SQLiteDataReader;
#elif MariaDB
using DbConnection = MySql.Data.MySqlClient.MySqlConnection;
using DbDataAdapter = MySql.Data.MySqlClient.MySqlDataAdapter;
using DbCommandBuilder = MySql.Data.MySqlClient.MySqlCommandBuilder;
using DbCommand = MySql.Data.MySqlClient.MySqlCommand;
using DbDataReader = MySql.Data.MySqlClient.MySqlDataReader;
using DbTransaction = MySql.Data.MySqlClient.MySqlTransaction;
#endif

namespace Axicultus;

// Playing media files: in a player window or on the output monitor, and the player's keys.
public partial class FrmMain
{
    private bool IsSelectedWorshipListMediaItem()
    {
        if (WorshipListItems.SelectedItems.Count != 1)
        {
            return false;
        }
        ListViewItem selected = WorshipListItems.SelectedItems[0];
        if (selected.SubItems.Count < 2)
        {
            return false;
        }
        string typeAndPath = selected.SubItems[1].Text;
        if (string.IsNullOrEmpty(typeAndPath))
        {
            return false;
        }
        string itemType = DataUtil.Left(typeAndPath, 1);
        return itemType == "M";
    }

    private void Main_Media_Click(object sender, EventArgs e)
    {
        if (!Licence.Allows(LicenceAction.EditLists)) return; // it writes the list file, also from the menu
        if (HasSelectedSongItem())
        {
            Ind_Media_Clicked();
            return;
        }
        Def_Media_Clicked();
    }

    private bool HasSelectedSongItem()
    {
        return tabControlSource.SelectedTab.Name switch
        {
            "tabFolders" => SongsList.SelectedItems.Count == 1,
            "tabFiles" => InfoScreenList.SelectedItems.Count > 0,
            _ => false,
        };
    }

    private void SongsListPlay()
    {
        string songTitle = "";
        string title = "";
        int selectedCount = 0;
        int index = 0;
        switch (tabControlSource.SelectedTab.Name)
        {
            case "tabFolders":
                {
                    if (SongsList.Items.Count <= 0)
                    {
                        break;
                    }
                    for (int i = 0; i <= SongsList.Items.Count - 1; i++)
                    {
                        if (SongsList.Items[i].Selected)
                        {
                            selectedCount++;
                            index = i;
                            if (selectedCount > 1)
                            {
                                i = SongsList.Items.Count - 1;
                            }
                        }
                    }
                    if (selectedCount != 1)
                    {
                        MessageBox.Show(UiText.Get(nameof(FrmMain), "SelectOneSongToPlay"));
                        break;
                    }
                    songTitle = Gf.RemoveMusicSym(SongsList.Items[index].Text);
                    string songIdString = SongsList.Items[index].SubItems[1].Text;
                    string idValue = DataUtil.Right(songIdString, songIdString.Length - 1);
                    int songId = DataUtil.StringToInt(idValue);
                    if (DataUtil.Left(songIdString, 1) == "D")
                    {
                        title = Gf.LookupDBTitle2(songId);
                    }
                    Gf.Play_Media(songTitle, title);
                    break;
                }
            case "tabFiles":
                if (InfoScreenList.SelectedItems.Count > 0)
                {
                    string idString = InfoScreenList.SelectedItems[0].SubItems[1].Text;
                    if (DataUtil.Left(idString, 1) == "I")
                    {
                        string InTitle = "";
                        Gf.LoadIndividualData(Gf.TempItem1, idString, "", 1, ref InTitle);
                        songTitle = Gf.TempItem1.Title;
                        title = Gf.TempItem1.Title2;
                        Gf.Play_Media(songTitle, title);
                    }
                }
                break;
        }
    }

    private void CMenuWorship_Play_Click(object sender, EventArgs e)
    {
        WorshipListPlay();
    }

    // The chosen row: the one in the preview when several are, else the first; none is told (a141, as Axicultus).
    private int RowToPlay(string none)
    {
        int[] chosen = [.. WorshipListItems.Items.Cast<ListViewItem>().Where(row => row.Selected).Select(row => row.Index)];
        if (chosen.Length == 0)
        {
            ReportErrorNotice(UiText.Get(nameof(FrmMain), none));
            return -1;
        }
        int previewed = Gf.PreviewItem.CurItemNo - 1;
        return chosen.Contains(previewed) ? previewed : chosen[0];
    }

    private void WorshipListPlay()
    {
        string title = "";
        int index = RowToPlay("SelectItemToPlay");
        if (index < 0) return;
        string songTitle = Gf.RemoveMusicSym(WorshipListItems.Items[index].Text);
        string idString = WorshipListItems.Items[index].SubItems[1].Text;
        string itemType = DataUtil.Left(idString, 1);
        string idValue = DataUtil.Right(idString, idString.Length - 1);
        if (itemType != "M")
        {
            // The medium given to the row, else the list's, as a send takes it; a camera is no file.
            string given = Gf.GetMediaLocation(Gf.PreviewItem);
            if (DShowLib.IsCaptureSource(given))
            {
                ReportErrorNotice(UiText.Get(nameof(FrmMain), "CameraOpensInOutput"));
                return;
            }
            if (given != "") (itemType, idValue) = ("M", given);
        }
        if (itemType == "M")
        {
            if (DShowLib.IsCaptureSource(idValue)) // (a row of a camera's token alone: no app writes one, and it is no file)
            {
                TellMediaMissing(songTitle);
                return;
            }
            if (PlaySoundRow(idValue)) return;
            if (!File.Exists(idValue))
            {
                TellMediaMissing(idValue);
                return;
            }
            if (!Gf.RunProcess(idValue))
            {
                ReportErrorNotice(UiText.Format(nameof(FrmMain), "MediaOpenFailed", idValue));
            }
            return;
        }
        int songId = DataUtil.StringToInt(idValue);
        if (itemType == "D")
        {
            title = Gf.LookupDBTitle2(songId);
        }
        Gf.Play_Media(songTitle, title, PlaySoundRow);
    }

    private void CMenuWorship_PlayOnOutput_Click(object sender, EventArgs e)
    {
        WorshipListPlayOnOutputMonitor();
    }

    private void WorshipListPlayOnOutputMonitor()
    {
        if (!Licence.Allows(LicenceAction.SendOrderItem)) return;
        string title = "";
        int index = RowToPlay("SelectItemToPlayInOutput");
        if (index < 0) return;
        string songTitle = Gf.RemoveMusicSym(WorshipListItems.Items[index].Text);
        string idString = WorshipListItems.Items[index].SubItems[1].Text;
        string itemType = DataUtil.Left(idString, 1);
        string idValue = DataUtil.Right(idString, idString.Length - 1);

        string camera = itemType == "M" ? idValue : Gf.GetMediaLocation(Gf.PreviewItem);
        if (DShowLib.IsCaptureSource(camera))
        {
            PlayCameraOnOutput(camera, Gf.PreviewItem.Format, index + 1);
            return;
        }

        if (itemType == "M")
        {
            if (!Gf.MediaIsThere(idValue))
            {
                TellMediaMissing(idValue, "OutputMediaNotFound");
                return;
            }

            // Play on the output monitor
            PlayMediaOnOutputMonitor(idValue, Gf.PreviewItem.Format);
            return;
        }

        int songId = DataUtil.StringToInt(idValue);
        if (itemType == "D")
        {
            title = Gf.LookupDBTitle2(songId);
        }

        // The song's own medium, else the file of its title, with the row's options (a141, as Axicultus)
        string mediaFile = Gf.GetMediaLocation(Gf.PreviewItem);
        if (!File.Exists(mediaFile)) mediaFile = Gf.GetMediaFileName(songTitle, title);
        if (!string.IsNullOrEmpty(mediaFile) && File.Exists(mediaFile))
        {
            PlayMediaOnOutputMonitor(mediaFile, Gf.PreviewItem.Format);
        }
        else
        {
            TellMediaMissing(songTitle, "OutputMediaNotFound");
        }
    }

    // A row's or a song's camera on the output, over whatever is live: in the show, else in a window of its own, which the next show takes
    // over (a141, as Axicultus). On a single monitor there is only the show itself.
    private void PlayCameraOnOutput(string camera, SongFormat format, int row)
    {
        if (OutputIsOff()) return;
        TakePlayer();
        CameraTakesPlayer();
        if (Gf.Show.Running) LiveShow.PlayCamera(camera, format);
        else
        {
            EnsureLiveShowWindow();
            LiveShow.KeepCamera(camera, format);
            bool opened = OpenCameraWindow();
            LoadWorshipListItemToOutput(row, 1, NotifyLiveShow: false);
            if (!opened)
            {
                GoLive(InStatus: true); // (modal: the camera goes with it)
                if (!Gf.Show.Running) LiveShow.LetClipGo();
            }
        }
        SyncLiveCameraUi();
        RefreshMediaViews();
        SetStatusBarMediaTimings();
    }

    private static bool OutputIsOff()
    {
        if (DisplayInfo.ResolveLaunchDisplays().Enabled) return false;
        ReportErrorNotice(UiText.Get(nameof(FrmMain), "ConfigureOutputMonitor"));
        return true;
    }

    // a126: a sound file (the row's own, from the menu also one linked to a song) plays in the app's own player with the row's
    // options, from its start. False: not dealt with here, it goes to Windows' player (any other file, a sound while a clip or the live
    // camera has the audience, which is left alone, or one it cannot open).
    // A file that is missing, whatever its kind, is told here and nothing plays in its place (a141).
    private bool PlaySoundRow(string path) =>
        !((CameraHasPlayer || (Gf.Show.Running && LiveShow is { HasClipInUse: true })) && File.Exists(path)) && PlaySoundFile(path, Gf.PreviewItem.Format);

    // The live item's own file, which is over (a stop closed it, it ended, or another clip took the player): a play of it is the item's (a141).
    private bool IsLiveItemsOwn(string file) => Gf.Show.Running && !Gf.ShowLiveCam && LiveShow is { HasClipInUse: false } && SameFile(file, Gf.Show.MediaLocation);

    // Another row of the file may ask for it: the place and the options are given, not looked up for the live row.
    private void PlayLiveItemsOwn(string file, SongFormat options, double start)
    {
        (_aside, _mediaStart) = ((file, start, PlayState.Stopped), 0);
        LiveShow.PlayLiveMediaAgain();
        if (options != null && LiveShow.MediaPlayer is { } player) GiveOptions(player, options);
    }

    // One clip at a time (a141, as Axicultus' one player): what the app's own player starts takes the audience from the live item's clip or
    // the live camera, and neither comes back by itself.
    private void TakePlayer()
    {
        _aside = default;
        if (Gf.ShowLiveCam) SetLiveCamera(false);
        if (Gf.Show.Running || LiveShow is { KeepsCamera: true }) LiveShow?.LetClipGo();
    }

    private (string File, SongFormat Format, int Row) _soundOver; // the operator's sound that was stopped or ended: Ctrl+M plays it again

    /// <summary>Stops the operator's sound for good: another clip or the live camera has the player.</summary>
    internal void EndSound()
    {
        StopMediaPlayer();
        _soundOver = default;
    }

    internal bool HasSound => SoundFileInUse || _soundOver.File != null;

    // Ctrl+M with no sound that plays or is paused: the last one again, the operator's or the live item's, else the chosen row's (a141).
    private void PlaySoundAgain()
    {
        if (_soundOver is { File: not null } over)
        {
            if (PlaySoundFile(over.File, over.Format)) SetMediaPlayerRow(over.Row);
        }
        else if (Gf.Show.Running && LiveShow is { HasSoundToPlay: true }) RemoteControlLiveShow(LiveShowAction.Remote_SoundPausePlay);
        else if (Gf.PreviewItem.Type == "M" && Gf.IsAudioFile(Gf.PreviewItem.ItemID) && ClipOfPage() is { Player: null } clip) PlayFrom(clip, clip.Waits ? 0 : _mediaStart);
    }

    private bool PlaySoundFile(string path, SongFormat format, double start = 0)
    {
        if (!string.IsNullOrEmpty(path) && !Gf.MediaIsThere(path))
        {
            TellMediaMissing(path);
            return true;
        }
        if (!Gf.IsAudioFile(path) || VideoOnScreen) return false;
        if (IsLiveItemsOwn(path))
        {
            PlayLiveItemsOwn(path, format, start);
            return true;
        }
        try
        {
            EnsureMediaPlayerWindow();
            AddHookMediaPlayer();
            return PlayUnseen(path, format, start);
        }
        catch (Exception ex)
        {
            ReportErrorNotice(UiText.Format(nameof(FrmMain), "MediaPlayError", ex.Message));
        }
        return true;
    }

    /// <summary>Names a media file that is not there in the status line (a141). key: the sentence, for a play or for the output.</summary>
    internal static void TellMediaMissing(string path, string key = "MediaFileNotFound")
    {
        string message = UiText.Format(nameof(FrmMain), key, path);
        WriteDebugLog(message);
        ReportErrorNotice(message);
    }

    // False: the player could not open it.
    private bool PlayUnseen(string path, SongFormat format = null, double start = 0)
    {
        bool plays = _mediaPlayerWindow.PlayStandaloneFile(path, unseen: true, format, start) != 0;
        if (plays) TakePlayer();
        else StopMediaPlayer();
        SetStatusBarMediaTimings(); // (which sound file plays)
        return plays;
    }

    private int _mediaPlayerRow; // the row the app's own player was last started for
    private ListViewItem _mediaPlayerItem; // the same in the list, whose edits give it another number (a141); null: not from the list

    private int MediaPlayerRow => _mediaPlayerItem == null ? _mediaPlayerRow : _mediaPlayerItem.Index is >= 0 and var at ? at + 1 : -1;

    private void SetMediaPlayerRow(int row) =>
        (_mediaPlayerRow, _mediaPlayerItem) = (row, ListRow(row));

    private ListViewItem ListRow(int row) => row > 0 && row <= WorshipListItems?.Items.Count ? WorshipListItems.Items[row - 1] : null;

    // Two rows of the list exchanged what they show: the player's went to the other one, and so did the chosen one.
    private void SwapMediaPlayerRow(ListViewItem one, ListViewItem other)
    {
        if (_mediaPlayerItem == one) _mediaPlayerItem = other;
        else if (_mediaPlayerItem == other) _mediaPlayerItem = one;
        if (_previewRow.Row == one) _previewRow.Row = other;
        else if (_previewRow.Row == other) _previewRow.Row = one;
    }

    // Create the FrmLaunchMediaPlayer instance, or reuse it
    private void EnsureMediaPlayerWindow()
    {
        if (_mediaPlayerWindow == null || _mediaPlayerWindow.IsDisposed)
        {
            _mediaPlayerWindow = new FrmLaunchMediaPlayer();
            WatchOnAir(_mediaPlayerWindow);
            _mediaPlayerWindow.PlayingUnseenChanged += (_, _) =>
            {
                SetStatusBarMediaTimings(); // (its end)
                if (_mediaPlayerWindow is not { InUse: false } over) return;
                _soundOver = (over.ClipFile, new SongFormat { MediaVolume = over.ClipVolume, MediaBalance = over.ClipBalance, MediaMute = over.ClipMuted ? 1 : 0, MediaRepeat = over.ClipRepeats ? 1 : 0 }, MediaPlayerRow);
                StopMediaPlayer(); // (it ended by itself: the keyboard hook goes too)
            };
            _mediaPlayerWindow.BrokeOff += (_, _) =>
            {
                _failed = (_mediaPlayerWindow.ClipFile, ClipErrorText(_mediaPlayerWindow));
                ReportErrorNotice(_failed.Text);
            };
            // The window is taken down with its video, or it would stay on the output in black, over a show too (a140, a141).
            _mediaPlayerWindow.VideoEnded += (_, _) =>
            {
                if (Gf.Show.Running) _mediaRowPlayed = false;
                StopMediaPlayer();
            };

            // Double click closes it
            _mediaPlayerWindow.DoubleClick += (s, e) =>
            {
                StopMediaPlayer();
            };

            // Remove the global keyboard hook when the window closes
            _mediaPlayerWindow.FormClosed += (s, e) =>
            {
                if (!Gf.Show.Running) RemoveHookMediaPlayer();
            };
        }
        SetMediaPlayerRow(Gf.PreviewItem.CurItemNo);
        (_failed, _soundOver) = (default, default);
    }

    // What the operator plays has the one player also when it then cannot be opened (a141, as Axicultus): the camera and the live clip are gone.
    internal void TellNotOpened(string file)
    {
        StopMediaPlayer();
        TakePlayer();
        TellFailed(file);
    }

    internal void TellFailed(string file)
    {
        _failed = (file, UiText.Format(nameof(FrmMain), "MediaStateFailed", UiText.Format(nameof(FrmMain), "MediaLoadFailed", file)));
        ReportErrorNotice(_failed.Text);
    }

    // format: a row's media options (the media page's, a140); none: as loud as the file, once. start: from there, in seconds.
    // pages: the page's or the strip's play, whose video a black screen covers (as Axicultus' output window); "play on output" has a window of its own over it.
    private void PlayMediaOnOutputMonitor(string mediaFilePath, SongFormat format = null, double start = 0, bool pages = false)
    {
        if (OutputIsOff()) return;
        var output = DisplayInfo.ResolveLaunchDisplays();
        if (Gf.IsAudioFile(mediaFilePath) && IsLiveItemsOwn(mediaFilePath))
        {
            PlayLiveItemsOwn(mediaFilePath, format, start);
            return;
        }

        try
        {
            EnsureMediaPlayerWindow();

            // Start the global keyboard hook for the media player
            AddHookMediaPlayer();

            // Apply the output monitor. A window that comes under the black screen is shown off it first: a new one is over the others.
            _pagesVideo = pages;
            bool covered = VideoCovered;
            _mediaPlayerWindow.ApplyOutputMonitor(covered && !VideoOnScreen ? output with { Bounds = output.Bounds with { X = -32000 } } : output);

            if (Gf.IsAudioFile(mediaFilePath))
            {
                if (!PlayUnseen(mediaFilePath, format, start)) TellNotOpened(mediaFilePath);
                return;
            }

            // Show the media player window
            if (!_mediaPlayerWindow.Visible)
            {
                _mediaPlayerWindow.Show();
            }

            // Bring the window to the top (Win32 API)
            IntPtr handle = _mediaPlayerWindow.Handle;

            if (covered)
            {
                CoverVideo();
                _mediaPlayerWindow.ApplyOutputMonitor(output);
            }
            else
            {
                // Make it topmost
                SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);

                // Bring it to the foreground
                SetForegroundWindow(handle);
                _mediaPlayerWindow.BringToFront();
                _mediaPlayerWindow.Activate();
            }

            // Load and play in one go. Loading paused and then calling
            // Remote_ResumeItemFromStart tore the graph down and rebuilt it,
            // which blanked the output once before the video started.
            int result = _mediaPlayerWindow.PlayStandaloneFile(mediaFilePath, format: format, start: start);
            if (result == 0) TellNotOpened(mediaFilePath);
            else
            {
                TakePlayer();
                // Keep it on top after playback starts
                if (!covered)
                {
                    SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                    SetForegroundWindow(handle);
                    _mediaPlayerWindow.BringToFront();
                }
                CoverVideo();
            }
        }
        catch (Exception ex)
        {
            ReportErrorNotice(UiText.Format(nameof(FrmMain), "MediaPlayError", ex.Message));
        }
        if (pages) Activate(); // (the video's window took the keyboard; it stays on top)
    }

    // For the show (a send, its end, an ended slide show, another output monitor): a sound the operator started plays on (a126, a141).
    public void CloseMediaPlayer()
    {
        if (!Gf.Show.Running) (_kept, _aside) = (default, default); // (the show's end)
        if (!SoundFileInUse) StopMediaPlayer();
    }

    /// <summary>Stops the media player and closes its window, whatever it plays.</summary>
    internal void StopMediaPlayer()
    {
        if (_mediaPlayerWindow is { IsDisposed: false, InUse: true })
        {
            _mediaPlayerWindow.Remote_StopItem();
            _mediaPlayerWindow.Hide();
        }
        if (_isMediaPlayerHookActive && !Gf.Show.Running) RemoveHookMediaPlayer();
    }

    /// <summary>
    /// Adds the global keyboard hook for the media player.
    /// </summary>
    public void AddHookMediaPlayer()
    {
        try
        {
            if (!_isMediaPlayerHookActive)
            {
                _globalShortcuts.ForgetHeldKeys();
                HookManager.KeyDown += _globalShortcuts.OnMediaKeyDown;
                HookManager.KeyUp += _globalShortcuts.OnMediaKeyUp;
                _isMediaPlayerHookActive = true;
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Failed to add media player hook: {ex.Message}");
        }
    }

    /// <summary>
    /// Removes the global keyboard hook for the media player.
    /// </summary>
    public void RemoveHookMediaPlayer()
    {
        try
        {
            _isMediaPlayerHookActive = false;
            HookManager.KeyDown -= _globalShortcuts.OnMediaKeyDown;
            HookManager.KeyUp -= _globalShortcuts.OnMediaKeyUp;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Failed to remove media player hook: {ex.Message}");
        }
    }

    private bool VideoOnScreen => _mediaPlayerWindow is { IsDisposed: false, Visible: true };

    private bool _pagesVideo; // the video in the player's window was started by the page or the strip

    // The black screen is over it, and the media keys are the show's (a141, as Axicultus).
    private bool VideoCovered => _pagesVideo && Gf.Show.Running && Gf.Show.Black;

    private bool VideoHasTheKeys => VideoOnScreen && !VideoCovered;

    /// <summary>The operator's video is over the show and its slide show, but the page's under a black screen (a141, as Axicultus).</summary>
    // (all are topmost windows: the one made topmost last is over the others; a BringToFront can be refused, and takes the keyboard)
    internal void CoverVideo()
    {
        if (!VideoOnScreen || !Gf.Show.Running) return;
        Gf.KeepWindowTopMost(VideoCovered ? LiveShow.Handle : _mediaPlayerWindow.Handle);
    }

    // The live item's video (the show window's own player); the player's window over it has the keys first.
    private bool LiveVideoPlaying => !VideoOnScreen && Gf.Show.Running && LiveShow is { LiveVideoPlaying: true };

    // Also one that was stopped or has ended and stands there: Space and Enter play it again, S and M are its too (a141, as Axicultus); Esc is the show's.
    // And one that nobody loaded, when its row is the chosen one: Axicultus' player that became empty takes the chosen row, and that is the live one's.
    private bool LiveVideoShown => !VideoOnScreen && Gf.Show.Running && (LiveShow is { LiveVideoShown: true } || LiveVideoWaits);

    private bool LiveVideoWaits => !SoundFileInUse && LiveShow is { VideoNotLoaded: true } && Gf.PreviewItem.Type == "M" && SameFile(Gf.PreviewItem.ItemID, Gf.Show.MediaLocation)
        && _lengths?.Length is not { Problem.Length: > 0 }; // (what the page knows of the file: a key asks no disk)

    /// <summary>A sound file the operator started, in whatever way, plays or is paused with the player's window hidden.</summary>
    internal bool SoundFileInUse => _mediaPlayerWindow is { IsDisposed: false, Visible: false, InUse: true };

    // With no show there is nothing to step: the sound file has the player's keys (ProcessCmdKey).
    private bool SoundFileAlone => SoundFileInUse && !Gf.Show.Running;

    // From the constructor. The hook runs while the player is in use and while a show runs (Esc and Ctrl+M reach the app from
    // the deck's slide show window, which has the keyboard after a Space or a click there).
    private void WireMediaKeys()
    {
        _globalShortcuts.Front = KeyboardFrontNow;
        _globalShortcuts.VideoOnScreen = () => VideoHasTheKeys;
        _globalShortcuts.LiveVideoPlaying = () => LiveVideoPlaying;
        _globalShortcuts.LiveVideoShown = () => LiveVideoShown;
        _globalShortcuts.ShowRunning = () => Gf.Show.Running;
        _globalShortcuts.TypingText = () => IsTextEntry(Control.FromChildHandle(GetFocus()));
        _globalShortcuts.CancelsADrag = PostCancelDrag;
        EventHandler running = (_, _) => { if (Gf.Show.Running) AddHookMediaPlayer(); }; // (the show's end or the sound's stop takes it away: StopMediaPlayer)
        Gf.Show.RunningChanged += running;
        Disposed += (_, _) => Gf.Show.RunningChanged -= running;
    }

    private KeyboardFront KeyboardFrontNow()
    {
        nint front = PInvoke.GetForegroundWindow();
        bool own = GetWindowThreadProcessId(front, out uint process) != 0 && process == (uint)Environment.ProcessId;
        return MediaKeys.FrontOf(front, [Gf.LivePP?.CurrentSlideShowWindow ?? 0, MainPPT?.CurrentSlideShowWindow ?? 0], own);
    }

    // One media key's work: from the hook (posted), or Esc in the main window (ProcessCmdKey).
    private void RunMediaKey(MediaKeyAction action)
    {
        switch (action)
        {
            case MediaKeyAction.SoundPausePlay when !VideoOnScreen:
                if (SoundFileInUse) _mediaPlayerWindow.Remote_PausePlayItem();
                else if (CameraHasPlayer) break;
                else if (Gf.Show.Running && LiveShow?.MediaPlayer is { PlayingOrPaused: true }) RemoteControlLiveShow(LiveShowAction.Remote_SoundPausePlay);
                else
                {
                    RefreshMediaViews(); // (a row chosen since the last tick)
                    PlaySoundAgain();
                }
                break;
            case MediaKeyAction.StopSound when !VideoOnScreen:
                if (SoundFileInUse) StopMediaPlayer();
                else if (Gf.Show.Running) RemoteControlLiveShow(LiveShowAction.Remote_SoundStop);
                break;
            case MediaKeyAction.EndShow:
                LiveShow?.PostEndShowRequest();
                break;
            case MediaKeyAction.PausePlay when LiveVideoShown && LiveVideoWaits:
                LiveShow.PlayLiveMediaAgain();
                break;
            case MediaKeyAction.StopPlaying when LiveVideoShown && LiveVideoWaits:
                break; // (nothing plays)
            case MediaKeyAction.Mute when LiveVideoShown && LiveVideoWaits:
                _mediaOptions.MediaMute = 1 - _mediaOptions.MediaMute; // (as the page's button)
                break;
            case MediaKeyAction.PausePlay when LiveVideoShown:
                LiveShow.Remote_MediaItemPausePlay();
                break;
            case MediaKeyAction.StopPlaying when LiveVideoShown:
            case MediaKeyAction.CloseVideo when LiveVideoPlaying:
                LiveShow.StopLiveVideo();
                break;
            case MediaKeyAction.Mute when LiveVideoShown:
                LiveShow.ToggleLiveVideoMute();
                break;
            case MediaKeyAction.CloseVideo when VideoOnScreen:
                if (Gf.Show.Running) _mediaRowPlayed = false; // (over another live item its row is only ready again, a141)
                StopMediaPlayer();
                break;
            case MediaKeyAction.PausePlay when VideoOnScreen || SoundFileAlone:
                _mediaPlayerWindow.PausePlayOrRestart();
                break;
            case MediaKeyAction.StopPlaying when VideoOnScreen || SoundFileAlone:
                if (Gf.Show.Running) _mediaRowPlayed = false;
                StopMediaPlayer(); // (its window too, which would stay in black: a140, a141)
                break;
            case MediaKeyAction.Mute when VideoOnScreen || SoundFileAlone:
                _mediaPlayerWindow.ToggleStandaloneMute();
                break;
        }
    }

    /// <summary>Pause or play (the live tool row's media button): the same as the button of the output's media strip (a141).</summary>
    private void PausePlayMedia()
    {
        RefreshMediaViews();
        StripPlayOrPause();
    }

    private static bool DShowPlayerPresent()
    {
        // quartz.dll is the DirectShow runtime. The old check looked for
        // dpnhpast.dll (the legacy DirectPlay NAT helper), which is missing on
        // Windows installs without the optional DirectPlay feature and silently
        // disabled all video playback there.
        return File.Exists(Path.Combine(Environment.SystemDirectory, "quartz.dll"));
    }
}
