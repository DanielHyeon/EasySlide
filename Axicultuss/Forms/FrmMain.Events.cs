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

public partial class FrmMain : Form
{
    private void Form1_Resize(object sender, EventArgs e)
    {
        if (FormFirstLoad && base.WindowState == FormWindowState.Maximized)
        {
            ApplySplitterValues();
            FormFirstLoad = false;
        }
    }

    private void LiveShow_OnMessage(int MsgCode, string MsgString)
    {
        switch (MsgCode)
        {
            case 7:
                Remote_SongChanged();
                break;
            case 9:
                Remote_SlideChanged();
                break;
            case 8:
                Remote_MovedToGapItem();
                break;
            case 10:
                Remote_EndShow();
                break;
            case 11:
                Remote_ShowStopped();
                break;
        }
    }

    private void AlertWindow_OnMessage(int MsgCode, string MsgString)
    {
        if (!Licence.Allows(LicenceAction.SendOutsideOrder)) return; // before the flags: the next show would send it
        switch (MsgCode)
        {
            case 0:
                Gf.Alert.MessageRequested = true;
                if (!Gf.Show.Running)
                {
                    GoLive(InStatus: true);
                }
                else
                {
                    RemoteControlLiveShow(LiveShowAction.Remote_MessageAlertRequested);
                }
                break;
            case 1:
                Gf.Alert.ParentalRequested = true;
                if (!Gf.Show.Running)
                {
                    GoLive(InStatus: true);
                }
                else
                {
                    RemoteControlLiveShow(LiveShowAction.Remote_ParentalAlertRequested);
                }
                break;
        }
    }

    private void panelPreviewTop_Resize(object sender, EventArgs e)
    {
        int groupLeft = panelPreviewTop.Width - IndgroupBox1.Width;
        groupLeft = ((groupLeft > 0) ? (groupLeft / 2) : 0) + IndPanel.AutoScrollPosition.X; // (scrolled sideways in a narrow panel, a121)
        IndgroupBox1.Left = groupLeft;
        IndgroupBox2.Left = groupLeft;
        IndgroupBox3.Left = groupLeft;
        IndgroupBox4.Left = groupLeft;
        Ind_checkBox.Left = groupLeft;
        panelIndTemplate.Left = Ind_checkBox.Left + Ind_checkBox.Width + 4;
        if (flowLayoutPreviewPowerPoint.Visible)
        {
            DisplayPreviewPowerPointThumbnails(Gf.PreviewItem.CurSlide);
        }
    }

    private void panelPreviewBottom_Resize(object sender, EventArgs e)
    {
        ResizeSampleScreen(panelPreviewBottom, PreviewHolder, PreviewBack);
    }

    private void panelOutputTop_Resize(object sender, EventArgs e)
    {
        OutputPanelDisplayName.Columns[0].Width = OutputPanelDisplayName.Width - 5;
        if (flowLayoutOutputPowerPoint.Visible)
        {
            DisplayOutputPowerPointThumbnails(Gf.OutputItem.CurSlide);
        }
    }

    private void panelOutputBottom_Resize(object sender, EventArgs e)
    {
        ResizeOutputBottomPanel();
    }

    private void IndradioButtonTextFormatInfo_Click(object sender, EventArgs e)
    {
        SetPreviewAreas();
    }

    private void IndcbPreviewNotes_Click(object sender, EventArgs e)
    {
        SetNotesPreview(IndcbPreviewNotes.Checked);
    }

    // The closing work below has started (it runs once). Read by Start_Presentation after a modal show.
    private bool closingWorkStarted;
    // FormClosing came while Windows asked whether it may end the session; the work waits for FormClosed.
    private bool closingWorkDeferred;

    // Set while a form of this app handles WM_QUERYENDSESSION, or WM_ENDSESSION with wParam TRUE (UI thread
    // only). A close reason of WindowsShutDown is not enough: WinForms keeps that reason on the form after a
    // cancelled shutdown, so a later Task Manager close would report it as well.
    internal static int QueryEndSessionDepth;
    internal static int EndSessionDepth;
    // Set (never cleared) once a form of this app has handled WM_ENDSESSION with wParam TRUE: the session
    // ends and the app with it. Read by the code that runs after a modal show (Start_Presentation, GoLive).
    internal static bool SessionEnded;

    /// <summary>The main form is being closed (or the Windows session is ending): no more UI work after a show.</summary>
    internal bool MainFormClosing => closingWorkStarted || SessionEnded || IsDisposed || Disposing;
    internal const int WM_QUERYENDSESSION = 0x0011;
    internal const int WM_ENDSESSION = 0x0016;

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_QUERYENDSESSION)
        {
            QueryEndSessionDepth++;
            try
            {
                base.WndProc(ref m);
            }
            finally
            {
                QueryEndSessionDepth--;
            }
            return;
        }
        if (m.Msg == WM_ENDSESSION && m.WParam != IntPtr.Zero)
        {
            SessionEnded = true;
            EndSessionDepth++;
            try
            {
                base.WndProc(ref m);
            }
            finally
            {
                EndSessionDepth--;
            }
            return;
        }
        if (m.Msg == Util.DiNative.WM_DEVICECHANGE) CaptureDevices.DevicesChanged();
        base.WndProc(ref m);
    }

    private void OnMonitorSettingsChanged(object sender, EventArgs e)
    {
        if (MainFormClosing || !IsHandleCreated)
            return;
        try
        {
            BeginInvoke(() =>
            {
                try { RefreshMonitorLayout(); }
                finally { _keyScreen?.DisplaysRead(); } // (closed since the change: judged again with the monitors read now)
            });
        }
        catch (InvalidOperationException) when (MainFormClosing || !IsHandleCreated)
        {
            // The main window was destroyed before the callback could be queued.
        }
    }

    // A Remote Desktop connection takes the real monitors out of this session (and, by its sound setting, the sound
    // devices): the output is not on the projector and OBS can lose the mixer. Measured on the broadcast PC 2026-12-05.
    private void OnSessionSwitch(object sender, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        if (e.Reason != Microsoft.Win32.SessionSwitchReason.RemoteConnect || MainFormClosing || !IsHandleCreated)
            return;
        try
        {
            BeginInvoke(WarnRemoteDesktop);
        }
        catch (InvalidOperationException) when (MainFormClosing || !IsHandleCreated)
        {
            // The main window was destroyed before the callback could be queued.
        }
    }

    private int remoteDesktopWarningOpen;

    // On a thread of its own and above the other windows: the box never blocks the main form (a service may be
    // running). Not a pool thread: the box holds its thread for as long as nobody answers it.
    private void WarnRemoteDesktop()
    {
        if (Interlocked.Exchange(ref remoteDesktopWarningOpen, 1) == 1)
            return; // (still open from the last connection)
        const string listSessions = "query session"; // not UI text
        const string backToConsole = "tscon ID /dest:console"; // not UI text
        string text = UiText.Format(nameof(FrmMain), "RemoteDesktopWarning", listSessions, backToConsole);
        var thread = new Thread(() =>
        {
            try
            {
                // 0x1000 is MB_SYSTEMMODAL: topmost every time. MB_TOPMOST and a TopMost owner form gave a topmost box
                // only for the first box of a process (measured).
                MessageBox.Show(text, Application.ProductName, MessageBoxButtons.OK, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button1, (MessageBoxOptions)0x1000);
            }
            catch (Exception ex)
            {
                Trace.WriteLine($"Remote Desktop warning failed: {ex.Message}");
            }
            finally
            {
                Volatile.Write(ref remoteDesktopWarningOpen, 0);
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    private void RefreshMonitorLayout()
    {
        if (MainFormClosing || DisplayInfo.Output.Bounds.Width <= 0)
            return;

        var updated = DisplayInfo.ResolveLaunchDisplays();
        if (updated == DisplayInfo.Output)
        {
            if (Gf.Show.Running)
                LiveShow?.RefreshLiveMediaMonitor();
            return;
        }

        StopRunningShowSafely("Output monitor changed");
        if (_mediaPlayerWindow is { IsDisposed: false, InUse: true })
            TryStep("Stop media after monitor change", CloseMediaPlayer);

        DisplayInfo.ApplyLaunchDisplays(updated);
        if (CameraWindow != null) OpenCameraWindow(); // (it goes there too, a141)
        SetStatusbarSize();
    }

    private void Form1_FormClosing(object sender, FormClosingEventArgs e)
    {
        // Cancelled already (validation, an owned window): the form stays open, so nothing is closed.
        if (e.Cancel)
        {
            return;
        }
        // Windows asks whether it may end the session (WM_QUERYENDSESSION). The shutdown can still be
        // cancelled afterwards (by another program or the user), leaving this app running, so nothing that
        // cannot be undone happens here. FormClosed follows only when the session really ends
        // (WM_ENDSESSION with wParam TRUE) and does the closing work then.
        if (QueryEndSessionDepth > 0)
        {
            closingWorkDeferred = true;
            return;
        }
        RunClosingWork(e.CloseReason, atSessionEnd: false);
    }

    private void Form1_FormClosed(object sender, FormClosedEventArgs e)
    {
        // Deferred at the query, or a WM_ENDSESSION with wParam TRUE that came without a query before it.
        if (closingWorkDeferred || EndSessionDepth > 0)
        {
            RunClosingWork(e.CloseReason, atSessionEnd: EndSessionDepth > 0);
        }
    }

    /// <summary>
    /// The main form's closing work (show end, hooks, saved form state, PowerPoint, temporary files), once:
    /// from FormClosing, or from FormClosed after the closing was deferred. Controls still exist at
    /// FormClosed (Dispose comes after it). At the end of a Windows session (inside WM_ENDSESSION) Windows
    /// may end the process at any moment, so the hooks and the saved form state come first there. The show
    /// end and PowerPoint steps still run after them, but their PowerPoint calls fail at once (COM refuses
    /// outgoing calls during that sent message, RPC_E_CANTCALLOUT_ININPUTSYNCCALL) and are logged; Windows
    /// ends PowerPoint itself. Otherwise the order is the one the closing always had.
    /// </summary>
    private void RunClosingWork(CloseReason reason, bool atSessionEnd)
    {
        if (closingWorkStarted)
        {
            return;
        }
        closingWorkStarted = true;
        if (!ForceFormClose)
        {
            // Each step on its own: one that fails is logged and the ones after it still run (PowerPoint is still let
            // go). EndShowBeforeClosing catches and logs its own failures; the hooks' removal catches only Win32Exception.
            bool failed = false;
            void Closing(string what, Action step)
            {
                try
                {
                    step();
                }
                catch (Exception ex)
                {
                    failed = true;
                    WriteDebugLogThrottled("Closing: " + what, ex);
                }
            }
            Closing("log the worship list", () => WriteDebugLog($"Closing with {WorshipListItems.Items.Count} items in {Gf.Paths.WorshipDir + Gf.OpenLists.WorshipList + ".json"}"));
            Closing("close the live camera window", CloseCameraWindow);
            Closing("stop the media player", StopMediaPlayer);

            if (atSessionEnd)
            {
                WriteDebugLog("Windows is ending the session: saving the form state first; the PowerPoint calls after it are made but fail at once inside WM_ENDSESSION (RPC_E_CANTCALLOUT_ININPUTSYNCCALL, logged); Windows ends PowerPoint itself");
                Closing("remove the function-key hook", RemoveHookBlackScreen);
                Closing("remove the arrow hook", RemoveHookSlideUpDown);
                if (SaveToRegistryOnClosing)
                {
                    Closing("save the form state", SaveFormStateToRegistry);
                }
                EndShowBeforeClosing(reason);
            }
            else
            {
                EndShowBeforeClosing(reason);

                Closing("remove the function-key hook", RemoveHookBlackScreen);
                Closing("remove the arrow hook", RemoveHookSlideUpDown);

                if (SaveToRegistryOnClosing)
                {
                    Closing("save the form state", SaveFormStateToRegistry);
                }
            }
            //daniel
            //???? ??????????????
            Closing("shut PowerPoint down", () => Gf.ShutdownPowerpoint(MainPPT));
            Closing("stop drawing the next item's slides", () =>
            {
                StopNextSlides();
                DropUnsavedNextSlides(); // (the temporary folder goes next)
            }); // (they are saved in the temporary folder)
            Closing("release the session's temporary folder", Gf.ReleaseSessionTempDirectory);

            WriteDebugLog(failed ? "=== FORM CLOSED (a closing step failed: logged above) ===" : "=== FORM CLOSED SUCCESSFULLY ===");
        }
        EndCaptions(); // the camera captions (FrmMain.Captions.cs), after the work above (first at a session's end)
        EndOnAirMark(); // a089: after every output has gone
        Guard("end the licence check", () => LicenceSession?.Dispose()); // (writes the open time once more)
    }

    //private void tabControlSource_Resize(object sender, EventArgs e)
    //{
    //    if (Gf.formLoaded)
    //    {
    //        UpdateDisplayPanelData(RefreshSlides: false);
    //    }
    //}

    private void Def_Media_Clicked()
    {
        MediaPlayerSettings media = new()
        {
            Option = Gf.ListFormat.MediaOption,
            Location = Gf.ListFormat.MediaLocation,
            CaptureDeviceNumber = Gf.ListFormat.MediaCaptureDeviceNumber,
            OutputMonitorName = Gf.ListFormat.MediaOutputMonitorName,
            Volume = Gf.ListFormat.MediaVolume,
            Balance = Gf.ListFormat.MediaBalance,
            Mute = Gf.ListFormat.MediaMute,
            Repeat = Gf.ListFormat.MediaRepeat,
            Widescreen = Gf.ListFormat.MediaWidescreen,
        };
        using FrmMediaPlayerControl frmMediaPlayerControl = new(media);
        if (frmMediaPlayerControl.ShowDialog() == DialogResult.OK)
        {
            Gf.ListFormat.MediaOption = media.Option;
            Gf.ListFormat.MediaLocation = media.Location;
            Gf.ListFormat.MediaCaptureDeviceNumber = media.CaptureDeviceNumber;
            Gf.ListFormat.MediaOutputMonitorName = media.OutputMonitorName;
            Gf.ListFormat.MediaVolume = media.Volume;
            Gf.ListFormat.MediaBalance = media.Balance;
            Gf.ListFormat.MediaMute = media.Mute;
            Gf.ListFormat.MediaRepeat = media.Repeat;
            Gf.ListFormat.MediaWidescreen = media.Widescreen;
            AssignMediaText(Def_AssignMedia, Gf.ListFormat.MediaOption);
            ApplyDefaultData(StartAtFirstSlide: false);
        }
    }

    private void Def_Region_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Def_Region, e.ClickedItem.Name, Def_ShowRegion1, Def_ShowRegion2, Def_ShowRegionBoth);
        Gf.ListFormat.ShowLyrics = DataUtil.ObjToInt(Def_Region.Tag);
        ApplyDefaultData(StartAtFirstSlide: false);
    }

    private void Def_VAlign_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Def_VAlign, e.ClickedItem.Name, Def_VAlignTop, Def_VAlignCentre, Def_VAlignBottom);
        Gf.ListFormat.ShowVerticalAlign = DataUtil.ObjToInt(Def_VAlign.Tag);
        ApplyDefaultData(StartAtFirstSlide: false);
    }

    private void Def_R1Align_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Def_R1Align, e.ClickedItem.Name, Def_R1AlignLeft, Def_R1AlignCentre, Def_R1AlignRight);
        Gf.Folders[0].FontAlign[0] = DataUtil.ObjToInt(Def_R1Align.Tag);
        ApplyDefaultData(StartAtFirstSlide: false);
    }

    private void Def_R2Align_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Def_R2Align, e.ClickedItem.Name, Def_R2AlignLeft, Def_R2AlignCentre, Def_R2AlignRight);
        Gf.Folders[0].FontAlign[1] = DataUtil.ObjToInt(Def_R2Align.Tag);
        ApplyDefaultData(StartAtFirstSlide: false);
    }

    private void Def_ImageMode_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Def_ImageMode, e.ClickedItem.Name, Def_ImageTile, Def_ImageCentre, Def_ImageBestFit);
        Gf.ListFormat.BackgroundMode = (ImageMode)DataUtil.ObjToInt(Def_ImageMode.Tag);
        ApplyDefaultData(StartAtFirstSlide: false);
    }

    private void Def_TransSelectedIndexChanged(object sender, EventArgs e)
    {
        if (!(UpdatingDefaultFields | InitFormLoad))
        {
            ToolStripComboBox toolStripComboBox = (ToolStripComboBox)sender;
            ImageTransitionControl.TransitionAction transitionAction = (toolStripComboBox.Name == "Def_TransItem") ? ImageTransitionControl.TransitionAction.AsStoredItem : ImageTransitionControl.TransitionAction.AsStoredSlide;
            Gf.ListFormat.ShowItemTransition = Def_TransItem.SelectedIndex;
            Gf.ListFormat.ShowSlideTransition = Def_TransSlides.SelectedIndex;
            ApplyDefaultData(StartAtFirstSlide: false, transitionAction);
        }
    }

    private void Ind_Items_MouseUp(object sender, MouseEventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        string name = toolStripButton.Name;
        if (name == "Ind_LoadTemplate")
        {
            if (Gf.PreviewItem.ItemID != "")
            {
                LoadIndividualTemplate();
            }
        }
        else if (name == "Ind_SaveTemplate")
        {
            if (Gf.PreviewItem.ItemID != "")
            {
                SaveIndividualTemplate(Gf.PreviewItem.Title);
            }
        }
        else if (name == "Ind_Shadow")
        {
            Gf.PreviewItem.Format.UseShadowFont = (toolStripButton.Checked ? 1 : 0);
            UpdateFormatData(StartAtFirstSlide: false);
        }
        else if (name == "Ind_Outline")
        {
            Gf.PreviewItem.Format.UseOutlineFont = (toolStripButton.Checked ? 1 : 0);
            UpdateFormatData(StartAtFirstSlide: false);
        }
        else if (name == "Ind_Interlace")
        {
            Gf.PreviewItem.Format.ShowInterlace = (toolStripButton.Checked ? 1 : 0);
            UpdateFormatData(StartAtFirstSlide: false);
        }
        else if (name == "Ind_Notations")
        {
            Gf.PreviewItem.Format.ShowNotations = (toolStripButton.Checked ? 1 : 0);
            UpdateFormatData(StartAtFirstSlide: false); // a071: the preview, the output and the show stay on their lines
        }
        else if (name == "Ind_CapoDown")
        {
            Gf.PreviewItem.Format.PreviousTransposeOffset = Gf.PreviewItem.Format.TransposeOffset;
            Gf.PreviewItem.Format.TransposeOffset = Gf.IncrementChord(ref Gf.PreviewItem.Format.TransposeOffset, -1);
            UpdateFormatData(StartAtFirstSlide: false);
        }
        else if (name == "Ind_CapoUp")
        {
            Gf.PreviewItem.Format.PreviousTransposeOffset = Gf.PreviewItem.Format.TransposeOffset;
            Gf.PreviewItem.Format.TransposeOffset = Gf.IncrementChord(ref Gf.PreviewItem.Format.TransposeOffset, 1);
            UpdateFormatData(StartAtFirstSlide: false);
        }
        else if (name == "Ind_NoImage")
        {
            ClearFormatPicture();
        }
        else if (name == "Ind_BackColour")
        {
            // SongFormat 색상은 ARGB int 로 보관 → Color 로 풀어 대화상자에 넘기고, 성공 시 다시 int 로 저장.
            Color back0 = Color.FromArgb(Gf.PreviewItem.Format.ShowScreenColour[0]);
            Color back1 = Color.FromArgb(Gf.PreviewItem.Format.ShowScreenColour[1]);
            if (Gf.SelectBackgroundColors(Ind_BackColour, ref back0, ref back1, ref Gf.PreviewItem.Format.ShowScreenStyle, IsDefault: false))
            {
                Gf.PreviewItem.Format.ShowScreenColour[0] = back0.ToArgb();
                Gf.PreviewItem.Format.ShowScreenColour[1] = back1.ToArgb();
                ClearFormatPicture();
            }
        }
        else if (name == "Ind_AssignMedia")
        {
            Ind_Media_Clicked();
        }
        else if (name == "Ind_HideDisplayPanel")
        {
            Gf.PreviewItem.Format.HideDisplayPanel = (toolStripButton.Checked ? 1 : 0);
            UpdateFormatData(StartAtFirstSlide: false);
        }
    }

    private void Ind_Media_Clicked()
    {
        SongFormat format = Gf.PreviewItem.Format;
        MediaPlayerSettings media = new()
        {
            Option = format.MediaOption,
            Location = format.MediaLocation,
            CaptureDeviceNumber = format.MediaCaptureDeviceNumber,
            OutputMonitorName = format.MediaOutputMonitorName,
            Volume = format.MediaVolume,
            Balance = format.MediaBalance,
            Mute = format.MediaMute,
            Repeat = format.MediaRepeat,
            Widescreen = format.MediaWidescreen,
        };
        using FrmMediaPlayerControl frmMediaPlayerControl = new(media, Gf.PreviewItem);
        if (frmMediaPlayerControl.ShowDialog() == DialogResult.OK)
        {
            format.MediaOption = media.Option;
            format.MediaLocation = media.Location;
            format.MediaCaptureDeviceNumber = media.CaptureDeviceNumber;
            format.MediaOutputMonitorName = media.OutputMonitorName;
            format.MediaVolume = media.Volume;
            format.MediaBalance = media.Balance;
            format.MediaMute = media.Mute;
            format.MediaRepeat = media.Repeat;
            format.MediaWidescreen = media.Widescreen;
            AssignMediaText(Ind_AssignMedia, format.MediaOption);
            UpdateFormatData(StartAtFirstSlide: false);
        }
    }

    private void Ind_RegionsFormat_MouseUp(object sender, MouseEventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        bool @checked = toolStripButton.Checked;
        string name = toolStripButton.Name;
        if (name == "Ind_R1Bold")
        {
            Gf.PreviewItem.Format.ShowFontBold[0] = (@checked ? 1 : 0);
            UpdateFormatData();
        }
        else if (name == "Ind_R1Underline")
        {
            Gf.PreviewItem.Format.ShowFontUnderline[0] = (@checked ? 1 : 0);
            UpdateFormatData();
        }
        else if (name == "Ind_R1Colour")
        {
            // SongFormat 글자색은 ARGB int → Color 로 풀어 선택, 성공 시 다시 int 로 저장.
            Color r1Colour = Color.FromArgb(Gf.PreviewItem.Format.ShowFontColour[0]);
            if (Gf.SelectColorFromBtn(Ind_R1Colour, ref r1Colour))
            {
                Gf.PreviewItem.Format.ShowFontColour[0] = r1Colour.ToArgb();
                UpdateFormatData(StartAtFirstSlide: false);
            }
        }
        else if (name == "Ind_R2Bold")
        {
            Gf.PreviewItem.Format.ShowFontBold[1] = (@checked ? 1 : 0);
            UpdateFormatData();
        }
        else if (name == "Ind_R2Underline")
        {
            Gf.PreviewItem.Format.ShowFontUnderline[1] = (@checked ? 1 : 0);
            UpdateFormatData();
        }
        else if (name == "Ind_R2Colour")
        {
            // SongFormat 글자색은 ARGB int → Color 로 풀어 선택, 성공 시 다시 int 로 저장.
            Color r2Colour = Color.FromArgb(Gf.PreviewItem.Format.ShowFontColour[1]);
            if (Gf.SelectColorFromBtn(Ind_R2Colour, ref r2Colour))
            {
                Gf.PreviewItem.Format.ShowFontColour[1] = r2Colour.ToArgb();
                UpdateFormatData(StartAtFirstSlide: false);
            }
        }
    }

    private void Ind_R1Italics_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Ind_R1Italics, e.ClickedItem.Name, Ind_R1Italics0, Ind_R1Italics1, Ind_R1Italics2);
        int italicMode = DataUtil.ObjToInt(Ind_R1Italics.Tag);
        if (italicMode == 2)
        {
            Gf.PreviewItem.Format.ShowFontItalic[0] = 0;
            Gf.PreviewItem.Format.ShowFontItalic[2] = 1;
        }
        else
        {
            Gf.PreviewItem.Format.ShowFontItalic[0] = italicMode;
            Gf.PreviewItem.Format.ShowFontItalic[2] = italicMode;
        }
        UpdateFormatData();
    }

    private void Ind_R2Italics_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Ind_R2Italics, e.ClickedItem.Name, Ind_R2Italics0, Ind_R2Italics1, Ind_R2Italics2);
        int italicMode = DataUtil.ObjToInt(Ind_R2Italics.Tag);
        if (italicMode == 2)
        {
            Gf.PreviewItem.Format.ShowFontItalic[1] = 0;
            Gf.PreviewItem.Format.ShowFontItalic[3] = 1;
        }
        else
        {
            Gf.PreviewItem.Format.ShowFontItalic[1] = italicMode;
            Gf.PreviewItem.Format.ShowFontItalic[3] = italicMode;
        }
        UpdateFormatData();
    }

    private void Ind_Region_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Ind_Region, e.ClickedItem.Name, Ind_ShowRegion1, Ind_ShowRegion2, Ind_ShowRegionBoth);
        Gf.PreviewItem.Format.ShowLyrics = DataUtil.ObjToInt(Ind_Region.Tag);
        UpdateFormatData(StartAtFirstSlide: false);
    }

    private void Ind_VAlign_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Ind_VAlign, e.ClickedItem.Name, Ind_VAlignTop, Ind_VAlignCentre, Ind_VAlignBottom);
        Gf.PreviewItem.Format.ShowVerticalAlign = DataUtil.ObjToInt(Ind_VAlign.Tag);
        UpdateFormatData(StartAtFirstSlide: false);
    }

    private void Ind_ImageMode_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Ind_ImageMode, e.ClickedItem.Name, Ind_ImageTile, Ind_ImageCentre, Ind_ImageBestFit);
        Gf.PreviewItem.Format.BackgroundMode = (ImageMode)DataUtil.ObjToInt(Ind_ImageMode.Tag);
        Gf.SetShowBackground(Gf.PreviewItem, ref PreviewScreen);
        UpdateFormatData(StartAtFirstSlide: false);
    }

    private void Ind_R1Align_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Ind_R1Align, e.ClickedItem.Name, Ind_R1AlignLeft, Ind_R1AlignCentre, Ind_R1AlignRight);
        Gf.PreviewItem.Format.ShowFontAlign[0] = DataUtil.ObjToInt(Ind_R1Align.Tag);
        UpdateFormatData(StartAtFirstSlide: false);
    }

    private void Ind_R2Align_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Ind_R2Align, e.ClickedItem.Name, Ind_R2AlignLeft, Ind_R2AlignCentre, Ind_R2AlignRight);
        Gf.PreviewItem.Format.ShowFontAlign[1] = DataUtil.ObjToInt(Ind_R2Align.Tag);
        UpdateFormatData(StartAtFirstSlide: false);
    }

    private void PraiseBook_SelectedIndexChanged(object sender, EventArgs e)
    {
        if (!InitFormLoad)
        {
            PraiseBookList_Change();
        }
    }

    private void PowerPointImage_MouseUp(object sender, MouseEventArgs e)
    {
        if (pptDoubleClickInProgress)
        {
            return;
        }

        // KeyboardActionHandler를 통해 처리
        _keyboardHandler.HandlePowerPointThumbnailClick((Control)sender, e);
    }

    /// <summary>
    /// PowerPoint ImageCanvas KeyUp 이벤트
    /// </summary>
    private void PowerPointImage_KeyUp(object sender, KeyEventArgs e)
    {
        Control control = (Control)sender;
        string panelName = control.Name == "PP_Preview"
            ? "flowLayoutPreviewPowerPoint"
            : "flowLayoutOutputPowerPoint";

        _keyboardHandler.HandlePowerPointContainerKeyUp(panelName, e.KeyCode, e.Shift);
    }

    /// <summary>
    /// PowerPoint Preview FlowLayoutPanel KeyUp 이벤트
    /// </summary>
    private void flowLayoutPreviewPowerPoint_KeyUp(object sender, KeyEventArgs e)
    {
        _keyboardHandler.HandlePowerPointContainerKeyUp("flowLayoutPreviewPowerPoint", e.KeyCode, e.Shift);
    }

    /// <summary>
    /// PowerPoint Output FlowLayoutPanel KeyUp 이벤트
    /// </summary>
    private void flowLayoutOutputPowerPoint_KeyUp(object sender, KeyEventArgs e)
    {
        _keyboardHandler.HandlePowerPointContainerKeyUp("flowLayoutOutputPowerPoint", e.KeyCode, e.Shift);
    }
}
