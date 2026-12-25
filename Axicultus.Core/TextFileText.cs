using System.IO;
using System.Linq;
using System.Text;

namespace Axicultus.Module;

/// <summary>The text of a .txt file from its bytes, the same in both apps (a125).</summary>
public static class TextFileText
{
    // "?" for a byte the code page does not know, as Windows reads such a file.
    private static readonly Encoding OldKorean = CodePagesEncodingProvider.Instance.GetEncoding(949)!;

    /// <summary>A byte order mark says how to read the file. Without one it is UTF-8 or, in older files, the Korean code
    /// page 949. A damaged UTF-8 file stays UTF-8 and shows a replacement character where it is damaged: 949 finds a
    /// meaning in most bytes, so that it can read the file says nothing.</summary>
    public static string Decode(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string text = reader.ReadToEnd();
        if (bytes is [0xEF, 0xBB, 0xBF, ..] or [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..] || System.Text.Unicode.Utf8.IsValid(bytes)) return text;
        // Korean in UTF-8 is three bytes a character, which old Korean text hardly ever forms: it breaks at each character.
        int broken = text.Count(c => c == '\uFFFD'), whole = text.Count(c => c >= '\u0800' && c != '\uFFFD');
        return whole >= broken ? text : OldKorean.GetString(bytes);
    }
}
