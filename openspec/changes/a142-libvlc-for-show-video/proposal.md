# a142 Axicultuss는 쇼의 동영상 파일을 libVLC로 재생한다

## Why

Axicultuss에서 송출한 동영상 파일이 가끔 화면 없이 시작한다(a141에서 170번 시작에 4번쯤, 몰려서 나온다). 소리와 시계는 간다. DirectShow 그래프 안에서 생기는 일이고 a141에서 원인을 찾지 못했다. "출력 모니터에서 재생"을 다시 누르면 화면이 돌아오지만 예배 중에는 쓸 수 없는 방법이다.

운영자가 libVLC(LibVLCSharp)를 써 보라고 했고(2026-12-31), 이어서 세 가지를 정했다.

1. LibVLCSharp는 NuGet 패키지가 아니라 소스를 가져와 .NET 11로 빌드한다. 솔루션의 .NET 버전을 하나로 맞춘다.
2. libVLC 본체(C)도 소스를 받아 직접 빌드한 것을 쓴다.
3. 메모리 누수가 있는지 먼저 확인한다.

## What Changes

- Axicultuss는 쇼가 송출 모니터에 올리는 동영상 파일을 libVLC로 재생한다. 소리 파일, 카메라, 운영자의 미리보기 재생기, 좌우 균형을 준 클립은 지금처럼 DirectShow가 재생한다. 반복은 libVLC가 스스로 한다.
- libVLC가 없거나, 파일을 열지 못하거나, 첫 화면을 제때 내지 못하면 같은 자리에서 DirectShow가 이어 재생하고 상태 줄에 알린다.
- libVLC는 프로그램이 시작할 때 UI 옆에서 불러온다. 첫 송출이 libVLC를 기다리지 않는다.
- `LibVLCSharp\`: LibVLCSharp 3.10.2의 소스(파일을 고치지 않음)와 .NET 11용 프로젝트.
- `LibVLC\`: libVLC 3.0.24를 VideoLAN의 소스에서 직접 빌드한 결과물(`win-x64\`), 빌드 스크립트, 패치. NuGet 패키지 `VideoLAN.LibVLC.Windows`는 쓰지 않는다.
- libVLC 패치 하나: 오디오 출력 `mmdevice`가 열릴 때마다 만든 세마포어를 닫지 않아 클립을 재생할 때마다 핸들이 하나씩 남았다. 닫게 고쳤다.
- [확인 필요: DirectShow로 재생한 동영상마다 Section 핸들이 하나씩 남는 문제. 조사 결과에 따라 이 변경에 넣거나 다음 변경으로 넘긴다]

## 하지 않는 것

- Axicultus(WPF)의 재생 방식을 바꾸는 일.
- libVLC를 Rust 등 다른 언어로 옮기는 일. 측정한 누수는 패치 한 곳으로 없어졌다.
- 버전 3 조건이 붙는 라이브러리(GMP, Nettle, GnuTLS, live555, asdcplib)까지 뺀 LGPL 전용 빌드. GPL로 표시된 플러그인 넷(`libx26410b`, `liblua`, `libdolby_surround_decoder`, `libheadphone_channel_mixer`)과 Lua 스크립트는 2027-01-01에 관리자의 권고로 뺐다가, 같은 날 사용자의 지시로 다시 넣었다: VideoLAN의 패키지와 같은 파일을 둔다. [배포 전 확인: 프로그램을 밖에 배포하거나 팔 때는 이 넷의 GPL 조건을 먼저 검토한다]
- 좌우 균형을 libVLC로 하는 일.

## Impact

- Axicultuss: `VlcClip.cs`(새 파일), `DShowLib.cs`, `FrmLaunchMediaPlayer.cs`, `Program.cs`, `Axicultuss.csproj`.
- 저장소: `LibVLCSharp\`(42개 소스 파일), `LibVLC\`(결과물 420개 파일, 98 MB), `Axicultus.sln`, `THIRD-PARTY-NOTICES.md`, `.gitattributes`.
- 설치 파일: 프로그램 옆에 `LibVLCSharp.dll`, `libvlc\win-x64\`(약 98 MB), `LibVLCSharp-LICENSE.txt`가 더 들어간다. `Build-Installer.ps1`은 Release 출력 전체를 담으므로 바꾸지 않는다.
- libVLC를 다시 빌드하려면 WSL 2와 Docker가 필요하다(`LibVLC\README.md`). 앱만 빌드할 때는 필요 없다.
- 하네스: `a134`의 `see`, `loop`, `mute`, `next`, `leak` 방식(`A141_MANY`), `a140`, `a141`.
