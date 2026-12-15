using System;

namespace Axicultus.Module;

/// <summary>
/// An app's hold on the on-air mark (<see cref="OnAirMark"/>): <see cref="Set"/> with whether any audience-facing output is
/// on now; the mark is taken when the first one comes on and let go when the last one goes off, and on Dispose. A failure to
/// take the mark is told to <c>failed</c> and never thrown: a show is never stopped for it. Use on the UI thread.
/// </summary>
public sealed class OnAirSwitch : IDisposable
{
    private readonly string _name;
    private readonly Action<Exception>? _failed;
    private IDisposable? _held;

    /// <param name="name">The mark's name; a test gives one of its own, so it never meets a real app's mark.</param>
    /// <param name="failed">Told when the mark cannot be taken or let go (the app's log).</param>
    public OnAirSwitch(string name = OnAirMark.Name, Action<Exception>? failed = null)
    {
        _name = name;
        _failed = failed;
    }

    /// <summary>Whether this app holds the mark now.</summary>
    public bool Held => _held != null;

    public void Set(bool onAir)
    {
        try
        {
            if (onAir && _held == null) _held = OnAirMark.Hold(_name);
            else if (!onAir && _held != null)
            {
                var held = _held;
                _held = null;
                held.Dispose();
            }
        }
        catch (Exception error)
        {
            try { _failed?.Invoke(error); }
            catch { } // (a log that cannot be written is no reason to stop)
        }
    }

    public void Dispose() => Set(false);
}
