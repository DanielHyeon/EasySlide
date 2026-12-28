# a136 슬라이드를 넘겨도 동영상과 전환 효과가 끊기지 않는다 (Axicultuss)

## Why

Axicultuss에서 PowerPoint 줄을 송출하는 중에 다음 슬라이드로 넘기면, 새 슬라이드의 자동 재생 동영상이나 전환 효과가 거의 바로 끊긴다. 회중 화면에 그대로 보이는 결함이다. `a135` 작업 중에 하네스로 발견했고, 고치기 전 기준(`main` `9c9e8ed2`)에서도 같다.

원인(측정으로 확인함): 넘김 명령이 PowerPoint 쇼를 한 장 넘긴 뒤, 송출 창이 `FrmLaunchShow.MoveToSlideLiveItem(Refresh)`에서 `ImplementPowerpointSlideMovement(F5)`로 같은 슬라이드를 한 번 더 요청한다. PowerPoint는 이미 있는 슬라이드로 가라는 요청을 받으면 그 슬라이드의 동영상과 전환 효과를 끝낸다. 처음에 추정한 `ShowSlide`(`Keys.None`)는 원인이 아니었다.

## What Changes

1. 넘김 명령으로 쇼가 이미 그 슬라이드에 있을 때는 송출 창이 같은 슬라이드를 다시 요청하지 않는다.
2. 쇼가 다른 슬라이드에 있을 때(운영자가 번호를 골라 이동, 다른 줄에서 돌아옴, PowerPoint에서 직접 넘김)는 지금처럼 그 슬라이드로 이동한다.
3. 운영자 창에서 번호를 고를 때와 자동 넘김도 같은 명령을 쓰므로 같은 규칙으로 고친다.
4. PowerPointGate에서 송출 중인 슬라이드를 읽는 짧은 조회의 규칙을 바꾼다. 동영상이나 전환 효과가 나오는 동안 PowerPoint는 호출 하나에 35~65 ms가 걸려, 이 조회가 제한 시간 300 ms 안에 끝나지 못한다. 지금까지는 이때 PowerPoint가 "응답 없음"으로 판정되어 최대 2초 동안 넘김 명령이 거부되었다. 1번만 고치면 동영상이 끝까지 나오므로 동영상 중의 넘김이 거부된다. 그래서 두 변경은 함께 들어가야 한다.
   - 조회는 짧은 호출 두 개를 먼저 보낸다. 둘 다 답이 왔지만 남은 호출이 제한 시간 안에 끝날 수 없으면 조회를 멈추고 "바쁨"으로 둔다. "바쁨"인 2초 동안 조회만 쉬고 운영자의 명령은 실행한다.
   - 두 호출의 답을 제한 시간 안에 받지 못하면, PowerPoint의 창이 대답하더라도 지금처럼 "응답 없음"으로 알린다.

## 바뀌지 않는 것

- 클릭 애니메이션이 있는 슬라이드에서 넘김 키가 애니메이션 단계를 하나씩 진행하는 동작.
- 쇼의 끝에 닿았을 때의 처리, 쇼가 끝났거나 시작되지 않았을 때의 기본 배경.
- PowerPointGate의 나머지 규칙(명령과 무거운 작업의 제한 시간, "응답 없음"일 때의 거부와 2초마다의 재확인), 미디어 키 표(`MediaKeys.cs`), WPF 앱 Axicultus의 동작.
- 편집한 덱을 다시 읽는 경로(Live reload)와 Black/Clear에서 돌아오는 동작.

## Impact

- 코드: `OfficeLib\PowerPoint.cs`(`ImplementPowerpointSlideMovement`의 F5 경로, 송출 중인 슬라이드를 읽는 짧은 조회), `OfficeLib\PowerPointGate.cs`("바쁨" 규칙), `Axicultuss\Forms\FrmMain.Show.cs`. `FrmLaunchShow.cs`는 고치지 않았다.
- Axicultus(WPF)는 `PowerPointGate`의 제한 시간 상수만 쓰고, 바뀐 메서드는 호출하지 않는다. 상수 값은 그대로다.
- 기준: `a135` 브랜치의 2라운드 머리(`8ca4d870`, 병합 커밋 `aeca5f33`). `a135`의 하네스 항목(동영상, 전환)을 쓴다. `a135`가 먼저 `main`에 들어가야 한다.
