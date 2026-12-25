using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Sw = System.Windows;
using SwInput = System.Windows.Input;

namespace Axicultus;

// Esc while a handle that sizes the window's parts is dragged with the mouse (a118 the item settings panel's edge, a119 all),
// or in a drag and drop (a121): it cancels that drag and does nothing else, nor do that press's repeats. The keyboard hook asks first (WireMediaKeys), then
// the window with the keyboard: the main window's and the show window's ProcessCmdKey, the caption tab's CaptionTabKey (an
// ElementHost gives WPF a key before the main window sees it).
public partial class FrmMain
{
    [DllImport("user32.dll")]
    private static extern IntPtr GetCapture();

    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostKey(IntPtr window, int message, IntPtr key, IntPtr info);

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

    // ---- drag and drop (a121) ----

    private Control _dragSource; // the list or text dragged from while the drag and drop runs

    // All drags this window starts: Windows' own loop, which returns when the drag ends. It runs the drop's own work too, which
    // can be long (a PowerPoint file's slides): the drag is over when it is let go, and Esc is the show's again.
    private void DragAndDrop(Control source, object data)
    {
        void LetGo(object sender, QueryContinueDragEventArgs e)
        {
            if (e.Action == DragAction.Drop) _dragSource = null;
        }

        _dragSource = source;
        source.QueryContinueDrag += LetGo;
        try
        {
            source.DoDragDrop(data, DragDropEffects.Link);
        }
        finally
        {
            source.QueryContinueDrag -= LetGo;
            _dragSource = null;
            _escCancelledDrag = true; // (Windows' loop had the press, if Esc ended it: its repeats come here; a new press is a new one)
        }
    }

    // That loop ends a drag on the key's own message, and the hook may have taken it, or another window has the keyboard: one more,
    // as a repeat (should the drag have ended meanwhile, it does nothing).
    private static void CancelDragAndDrop(Control source)
    {
        if (!source.IsDisposed) PostKey(source.Handle, 0x100 /* WM_KEYDOWN */, (IntPtr)(int)Keys.Escape, 1 << 30);
    }

    private bool _otherDragOver; // another program's drag (a file from Explorer) is over this window

    // From the constructor: the parts that take a drop, and the window itself, which takes none (no effect is offered) and only
    // hears of a drag over its other parts.
    private void WatchOtherProgramsDrags(params Control[] targets)
    {
        foreach (var target in targets)
        {
            target.AllowDrop = true;
            target.DragEnter += (_, _) => _otherDragOver = _dragSource == null;
            target.DragLeave += (_, _) => _otherDragOver = false;
            target.DragDrop += (_, _) => _otherDragOver = false;
        }
    }

    // A program that died in its drag never says that it left: no drag without a button down now, nor with one held on a part
    // of this window (it has the mouse then).
    private bool OtherProgramsDrag() => _otherDragOver = _otherDragOver
        && (HookManager.Platform.AsyncState(Keys.LButton) < 0 || HookManager.Platform.AsyncState(Keys.RButton) < 0)
        && Control.FromChildHandle(GetCapture()) == null;

    // What cancels the drag that runs; null when none does.
    private Action RunningSplitterDrag()
    {
        if (_settingsGrip is { Dragging: true }) return () => _settingsGrip.CancelDrag();
        if (_gripFrom != null) return CancelNextSlidesDrag;
        if (_dragSource is { } source) return () => CancelDragAndDrop(source);
        if (OtherProgramsDrag()) return () => { }; // (that program has the key and ends its drag)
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
