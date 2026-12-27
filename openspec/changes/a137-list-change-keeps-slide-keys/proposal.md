# a137 송출 중에 다른 목록을 골라도 덱의 넘김 키가 듣는다 (Axicultuss)

## Why

PowerPoint 줄을 송출하는 중에 운영자가 운영자 창에서 다른 예배 목록을 고르면 두 가지가 잘못된다. 새 목록의 배경이 송출 중인 덱을 덮고, "다음 슬라이드" 키가 듣지 않는다. 줄을 다시 보낼 때까지 그대로다. 예배 중에 회중 화면의 넘김을 잃는 결함이다. `a135` 3차 리뷰에서 발견했고, `a135` 전의 `main`(`9c9e8ed2`)에서도 같다.

넘김 키의 원인(하네스로 재현하고 코드에서 확인함): 목록을 열면 `LoadIndexFilePostAction` → `UpdateDisplayPanelData` → `RefreshSlidesFonts(Gf.OutputItem)`이 송출 중인 줄을 새 목록의 서식으로 다시 그린다. `RefreshSlidesFonts`는 줄의 종류를 보지 않고 `Gf.FormatDisplayLyrics`를 불러 가사를 슬라이드로 다시 자른다. PowerPoint 줄에는 가사가 없으므로 슬라이드 수가 19에서 1로 바뀌고 절 표시도 덮인다. 송출 창 쪽(`FrmLaunchShow.Remote_FormatChanged`)은 이미 PowerPoint 줄을 건너뛴다. 운영자 창 쪽에만 이 조건이 없었다.

"다음" 키만의 문제가 아니다. 슬라이드 수가 1이면 "마지막"은 첫 슬라이드를 보내고, "이전"과 슬라이드 고르기는 쇼만 움직이고 송출 창의 슬라이드 번호는 그대로 남는다. 자료 표시줄의 단추와 "배경 없음"도 같은 메서드를 지나므로 같은 결함이 있다. 기본 서식 단추는 송출 중인 덱에는 닿지 않고(`UseDefaultFormat`이 꺼져 있어 바로 돌아간다) 미리보기의 덱에만 닿는다.

회중 화면이 덮이는 원인(1차 리뷰에서 화면의 색으로 발견하고, 하네스로 다시 측정함): 목록을 열면 `SetMainDefaultBackScreen` → `FrmLaunchShow.Remote_DefaultBackgroundChanged`가 송출 중인 줄의 종류를 보지 않고 `Gf.SetShowBackground`를 부른다. 덱을 송출하는 동안 송출 창은 PowerPoint 쇼 위에서 투명해야 하는데, 이 호출이 창을 새 목록의 배경으로 칠한다. 넘김 키는 그 배경 밑에서 쇼를 움직인다. 배경 그림이나 기본 배경색을 바꾸는 길(`Remote_BackgroundChanged`)도 같다.

같은 뿌리의 결함이 두 개 더 있다. 라이브 카메라를 끄면 송출 창이 줄 번호로 줄을 다시 읽으므로, 그사이에 다른 목록을 골랐으면 새 목록의 같은 번호 줄이 나온다. 한 모니터 쇼에서 N 키(코드 표시)를 누르면 송출 중인 덱의 슬라이드 수가 1이 된다.

2차 리뷰에서 같은 상황의 오래된 결함을 더 찾았고 하네스로 다시 측정했다.

- 다른 목록을 고른 뒤 그 목록을 편집하면 새 목록의 줄이 회중에게 나간다. 목록을 새로 열면 송출 중인 줄의 표시가 없다. `UpdateOutputCurItemNo`는 표시가 없으면 출력을 1번 줄로 정하므로, 다음 넘김 키가 새 목록의 1번 줄을 보낸다. 새 목록에서 번호가 같은 줄을 지우면 `RemoveWorshipListSong`이 "송출 중인 줄을 지웠다"고 보고 키 없이도 다음 줄을 바로 보낸다.
- 찬양이나 성경 줄을 송출하는 중에 다른 목록을 고르고 기본 서식 단추를 누르면 송출 창이 줄 번호로 줄을 다시 읽어 새 목록의 줄을 보낸다(`Remote_SongChanged`).
- 목록을 고르면 앱이 PowerPoint에 "지금 슬라이드로 가라"는 요청을 두 번 한다. 이 요청은 도는 영상이나 전환을 끝낸다.

3차 리뷰에서 오래된 결함을 두 개 더 찾았고 하네스로 다시 측정했다. 사용자가 정한 것이 하나 있다.

- 줄이 같은 복사본 목록(예: 지난주 목록을 복사한 이번 주 목록)을 송출 중인 줄의 목록으로 잘못 본다. 복사본에서 같은 번호의 줄을 지우면 이웃 줄이 바로 나간다.
- 송출 중인 줄이나 그 앞에 파일, 미디어, 목록 파일을 넣으면 줄 번호가 따라가지 않는다. "다음 줄"은 송출 중인 덱을 처음부터 다시 보내고, "이전 줄"은 한 줄 더 앞을 보낸다. 송출 중인 줄의 자리에 파일 두 개를 넣고 첫째를 지우면 둘째 파일이 바로 회중에게 나간다.
- 사용자의 결정(b): 비워진 목록이 송출 중인 항목의 목록일 때만 쇼를 멈춘다.

## What Changes

1. 운영자 창이 줄을 다시 그릴 때 PowerPoint 줄의 슬라이드 수와 절 표시는 바꾸지 않는다. 그 값은 파일에서 온 것이다.
2. 같은 메서드를 쓰는 자료 표시줄의 단추, "배경 없음", 미리보기의 PowerPoint 줄도 같은 규칙으로 고쳐진다.
3. 배경이 바뀌어도(다른 목록, 서식 틀, 배경 그림, 기본 배경색) 송출 창은 송출 중인 덱 위에서 투명한 채로 있다. 쇼가 끝났거나 시작하지 못한 덱의 자리에는 지금처럼 새 배경이 보인다.
4. 라이브 카메라를 끄면 송출 중이던 줄이 그대로 돌아온다. 그 번호의 줄이 다른 줄로 바뀌어 있을 때만 줄 번호 대신 줄 자신으로 다시 읽는다.
5. N 키는 송출 중인 덱의 슬라이드 수를 바꾸지 않는다.
6. 송출 중인 줄이 지금 열린 목록의 줄이 아니면, 목록을 편집해도 출력은 그 줄에 남는다. 판단은 한 곳(`Gf.IsRowOfOpenList`)에서 한다. 송출 중인 줄의 목록을 다시 열고 편집하면 줄 번호와 표시가 돌아온다.
7. 기본 서식 단추와 슬라이드 번호가 어긋난 넘김도 같은 판단을 쓴다: 그 번호의 줄이 다른 줄이면 송출 중인 줄 자신을 다시 읽는다.
8. 목록을 고를 때는 도는 쇼에 "지금 슬라이드로 가라"는 요청을 하지 않는다. 쇼가 끝났는지만 묻는다. Black, Clear, 참고 알림, 표시 키, 카메라, Go Live의 요청은 그대로다.
9. 송출한 줄의 목록 이름을 기억하고(`Gf.Show.OutputList`), 열린 목록의 이름과 같을 때만 송출 중인 줄의 목록으로 본다. 목록은 모두 한 폴더의 파일이라 이름이 겹치지 않는다. 목록의 이름을 바꾸면 기억한 이름도 바뀐다. 목록 파일이나 설정에 저장하는 것은 없다.
10. 목록이 비워지면 송출 중인 줄의 목록일 때만 쇼를 멈춘다. 다른 목록이거나 목록에서 보내지 않은 항목이면 쇼는 이어진다. 찬양집에서 보낸 항목은 예배 목록의 줄에 송출 표시를 하지 않는다.
11. 파일, 미디어, 안내 화면, 목록 파일을 넣은 뒤에도 찬양을 넣은 뒤처럼 줄 번호가 송출 중인 줄을 따라간다.

## 바뀌지 않는 것

- 새 목록의 줄을 보내는 방법은 그대로다.
- 찬양, 성경, 텍스트, 미디어 줄은 지금처럼 새 목록의 배경과 서식을 받고 다시 잘린다. 찬양과 성경 줄의 넘김 키는 고치기 전에도 들었다.
- `a135`의 규칙: PowerPoint 줄을 송출하는 중에는 목록의 다른 파일을 미리 열지 않는다. 목록이 바뀌면 대기열을 다시 채운다.
- 송출 중인 줄의 목록이 열려 있을 때의 편집: 줄 번호가 줄을 따라가고, 송출 중인 줄을 지우면 이웃 줄이 나간다.
- 송출 중인 줄의 목록에서 마지막 한 줄까지 지우면 쇼가 멈춘다. 목록 비우기 메뉴는 어느 목록에서도 쇼를 멈추지 않는다.
- Black/Clear, 쇼 종료, 편집한 덱을 다시 읽는 경로, 키 표, WPF 앱 Axicultus.

## Impact

- 코드: `Axicultuss\Forms\FrmMain.Formats.cs`(`RefreshSlidesFonts`), `FrmLaunchShow.Remote.cs`(`Remote_BackgroundChanged`), `FrmLaunchShow.Media.cs`(`ReloadLiveItem`), `FrmLaunchShow.Keys.cs`(`ToggleShowNotations`), `FrmMain.Show.cs`(`UpdateOutputCurItemNo`, `SetOutputRow`), `FrmMain.WorshipList.cs`(`RemoveWorshipListSong`, `AddExternalFileToWorshipList`), `FrmManageItemLists.cs`(이름 바꾸기), `FrmMain.Logic.cs`(`CopyPreviewToOutput`, `UpdateWorshipShowIcons`, `ShowSlide`), `FrmLaunchShow.cs`(`ShowSlide`), `Global\gfUtility.cs`(`IsRowOfOpenList`), `Global\LiveShowState.cs`(`ListLoading`, `OutputList`).
- 기준: `a135` 브랜치 `dc2b6653`. `a135`, `a136`이 먼저 `main`에 들어간다. `a136`도 `FrmMain.Show.cs`, `FrmMain.Logic.cs`, `FrmLaunchShow.cs`를 고치지만 자리가 달라 자동으로 합쳐진다. 겹치는 것은 하네스의 `A134FirstShowPhase.cs`와 `README.md`뿐이다(양쪽을 모두 둔다).
