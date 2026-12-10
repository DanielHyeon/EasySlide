using System;
using System.Windows.Forms;

namespace Axicultus;

internal sealed class GlobalShortcutRouter(
    Func<Keys, bool> postFunction,
    Action<Keys, bool> postArrow,
    Action<Keys> postMedia)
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

    internal void OnMediaKey(Keys key)
    {
        if (key is Keys.Escape or Keys.Space or Keys.Enter or Keys.S or Keys.M && !Typing && !(key == Keys.Escape && InPeek()))
            postMedia(key);
    }
}
