using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;

namespace Harness;

// a126: when this process is first heard (the peak meter of its own audio session, so another program's sound does not
// count) and when the test clip is first red at the middle of a screen. The clip is blue for its first 0.23 s: a clip of one
// colour would hide a picture that stands still after its first frame (a126). Times are milliseconds from Start().
internal sealed class MediaStartMeter : IDisposable
{
    private readonly Thread _thread;
    private volatile bool _stop;
    private long _from, _sound = -1, _picture = -1;

    internal static string Clip => Sample("clip.mp4");
    internal static string Tone => Sample("tone.mp3");
    // A126_MEDIA: another folder with a clip.mp4 and a tone.mp3 in it (longer ones, the user's own).
    private static string Sample(string name) => Path.Combine(Environment.GetEnvironmentVariable("A126_MEDIA") is { Length: > 0 } folder
        ? folder : Path.Combine(AppContext.BaseDirectory, "Media"), name);

    internal MediaStartMeter()
    {
        _thread = new Thread(Watch) { IsBackground = true, Name = "media start meter" };
        _thread.Start();
    }

    internal long Now => (long)Stopwatch.GetElapsedTime(Interlocked.Read(ref _from)).TotalMilliseconds;
    internal long Sound => Interlocked.Read(ref _sound);
    internal long Picture => Interlocked.Read(ref _picture);

    internal void Start()
    {
        Interlocked.Exchange(ref _from, Stopwatch.GetTimestamp());
        Interlocked.Exchange(ref _sound, -1);
        Interlocked.Exchange(ref _picture, -1);
    }

    private void Watch()
    {
        using var devices = new MMDeviceEnumerator();
        using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var middles = System.Windows.Forms.Screen.AllScreens.Select(s => (X: s.Bounds.Left + s.Bounds.Width / 2, Y: s.Bounds.Top + s.Bounds.Height / 2)).ToArray();
        nint screen = GetDC(0);
        try
        {
            while (!_stop)
            {
                long from = Interlocked.Read(ref _from);
                if (from != 0 && Sound < 0 && Peak(device) > 0.0005f && from == Interlocked.Read(ref _from)) Interlocked.Exchange(ref _sound, Now);
                if (from != 0 && Picture < 0 && middles.Any(m => IsRed(GetPixel(screen, m.X, m.Y))) && from == Interlocked.Read(ref _from)) Interlocked.Exchange(ref _picture, Now);
                Thread.Sleep(5);
            }
        }
        finally { _ = ReleaseDC(0, screen); }
    }

    private static float Peak(MMDevice device)
    {
        float peak = 0;
        try
        {
            device.AudioSessionManager.RefreshSessions();
            var sessions = device.AudioSessionManager.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                using var session = sessions[i];
                if (session.GetProcessID == Environment.ProcessId) peak = Math.Max(peak, session.AudioMeterInformation.MasterPeakValue);
            }
        }
        catch (COMException) { } // (a session that ends while it is read)
        return peak;
    }

    private static bool IsRed(uint colour) => (colour & 0xff) > 170 && (colour >> 8 & 0xff) < 90 && (colour >> 16 & 0xff) < 90;

    public void Dispose()
    {
        _stop = true;
        _thread.Join();
    }

    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(nint dc, int x, int y);
}
