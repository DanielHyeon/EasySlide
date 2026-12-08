using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

internal unsafe partial class Gf
{

		public static int FormatImageContainers(ref ImageCanvas[] InCanvas, int MaxCanvas, int InImagesCount, int w, int h, int LeftOffset, int TopOffset)
		{
			int result = 0;
			for (int i = 0; i < MaxCanvas; i++)
			{
				InCanvas[i].PosWidth = w;
				InCanvas[i].PosHeight = h;
				InCanvas[i].PosLeft = (w + IMAGE_SPACING) * (i % ThumbImagesPerRow) + LeftOffset;
				InCanvas[i].PosTop = TopOffset + (h + IMAGE_SPACING) * (i / ThumbImagesPerRow);
				if (i < InImagesCount)
				{
					InCanvas[i].Visible = true;
					result = i + 1;
				}
				else
				{
					InCanvas[i].Visible = false;
				}
			}
			return result;
		}

		public static void CalcImageToFit(float InImageRatio, int InContainerWidth, int InContainerHeight, ref int NewImageWidth, ref int NewImageHeight, bool ComputeStoredImage, ref int StoredImageWidth, ref int StoredImageHeight)
		{
			float containerAspectRatio = (float)InContainerWidth / (float)InContainerHeight;
			if (containerAspectRatio < InImageRatio)
			{
				NewImageWidth = InContainerWidth;
				NewImageHeight = (int)((float)NewImageWidth / InImageRatio);
				if (ComputeStoredImage)
				{
					StoredImageWidth = THUMBNAIL_WIDTH;
					StoredImageHeight = (int)((float)StoredImageWidth / InImageRatio);
				}
			}
			else
			{
				NewImageHeight = InContainerHeight;
				NewImageWidth = (int)((float)NewImageHeight * InImageRatio);
				if (ComputeStoredImage)
				{
					StoredImageHeight = THUMBNAIL_HEIGHT;
					StoredImageWidth = (int)((float)StoredImageHeight * InImageRatio);
				}
			}
		}

		public static string dumpImageToFile(byte[] img, string InFileName)
		{
			try
			{
				string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(InFileName);
				string extension = Path.GetExtension(InFileName);
				string tempImagePath = AxicultusTempDir + fileNameWithoutExtension + GetUniqueID() + extension;
				using FileStream fileStream = new(tempImagePath, FileMode.OpenOrCreate, FileAccess.Write);
				fileStream.Write(img, 0, img.Length);
				return tempImagePath;
			}
			catch (Exception ex)
			{
				Debug.WriteLine($"dumpImageToFile error: {ex.Message}");
				return "";
			}
		}

		private static readonly HashSet<string> SupportedImageExtensions =
        [
with(StringComparer.OrdinalIgnoreCase), 			".bmp", ".jpg", ".jpeg", ".ico", ".gif"
		];

		public static bool SupportedImageFormat(string InFileName)
		{
			string extension = Path.GetExtension(InFileName);
			return SupportedImageExtensions.Contains(extension);
		}

		public static void SetTransparentBackground(SongSettings InItem, ref ImageTransitionControl InPic)
		{
			SetColoursFormat(InItem, ref InPic, SetTransparent: true);
		}

		public static void ResetPictureBox(ref SongSettings InItem, ref ImageTransitionControl InScreen, GapType GapItemBackground, ImageTransitionControl.TransitionAction InTransAction)
		{
			// 원래 색상을 잠시 보관했다가 마지막에 복원 — SongFormat 색상이 ARGB int 라 int 로 보관(변환 불필요).
			int color = InItem.Format.ShowScreenColour[0];
			int color2 = InItem.Format.ShowScreenColour[1];
			int showScreenStyle = InItem.Format.ShowScreenStyle;
			string tempImageFileName = InItem.Format.TempImageFileName;
			string backgroundPicture = InItem.Format.BackgroundPicture;
			int backgroundMode = (int)InItem.Format.BackgroundMode;
			bool useDefaultFormat = InItem.UseDefaultFormat;
			string savedRegion1Lyrics = InItem.Lyrics[0].Text;
			string savedRegion2Lyrics = InItem.Lyrics[1].Text;
			string savedHeading = InItem.Lyrics[2].Text;
			string songSequence = InItem.SongSequence;
			InItem.SongSequence = "";
			InItem.Lyrics[0].Text = "";
			InItem.Lyrics[1].Text = "";
			InItem.Lyrics[2].Text = "";
			InItem.Format.BackgroundPicture = "";
			InItem.Format.MediaLocation = "";
			if (InTransAction != ImageTransitionControl.TransitionAction.AsStored)
			{
				InItem.Format.ShowSlideTransition = 0;
			}
			if (InItem.OutputStyleScreen)
			{
				switch (GapItemBackground)
				{
					case GapType.Black:
						InItem.UseDefaultFormat = false;
						InItem.Format.ShowScreenColour[0] = BlackScreenColour.ToArgb();
						InItem.Format.ShowScreenColour[1] = BlackScreenColour.ToArgb();
						InItem.Format.ShowScreenStyle = 11;
						InItem.Format.TempImageFileName = "";
						InItem.Format.BackgroundPicture = "";
						InItem.Format.ShowSlideTransition = (Flow.GapItemUseFade ? 15 : 0);
						break;
					case GapType.User:
						{
							InItem.UseDefaultFormat = false;
							InItem.Format.TempImageFileName = Flow.GapItemLogoFile;
							InItem.Format.BackgroundPicture = Flow.GapItemLogoFile;
							string directoryName = Path.GetDirectoryName(InItem.Format.BackgroundPicture);
							if (directoryName == Paths.Root + "Images\\Tiles")
							{
								InItem.Format.BackgroundMode = ImageMode.Tile;
							}
							else
							{
								InItem.Format.BackgroundMode = ImageMode.BestFit;
							}
							InItem.Format.ShowSlideTransition = (Flow.GapItemUseFade ? 15 : 0);
							break;
						}
					case GapType.Default:
						InItem.UseDefaultFormat = false;
						InItem.Format.ShowScreenColour[0] = ListFormat.ShowScreenColour[0].ToArgb();
						InItem.Format.ShowScreenColour[1] = ListFormat.ShowScreenColour[1].ToArgb();
						InItem.Format.ShowScreenStyle = ListFormat.ShowScreenStyle;
						InItem.Format.TempImageFileName = ListFormat.BackgroundPicture;
						InItem.Format.BackgroundPicture = ListFormat.BackgroundPicture;
						InItem.Format.BackgroundMode = ListFormat.BackgroundMode;
						InItem.Format.ShowSlideTransition = (Flow.GapItemUseFade ? 15 : 0);
						break;
				}
			}
			SetShowBackground(InItem, ref InScreen, FallBackToDefault: false);
			InItem.UseDefaultFormat = useDefaultFormat;
			InItem.Format.ShowScreenColour[0] = color;
			InItem.Format.ShowScreenColour[1] = color2;
			InItem.Format.ShowScreenStyle = showScreenStyle;
			InItem.Format.BackgroundPicture = backgroundPicture;
			InItem.Format.TempImageFileName = tempImageFileName;
			InItem.Format.BackgroundMode = (ImageMode)backgroundMode;
			DrawText(ref InItem, ref InScreen, InItem.LyricsAndNotationsList, DoActiveIndicator: false, ClearAll: true);
		}

		public static void LoadReferenceAlert(ref ImageTransitionControl InScreen, SongSettings InItem, bool ClearAll, bool DoActiveIndicator)
		{
			InScreen.StopRef();
			string referenceText = "";
			if (!ClearAll)
			{
				referenceText = ReferencePick.Source switch
				{
					1 => InItem.Title,
					2 => InItem.SongNumber.ToString(),
					3 => InItem.Book_Reference,
					4 => InItem.User_Reference,
					_ => "",
				};
			}
			referenceText = ReferencePick.Apply(referenceText);
			if (DoActiveIndicator && referenceText == "")
			{
				referenceText = " ";
			}
			if (referenceText == "")
			{
				InScreen.StopRef();
				InScreen.RefDisplayString = "";
			}
			else
			{
				ReferenceAlertFont = GetReusedFont(ReferenceAlertFont, ref ReferenceAlertFontKey, ReferenceAlert.FontName, ReferenceAlert.FontSize, ReferenceAlert.Bold, ReferenceAlert.Italic, ReferenceAlert.Underline);
				InScreen.LoadRef(InItem, DataUtil.Left(referenceText, 50), ReferenceAlert.Duration, ReferenceAlertFont, ReferenceAlert.Scroll, ReferenceAlert.Flash, ReferenceAlert.Transparent, ReferenceAlert.Shadow, ReferenceAlert.Outline, ReferenceAlert.TextColour, ReferenceAlert.BackColour, ReferenceAlert.TextAlign, ReferenceAlert.VerticalAlign, ListFormat.BottomBorderFactor);
			}
		}

		// Size of the stored thumbnail picture (CalcImageToFit with ComputeStoredImage).
		private const int THUMBNAIL_WIDTH = 200;
		private const int THUMBNAIL_HEIGHT = 150;

		// Gap between thumbnail containers (FormatImageContainers).
		private const int IMAGE_SPACING = 5;

		public static void SetDefaultBackScreen(ref ImageTransitionControl InScreen)
		{
			try
			{
				// No width fallback: every placement has a size (MonitorLayout gives a disabled output 960 wide), so the
				// buffer is 0 wide only before DisplayInfo has run, when it is 0 high too and the old fallback never applied.
				Image image = new Bitmap(OutputScreen.BufferWidth, OutputScreen.BufferHeight);
				try
				{
					using Graphics g = Graphics.FromImage(image);
					Graphics pattern = g;
					BackPattern.Fill(ref pattern, ListFormat.ShowScreenColour[0], ListFormat.ShowScreenColour[1], ListFormat.ShowScreenStyle, OutputScreen.BufferWidth, OutputScreen.BufferHeight, ref DefaultBackgroundID);
				}
				catch
				{
					// Not handed to the screen: nothing else refers to it.
					image.Dispose();
					throw;
				}
				// The screen owns it from here (it releases the one it replaces).
				InScreen.SetDefaultBackgroundPicture(image);
			}
			catch (Exception e)
			{
				Console.WriteLine(e.StackTrace);
				Console.WriteLine(e.Message);
			}
		}

		public static ImageTransitionControl.TransitionTypes ComputeTransition(SongSettings InItem, ref ImageTransitionControl InPictureBox, ImageTransitionControl.TransitionAction TransitionAction)
		{
			bool suppressTransition = false;
			if ((ShowLiveCam & InItem.AtLiveScreen) || (InItem.OutputStyleScreen && Show.Black && TransitionAction != ImageTransitionControl.TransitionAction.AsFade))
			{
				suppressTransition = true;
			}
			if (InItem.PrevItemPP || suppressTransition)
			{
				InPictureBox.TransitionType = ImageTransitionControl.TransitionTypes.None;
			}
			else if (TransitionAction != ImageTransitionControl.TransitionAction.AsStored)
			{
				if (InItem.FirstShowing)
				{
					InPictureBox.TransitionType = (ImageTransitionControl.TransitionTypes)InItem.Format.ShowItemTransition;
				}
				else
				{
                InPictureBox.TransitionType = TransitionAction switch
                {
                    ImageTransitionControl.TransitionAction.AsStoredItem => (ImageTransitionControl.TransitionTypes)InItem.Format.ShowItemTransition,
                    ImageTransitionControl.TransitionAction.None => ImageTransitionControl.TransitionTypes.None,
                    _ => (ImageTransitionControl.TransitionTypes)InItem.Format.ShowSlideTransition,
                };
            }
			}
			return InPictureBox.TransitionType;
		}
	}
