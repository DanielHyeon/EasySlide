using System;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Axicultus.Global;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Properties;
using Axicultus.Util;

namespace Axicultus;

	public partial class FrmGenerateDoc : Form
	{
		private enum DocGenType
		{
			Index,
			TitlesRef,
			Complete
		}

		private int[] songFolderLog = [];
		private string[] FList = new string[82];


		private int[,] FolderFNum = new int[Gf.MAXSONGSFOLDERS, 2];

		private int CurrentSong;

		private int CurSlide;

		private bool ChorusDone;

		private bool BibleItem;

		private bool ShowFirstLineOnly;

		private string[] Verse = new string[160];

		private int[] ListViewVerseIndex = new int[160];

		private ParagraphLayout paragraphs;

		private string rtfLineSpacing;

		private string RTFLineandNotationsSpacing;

		private string DummyNotationSym = '\u0001'.ToString();

		private string[] ColoursList = new string[6];

		private RichTextBox RichTextBox1 = new();

		private SongSettings DocItem = new();

		private ListView SubDivideList = new();

		private int InTransposeOffset = 0;

		private readonly PraiseBookLayout layout;

		private readonly string documentName;

		private readonly string fullFileName;

		// Set when the format settings were applied, for the caller to save them with the list.
		internal bool FormatChanged { get; private set; }

		public FrmGenerateDoc(PraiseBookLayout layout, string documentName, string fullFileName)
		{
			this.layout = layout;
			this.documentName = documentName;
			this.fullFileName = fullFileName;
			InitializeComponent();
			UiText.ApplyTo(this);
		}

		private void FrmFormatPraiseBookDoc_Load(object sender, EventArgs e)
		{
			UpdateFontFields(toolStripFont0, tbFontSize0, PanelFontColour0, Gf.PraiseBookFormat.TextStyles[0]);
			UpdateFontFields(toolStripFont1, tbFontSize1, PanelFontColour1, Gf.PraiseBookFormat.TextStyles[1]);
			UpdateFontFields(toolStripFont2, tbFontSize2, PanelFontColour2, Gf.PraiseBookFormat.TextStyles[2]);
			UpdateFontFields(toolStripFont3, tbFontSize3, PanelFontColour3, Gf.PraiseBookFormat.TextStyles[3]);
			UpdateFontFields(toolStripFont4, tbFontSize4, PanelFontColour4, Gf.PraiseBookFormat.TextStyles[4]);
			UpdateFontFields(toolStripFont5, tbFontSize5, PanelFontColour5, Gf.PraiseBookFormat.TextStyles[5]);
			optWords0.Checked = Gf.PraiseBookFormat.TextStyles[0].Visible;
			optWords1.Checked = Gf.PraiseBookFormat.TextStyles[1].Visible;
			optWords2.Checked = Gf.PraiseBookFormat.TextStyles[2].Visible;
			optWords6.Checked = Gf.PraiseBookFormat.TextStyles[6].Visible;
			optWords7.Checked = Gf.PraiseBookFormat.TextStyles[7].Visible;
			optHeadings0.Checked = ((Gf.PraiseBookFormat.ShowHeadings[0] == 1) ? true : false);
			optHeadings1.Checked = ((Gf.PraiseBookFormat.ShowHeadings[1] == 1) ? true : false);
			optHeadings2.Checked = ((Gf.PraiseBookFormat.ShowHeadings[2] == 1) ? true : false);
			optHeadings3.Checked = ((Gf.PraiseBookFormat.ShowHeadings[3] == 1) ? true : false);
			if (Gf.PraiseBookFormat.ShowSection == 0)
			{
				OptShowSection0.Checked = true;
			}
			else if (Gf.PraiseBookFormat.ShowSection == 1)
			{
				OptShowSection1.Checked = true;
			}
			else if (Gf.PraiseBookFormat.ShowSection == 2)
			{
				OptShowSection2.Checked = true;
			}
			if (Gf.PraiseBookFormat.ShowColumns == 1)
			{
				OptShowColumns1.Checked = true;
			}
			else if (Gf.PraiseBookFormat.ShowColumns == 2)
			{
				OptShowColumns2.Checked = true;
			}
			if (Gf.PraiseBookFormat.LyricsPattern == 0)
			{
				OptLyricsPattern0.Checked = true;
			}
			else
			{
				OptLyricsPattern1.Checked = true;
			}
			if (Gf.PraiseBookFormat.PageSize == 1)
			{
				OptPageSize1.Checked = true;
			}
			else
			{
				OptPageSize0.Checked = true;
			}
			optPrinterSpaces.Checked = Gf.Lists.PrinterSpaces;
			optWords5.Checked = ((Gf.PraiseBookFormat.ShowNotations == 1) ? true : false);
			optShowTiming.Checked = ((Gf.PraiseBookFormat.ShowTiming == 1) ? true : false);
			optShowKey.Checked = ((Gf.PraiseBookFormat.ShowKey == 1) ? true : false);
			optShowCapo.Checked = ((Gf.PraiseBookFormat.ShowCapo == 1) ? true : false);
			optCapoZero.Checked = ((Gf.PraiseBookFormat.CapoZero == 1) ? true : false);
			tbSpacing0.Minimum = 0m;
			tbSpacing0.Maximum = 5m;
			tbSpacing0.Value = Gf.PraiseBookFormat.Spacing[0];
			tbSpacing1.Minimum = 1m;
			tbSpacing1.Maximum = 20m;
			tbSpacing1.Value = Gf.PraiseBookFormat.Spacing[1];
			optNewScreen.Checked = ((Gf.PraiseBookFormat.ShowScreenBreaks == 1) ? true : false);
			optOneSongPerPage.Checked = ((Gf.PraiseBookFormat.OneSongPerPage == 1) ? true : false);
			Mess1.Text = UiText.Format(nameof(FrmGenerateDoc), "OverwriteNote", fullFileName);
			DocItem.Initialise();
			DocItem.SplitScreens = false;
			Gf.SetListViewColumns(SubDivideList, 6);
			InitRTF();
		}

		internal readonly struct ParagraphLayout
		{
			public int TextWidth { get; }
			public string IndexIndent { get; }

			public ParagraphLayout(int columnCount)
			{
				TextWidth = columnCount == 1 ? 8900 : 4400;
				IndexIndent = FormattableString.Invariant($@"\pard\fi-400\li400\ri680\tqr\tx{TextWidth}");
			}

			public string GetIndent(int tabNumber) => tabNumber switch
			{
				0 => @"\pard\fi-400\li400",
				1 or 4 => @"\pard\fi-900\li900\tx500",
				2 => @"\pard\fi-1400\li1400\tx1000",
				3 => IndexIndent,
				5 => @"\pard\fi-500\li500\tx500",
				_ => throw new ArgumentOutOfRangeException(nameof(tabNumber))
			};
		}

		private void InitRTF()
		{
			paragraphs = new ParagraphLayout(Gf.PraiseBookFormat.ShowColumns);
			RichTextBox1.Height = 0;
			RichTextBox1.Top = 0;
		}

		private static void UpdateFontFields(ToolStrip toolbar, NumericUpDown size, Panel colour, PraiseBookTextStyle style)
		{
			((ToolStripButton)toolbar.Items[0]).Checked = style.Bold;
			((ToolStripButton)toolbar.Items[1]).Checked = style.Italic;
			((ToolStripButton)toolbar.Items[2]).Checked = style.Underline;
			size.Minimum = 4m;
			size.Maximum = 72m;
			size.Value = style.FontSize;
			colour.BackColor = style.Colour;
		}

		private static void UpdateFontInfo(ToolStrip toolbar, NumericUpDown size, Panel colour, ref PraiseBookTextStyle style)
		{
			style.Bold = ((ToolStripButton)toolbar.Items[0]).Checked;
			style.Italic = ((ToolStripButton)toolbar.Items[1]).Checked;
			style.Underline = ((ToolStripButton)toolbar.Items[2]).Checked;
			style.FontSize = (int)size.Value;
			style.Colour = colour.BackColor;
		}

		private void UpdatePBFormat()
		{
			UpdateFontInfo(toolStripFont0, tbFontSize0, PanelFontColour0, ref Gf.PraiseBookFormat.TextStyles[0]);
			UpdateFontInfo(toolStripFont1, tbFontSize1, PanelFontColour1, ref Gf.PraiseBookFormat.TextStyles[1]);
			UpdateFontInfo(toolStripFont2, tbFontSize2, PanelFontColour2, ref Gf.PraiseBookFormat.TextStyles[2]);
			UpdateFontInfo(toolStripFont3, tbFontSize3, PanelFontColour3, ref Gf.PraiseBookFormat.TextStyles[3]);
			UpdateFontInfo(toolStripFont4, tbFontSize4, PanelFontColour4, ref Gf.PraiseBookFormat.TextStyles[4]);
			UpdateFontInfo(toolStripFont5, tbFontSize5, PanelFontColour5, ref Gf.PraiseBookFormat.TextStyles[5]);
			UpdateFontInfo(toolStripFont2, tbFontSize2, PanelFontColour2, ref Gf.PraiseBookFormat.TextStyles[6]);
			UpdateFontInfo(toolStripFont2, tbFontSize2, PanelFontColour2, ref Gf.PraiseBookFormat.TextStyles[7]);
			Gf.PraiseBookFormat.TextStyles[0].Visible = optWords0.Checked;
			Gf.PraiseBookFormat.TextStyles[1].Visible = optWords1.Checked;
			Gf.PraiseBookFormat.TextStyles[2].Visible = optWords2.Checked;
			Gf.PraiseBookFormat.TextStyles[6].Visible = optWords6.Checked;
			Gf.PraiseBookFormat.TextStyles[7].Visible = optWords7.Checked;
			Gf.PraiseBookFormat.ShowHeadings[0] = (optHeadings0.Checked ? 1 : 0);
			Gf.PraiseBookFormat.ShowHeadings[1] = (optHeadings1.Checked ? 1 : 0);
			Gf.PraiseBookFormat.ShowHeadings[2] = (optHeadings2.Checked ? 1 : 0);
			Gf.PraiseBookFormat.ShowHeadings[3] = (optHeadings3.Checked ? 1 : 0);
			if (OptShowSection1.Checked)
			{
				Gf.PraiseBookFormat.ShowSection = 1;
			}
			else if (OptShowSection2.Checked)
			{
				Gf.PraiseBookFormat.ShowSection = 2;
			}
			else
			{
				Gf.PraiseBookFormat.ShowSection = 0;
			}
			Gf.PraiseBookFormat.ShowColumns = (OptShowColumns1.Checked ? 1 : 2);
			Gf.PraiseBookFormat.LyricsPattern = ((!OptLyricsPattern0.Checked) ? 1 : 0);
			Gf.PraiseBookFormat.PageSize = ((!OptPageSize0.Checked) ? 1 : 0);
			Gf.PraiseBookFormat.ShowScreenBreaks = (optNewScreen.Checked ? 1 : 0);
			Gf.PraiseBookFormat.OneSongPerPage = (optOneSongPerPage.Checked ? 1 : 0);
			Gf.PraiseBookFormat.Spacing[0] = (int)tbSpacing0.Value;
			Gf.PraiseBookFormat.Spacing[1] = (int)tbSpacing1.Value;
			Gf.Lists.PrinterSpaces = optPrinterSpaces.Checked;
			RegUtil.SaveRegValue("options", "PrinterSpaces", Gf.Lists.PrinterSpaces ? 1 : 0);
			Gf.PraiseBookFormat.ShowNotations = (optWords5.Checked ? 1 : 0);
			Gf.PraiseBookFormat.ShowTiming = (optShowTiming.Checked ? 1 : 0);
			Gf.PraiseBookFormat.ShowKey = (optShowKey.Checked ? 1 : 0);
			Gf.PraiseBookFormat.ShowCapo = (optShowCapo.Checked ? 1 : 0);
			Gf.PraiseBookFormat.CapoZero = (optCapoZero.Checked ? 1 : 0);
			FormatChanged = true;
		}

		private void PanelFontColour_Click(object sender, EventArgs e)
		{
			Panel panel = (Panel)sender;
			Color black = Color.Black;
			switch (DataUtil.ObjToInt(panel.Tag))
			{
			case 0:
				PanelFontColour0.BackColor = Gf.SelectNewColour(PanelFontColour0.BackColor);
				break;
			case 1:
				PanelFontColour1.BackColor = Gf.SelectNewColour(PanelFontColour1.BackColor);
				break;
			case 2:
				PanelFontColour2.BackColor = Gf.SelectNewColour(PanelFontColour2.BackColor);
				break;
			case 3:
				PanelFontColour3.BackColor = Gf.SelectNewColour(PanelFontColour3.BackColor);
				break;
			case 4:
				PanelFontColour4.BackColor = Gf.SelectNewColour(PanelFontColour4.BackColor);
				break;
			case 5:
				PanelFontColour5.BackColor = Gf.SelectNewColour(PanelFontColour5.BackColor);
				break;
			}
		}

		private void BtnIndexOnly_Click(object sender, EventArgs e)
		{
			BtnStartPressed(DocGenType.Index);
		}

		private void BtnTitlesRef_Click(object sender, EventArgs e)
		{
			BtnStartPressed(DocGenType.TitlesRef);
		}

		private void BtnOK_Click(object sender, EventArgs e)
		{
			BtnStartPressed(DocGenType.Complete);
		}

		private void BtnStartPressed(DocGenType GenType)
		{
			UpdatePBFormat();
			if (StartGeneration(GenType))
			{
				Gf.RunProcess(fullFileName);
			}
			Cursor = Cursors.Default;
			ProgressBar1.Value = 0;
			Mess1.Visible = true;
		}

		private void BtnSaveExit_Click(object sender, EventArgs e)
		{
			UpdatePBFormat();
			Close();
		}

		private bool StartGeneration(DocGenType GenType)
		{
			try
			{
				Cursor = Cursors.WaitCursor;
				InitRTF();
				using StreamWriter streamWriter = new(fullFileName, append: false, FileUtil.Utf8WithBom);
				try
				{
					streamWriter.AutoFlush = true;

					Mess1.Visible = false;
					ProgressBar1.Value = 0;
					ProgressBar1.Invalidate();
					Array.Resize(ref songFolderLog, Math.Max(1, Gf.DocumentSongs.Count));
					int formatOption = 0;
					int chorusScreenCount = 0;
					string songNumber = "";
					int progressPercent = 0;
					string musicKey = "";
					int capo = 0;
					rtfLineSpacing = "";
					RTFLineandNotationsSpacing = "";
					for (int i = 0; i <= Gf.PraiseBookFormat.Spacing[0]; i++)
					{
						rtfLineSpacing += Gf.RTFNewLine;
						RTFLineandNotationsSpacing += "\n";
					}
					streamWriter.Write(BuildRTFHeader());
					if (GenType is DocGenType.Complete or DocGenType.TitlesRef)
					{
						for (int i = 0; i < Gf.DocumentSongs.Count; i++)
						{
							progressPercent = (i + 1) * 100 / Gf.DocumentSongs.Count;
							ProgressBar1.Value = ((progressPercent > 100) ? 100 : progressPercent);
							Invalidate();
							CurrentSong = i + 1;
							LoadItem(DocItem);
							songFolderLog[i] = DocItem.FolderNo;
							string titleLine = "";
							if (Gf.PraiseBookFormat.TextStyles[0].Visible)
							{
								songNumber = DataUtil.ExtractOneInfo(ref Gf.DocumentSongs[CurrentSong].NumberAndInfo, '>', RemoveExtract: false, MinusOneIfBlank: false);
								titleLine = ((songNumber != "") ? songNumber : Convert.ToString(i + 1));
							}
							if (Gf.PraiseBookFormat.TextStyles[1].Visible)
							{
								titleLine = (!Gf.PraiseBookFormat.TextStyles[0].Visible ? (Gf.FormatMode(1) + DocItem.Title) : ($"{titleLine}.{Gf.FormatMode(1)} {DocItem.Title}"));
							}
							if (Gf.PraiseBookFormat.TextStyles[2].Visible || Gf.PraiseBookFormat.TextStyles[6].Visible || Gf.PraiseBookFormat.TextStyles[7].Visible)
							{
								if (Gf.PraiseBookFormat.TextStyles[1].Visible)
								{
									streamWriter.Write(AddtoRTF(titleLine, 0, 0, 4, 0, 0));
								}
								else if (Gf.PraiseBookFormat.TextStyles[0].Visible)
								{
									titleLine = $"{titleLine}.{Gf.FormatMode(2)} {DocItem.Copyright} {DocItem.Book_Reference} {DocItem.User_Reference}";
									streamWriter.Write(AddtoRTF(titleLine, 0, 0, 4, 0, 0));
								}
								if (Gf.PraiseBookFormat.TextStyles[2].Visible && (DocItem.Copyright != ""))
								{
									streamWriter.Write(AddtoRTF(DocItem.Copyright, 0, 2, 0, 0, 0));
								}
								if (Gf.PraiseBookFormat.TextStyles[6].Visible && (DocItem.Book_Reference != ""))
								{
									streamWriter.Write(AddtoRTF(DocItem.Book_Reference, 0, 2, 0, 0, 0));
								}
								if (Gf.PraiseBookFormat.TextStyles[7].Visible && (DocItem.User_Reference != ""))
								{
									streamWriter.Write(AddtoRTF(DocItem.User_Reference, 0, 2, 0, 0, 0));
								}
							}
							else if (titleLine.Length > 0)
							{
								streamWriter.Write(AddtoRTF(titleLine, 0, 0, 4, 0, 0));
							}
							capo = DocItem.Capo;
							musicKey = DocItem.MusicKey;
							InTransposeOffset = 0;
							if (Gf.PraiseBookFormat.CapoZero > 0)
							{
								if (DocItem.MusicKey != "" && capo >= 0)
								{
									musicKey = DocItem.MusicKey;
									Gf.TransposeKey(ref musicKey, Gf.IncrementChord(ref capo, 0));
								}
							}
							else
							{
								string InString = Gf.DocumentSongs[CurrentSong].NumberAndInfo;
								DataUtil.ExtractOneInfo(ref InString, '>');
								InTransposeOffset = DataUtil.StringToInt(DataUtil.ExtractOneInfo(ref InString, '>', RemoveExtract: false, MinusOneIfBlank: false), Minus1IfBlank: false);
								// Same condition and offset as the chord transposition in AddtoRTF, so the
								// printed key always matches the printed chords.
								if (InTransposeOffset > 0)
								{
									int CurPos = 0;
									Gf.TransposeKey(ref musicKey, Gf.IncrementChord(ref CurPos, InTransposeOffset));
								}
							}
							string keyLine = ((Gf.PraiseBookFormat.ShowKey != 1) ? "" : ((musicKey != "") ? ("Key: " + musicKey + " ") : "")) + (((Gf.PraiseBookFormat.ShowCapo == 1) && (Gf.PraiseBookFormat.CapoZero < 1)) ? ((capo > 0) ? ("Capo " + Convert.ToString(capo) + " ") : "") : "") + ((Gf.PraiseBookFormat.ShowTiming != 1) ? "" : ((DocItem.Timing != "") ? ("(" + DocItem.Timing + ")") : ""));
							if (keyLine != "")
							{
								streamWriter.Write(AddtoRTF(keyLine, 0, 3, 0, 0, 0));
							}
							if (GenType == DocGenType.Complete)
							{
								int chorusSlide = 0;
								for (int j = 1; j <= DocItem.TotalSlides; j++)
								{
									if (DocItem.Slide[j, 0] == 0)
									{
										chorusSlide = j;
										chorusScreenCount = 1;
									}
									if ((chorusSlide > 0) && (DocItem.Slide[j, 0] < 0))
									{
										chorusScreenCount++;
									}
								}
								int tabNum = 0;
								ChorusDone = false;
								for (int slideNo = 1; slideNo <= DocItem.TotalSlides; slideNo++)
								{
									bool isSectionStart = false;
									ShowFirstLineOnly = false;
									CurSlide = slideNo;
									string headingText = "";
									if (DocItem.Slide[CurSlide, 0] == 0)
									{
										if (Gf.PraiseBookFormat.ShowHeadings[1] > 0)
										{
											tabNum = 2;
											if (!ChorusDone)
											{
												headingText = Gf.Folders[DocItem.FolderNo].LyricsHeading[1];
												ChorusDone = true;
											}
											else
											{
												ShowFirstLineOnly = true;
											}
										}
										else if (Gf.PraiseBookFormat.ShowHeadings[0] > 0)
										{
											tabNum = ((!((Gf.PraiseBookFormat.ShowHeadings[0] > 0) && DocItem.VersePresent[2])) ? 1 : 2);
											if (!ChorusDone)
											{
												ChorusDone = true;
											}
											else
											{
												ShowFirstLineOnly = true;
											}
										}
										else
										{
											tabNum = 1;
											if (!ChorusDone)
											{
												ChorusDone = true;
											}
											else
											{
												ShowFirstLineOnly = true;
											}
										}
										formatOption = 4;
										isSectionStart = true;
									}
									else if (DocItem.Slide[CurSlide, 0] == 102)
									{
										if (Gf.PraiseBookFormat.ShowHeadings[1] <= 0)
										{
											tabNum = ((Gf.PraiseBookFormat.ShowHeadings[0] <= 0) ? 1 : ((!((Gf.PraiseBookFormat.ShowHeadings[0] > 0) && DocItem.VersePresent[2])) ? 1 : 2));
										}
										else
										{
											tabNum = 2;
											headingText = Gf.Folders[DocItem.FolderNo].LyricsHeading[1] + ((Gf.Folders[DocItem.FolderNo].LyricsHeading[1] != "") ? " (2)" : "");
										}
										formatOption = 4;
										isSectionStart = true;
									}
									else if (DocItem.Slide[CurSlide, 0] == 111)
									{
										if (Gf.PraiseBookFormat.ShowHeadings[3] <= 0)
										{
											tabNum = ((Gf.PraiseBookFormat.ShowHeadings[0] <= 0) ? 1 : ((!((Gf.PraiseBookFormat.ShowHeadings[0] > 0) && DocItem.VersePresent[2])) ? 1 : 2));
										}
										else
										{
											tabNum = 2;
											headingText = Gf.Folders[DocItem.FolderNo].LyricsHeading[0];
										}
										formatOption = 4;
										isSectionStart = true;
									}
									else if (DocItem.Slide[CurSlide, 0] == 112)
									{
										if (Gf.PraiseBookFormat.ShowHeadings[3] <= 0)
										{
											tabNum = ((Gf.PraiseBookFormat.ShowHeadings[0] <= 0) ? 1 : ((!((Gf.PraiseBookFormat.ShowHeadings[0] > 0) && DocItem.VersePresent[2])) ? 1 : 2));
										}
										else
										{
											tabNum = 2;
											headingText = Gf.Folders[DocItem.FolderNo].LyricsHeading[0] + ((Gf.Folders[DocItem.FolderNo].LyricsHeading[0] != "") ? " (2)" : "");
										}
										formatOption = 4;
										isSectionStart = true;
									}
									else if (DocItem.Slide[CurSlide, 0] == 100)
									{
										if (Gf.PraiseBookFormat.ShowHeadings[2] <= 0)
										{
											tabNum = ((Gf.PraiseBookFormat.ShowHeadings[0] <= 0) ? 1 : ((!((Gf.PraiseBookFormat.ShowHeadings[0] > 0) && DocItem.VersePresent[2])) ? 1 : 2));
										}
										else
										{
											headingText = Gf.Folders[DocItem.FolderNo].LyricsHeading[2];
											tabNum = 2;
										}
										formatOption = 4;
										isSectionStart = true;
									}
									else if (DocItem.Slide[CurSlide, 0] == 103)
									{
										if (Gf.PraiseBookFormat.ShowHeadings[2] <= 0)
										{
											tabNum = ((Gf.PraiseBookFormat.ShowHeadings[0] <= 0) ? 1 : ((!((Gf.PraiseBookFormat.ShowHeadings[0] > 0) && DocItem.VersePresent[2])) ? 1 : 2));
										}
										else
										{
											headingText = Gf.Folders[DocItem.FolderNo].LyricsHeading[2] + ((Gf.Folders[DocItem.FolderNo].LyricsHeading[2] != "") ? " (2)" : "");
											tabNum = 2;
										}
										formatOption = 4;
										isSectionStart = true;
									}
									else if (DocItem.Slide[CurSlide, 0] > 0)
									{
										if ((Gf.PraiseBookFormat.ShowHeadings[0] > 0) && DocItem.VersePresent[2])
										{
											if (DocItem.Slide[CurSlide, 0] != 101)
											{
												headingText = Gf.VerseTitle[DocItem.Slide[CurSlide, 0]];
											}
											tabNum = 1;
										}
										else
										{
											tabNum = 0;
										}
										formatOption = 3;
										isSectionStart = true;
									}
									if (isSectionStart)
									{
										if (headingText.Length > 0)
										{
											headingText += "\t";
										}
										if (!ShowFirstLineOnly)
										{
											streamWriter.Write(AddtoRTF("", 0, formatOption, 0, 0, 0));
										}
									}
									else if (Gf.PraiseBookFormat.ShowScreenBreaks > 0)
									{
										streamWriter.Write(AddtoRTF("", 0, formatOption, 0, 0, Gf.PraiseBookFormat.Spacing[0]));
									}
									if (Gf.PraiseBookFormat.ShowSection == 0)
									{
										if (DocItem.Slide[CurSlide, 2] >= 0)
										{
											streamWriter.Write(AddtoRTF(headingText, 0, formatOption, tabNum, headingText.Length, Gf.PraiseBookFormat.Spacing[0], DocItem.Slide[CurSlide, 1], DocItem.Slide[CurSlide, 2]));
										}
									}
									else if (Gf.PraiseBookFormat.ShowSection == 1)
									{
										if (DocItem.Slide[CurSlide, 4] >= 0)
										{
											streamWriter.Write(AddtoRTF(headingText, 0, formatOption, tabNum, headingText.Length, Gf.PraiseBookFormat.Spacing[0], DocItem.Slide[CurSlide, 3], DocItem.Slide[CurSlide, 4]));
										}
									}
									else if (Gf.PraiseBookFormat.ShowSection == 2)
									{
										bool region1Written = false;
										if (DocItem.Slide[CurSlide, 2] >= 0)
										{
											streamWriter.Write(AddtoRTF(headingText, 0, formatOption, tabNum, headingText.Length, Gf.PraiseBookFormat.Spacing[0], DocItem.Slide[CurSlide, 1], DocItem.Slide[CurSlide, 2]));
											region1Written = true;
										}
										if (DocItem.Slide[CurSlide, 4] >= 0)
										{
											streamWriter.Write(AddtoRTF((!region1Written) ? headingText : "", 1, formatOption, tabNum, (!region1Written) ? headingText.Length : 0, Gf.PraiseBookFormat.Spacing[0], DocItem.Slide[CurSlide, 3], DocItem.Slide[CurSlide, 4]));
										}
									}
									if (ShowFirstLineOnly)
									{
										slideNo += chorusScreenCount - 1;
									}
								}
							}
							streamWriter.Write(AddtoRTF("", 0, formatOption, 0, 0, Gf.PraiseBookFormat.Spacing[1] - 1));
							if (Gf.PraiseBookFormat.OneSongPerPage > 0)
							{
								streamWriter.Write("\\page ");
							}
						}
					}
					if (layout == PraiseBookLayout.PraiseBook)
					{
						if (Gf.PraiseBookFormat.OneSongPerPage < 1 && GenType == DocGenType.Complete)
						{
							streamWriter.Write("\\page ");
						}
					}
					else if (GenType == DocGenType.Complete)
					{
						streamWriter.Write(AddtoRTF("", 0, 3, 0, 0, 0));
						streamWriter.Write(AddtoRTF("", 0, 3, 0, 0, 0));
					}
					if (GenType is DocGenType.Complete or DocGenType.Index)
					{
						DocItem.FolderNo = songFolderLog[0];
						streamWriter.Write(AddtoRTF("INDEX", 0, 0, 4, 0, 0));
						streamWriter.Write(AddtoRTF(paragraphs.IndexIndent + "\\tab", 0, 3, 0, 0, 0));
						if (DataUtil.Left(Gf.DocumentSongs[1].IndexGroup, 1) != " ")
						{
							streamWriter.Write(AddtoRTF(Convert.ToString(Convert.ToInt32(Gf.DocumentSongs[1].IndexGroup)) + paragraphs.IndexIndent + "\\tab", 0, 3, 0, 0, 0));
						}
						string inString = ((Gf.DocumentSongs[1].Title.Length < 4) ? (Gf.DocumentSongs[1].Title + " ") : Gf.DocumentSongs[1].Title) + paragraphs.IndexIndent + "\\tab " + ((DataUtil.ExtractOneInfo(ref Gf.DocumentSongs[1].NumberAndInfo, '>', RemoveExtract: false, MinusOneIfBlank: false) == "") ? "1" : DataUtil.ExtractOneInfo(ref Gf.DocumentSongs[1].NumberAndInfo, '>', RemoveExtract: false, MinusOneIfBlank: false));
						streamWriter.Write(AddtoRTF(inString, 0, 3, 0, 0, 0));
						for (int i = 2; i <= Gf.DocumentSongs.Count; i++)
						{
							if (DataUtil.ExtractOneInfo(ref Gf.DocumentSongs[i].NumberAndInfo, '>', RemoveExtract: false, MinusOneIfBlank: false) == "" && Gf.DocumentSongs[i].IndexGroup != Gf.DocumentSongs[i - 1].IndexGroup)
							{
								if (DataUtil.Left(Gf.DocumentSongs[i].IndexGroup, 1) == " ")
								{
									streamWriter.Write(AddtoRTF(paragraphs.IndexIndent + "\\tab", 0, 3, 0, 0, 0));
								}
								else if (Convert.ToInt32(Gf.DocumentSongs[i].IndexGroup) < 17)
								{
									streamWriter.Write(AddtoRTF(paragraphs.IndexIndent + "\\tab", 0, 3, 0, 0, 0));
									streamWriter.Write(AddtoRTF(Convert.ToString(Convert.ToInt32(Gf.DocumentSongs[i].IndexGroup)) + ((Convert.ToInt32(Gf.DocumentSongs[i].IndexGroup) == 16) ? "+" : "") + paragraphs.IndexIndent + "\\tab", 0, 3, 0, 0, 0));
								}
							}
							DocItem.FolderNo = songFolderLog[i - 1];
							inString = ((Gf.DocumentSongs[i].Title.Length < 4) ? (Gf.DocumentSongs[i].Title + " ") : Gf.DocumentSongs[i].Title) + paragraphs.IndexIndent + "\\tab " + ((DataUtil.ExtractOneInfo(ref Gf.DocumentSongs[i].NumberAndInfo, '>', RemoveExtract: false, MinusOneIfBlank: false) == "") ? i.ToString() : DataUtil.ExtractOneInfo(ref Gf.DocumentSongs[i].NumberAndInfo, '>', RemoveExtract: false, MinusOneIfBlank: false));
							streamWriter.Write(AddtoRTF(inString, 0, 3, 0, 0, 0));
						}
					}
					ProgressBar1.Value = 100;
					streamWriter.Write("}");
					//streamWriter.Flush();
					//streamWriter.Close();
					return true;
				}
				catch
				{
					//streamWriter?.Flush();
					//streamWriter?.Close();
					MessageBox.Show(UiText.Format(nameof(FrmGenerateDoc), "GenerateFailed", fullFileName));
					return false;
				}
			}
			catch
			{
				MessageBox.Show(UiText.Format(nameof(FrmGenerateDoc), "GenerateFailed", fullFileName));
				return false;
			}
		}

		private string BuildRTFHeader()
		{
			string pageSize = OptPageSize0.Checked ? "\\pgwsxn11906\\pghsxn16838" : "\\pgwsxn12240\\pghsxn15840";
			string rtfStart = "{\\rtf1\\ansi" + pageSize + "\\ansicpg1252\\deff0\\deflang1033{\\fonttbl{\\f0\\fnil\\fcharset0 Microsoft Sans Serif;}";
			string fontTable = "";
			string colourTable = "{\\colortbl ;";
			string viewSettings = "\\viewkind1\\uc1\\pard\\f0\\fs17 ";
			for (int i = 1; i <= 81; i++)
			{
				FList[i] = "";
			}
			FList[0] = Gf.Folders[1].FontName[0];
			RichTextBox1.Text = "";
			int fontCount = 1;
			for (int i = 1; i < Gf.MAXSONGSFOLDERS; i++)
			{
				for (int j = 0; j <= 1; j++)
				{
					RichTextBox1.Focus();
					RichTextBox1.SelectionStart = RichTextBox1.Text.Length;
					RichTextBox1.SelectedText = ">";
					RichTextBox1.SelectionFont = new Font(Gf.Folders[i].FontName[j], 11f, FontStyle.Regular);
					bool fontFound = false;
					for (int k = 1; k <= fontCount; k++)
					{
						if (FList[k] == Gf.Folders[i].FontName[j])
						{
							fontFound = true;
							FolderFNum[i, j] = k;
						}
					}
					if (!fontFound)
					{
						fontCount++;
						FList[fontCount] = Gf.Folders[i].FontName[j];
						FolderFNum[i, j] = fontCount;
						fontTable = fontTable + "{\\f" + Convert.ToString(fontCount) + "\\fnil " + Gf.Folders[i].FontName[j] + ";}";
					}
				}
			}
			fontTable += "}";
			for (int l = 0; l < 6; l++)
			{
				colourTable = colourTable + "\\red" + Gf.PraiseBookFormat.TextStyles[l].Colour.R;
				colourTable = colourTable + "\\green" + Gf.PraiseBookFormat.TextStyles[l].Colour.G;
				colourTable = colourTable + "\\blue" + Gf.PraiseBookFormat.TextStyles[l].Colour.B + ";";
			}
			colourTable += "}";
			string header = rtfStart + fontTable + colourTable + viewSettings;
			string footer = "{\\footer\\fs16\\sectd\\footery400\\pard\\qr {\\i " + documentName + "\\par Document Generated by Axicultuss}{\\par }}";
			if (Gf.PraiseBookFormat.ShowColumns == 1)
			{
				return header + footer + "\\margr900\\margl1300\\margt900\\margb1000";
			}
			return header + footer + "\\margr900\\margl1300\\margt900\\margb1000\\cols2\\colno1\\colw4500\\colsr750\\colno2\\colw4500";
		}

		private string AddtoRTF(string InString, int Section, int FormatOption, int TabNum, int HeadingText, int PreLineSpacing)
		{
			return AddtoRTF(InString, Section, FormatOption, TabNum, HeadingText, PreLineSpacing, -1);
		}

		private string AddtoRTF(string InString, int Section, int FormatOption, int TabNum, int HeadingText, int PreLineSpacing, int StartLoc)
		{
			return AddtoRTF(InString, Section, FormatOption, TabNum, HeadingText, PreLineSpacing, StartLoc, -1);
		}

		private string AddtoRTF(string InString, int Section, int FormatOption, int TabNum, int HeadingText, int PreLineSpacing, int StartLoc, int EndLoc)
		{
			int folderNo = DocItem.FolderNo;
			if (BibleItem && Section == 1)
			{
				folderNo = 0;
				Section = 0;
			}
			string tabPrefix = "";
			string rtfPrefix = "";
			string notations = "";
			string lyricLine = "";
			string lineSuffix = "";
			if (InString == null)
			{
				InString = "";
			}
			if (TabNum is > 0 and < 4)
			{
				tabPrefix = Gf.RTFTab;
			}
			else if (TabNum == 5)
			{
				tabPrefix = Gf.RTFTab;
			}
			FontStyle fontStyle = FontStyle.Regular;
			if (Gf.PraiseBookFormat.TextStyles[FormatOption].Bold)
			{
				fontStyle |= FontStyle.Bold;
			}
			if (Gf.PraiseBookFormat.TextStyles[FormatOption].Italic)
			{
				fontStyle |= FontStyle.Italic;
			}
			if (Gf.PraiseBookFormat.TextStyles[FormatOption].Underline)
			{
				fontStyle |= FontStyle.Underline;
			}
			int notationsFontSize = Gf.PraiseBookFormat.TextStyles[5].FontSize;
			FontStyle style = fontStyle | FontStyle.Italic;
			using Font mainFont = new(FList[FolderFNum[folderNo, Section]], Gf.PraiseBookFormat.TextStyles[FormatOption].FontSize, fontStyle);
			using Font notationsFont = new(FList[FolderFNum[folderNo, Section]], notationsFontSize, style);
			rtfPrefix = "\\f" + Convert.ToString(FolderFNum[folderNo, Section]);
			string notationsFormat = "\\fs" + Convert.ToString(notationsFontSize * 2) + Gf.FormatMode(5);
			bool underlineNotations = Gf.FormatMode(5).Contains("\\ul ", StringComparison.CurrentCulture);
			int transposeTo = 0;
			if (DocItem.Capo > 0)
			{
				transposeTo = Gf.IncrementChord(ref DocItem.Capo, 0);
			}
			if (PreLineSpacing > 0)
			{
				for (int i = 1; i <= PreLineSpacing; i++)
				{
					rtfPrefix += Gf.RTFNewLine;
				}
			}
			if (HeadingText == 0)
			{
				rtfPrefix += tabPrefix;
			}
			string lineFormat = paragraphs.GetIndent(TabNum) + Gf.FormatMode(FormatOption);
			notations = "";
			string notationLine = "";
			if (StartLoc >= 0 && EndLoc >= 0)
			{
				var lyrics = new System.Text.StringBuilder(InString);
				if (ShowFirstLineOnly)
				{
					EndLoc = StartLoc;
				}
				bool hasNotations = false;
				for (int j = StartLoc; j <= EndLoc; j++)
				{
					if (DocItem.LyricsAndNotationsList.Items[j].SubItems[3].Text != "")
					{
						hasNotations = true;
						j = EndLoc;
					}
				}
				for (int j = StartLoc; j <= EndLoc; j++)
				{
					lyricLine = DocItem.LyricsAndNotationsList.Items[j].SubItems[2].Text + (ShowFirstLineOnly ? " ..." : "");
					Gf.SubstituteDashes(ref lyricLine, Gf.PraiseBookFormat.ShowNotations);
					if (Gf.PraiseBookFormat.ShowNotations == 1)
					{
						notations = DocItem.LyricsAndNotationsList.Items[j].SubItems[3].Text;
						if (hasNotations && !ShowFirstLineOnly)
						{
							if (Gf.PraiseBookFormat.CapoZero == 1)
							{
								notations = Gf.TransposeOneNotationString(notations, transposeTo, -1);
							}
							else if (InTransposeOffset > 0)
							{
								notations = Gf.TransposeOneNotationString(notations, InTransposeOffset, -1);
							}
							Gf.SubDivideTextAndNotations(lyricLine, notations, mainFont, notationsFont, SubDivideList, paragraphs.TextWidth - 400 - 200);
							lyrics.Append(Gf.FormatMode(FormatOption));
							for (int k = 0; k < SubDivideList.Items.Count; k++)
							{
								notationLine = SubDivideList.Items[k].SubItems[1].Text;
								if (underlineNotations)
								{
									var underlinedLine = new System.Text.StringBuilder(notationLine.Length);
									for (int l = 0; l < notationLine.Length; l++)
									{
										if (notationLine[l] == ' ')
										{
											if (l < 1 || notationLine[l - 1] != ' ')
											{
												underlinedLine.Append("\\ulnone ");
											}
										}
										else if (l > 0 && notationLine[l - 1] == ' ')
										{
											underlinedLine.Append("\\ul ");
										}
										underlinedLine.Append(notationLine[l]);
									}
									notationLine = underlinedLine.ToString();
								}
								lyrics.Append(notationsFormat).Append(notationLine).Append('\n').Append(DummyNotationSym)
                                    .Append(Gf.FormatMode(FormatOption)).Append(SubDivideList.Items[k].SubItems[0].Text).Append(lineSuffix).Append('\n');
							}
							if (lyrics.Length > 0 && lyrics[^1] == '\n')
							{
								lyrics.Length--;
							}
							lyrics.Append(lineSuffix).Append('\n');
						}
						else
						{
							lyrics.Append(Gf.FormatMode(FormatOption)).Append(lyricLine).Append(lineSuffix).Append('\n');
						}
					}
					else
					{
						if (notations.Length > 0) lyrics.Append(notations).Append('\n');
                        lyrics.Append(Gf.FormatMode(FormatOption)).Append(lyricLine).Append(lineSuffix).Append('\n');
					}
				}
				InString = DataUtil.TrimEnd(lyrics.ToString()).Replace("\n", "\r\n");
			}
            string text = DataUtil.UnicodeToAscii_RTF(InString);
            var body = new System.Text.StringBuilder(rtfPrefix).Append(lineFormat);
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch == '\r')
                {
                    body.Append("\r\n");
                    if (ShowFirstLineOnly) { body.Append(lineFormat); break; }
                    bool hasNext = i + 1 < text.Length;
                    bool notation = i + 2 < text.Length && text[i + 2] == DummyNotationSym[0];
                    body.Append(notation ? Gf.RTFNewLine : rtfLineSpacing);
                    if (hasNext) body.Append(tabPrefix);
                    body.Append(lineFormat);
                }
                else if (ch != '\n' && ch != DummyNotationSym[0]) body.Append(ch);
            }
            return body.Append("\r\n").Append(Gf.RTFNewLine).ToString();
		}

		private void LoadItem(SongSettings InItem)
		{
			BibleItem = LoadItem(InItem, Gf.DocumentSongs[CurrentSong]);
		}

		/// <summary>Loads one row of the document into InItem; true for a Bible passage.</summary>
		internal static bool LoadItem(SongSettings InItem, DocumentItem row)
		{
			string itemType = row.Type;
			string inIDString = row.IdString;
			bool bibleItem = false;
			Gf.InitialiseIndividualData(InItem);
			// a067: a row typed in Axicultus (WPF) with no file prints the text of its own list entry (gfFileHelpers.TypedText).
			InItem.ListEntryText = row.Text;
			if (row.Text != null) InItem.Source = ItemSource.WorshipList;
			if (itemType == "P")
			{
				InItem.Type = itemType;
				InItem.Title = Gf.RTFCheck(row.Title);
				InItem.CompleteLyrics = "(Powerpoint File)";
			}
			else if (itemType == "D")
			{
				Gf.LoadIndividualData(InItem, inIDString, "", 0);
			}
			else if (itemType == "B")
			{
				string InTitle = row.Title;
				bibleItem = true;
				Gf.LoadIndividualData(InItem, inIDString, "", 0, ref InTitle);
				InItem.CompleteLyrics = InItem.CompleteLyrics.Replace('\u0098'.ToString(), " ");
			}
			else if (itemType == "T")
			{
				string InTitle = row.Title;
				Gf.LoadIndividualData(InItem, inIDString, "", 0, ref InTitle);
			}
			else if (itemType == "I")
			{
				string InTitle = row.Title;
				Gf.LoadIndividualData(InItem, inIDString, "", 0, ref InTitle);
				InItem.Title = InTitle;
			}
			else if (itemType == "W")
			{
				string InTitle = row.Title;
				Gf.LoadIndividualData(InItem, inIDString, "", 0, ref InTitle);
			}
			InItem.Title = Gf.RTFCheck(InItem.Title);
			InItem.Title2 = Gf.RTFCheck(InItem.Title);
			InItem.CompleteLyrics = Gf.RTFCheck(InItem.CompleteLyrics);
			InItem.Copyright = Gf.RTFCheck(InItem.Writer + (((InItem.Writer != "") && (InItem.Copyright != "")) ? "; " : "") + InItem.Copyright);
			InItem.Copyright = InItem.Copyright + ((InItem.Copyright == "") ? "" : " ") + InItem.Show_LicAdminInfo1 + ((InItem.Show_LicAdminInfo1 == "") ? "" : " ") + InItem.Show_LicAdminInfo2;
			Gf.FormatDisplayLyrics(InItem, PrepareSlides: true, (Gf.PraiseBookFormat.LyricsPattern > 0) ? true : false);
			return bibleItem;
		}

}
