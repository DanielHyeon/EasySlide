# a135: Axicultuss의 Live는 목록의 PowerPoint 파일을 기다리지 않는다

## Why

운영자가 Axicultuss에서 Live를 누르면 송출 창이 뜰 때까지 약 5초가 걸린다고 알렸다. a134에서 격리된 복사본으로 쟀다(`D:\claude-work\easislides\a134\report.txt`, 하네스 단계 `a134`).

| 목록의 PowerPoint 파일 수 | 보낸 줄 | 앱을 켠 뒤 첫 Live | 쇼를 끝내고 다시 Live |
|---|---|---|---|
| 11 | 찬양 | 5.96초 | 5.12초 |
| 4 | 찬양 | 2.80초 | - |
| 0 | 찬양 | 0.19초 | - |

원인은 측정으로 확인했다.

- `FrmMain.Start_Presentation`은 송출 창을 띄우기 전에 `gfFileHelpers.PreLoadPowerpointFiles`를 부른다. 이 함수는 목록의 PowerPoint 파일을 화면 스레드에서 한 개씩 모두 연다. 기다린 시간의 96%가 여기에서 쓰인다.
- `OfficeLib.PowerPoint.Open`은 파일마다 편집 창을 띄워서 연다(`OpenShowCopy(..., MsoTriState.msoTrue, ...)`). 같은 파일 11개를 편집 창 없이 열면 0.81초, 편집 창을 띄우면 5.60초가 걸린다.
- 쇼를 끝내면 파일을 닫으므로, 다시 Live를 누를 때마다 같은 시간을 기다린다.
- Axicultus(WPF)는 파일을 미리 열지 않는다. 같은 목록에서 0.08초였다. 고칠 것이 없다.

## What Changes

두 단계로 고친다. 단계 A가 끝나고 확인된 뒤에 단계 B를 한다.

**단계 A: 편집 창 없이 연다**

1. 미리 여는 PowerPoint 파일은 편집 창 없이 연다. 파일마다 하던 창 활성화와 최소화는 필요 없으면 없앤다.
2. 편집 창 없이 연 파일로 슬라이드 쇼를 시작한다. 송출 중 덱 다시 읽기(`OfficeLib\PowerPoint.LiveReload.cs`)가 이미 이렇게 한다.
3. 먼저 증명한다: 편집 창 없이 연 덱의 쇼가 지금과 같이 보이는지 잰 뒤에 바꾼다.

**단계 B: 송출 창을 먼저 띄운다**

4. Live는 송출 창을 먼저 띄운다. 송출 창을 띄우기 전에는 지금 보내는 줄에 필요한 파일만 연다. 보내는 줄이 PowerPoint 줄이 아니면 아무 파일도 기다리지 않는다.
5. 나머지 파일은 송출 창이 뜬 뒤 앱이 한가할 때 한 개씩 연다. 운영자의 키와 클릭이 파일 하나를 여는 시간보다 오래 기다리지 않는다.
6. 아직 열리지 않은 PowerPoint 줄을 보내면 그 파일을 그때 열고 보낸다. 다른 파일을 기다리지 않는다.
7. 여는 도중에 쇼를 끝내거나 앱을 닫으면 남은 열기를 그만두고, 열린 파일은 지금처럼 닫는다. 숨은 PowerPoint가 남지 않는다.
8. 3차: PowerPoint 줄이 송출 중인 동안에는 아무 파일도 미리 열지 않는다(spec과 tasks.md 참조).
9. 열지 못한 파일을 알리는 방식이 보낸 줄에서 바뀐다. 줄을 보냈는데 그 파일이 열리지 않으면, 보낼 때마다 파일 이름을 바로 알린다. 그 파일은 줄을 다시 보낼 때마다 다시 열어 본다.

**바뀌지 않는 것**

- PowerPoint 줄을 보낸 뒤 회중 화면에 보이는 것: 쇼 창의 위치와 순서(`fix-ppt-slideshow-behind-window`), 발표자 보기 없음(`fix-presenter-view`), 맞는 프레젠테이션(`fix-ppt-wrong-presentation`), 동영상과 애니메이션, 슬라이드 넘김.
- 키보드 포커스: 쇼를 시작해도 운영자 창에 남는다.
- 사용자가 PowerPoint에서 직접 열어 둔 파일은 닫거나 숨기거나 바꾸지 않는다.
- PowerPoint가 응답하지 않을 때의 규칙(`PowerPointGate`, `Gf.PowerPointPreloadPending`, 알림 한 번).
- 앱이 한가할 때 미리 열다가 열지 못한 파일을 알리는 방식: 마지막 파일까지 열어 본 뒤 목록 전체에 대해 한 번 알린다. 찾을 수 없는 파일을 알리는 방식.
- 쇼 도중에 목록이 바뀔 때 새 파일을 여는 것(같은 함수를 쓴다. 단계 B의 규칙을 따른다).
- 모니터 한 대 구성의 시작 순서에서 운영자가 보는 것.
- Axicultus(WPF)와 두 앱의 키 표.

## Impact

- 코드: `OfficeLib\PowerPoint.cs`(Open), `Axicultuss\Global\gfFileHelpers.cs`(미리 열기), `Axicultuss\Forms\FrmMain.Show.cs`(시작 순서), 쇼 도중 목록 변경 자리(`FrmMain.Logic.cs`).
- `OfficeLib`는 두 앱이 함께 쓴다. Axicultus가 `Open`을 쓰는지 먼저 확인하고, 쓰면 그 동작이 바뀌지 않게 한다.
- 수치 기준: 어떤 경우에도 base(main 9c9e8ed2)보다 느려지지 않는다. PowerPoint 줄을 보낸 뒤 첫 슬라이드가 보일 때까지의 시간도 잰다.
