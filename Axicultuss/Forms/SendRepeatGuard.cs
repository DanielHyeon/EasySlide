using System;
using System.Windows.Forms;

namespace Axicultus;

/// <summary>
/// a066: F11, Shift+F11 and the buttons on their paths send an item and move on, so a double press or a held key sent
/// several items in a row. One send per press: a second within <see cref="Window"/> ms of the last send's end (a send can
/// take a while) is dropped. One guard per direction: a quick correction the other way (F11, then Shift+F11) is not.
/// A press that sends nothing opens no window. The held key's repeats are dropped before (IsAutoRepeat).
/// </summary>
internal sealed class SendRepeatGuard(Func<long> clock)
{
    internal const int Window = 500;
    private long? _last;
    private bool _running;

    /// <summary>A send is running (work that must not run inside one waits).</summary>
    internal bool Running => _running;

    /// <summary>
    /// Runs the send unless one ended less than <see cref="Window"/> ms ago or is running. send returns whether it sent
    /// something (a send that throws counts as one). False when dropped or nothing was sent.
    /// </summary>
    internal bool Run(Func<bool> send)
    {
        if (_running || clock() - _last < Window) return false;
        _running = true;
        bool? sent = null;
        try { sent = send(); }
        finally
        {
            _running = false;
            if (sent != false) _last = clock();
        }
        return sent == true;
    }

    /// <summary>A key-down that Windows repeats for a held key (bit 30 of lParam: the key was already down).</summary>
    internal static bool IsAutoRepeat(Message message) =>
        message.Msg is 0x100 or 0x104 && ((long)message.LParam & (1L << 30)) != 0;
}
