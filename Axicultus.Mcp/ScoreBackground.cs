using System.Globalization;
using System.IO.Compression;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>The background picture of a deck: one picture of the background folder, chosen at random per deck (or named
/// by the caller), put on the slide master under the transparent score pictures; null Picture means plain white. Bytes
/// are what goes into the deck: the picture washed toward white by Wash percent (the pool file is never changed).</summary>
public sealed record ScoreBackground(string? Picture, byte[]? Bytes, string Note, int Wash = 0)
{
    public static readonly string[] Extensions = [".png", ".jpg", ".jpeg"];
    public const int DefaultWash = 50;

    /// <summary>Setting scoreBackgroundFolder in Admin\Mcp\service-prep.json, else &lt;data root&gt;\Admin\Mcp\backgrounds.</summary>
    public static string Folder(DataRoot root) => HomrReader.Setting(root, "scoreBackgroundFolder") ?? Path.Combine(root.Path, "Admin", "Mcp", "backgrounds");

    /// <summary>Setting scoreBackgroundWash in Admin\Mcp\service-prep.json: how many percent the picture is blended toward
    /// white, so black notes and lyrics read over it; a whole number from 0 to 100, default 50.</summary>
    public static int WashSetting(DataRoot root)
    {
        var node = HomrReader.SettingNode(root, "scoreBackgroundWash");
        if (node is null) return DefaultWash;
        if (node is JsonValue value && (value.TryGetValue(out int percent)
                || (value.TryGetValue(out string? text) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out percent)))
            && percent is >= 0 and <= 100)
            return percent;
        throw new McpException($"scoreBackgroundWash in {root.SettingsFile} must be a whole number from 0 to 100 (how many percent the background " +
            $"picture is blended toward white; 50 when it is left out), not {node.ToJsonString()}. Nothing was made.");
    }

    /// <summary>This background blended toward white by <paramref name="percent"/>; 0 keeps the picture as it is.</summary>
    public ScoreBackground Washed(int percent)
    {
        if (Bytes is null || percent == 0) return this with { Wash = 0 };
        var (pixels, width, height) = Pixels(Decode(Bytes));
        for (int i = 0; i < pixels.Length; i += 4)
            for (int c = 0; c < 3; c++)
                pixels[i + c] = (byte)(pixels[i + c] + ((255 - pixels[i + c]) * percent + 50) / 100);
        return this with { Bytes = Encode(pixels, width, height), Wash = percent, Note = $"{Note}, washed {percent}% toward white" };
    }

    /// <summary>The file extension of Bytes: a washed picture is a PNG, an unwashed one keeps its own kind.</summary>
    public string? Extension => Bytes is null ? null : Bytes is [0x89, 0x50, 0x4E, 0x47, ..] ? ".png" : ".jpg";

    /// <param name="requested">A file name in the folder, or null for a random one.</param>
    /// <param name="random">Gives a number from 0 up to (not including) its argument.</param>
    public static ScoreBackground Choose(DataRoot root, string? requested, Func<int, int> random, List<string> warnings)
    {
        string folder = Folder(root);
        if (requested is not null)
        {
            if (string.IsNullOrWhiteSpace(requested) || requested != Path.GetFileName(requested) || requested.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                || !Extensions.Contains(Path.GetExtension(requested), StringComparer.OrdinalIgnoreCase) || !File.Exists(Path.Combine(folder, requested)))
                throw new McpException($"background '{requested}' is not a picture file name in the background folder {folder} " +
                    $"({string.Join(", ", Extensions)}, no folder). Nothing was made.");
            string path = Path.Combine(folder, requested);
            return Load(path) is { } bytes ? new(path, bytes, $"background {requested} as asked")
                : throw new McpException($"The background picture {path} cannot be read as a picture. Nothing was made.");
        }
        if (DataRoot.LocalPathProblem(folder) is { } problem) return new(null, null, $"no background: the background folder {problem}");
        if (!Directory.Exists(folder)) return new(null, null, $"no background found: there is no folder {folder}; the slides are plain white.");
        var candidates = Directory.EnumerateFiles(folder).Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
        while (candidates.Count > 0)
        {
            int pick = random(candidates.Count);
            string path = candidates[pick];
            if (Load(path) is { } bytes) return new(path, bytes, $"background {Path.GetFileName(path)}, chosen at random from {folder}");
            warnings.Add($"the background picture {path} cannot be read (or is over {HomrReader.MaxImageBytes / (1024 * 1024)} MB): skipped.");
            candidates.RemoveAt(pick);
        }
        return new(null, null, $"no background found: {folder} has no readable picture; the slides are plain white.");
    }

    private static byte[]? Load(string path)
    {
        try
        {
            if (new FileInfo(path).Length > HomrReader.MaxImageBytes) return null;
            byte[] bytes = DataRoot.ReadShared(path);
            var (_, width, height) = Pixels(Decode(bytes));
            return width > 0 && height > 0 ? bytes : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException or InvalidOperationException)
        {
            return null;
        }
    }

    private static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Puts the picture on the slide master as its background, stretched to the slide.</summary>
    public void ApplyTo(string pptx)
    {
        if (Bytes is null) return;
        string extension = Extension == ".png" ? "png" : "jpeg";
        string media = $"ppt/media/axicultus-background.{extension}";
        using var zip = ZipFile.Open(pptx, ZipArchiveMode.Update);
        using (var stream = zip.CreateEntry(media, CompressionLevel.NoCompression).Open()) stream.Write(Bytes);

        const string master = "ppt/slideMasters/slideMaster1.xml", relations = "ppt/slideMasters/_rels/slideMaster1.xml.rels";
        var rels = Read(zip, relations);
        rels.Root!.Add(new XElement(rels.Root.Name.Namespace + "Relationship", new XAttribute("Id", "rIdAxicultusBackground"),
            new XAttribute("Type", R.NamespaceName + "/image"), new XAttribute("Target", $"../media/axicultus-background.{extension}")));
        Write(zip, relations, rels);
        var xml = Read(zip, master);
        var slide = xml.Root!.Element(P + "cSld")!;
        slide.Element(P + "bg")?.Remove();
        slide.AddFirst(new XElement(P + "bg", new XElement(P + "bgPr",
            new XElement(A + "blipFill", new XAttribute("dpi", 0), new XAttribute("rotWithShape", 1),
                new XElement(A + "blip", new XAttribute(R + "embed", "rIdAxicultusBackground")), new XElement(A + "srcRect"),
                new XElement(A + "stretch", new XElement(A + "fillRect"))),
            new XElement(A + "effectLst"))));
        Write(zip, master, xml);
        var types = Read(zip, "[Content_Types].xml");
        var ns = types.Root!.Name.Namespace;
        if (!types.Root.Elements(ns + "Default").Any(d => string.Equals((string?)d.Attribute("Extension"), extension, StringComparison.OrdinalIgnoreCase)))
        {
            types.Root.AddFirst(new XElement(ns + "Default", new XAttribute("Extension", extension), new XAttribute("ContentType", $"image/{extension}")));
            Write(zip, "[Content_Types].xml", types);
        }
    }

    private static XDocument Read(ZipArchive zip, string name)
    {
        using var stream = zip.GetEntry(name)!.Open();
        return XDocument.Load(stream);
    }

    private static void Write(ZipArchive zip, string name, XDocument xml)
    {
        zip.GetEntry(name)?.Delete();
        using var stream = zip.CreateEntry(name).Open();
        xml.Save(stream);
    }

    /// <summary>Makes the white of a page MuseScore drew transparent: black ink with the darkness as its opacity, so over
    /// white it looks exactly as before and over a picture the picture shows through.</summary>
    public static void MakeTransparent(string png)
    {
        var frame = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(png)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var (pixels, width, height) = Pixels(frame);
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int darkness = 255 - Math.Min(pixels[i], Math.Min(pixels[i + 1], pixels[i + 2]));
            pixels[i + 3] = (byte)(darkness * pixels[i + 3] / 255);
            pixels[i] = pixels[i + 1] = pixels[i + 2] = 0;
        }
        File.WriteAllBytes(png, Encode(pixels, width, height));
    }

    /// <summary>The slide as it looks, for the answer: the score picture over this background (or white), its long edge at
    /// most <paramref name="maxEdge"/> pixels.</summary>
    public byte[] Composite(byte[] score, int maxEdge)
    {
        BitmapSource frame = BitmapFrame.Create(new MemoryStream(score), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        double scale = Math.Min(1, (double)maxEdge / Math.Max(frame.PixelWidth, frame.PixelHeight));
        if (scale < 1) frame = new TransformedBitmap(frame, new ScaleTransform(scale, scale));
        var (top, width, height) = Pixels(frame);
        byte[]? under = null;
        int bw = 0, bh = 0;
        if (Bytes is not null)
        {
            BitmapSource background = Decode(Bytes);
            background = new TransformedBitmap(background, new ScaleTransform((double)width / background.PixelWidth, (double)height / background.PixelHeight));
            (under, bw, bh) = Pixels(background);
        }
        var result = new byte[top.Length];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int i = (y * width + x) * 4;
                int j = under is null ? -1 : (Math.Min(y, bh - 1) * bw + Math.Min(x, bw - 1)) * 4;
                int alpha = top[i + 3];
                for (int c = 0; c < 3; c++)
                {
                    // A picture with see-through parts lies on white, as on the slide.
                    int back = j < 0 ? 255 : (under![j + c] * under[j + 3] + 255 * (255 - under[j + 3])) / 255;
                    result[i + c] = (byte)((top[i + c] * alpha + back * (255 - alpha)) / 255);
                }
                result[i + 3] = 255;
            }
        return Encode(result, width, height);
    }

    /// <summary>Decodes a picture without caching it on load: with OnLoad, WPF refuses some JPEGs over their
    /// metadata ("Unexpected property type or value") that it decodes fine otherwise.</summary>
    private static BitmapSource Decode(byte[] bytes) =>
        BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.None, BitmapCacheOption.Default).Frames[0];

    private static (byte[] Pixels, int Width, int Height) Pixels(BitmapSource source)
    {
        var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
        int width = bgra.PixelWidth, height = bgra.PixelHeight;
        var pixels = new byte[width * height * 4];
        bgra.CopyPixels(pixels, width * 4, 0);
        return (pixels, width, height);
    }

    private static byte[] Encode(byte[] pixels, int width, int height)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, width * 4)));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }
}
