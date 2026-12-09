using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Axicultus;

	public partial class FrmLaunchShow : Form
	{
		private static bool MediaCurrentItemIsVideo = false;

		public delegate void Message(int MsgCode, string MsgString);

		private enum MediaPlayerWindowAction
		{
			Remote_StopShow,
			Remote_ClearScreen,
			Remote_LoadItem,
			Remote_ResumeItem,
			Remote_StopItem,
			Remote_ResumeItemFromStart,
			Remote_RefreshMediaWindow,
			Remote_GetMediaTimings,
			Remote_ItemPlayingStatus
		}

		private enum LyricsWindowAction
		{
			Show,
			Remote_StopShow,
			Remote_LyricsChanged,
			Remote_ItemChanged,
			Remote_NotationsChanged,
			Remote_WorshipListChanged,
			Remote_LyricsAlertChanged
		}

		private bool FormFirstLoad = true;

		private bool StayTopMost = true;

		private MouseButtons mouse_btn;

		private int mousedown_timelapse;

		private string[] InHeaderData = new string[255];

		private ImageTransitionControl LiveScreen = new() { Name = "LiveScreen" };

		private int ItemRotationNextTiming = 0;

		private int ItemRotationNextSlideNumber = 0;

		private int prevRefMode = 0;

		private string tempRotateTimings = "";

		private bool FirstItemLoaded = true;

		private bool FirstItemBeingProcessed = true;

		private bool CurItemRotates = false;

		private string LiveMediaDuration = "";

		private string LiveMediaPosition = "";

		private int intLiveMediaDuration = 0;

		private int intLiveMediaPosition;
		private bool CurMediaPlayingStatus = false;

		private int LoadRepaintCount = 0;

		private FrmLaunchMediaPlayer liveMediaWindow;
		private MonitorPlacement liveMediaPlacement;

		/// <summary>Where the live media window is while it exists (read only: the captions' key screen keeps off it); null without one.</summary>
		internal MonitorPlacement? LiveMediaArea => liveMediaWindow is { IsDisposed: false } && liveMediaPlacement.Enabled ? liveMediaPlacement : null;

		private FrmLyricsScreen lyricsWindow;

		/// <summary>Where the lyrics monitor's window is while it is open (read only: the captions' key screen keeps off it); null without one.</summary>
		internal MonitorPlacement? LiveLyricsArea => lyricsWindow is { IsDisposed: false } window && window.Placement.Enabled ? window.Placement : null;

		public event Message OnMessage;

		// An end-show request posted from FormClosing that has not run yet (see PostEndShowRequest).
		private bool endShowRequestPending = false;

		// Set once the window is activated; until then TimerSingleScreen_Tick keeps activating it.
		private bool isActivated = false;

		protected override void OnActivated(EventArgs e)
		{
			isActivated = true;

			base.OnActivated(e);
		}

		public FrmLaunchShow()
		{
			InitializeComponent();
			UiText.ApplyTo(this);
			Disposed += (_, _) => CloseLiveMediaWindow();
		}

		private void FrmLaunchShow_Load(object sender, EventArgs e)
		{
			StartInitCompleted = false;
			if (FormFirstLoad)
			{
				Cursor = DShowLib.HiddenCursor;
				InitForm();
				LiveScreen.MouseUp += FrmLiveShow_MouseUp;
				LiveScreen.MouseDown += FrmLiveShow_MouseDown;
				//LyricsWindow.OnMessage += LyricsWindow_OnMessage;
				LiveScreen.Cursor = DShowLib.HiddenCursor;
			}
			FirstLoadCompleted = true;
			StartInitCompleted = Gf.Show.Running;
		}

		/// <summary>
		/// True once the initialisation of the current show start has run to the end: Load on the
		/// window's first show, InitForm from FrmLaunchShow_VisibleChanged on every later show. Set to
		/// false when that initialisation begins; hiding the window does not change it. An exception in
		/// either does not leave Show(): WinForms reports it through Application.ThreadException and
		/// Show() returns normally, so Start_Presentation checks this afterwards.
		/// </summary>
		internal bool StartInitCompleted { get; private set; }

		/// <summary>
		/// True once FrmLaunchShow_Load has run to the end. Load runs only once per window, so a window
		/// whose Load failed never gets what only Load does (cursor, mouse handlers).
		/// </summary>
		internal bool FirstLoadCompleted { get; private set; }

		private void InitForm()
		{
			BackColor = Gf.TransparentColour;
			base.TransparencyKey = Gf.TransparentColour;
			LiveScreen.Parent = this;
			LiveScreen.Dock = DockStyle.Fill;
			Gf.SetLiveShowScreenSaverSettings();
			SetShowWindow(max: true);
			TimerSingleScreen.Interval = Gf.AlertGap;
			TimerRemote.Interval = Gf.AlertGap;
			TimerMouseDown.Interval = Gf.AlertGap;
			TimerOpacity.Interval = Gf.AlertGap;
			Gf.LiveItem.Initialise();
			Gf.tbLyricsMonitorSpace.Clear();
			Gf.Show.RestartItemActioned = true;
			Gf.SetDefaultBackScreen(ref LiveScreen);

			//if (Gf.LyricsMonitorNumber > 0 || Gf.Monitors.LyricsOption > 0)
			//{
			//    Gf.tbLyricsMonitorSpace.Font = new Font(Gf.tbLyricsMonitorSpace.Font.Name, Gf.DisplayFontSize(Gf.LyricsMonitor.FontSize, Gf.OutputScreen.LyricsMonitorWidth, 1, 1), Gf.tbLyricsMonitorSpace.Font.Style);
			//    try
			//    {
			//        RemoteControlLyricsWindow(LyricsWindowAction.Show);
			//    }
			//    catch
			//    {
			//    }
			//}

			//if (Gf.Monitors.LyricsName == DisplayInfo.getSecondryDisplayName() || Gf.Monitors.LyricsOption > 0)
			//{
			//	Gf.tbLyricsMonitorSpace.Font = new Font(Gf.tbLyricsMonitorSpace.Font.Name, Gf.DisplayFontSize(Gf.LyricsMonitor.FontSize, Gf.OutputScreen.LyricsMonitorWidth, 1, 1), Gf.tbLyricsMonitorSpace.Font.Style);
			//	try
			//	{
			//		RemoteControlLyricsWindow(LyricsWindowAction.Show);
			//	}
			//	catch
			//	{
			//	}
			//}

			ResetMediaSettings();
			FirstItemBeingProcessed = true;
			if (Gf.OutputItem.Type == "G")
			{
				string InTitle = "";
				Gf.LiveItem.CurItemNo = Gf.Show.StartPresAt;
				LoadItem(Gf.LiveItem, "G1", "", 0, ref InTitle, ImageTransitionControl.TransitionAction.None, ReLoadIfCaptureDevice: false);
			}
			else
			{
				LoadWorshipListItemToLive((!Gf.Show.AdHocItemPresent) ? Gf.Show.StartPresAt : 0, Gf.OutputItem.CurSlide, ImageTransitionControl.TransitionAction.AsStored);
			}
			if (!Gf.Show.Running)
			{
				FirstItemBeingProcessed = false;
				return;
			}
			if (Gf.Alert.MessageRequested)
			{
				Remote_MessageAlertRequested();
			}
			else if (Gf.Alert.ParentalRequested)
			{
				Remote_ParentalAlertRequested();
			}
			FirstItemBeingProcessed = false;
			OpenLyricsMonitor();
			//if (Gf.ShowLiveCam)
			//{
			//	Remote_LiveCamStartStop();
			//}
			if (Gf.OutputScreen.Dual)
			{
				base.TopMost = true;
				return;
			}
			Gf.HideTaskBar();
			SetScreenOnTop(StartTimer: true);
		}
		private void SetShowWindow(bool max)
		{
			if (max)
			{
				base.Left = Gf.OutputScreen.Bounds.Left;
				base.Top = Gf.OutputScreen.Bounds.Top;
				base.Height = Gf.OutputScreen.Bounds.Height;
				base.Width = Gf.OutputScreen.Bounds.Width;
			}
			else
			{
				base.Left = Gf.OutputScreen.Bounds.Left;
				base.Top = Gf.OutputScreen.Bounds.Top;
				base.Height = 0;
				base.Width = 0;
			}
		}

		private bool MediaOnAudience => liveMediaPlacement.Enabled &&
			liveMediaPlacement.Bounds.IntersectsWith(DisplayInfo.Output.Bounds);

		/// <summary>
		/// The live PowerPoint item's slide show has ended (found by a slide movement here or in the main form):
		/// this window stops being transparent over it and shows the default background, as for an item whose
		/// slide show did not start.
		/// </summary>
		internal void PaintEndedPowerPointItem()
		{
			if (!Gf.Show.Running || Gf.LiveItem.Type != "P" || !Gf.LivePowerPointEnded || !IsHandleCreated || IsDisposed)
			{
				return;
			}
			SetShowWindow(max: true);
			Gf.ResetPictureBox(Gf.LiveItem, ref LiveScreen, GapType.Default, ImageTransitionControl.TransitionAction.None);
		}

		/// <summary>
		/// The live PowerPoint item's slide show, believed ended, runs again: this window becomes transparent over
		/// it again, with the steps a started item gets in LoadItem (transparent background, window size for the
		/// panel overlay option, the text layer).
		/// </summary>
		internal void ResumeStartedPowerPointItem()
		{
			if (!Gf.Show.Running || Gf.LiveItem.Type != "P" || Gf.PowerPointRuns.LiveRun != Gf.LivePowerPointRun.Started
				|| Gf.LivePP.RunShowLost || !IsHandleCreated || IsDisposed)
			{
				return;
			}
			Gf.SetTransparentBackground(Gf.LiveItem, ref LiveScreen);
			SetShowWindow(max: !(Gf.OutputScreen.Dual && Gf.MediaOutput.NoPowerpointPanelOverlay));
			Gf.DrawText(Gf.LiveItem, ref LiveScreen, Gf.LiveItem.LyricsAndNotationsList, DoActiveIndicator: false, ClearAll: false);
		}

		/// <summary>
		/// Puts this window back above the PowerPoint slide show (dual monitor show), without activating it.
		/// The main form runs the slide show a second time for the same item; when that run comes after this
		/// window's own (the item was changed from this window: auto-rotate), the slide show is made topmost
		/// after this window and would hide the alerts and references drawn here.
		/// </summary>
		internal void KeepAboveSlideShow()
		{
			if (!Gf.OutputScreen.Dual || !StayTopMost || !Visible || !IsHandleCreated)
			{
				return;
			}
			Gf.KeepWindowTopMost(Handle);
		}

		private System.Windows.Forms.Timer lowerSlideShowsTimer;
		private DateTime lowerSlideShowsDeadline;
		private int lowerSlideShowsRunCount;
		private const int LowerSlideShowsPollMs = 40;
		// Longest item transition is 1.5 s; a screen that is not painted must not keep the slide shows up.
		private const int LowerSlideShowsMaxWaitMs = 3000;

		/// <summary>
		/// After a non-PowerPoint item was put on this window (dual monitor show): takes the slide shows the app
		/// made topmost off the top, so the part of the output monitor this window does not cover shows what was
		/// there before the show, not an earlier slide. Done once this window shows the new item completely: while
		/// it is still (partly) transparent, the slide show must stay behind it. The next PowerPoint item raises its
		/// own slide show again; a slide show run before the lowering is due cancels it.
		/// </summary>
		private void LowerSlideShowsWhenItemShown()
		{
			if (!Gf.OutputScreen.Dual || !PowerPoint.HasRaisedSlideShowWindows)
			{
				return;
			}
			if (lowerSlideShowsTimer == null)
			{
				lowerSlideShowsTimer = new System.Windows.Forms.Timer { Interval = LowerSlideShowsPollMs };
				lowerSlideShowsTimer.Tick += LowerSlideShowsTimer_Tick;
				Disposed += (sender, e) =>
				{
					lowerSlideShowsTimer?.Stop();
					lowerSlideShowsTimer?.Dispose();
					lowerSlideShowsTimer = null;
				};
			}
			lowerSlideShowsRunCount = Gf.PowerPointRuns.SlideShowRunCount;
			lowerSlideShowsDeadline = DateTime.UtcNow.AddMilliseconds(LowerSlideShowsMaxWaitMs);
			lowerSlideShowsTimer.Stop();
			lowerSlideShowsTimer.Start();
		}

		private void LowerSlideShowsTimer_Tick(object sender, EventArgs e)
		{
			if (lowerSlideShowsRunCount != Gf.PowerPointRuns.SlideShowRunCount || !Gf.Show.Running)
			{
				// A PowerPoint item followed (its slide show is up again), or the show ended (it lowers them).
				lowerSlideShowsTimer.Stop();
				return;
			}
			if (LiveScreen.TransitionPending && DateTime.UtcNow < lowerSlideShowsDeadline)
			{
				return;
			}			lowerSlideShowsTimer.Stop();
			try
			{
				// WM_PAINT comes before WM_TIMER, so the last frame is normally painted already; make sure.
				LiveScreen.Update();
			}
			catch
			{
			}
			// Synchronous: a PowerPoint item that follows raises its window synchronously too, so this lowering
			// can never be applied after that raise.
			Gf.LowerSlideShowWindows("FrmLaunchShow: non-PowerPoint item shown", wait: true);
		}

		private void SetScreenOnTop(bool StartTimer)
		{
			StayTopMost = StartTimer;
			base.TopMost = StayTopMost;
			if (StartTimer && !Gf.OutputScreen.Dual)
			{
				Cursor.Position = new Point(Gf.OutputScreen.Bounds.Left, Gf.OutputScreen.Bounds.Height - 1);
				TimerSingleScreen.Start();
			}
			else
			{
				TimerSingleScreen.Stop();
			}
		}

		private void TimerOpacity_Tick(object sender, EventArgs e)
		{
			base.Opacity = 100.0;
			TimerOpacity.Enabled = false;
		}

		protected override void WndProc(ref System.Windows.Forms.Message m)
		{
			if (m.Msg == FrmMain.WM_QUERYENDSESSION)
			{
				if (Modal)
				{
					// WinForms ends a modal dialog while it is only asked (DialogResult = Cancel), so a
					// single-monitor show would end even when the shutdown is then cancelled. Answer "yes"
					// without that; WM_ENDSESSION with wParam TRUE closes the window when the session ends.
					m.Result = (IntPtr)1;
					return;
				}
				FrmMain.QueryEndSessionDepth++;
				try
				{
					base.WndProc(ref m);
				}
				finally
				{
					FrmMain.QueryEndSessionDepth--;
				}
				return;
			}
			if (m.Msg == FrmMain.WM_ENDSESSION && m.WParam != IntPtr.Zero)
			{
				FrmMain.SessionEnded = true;
				FrmMain.EndSessionDepth++;
				try
				{
					base.WndProc(ref m);
				}
				finally
				{
					FrmMain.EndSessionDepth--;
				}
				return;
			}
			base.WndProc(ref m);
		}

		private void FrmLaunchShow_FormClosing(object sender, FormClosingEventArgs e)
		{
			if (FrmMain.QueryEndSessionDepth > 0)
			{
				// Asked while Windows queries whether it may end the session (this window's
				// WM_QUERYENDSESSION, or the main form's, which raises FormOwnerClosing on an owned modal
				// show): the shutdown can still be cancelled and the show go on, so nothing is cleaned up
				// here. When the session really ends, OnFormClosed does it.
				return;
			}
			// WinForms keeps WindowsShutDown as the close reason after a cancelled shutdown; outside the
			// query it is an ordinary request from outside (e.g. Task Manager's End task).
			CloseReason reason = (e.CloseReason == CloseReason.WindowsShutDown) ? CloseReason.TaskManagerClosing : e.CloseReason;
			if (!Modal && Gf.Show.Running && IsSelfCloseReason(reason))
			{
				// Non-modal show (the main form does not wait for this window): a close that does not
				// come from the main form would dispose this window while the main form still shows
				// the show as running. Keep the window and let the main form end the show on its
				// normal path (Remote_EndShow -> GoLive(false) -> StopShow, which hides this window).
				// The request is posted, not called: it runs after this handler has returned.
				e.Cancel = true;
				PostEndShowRequest();
				return;
			}
			FormClosingCleanup();
		}

		protected override void OnFormClosed(FormClosedEventArgs e)
		{
			// The session ends (WM_ENDSESSION with wParam TRUE, to this window or to the main form that owns a
			// modal show): no FormClosing came for this close, or it came at the query and did nothing. The show
			// may have been ended meanwhile (the main form's closing work: StopShow).
			if (FrmMain.EndSessionDepth > 0 && Gf.Show.Running)
			{
				FormClosingCleanup();
			}
			base.OnFormClosed(e);
		}

		private static bool IsSelfCloseReason(CloseReason reason)
		{
			// Application exit, Windows shutdown and owner / MDI parent closes go through unchanged.
			return reason is CloseReason.UserClosing or CloseReason.TaskManagerClosing or CloseReason.None;
		}

		private void PostEndShowRequest()
		{
			if (endShowRequestPending || !IsHandleCreated)
			{
				return;
			}
			endShowRequestPending = true;
			BeginInvoke((MethodInvoker)delegate
			{
				endShowRequestPending = false;
				// The show may have been stopped from the main form meanwhile: nothing left to end.
				if (Gf.Show.Running)
				{
					this.OnMessage?.Invoke(10, "");
				}
				// The main form ends the show only in dual monitor mode (Remote_EndShow). If it did
				// not, end it here: a close request must never leave the window open.
				if (Gf.Show.Running && Visible)
				{
					StopShowAndTellMainForm();
				}
			});
		}

		/// <summary>
		/// Ends the show from this window (Esc outside dual monitor mode, or a close request the main
		/// form did not act on). In a non-modal show the main form is then told, and brings its show
		/// button, status row and worship list marks to "show off" (Remote_ShowStopped); the show is
		/// already stopped by then, so the main form does not stop it a second time.
		/// </summary>
		private void StopShowAndTellMainForm()
		{
			StopShow();
			if (!Modal)
			{
				// A modal show is brought to "off" by Start_Presentation once ShowDialog returns.
				this.OnMessage?.Invoke(11, "");
			}
		}

		private void FormClosingCleanup()
		{
			CloseLiveMediaWindow();
			CloseLyricsMonitor();
			Gf.Show.ResetToggles();
			Gf.Alert.StopLive();
			Gf.Show.Running = false;
			TimerRotate.Stop();
			TimerSingleScreen.Stop();
			TimerRemote.Stop();
			TimerMouseDown.Stop();
			lowerSlideShowsTimer?.Stop();
			if (Modal)
			{
				// Modal show (ShowDialog in Start_Presentation, only when DisplayInfo.SizeLaunchDisplay set
				// single monitor mode: custom mode "as single monitor", or output monitor None): the show
				// window navigated on its own while the main form waited, and Start_Presentation reloads
				// the output from these right after ShowDialog returns.
				// Non-modal show (Show, also on an ordinary one-screen PC): the main form kept OutputItem
				// current itself; LiveItem can be stale (e.g. the list was reordered during the show), so
				// nothing is written back.
				Gf.OutputItem.Type = Gf.LiveItem.Type;
				Gf.OutputItem.CurItemNo = ((Gf.LiveItem.CurItemNo < 0) ? 1 : Gf.LiveItem.CurItemNo);
				Gf.OutputItem.CurSlide = ((Gf.LiveItem.CurSlide < 1) ? 1 : Gf.LiveItem.CurSlide);
			}
			Gf.RestoreScreenSaverSettings();
			Gf.ClearUpPowerpointWindows();
			Gf.RefreshWindowsDesktop();
			Gf.ShowTaskBar();
		}

		// A show end that takes longer than this is logged with its time (e.g. PowerPoint did not answer).
		private const int SlowStopShowLogMs = 1000;

		public void StopShow()
		{
			System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
			StopShowSteps();
			if (watch.ElapsedMilliseconds >= SlowStopShowLogMs)
			{
				FrmMain.WriteDebugLog("StopShow took " + watch.ElapsedMilliseconds + " ms");
			}
		}

		private void StopShowSteps()
		{
			try
			{
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_StopShow);
				Gf.DrawText(Gf.LiveItem, ref LiveScreen, Gf.LiveItem.LyricsAndNotationsList, DoActiveIndicator: false, ClearAll: true);
			}
			catch
			{
			}
			try
			{
				//RemoteControlLyricsWindow(LyricsWindowAction.Remote_StopShow);
			}
			catch
			{
			}
			FormClosingCleanup();
			Hide();
			Gf.RefreshWindowsDesktop();
		}

		// Keeps the show window on top. It no longer activates the window and moves the cursor away while the cursor is over it: that stopped videos inside a PowerPoint show from playing.
		private void TimerSingleScreen_Tick(object sender, EventArgs e)
		{
			base.TopMost = StayTopMost;
			if (StayTopMost && !isActivated)
			{
				Activate();
			}
		}

		private void QueryShowActive(bool NewStatus)
		{
			if (NewStatus)
			{
				ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None, DoActiveIndicator: true, RedoBackground: false);
			}
			else
			{
				LiveScreen.StopRef();
			}
		}

		private bool ShowSlide(SongSettings InItem, ImageTransitionControl.TransitionAction TransitionAction)
		{
			return ShowSlide(InItem, TransitionAction, DoActiveIndicator: false, RedoBackground: false);
		}

		private bool ShowSlide(SongSettings InItem, ImageTransitionControl.TransitionAction TransitionAction, bool DoActiveIndicator, bool RedoBackground)
		{
			if (InItem.Type == "P")
			{
				// A slide show believed ended is asked about again (one lookup): it may run again.
				Gf.ReprobeEndedLivePowerPoint();
				if (Gf.LivePowerPointNotStarted || Gf.LivePowerPointEnded)
				{
					// The item's slide show did not start, or has ended: this window must not be transparent over
					// whatever is below it (the desktop, another application, an earlier slide show). The default
					// background, as for any item this window cannot show.
					SetShowWindow(max: true);
					Gf.ResetPictureBox(InItem, ref LiveScreen, GapType.Default, TransitionAction);
					return true;
				}
				if (InItem.CurSlide < 1)
				{
					// -1 is "the end of the show was reached": the last slide, as the main form shows it.
					InItem.CurSlide = Math.Max(1, InItem.TotalSlides);
				}
				if ((Gf.OutputScreen.Dual && Gf.MediaOutput.NoPowerpointPanelOverlay && InItem.Type == "P")/* || (Gf.OutputScreen.Dual && Gf.MediaOutput.NoCamPanelOverlay && Gf.ShowLiveCam)*/)
				{
					SetShowWindow(max: false);
				}
				else
				{
					SetShowWindow(max: true);

				}
				// An item this window did not run as a slide show (live camera show) moves no deck: LivePP's run
				// is an earlier item's.
				if (Gf.PowerPointRuns.LiveRun != Gf.LivePowerPointRun.None)
				{
					Gf.LivePP.ImplementPowerpointSlideMovement(ref InItem.CurSlide, InItem.TotalSlides, (OfficeLibKeys)Keys.None, InItem.CurSlide);
					Gf.ReportPowerpointNavigation(Gf.LivePP, InItem);
					if (Gf.LivePowerPointEnded)
					{
						PaintEndedPowerPointItem();
						return true;
					}
				}
				if (Gf.ShowLiveCam)
				{
					Gf.SetTransparentBackground(InItem, ref LiveScreen);
				}
				Gf.DrawText(InItem, ref LiveScreen, InItem.LyricsAndNotationsList, DoActiveIndicator: false, ClearAll: false);
				lyricsWindow?.Remote_LyricsChanged();
				return true;
			}
			if (TransitionAction == ImageTransitionControl.TransitionAction.AsStored)
			{
			}
			if ((Gf.OutputScreen.Dual && Gf.MediaOutput.NoMediaPanelOverlay && InItem.Type == "M" && MediaOnAudience) || (Gf.OutputScreen.Dual && Gf.MediaOutput.NoCamPanelOverlay && Gf.ShowLiveCam))
			{
				SetShowWindow(max: false);
			}
			else
			{
				SetShowWindow(max: true);
			}
			InItem.TotalItems = Gf.TotalWorshipListItems;
			bool slideShown = Gf.ShowDBSlide(InItem, ref LiveScreen, DoActiveIndicator, TransitionAction, RedoBackground);
			if (!slideShown)
			{
				Gf.ResetPictureBox(InItem, ref LiveScreen, GapType.Default, TransitionAction);
			}
			lyricsWindow?.Remote_LyricsChanged();
			return slideShown;
		}

		private void ShowSong(SongSettings InItem, int StartingSlide, ImageTransitionControl.TransitionAction TransitionAction)
		{
			InItem.CurSlide = StartingSlide;
			RefreshSlidesFonts(InItem, TransitionAction);
		}

		private bool RefreshSlidesFonts(SongSettings InItem, ImageTransitionControl.TransitionAction TransitionAction)
		{
			Gf.FormatText(InItem, Gf.ListFormat.PanelBackColour, Gf.ListFormat.PanelBackColourTransparent, Gf.ListFormat.PanelTextColour, Gf.ListFormat.PanelTextColourAsRegion1, InItem.UseDefaultFormat);
			Gf.FormatDisplayLyrics(InItem, PrepareSlides: true, UseStoredSequence: true);
			Gf.FormatLyricsMonitorText(InItem);
			return ShowSlide(InItem, TransitionAction);
		}

		private void MoveToLiveItem(SongSettings InItem, KeyDirection InIndex)
		{
			MoveToLiveItem(InItem, InIndex, 0);
		}

		private void MoveToLiveItem(SongSettings InItem, KeyDirection InDirection, int SlideNo)
		{
			Gf.Show.LaunchStartPresAt = (Gf.OutputScreen.Dual ? Gf.Show.LaunchStartPresAt : Gf.Show.StartPresAt);
			switch (InDirection)
			{
			case KeyDirection.FirstOne:
				LoadWorshipListItemToLive(1, SlideNo, ImageTransitionControl.TransitionAction.AsStored);
				break;
			case KeyDirection.PrevOne:
				if (Gf.Show.LaunchStartPresAt <= Gf.TotalWorshipListItems)
				{
					LoadWorshipListItemToLive(Gf.Show.AdHocItemPresent ? Gf.Show.LaunchStartPresAt : (Gf.Show.LaunchStartPresAt - ((!(InItem.Type == "G")) ? 1 : 0)), SlideNo, ImageTransitionControl.TransitionAction.AsStored);
				}
				break;
			case KeyDirection.NextOne:
			{
				if (Gf.Flow.GapItemOption == GapType.None)
				{
					LoadWorshipListItemToLive(Gf.Show.LaunchStartPresAt + 1, SlideNo, ImageTransitionControl.TransitionAction.AsStored);
					break;
				}
				if (Gf.Show.LaunchStartPresAt <= Gf.TotalWorshipListItems && (Gf.Show.LaunchStartPresAt == 0 || (InItem.Type == "G" && Gf.Show.LaunchStartPresAt != Gf.TotalWorshipListItems)))
				{
					LoadWorshipListItemToLive(Gf.Show.LaunchStartPresAt + 1, SlideNo, ImageTransitionControl.TransitionAction.AsStored);
					break;
				}
				string InTitle = "";
				LoadItem(InItem, "G1", "", 0, ref InTitle, ImageTransitionControl.TransitionAction.None, ReLoadIfCaptureDevice: false);
				break;
			}
			case KeyDirection.LastOne:
				LoadWorshipListItemToLive(Gf.TotalWorshipListItems, SlideNo, ImageTransitionControl.TransitionAction.AsStored);
				break;
			default:
				LoadWorshipListItemToLive(Gf.Show.LaunchStartPresAt, SlideNo, ImageTransitionControl.TransitionAction.AsStored);
				break;
			}
		}

		private bool LoadWorshipListItemToLive(int Selecteditem, int SlideNo, ImageTransitionControl.TransitionAction TransitionAction)
		{
			return LoadWorshipListItemToLive(Selecteditem, SlideNo, TransitionAction, ReLoadIfCaptureDevice: false);
		}

		private bool LoadWorshipListItemToLive(int Selecteditem, int SlideNo, ImageTransitionControl.TransitionAction TransitionAction, bool ReLoadIfCaptureDevice)
		{
			if (Gf.Show.AdHocItemPresent)
			{
				if (Selecteditem > 0)
				{
					Gf.Show.AdHocItemPresent = false;
				}
				if (Selecteditem > Gf.TotalWorshipListItems)
				{
					Selecteditem = Gf.TotalWorshipListItems;
				}
			}
			else
			{
				if (Gf.TotalWorshipListItems == 0)
				{
					return false;
				}
				if (Selecteditem < 1)
				{
					Selecteditem = 1;
				}
				else if (Selecteditem > Gf.TotalWorshipListItems)
				{
					Selecteditem = Gf.TotalWorshipListItems;
				}
			}
			string inIDString = Gf.WorshipSongs[Selecteditem].IdString;
			string inFormatString = Gf.WorshipSongs[Selecteditem].FormatString;
			string InTitle = Gf.WorshipSongs[Selecteditem].Title;
			Gf.LiveItem.CurItemNo = Selecteditem;
			Gf.Show.StartPresAt = (Gf.Show.AdHocItemPresent ? Gf.Show.StartPresAt : Gf.LiveItem.CurItemNo);
			Gf.LiveItem.Source = ((Gf.LiveItem.CurItemNo > 0) ? ItemSource.WorshipList : Gf.OutputItem.Source);
			Gf.LiveItem.OutputStyleScreen = true;
			Gf.LiveItem.AtLiveScreen = true;
			LoadItem(Gf.LiveItem, inIDString, inFormatString, SlideNo, ref InTitle, TransitionAction, ReLoadIfCaptureDevice);
			return true;
		}

		private void MoveToSlideLiveItem(SongSettings InItem, KeyDirection InDirection)
		{
			if (Gf.Flow.AdvanceNextItem)
			{
				if (InDirection == KeyDirection.PrevOne)
				{
					if (InItem.Type == "G")
					{
						MoveToLiveItem(InItem, KeyDirection.Refresh, 30000);
						return;
					}
					if (InItem.CurItemNo > 1 && InItem.CurSlide < 2)
					{
						MoveToLiveItem(InItem, KeyDirection.PrevOne, 30000);
						return;
					}
				}
				else if (InDirection == KeyDirection.NextOne && InItem.CurItemNo < Gf.TotalWorshipListItems && InItem.CurSlide >= InItem.TotalSlides)
				{
					if (InItem.Type == "P" && Gf.PowerPointRuns.LiveRun != Gf.LivePowerPointRun.None)
					{
						int powerpointSlideNumber = Gf.LivePP.ImplementPowerpointSlideMovement(ref InItem.CurSlide, InItem.TotalSlides, (OfficeLibKeys)Gf.ReMapKeyDirectionToPowerpoint(InDirection));
						// The end of the item, so the next item: PowerPoint reached the end of the show (-1, also
						// when the show ended on this move), or there is no slide show to move (not started, or
						// ended earlier). A navigation error or a busy PowerPoint is not an end: the item stays.
						bool itemEnded = powerpointSlideNumber <= 0 || (Gf.LivePP.LastCallNotRunning && Gf.LivePP.LastNavigationError == null);
						if (!itemEnded)
						{
							Gf.ReportPowerpointNavigation(Gf.LivePP, InItem);
							Gf.DrawText(InItem, ref LiveScreen, InItem.LyricsAndNotationsList, DoActiveIndicator: false, ClearAll: false);
							return;
						}
					}
					MoveToLiveItem(InItem, KeyDirection.NextOne, 0);
					return;
				}
			}
			if (Gf.Show.Running & (InItem.Type == "P"))
			{
				// A slide show believed ended is asked about again (one lookup): it may run again.
				Gf.ReprobeEndedLivePowerPoint();
				if (Gf.LivePowerPointNotStarted || Gf.LivePowerPointEnded)
				{
					// No slide show to move; the default background stays (see ShowSlide).
					return;
				}
				// An item this window did not run as a slide show (live camera show) moves no deck.
				if (Gf.PowerPointRuns.LiveRun != Gf.LivePowerPointRun.None)
				{
					Gf.LivePP.ImplementPowerpointSlideMovement(ref InItem.CurSlide, InItem.TotalSlides, (OfficeLibKeys)Gf.ReMapKeyDirectionToPowerpoint(InDirection));
					Gf.ReportPowerpointNavigation(Gf.LivePP, InItem);
					if (InItem.CurSlide < 1)
					{
						// The end of the show was reached (-1): the last slide, as the main form shows it. Left at -1,
						// later keys and refreshes would act on slide -1 (and on slide 0 with no slide count).
						InItem.CurSlide = Math.Max(1, InItem.TotalSlides);
					}
					if (Gf.LivePowerPointEnded)
					{
						// Ended on this move, or found ended now.
						PaintEndedPowerPointItem();
						return;
					}
				}
				Gf.DrawText(InItem, ref LiveScreen, InItem.LyricsAndNotationsList, DoActiveIndicator: false, ClearAll: false);
				return;
			}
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
				else if (Gf.Flow.GapItemOption == GapType.None)
				{
					InItem.CurSlide = InItem.TotalSlides;
				}
				else
				{
					MoveToLiveItem(InItem, KeyDirection.NextOne, 0);
				}
				break;
			case KeyDirection.LastOne:
				InItem.CurSlide = InItem.TotalSlides;
				break;
			}
			ShowSlide(InItem, ImageTransitionControl.TransitionAction.AsStored);
		}

		private void LoadItem(SongSettings InItem, string InIDString, string InFormatString, int StartingSlide, ref string InTitle, ImageTransitionControl.TransitionAction TransitionAction, bool ReLoadIfCaptureDevice)
		{
			Stop_TimerRotate();
			if (Gf.Show.RestartItemActioned)
			{
				Gf.Show.RestartCurrentItem = false;
			}
			else
			{
				Gf.Show.RestartItemActioned = true;
				Gf.Show.RestartCurrentItem = true;
			}
			FrmMain.frmMain?.CloseMediaPlayer();
			string itemTypeCode = DataUtil.Left(InIDString, 1);
			// Set again below when this item runs a slide show. The serial tells the main form this state is new.
			Gf.PowerPointRuns.LiveRun = Gf.LivePowerPointRun.None;
			Gf.PowerPointRuns.LiveLoadSerial++;
			if (itemTypeCode == "P")
			{
				// Before any PowerPoint work: a lowering still waiting after a non-PowerPoint item must not run.
				Gf.PowerPointItemLoading();
				lowerSlideShowsTimer?.Stop();
			}
			string prevTitle = "";
			string nextTitle = "";
			bool liveCameraOverridesItem = false;
			if (Gf.TotalWorshipListItems > 0)
			{
				int previousItemIndex = -1;
				int nextItemIndex = -1;
				if (InItem.CurItemNo == 0)
				{
					previousItemIndex = Gf.Show.StartPresAt;
					nextItemIndex = Gf.Show.StartPresAt + 1;
				}
				else
				{
					previousItemIndex = Gf.Show.StartPresAt - 1;
					nextItemIndex = Gf.Show.StartPresAt + 1;
				}
				if (previousItemIndex < 1 && InItem.CurItemNo == 0)
				{
					previousItemIndex = 1;
				}
				if (nextItemIndex > Gf.TotalWorshipListItems)
				{
					nextItemIndex = ((InItem.CurItemNo != 0) ? (-1) : Gf.TotalWorshipListItems);
				}
				if (previousItemIndex == nextItemIndex && previousItemIndex == 0)
				{
					previousItemIndex = -1;
				}
				prevTitle = ((previousItemIndex >= 1) ? Gf.RemoveMusicSym(Gf.WorshipSongs[previousItemIndex].Title) : "");
				nextTitle = ((nextItemIndex >= 1) ? Gf.RemoveMusicSym(Gf.WorshipSongs[nextItemIndex].Title) : "");
			}
			Gf.InitialiseIndividualData(InItem, (itemTypeCode == "G" && Media_NextItemHasSameMedia()) ? GapMedia.SameAsPrevious : GapMedia.SessionMedia, "");
			InItem.PrevTitle = prevTitle;
			InItem.NextTitle = nextTitle;
			Gf.LoadIndividualData(InItem, InIDString, "", StartingSlide, ref InTitle);
			if (InItem.Type == "I" || itemTypeCode == "G")
			{
				InFormatString = InItem.Format.FormatString;
				TransitionAction = ImageTransitionControl.TransitionAction.AsStored;
			}
			Gf.LoadIndividualFormatData(InItem, InFormatString);
			if (Gf.ShowLiveCam & !FirstItemBeingProcessed)
			{
				if (Gf.GetMediaLocation(InItem) != Gf.Show.MediaLocation || Gf.Show.MediaLocation == "")
				{
					Gf.Show.MediaLocation = "";
				}
				if (itemTypeCode == "P")
				{
					Gf.MinimizePowerPointWindows(Gf.LivePP);
					// This item is not run as a slide show: LivePP's run is an earlier item's, which nothing
					// here may move.
					Gf.LivePP.ForgetRun();
				}
				liveCameraOverridesItem = true;
			}
			if (itemTypeCode == "P" && !liveCameraOverridesItem)
			{
				SetScreenOnTop(StartTimer: false);
				Gf.FormatText(InItem, Gf.ListFormat.PanelBackColour, Gf.ListFormat.PanelBackColourTransparent, Gf.ListFormat.PanelTextColour, Gf.ListFormat.PanelTextColourAsRegion1, InItem.UseDefaultFormat);
				InItem.TotalSlides = Gf.RunPowerpointSong(InItem, Gf.LivePP, StartingSlide);
				bool slideShowStarted = Gf.LivePP.LastRunStarted;
				Gf.PowerPointRuns.LiveRun = slideShowStarted ? Gf.LivePowerPointRun.Started : Gf.LivePowerPointRun.NotStarted;
				ResetMediaSettings();
				if (slideShowStarted)
				{
					// Transparent over the slide show. An item that did not start gets the default background
					// instead (ShowSlide below).
					Gf.SetTransparentBackground(Gf.LiveItem, ref LiveScreen);
				}
				InItem.Format.ShowItemTransition = 0;
				InItem.Format.ShowSlideTransition = 0;
				if (Gf.ShowLiveCam)
				{
					Gf.MinimizePowerPointWindows(Gf.LivePP);
				}
				else if (slideShowStarted)
				{
					Gf.DrawText(InItem, ref LiveScreen, InItem.LyricsAndNotationsList, DoActiveIndicator: false, ClearAll: false);
				}
				if (Gf.OutputScreen.Dual && Gf.MediaOutput.NoPowerpointPanelOverlay && slideShowStarted)
				{
					SetShowWindow(max: false);
				}
				CurItemRotates = false;
				ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None, DoActiveIndicator: false, RedoBackground: true);
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_ClearScreen);
				Gf.tbLyricsMonitorSpace.Text = "";
				lyricsWindow?.Remote_ItemChanged();
				SetScreenOnTop(StartTimer: true);
				return;
			}

			var unsupportedItemType = itemTypeCode switch
			{
				"D" or "B" or "T" or "I" or "W" or "M" => 0,
				_ => ((!(itemTypeCode == "G")) ? 1 : 0),
			};
			if (unsupportedItemType != 0)
			{
				return;
			}
			MediaBackgroundStyle mediaBackgroundStyle = Gf.GetMediaBackgroundType(InItem, UpdateVariables: true);
			if (InItem.Format.MediaOption == 3 && ReLoadIfCaptureDevice)
			{
				mediaBackgroundStyle = ((!MediaCurrentItemIsVideo) ? MediaBackgroundStyle.Audio : MediaBackgroundStyle.Video);
			}
			Gf.FormatText(InItem, Gf.ListFormat.PanelBackColour, Gf.ListFormat.PanelBackColourTransparent, Gf.ListFormat.PanelTextColour, Gf.ListFormat.PanelTextColourAsRegion1, InItem.UseDefaultFormat);
			Gf.FormatDisplayLyrics(InItem, PrepareSlides: true, UseStoredSequence: true);
			Gf.FormatLyricsMonitorText(InItem);
			if (liveCameraOverridesItem)
			{
				return;
			}
			MediaBackgroundStyle playingMedia = MediaBackgroundStyle.None;
			switch (mediaBackgroundStyle)
			{
			case MediaBackgroundStyle.Audio:
			case MediaBackgroundStyle.Video:
				playingMedia = RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_LoadItem);
				break;
			case MediaBackgroundStyle.SameAsPrevious:
				RefreshLiveMediaMonitor();
				playingMedia = ((!MediaCurrentItemIsVideo) ? MediaBackgroundStyle.Audio : MediaBackgroundStyle.Video);
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_ItemPlayingStatus);
				if (!CurMediaPlayingStatus)
				{
					playingMedia = RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_LoadItem);
				}
				break;
			default:
				ResetMediaSettings();
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_StopItem);
				playingMedia = MediaBackgroundStyle.None;
				break;
			}
			bool itemHasExplicitMedia = InItem.Type == "M" ||
				!string.IsNullOrEmpty(InItem.Format.HeaderData[50]) ||
				!string.IsNullOrEmpty(InItem.Format.HeaderData[51]) ||
				!string.IsNullOrEmpty(InItem.Format.HeaderData[55]) ||
				!string.IsNullOrEmpty(InItem.Format.HeaderData[56]);
			if (playingMedia == MediaBackgroundStyle.Video && itemHasExplicitMedia)
			{
				MediaCurrentItemIsVideo = true;
				InItem.Format.MediaTransparent = MediaOnAudience;
			}
			else
			{
				MediaCurrentItemIsVideo = false;
				InItem.Format.MediaTransparent = false;
			}
			if (Gf.ShowLiveCam)
			{
				Gf.MinimizePowerPointWindows(Gf.LivePP);
			}
			else
			{
				ShowSlide(InItem, TransitionAction, DoActiveIndicator: false, RedoBackground: true);
			}
			lyricsWindow?.Remote_ItemChanged();
			if (InItem.Format.MediaTransparent)
			{
				Gf.MinimizePowerPointWindows(Gf.LivePP);
			}
			else
			{
				LowerSlideShowsWhenItemShown();
			}
			tempRotateTimings = "";
			if (Gf.Flow.AutoRotateOn && playingMedia != MediaBackgroundStyle.None)
			{
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_ResumeItem);
			}
			else if (Gf.Show.RestartCurrentItem && playingMedia != 0)
			{
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_ResumeItemFromStart);
			}
			int rotateStyle = InItem.RotateStyle;
			if (rotateStyle == 1)
			{
				if (InItem.RotateGap > 0)
				{
					Start_ItemRotate(InItem.RotateGap, "", playingMedia);
				}
				else
				{
					CurItemRotates = false;
				}
			}
			else if (InItem.RotateTimings != "" || InItem.RotateTotal >= 0)
			{
				Start_ItemRotate(InItem.RotateGap, InItem.RotateTimings, playingMedia);
			}
			else
			{
				CurItemRotates = false;
			}
			if (tempRotateTimings != "" && FirstItemLoaded)
			{
				InItem.CurSlide = 1;
			}
			FirstItemLoaded = false;
		}

		private void FrmLaunchShow_VisibleChanged(object sender, EventArgs e)
		{
			if (base.Visible)
			{
				if (FormFirstLoad)
				{
					// First show: Load (raised before this) did the initialisation and set StartInitCompleted.
					FormFirstLoad = false;
				}
				else
				{
					// A later show of the same window: Load does not run again, this is its initialisation.
					StartInitCompleted = false;
					InitForm();
					StartInitCompleted = Gf.Show.Running;
				}
				if (Gf.Show.Running)
					Activate();
			}
		}

		//private void RemoteControlLyricsWindow(LyricsWindowAction InAction)
		//{
		//	//if (Gf.LyricsMonitorNumber > 0 || Gf.Monitors.LyricsOption > 0)//Gf.GetSecondryMonitorIndex()
		//	if (Gf.Monitors.LyricsName == DisplayInfo.getSecondryDisplayName() || Gf.Monitors.LyricsOption > 0)
		//	{
		//		try
		//		{
		//			switch (InAction)
		//			{
		//				case LyricsWindowAction.Show:
		//					LyricsWindow.Show();
		//					break;
		//				case LyricsWindowAction.Remote_StopShow:
		//					LyricsWindow.Remote_StopShow();
		//					break;
		//				case LyricsWindowAction.Remote_ItemChanged:
		//					LyricsWindow.Remote_ItemChanged();
		//					break;
		//				case LyricsWindowAction.Remote_LyricsChanged:
		//					LyricsWindow.Remote_LyricsChanged();
		//					break;
		//				case LyricsWindowAction.Remote_NotationsChanged:
		//					LyricsWindow.Remote_NotationsChanged();
		//					break;
		//				case LyricsWindowAction.Remote_WorshipListChanged:
		//					LyricsWindow.Remote_WorshipListChanged();
		//					break;
		//				case LyricsWindowAction.Remote_LyricsAlertChanged:
		//					LyricsWindow.Remote_LyricsAlertChanged();
		//					break;
		//			}
		//		}
		//		catch
		//		{
		//			try
		//			{
		//				LyricsWindow = new FrmLyricsScreen();
		//				LyricsWindow.OnMessage += LyricsWindow_OnMessage;
		//				RemoteControlLyricsWindow(InAction);
		//			}
		//			catch
		//			{
		//			}
		//		}
		//	}
		//}

		//private void RemoteControlLyricsWindow(LyricsWindowAction InAction)
		//{
		//	//if (Gf.LyricsMonitorNumber > 0 || Gf.Monitors.LyricsOption > 0)//Gf.GetSecondryMonitorIndex()
		//	if (Gf.LyricsMonitorNumber == Gf.GetSecondryMonitorIndex() || Gf.Monitors.LyricsOption > 0)
		//	{
		//		try
		//		{
		//			switch (InAction)
		//			{
		//				case LyricsWindowAction.Show:
		//					LyricsWindow.Show();
		//					break;
		//				case LyricsWindowAction.Remote_StopShow:
		//					LyricsWindow.Remote_StopShow();
		//					break;
		//				case LyricsWindowAction.Remote_ItemChanged:
		//					LyricsWindow.Remote_ItemChanged();
		//					break;
		//				case LyricsWindowAction.Remote_LyricsChanged:
		//					LyricsWindow.Remote_LyricsChanged();
		//					break;
		//				case LyricsWindowAction.Remote_NotationsChanged:
		//					LyricsWindow.Remote_NotationsChanged();
		//					break;
		//				case LyricsWindowAction.Remote_WorshipListChanged:
		//					LyricsWindow.Remote_WorshipListChanged();
		//					break;
		//				case LyricsWindowAction.Remote_LyricsAlertChanged:
		//					LyricsWindow.Remote_LyricsAlertChanged();
		//					break;
		//			}
		//		}
		//		catch
		//		{
		//			try
		//			{
		//				LyricsWindow = new FrmLyricsScreen();
		//				LyricsWindow.OnMessage += LyricsWindow_OnMessage;
		//				RemoteControlLyricsWindow(InAction);
		//			}
		//			catch
		//			{
		//			}
		//		}
		//	}
		//}

		private void FrmLaunchShow_Enter(object sender, EventArgs e)
		{
		}

		private void FrmLaunchShow_Leave(object sender, EventArgs e)
		{
		}

		private void TimerToFront_Tick(object sender, EventArgs e)
		{
			if (Gf.OutputScreen.Dual)
			{
				TimerToFront.Stop();
			}
			else if (LoadRepaintCount > 8)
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
	}
