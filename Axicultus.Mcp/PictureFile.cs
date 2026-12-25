using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>
/// A picture file the agent names, as it goes into a deck: JPEG or PNG by its bytes, never by its name. A picture that
/// needs no change keeps its bytes; one with a longest side over <see cref="MaxSide"/> is made smaller, and one whose EXIF
/// says it was taken turned has its pixels turned upright (PowerPoint draws the pixels and does not look at the EXIF).
/// Width and Height are of <paramref name="Bytes"/>; Note says what was changed.
/// </summary>
internal sealed record PictureFile(string Name, byte[] Bytes, string ContentType, int Width, int Height, string? Note)
{
    public const int MaxSide = 3840;
    private const long MaxPixels = 250_000_000; // a 200-megapixel phone photo passes; a made-up header of 60000 x 60000 does not

    /// <summary><paramref name="scoresFolder"/>: the one part of Admin\Mcp whose pictures are taken (the server drew them).</summary>
    public static PictureFile Load(string? path, string? scoresFolder)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new McpException("It needs picture (the full path of a JPEG or PNG file).");
        DataRoot.CheckLocalPath(path);
        string full = Path.GetFullPath(path);
        if (JobStore.InServerFolder(full) && (scoresFolder is null || !JobStore.IsUnder(full, scoresFolder)))
            throw new McpException($"'{path}' is in a server's own folder (Admin\\Mcp: backups, downloads); only the pictures of drawn scores are taken from there.");
        if (!File.Exists(full)) throw new McpException($"There is no file '{path}'.");
        if (new FileInfo(full).Length > DataRoot.InflateLimit)
            throw new McpException($"'{path}' is larger than {DataRoot.InflateLimit / (1024 * 1024)} MB; it is not put into a deck.");
        byte[] bytes = DataRoot.ReadShared(full);
        bool jpeg = bytes is [0xFF, 0xD8, 0xFF, ..], png = bytes is [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..];
        if (!jpeg && !png)
            throw new McpException($"'{path}' is {Kind(bytes)}, whatever its name says; only JPEG and PNG pictures are taken. Save it as a JPEG or PNG file and give that one.");
        try { return Prepare(Path.GetFileName(full), bytes, jpeg); }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or OverflowException or COMException or IOException)
        {
            throw new McpException($"'{path}' cannot be read as a picture (it is damaged); give another copy.", ex);
        }
    }

    private static string Kind(byte[] bytes) => bytes switch
    {
        [_, _, _, _, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'a', (byte)'v', ..] => "an AVIF picture",
        [_, _, _, _, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'h' or (byte)'m', ..] => "a HEIC picture (as an iPhone saves it) or a video",
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..] => "a WebP picture",
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', ..] => "a GIF picture",
        [(byte)'B', (byte)'M', ..] => "a BMP picture",
        [(byte)'I', (byte)'I', 42, 0, ..] or [(byte)'M', (byte)'M', 0, 42, ..] => "a TIFF picture",
        _ => "not a JPEG or PNG picture"
    };

    private static PictureFile Prepare(string name, byte[] bytes, bool jpeg)
    {
        string type = jpeg ? "image/jpeg" : "image/png";
        var frame = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
        int width = frame.PixelWidth, height = frame.PixelHeight;
        if ((long)width * height > MaxPixels) throw new McpException($"'{name}' is {width} x {height} pixels, too large to be read; make it smaller first.");
        bool large = Math.Max(width, height) > MaxSide;
        var turn = Upright(Orientation(frame));

        // Decoded whole in every case, so a damaged file is refused here and not shown broken in the service.
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        // Pixels written anew carry no colour profile, so they are converted by it (an iPhone photo is Display P3).
        image.CreateOptions = large || turn is not null ? BitmapCreateOptions.None : BitmapCreateOptions.IgnoreColorProfile;
        if (large && width >= height) image.DecodePixelWidth = MaxSide;
        else if (large) image.DecodePixelHeight = MaxSide;
        image.StreamSource = new MemoryStream(bytes);
        image.EndInit();
        if (!large && turn is null) return new(name, bytes, type, width, height, null);

        BitmapSource pixels = new FormatConvertedBitmap(image, jpeg ? PixelFormats.Bgr24 : PixelFormats.Bgra32, null, 0);
        if (turn is not null) pixels = new TransformedBitmap(pixels, turn);
        BitmapEncoder encoder = jpeg ? new JpegBitmapEncoder { QualityLevel = 92 } : new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(pixels));
        using var output = new MemoryStream();
        encoder.Save(output);
        var notes = new List<string>();
        if (large) notes.Add($"made smaller from {width} x {height}");
        if (turn is not null) notes.Add("turned upright as its EXIF says");
        return new(name, output.ToArray(), type, pixels.PixelWidth, pixels.PixelHeight, string.Join(", ", notes));
    }

    private static int Orientation(BitmapFrame frame)
    {
        try { return (frame.Metadata as BitmapMetadata)?.GetQuery("System.Photo.Orientation") is ushort value ? value : 1; }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or InvalidOperationException or COMException or IOException) { return 1; }
    }

    // What turns a picture of EXIF orientation 2 to 8 upright; null for 1 and for a value EXIF does not have.
    private static Transform? Upright(int orientation)
    {
        double angle = orientation switch { 3 => 180, 5 or 6 => 90, 7 or 8 => 270, _ => 0 };
        int across = orientation is 2 or 5 or 7 ? -1 : 1, down = orientation is 4 ? -1 : 1;
        if (angle == 0 && across == 1 && down == 1) return null;
        return new TransformGroup { Children = { new RotateTransform(angle), new ScaleTransform(across, down) } };
    }
}
