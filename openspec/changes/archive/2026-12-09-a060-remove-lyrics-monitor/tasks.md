# 작업

브랜치 `feat/a060-remove-lyrics-monitor`. 리뷰 있음(쇼 시작·종료 경로를 건드린다).

## 0. 기준과 영향

- [x] 0.1 `FrmLyricsScreen`, `lyricsWindow`, `OpenLyricsMonitor`, `CloseLyricsMonitor`, `LyricsMonitor`, `ResolveLyrics`, `MonitorPurpose.Lyrics`, `tbLyricsMonitorSpace`, `FormatLyricsMonitorText`, `OutputTextBoxLM`, `OutputBtnLM`, `panelOutputLM1`, `groupBoxLM`, `checkBoxLMBox`, `LyricsWindowAction` 호출자를 모두 찾는다(CodeGraph 또는 검색). 제안서 목록과 다르면 기록
  - 검색(`Axicultuss`, `Axicultuss.Tests`, `tools/AxicultussHarness`, `.bak` 제외)으로 찾았다. WPF 앱(`Axicultus`, `tools/AxicultusHarness`)의 `LyricsMonitor*`는 회중 출력이라 건드리지 않았다.
  - 제안서 목록 밖에서 함께 지운 것(가사 모니터만 쓰던 것):
    - 가사 모니터 알림 경로 전체: `AlertState.LyricsDetails`, `FrmMain.AlertWindow_OnMessage`의 코드 2, `LiveShowAction.Remote_LyricsAlertShow`와 `FrmLaunchShow.Remote_LyricsAlertRequested`, 그리고 가사 창에만 알리던 `LiveShowAction.Remote_WorshipListChanged`/`FrmLaunchShow.Remote_WorshipListChanged`(`FrmMain.Show`의 예배 순서 검사 `ValidateWorshipListItems`는 그대로).
    - 가사 모니터의 코드 크기 비율 경로: `DisplaySlidesFormattedLyrics`의 `NotationScale` 인자, `GetSlideContents`의 `NotationFont` 인자, `Gf.FormatNotationLines`, `MonitorRegistrySettings.Read/SaveNotationsFontSize`(다른 호출자가 없음).
    - `FrmMain.Layout`: `panelOutputLM1`을 참조하던 쓰지 않는 `ResizeSampleScreen_v1`/`_v0`, `ResizeSampleScreen`의 `AdjustForIndicator` 인자.
    - `FrmMain.ModernUi.ImageList/Surface`의 두 버튼 아이콘·글꼴 목록과 `panelOutputLM1` 테두리. `FrmOptions.ModernUi`의 `LM_*`, `LyricsMonitor_Info` 아이콘.
    - 설정 창: `groupBoxLM` 안의 모든 컨트롤(모니터 목록, 정보 버튼, 사용자 지정 영역, 색·글꼴·코드 표기)과 그 처리기, `checkBoxLMBox` 하나만 담던 "기타 설정" 묶음 `groupBox24`. `UpdateOptFields`는 인자 없이 출력 모니터만. 문구 `NoLyricsMonitor`, `MonitorPicker`의 `NotForLyrics`.
    - `DisplayInfo.ResolveLaunchDisplays`는 튜플 대신 출력 배치 하나를 돌려준다(`FrmMain.MediaPlayer`, 하니스 `CaptionShowPhase`/`ShowKeysPhase` 호출 수정). `OutputScreenState.Apply`의 가사 폭 인자.
    - `FrmLaunchShow`의 주석 처리된 `RemoteControlLyricsWindow` 두 벌, `Axicultuss.csproj.user`의 `FrmLyricsScreen` 항목.
  - 바꾸지 않은 것: `Axicultus.Captions`의 거절 문구 `KeyOnOtherOutput`("무대·가사 모니터")는 WPF와 함께 쓰는 라이브러리라 그대로 두었다. Axicultuss에서 "다른 출력"은 이제 미디어 모니터뿐이다(후속 문구 정리 후보).

## 1. 테스트 먼저

- [x] 1.1 쇼를 시작·종료해도 가사 모니터 창이 생기지 않는다(`Application.OpenForms`에 `FrmLyricsScreen` 형식이 없다는 수준의 단위 검사가 가능하면 추가, 형식이 지워지므로 하니스 확인으로 대신할 수 있다)
  - 단위: `KeyScreenWiringTests.TheOldLyricsMonitorSettingsAreNotRead`(어셈블리에 `FrmLyricsScreen` 형식이 없고, `Axicultuss`의 어떤 코드도 `LyricsMonitorName`, `AlwaysTrySecondaryLyricsMonitor`, `LyricsMonitorOption*`, `ShowLyricsMonitorAlertBox`를 읽지 않는다). 하니스: `showkeys no lyrics monitor`.
  - 순서: 구현을 먼저 지우고 테스트를 썼다. 이 테스트가 바꾸기 전 코드(main)에서 실패하는 것은 main의 `MonitorSettings.cs`가 `"LyricsMonitorName"`을 읽고 `FrmLyricsScreen` 형식이 있다는 것으로 확인했다(main에서 실행하지는 않음).
- [x] 1.2 `MonitorLayout`: 남는 모니터가 있어도 가사 용도로 고르지 않는다. 기존 `MonitorLayoutTests`, `MonitorPresentationTests`, `KeyScreenWiringTests`, `OutputScreenStateTests`, `RegistrySettingsTests`, `LyricsMonitorStyleTests`를 새 동작에 맞게 고치거나 지운다
  - `ResolveLyrics`가 없어져 "가사 용도로 고르지 않는다"는 형식 수준에서 성립한다. 지운 테스트: `MonitorLayoutTests`의 가사 셋(`FindDisplay` 부분은 `FindDisplayLooksUpTheNameIgnoringCase`로 남김), `MonitorPresentationTests.LyricsPickerDistinguishes…`, `LyricsWindowUsesResolvedBounds…`, 설정 창 목록 테스트의 가사 목록 부분, `KeyScreenWiringTests.TheLyricsMonitorCountsOnlyWhileItsWindowIsOpen`, `RegistrySettingsTests.UsesTheSavedNotationsFontSize…`, `LyricsMonitorStyleTests`(파일). 고친 테스트: `TheOutputAreaIsTheShow`, `TheMediaMonitorsAreOtherOutputs`, `OutputScreenStateTests`.

## 2. 구현

- [x] 2.1 `FrmLaunchShow`(Media, Remote, Keys, 본 파일): `lyricsWindow` 필드와 열기·닫기·알림 호출, 가사 모니터 글 만들기 호출 삭제
- [x] 2.2 `FrmLyricsScreen` 파일 삭제(cs, Designer, `Forms/*.resx`, `Localization/Text/FrmLyricsScreen.resx`·`.ko.resx`)
- [x] 2.3 `FrmMain`: 출력 영역의 메시지 칸과 버튼(Designer 포함), `Formats.cs`의 처리, `Layout.cs`의 배치, `Events.cs`의 모니터 변경 시 다시 열기 삭제. 남은 컨트롤의 배치가 자연스럽게 메워지는지 확인
  - 출력 그림(`OutputHolder`)은 아래 칸 높이를 빼지 않고 `panelOutputBottom` 가운데에 놓인다. 모니터 변경 처리(`RefreshMonitorLayout`)는 출력이 바뀔 때만 쇼를 멈추고 배치를 다시 읽는다.
- [x] 2.4 `FrmShowAlert` 가사 모니터 묶음, `FrmOptions` 가사 모니터 묶음 삭제(Designer, resx, ko.resx)
  - 빈자리 메우기: 알림 창은 닫기 버튼을 부모 알림 묶음 아래로 올리고 창 높이를 126 줄였다(클라이언트 436×502 → 436×376). 설정 창 "주 창" 탭은 "기타 설정"이 빠진 자리로 "폴더 이동 아이콘" 묶음을 올렸다(357,287 → 357,207). "모니터" 탭은 오른쪽 열이 비어 "라이브 캠" 묶음을 오른쪽 위로 옮겼다(9,285 → 360,21).
- [x] 2.5 `DisplayInfo`, `MonitorLayout`, `MonitorPurpose`, `OutputScreenState`, `LyricsMonitorStyle`, `MonitorSettings`, `OperatorScreenOptions`, `RegUtil` 정리. `FrmMain.Captions.cs`의 가사 모니터 회피 검사 삭제
  - `FrmMain.OutputAreas`는 가사 인자 없이 출력, 옵션의 미디어 모니터, 라이브 미디어 창의 모니터. a064가 더한 `FrmLaunchShow.LiveLyricsArea`, `FrmLyricsScreen.Placement`도 함께 지웠다.
- [x] 2.6a (키 화면 판단 기록은 a064에서 한다. a064 병합 뒤 시작) — a064(be26cf3d)에서 했다.
- [x] 2.6b 테스트: 이전 가사 모니터 자리였던 남는 모니터에 키 화면이 뜬다(`AlwaysTrySecondaryLyricsMonitor`=1 레지스트리 값이 남아 있어도)
  - 단위: `KeyScreenWiringTests.ASpareMonitorIsFreeForTheKeyScreen`(키 화면에 넘기는 출력 영역으로 남는 모니터는 거절 없음, 송출 모니터는 `KeyOnOutput`, 본창 모니터는 `KeyOnMainWindow`)와 위 `TheOldLyricsMonitorSettingsAreNotRead`(그 레지스트리 값을 읽는 코드가 없다).
  - 하니스: `KeyScreenOnASpareMonitor`의 a064 "lyrics-saved" 경우를 "old-lyrics-setting"으로 바꿨다. 사본 설정에 `options\LyricsMonitorName` = 그 모니터, `monitors\AlwaysTrySecondaryLyricsMonitor` = 1, `monitors\LyricsMonitorOption` = 0을 쓰고 배치를 다시 읽은 뒤, 설정 창 목록에서 고르고 체크 상자로 켜 모니터 전체가 키 색인지 본다. 끝나면 사본의 원래 값으로 되돌린다(없던 값은 지운다). 되돌리기도 확인 항목이다.
- [x] 2.6 하니스: `EditWindowsPhase`, `ShowKeysPhase`, `KeyScreenChecks`, `Program.cs`의 가사 모니터 검사를 지우거나 "가사 모니터가 뜨지 않는다" 검사로 바꾼다. 하니스 안전 장치는 약하게 만들지 않는다
  - `EditWindowsPhase`: 가사 모니터 스타일 확인을 지우고 모니터 배치 확인에서 가사 항목을 뺐다. 새 단계 `editwindows:no lyrics monitor`(설정 창 두 탭과 알림 창의 묶음이 겹치지 않고 안에 들어 있다, 출력 그림이 위아래 가운데, 각 그림 저장).
  - `ShowKeysPhase`: 가사 모니터 글꼴·코드 크기 확인(과 그를 위한 스타일 바꾸기)을 `showkeys no lyrics monitor`(쇼 중 쇼 창·본창이 없는 모니터에 앱의 창이 없다)로 바꿨다.
  - `KeyScreenChecks`: 남는 모니터 판단에서 `DisplayInfo.Lyrics`를 뺐다. `Program.cs`: SMOKE 기록 줄에서 가사 배치를 뺐다. 안전 장치(`Run-Harness.ps1`, `HarnessSafety.ps1`, `Guards.cs`, 격리 확인)는 바꾸지 않았다.

## 3. 확인

- [x] 3.1 Axicultuss Debug/Release 빌드, `dotnet test Axicultuss.Tests` 통과. Axicultus.Captions를 건드렸다면 WPF 빌드와 `dotnet test Axicultus.Tests`도
  - Axicultuss·Axicultus Debug/Release 오류 0, 하니스 빌드 오류 0. 리뷰 수정 뒤 Axicultuss.Tests 642 통과/2 건너뜀/0 실패(a064는 643, 가사 테스트를 정리한 구현 뒤 636, 리뷰 수정 테스트 6개를 더해 642), Axicultus.Tests 4246 통과/22 건너뜀/0 실패.
- [x] 3.2 하니스 전체 통과, 실데이터 변경 없음
  - `a060`(구현 뒤)과 `a060b`(리뷰 수정 뒤): smoke,listformat,editwindows,showkeys,captiontab,captionshow, 각각 PASS 165, FAIL 0, 실데이터 폴더·레지스트리 모두 unchanged. FIRSTCHANCE 7줄은 하니스가 일부러 던지는 것과 알려진 것(디스패처 탐침, 쇼 중 출력 열 보내기 거절, 사본에 없는 `Parental.txt` 등). 실행이 연 POWERPNT 하나가 끝에 남았다가 곧 닫혔다.
  - PASS 수(a059 전체 실행 145 → 165): 빠진 것은 listformat의 가사 모니터 스타일 확인 1개와 showkeys의 가사 모니터 글꼴·코드 크기 확인. 더한 것은 a064의 남는 모니터 경우(spare)와 그 "old-lyrics-setting" 경우(설정 쓰기 3, 목록·키 화면·끄기·기록 4, 되돌리기 3), `editwindows:no lyrics monitor` 5개, `showkeys no lyrics monitor` 1개.
  - 이 PC는 모니터가 둘이라 쇼 중에는 남는 모니터가 없다(`showkeys no lyrics monitor`는 "spare: none"으로 통과, 셋째 모니터에서는 확인 못 함). 키 화면 남는 모니터 경우는 출력을 "쓰지 않음"으로 바꿔 DISPLAY2를 비우고 확인했다.
- [x] 3.3 출력 영역과 설정 창, 알림 창 스크린샷(하니스 로그 폴더)으로 빈 자리가 없는지 확인
  - `a060-output-area.png`(출력 그림만, 위 7px/아래 8px), `a060-options-tabPageMainWindow.png`, `a060-options-tabPageMonitors.png`(왼쪽 출력 모니터, 오른쪽 라이브 캠, 아래는 비어 있음), `a060-alert.png`(두 알림 묶음 아래 바로 닫기), `a060-key-old-lyrics-setting-*.png`.

## 4. 리뷰

- [x] 4.1 리뷰(`/code-review` 또는 gstack review)를 돌리고 지적 처리
  - `/code-review high`(main...브랜치) 지적 5개, 모두 고쳤다(테스트 먼저):
    - 중요: 지운 `Gf.FormatLyricsMonitorText`는 가사 모니터와 상관없이 쇼의 `RefreshSlidesFonts`, `MoveToLiveItem`, `RefreshTextFilePages`에서 늘 불렸고, 그 안의 `DisplaySlidesFormattedLyrics`가 라이브 항목의 `CurSlide`를 1..TotalSlides로, `FolderNo` 0을 1로 맞췄다. 이 부수 효과를 `Gf.KeepSlideInRange`로 빼서 세 곳에서 슬라이드를 만든 뒤 부른다(`DisplaySlidesFormattedLyrics`도 이것을 쓴다). 테스트 `LiveSlideRangeTests`.
    - `KeyScreenWiringTests` 새 테스트의 장치 이름 `@"\.\DISPLAYn"` → `@"\\.\DISPLAYn"`. 저장소 루트를 못 찾으면 NullReferenceException 대신 이유를 적은 예외.
    - 하니스 `showkeys no lyrics monitor`에서 미디어 창(`FrmLaunchMediaPlayer`)은 뺀다(미디어 출력 모니터 설정이 셋째 모니터에 둘 수 있다).
    - 하니스 old-lyrics-setting 되돌리기는 읽은 값의 형식(DWord/QWord/MultiString/Binary/String)으로 쓴다.
