using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Sw = System.Windows;
using SwInput = System.Windows.Input;

namespace Axicultus;

// Esc while a handle that sizes the window's parts is dragged with the mouse (a118 the item settings panel's edge, a119 all):
// it cancels that drag and does nothing else, nor do that press's repeats. The keyboard hook asks first (WireMediaKeys), then
// the window with the keyboard: the main window's and the show window's ProcessCmdKey, the caption tab's CaptionTabKey (an
// ElementHost gives WPF a key before the main window sees it).
public partial class FrmMain
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetCapture();

    private bool _escCancelledDrag; // (that press is held still, as far as known)

    internal bool EscCancelsTheDrag(bool repeat)
    {
        // (With no hook a SplitContainer has taken the press itself: it still has the mouse when the repeats come here.)
        bool tookThePress = repeat && HeldSplitContainer() != null;
        if (CancelSplitterDrag() || tookThePress) return _escCancelledDrag = true;
        return _escCancelledDrag &= repeat;
    }

    // From the hook: posted, as all its work. It takes the key from Windows, so a SplitContainer's own Esc never comes.
    private bool PostCancelDrag()
    {
        if (RunningSplitterDrag() == null) return false;
        splitContainerMain.BeginInvoke(() => CancelSplitterDrag());
        return true;
    }

    private bool CancelSplitterDrag()
    {
        var cancel = RunningSplitterDrag();
        cancel?.Invoke();
        if (HeldSplitContainer() is { } split) split.Capture = false; // (over: its own cancel keeps the mouse)
        return cancel != null;
    }

    private static SplitContainer HeldSplitContainer() => Control.FromHandle(GetCapture()) as SplitContainer;

    // What cancels the drag that runs; null when none does.
    private Action RunningSplitterDrag()
    {
        if (_settingsGrip is { Dragging: true }) return () => _settingsGrip.CancelDrag();
        if (_gripFrom != null) return CancelNextSlidesDrag;
        // A SplitContainer's drag has a message filter that takes every key and cancels on Esc: asked with a key that is none.
        if (HeldSplitContainer() is { } split && FilterKey(split, 0x101 /* WM_KEYUP */, Keys.None))
            return () => FilterKey(split, 0x100 /* WM_KEYDOWN */, Keys.Escape);
        // The caption tab's (WPF). Not the scroll bars and sliders there.
        if (_captionTabHost != null && SwInput.Mouse.Captured is Sw.Controls.GridSplitter { IsDragging: true } splitter)
            return () => CancelGridSplitter(splitter);
        return null;
    }

    private static bool FilterKey(Control target, int message, Keys key)
    {
        var msg = Message.Create(target.Handle, message, (nint)(int)key, 0);
        return Application.FilterMessage(ref msg);
    }

    // Its own Esc puts the rows back but goes on dragging; CancelDrag ends the drag but leaves the rows.
    private static void CancelGridSplitter(Sw.Controls.GridSplitter splitter)
    {
        if (Sw.PresentationSource.FromVisual(splitter) is { } source)
            splitter.RaiseEvent(new SwInput.KeyEventArgs(SwInput.Keyboard.PrimaryDevice, source, 0, SwInput.Key.Escape) { RoutedEvent = SwInput.Keyboard.KeyDownEvent });
        splitter.CancelDrag();
    }
}
