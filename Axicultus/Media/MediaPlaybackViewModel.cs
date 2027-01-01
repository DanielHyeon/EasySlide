using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Axicultus.Wpf.Localization;
using Axicultus.Wpf.Theme;
using Wpf.Ui.Controls;

namespace Axicultus.Wpf.Media;

public sealed partial class MediaPlaybackViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan DefaultSeekIncrement = TimeSpan.FromSeconds(5);
    private readonly IMediaPlaybackService _playback;
    private bool _disposed;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanSeekPage), nameof(CanSetPageVolume), nameof(PageVolumeText), nameof(PageBalanceText))] private MediaPlaybackState _state = MediaPlaybackState.Empty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(FileSource), nameof(PageSource))] private string _source = string.Empty;
    /// <summary>The file's path for the media page. Empty for a camera: its source is an inner token ("&lt;&lt;Capture&gt;&gt;1").</summary>
    public string FileSource => FileOf(Source);
    private static string FileOf(string source) => source.StartsWith("<<", StringComparison.Ordinal) ? string.Empty : source;
    /// <summary>a128: the clip of the selected row, while the live row's video that stands still keeps the player. The media page is
    /// about this clip then, and its play button loads it. The same while that video is set aside.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageSource), nameof(PageStatusText), nameof(PagePositionText), nameof(PageDurationText))]
    [NotifyPropertyChangedFor(nameof(PagePositionSeconds), nameof(PageDurationSeconds), nameof(CanSeekPage))]
    [NotifyPropertyChangedFor(nameof(PageVolume), nameof(PageVolumeText), nameof(PageBalance), nameof(PageBalanceText), nameof(CanSetPageVolume))]
    [NotifyPropertyChangedFor(nameof(PageIsMuted), nameof(PageMuteSymbol), nameof(PageIsRepeatEnabled), nameof(PagePlayPauseSymbol))]
    [NotifyCanExecuteChangedFor(nameof(PagePlayCommand), nameof(PageRestartCommand), nameof(PageStopCommand))]
    [NotifyCanExecuteChangedFor(nameof(FastForwardCommand), nameof(FastReverseCommand))]
    [NotifyCanExecuteChangedFor(nameof(PageToggleMuteCommand), nameof(PageToggleRepeatCommand))]
    private MediaPlaybackRequest? _waiting;
    public string PageSource => Waiting is { } clip ? FileOf(clip.Source) : FileSource;
    public string PageStatusText => Waiting is null ? CameraProblem ?? StatusText : UiText.Get(nameof(MediaPlaybackViewModel), nameof(MediaPlaybackState.Ready));
    public string PagePositionText => Waiting is null ? PositionText : FormatTime(TimeSpan.Zero);
    public string PageDurationText => Waiting is null ? DurationText : FormatTime(_waitingLength);
    // a140: the waiting clip's length is read apart from the one player, which serves the other clip. a141: a loaded video's too, while
    // no output window is open to open it in.
    private TimeSpan _waitingLength;
    private readonly HashSet<string> _reading = [];
    internal Func<string, TimeSpan> ReadLength { get; set; } = DirectShowVideo.ReadLength;

    partial void OnWaitingChanged(MediaPlaybackRequest? oldValue, MediaPlaybackRequest? newValue)
    {
        if (newValue?.Source == oldValue?.Source) return;
        _waitingLength = TimeSpan.Zero;
        if (newValue is { SourceKind: MediaSourceKind.File } clip) _ = ReadLengthAsync(clip.Source);
    }

    // The clip whose length nobody tells: the page's that waits, else the loaded one that no player has opened.
    private string? Unread => Waiting is { } clip ? clip.SourceKind == MediaSourceKind.File && _waitingLength == TimeSpan.Zero ? clip.Source : null
        : HasFilePlayback && !_playback.CanPlay && _playback.Current.Duration == TimeSpan.Zero ? _playback.Current.Source : null;

    private async Task ReadLengthAsync(string file)
    {
        await Task.Delay(200); // (rows that are only stepped through are not opened)
        // (four at most: a network share that does not answer can hold a read for long. The end of one comes back for the chosen row)
        if (Unread != file || _reading.Count == 4 || !_reading.Add(file)) return;
        var length = await Task.Run(() => ReadLength(file));
        _reading.Remove(file);
        if (Waiting?.Source == file)
        {
            _waitingLength = length;
            OnPropertyChanged(nameof(PageDurationText));
        }
        else if (Unread == file) _playback.ReportLength(length);
        else if (Unread is { } next) _ = ReadLengthAsync(next);
    }

    // a140: the page's position bar. While the operator drags it, it shows the hand's place; the player is moved once, at the release.
    private (string Source, double Seconds, bool Moved)? _drag;
    // (1 without a length: a slider with no range draws its thumb at the right end)
    public double PageDurationSeconds => Waiting is null && Duration > TimeSpan.Zero ? Duration.TotalSeconds : 1;
    public bool CanSeekPage => IsPageTheLoadedClips() && Duration > TimeSpan.Zero;
    public double PagePositionSeconds
    {
        get => _drag?.Seconds ?? (Waiting is null ? Position.TotalSeconds : 0);
        set
        {
            if (_drag is { } drag) _drag = drag with { Seconds = value, Moved = true };
            else if (CanSeekPage) _playback.Seek(TimeSpan.FromSeconds(value));
        }
    }

    internal void BeginPageDrag() => _drag = (Source, PagePositionSeconds, false);

    internal void EndPageDrag(bool canceled)
    {
        if (_drag is not { } drag) return;
        _drag = null;
        if (!canceled && drag.Moved && drag.Source == Source) // (a press alone would take a live video back)
            PagePositionSeconds = drag.Seconds;
        OnPropertyChanged(nameof(PagePositionSeconds));
    }

    // a140: the loaded clip's volume, on the page beside its mute and by the same rule: it is stored nowhere.
    public bool CanSetPageVolume => IsPageTheLoadedClips();
    public string PageVolumeText => CanSetPageVolume ? Volume.ToString(CultureInfo.CurrentCulture) : "";
    public double PageVolume
    {
        get => Waiting is null ? Volume : 0;
        set { if (CanSetPageVolume && (int)Math.Round(value) is var volume && volume != Volume) _playback.SetVolume(volume); }
    }
    // Its balance, -100 (left) to 100 (right) as in the row's options, by the same rule as the volume.
    public string PageBalanceText => CanSetPageVolume ? Balance.ToString(CultureInfo.CurrentCulture) : "";
    public double PageBalance
    {
        get => Waiting is null ? Balance : 0;
        set { if (CanSetPageVolume && (int)Math.Round(value) is var balance && balance != Balance) _playback.SetBalance(balance); }
    }
    // (null, neither on nor off: the loaded clip's switches are not those of the clip that waits)
    public bool? PageIsMuted => Waiting is null ? IsMuted : null;
    public bool? PageIsRepeatEnabled => Waiting is null ? IsRepeatEnabled : null;
    public SymbolRegular PagePlayPauseSymbol => Waiting is null ? PlayPauseSymbol : EsIcons.MediaPlay;
    public SymbolRegular PageMuteSymbol => Waiting is null ? MuteSymbol : EsIcons.MediaUnmute;
    [ObservableProperty] private string _mediaType = string.Empty;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PagePositionSeconds))] private TimeSpan _position = TimeSpan.Zero;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PageDurationSeconds), nameof(CanSeekPage))] private TimeSpan _duration = TimeSpan.Zero;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PagePositionText))] private string _positionText = "00:00";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PageDurationText))] private string _durationText = "00:00";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PageVolume), nameof(PageVolumeText))] private int _volume = 50;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PageBalance), nameof(PageBalanceText))] private int _balance;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PageIsMuted))] private bool _isMuted;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PageIsRepeatEnabled))] private bool _isRepeatEnabled;
    [ObservableProperty] private bool _isWidescreen = true;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PageStatusText))] private string _statusText = UiText.Get(nameof(MediaPlaybackViewModel), "NoMedia");
    // 재생/일시정지 텍스트("Play"/"Pause"). 버튼은 이제 아이콘(PlayPauseSymbol)을 쓰지만, 자동화·툴팁·향후 용도를 위해 유지.
    [ObservableProperty] private string _playPauseLabel = "Play";
    // 재생/일시정지 버튼의 Fluent 아이콘 — 재생 중이면 일시정지 아이콘, 아니면 재생 아이콘(레이블과 짝).
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PagePlayPauseSymbol))] private SymbolRegular _playPauseSymbol = EsIcons.MediaPlay;
    // 음소거 토글의 Fluent 아이콘 — 음소거면 ×표시 스피커, 아니면 소리나는 스피커(현재 상태를 정직하게).
    [ObservableProperty, NotifyPropertyChangedFor(nameof(PageMuteSymbol))] private SymbolRegular _muteSymbol = EsIcons.MediaUnmute;

    public MediaPlaybackViewModel(IMediaPlaybackService playback)
    {
        _playback = playback;
        _playback.PlaybackChanged += OnPlaybackChanged;

        PlayPauseCommand = new RelayCommand(PlayPause, CanUsePlaybackControls);
        StopCommand = new RelayCommand(_playback.Stop, CanUsePlaybackControls);
        RestartCommand = new RelayCommand(Restart, CanUsePlaybackControls);
        PagePlayCommand = new RelayCommand(() => { if (!PlayWaiting()) PlayPause(); }, CanPlayPage);
        PageRestartCommand = new RelayCommand(() => { if (!PlayWaiting()) Restart(); }, CanPlayPage);
        PageStopCommand = new RelayCommand(_playback.Stop, () => Waiting is null && IsPlayingOrPaused);
        FastForwardCommand = new RelayCommand(() => _playback.Seek(Position + DefaultSeekIncrement), CanWindPage);
        FastReverseCommand = new RelayCommand(() => _playback.Seek(Position - DefaultSeekIncrement), CanWindPage);
        ToggleMuteCommand = new RelayCommand(() => _playback.SetMuted(!IsMuted), CanUsePlaybackControls);
        ToggleRepeatCommand = new RelayCommand(() => _playback.SetRepeatEnabled(!IsRepeatEnabled), CanUsePlaybackControls);
        PageToggleMuteCommand = new RelayCommand(() => _playback.SetMuted(!IsMuted), IsPageTheLoadedClips);
        PageToggleRepeatCommand = new RelayCommand(() => _playback.SetRepeatEnabled(!IsRepeatEnabled), IsPageTheLoadedClips);

        ApplySnapshot(_playback.Current);
    }

    internal bool IsOutputPlayerVisible => _playback.Current is { PlayerDisplay: not null, State: MediaPlaybackState.Playing or MediaPlaybackState.Paused };
    // a116: the player keeps its window hidden for a sound file: nothing is over the slide show then.
    internal bool IsOutputPlayerOverSlides => IsOutputPlayerVisible && _playback.Current.MediaType != "Audio";
    internal Shell.OutputDisplay? PlayerDisplay => _playback.Current.PlayerDisplay;
    internal string? OutputDisplayId => _playback.Current.OutputDisplayId;
    /// <summary>a116: a sound file is loaded (it plays with no picture, in whatever backend).</summary>
    internal bool HasSoundFile => HasFilePlayback && _playback.Current.MediaType == "Audio";
    internal bool IsPlayingOrPaused => _playback.Current.State is MediaPlaybackState.Playing or MediaPlaybackState.Paused;
    /// <summary>a128: a video that was sent or played for its own row, in the output window.</summary>
    internal bool HasSentVideo => HasFilePlayback && _playback.Current is { IsVideoFile: true, SentFor: not null, PlayerDisplay: null };
    internal string? SentFor => _playback.Current.SentFor;
    internal bool IsByHand => _playback.Current.ByHand;
    internal bool HasCamera => _playback.Current.SourceKind == MediaSourceKind.CaptureDevice;
    internal string? CurrentCameraPath => _playback.CurrentCameraPath;
    /// <summary>a140: a camera that is not there does not play: its own words, for the strip and the page. (It tells no news while it is paused.)</summary>
    internal string? CameraProblem => State == MediaPlaybackState.Playing && _playback.CameraStatus is { IsProblem: true } ? CameraStatusText : null;
    internal string? CameraStatusText => _playback.CameraStatus?.Text(CameraName?.Invoke() ?? MediaPlaybackService.HideCameraToken(Source)) is { Length: > 0 } text ? text : null;
    /// <summary>The loaded camera's name, as the output strip has it.</summary>
    internal Func<string>? CameraName { get; set; }
    internal void CameraStatusChanged()
    {
        OnPropertyChanged(nameof(StatusText)); // (the output strip follows this one)
        OnPropertyChanged(nameof(PageStatusText));
    }

    internal bool IsSetAside(string liveItemId) => HasFilePlayback && _playback.Current.IsSetAside(liveItemId);
    /// <summary>a116: play was pressed and nothing plays: a video has no output window to be shown in. (a141: it is given one then.)</summary>
    internal event EventHandler? PlayRefused;
    internal bool HasFilePlayback => _playback.Current.SourceKind != MediaSourceKind.CaptureDevice && CanUsePlaybackControls();

    internal IRelayCommand? CommandFor(Input.MediaPlayerKeyAction action) => action switch
    {
        Input.MediaPlayerKeyAction.PlayPause => PlayPauseCommand,
        Input.MediaPlayerKeyAction.Stop => StopCommand,
        Input.MediaPlayerKeyAction.ToggleMute => ToggleMuteCommand,
        _ => null
    };

    public IRelayCommand PlayPauseCommand { get; }
    public IRelayCommand StopCommand { get; }

    /// <summary>처음부터 다시 재생(미디어 화면의 버튼). 위치를 0으로 되감고 재생한다.</summary>
    public IRelayCommand RestartCommand { get; }
    // The media page's own buttons. Play and restart play the clip that waits. The others are off while one waits: they
    // would change the live row's video, which the page does not name. (The keys stay that video's.)
    public IRelayCommand PagePlayCommand { get; }
    public IRelayCommand PageRestartCommand { get; }
    public IRelayCommand PageStopCommand { get; }
    public IRelayCommand PageToggleMuteCommand { get; }
    public IRelayCommand PageToggleRepeatCommand { get; }
    public IRelayCommand FastForwardCommand { get; }
    public IRelayCommand FastReverseCommand { get; }
    public IRelayCommand ToggleMuteCommand { get; }
    public IRelayCommand ToggleRepeatCommand { get; }

    public void LoadLiveCamera(string displayId) => _playback.LoadLiveCamera(TimeSpan.Zero, outputDisplayId: displayId);

    /// <summary>a141: the live camera is on (not a row's camera), playing or paused.</summary>
    internal bool IsLiveCameraOn => HasCamera && IsPlayingOrPaused && !_playback.Current.IsRowsCamera;

    // (the clip that waited keeps the length that was read, until the player tells its own)
    public void Load(MediaPlaybackRequest request)
        => _playback.Load((request.Source == Waiting?.Source && _waitingLength > TimeSpan.Zero ? request with { Duration = _waitingLength } : request)
            with { IsRowsCamera = request.SourceKind == MediaSourceKind.CaptureDevice });

    internal void Seek(TimeSpan position) => _playback.Seek(position);

    internal void ApplyItemOptions(MediaPlaybackRequest request, bool newStart = false) => _playback.ApplyItemOptions(request, newStart);

    internal void SetOutputDisplay(string displayId) => _playback.SetOutputDisplay(displayId);

    internal void MarkSent(string? liveItemId) => _playback.MarkSent(liveItemId);

    internal void MarkByHand(bool byHand) => _playback.MarkByHand(byHand);

    /// <summary>미디어를 완전히 내린다(출력 창에서 영상 제거 → 가사 복귀). 다른 종류 항목으로 전환 시 호출.</summary>
    public void Unload() => _playback.Unload();

    public void Dispose()
    {
        // 멱등 — DI 컨테이너(transient IDisposable 추적)와 MainViewModel 이 모두 해제를 시도할 수 있어
        // 이중 호출이 가능하다. 가드로 한 번만 정리(향후 비-멱등 정리 추가에도 안전).
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _playback.PlaybackChanged -= OnPlaybackChanged;
    }

    private void OnPlaybackChanged(object? sender, MediaPlaybackChangedEventArgs e)
        => ApplySnapshot(e.Snapshot);

    private void PlayPause()
    {
        if (State == MediaPlaybackState.Playing)
        {
            _playback.Pause();
            return;
        }

        Play();
    }

    private void Play()
    {
        _playback.Play();
        if (_playback.Current.State is not (MediaPlaybackState.Playing or MediaPlaybackState.Failed)) PlayRefused?.Invoke(this, EventArgs.Empty);
    }

    // 처음부터 다시 재생 — 위치를 0으로 되감고 재생(레거시 Enter 키 동작).
    private void Restart()
    {
        _playback.Seek(TimeSpan.Zero);
        Play();
    }

    private bool PlayWaiting()
    {
        if (Waiting is not { } clip) return false;
        if (!MayPlay(clip)) return true;
        Starting = clip;
        try
        {
            Load(clip);
            if (CanUsePlaybackControls()) Play();
        }
        finally { Starting = null; }
        Started?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // a143: the waiting clip takes the player from one that may play: asked before that, named while it does, told after it.
    internal Func<MediaPlaybackRequest, bool> MayPlay { get; set; } = _ => true;
    internal MediaPlaybackRequest? Starting { get; private set; }
    internal event EventHandler? Started;

    private bool CanPlayPage() => Waiting is not null || CanUsePlaybackControls();

    private bool IsPageTheLoadedClips() => Waiting is null && CanUsePlaybackControls();

    // (a camera has no place to go to)
    private bool CanWindPage() => Waiting is null && HasFilePlayback;

    private bool CanUsePlaybackControls()
        => State is MediaPlaybackState.Ready
            or MediaPlaybackState.Playing
            or MediaPlaybackState.Paused
            or MediaPlaybackState.Stopped;

    private void ApplySnapshot(MediaPlaybackSnapshot snapshot)
    {
        if (snapshot.Source != Source) Waiting = null;
        State = snapshot.State;
        // A listener of State may load the next media at once (the selected row's): that is shown, not this older state.
        if (snapshot != _playback.Current) return;
        // (Duration: the same file loaded again has lost it)
        if ((snapshot.Source != Source || Duration > TimeSpan.Zero) && Unread == snapshot.Source) _ = ReadLengthAsync(snapshot.Source);
        Source = snapshot.Source;
        MediaType = snapshot.MediaType;
        Position = snapshot.Position;
        Duration = snapshot.Duration;
        PositionText = FormatTime(snapshot.Position);
        DurationText = FormatTime(snapshot.Duration);
        Volume = snapshot.Volume;
        Balance = snapshot.Balance;
        IsMuted = snapshot.IsMuted;
        MuteSymbol = snapshot.IsMuted ? EsIcons.MediaMute : EsIcons.MediaUnmute;
        IsRepeatEnabled = snapshot.IsRepeatEnabled;
        IsWidescreen = snapshot.IsWidescreen;
        StatusText = CreateStatusText(snapshot);
        PlayPauseLabel = snapshot.State == MediaPlaybackState.Playing ? "Pause" : "Play";
        PlayPauseSymbol = snapshot.State == MediaPlaybackState.Playing ? EsIcons.MediaPause : EsIcons.MediaPlay;
        NotifyCommandStates();
    }

    private void NotifyCommandStates()
    {
        PlayPauseCommand.NotifyCanExecuteChanged();
        PagePlayCommand.NotifyCanExecuteChanged();
        PageRestartCommand.NotifyCanExecuteChanged();
        PageStopCommand.NotifyCanExecuteChanged();
        PageToggleMuteCommand.NotifyCanExecuteChanged();
        PageToggleRepeatCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
        RestartCommand.NotifyCanExecuteChanged();
        FastForwardCommand.NotifyCanExecuteChanged();
        FastReverseCommand.NotifyCanExecuteChanged();
        ToggleMuteCommand.NotifyCanExecuteChanged();
        ToggleRepeatCommand.NotifyCanExecuteChanged();
    }

    private static string CreateStatusText(MediaPlaybackSnapshot snapshot)
        => snapshot.State == MediaPlaybackState.Failed && !string.IsNullOrWhiteSpace(snapshot.ErrorMessage)
            ? UiText.Format(nameof(MediaPlaybackViewModel), "FailedDetail", snapshot.ErrorMessage)
            : UiText.Get(nameof(MediaPlaybackViewModel), snapshot.State.ToString());

    private static string FormatTime(TimeSpan value)
        => value.TotalHours >= 1
            ? value.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : value.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
}
