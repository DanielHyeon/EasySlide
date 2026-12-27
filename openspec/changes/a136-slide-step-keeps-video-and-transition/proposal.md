# a136 슬라이드를 넘겨도 동영상과 전환 효과가 끊기지 않는다 (Axicultuss)

## Why

Axicultuss에서 PowerPoint 줄을 송출하는 중에 다음 슬라이드로 넘기면, 새 슬라이드의 자동 재생 동영상이나 전환 효과가 거의 바로 끊긴다. 회중 화면에 그대로 보이는 결함이다. `a135` 작업 중에 하네스로 발견했고, 고치기 전 기준(`main` `9c9e8ed2`)에서도 같다.

추정 원인(구현 전에 측정으로 확인할 것): 넘김 명령이 PowerPoint 쇼를 한 장 넘긴 뒤, 송출 창이 `FrmLaunchShow.ShowSlide`에서 `ImplementPowerpointSlideMovement(..., Keys.None, CurSlide)`로 같은 슬라이드를 한 번 더 요청한다. PowerPoint는 같은 번호로 가라는 요청을 받으면 그 슬라이드를 처음부터 다시 그리거나 애니메이션을 끝낸다.

## What Changes

1. 넘김 명령으로 쇼가 이미 그 슬라이드에 있을 때는 송출 창이 같은 슬라이드를 다시 요청하지 않는다.
2. 쇼가 다른 슬라이드에 있을 때(운영자가 번호를 골라 이동, 다른 줄에서 돌아옴, PowerPoint에서 직접 넘김)는 지금처럼 그 슬라이드로 이동한다.
3. 운영자 창의 같은 경로(`FrmMain.Logic.cs`의 `ShowSlide`)가 같은 결함을 내는지 확인하고, 내면 같은 규칙으로 고친다.

## 바뀌지 않는 것

- 클릭 애니메이션이 있는 슬라이드에서 넘김 키가 애니메이션 단계를 하나씩 진행하는 동작.
- 쇼의 끝에 닿았을 때의 처리, 쇼가 끝났거나 시작되지 않았을 때의 기본 배경.
- PowerPointGate 규칙, 미디어 키 표(`MediaKeys.cs`), WPF 앱 Axicultus의 동작.
- 편집한 덱을 다시 읽는 경로(Live reload)와 Black/Clear에서 돌아오는 동작.

## Impact

- 코드: `Axicultuss\Forms\FrmLaunchShow.cs`, 필요하면 `FrmMain.Logic.cs`, `OfficeLib\PowerPoint.cs`(`ImplementPowerpointSlideMovement`). `OfficeLib`를 고치면 Axicultus가 그 경로를 쓰는지 확인한다.
- 기준: `a135` 브랜치 머리(`6a8db287`). `a135`의 하네스 항목(동영상, 전환)을 쓴다.
