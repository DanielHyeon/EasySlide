using System;
using System.Threading.Tasks;

namespace Axicultus.Wpf.Media;

/// <summary>a140: the cameras' names for the operator's texts, read off the UI thread when they may have changed.</summary>
internal sealed class CameraList(Func<InputDevice[]> read, Action<InputDevice[]> show)
{
    private bool _reading, _changed;

    internal async Task ReadAsync()
    {
        _changed = true;
        if (_reading) return;
        _reading = true;
        try
        {
            while (_changed)
            {
                _changed = false;
                try { show(await Task.Run(read)); } // (inside the loop: a change that came during a failed read is read too)
                catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"[CAMERA] names not read: {ex.Message}"); }
            }
        }
        finally { _reading = false; }
    }
}
