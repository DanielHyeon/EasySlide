using System;
using System.Threading;
using System.Threading.Tasks;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Axicultus.Wpf.Captions;

/// <summary>What the caption tab takes from the listener (a test puts a stand-in in its place).</summary>
internal interface ISingingListener : IDisposable
{
    /// <summary>The caption now and the one after it ("" when none, or when there is nothing to follow).</summary>
    void Listen(string lyrics, string next);

    /// <summary>
    /// The part of the caption sung so far (0 to 1), each time it changes, and which caption it is of: the count of
    /// <see cref="Listen"/> calls so far (a progress raised just before another caption was told is the last one's).
    /// May be raised on any thread.
    /// </summary>
    event Action<double, int>? Progress;

    /// <summary>The listening ended by itself (the device was removed, the recognizer failed). May be raised on any thread.</summary>
    event Action<Exception>? Failed;
}

/// <summary>
/// Listens to Windows' default recording device and follows the singing through the caption (a056). The sound is read
/// and recognized on a thread of its own; <see cref="Progress"/> and <see cref="Failed"/> are raised there.
/// </summary>
internal sealed class SingingListener : ISingingListener
{
    private readonly SingingTracker _tracker;
    private readonly WasapiCapture _capture;
    private readonly BufferedWaveProvider _captured;
    private readonly ISampleProvider _sound; // what was captured, one channel at the tracker's rate
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _work;
    private readonly Lock _gate = new(); // the tracker: fed on the worker thread, told the caption on the UI thread

    private int _caption; // how many captions were told (under _gate)

    public event Action<double, int>? Progress;
    public event Action<Exception>? Failed;

    /// <param name="folder">The folder of the models (<see cref="SingingModels"/>).</param>
    /// <param name="capture">The device to listen to (a check of this class gives its own); null: Windows' default recording device.</param>
    internal SingingListener(string folder, WasapiCapture? capture = null)
    {
        // shortcut: the default recording device only; add a device choice if the PC's default cannot be the song's sound.
        _capture = capture ?? new WasapiCapture(); // (throws a COMException when Windows has no recording device)
        try
        {
            _tracker = new SingingTracker(folder);
            _captured = new BufferedWaveProvider(_capture.WaveFormat, TimeSpan.FromSeconds(30)) { ReadFully = false, DiscardOnBufferOverflow = true };
            var source = _captured.ToSampleProvider();
            // (more than two channels, an audio interface: its first)
            var one = source.WaveFormat.Channels switch { 1 => source, 2 => source.ToMono(), _ => new MultiplexingSampleProvider([source], 1) };
            _sound = new WdlResamplingSampleProvider(one, SingingTracker.Rate);
            _capture.DataAvailable += (_, e) => _captured.AddSamples(e.Buffer, 0, e.BytesRecorded);
            _capture.RecordingStopped += (_, e) => { if (e.Exception != null) Failed?.Invoke(e.Exception); };
            _capture.StartRecording();
        }
        catch
        {
            _capture.Dispose();
            _tracker?.Dispose();
            throw;
        }
        _work = Task.Run(WorkAsync);
    }

    public void Listen(string lyrics, string next)
    {
        lock (_gate)
        {
            _caption++;
            _tracker.Listen(lyrics, next);
        }
    }

    private async Task WorkAsync()
    {
        var samples = new float[SingingTracker.Rate / 5];
        (double Sung, int Caption) told = (-1, 0);
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                int read = _sound.Read(samples, 0, samples.Length);
                if (read == 0) { await Task.Delay(50, _stop.Token); continue; }
                (double Sung, int Caption) now;
                lock (_gate) now = (_tracker.Feed(samples.AsSpan(0, read)), _caption);
                if (now != told) Progress?.Invoke((told = now).Sung, now.Caption);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception error) { Failed?.Invoke(error); }
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _capture.StopRecording(); } catch (Exception error) { System.Diagnostics.Debug.WriteLine(error.Message); }
        _work.Wait(TimeSpan.FromSeconds(5)); // (a reading under way ends first: the recognizer is not freed under it)
        _capture.Dispose();
        if (_work.IsCompleted) _tracker.Dispose();
        _stop.Dispose();
    }
}
