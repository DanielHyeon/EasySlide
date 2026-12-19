using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace OfficeLib
{
	/// <summary>
	/// Records which presentation version a set of exported slide images ({prefix}1.jpg .. {prefix}N.jpg) was
	/// built from, so the images are reused only when they are complete and belong to that exact file.
	///
	/// - The record ({prefix}build.txt) holds the source's full path, LastWriteTimeUtc ticks, length and the
	///   slide count. It is deleted before an export starts and written (temp file, then rename) only after every
	///   slide was exported: an interrupted export is never taken as built.
	/// - The source's time and length are read before the presentation is opened: a save during the export
	///   leaves the record older than the file, so the next check builds again.
	/// - A record is valid only for the same path, time and length, and when every slide image exists.
	/// - Numbers are written and parsed with the invariant culture (Korean and English settings alike).
	/// - A sixth line, when there is one, holds the verse marker of each slide: the file is not opened again for them.
	/// - The records and pictures are kept across restarts (a092): raise FormatTag when the size or the format of the
	///   exported pictures changes, or the old ones are shown until their file changes. Prune removes unused sets.
	/// </summary>
	public static class SlideImageManifest
	{
		private const string RecordName = "build.txt";
		private const string FormatTag = "AxicultusSlideImages/2";
		private const int PrefixKeyLength = 12;
		private const int MaxUnusedDays = 30;
		private static readonly Regex CacheFileName = new Regex(
			"^(?<set>~(?:PRE|OUT)PPPreview\\$.*\\$[0-9a-f]+\\$)(?:[0-9]+\\.jpg|build\\.txt(?:\\.[0-9a-f]{8}\\.tmp)?)$",
			RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

		/// <summary>A source file's identity read before it is opened; null when it cannot be read.</summary>
		public sealed class SourceVersion
		{
			public string FullPath { get; }
			public long LastWriteTicks { get; }
			public long Length { get; }

			internal SourceVersion(string fullPath, long lastWriteTicks, long length)
			{
				FullPath = fullPath;
				LastWriteTicks = lastWriteTicks;
				Length = length;
			}

			public bool Matches(SourceVersion other) => other != null
				&& string.Equals(FullPath, other.FullPath, StringComparison.OrdinalIgnoreCase)
				&& LastWriteTicks == other.LastWriteTicks && Length == other.Length;
		}

		/// <summary>
		/// A short, file-name-safe key of a presentation's full path (hex). Put in the image prefix, it keeps the
		/// images of two items with the same title but different files apart.
		/// </summary>
		public static string PrefixKey(string presentationPath)
		{
			if (string.IsNullOrWhiteSpace(presentationPath))
			{
				return "0";
			}
			string fullPath;
			try
			{
				fullPath = Path.GetFullPath(presentationPath);
			}
			catch (Exception)
			{
				fullPath = presentationPath;
			}
			return ExternalPreviewCache.KeyOf(fullPath).Substring(0, PrefixKeyLength);
		}

		public static SourceVersion ReadSource(string presentationPath)
		{
			try
			{
				FileInfo info = new FileInfo(presentationPath);
				if (!info.Exists)
				{
					return null;
				}
				return new SourceVersion(info.FullName, info.LastWriteTimeUtc.Ticks, info.Length);
			}
			catch (Exception ex)
			{
				Console.WriteLine($"SlideImageManifest: cannot read '{presentationPath}': {ex.Message}");
				return null;
			}
		}

		/// <summary>
		/// Whether a presentation may be exported ahead. One with a password is not a zip file: PowerPoint would ask for
		/// the password with nobody having clicked. An old .ppt cannot be told apart, so it waits for the click too.
		/// </summary>
		public static bool IsZipFile(string path)
		{
			try
			{
				using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
				return file.ReadByte() == 'P' && file.ReadByte() == 'K';
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return false;
			}
		}

		/// <summary>
		/// True when the images under prefix are a complete export of the current version of presentationPath;
		/// slideCount is then their number. Never opens PowerPoint, never throws.
		/// </summary>
		public static bool TryMatch(string prefix, string presentationPath, out int slideCount)
		{
			slideCount = 0;
			try
			{
				SourceVersion source = ReadSource(presentationPath);
				string record = RecordPath(prefix);
				if (source == null || record == null || !File.Exists(record))
				{
					return false;
				}
				string[] lines = File.ReadAllLines(record);
				if (lines.Length < 5 || lines[0] is not (FormatTag or "EasiSlidesSlideImages/2")
					|| !string.Equals(lines[1], source.FullPath, StringComparison.OrdinalIgnoreCase)
					|| !long.TryParse(lines[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long ticks) || ticks != source.LastWriteTicks
					|| !long.TryParse(lines[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out long length) || length != source.Length
					|| !int.TryParse(lines[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) || count <= 0)
				{
					return false;
				}
				for (int i = 1; i <= count; i++)
				{
					if (!File.Exists(ImagePath(prefix, i)))
					{
						return false;
					}
				}
				slideCount = count;
				return true;
			}
			catch (Exception ex)
			{
				Console.WriteLine($"SlideImageManifest: cannot check '{prefix}': {ex.Message}");
				return false;
			}
		}

		/// <summary>Removes the record (before an export starts). Returns false when it could not be removed.</summary>
		public static bool Invalidate(string prefix)
		{
			try
			{
				string record = RecordPath(prefix);
				if (record != null && File.Exists(record))
				{
					File.Delete(record);
				}
				return true;
			}
			catch (Exception ex)
			{
				Console.WriteLine($"SlideImageManifest: cannot remove the record of '{prefix}': {ex.Message}");
				return false;
			}
		}

		/// <summary>Writes the record after every slide image under prefix was exported. markers: the verse marker of
		/// each slide, null when they could not all be read.</summary>
		public static void Commit(string prefix, SourceVersion source, int slideCount, int[] markers = null)
		{
			string record = RecordPath(prefix);
			if (record == null || source == null || slideCount <= 0)
			{
				return;
			}
			string temp = record + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
			try
			{
				string[] lines =
				[
					FormatTag,
					source.FullPath,
					source.LastWriteTicks.ToString(CultureInfo.InvariantCulture),
					source.Length.ToString(CultureInfo.InvariantCulture),
					slideCount.ToString(CultureInfo.InvariantCulture)
				];
				File.WriteAllLines(temp, markers?.Length == slideCount
					? [.. lines, string.Join(',', markers.Select(marker => marker.ToString(CultureInfo.InvariantCulture)))]
					: lines);
				File.Move(temp, record, overwrite: true);
			}
			catch (Exception ex)
			{
				Console.WriteLine($"SlideImageManifest: cannot write the record of '{prefix}': {ex.Message}");
				try
				{
					File.Delete(temp);
				}
				catch
				{
				}
			}
		}

		/// <summary>The verse marker of each slide and the source's write time, from a record that TryMatch accepted.
		/// False when the record has none (an older one, or a slide's notes could not be read).</summary>
		internal static bool TryReadMarkers(string prefix, int slideCount, out DateTime lastWriteUtc, out int[] markers)
		{
			lastWriteUtc = default;
			markers = null;
			try
			{
				string[] lines = File.ReadAllLines(RecordPath(prefix));
				if (lines.Length < 6)
				{
					return false;
				}
				lastWriteUtc = new DateTime(long.Parse(lines[2], CultureInfo.InvariantCulture), DateTimeKind.Utc);
				markers = [.. lines[5].Split(',').Select(text => int.Parse(text, CultureInfo.InvariantCulture))];
				return markers.Length == slideCount;
			}
			catch (Exception ex)
			{
				Console.WriteLine($"SlideImageManifest: cannot read the markers of '{prefix}': {ex.Message}");
				return false;
			}
		}

		/// <summary>Notes that the set is in use, once a day at most: its record's write time (see Prune).</summary>
		internal static void MarkUsed(string prefix, DateTime nowUtc)
		{
			try
			{
				string record = RecordPath(prefix);
				if (File.GetLastWriteTimeUtc(record) < nowUtc.AddDays(-1))
				{
					File.SetLastWriteTimeUtc(record, nowUtc);
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine($"SlideImageManifest: cannot mark '{prefix}' as used: {ex.Message}");
			}
		}

		/// <summary>Deletes the sets in folder that were not used for MaxUnusedDays; other files are never touched.
		/// Returns the number of files deleted. Never throws.</summary>
		public static int Prune(string folder, DateTime nowUtc)
		{
			int deleted = 0;
			try
			{
				if (!Directory.Exists(folder))
				{
					return 0;
				}
				var unused = new DirectoryInfo(folder).GetFiles()
					.Select(file => (File: file, Name: CacheFileName.Match(file.Name)))
					.Where(entry => entry.Name.Success)
					.GroupBy(entry => entry.Name.Groups["set"].Value, entry => entry.File, StringComparer.OrdinalIgnoreCase)
					.Where(set => set.Max(file => file.LastWriteTimeUtc) < nowUtc.AddDays(-MaxUnusedDays));
				// The record goes first: a set that is only partly deleted is exported again, never shown.
				foreach (FileInfo file in unused.SelectMany(set => set.OrderBy(file => file.Extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase))))
				{
					file.Delete();
					deleted++;
				}
			}
			catch (Exception ex)
			{
				Console.WriteLine($"SlideImageManifest: pruning '{folder}' stopped: {ex.Message}");
			}
			return deleted;
		}

		public static string ImagePath(string prefix, int slideNumber)
		{
			return prefix + slideNumber.ToString(CultureInfo.InvariantCulture) + ".jpg";
		}

		private static string RecordPath(string prefix)
		{
			return string.IsNullOrEmpty(prefix) ? null : prefix + RecordName;
		}
	}
}
