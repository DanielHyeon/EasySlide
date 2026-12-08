using System;
using System.ComponentModel;
using System.Windows.Forms;
using Axicultus.Localization;

namespace Axicultus;

	public partial class FrmEditNotes : Form
	{

		private readonly string heading;

		/// <summary>The notes: the ones given, or after OK the ones typed.</summary>
		internal string Notes { get; private set; }

		public FrmEditNotes(string heading, string notes)
		{
			this.heading = heading;
			Notes = notes;
			InitializeComponent();
			UiText.ApplyTo(this);
		}

		private void FrmEditNotes_Load(object sender, EventArgs e)
		{
			Text = heading;
			tbData.Text = Notes;
			if (tbData.Text != "")
			{
				tbData.SelectionStart = 0;
				tbData.SelectionLength = 0;
			}
		}

		private void BtnOK_Click(object sender, EventArgs e)
		{
			Notes = tbData.Text;
		}
	}
