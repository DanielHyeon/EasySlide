using System;
using System.Collections.Generic;
using System.Linq;

namespace Axicultus.Licensing;

/// <summary>
/// The server's rule for "these two sets of hardware hashes are one PC" (same_machine in the licence crate): most
/// of the hashes are the same. A PC with one part replaced is still that PC; a PC that shares one value with
/// another is not. Position does not count, case does.
/// </summary>
public static class SameMachine
{
    public static bool Check(IEnumerable<string?>? registered, IEnumerable<string?>? now)
    {
        var (kept, current) = (Usable(registered), Usable(now));
        int same = current.Count(kept.Contains);
        return same * 2 > Math.Max(kept.Count, current.Count);
    }

    /// <summary>The hashes that tell a PC from another: trimmed, not empty, each once.</summary>
    public static IReadOnlyList<string> Usable(IEnumerable<string?>? hashes)
    {
        var kept = new List<string>();
        foreach (var hash in hashes ?? [])
        {
            string trimmed = Trim(hash);
            if (trimmed.Length > 0 && !kept.Contains(trimmed)) kept.Add(trimmed);
        }
        return kept;
    }

    private static string Trim(string? text)
    {
        if (text is null) return "";
        int start = 0, end = text.Length;
        while (start < end && IsSpace(text[start])) start++;
        while (end > start && IsSpace(text[end - 1])) end--;
        return text[start..end];
    }

    // The server trims Unicode White_Space. char.IsWhiteSpace also counts U+001C to U+001F, which the server keeps.
    private static bool IsSpace(char c) => char.IsWhiteSpace(c) && c is < '\u001C' or > '\u001F';
}
