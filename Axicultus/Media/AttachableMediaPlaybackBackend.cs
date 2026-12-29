using System;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Wpf.Localization;

namespace Axicultus.Wpf.Media;

/// <summary>
/// 미디어 백엔드 생명주기 브리지 (실제 미디어 백엔드 트랙 1단계).
///
/// 문제: <see cref="IMediaPlaybackService"/> 는 DI 시점에 생성되는 싱글톤이라 백엔드를 즉시 요구하지만,
/// 실제 재생 백엔드(<see cref="WpfMediaElementPlaybackBackend"/>)는 출력 창의 MediaElement 가 만들어진
/// 뒤에야 구성 가능하다(지연 생성). 이 불일치를 브리지가 해소한다.
///
/// 예배 순서의 출력 모니터 재생은 별도 플레이어로 라우팅한다. 슬라이드 창의 생성·종료와 독립적이다.
/// 배경 미디어는 실제 백엔드가 <see cref="Attach"/> 되기 전엔 모든 호출을 no-op(크래시 없음)으로 흡수하고,
/// Attach 후엔 그대로 위임한다. Attach 시점에 이미 로드된 미디어가 있으면 새 백엔드에 재적재하고
/// 마지막 재생 의도(재생/일시정지)도 복원해, 출력 창이 미디어 선택·재생 이후에 열려도 현재 미디어가
/// 이어지도록 한다. 단, 정확한 재생 위치는 브리지가 추적하지 못하므로 0(처음)부터 재생된다.
///
/// 스레딩 계약: 실제 백엔드(WpfMediaElementPlaybackBackend → MediaElement)는 WPF UI(디스패처)
/// 스레드 전용이므로 이 브리지의 모든 멤버도 UI 스레드에서 호출돼야 한다(브리지는 마샬링하지 않음).
/// 그래서 _inner/_lastLoad/_intent 는 동기화 없이 단일 스레드 접근을 전제한다.
/// </summary>
public sealed class AttachableMediaPlaybackBackend : IMediaPlaybackBackend, ILiveCameraSwitchBackend, IDisposable
{
    private readonly Func<IMediaPlaybackBackend>? _createPlayer;
    private IMediaPlaybackBackend? _player;
    private bool _usingPlayer;
    private IMediaPlaybackBackend? _inner;
    // a116: a sound file needs no window. While no output window is open it plays in a backend of its own, and it
    // stays there when the window opens (handed over, it would start again from the beginning).
    // a126: one started by its row plays there with the window open too: it outlives the window.
    private readonly Func<IMediaPlaybackBackend>? _createListener;
    private IMediaPlaybackBackend? _listener;
    private bool _listening;
    private IMediaPlaybackBackend? Active => _usingPlayer ? _player : _listening ? _listener : _inner;

    public AttachableMediaPlaybackBackend() { }
    internal AttachableMediaPlaybackBackend(Func<IMediaPlaybackBackend> createPlayer, Func<IMediaPlaybackBackend>? createListener = null)
    {
        _createPlayer = createPlayer;
        _createListener = createListener;
    }

    private MediaPlaybackSnapshot? _lastLoad;
    private MediaPlaybackState _intent = MediaPlaybackState.Empty;

    /// <summary>실제 백엔드가 부착됐는지.</summary>
    public bool IsAttached => _inner is not null;
    public string? CurrentCameraPath => _inner?.CurrentCameraPath;
    public CameraStatus? CameraStatus => _inner?.CameraStatus;

    /// <summary>실제 재생 백엔드를 부착한다. 진행 중 미디어가 있으면 재적재 + 재생 의도 복원.</summary>
    public void Attach(IMediaPlaybackBackend backend)
    {
        _inner = backend ?? throw new ArgumentNullException(nameof(backend));
        if (!_usingPlayer && !_listening && _lastLoad is { } snapshot)
        {
            _inner.Load(snapshot);
            // 부착 시점의 재생 의도 복원(위치는 추적 불가 → 처음부터). Stopped/Ready 는 Load 만으로 충분.
            if (_intent == MediaPlaybackState.Playing)
            {
                _inner.Play();
            }
            else if (_intent == MediaPlaybackState.Paused)
            {
                _inner.Pause();
            }
        }
    }

    /// <summary>실제 백엔드를 분리한다(출력 창 닫힘 등). 이후 호출은 다시 no-op.</summary>
    public void Detach()
    {
        var backend = _inner;
        _inner = null;
        backend?.Unload();
    }

    async Task ILiveCameraSwitchBackend.SwitchCameraAsync(InputDevice device, MediaPlaybackSnapshot next, CancellationToken ct)
    {
        if (_inner is not ILiveCameraSwitchBackend target) throw new MediaPlaybackException(UiText.Get("AttachableMediaPlaybackBackend", "OutputClosed"));
        await target.SwitchCameraAsync(device, next, ct);
        if (!ReferenceEquals(target, _inner)) throw new OperationCanceledException(UiText.Get("AttachableMediaPlaybackBackend", "OutputChanged"));
        if (_usingPlayer) _player?.Unload();
        if (_listening) _listener?.Unload();
        _usingPlayer = _listening = false;
        _lastLoad = next;
        _intent = MediaPlaybackState.Playing;
    }

    public void Load(MediaPlaybackSnapshot snapshot)
    {
        _lastLoad = null;
        _intent = MediaPlaybackState.Empty;
        bool standalone = snapshot.PlayerDisplay != null;
        bool listen = !standalone && (_inner == null || snapshot.ByHand) && _createListener != null
            && snapshot is { SourceKind: MediaSourceKind.File, MediaType: "Audio" };
        if (standalone != _usingPlayer || listen != _listening) Active?.Unload();
        _usingPlayer = standalone;
        _listening = listen;
        if (listen) _listener ??= _createListener!();
        if (standalone) _player ??= _createPlayer?.Invoke() ?? throw new MediaPlaybackException(UiText.Get("AttachableMediaPlaybackBackend", "PlayerUnavailable"));
        Active?.Load(snapshot);
        _lastLoad = snapshot;
        _intent = MediaPlaybackState.Ready;
    }

    public bool CanPlay => Active != null || _lastLoad is not { SourceKind: MediaSourceKind.File, MediaType: not "Audio" };

    public void Play()
    {
        _intent = MediaPlaybackState.Playing;
        // a116: a sound file loaded for an output window that has closed since: it plays in the listener.
        if (!_usingPlayer && !_listening && _inner == null && _createListener != null
            && _lastLoad is { SourceKind: MediaSourceKind.File, MediaType: "Audio" } sound)
        {
            _listening = true;
            (_listener ??= _createListener()).Load(sound);
        }
        Active?.Play();
    }

    public void Pause()
    {
        _intent = MediaPlaybackState.Paused;
        Active?.Pause();
    }

    public void Stop()
    {
        if (_usingPlayer)
        {
            _usingPlayer = false;
            _lastLoad = null;
            _intent = MediaPlaybackState.Empty;
            _player?.Stop();
            return;
        }
        _intent = MediaPlaybackState.Stopped;
        Active?.Stop();
    }

    public void Seek(TimeSpan position) => Active?.Seek(position);

    public void ApplySettings(MediaPlaybackSnapshot snapshot)
    {
        Active?.ApplySettings(snapshot);
        if (_lastLoad != null) _lastLoad = snapshot;
    }

    public void Unload()
    {
        // 진행 중 미디어 기록을 함께 비운다 — 이후 출력 창이 다시 열려 Attach 되더라도
        // (Stop 과 달리) 내려간 미디어를 재적재하지 않도록. 출력 패리티: 가사 화면으로 복귀.
        _lastLoad = null;
        _intent = MediaPlaybackState.Empty;
        Active?.Unload();
        _usingPlayer = _listening = false;
    }

    public void Dispose()
    {
        if (_player is IDisposable disposable) disposable.Dispose();
        _player = null;
        _listener?.Unload();
        _listener = null;
    }
}
