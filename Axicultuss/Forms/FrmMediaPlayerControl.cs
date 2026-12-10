using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

	public partial class FrmMediaPlayerControl : Form
	{
		private enum ControlsBtn
		{
			PlayPausebtn,
			Stopbtn,
			FFbtn,
			FRbtn,
			Closebtn
		}

		private bool InitLoad = true;

		private double TimeIncrement = 1.0;

		private bool PreviousMuteState = false;

		private string Option1MediaFile = "";

		private DShowLib DShowPlayer = new();

		private bool PlayerOK = false;

		private readonly MediaPlayerSettings settings;

		// The item whose media is set; null for the session's default media.
		private readonly SongSettings item;

		public FrmMediaPlayerControl(MediaPlayerSettings settings, SongSettings item = null)
		{
			this.settings = settings;
			this.item = item;
			InitializeComponent();
			UiText.ApplyTo(this);
		}

		private void FrmMediaPlayerControl_Load(object sender, EventArgs e)
		{
			groupBox1.Enabled = item?.Type != "M";
			if (item != null)
			{
				Text = (item.Title != "") ? UiText.Format(nameof(FrmMediaPlayerControl), "TitleForItem", item.Title) : UiText.Get(nameof(FrmMediaPlayerControl), "$this.Text");
			}
			else
			{
				Text = UiText.Get(nameof(FrmMediaPlayerControl), "TitleDefaultSettings");
			}
			SourceOption1.Text = UiText.Get(nameof(FrmMediaPlayerControl), "PlayByItemTitle");
			Gf.LoadBlankCaptureDevices(cbCaptureDevices);
			InitMediaPlayer();
			LoadOutputMonitors();
			tbSourceLocation.Text = settings.Location;
			cbCaptureDevices.SelectedIndex = settings.CaptureDeviceNumber - 1;
			TrackBarVolume.Value = (((settings.Volume >= 0) & (settings.Volume <= 100)) ? settings.Volume : 50);
			TrackBarBalance.Value = (((settings.Balance >= -100) & (settings.Balance <= 100)) ? settings.Balance : 0);
			cbMute.Checked = ((settings.Mute > 0) ? true : false);
			cbRepeat.Checked = ((settings.Repeat > 0) ? true : false);
			cbWidescreen.Checked = ((settings.Widescreen > 0) ? true : false);
			LabelMediaType.Text = "";
			LabelResolution.Text = "";
			AssignSourceOption(settings.Option);
			ApplySoundControls(ApplyMute: false);
			TimerTrack.Start();
			InitLoad = false;
		}

		private void InitMediaPlayer()
		{
			if (Gf.WMP_Present)
			{
				try
				{
					DShowPlayer.Parent = this;
					DShowPlayer.Parent = panel1;
					DShowPlayer.Location = new Point(0, 0);
					DShowPlayer.SetDefaultSize(0, 0, panel1.Width, panel1.Height, (VAlign)Gf.MediaOutput.VideoVAlign);
					DShowPlayer.ForeColorChanged += DShowPlayer_ForeColorChanged;
					DShowLib.ListCaptureDevices(cbCaptureDevices);
					PlayerOK = true;
				}
				catch
				{
					PlayerOK = false;
				}
			}
			if (PlayerOK)
			{
				DShowPlayer.Dock = DockStyle.Fill;
				DShowPlayer.newFilename = tbSourceLocation.Text;
				panelNoPlayer.Visible = false;
				EnableMediaControls(MediaOn: true);
				DShowPlayer.Visible = true;
			}
			else
			{
				EnableMediaControls(MediaOn: false);
			}
		}

		private void LoadOutputMonitors()
		{
			MonitorPicker.Populate(cbOutputMonitor, DisplayInfo.GetDisplays(), MonitorPurpose.Media, settings.OutputMonitorName);
		}

		private void EnableMediaControls(bool MediaOn)
		{
			panelNoPlayer.Visible = !MediaOn;
			panelPlayBtns.Enabled = MediaOn;
		}

		private void AssignSourceOption(int InOption)
		{
			switch (InOption)
			{
			case 1:
				SourceOption1.Checked = true;
				break;
			case 2:
				SourceOption2.Checked = true;
				break;
			case 3:
				SourceOption3.Checked = true;
				break;
			default:
				SourceOption0.Checked = true;
				break;
			}
		}

		private void TrackBarVolume_ValueChanged(object sender, EventArgs e)
		{
			if (!InitLoad)
			{
				ApplySoundControls(ApplyMute: false);
			}
		}

		private void TrackBarBalance_ValueChanged(object sender, EventArgs e)
		{
			if (!InitLoad)
			{
				ApplySoundControls(ApplyMute: false);
			}
		}

		private void cbMute_CheckedChanged(object sender, EventArgs e)
		{
			if (!InitLoad)
			{
				ApplySoundControls(ApplyMute: false);
			}
		}

		private void cbRepeat_CheckedChanged(object sender, EventArgs e)
		{
			if (!InitLoad)
			{
				ApplySoundControls(ApplyMute: false);
			}
		}

		private void cbWidescreen_CheckedChanged(object sender, EventArgs e)
		{
			SetWideScreen(cbWidescreen.Checked);
		}

		private void SetWideScreen(bool InMode)
		{
			if (PlayerOK)
			{
				DShowPlayer.SetWideScreen(InMode, ResizeWindow: true);
				LabelResolution.Text = DShowPlayer.GetVideoSize();
			}
		}

		private void ApplySoundControls(bool ApplyMute)
		{
			if (PlayerOK)
			{
				DShowPlayer.SetVolume(TrackBarVolume.Value);
				DShowPlayer.SetBalance(TrackBarBalance.Value);
				DShowPlayer.SetMute(ApplyMute || cbMute.Checked);
				DShowPlayer.LoopClip = cbRepeat.Checked;
			}
		}

		private void PlayPauseBtn_Click(object sender, EventArgs e)
		{
			ApplyPlayControls(ControlsBtn.PlayPausebtn);
		}

		private void StopBtn_Click(object sender, EventArgs e)
		{
			ApplyPlayControls(ControlsBtn.Stopbtn);
		}

		private void FastReverseBtn_MouseDown(object sender, MouseEventArgs e)
		{
			ApplyPlayControls(ControlsBtn.FRbtn);
		}

		private void FastReverseBtn_MouseUp(object sender, MouseEventArgs e)
		{
			ReturnToPreviousState();
		}

		private void FastForwardBtn_MouseDown(object sender, MouseEventArgs e)
		{
			ApplyPlayControls(ControlsBtn.FFbtn);
		}

		private void FastForwardBtn_MouseUp(object sender, MouseEventArgs e)
		{
			ReturnToPreviousState();
		}

		private void StorePreviousStatus()
		{
			PreviousMuteState = cbMute.Checked;
		}

		private void ReturnToPreviousState()
		{
			TimerFast.Stop();
			ApplySoundControls(ApplyMute: false);
		}

		private void ApplyPlayControls(ControlsBtn InAction)
		{
			if (!PlayerOK)
			{
				return;
			}
			TimerFast.Stop();
			switch (InAction)
			{
			case ControlsBtn.PlayPausebtn:
			{
				if (!SourceOption3.Checked && (DShowPlayer.currentState == PlayState.Running || DShowPlayer.currentState == PlayState.Paused))
				{
					DShowPlayer.PausePlayClip();
					break;
				}
				tbSourceLocation.Text = DataUtil.Trim(tbSourceLocation.Text);
				int selectedSourceOption = GetSelectedSourceOption();
				try
				{
					switch (selectedSourceOption)
					{
					case 1:
						Option1MediaFile = Gf.GetMediaFileName(item?.Title ?? "", item?.Title2 ?? "");
						if (Option1MediaFile == "")
						{
							SourceOption1.Text = UiText.Get(nameof(FrmMediaPlayerControl), "PlayByItemTitle");
							toolTip1.SetToolTip(SourceOption1, "");
						}
						else
						{
							SourceOption1.Text = Option1MediaFile;
							toolTip1.SetToolTip(SourceOption1, SourceOption1.Text);
						}
						DShowPlayer.newFilename = Option1MediaFile;
						break;
					case 2:
						DShowPlayer.newFilename = tbSourceLocation.Text;
						break;
					case 3:
						DShowPlayer.newFilename = "<<Capture>>";
						// The number's device by its path (a069), as the show plays it.
						var device = CaptureDevices.ForSlot(cbCaptureDevices.SelectedIndex + 1);
						(DShowPlayer.CaptureDevicePath, DShowPlayer.CaptureDeviceName) = (device.Path, device.Name);
						break;
					default:
						DShowPlayer.newFilename = "";
						break;
					}
					SetWideScreen(cbWidescreen.Checked);
					if (selectedSourceOption == 3 || DShowPlayer.newFilename != "")
					{
						DShowPlayer.OpenClip();
						LabelMediaType.Text = DShowPlayer.GetStatusText();
						LabelResolution.Text = DShowPlayer.GetVideoSize();
					}
					else
					{
						ResetMediaMessages();
					}
				}
				catch
				{
					DShowPlayer.newFilename = "";
					ResetMediaMessages();
				}
				return;
			}
			case ControlsBtn.Stopbtn:
				DShowPlayer.StopClip();
				break;
			case ControlsBtn.FFbtn:
				StorePreviousStatus();
				ApplySoundControls(ApplyMute: true);
				IncrementCurrentPosition(1.0);
				TimeIncrement = 5.0;
				TimerFast.Start();
				break;
			case ControlsBtn.FRbtn:
				ApplySoundControls(ApplyMute: true);
				StorePreviousStatus();
				IncrementCurrentPosition(-1.0);
				TimeIncrement = -5.0;
				TimerFast.Start();
				break;
			case ControlsBtn.Closebtn:
				DShowPlayer.StopClip();
				break;
			}
			Cursor = Cursors.Default;
		}

		private void ResetMediaMessages()
		{
			if (PlayerOK)
			{
				LabelMediaType.Text = DShowPlayer.GetStatusText();
				LabelResolution.Text = DShowPlayer.GetVideoSize();
			}
			else
			{
				LabelMediaType.Text = "";
				LabelResolution.Text = "";
			}
			Cursor = Cursors.Default;
		}

		private void DShowPlayer_ForeColorChanged(object sender, EventArgs e)
		{
			switch (DShowPlayer.currentState)
			{
			case PlayState.Running:
				PlayPauseBtn.Enabled = true;
				StopBtn.Enabled = true;
				PlayPauseBtn.Text = UiText.Get(nameof(FrmMediaPlayerControl), "Pause");
				LabelMediaType.Text = DShowPlayer.GetStatusText();
				LabelResolution.Text = DShowPlayer.GetVideoSize();
				Cursor = Cursors.Default;
				break;
			case PlayState.Paused:
				PlayPauseBtn.Text = UiText.Get(nameof(FrmMediaPlayerControl), "Play");
				Cursor = Cursors.Default;
				break;
			case PlayState.Stopped:
				StopBtn.Enabled = false;
				PlayPauseBtn.Text = UiText.Get(nameof(FrmMediaPlayerControl), "Play");
				Cursor = Cursors.Default;
				break;
			default:
				StopBtn.Enabled = false;
				PlayPauseBtn.Text = UiText.Get(nameof(FrmMediaPlayerControl), "Play");
				break;
			}
		}

		private void FrmMediaPlayerControl_FormClosing(object sender, FormClosingEventArgs e)
		{
			ApplyPlayControls(ControlsBtn.Closebtn);
			DShowPlayer.TidyUp();
			TimerTrack.Stop();
			TimerFast.Stop();
		}

		private void BtnOK_Click(object sender, EventArgs e)
		{
			settings.Option = GetSelectedSourceOption();
			settings.Location = DataUtil.Trim(tbSourceLocation.Text);
			settings.CaptureDeviceNumber = cbCaptureDevices.SelectedIndex + 1;
			settings.OutputMonitorName = MonitorPicker.SelectedId(cbOutputMonitor) ?? "";
			settings.Volume = TrackBarVolume.Value;
			settings.Balance = TrackBarBalance.Value;
			settings.Mute = (cbMute.Checked ? 1 : 0);
			settings.Repeat = (cbRepeat.Checked ? 1 : 0);
			settings.Widescreen = (cbWidescreen.Checked ? 1 : 0);
		}

		private int GetSelectedSourceOption()
		{
			if (SourceOption1.Checked)
			{
				return 1;
			}
			if (SourceOption2.Checked)
			{
				return 2;
			}
			if (SourceOption3.Checked)
			{
				return 3;
			}
			return 0;
		}

		private void LocationBtn_MouseUp(object sender, MouseEventArgs e)
		{
			OpenFileDialog1.Filter = gfFileHelpers.GetOpenFileDialogMediaString();
			OpenFileDialog1.InitialDirectory = Gf.Paths.MediaDir;
			OpenFileDialog1.AddExtension = true;
			tbSourceLocation.Text = DataUtil.Trim(tbSourceLocation.Text);
			OpenFileDialog1.FileName = tbSourceLocation.Text;
			bool retryFileSelection = false;
			try
			{
				if (OpenFileDialog1.ShowDialog() == DialogResult.OK)
				{
					ApplyPlayControls(ControlsBtn.Stopbtn);
					tbSourceLocation.Text = OpenFileDialog1.FileName;
					if (PlayerOK)
					{
						DShowPlayer.newFilename = tbSourceLocation.Text;
					}
					ApplySoundControls(ApplyMute: false);
				}
			}
			catch
			{
				retryFileSelection = true;
			}
			if (retryFileSelection)
			{
				try
				{
					OpenFileDialog1.FileName = "";
					if (OpenFileDialog1.ShowDialog() == DialogResult.OK)
					{
						ApplyPlayControls(ControlsBtn.Stopbtn);
						tbSourceLocation.Text = OpenFileDialog1.FileName;
						if (PlayerOK)
						{
							DShowPlayer.newFilename = tbSourceLocation.Text;
						}
						ApplySoundControls(ApplyMute: false);
					}
				}
				catch
				{
				}
			}
		}

		private void TimerFast_Tick(object sender, EventArgs e)
		{
			IncrementCurrentPosition(TimeIncrement);
		}

		private void IncrementCurrentPosition(double InIncrement)
		{
			if (PlayerOK)
			{
				DShowPlayer.SetCurrentPosition((double)DShowPlayer.GetCurrentPosition() + InIncrement);
				SetDurationSettings();
			}
		}

		private void SetDurationSettings()
		{
			if (PlayerOK && DShowPlayer.GetClipDuration() > 0)
			{
				SetDurationSettings(ResetAll: false);
			}
			else
			{
				SetDurationSettings(ResetAll: true);
			}
		}

		private void SetDurationSettings(bool ResetAll)
		{
			if (ResetAll)
			{
				if (PlayerOK && DShowPlayer.LastStatusWasMedia) // (LabelMediaType shows that status)
				{
					LabelDuration.Text = UiText.Get(nameof(FrmMediaPlayerControl), "StreamingContents");
				}
				else
				{
					LabelDuration.Text = "00:00";
				}
				LabelPosition.Text = "00:00";
				TrackBarDuration.Maximum = 0;
				TrackBarDuration.Value = 0;
			}
			else if (PlayerOK)
			{
				LabelDuration.Text = ((DShowPlayer.newFilename != "") ? DShowPlayer.GetClipDurationString() : "00:00");
				LabelPosition.Text = DShowPlayer.GetCurrentPositionString();
				TrackBarDuration.Maximum = DShowPlayer.GetClipDuration();
				TrackBarDuration.Value = ((DShowPlayer.GetCurrentPosition() > TrackBarDuration.Maximum) ? TrackBarDuration.Maximum : DShowPlayer.GetCurrentPosition());
			}
			else
			{
				LabelDuration.Text = "00:00";
				LabelPosition.Text = "00:00";
				TrackBarDuration.Maximum = 1000;
				TrackBarDuration.Value = 0;
			}
		}

		private void TimerTrack_Tick(object sender, EventArgs e)
		{
			SetDurationSettings();
		}

		private void TrackBarDuration_Scroll(object sender, EventArgs e)
		{
			if (PlayerOK)
			{
				DShowPlayer.SetCurrentPosition(TrackBarDuration.Value);
			}
		}

		private void tbSourceLocation_TextChanged(object sender, EventArgs e)
		{
			if (!InitLoad)
			{
				SourceOption2.Checked = true;
			}
		}

		private void TimerAttemptConnect_Tick(object sender, EventArgs e)
		{
		}

		private void SourceOption3_CheckedChanged(object sender, EventArgs e)
		{
			if (SourceOption3.Checked)
			{
				RestartInputDevice();
			}
		}

		private void RestartInputDevice()
		{
			ApplyPlayControls(ControlsBtn.Stopbtn);
			ApplyPlayControls(ControlsBtn.PlayPausebtn);
		}

		private void SourceOption2_CheckedChanged(object sender, EventArgs e)
		{
			if (SourceOption2.Checked)
			{
				ApplyPlayControls(ControlsBtn.Stopbtn);
			}
		}

		private void cbCaptureDevicesAndTypes_SelectedIndexChanged(object sender, EventArgs e)
		{
			if (!InitLoad && SourceOption3.Checked)
			{
				RestartInputDevice();
			}
		}
	}

/// <summary>The media settings FrmMediaPlayerControl edits: the session's defaults or one item's.</summary>
public sealed class MediaPlayerSettings
{
	public int Option;
	public string Location = "";
	public int CaptureDeviceNumber = 1;
	public string OutputMonitorName = "";
	public int Volume = 50;
	public int Balance;
	public int Mute;
	public int Repeat;
	public int Widescreen;
}
