#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace Axicultus;

/// <summary>
/// The matching rules of the main window's unified search (Ctrl+K, a062): songs by number, title or first line, Bible
/// references (a book's Korean short or full name, then chapter and verses), and worship-order rows by title. Spaces and
/// letter case do not count.
/// </summary>
internal static partial class UnifiedSearch
{
    /// <summary>The Korean short names of the 66 books, in order (book = index + 1).</summary>
    internal static readonly string[] KoreanBookAbbreviations =
    [
        "창", "출", "레", "민", "신", "수", "삿", "룻", "삼상", "삼하", "왕상", "왕하", "대상", "대하", "스", "느", "에", "욥", "시", "잠", "전", "아", // not UI text
        "사", "렘", "애", "겔", "단", "호", "욜", "암", "옵", "욘", "미", "나", "합", "습", "학", "슥", "말", // not UI text
        "마", "막", "눅", "요", "행", "롬", "고전", "고후", "갈", "엡", "빌", "골", "살전", "살후", "딤전", "딤후", "딛", "몬", "히", "약", // not UI text
        "벧전", "벧후", "요일", "요이", "요삼", "유", "계", // not UI text
    ];

    /// <summary>The text compared: no white space, lower case.</summary>
    internal static string Key(string? text) =>
        string.Concat((text ?? "").Where(c => !char.IsWhiteSpace(c))).ToLower(CultureInfo.CurrentCulture);

    /// <summary>The first line of a song's words that is not a section marker ("[1]", "[chorus]"); "" when none.</summary>
    internal static string FirstLine(string? lyrics) =>
        (lyrics ?? "").Replace("\r", "").Split('\n').Select(line => line.Trim())
            .FirstOrDefault(line => line.Length > 0 && !line.StartsWith('[')) ?? "";

    /// <summary>
    /// How well a song matches the query, best first: 0 its number, 1 its title starts with it, 2 its title has it, 3 its
    /// first line has it; -1 no match.
    /// </summary>
    internal static int SongRank(string query, string? title, string? lyrics, int number)
    {
        string key = Key(query);
        if (key.Length == 0) return -1;
        if (number > 0 && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out int wanted) && wanted == number) return 0;
        string titleKey = Key(title);
        if (titleKey.StartsWith(key, StringComparison.Ordinal)) return 1;
        if (titleKey.Contains(key, StringComparison.Ordinal)) return 2;
        return Key(FirstLine(lyrics)).Contains(key, StringComparison.Ordinal) ? 3 : -1;
    }

    /// <summary>Whether a worship-order row's title has the query.</summary>
    internal static bool RowMatches(string query, string? title)
    {
        string key = Key(query);
        return key.Length > 0 && Key(title).Contains(key, StringComparison.Ordinal);
    }

    [GeneratedRegex(@"^\s*(?<book>[1-3]?\s*[^\d\s:.\-]+)\s*(?<ref>\d+(?:\s*[:.]\s*\d+)?(?:\s*-\s*\d+(?:\s*[:.]\s*\d+)?)?)\s*$")]
    private static partial Regex ReferencePattern();

    /// <summary>
    /// A Bible reference: the book (1-66) and the chapter and verses as the Bible tab's lookup box takes them ("3:16",
    /// "3:16-18", "1"). The book is a Korean short name (KoreanBookAbbreviations), a full name of bookNames (index =
    /// book - 1), or the start of only one full name. Null when the text is not one.
    /// </summary>
    internal static (int Book, string Reference)? ParseBibleReference(string? text, IReadOnlyList<string> bookNames)
    {
        Match match = ReferencePattern().Match(text ?? "");
        if (!match.Success) return null;
        int book = FindBook(Key(match.Groups["book"].Value), bookNames);
        if (book < 1) return null;
        string reference = Regex.Replace(match.Groups["ref"].Value, @"\s", "").Replace('.', ':');
        return (book, reference);
    }

    /// <summary>A reference of whole chapters, no verse ("23", "23-24"; not "3:16", "23-24:3").</summary>
    internal static bool IsChapterOnly(string reference) => !reference.Contains(':');

    private static int FindBook(string name, IReadOnlyList<string> bookNames)
    {
        int index = Array.IndexOf(KoreanBookAbbreviations, name);
        if (index >= 0) return index + 1;
        var keys = bookNames.Take(66).Select(Key).ToList();
        index = keys.IndexOf(name);
        if (index >= 0) return index + 1;
        if (name.Length < 2) return 0;
        var starts = keys.Select((key, i) => (key, i)).Where(b => b.key.StartsWith(name, StringComparison.Ordinal)).ToList();
        return starts.Count == 1 ? starts[0].i + 1 : 0;
    }
}
