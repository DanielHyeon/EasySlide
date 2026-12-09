using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Properties;
using Axicultus.Util;

namespace Axicultus;

	public partial class FrmSingleMonitorAlert : Form
	{

		public FrmSingleMonitorAlert()
		{
			InitializeComponent();
			UiText.ApplyTo(this);
		}

		private void FrmSingleMonitorAlert_Load(object sender, EventArgs e)
		{
			base.Height = MessageShow.Bottom + MessageShow.Top; // the scaled buttons with their margin (a fixed 24 cut them at 125%)
			base.Top = Screen.PrimaryScreen.Bounds.Height - base.Height;
			base.Left = 0;
			LoadAlertList();
			Message_Scroll.Checked = Gf.MessageAlert.Scroll;
			Message_Flash.Checked = Gf.MessageAlert.Flash;
			Message_Transparent.Checked = Gf.MessageAlert.Transparent;
			cbMessageAlert.Text = Gf.Alert.MessageDetails;
			cbMessageAlert.SelectAll();
			Parental_Scroll.Checked = Gf.ParentalAlert.Scroll;
			Parental_Flash.Checked = Gf.ParentalAlert.Flash;
			Parental_Transparent.Checked = Gf.ParentalAlert.Transparent;
			cbParentalAlert.Text = Gf.Alert.ParentalDetails;
			ParentalPrefix.Text = Gf.ParentalAlert.Heading + " ";
			Cursor.Position = MessageShow.PointToScreen(new Point(MessageShow.Width / 2, MessageShow.Height / 2)); // (on the Show button at any scale)
			Cursor.Show();
		}

		private void LoadAlertList()
		{
			Gf.LoadComboBoxFromTextFile(cbMessageAlert, Gf.Paths.AlertsFile);
			Gf.LoadComboBoxFromTextFile(cbParentalAlert, Gf.Paths.ParentalFile);
		}

		private void MessageShow_Click(object sender, EventArgs e)
		{
			Gf.Alert.MessageDetails = DataUtil.Trim(cbMessageAlert.Text);
			if (!(Gf.Alert.MessageDetails == ""))
			{
				cbMessageAlert.Text = DataUtil.Trim(cbMessageAlert.Text);
				Gf.RecordAlertHistory(cbMessageAlert, Gf.Paths.AlertsFile);
				Gf.MessageAlert.Scroll = Message_Scroll.Checked;
				Gf.MessageAlert.Flash = Message_Flash.Checked;
				Gf.MessageAlert.Transparent = Message_Transparent.Checked;
				Gf.Alert.MessageDetails = cbMessageAlert.Text;
				base.DialogResult = DialogResult.OK;
				Gf.AlertSettings(AlertType.Message);
				Close();
			}
		}

		private void ParentalShow_Click(object sender, EventArgs e)
		{
			Gf.Alert.ParentalDetails = DataUtil.Trim(cbParentalAlert.Text);
			if (!(Gf.Alert.ParentalDetails == ""))
			{
				Gf.RecordAlertHistory(cbParentalAlert, Gf.Paths.ParentalFile);
				Gf.ParentalAlert.Scroll = Parental_Scroll.Checked;
				Gf.ParentalAlert.Flash = Parental_Flash.Checked;
				Gf.ParentalAlert.Transparent = Parental_Transparent.Checked;
				Gf.Alert.ParentalDetails = cbParentalAlert.Text;
				base.DialogResult = DialogResult.OK;
				Gf.AlertSettings(AlertType.Parental);
				Close();
			}
		}

		private void BtnDismiss_Click(object sender, EventArgs e)
		{
			Gf.Alert.StopLive();
			Close();
		}

		private void BtnCancel_Click(object sender, EventArgs e)
		{
			Close();
		}

		private void FrmSingleMonitorAlert_FormClosing(object sender, FormClosingEventArgs e)
		{
			Gf.SaveOptionsData();
			Cursor.Hide();
		}

		private void btnClearHistoryMessage_Click(object sender, EventArgs e)
		{
			cbMessageAlert.Items.Clear();
			cbMessageAlert.Text = "";
			Gf.Alert.MessageDetails = "";
			Gf.SaveComboBoxToTextFile(cbMessageAlert, Gf.Paths.AlertsFile);
		}

		private void btnClearHistoryParental_Click(object sender, EventArgs e)
		{
			cbParentalAlert.Items.Clear();
			cbParentalAlert.Text = "";
			Gf.Alert.ParentalDetails = "";
			Gf.SaveComboBoxToTextFile(cbParentalAlert, Gf.Paths.ParentalFile);
		}

		private void cbMessageAlert_Enter(object sender, EventArgs e)
		{
			base.AcceptButton = MessageShow;
		}

		private void cbParentalAlert_Enter(object sender, EventArgs e)
		{
			base.AcceptButton = ParentalShow;
		}

					}
