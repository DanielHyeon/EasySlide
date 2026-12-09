using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Axicultus;

	// Media items: the media player window and its messages, and the lyrics monitor.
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

		//public void Remote_LiveCamStartStop()
		//{
		//	if (Gf.ShowLiveCam)
		//	{
		//		CurMediaDoRotate = Gf.Show.MediaDoRotate;
		//		TimerRotate.Stop();
		//		RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_LoadLiveCam);
		//		ShowSlide(ref Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		//		ItemMediaChangedSinceLiveCam = false;
		//		Gf.MinimizePowerPointWindows(ref Gf.LivePP);
		//		return;
		//	}
		//	if (Gf.LiveItem.Type == "P")
		//	{
		//		Gf.RunPowerpointSong(ref Gf.LiveItem, ref Gf.LivePP, Gf.LiveItem.CurSlide);
		//	}
		//	if (ItemMediaChangedSinceLiveCam)
		//	{
		//		Remote_SongChanged(ReLoadIfCaptureDevice: true);
		//		return;
		//	}
		//	Gf.Show.MediaStartTime = DateTime.Now.Subtract(Gf.Show.MediaPlayedTime);
		//	TimerRotate.Start();
		//	RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_ResumeItem);
		//	Gf.Show.MediaDoRotate = CurMediaDoRotate;
		//	if (Gf.Show.MediaDoRotate)
		//	{
		//		RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_GetMediaTimings);
		//		Gf.Show.MediaStartTime = DateTime.Now.Subtract(new TimeSpan(0, 0, intLiveMediaPosition));
		//	}
		//	ShowSlide(ref Gf.LiveItem, ImageTransitionControl.TransitionAction.None, DoActiveIndicator: false, RedoBackground: true);
		//}

		//public void Remote_LiveCamUpdate()
		//{
		//	if (Gf.ShowLiveCam)
		//	{
		//		RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_UpdateLiveCam);
		//	}
		//}

		internal void OpenLyricsMonitor()
		{
			if (!Gf.Show.Running || !DisplayInfo.Lyrics.Enabled)
				return;

			try
			{
				lyricsWindow = new FrmLyricsScreen(DisplayInfo.Lyrics);
				lyricsWindow.PrepareLayout();
				lyricsWindow.Show(this);
				lyricsWindow.Remote_ItemChanged();
				lyricsWindow.Remote_LyricsAlertChanged();
			}
			catch (Exception ex)
			{
				FrmMain.WriteDebugLog("Opening lyrics monitor failed: " + ex.Message);
				CloseLyricsMonitor();
			}
		}

		internal void CloseLyricsMonitor()
		{
			var window = lyricsWindow;
			lyricsWindow = null;
			try
			{
				window?.Dispose();
			}
			catch (Exception ex)
			{
				FrmMain.WriteDebugLog("Closing lyrics monitor failed: " + ex.Message);
			}
		}

		private static MonitorPlacement ResolveLiveMedia(string itemMonitor) =>
			MonitorLayout.ResolveMedia(DisplayInfo.GetDisplays(), itemMonitor, Gf.ListFormat.MediaOutputMonitorName,
				DisplayInfo.Output, Gf.Monitors.Wide);

		internal void RefreshLiveMediaMonitor()
		{
			if (liveMediaWindow == null || liveMediaWindow.IsDisposed)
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
				LiveMediaPosition = new DateTime(Gf.Show.MediaPlayedTime.Ticks).ToString("mm:ss");
				LiveMediaDuration = new DateTime(new TimeSpan(0, 0, Gf.LiveItem.RotateTotal).Ticks).ToString("mm:ss");
				result = LiveMediaPosition + ((Gf.LiveItem.RotateTotal > 0) ? (" [" + LiveMediaDuration + "]") : "");
			}
			else if (Gf.LiveItem.Type == "M")
			{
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
			var style = (MediaBackgroundStyle)liveMediaWindow.Remote_PlayItem();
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
