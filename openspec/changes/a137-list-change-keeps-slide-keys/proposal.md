# a137 송출 중에 다른 목록을 골라도 덱의 넘김 키가 듣는다 (Axicultuss)

## Why

PowerPoint 줄을 송출하는 중에 운영자가 운영자 창에서 다른 예배 목록을 고르면, 그때부터 "다음 슬라이드" 키가 듣지 않는다. 줄을 다시 보낼 때까지 그대로다. 예배 중에 회중 화면의 넘김을 잃는 결함이다. `a135` 3차 리뷰에서 발견했고, `a135` 전의 `main`(`9c9e8ed2`)에서도 같다.

원인(하네스로 재현하고 코드에서 확인함): 목록을 열면 `LoadIndexFilePostAction` → `UpdateDisplayPanelData` → `RefreshSlidesFonts(Gf.OutputItem)`이 송출 중인 줄을 새 목록의 서식으로 다시 그린다. `RefreshSlidesFonts`는 줄의 종류를 보지 않고 `Gf.FormatDisplayLyrics`를 불러 가사를 슬라이드로 다시 자른다. PowerPoint 줄에는 가사가 없으므로 슬라이드 수가 19에서 1로 바뀌고 절 표시도 덮인다. 송출 창 쪽(`FrmLaunchShow.Remote_FormatChanged`)은 이미 PowerPoint 줄을 건너뛴다. 운영자 창 쪽에만 이 조건이 없었다.

"다음" 키만의 문제가 아니다. 슬라이드 수가 1이면 "마지막"은 첫 슬라이드를 보내고, "이전"과 슬라이드 고르기는 쇼만 움직이고 송출 창의 슬라이드 번호는 그대로 남는다. 목록의 서식 단추(자료 표시줄, 배경 없음, 기본 서식)도 같은 메서드를 지나므로 같은 결함이 있다.

## What Changes

1. 운영자 창이 줄을 다시 그릴 때 PowerPoint 줄의 슬라이드 수와 절 표시는 바꾸지 않는다. 그 값은 파일에서 온 것이다.
2. 같은 메서드를 쓰는 서식 단추와 미리보기의 PowerPoint 줄도 같은 규칙으로 고쳐진다.

## 바뀌지 않는 것

- 다른 목록을 고른 뒤 송출 중인 줄은 계속 보이고, 새 목록의 줄을 보내는 방법은 그대로다.
- 찬양, 성경, 텍스트, 미디어 줄은 지금처럼 새 목록의 서식으로 다시 자른다. 찬양과 성경 줄의 넘김 키는 고치기 전에도 들었다.
- `a135`의 규칙: PowerPoint 줄을 송출하는 중에는 목록의 다른 파일을 미리 열지 않는다. 목록이 바뀌면 대기열을 다시 채운다.
- Black/Clear, 쇼 종료, 편집한 덱을 다시 읽는 경로, 키 표, WPF 앱 Axicultus.

## Impact

- 코드: `Axicultuss\Forms\FrmMain.Formats.cs`(`RefreshSlidesFonts`) 한 곳, 5줄.
- 기준: `a135` 브랜치 `dc2b6653`. `a135`, `a136`이 먼저 `main`에 들어간다. `a136`은 이 파일을 고치지 않는다.
