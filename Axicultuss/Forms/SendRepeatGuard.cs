using System;
using System.Windows.Forms;

namespace Axicultus;

/// <summary>
/// a066: F11, Shift+F11 and the buttons on their paths send an item and move on, so a double press or a held key sent
/// several items in a row. One send per press: a second within <see cref="Window"/> ms of the last send ends (a send can
/// take a while: the window counts from its end) is dropped. The held key's repeats are dropped before (IsAutoRepeat).
/// </summary>
internal sealed class SendRepeatGuard(Func<long> clock)
{
    internal const int Window = 500;
    private long? _last;

    /// <summary>Runs the send unless one ended less than <see cref="Window"/> ms ago (or is running). False when dropped.</summary>
    internal bool Run(Action send)
    {
        long now = clock();
        if (now - _last < Window) return false;
        _last = now;
        try { send(); }
        finally { _last = clock(); }
        return true;
    }

    /// <summary>A key-down that Windows repeats for a held key (bit 30 of lParam: the key was already down).</summary>
    internal static bool IsAutoRepeat(Message message) =>
        message.Msg is 0x100 or 0x104 && ((long)message.LParam & (1L << 30)) != 0;
}
