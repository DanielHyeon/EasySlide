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

// The show: going live, moving between items and slides, black and clear screens, and remote and keyboard control.
public partial class FrmMain
{
    private void SetAutoRotateButtons()
    {
        Gf.AssignDropDownItem(SelectedMenuItemName: (Gf.Flow.AutoRotateStyle == 0) ? Main_Rotate0.Name : ((Gf.Flow.AutoRotateStyle == 1) ? Main_Rotate1.Name : ((Gf.Flow.AutoRotateStyle != 2) ? Main_Rotate3.Name : Main_Rotate2.Name)), SelectedBtn: Main_RotateStyle, InMenuItem1: Main_Rotate0, InMenuItem2: Main_Rotate1, InMenuItem3: Main_Rotate2, InMenuItem4: Main_Rotate3);
        Main_NoRotate.Checked = !Gf.Flow.AutoRotateOn;
    }

    //private void UpdateBackgroundImageButtons(int InMode, int BackgroundImageMode)
    //{
    //    if (BackgroundImageMode < 0 || BackgroundImageMode > 2)
    //    {
    //        return;
    //    }
    //    string text = "";
    //    if (InMode == 1 || InMode == 2)
    //    {
    //        text = "";
    //        if (!Ind_checkBox.Checked)
    //        {
    //            if (BackgroundImageMode.ToString() == Ind_ImageTile.Tag.ToString())
    //            {
    //                text = "Ind_ImageTile";
    //            }
    //            else if (BackgroundImageMode.ToString() == Ind_ImageCentre.Tag.ToString())
    //            {
    //                text = "Ind_ImageCentre";
    //            }
    //            else if (BackgroundImageMode.ToString() == Ind_ImageBestFit.Tag.ToString())
    //            {
    //                text = "Ind_ImageBestFit";
    //            }
    //            if (text != "")
    //            {
    //                Gf.AssignDropDownItem(ref Ind_ImageMode, text, Ind_ImageTile, Ind_ImageCentre, Ind_ImageBestFit);
    //            }
    //        }
    //    }
    //    if (InMode == 0 || InMode == 2)
    //    {
    //        text = "";
    //        if (BackgroundImageMode.ToString() == Def_ImageTile.Tag.ToString())
    //        {
    //            text = "Def_ImageTile";
    //        }
    //        else if (BackgroundImageMode.ToString() == Def_ImageCentre.Tag.ToString())
    //        {
    //            text = "Def_ImageCentre";
    //        }
    //        else if (BackgroundImageMode.ToString() == Def_ImageBestFit.Tag.ToString())
    //        {
    //            text = "Def_ImageBestFit";
    //        }
    //        if (text != "")
    //        {
    //            Gf.AssignDropDownItem(ref Def_ImageMode, text, Def_ImageTile, Def_ImageCentre, Def_ImageBestFit);
    //        }
    //    }
    //    UpdateDefaultNoImageButton();
    //}







    private void btnToOutput_Click(object sender, EventArgs e)
    {
        if (Gf.PreviewItem.ItemID != "")
        {
            CopyPreviewToOutput();
            TellReady();
        }
    }



    // Sends and moves on: one item per press (SendRepeatGuard).
    private void btnToOutputMoveNext_Click(object sender, EventArgs e) => _nextGuard.Run(() =>
    {
        if (Gf.PreviewItem.ItemID != "" && !CopyPreviewToOutput()) return false;
        var sent = (Gf.PreviewItem.ItemID, Gf.PreviewItem.CurItemNo);
        MoveOnAfterSend();
        FocusOutputArea();
        if (sent.ItemID != "") TellReady(sent == (Gf.PreviewItem.ItemID, Gf.PreviewItem.CurItemNo) ? "" : Gf.PreviewItem.Title, andNext: true); // (after the last row the preview stays)
        return true;
    });

    // The next order row into the preview; for a passage or song not in the order (the Bible tab, a chapter from the search)
    // the selected row comes back instead: the row after it would skip what the operator had queued.
    private void MoveOnAfterSend()
    {
        // (with no show, or under the live camera, the item plays later: the row that moves on must not drop its place, a141)
        if (Gf.OutputItem.Type == "M") KeepPlace(Gf.OutputItem.ItemID, Gf.OutputItem.CurItemNo);
        if (Gf.PreviewItem.Source == ItemSource.WorshipList || Gf.PreviewItem.ItemID == "") ManualMoveToItem(Gf.PreviewItem, KeyDirection.NextOne);
        else if (WorshipListItems.SelectedItems.Count > 0) WorshipListIndexChanged();
    }

    // Whether the output item's number is a row of a worship list (a praise book item has a number too: its row in the book). (a137)
    private static bool OutputIsListRow => Gf.OutputItem.CurItemNo > 0 && Gf.OutputItem.Source == ItemSource.WorshipList;

    // Whether the live row's number still tells the live item in the list open now.
    private bool OutputIsRowOfOpenList() =>
        Gf.IsRowOfOpenList(Gf.OutputItem, WorshipListItems.Items.Count, row => WorshipListItems.Items[row - 1].SubItems[1].Text);

    private void UpdateOutputCurItemNo(bool outputRowRemoved = false)
    {
        if (WorshipListItems.Items.Count == 0)
        {
            if (Gf.Show.Running && !Gf.IsFromOpenList(Gf.OutputItem))
            {
                // Another list than the live item's was emptied, or the item is not from a list: the show goes on (a137).
                Gf.Show.StartPresAt = 0;
                ValidateWorshipListItems(ShowErrorMessage: false);
                return;
            }
            if (Gf.Show.Running)
            {
                GoLive(InStatus: false);
            }
            Gf.OutputItem.CurItemNo = 0;
            Gf.Show.StartPresAt = 0;
            return;
        }
        int rowIndex = 0;
        while (true)
        {
            if (rowIndex <= WorshipListItems.Items.Count - 1)
            {
                if (WorshipListItems.Items[rowIndex].SubItems[6].Text == "O")
                {
                    Gf.Show.StartPresAt = rowIndex + 1;
                    if (Gf.OutputItem.CurItemNo != 0)
                    {
                        // (the show window's number too: with two numbers the next slide key loads the live item again)
                        if (Gf.LiveItem.CurItemNo == Gf.OutputItem.CurItemNo) Gf.LiveItem.CurItemNo = Gf.Show.MediaRow = Gf.Show.StartPresAt;
                        MoveKeptPlace(Gf.OutputItem.CurItemNo, Gf.Show.StartPresAt);
                        Gf.OutputItem.CurItemNo = Gf.Show.StartPresAt;
                    }
                    WorshipListItems.Items[rowIndex].EnsureVisible();
                    break;
                }
                rowIndex++;
                continue;
            }
            if (WorshipListItems.Items.Count <= 0)
            {
                break;
            }
            if (Gf.OutputItem.CurItemNo != 0) _kept = default; // (its row is not told from the others)
            if (Gf.Show.StartPresAt > WorshipListItems.Items.Count)
            {
                Gf.Show.StartPresAt = WorshipListItems.Items.Count;
            }
            if (Gf.Show.Running && Gf.OutputItem.CurItemNo != 0 && !outputRowRemoved)
            {
                // No row is marked: the list was loaded after the live item was sent. An edit of another list leaves the live
                // item alone (the next slide key sent that list's row 1); its own list, opened again, gets its mark back (a137).
                if (!OutputIsRowOfOpenList())
                {
                    // (its own list, cleared by the menu and filled again: the old number would mark a row that is not live)
                    Gf.Show.StartPresAt = 0;
                    break;
                }
                if (Gf.Show.StartPresAt == 0)
                {
                    Gf.Show.StartPresAt = Gf.OutputItem.CurItemNo;
                }
            }
            if (Gf.OutputItem.CurItemNo != 0)
            {
                if (Gf.Show.StartPresAt == 0)
                {
                    Gf.Show.StartPresAt = 1;
                }
                WorshipListItems.Items[Gf.Show.StartPresAt - 1].SubItems[6].Text = "O";
                WorshipListItems.Items[Gf.Show.StartPresAt - 1].EnsureVisible();
                Gf.OutputItem.CurItemNo = Gf.Show.StartPresAt;
            }
            break;
        }
        if (Gf.Show.Running)
        {
            ValidateWorshipListItems(ShowErrorMessage: false);
        }
    }

    private void TimerFlasher_Tick(object sender, EventArgs e)
    {
        TimerFlashOn = !TimerFlashOn;
        if (cbGoLive.Checked)
        {
            cbGoLive.ForeColor = (TimerFlashOn ? Gf.ButtonPressedForeColour : Gf.ButtonDefaultForeColour);
        }
        if (cbOutputBlack.Checked)
        {
            cbOutputBlack.ImageIndex = (TimerFlashOn ? 16 : 15);
        }
        if (cbOutputClear.Checked)
        {
            cbOutputClear.ImageIndex = (TimerFlashOn ? 18 : 17);
        }
        //if (cbOutputCam.Checked)
        //{
        //    cbOutputCam.ImageIndex = (TimerFlashOn ? 31 : 30);
        //}
        if (Gf.Show.Running)
        {
            if (Gf.OutputScreen.Dual && Gf.Show.SongChangeShown)
            {
                Focus();
                Gf.Show.SongChangeShown = false;
            }
            if (OutputIsListRow)
            {
                try
                {
                    if (WorshipListItems.Items[Gf.Show.StartPresAt - 1].ImageIndex is 0 or 2 or 4 or 6 or 8 or 28 or 10)
                    {
                        WorshipListItems.Items[Gf.Show.StartPresAt - 1].ImageIndex = WorshipListItems.Items[Gf.Show.StartPresAt - 1].ImageIndex + (TimerFlashOn ? 1 : 0);
                    }
                    else
                    {
                        WorshipListItems.Items[Gf.Show.StartPresAt - 1].ImageIndex = WorshipListItems.Items[Gf.Show.StartPresAt - 1].ImageIndex - 1 + (TimerFlashOn ? 1 : 0);
                    }
                }
                catch
                {
                }
            }
            SyncNativePowerPointSlide();
            _ = RefreshEditedLivePowerPointAsync();
            SetStatusBarMediaTimings();
        }
    }

    private void SyncNativePowerPointSlide()
    {
        if (!Gf.OutputScreen.Dual || Gf.PowerPointRuns.LiveRun != Gf.LivePowerPointRun.Started ||
            Gf.OutputItem.Type != "P" || Gf.LiveItem.Type != "P" ||
            !string.Equals(Gf.OutputItem.Path, Gf.LiveItem.Path, StringComparison.OrdinalIgnoreCase))
            return;

        int loadSerial = Gf.PowerPointRuns.LiveLoadSerial;
        int? slide = Gf.LivePP.ReadRunSlideNumber();
        if (slide == null) NoticeEndedSlideShow();
        if (!Gf.Show.Running || loadSerial != Gf.PowerPointRuns.LiveLoadSerial ||
            !ApplyNativeSlidePosition(Gf.LiveItem, Gf.OutputItem, slide, flowLayoutOutputPowerPoint.SelectedSlide)) return;

        ShowDualMonitorPP_Preview(Gf.OutputItem);
        DisplayOutputPowerPointThumbnails(Gf.OutputItem.CurSlide);
        ShowStatusBarSummary();
    }

    // a116: a slide show that ended in PowerPoint itself (its Esc) is noticed here, not only at the next move. "Gone" is
    // positively established by the lookup; a busy PowerPoint changes nothing.
    private void NoticeEndedSlideShow()
    {
        if (!Gf.Show.Running || checkingLivePowerPoint || PowerPointGate.Busy || PowerPointCallLimit.Current != null || Gf.LivePP.RunShowLost) return;
        Gf.LivePP.RefreshRunShowState();
        Gf.ReportPowerpointShowEnded(Gf.LivePP, Gf.LiveItem);
    }

    internal static bool ApplyNativeSlidePosition(SongSettings live, SongSettings output, int? position, int selectedThumbnail)
    {
        if (position is not int slide || slide < 1 || slide > output.TotalSlides) return false;
        live.CurSlide = slide;
        bool needsRedraw = output.CurSlide != slide || selectedThumbnail != slide;
        output.CurSlide = slide;
        return needsRedraw;
    }

    public void Remote_SongChanged()
    {
        if (Gf.OutputScreen.Dual)
        {
            LoadWorshipListItemToOutput(Gf.LiveItem.CurItemNo, Gf.LiveItem.CurSlide, NotifyLiveShow: false);
            FocusOutputArea();
            Focus();
        }
    }

    public void Remote_SlideChanged()
    {
        if (Gf.OutputScreen.Dual)
        {
            Gf.OutputItem.CurSlide = Gf.LiveItem.CurSlide;
            MoveToSlideOutputItem(Gf.OutputItem, KeyDirection.Refresh, NotifyLiveShow: false);
            FocusOutputArea();
            Focus();
        }
    }

    public void Remote_MovedToGapItem()
    {
        if (Gf.OutputScreen.Dual)
        {
            LoadItem(Gf.OutputItem, "G1", "", 0);
            FocusOutputArea();
            Focus();
        }
    }

    public void Remote_EndShow()
    {
        if (Gf.OutputScreen.Dual)
        {
            GoLive(InStatus: false);
        }
    }

    /// <summary>
    /// Ends a show whose start failed in the dual-monitor branch of Start_Presentation (called from
    /// GoLive(true)). Gf.Show.Running is still true here, so GoLive(false) takes the Stop button's
    /// path: ShowRunning = false, LiveShow.StopShow() (FormClosingCleanup: screen saver restored,
    /// the presentations opened for the show closed, task bar shown; the window hidden),
    /// UpdateWorshipShowIcons(). The initialisation may have stopped anywhere, even after a slide
    /// show or media had started on the projector, so all of that is needed. Each step is guarded:
    /// whatever throws, this form ends in "show off" with ShowRunning false. Setting cbGoLive.Checked
    /// raises CheckedChanged, whose only listener hides the camera caption (FrmMain.Captions.cs) and must
    /// never call back into GoLive; its Click handler is not raised, so the nested GoLive(false) re-enters nothing.
    /// </summary>
    private void EndFailedShowStart()
    {
        try
        {
            GoLive(InStatus: false);
        }
        catch (Exception ex)
        {
            // StopShow stopped somewhere in its clean-up: repeat the clean-up steps that are safe to
            // repeat, each on its own.
            WriteDebugLogThrottled("Start_Presentation stop after failed start", ex);
            Gf.Show.Running = false;
            TryStep("RestoreScreenSaverSettings", Gf.RestoreScreenSaverSettings);
            TryStep("ClearUpPowerpointWindows", Gf.ClearUpPowerpointWindows);
            TryStep("ShowTaskBar", Gf.ShowTaskBar);
            TryStep("Hide show window", () =>
            {
                if (LiveShow != null && !LiveShow.IsDisposed && LiveShow.Visible)
                {
                    LiveShow.Hide();
                }
            });
        }
        // Button, menu, status row and worship list marks to "show off" (a no-op if GoLive(false)
        // above completed).
        TryStep("Remote_ShowStopped", Remote_ShowStopped);
        // Load runs only once per window: a window whose Load never completed lacks what only Load
        // does, so it is replaced by a new one at the next start (EnsureLiveShowWindow). A window
        // whose later initialisation (InitForm from VisibleChanged) failed is kept: the next start
        // shows it again and its VisibleChanged runs InitForm again.
        TryStep("Dispose show window", () =>
        {
            if (LiveShow != null && !LiveShow.IsDisposed && !LiveShow.FirstLoadCompleted)
            {
                LiveShow.Dispose();
                // LiveShow is never left a disposed instance: callers not gated on ShowRunning
                // (QueryShowActive) would act on it and fail.
                EnsureLiveShowWindow();
            }
        });
    }

    /// <summary>
    /// The main form closes while the show runs (any close reason: the operator, Task Manager's End task,
    /// or Windows ending the session, then from FormClosed; see Form1_FormClosing). The application then
    /// exits without closing the show window, so its FormClosing clean-up never ran: screen saver setting
    /// and task bar not restored, the show's slide shows not taken off the top. End the show first on the
    /// Stop button's path (GoLive(false) -> LiveShow.StopShow -> FormClosingCleanup), the same work and the
    /// same PowerPoint calls as when the operator stops the show and then closes the app (ShutdownPowerpoint
    /// afterwards finds nothing left to close). Never throws: a failure (e.g. the show window was already
    /// closed and disposed by the same shutdown) is logged, the steps that are safe to repeat are run one by
    /// one, and the closing goes on.
    /// </summary>
    private void EndShowBeforeClosing(CloseReason reason)
        => StopRunningShowSafely($"Main form closing ({reason})");

    private void StopRunningShowSafely(string context)
    {
        if (!Gf.Show.Running)
        {
            return;
        }
        WriteDebugLog(context + ": ending the running show");
        try
        {
            GoLive(InStatus: false);
        }
        catch (Exception ex)
        {
            WriteDebugLogThrottled(context + ": end show", ex);
            Gf.Show.Running = false;
            TryStep("RestoreScreenSaverSettings", Gf.RestoreScreenSaverSettings);
            TryStep("ClearUpPowerpointWindows", Gf.ClearUpPowerpointWindows);
            TryStep("ShowTaskBar", Gf.ShowTaskBar);
            TryStep("Hide show window", () =>
            {
                if (LiveShow != null && !LiveShow.IsDisposed && LiveShow.Visible)
                {
                    LiveShow.Hide();
                }
            });
        }
    }

    /// <summary>
    /// The modal show's window did not open (ShowDialog threw): the show is off, and its PowerPoint is cleaned up as at a
    /// show's end (FrmLaunchShow.FormClosingCleanup), which did not run: copies pre-loaded for the show may be open. The
    /// clean-up clears PowerPointShowMayBeUp only when it reports no slide show left, so the on-air mark goes then (a089).
    /// </summary>
    internal static void EndShowThatDidNotOpen(LiveShowState show, Action clearUpPowerPoint)
    {
        show.Running = false;
        TryStep("ClearUpPowerpointWindows", clearUpPowerPoint);
    }

    private static void TryStep(string what, Action step)
    {
        try
        {
            step();
        }
        catch (Exception ex)
        {
            WriteDebugLogThrottled("Start_Presentation clean-up: " + what, ex);
        }
    }

    /// <summary>
    /// The show window has ended a non-modal show itself (FrmLaunchShow.StopShowAndTellMainForm),
    /// or a failed show start has been cleaned up (EndFailedShowStart): bring this form to
    /// "show off". The show is already stopped (Gf.Show.Running is false), so GoLive(false) only
    /// resets the show button, menu and status row and does not stop it again; the worship list
    /// marks are refreshed here because GoLive does that only when it stops the show.
    /// </summary>
    public void Remote_ShowStopped()
    {
        Gf.Show.Running = false;
        GoLive(InStatus: false);
        UpdateWorshipShowIcons();
    }

    private void ItemKeyPressed(SongSettings InItem, Keys KeyCode, bool ShiftKey)
    {
        // Ignored in PraiseBook mode and for the Tab key
        if (Gf.OpenLists.Mode == UsageMode.PraiseBook || KeyCode == Keys.Tab)
        {
            return;
        }

        // Keyboard remapping
        Gf.ReMapKeyBoard(ref KeyCode);

        // Navigation keys
        if (KeyboardMapping.IsNavigationKey(KeyCode))
        {
            _keyboardHandler.HandleNavigationKey(InItem, KeyCode);
            return;
        }

        // Song verse jump keys
        if (KeyboardMapping.IsVerseJumpKey(KeyCode, ShiftKey))
        {
            _keyboardHandler.HandleVerseJumpKey(InItem, KeyCode, ShiftKey);
            return;
        }

        // Numeric keys (including C)
        if (KeyboardMapping.IsNumericKey(KeyCode) || KeyCode == Keys.C)
        {
            _keyboardHandler.HandleNumericKey(InItem, KeyCode);
            return;
        }

        // Function keys
        if (KeyboardMapping.IsFunctionKey(KeyCode))
        {
            _keyboardHandler.HandleFunctionKey(InItem, KeyCode);
        }
    }

    internal void JumpToVerseType(SongSettings InItem, int InOtherVerse)
    {
        int slideNo = 1;
        while (true)
        {
            if (slideNo <= InItem.TotalSlides)
            {
                if (InItem.Slide[slideNo, 0] == InOtherVerse)
                {
                    break;
                }
                slideNo++;
                continue;
            }
            return;
        }
        InItem.CurSlide = slideNo;
        MoveToSlide(InItem, KeyDirection.Refresh);
    }

    internal void ManualMoveToItem(SongSettings InItem, KeyDirection InDirection)
    {
        MoveToItem(InItem, InDirection, 0, NotifyLiveShow: true);
    }

    private void ManualMoveToItem(SongSettings InItem, int GotoItemNumber)
    {
        if (GotoItemNumber <= WorshipListItems.Items.Count)
        {
            InItem.CurItemNo = GotoItemNumber;
            Gf.Show.StartPresAt = GotoItemNumber;
            MoveToItem(InItem, KeyDirection.Refresh, 0, NotifyLiveShow: true);
        }
    }

    private void MoveToItem(SongSettings InItem, KeyDirection InDirection, int SlideNo, bool NotifyLiveShow)
    {
        if (InItem.OutputStyleScreen)
        {
            MoveToOutputItem(InItem, InDirection, SlideNo, NotifyLiveShow);
        }
        else if (!InItem.OutputStyleScreen)
        {
            MoveToPreviewItem(InItem, InDirection);
        }
    }

    private void MoveToOutputItem(SongSettings InItem, KeyDirection InDirection, int SlideNo, bool NotifyLiveShow)
    {
        if (InItem.Type == "G" && Gf.TotalWorshipListItems == 0)
        {
            return;
        }
        Gf.Show.LaunchStartPresAt = Gf.Show.StartPresAt;
        flowLayoutOutputPowerPoint.ResetSelection();

        switch (InDirection)
        {
            case KeyDirection.FirstOne:
                LoadWorshipListItemToOutput(1, SlideNo, NotifyLiveShow: false);
                break;
            case KeyDirection.PrevOne:
                LoadWorshipListItemToOutput((InItem.CurItemNo > 0 && InItem.OutputStyleScreen) ? (Gf.Show.StartPresAt - ((InItem.Type != "G") ? 1 : 0)) : Gf.Show.StartPresAt, SlideNo, NotifyLiveShow: false);
                break;
            case KeyDirection.NextOne:
                if (Gf.Flow.GapItemOption == GapType.None)
                {
                    LoadWorshipListItemToOutput(Gf.Show.StartPresAt + 1, SlideNo, NotifyLiveShow: false);
                }
                else if (Gf.Show.StartPresAt == 0 || (InItem.Type == "G" && Gf.Show.LaunchStartPresAt != Gf.TotalWorshipListItems))
                {
                    LoadWorshipListItemToOutput(Gf.Show.StartPresAt + 1, SlideNo, NotifyLiveShow: false);
                }
                else
                {
                    LoadItem(InItem, "G1", "", 0);
                }
                break;
            case KeyDirection.LastOne:
                LoadWorshipListItemToOutput(WorshipListItems.Items.Count, SlideNo, NotifyLiveShow: false);
                break;
            default:
                LoadWorshipListItemToOutput(InItem.CurItemNo, SlideNo, NotifyLiveShow: false);
                break;
        }
        if (Gf.Show.Running && NotifyLiveShow)
        {
            Gf.Show.LastItemTransition = ImageTransitionControl.TransitionAction.AsStored;
            RemoteControlLiveShow(LiveShowAction.Remote_MoveToItemChanged, InDirection);
        }
        FocusOutputArea();
        TellReady();
    }

    private void MoveToPreviewItem(SongSettings InItem, KeyDirection InDirection)
    {
        if (WorshipListItems.Items.Count < 1)
        {
            return;
        }
        int selectedIndex = Gf.GetSelectedIndex(WorshipListItems);
        WorshipListItems.SelectedItems.Clear();
        switch (InDirection)
        {
            case KeyDirection.FirstOne:
                WorshipListItems.Items[0].Selected = true;
                WorshipListItems.EnsureVisible(0);
                break;
            case KeyDirection.PrevOne:
                if (selectedIndex > 0)
                {
                    WorshipListItems.Items[selectedIndex - 1].Selected = true;
                    WorshipListItems.EnsureVisible(selectedIndex - 1);
                }
                else
                {
                    WorshipListItems.Items[0].Selected = true;
                    WorshipListItems.EnsureVisible(0);
                }
                break;
            case KeyDirection.NextOne:
                if (selectedIndex <= WorshipListItems.Items.Count - 2)
                {
                    WorshipListItems.Items[selectedIndex + 1].Selected = true;
                    WorshipListItems.EnsureVisible(selectedIndex + 1);
                }
                else
                {
                    WorshipListItems.Items[WorshipListItems.Items.Count - 1].Selected = true;
                    WorshipListItems.EnsureVisible(WorshipListItems.Items.Count - 1);
                }
                break;
            case KeyDirection.LastOne:
                WorshipListItems.Items[WorshipListItems.Items.Count - 1].Selected = true;
                WorshipListItems.EnsureVisible(WorshipListItems.Items.Count - 1);
                break;
        }
        WorshipListIndexChanged();
        FocusPreviewArea();
    }

    internal void MoveToSlide(SongSettings InItem, KeyDirection InDirection)
    {
        InDirection = MediaKeys.StepOf(InItem.Type, InDirection);
        if (InItem.OutputStyleScreen)
        {
            if (InItem.Type == "P" && InItem.TotalSlides <= 0)
            {
                // A PowerPoint item with no slides on the main form: when the show window runs it, take that
                // run now (an earlier try may have met a busy PowerPoint); otherwise "next" would do nothing.
                ReconcileOutputWithLivePowerPoint();
            }
            if (InDirection != KeyDirection.NextOne || InItem.CurSlide < InItem.TotalSlides || Gf.Flow.AdvanceNextItem)
            {
                MoveToSlideOutputItem(InItem, InDirection, NotifyLiveShow: true);
                DisplayOutputPowerPointThumbnails(Gf.OutputItem.CurSlide);
            }
        }
        else
        {
            MoveToSlidePreviewItem(InItem, InDirection);
            DisplayPreviewPowerPointThumbnails(Gf.PreviewItem.CurSlide);
            SelectNextSlide(Gf.PreviewItem.CurSlide); // the slides under the live picture (a066)
        }
    }

    /// <summary>
    /// The slide an item with totalSlides slides shows when it is opened at startingSlide. LastSlide gives the
    /// last slide, and slide 1 for an item without slides: the slide number is never left at LastSlide.
    /// </summary>
    internal static int SlideToOpen(int startingSlide, int totalSlides)
    {
        if (startingSlide < 1)
        {
            return 1;
        }
        if (totalSlides > 0)
        {
            return Math.Min(startingSlide, totalSlides);
        }
        return startingSlide >= LastSlide ? 1 : startingSlide;
    }

    private void MoveToSlideOutputItem(SongSettings InItem, KeyDirection InDirection, bool NotifyLiveShow)
    {
        if (Gf.Flow.AdvanceNextItem)
        {
            if (InDirection == KeyDirection.PrevOne)
            {
                // The slide count of the item being left (or of the gap item) is not the previous item's.
                int lastSlideNo = LastSlide;
                if (InItem.Type == "G")
                {
                    MoveToItem(InItem, KeyDirection.Refresh, lastSlideNo, NotifyLiveShow);
                    return;
                }
                if (InItem.CurItemNo > 1 && InItem.CurSlide < 2)
                {
                    MoveToItem(InItem, KeyDirection.PrevOne, lastSlideNo, NotifyLiveShow);
                    return;
                }
            }
            else if (InDirection == KeyDirection.NextOne && InItem.CurItemNo < WorshipListItems.Items.Count && InItem.CurSlide >= InItem.TotalSlides)
            {
                if (Gf.Show.Running && InItem.Type == "P")
                {
                    int pptResult = MainPptFor(InItem).ImplementPowerpointSlideMovement(ref InItem.CurSlide, InItem.TotalSlides, (OfficeLibKeys)Gf.ReMapKeyDirectionToPowerpoint(InDirection));
                    // The end of the item, so the next item: PowerPoint reached the end of the show (-1, also
                    // when the show ended on this move), or there is no slide show to move (not started, or
                    // ended earlier). A navigation error or a busy PowerPoint is not an end: the item stays.
                    bool itemEnded = pptResult <= 0 || (MainPPT.LastCallNotRunning && MainPPT.LastNavigationError == null);
                    if (!itemEnded)
                    {
                        Gf.ReportPowerpointNavigation(MainPPT, InItem);
                        RemoteControlLiveShow(LiveShowAction.Remote_SlideChanged, InDirection);
                        ShowDualMonitorPP_Preview(InItem);
                        if (InItem.CurSlide < 1)
                        {
                            InItem.CurSlide = InItem.TotalSlides;
                        }
                        ShowStatusBarSummary();
                        return;
                    }
                }
                MoveToItem(InItem, KeyDirection.NextOne, 0, NotifyLiveShow);
                return;
            }
        }
        if (Gf.Show.Running && InItem.Type == "P")
        {
            MainPptFor(InItem).ImplementPowerpointSlideMovement(ref InItem.CurSlide, InItem.TotalSlides, (OfficeLibKeys)Gf.ReMapKeyDirectionToPowerpoint(InDirection));
            Gf.ReportPowerpointNavigation(MainPPT, InItem);
            if (InItem.CurSlide >= 0 && InItem.CurSlide <= InItem.TotalSlides)
            {
                RemoteControlLiveShow(LiveShowAction.Remote_SlideChanged, InDirection);
                ShowDualMonitorPP_Preview(InItem);
            }
            else if (InItem.CurSlide < 1)
            {
                InItem.CurSlide = InItem.TotalSlides;
            }
        }
        else
        {
            switch (InDirection)
            {
                case KeyDirection.FirstOne:
                    InItem.CurSlide = 1;
                    break;
                case KeyDirection.PrevOne:
                    if (InItem.CurSlide > 2)
                    {
                        InItem.CurSlide--;
                    }
                    else
                    {
                        InItem.CurSlide = 1;
                    }
                    break;
                case KeyDirection.NextOne:
                    if (InItem.CurSlide < InItem.TotalSlides)
                    {
                        InItem.CurSlide++;
                        break;
                    }
                    if (Gf.Flow.GapItemOption == GapType.None)
                    {
                        InItem.CurSlide = InItem.TotalSlides;
                        break;
                    }
                    MoveToItem(InItem, KeyDirection.NextOne, 0, NotifyLiveShow);
                    return;
                case KeyDirection.LastOne:
                    InItem.CurSlide = InItem.TotalSlides;
                    break;
            }
            ImplementSlideMove(InItem, ScrollToTop: true);
            if (Gf.Show.Running && NotifyLiveShow)
            {
                RemoteControlLiveShow(LiveShowAction.Remote_SlideChanged);
            }
        }
        ShowStatusBarSummary();
    }

    private void MoveToSlidePreviewItem(SongSettings InItem, KeyDirection InDirection)
    {
        switch (InDirection)
        {
            case KeyDirection.FirstOne:
                InItem.CurSlide = 1;
                break;
            case KeyDirection.PrevOne:
                if (InItem.CurSlide > 2)
                {
                    InItem.CurSlide--;
                }
                else
                {
                    InItem.CurSlide = 1;
                }
                break;
            case KeyDirection.NextOne:
                if (InItem.CurSlide < InItem.TotalSlides)
                {
                    InItem.CurSlide++;
                }
                else
                {
                    InItem.CurSlide = InItem.TotalSlides;
                }
                break;
            case KeyDirection.LastOne:
                InItem.CurSlide = InItem.TotalSlides;
                break;
        }
        ImplementSlideMove(InItem, ScrollToTop: true);
    }

    internal void QueryShowActive()
    {
        if (OutputScreen.RefStatus())
        {
            RemoteControlLiveShow(LiveShowAction.Remote_ReferenceAlertHide);
            OutputScreen.StopRef();
        }
        else
        {
            RemoteControlLiveShow(LiveShowAction.Remote_ReferenceAlertShow);
            ShowSlide(Gf.OutputItem, ImageTransitionControl.TransitionAction.None, DoActiveIndicator: true);
        }
    }

    /// <summary>
    /// Triggers the next PowerPoint animation or video on the given slide.
    /// Called from KeyboardActionHandler.
    /// </summary>
    internal void PlayPowerPointAnimation(int slideNumber)
    {
        if (MainPPT?.prePowerPointApp != null)
        {
            MainPptFor(Gf.OutputItem).SafePlayNext(slideNumber);
            Gf.ReportPowerpointShowEnded(MainPPT, Gf.OutputItem);
        }
    }

    /// <summary>
    /// The main form's PowerPoint wrapper, set to drive the live item's slide show. In a dual monitor show
    /// the main form and the show window both run each PowerPoint item; at show start only the show window
    /// runs the item that is already live, so the main form follows the show window's run of it then (see
    /// PowerPoint.FollowRunOf). It never falls back to PowerPoint's active presentation.
    /// </summary>
    private PowerPoint MainPptFor(SongSettings InItem)
    {
        // A slide show the show window believes ended is asked about again first (one lookup), so an
        // earlier "ended" verdict does not stop the main form from following it.
        Gf.ReprobeEndedLivePowerPoint();
        MainPPT.FollowRunOf(Gf.LivePP, InItem.Path, Gf.PowerpointList);
        return MainPPT;
    }

    /// <summary>
    /// The live PowerPoint item's slide show was found gone: the show window stops being transparent over it, and the
    /// player stops with it, as at the show's end (a116).
    /// </summary>
    internal void LivePowerPointEnded()
    {
        LiveShow?.PaintEndedPowerPointItem();
        CloseMediaPlayer();
    }

    /// <summary>
    /// The live PowerPoint item's slide show, believed ended, was found running: the show window becomes
    /// transparent over it again.
    /// </summary>
    internal void LivePowerPointResumed()
    {
        LiveShow?.ResumeStartedPowerPointItem();
    }

    /// <summary>
    /// Dual monitor show: makes the main form's output side agree with what the show window's run put on the
    /// projector (the truth). Called after the main form's run of a PowerPoint item (LoadItem) and after the
    /// show window has processed an item or slide change (RemoteControlLiveShow), so both orders of the two
    /// runs are covered. Does nothing (and asks PowerPoint nothing) when both runs agree.
    /// (a) The main form's run did not start, the show window's did: the main form takes the show window's
    ///     run for slide count, verse data and the output pane.
    /// (b) The show window's run did not start, the main form's did: the output pane shows the default
    ///     background and the main form stops driving a slide show that is not on the projector.
    /// </summary>
    private void ReconcileOutputWithLivePowerPoint()
    {
        if (!Gf.Show.Running || !Gf.OutputScreen.Dual || Gf.OutputItem.Type != "P" || Gf.LiveItem.Type != "P"
            || !string.Equals(Gf.OutputItem.Path, Gf.LiveItem.Path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        bool mainRuns = string.Equals(mainPptRunItemPath, Gf.OutputItem.Path, StringComparison.OrdinalIgnoreCase);
        if (Gf.PowerPointRuns.LiveRun == Gf.LivePowerPointRun.Started && !mainRuns)
        {
            // Tried once per item load and show-window state, not on every key press; again on a later
            // slide change or key only while the item still has no slides (a busy PowerPoint may have
            // refused the first try, and with 0 slides "next" does nothing). Once taken, mainRuns is true.
            string situation = outputPowerpointLoadSerial + "|" + Gf.PowerPointRuns.LiveLoadSerial + "|" + Gf.PowerPointRuns.LiveRun;
            if (situation == adoptTriedFor && Gf.OutputItem.TotalSlides > 0)
            {
                return;
            }
            adoptTriedFor = situation;
            WriteDebugLog("ReconcileOutputWithLivePowerPoint: adopting the show window's run of '" + Gf.OutputItem.Path + "'");
            int count = Gf.AdoptLivePowerpointRun(Gf.OutputItem, MainPPT);
            if (count <= 0)
            {
                // Not taken: the item keeps its slide count and verse data.
                WriteDebugLog("ReconcileOutputWithLivePowerPoint: the show window's run could not be taken");
                return;
            }
            Gf.OutputItem.TotalSlides = count;
            mainPptRunItemPath = Gf.OutputItem.Path;
            Gf.OutputItem.CurSlide = Math.Max(1, Math.Min(Gf.LiveItem.CurSlide, Gf.OutputItem.TotalSlides));
            ShowDualMonitorPP_Preview(Gf.OutputItem);
            BuildVerseButtons(Gf.OutputItem);
            ShowStatusBarSummary();
            WriteDebugLog("ReconcileOutputWithLivePowerPoint: the main form follows the show window's run of '" + Gf.OutputItem.Path + "'");
        }
        else if (Gf.PowerPointRuns.LiveRun == Gf.LivePowerPointRun.NotStarted && mainRuns)
        {
            Gf.DropMainPowerpointRun(Gf.OutputItem, MainPPT);
            mainPptRunItemPath = null;
            Gf.ResetPictureBox(Gf.OutputItem, ref OutputScreen, GapType.Default, ImageTransitionControl.TransitionAction.None);
            BuildVerseButtons(Gf.OutputItem);
            ShowStatusBarSummary();
            WriteDebugLog("ReconcileOutputWithLivePowerPoint: the show window's run of '" + Gf.OutputItem.Path + "' did not start; the main form no longer drives its own run");
        }
    }

    private bool ImplementSlideMove(SongSettings InItem, bool ScrollToTop)
    {
        InItem.Show_LicAdim = false;
        if (InItem.OutputStyleScreen)
        {
            HighlightOutputRichTextBox(OnEnter: true, ScrollToTop);
        }
        else
        {
            HighlightPreviewRichTextBox(OnEnter: true, ScrollToTop);
            RefreshStripSoon(); // (its picture and n/m: a079)
        }
        return ShowSlide(InItem, ImageTransitionControl.TransitionAction.AsStored);
    }

    public bool LoadWorshipListItemToOutput(int Selecteditem, int SlideNo)
    {
        return LoadWorshipListItemToOutput(Selecteditem, SlideNo, NotifyLiveShow: true);
    }

    // The row the output item is sent from, and its list (0 and "" for an item from elsewhere; StartPresAt then keeps the last row).
    private static void SetOutputRow(int row, ItemSource source)
    {
        (Gf.OutputItem.CurItemNo, Gf.OutputItem.Source) = (row, source);
        Gf.Show.OutputList = source == ItemSource.WorshipList ? Gf.OpenLists.WorshipList : "";
        if (row > 0) Gf.Show.StartPresAt = row;
    }

    public bool LoadWorshipListItemToOutput(int Selecteditem, int SlideNo, bool NotifyLiveShow)
    {
        if (WorshipListItems.Items.Count == 0)
        {
            return false;
        }
        if (Selecteditem < 1)
        {
            Selecteditem = 1;
        }
        else if (Selecteditem > WorshipListItems.Items.Count)
        {
            Selecteditem = WorshipListItems.Items.Count;
        }
        Selecteditem--;
        string idString = WorshipListItems.Items[Selecteditem].SubItems[1].Text;
        string formatData = WorshipListItems.Items[Selecteditem].SubItems[2].Text;
        string InTitle = WorshipListItems.Items[Selecteditem].SubItems[0].Text;
        SetOutputRow(Selecteditem + 1, ItemSource.WorshipList);
        Gf.OutputItem.ListEntryText = gfFileHelpers.EntryText(WorshipListItems.Items[Selecteditem]);
        Gf.OutputItem.OutputStyleScreen = true;
        LoadItem(Gf.OutputItem, idString, formatData, SlideNo, ref InTitle, ScrollToCaret: true);
        if (Gf.OutputItem.CurSlide >= LastSlide)
        {
            // Asked for the last slide, and the item type did not bring the number into its range.
            Gf.OutputItem.CurSlide = SlideToOpen(Gf.OutputItem.CurSlide, Gf.OutputItem.TotalSlides);
        }
        if (Gf.Show.Running && NotifyLiveShow)
        {
            Gf.Show.LastItemTransition = ImageTransitionControl.TransitionAction.AsStored;
            RemoteControlLiveShow(LiveShowAction.Remote_SongChanged);
        }
        UpdateWorshipShowIcons();
        return true;
    }

    private void PreviewBtnUpDown_Click(object sender, EventArgs e)
    {
        Button button = (Button)sender;
        string name = button.Name;
        if (name == "PreviewBtnSlideUp")
        {
            MoveToSlide(Gf.PreviewItem, KeyDirection.PrevOne);
        }
        else if (name == "PreviewBtnSlideDown")
        {
            MoveToSlide(Gf.PreviewItem, KeyDirection.NextOne);
        }
        FocusPreviewArea();
    }

    private void OutputBtnJumpToNonRotate_Click(object sender, EventArgs e)
    {
        GotoNextNonRotateItem(Gf.OutputItem);
        FocusOutputArea();
    }

    private void OutputBtnMedia_Click(object sender, EventArgs e)
    {
        PausePlayMedia();
        FocusOutputArea();
    }

    private void OutputBtnRefAlert_Click(object sender, EventArgs e)
    {
        QueryShowActive();
        FocusOutputArea();
    }

    private void OutputBtnUpDown_Click(object sender, EventArgs e)
    {
        Button button = (Button)sender;
        string name = button.Name;
        if (name == "OutputBtnItemUp")
        {
            ManualMoveToItem(Gf.OutputItem, KeyDirection.PrevOne);
        }
        else if (name == "OutputBtnItemDown")
        {
            ManualMoveToItem(Gf.OutputItem, KeyDirection.NextOne);
        }
        else if (name == "OutputBtnSlideUp")
        {
            MoveToSlide(Gf.OutputItem, KeyDirection.PrevOne);
        }
        else if (name == "OutputBtnSlideDown")
        {
            MoveToSlide(Gf.OutputItem, KeyDirection.NextOne);
        }
        FocusOutputArea();
    }

    private void PreviewBtnVerse_Click(object sender, EventArgs e)
    {
        Button button = (Button)sender;
        int verseCode = DataUtil.ObjToInt(button.Tag);
        if (verseCode < 10)
        {
            Gf.PreviewItem.CurSlide = Gf.PreviewItem.SongVerses[verseCode];
        }
        else
        {
            for (int i = 1; i <= Gf.PreviewItem.TotalSlides; i++)
            {
                if (Gf.PreviewItem.Slide[i, 0] == verseCode)
                {
                    Gf.PreviewItem.CurSlide = i;
                    i = Gf.PreviewItem.TotalSlides;
                }
            }
        }
        MoveToSlide(Gf.PreviewItem, KeyDirection.Refresh);
        FocusPreviewArea();
    }

    private void OutputBtnVerse_Click(object sender, EventArgs e)
    {
        Button button = (Button)sender;
        int verseCode = DataUtil.ObjToInt(button.Tag);
        if (verseCode < 10)
        {
            Gf.OutputItem.CurSlide = Gf.OutputItem.SongVerses[verseCode];
        }
        else
        {
            for (int i = 1; i <= Gf.OutputItem.TotalSlides; i++)
            {
                if (Gf.OutputItem.Slide[i, 0] == verseCode)
                {
                    Gf.OutputItem.CurSlide = i;
                    i = Gf.OutputItem.TotalSlides;
                }
            }
        }
        MoveToSlide(Gf.OutputItem, KeyDirection.Refresh);
        FocusOutputArea();
    }

    private void cbGoLive_Click(object sender, EventArgs e)
    {
        GoLive(cbGoLive.Checked);
    }

    private void btnToLive_Click(object sender, EventArgs e)
    {
        PreviewItemToLive();
    }

    // Sends and moves on: one item per press (SendRepeatGuard).
    private void Menu_PreviewGoLiveNext_Click(object sender, EventArgs e) => _nextGuard.Run(() =>
    {
        if (Gf.PreviewItem.ItemID != "")
        {
            if (!MaySendPreview()) return false; // before the copy: with no show running that is no send of its own
            CopyPreviewToOutput();
        }
        else if (!Gf.Show.Running && !MayStartShow()) return false; // the item on the output would go live
        MoveOnAfterSend();
        FocusOutputArea();
        GoLive(InStatus: true);
        return true;
    });

    /// <summary>Whether the preview item may be sent; a refusal is told to the operator.</summary>
    private bool MaySendPreview() => Licence.AllowsSending(Gf.PreviewItem.Source, Gf.PreviewItem.CurItemNo);

    private void PreviewItemToLive()
    {
        if (Gf.Show.Running)
        {
            if (Gf.PreviewItem.ItemID != "")
            {
                CopyPreviewToOutput();
            }
        }
        else if (Gf.PreviewItem.ItemID != "" && MaySendPreview())
        {
            CopyPreviewToOutput();
            GoLive(InStatus: true);
        }
    }

    // The item the show starts with: the one on the output, or with none there the first row of the order.
    private bool MayStartShow() => Gf.OutputItem.ItemID == ""
        ? Licence.Allows(LicenceAction.SendOrderItem)
        : Licence.AllowsSending(Gf.OutputItem.Source, Gf.OutputItem.CurItemNo);

    private void GoLive(bool InStatus)
    {
        if (InStatus && !Gf.Show.Running && !MayStartShow())
        {
            Menu_StartShow.Checked = false;
            cbGoLive.Checked = false; // (the click has put it in)
            return;
        }
        cbGoLive.Checked = InStatus;
        Menu_StartShow.Checked = InStatus;
        if (InStatus)
        {
            if (!Gf.Show.Running)
            {
                Menu_StartShow.Checked = InStatus;
                // a084: the show takes the live camera over from its own window (it starts with Gf.ShowLiveCam on).
                bool cameraWindow = CameraWindow != null;
                CloseCameraWindow();
                Start_Presentation();
                // A modal show returns only when it ends; the main form may have been closed meanwhile.
                if (MainFormClosing)
                {
                    return;
                }
                if (cameraWindow && !Gf.Show.Running && IsCameraOn && !OpenCameraWindow()) // (the show did not start)
                {
                    Gf.ShowLiveCam = false;
                    LiveShow?.LetClipGo();
                    SyncLiveCameraUi();
                }
            }
        }
        else
        {
            cbGoLive.ForeColor = DefaultButtonForeColour;
            if (Gf.Show.Running)
            {
                Gf.Show.Running = false;
                LiveShow.StopShow();
                UpdateWorshipShowIcons();
            }
        }
        if (Gf.OutputScreen.Dual)
        {
            FocusOutputArea();
            Focus();
        }
        RefreshLiveIndicators();
    }

    private void Start_Presentation()
    {
        DisplayInfo.SizeLaunchDisplay();
        if (!DisplayInfo.Output.Enabled)
        {
            Menu_StartShow.Checked = false;
            cbGoLive.Checked = false;
            SetStatusbarSize();
            return;
        }

        if (Gf.OutputItem.ItemID == "")
        {
            Gf.Show.StartPresAt = 1;
            LoadWorshipListItemToOutput(Gf.Show.StartPresAt, 0);
            if (Gf.OutputItem.ItemID == "")
            {
                GoLive(InStatus: false);
                MessageBox.Show(UiText.Get(nameof(FrmMain), "WorshipListEmptyShow"));
                return;
            }
        }
        if (ValidateWorshipListItems(ShowErrorMessage: true) < 0)
        {
            Gf.Show.Running = true;
            Gf.Show.ResetToggles();
            Gf.ResetPowerPointShowState();
            mainPptRunItemPath = null;
            UpdateWorshipShowIcons();
            SaveShowOptions = false;
            Gf.OutputItem.GapItemOnDisplay = false;
            // Slide shows a crashed or killed run left topmost (they are not closed).
            Gf.LowerLeftoverSlideShowWindows("Start_Presentation");
            // A show that starts just after PowerPoint came back must not take the last show's answer for its own: the
            // clean-up or QueuePowerpointFiles asks (each no second time when there was no answer).
            PowerPointGate.AskAtOnce();
            // The clean-up an earlier show end skipped because PowerPoint did not answer, before this show's
            // pre-load opens its own copies (fix-ppt-show-end-timeout T3).
            Gf.RetryPowerPointCleanUp("Start_Presentation");
            if (MainFormClosing || !Gf.Show.Running)
                return;

            FormWindowState formWindowState;
            if (Gf.OutputScreen.Dual)
            {
                Gf.Show.SongChangeShown = false;
                formWindowState = base.WindowState;

                gfFileHelpers.QueuePowerpointFiles();

                bool started = false;
                try
                {
                    EnsureLiveShowWindow();
                    LiveShow.Show();
                    if (LiveShow.StartInitCompleted)
                    {
                        started = true;
                    }
                    else
                    {
                        // The show window's initialisation for this start (Load, or InitForm from
                        // its VisibleChanged) threw. That exception did not leave Show(): it went to
                        // Application.ThreadException, which logged it and showed the notice, so
                        // only the log line is written here.
                        WriteDebugLogThrottled("Start_Presentation Show", new InvalidOperationException("The show window did not finish initialising for this start (see the exception logged before)."));
                    }
                }
                catch (Exception ex)
                {
                    // Show() itself threw: nothing else has reported it.
                    LogLiveShowFailure("Start_Presentation Show", ex);
                }
                if (!started)
                {
                    EndFailedShowStart();
                    return;
                }
                // The show window's load at its start is of the item already on the output: nothing the main
                // form's next item load has to reconcile with.
                liveLoadSerialSeen = Gf.PowerPointRuns.LiveLoadSerial;
                FocusOutputArea();
                return;
            }
            MinAllWindows();
            TimerReMax.Enabled = true;
            formWindowState = base.WindowState;
            base.WindowState = FormWindowState.Minimized;
            gfFileHelpers.QueuePowerpointFiles();
            if (MainFormClosing)
                return;
            if (!Gf.Show.Running)
            {
                base.WindowState = formWindowState;
                return;
            }

            EnsureLiveShowWindow();
            try
            {
                LiveShow.ShowDialog();
            }
            catch (Exception ex)
            {
                // Only ShowDialog's own failures arrive here (e.g. the window is already visible);
                // exceptions inside the show window's Load / InitForm or later go to
                // Application.ThreadException instead. The code below restores the main window
                // and must run; the show window did not run, so the show is not running.
                LogLiveShowFailure("Start_Presentation ShowDialog", ex);
                EndShowThatDidNotOpen(Gf.Show, Gf.ClearUpPowerpointWindows);
            }
            // The main form was closed while the modal show ran (Task Manager's End task, or the end of a Windows
            // session; a shutdown that is only being asked about does not end the modal show, see
            // FrmLaunchShow.WndProc): the show is ended (FormClosingCleanup / EndShowBeforeClosing) and the
            // form is closing. Nothing below may touch it.
            if (MainFormClosing || LiveShow == null || LiveShow.IsDisposed)
            {
                return;
            }
            // A window whose Load failed lacks what only Load does (LiveScreen mouse handlers, the
            // hidden cursor) and Load never runs again for it: replace it for the next start.
            TryStep("Replace show window after a failed Load", () =>
            {
                if (LiveShow != null && !LiveShow.IsDisposed && !LiveShow.FirstLoadCompleted)
                {
                    LiveShow.Dispose();
                    EnsureLiveShowWindow();
                }
            });
            Gf.Alert.StopLive();
            if (Gf.OutputItem.CurItemNo == 0)
            {
                CopyPreviewToOutput();
            }
            else if (Gf.LiveItem.Type == "G")
            {
                LoadItem(Gf.OutputItem, "G1", "", 0);
            }
            else
            {
                LoadWorshipListItemToOutput(Gf.Show.StartPresAt, Gf.OutputItem.CurSlide, NotifyLiveShow: false);
            }
            base.WindowState = formWindowState;
            UpdateWorshipShowIcons();
            Menu_StartShow.Checked = false;
            cbGoLive.Checked = false;
            cbGoLive.ForeColor = DefaultButtonForeColour;
            SetAutoRotateButtons();
            LiveBlack(Gf.Show.Black);
            LiveClear(Gf.Show.Clear);
            if (SaveShowOptions)
            {
                SaveWorshipList();
            }
        }
        else
        {
            GoLive(InStatus: false);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void MinAllWindows()
    {
        Type typeFromProgID = Type.GetTypeFromProgID("Shell.Application");
        object target = Activator.CreateInstance(typeFromProgID);
        typeFromProgID.InvokeMember("MinimizeAll", BindingFlags.InvokeMethod, null, target, null);
    }

    internal void LiveBlack(bool InStatus)
    {
        try
        {
            Gf.Show.Black = InStatus;
            cbOutputBlack.Checked = Gf.Show.Black;
            Menu_BlackScreen.Checked = Gf.Show.Black;
            PostitionBlackClearGapLabels();
            RedrawOutputItemText();
            cbOutputBlack.ImageIndex = (cbOutputBlack.Checked ? 16 : 15);
            if (Gf.Show.Running)
            {
                RemoteControlLiveShow(LiveShowAction.Remote_LiveBlackClearChanged);
            }
            FocusOutputArea();
        }
        catch (Exception ex)
        {
            Debug.WriteLine(ex.Message);
            Debug.WriteLine(ex.StackTrace);
        }
        CoverVideo(); // (after the black was drawn: the lyrics are not seen in between)
    }

    private void LiveClear(bool InStatus)
    {
        Gf.Show.Clear = InStatus;
        cbOutputClear.Checked = Gf.Show.Clear;
        Menu_ClearScreen.Checked = Gf.Show.Clear;
        PostitionBlackClearGapLabels();
        RedrawOutputItemText();
        cbOutputClear.ImageIndex = (cbOutputClear.Checked ? 18 : 17);
        if (Gf.Show.Running)
        {
            RemoteControlLiveShow(LiveShowAction.Remote_LiveBlackClearChanged);
        }
        FocusOutputArea();
    }

    //private void LiveCam(bool InStatus)
    //{
    //    Gf.ShowLiveCam = InStatus;
    //    cbOutputCam.Checked = Gf.ShowLiveCam;
    //    Menu_LiveCam.Checked = Gf.ShowLiveCam;
    //    cbOutputCam.ImageIndex = (cbOutputCam.Checked ? 31 : 30);
    //    if (Gf.Show.Running)
    //    {
    //        RemoteControlLiveShow(LiveShowAction.Remote_LiveCamStartStop);
    //    }
    //    FocusOutputArea();
    //}

    private void RedrawOutputItemText()
    {
        ShowSlide(Gf.OutputItem, Gf.Flow.GapItemUseFade ? ImageTransitionControl.TransitionAction.AsFade : ImageTransitionControl.TransitionAction.None);
    }

    private void Menu_StartShow_Click(object sender, EventArgs e)
    {
        GoLive(!Gf.Show.Running);
    }

    private void Menu_ClearScreen_Click(object sender, EventArgs e)
    {
        LiveClear(!Gf.Show.Clear);
    }

    //private void Menu_LiveCam_Click(object sender, EventArgs e)
    //{
    //    //LiveCam(!Gf.ShowLiveCam);
    //}

    private void Menu_RestartCurrentItem_Click(object sender, EventArgs e)
    {
        SetRotateState(RotateOn: false);
        Gf.Show.RestartItemActioned = false;
        MoveToItem(Gf.OutputItem, KeyDirection.Refresh, 1, NotifyLiveShow: true);
    }

    private void Menu_SwitchChinese_Click(object sender, EventArgs e)
    {
        OutputChineseSwitch();
    }

    private void OutputChineseSwitch()
    {
        if (Gf.OutputItem.CompleteLyrics != "")
        {
            int switchResult = Gf.SwitchChinese(ref Gf.OutputItem.CompleteLyrics);
            Gf.SwitchChineseLyricsNotationListView(Gf.OutputItem, switchResult);
            DisplayLyrics(Gf.OutputItem, Gf.OutputItem.CurSlide, ScrollToCaret: true, 2, ImageTransitionControl.TransitionAction.None);
            if (Gf.Show.Running && switchResult >= 0)
            {
                RemoteControlLiveShow(LiveShowAction.Remote_ChineseChanged);
            }
        }
    }

    private void cbOutputBlack_Click(object sender, EventArgs e)
    {
        LiveBlack(cbOutputBlack.Checked);
    }

    private void cbOutputClear_Click(object sender, EventArgs e)
    {
        LiveClear(cbOutputClear.Checked);
    }

    private void SetJumpToolTips()
    {
        int labelLength = 15;
        string folderPrefix = "FOLDER ";
        string folderWord = "FOLDER";
        string toolTipA = Gf.Folders[Gf.Shortcuts.JumpToA]?.Name ?? "";
        string toolTipB = Gf.Folders[Gf.Shortcuts.JumpToB]?.Name ?? "";
        string toolTipC = Gf.Folders[Gf.Shortcuts.JumpToC]?.Name ?? "";
        string labelA = DataUtil.Trim(DataUtil.Left(toolTipA, labelLength));
        string labelB = DataUtil.Trim(DataUtil.Left(toolTipB, labelLength));
        string labelC = DataUtil.Trim(DataUtil.Left(toolTipC, labelLength));
        if (toolTipA.StartsWith(folderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            labelA = DataUtil.Mid(toolTipA, folderPrefix.Length, labelLength);
        }
        if (toolTipB.StartsWith(folderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            labelB = DataUtil.Mid(toolTipB, folderPrefix.Length, labelLength);
        }
        if (toolTipC.StartsWith(folderPrefix, StringComparison.OrdinalIgnoreCase))
        {
            labelC = DataUtil.Mid(toolTipC, folderPrefix.Length, labelLength);
        }
        if (!toolTipA.Contains(folderWord, StringComparison.OrdinalIgnoreCase))
        {
            toolTipA = UiText.Format(nameof(FrmMain), "JumpFolderTip", Gf.Folders[Gf.Shortcuts.JumpToA]?.Name ?? "");
        }
        if (!toolTipB.Contains(folderWord, StringComparison.OrdinalIgnoreCase))
        {
            toolTipB = UiText.Format(nameof(FrmMain), "JumpFolderTip", Gf.Folders[Gf.Shortcuts.JumpToB]?.Name ?? "");
        }
        if (!toolTipC.Contains(folderWord, StringComparison.OrdinalIgnoreCase))
        {
            toolTipC = UiText.Format(nameof(FrmMain), "JumpFolderTip", Gf.Folders[Gf.Shortcuts.JumpToC]?.Name ?? "");
        }
        Main_JumpA.Text = labelA;
        Main_JumpA.ToolTipText = toolTipA;
        Main_JumpB.Text = labelB;
        Main_JumpB.ToolTipText = toolTipB;
        Main_JumpC.Text = labelC;
        Main_JumpC.ToolTipText = toolTipC;
    }

    private void Main_RotateStyle_DropDownItemClicked(object sender, ToolStripItemClickedEventArgs e)
    {
        Gf.AssignDropDownItem(Main_RotateStyle, e.ClickedItem.Name, Main_Rotate0, Main_Rotate1, Main_Rotate2, Main_Rotate3);
        Gf.Flow.AutoRotateStyle = DataUtil.ObjToInt(Main_RotateStyle.Tag);
    }

    private void Main_NoRotate_Click(object sender, EventArgs e)
    {
        SetRotateState(!Main_NoRotate.Checked);
    }

    internal void SetRotateState(bool RotateOn)
    {
        Main_NoRotate.Checked = !RotateOn;
        Gf.Flow.AutoRotateOn = RotateOn;
        Gf.Show.RestartCurrentItem = false;
        if (Gf.Show.Running)
        {
            RemoteControlLiveShow(LiveShowAction.Remote_RotateOnOffChanged);
        }
    }

    private void Main_Chinese_Click(object sender, EventArgs e)
    {
        OutputChineseSwitch();
    }

    private void Main_Jump_Click(object sender, EventArgs e)
    {
        ToolStripButton toolStripButton = (ToolStripButton)sender;
        string name = toolStripButton.Name;
        tabControlSource.SelectedIndex = 0;
        int folderNo = SongFolder.SelectedIndex;
        if (name == "Main_JumpA")
        {
            folderNo = Gf.Shortcuts.JumpToA;
        }
        else if (name == "Main_JumpB")
        {
            folderNo = Gf.Shortcuts.JumpToB;
        }
        else if (name == "Main_JumpC")
        {
            folderNo = Gf.Shortcuts.JumpToC;
        }
        if (folderNo > 0 && folderNo < Gf.MAXSONGSFOLDERS && Gf.Folders[folderNo].Use > 0)
        {
            try
            {
                SongFolder.Text = Gf.Folders[folderNo].Name;
            }
            catch
            {
            }
        }
    }

    private void TimerToFront_Tick(object sender, EventArgs e)
    {
        if (LoadRepaintCount > 5)
        {
            TimerToFront.Stop();
            Focus();
            base.TopMost = false;
        }
        else
        {
            LoadRepaintCount++;
        }
    }

    internal string RemoteControlLiveShow(LiveShowAction InAction)
    {
        return RemoteControlLiveShow(InAction, KeyDirection.Refresh);
    }

    private string RemoteControlLiveShow(LiveShowAction InAction, KeyDirection InDirection)
    {
        try
        {
            switch (InAction)
            {
                case LiveShowAction.Remote_SongChanged:
                case LiveShowAction.Remote_SongReloaded:
                    if (InAction == LiveShowAction.Remote_SongReloaded) LiveShow.Remote_SongReloaded();
                    else LiveShow.Remote_SongChanged(ReLoadIfCaptureDevice: false);
                    // The show window has just processed the current output item: its state is current.
                    ReconcileOutputWithLivePowerPoint();
                    liveLoadSerialSeen = Gf.PowerPointRuns.LiveLoadSerial;
                    break;
                case LiveShowAction.Remote_SlideChanged:
                    LiveShow.Remote_SlideChanged((int)InDirection);
                    ReconcileOutputWithLivePowerPoint();
                    liveLoadSerialSeen = Gf.PowerPointRuns.LiveLoadSerial;
                    break;
                case LiveShowAction.Remote_MessageAlertRequested:
                    LiveShow.Remote_MessageAlertRequested();
                    break;
                case LiveShowAction.Remote_ParentalAlertRequested:
                    LiveShow.Remote_ParentalAlertRequested();
                    break;
                case LiveShowAction.Remote_ReferenceAlertShow:
                    LiveShow.Remote_ReferenceAlertRequested(NewStatus: true);
                    break;
                case LiveShowAction.Remote_ReferenceAlertHide:
                    LiveShow.Remote_ReferenceAlertRequested(NewStatus: false);
                    break;
                case LiveShowAction.Remote_FormatChanged:
                    LiveShow.Remote_FormatChanged();
                    break;
                case LiveShowAction.Remote_PanelChanged:
                    LiveShow.Remote_PanelChanged();
                    break;
                case LiveShowAction.Remote_DefaultBackgroundChanged:
                    LiveShow.Remote_DefaultBackgroundChanged();
                    break;
                case LiveShowAction.Remote_BackgroundChanged:
                    LiveShow.Remote_BackgroundChanged();
                    break;
                case LiveShowAction.Remote_MoveToItemChanged:
                    // Loads the next / previous item in the show window (item keys, end of a deck).
                    LiveShow.Remote_MoveToItemChanged(InDirection);
                    ReconcileOutputWithLivePowerPoint();
                    liveLoadSerialSeen = Gf.PowerPointRuns.LiveLoadSerial;
                    break;
                case LiveShowAction.Remote_LiveBlackClearChanged:
                    LiveShow.Remote_LiveBlackClearChanged();
                    break;
                case LiveShowAction.Remote_ChineseChanged:
                    LiveShow.Remote_ChineseChanged();
                    break;
                case LiveShowAction.Remote_LiveCamStartStop:
                    // Off reloads the live item (its slide show runs again): the output side follows as for an item change.
                    LiveShow.Remote_LiveCamStartStop();
                    ReconcileOutputWithLivePowerPoint();
                    liveLoadSerialSeen = Gf.PowerPointRuns.LiveLoadSerial;
                    break;
                case LiveShowAction.Remote_RefreshMediaWindow:
                    LiveShow.Remote_RefreshMediaWindow();
                    break;
                case LiveShowAction.Remote_RotateOnOffChanged:
                    LiveShow.Remote_RotateOnOffChanged();
                    break;
                case LiveShowAction.Remote_GetMediaTimings:
                    return LiveShow.Remote_GetMediaTimings();
                case LiveShowAction.Remote_MediaItemPausePlay:
                    LiveShow.Remote_MediaItemPausePlay();
                    break;
                case LiveShowAction.Remote_SoundPausePlay:
                    LiveShow.Remote_SoundPausePlay();
                    break;
                case LiveShowAction.Remote_SoundStop:
                    LiveShow.Remote_SoundStop();
                    break;
                case LiveShowAction.Remote_SongJumpTo:
                    // Loads the jumped-to item (or a gap item) in the show window.
                    LiveShow.Remote_SongJumpTo();
                    ReconcileOutputWithLivePowerPoint();
                    liveLoadSerialSeen = Gf.PowerPointRuns.LiveLoadSerial;
                    break;
            }
        }
        catch (Exception ex)
        {
            // The show window on the output monitor stays the one this form talks to: a failed
            // action never swaps it for a new, never shown window. Only a window that no longer
            // exists is replaced (for the next show); the action is not repeated on it.
            LogLiveShowFailure("RemoteControlLiveShow(" + InAction + ")", ex);
            EnsureLiveShowWindow();
        }
        return "";
    }

    /// <summary>
    /// Gives LiveShow a usable show window: a new one, wired like the first instance (OnMessage,
    /// see Form1_Load), when there is none or it has been disposed. A live window is kept.
    /// </summary>
    private void EnsureLiveShowWindow()
    {
        if (LiveShow == null || LiveShow.IsDisposed)
        {
            LiveShow = new FrmLaunchShow();
            LiveShow.OnMessage += LiveShow_OnMessage;
        }
    }

    private void LogLiveShowFailure(string where, Exception ex)
    {
        // Logged in full once, repeats only counted (Remote_GetMediaTimings runs every 600 ms).
        WriteDebugLogThrottled(where, ex);
        ShowErrorNotice(UiText.Format(nameof(FrmMain), "ShowWindowError", ex.Message));
    }

    internal void GotoNextNonRotateItem(SongSettings InItem)
    {
        SaveWorshipList();
        int nextNonRotateItem = Gf.GetNextNonRotateItem((InItem.Type == "G") ? true : false);
        bool loadGapItem = false;
        if (Gf.Flow.GapItemOption == GapType.None)
        {
            if (nextNonRotateItem != Gf.Show.StartPresAt)
            {
                ManualMoveToItem(InItem, nextNonRotateItem);
            }
        }
        else if (nextNonRotateItem == Gf.Show.StartPresAt)
        {
            if (InItem.Type != "G")
            {
                loadGapItem = true;
            }
        }
        else if (nextNonRotateItem > 1)
        {
            loadGapItem = true;
        }
        if (loadGapItem)
        {
            Gf.Show.StartPresAt = nextNonRotateItem;
            InItem.CurItemNo = Gf.Show.StartPresAt;
            if (InItem == Gf.OutputItem) SetOutputRow(nextNonRotateItem, ItemSource.WorshipList); // (a row of the list open now)
            Gf.Show.LaunchStartPresAt = Gf.Show.StartPresAt;
            LoadItem(InItem, "G1", "", 0);
            if (Gf.Show.Running)
            {
                Gf.Show.LastItemTransition = ImageTransitionControl.TransitionAction.AsStored;
                RemoteControlLiveShow(LiveShowAction.Remote_SongJumpTo);
            }
        }
        FocusOutputArea();
        UpdateWorshipShowIcons();
    }

    private void Menu_BlackScreen_Click(object sender, EventArgs e)
    {
        LiveBlack(!Gf.Show.Black);
    }

    /// <summary>
    /// OutPreview Slide Up Slide Down Global Hook Arrow Up Arrow Down
    /// </summary>
    public void AddHookSlideUpDown()
    {
        try
        {
            if (Gf.Shortcuts.GlobalArrow || Gf.Shortcuts.GlobalCtrlArrow)
            {
                HookManager.KeyUp += _globalShortcuts.OnArrowKey;
            }
        }
        catch (System.ComponentModel.Win32Exception ex) { Trace.TraceWarning(ex.ToString()); }
    }

    public void RemoveHookSlideUpDown()
    {
        try
        {
            HookManager.KeyUp -= _globalShortcuts.OnArrowKey;
        }
        catch (System.ComponentModel.Win32Exception ex) { Trace.TraceWarning(ex.ToString()); }
    }

    /// <summary>
    /// Balck Screen Global Hook F9 F10
    /// </summary>
    public void AddHookBlackScreen()
    {
        try
        {
            if (Gf.Shortcuts.GlobalF7 || Gf.Shortcuts.GlobalF8 || Gf.Shortcuts.GlobalF9 || Gf.Shortcuts.GlobalF10)
            {
                HookManager.KeyDown += _globalShortcuts.OnFunctionKey;
            }
        }
        catch (System.ComponentModel.Win32Exception ex) { Trace.TraceWarning(ex.ToString()); }
    }

    public void RemoveHookBlackScreen()
    {
        try
        {
            HookManager.KeyDown -= _globalShortcuts.OnFunctionKey;
        }
        catch (System.ComponentModel.Win32Exception ex) { Trace.TraceWarning(ex.ToString()); }
    }

    public void UpdateBlackScreenShortcut()
    {
        // Prevent double-toggle when global black-screen hotkeys are enabled.
        Menu_BlackScreen.ShortcutKeys = (Gf.Shortcuts.GlobalF9 || Gf.Shortcuts.GlobalF10) ? Keys.None : Keys.F9;
        // The global key options may have changed: keep the button tooltips' keys in step.
        RefreshShortcutTooltips();
    }

    private bool TryPostGlobalInput(Action action)
    {
        if (!IsHandleCreated || Disposing || IsDisposed) return false;
        try
        {
            BeginInvoke(action);
            return true;
        }
        catch (InvalidOperationException) when (!IsHandleCreated || Disposing || IsDisposed)
        {
            return false;
        }
    }
}
