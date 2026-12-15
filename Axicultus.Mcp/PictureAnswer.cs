using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ModelContextProtocol.Protocol;

namespace Axicultus.Mcp;

/// <summary>
/// The answer of a tool that gives pictures (pptx_render, and the score tools at integration): the result as JSON text,
/// then the pictures as MCP image content, so an agent without a file tool (Claude Desktop) sees them too. At most
/// <see cref="MaxPictures"/> per answer, each with its long edge at most <see cref="MaxEdge"/> pixels; the files on disk
/// keep their full size.
/// </summary>
public static class PictureAnswer
{
    public const int MaxPictures = 8, MaxEdge = 1568;

    /// <summary>The note for an answer with more pictures than it shows, or null.</summary>
    public static string? Note(int count, string howToSeeTheRest) =>
        count > MaxPictures ? $"{count} pictures were made; this answer shows the first {MaxPictures}. {howToSeeTheRest}" : null;

    public static CallToolResult Create<T>(T result, IEnumerable<byte[]> pngs)
    {
        var content = new List<ContentBlock> { new TextContentBlock { Text = JsonSerializer.Serialize(result, ReadTools.Json) } };
        content.AddRange(pngs.Take(MaxPictures).Select(png => ImageContentBlock.FromBytes(Shrink(png), "image/png")));
        return new CallToolResult { Content = content };
    }

    /// <summary>The picture with its long edge at most <see cref="MaxEdge"/> pixels (as it is when it already is).</summary>
    public static byte[] Shrink(byte[] png)
    {
        var frame = BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        double scale = (double)MaxEdge / Math.Max(frame.PixelWidth, frame.PixelHeight);
        if (scale >= 1) return png;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(new TransformedBitmap(frame, new ScaleTransform(scale, scale))));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }
}
