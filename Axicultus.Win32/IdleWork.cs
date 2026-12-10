using System;
using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Axicultus.Interop;

/// <summary>Work done on the UI thread a piece at a time between the operator's input (a070: the next slides'
/// thumbnails in both apps).</summary>
public static class IdleWork
{
    private const QUEUE_STATUS_FLAGS Waiting = QUEUE_STATUS_FLAGS.QS_KEY | QUEUE_STATUS_FLAGS.QS_MOUSEBUTTON
        | QUEUE_STATUS_FLAGS.QS_HOTKEY;

    /// <summary>A key, a mouse button or a hot key waits in this thread's queue. Mouse moves, raw input and sent
    /// messages do not count: the apps' low-level mouse hook turns every mouse move into a message sent to this thread.</summary>
    public static bool InputWaiting() => ((PInvoke.GetQueueStatus(Waiting) >> 16) & (uint)Waiting) != 0;

    /// <summary>Steps one after another while <paramref name="mayStart"/> allows the next: the first always (when
    /// allowed), each further one only within <paramref name="budget"/> and with no input waiting, so a key waits for
    /// one step at most. A step returns false when there is nothing left. Returns how many ran.</summary>
    public static int Run(Func<bool> mayStart, Func<bool> step, TimeSpan budget, Func<bool> inputWaiting)
    {
        long started = Stopwatch.GetTimestamp();
        int ran = 0;
        while (mayStart())
        {
            ran++;
            if (!step() || Stopwatch.GetElapsedTime(started) >= budget || inputWaiting()) break;
        }
        return ran;
    }
}
