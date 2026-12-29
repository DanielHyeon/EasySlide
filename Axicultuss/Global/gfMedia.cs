using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Axicultus.Global;
using Axicultus.Localization;
using Axicultus.Module;
using Axicultus.Util;

namespace Axicultus;

internal unsafe partial class Gf
{

		public static bool MusicFound(string MusicTitle1)
		{
			return MusicFound(MusicTitle1, "");
		}

		public static bool MusicFound(string MusicTitle1, string MusicTitle2)
		{
			return MusicFound(MusicTitle1, MusicTitle2, StoreDirPath: false);
		}

		public static bool MusicFound(string MusicTitle1, string MusicTitle2, bool StoreDirPath)
		{
			if (TotalMusicFiles < 0)
			{
				TotalMusicFiles = 0;
				// A rescan starts from an empty list: before, every rescan (each folder load) appended the
				// whole Media folder again, so the list and every MusicFound lookup grew with each load.
				MediaTitles.Clear();
				MediaByTitleAndExtension.Clear();
				// The scan gives up after 10 seconds (a huge or slow Media folder must not hold up a folder load).
				BuildMusicFilesListArray(Paths.MediaDir, StoreDirPath, DateTime.Now.AddSeconds(10));
			}
			if (TotalMusicFiles < 1)
			{
				return false;
			}

			return MediaTitles.Contains(MusicTitle1) || (!string.IsNullOrEmpty(MusicTitle2) && MediaTitles.Contains(MusicTitle2));
		}

		public static void LoadMusicExtArray()
		{
			MediaFileExtensions.Clear();
			LoadMusicExtArray("AudioExtensions.txt", MediaBackgroundStyle.Audio);
			LoadMusicExtArray("VideoExtensions.txt", MediaBackgroundStyle.Video);
		}

		public static void LoadMusicExtArray(string InFile, MediaBackgroundStyle InMediaType)
		{
			if (InMediaType != MediaBackgroundStyle.Video)
			{
				InMediaType = MediaBackgroundStyle.Audio;
			}
			string extensionsFilePath = Paths.Root + "Admin\\Database\\" + InFile;
			if (!File.Exists(extensionsFilePath))
			{
				if (File.Exists(Application.StartupPath + "\\Sys\\" + InFile))
				{
					try
					{
						File.Copy(Application.StartupPath + "\\Sys\\" + InFile, extensionsFilePath);
					}
					catch
					{
						FileUtil.CreateNewFile(extensionsFilePath, FileUtil.FileContentsType.Ascii_Rtf);
					}
				}
				else
				{
					FileUtil.CreateNewFile(extensionsFilePath, FileUtil.FileContentsType.Ascii_Rtf);
				}
			}
			using StreamReader streamReader = File.OpenText(extensionsFilePath);
			string extensionLine = "";
			while ((extensionLine = streamReader.ReadLine()) != null)
			{
				extensionLine = DataUtil.TrimEnd(extensionLine);
				if (extensionLine != "" && MediaFileExtensions.Count < 3000 && ValidateMusicExt(ref extensionLine, ShowMessage: false))
				{
					MediaFileExtensions.Add(new MediaExtension
					{
						Extension = extensionLine.ToLower(),
						TypeName = InMediaType.ToString()
					});
				}
			}
		}

		/// <summary>
		/// Adds the media files in FolderPath and its subfolders to the list. Returns false when the deadline passed: the
		/// scan stops there.
		/// </summary>
		private static bool BuildMusicFilesListArray(string FolderPath, bool StoreDirPath, DateTime deadline)
		{
			if (FolderPath == "" || (!Directory.Exists(FolderPath) | (DataUtil.Mid(FolderPath, 1) == ":\\System Volume Information\\")))
			{
				return true;
			}
			if (DateTime.Now > deadline)
			{
				return false;
			}
			for (int i = 0; i < MediaFileExtensions.Count; i++)
			{
				try
				{
					foreach (string mediaFilePath in Directory.EnumerateFiles(FolderPath, "*" + MediaFileExtensions[i].Extension))
					{
						string InFileName = mediaFilePath;
						string fileName = GetDisplayNameOnly(ref InFileName, UpdateByRef: false);
						string extension = MediaFileExtensions[i].Extension;
						int iLen = InFileName.Length - (fileName.Length + extension.Length);
						string dirPath = DataUtil.Left(InFileName, iLen);

						MediaTitles.Add(fileName);
						MediaByTitleAndExtension.TryAdd((fileName, extension), new MediaFileInfo
						{
							FileName = fileName,
							Extension = extension,
							DirectoryPath = dirPath
						});
						TotalMusicFiles++;
					}
				}
				catch
				{
				}
			}
			foreach (string child in GetMediaSubdirectories(FolderPath))
			{
				if (!BuildMusicFilesListArray(child, StoreDirPath, deadline))
				{
					return false;
				}
			}
			return true;
		}

		/// <summary>The title shown for a camera's media row (its path is the inner "&lt;&lt;Capture&gt;&gt;n", a140); null for a file.</summary>
		internal static string MediaTitle(string path) => DShowLib.IsCaptureSource(path) ? CaptureDevices.UnknownName(CaptureDevices.SlotOf(path)) : null;

		private static readonly EnumerationOptions MediaSubdirectoryOptions = new()
		{
			AttributesToSkip = FileAttributes.ReparsePoint,
			IgnoreInaccessible = true
		};

		private static string[] GetMediaSubdirectories(string folder)
		{
			try
			{
				var directories = Directory.GetDirectories(folder, "*", MediaSubdirectoryOptions);
				SingleArraySort(directories);
				return directories;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
		}

		public static string GetMediaFileName(string MusicTitle1, string MusicTitle2)
		{
			string DirPath = "";
			string FileName = "";
			return GetMediaFileName(MusicTitle1, MusicTitle2, ref DirPath, ref FileName, StoreDirPath: false);
		}

		public static string GetMediaFileName(string MusicTitle1, string MusicTitle2, ref string DirPath)
		{
			string FileName = "";
			return GetMediaFileName(MusicTitle1, MusicTitle2, ref DirPath, ref FileName, StoreDirPath: false);
		}

		public static string GetMediaFileName(string MusicTitle1, string MusicTitle2, ref string DirPath, ref string FileName)
		{
			return GetMediaFileName(MusicTitle1, MusicTitle2, ref DirPath, ref FileName, StoreDirPath: false);
		}

		public static string GetMediaFileName(string MusicTitle1, string MusicTitle2, ref string DirPath, ref string FileName, bool StoreDirPath)
		{
			if (StoreDirPath & (TotalMusicFiles < 1))
			{
				return "";
			}
			string candidateTitle = "";
			for (int i = 0; i <= 1; i++)
			{
				candidateTitle = ((i == 0) ? MusicTitle1 : MusicTitle2);
				for (int j = 0; j < MediaFileExtensions.Count; j++)
				{
					if (StoreDirPath)
					{
						if (MediaByTitleAndExtension.TryGetValue((candidateTitle, MediaFileExtensions[j].Extension), out var mediaFile))
						{
							DirPath = mediaFile.DirectoryPath;
							FileName = mediaFile.FileName + mediaFile.Extension;
							return DirPath + FileName;
						}
					}
					else
					{
						string mediaFileNameFromDir = GetMediaFileNameFromDir(Paths.MediaDir, MediaFileExtensions[j].Extension, candidateTitle, ref DirPath, ref FileName);
						if (mediaFileNameFromDir != "")
						{
							return mediaFileNameFromDir;
						}
					}
				}
			}
			return "";
		}

		public static string GetMediaFileNameFromDir(string FolderPath, string MusicExtension, string MusicTitle1)
		{
			string DirPath = "";
			string FileName = "";
			return GetMediaFileNameFromDir(FolderPath, MusicExtension, MusicTitle1, ref DirPath, ref FileName);
		}

		public static string GetMediaFileNameFromDir(string FolderPath, string MusicExtension, string MusicTitle1, ref string DirPath)
		{
			string FileName = "";
			return GetMediaFileNameFromDir(FolderPath, MusicExtension, MusicTitle1, ref DirPath, ref FileName);
		}

		public static string GetMediaFileNameFromDir(string FolderPath, string MusicExtension, string MusicTitle1, ref string DirPath, ref string FileName)
		{
			if ((FolderPath == "") | !Directory.Exists(FolderPath) | (DataUtil.Mid(FolderPath, 1) == ":\\System Volume Information\\"))
			{
				return "";
			}
			if (!Path.EndsInDirectorySeparator(FolderPath)) FolderPath += Path.DirectorySeparatorChar;
			if (File.Exists(FolderPath + MusicTitle1 + MusicExtension))
			{
				DirPath = FolderPath;
				FileName = MusicTitle1 + MusicExtension;
				return DirPath + FileName;
			}
			foreach (string directory in GetMediaSubdirectories(FolderPath))
			{
				string mediaFileNameFromDir = GetMediaFileNameFromDir(directory, MusicExtension, MusicTitle1, ref DirPath, ref FileName);
				if (mediaFileNameFromDir != "")
				{
					return mediaFileNameFromDir;
				}
			}
			return "";
		}

		// playHere: asked first with the file found; true when it dealt with it (a sound file in the app's own player).
		public static void Play_Media(string title1, string title2, Func<string, bool> playHere = null)
		{
			string mediaFileName = GetMediaFileName(title1, title2);
			if (playHere?.Invoke(mediaFileName) != true && !RunProcess(mediaFileName))
			{
				MessageBox.Show(title2 != "" ? UiText.Format("gfMedia", "MediaNotFoundEither", title1, title2) : UiText.Format("gfMedia", "MediaNotFound", title1));
			}
		}

		public static string GetMusicFileName(string MusicTitle1, string MusicTitle2)
		{
			return GetMediaFileName(MusicTitle1, MusicTitle2);
		}

		public static string GetMusicFileName(string MusicTitle1, string MusicTitle2, ref string DirPath)
		{
			return GetMediaFileName(MusicTitle1, MusicTitle2, ref DirPath);
		}

		public static string GetMusicFileName(string MusicTitle1, string MusicTitle2, ref string DirPath, ref string FileName)
		{
			return GetMediaFileName(MusicTitle1, MusicTitle2, ref DirPath, ref FileName);
		}

		public static string GetMusicFileName(string MusicTitle1, string MusicTitle2, ref string DirPath, ref string FileName, bool StoreDirPath)
		{
			return GetMediaFileName(MusicTitle1, MusicTitle2, ref DirPath, ref FileName, StoreDirPath);
		}

		public static string GetMusicFileNameFromDir(string FolderPath, string MusicExtension, string MusicTitle1)
		{
			return GetMediaFileNameFromDir(FolderPath, MusicExtension, MusicTitle1);
		}

		public static string GetMusicFileNameFromDir(string FolderPath, string MusicExtension, string MusicTitle1, ref string DirPath)
		{
			return GetMediaFileNameFromDir(FolderPath, MusicExtension, MusicTitle1, ref DirPath);
		}

		public static string GetMusicFileNameFromDir(string FolderPath, string MusicExtension, string MusicTitle1, ref string DirPath, ref string FileName)
		{
			return GetMediaFileNameFromDir(FolderPath, MusicExtension, MusicTitle1, ref DirPath, ref FileName);
		}

		public static string LookUpMediaString(DShowLib Player)
		{
        return LookUpMediaInteger(Player) switch
        {
            1 => "Audio Only",
            2 => "Video",
            _ => "No Media Playing",
        };
    }

		public static string LookUpMediaString(DShowLib Player, int InCode, int WaitCount)
		{
			switch (InCode)
			{
				case -1:
					return "Selected Source Not Playable";
				case 0:
					{
						WaitCount /= 3;
						string dots = "";
						for (int i = 0; i < WaitCount; i++)
						{
							dots += ".";
						}
						return "Connecting to media..." + dots;
					}
				default:
					return "No Media Playing";
			}
		}

		public static int LookUpMediaInteger(DShowLib Player)
		{
			try
			{
				if (Player.newFilename != "")
				{
					if (Player.isVideo)
					{
						return 1;
					}
					return 2;
				}
				return 3;
			}
			catch
			{
				return 3;
			}
		}

		public static string GetMediaLocation(SongSettings InItem)
		{
			return GetMediaLocation(InItem.Format.MediaOption, InItem.Title, InItem.Title2, InItem.UseDefaultFormat, InItem.Type, InItem.Format.MediaLocation, InItem.Format.MediaCaptureDeviceNumber);
		}

		public static string GetMediaLocation(int InMediaOption, string InTitle1, string InTitle2, bool InUseDefaultFormat, string InType, string InMediaLocation, int InMediaCaptureDeviceNumber)
		{
			InMediaOption = ((InUseDefaultFormat && InType != "M") ? ListFormat.MediaOption : InMediaOption);
        return InMediaOption switch
        {
            1 => GetMediaFileName(InTitle1, InTitle2),
            2 => (InUseDefaultFormat && InType != "M") ? ListFormat.MediaLocation : InMediaLocation,
            3 => "<<Capture>>" + (InUseDefaultFormat ? ListFormat.MediaCaptureDeviceNumber.ToString() : InMediaCaptureDeviceNumber.ToString()),
            _ => "",
        };
    }

		/// <summary>Whether an item's medium (<see cref="GetMediaLocation(SongSettings)"/>) can be played at all: a camera, or a file that is there.</summary>
		internal static bool MediaIsThere(string location) => location.StartsWith("<<Capture>>", StringComparison.Ordinal) || File.Exists(location);

		public static MediaBackgroundStyle GetMediaBackgroundType(SongSettings InItem, bool UpdateVariables)
		{
			string mediaLocation = GetMediaLocation(InItem);
			if (mediaLocation == "")
			{
				if (UpdateVariables)
				{
					Show.MediaLocation = "";
				}
				return MediaBackgroundStyle.None;
			}
			if (mediaLocation == Show.MediaLocation)
			{
				return MediaBackgroundStyle.SameAsPrevious;
			}
			MediaBackgroundStyle mediaType = GetMediaType(mediaLocation);
			if (UpdateVariables)
			{
				Show.MediaLocation = mediaLocation;
			}
			return mediaType;
		}

		/// <summary>Whether the file's extension is in the audio list. An unlisted one is not (GetMediaType calls it audio).</summary>
		internal static bool IsAudioFile(string path)
		{
			string extension = Path.GetExtension(path);
			return MediaFileExtensions.Exists(media => media.TypeName == nameof(MediaBackgroundStyle.Audio) &&
				string.Equals(media.Extension, extension, StringComparison.OrdinalIgnoreCase));
		}

		public static MediaBackgroundStyle GetMediaType(string InLocation)
		{
			if (DataUtil.Left(InLocation, "<<Capture>>".Length) == "<<Capture>>")
			{
				return MediaBackgroundStyle.Video;
			}
			string extension = "";
			try
			{
				extension = Path.GetExtension(InLocation).ToLower();
			}
			catch
			{
				return MediaBackgroundStyle.Audio;
			}
			for (int i = 0; i < MediaFileExtensions.Count; i++)
			{
				if (MediaFileExtensions[i].Extension == extension)
				{
					if (MediaFileExtensions[i].TypeName == MediaBackgroundStyle.Video.ToString())
					{
						return MediaBackgroundStyle.Video;
					}
					return MediaBackgroundStyle.Audio;
				}
			}
			return MediaBackgroundStyle.Audio;
		}
}
