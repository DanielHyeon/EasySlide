using System.Text;
using ModelContextProtocol;

namespace Axicultus.Mcp;

/// <summary>Changed is false when the file already held exactly these bytes (nothing written, no job started).</summary>
public sealed record TextWriteResult(string Path, string Encoding, string LineEnding, bool Changed, string? Job);

/// <summary>text_write: new text in the file's own encoding, byte order mark and line ending.</summary>
public static class TextFileWriter
{
    /// <summary>The bytes to write for <paramref name="content"/> given the file's bytes now: same byte order mark and
    /// encoding, line breaks in the file's style. Text the encoding cannot hold is refused, never turned into "?"; so is a damaged file.</summary>
    public static (TextWriteResult Result, byte[] Bytes) Prepare(string path, byte[] original, string content)
    {
        var (name, encoding, skip, damaged, places) = ReadTools.DetectEncoding(original);
        if (damaged > 0)
            throw new McpException($"'{path}' {ReadTools.DamagedWords(name, damaged, places)} It is not written. The operator has to repair it first: {ReadTools.RepairWords(name)} Nothing was changed.");
        string text = encoding.GetString(original, skip, original.Length - skip);
        // The first line break of the file sets the style; a file without one gets Windows line breaks, as the apps write.
        int lf = text.IndexOf('\n'), cr = text.IndexOf('\r');
        string newline = cr >= 0 && (lf < 0 || cr < lf) ? (cr + 1 < text.Length && text[cr + 1] == '\n' ? "\r\n" : "\r") : lf >= 0 ? "\n" : "\r\n";

        byte[] body;
        try { body = encoding.GetBytes(content.ReplaceLineEndings(newline)); }
        catch (EncoderFallbackException ex)
        {
            int code = ex.CharUnknownHigh != '\0' && char.IsSurrogatePair(ex.CharUnknownHigh, ex.CharUnknownLow)
                ? char.ConvertToUtf32(ex.CharUnknownHigh, ex.CharUnknownLow) : ex.CharUnknownHigh != '\0' ? ex.CharUnknownHigh : ex.CharUnknown;
            throw new McpException($"'{path}' is {name}, which cannot hold the character U+{code:X4} at position {ex.Index}; nothing was written. " +
                                   "Use another character or leave it out.");
        }
        byte[] bytes = [.. original.AsSpan(0, skip), .. body];
        string ending = newline switch { "\r\n" => "crlf", "\n" => "lf", _ => "cr" };
        return (new(path, name, ending, !bytes.AsSpan().SequenceEqual(original), null), bytes);
    }
}
