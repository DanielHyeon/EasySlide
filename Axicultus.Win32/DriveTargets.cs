using System;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Axicultus.Interop;

/// <summary>What stands behind a drive letter: the server's folder of a mapped drive, the folder of a substituted one.</summary>
public static class DriveTargets
{
    /// <summary>drive: "Z:". Null: a drive of its own, or no such drive. Asks no server.</summary>
    public static string? Of(string drive)
    {
        Span<char> text = stackalloc char[2048];
        uint length = (uint)text.Length;
        var mapped = PInvoke.WNetGetConnection(drive, text, ref length);
        if (mapped == WIN32_ERROR.NO_ERROR) return Text(text);
        // (a kept mapping that is not connected, as right after the PC's start: its target is in the user's settings only)
        if (mapped == WIN32_ERROR.ERROR_CONNECTION_UNAVAIL) return Registry.GetValue(@"HKEY_CURRENT_USER\Network\" + drive[..1], "RemotePath", null) as string;
        const string Substituted = @"\??\";
        return PInvoke.QueryDosDevice(drive, text) > 0 && Text(text) is var device && device.StartsWith(Substituted, StringComparison.Ordinal)
            ? device[Substituted.Length..] is var path && path.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + path[4..] : path
            : null;
    }

    private static string Text(Span<char> text) => new(text[..Math.Max(0, text.IndexOf('\0'))]);
}
