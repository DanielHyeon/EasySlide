using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Axicultus;

	// Rotation: an item's timed slide changes, and moving past the items a rotating show skips.
	public partial class FrmLaunchShow
	{
		// The item has no total time of its own (0). Until its clip is started it has its slides' time and 10 s, so the order does not
		// wait for the operator; from the clip's start it is as long as the clip, which is not cut (a141; Axicultus has no such item).
		private bool asLongAsItsClip;

		private void Start_ItemRotate(int InRotateGap, string InRotateTimings, MediaBackgroundStyle MediaBackground)
		{
			tempRotateTimings = InRotateTimings;
			if (Gf.LiveItem.RotateStyle == 2)
			{
				ItemRotationNextTiming = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref tempRotateTimings, ';', RemoveExtract: true, MinusOneIfBlank: false));
			}
			else
			{
				ItemRotationNextTiming = Gf.LiveItem.RotateGap;
			}
			ItemRotationNextSlideNumber = 1;
			Gf.Show.MediaDoRotate = ((MediaBackground != 0) ? true : false);
			asLongAsItsClip = Gf.LiveItem.RotateStyle == 2 && Gf.LiveItem.RotateTotal == 0;
			if (Gf.LiveItem.RotateStyle == 2)
			{
				if (Gf.LiveItem.RotateTotal == 0)
				{
					if (Gf.Show.MediaDoRotate)
					{
						RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_GetMediaTimings);
						Gf.LiveItem.RotateTotal = intLiveMediaDuration;
					}
					else
					{
						int latestSlideTiming = 1;
						int slideTiming = 1;
						while (InRotateTimings.Length > 0)
						{
							slideTiming = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref InRotateTimings, ';', RemoveExtract: true, MinusOneIfBlank: false));
							if (slideTiming > latestSlideTiming)
							{
								latestSlideTiming = slideTiming;
							}
						}
						Gf.LiveItem.RotateTotal = latestSlideTiming + 10;
					}
				}
				else
				{
					RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_GetMediaTimings);
					int mediaDuration = intLiveMediaDuration;
					if (mediaDuration != Gf.LiveItem.RotateTotal)
					{
						Gf.Show.MediaDoRotate = false;
					}
				}
			}
			Gf.Show.MediaRotates = Gf.Show.MediaDoRotate && Gf.LiveItem.RotateStyle == 2;
			Gf.Show.MediaStartTime = DateTime.Now;
			if (Gf.Show.MediaRotates) CountFromTheClipsPlace();
			CurItemRotates = true;
			TimerRotate.Start();
		}

		// An item that ends with its clip: the clip may have begun at a place set on the media page, or play on from the send before (a141).
		// (paused at its very end it still waits: FrmMain.MoveClip)
		private void CountFromTheClipsPlace()
		{
			if (MediaPlayer is { } clip) Gf.Show.MediaMovedTo(Math.Min(clip.ClipPosition, Math.Max(0, clip.ClipSeconds - 1)), DateTime.Now);
		}

		private void Stop_TimerRotate()
		{
			TimerRotate.Stop();
			tempRotateTimings = "";
		}

		private void TimerRotate_Tick(object sender, EventArgs e)
		{
			if ((Gf.Flow.AutoRotateOn && CurItemRotates) || Gf.Show.RestartCurrentItem)
			{
				if (!Gf.Show.MediaDoRotate)
				{
					Gf.Show.MediaPlayedTime = DateTime.Now.Subtract(Gf.Show.MediaStartTime);
				}
				DoRotate();
			}
			else
			{
				TimerRotate.Stop();
			}
		}

		private void DoRotate()
		{
			switch (Gf.LiveItem.RotateStyle)
			{
			case 1:
				if (Gf.LiveItem.RotateGap < 0)
				{
					TimerRotate.Stop();
				}
				else
				{
					if (!(Gf.Show.MediaPlayedTime.TotalSeconds > 0.0) || !(Gf.Show.MediaPlayedTime.TotalSeconds >= (double)ItemRotationNextTiming))
					{
						break;
					}
					if (Gf.LiveItem.CurSlide < Gf.LiveItem.TotalSlides)
					{
						Gf.LiveItem.CurSlide++;
						MoveToSlideLiveItem(Gf.LiveItem, KeyDirection.Refresh);
						ItemRotationNextTiming += Gf.LiveItem.RotateGap;
						if (Gf.Show.Running)
						{
							this.OnMessage(9, "");
						}
						break;
					}
					TimerRotate.Stop();
					int targetItemIndex = ImplementAutoRotateOption();
					if (targetItemIndex >= 0)
					{
						if (targetItemIndex == Gf.LiveItem.CurItemNo)
						{
							ItemRotationNextTiming = (int)Gf.Show.MediaPlayedTime.TotalSeconds + Gf.LiveItem.RotateGap;
							Gf.LiveItem.CurSlide = 1;
							MoveToSlideLiveItem(Gf.LiveItem, KeyDirection.Refresh);
							if (Gf.Show.Running)
							{
								this.OnMessage(9, "");
							}
							TimerRotate.Start();
							break;
						}
						prevRefMode = Gf.ReferencePick.Source;
						Gf.ReferencePick.Source = ((targetItemIndex != Gf.LiveItem.CurItemNo) ? Gf.ReferencePick.Source : 0);
						LoadWorshipListItemToLive(targetItemIndex, 1, ImageTransitionControl.TransitionAction.AsStored);
						Gf.Show.MediaStartTime = DateTime.Now;
						Gf.ReferencePick.Source = prevRefMode;
						if (Gf.Show.Running)
						{
							this.OnMessage(7, "");
						}
					}
					else if (Gf.Flow.GapItemOption != 0)
					{
						Gf.Show.StartPresAt = (Gf.Show.AdHocItemPresent ? Gf.Show.StartPresAt : Gf.LiveItem.CurItemNo);
						Gf.Show.LaunchStartPresAt = Gf.Show.StartPresAt;
						MoveToLiveItem(Gf.LiveItem, KeyDirection.NextOne);
						if (Gf.Show.Running)
						{
							this.OnMessage(8, "");
						}
					}
				}
				break;
			case 2:
				if ((!(Gf.Show.MediaPlayedTime.TotalSeconds > 0.0) || !(Gf.Show.MediaPlayedTime.TotalSeconds >= (double)ItemRotationNextTiming)) && !(Gf.Show.MediaPlayedTime.TotalSeconds >= (double)Gf.LiveItem.RotateTotal))
				{
					break;
				}
				if (Gf.Show.MediaPlayedTime.TotalSeconds >= (double)Gf.LiveItem.RotateTotal)
				{
					TimerRotate.Stop();
					int targetItemIndex = ImplementAutoRotateOption();
					if (targetItemIndex >= 0)
					{
						prevRefMode = Gf.ReferencePick.Source;
						Gf.ReferencePick.Source = ((targetItemIndex != Gf.LiveItem.CurItemNo) ? Gf.ReferencePick.Source : 0);
						if (Gf.Show.MediaLengthAsRotateLength)
						{
							RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_StopItem);
						}
						LoadWorshipListItemToLive(targetItemIndex, 1, ImageTransitionControl.TransitionAction.AsStored);
						Gf.Show.MediaStartTime = DateTime.Now;
						Gf.ReferencePick.Source = prevRefMode;
						if (Gf.Show.Running)
						{
							this.OnMessage(7, "");
						}
					}
					else if (Gf.Flow.GapItemOption != 0)
					{
						Gf.Show.StartPresAt = (Gf.Show.AdHocItemPresent ? Gf.Show.StartPresAt : Gf.LiveItem.CurItemNo);
						Gf.Show.LaunchStartPresAt = Gf.Show.StartPresAt;
						MoveToLiveItem(Gf.LiveItem, KeyDirection.NextOne);
						if (Gf.Show.Running)
						{
							this.OnMessage(8, "");
						}
					}
					break;
				}
				if (ItemRotationNextSlideNumber < Gf.LiveItem.TotalSlides && ItemRotationNextTiming > 0)
				{
					ItemRotationNextSlideNumber++;
					Gf.LiveItem.CurSlide = ItemRotationNextSlideNumber;
					MoveToSlideLiveItem(Gf.LiveItem, KeyDirection.Refresh);
					if (Gf.Show.Running)
					{
						this.OnMessage(9, "");
					}
				}
				ItemRotationNextTiming = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref tempRotateTimings, ';', RemoveExtract: true, MinusOneIfBlank: false));
				if (ItemRotationNextTiming <= 0)
				{
					ItemRotationNextTiming = Gf.LiveItem.RotateTotal;
				}
				break;
			}
		}

		private int ImplementAutoRotateOption()
		{
			int targetItemIndex = -1;
			if (Gf.Show.RestartCurrentItem)
			{
				return -1;
			}
			if (Gf.Flow.AutoRotateOn)
			{
				switch (Gf.Flow.AutoRotateStyle)
				{
				case 0:
					return -1;
				case 1:
					return (!Gf.Show.AdHocItemPresent) ? Gf.Show.StartPresAt : 0;
				case 2:
					targetItemIndex = Rotate_FindNextItem(GetPreviousIfNoNext: false);
					if (targetItemIndex == Gf.LiveItem.CurItemNo)
					{
						return -1;
					}
					Gf.Show.StartPresAt = targetItemIndex;
					return Gf.Show.StartPresAt;
				default:
					targetItemIndex = Rotate_FindNextItem(GetPreviousIfNoNext: true);
					if (targetItemIndex == Gf.LiveItem.CurItemNo)
					{
						return Gf.LiveItem.CurItemNo;
					}
					Gf.Show.StartPresAt = targetItemIndex;
					return Gf.Show.StartPresAt;
				}
			}
			return -1;
		}

		private int Rotate_FindNextItem(bool GetPreviousIfNoNext)
		{
			if (Gf.LiveItem.CurItemNo == Gf.TotalWorshipListItems || Gf.Show.StartPresAt == Gf.TotalWorshipListItems)
			{
				if (GetPreviousIfNoNext)
				{
					return Rotate_FindPreviousItem(Gf.LiveItem.CurItemNo);
				}
				return Gf.LiveItem.CurItemNo;
			}
			try
			{
				int nextItemIndex = Gf.Show.StartPresAt + 1;
				int itemRotateResult = Gf.GetItemRotateResult(Gf.WorshipSongs[nextItemIndex].IdString);
				if (itemRotateResult > 0)
				{
					if (itemRotateResult == 2)
					{
						try
						{
						}
						catch
						{
						}
					}
					return Gf.Show.StartPresAt + 1;
				}
				if (Gf.Show.AdHocItemPresent && GetPreviousIfNoNext)
				{
					int currentItemRotateResult = Gf.Show.StartPresAt;
					try
					{
						currentItemRotateResult = Gf.GetItemRotateResult(Gf.WorshipSongs[Gf.Show.StartPresAt].IdString);
					}
					catch
					{
					}
					int result = Rotate_FindPreviousItem(Gf.Show.StartPresAt);
					if (currentItemRotateResult < 1)
					{
						return Gf.LiveItem.CurItemNo;
					}
					return result;
				}
			}
			catch
			{
			}
			if (GetPreviousIfNoNext)
			{
				return Rotate_FindPreviousItem(Gf.LiveItem.CurItemNo);
			}
			return Gf.LiveItem.CurItemNo;
		}

		private int Rotate_FindPreviousItem(int InItemNo)
		{
			if (InItemNo <= 1)
			{
				return InItemNo;
			}
			try
			{
				int previousItemIndex = InItemNo - 1;
				int itemRotateResult = Gf.GetItemRotateResult(Gf.WorshipSongs[previousItemIndex].IdString);
				if (itemRotateResult > 0)
				{
					if (itemRotateResult == 2)
					{
						try
						{
							RemoteControlMediaPlayerWindow(MediaPlayerWindowAction.Remote_StopItem);
						}
						catch
						{
						}
					}
					return Rotate_FindPreviousItem(InItemNo - 1);
				}
			}
			catch
			{
			}
			return InItemNo;
		}

		private void GotoNextNonRotateItem()
		{
			int nextNonRotateItem = Gf.GetNextNonRotateItem((Gf.LiveItem.Type == "G") ? true : false);
			bool shouldLoadGapItem = false;
			if (Gf.Flow.GapItemOption == GapType.None)
			{
				if (nextNonRotateItem != Gf.Show.StartPresAt)
				{
					Gf.Show.StartPresAt = nextNonRotateItem;
					MoveToLiveItem(Gf.LiveItem, KeyDirection.Refresh);
				}
			}
			else if (nextNonRotateItem == Gf.Show.StartPresAt)
			{
				if (Gf.LiveItem.Type != "G")
				{
					shouldLoadGapItem = true;
				}
			}
			else if (nextNonRotateItem > 1)
			{
				shouldLoadGapItem = true;
			}
			if (shouldLoadGapItem)
			{
				Gf.Show.StartPresAt = nextNonRotateItem;
				Gf.Show.LaunchStartPresAt = Gf.Show.StartPresAt;
				string InTitle = "";
				LoadItem(Gf.LiveItem, "G1", "", 0, ref InTitle, ImageTransitionControl.TransitionAction.None, ReLoadIfCaptureDevice: false);
			}
		}
	}
