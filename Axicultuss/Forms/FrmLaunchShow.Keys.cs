using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;
using OfficeLib;

namespace Axicultus;

	// Keys and mouse on the show window, and the display toggles they drive.
	public partial class FrmLaunchShow
	{
		private void TimerMouseDown_Tick(object sender, EventArgs e)
		{
			if (!Gf.OutputScreen.Dual)
			{
				mousedown_timelapse += Gf.AlertGap;
			}
			else
			{
				TimerMouseDown.Stop();
			}
		}

		private void ItemKeyPressed(SongSettings InItem, Keys KeyCode)
		{
			if (Gf.OutputScreen.Dual)
			{
				Gf.ReMapKeyBoard(ref KeyCode);
				if (KeyCode is Keys.Escape or Keys.Subtract or Keys.OemMinus or Keys.F12)
				{
					this.OnMessage(10, "");
				}
				return;
			}
			Gf.ReMapKeyBoard(ref KeyCode);
			if (KeyCode is Keys.Escape or Keys.Subtract or Keys.OemMinus or Keys.F12)
			{
				// Esc (and -, F12) ends the show.
				StopShowAndTellMainForm();
				return;
			}
			int nextItemKeyMismatch;
			switch (KeyCode)
			{
			case Keys.F1:
			{
				SetScreenOnTop(StartTimer: false);
				using FrmHelp frmHelp = new();
				frmHelp.ShowDialog();
				SetScreenOnTop(StartTimer: true);
				return;
			}
			case Keys.F9 or Keys.F10:
				Gf.Show.Black = !Gf.Show.Black;
				ShowSlide(Gf.LiveItem, Gf.Flow.GapItemUseFade ? ImageTransitionControl.TransitionAction.AsFade : ImageTransitionControl.TransitionAction.None);
				return;
			case Keys.F3:
				Gf.Show.Clear = !Gf.Show.Clear;
				ShowSlide(Gf.LiveItem, Gf.Flow.GapItemUseFade ? ImageTransitionControl.TransitionAction.AsFade : ImageTransitionControl.TransitionAction.None);
				return;
			//case Keys.F4:
			//	Gf.ShowLiveCam = !Gf.ShowLiveCam;
			//	Remote_LiveCamStartStop();
			//	return;
			case Keys.F5:
				Gf.Show.RestartItemActioned = false;
				Gf.Flow.AutoRotateOn = false;
				MoveToLiveItem(InItem, KeyDirection.Refresh);
				return;
			//case Keys.F9:
			//	{
			//		SetScreenOnTop(StartTimer: false);
			//		FrmSingleMonitorAlert frmSingleMonitorAlert = new FrmSingleMonitorAlert();
			//		DialogResult dialogResult = frmSingleMonitorAlert.ShowDialog();
			//		if (dialogResult == DialogResult.OK)
			//		{
			//			LiveScreen.StartAlert(Gf.LiveItem, Gf.Alert.Text, Gf.Alert.TimeRemaining, Gf.Alert.Font, Gf.Alert.Scroll, Gf.Alert.Flash, Gf.Alert.Transparent, Gf.Alert.FontShadow, Gf.Alert.FontOutline, Gf.Alert.TextColour, Gf.Alert.BackColour, Gf.Alert.TextAlign, Gf.Alert.VerticalAlign, Gf.ListFormat.BottomBorderFactor);
			//		}
			//		SetScreenOnTop(StartTimer: true);
			//		return;
			//	}
				//case Keys.F6:
				//	Gf.SwitchChineseLyricsNotationListView(ref Gf.LiveItem, Gf.SwitchChinese(ref Gf.LiveItem.CompleteLyrics));
				//	ShowSlide(ref Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
				//	return;
				case Keys.A:
				Gf.Flow.AutoRotateOn = !Gf.Flow.AutoRotateOn;
				Gf.Show.RestartCurrentItem = false;
				TimerRotate.Start();
				return;
			case Keys.J:
				if (InItem.OutputStyleScreen)
				{
					GotoNextNonRotateItem();
				}
				return;
			case Keys.D:
				ToggleShowDataDisplayMode();
				return;
			case Keys.H:
				ToggleShowHeader();
				return;
			case Keys.R:
				ToggleShowLyrics();
				return;
			case Keys.S:
				ToggleUseShadowFont();
				return;
			case Keys.O:
				ToggleUseOutlineFont();
				return;
			case Keys.I:
				ToggleInterlace();
				return;
			case Keys.V:
				ToggleVerticalAlignment();
				return;
			case Keys.N:
				ToggleShowNotations();
				return;
			case Keys.Home:
				MoveToLiveItem(InItem, KeyDirection.FirstOne);
				return;
			case Keys.Prior:
				MoveToLiveItem(InItem, KeyDirection.PrevOne);
				return;
			default:
				nextItemKeyMismatch = ((KeyCode != Keys.Tab) ? 1 : 0);
				break;
			case Keys.Next:
				nextItemKeyMismatch = 0;
				break;
			}
			if (nextItemKeyMismatch == 0)
			{
				MoveToLiveItem(InItem, KeyDirection.NextOne);
				return;
			}
			int secondBridgeKeyMismatch;
			switch (KeyCode)
			{
			case Keys.End:
				MoveToLiveItem(InItem, KeyDirection.LastOne);
				return;
			case Keys.Tab:
				MoveToLiveItem(InItem, KeyDirection.NextOne);
				return;
			case Keys.Up:
				MoveToSlideLiveItem(InItem, KeyDirection.PrevOne);
				return;
			case Keys.Left:
				MoveToSlideLiveItem(InItem, KeyDirection.FirstOne);
				return;
			case Keys.Right:
				MoveToSlideLiveItem(InItem, KeyDirection.LastOne);
				return;
			case Keys.Down:
				if (InItem.CurSlide < InItem.TotalSlides || Gf.Flow.AdvanceNextItem)
				{
					MoveToSlideLiveItem(InItem, KeyDirection.NextOne);
				}
				return;
			case Keys.Space:
				MoveToSlideLiveItem(InItem, KeyDirection.NextOne);
				return;
			case Keys.G:
				Gf.Flow.ToggleGapItem();
				return;
			default:
				secondBridgeKeyMismatch = ((KeyCode != (Keys)65602) ? 1 : 0);
				break;
			case Keys.W:
				secondBridgeKeyMismatch = 0;
				break;
			}
			if (secondBridgeKeyMismatch == 0)
			{
				JumpToVerseType(InItem, 103);
				return;
			}
			int secondPreChorusKeyMismatch;
			switch (KeyCode)
			{
			case Keys.B:
				JumpToVerseType(InItem, 100);
				return;
			default:
				secondPreChorusKeyMismatch = ((KeyCode != (Keys)65616) ? 1 : 0);
				break;
			case Keys.Q:
				secondPreChorusKeyMismatch = 0;
				break;
			}
			if (secondPreChorusKeyMismatch == 0)
			{
				JumpToVerseType(InItem, 112);
				return;
			}
			int secondChorusKeyMismatch;
			switch (KeyCode)
			{
			case Keys.P:
				JumpToVerseType(InItem, 111);
				return;
			case Keys.E:
				JumpToVerseType(InItem, 101);
				return;
			case Keys.Z:
				QueryShowActive(!LiveScreen.RefStatus());
				return;
			default:
				secondChorusKeyMismatch = ((KeyCode != (Keys)65603) ? 1 : 0);
				break;
			case Keys.T:
				secondChorusKeyMismatch = 0;
				break;
			}
			if (secondChorusKeyMismatch == 0)
			{
				JumpToVerseType(InItem, 102);
				return;
			}
			switch (KeyCode)
			{
			default:
				return;
			case Keys.C:
				KeyCode = Keys.D0;
				break;
			case Keys.D0:
			case Keys.D1:
			case Keys.D2:
			case Keys.D3:
			case Keys.D4:
			case Keys.D5:
			case Keys.D6:
			case Keys.D7:
			case Keys.D8:
			case Keys.D9:
				break;
			}
			if (InItem.SongVerses[(int)(KeyCode - 48)] > 0)
			{
				InItem.CurSlide = InItem.SongVerses[(int)(KeyCode - 48)];
				MoveToSlideLiveItem(InItem, KeyDirection.Refresh);
				KeyCode = Keys.None;
			}
		}

		private void JumpToVerseType(SongSettings InItem, int InOtherVerse)
		{
			int slideNumber = 1;
			while (true)
			{
				if (slideNumber <= InItem.TotalSlides)
				{
					if (InItem.Slide[slideNumber, 0] == InOtherVerse)
					{
						break;
					}
					slideNumber++;
					continue;
				}
				return;
			}
			InItem.CurSlide = slideNumber;
			MoveToSlideLiveItem(InItem, KeyDirection.Refresh);
		}

		private void ToggleShowDataDisplayMode()
		{
			Gf.ListFormat.ShowDataDisplayMode = ((Gf.ListFormat.ShowDataDisplayMode <= 0) ? 1 : 0);
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		}

		private void ToggleShowHeader()
		{
			Gf.Show.HeadingsOffset = ((Gf.Show.HeadingsOffset <= 0) ? 1 : 0);
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		}

		private void ToggleUseShadowFont()
		{
			Gf.Show.ShadowToggled = ((Gf.Show.ShadowToggled <= 0) ? 1 : 0);
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		}

		private void ToggleUseOutlineFont()
		{
			Gf.Show.OutlineToggled = ((Gf.Show.OutlineToggled <= 0) ? 1 : 0);
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		}

		private void ToggleShowNotations()
		{
			Gf.Show.NotationsToggled = ((Gf.Show.NotationsToggled <= 0) ? 1 : 0);
			if (Gf.LiveItem.Type != "P") // (a deck's slides are its file's, a137)
			{
				Gf.FormatKeepingShownLine(Gf.LiveItem); // a071: the slides are cut again; the show stays on its line
			}
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		}

		private void ToggleInterlace()
		{
			Gf.Show.InterlaceToggled = ((Gf.Show.InterlaceToggled <= 0) ? 1 : 0);
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		}

		private void ToggleVerticalAlignment()
		{
			if (Gf.Show.VerticalAlignOffset == 0)
			{
				Gf.Show.VerticalAlignOffset = 1;
			}
			else if (Gf.Show.VerticalAlignOffset == 1)
			{
				Gf.Show.VerticalAlignOffset = 2;
			}
			else if (Gf.Show.VerticalAlignOffset == 2)
			{
				Gf.Show.VerticalAlignOffset = 0;
			}
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		}

		private void ToggleShowLyrics()
		{
			if (Gf.Show.LyricsOffset == 0)
			{
				Gf.Show.LyricsOffset = 1;
			}
			else if (Gf.Show.LyricsOffset == 1)
			{
				Gf.Show.LyricsOffset = 2;
			}
			else if (Gf.Show.LyricsOffset == 2)
			{
				Gf.Show.LyricsOffset = 0;
			}
			ShowSlide(Gf.LiveItem, ImageTransitionControl.TransitionAction.None);
		}

		private void FrmLiveShow_MouseDown(object sender, MouseEventArgs e)
		{
			DoMouseDown(e.Button);
		}

		public void DoMouseDown(MouseButtons InBtn)
		{
			if (!Gf.OutputScreen.Dual)
			{
				mouse_btn = InBtn;
				mousedown_timelapse = 0;
				TimerMouseDown.Start();
			}
		}

		private void FrmLiveShow_MouseUp(object sender, MouseEventArgs e)
		{
			DoMouseUp();
		}

		public void DoMouseUp()
		{
			if (Gf.OutputScreen.Dual)
			{
				return;
			}
			if (mousedown_timelapse < 400)
			{
				if (mouse_btn == MouseButtons.Left)
				{
					MoveToSlideLiveItem(Gf.LiveItem, KeyDirection.NextOne);
				}
				else if (mouse_btn == MouseButtons.Right)
				{
					MoveToSlideLiveItem(Gf.LiveItem, KeyDirection.PrevOne);
				}
			}
			else if (mouse_btn == MouseButtons.Left)
			{
				MoveToLiveItem(Gf.LiveItem, KeyDirection.NextOne);
			}
			else if (mouse_btn == MouseButtons.Right)
			{
				MoveToLiveItem(Gf.LiveItem, KeyDirection.PrevOne);
			}
			mousedown_timelapse = 0;
			TimerMouseDown.Stop();
		}

		protected override bool ProcessCmdKey(ref System.Windows.Forms.Message msg, Keys keyData)
		{
			if (keyData == Keys.Escape && FrmMain.frmMain?.EscCancelsTheDrag(SendRepeatGuard.IsAutoRepeat(msg)) == true) return true;
			ItemKeyPressed(Gf.LiveItem, keyData);
			return base.ProcessCmdKey(ref msg, keyData);
		}
	}
