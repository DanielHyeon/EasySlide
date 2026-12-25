using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>
/// A picture file the agent names, as it goes into a deck: JPEG or PNG by its bytes, never by its name. A picture that
/// needs no change keeps its bytes, less what is written beside the pixels (EXIF with the place, owner, device and time, XMP,
/// comments, thumbnails); its colour profile stays. One with a longest side over <see cref="MaxSide"/> is made smaller, and
/// one whose EXIF says it was taken turned has its pixels turned upright (PowerPoint draws the pixels and does not look at the EXIF).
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
        if (JobStore.LinkProblem(full) is { } link && (scoresFolder is null || !JobStore.IsUnder(JobStore.RealPath(full), JobStore.RealPath(scoresFolder))))
            throw new McpException($"'{path}' {link}; such a picture is not taken.");
        if (!File.Exists(full)) throw new McpException($"There is no file '{path}'.");
        if (new FileInfo(full).Length > DataRoot.InflateLimit)
            throw new McpException($"'{path}' is larger than {DataRoot.InflateLimit / (1024 * 1024)} MB; it is not put into a deck.");
        byte[] bytes = DataRoot.ReadShared(full);
        bool jpeg = bytes is [0xFF, 0xD8, 0xFF, ..], png = bytes is [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..];
        if (!jpeg && !png)
            throw new McpException($"'{path}' is {Kind(bytes)}, whatever its name says; only JPEG and PNG pictures are taken. Save it as a JPEG or PNG file and give that one.");
        try
        {
            int orientation = 0;
            byte[] clean = jpeg ? CleanJpeg(bytes) : CleanPng(bytes, out orientation);
            return Prepare(Path.GetFileName(full), bytes, clean, jpeg, orientation);
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException or OverflowException or COMException or IOException)
        {
            throw new McpException($"'{path}' cannot be read as a picture (it is damaged, or its download did not finish); give another copy.", ex);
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

    // Both walks copy what draws the picture and leave out the rest. They refuse a file that is not whole: the decoder does
    // not, it draws the missing part grey or black. A wrong byte inside a JPEG's pixel data cannot be found: JPEG has no
    // checksum. Bytes after the picture's end (a phone's moving photo, a second picture with its own EXIF) are left out.
    private static byte[] CleanJpeg(byte[] bytes)
    {
        using var kept = new MemoryStream(bytes.Length);
        kept.Write(bytes, 0, 2);
        bool scan = false;
        for (int at = 2; ;)
        {
            at = Array.IndexOf(bytes, (byte)0xFF, at);
            while (at >= 0 && at < bytes.Length && bytes[at] == 0xFF) at++; // a marker may have fill bytes before it
            if (at < 0 || at >= bytes.Length) throw new FileFormatException("The JPEG has no end mark.");
            byte marker = bytes[at++];
            if (marker == 0xD9) // end of image
            {
                if (!scan) throw new FileFormatException("The JPEG has no pixels.");
                kept.Write([0xFF, 0xD9]);
                return kept.ToArray();
            }
            if (marker is 0 or 1 or >= 0xD0 and <= 0xD8) continue; // no segment, and nothing the picture needs outside a scan
            int length = at + 2 <= bytes.Length ? BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at)) : 0;
            if (length < 2 || at + length > bytes.Length) throw new FileFormatException("A JPEG segment is not whole.");
            int end = at + length;
            if (marker == 0xDA) // a scan: its pixel data goes on to the next marker that is not a stuffed 0 or a restart
            {
                scan = true;
                while (end + 1 < bytes.Length && !(bytes[end] == 0xFF && bytes[end + 1] is not (0 or 0xFF or >= 0xD0 and <= 0xD7))) end++;
            }
            var body = bytes.AsSpan(at + 2, length - 2);
            bool keep = marker switch
            {
                0xE0 => body.StartsWith("JFIF\0"u8),
                0xE2 => body.StartsWith("ICC_PROFILE\0"u8),
                0xEE => body.StartsWith("Adobe"u8), // says how the colours are written
                >= 0xE1 and <= 0xEF or 0xFE => false, // EXIF, XMP, IPTC, a maker's own data, a comment
                _ => true
            };
            if (marker == 0xE0 && keep && length >= 16) // less the thumbnail it may hold: a size of 0 x 0 and no pixels
            {
                kept.Write([0xFF, 0xE0, 0, 16]);
                kept.Write(bytes, at + 2, 12);
                kept.Write([0, 0]);
            }
            else if (keep)
            {
                kept.Write([0xFF, marker]);
                kept.Write(bytes, at, end - at);
            }
            at = end;
        }
    }

    // What a PNG may have beside its critical chunks (those named with a capital): transparency, colour, size, animation.
    private static readonly string[] PngKept = ["tRNS", "cHRM", "gAMA", "iCCP", "sBIT", "sRGB", "cICP", "mDCV", "cLLI", "bKGD", "pHYs", "acTL", "fcTL", "fdAT"];

    private static byte[] CleanPng(byte[] bytes, out int orientation)
    {
        orientation = 1;
        using var kept = new MemoryStream(bytes.Length);
        kept.Write(bytes, 0, 8);
        for (int at = 8; at + 12 <= bytes.Length;)
        {
            uint length = BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(at));
            if (length > bytes.Length - at - 12) break;
            int end = at + 12 + (int)length;
            if (Crc(bytes.AsSpan(at + 4, (int)length + 4)) != BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(end - 4))) throw new FileFormatException("A PNG chunk is damaged.");
            string type = Encoding.ASCII.GetString(bytes, at + 4, 4);
            if (char.IsAsciiLetterUpper(type[0]) || PngKept.Contains(type)) kept.Write(bytes, at, end - at);
            if (type == "eXIf") orientation = Orientation(bytes.AsSpan(at + 8, (int)length));
            if (type == "IEND") return kept.ToArray();
            at = end;
        }
        throw new FileFormatException("The PNG is not whole.");
    }

    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte b in data) crc = CrcTable[(byte)(crc ^ b)] ^ crc >> 8;
        return ~crc;
    }

    private static readonly uint[] CrcTable = [.. Enumerable.Range(0, 256).Select(n =>
    {
        uint c = (uint)n;
        for (int bit = 0; bit < 8; bit++) c = (c & 1) != 0 ? 0xEDB88320 ^ c >> 1 : c >> 1;
        return c;
    })];

    private static PictureFile Prepare(string name, byte[] bytes, byte[] clean, bool jpeg, int pngOrientation)
    {
        string type = jpeg ? "image/jpeg" : "image/png";
        var frame = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).Frames[0];
        int width = frame.PixelWidth, height = frame.PixelHeight;
        if ((long)width * height > MaxPixels) throw new McpException($"'{name}' is {width} x {height} pixels, too large to be read; make it smaller first.");
        bool large = Math.Max(width, height) > MaxSide;
        var turn = Upright(jpeg ? Orientation(frame) : pngOrientation);

        // Decoded in every case: what cannot be drawn at all is refused here and not in the service.
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        // Pixels written anew carry no colour profile, so they are converted by it (an iPhone photo is Display P3). They are
        // read from the file as it was given: a camera set to Adobe RGB says so only in the EXIF.
        bool anew = large || turn is not null;
        image.CreateOptions = anew ? BitmapCreateOptions.None : BitmapCreateOptions.IgnoreColorProfile;
        if (large && width >= height) image.DecodePixelWidth = MaxSide;
        else if (large) image.DecodePixelHeight = MaxSide;
        image.StreamSource = new MemoryStream(anew ? bytes : clean);
        image.EndInit();
        if (!anew) return new(name, clean, type, width, height, clean.Length == bytes.Length ? null : "its EXIF and other added data left out");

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

    // The same from a PNG's eXIf chunk, which not every Windows reads: a TIFF header, then entries of 12 bytes (tag, type,
    // count, value); the turn is tag 274, a 16-bit number.
    private static int Orientation(ReadOnlySpan<byte> exif)
    {
        bool little = exif.StartsWith("II*\0"u8);
        if (exif.Length < 10 || !little && !exif.StartsWith("MM\0*"u8)) return 1;
        uint first = little ? BinaryPrimitives.ReadUInt32LittleEndian(exif[4..]) : BinaryPrimitives.ReadUInt32BigEndian(exif[4..]);
        if (first > exif.Length - 2) return 1;
        int count = Short(exif, (int)first, little);
        for (int at = (int)first + 2; count-- > 0 && at + 12 <= exif.Length; at += 12)
            if (Short(exif, at, little) == 274 && Short(exif, at + 2, little) == 3) return Short(exif, at + 8, little);
        return 1;

        static int Short(ReadOnlySpan<byte> data, int at, bool little) =>
            little ? BinaryPrimitives.ReadUInt16LittleEndian(data[at..]) : BinaryPrimitives.ReadUInt16BigEndian(data[at..]);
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
