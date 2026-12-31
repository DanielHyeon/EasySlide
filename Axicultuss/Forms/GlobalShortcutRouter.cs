using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Axicultus;

internal sealed class GlobalShortcutRouter(
    Func<Keys, bool> postFunction,
    Action<Keys, bool> postArrow,
    Action<MediaKeyAction> postMedia)
{
    internal void OnFunctionKey(object sender, KeyEventArgs e)
    {
        bool enabled = e.KeyCode switch
        {
            Keys.F7 => Gf.Shortcuts.GlobalF7,
            Keys.F8 => Gf.Shortcuts.GlobalF8,
            Keys.F9 => Gf.Shortcuts.GlobalF9,
            Keys.F10 => Gf.Shortcuts.GlobalF10,
            _ => false
        };
        if (enabled && postFunction(e.KeyCode) && e.KeyCode is Keys.F9 or Keys.F10)
            e.Handled = true;
    }

    /// <summary>
    /// Whether the keyboard is in a text box of the camera captions (FrmMain.Captions.cs): the arrow and media hooks leave
    /// the key to the typing then (a047 design 2g.3); the function-key hooks act as always.
    /// </summary>
    internal Func<bool> TypingInCaptions { get; set; } = () => false;

    /// <summary>
    /// Whether the ATEM settings window is the active window (FrmMain.Atem.cs): every key is that window's then (Down on its
    /// choices, Esc to close it), so the arrow and media hooks leave it alone, as for <see cref="TypingInCaptions"/>.
    /// </summary>
    internal Func<bool> InAtemSettings { get; set; } = () => false;

    /// <summary>
    /// Whether a collapsed panel of the main window is open over the live area (a066 peek, FrmMain.LiveView.Peek.cs): Esc
    /// closes it then, so the media hook does not also stop the video with it. The other keys act as always.
    /// </summary>
    internal Func<bool> InPeek { get; set; } = () => false;

    private bool Typing => TypingInCaptions() || InAtemSettings(); // (the keys are another window's or a text's)

    internal void OnArrowKey(object sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Up or Keys.Down && !Typing &&
            (Gf.Shortcuts.GlobalArrow || (e.Control && Gf.Shortcuts.GlobalCtrlArrow)))
            postArrow(e.KeyCode, e.Control);
    }

    /// <summary>Whose window has the keyboard (FrmMain.MediaPlayer.cs).</summary>
    internal Func<KeyboardFront> Front { get; set; } = () => KeyboardFront.App;

    /// <summary>Whether a video's player window is over the audience output.</summary>
    internal Func<bool> VideoOnScreen { get; set; } = () => false;

    /// <summary>Whether the live item is a video that plays or is paused: it has the player's keys, but not while another
    /// program is in front (S typed there must not stop the service's video).</summary>
    internal Func<bool> LiveVideoPlaying { get; set; } = () => false;

    /// <summary>The same, also for one that stands still there: Space and Enter play it again, S and M are its too, Esc is not (a141).</summary>
    internal Func<bool> LiveVideoShown { get; set; } = () => false;

    internal Func<bool> ShowRunning { get; set; } = () => false;

    /// <summary>Whether the keyboard is in a text box of this app: Space, Enter, S, M and Esc are the text's then.</summary>
    internal Func<bool> TypingText { get; set; } = () => false;

    /// <summary>Esc while a splitter is dragged (FrmMain.SplitterDrag.cs): whether it cancelled the drag. It does nothing else
    /// then, whoever has the keyboard.</summary>
    internal Func<bool> CancelsADrag { get; set; } = () => false;

    // The keys held down now, and whether the press was taken from the focused window: its repeats do nothing more, and its
    // release is taken too (the live panels act on the release).
    private readonly Dictionary<Keys, bool> _held = [];

    /// <summary>
    /// The hook starts anew: a release it did not see is forgotten. A key that is down already (the Enter that started the
    /// video) went to a window: its repeats are no new press and its release is that window's.
    /// </summary>
    internal void ForgetHeldKeys()
    {
        _held.Clear();
        foreach (var key in new[] { Keys.Escape, Keys.Space, Keys.Enter, Keys.S, Keys.M })
            if (HookManager.Platform.AsyncState(key) < 0) _held[key] = false;
    }

    /// <summary>
    /// A key on its way to any window (a116). One that acts here is taken from this app's windows and from the live deck's
    /// slide show, so one press is one action; another program keeps its key.
    /// </summary>
    internal void OnMediaKeyDown(object sender, KeyEventArgs e)
    {
        if (_held.TryGetValue(e.KeyCode, out bool taken))
        {
            e.Handled |= taken;
            return;
        }
        var front = KeyboardFront.Other;
        var action = MediaKeyAction.None;
        bool dragCancelled = false;
        if (e.KeyCode is Keys.Escape or Keys.Space or Keys.Enter or Keys.S or Keys.M)
        {
            front = Front();
            dragCancelled = e.KeyData == Keys.Escape && CancelsADrag();
            if (!dragCancelled) action = MediaAction(e.KeyData, front);
        }
        if (action != MediaKeyAction.None) postMedia(action);
        taken = (dragCancelled || action != MediaKeyAction.None) && front != KeyboardFront.Other;
        _held[e.KeyCode] = taken;
        e.Handled |= taken;
    }

    internal void OnMediaKeyUp(object sender, KeyEventArgs e)
    {
        if (_held.Remove(e.KeyCode, out bool taken)) e.Handled |= taken;
    }

    // Esc for the show or a sound file in this app's own windows is not decided here but where it arrives (FrmMain.ProcessCmdKey,
    // the show window): an open menu, dialog or search keeps its Esc.
    private MediaKeyAction MediaAction(Keys keyData, KeyboardFront front) => keyData switch
    {
        MediaKeys.SoundPausePlay when front != KeyboardFront.Other => MediaKeyAction.SoundPausePlay,
        MediaKeys.SoundStop when front != KeyboardFront.Other => MediaKeyAction.StopSound,
        Keys.Escape when !Typing && !TypingText() && !InPeek() => MediaKeys.ForEsc(AVideoHasTheKeys(front), front == KeyboardFront.LiveDeck && ShowRunning(), soundFile: false),
        Keys.Space or Keys.Enter or Keys.S or Keys.M when !Typing && !TypingText() && (AVideoHasTheKeys(front) || (front != KeyboardFront.Other && LiveVideoShown())) => MediaKeys.ForPlayer(keyData),
        _ => MediaKeyAction.None,
    };

    private bool AVideoHasTheKeys(KeyboardFront front) => VideoOnScreen() || front != KeyboardFront.Other && LiveVideoPlaying();
}
