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
            Keys.F7 => Gf.GlobalHookKey_F7,
            Keys.F8 => Gf.GlobalHookKey_F8,
            Keys.F9 => Gf.GlobalHookKey_F9,
            Keys.F10 => Gf.GlobalHookKey_F10,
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

    internal void OnArrowKey(object sender, KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Up or Keys.Down && !TypingInCaptions() &&
            (Gf.GlobalHookKey_Arrow || (e.Control && Gf.GlobalHookKey_CtrlArrow)))
            postArrow(e.KeyCode, e.Control);
    }

    internal void OnMediaKey(Keys key)
    {
        if (key is Keys.Escape or Keys.Space or Keys.Enter or Keys.S or Keys.M && !TypingInCaptions())
            postMedia(key);
    }
}
