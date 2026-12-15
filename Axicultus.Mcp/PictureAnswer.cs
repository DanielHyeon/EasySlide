using System.Globalization;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace Axicultus.Mcp;

/// <summary>
/// The slides argument of the tools that give slide pictures (pptx_render, pptx_pictures, score_deck_get), in one form for
/// all three: text such as "9-16" or "3,5-7", or an array of slide numbers such as [9, 10]. A string-typed parameter would
/// make an array fail in the SDK's argument binding with a bare "An error occurred invoking" (rehearsal 2), so the tools
/// take the JSON as it comes and anything else is refused with a message that names the argument and its forms.
/// </summary>
public static class SlideArgument
{
    public const string Help = "Which slides: text such as \"9-16\" or \"3,5-7\", or an array of slide numbers such as [9, 10]";

    /// <summary>The slides as text ("3,5-7"), or null when left out (also null or an empty array, as score_deck_get took
    /// an empty list before).</summary>
    public static string? Text(JsonElement? slides)
    {
        if (slides is not { } given || given.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
            || (given.ValueKind == JsonValueKind.Array && given.GetArrayLength() == 0)) return null;
        static bool Whole(JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out _);
        return given.ValueKind switch
        {
            JsonValueKind.String => given.GetString(),
            JsonValueKind.Number when Whole(given) => given.GetInt32().ToString(CultureInfo.InvariantCulture),
            JsonValueKind.Array when given.EnumerateArray().All(Whole) =>
                string.Join(",", given.EnumerateArray().Select(e => e.GetInt32().ToString(CultureInfo.InvariantCulture))),
            _ => throw new McpException($"slides {given.GetRawText()} is not a slide list. {Help}."),
        };
    }

    /// <summary>The slide numbers the argument names, in its order, each once; null when left out.</summary>
    public static IReadOnlyList<int>? Numbers(JsonElement? slides)
    {
        if (Text(slides) is not { } text || string.IsNullOrWhiteSpace(text)) return null;
        var numbers = new List<int>();
        foreach (var (part, from, to) in RenderTools.Ranges(text))
        {
            if (from < 1 || from > to) throw new McpException($"slides \"{text}\": {part} is not a range of slide numbers (from 1).");
            for (int n = from; n <= to && numbers.Count <= PictureAnswer.MaxPictures; n++)
                if (!numbers.Contains(n)) numbers.Add(n);
        }
        return numbers;
    }
}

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

    /// <summary>The slides after the first <paramref name="skip"/> of <paramref name="slides"/> (in order, each once), at most
    /// <see cref="MaxPictures"/> of them, as a list like "9-12" or "9,11-16": what the next call can ask for.</summary>
    public static string Rest(IEnumerable<int> slides, int skip = MaxPictures)
    {
        var next = slides.Distinct().Skip(skip).Take(MaxPictures).ToList();
        var parts = new List<string>();
        for (int i = 0; i < next.Count; i++)
        {
            int start = i;
            while (i + 1 < next.Count && next[i + 1] == next[i] + 1) i++;
            parts.Add(start == i ? $"{next[i]}" : $"{next[start]}-{next[i]}");
        }
        return string.Join(",", parts);
    }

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
