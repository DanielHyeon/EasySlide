using static Axicultus.Interop.DesktopWindows;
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
        if (itemType == "M")
        {
            if (string.IsNullOrWhiteSpace(idValue) || !File.Exists(idValue))
            {
                MessageBox.Show(UiText.Format(nameof(FrmMain), "MediaFileNotFound", idValue));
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
        Gf.Play_Media(songTitle, title);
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
            if (string.IsNullOrWhiteSpace(idValue) || !File.Exists(idValue))
            {
                MessageBox.Show(UiText.Format(nameof(FrmMain), "MediaFileNotFound", idValue));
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

    private void PlayMediaOnOutputMonitor(string mediaFilePath)
    {
        var output = DisplayInfo.ResolveLaunchDisplays();
        if (!output.Enabled)
        {
            MessageBox.Show(UiText.Get(nameof(FrmMain), "ConfigureOutputMonitor"));
            return;
        }

        try
        {
            // Create the FrmLaunchMediaPlayer instance, or reuse it
            if (_mediaPlayerWindow == null || _mediaPlayerWindow.IsDisposed)
            {
                _mediaPlayerWindow = new FrmLaunchMediaPlayer();
                WatchOnAir(_mediaPlayerWindow);

                // Double click closes it
                _mediaPlayerWindow.DoubleClick += (s, e) =>
                {
                    StopMediaPlayer();
                };

                // Remove the global keyboard hook when the window closes
                _mediaPlayerWindow.FormClosed += (s, e) =>
                {
                    RemoveHookMediaPlayer();
                };
            }

            // Start the global keyboard hook for the media player
            AddHookMediaPlayer();

            // Apply the output monitor
            _mediaPlayerWindow.ApplyOutputMonitor(output);

            if (Gf.IsAudioFile(mediaFilePath))
            {
                if (_mediaPlayerWindow.PlayStandaloneFile(mediaFilePath, unseen: true) == 0)
                {
                    StopMediaPlayer();
                    MessageBox.Show(UiText.Format(nameof(FrmMain), "MediaLoadFailed", mediaFilePath));
                }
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
            int result = _mediaPlayerWindow.PlayStandaloneFile(mediaFilePath);
            if (result == 0)
            {
                MessageBox.Show(UiText.Format(nameof(FrmMain), "MediaLoadFailed", mediaFilePath));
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

    // Closes the media player window
    public void CloseMediaPlayer()
    {
        if (_mediaPlayerWindow is { IsDisposed: false, InUse: true })
        {
            _mediaPlayerWindow.Remote_StopItem();
            _mediaPlayerWindow.Hide();
        }
        if (_isMediaPlayerHookActive) RemoveHookMediaPlayer();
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
                HookManager.KeyDown += HookManager_MediaPlayer_KeyDown;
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
            HookManager.KeyDown -= HookManager_MediaPlayer_KeyDown;
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Failed to remove media player hook: {ex.Message}");
        }
    }

    /// <summary>
    /// Global keyboard event handler used only by the media player.
    /// </summary>
    private void HookManager_MediaPlayer_KeyDown(object sender, KeyEventArgs e)
    {
        // Acts only while the media player is shown or plays an audio file unseen
        if (_mediaPlayerWindow == null || _mediaPlayerWindow.IsDisposed || !_mediaPlayerWindow.InUse)
        {
            return;
        }

        _globalShortcuts.OnMediaKey(e.KeyCode);
    }

    /// <summary>
    /// Handles a key for the media player.
    /// </summary>
    private void HandleMediaPlayerKey(Keys key)
    {
        if (_mediaPlayerWindow == null || _mediaPlayerWindow.IsDisposed || !_mediaPlayerWindow.InUse)
            return;
        // An audio file has no window of its own: Space, Enter, S and M are the show's or the typing's then, only Esc stops it.
        if (!_mediaPlayerWindow.Visible && key != Keys.Escape)
            return;

        switch (key)
        {
            case Keys.Escape:
                // ESC: stop the media and hide the window
                StopMediaPlayer();
                break;

            case Keys.Space:
                // Space: toggle pause/play
                _mediaPlayerWindow.Remote_PausePlayItem();
                break;

            case Keys.Enter:
                // Enter: restart playback
                _mediaPlayerWindow.Remote_ResumeItemFromStart();
                break;

            case Keys.S:
                // S: stop
                _mediaPlayerWindow.Remote_StopItem();
                break;

            case Keys.M:
                // M: toggle mute
                _mediaPlayerWindow.ToggleStandaloneMute();
                break;
        }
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
