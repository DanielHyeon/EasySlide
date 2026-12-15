using System;
using System.Threading;

namespace Axicultus.Module;

/// <summary>
/// The on-air mark other programs can see: a named mutex an app holds open while its output is on. Its existence is the
/// signal (who owns it does not matter). When the app closes the handle, or dies, Windows closes it and the mark is gone.
/// The service preparation server refuses to change files while it exists.
/// </summary>
public static class OnAirMark
{
    public const string Name = @"Local\Axicultus.ShowOnAir";

    /// <summary>Opens (or creates) the mark and keeps it until disposed. The handle is not owned, only held.</summary>
    public static IDisposable Hold() => Hold(Name);

    /// <summary>Whether a program holds the mark now. The handle this opens is closed at once.</summary>
    public static bool Exists() => Exists(Name);

    // Tests use a name of their own, so a test run never meets a real app's mark on this PC.
    internal static IDisposable Hold(string name) => new Mutex(false, name);

    internal static bool Exists(string name)
    {
        try
        {
            if (!Mutex.TryOpenExisting(name, out var mark)) return false;
            mark.Dispose();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            return true; // it exists, under rights this process does not have
        }
    }
}
