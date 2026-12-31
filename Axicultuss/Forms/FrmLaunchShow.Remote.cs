using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Axicultus;

	// Messages from the main form: item, slide, format, background and alert changes, and stopping the show.
	public partial class FrmLaunchShow
	{
		internal void RefreshTextFilePages()
		{
			if (!Gf.RepaginateTextFile(Gf.LiveItem))
				return;
			Gf.KeepSlideInRange(Gf.LiveItem);
			if (!Gf.ShowLiveCam)
				ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		}

		public void Remote_DefaultBackgroundChanged()
		{
			Gf.SetDefaultBackScreen(ref LiveScreen);
			Remote_BackgroundChanged();
		}

		public void Remote_BackgroundChanged()
		{
			// Over a deck's slide show this window stays transparent; ShowSlide paints the background when no show runs (a137).
			if (Gf.LiveItem.Type != "P")
			{
				Gf.SetShowBackground(Gf.LiveItem, ref LiveScreen);
			}
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		}

		public void Remote_MoveToItemChanged(KeyDirection direction)
		{
			MoveToLiveItem(Gf.LiveItem, direction, Gf.OutputItem.CurSlide);
		}

		public void Remote_SongChanged(bool ReLoadIfCaptureDevice)
		{
			if (Gf.OutputItem.Type == "G")
			{
				ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
				if (Gf.LiveItem.Type != "P")
				{
					// This window shows an opaque item now (a PowerPoint item stays transparent).
					LowerSlideShowsWhenItemShown();
				}
			}
			else
			{
				LoadItemToLive(Gf.OutputScreen.Dual ? Gf.OutputItem : Gf.LiveItem, Gf.OutputItem.CurSlide, Gf.Show.LastItemTransition, ReLoadIfCaptureDevice);
			}
			Gf.Show.SongChangeShown = true;
		}

		/// <summary>The live item again with a changed format: no send (a141).</summary>
		internal void Remote_SongReloaded() => Reload(() => Remote_SongChanged(ReLoadIfCaptureDevice: false));

		public void Remote_SlideChanged(int InDirection)
		{
			if (Gf.LiveItem.CurItemNo == Gf.OutputItem.CurItemNo)
			{
				if (Gf.LiveItem.Type == "P")
				{
					Gf.LiveItem.CurSlide = Gf.OutputItem.CurSlide;
					MoveToSlideLiveItem(Gf.LiveItem, KeyDirection.Refresh);
				}
				else
				{
					Gf.LiveItem.CurSlide = Gf.OutputItem.CurSlide;
					MoveToSlideLiveItem(Gf.LiveItem, KeyDirection.Refresh);
				}
			}
			else
			{
				void Load() => LoadItemToLive(Gf.OutputItem, Gf.OutputItem.CurSlide, ImageTransitionControl.TransitionAction.AsStored, ReLoadIfCaptureDevice: false);
				if (Gf.LiveItem.Type + Gf.LiveItem.ItemID == Gf.OutputItem.Type + Gf.OutputItem.ItemID) Reload(Load); // (only its number is another one, after a list edit)
				else Load();
			}
		}

		public void Remote_SongJumpTo()
		{
			if (Gf.OutputItem.Type == "G")
			{
				string InTitle = "";
				LoadItem(Gf.LiveItem, "G1", "", 0, ref InTitle, ImageTransitionControl.TransitionAction.None, ReLoadIfCaptureDevice: false);
			}
			else
			{
				MoveToLiveItem(Gf.LiveItem, KeyDirection.Refresh);
			}
		}

		public void Remote_LiveBlackClearChanged()
		{
			if (Gf.LiveItem.Type == "P")
			{
				Gf.DrawText(Gf.LiveItem, ref LiveScreen, Gf.LiveItem.LyricsAndNotationsList, DoActiveIndicator: false, ClearAll: false);
			}
			else
			{
				ShowSlide(Gf.LiveItem, Gf.Flow.GapItemUseFade ? ImageTransitionControl.TransitionAction.AsFade : ImageTransitionControl.TransitionAction.None);
			}
		}

		public void Remote_FormatChanged()
		{
			if (Gf.LiveItem.Type != "P")
			{
				RefreshSlidesFonts(Gf.LiveItem, Gf.Show.LastItemTransition);
			}
		}

		public void Remote_PanelChanged()
		{
			if (Gf.LiveItem.Type == "P")
			{
				Gf.DrawText(Gf.LiveItem, ref LiveScreen, Gf.LiveItem.LyricsAndNotationsList, DoActiveIndicator: false, ClearAll: false);
			}
			else
			{
				RefreshSlidesFonts(Gf.LiveItem, Gf.Show.LastItemTransition);
			}
		}

		public void Remote_ChineseChanged()
		{
			Gf.SwitchChineseLyricsNotationListView(Gf.LiveItem, Gf.SwitchChinese(ref Gf.LiveItem.CompleteLyrics));
			if (Gf.LiveItem.Type != "P")
			{
				ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
			}
		}

		public void Remote_MessageAlertRequested()
		{
			Gf.Alert.MessageRequested = false;
			StartAlert(AlertType.Message);
		}

		public void Remote_ParentalAlertRequested()
		{
			Gf.Alert.ParentalRequested = false;
			StartAlert(AlertType.Parental);
		}

		private void StartAlert(AlertType type)
		{
			Gf.AlertSettings(type);
			AlertState a = Gf.Alert;
			LiveScreen.StartAlert(Gf.LiveItem, a.Text, a.TimeRemaining, a.Font, a.Scroll, a.Flash, a.Transparent, a.FontShadow, a.FontOutline, a.TextColour, a.BackColour, a.TextAlign, a.VerticalAlign, Gf.ListFormat.BottomBorderFactor);
		}

		public void Remote_ReferenceAlertRequested(bool NewStatus)
		{
			QueryShowActive(NewStatus);
		}

		public void Remote_RotateOnOffChanged()
		{
			if (!Gf.ShowLiveCam)
				TimerRotate.Start();
		}

		public void Remote_StopShow()
		{
			try
			{
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_StopShow);
			}
			catch
			{
			}
		}

		/// <summary>Pauses or plays the live item's own media (the live camera is not touched).</summary>
		public void Remote_MediaItemPausePlay()
		{
			if ((Gf.Show.MediaLocation != "" || RowsCameraOn) && !Gf.ShowLiveCam)
			{
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_PausePlayItem);
				ShowRowsCamera();
				if (!Gf.Show.MediaRotates) Gf.Show.MediaDoRotate = false;
			}
		}

		// The live item's media is a sound: its player's window is hidden.
		private bool LiveItemHasSound => !Gf.ShowLiveCam && !RowsCameraOn && liveMediaWindow is { IsDisposed: false, Visible: false, BrokenOff: false };

		/// <summary>The live item's video is over the audience output, also one that stands still there. A black screen covers it, and a camera has no media keys.</summary>
		internal bool LiveVideoShown => !Gf.ShowLiveCam && !Gf.Show.Black && MediaOnAudience && liveMediaWindow is { IsDisposed: false, Visible: true } clip
			&& !DShowLib.IsCaptureSource(clip.ClipFile);

		/// <summary>The live item is a video that no player has open (sent under the live camera, or another clip had the player), and no black screen covers it (a141).</summary>
		internal bool VideoNotLoaded => !Gf.ShowLiveCam && !Gf.Show.Black && MediaPlayer == null && Gf.LiveItem.Type == "M" && Gf.Show.MediaLocation != ""
			&& !DShowLib.IsCaptureSource(Gf.Show.MediaLocation) && !Gf.IsAudioFile(Gf.Show.MediaLocation);

		/// <summary>The camera of a row or a song is on: only its switch and another medium end it (a141, as Axicultus).</summary>
		internal bool RowsCameraOn => MediaPlayer is { HasCamera: true };

		private bool mediumIsGone; // the live item's own, at its send

		/// <summary>The camera that stays on over an item without a medium that could play: the strip and the page are its (a141, as Axicultus).</summary>
		internal FrmLaunchMediaPlayer CameraOverItem => RowsCameraOn && liveMediaWindow.PlayingOrPaused && (Gf.Show.MediaLocation == "" || mediumIsGone) ? liveMediaWindow : null;

		/// <summary>It plays or is paused (not stopped or ended).</summary>
		internal bool LiveVideoPlaying => LiveVideoShown && liveMediaWindow.PlayingOrPaused;

		/// <summary>The live item's own clip has the audience: a video, also one that stands still, or a sound that plays or is paused.</summary>
		internal bool HasClipInUse => MediaPlayer is { } clip && (clip.PlayingOrPaused || (clip.Visible && !clip.HasCamera)); // (a stopped camera holds no player, a141)

		/// <summary>The live item's sound was stopped, has ended or broke off.</summary>
		internal bool HasSoundToPlay => !HasClipInUse && !RowsCameraOn && (SoundStopped || (MediaPlayer != null && Gf.IsAudioFile(Gf.Show.MediaLocation)));

		/// <summary>The live item's own player for the media page and strip (a140): none without media, or while the live camera holds the window.</summary>
		internal FrmLaunchMediaPlayer MediaPlayer => Gf.ShowLiveCam || liveMediaWindow is not { IsDisposed: false } ? null : liveMediaWindow;

		/// <summary>The live item's media from its start, or the place the media page set, after its stop closed the player (a sound's does, a140).</summary>
		internal void PlayLiveMediaAgain()
		{
			if (Gf.Show.MediaLocation == "") return;
			if (!Gf.MediaIsThere(Gf.Show.MediaLocation))
			{
				FrmMain.TellMediaMissing(Gf.Show.MediaLocation, "OutputMediaNotFound");
				return;
			}
			bool rotates = Gf.Show.MediaRotates; // (the load forgets it, and no Start_ItemRotate comes after this one)
			int total = Gf.LiveItem.RotateTotal;
			if (asLongAsItsClip && CurItemRotates) Gf.LiveItem.RotateTotal = 0; // (the player asks for it: such a clip is not repeated)
			var playing = RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_LoadItem);
			if (Gf.LiveItem.RotateTotal != total) Gf.LiveItem.RotateTotal = MediaPlayer is { ClipSeconds: > 0 and var length } ? length : total;
			// (a song's medium that waited at the send: the item is as long as it from its play on)
			rotates |= CurItemRotates && Gf.LiveItem.RotateStyle == 2 && MediaPlayer?.ClipSeconds == Gf.LiveItem.RotateTotal;
			Gf.Show.MediaRotates = rotates;
			if (playing == MediaBackgroundStyle.None && liveMediaWindow != null && !DShowLib.IsCaptureSource(Gf.Show.MediaLocation))
			{
				FrmMain.frmMain?.TellNotOpened(Gf.Show.MediaLocation); // (the item is seen again there)
				return;
			}
			var seen = (playing == MediaBackgroundStyle.Video, playing == MediaBackgroundStyle.Video && MediaOnAudience);
			if (seen != (MediaCurrentItemIsVideo, Gf.LiveItem.Format.MediaTransparent)) // (a song's was not started at the send; or what plays took the place of a row's camera)
			{
				(MediaCurrentItemIsVideo, Gf.LiveItem.Format.MediaTransparent) = seen;
				ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None, DoActiveIndicator: false, RedoBackground: true);
			}
			if (!rotates || playing == MediaBackgroundStyle.None) return;
			Gf.Show.MediaDoRotate = true;
			CountFromTheClipsPlace();
		}

		/// <summary>Stops the live video and keeps the show: a media row's stands on its first picture (a141), a song's leaves its lyrics.</summary>
		internal void StopLiveVideo()
		{
			if (Gf.LiveItem.Type != "M" && !RowsCameraOn)
			{
				LetClipGo();
				return;
			}
			Gf.Show.MediaStopped(DateTime.Now); // (an item that ends with its clip moves on by its own clock)
			liveMediaWindow.StopAtStart();
			ShowRowsCamera();
		}

		internal void ToggleLiveVideoMute() => liveMediaWindow.ToggleStandaloneMute();

		public void Remote_SoundPausePlay()
		{
			if (LiveItemHasSound) Remote_MediaItemPausePlay();
			else if (HasSoundToPlay) PlayLiveMediaAgain();
		}

		public void Remote_SoundStop()
		{
			if (LiveItemHasSound)
			{
				Gf.Show.MediaStopped(DateTime.Now);
				RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_StopItem);
				clipIsOver = SoundStopped = true;
			}
		}

		private void TimerRemote_Tick(object sender, EventArgs e)
		{
		}
	}
