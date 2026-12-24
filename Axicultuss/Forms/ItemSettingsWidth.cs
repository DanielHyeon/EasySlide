namespace Axicultus;

/// <summary>a118: the open item settings panel's width. The same rule and test table as the WPF app's.</summary>
internal static class ItemSettingsWidth
{
    /// <summary>The width wanted (0: never dragged), at most the room, but never under the least.</summary>
    internal static int Shown(int wanted, int least, int room) => System.Math.Max(least, System.Math.Min(wanted, room));
}
