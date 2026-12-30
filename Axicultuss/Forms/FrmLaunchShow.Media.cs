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
			// (the item's own player, not a camera's that is chosen anew)
			if (Gf.ShowLiveCam && liveMediaWindow is { IsDisposed: false } item && item.ClipFile == Gf.Show.MediaLocation && !DShowLib.IsCaptureSource(item.ClipFile))
				clipIsOver = !item.PlayingOrPaused || item.WaitsAfterEnd;
			CloseLiveMediaWindow();
			if (!Gf.ShowLiveCam)
			{
				Reload(ReloadLiveItem);
				return;
			}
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
					BringToFront();
			}
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
			Gf.MinimizePowerPointWindows(Gf.LivePP);
		}

		private bool reloading;

		// The live item's clip was stopped, or had ended before the live camera closed its player.
		private bool clipIsOver;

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

		private static MonitorPlacement ResolveLiveMedia(string itemMonitor) =>
			MonitorLayout.ResolveMedia(DisplayInfo.GetDisplays(), itemMonitor, Gf.ListFormat.MediaOutputMonitorName,
				DisplayInfo.Output, Gf.Monitors.Wide);

		internal void RefreshLiveMediaMonitor()
		{
			if (Gf.ShowLiveCam || liveMediaWindow == null || liveMediaWindow.IsDisposed)
				return;
			var placement = ResolveLiveMedia(Gf.LiveItem.Format.MediaOutputMonitorName);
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
					BringToFront();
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
			else if (Gf.LiveItem.Type == "M" && !DShowLib.IsCaptureSource(Gf.Show.MediaLocation)) // (a camera has no times)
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
			CurMediaPlayingStatus = false;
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

		private MediaBackgroundStyle PlayLiveMedia()
		{
			clipIsOver = false;
			var placement = ResolveLiveMedia(Gf.LiveItem.Format.MediaOutputMonitorName);
			if (!placement.Enabled)
			{
				CloseLiveMediaWindow();
				return MediaBackgroundStyle.None;
			}
			if (liveMediaWindow == null || liveMediaWindow.IsDisposed)
			{
				liveMediaWindow = new FrmLaunchMediaPlayer();
				liveMediaWindow.OnMessage += MediaPlayerWindow_OnMessage;
			}
			liveMediaPlacement = placement;
			liveMediaWindow.ApplyOutputMonitor(placement);
			liveMediaWindow.PreparePlayer();
			var style = (MediaBackgroundStyle)liveMediaWindow.Remote_PlayItem(FrmMain.frmMain?.TakeMediaStart(Gf.LiveItem) ?? 0);
			// (an installed splitter may give an audio file's cover picture as a video)
			if (style == MediaBackgroundStyle.Video && Gf.IsAudioFile(Gf.GetMediaLocation(Gf.LiveItem)))
				style = MediaBackgroundStyle.Audio;
			if (style == MediaBackgroundStyle.Video)
			{
				liveMediaWindow.TopMost = true;
				liveMediaWindow.Show();
				if (MediaOnAudience && Visible)
					BringToFront();
			}
			else
				liveMediaWindow.Hide();
			return style;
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
					case MediaPlayerWindowAction.Remote_ItemPlayingStatus:
						CurMediaPlayingStatus = liveMediaWindow.Remote_ItemPlayingStatus();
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
				CloseLiveMediaWindow();
			}
			return MediaBackgroundStyle.None;
		}
	}
