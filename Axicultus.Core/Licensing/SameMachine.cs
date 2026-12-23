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
            // The server trims Unicode White_Space, and string.Trim() trims the same 25 characters (U+001C to U+001F
            // are in neither set), so no rule of this class's own is needed. SameMachineTests pins it.
            string trimmed = hash?.Trim() ?? "";
            if (trimmed.Length > 0 && !kept.Contains(trimmed)) kept.Add(trimmed);
        }
        return kept;
    }
}
