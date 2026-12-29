# a140 미디어 페이지와 송출 미디어 줄을 Axicultuss에도 둔다, 카메라는 장치 이름으로 부른다

## Why

a116(미디어 재생과 키 규칙)에서 성탄예배 빌드를 늦추지 않으려고 두 가지를 뺐다. 운영자가 다음 변경에 넣기로 정했다(2026-12-25).

1. Axicultus(WPF)에는 미리보기 창의 미디어 페이지와 송출 영역의 미디어 줄이 있고 Axicultuss(WinForms)에는 없다. Axicultuss에서 미디어 행을 고르면 빈 슬라이드 한 장만 보이고, 재생 시간은 쇼가 도는 동안 상태 줄에만 나온다. 정지·음소거는 키로만 할 수 있다.
2. 카메라를 부르는 말이 두 앱에서 다르다. Axicultuss는 상태 줄·메뉴·대화 상자에서 카메라의 실제 장치 이름을 쓴다. Axicultus는 "라이브 카메라 N"이라고 쓴다(a116에서 `<<Capture>>1`을 가리려고 넣은 임시 문구다).

운영자의 결정: 두 화면을 Axicultuss로 옮긴다. 카메라는 두 앱 모두 실제 장치 이름으로 부르고, Axicultus가 Axicultuss를 따른다. Axicultuss를 "라이브 카메라 1"로 낮추지 않는다.

## What Changes

- Axicultuss의 미리보기 창에 미디어 페이지가 생긴다. 미디어 행을 고르고 "미리보기"가 켜져 있으면 보인다. 위에서부터 상태, 파일 경로, 재생 바, 시간(위치 / 길이), 단추 다섯 개(되감기, 재생/일시정지, 처음부터, 정지, 빨리감기), 음소거와 반복, 미디어 폴더 줄, 라이브 카메라 줄이다. Axicultus의 페이지와 순서·문구·툴팁이 같다.
- Axicultuss의 송출 영역 아래쪽에 미디어 줄이 생긴다. 송출 중인 항목에 미디어가 있으면 보인다. 재생/일시정지 단추, 제목, 파일 경로, 상태("재생 중 01:02/03:45 | 파일 이름")가 있다. 단추는 지금의 `OutputBtnMedia`와 같은 일을 한다.
- 두 앱의 미디어 페이지에 재생 바(위치 슬라이더)가 생긴다. 운영자가 미리보기 창에 재생 바가 없어서 불편하다고 알렸다(2026-12-29). Axicultus의 페이지에도 없었으므로 두 앱에 함께 넣는다. 파일 경로와 시간 사이에 있고, 재생 위치를 따라 움직이며, 끌거나 눌러서 위치를 옮긴다. 길이를 모르는 것(카메라, 미디어 없음)에서는 꺼져 있다.
- 두 앱의 미디어 페이지에 음량 조절이 생긴다(운영자, 2026-12-29). 음소거 옆에 있고, 페이지가 보이는 클립의 음량을 바로 바꾼다. 저장하는 규칙은 페이지의 음소거와 같다. 다른 클립이 기다리는 동안에는 음소거·반복과 함께 꺼져 있다.
- Axicultuss의 시간은 한 시간이 넘으면 `h:mm:ss`로 쓴다. 지금은 `mm:ss`만 써서 시간 자리가 사라진다.
- Axicultus는 카메라를 장치 이름으로 부른다. 송출 미디어 줄의 출처와 상태, 상태 줄의 메시지, 미디어 페이지의 라이브 카메라 줄이 대상이다. 그 번호의 장치가 연결돼 있지 않으면 지금처럼 "라이브 카메라 N"이라고 쓴다.
- 두 앱의 미디어 페이지에서 라이브 카메라 줄은 번호 대신 장치 이름을 보인다.

## 하지 않는 것

- 미디어 페이지에 균형을 넣지 않는다. Axicultus의 페이지에도 없다. Axicultuss에서는 지금처럼 항목 설정 창(`FrmMediaPlayerControl`)에 있다.
- 동영상의 미리보기 그림을 만들지 않는다.
- a116의 키 표(`MediaKeys.cs`, `MediaPlayerKeyMap.cs`)는 바꾸지 않는다.
- 카메라 번호 N의 뜻은 맞추지 않는다(아래 질문 1).
- Axicultus의 "준비"와 "준비됨" 두 문구는 그대로 둔다.

## 운영자에게 물을 것 (답이 오기 전에는 지금 동작)

1. 목록의 카메라 행에 적힌 번호 N의 뜻이 두 앱에서 다르다. Axicultus는 지금 연결된 장치 가운데 N번째를 연다. Axicultuss는 설정에서 N번 자리에 묶어 둔 장치를 연다. 캡처 장치가 둘 이상이고 자리를 묶어 두었으면 같은 행이 두 앱에서 다른 카메라를 열 수 있다. Axicultus에도 자리 묶기를 만들 것인가(새 설정 화면이 필요하다, 따로 하는 변경으로 권장).

## Impact

- Axicultuss: `Forms/FrmMain.Layout.cs`(`SetPreviewAreas`, `BuildLiveView`), 미디어 페이지와 줄을 만드는 새 partial 파일(`FrmMain.LiveView.*.cs`의 방식), `Forms/FrmMain.MediaPlayer.cs`, `Forms/FrmLaunchMediaPlayer.cs`, `Forms/DShowLib.cs`(시간 형식), `Localization/Text/FrmMain*.resx`
- Axicultus: `Shell/MainViewModel.cs`(`MediaDisplayName`), `MainWindow.xaml`(라이브 카메라 줄, 재생 바), `Media/MediaPlaybackViewModel.cs`(재생 바의 위치), `Media/DeviceCheckBackend.cs`(이름을 읽는 곳, 바꾸지 않고 쓴다)
- 테스트: `Axicultus.Tests/Shell/MainViewModelTests.MediaKeys.cs`의 `ACamera_IsNamedInTheOperatorsTexts_NotByItsToken`은 규칙이 바뀌므로 고친다. Axicultuss.Tests에 페이지·줄·시간 형식 테스트를 더한다.
- 하네스: 두 앱에 단계 `a140`
- a126(소리 파일 행의 "미디어 재생") 위에서 만든다. 같은 파일(`FrmMain.MediaPlayer.cs`)을 고친다.
