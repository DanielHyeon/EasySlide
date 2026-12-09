using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Xml;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

	// Info screen files (.esi): writing an item into one.
	internal unsafe partial class Gf
	{
		public static bool SaveXMLInfoScreen(SongSettings InItem, string InFileName, string[] InHeaderData, bool ReloadImageData, bool UseOriginalNotations)
		{
			try
			{
				using var writer = new XmlTextWriter(InFileName, Encoding.UTF8);
				return WriteInfoScreenDocument(writer, InItem, InHeaderData, ReloadImageData, UseOriginalNotations);
			}
			catch
			{
				return false;
			}
		}

		internal static string SaveInfoScreenCopy(SongSettings song, string directory)
		{
			string title = MakeTitleValidFileName(song.Title);
			string temp = Path.Combine(directory, Path.GetRandomFileName());
			var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
			try
			{
				using (stream)
				using (var writer = new XmlTextWriter(stream, Encoding.UTF8))
				{
					if (!WriteInfoScreenDocument(writer, song, null, false, false))
						return "";
				}

				for (int copy = 0; ; copy++)
				{
					string name = copy == 0 ? title : $"{title} - Copy ({copy})";
					string path = Path.Combine(directory, name + ".esi");
					try
					{
						File.Move(temp, path);
						return path;
					}
					catch (IOException) when (File.Exists(path)) { }
				}
			}
			finally
			{
				File.Delete(temp);
			}
		}

		private static bool WriteInfoScreenDocument(XmlTextWriter writer, SongSettings song, string[] header, bool reloadImage, bool originalNotations)
		{
			writer.Formatting = Formatting.Indented;
			writer.WriteStartDocument();
			writer.WriteStartElement("Axicultus");
			if (!WriteXMLOneItem(ref writer, song, header, reloadImage, originalNotations))
				return false;
			writer.WriteEndDocument();
			return true;
		}

		public static void WriteXMLOneItem(ref XmlTextWriter xtw, SongSettings InItem, string[] InHeaderData, bool ReloadImageData)
		{
			WriteXMLOneItem(ref xtw, InItem, InHeaderData, ReloadImageData, UseOriginalNotations: true);
		}

		private static bool WriteXMLOneItem(ref XmlTextWriter xtw, SongSettings InItem, string[] InHeaderData, bool ReloadImageData, bool UseOriginalNotations)
		{
			string formatData = InItem.Format.FormatString;
			if (InHeaderData != null)
			{
				for (int i = 2; i <= 254; i++)
				{
					if (InHeaderData[i] is not "" and not null)
					{
						formatData = formatData + i + "=" + InHeaderData[i] + ">";
					}
				}
			}
			try
			{
				xtw.WriteStartElement("Item");
				xtw.WriteElementString("Title1", InItem.Title);
				xtw.WriteElementString("Title2", InItem.Title2);
				xtw.WriteElementString("Folder", Folders[InItem.FolderNo].Name);
				xtw.WriteElementString("SongNumber", InItem.SongNumber.ToString());
				InItem.CompleteLyrics = InItem.CompleteLyrics.Replace("\r\n", "\n");
				InItem.CompleteLyrics = InItem.CompleteLyrics.Replace("\n", "\r\n");
				xtw.WriteElementString("Contents", InItem.CompleteLyrics);
				xtw.WriteElementString("Notations", UseOriginalNotations ? InItem.OriginalNotations : InItem.Notations);
				xtw.WriteElementString("Sequence", ConvertSequenceToTextString(InItem.SongSequence));
				xtw.WriteElementString("Writer", InItem.Writer);
				xtw.WriteElementString("Copyright", InItem.Copyright);
				xtw.WriteElementString("Category", InItem.Category);
				xtw.WriteElementString("Timing", InItem.Timing);
				xtw.WriteElementString("MusicKey", InItem.MusicKey);
				xtw.WriteElementString("Capo", InItem.Capo.ToString());
				xtw.WriteElementString("LicenceAdmin1", InItem.Show_LicAdminInfo1);
				xtw.WriteElementString("LicenceAdmin2", InItem.Show_LicAdminInfo2);
				xtw.WriteElementString("BookReference", InItem.Book_Reference);
				xtw.WriteElementString("UserReference", InItem.User_Reference);
				xtw.WriteElementString("FormatData", formatData);
				xtw.WriteElementString("Settings", InItem.Settings);
				if (ReloadImageData && InItem.Format.BackgroundPicture != null && InItem.Format.BackgroundPicture != "")
				{
					Base64EncodeImageFile(ref xtw, "Image", InItem.Format.BackgroundPicture);
				}
				else if (InItem.Format.ImageString != "")
				{
					xtw.WriteElementString("Image", InItem.Format.ImageString);
				}
				xtw.WriteEndElement();
				return true;
			}
			catch
			{
				return false;
			}
		}

		public static void Base64EncodeImageFile(ref XmlTextWriter xtw, string InElementString, string InFileName)
		{
			using var input = File.OpenRead(InFileName);
			byte[] buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(48 * 1024);
			try
			{
				xtw.WriteStartElement(InElementString);
				int count;
				while ((count = input.Read(buffer)) > 0) xtw.WriteBase64(buffer, 0, count);
				xtw.WriteEndElement();
			}
			finally { System.Buffers.ArrayPool<byte>.Shared.Return(buffer); }
		}
	}
