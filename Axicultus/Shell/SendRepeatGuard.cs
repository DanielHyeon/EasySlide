using System;
using System.Threading.Tasks;

namespace Axicultus.Wpf.Shell;

/// <summary>
/// a066 (a065 mirror): F11, Shift+F11 and the buttons on their paths send an item and move on, so a double press sent
/// several items in a row. One send per press: a press within <see cref="Window"/> ms of the end of the last send that
/// sent something, or while a send runs, is dropped. One guard per direction, so a quick correction the other way
/// (F11, then Shift+F11) is not. A held key's repeats are dropped by the window (KeyEventArgs.IsRepeat).
/// </summary>
internal sealed class SendRepeatGuard(Func<long> clock)
{
    internal const int Window = 500;
    private long? _last;
    private bool _running;

    /// <summary>A send is running (work that must not run inside one waits).</summary>
    internal bool Running => _running;

    /// <summary>
    /// Runs the send unless it is dropped. send returns whether it sent something (one that throws counts as one).
    /// False when dropped or when nothing was sent.
    /// </summary>
    internal async Task<bool> RunAsync(Func<Task<bool>> send)
    {
        if (_running || clock() - _last < Window) return false;
        _running = true;
        bool? sent = null;
        try { sent = await send().ConfigureAwait(true); }
        finally
        {
            _running = false;
            if (sent != false) _last = clock();
        }
        return sent == true;
    }
}
