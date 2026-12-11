# a078 다음 항목의 그림 바로잡기, 같은 문제는 빨간 칩 하나

## Why

a077을 시험하다가 예전부터 있던 문제를 찾았다(2026-12-11). 운영자가 이어서 고치기로 했다.

1. WPF 썸네일이 네 줄짜리 슬라이드의 마지막 줄을 자른다("사도신경" 2, 7, 10장). 송출 창은 자르지 않는다. a075의 "본창의 그림은 송출 창과 같다"가 깨진 것이다.
2. Axicultuss: 썸네일 줄이 꺼져 있을 때 작은 그림을 한 번 못 그리면, 다음 항목을 고를 때까지 비어 있다.
3. WPF: 새 PPT를 읽는 동안 새 제목 옆에 앞 PPT의 그림이 보인다. 운영자가 잘못된 항목으로 착각할 수 있다.
4. WPF: 썸네일 줄을 켜면 그림 없는 동영상에 검은 칸이 나온다.
5. ATEM이 끊기면 ATEM 칩과 "ATEM 미디어 풀" 칩이 함께 빨갛다. a077 스펙의 "한 문제는 한 칩에만"과 다르다.
6. `BlackmagicSdkTests.ATransferThatHangsIsCancelledAndOneTheSwitcherFailedIsNot`가 전체 병렬 실행에서 가끔 실패한다.

자세한 단서는 보관된 a077 tasks.md 6.6에 있다(파일과 줄 번호).

## What Changes

- WPF 축소판은 앞 장의 줄 수와 상관없이 송출 창과 같은 줄을 모두 그린다.
- 작은 그림은 늘 지금 미리보기 항목의 것이다. 새 그림이 준비될 때까지는 줄의 바탕색이고, 앞 항목의 그림을 보이지 않는다.
- 그리기에 실패하면 정해진 횟수만 다시 시도한다. 끝없이 다시 그리지 않는다.
- 그림 없는 항목에는 썸네일 칸을 만들지 않는다.
- ATEM 연결이 원인이면 ATEM 칩만 빨강이다. 미디어 풀 칩은 회색이고 ATEM을 기다린다고 말한다.
- 가끔 실패하는 시험은 시간에 기대지 않게 고친다.

## 하지 않는 것

- 송출 창이 그리는 방식은 바꾸지 않는다. 송출 그림은 픽셀까지 그대로여야 한다.
- 썸네일 속도 목표(a070, a074)는 바꾸지 않는다.

## Impact

- Axicultus: `MainWindow.LiveView.NextSlides.cs`, `Controls/LyricParagraphSurface.cs`, `Shell/MainViewModel.cs`, `Rendering/PowerPointPreviewViewModel.cs`
- Axicultuss: `Forms/FrmMain.LiveView.NextSlides.cs`
- Axicultus.Captions: `CaptionConsole.Status.cs`
- 스펙: live-view, live-camera-captions