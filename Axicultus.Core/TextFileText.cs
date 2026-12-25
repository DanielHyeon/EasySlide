using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Axicultus.Module;

/// <summary>The text of a .txt file from its bytes, the same in both apps (a125).</summary>
public static class TextFileText
{
    // "?" for a byte the code page does not know, as Windows reads such a file.
    private static readonly Encoding OldKorean = CodePagesEncodingProvider.Instance.GetEncoding(949)!;

    /// <summary>A byte order mark says how to read the file. Without one it is UTF-8 or, in older files, the Korean code
    /// page 949. The bytes of a short 949 file can look like UTF-8, and most of these files are 949, so in doubt it is 949.
    /// A damaged UTF-8 file stays UTF-8, with a replacement character where it is damaged, when most of its Korean is whole:
    /// 949 finds a meaning in most bytes, so that it can read the file says nothing.</summary>
    public static string Decode(byte[] bytes)
    {
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        string text = reader.ReadToEnd();
        if (bytes is [0xEF, 0xBB, 0xBF, ..] or [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..]) return text;
        if (System.Text.Unicode.Utf8.IsValid(bytes))
        {
            // Some syllables of 949 are, byte for byte, accented Latin letters of UTF-8. Those stand in words of a Latin text.
            // The common syllables have no byte below A1; many signs and capitals of UTF-8 do, and 949 would make "?" of some.
            if (bytes.Any(b => b is >= 0x80 and < 0xA1) || !text.Any(c => c >= '\u00C0') || text.Any(c => c >= '\u0800') || LetterBesideAccent.IsMatch(text)) return text;
            string korean = OldKorean.GetString(bytes);
            return korean.All(c => c < '\u0080' || IsHangul(c)) ? korean : text;
        }
        // Old Korean text breaks at nearly each character, and can form a whole one only by chance.
        return text.Count(IsHangul) > text.Count(c => c == '\uFFFD') ? text : OldKorean.GetString(bytes);
    }

    private static readonly Regex LetterBesideAccent = new(@"[A-Za-z][^\x00-\x7F]|[^\x00-\x7F][A-Za-z]", RegexOptions.CultureInvariant);

    private static bool IsHangul(char c) => c is >= '\uAC00' and <= '\uD7A3';
}
