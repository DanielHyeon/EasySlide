using Axicultus.Module;

namespace Axicultus;

/// <summary>
/// Where one screen's PowerPoint slide pictures go (Gf.OutputSlideImages, Gf.PreviewSlideImages): the file name
/// prefix in the kept picture folder (Gf.SlideImageCacheDir), and the path prefix of the item shown now (slide n is FullPath + n + ".jpg").
/// </summary>
internal sealed class SlideImageFiles
{
	// Numbered prefixes are reused after this many items.
	public const int MaxSequence = 49;

	// Set at start: Gf.SlideImageCacheDir + "~OUTPPPreview" or "~PREPPPreview".
	public string Prefix = "";
	public string FullPath = "";
	private int sequence;

	/// <summary>
	/// The path prefix for the item's pictures, kept as FullPath: from its title and file (kept across items) or
	/// the next number (1 to MaxSequence, then 1 again).
	/// </summary>
	public string Next(SongSettings item, bool useTitlePrefix)
	{
		if (useTitlePrefix)
		{
			return FullPath = Gf.PowerpointImagePrefix(item, Prefix);
		}
		if (sequence < 0 || sequence >= MaxSequence)
		{
			sequence = 0;
		}
		sequence++;
		return FullPath = Prefix + sequence;
	}
}
