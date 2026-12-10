using System;
using System.Windows.Forms;

namespace Axicultus;

/// <summary>
/// a066: while a collapsed panel is open over the live area (peek), a press outside it closes it. In the client area the
/// press is swallowed, with its release and the second press of a double click, so the closing click picks or sends
/// nothing (a worship row is picked on the release and sent on a double click). On the title bar it is not swallowed:
/// the window can still be moved. Installed for the window's life; with no peek open every message passes.
/// </summary>
/// <param name="outside">For the window a press went to: true outside the open peek, false inside it, null when no peek is
/// open or the window is not the main window's (a drop-down list, another form).</param>
/// <param name="close">Closes the peek.</param>
internal sealed class PeekClickFilter(Func<IntPtr, bool?> outside, Action close) : IMessageFilter
{
    private const int WM_NCLBUTTONDOWN = 0xA1, WM_NCRBUTTONDOWN = 0xA4;
    private int _swallowRelease; // the release message of the swallowed press (0: none)
    private long _swallowDoubleUntil;

    internal Func<long> Clock { get; init; } = () => Environment.TickCount64;

    public bool PreFilterMessage(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x201 or 0x204 or 0x207: // left, right, middle press
                _swallowRelease = 0; // (a release that went to another window is not waited for)
                return SwallowOutside(m.HWnd, m.Msg + 1);
            case 0x203 or 0x206 or 0x209: // the second press of a double click
                if (Clock() < _swallowDoubleUntil)
                {
                    _swallowRelease = m.Msg - 1;
                    return true;
                }
                _swallowRelease = 0;
                return SwallowOutside(m.HWnd, m.Msg - 1);
            case 0x202 or 0x205 or 0x208: // release
                if (m.Msg != _swallowRelease) return false;
                _swallowRelease = 0;
                return true;
            case WM_NCLBUTTONDOWN or WM_NCRBUTTONDOWN:
                if (outside(m.HWnd) == true) close();
                return false;
            default:
                return false;
        }
    }

    private bool SwallowOutside(IntPtr window, int release)
    {
        if (outside(window) != true) return false;
        close();
        _swallowRelease = release;
        _swallowDoubleUntil = Clock() + SystemInformation.DoubleClickTime;
        return true;
    }
}
