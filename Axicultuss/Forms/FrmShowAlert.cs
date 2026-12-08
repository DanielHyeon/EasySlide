using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Properties;
using Axicultus.Util;

namespace Axicultus;

	public partial class FrmShowAlert : Form
	{
		public delegate void Message(int MsgCode, string MsgString);

		private string FormRegLeft = "ShowAlertLeft";

		private string FormRegTop = "ShowAlertTop";

		public event Message OnMessage;

		public FrmShowAlert()
		{
			InitializeComponent();
			UiText.ApplyTo(this);
		}

		private void FrmShowAlert_Load(object sender, EventArgs e)
		{
			int windowLeft = RegUtil.GetRegValue("settings", FormRegLeft, 50);
			int windowTop = RegUtil.GetRegValue("settings", FormRegTop, 100);
			if (windowLeft < 0)
			{
				windowLeft = 0;
			}
			else if (windowLeft > Screen.PrimaryScreen.Bounds.Width - base.Width)
			{
				windowLeft = Screen.PrimaryScreen.Bounds.Width - base.Width;
			}
			if (windowTop < 0)
			{
				windowTop = 0;
			}
			else if (windowTop > Screen.PrimaryScreen.Bounds.Height - base.Height)
			{
				windowTop = Screen.PrimaryScreen.Bounds.Height - base.Height;
			}
			base.Top = windowTop;
			base.Left = windowLeft;
			LoadAlertList();
			cbParentalAlert.Text = Gf.Alert.ParentalDetails;
			Parental_Flash.Checked = Gf.ParentalAlert.Flash;
			Parental_Scroll.Checked = Gf.ParentalAlert.Scroll;
			Parental_Transparent.Checked = Gf.ParentalAlert.Transparent;
			ParentalPrefix.Text = Gf.ParentalAlert.Heading + " ";
			cbMessageAlert.Text = Gf.Alert.MessageDetails;
			Message_Flash.Checked = Gf.MessageAlert.Flash;
			Message_Scroll.Checked = Gf.MessageAlert.Scroll;
			Message_Transparent.Checked = Gf.MessageAlert.Transparent;
			tbLyricsAlert.Text = Gf.Alert.LyricsDetails;
			TimerRestoreWindow.Start();
		}

		private void BtnStop_Click(object sender, EventArgs e)
		{
			Gf.Alert.StopLive();
		}

		private void BtnCancel_Click(object sender, EventArgs e)
		{
			Close();
		}

		private void LoadAlertList()
		{
			Gf.LoadComboBoxFromTextFile(ref cbMessageAlert, Gf.Paths.AlertsFile);
			Gf.LoadComboBoxFromTextFile(ref cbParentalAlert, Gf.Paths.ParentalFile);
		}

		private void ParentalShow_Click(object sender, EventArgs e)
		{
			Gf.Alert.ParentalDetails = DataUtil.Trim(cbParentalAlert.Text);
			if (!(Gf.Alert.ParentalDetails == ""))
			{
				Gf.RecordAlertHistory(cbParentalAlert, Gf.Paths.ParentalFile);
				this.OnMessage(1, "");
			}
		}

		private void MessageShow_Click(object sender, EventArgs e)
		{
			Gf.Alert.MessageDetails = DataUtil.Trim(cbMessageAlert.Text);
			if (!(Gf.Alert.MessageDetails == ""))
			{
				cbMessageAlert.Text = DataUtil.Trim(cbMessageAlert.Text);
				Gf.RecordAlertHistory(cbMessageAlert, Gf.Paths.AlertsFile);
				this.OnMessage(0, "");
			}
		}

		private void FrmShowAlert_FormClosing(object sender, FormClosingEventArgs e)
		{
			SaveFormLocation();
			Gf.SaveOptionsData();
			TimerRestoreWindow.Stop();
		}

		private void SaveFormLocation()
		{
			RegUtil.SaveRegValue("settings", FormRegLeft, base.Left);
			RegUtil.SaveRegValue("settings", FormRegTop, base.Top);
		}

		private void TimerRestoreWindow_Tick(object sender, EventArgs e)
		{
			if (Gf.Alert.RestoreWindow)
			{
				Gf.Alert.RestoreWindow = false;
				if (base.WindowState == FormWindowState.Minimized)
				{
					base.WindowState = FormWindowState.Normal;
				}
				else
				{
					Focus();
				}
				base.TopMost = true;
				base.TopMost = false;
			}
		}

		private void ScrollFlashOption_Click(object sender, EventArgs e)
		{
			Gf.ParentalAlert.Scroll = Parental_Scroll.Checked;
			Gf.ParentalAlert.Flash = Parental_Flash.Checked;
			Gf.ParentalAlert.Transparent = Parental_Transparent.Checked;
			Gf.MessageAlert.Scroll = Message_Scroll.Checked;
			Gf.MessageAlert.Flash = Message_Flash.Checked;
			Gf.MessageAlert.Transparent = Message_Transparent.Checked;
		}

		private void btnClearHistoryMessage_Click(object sender, EventArgs e)
		{
			cbMessageAlert.Items.Clear();
			cbMessageAlert.Text = "";
			Gf.Alert.MessageDetails = "";
			Gf.SaveComboBoxToTextFile(ref cbMessageAlert, Gf.Paths.AlertsFile);
		}

		private void btnClearHistoryParental_Click(object sender, EventArgs e)
		{
			cbParentalAlert.Items.Clear();
			cbParentalAlert.Text = "";
			Gf.Alert.ParentalDetails = "";
			Gf.SaveComboBoxToTextFile(ref cbParentalAlert, Gf.Paths.ParentalFile);
		}

		private void cbParentalAlert_Enter(object sender, EventArgs e)
		{
			base.AcceptButton = ParentalShow;
		}

		private void cbMessageAlert_Enter(object sender, EventArgs e)
		{
			base.AcceptButton = MessageShow;
		}

		private void tbLyricsAlert_Enter(object sender, EventArgs e)
		{
			base.AcceptButton = LyricsShow;
		}

		private void LyricsShow_Click(object sender, EventArgs e)
		{
			Gf.Alert.LyricsDetails = DataUtil.Trim(tbLyricsAlert.Text);
			if (!(Gf.Alert.LyricsDetails == ""))
			{
				tbLyricsAlert.Text = DataUtil.Trim(tbLyricsAlert.Text);
				this.OnMessage(2, "");
			}
		}

		private void btnClearLyrics_Click(object sender, EventArgs e)
		{
			tbLyricsAlert.Text = "";
			Gf.Alert.LyricsDetails = "";
			this.OnMessage(2, "");
		}
	}
