using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Axicultus;

	// Media items: the media player window and its messages.
	public partial class FrmLaunchShow
	{
		private void MediaPlayerWindow_OnMessage(int MsgCode, string MsgString)
		{
			switch (MsgCode)
			{
			case 3:
				Remote_ItemIsVideo();
				break;
			case 11:
				DoMouseDown(MouseButtons.Left);
				break;
			case 12:
				DoMouseDown(MouseButtons.Right);
				break;
			case 13:
				DoMouseUp();
				break;
			}
		}

		private void LyricsWindow_OnMessage(int MsgCode, string MsgString)
		{
			switch (MsgCode)
			{
			case 3:
				Remote_ItemIsVideo();
				break;
			case 4:
				Remote_ItemIsNotVideo();
				break;
			}
		}

		public void Remote_ItemIsVideo()
		{
			Gf.LiveItem.Format.MediaTransparent = true;
			MediaCurrentItemIsVideo = true;
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
			Gf.MinimizePowerPointWindows(Gf.LivePP);
		}

		public static void Remote_ItemIsNotVideo()
		{
			MediaCurrentItemIsVideo = false;
			Gf.LiveItem.Format.MediaTransparent = false;
		}

		/// <summary>
		/// The live camera (a069), after Gf.ShowLiveCam changed. On: the camera fills the output under this window, which is
		/// cleared to transparent (no lyrics) and stays so across item changes; item media and rotation wait. A missing camera
		/// leaves the output black and is reported (CaptureDevices.Report). Off: the camera closes and the live item is shown
		/// again at its slide, with its media and slide show.
		/// </summary>
		internal void Remote_LiveCamStartStop()
		{
			CloseLiveMediaWindow();
			if (!Gf.ShowLiveCam)
			{
				Reload(ReloadLiveItem);
				return;
			}
			// (the camera took the one player Axicultus has: what it had loaded does not come back by itself)
			clipIsOver = true;
			FrmMain.frmMain?.CameraTakesPlayer();
			Stop_TimerRotate();
			if (Gf.PowerPointRuns.LiveRun != Gf.LivePowerPointRun.None)
			{
				// As LoadItem under the camera: the live item's slide show is not this window's to move or paint for now.
				Gf.PowerPointRuns.LiveRun = Gf.LivePowerPointRun.None;
				Gf.LivePP.ForgetRun();
			}
			if (Gf.WMP_Present)
			{
				liveMediaWindow = new FrmLaunchMediaPlayer();
				liveMediaWindow.OnMessage += MediaPlayerWindow_OnMessage;
				liveMediaPlacement = new MonitorPlacement(DisplayInfo.Output.DeviceName, Gf.OutputScreen.Bounds, Enabled: true);
				liveMediaWindow.ApplyOutputMonitor(liveMediaPlacement);
				liveMediaWindow.PreparePlayer();
				liveMediaWindow.ReportCaptureTo(CaptureDevices.Report);
				liveMediaWindow.TopMost = true;
				liveMediaWindow.Show();
				liveMediaWindow.Remote_LoadLiveCam();
				if (Visible)
					RaiseOverMedia();
			}
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
			Gf.MinimizePowerPointWindows(Gf.LivePP);
		}

		private bool reloading;

		// The live item's clip is not in its player: a stop closed it, another clip or the live camera took the player, or it waits for the strip's button.
		private bool clipIsOver;

		/// <summary>The live sound was stopped by the operator, and nothing took the player since (a141).</summary>
		internal bool SoundStopped { get; private set; }

		/// <summary>The app's own player plays now: the live item's clip leaves the output, and the item is shown again (a141: one clip at a time, as Axicultus).</summary>
		internal void LetClipGo()
		{
			SoundStopped = false;
			if (keptCamera != null) FrmMain.frmMain?.CloseCameraWindow(); // (with no show it may have the output to itself)
			keptCamera = null;
			if (MediaPlayer == null) return;
			Gf.Show.MediaStopped(DateTime.Now);
			CloseLiveMediaWindow();
			clipIsOver = true;
			ShowItemWithoutVideo();
		}

		private void ShowItemWithoutVideo()
		{
			if (!MediaCurrentItemIsVideo && !DeckIsNotThere) return; // (a deck that runs is under this window already)
			Remote_ItemIsNotVideo();
			// (its own background: the one drawn last is clear, a hole over the desktop)
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None, DoActiveIndicator: false, RedoBackground: true);
		}

		// A PowerPoint item whose slide show did not start or has ended: this window shows the default background for it.
		private static bool DeckIsNotThere => Gf.LiveItem.Type == "P" && (Gf.LivePowerPointNotStarted || Gf.LivePowerPointEnded);

		// Playing or paused it is over whatever item is live, a deck too; stopped it stands on its last picture while its own row is live
		// (a141, as Axicultus: OutputWindow.UpdateClipShown).
		private bool RowsCameraSeen => RowsCameraOn && (liveMediaWindow.PlayingOrPaused || (Gf.LiveItem.Type == "M" && Gf.LiveItem.ItemID == liveMediaWindow.ClipFile));

		private bool RowsCameraCoversDeck => RowsCameraSeen && MediaOnAudience;

		// The camera while an item is loaded: a send puts it on the output monitor, wherever its row had it (EnsureLiveOutputDisplay there).
		private MediaBackgroundStyle PlaceRowsCamera()
		{
			if (!reloading) RefreshLiveMediaMonitor();
			if (RowsCameraSeen)
			{
				ShowLiveMediaWindow();
				return MediaBackgroundStyle.Video;
			}
			liveMediaWindow.Hide();
			return MediaBackgroundStyle.None;
		}

		// This window over its media window: Black, captions and alerts are in it.
		private void RaiseOverMedia()
		{
			BringToFront(); // (the keyboard; Windows refuses it, and the place at the top, while another program is in front)
			Gf.KeepWindowTopMost(Handle);
		}

		// Over a slide show that was raised; this window, with the captions, alerts and Black, goes over both.
		private void RaiseRowsCamera()
		{
			if (RowsCameraSeen) Gf.KeepWindowTopMost(liveMediaWindow.Handle);
		}

		/// <summary>After the camera was played, stopped or opened over the live item: it is seen, or the item is.</summary>
		internal void ShowRowsCamera()
		{
			if (!RowsCameraOn) return;
			if (!RowsCameraSeen)
			{
				liveMediaWindow.Hide();
				ShowItemWithoutVideo();
				return;
			}
			if (!liveMediaWindow.Visible) // (without taking the keyboard, as TopMost does)
			{
				liveMediaWindow.Show();
				RaiseRowsCamera();
				if (Visible) Gf.KeepWindowTopMost(Handle);
			}
			if (Gf.LiveItem.Type == "P")
			{
				if (DeckIsNotThere) ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
				return;
			}
			if ((MediaCurrentItemIsVideo, Gf.LiveItem.Format.MediaTransparent) == (true, MediaOnAudience)) return;
			(MediaCurrentItemIsVideo, Gf.LiveItem.Format.MediaTransparent) = (true, MediaOnAudience);
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None, DoActiveIndicator: false, RedoBackground: true);
		}

		/// <summary>The camera of a chosen row over whatever is live (a141, as Axicultus' play on output); its item is not sent.</summary>
		internal void PlayCamera(string source, SongFormat options)
		{
			LetClipGo();
			clipIsOver = true;
			OpenCamera((source, options, PlayState.Running, ""), ResolveLiveMedia(options.MediaOutputMonitorName));
			ShowRowsCamera();
		}

		// A clip that broke off: the operator is told why, and the audience sees the live item again.
		private void LiveClipBrokeOff(object sender, EventArgs e)
		{
			if (sender is not FrmLaunchMediaPlayer clip || clip != liveMediaWindow) return;
			Gf.Show.MediaStopped(DateTime.Now);
			FrmMain.ReportErrorNotice(FrmMain.ClipErrorText(clip));
			clip.Hide();
			ShowItemWithoutVideo();
		}

		// The live item is loaded again, not sent: its clip is left as it is, and one that is over does not start (a141).
		private void Reload(Action load)
		{
			reloading = true;
			try { load(); }
			finally { reloading = false; }
		}

		private void ReloadLiveItem()
		{
			// (as Remote_SongChanged: in a dual show the main form's output item is the one to show; LiveItem may be stale)
			SongSettings item = Gf.OutputScreen.Dual ? Gf.OutputItem : Gf.LiveItem;
			string title = "";
			if (Gf.LiveItem.Type == "G")
				LoadItem(Gf.LiveItem, "G1", "", 0, ref title, ImageTransitionControl.TransitionAction.None, ReLoadIfCaptureDevice: false);
			else
				LoadItemToLive(item, item.CurSlide, ImageTransitionControl.TransitionAction.None, ReLoadIfCaptureDevice: false);
		}

		// The item from its row of the list; when another list is open now, whose row of that number is another item, as it is (a137).
		private void LoadItemToLive(SongSettings item, int slide, ImageTransitionControl.TransitionAction transition, bool ReLoadIfCaptureDevice)
		{
			if (item.Type == "G" || string.IsNullOrEmpty(item.ItemID) || (item.CurItemNo < 1 && item.Source != ItemSource.WorshipList)
				|| Gf.IsRowOfOpenList(item, Gf.TotalWorshipListItems, row => Gf.WorshipSongs[row].IdString))
			{
				LoadWorshipListItemToLive(item.CurItemNo, slide, transition, ReLoadIfCaptureDevice);
				return;
			}
			string title = item.Title;
			(Gf.LiveItem.CurItemNo, Gf.LiveItem.Source, Gf.LiveItem.ListEntryText) = (item.CurItemNo, item.Source, item.ListEntryText);
			(Gf.LiveItem.OutputStyleScreen, Gf.LiveItem.AtLiveScreen) = (true, true);
			if (item.Type == "P")
				gfFileHelpers.AddPowerpointFile(item.ItemID);
			LoadItem(Gf.LiveItem, item.Type + item.ItemID, item.Format.FormatString, slide, ref title, transition, ReLoadIfCaptureDevice);
		}

		internal static MonitorPlacement ResolveLiveMedia(string itemMonitor) =>
			MonitorLayout.ResolveMedia(DisplayInfo.GetDisplays(), itemMonitor, Gf.ListFormat.MediaOutputMonitorName,
				DisplayInfo.Output, Gf.Monitors.Wide);

		internal void RefreshLiveMediaMonitor()
		{
			if (Gf.ShowLiveCam || liveMediaWindow == null || liveMediaWindow.IsDisposed)
				return;
			var placement = RowsCameraOn ? DisplayInfo.Output : ResolveLiveMedia(Gf.LiveItem.Format.MediaOutputMonitorName);
			if (placement == liveMediaPlacement)
				return;
			bool wasOnAudience = MediaOnAudience;
			liveMediaPlacement = placement;
			liveMediaWindow.ApplyOutputMonitor(placement);
			if (liveMediaWindow.Visible && wasOnAudience != MediaOnAudience)
			{
				Gf.LiveItem.Format.MediaTransparent = MediaOnAudience;
				ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None, false, true);
				if (MediaOnAudience)
					RaiseOverMedia();
			}
		}

		public void Remote_RefreshMediaWindow()
		{
			try
			{
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_RefreshMediaWindow);
			}
			catch
			{
			}
		}

		public string Remote_GetMediaTimings()
		{
			if (Gf.ShowLiveCam)
			{
				return "";
			}
			string result = "";
			if (Gf.Flow.AutoRotateOn && CurItemRotates)
			{
				LiveMediaPosition = DShowLib.TimeText((int)Gf.Show.MediaPlayedTime.TotalSeconds);
				LiveMediaDuration = DShowLib.TimeText(Gf.LiveItem.RotateTotal);
				result = LiveMediaPosition + ((Gf.LiveItem.RotateTotal > 0) ? (" [" + LiveMediaDuration + "]") : "");
			}
			else if (Gf.LiveItem.Type == "M" && !RowsCameraOn && !DShowLib.IsCaptureSource(Gf.Show.MediaLocation)) // (a camera has no times)
			{
				LiveMediaDuration = ""; // (with no player, as for a missing file, nobody sets it: the last clip's stayed)
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_GetMediaTimings);
				if (LiveMediaDuration != "")
				{
					result = LiveMediaPosition + " [" + LiveMediaDuration + "]";
				}
			}
			return result;
		}

		private bool Media_NextItemHasSameMedia()
		{
			if (Gf.Show.MediaLocation == "" || Gf.LiveItem.CurItemNo == Gf.TotalWorshipListItems || Gf.Show.StartPresAt == Gf.TotalWorshipListItems)
			{
				return false;
			}
			try
			{
				int nextItemIndex = Gf.Show.StartPresAt + 1;
				string inTitle = Gf.WorshipSongs[nextItemIndex].Title;
				string nextItemType = Gf.WorshipSongs[nextItemIndex].Type;
				string Title = "";
				string FormatString = Gf.WorshipSongs[nextItemIndex].FormatString;
				if (nextItemType == "D")
				{
					Title = Gf.LookupDBTitle2(DataUtil.StringToInt(DataUtil.Mid(Gf.WorshipSongs[nextItemIndex].IdString, 1)));
				}
				else if (nextItemType == "I")
				{
					Gf.GetTitle2AndFormatFromInfoFile(DataUtil.Mid(Gf.WorshipSongs[nextItemIndex].IdString, 1), ref Title, ref FormatString);
				}
				int inMediaOption = DataUtil.StringToInt(Gf.ExtractHeaderInfo(FormatString, 50, '>'));
				bool inUseDefaultFormat = (FormatString == "") ? true : false;
				string inMediaLocation = Gf.ExtractHeaderInfo(FormatString, 51, '>');
				int inMediaCaptureDeviceNumber = DataUtil.StringToInt(Gf.ExtractHeaderInfo(FormatString, 55, '>'));
				string inMediaOutputMonitorName = Gf.ExtractHeaderInfo(FormatString, 56, '>');
				string mediaLocation = Gf.GetMediaLocation(inMediaOption, inTitle, Title, inUseDefaultFormat, nextItemType, inMediaLocation, inMediaCaptureDeviceNumber);
				return Gf.Show.MediaLocation == mediaLocation &&
					ResolveLiveMedia(inMediaOutputMonitorName).DeviceName == liveMediaPlacement.DeviceName;
			}
			catch
			{
				return false;
			}
		}

		private static void ResetMediaSettings()
		{
			Gf.Show.MediaLocation = "";
		}

		private void CloseLiveMediaWindow()
		{
			var window = liveMediaWindow;
			liveMediaWindow = null;
			liveMediaPlacement = default;
			if (window == null || window.IsDisposed)
				return;
			try
			{
				window.Remote_StopItem();
				window.Close();
			}
			finally
			{
				window.Dispose();
			}
		}

		private (string Source, SongFormat Options, PlayState State, string Path)? keptCamera;

		/// <summary>A row's camera was on at the show's end, or was played with no show: its switch is lit, and the next show has it (a141, as Axicultus' one player).</summary>
		internal bool KeepsCamera => keptCamera != null;

		internal (string Source, SongFormat Options, PlayState State, string Path)? KeptCamera => keptCamera;

		internal void KeepCamera(FrmLaunchMediaPlayer camera) => keptCamera = (camera.ClipFile, camera.CameraOptions, camera.ClipState, camera.CameraPath);

		internal void KeepCamera(string source, SongFormat options, string path = "") => keptCamera = (source, options, PlayState.Running, path);

		/// <summary>The device of the row's camera that is on, by its path; "" with none.</summary>
		internal string RowsCameraPath => RowsCameraOn ? liveMediaWindow.CameraPath : keptCamera?.Path ?? "";

		/// <summary>A row's camera that was stopped, also in the show before; null: none. The next row that is chosen takes its player (a141, as Axicultus).</summary>
		internal string StoppedCamera => RowsCameraOn ? (liveMediaWindow.PlayingOrPaused ? null : liveMediaWindow.ClipFile)
			: keptCamera is { State: PlayState.Stopped } kept ? kept.Source : null;

		private void CloseMediaOfTheShow()
		{
			// (a stopped one gives the player to the media row that is chosen)
			if (RowsCameraOn && (StoppedCamera == null || Gf.PreviewItem.Type != "M" || Gf.PreviewItem.ItemID == StoppedCamera))
				KeepCamera(liveMediaWindow);
			CloseLiveMediaWindow();
		}

		// Before the first item is loaded: it finds the camera as an item sent in the show before did. (A media row whose file is there takes
		// its player at once: the camera is not opened for a moment.)
		private void OpenKeptCamera()
		{
			if (keptCamera is not { } camera) return;
			keptCamera = null;
			if (Gf.OutputItem.Type != "M" || DShowLib.IsCaptureSource(Gf.OutputItem.ItemID) || !Gf.MediaIsThere(Gf.OutputItem.ItemID)) OpenCamera(camera, DisplayInfo.Output);
		}

		private void OpenCamera((string Source, SongFormat Options, PlayState State, string Path) camera, MonitorPlacement placement)
		{
			if (Gf.ShowLiveCam || !Gf.WMP_Present || !placement.Enabled) return;
			PrepareLivePlayer(placement);
			liveMediaWindow.PlayCamera(camera.Source, camera.Options, camera.State);
			ShowLiveMediaWindow();
		}

		private void PrepareLivePlayer(MonitorPlacement placement)
		{
			if (liveMediaWindow == null || liveMediaWindow.IsDisposed)
			{
				liveMediaWindow = new FrmLaunchMediaPlayer { PlaysTheShow = true };
				liveMediaWindow.OnMessage += MediaPlayerWindow_OnMessage;
				liveMediaWindow.BrokeOff += LiveClipBrokeOff;
				liveMediaWindow.VideoEnded += (sender, _) => { if (sender == liveMediaWindow) StopLiveVideo(); };
			}
			liveMediaPlacement = placement;
			liveMediaWindow.ApplyOutputMonitor(placement);
			liveMediaWindow.PreparePlayer();
		}

		private MediaBackgroundStyle PlayLiveMedia()
		{
			clipIsOver = SoundStopped = false;
			var placement = ResolveLiveMedia(Gf.LiveItem.Format.MediaOutputMonitorName);
			if (!placement.Enabled)
			{
				CloseLiveMediaWindow();
				return MediaBackgroundStyle.None;
			}
			PrepareLivePlayer(placement);
			var main = FrmMain.frmMain;
			double start = main?.TakeMediaStart(Gf.LiveItem) ?? 0;
			main?.EndSound(); // (a126, a141: the operator's sound ends when another clip plays; one of this file goes on here)
			// (seen, under this window, before its clip is made ready: one that is not drawn loses its first pictures)
			if (!Gf.IsAudioFile(Gf.GetMediaLocation(Gf.LiveItem))) ShowLiveMediaWindow();
			var style = (MediaBackgroundStyle)liveMediaWindow.Remote_PlayItem(start);
			main?.GivePageOptions(liveMediaWindow, Gf.LiveItem);
			// (an installed splitter may give an audio file's cover picture as a video)
			if (style == MediaBackgroundStyle.Video && Gf.IsAudioFile(Gf.GetMediaLocation(Gf.LiveItem)))
				style = MediaBackgroundStyle.Audio;
			if (style != MediaBackgroundStyle.Video)
				liveMediaWindow.Hide();
			return style;
		}

		private void ShowLiveMediaWindow()
		{
			liveMediaWindow.TopMost = true;
			liveMediaWindow.Show();
			if (MediaOnAudience && Visible)
				RaiseOverMedia();
		}

		private MediaBackgroundStyle RemoteControlMediaPlayerWindow(MediaPlayerWindowAction action)
		{
			if (!Gf.WMP_Present)
				return MediaBackgroundStyle.None;
			// The live camera holds the media window (a069): item media waits until it goes off.
			if (Gf.ShowLiveCam && action != MediaPlayerWindowAction.Remote_StopShow)
				return MediaBackgroundStyle.None;
			try
			{
				if (action == MediaPlayerWindowAction.Remote_LoadItem)
					return PlayLiveMedia();
				if (liveMediaWindow == null || liveMediaWindow.IsDisposed)
					return MediaBackgroundStyle.None;
				switch (action)
				{
					case MediaPlayerWindowAction.Remote_StopShow:
						CloseMediaOfTheShow();
						break;
					case MediaPlayerWindowAction.Remote_StopItem:
					case MediaPlayerWindowAction.Remote_ClearScreen:
						CloseLiveMediaWindow();
						break;
					case MediaPlayerWindowAction.Remote_ResumeItem:
						if (!liveMediaWindow.Remote_ItemPlayingStatus())
							return (MediaBackgroundStyle)liveMediaWindow.Remote_ResumeItem();
						break;
					case MediaPlayerWindowAction.Remote_ResumeItemFromStart:
						liveMediaWindow.Remote_ResumeItemFromStart();
						break;
					case MediaPlayerWindowAction.Remote_PausePlayItem:
						liveMediaWindow.Remote_PausePlayItem();
						break;
					case MediaPlayerWindowAction.Remote_GetMediaTimings:
						liveMediaWindow.Remote_GetMediaTimings(ref LiveMediaDuration, ref LiveMediaPosition,
							ref intLiveMediaDuration, ref intLiveMediaPosition);
						break;
					case MediaPlayerWindowAction.Remote_RefreshMediaWindow:
						liveMediaWindow.Remote_RefreshMediaWindow();
						break;
				}
			}
			catch (Exception ex)
			{
				FrmMain.WriteDebugLog("Live media " + action + ": " + ex.Message);
				if (action == MediaPlayerWindowAction.Remote_StopShow) CloseLiveMediaWindow();
				else LetClipGo(); // (the live item is seen again)
			}
			return MediaBackgroundStyle.None;
		}
	}
