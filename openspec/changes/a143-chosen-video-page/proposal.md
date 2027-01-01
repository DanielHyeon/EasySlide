# a143 미디어 페이지는 고른 행의 것이다, Axicultuss는 운영자가 재생한 동영상도 libVLC로 재생한다

## Why

운영자가 a142를 설치해 써 보고 두 가지를 알렸다(2027-01-01, 추억의 영상 k2와 신년 카운트다운 k2).

1. 첫 번째 동영상을 재생하다 일시 정지한 뒤 두 번째 동영상을 고르면 미리보기에 첫 번째 동영상이 나온다. 다른 PPT에 갔다가 와야 두 번째가 나온다. a140의 규칙(재생 중이거나 일시 정지한 클립이 페이지를 갖는다)대로 한 것이었다. 재현: 13번 가운데 13번.
2. 신년 카운트다운이 가끔 검은 화면으로 재생된다. a142는 송출한 동영상만 libVLC로 옮겼다. 미디어 페이지의 재생 단추와 "출력 모니터에서 재생"은 DirectShow를 계속 썼고, 거기에 a141의 결함(화면 없이 시작)이 남아 있었다. 재현: 페이지에서 재생한 3번 가운데 1번, 4초 내내 검은 화면.

## What Changes

- 두 앱의 미디어 페이지는 언제나 고른 행의 것이다. 다른 클립이 재생 중이거나 일시 정지해 있어도 고르는 즉시 바뀐다. 그 다른 클립은 송출 미디어 줄과 키로 다룬다.
- 페이지의 재생 단추는 고른 동영상을 재생한다.
- Axicultus의 소리 키(Ctrl+M)는 페이지가 다른 행의 것이어도 올라 있는 소리를 재생하거나 일시 정지한다.
- Axicultuss는 운영자가 재생한 동영상(미디어 페이지의 재생 단추, 더블클릭, 메뉴 "미디어 재생", "출력 모니터에서 재생")도 libVLC로 재생한다.

## 하지 않는 것

- Axicultus(WPF)의 재생 방식을 바꾸는 일. Axicultus는 Windows의 플레이어를 쓴다.

## Impact

- Axicultuss: `FrmMain.MediaPage.cs`, `FrmLaunchMediaPlayer.cs`, `FrmLaunchShow.Media.cs`, `DShowLib.cs`(주석).
- Axicultus: `MainViewModel.cs`, `MediaPlaybackViewModel.cs`.
- 하네스: `A141KeyPhase.cs`의 `steps` 방식(`A141_MANY`).
- 지침: `.codex`, `.cursor`의 테스트 범위(고친 부분과 관련된 부분만, 전체는 Setup exe 직전에 한 번).
