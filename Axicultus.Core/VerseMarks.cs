using System.Globalization;

namespace Axicultus.Core;

/// <summary>
/// a073 D5: the mark on the first thumbnail of each section (1, 2, C, B...), named by the key that jumps to it.
/// </summary>
public static class VerseMarks
{
    /// <summary>FrmMain's verse code (SongSettings.Slide[n, 0], KeyboardMapping.VerseTypes): "" for a slide of no section.</summary>
    public static string ForCode(int code) => code switch
    {
        >= 1 and <= 99 => code.ToString(CultureInfo.InvariantCulture),
        0 => "C",
        100 => "B",
        101 => "E",
        102 => "T",
        103 => "W",
        111 => "P",
        112 => "Q",
        _ => "",
    };

    /// <summary>A WPF page's section heading (the lyric's [heading] text): the same mark as <see cref="ForCode"/>.</summary>
    public static string ForHeading(string? heading) => heading?.Trim().ToLowerInvariant() switch
    {
        "chorus" => "C",
        "bridge" => "B",
        "ending" => "E",
        "chorus 2" => "T",
        "bridge 2" => "W",
        "prechorus" => "P",
        "prechorus 2" => "Q",
        { Length: > 0 } verse when verse[0] != '0' && int.TryParse(verse, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n is >= 1 and <= 99
            => n.ToString(CultureInfo.InvariantCulture),
        _ => "",
    };
}
