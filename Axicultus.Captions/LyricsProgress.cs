using System;
using System.Linq;

namespace Axicultus.Wpf.Captions;

/// <summary>
/// How far into a caption's lyrics what was heard has come (a056). Heard text is a recognizer's reading of singing:
/// syllables are missed, final consonants are wrong and words run together, so the texts are compared syllable by
/// syllable without final consonants, in order, and anything heard besides the lyrics is passed over.
/// </summary>
internal static class LyricsProgress
{
    /// <summary>Of the lyrics up to the place reached, the least part that was heard.</summary>
    internal const double Density = 0.5;
    /// <summary>The place reached is where 2 of the last 4 syllables were heard (one stray syllable is no place).</summary>
    private const int Near = 4, NearHeard = 2;
    /// <summary>The next caption has begun when this part of its first syllables was heard.</summary>
    internal const double NextHeard = 0.75;
    private const int NextSyllables = 8;
    /// <summary>The next caption's first syllables are looked for among only this many last heard (in more, they are found by chance).</summary>
    private const int NextWithin = 2 * NextSyllables;

    /// <summary>
    /// The letters and digits of text, lower case, each Hangul syllable without its final consonant (the part of a sung
    /// syllable a recognizer most often gets wrong).
    /// </summary>
    internal static string Fold(string text) => new([.. text.Where(char.IsLetterOrDigit).Select(c =>
        c is >= '가' and <= '힣' ? (char)('가' + (c - '가') / 28 * 28) : char.ToLowerInvariant(c))]);

    /// <summary>
    /// The part of lyrics sung so far (0 to 1), by what was heard: the furthest syllable heard with one of its
    /// neighbours, when half or more of the syllables before it were heard too.
    /// </summary>
    internal static double Of(string lyrics, string heard)
    {
        string target = Fold(lyrics), said = Fold(heard);
        if (target.Length == 0 || said.Length == 0) return 0;
        int[] common = Common(target, said);
        for (int i = target.Length; i > 0; i--)
            if (common[i] > common[i - 1] && common[i] >= Density * i
                && common[i] - common[Math.Max(0, i - Near)] >= Math.Min(NearHeard, i)) return (double)i / target.Length;
        return 0;
    }

    /// <summary>
    /// Whether the next caption's first words were heard: the singing has gone past this caption. Never when this
    /// caption has those words itself (a line sung twice is not the next caption).
    /// </summary>
    internal static bool Began(string next, string lyrics, string heard)
    {
        string head = Fold(next);
        if (head.Length > NextSyllables) head = head[..NextSyllables];
        if (head.Length < NextSyllables / 2) return false; // (too few syllables to tell)
        int need = (int)Math.Ceiling(NextHeard * head.Length);
        string said = Fold(heard);
        if (said.Length > NextWithin) said = said[^NextWithin..]; // (the next caption is sung after this one: heard last)
        return Common(head, Fold(lyrics))[head.Length] < need && Common(head, said)[head.Length] >= need;
    }

    // For each length i of target's beginning: the most syllables of it found in said, in order.
    private static int[] Common(string target, string said)
    {
        var row = new int[said.Length + 1];
        var found = new int[target.Length + 1];
        for (int i = 1; i <= target.Length; i++)
        {
            int diagonal = 0; // the row above, one column back
            for (int j = 1; j <= said.Length; j++)
            {
                int above = row[j];
                row[j] = target[i - 1] == said[j - 1] ? diagonal + 1 : Math.Max(above, row[j - 1]);
                diagonal = above;
            }
            found[i] = row[said.Length];
        }
        return found;
    }
}
