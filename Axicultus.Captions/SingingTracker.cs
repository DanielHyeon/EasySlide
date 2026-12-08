using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using SherpaOnnx;

namespace Axicultus.Wpf.Captions;

/// <summary>
/// Follows singing through a caption's lyrics (a056): sound in (16 kHz, one channel), the part of the lyrics sung out.
/// Silero VAD finds the stretches of voice, SenseVoice-Small reads them (on the CPU), <see cref="LyricsProgress"/>
/// compares what was read with the lyrics. Not thread safe: one caller at a time.
/// </summary>
internal sealed class SingingTracker : IDisposable
{
    internal const int Rate = 16000;
    private const int VadWindow = 512;
    /// <summary>A stretch of voice is read again when this much more of it has come.</summary>
    private const int ReadEvery = Rate;
    /// <summary>No caption is sung through in less (a turn right after a turn is the last caption's sound).</summary>
    private const int LeastSung = Rate * 2;

    private readonly VoiceActivityDetector _vad;
    private readonly OfflineRecognizer _recognizer;
    private readonly InputLevel _level = new();
    private readonly List<float> _tail = []; // the sound from _tailStart on: the stretch of voice not read for good yet
    private long _tailStart, _fed, _floor; // places in the sound, in samples since the tracker was made
    private int _vadFed, _unread; // samples of the tail given to the VAD; samples come since the tail was last read
    private readonly StringBuilder _heard = new(); // stretches of this caption read for good
    private string _reading = ""; // the stretch going on, as last read
    private string _lyrics = "", _next = "";
    private bool _began; // the next caption's beginning was heard: it keeps what was heard when it comes

    /// <param name="folder">The folder of the models (<see cref="SingingModels"/>).</param>
    internal SingingTracker(string folder)
    {
        var vad = new VadModelConfig { SampleRate = Rate, NumThreads = 1 };
        vad.SileroVad.Model = Path.Combine(folder, SingingModels.Vad);
        vad.SileroVad.Threshold = 0.3f; // (a voice over instruments scores lower than speech)
        vad.SileroVad.MinSilenceDuration = 0.4f;
        vad.SileroVad.MinSpeechDuration = 0.25f;
        vad.SileroVad.MaxSpeechDuration = 8; // (SenseVoice reads short stretches of singing better than long ones)
        vad.SileroVad.WindowSize = VadWindow;
        _vad = new VoiceActivityDetector(vad, 30);

        var config = new OfflineRecognizerConfig();
        config.ModelConfig.SenseVoice.Model = Path.Combine(folder, SingingModels.Speech);
        // shortcut: Korean only (an English song is read as Korean sounds and is not followed); read the language per
        // song if English songs are to be followed.
        config.ModelConfig.SenseVoice.Language = "ko";
        config.ModelConfig.SenseVoice.UseInverseTextNormalization = 0;
        config.ModelConfig.Tokens = Path.Combine(folder, SingingModels.Tokens);
        config.ModelConfig.NumThreads = 2;
        _recognizer = new OfflineRecognizer(config);
    }

    /// <summary>What was heard for the caption so far (shown while trying the feature out).</summary>
    internal string Heard => _heard + _reading;

    /// <summary>
    /// The caption now and the one after it ("" when none). What was heard before is forgotten, unless this caption is
    /// the one whose beginning was just heard.
    /// </summary>
    internal void Listen(string lyrics, string next)
    {
        bool carried = _began && lyrics == _next;
        (_lyrics, _next, _began) = (lyrics, next, false);
        if (carried) return;
        _heard.Clear();
        _reading = "";
        _floor = _fed;
        DropTail(_fed);
    }

    /// <summary>
    /// Takes the sound that came and tells the part of the caption sung so far (0 to 1; 1 when the next caption's
    /// beginning was heard).
    /// </summary>
    internal double Feed(ReadOnlySpan<float> samples)
    {
        _tail.AddRange(_level.Apply(samples));
        _fed += samples.Length;
        _unread += samples.Length;
        var window = new float[VadWindow];
        for (; _tail.Count - _vadFed >= VadWindow; _vadFed += VadWindow)
        {
            _tail.CopyTo(_vadFed, window, 0, VadWindow);
            _vad.AcceptWaveform(window);
        }
        // A stretch of voice ended (a pause, or its greatest length): read for good, and the tail starts after it.
        for (; !_vad.IsEmpty(); _vad.Pop())
        {
            var segment = _vad.Front();
            float[] voice = segment.Samples; // (copied out of the VAD by each reading of the property)
            int skip = (int)Math.Clamp(_floor - segment.Start, 0, voice.Length); // (sung before this caption)
            if (_lyrics.Length > 0 && voice.Length - skip >= Rate / 4) _heard.Append(Read(voice.AsSpan(skip))).Append(' ');
            // A caption not sung through keeps only the latest of what was heard: in ever more text, lyrics are found by chance.
            int most = Math.Max(80, 4 * _lyrics.Length);
            if (_heard.Length > most) _heard.Remove(0, _heard.Length - most);
            _reading = "";
            _unread = 0;
            DropTail(segment.Start + voice.Length);
        }
        if (!_vad.IsSpeechDetected())
        {
            // No voice: only the last moment is kept (the VAD starts a stretch a little before it hears the voice).
            _reading = "";
            DropTail(_fed - Rate / 2);
        }
        else if (_unread >= ReadEvery && _lyrics.Length > 0)
        {
            _unread = 0;
            _reading = Read(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_tail));
        }
        if (_lyrics.Length == 0 || _fed - _floor < LeastSung) return 0;
        string heard = Heard;
        if (_next.Length > 0 && LyricsProgress.Began(_next, _lyrics, heard)) { _began = true; return 1; }
        return LyricsProgress.Of(_lyrics, heard);
    }

    // The tail from place start on (never before the caption's own sound).
    private void DropTail(long start)
    {
        start = Math.Max(start, _floor);
        int drop = (int)Math.Clamp(start - _tailStart, 0, _tail.Count);
        // (whole VAD windows only: the VAD's own place in the sound stays in step with the tail's)
        drop -= drop % VadWindow;
        if (drop == 0) return;
        _tail.RemoveRange(0, drop);
        _tailStart += drop;
        _vadFed = Math.Max(0, _vadFed - drop);
    }

    private string Read(ReadOnlySpan<float> samples)
    {
        using var stream = _recognizer.CreateStream();
        // Passed where they are: the wrapper's AcceptWaveform(int, float[]) takes an array of exactly the samples, so
        // every read (once a second while a voice is heard) copied the whole stretch, up to 8.5 s or about 540 KB on
        // the large object heap. The native call takes a length and copies the samples during the call.
        AcceptWaveformOffline(stream.Handle, Rate, ref MemoryMarshal.GetReference(samples), samples.Length);
        _recognizer.Decode(stream);
        return stream.Result.Text;
    }

    // The call OfflineStream.AcceptWaveform makes (sherpa-onnx 2.0.3), with the length given apart from the samples.
    [DllImport("sherpa-onnx-c-api", EntryPoint = "SherpaOnnxAcceptWaveformOffline")]
    private static extern void AcceptWaveformOffline(IntPtr stream, int sampleRate, ref float samples, int n);

    public void Dispose()
    {
        _recognizer.Dispose();
        _vad.Dispose();
    }
}

/// <summary>
/// Brings quiet sound up before the VAD and the recognizer (a058): both miss a voice that comes in quiet (a microphone
/// far away, a low mixer level). The gain is set when the level is known and then held until the levelled sound leaves
/// a band. Sound is never made quieter: samples beyond ±1 are clipped, and a short loud sound above the level (a click,
/// a drum hit) may be clipped. The level is taken in frames of 0.1 s at fixed places in the sound, so the output does
/// not depend on how the sound is cut into calls.
/// </summary>
internal sealed class InputLevel
{
    /// <summary>The level the gain brings the sound to when it is set (room to double or halve before it moves again).</summary>
    private const float Target = 0.2f;
    /// <summary>Below this levelled sound the gain is set again (the tracker follows the reference recording down to about 0.1).</summary>
    private const float Low = 0.1f;
    /// <summary>Above this levelled sound the gain is set again (the peaks, about twice the level, start to clip).</summary>
    private const float High = 0.4f;
    /// <summary>Quiet sound is made no more than this much louder (10 brings a 1/10 input back to the reference recording; more only reads the noise floor).</summary>
    private const float MostGain = 10;
    /// <summary>The loud level falls by half in this much sound (a pause in the song does not bring the room up at once).</summary>
    private const int HalfLife = SingingTracker.Rate * 10;
    private const int Frame = SingingTracker.Rate / 10;
    /// <summary>The level is the least peak of this many last frames (a sound shorter than 0.2 s touches at most three).</summary>
    private const int Sustained = 4;
    private static readonly float FrameDecay = (float)Math.Pow(0.5, (double)Frame / HalfLife);

    private readonly float[] _peaks = new float[Sustained]; // the last frames' peaks
    private long _frames; // frames complete
    private int _inFrame; // samples of the frame under way
    private float _peak, _loud, _gain = 1; // (gain 1 until the level is known)

    /// <summary>The sound brought up (a new array: the caller's is not changed).</summary>
    internal float[] Apply(ReadOnlySpan<float> samples)
    {
        var level = new float[samples.Length];
        for (int i = 0; i < samples.Length; i++)
        {
            float sample = float.IsFinite(samples[i]) ? samples[i] : 0; // (a NaN ends the process in the native code)
            level[i] = Math.Clamp(sample * _gain, -1, 1);
            _peak = Math.Max(_peak, Math.Abs(sample));
            if (++_inFrame < Frame) continue;
            _peaks[_frames++ % Sustained] = _peak;
            (_peak, _inFrame) = (0, 0);
            if (_frames < Sustained) continue;
            _loud = Math.Max(_peaks.Min(), _loud * FrameDecay);
            // held while the levelled sound stays inside the band: a gain that moves with the song is read worse
            if (_frames == Sustained || _loud * _gain > High || _loud * _gain < Low)
                _gain = Math.Clamp(Target / _loud, 1, MostGain); // (silence: 0.2 / 0 is infinity, held to the most)
        }
        return level;
    }
}
