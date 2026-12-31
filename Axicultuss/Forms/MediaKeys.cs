using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Axicultus.Module;

namespace Axicultus;

/// <summary>What one press of a media key, or of Esc, does (a116). StopPlaying stops a sound file too, CloseVideo a video only; a sent video's window stays up, the operator's own goes along (a141).</summary>
internal enum MediaKeyAction { None, PausePlay, StopPlaying, Mute, CloseVideo, EndShow, SoundPausePlay, StopSound }

/// <summary>Whose window has the keyboard: one of this app's, PowerPoint's slide show of the live deck, or another program's.</summary>
internal enum KeyboardFront { App, LiveDeck, Other }

/// <summary>
/// The keys the main window used itself on their press. Windows and the hook see the release (swallowed there, Windows would
/// go on believing the key is down and call the next press a repeat); only the focused control does not: the live panels step on it.
/// </summary>
internal sealed class UsedKeys
{
    private readonly HashSet<Keys> _used = [];

    internal void Pressed(Keys key, bool used)
    {
        if (used) _used.Add(key);
        else _used.Remove(key);
    }

    /// <summary>Whether this release belongs to a press that was used.</summary>
    internal bool Released(Keys key) => _used.Remove(key);
}

/// <summary>a116: the key rules, the same in the WPF app. The global hook, the main window and its panels all ask here.</summary>
internal static class MediaKeys
{
    /// <summary>A sound file's own keys (and a live item's own sound's). They do nothing to a video.</summary>
    internal const Keys SoundPausePlay = Keys.Control | Keys.M;
    internal const Keys SoundStop = Keys.Control | Keys.Shift | Keys.M;

    /// <summary>Esc acts on what the audience sees: the video over the output, else the show (its sound ends with it), else a sound file.</summary>
    internal static MediaKeyAction ForEsc(bool videoOnScreen, bool showRunning, bool soundFile) =>
        videoOnScreen ? MediaKeyAction.CloseVideo : showRunning ? MediaKeyAction.EndShow : soundFile ? MediaKeyAction.StopSound : MediaKeyAction.None;

    /// <summary>The player's keys: while a video is on screen, or a sound file plays with no show. In a show a sound file leaves them to the slides.</summary>
    internal static MediaKeyAction ForPlayer(Keys keyData) => keyData switch
    {
        Keys.Space or Keys.Enter => MediaKeyAction.PausePlay,
        Keys.S => MediaKeyAction.StopPlaying,
        Keys.M => MediaKeyAction.Mute,
        _ => MediaKeyAction.None,
    };

    /// <summary>
    /// Whose window is in front. PowerPoint's editing window is another program's: Ctrl+M is its new slide.
    /// </summary>
    internal static KeyboardFront FrontOf(nint window, nint[] slideShows, bool ownWindow) =>
        window == 0 ? KeyboardFront.Other
        : Array.IndexOf(slideShows, window) >= 0 ? KeyboardFront.LiveDeck
        : ownWindow ? KeyboardFront.App : KeyboardFront.Other;

    /// <summary>Space is the next slide, as Down. A deck keeps its own Space: it also plays the clicks left on the last slide.</summary>
    internal static KeyDirection StepOf(string itemType, KeyDirection direction) =>
        direction == KeyDirection.SpaceOne && itemType != "P" ? KeyDirection.NextOne : direction;
}
