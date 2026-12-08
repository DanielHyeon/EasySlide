using System;
using System.ComponentModel;
using System.Windows.Forms;
using Axicultus.Localization;
using Axicultus.Util;

namespace Axicultus;

	public partial class FrmPopupText : Form
	{

		private readonly int maxLength;

		/// <summary>The text: the one given, or after OK the one typed.</summary>
		internal string Value { get; private set; }

		public FrmPopupText(string text, int maxLength)
		{
			Value = text;
			this.maxLength = maxLength;
			InitializeComponent();
			UiText.ApplyTo(this);
		}

		private void FrmPopup_Load(object sender, EventArgs e)
		{
			tbData.MaxLength = maxLength;
			tbData.Text = DataUtil.Left(Value, maxLength);
		}

		private void FrmPopup_FormClosed(object sender, FormClosedEventArgs e)
		{
		}

		private void BtnOK_Click(object sender, EventArgs e)
		{
			Value = tbData.Text;
			Close();
		}

		private void BtnCancel_Click(object sender, EventArgs e)
		{
			Close();
		}

					}
