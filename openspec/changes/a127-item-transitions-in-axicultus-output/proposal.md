# a127 항목에 정한 전환 효과가 Axicultus 송출 화면에 적용된다

## Why

a124를 하면서 찾은 차이다. 운영자가 2026-12-25에 별도 change로 분리하기로 정했다.

- 예배 목록의 항목은 자기 전환 효과를 가질 수 있다. 목록 파일에는 `72`(항목 전환)와 `73`(슬라이드 전환)으로 저장된다.
- Axicultus는 이 값을 읽고 다시 저장한다(`Axicultus/Library/SongFormatData.cs`의 `ItemTransitionName`, `SlideTransitionName`). 하지만 송출 화면은 이 값을 쓰지 않는다. 송출 화면은 전체 설정의 전환(`liveOutput.lyricsMonitorItemTransitionName`, `liveOutput.lyricsMonitorSlideTransitionName`)만 따른다.
- Axicultuss는 이 값을 쓴다(`Axicultuss/Global/gfDisplay.cs:123-124`, `280-287`). 항목이 기본 서식을 쓰면 목록의 전환을, 자기 서식을 쓰면 항목의 전환을 따른다. 항목이 처음 나올 때는 항목 전환을, 그 뒤에는 슬라이드 전환을 쓴다.

그래서 같은 목록이 두 앱에서 다르게 넘어간다. 운영자가 항목 설정 패널에서 전환을 골라도 Axicultus에서는 아무 일도 일어나지 않는다.

## What Changes

1. Axicultus 송출 화면은 자기 서식을 쓰는 항목에서 그 항목의 전환(72, 73)을 따른다. 기본 서식을 쓰는 항목은 지금처럼 목록(전체 설정)의 전환을 따른다. 항목 설정 패널에서 전환을 정할 수 없는 항목(PowerPoint, 미디어, 공지, Word)도 지금처럼 목록의 전환을 따른다.
2. 항목이 송출 화면에 처음 나올 때는 항목 전환을, 같은 항목 안에서 넘길 때는 슬라이드 전환을 쓴다. Axicultuss의 규칙과 같다.
3. a124의 규칙은 항목의 전환에도 그대로 적용된다. "None"은 바로 넘어가고, Fade는 이전 화면 위에서 겹쳐 넘어간다.

구현 전에 먼저 측정한다. Axicultus에서 항목의 전환이 어디까지 전달되고 어디서 버려지는지, 항목 설정 패널이 고른 값을 실제로 72와 73에 쓰는지 확인한다.

## Impact

- 코드: `Axicultus/Shell/OutputWindowViewModel.cs`(`ContentTransitionKind`), `Axicultus/OutputWindow.xaml.cs`, 항목의 서식을 송출로 넘기는 곳(`MainViewModel`), `Axicultus/Library/SongFormatData.cs`.
- 바뀌지 않는 것: 목록 파일의 형식(72, 73의 값과 이름), 설정 키와 기본값, Axicultuss, a124가 정한 전환의 모양, 페이드 시간.
- 운영자가 보게 되는 차이: 항목에 전환을 따로 정해 둔 목록은 Axicultus에서도 그 전환으로 넘어간다. 지금까지는 전체 설정의 전환으로 넘어갔다. 항목에 전환을 정하지 않은 목록은 달라지지 않는다.
- a124(`fix/a124-output-change-without-blink`) 위에서 만든다. a124가 main에 들어간 뒤에 병합한다.
