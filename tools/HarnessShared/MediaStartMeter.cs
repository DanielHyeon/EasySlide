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
// Any other file (anyPicture): the middle half of each screen that is not the main one (the player of another program: of its
// window) is read about every 15 ms; the picture moves from the first of four changes with less than 0.2 s between them. A change:
// 1 % of the sampled pixels differ by more than 6 of 255. A slow fade or a still title at the file's start counts as not moving.
internal sealed class MediaStartMeter : IDisposable
{
    private readonly Thread _thread;
    private volatile bool _stop;
    private long _from, _output = -1, _sound = -1, _lastSound = -1, _picture = -1;
    private int _changes;

    internal static string Clip => Sample("clip.mp4");
    internal static string Tone => Sample("tone.mp3");
    private static string Sample(string name) => Path.Combine(AppContext.BaseDirectory, "Media", name);

    // A126_MEDIA: a folder of other files (copies of the user's own); the phase measures each of them instead of its own list.
    internal static string[] Files => Environment.GetEnvironmentVariable("A126_MEDIA") is { Length: > 0 } folder ? Directory.GetFiles(folder) : [];

    // The next read of the file comes from the disk, as for a file not used since Windows started.
    internal static void ForgetCached(string file)
    {
        const FileOptions noBuffering = (FileOptions)0x20000000;
        using var _ = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 0, noBuffering);
    }

    // How long the file itself is silent at its start, for a player at this volume (0-1): the meter hears nothing before that.
    internal static long SilentStart(string file, float volume)
    {
        using var reader = new NAudio.Wave.MediaFoundationReader(file);
        var samples = NAudio.Wave.WaveExtensionMethods.ToSampleProvider(reader);
        var buffer = new float[reader.WaveFormat.SampleRate / 100 * reader.WaveFormat.Channels];
        for (long at = 0; at < 60_000; at += 10)
        {
            int read = samples.Read(buffer, 0, buffer.Length);
            if (read == 0) break;
            if (buffer.Take(read).Any(x => Math.Abs(x) * volume > 0.0005f)) return at;
        }
        return -1;
    }

    private readonly bool _anyPicture;
    private string? _player;
    private long _playerSound = -1;

    // The sound and the window of Windows' player for this file are watched from now on. False: it runs already (the user's).
    internal bool WatchPlayerOf(string file)
    {
        var name = new System.Text.StringBuilder(1024);
        int size = name.Capacity;
        if (AssocQueryStringW(0, 2, Path.GetExtension(file), null, name, ref size) != 0) return false;
        string player = Path.GetFileNameWithoutExtension(name.ToString());
        if (Process.GetProcessesByName(player).Length > 0) return false;
        Volatile.Write(ref _player, player);
        return true;
    }

    internal string? Player => Volatile.Read(ref _player);
    internal long PlayerSound => Interlocked.Read(ref _playerSound);
    internal Process[] PlayerProcesses => Player is { } player ? Process.GetProcessesByName(player) : [];

    // Only a player that this process started (its parent): one the user opens meanwhile has the same name and stays.
    internal void EndPlayer()
    {
        foreach (var process in PlayerProcesses.Where(p => Parent(p) == Environment.ProcessId)) { process.Kill(); process.WaitForExit(5000); }
        Volatile.Write(ref _player, null);
    }

    private static nint Parent(Process process)
    {
        var info = new nint[6]; // (PROCESS_BASIC_INFORMATION: the last one is the parent's id)
        try { return NtQueryInformationProcess(process.Handle, 0, info, info.Length * nint.Size, out _) == 0 ? info[5] : -1; }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return -1; } // (it ended, or is another user's)
    }

    internal MediaStartMeter(bool anyPicture = false)
    {
        _anyPicture = anyPicture;
        _thread = new Thread(Watch) { IsBackground = true, Name = "media start meter" };
        _thread.Start();
    }

    internal long Now => (long)Stopwatch.GetElapsedTime(Interlocked.Read(ref _from)).TotalMilliseconds;
    internal long Sound => Interlocked.Read(ref _sound);
    internal long Output => Interlocked.Read(ref _output); // what leaves the PC, after volume and mute; any other program's sound counts too
    internal long Picture => Interlocked.Read(ref _picture);
    internal long LastSound => Interlocked.Read(ref _lastSound);
    internal int Changes => Volatile.Read(ref _changes);
    private readonly System.Collections.Concurrent.ConcurrentQueue<long> _changeTimes = new();
    internal string ChangeTimes => string.Join(' ', _changeTimes.Take(25)); // (anyPicture)

    internal void Start()
    {
        Interlocked.Exchange(ref _from, Stopwatch.GetTimestamp());
        Interlocked.Exchange(ref _sound, -1);
        Interlocked.Exchange(ref _output, -1);
        Interlocked.Exchange(ref _playerSound, -1);
        Interlocked.Exchange(ref _lastSound, -1);
        Interlocked.Exchange(ref _picture, -1);
        Volatile.Write(ref _changes, 0);
        _changeTimes.Clear();
    }

    private void Watch()
    {
        using var devices = new MMDeviceEnumerator();
        using var device = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
        var middles = System.Windows.Forms.Screen.AllScreens.Select(s => (X: s.Bounds.Left + s.Bounds.Width / 2, Y: s.Bounds.Top + s.Bounds.Height / 2)).ToArray();
        var colours = new int[middles.Length]; // 1 blue, 2 red
        var changed = new long[middles.Length];
        var movement = System.Windows.Forms.Screen.AllScreens.Where(x => !x.Primary).Select(x => new Movement(Middle(x.Bounds))).ToArray();
        Movement? window = null;
        long of = 0;
        nint screen = GetDC(0);
        try
        {
            while (!_stop)
            {
                long from = Interlocked.Read(ref _from);
                if (from != of) { of = from; Array.Clear(colours); Array.Fill(changed, long.MinValue / 2); foreach (var m in movement) m.Reset(); window = null; }
                if (from != 0 && Output < 0 && device.AudioMeterInformation.MasterPeakValue > 0.0005f && from == Interlocked.Read(ref _from)) Interlocked.Exchange(ref _output, Now);
                if (from != 0 && Peak(device, [Environment.ProcessId]) > 0.0005f && from == Interlocked.Read(ref _from))
                {
                    if (Sound < 0) Interlocked.Exchange(ref _sound, Now);
                    Interlocked.Exchange(ref _lastSound, Now);
                }
                if (_anyPicture && from != 0)
                {
                    var players = PlayerProcesses;
                    if (players.Length > 0)
                    {
                        if (PlayerSound < 0 && Peak(device, [.. players.Select(p => p.Id)]) > 0.0005f) Interlocked.Exchange(ref _playerSound, Now);
                        nint handle = players.Select(p => p.MainWindowHandle).FirstOrDefault(h => h != 0);
                        if (handle != 0 && GetWindowRect(handle, out var at) && at.Right - at.Left > 200)
                        {
                            var middle = Middle(System.Drawing.Rectangle.FromLTRB(at.Left, at.Top, at.Right, at.Bottom));
                            if (window?.Area != middle) window = new Movement(middle);
                        }
                    }
                    foreach (var area in window is { } w ? [w] : Player != null ? [] : movement)
                    {
                        if (!area.Look(screen, Now) || from != Interlocked.Read(ref _from)) continue;
                        Interlocked.Increment(ref _changes);
                        _changeTimes.Enqueue(Now);
                        if (Picture < 0 && area.Run >= 4) Interlocked.Exchange(ref _picture, area.RunStart);
                    }
                }
                for (int i = 0; !_anyPicture && from != 0 && i < middles.Length; i++)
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

    private static float Peak(MMDevice device, int[] processes)
    {
        float peak = 0;
        try
        {
            device.AudioSessionManager.RefreshSessions();
            var sessions = device.AudioSessionManager.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                using var session = sessions[i];
                if (processes.Contains((int)session.GetProcessID)) peak = Math.Max(peak, session.AudioMeterInformation.MasterPeakValue);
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

    private static System.Drawing.Rectangle Middle(System.Drawing.Rectangle r) => new(r.X + r.Width / 4, r.Y + r.Height / 4, r.Width / 2, r.Height / 2);

    // One part of the desktop, read as 64 x 36 pixels.
    private sealed class Movement(System.Drawing.Rectangle area)
    {
        private const int Width = 64, Height = 36;
        private readonly System.Drawing.Bitmap _small = new(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
        private byte[]? _before;
        private long _last = long.MinValue / 2;
        internal System.Drawing.Rectangle Area => area;
        internal int Run { get; private set; }
        internal long RunStart { get; private set; }

        internal void Reset() { _before = null; _last = long.MinValue / 2; Run = 0; }

        internal bool Look(nint screen, long now)
        {
            using (var graphics = System.Drawing.Graphics.FromImage(_small))
            {
                nint dc = graphics.GetHdc();
                SetStretchBltMode(dc, 3); // (every 27th pixel or so as it is: the usual way joins them, and hides movement)
                StretchBlt(dc, 0, 0, Width, Height, screen, area.X, area.Y, area.Width, area.Height, 0x00CC0020);
                graphics.ReleaseHdc(dc);
            }
            var data = _small.LockBits(new(0, 0, Width, Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, _small.PixelFormat);
            var bytes = new byte[data.Stride * Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            _small.UnlockBits(data);
            var before = _before;
            _before = bytes;
            if (before == null) return false;
            int differ = 0;
            for (int i = 0; i < bytes.Length; i += 4)
                if (Math.Max(Math.Abs(bytes[i] - before[i]), Math.Max(Math.Abs(bytes[i + 1] - before[i + 1]), Math.Abs(bytes[i + 2] - before[i + 2]))) > 6) differ++;
            if (differ < Width * Height / 100) return false;
            if (now - _last < 200) Run++;
            else (Run, RunStart) = (1, now);
            _last = now;
            return true;
        }
    }

    public void Dispose()
    {
        _stop = true;
        _thread.Join();
    }

    [StructLayout(LayoutKind.Sequential)] private struct Edges { internal int Left, Top, Right, Bottom; }
    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(nint process, int what, nint[] info, int length, out int returned);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Edges edges);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(nint to, int x, int y, int width, int height, nint from, int fromX, int fromY, int fromWidth, int fromHeight, uint how);
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int AssocQueryStringW(int flags, int what, string extension, string? verb, System.Text.StringBuilder text, ref int size);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(nint dc, int x, int y);
}
