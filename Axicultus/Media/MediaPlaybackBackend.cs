using System;
using System.IO;
using System.Windows.Controls;
using System.Windows.Media;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Media;

public sealed class MediaPlaybackException(string message, Exception? innerException = null) : Exception(message, innerException)
{
}

public interface IMediaPlaybackBackend
{
    void Load(MediaPlaybackSnapshot snapshot);
    /// <summary>a116: false when nothing would play what is loaded (a video with no output window).</summary>
    bool CanPlay => true;
    /// <summary>a140: the device path of the camera that is loaded, once it was found; it stays that device when the numbers change.</summary>
    string? CurrentCameraPath => null;
    /// <summary>a140: what the loaded camera does; null while none is loaded.</summary>
    CameraStatus? CameraStatus => null;
    void Play();
    void Pause();
    void Stop();
    void Seek(TimeSpan position);
    void ApplySettings(MediaPlaybackSnapshot snapshot);

    // 미디어를 화면에서 완전히 내린다(출력 소스 제거). Stop 과 다름:
    // Stop 은 "처음 위치로 정지(다시 Play 가능, 첫 프레임 유지)"지만,
    // Unload 는 소스 자체를 비워 출력 창에서 영상이 사라지고 가사가 다시 보이게 한다.
    void Unload();
}

public sealed class NoOpMediaPlaybackBackend : IMediaPlaybackBackend
{
    public void Load(MediaPlaybackSnapshot snapshot)
    {
    }

    public void Play()
    {
    }

    public void Pause()
    {
    }

    public void Stop()
    {
    }

    public void Seek(TimeSpan position)
    {
    }

    public void ApplySettings(MediaPlaybackSnapshot snapshot)
    {
    }

    public void Unload()
    {
    }
}

public sealed partial class WpfMediaElementPlaybackBackend(MediaElement element, Image? cameraSurface = null, CameraOwnership? ownership = null) : IMediaPlaybackBackend, ILiveCameraSwitchBackend
{
    private readonly MediaElement _element = element ?? throw new ArgumentNullException(nameof(element));

    private readonly Image? _videoSurface = cameraSurface;
    private DirectShowVideo? _directShow;

    private readonly CameraOwnership? _ownership = ownership;

    // a128: a player that is loaded and not drawn failed in some 2 of 100 first plays on the second monitor. So a video nobody sees
    // is open only until its length is read; sent or played, it is opened again. (The output window says what is seen.)
    private Uri? _file; // the video, also while it is closed (a sound has no picture: it stays open)
    private bool _seen = true;
    private bool _played; // since it was opened: it has a still picture, so it stays open while it is hidden
    private TimeSpan _place; // a141: where the operator set it before it plays (a closed element has no place)
    private bool _mayFail; // its first play
    private TimeSpan _held; // where it was paused
    private long _playedOn; // when it was played on from there (not yet: the far future)

    internal void SetSeen(bool seen)
    {
        if (seen == _seen) return;
        _seen = seen;
        if (_file == null || _played) return;
        if (!seen) { if (_element.NaturalDuration.HasTimeSpan) CloseFile(); return; }
        OpenFile(); // (sent, not played: it opens now)
        _element.Stop();
    }

    // a141: a file that opens forgets the place it was given before; from now on it stands on that picture. (A sound at 0 is there.)
    internal void GoToPlace()
    {
        if (_file != null || _place > TimeSpan.Zero) _element.Position = _place;
    }

    // paused: set aside before it was open, it waits with its first picture.
    internal void FileOpened(bool paused)
    {
        if (!_seen && _file != null && !paused) CloseFile();
    }

    // A closed element opens its next file only when it is told to play or stop. Opened by Source alone and played then, 17 of 240
    // plays failed or showed their picture later than 1.3 s. (It starts at the position the element was given meanwhile.)
    private void OpenFile()
    {
        CloseFile();
        _element.Source = _file;
    }

    private void CloseFile()
    {
        _played = false;
        _held = TimeSpan.Zero;
        _element.Close();
        _element.Source = null;
    }

    // a116: plays a sound file in no window (a media element needs a window only for a picture), with its own clock.
    internal static WpfMediaElementPlaybackBackend CreateSoundOnly(MediaPlaybackService playback)
    {
        var element = new MediaElement { LoadedBehavior = MediaState.Manual, UnloadedBehavior = MediaState.Manual };
        var backend = new WpfMediaElementPlaybackBackend(element, new Image()); // (the image: the DirectShow way for a file the element cannot open)
        _ = new FilePlaybackEvents(element, backend, playback, standalone: false); // (kept alive by the element's events)
        return backend;
    }

    public void Load(MediaPlaybackSnapshot snapshot)
    {
        Unload();
        if (snapshot.SourceKind == MediaSourceKind.CaptureDevice)
        {
            const string prefix = MediaPlaybackService.LiveCameraSourcePrefix;
            if (_videoSurface == null || !snapshot.Source.StartsWith(prefix, StringComparison.Ordinal)
                || !int.TryParse(snapshot.Source.AsSpan(prefix.Length), out int index))
                throw new MediaPlaybackException(UiText.Get("WpfMediaElementPlaybackBackend", "CameraNotSelectable"));
            if (_ownership?.ObsOwnsCamera == true) throw new MediaPlaybackException(UiText.Get("WpfMediaElementPlaybackBackend", "ObsCameraMode"));
            if (_ownership != null && !_ownership.TryAcquire(this))
                throw new MediaPlaybackException(UiText.Get("WpfMediaElementPlaybackBackend", "CameraInUse"));
            try { _directShow = new DirectShowVideo(_videoSurface, index, snapshot.CameraDevicePath, embeddedAudio: true); }
            catch { _ownership?.Release(this); throw; }
            ObserveCamera(_directShow);
        }
        else
        {
            var file = CreateSourceUri(snapshot);
            if (snapshot.MediaType != "Audio")
            {
                _file = file;
                // a141: it draws the picture it stands on, also that of a new place. Opened without it, an H.264 clip was black for 1 to
                // 2 s in 18 of 100 first plays (a128f).
                _element.ScrubbingEnabled = true;
            }
            _element.Source = file;
        }
        ApplySettings(snapshot);
    }

    internal DirectShowVideo? FileGraph => _directShow?.FileName == null ? null : _directShow;

    internal bool TryFileFallback(MediaPlaybackSnapshot snapshot, TimeSpan position, out string? error)
    {
        error = null;
        if (_videoSurface == null || snapshot.SourceKind != MediaSourceKind.File || _element.Source is not { IsFile: true } uri || !uri.Equals(CreateSourceUri(snapshot))) return false;
        try
        {
            var graph = new DirectShowVideo(_videoSurface, uri.LocalPath);
            _directShow = graph;
            _file = null;
            CloseFile();
            ApplySettings(snapshot);
            if (position > TimeSpan.Zero) graph.Seek(position);
            if (snapshot.State == MediaPlaybackState.Playing) graph.Play();
            else if (snapshot.State == MediaPlaybackState.Paused) graph.Pause();
            return true;
        }
        catch (Exception ex)
        {
            _directShow?.Dispose(); _directShow = null;
            error = ex.Message;
            return false;
        }
    }

    public void Play()
    {
        if (!_seen && _file != null)
        {
            if (_played) _place = Position; // (a paused clip goes on from there, not from where the bar was set before)
            OpenFile();
            _element.Position = _place;
        }
        _playedOn = Environment.TickCount64;
        if (_directShow != null) _directShow.Play(); else _element.Play();
        if (!_played)
        {
            GoToPlace(); // a141: the first play of a file starts at 0
            _mayFail = true;
        }
        _played = true;
    }

    // a141: the first play of a clip that was just opened fails now and then in its first second (H.264: 2 of 60 sent with the output
    // window, a128f). Opened again, once, it plays.
    // (Not a sound: its failure is no matter of the place, and is told.)
    internal bool PlayAgain()
    {
        NoteGoodStart();
        if (_file == null || !_mayFail) return false;
        OpenFile();
        _element.Position = _place; // (given before it opens too: otherwise the screen is black once more)
        _element.Play();
        _played = true;
        _mayFail = false;
        return true;
    }

    // A clip that played for a second has started: a failure from then on is told, wherever the bar is moved.
    internal void NoteGoodStart()
    {
        if (_element.Position > _place + TimeSpan.FromSeconds(1)) _mayFail = false;
    }

    // Played on after a pause, the player answers for a moment with the place it was last given. (Longer than that it is really there.)
    internal TimeSpan Position => _element.Position is var now && now < _held && Environment.TickCount64 - _playedOn < 1000 ? _held : now; // (read once: it changes meanwhile)

    public void Pause()
    {
        CancelSwitch();
        _held = Position;
        _playedOn = long.MaxValue;
        if (_directShow != null) _directShow.Pause(); else _element.Pause();
    }

    public void Stop()
    {
        CancelSwitch();
        _place = _held = TimeSpan.Zero;
        if (_directShow != null) { _directShow.Stop(); return; }
        _element.Stop();
        _element.Position = TimeSpan.Zero;
    }

    public void Seek(TimeSpan position)
    {
        _place = position;
        _held = TimeSpan.Zero;
        if (_directShow == null) _element.Position = position; else if (FileGraph != null) _directShow.Seek(position);
    }

    public void Unload()
    {
        CancelSwitch();
        ClearMedia(releaseCamera: true);
    }

    private void ClearMedia(bool releaseCamera)
    {
        _ownership?.ReleaseLocalCamera -= Unload;
        _directShow?.Dispose();
        _directShow = null;
        if (releaseCamera) _ownership?.Release(this);
        // 소스를 비우면 OutputWindow.xaml 의 트리거(Source==null → Collapsed)가 작동해
        // 출력 창에서 미디어가 사라지고 그 아래의 가사/타이틀이 다시 보인다.
        _file = null;
        _played = _mayFail = false;
        _place = _held = TimeSpan.Zero;
        _element.ScrubbingEnabled = false;
        _element.Stop();
        _element.Source = null;
        _element.Position = TimeSpan.Zero;
    }

    public void ApplySettings(MediaPlaybackSnapshot snapshot)
    {
        _directShow?.SetAudio(snapshot);
        // A camera keeps its aspect on black (a069: a 4:3 webcam was stretched over a 16:9 output when not "widescreen").
        var stretch = snapshot.PlayerDisplay != null ? Stretch.UniformToFill
            : snapshot.IsWidescreen || snapshot.SourceKind == MediaSourceKind.CaptureDevice ? Stretch.Uniform : Stretch.Fill;
        _videoSurface?.Stretch = stretch;
        _element.Volume = snapshot.Volume / 100d;
        _element.Balance = snapshot.Balance / 100d;
        _element.IsMuted = snapshot.IsMuted;
        _element.Stretch = stretch;
    }

    private static Uri CreateSourceUri(MediaPlaybackSnapshot snapshot)
    {
        if (snapshot.SourceKind != MediaSourceKind.File)
        {
            throw new MediaPlaybackException($"Unsupported media source kind: {snapshot.SourceKind}");
        }

        return Uri.TryCreate(snapshot.Source, UriKind.Absolute, out var uri)
            ? uri
            : new Uri(Path.GetFullPath(snapshot.Source), UriKind.Absolute);
    }
}
