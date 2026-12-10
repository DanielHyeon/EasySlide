# a073 tasks

운영자가 D1~D9를 권장안대로 정했다(2026-12-10). main에 합치는 것은 D9에 따라 운영자가 따로 정한다.

## 0. 준비
- [x] 0.1 하네스 `gallery`로 지금 화면(두 앱, 열 펼침/접힘, 자막 탭)을 찍어 둔다(비교용).
  - 결과: Axicultuss `gallery,liveview`(a073-before-ss) 종료 코드 0, PASS 44, FAIL 없음. WPF `gallery,liveview`(a073-before-wpf) 종료 코드 0, PASS 49, FAIL 없음, 실제 데이터 그대로. Axicultuss 실행의 실제 데이터 비교 줄은 남기지 못했다(완료 실행에서 다시 확인한다). 그림은 `artifacts\a073-gallery\before\`(ss, wpf)에 복사해 두었다.

## 1. 옮기기 (열을 지우기 전에, 두 앱)
- [x] 1.1 D1: 출력 메뉴 세 항목, 다음 항목 줄의 ▾ 메뉴, 앱 안 F8.
  - 결과: 두 앱 모두 출력 메뉴의 "이전 항목 송출" 아래에 세 항목(Menu_CopyToOutput F8, Menu_CopyToOutputMoveNext, Menu_CopyToOutputStartShow)이 있다. 다음 송출 단추 오른쪽의 ▾(nextSendWays)가 같은 세 항목을 연다. 각 항목은 예전 미리보기 단추의 처리기와 명령을 그대로 쓴다. Axicultuss: F8은 전역 F8 옵션이 꺼져 있을 때 `ProcessCmdKey`가 처리한다(켜져 있으면 훅이 하므로 두 번 보내지 않는다). WPF: F8은 원래 앱 안에서도 동작했다. 출력 › 컨트롤 하위 메뉴의 F8 항목은 위로 옮겨 하나만 남겼다.
- [x] 1.2 D2: 예배 순서 열 아래 메모 띠. 메모 단추가 더는 미리보기를 펼치지 않는다.
  - 결과: Axicultuss는 `panelPreviewSessionNotes2`(PreviewNotes)를 예배 순서 탭으로 옮겨 목록 아래 80 DIP 띠로 둔다(`PlaceSessionNotes`, 목록 높이에서 뺀다). WPF는 `WorshipListPanel`에 `SessionNotesStrip`(읽기 전용, 80 DIP)을 두고 미리보기 안의 메모를 지웠다. 편집은 그대로 WL_Notes 단추. 메모 단추가 미리보기를 펼치던 코드(두 앱)를 지웠다.
- [x] 1.3 D3: 자막 탭 아래에 다음 항목 줄.
  - 결과: 다음 항목 줄을 송출 분할 안에서 송출 열 전체의 맨 아래로 옮겼다(Axicultuss `splitContainer2.Panel2`, WPF `OutputColumnHost` 마지막 행). 자막 탭이 열려 있으면 줄의 작은 그림이 보인다(축소판 줄은 송출 열과 함께 숨는다).
- [x] 1.4 D4: 패널 머리글 편집 단추(두 번 누르기 편집과 같은 일, 성경 구절 고치기 포함).
  - 결과: Axicultuss `itemSettingsEdit`는 `PreviewScreen_DoubleClick`을 그대로 부른다(성경 구절 다시 고르기 포함). WPF `itemSettingsEdit`는 미리보기 항목이 고른 예배 순서 행이면 예배 순서의 편집(`OpenSelectedWorshipItemEditorAsync`)을 연다. 아니면(라이브러리·성경 탭에서 온 미리보기) 상태 줄에 안내한다. WPF의 성경 항목 편집은 본문 편집 창이고 구절을 다시 고르지 않는다(운영자 확인 필요).
  - 버그: Axicultuss `PreviewScreen_DoubleClick`가 예배 순서 성경 항목에서 고른 행이 없으면 `Items[-1]`로 예외가 났다. 고른 행이 없으면 돌려 쓰지 않게 고쳤다.
- [x] 1.5 D5: 축소판의 절 표시.
  - 결과: 공용 `Axicultus.Core.VerseMarks`(절 코드와 머리글 → 1~99, C, B, E, T, W, P, Q). Axicultuss는 곡·성경 항목의 각 절 첫 슬라이드(`Slide[n,0]`, 나머지는 -1)에 `ImageCanvas.VerseMark`로 왼쪽 위 파란 표시를 그린다(`NextSlideMarks`). WPF는 페이지의 `SectionHeading`(이미 절의 첫 페이지에만 있다)으로 `nextSlideVerseMark`를 보인다. 누르면 그 슬라이드를 고르는 동작과 텍스트 목록의 키는 그대로다.
- [x] 1.6 D6: 축소판 위 큰 그림.
  - 결과: Axicultuss는 축소판에 마우스를 올리면(MouseHover) 그 그림을 320 DIP 폭으로 위에 띄우고 벗어나거나 누르면 닫는다(`nextSlideZoom`). 텍스트 슬라이드 그림은 이제 적어도 320 DIP 폭으로 저장한다. WPF는 축소판 툴팁이 열릴 때 텍스트 페이지를 320 DIP로 다시 그려 보여 준다(PowerPoint 슬라이드와 그 밖의 항목은 가진 그림 그대로).
- [x] 1.7 D7: 다음 항목 줄 제목의 n/m과 툴팁.
  - 결과: 제목 오른쪽에 미리보기 슬라이드 위치(두 장 이상일 때 "n/m"). 제목 툴팁은 "종류 · 선택 n/m"(WPF는 `PreviewPanelSourceText · PreviewPanelStatusText`, Axicultuss는 같은 문구를 FrmMain resx에 두었다).
- [x] 1.8 단위 테스트(메뉴 항목과 명령, 메모 띠 표시, 편집 단추가 고른 항목을 여는지, 절 표시 위치).
  - 결과: WPF `LiveViewStage2Tests`(D1~D7 구조), `MainWindowCollapsedTests`·`WinFormsMenuParityTests`·`MainViewModelTests.LiveView` 고침. Axicultuss `VerseMarksTests`(코드·머리글·위치), `LiveViewTests.TheNextStripShowsThePreviewSlidesPosition`. Axicultuss의 메뉴·띠·단추 동작은 하네스(3.4)가 확인한다.

## 2. 열 지우기
- [x] 2.1 Axicultuss: 열, 머리글, 막대, 덮어 보기, 보기 메뉴와 Ctrl+[, 폭 저장을 지운다. `PreviewScreen`은 화면 밖에 둔다. 축소판 줄은 예배 모드에서 늘 보인다.
  - 결과: `splitContainer2.Panel1`을 늘 접는다(`HidePreviewColumn`). 미리보기 컨트롤(`PreviewScreen`, 송출 단추, 절 단추)은 접힌 패널 안에 상태를 지닌 채 남는다. 막대(`_previewRail`), 머리글 토글, 덮어 보기, 보기 메뉴 `Menu_PreviewPane`, `PreviewPaneShown`·`OutputWidthRatio`·`PreviewLyricsHeightRatio` 읽기와 저장을 지웠다. Ctrl+[는 삼키고 아무 일도 하지 않는다. 축소판 줄은 예배 모드에서 늘 보인다(`NextSlidesShown => _worshipMode`). 상태 줄의 미리보기 몫은 키보드 표시를 뺀 나머지의 절반으로 바꿨다.
- [x] 2.2 WPF: 같은 일. `ClassicPreviewScene`은 화면 밖에 둔다(축소판의 VisualBrush와 스타일 조회가 계속 동작하는지 확인).
  - 결과: `PreviewSplit`(머리글, 송출 단추, 슬라이드·절 단추, 큰 화면 틀), 막대 `previewRail`, 덮어 보기 틀, 열 사이 막대, 보기 메뉴 `Menu_PreviewPane`을 지웠다. `ClassicRightConsole`의 앞 두 열은 폭 0이고, `ClassicPreviewScene`만 0×0 `Canvas`(`PreviewSceneHost`, 누르기 안 받음)에 960 DIP로 배치된다. 다음 항목 줄의 VisualBrush와 `LyricBodyHost` 스타일 조회는 그대로다(하네스 `liveview next slides`가 축소판과 미리보기 그림을 비교한다). VM의 `IsPreviewPaneShown`, `IsPreviewPeekOpen`, `TogglePreviewPane`, `OpenPreviewPeek`를 지우고 `IsNextSlidesShown`은 늘 참이다. Ctrl+[는 받아서 아무 일도 하지 않는다. 미리보기 영역 포커스는 `ClassicPreviewInfo`, 없으면 PowerPoint 축소판(`ClassicPreviewPowerPointSurface`)으로 간다.
- [x] 2.3 설정: 위 키를 더 읽지 않는다(지우지 않는다). 예전 설정 파일로 시작해도 문제없는지 테스트한다.
  - 결과: WPF `general.mainPreviewPaneShown`은 키와 기본값, 예전 설정 이전(`LegacySettingsMap`)이 남고 읽거나 쓰지 않는다. 테스트 `LiveView_ThePanelStateIsSaved_AnOldPreviewStateIsKeptButNotRead`(접힌 미리보기가 저장된 설정 파일로 시작해도 다음 슬라이드가 보이고 값은 그대로). Axicultuss는 `PreviewPaneShown`·`OutputWidthRatio`·`PreviewLyricsHeightRatio`를 읽지도 쓰지도 않는다. 하네스가 복사본에 예전 접힘 값(0)을 넣고 시작하며, 닫은 뒤 세 값이 그대로인지 본다(`CaptionTabPhase.AfterClose`).
- [x] 2.4 쓰지 않게 된 resx 문구와 메뉴 문구를 지운다. 두 언어 검사(UiTextCoverageTests)를 통과한다.
  - 결과: 두 언어에서 지웠다. MenuText `Output_PreviewToOutput`, `View_PreviewPane`; MainWindow `EditSessionNotes`, `PreviewToggleTip`, `PreviewPeekTip`, `PreviewRailTitle`, `CopyToOutputTip`, `CopyToOutputNextTip`, `GoLiveSelectedTip`; FrmMain `PreviewToggleTip`, `PreviewPeekTip`, `PreviewRailTitle`. UiText 검사 통과.

## 3. 하네스와 테스트 고치기
- [x] 3.1 Axicultuss 하네스: `Program.cs`의 `PreviewPaneShown` 강제 설정, `LiveViewPhase`(panel, preview collapse), `LiveViewCollapsedChecks`(rails, ctrl+brackets, peek preview, `SetPreviewShown`), `NextSlidesChecks`, `SlideFitChecks`, `CaptionTabPhase`(F2가 미리보기 상태를 지키는 검사), `SharedListPhase`(`PreviewNotes`). 직접 부르던 `btnToOutputMoveNext_Click`는 새 명령으로 바꾼다.
  - 결과: 복사본은 패널을 펼치고 예전 미리보기 값(`PreviewPaneShown`=0)을 넣고 시작한다. 미리보기 열을 접고 펼치던 검사(막대, Ctrl+[, 덮어 보기, `SetPreviewShown`)를 "열은 늘 접혀 있다, Ctrl+[는 아무 일도 안 한다"로 바꿨다. 닫은 뒤 `OutputWidthRatio`·`PreviewLyricsHeightRatio`·`PreviewPaneShown`이 그대로인지 본다. `btnToOutputMoveNext_Click` 직접 호출은 출력 메뉴 항목 클릭으로 바꿨다. 다음 항목 줄이 송출 열 맨 아래로 가서 축소판과 줄은 화면 좌표로 비교한다. 자막 탭은 보이는 동안 고른 행을 송출로 보낸다(a047 설계). captiontab 단계가 자막 탭을 연 채 끝나 liveview의 고르기 검사가 실패했다. 그래서 captiontab 단계 끝에 라이브 탭으로 돌아가 고르기가 미리보기만 바꾸는지 보는 검사(`captiontab live tab pick`)를 넣었다. 이 검사는 stage 1(live-view-stage1)과 이 브랜치 모두 통과했다(앱 버그 아님).
- [x] 3.2 WPF 하네스: `LiveViewPhase`(default, preview), `NextSlidesChecks`, `SlideFitChecks`, `Program.cs`의 자막 탭 검사.
  - 결과: 기본 상태는 `PreviewSplit`가 없고 다음 슬라이드가 보이는지 본다. 라이브 탭의 다음 항목 줄에는 작은 그림이 없다. 자막 탭 검사(`Program.cs`)는 미리보기 열 대신 다음 항목 줄이 자막 탭 아래에 있는지 본다(D3). `NextSlidesChecks`의 미리보기 열 토글을 지웠다.
- [x] 3.3 WPF 단위 테스트: `MainWindowCollapsedTests`, `MainViewModelTests.Collapsed`, `MainViewModelTests.LiveView`, `MainMenuBarTests`, `WinFormsMenuParityTests`.
  - 결과: 미리보기 열의 요소를 찾던 검사를 지우거나 "없다"로 바꿨다(`MainMenuBarTests` 12개, `MainWindowCollapsedTests`의 막대·덮어 보기·Ctrl+[ 검사, `LyricsSectionJumpUiTests`는 절 단추 대신 절 키가 남았는지). 미리보기 그림 검사는 `ClassicPreviewScene` 안을 본다. `WinFormsMenuParityTests`는 1.8에서 고쳤다. Axicultus.Tests 전체 통과(4502 통과, 22 건너뜀).
- [x] 3.4 새 하네스 검사: 열이 없다. 송출 그림이 넓어졌다. 축소판 줄이 늘 보인다. 세 송출 방식이 메뉴와 ▾에서 동작한다. 메모 띠, 자막 탭 아래 줄, 편집 단추, 절 표시, 큰 그림, n/m.
  - 결과: 두 앱에 `LiveViewStage2Checks`를 더했다. 열 없음과 넓은 송출 그림, 축소판 줄, 세 송출 방식(출력 메뉴, ▾, F8), 메모 띠, 편집 단추, 절 표시, 큰 그림(320 DIP), n/m을 본다. 자막 탭 아래 줄은 captiontab 단계가 본다. 절 표시는 두 절 이상인 곡이 있어야 확인되는데, 복사본의 예배 순서에는 한 절짜리 교독문만 있다. 그래서 순서에 없으면 Axicultuss는 찬양 목록의 곡을, WPF는 라이브러리 곡을 미리보기로 열어 찾는다(없으면 FAIL). Axicultuss는 D9298에서 [1,,,,2,,,,3,,,], WPF는 '가난한자돌봐주며517'에서 같은 표시를 확인했다. Axicultuss는 숨은 미리보기 그림 크기(240×120 DIP 이상)도 본다.

## 4. 확인
- [x] 4.1 두 앱 하네스 전체(smoke, liveview, captiontab, gallery). 실제 데이터는 그대로여야 한다.
  - 결과: Axicultuss `a073-5`(16:52~16:59) 종료 코드 0, PASS 145, FAIL 없음. WPF `a073-wpf4`(17:09~17:15) 종료 코드 0, PASS 90, FAIL 없음. 실제 데이터 비교 줄은 모두 "unchanged"(Axicultuss 24줄, WPF 6줄), REAL DATA 줄 없음. 끝난 뒤 남은 POWERPNT는 확인했을 때 이미 없었다. 네 단계를 함께 돌리면 기본 300초를 넘어 Axicultuss는 `-TimeoutSeconds 900`으로 돌렸다(가드는 그대로).
- [x] 4.2 바뀌기 전과 뒤 화면을 갤러리 페이지로 만들어 운영자에게 보여 준다.
  - 결과: `artifacts\a073-gallery\index.html`(25쌍, 빠진 그림 없음). 전은 `before\`(ss, wpf, 37c49ac2), 후는 `after\`(Axicultuss `a073-5`, WPF `a073-wpf4`).
- [x] 4.3 Debug와 Release 빌드, 두 테스트 프로젝트 전체를 통과한다.
  - 결과: Debug와 Release 빌드 오류 0(바꾼 파일에 새 경고 없음), 두 하네스 프로젝트 빌드 성공. Axicultus.Tests 4504 통과·22 건너뜀, Axicultuss.Tests 772 통과·2 건너뜀.
- [x] 4.4 /code-review high를 하고 고친다.
  - 결과: /code-review high(gstack review는 설치되어 있지 않음). 고친 것: Axicultuss 큰 그림이 다른 항목으로 바뀐 뒤에도 남던 것, 아직 안 그린 슬라이드의 검은 큰 그림, 숨은 미리보기 그림이 약 48×27 px로 작아지던 것(도킹 해제, 하네스가 크기 확인), 편집 단추로 고친 성경 구절이 고른 행에 쓰이거나 사라지던 것(`PreviewOrderRow`, 테스트), F8을 누르고 있으면 반복 송출되던 것. WPF 편집 단추는 미리보기가 고른 행일 때만 켜진다(`CanEditPreviewItem`, 테스트). WPF ▾ 단추 폭. 고치지 않은 것: WPF 절 표시 차이(proposal Impact에 기록, 운영자 승인).
- [x] 4.5 합치기와 배포는 운영자의 결정(D9)을 따른다.
  - 결과: 합치기, 푸시, 배포는 하지 않았다. D9에 따라 운영자가 확인 뒤 바로 합치고 배포한다.
