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

    private void WorshipListPlay()
    {
        string title = "";
        int selectedCount = 0;
        int index = 0;
        if (WorshipListItems.Items.Count <= 0)
        {
            return;
        }
        for (int i = 0; i <= WorshipListItems.Items.Count - 1; i++)
        {
            if (WorshipListItems.Items[i].Selected)
            {
                selectedCount++;
                index = i;
                if (selectedCount > 1)
                {
                    i = WorshipListItems.Items.Count - 1;
                }
            }
        }
        if (selectedCount != 1)
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "SelectOneWorshipItemToPlay"));
            return;
        }
        string songTitle = Gf.RemoveMusicSym(WorshipListItems.Items[index].Text);
        string idString = WorshipListItems.Items[index].SubItems[1].Text;
        string itemType = DataUtil.Left(idString, 1);
        string idValue = DataUtil.Right(idString, idString.Length - 1);
        if (itemType != "M")
        {
            // The medium given to the row, else the list's, as a send takes it; a camera is no file.
            string given = Gf.GetMediaLocation(Gf.PreviewItem);
            if (given != "" && !given.StartsWith("<<Capture>>", StringComparison.Ordinal)) (itemType, idValue) = ("M", given);
        }
        if (itemType == "M")
        {
            if (PlaySoundRow(idValue)) return;
            if (DShowLib.IsCaptureSource(idValue))
            {
                ReportErrorNotice(UiText.Format(nameof(FrmMain), "CameraOpensInOutput", CaptureDevices.SlotName(idValue)));
                return;
            }
            if (!File.Exists(idValue))
            {
                TellMediaMissing(idValue);
                return;
            }
            if (!Gf.RunProcess(idValue))
            {
                MessageBox.Show(UiText.Format(nameof(FrmMain), "MediaFileNotOpened", idValue));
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
        int selectedCount = 0;
        int index = 0;

        if (WorshipListItems.Items.Count <= 0)
        {
            return;
        }

        // Find the selected item
        for (int i = 0; i <= WorshipListItems.Items.Count - 1; i++)
        {
            if (WorshipListItems.Items[i].Selected)
            {
                selectedCount++;
                index = i;
                if (selectedCount > 1)
                {
                    i = WorshipListItems.Items.Count - 1;
                }
            }
        }

        if (selectedCount != 1)
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "SelectOneWorshipItemToPlay"));
            return;
        }

        string songTitle = Gf.RemoveMusicSym(WorshipListItems.Items[index].Text);
        string idString = WorshipListItems.Items[index].SubItems[1].Text;
        string itemType = DataUtil.Left(idString, 1);
        string idValue = DataUtil.Right(idString, idString.Length - 1);

        if (itemType == "M")
        {
            if (!Gf.MediaIsThere(idValue))
            {
                TellMediaMissing(idValue, "OutputMediaNotFound");
                return;
            }

            // Play on the output monitor
            PlayMediaOnOutputMonitor(idValue);
            return;
        }

        int songId = DataUtil.StringToInt(idValue);
        if (itemType == "D")
        {
            title = Gf.LookupDBTitle2(songId);
        }

        // Look up the media file, then play it
        string mediaFile = Gf.GetMediaFileName(songTitle, title);
        if (!string.IsNullOrEmpty(mediaFile) && File.Exists(mediaFile))
        {
            PlayMediaOnOutputMonitor(mediaFile);
        }
        else
        {
            MessageBox.Show(UiText.Format(nameof(FrmMain), "NoMediaForSong", songTitle));
        }
    }

    // a126: a sound file (the row's own, from the menu also one linked to a song) plays in the app's own player with the row's
    // options, from its start. False: not dealt with here, it goes to Windows' player (any other file, a sound while that player
    // shows a video on the output, or one it cannot open). The show has a player of its own, which this never touches.
    // A file that is missing, whatever its kind, is told here and nothing plays in its place (a141).
    private bool PlaySoundRow(string path) => PlaySoundFile(path, Gf.PreviewItem.Format);

    private bool PlaySoundFile(string path, SongFormat format, double start = 0)
    {
        if (!string.IsNullOrEmpty(path) && !Gf.MediaIsThere(path))
        {
            TellMediaMissing(path);
            return true;
        }
        if (!Gf.IsAudioFile(path) || VideoOnScreen) return false;
        try
        {
            EnsureMediaPlayerWindow();
            AddHookMediaPlayer();
            return PlayUnseen(path, format, start);
        }
        catch (Exception ex)
        {
            MessageBox.Show(UiText.Format(nameof(FrmMain), "MediaPlayError", ex.Message));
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
        if (!plays) StopMediaPlayer();
        SetStatusBarMediaTimings(); // (which sound file plays)
        return plays;
    }

    private int _mediaPlayerRow; // the row the app's own player was last started for
    private ListViewItem _mediaPlayerItem; // the same in the list, whose edits give it another number (a141); null: not from the list

    private int MediaPlayerRow => _mediaPlayerItem == null ? _mediaPlayerRow : _mediaPlayerItem.Index is >= 0 and var at ? at + 1 : -1;

    private void SetMediaPlayerRow(int row) =>
        (_mediaPlayerRow, _mediaPlayerItem) = (row, row > 0 && row <= WorshipListItems?.Items.Count ? WorshipListItems.Items[row - 1] : null);

    // Two rows of the list exchanged what they show: the player's went to the other one.
    private void SwapMediaPlayerRow(ListViewItem one, ListViewItem other)
    {
        if (_mediaPlayerItem == one) _mediaPlayerItem = other;
        else if (_mediaPlayerItem == other) _mediaPlayerItem = one;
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
                if (_mediaPlayerWindow is { InUse: false }) StopMediaPlayer(); // (it ended by itself: the keyboard hook goes too)
            };
            // The window is taken down with its video, or it would stay on the output in black, over a show too (a140, a141).
            _mediaPlayerWindow.VideoEnded += (_, _) =>
            {
                var (file, error) = (_mediaPlayerWindow.ClipFile, _mediaPlayerWindow.ClipError);
                StopMediaPlayer();
                if (error != 0) ReportErrorNotice(UiText.Format(nameof(FrmMain), "MediaPlayError", $"{file} (0x{error:X8})"));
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
    }

    private static Action<string> tellMediaProblem = text => MessageBox.Show(text); // (another one in the tests)

    // format: a row's media options (the media page's, a140); none: as loud as the file, once. start: from there, in seconds.
    private void PlayMediaOnOutputMonitor(string mediaFilePath, SongFormat format = null, double start = 0)
    {
        var output = DisplayInfo.ResolveLaunchDisplays();
        if (!output.Enabled)
        {
            ReportErrorNotice(UiText.Get(nameof(FrmMain), "ConfigureOutputMonitor"));
            return;
        }

        try
        {
            EnsureMediaPlayerWindow();

            // Start the global keyboard hook for the media player
            AddHookMediaPlayer();

            // Apply the output monitor
            _mediaPlayerWindow.ApplyOutputMonitor(output);

            if (Gf.IsAudioFile(mediaFilePath))
            {
                if (!PlayUnseen(mediaFilePath, format, start)) tellMediaProblem(UiText.Format(nameof(FrmMain), "MediaLoadFailed", mediaFilePath));
                return;
            }

            // Show the media player window
            if (!_mediaPlayerWindow.Visible)
            {
                _mediaPlayerWindow.Show();
            }

            // Bring the window to the top (Win32 API)
            IntPtr handle = _mediaPlayerWindow.Handle;

            // Make it topmost
            SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);

            // Bring it to the foreground
            SetForegroundWindow(handle);
            _mediaPlayerWindow.BringToFront();
            _mediaPlayerWindow.Activate();

            // Load and play in one go. Loading paused and then calling
            // Remote_ResumeItemFromStart tore the graph down and rebuilt it,
            // which blanked the output once before the video started.
            int result = _mediaPlayerWindow.PlayStandaloneFile(mediaFilePath, format: format, start: start);
            if (result == 0)
            {
                StopMediaPlayer(); // (first: the message must not open on the output, over a black window there)
                tellMediaProblem(UiText.Format(nameof(FrmMain), "MediaLoadFailed", mediaFilePath));
            }
            else
            {
                // Keep it on top after playback starts
                SetWindowPos(handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_SHOWWINDOW);
                SetForegroundWindow(handle);
                _mediaPlayerWindow.BringToFront();
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(UiText.Format(nameof(FrmMain), "MediaPlayError", ex.Message));
        }
    }

    // For the show (a send, its end, an ended slide show, another output monitor): a sound the operator started plays on (a126, a141).
    public void CloseMediaPlayer()
    {
        if (!Gf.Show.Running) _kept = default; // (the show's end)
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

    // The live media item is a video (the show window's own player); the player's window over it has the keys first.
    private bool LiveVideoPlaying => !VideoOnScreen && Gf.Show.Running && LiveShow is { LiveVideoPlaying: true };

    /// <summary>A sound file the operator started, in whatever way, plays or is paused with the player's window hidden.</summary>
    internal bool SoundFileInUse => _mediaPlayerWindow is { IsDisposed: false, Visible: false, InUse: true };

    // With no show there is nothing to step: the sound file has the player's keys (ProcessCmdKey).
    private bool SoundFileAlone => SoundFileInUse && !Gf.Show.Running;

    // From the constructor. The hook runs while the player is in use and while a show runs (Esc and Ctrl+M reach the app from
    // the deck's slide show window, which has the keyboard after a Space or a click there).
    private void WireMediaKeys()
    {
        _globalShortcuts.Front = KeyboardFrontNow;
        _globalShortcuts.VideoOnScreen = () => VideoOnScreen;
        _globalShortcuts.LiveVideoPlaying = () => LiveVideoPlaying;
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
                else if (Gf.Show.Running) RemoteControlLiveShow(LiveShowAction.Remote_SoundPausePlay);
                break;
            case MediaKeyAction.StopSound when !VideoOnScreen:
                if (SoundFileInUse) StopMediaPlayer();
                else if (Gf.Show.Running) RemoteControlLiveShow(LiveShowAction.Remote_SoundStop);
                break;
            case MediaKeyAction.EndShow:
                LiveShow?.PostEndShowRequest();
                break;
            case MediaKeyAction.PausePlay when LiveVideoPlaying:
                LiveShow.Remote_MediaItemPausePlay();
                break;
            case MediaKeyAction.StopPlaying or MediaKeyAction.CloseVideo when LiveVideoPlaying:
                LiveShow.StopLiveVideo();
                break;
            case MediaKeyAction.Mute when LiveVideoPlaying:
                LiveShow.ToggleLiveVideoMute();
                break;
            case MediaKeyAction.CloseVideo when VideoOnScreen:
                StopMediaPlayer();
                break;
            case MediaKeyAction.PausePlay when VideoOnScreen || SoundFileAlone:
                _mediaPlayerWindow.PausePlayOrRestart();
                break;
            case MediaKeyAction.StopPlaying when VideoOnScreen || SoundFileAlone:
                StopMediaPlayer(); // (its window too, which would stay in black: a140, a141)
                break;
            case MediaKeyAction.Mute when VideoOnScreen || SoundFileAlone:
                _mediaPlayerWindow.ToggleStandaloneMute();
                break;
        }
    }

    /// <summary>Pause or play (the live tool row's media button): the player's file, else the live item's own media, else with no show the output item's (a141).</summary>
    private void PausePlayMedia()
    {
        if (_mediaPlayerWindow is { IsDisposed: false, InUse: true }) _mediaPlayerWindow.PausePlayOrRestart();
        else if (Gf.Show.Running) RemoteControlLiveShow(LiveShowAction.Remote_MediaItemPausePlay);
        else StripPlayOrPause();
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
