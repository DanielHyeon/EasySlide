using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using NAudio.CoreAudioApi;

namespace Harness;

// a126: when this process is first heard (the peak meter of its own audio session, so another program's sound does not
// count) and when the picture first moves at the middle of a screen. The test clip changes between blue and red every
// 0.23 s: a picture moves when two changes follow each other, so neither a first frame that stands still nor one left
// from the play before counts. Times are milliseconds from Start().
internal sealed class MediaStartMeter : IDisposable
{
    private readonly Thread _thread;
    private volatile bool _stop;
    private long _from, _sound = -1, _lastSound = -1, _picture = -1;
    private int _changes;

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
    internal long LastSound => Interlocked.Read(ref _lastSound);
    internal int Changes => Volatile.Read(ref _changes);

    internal void Start()
    {
        Interlocked.Exchange(ref _from, Stopwatch.GetTimestamp());
        Interlocked.Exchange(ref _sound, -1);
        Interlocked.Exchange(ref _lastSound, -1);
        Interlocked.Exchange(ref _picture, -1);
        Volatile.Write(ref _changes, 0);
    }

    private void Watch()
    {
        using var devices = new MMDeviceEnumerator();
        using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var middles = System.Windows.Forms.Screen.AllScreens.Select(s => (X: s.Bounds.Left + s.Bounds.Width / 2, Y: s.Bounds.Top + s.Bounds.Height / 2)).ToArray();
        var colours = new int[middles.Length]; // 1 blue, 2 red
        var changed = new long[middles.Length];
        long of = 0;
        nint screen = GetDC(0);
        try
        {
            while (!_stop)
            {
                long from = Interlocked.Read(ref _from);
                if (from != of) { of = from; Array.Clear(colours); Array.Fill(changed, long.MinValue / 2); }
                if (from != 0 && Peak(device) > 0.0005f && from == Interlocked.Read(ref _from))
                {
                    if (Sound < 0) Interlocked.Exchange(ref _sound, Now);
                    Interlocked.Exchange(ref _lastSound, Now);
                }
                for (int i = 0; from != 0 && i < middles.Length; i++)
                {
                    int colour = Colour(GetPixel(screen, middles[i].X, middles[i].Y));
                    if (colour == 0 || colour == colours[i] || from != Interlocked.Read(ref _from)) continue;
                    if (colours[i] != 0)
                    {
                        Interlocked.Increment(ref _changes);
                        if (Picture < 0 && Now - changed[i] < 450) Interlocked.Exchange(ref _picture, changed[i]);
                        changed[i] = Now;
                    }
                    colours[i] = colour;
                }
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

    private static int Colour(uint colour)
    {
        uint red = colour & 0xff, green = colour >> 8 & 0xff, blue = colour >> 16 & 0xff;
        return green > 100 ? 0 : red > 170 && blue < 90 ? 2 : blue > 170 && red < 90 ? 1 : 0;
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join();
    }

    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(nint dc, int x, int y);
}
