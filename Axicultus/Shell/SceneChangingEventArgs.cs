using System;

namespace Axicultus.Wpf.Shell;

/// <summary>a124: the output's scene is about to change. IsOnScreen: the new one is neither hidden, black, cleared nor off.
/// IsStep: another item, slide or verse, not a setting or a text of the same one.</summary>
public sealed class SceneChangingEventArgs(bool isOnScreen, bool isStep) : EventArgs
{
    public bool IsOnScreen { get; } = isOnScreen;
    public bool IsStep { get; } = isStep;
}
