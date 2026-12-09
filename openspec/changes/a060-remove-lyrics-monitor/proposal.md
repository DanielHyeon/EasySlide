# Axicultuss의 가사 모니터를 없앤다

## Why

가사 모니터(`FrmLyricsScreen`)는 무대용 확인 화면이다. 쇼가 시작되면 저절로 열린다(`FrmLaunchShow.cs:207` → `FrmLaunchShow.Media.cs:102-120`). 설정에서 모니터를 "None"으로 두지 않으면 열리고, `AlwaysTrySecondaryLyricsMonitor`(기본 1) 때문에 지정한 모니터가 없어도 출력이 아닌 남는 모니터에 뜬다(`MonitorLayout.cs:103-108`). 운영자는 2026-12-09에 "왼쪽 목록이 안 나오고, 제대로 동작하지 않고, 글꼴이 너무 크고, 필요한지 모르겠다"고 했다. 점검 결과:

- 다음 항목 칸은 PPT·미디어·간격 항목이면 늘 비어 있다(`LoadItem`이 D/B/T/I/W만 다룬다). 무대 메시지 칸은 메시지가 없어도 높이의 약 26%를 차지한다. 창이 포커스를 받지 않아 현재 항목 강조가 비활성 색으로 거의 보이지 않는다. 저장된 분할 비율이 목록을 30 px까지 줄인다.
- 글꼴은 `크기 × 모니터 폭 / 960` pt다(1920 폭, 기본 22에서 가사 44 pt, 목록 29 pt). DPI 배율이 그 위에 곱해진다.
- 쇼 중에 바꾼 글꼴·색은 반영되지 않는다. 창 크기를 자동 배율 전에 정해 모니터를 넘을 수 있다.
- WPF 앱에는 이런 창이 없다(무대 화면은 메뉴로 여는 `PreviewWindow`).

운영자 결정(2026-12-09): **없앤다.**

키 화면(a053)과의 관계: 운영자가 2026-12-09 교회 PC에서 키 화면이 "아무 반응이 없다"고 했다. 코드상 원인 후보 둘:

1. 가사 모니터가 설정되어 있으면(`options\LyricsMonitorName`이 "None"이 아니거나 사용자 지정 영역. 기본은 "None") `DisplayInfo.Lyrics`는 쇼를 하지 않을 때도 그 모니터로 풀려 있다. 저장된 이름을 찾지 못하면 `AlwaysTrySecondaryLyricsMonitor`(기본 1)로 남는 모니터를 잡는다(`DisplayInfo.ResolveLaunchDisplays`, `MonitorLayout.ResolveLyrics`). 키 화면은 그 모니터를 "다른 출력 화면"으로 거절한다(`FrmMain.Captions.cs:427`, `CaptionKeyScreen.Refusal`). 교회 PC는 HDMI 출력이 넷이라 ATEM 입력 3으로 가는 모니터가 그 자리일 수 있다. 이 변경이 이 원인을 없앤다.
2. Axicultuss의 키 화면은 실제 모니터에 띄워 본 적이 없어(a053 design §4) Axicultuss 배선의 결함일 수도 있다.

운영자는 설치된 a053 빌드로 PC 앞에서 시험했다(원격 데스크톱 아님). 원인 찾기와 판단 기록, 급한 수정은 a064가 먼저 한다. 이 변경은 a064 뒤에 가사 모니터 자체를 없앤다.

사용 흐름: 쇼 시작/종료, 설정(모니터), 알림 창, 예배 순서.

## What Changes

- `FrmLyricsScreen`(cs, Designer, resx, ko.resx)을 지운다. 쇼는 가사 모니터를 열지도 닫지도 않는다.
- 본창 출력 영역의 무대 메시지 칸과 보내기/지우기 버튼(`OutputTextBoxLM`, `OutputBtnLMSend`, `OutputBtnLMClear`, `panelOutputLM1`)과 그 처리 코드를 지운다.
- 알림 창(`FrmShowAlert`)의 가사 모니터 알림 묶음을 지운다.
- 설정 창의 가사 모니터 묶음(`groupBoxLM`, `checkBoxLMBox`)을 지운다.
- 모니터 배치에서 가사 모니터 용도를 지운다(`DisplayInfo.Lyrics`, `MonitorLayout.ResolveLyrics`, `MonitorPurpose.Lyrics`, `OutputScreenState.LyricsMonitorWidth`). 키 화면이 가사 모니터를 피하던 검사도 지운다(`FrmMain.Captions.cs:427`). 모니터 변경 시 다시 여는 코드(`FrmMain.Events.cs:283-299`)를 지운다.
- 가사 모니터 글을 만드는 코드(`Gf.FormatLyricsMonitorText`, `Gf.tbLyricsMonitorSpace`)와 쇼에서 그것을 부르는 곳, `LyricsMonitorStyle`, `MonitorSettings`의 Lyrics* 항목, `OperatorScreenOptions.ShowLyricsMonitorAlertBox`, `RegUtil`의 관련 상수를 지운다. 죽은 코드 `LyricsWindowAction`도 지운다.
- 레지스트리의 기존 가사 모니터 값은 읽지도 지우지도 않는다(남아 있어도 해가 없다).

## Non-goals

- WPF 앱은 바꾸지 않는다. WPF의 `LyricsMonitor*` 설정 키는 이름과 달리 회중 출력을 정하므로 건드리지 않는다.
- 무대 화면을 새로 만들지 않는다.

## 영향

- 라이브 송출: 쇼 시작·종료 경로에서 가사 모니터 호출이 빠진다(회중 화면 동작은 같다). 모니터 배치: 가사 용도가 없어진다. Office interop, DB: 영향 없음.
- 운영자에게 보이는 변화: 쇼 중 남는 모니터에 뜨던 창이 더 뜨지 않는다. 출력 영역의 메시지 칸, 설정의 가사 모니터 묶음, 알림 창의 가사 모니터 묶음이 없어진다.
