# a137 송출 중에 다른 목록을 골라도 덱의 넘김 키가 듣는다 (Axicultuss)

## Why

PowerPoint 줄을 송출하는 중에 운영자가 운영자 창에서 다른 예배 목록을 고르면 두 가지가 잘못된다. 새 목록의 배경이 송출 중인 덱을 덮고, "다음 슬라이드" 키가 듣지 않는다. 줄을 다시 보낼 때까지 그대로다. 예배 중에 회중 화면의 넘김을 잃는 결함이다. `a135` 3차 리뷰에서 발견했고, `a135` 전의 `main`(`9c9e8ed2`)에서도 같다.

넘김 키의 원인(하네스로 재현하고 코드에서 확인함): 목록을 열면 `LoadIndexFilePostAction` → `UpdateDisplayPanelData` → `RefreshSlidesFonts(Gf.OutputItem)`이 송출 중인 줄을 새 목록의 서식으로 다시 그린다. `RefreshSlidesFonts`는 줄의 종류를 보지 않고 `Gf.FormatDisplayLyrics`를 불러 가사를 슬라이드로 다시 자른다. PowerPoint 줄에는 가사가 없으므로 슬라이드 수가 19에서 1로 바뀌고 절 표시도 덮인다. 송출 창 쪽(`FrmLaunchShow.Remote_FormatChanged`)은 이미 PowerPoint 줄을 건너뛴다. 운영자 창 쪽에만 이 조건이 없었다.

"다음" 키만의 문제가 아니다. 슬라이드 수가 1이면 "마지막"은 첫 슬라이드를 보내고, "이전"과 슬라이드 고르기는 쇼만 움직이고 송출 창의 슬라이드 번호는 그대로 남는다. 자료 표시줄의 단추와 "배경 없음"도 같은 메서드를 지나므로 같은 결함이 있다. 기본 서식 단추는 송출 중인 덱에는 닿지 않고(`UseDefaultFormat`이 꺼져 있어 바로 돌아간다) 미리보기의 덱에만 닿는다.

회중 화면이 덮이는 원인(1차 리뷰에서 화면의 색으로 발견하고, 하네스로 다시 측정함): 목록을 열면 `SetMainDefaultBackScreen` → `FrmLaunchShow.Remote_DefaultBackgroundChanged`가 송출 중인 줄의 종류를 보지 않고 `Gf.SetShowBackground`를 부른다. 덱을 송출하는 동안 송출 창은 PowerPoint 쇼 위에서 투명해야 하는데, 이 호출이 창을 새 목록의 배경으로 칠한다. 넘김 키는 그 배경 밑에서 쇼를 움직인다. 배경 그림이나 기본 배경색을 바꾸는 길(`Remote_BackgroundChanged`)도 같다.

같은 뿌리의 결함이 두 개 더 있다. 라이브 카메라를 끄면 송출 창이 줄 번호로 줄을 다시 읽으므로, 그사이에 다른 목록을 골랐으면 새 목록의 같은 번호 줄이 나온다. 한 모니터 쇼에서 N 키(코드 표시)를 누르면 송출 중인 덱의 슬라이드 수가 1이 된다.

## What Changes

1. 운영자 창이 줄을 다시 그릴 때 PowerPoint 줄의 슬라이드 수와 절 표시는 바꾸지 않는다. 그 값은 파일에서 온 것이다.
2. 같은 메서드를 쓰는 자료 표시줄의 단추, "배경 없음", 미리보기의 PowerPoint 줄도 같은 규칙으로 고쳐진다.
3. 배경이 바뀌어도(다른 목록, 서식 틀, 배경 그림, 기본 배경색) 송출 창은 송출 중인 덱 위에서 투명한 채로 있다. 쇼가 끝났거나 시작하지 못한 덱의 자리에는 지금처럼 새 배경이 보인다.
4. 라이브 카메라를 끄면 송출 중이던 줄이 그대로 돌아온다. 그 번호의 줄이 다른 줄로 바뀌어 있을 때만 줄 번호 대신 줄 자신으로 다시 읽는다.
5. N 키는 송출 중인 덱의 슬라이드 수를 바꾸지 않는다.

## 바뀌지 않는 것

- 새 목록의 줄을 보내는 방법은 그대로다.
- 찬양, 성경, 텍스트, 미디어 줄은 지금처럼 새 목록의 배경과 서식을 받고 다시 잘린다. 찬양과 성경 줄의 넘김 키는 고치기 전에도 들었다.
- `a135`의 규칙: PowerPoint 줄을 송출하는 중에는 목록의 다른 파일을 미리 열지 않는다. 목록이 바뀌면 대기열을 다시 채운다.
- Black/Clear, 쇼 종료, 편집한 덱을 다시 읽는 경로, 키 표, WPF 앱 Axicultus.

## Impact

- 코드: `Axicultuss\Forms\FrmMain.Formats.cs`(`RefreshSlidesFonts`), `FrmLaunchShow.Remote.cs`(`Remote_BackgroundChanged`), `FrmLaunchShow.Media.cs`(`ReloadLiveItem`), `FrmLaunchShow.Keys.cs`(`ToggleShowNotations`).
- 기준: `a135` 브랜치 `dc2b6653`. `a135`, `a136`이 먼저 `main`에 들어간다. `a136`은 이 파일을 고치지 않는다.
