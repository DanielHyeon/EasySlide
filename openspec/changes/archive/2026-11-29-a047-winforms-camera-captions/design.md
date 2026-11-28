# Design — a047 Axicultuss 카메라 자막 탭

## 1. 현재 구조 (영향 근거)

CodeGraph CLI는 이 세션에서 쓸 수 없었다. 아래는 2026-11-28 읽기 전용 조사의 결과다. 구현자는 Phase 0에서 줄 번호를 다시 확인한다.

**회중 화면에 나가는 것**
- 회중 화면은 `Gf.LiveItem`(쇼 창 `FrmLaunchShow`의 항목)으로 그린다. 본창 송출 칸은 `Gf.OutputItem`이다. 둘 다 `SongSettings`(`Type`, `ItemID`, `Title`, `Path`, `CurSlide`, `TotalSlides`, `Slide[,]`, `LyricsAndNotationsList`).
- 듀얼 모니터: 본창이 `OutputItem`을 바꾸고 `RemoteControlLiveShow(...)`로 쇼 창에 알린다. 단일 모니터: 쇼가 모달이고 쇼 창이 `LiveItem`을 스스로 움직인다. 자동 넘김도 쇼 창이 움직인다. 그래서 쇼가 도는 동안은 `LiveItem`을 봐야 한다.
- 종류는 `Type` 한 글자: D 곡, P PowerPoint, B 성경, T 글 파일, I 정보 화면, W Word, M 미디어, G 간격 항목.
- 페이지 글: `Gf.GetSlideContents(item, slide, region, font, notations)`(`gfLyrics.cs`)가 한 페이지 한 영역의 글을 준다. `Gf.BuildLyricsSlideTexts`는 `Slide[i,5..7]`을 덮어쓰므로 자막에서 쓰지 않는다.
- 상태: `Gf.ShowRunning`, `Gf.ShowLiveBlack`, `Gf.ShowLiveClear`, `Gf.LivePowerPointRunState`, `Gf.LiveLoadSerial`. "숨김" 상태는 따로 없다(글 숨김 = clear).
- PPT: 회중 화면은 PowerPoint의 쇼 창이다. 지금 장은 `LiveItem.CurSlide`·`OutputItem.CurSlide`에 있고, 듀얼 모니터에서는 `TimerFlasher`(600ms)의 `SyncNativePowerPointSlide`가 PowerPoint 안에서 넘긴 것을 반영한다. 파일 경로는 `Path`. 송출 칸의 장 그림은 `Gf.OUTPPFullPath + 장 + ".jpg"`.
- 변경을 알리는 단일 지점은 없다. 기존 본보기 둘: 무대 모니터 창(`FrmLyricsScreen`, 쇼 창이 더러움 표시만 하고 250ms 타이머가 전역 상태를 읽음)과 `LiveIndicatorTimer_Tick`(`FrmMain.ModernUi.cs`, 600ms마다 상태 묶음을 이전 값과 비교).

**본창**
- 오른쪽 열: `splitContainer2.Panel2` 안에 `splitContainerOutput`(Dock Fill). 그 안이 송출 칸 머리(`panel10`), 페이지·썸네일·글(`panelOutputTop`), 단추 줄(`panel2`), 상태 줄(`panel8`), 화면 그림(`panelOutputBottom`).
- 새 UI(`FrmMain.ModernUi*.cs`)가 색과 최소 폭을 정한다: `SizeMainColumns`, `ApplyHeaderMinimumWidths`, `ApplySurface`(구조 컨트롤 목록과 제외 목록), `ChangeKeepingSplitterDistances`.
- 키: 본창에는 `KeyPreview`·`ProcessCmdKey`가 없다. 메뉴 `ShortcutKeys`(본창 전체), 포커스된 칸의 `KeyUp` → `ItemKeyPressed` → `KeyboardActionHandler`, 전역 훅(옵션이 켜져 있으면 실행 내내). F2와 F6은 본창에서 비어 있다(F2는 옵션 창 안에서만 쓴다).
- 송출 칸을 움직이는 본창 메서드: `CopyPreviewToOutput()`(미리보기 → 송출 칸, 쇼가 돌면 회중 화면까지), `MoveToSlide(item, direction)`, `OutputRichTextBox_ShowSlide(n)`.
- WPF: Axicultuss에는 `ElementHost`가 없다. 모달 WPF 창 하나(악보 편집기, `Axicultus.ScoreEditor`)는 이미 연다.

**설정과 데이터**
- 설정은 `%APPDATA%\Axicultuss\settings.json`. 환경 변수 `AXICULTUSS_SETTINGS_FILE`이 있으면 그 파일을 쓴다. 데이터 폴더는 그 파일의 `config\root_directory`(이 PC는 `C:\Axicultuss\`, 데이터 폴더가 실행 파일과 같은 곳에 있다).
- 시작할 때: 같은 이름의 다른 프로세스를 모두 끝낸다(`OverlapProcessKill`), 설정을 쓰고, 폴더를 만들고, 지금 예배 순서를 다시 저장한다. 끝날 때 창 위치와 분할 값을 쓴다. 실행 파일 폴더에 `Axicultus_Debug.log`를 쓴다.
- 테스트: `Axicultuss.Tests`(xUnit, 44개 파일)는 정적 도우미와 일부 대화상자를 본다. `FrmMain`을 만드는 테스트와 WinForms용 하네스는 없다. 지금 하네스(`tools\AxicultusHarness`)는 WPF 앱만 돌리고, 그 보호 검사는 `%APPDATA%\Axicultuss`와 `C:\Axicultuss`를 보지 않는다.

**Phase 0 대조에서 고친 사실 (2026-11-28)**
- `SongSettings`의 값들은 `Axicultus.Core\SongSettingsBase.cs`에 있다. `LyricsAndNotationsList`는 WinForms `ListView`다.
- `Gf.BuildLyricsSlideTexts`는 `gfUiText.cs`에 있고 `Slide[i,5..7]` 말고 `CurSlide`·`FolderNo`도 고친다.
- `Gf.GetSlideContents`의 영역 값은 0이 영역 1, 그 밖은 영역 2다. 공용 정적 글상자(`tbWorkspace`·`tbTempSpace`)를 쓰고 `WordWrap`을 바꾸므로 UI 스레드에서만 부른다.
- `splitContainerOutput`은 두 칸이다: Panel1에 `panel10`·`panelOutputTop`, Panel2에 `panel2`·`panel8`·`panelOutputBottom`.
- `LiveIndicatorTimer_Tick`은 따로 타이머가 없고 `TimerFlasher.Tick`에 붙어 있다. 무대 모니터 창의 250ms 타이머는 `UpdateProgress`를 부른다("더러움 표시"는 확인되지 않았다).
- `OutputRichTextBox_ShowSlide`는 private, `RemoteControlLiveShow`는 `string`을 돌려준다. `LivePowerPointRunState`는 internal enum이다.
- 장 그림은 세션 임시 폴더에 있다(`OUTPPFullPath + 장 + ".jpg"`).
- `Axicultus_Debug.log`는 `Axicultuss.dll` 옆에 쓴다. 레지스트리에는 쓰지 않는다(설정 파일이 없을 때 읽어 오기만 한다).
- 시작할 때 설정 파일은 값이 달라질 때만 쓴다. 시작 경로에서 확인된 예배 순서 쓰기는 "하나도 없을 때 빈 예배 순서 만들기"뿐이다(나머지 `SaveWorshipList` 호출은 하네스 로그로 확인한다).
- 시작할 때 앱이 PowerPoint에 붙는다(`Gf.InitAppData`의 작업 스레드 넷, `Form1_Load`의 `MainPPT.Init()`). 숨은 PowerPoint가 뜨거나, 열려 있는 PowerPoint에 붙는다.

## 2. 결정

1. **호스트 연결부는 읽기만 한다.** `Axicultuss`에 a046의 호스트 인터페이스 구현을 둔다. 송출 상태를 한 묶음(snapshot)으로 읽는 순수 함수와, 그것을 주기적으로 읽어 달라졌을 때만 알리는 타이머로 이룬다. 쇼 창과 송출 로직(`FrmLaunchShow`, `MoveToSlide*`, `LoadItem`, `Gf.DrawText*`)에는 알림 코드를 넣지 않는다. 예배 중에 쓰는 경로를 건드리지 않기 위해서다.
2. **상태 읽기 규칙**
   - 대상 항목: `Gf.ShowRunning`이면 `Gf.LiveItem`, 아니면 `Gf.OutputItem`.
   - 라이브 상태: 쇼가 돌지 않으면 꺼짐(`Off`). 돌고 있고 `ShowLiveBlack`이면 `Hidden`(회중 화면이 꺼진 것으로 다룬다. `Standby`로 두면 자막 탭이 쇼가 도는 중에도 고른 항목을 올리므로 쓰지 않는다), 아니면 송출(`Active`). `ShowLiveClear`(글 숨김)는 Axicultus가 "지우기"를 다루는 것과 같게 한다(구현자가 Axicultus의 규칙을 확인해 맞추고 design 4에 적는다).
   - 종류: P는 PPT(경로 `Path`, 장 `CurSlide`), M은 미디어, G와 빈 항목은 없음, 나머지는 글.
   - 지금 글과 페이지 목록: `GetSlideContents`로 영역 1과 2를 읽어 만든다(항목의 `Slide[,]`를 바꾸지 않는다). 페이지 표시는 "지금/전체".
   - 주기: 200ms(무대 모니터 창과 같은 급). 비교하는 값: 대상 항목의 `ItemID`·`Type`·`Path`·`CurSlide`·`TotalSlides`, `Gf.LiveLoadSerial`, `ShowRunning`, `ShowLiveBlack`, `ShowLiveClear`, `LivePowerPointRunState`, 예배 순서 이름, 고른 행. 글은 위 값이 달라졌을 때만 다시 만든다.
3. **넘기기와 올리기는 본창의 기존 메서드를 부른다.** 다음·이전은 `MoveToSlide(Gf.OutputItem, …)`, 페이지로 가기는 송출 칸의 페이지 클릭과 같은 경로, 고른 항목 올리기는 `CopyPreviewToOutput()`. 올리기는 쇼가 돌고 있으면 하지 않는다(돌고 있을 때 그 메서드는 회중 화면까지 바꾼다). 미디어 항목은 올리지 않는다.
4. **화면 놓기**: 새 partial `FrmMain.Captions.cs`에서 코드로 놓는다(`FrmMain.Designer.cs`는 고치지 않는다). `splitContainer2.Panel2`에 탭 줄(`ElementHost`, 위쪽 고정)과 자막 칸(`ElementHost`, 채움)을 넣고, 탭은 `splitContainerOutput`과 자막 칸의 보이기/숨기기로 바꾼다(자막 칸은 숨어도 계속 따라간다). 탭 줄과 자막 칸은 본창의 `Load`에서 만든다.
5. **새 UI 층과 맞추기**: 본창 최소 크기와 송출 칸 최소 폭 계산에 탭 줄과 자막 칸의 최소 폭(300)을 넣는다. `ApplySurface`의 제외 목록에 두 `ElementHost`를 넣는다. 고대비 모드처럼 새 UI가 꺼진 경우에도 탭 줄은 보인다.
6. **키**: 출력 메뉴에 항목 둘을 넣고 `ShortcutKeys`로 F2·F6을 건다. 메뉴 단축키는 포커스가 자막 칸(WPF)에 있어도 본창이 먼저 받는다(기능 키는 본창, 일반 키는 자막 칸이라는 Axicultus 규칙과 같다). 본창의 Space·화살표·글자 키는 포커스된 칸의 `KeyUp`으로만 오므로 자막 칸에 포커스가 있으면 자막 칸의 키가 된다. 전역 화살표 훅(옵션, 기본 꺼짐)이 켜져 있으면 화살표가 송출 칸도 넘긴다는 것은 그대로 두고 문서에 적는다.
7. **WPF 창과 키보드**: 자막 설정 창(WPF `Window`)은 소유자를 본창으로 하고 `ElementHost.EnableModelessKeyboardInterop`을 부른다(안 부르면 WinForms 앱에서 그 창에 글자가 들어가지 않는다). 한글 조합 입력(직접 입력 칸, 설정 창의 칸)은 하네스가 아니라 사람 손으로 확인하는 항목으로 둔다.
8. **테마**: a046의 기본 사전을 쓴다. 밝은·어두운은 Axicultuss 새 UI의 지금 모드를 따른다.
9. **저장 위치**: 자막 파일(`caption-style.json`, `obs.json`, 복구)은 설정 파일이 있는 폴더에 둔다. `AXICULTUSS_SETTINGS_FILE`이 있으면 그 파일의 폴더다. 그래야 격리 실행이 실제 프로필을 건드리지 않는다.
10. **빌드와 배포**: `Axicultuss.csproj`에 `UseWPF`, `FrameworkReference Microsoft.AspNetCore.App`, `Axicultus.Captions` 참조, OCR 도우미 복사(Axicultus의 `BuildOcrHelper`와 같은 방식)를 넣는다. SDK 이름(`Microsoft.NET.Sdk.WindowsDesktop`)은 `UseWPF`가 동작하면 그대로 둔다.
13. **회중 화면의 카메라 자막**: 쇼 창(`FrmLaunchShow`) 위에 겹치는 자막 창을 둔다. 테두리 없는 투명 WPF 창에 공용 라이브러리의 카메라 자막 보기(`CameraCaptionView`)를 놓고 자막 세션에 묶는다. Axicultus의 송출 창과 같은 보기라서 모양 규칙(폭 88%, 아래 여백 5%, 글자 5%, 줄 수, 상자, 악보 높이)이 저절로 같다.
    - 쇼 창의 그리기 코드(`ImageTransitionControl`, `Gf.DrawText*`)는 바꾸지 않는다. 쇼 창을 만들고 끝내는 곳에서 자막 창을 열고 닫는 호출만 넣는다.
    - 자막 창은 쇼 창을 소유자로 하고 쇼 창이 차지하는 회중 화면 영역(수동 영역 지정 포함)에 맞춘다. 마우스와 키보드를 받지 않고(클릭 통과, 활성화되지 않음) 포커스를 가져가지 않는다.
    - 보이는 때: 쇼가 돌고 있고, 자막이 나가는 중이고, 내보낼 곳 "카메라"가 켜져 있고, 검은 화면이 아닐 때. 그 밖에는 숨긴다(창을 없애지 않고 숨겨 깜빡임을 줄인다).
    - PowerPoint 쇼 위: PowerPoint의 슬라이드 쇼 창 위에도 자막이 보여야 한다. `NoPowerpointPanelOverlay`로 쇼 창이 0×0이 되는 경우에도 자막 창은 회중 화면 영역을 유지한다. PowerPoint 쇼 창과의 앞뒤 순서는 구현자가 확인해 design 4에 적는다(쇼 창이 지금 PowerPoint 위에 놓이는 방식과 같게 한다).
    - 대안(자막 창으로 안 되는 것이 확인될 때만): 쇼 창의 알림 띠(`TextOverlay`)를 본뜬 GDI+ 자막 띠. 이 경우 총괄에게 먼저 보고한다(쇼 창 그리기 코드를 고치게 되므로).
11. **호스트가 주지 않는 것**: 큰 장 렌더, 옛 .ppt 읽기, 라이브 카메라 항목 켜기/끄기, 예배 순서 복구는 "없음"으로 둔다. 곡 목록은 Axicultuss의 DB 접근(`SQLiteController`·`gfDatabase` 경유)으로 읽는다. 작은 장 그림은 주지 않는다(2026-11-28 결정, 처음에는 송출 칸의 장 그림 파일에서 읽기로 했었다): 자막 탭은 작은 그림을 `OutputPanel`·`PreviewPanel`에서만 읽는데, 그 둘을 주려면 "그리기가 끝났다"는 알림까지 포함한 칸 계약을 지켜야 하고(§2b는 `OutputPanel`을 없음으로 정했다) 장 그림 파일이 만들어지는 때와 맞물린다. 그래서 악보가 장 안의 그림 하나로 들어 있는 PPT(악보 PPT의 흔한 꼴)는 악보 줄이 나가고, 악보가 도형으로 그려진 장은 글만 나간다. 필요해지면 따로 변경으로 다룬다.
12. **끝내기**: 본창이 닫힐 때 자막을 끝낸다(복구 저장, 설정 창 닫기, 자막 서버와 OBS 연결 정리). 예배 순서가 바뀌면 자막 탭을 새로 만든다(Axicultus와 같다).

## 2b. a046 리뷰가 a047에 남긴 것 (2026-11-28)

a046 묶음 B의 적대적 리뷰가 Axicultuss 호스트에서 걸릴 점을 찾았다. Phase 1·2가 처리한다.

- **설정 창의 주인과 위치**: 자막 탭이 `ElementHost` 안에 있으면 `Window.GetWindow(tab)`이 null이라 설정 창에 주인이 없고(본창 뒤로 숨을 수 있다) 본창이 있는 화면의 작업 영역에 맞추는 계산도 건너뛴다. 라이브러리가 탭이 놓인 최상위 창의 핸들(`PresentationSource` → 최상위 HWND)로 주인과 영역을 잡게 한다. WPF 창 안에 있을 때(Axicultus)의 동작은 그대로여야 한다.
- **고른 항목의 동일성**: 같은 행이면 같은 객체를 준다(행마다 간직, 주기마다 새로 만들지 않는다).
- **송출 항목은 그때그때 읽는다**: 호스트의 `OutputItem`은 200ms 묶음이 아니라 읽는 순간의 값이어야 한다. 아니면 "송출 칸에 올리기" 직후의 두 번째 고르기 알림이 옛 값을 보고 한 번 더 올린다.
- **송출 칸이 따로 없는 호스트**: `OutputPanel`은 없음(null)으로 두고, 송출 항목의 `PptSlide`에 지금 보이는 장을 넣고 장이 바뀔 때마다 `Output` 변경을 알린다(라이브가 아닐 때 자막이 장을 따라가는 신호다).
- **새 자막 탭**: 예배 순서가 바뀌어 탭을 다시 만들면 새 탭의 탭 줄·설정 창을 다시 놓고 테마와 키보드 연동을 다시 건다.
- **복구 저장소의 항목 검사**: 예배 순서 복구를 주지 않으므로(없음) 검사 함수는 필요 없다. 복구를 주게 되면 검사 함수도 같이 준다.
- **탭 줄과 자막 칸이 다른 `ElementHost`**: 포커스가 두 창 사이를 오간다(스위치를 누른 뒤 입력 칸으로 돌아가기). 하네스와 사람 손으로 확인한다.
- **어두운 모드의 기본 컨트롤**: 앱 테마가 없으면 설정 창의 입력 칸·버튼·목록은 시스템 기본 모양(밝음)이다. 읽고 쓰는 데 문제는 없다. Axicultuss 새 UI의 모드에 맞춰 보기 싫으면 Phase 2에서 기본 사전에 최소 모양을 더한다.

## 2c. a050이 a047에 남긴 것 (2026-11-28)

- **호스트 인터페이스가 바뀌었다**: `void SendPicked()`가 `Task SendPickedAsync()`가 됐다. 작업은 고른 항목이 송출 칸에 올라갔을 때 끝나고, 실패하면 원인으로 실패한다. Axicultuss 호스트는 `CopyPreviewToOutput()`이 끝난 뒤 끝나는 작업을 돌려준다. `PickedSending`은 그대로다(본창이 스스로 시작한 올리기까지 포함한다).
- **자막 세션은 본창의 UI 스레드에서 만든다.** 세션은 만들어진 스레드의 디스패처로 라이브 알림을 옮긴다. WPF 객체가 하나도 없는 WinForms UI 스레드에서 만들어도 된다(디스패처는 그때 만들어지고 WinForms 메시지 루프가 돌린다).
- **호스트 호출의 예외는 자막 탭이 잡는다**(`CanStepOutput`, `StepOutputAsync`, `SendPickedAsync`, `ReadLegacyDeck`, 복구의 `Capture`): 안내하고 `WriteError`로 남긴다. 그래도 연결부는 자기 타이머 본문의 예외를 스스로 잡는다(design 5).
- **OBS 설정 읽기**: `ObsOperator.StartAsync()`는 여러 번 불러도 같은 읽기를 돌려준다. 호스트가 부르지 않으면 자막 탭이 처음 쓰일 때 시작한다. Axicultuss는 본창 `Load`에서 한 번 부른다.
- **실제 설정의 전역 키 후킹이 켜져 있다**(Phase 0 하네스 로그: F7·F8·F9·화살표). design 2.6은 화살표 후킹을 "기본 꺼짐"으로 가정했다. 켜져 있으면 자막 칸에 포커스가 있어도 화살표가 송출 장을 넘긴다. Phase 2에서 자막 칸에 포커스가 있을 때의 동작을 정한다(총괄이 Phase 2 지시 전에 결정).

## 2i. Phase 2b 적대적 리뷰 뒤의 결정 (2026-11-29)

1. **Axicultuss에서 내보낼 곳 "카메라"는 기본으로 꺼져 있다.** 자막 설정 파일이 아직 없을 때의 기본값이다(운영자가 켜면 그 뒤로는 저장된 값을 따른다). Axicultuss의 회중 화면은 가사를 화면 가득 보여 주므로, 글 항목에서는 자막 상자가 같은 가사를 한 번 더 보이면서 마지막 줄을 가린다(그림으로 확인). 기본으로 켜 두면 OBS 자막을 내보내려고 F6을 누른 순간 회중 화면에도 뜬다. 라이브러리의 기본값(켜짐)은 Axicultus를 위해 그대로 둔다.
2. **다시 보일 때 옛 자막이 번쩍이지 않는다(치명).** 투명(layered) 창은 마지막으로 그린 그림을 Windows가 들고 있어, 숨겼다가 다시 보이면 새 글을 그리기 전에 옛 자막이 먼저 보인다(리뷰어가 화면을 찍어 증명: 다시 보인 직후의 화면이 옛 자막과 픽셀까지 같았다). 검은 화면을 풀 때, 글 지우기를 풀 때, "카메라"를 껐다 켤 때, 자막을 껐다 켤 때, 다음 쇼에서 앞 항목의 가사가 지금 장면 위에 잠깐 뜬다. 창을 보이기 전에 창이 들고 있는 그림이 비어 있거나 새 자막이어야 한다. 화면을 찍는 확인으로 증명한다.
3. **쇼 창이 숨으면 자막 창도 바로 숨는다.** 쇼를 끝낼 때 쇼 창은 글을 지우고 정리(PowerPoint 정리 포함, 몇 초 걸릴 수 있다)를 한 뒤에 숨는다. 그동안과 그 뒤 다음 읽기까지 자막 창이 남는다. `FrmMain.Captions.cs`가 쇼 창의 보임 변화와 핸들 소멸도 들어서(쇼 코드에 호출을 넣지 않는다. 쇼 창 객체의 이벤트를 밖에서 듣는 것이다) 바로 숨긴다. 호스트의 읽기가 실패한 주기에도 자막 창의 숨김 판단은 한다.
4. **자막 창이 처음 보일 때 쇼 창의 앞뒤 순서를 바꾸지 않는다.** 지금은 첫 표시가 쇼 창을 그 뒤에 올라온 창(PowerPoint 쇼 창) 위로 끌어올린다. 앱이 쇼 창을 PowerPoint 아래로 내렸다가 올리는 순서(`SetScreenOnTop`)에 끼어들지 않게 한다.
5. **받아들인 것**: 자막 창은 화면 전체 크기의 투명 창이라 자막이 보이는 동안 쪽 넘김에 평균 23ms쯤 더 든다(꺼져 있으면 0.2ms). 자막 창이 실패하면 기록만 남고 운영자에게 따로 알리지 않는다. 검은 화면 전환의 페이드와 자막의 숨김은 맞물리지 않는다(자막은 한 번에 사라진다). 하네스가 쇼를 띄우는 동안 드라이버가 강제로 끝나면 화면 보호기 설정(메모리 안의 값)이 로그오프까지 꺼진 채로 남을 수 있다(README에 적는다).
6. **하네스의 확인을 정직하게**: 숨김·다시 보임은 화면 그림으로도 본다(화면이 꺼져 있으면 그 사실을 적고 건너뛴다). 무엇을 넣어도 통과하는 줄("쇼 전에는 자막 창이 없다" 같은 것)은 지우거나, 기능이 망가지면 실패하게 고친다.

사람이 확인할 것(하네스로 볼 수 없음): PowerPoint 슬라이드 쇼 위의 자막(0×0 쇼 창 포함)과 `SetScreenOnTop` 순서, 덱이 있는 예배 순서에서 쇼를 끝낼 때, 단일 모니터 쇼, 수동 송출 영역, 배율이 다른 모니터, 영상 항목(미디어 창과의 앞뒤), 쇼 창 아래쪽의 알림 띠와 자막 상자, 본창이 앞에 있을 때 실제 F6·F9·F3으로 포커스가 그대로인지, 직접 입력 모드에서 "카메라"가 켜져 있으면 치는 글이 그대로 회중 화면에 나간다는 점, 화면 절전·원격 접속·모니터 연결 변경 중의 투명 창.

## 2h. Phase 2b 지시 전의 결정 (2026-11-29)

1. **자막 창은 쇼 코드에 호출을 넣지 않고 상태를 읽어 띄운다(2.13을 고친다).** 2.13은 "쇼 창을 만들고 끝내는 곳에서 자막 창을 열고 닫는 호출만 넣는다"고 했다. 호스트가 이미 0.2초마다 쇼가 도는지를 읽으므로, 자막 창은 `FrmMain.Captions.cs`가 그 상태를 보고 띄우고 숨긴다. 쇼 창과 쇼를 시작·종료하는 코드는 고치지 않는다. 쇼가 시작된 뒤 자막 창이 보이기까지 0.2초쯤 걸리는 것은 받아들인다. 쇼 창의 핸들과 회중 화면 영역은 읽기만 한다.
2. **자막 창이 지킬 것**: 키보드 포커스와 활성 창을 가져가지 않는다(쇼 창과 본창의 포커스가 그대로다). 마우스가 통과한다. 쇼가 끝나면 0.2초 안에 숨는다. 본창이 닫히면 없어진다. 만들다 실패하면 기록하고 쇼는 평소대로 돈다. 자막을 끈 상태(내보내지 않음, "카메라" 꺼짐, 검은 화면)의 회중 화면은 자막 창이 없는 것과 같아야 한다(숨겨져 있다).
3. **하네스가 쇼를 띄운다(`captionshow`)**: 격리 사본에서, 글 항목(찬양·성경)으로만, 확인 하나에 몇 초씩, 단계가 끝나면 어떤 경우에도 쇼를 멈춘다(실패·예외·시간 초과 포함). PowerPoint 항목으로는 쇼를 시작하지 않는다. 이 PC에서는 사본의 회중 화면이 주 모니터 쪽에 잡히므로 실행 중 주 모니터에 쇼 화면이 잠깐 뜬다. 단일 모니터의 모달 쇼는 드라이버를 막으므로 하네스로 보지 않고 사람이 확인할 것으로 둔다(설정이 듀얼 모니터가 아니면 단계를 건너뛰고 그렇게 적는다).
4. **쇼가 도는 동안의 확인**(Phase 1·2 리뷰가 넘긴 것): 쇼 중의 고르기가 송출 칸에 올라가지 않는지, 쇼 중 서식·영역 변경 뒤의 자막, 검은 화면(F9)·글 지우기(F3)와 자막, 쇼 중 F6, 긴 성경 본문에서의 쪽 넘김 비용, 올리기 직전의 다시 확인(2g.6). PowerPoint 안에서 넘긴 장의 지연과 PowerPoint 쇼 위의 자막은 사람이 확인한다.

## 2g. Phase 2 적대적 리뷰 뒤의 결정 (2026-11-28)

1. **WPF 쪽 예외가 앱을 끝내지 않게 한다(치명).** Axicultuss에는 `Application.ThreadException`뿐이라, `ElementHost` 안의 WPF 디스패처로 나간 예외(큐에 넣은 콜백, 창 메시지 처리, `await` 뒤의 `async void`, 디스패처 타이머)는 `Application.Run` 밖으로 나가 앱이 끝난다(리뷰어가 같은 구성의 시험 프로그램으로 네 경우 모두 증명). 자막의 WPF 객체를 하나라도 만들기 전에 UI 스레드 디스패처의 `UnhandledException`을 받아 기록하고 처리된 것으로 표시한다. 하네스는 이 예외도 센다.
2. **송출 칸의 분할 위치를 지킨다.** 탭 줄(46px)을 넣으면 `splitContainerOutput`의 분할 위치가 비례해서 줄고, 닫을 때 줄어든 값이 저장되어 시작할 때마다 조금씩 줄어든다(746 → 718, 세 번 시작에 400 → 369). 탭 줄을 넣기 전의 값을 재어 넣은 뒤 다시 맞춘다. 하네스가 두 번 시작해 값이 그대로인지 확인한다.
3. **글을 치는 중에는 전역 키 후킹이 그 키로 동작하지 않는다(2f.1을 고친다).** 미디어 후킹은 미디어 창이 보이는 동안 포커스와 상관없이 Space·Enter·Esc·S·M으로 동작한다. 자막 직접 입력 칸에서 글을 치면 영상이 멈추거나 처음으로 돌아가거나 소리가 꺼진다(한글 ㄴ·ㅡ도 물리 키 S·M이다). 화살표 후킹도 여러 줄 입력 칸에서 커서를 옮기려는 위·아래 키로 송출을 넘긴다. 앱의 다른 입력 칸도 전부터 그렇지만, 자막 입력 칸은 예배 중에 글을 치라고 만든 칸이다. 키보드 포커스가 자막 탭이나 자막 설정 창의 글 입력 칸에 있는 동안에는 화살표 후킹과 미디어 후킹이 동작하지 않는다(기능 키 후킹 F7~F10은 그대로). 앱의 다른 입력 칸은 바꾸지 않는다. 자막 탭의 글 입력 칸이 아닌 곳에 포커스가 있을 때는 2f.1 그대로다(후킹이 넘기고 자막 탭은 따로 넘기지 않는다. 그동안 탭 안의 목록·콤보는 화살표로 움직이지 않는다: 받아들인다).
4. **고르기는 운영자의 왼쪽 클릭과, 선택을 옮긴 키다.** 오른쪽 클릭(메뉴를 열려는 것), 선택을 옮기지 않은 키(Tab으로 들어옴, 기능 키, Alt), 앱이 시작할 때 스스로 고른 첫 행은 고르기가 아니다. 그래서 시작한 뒤 F2만 눌러서는 아무것도 송출 칸에 올라가지 않는다.
5. **더블클릭으로 송출하는 흐름을 늦추지 않는다.** 왼쪽 클릭은 더블클릭 시간이 지난 뒤에 고르기로 알린다. 그 안에 더블클릭이 오면 알리지 않는다(지금은 첫 클릭에서 자막 탭이 올리느라 PPT 행의 더블클릭 송출이 1초쯤 늦는다).
6. **올리기 직전에 다시 확인한다.** `SendPickedToOutput`은 `CopyPreviewToOutput()`을 부르기 바로 전에 쇼가 돌고 있지 않은지와 고른 행이 아직 선택되어 있는지를 다시 보고, 아니면 올리지 않는다(앞의 불러오기가 메시지 상자를 띄운 사이에 쇼가 시작될 수 있다).
7. **만들다 실패하면 전부 치운다.** 자막 탭을 만든 뒤의 단계(메뉴 항목, 폭 계산)가 실패해도 반쯤 만들어진 채로 남지 않는다.
8. **카메라 미리보기의 기본 높이는 탭 안에 들어온다(자막 라이브러리).** 운영자가 높이를 정한 적이 없으면, 미리보기는 칸 너비의 16:9로 하되 탭의 나머지 칸이 스크롤 없이 보이는 높이를 넘지 않는다. 넓은 송출 칸(이 PC 1827px)에서 미리보기가 1000px쯤 되어 모양·내보낼 곳이 화면 밖으로 밀리고 미리보기 안의 자막도 잘린다. 운영자가 끌어서 정한 높이는 지금처럼 지킨다.
9. **작은 것(자막 라이브러리)**: 호스트가 예배 순서 복구를 주지 않으면 복구 안내 글에서 "순서"를 뺀다. 복구 안내 줄을 화면 읽기 프로그램이 읽게 한다. 닫는 중에 복구 읽기가 끝나지 않았어도 마지막 초안이 저장된다.
10. **하네스의 확인을 정직하게**: F2·F6은 메뉴 항목의 처리기를 부르는 것이지 키를 누르는 것이 아니므로 그렇게 적는다(키가 WPF 포커스에서 본창 메뉴까지 가는지는 사람이 확인한다). "F2" 확인은 F2가 송출 칸을 바꾸면 실패한다. "쇼가 돌지 않았다"는 끝 상태가 아니라 단계마다 본다. 더한다: 분할 위치(두 번 시작), 긴 성경 본문에서 200ms 읽기의 비용(design 5), 디스패처 예외 수, 오른쪽 클릭과 선택을 옮기지 않은 키가 고르기가 아닌지, 더블클릭이 고르기로 알려지지 않는지.

사람이 확인할 것(하네스로 볼 수 없음): 자막 탭 안에 포커스가 있을 때 실제 F2·F6·F3·F5·F9·F11·F12·Space·화살표가 본창까지 가는지, 한글 조합 입력, Tab으로 본창·탭 줄·자막 탭을 오가기, Alt 단축 글자, 오른쪽 클릭 메뉴, 실제 화살표 후킹에서 키 한 번에 한 번, 영상 재생 중 자막 입력, 실제 OBS.

## 2f. Phase 2 지시 전의 결정 (2026-11-28)

1. **키 한 번에 한 번만 넘긴다(2.6을 고친다).** 실제 설정에는 전역 화살표 키 후킹이 켜져 있다. 그 상태에서 자막 탭도 화살표로 송출을 넘기면 키 한 번에 두 번 넘어간다. 전역 화살표 후킹이 켜져 있으면 화살표는 지금처럼 후킹이 처리하고(자막은 화면을 따라가므로 결과가 같다) 자막 탭은 화살표로 따로 넘기지 않는다. 꺼져 있으면 자막 탭의 화살표가 넘긴다. 구현자는 후킹이 키를 삼키는지 전하는지를 코드로 확인해, 어느 경우에도 한 번만 넘어가게 한다(F7·F8·F9 후킹도 같은 눈으로 본다: 자막 탭이 쓰는 키와 겹치는지). 직접 입력 칸에서 글을 쓰는 중의 화살표는 전역 후킹이 켜져 있으면 지금 앱의 다른 입력 칸과 같게 동작한다(바꾸지 않는다).
2. **본창이 불러오는 중**(`ICaptionCommands.IsLoadingAnItem`): Phase 2가 만드는 감싸개(자막 탭이 시킨 올리기)의 횟수와 `PowerPointCallLimit.Current != null`로 답한다. 운영자가 직접 시작한 불러오기를 덮으려고 기존 처리기(예배 순서 클릭, 송출 칸으로 보내기 단추, 더블클릭)를 고치지는 않는다. 대신 하네스가 "PPT 행을 고른 직후 자막 탭이 겹쳐 올리는지"를 확인하고, 겹치면 총괄에게 보고한다.
3. **자막 서버 포트**: 실제 앱은 고정 포트(17948)를 쓴다. 하네스 드라이버는 자막 서버를 다른 포트로 만든다(본창이 자막 부품을 만드는 곳에 하네스가 포트를 정할 수 있는 길을 둔다. 제품 설정으로 드러내지 않는다).
4. **복구 안내**(2d): 자막 라이브러리에서 고친다. 복구 안내는 운영자가 복구하거나 탭이 닫힐 때까지, 화면 맞춤이 지우지 않는 자리에 둔다. Axicultus의 테스트와 WPF 하네스로 확인한다.
5. **설정 창의 주인과 위치**(2b): 자막 라이브러리에서 고친다. 탭이 `ElementHost` 안에 있을 때 설정 창은 탭이 놓인 최상위 창(본창)을 주인으로 하고 그 창이 있는 화면 안에 놓인다. WPF 창 안에 있을 때(Axicultus)는 지금과 같다.
6. **하네스 실행**: Phase 2는 화면을 만드는 묶음이라 구현자가 하네스(`Run-Harness.ps1`, 보호 검사 그대로)를 직접 돌린다. 보호 검사가 거부하거나 `REAL DATA CHANGED`가 나오면 멈추고 보고한다. 보호 검사와 경로 검사(`HarnessSafety.ps1`, `Run-Harness.ps1`의 검사 부분)는 고치지 않는다. 실행 스크립트에 넣는 것은 "도는 동안 화면이 꺼지지 않게"(2d) 하나다. 쇼를 띄우는 단계는 Phase 2b다.

## 2e. Phase 1 적대적 리뷰 뒤의 결정 (2026-11-28)

1. **다시 나뉜 페이지를 알아챈다(치명).** 앱은 같은 항목을 제자리에서 다시 나눈다(서식·글꼴·영역 변경, 쇼 창의 `Remote_FormatChanged`·`Remote_PanelChanged`, 글 파일 다시 나누기, 순서 변경). 이때 비교 값(종류·ID·제목·경로·가사·장·전체 장 수·로드 번호)이 하나도 바뀌지 않으면 옛 페이지 글이 남는다(리뷰어가 실행으로 증명). 비교 값에 다시 나눌 때마다 바뀌는 것을 넣는다: 첫 가사 줄 객체의 동일성, `Slide[1..전체, 1..4]`의 값, `SongSequence`.
2. **자막은 회중 화면이 보여 주는 영역만 따른다.** 화면은 그릴 때 영역을 고른다(`(Format.ShowLyrics + ShowRunning_ShowLyrics) % 3`: 0은 영역 1만, 1은 영역 2만, 2는 둘 다. 뒤의 것은 쇼 중에 바뀌는 값이다). 자막도 같은 값을 읽어 같은 영역의 글만 쓴다(둘 다일 때는 지금처럼 빈 줄로 잇는다). 그 값은 비교 값에 넣는다. WPF 앱은 두 영역을 늘 잇지만, Axicultuss의 자막은 "화면 따라가기"이므로 화면과 맞춘다.
3. **읽기 하나가 실패해도 나머지는 따라간다.** 예배 순서 이름, 고른 행, 송출 상태 읽기를 따로 감싼다. "같은 실패는 한 번만 기록"은 동작마다 따로 기억한다(다른 읽기의 성공이 지우지 않는다).
4. **듣는 쪽 하나가 실패해도 다른 쪽은 알림을 받는다.** `Changed`와 라이브 알림은 듣는 쪽마다 따로 부른다.
5. **읽지 못하는 항목의 자막을 계속 내보내지 않는다.** 싼 비교 값이 다른 항목을 가리키는데 읽기가 실패하면, 앞 항목의 글과 라이브 상태를 계속 알리지 않고 "항목 없음(빈 글)"으로 알린다. 읽기가 다시 되면 따라간다.
6. **고른 행의 동일성은 행 자체다.** 행의 순번과 제목으로 견주면 위쪽 행을 넣고 빼거나 이름을 바꿀 때 "고른 행이 바뀌었다"가 되어 자막 탭이 그 행을 송출 칸에 올릴 수 있다. 명령 인터페이스가 행을 가리키는 키(Phase 2에서는 목록의 행 객체)를 주고, 키와 ID가 같으면 같은 객체를 준다.
7. **넘길 수 있는지**: `AdvanceNextItem`이 켜져 있어도 마지막 항목의 마지막 장에서는 넘길 수 없다고 답한다(앞·뒤에 항목이 있는지는 명령 인터페이스가 알려 준다). 전체 장 수가 0인 PowerPoint 항목은 넘길 수 있다고 답한다(`MoveToSlide`가 PowerPoint와 맞춘 뒤 넘긴다).
8. **라이브 상태도 읽는 순간의 값이다.** `Live.Current`를 타이머 때만 고치면 쇼가 끝난 직후 0.2초 동안 송출 중으로 보여, 그 사이의 고르기가 송출 칸에 올라가지 않고 뒤에도 올라가지 않는다. 부를 때 읽되 값이 같으면 같은 객체를 준다.
9. **PowerPoint 쇼가 떠 있지 않으면 송출 중이 아니다.** `LivePowerPointRunState`가 시작 전이거나 끝난 뒤면 쇼 창은 기본 배경을 보인다. 그때는 덱을 따라가지 않고 화면이 꺼진 것(`Hidden`)으로 다룬다. 그 값을 비교 값에 넣는다(구현자가 값의 뜻을 코드로 확인한다).
10. **성경 절 번호와 글 사이**: `GetSlideContents`가 절 표식(`\u0098`)을 지우기만 해 자막이 "16태초에"처럼 붙는다. 연결부가 읽는 글에서는 번호와 글 사이에 빈칸 하나를 둔다. `GetSlideContents`의 기존 호출 결과는 한 글자도 바뀌지 않아야 한다(바꿔야 한다면 기본값이 지금 동작인 매개변수로, 기존 출력이 같음을 테스트로 보인다).
11. **저장 폴더는 앱이 푼 설정 파일 경로에서 구한다**(`RegUtil.Profile`이 시작할 때 한 번 푼 값. 환경 변수를 부를 때마다 다시 풀면 작업 폴더가 바뀐 뒤 어긋난다).
12. **받아들인 것**: PowerPoint 쇼 창 안에서 직접 넘긴 장은 자막이 0.8초쯤 늦을 수 있다(앱의 0.6초 주기 + 0.2초. 스펙을 1초로 고쳤다. 본창의 키나 리모컨으로 넘기면 0.2초다). 곡 목록 읽기는 읽는 동안 DB의 공유 잠금을 쥐어 그 사이의 앱 쓰기가 잠깐 기다린다(Phase 2 하네스에서 잰다).
13. **테스트**: 실제 `Gf` 값을 읽는 `Now()`, 환경 변수를 읽는 저장 폴더, 타이머와 `Dispose`를 테스트에 넣는다. 정적 글상자를 바꿔 끼우는 다른 테스트와 같은 묶음(collection)에 넣어 동시에 돌지 않게 한다.

리뷰어가 Phase 2 하네스에서 확인하라고 남긴 것(tasks의 Phase 2에 반영한다): 로딩 중의 반쯤 읽힌 상태, 쇼 중 서식·영역 변경, 영역 표시 0·1·2, 단일 모니터의 모달 쇼에서 타이머가 도는지, PowerPoint 안에서 넘긴 장의 지연, PPT 행을 고를 때의 멈춤 시간, 정보 화면·Word·글 파일·두 번역 성경, 예배 순서를 다시 읽는 동안의 고른 행, 이벤트 순서, 시작 직후와 예배 순서 변경 뒤의 송출 칸 상태, 렌더러 없는 "악보만" 모드.

## 2d. a051 검증에서 본 것 (2026-11-28)

- **복구 안내가 보였다 안 보였다 한다(자막 라이브러리의 남은 결함).** 앞선 실행의 복구가 있어도, 자막 탭이 처음 보일 때의 첫 화면 맞춤이 상태 줄을 지우면(`SyncScreenAsync`·`FollowLoadedDeck`의 `Status.Text = ""`) `LoadRecovery`가 쓴 안내가 사라진다. 어느 쪽이 나중인지는 몇 ms 차이로 갈린다(WPF 하네스 `a050-verify2`에서는 보였고 `a051-verify2`에서는 안 보였다). 복구 버튼은 켜져 있다. Axicultuss는 예배 순서 복구를 주지 않지만 직접 입력 초안의 복구는 같은 길을 쓴다. Phase 2(자막 탭을 본창에 놓는 묶음)에서 같이 고친다: 복구 안내는 운영자가 복구하거나 탭이 닫힐 때까지, 다른 상태 글이 지우지 않는 자리에 둔다.
- **하네스 실행 중 모니터 절전**: 화면 끄기 시간(이 PC 15분) 동안 입력이 없으면 출력 모니터가 1024 폭으로 바뀌어 화면 크기를 재는 줄이 달라진다. 긴 단계를 돌릴 때는 실행 스크립트가 도는 동안 화면이 꺼지지 않게 한다(Axicultuss 하네스의 실행 스크립트에 넣는다).

## 3. 하네스 (`tools\AxicultussHarness`)

WPF 하네스와 같은 짜임이다. 실제 데이터가 있는 PC에서 쓰므로 보호 검사가 먼저다.

- **격리 사본**: `%APPDATA%\Axicultuss\settings.json`과 데이터 폴더(`config\root_directory`가 가리키는 곳의 Admin, HolyBibles, InfoScreens, Powerpoint 등 데이터 폴더만, 실행 파일 제외)를 `%LOCALAPPDATA%\AxicultussHarness\iso.pristine`에 복사하고, 사본 설정의 `root_directory`를 사본으로 바꾼다. 표식 파일을 둔다.
- **실행**: 사본을 `iso`로 다시 복사한 뒤 `AXICULTUSS_SETTINGS_FILE`을 사본 설정으로 두고 드라이버를 실행한다. 드라이버는 `Program.Main`을 거치지 않고(다른 프로세스 끝내기와 PowerPoint 정리를 하지 않는다) 필요한 초기화만 한 뒤 `FrmMain`을 만든다. 어셈블리 이름은 `Axicultuss.Tests`(내부 형식 접근)이고 `Axicultus.sln`에 넣지 않는다.
- **보호 검사**(풀거나 우회하지 않는다): 모니터 2대, `Axicultuss`·`Axicultus`·`Easislides` 프로세스가 없음, 격리 표식이 있음, 드라이버가 읽은 `root_directory`가 사본 안임(아니면 본창을 만들기 전에 끝낸다). 실행 전후로 `%APPDATA%\Axicultuss`, 실제 데이터 폴더, `%APPDATA%\Axicultus`의 파일 목록 해시를 비교해 출력한다.
- **PowerPoint**: 앱이 시작할 때 PowerPoint에 붙으므로, PowerPoint가 이미 실행 중이면 하네스를 실행하지 않는다(운영자의 PowerPoint에 붙지 않게). 실행 뒤 남은 숨은 PowerPoint는 수를 출력한다.
- **하네스 출력 폴더의 `Axicultuss.exe`**: 프로젝트 참조로 따라오는 실행 파일은 직접 실행하면 실제 설정으로 뜬다. 빌드 뒤 출력 폴더에서 지운다(드라이버는 dll만 쓴다).
- **자막 서버 포트**: 자막 탭을 여는 단계(`captiontab` 등)는 드라이버가 자막 서버를 다른 포트로 만든다. 고정 포트(17948)는 실제 OBS 브라우저 소스가 쓰는 주소다.
- **단계**: `smoke`(본창이 뜨고 닫힘, 예외·로그 기록), `captiontab`(탭 줄, F2, 화면 따라가기, 고른 항목, F6, 페이지 단계, 다른 예배 순서, 닫기). PowerPoint 쇼를 띄우는 단계는 이 변경에 넣지 않는다.

## 4. 구현 뒤 기록

구현자가 적는다: 지우기(clear)의 자막 규칙, 연결부가 본창에서 부르는 메서드 이름, 하네스 사용법.

**하네스 사용법 (Phase 0)** — 자세한 것은 `tools\AxicultussHarness\README.md`.

```powershell
pwsh -NoProfile -File tools\AxicultussHarness\New-IsolatedCopy.ps1                     # 격리 사본 (PowerShell 7.4+)
pwsh -NoProfile -File tools\AxicultussHarness\Run-Harness.ps1 -Phases smoke -Name smoke1
```

- 사본: `%LOCALAPPDATA%\AxicultussHarness\iso.pristine`(설정 파일과 데이터 폴더 `Admin`, `Backgrounds`, `Documents`, `HolyBibles`, `Html`, `Images`, `InfoScreens`, `Media`, `Music`, `Powerpoint`, `User Images` 중 있는 것, 이 PC에서 약 88MB). 설정에서 실제 루트로 풀리는 경로(어떤 표기든)는 모두 `iso\work`로 바뀐다. 실행마다 `iso`로 미러링한다. 복사도 앱이 돌면 거부하고 원본을 앞뒤로 해시한다.
- `Run-Harness.ps1`의 보호 검사(순서와 종료 코드): 모니터 2대 미만 10, 앱·드라이버 실행 중 11, PowerPoint 실행 중 15, 표식 없음 12, 드라이버 빌드 실패나 출력 폴더의 앱 exe 13, 필수 실제 폴더 없음 16. 실제 데이터가 바뀌면 30, 읽지 못하면 31, 시간 초과 40, 스크립트 오류 41. 전체 목록은 README.
- 실행 전후 비교: 내용 해시(`%APPDATA%\Axicultuss`, `%APPDATA%\Axicultus`, 실제 루트의 `Admin`), 목록 해시(실제 루트와 데이터 폴더, 있는 보호 폴더 전부, 사본의 설정과 예배 순서가 가리키는 사본 밖 폴더), 레지스트리 키 셋. PowerPoint 자신의 레지스트리와 최근 파일 기록은 비교하지 않는다.
- 드라이버는 `AXICULTUSS_SETTINGS_FILE`, `TEMP`, `TMP`를 자기 프로세스에만 받는다. 본창을 만들기 전에 로그 경로, 설정 저장소의 파일, 데이터 루트, 표식, 설정의 모든 경로(앱처럼 풀어서), 임시 폴더, 앱 어셈블리 위치를 확인하고 아니면 종료 코드 2로 끝난다. `Program.Main`의 프로세스 끝내기·PowerPoint 정리·시작 화면은 하지 않고 전역 키 후킹 옵션을 끈다.
- 실행 중에는 사용자 키·마우스 단추 입력을 앱 창에 전하지 않는다. 대화상자가 뜨면 답하지 않고 끝낸다(6). 이후 단계도 앱을 입력 주입이 아니라 메서드 호출로 움직인다.
- 앱의 `Axicultus_Debug.log`는 앱 어셈블리 옆(드라이버의 `bin`)에 생기고, 이번 실행분이 하네스 로그의 `[APPLOG]` 줄로 들어간다. 출력 폴더에는 앱의 exe와 runtimeconfig가 없다(빌드 뒤 지움).

**호스트 연결부 (Phase 1, 구현자 2026-11-28, 2e 반영)** — 새 파일 `Axicultuss\Captions\` 셋. 본창·쇼 창·송출 로직과 `Global`·`Forms`의 파일은 바꾸지 않았다. 기존 파일에는 더하기만 둘(`Util\JsonProfileStore.cs`의 `FilePath`, `SQLite\SQLiteController.cs`의 `OpenReadOnly`).

- **지우기(clear)의 자막 규칙**: 쇼가 돌고 `ShowLiveClear`이면 `Hidden`(검은 화면과 같다). 근거: Axicultus의 `LiveSessionService.ClearOutput`은 `State = Hidden, IsCleared = true`로 두고, `LiveSessionCaptions.Map`은 `Hidden`을 그대로 `Hidden`으로 넘긴다. 쇼가 돌지 않으면 검은 화면·지우기 표시가 있어도 `Off`. `Standby`는 쓰지 않는다.
- **PowerPoint 쇼가 떠 있지 않을 때**(2e.9): `Gf.LivePowerPointRunState`는 쇼 창의 마지막 `LoadItem`이 정한다. `None`은 쇼로 돌리지 않은 항목(PPT가 아니거나 라이브 카메라)이고 `LoadItem`마다 `None`으로 돌아간다. `Started`·`NotStarted`는 `RunPowerpointSong`의 결과다. "끝남"은 `Started`이면서 `Gf.LivePP.RunShowLost`(기억한 값, PowerPoint에 묻지 않음). 쇼 창의 `ShowSlide`는 PPT 항목이 `NotStarted`이거나 끝났으면 기본 배경을 보인다. 그래서 쇼가 돌고 PPT 항목이 `NotStarted`이거나 `Started`+`RunShowLost`이면 라이브는 `Hidden`이고 덱 장을 싣지 않는다. `None`은 송출 중(그 로드의 쇼가 아직 정해지지 않음)으로 둔다. 비교 값은 이 셋에서 나온 "쇼가 꺼짐" 한 값이다.
- **상태 읽기**(`CaptionOutputState.Read`): 입력은 `CaptionAppState`(송출 칸 항목, 쇼 창 항목, 쇼·검은 화면·지우기, `LiveLoadSerial`, `AdvanceNextItem`, `Gf.ShowLyrics`, `Gf.ShowRunning_ShowLyrics`, `Gf.LivePowerPointRunState`, `Gf.LivePP?.RunShowLost`). 비교 값: 대상 항목(객체), 종류·ID·제목·경로·`CompleteLyrics`·`SongSequence`, 첫 가사 줄 객체와 줄 수, 영역 값, 장·전체 장 수, 로드 번호, 쇼·검은 화면·지우기, 쇼가 꺼짐, 그리고 `Slide[1..전체, 1..4]`(읽을 때 복사해 둔 값과 하나씩 견준다). 바뀐 것이 없으면 같은 묶음을 돌려주고 할당하지 않는다(테스트로 0바이트 확인). 페이지 글은 장·쇼 상태만 바뀌면 다시 만들지 않는다.
- **영역**(2e.2): `(항목이 기본 서식이면 Gf.ShowLyrics 아니면 Format.ShowLyrics + Gf.ShowRunning_ShowLyrics) % 3`. `gfDisplay.RenderSongRegions`의 식이고, `ExtractDisplaySettings`가 그리기 전에 기본 서식 항목의 `Format.ShowLyrics`를 `Gf.ShowLyrics`로 채우므로 그리기 전에도 같은 값을 쓴다. 쇼 중에는 쇼 창 항목(`LiveItem`), 아니면 송출 칸 항목의 서식이다. 0은 영역 1만, 1은 영역 2만(영역 2가 없는 장은 빈 글, 화면도 그렇다), 2는 둘 다(빈 줄 하나로 이음).
- **글 읽기와 성경 절 번호**(2e.10): `gfLyrics.cs`를 고치지 않으려고 `GetSlideContents`를 부르지 않고 그 "코드 없이" 길을 연결부에 옮겼다(영역의 가사 줄 + `Gf.SubstituteDashes(ref text, 0)`). 다른 점은 절 표식 `\u0098`을 빈칸 하나로 바꾸는 것뿐이다("16 태초에"; 표식 뒤에 이미 빈칸이 있으면 하나만). 테스트가 찬양 페이지 글이 `GetSlideContents`(앞뒤 공백 정리)와 같음을 확인한다. 공용 정적 글상자를 쓰지 않는다. 빈 종류(`Type` "")는 항목 없음(null)이다.
- **호스트**(`WinFormsCaptionHost`): 200ms WinForms 타이머. `OutputItem`·`OutputText`·`OutputPages`·`Live.Current`·`PlanName`·`Picked`·`CanSendPicked`·`CanStepOutput`은 부를 때 읽는다(UI 스레드에서만 다시 읽고, 다른 스레드에서는 마지막 값). `Live.Current`와 `Picked`는 값이 같은 동안 같은 객체다. `OutputPanel`·`PreviewPanel`·`Renderer`·`ReadLegacyDeck`·`Camera`·`ToggleOutputCamera`·`Recovery`는 null. `ICaptionSlideShow`는 주지 않는다(2e.12).
- **실패**(2e.3~2.5): 송출 상태·페이지 글·예배 순서 이름·고른 행 읽기와 듣는 쪽 알림(`Changed`, 라이브 알림을 듣는 쪽마다 따로)은 각각 감싼다. 같은 실패가 되풀이되면 그 동작과 출처(듣는 쪽 하나하나, 넘기기·올리기·페이지 확인은 각자의 이름)마다 한 번만 기록하고, 그것이 성공하면 잊는다. 항목 글을 읽지 못하면 항목 없음(빈 글·페이지 없음)이고 라이브는 그때 읽은 값으로 둔다(그 값도 읽기 전에 실패했으면 쇼 중에는 `Hidden`, 아니면 `Off`). 앱 상태 자체를 읽지 못하면 항목 없음이고 라이브는 앞이 `Off`였으면 `Off`, 아니면 `Hidden`(덱 없음). 그동안 `CanSendPicked`·`CanStepOutput`은 거짓. 다음 읽기가 되면 다시 따라간다.
- **고른 행**(2e.6): `CaptionRow(Key, Id, Title)`. `Key`(Phase 2에서는 그 행의 `ListViewItem`)를 참조로, `Id`를 값으로 견준다. 같으면 순번·제목이 바뀌어도 같은 객체이고 `Picked`를 알리지 않는다.
- **명령이 움직이는 항목**(리뷰 2차 1): 본창의 다음·이전(`MoveToSlide`→`MoveToSlideOutputItem`)과 페이지 누르기(`OutputRichTextBox_ShowSlide`: `Gf.OutputItem.CurSlide`를 범위 확인 없이 정하고 쇼가 돌면 `Remote_SlideChanged`를 보냄)는 늘 `Gf.OutputItem`을 움직인다. 듀얼 모니터에서는 쇼 창이 그것을 따른다(`FrmLaunchShow.Remote_SlideChanged`: 같은 순번이면 `LiveItem.CurSlide = OutputItem.CurSlide`, 다르면 송출 칸의 항목을 쇼 창에 다시 올림). 단일 모니터에서는 쇼가 모달이라(`LiveShow.ShowDialog`) 그동안 본창의 자막 탭을 누를 수 없다. 그래서 넘기기 판단은 `Gf.OutputItem`으로 하고(지금도 그렇다), 페이지 누르기는 보이는 페이지가 송출 칸 항목의 것일 때만(쇼가 돌지 않거나, 쇼 창 항목이 같은 종류·ID·전체 장 수) 그 항목의 장 수 안에서만 보낸다. 쇼 창이 다른 항목을 보이는 동안의 페이지 누르기는 아무것도 하지 않는다.
- **넘기기**(2e.7, 리뷰 2차 3): `MoveToSlide`와 `MoveToSlideOutputItem`의 갈래를 그대로 따른다. 다음: 항목 안이면 참; 아니면 `AdvanceNextItem`이 꺼져 있으면 거짓(`MoveToSlide`의 확인); 뒤 항목이 있으면 참; 마지막 항목이면 쇼 중인 PPT는 거짓(PowerPoint가 끝에 닿음), 그 밖에는 `Gf.GapItemOption`이 `None`이 아닐 때 참(닫는 간격 항목). 이전: `AdvanceNextItem`이 켜져 있고 간격 항목이면 참(앞 항목을 다시 올림); 항목 안이면 참; 아니면 `AdvanceNextItem`과 앞 항목이 있을 때만 참. 전체 장 수가 0인 PPT 항목은 늘 참. `GapItemOption`은 `CaptionAppState`로 받는다.
- **본창이 스스로 올리는 중**(리뷰 2차 2): `ICaptionCommands.IsLoadingAnItem`이 참이면 `CanSendPicked`는 거짓이고 `SendPickedAsync`는 쇼 중과 같이 거절한다. 불러오기 중에 메시지가 도는 곳: `LoadItem`의 `ValidatePowerpointItem` 메시지 상자(쇼가 아닐 때, `FrmMain.Logic.cs`), `ValidateWorshipListItems`의 메시지 상자, PPT 항목의 `BuildAllPowerpointScreenDumps` 등 PowerPoint COM 호출(STA의 바깥 호출은 기다리는 동안 메시지를 돌린다), 단일 모니터의 모달 쇼(`LiveShow.ShowDialog`, 그동안은 `ShowRunning`이라 이미 거절). 본창에 "불러오는 중" 표시는 없다. 있는 것은 `OfficeLib.PowerPointCallLimit.Current != null`(제한을 건 PowerPoint 호출이 도는 중)뿐이고 모든 PowerPoint 호출에 걸려 있지는 않다. 그래서 Phase 2는 자기 감싸기에서 세는 표시(카운터)를 두고 `IsLoadingAnItem = 카운터 > 0 || PowerPointCallLimit.Current != null`로 한다. 감쌀 것: `SendPickedToOutput`의 `WorshipListIndexChanged()`·`CopyPreviewToOutput()`. 감싸지 못하는 것: 운영자가 본창에서 직접 시작한 불러오기(예배 순서 행의 클릭·키, 송출 칸으로 보내기 단추, 더블클릭)에서 제한 없이 도는 PowerPoint 호출이나 메시지 상자. 이것까지 막으려면 그 처리기들도 카운터로 감싸야 한다(본창 처리기 변경, Phase 2 판단).
- **곡 목록**(`CaptionSongDatabase`, 리뷰 2차 7): `Gf.DBFileName`을 새 `DbController.OpenReadOnly(path)`(`SQLiteController.cs`에 더한 것: 읽기 전용으로 열고 실패하면 던진다. 기존 `GetDbConnection`은 그대로 실패를 삼킨다)와 `DbController.CreateCommand`로 읽는다. 작업 스레드, 읽을 때마다 새 연결, 없는 파일은 만들지 않는다.
- **저장 폴더**(2e.11, 리뷰 2차 5): `JsonProfileStore`에 읽기 전용 `FilePath`(만들 때 푼 전체 경로)를 더했다. `CaptionStorage.Folder()`는 `RegUtil.Profile.FilePath`의 폴더이고, 호스트는 만들 때 한 번 읽어 `host.StorageFolder`에 둔다. 환경 변수를 다시 풀지 않는다(규칙은 `RegUtil` 한 곳).
- **Phase 2가 본창에 붙일 것**: `ICaptionCommands`를 `FrmMain`에 구현한다. `IsLoadingAnItem` → 위 "본창이 스스로 올리는 중"의 카운터 `|| PowerPointCallLimit.Current != null`. `PlanName` → `Gf.CurSession`. `PickedRow` → `WorshipListItems`의 고른 행 `new CaptionRow(행의 ListViewItem, SubItems[1].Text 그대로, SubItems[0].Text)`. `HasItemBeside(d)` → 다음: `Gf.OutputItem.CurItemNo < WorshipListItems.Items.Count`, 이전: `Gf.OutputItem.CurItemNo > 1`(`MoveToSlideOutputItem`의 조건). `StepOutput(d)` → `MoveToSlide(Gf.OutputItem, d > 0 ? KeyDirection.NextOne : KeyDirection.PrevOne)`. `ShowOutputSlide(n)` → `OutputRichTextBox_ShowSlide(n)`. `SendPickedToOutput()` → 미리보기가 고른 행이 아니면 `WorshipListIndexChanged()` 뒤 `CopyPreviewToOutput()`(못 올리면 예외). `WriteError` → `FrmMain.WriteDebugLogThrottled`. 호스트는 `Load`에서 만들고(UI 스레드) 닫을 때 `Dispose`. 자막 세션은 `new CaptionSession(host.Live, null, Path.Combine(host.StorageFolder, "caption-style.json"))`.
- **테스트 묶음**: `CaptionHostAdapterTests`는 `[CollectionDefinition("Caption host globals", DisableParallelization = true)]`에 있다. 다른 어떤 테스트와도 동시에 돌지 않으므로 글상자를 바꿔 끼우는 `LyricsProcessingTests`와도 겹치지 않고, `Gf` 값을 바꾸는 테스트가 다른 테스트에 새지 않는다(바꾼 값은 끝에 되돌린다). 환경 변수는 더 이상 바꾸지 않는다(저장 폴더는 앱의 `RegUtil.Profile`에서 읽고, 규칙은 임시 경로로 만든 `JsonProfileStore`로 확인한다).
- **주지 않는 것**: 작은 장 그림(design 2.11의 결정).

**본창의 자막 탭 (Phase 2, 구현자 2026-11-28)** — 새 partial `Axicultuss\Forms\FrmMain.Captions.cs`. `FrmMain.Designer.cs`는 그대로.

- **만들기**: `Form1_Load` 끝의 `StartCaptions()`(UI 스레드): 호스트, 세션(`caption-style.json`), 자막 서버(`FrmMain.CaptionServerPort`, 기본 17948, 하네스는 0), 복구 저장소(`CaptionRecovery`), `ObsOperator`(저장 폴더 = 설정 파일 폴더) → `await obs.StartAsync()` → `splitContainer2.Panel2`에 탭 줄(`ElementHost`, Top, AutoSize)과 자막 칸(`ElementHost`, Fill) → 탭 → 메뉴 → `SizeMainColumns()`. `obs.AutoConnect`이면 서버 시작(WPF 앱과 같다). 어디서든 예외면 기록(`WriteDebugLogThrottled`)하고 탭이 아직 없으면 `StopCaptions()`(호스트·메뉴 제거, 송출 칸 보임, 부품 정리): 본창은 탭 줄 없이 그대로.
- **자막 칸의 핸들은 보이는 상태에서 만든다**: 숨긴 `ElementHost`에서 핸들을 만들면 안의 WPF 창(`HwndSource`)이 끝까지 숨어 있어 탭이 빈칸으로 보였다(하네스 3회차 `the tab's window: visible=False`, 화면 그림 빈칸). 보이는 상태에서 만들고 곧 숨긴다. 하네스가 `IsWindowVisible`로 확인한다.
- **탭 전환**: 탭 줄의 라디오 → `ShowCaptionColumn`: 자막 칸 `Visible`과 WPF `Visibility`를 함께(숨은 탭의 `IsVisible`이 거짓이어야 고른 행을 올리지 않는다), `splitContainerOutput.Visible`은 반대. 숨은 탭도 로드돼 있어 화면을 따라간다. 탭 줄을 누른 뒤 키보드는 보이는 탭(자막 칸의 `ReleaseFocus`, 아니면 `FocusOutputArea`).
- **새 UI 층**: `ApplyHeaderMinimumWidths`에 `outputWidth`(자막이 있으면 336 DIP, 없으면 0)를 더했다. 300이 아니라 336인 것은 자막 칸의 열 300에 스크롤 뷰어 여백 2×8과 세로 스크롤 막대 17이 더해지기 때문(300에서는 탭이 옆으로 스크롤됐다, 하네스 그림). `IsSurfaceExcluded`에 `ElementHost`. 고대비 모드에서도 `SizeMainColumns`는 불리므로 최소 폭은 같다. 테마는 `CaptionTheme.Apply(console, dark: false)`(Axicultuss 새 UI에는 어두운 모드가 없다).
- **메뉴와 키**: 출력 메뉴 끝에 구분선, "카메라 하단 자막"(F2, `MenuText.Output_CameraCaptions`), "카메라 자막 켜기/끄기"(F6, 새 `MenuText.Output_CaptionToggle`). 전역 후킹(코드 확인): 화살표 후킹은 KeyUp에서 받고 키를 **전한다**(`OnArrowKey`가 `Handled`를 두지 않음), F7·F8도 전한다, F9·F10은 동작하면 **삼킨다**(`Handled = true`, 그때 메뉴의 F9도 꺼짐), 미디어 플레이어 후킹(창이 보일 때 Esc·Space·Enter·S·M)은 전한다. 그래서 자막 칸 바깥 `Border`의 `PreviewKeyDown`(탭보다 먼저)이 `GlobalHookTakes`가 참인 키(위·아래: `GlobalHookKey_Arrow` 또는 Ctrl+`GlobalHookKey_CtrlArrow`; Space·Esc·Enter: 미디어 후킹이 켜져 있고 창이 보일 때)를 `Handled`로 막는다. 글 상자(`TextBoxBase`·`PasswordBox`)는 막지 않는다(앱의 다른 입력 칸과 같다). 왼쪽·오른쪽은 후킹이 쓰지 않으므로 탭의 것. 탭은 F 키를 쓰지 않는다(OBS 장면 단축키는 Ctrl+Alt+1~4). 설정 창(따로 떠 있는 WPF 창)에는 이 거르기를 걸지 않았다. 참고: 자막 탭의 이전·다음·화살표는 "싱크"가 켜져 있을 때만 송출 칸을 넘긴다(라이브러리, 기본 꺼짐).
- **고른 행**(설계 변경, 하네스로 찾음): §4 표의 "`WorshipListItems`의 고른 행"을 그대로 쓰면 앱이 스스로 하는 선택(같은 예배 순서 다시 읽기 `LoadWorshipList`, 서식 파일 불러오기, 찬양집 만들기, 예배 순서 관리 뒤)도 고르기가 되어 자막 탭이 1번 행을 송출 칸에 올렸다(하네스 1회차 FAIL). 그래서 `PickedRow`는 운영자가 고른 행이다: 예배 순서 목록의 `MouseUp`과 `KeyUp`(Delete·Ctrl+A·Ctrl+C 제외, `HandleListViewKeyEvent`와 같다)에 단 처리기가, 앱의 처리기(미리보기에 불러옴) 다음에 그때 선택된 행을 기억한다. 시작할 때 선택된 행도 기억한다. 그 행이 목록에 있고 선택돼 있을 때만 준다. `SendPickedToOutput`도 그 행을 쓴다.
- **본창이 불러오는 중**: `_captionSends > 0 || PowerPointCallLimit.Current != null`. 하네스: PPT 행을 고를 때 미리보기 불러오기가 본창을 약 1초 멈추고(그동안 메시지 펌프 0회) 자막 탭의 송출 칸 올리기는 그 뒤에 따로 약 1초. 겹쳐 올리기 없음.
- **예배 순서가 바뀔 때**: 호스트의 다음 읽기가 `Plan`을 알리고 탭이 스스로 끝난다(`Ended(true)`) → `BeginInvoke`로 같은 `ElementHost`에 새 탭(보이던 탭 그대로, 자막 숨김). 하네스의 순서: `tab ended`, `host Plan`(같은 ms). 새 탭은 그 주기의 `Picked`를 받지 않는다.
- **닫기**: `RunClosingWork`의 끝(세션 종료 때도 창 상태 저장 뒤)에서 `EndCaptions()`: 탭 끝(복구 저장 대기열, 설정 창 닫기), 호스트 타이머 정리, OBS와 서버는 작업 스레드에서 정리(최대 3초 기다림), 복구 저장소 `Dispose`(마지막 저장을 기다림), 세션.
- **카메라**: 자막 칸의 내보낼 곳 "카메라" 상자를 숨겼다(Phase 2b에서 되살린다). OCR 도우미는 `Axicultuss.csproj`에 `BuildOcrHelper`(아래 검증 결과).

**Phase 2 리뷰 반영 (구현자, 2g)**

- **WPF 디스패처 예외(2g.1)**: `StartCaptions`의 첫 줄에서, 자막의 WPF 객체를 만들기 전에 `CatchCaptionExceptions(Dispatcher.CurrentDispatcher, …)`로 `UnhandledException`을 받아 `WriteDebugLogThrottled("camera captions (WPF)")`로 기록하고 `Handled = true`. 푸는 때는 지시의 "끝날 때"가 아니라 본창 `Disposed`(닫는 동안의 마지막 복구 저장과 그 사이 큐에 든 일도 잡기 위해). 실패해서 자막을 멈출 때도 풀지 않는다(남은 WPF 객체의 콜백이 앱을 끝내지 않게; 처리기는 기록만 한다).
- **송출 칸 분할(2g.2)**: 탭 줄이 들어가기 전의 `splitContainerOutput` 거리를 재어, 탭 줄·탭·탭 줄 높이 맞추기 뒤에 되돌린다(`KeepingOutputSplit`, 빼낼 때도). 탭 줄은 `AutoSize`를 쓰지 않는다: 자동 크기는 WPF 내용이 들어간 뒤에 높이를 정해 되돌린 뒤에 다시 줄었다(하네스 746 → 718). 그래서 탭 줄을 재어(`Measure`) 높이를 바로 정한다. 이 열의 다른 분할은 없다(이 열은 `splitContainerOutput` 하나). 남는 것: 자막 탭이 보이는 동안 `splitContainerOutput`은 숨어 있어 크기가 바뀌지 않는다. 라이브 탭에서 창을 줄이고 자막 탭으로 바꾼 뒤 창을 키우고 그대로 닫으면, 줄인 크기에서 비례로 줄어든 거리가 저장된다(하네스에서 재현, 일상 사용에서는 드묾).
- **글 입력 중의 후킹(2g.3)**: `GlobalShortcutRouter.TypingInCaptions`(Axicultuss 전용 파일, `HookManager`는 고치지 않음). 화살표 후킹(`OnArrowKey`)과 미디어 후킹(`OnMediaKey`)은 그것이 참이면 동작하지 않는다. F7~F10은 그대로. `FrmMain.IsCaptionTextInput(Keyboard.FocusedElement, 탭, 설정 창)`: 포커스가 `TextBoxBase`·`PasswordBox`이고 탭이나 설정 창 안이면 참.
- **고르기(2g.4, 2g.5)**: 새 `Axicultuss\Captions\WorshipListPicks.cs`. 왼쪽 클릭은 `SystemInformation.DoubleClickTime`이 지나도록 더블클릭이 없으면 고르기(더블클릭이 오면 취소, 더블클릭의 두 번째 놓기도 무시). 키는 그 키의 첫 누름 때와 놓을 때 선택 행이 다르면 바로 고르기(Delete·Ctrl+A·Ctrl+C 제외, 키가 클릭의 기다림을 앞선다). 오른쪽 클릭, 선택을 옮기지 않은 키, 목록 밖에서 눌린 키(Tab), 시작할 때 앱이 고른 행은 고르기가 아니다. 그래서 시작한 뒤 F2만으로는 송출 칸이 비어 있다(하네스).
- **올리기 직전 확인(2g.6)**: `SendPickedToOutput`은 미리보기 불러오기 뒤, `CopyPreviewToOutput()` 바로 앞에서 쇼가 돌면, 또는 고른 행이 더 이상 선택된 행이 아니면 던진다(탭이 알린다). (코드 리뷰 뒤 바뀜: 미리보기를 불러오지 않는다. 아래 "코드 리뷰 반영" 5.)
- **만들다 실패(2g.7)**: 만들기의 어느 단계든 실패하면 `StopCaptions()`: 메뉴, 탭 줄·탭(분할 거리 지키며), 고르기 감시, 후킹의 글 입력 판단, 호스트 타이머, 서버·OBS·복구·세션, 그리고 `SizeMainColumns` 전의 최소 크기들(`MinimumSize`, 두 분할의 `Panel2MinSize`)을 되돌린다. 서버 시작 실패만은 기록만 한다(탭이 쓰일 때 다시 알린다).
- **미리보기 높이(2g.8, 라이브러리)**: 운영자가 높이를 정하지 않았으면 `Stage.MaxHeight` = 보이는 높이 − 위쪽 최소 − 분할 줄 − 모양 줄(행이 아니라 칸에: 자동 행은 안의 것을 높이 제한 없이 잰다). 운영자가 끈 높이면 제한 없음. 미리보기가 제한에 걸려 있으면 열의 최소 높이를 바로 줄인다(스크롤 막대 반복을 막는 64px 여유는 너비를 따르는 미리보기 때문이라 그때는 필요 없다). `Body`의 크기 변화도 다시 맞춘다.
- **쪽 넘김 비용(리뷰 2차)**: 하네스 `turncost` 단계가 송출 칸 한 번 넘김의 UI 스레드 시간을 앱 자신의 넘김(호스트 타이머를 잡아 두고 `MoveToSlide`와 그 뒤 큐)과 자막 일(호스트의 한 번 읽기와 그 뒤 큐)로 나누어 잰다(상태 a~e × 글 10쪽·가장 긴 성경 11쪽·덱, 상태마다 20번). 고치기 전 숨은 탭(a·b)의 자막 일: 글 평균 50ms 최대 105ms, 성경 평균 160~176ms 최대 471ms, 덱 3~4ms. 원인(스톱워치): 숨은 탭도 바뀔 때마다 보류 미리보기(`HeldCaption`)와 송출 미리보기(`PreviewCaption`)의 글 맞춤(`CaptionFit`)을 했다. 실제 보기에서 긴 성경 쪽 한 번 맞춤이 150~210ms이고, 한 번 바뀔 때 두 번 맞췄다(묶인 값마다 `TargetUpdated`). 단계 목록 다시 만들기는 0.1ms로 원인이 아니었다. 고친 것(라이브러리): (1) 보이지 않는 탭은 바뀔 때 화면 일을 하지 않는다: `UpdateHeld`·`UpdateSteps`는 보일 때만, `PreviewCaption`의 데이터 문맥은 보일 때만 세션에 묶는다. 보이면 셋을 다시 맞춘다. 세션은 그대로 따라가고 내보낸다. (2) `CameraCaptionView`가 맞춘 결과(글·줄·폭·기준 크기·글꼴 → 글자 크기·칸 높이)를 기억해 같은 글은 다시 재지 않는다(한 변화에 여러 묶음이 알려도 한 번, 다시 온 쪽은 0번). (3) `CaptionFit`은 같은 크기 목록에서 첫 크기 다음 반으로 나눠 찾는다(결과는 하나씩 해 보는 것과 같음, 테스트). 고친 뒤: 숨은 탭 글·성경 0.2ms, 덱 2.6~3.3ms(세션이 그 장의 자막을 준비하는 일, 화면 일 아님, 더 나누지 않음). 보이는 탭 성경 평균 59ms(최대 260ms, 처음 보는 긴 쪽), 글 평균 19ms. 남는 것은 보이는 자막 글을 한 번 그리는 레이아웃(긴 쪽 50~75ms)과 처음 보는 쪽의 맞춤 몇 번이다. 한 번 재는 값이 큰 것은 글꼴(`Segoe UI Variable` 다음 `Malgun Gothic`으로 넘어감)과 한글 낱말 사이 줄바꿈 표시(`LyricWordBreaks`의 U+2060) 때문으로 보이나, WPF 앱의 모양이 바뀌므로 건드리지 않았다. WPF 앱의 기존 테스트 하나(`WithTheLiveTabShownTheCaptionKeepsFollowingTheScreen`)는 숨은 탭의 단계 표시가 따라 바뀐다고 보던 것을 "보이면 맞는다"로 고쳤다(자막은 숨어도 따라간다는 확인은 그대로).
- **숨은 송출 칸의 크기(리뷰 2차)**: 자막 탭이 보이는 동안 `splitContainerOutput`은 숨어 있어 배치되지 않는다. 자막 칸 호스트의 `SizeChanged`에서, 송출 칸이 숨어 있으면 그 경계를 자막 칸과 같게 둔다(창을 키우고 줄이는 대로 분할도 화면에서처럼 비례). 기존 `FrmMain*` 파일은 고치지 않았다(`FrmMain.Captions.cs`의 `PlaceCaptionHosts`). 하네스: 라이브 탭에서 줄이고, 자막 탭에서 더 줄인 뒤 키우고, 자막 탭인 채로 닫기 → 숨은 송출 칸이 자막 칸 크기이고 분할 다섯이 그대로, 닫을 때 저장값 = 시작 전 값.
- **작은 것(2g.9, 라이브러리)**: 호스트가 예배 순서 복구를 주지 않으면 안내 글은 `RecoverableDraft`("이 예배의 저장된 초안을 복구할 수 있습니다."). 안내 줄에 `AutomationProperties.LiveSetting="Polite"`. 탭이 닫히는 중이면 복구 읽기를 기다리지 않고 마지막 초안을 바로 저장 대기열에 넣는다(본창이 바로 뒤에 저장소를 `Dispose`해도 저장된다).

**코드 리뷰 반영 (구현자, `/code-review` 여섯 가지)**

1. **자막 탭이 보일 때의 `FocusOutputArea`**: 기존 `FrmMain.Layout.cs` 335행에 한 줄 `if (FocusCaptionTabInstead()) return;`(`HighlightOutputRichTextBox` 뒤, `OutputInfo.Focus()` 앞). `FocusCaptionTabInstead`(`FrmMain.Captions.cs`): 자막 탭이 보이면 키보드를 자막 칸에(`_captionTabHost.Focus()` 뒤 `ReleaseFocus()`, 탭 표면) 두고 참. 다만 탭 자신이 고른 행을 올리는 동안(`_captionSends > 0`)과 닫는 중에는 키보드를 옮기지 않고 참(운영자가 화살표로 다음 행을 고르고 있다). 송출 칸이 보이면 거짓(예전 그대로). 탭 줄 클릭 뒤의 `FocusCaptionColumn`도 같은 함수를 쓴다. 하네스: 키보드를 예배 순서에 두고 `CopyPreviewToOutput()`(끝이 `FocusOutputArea`) → 자막 칸이 포커스, 목록은 아님(고치기 전 FAIL `tab False, list True`). 탭이 고른 행을 올린 뒤에는 키보드가 예배 순서에 남는다(PASS).
   **라이브로 간 뒤 위·아래**(코드에서 읽은 것, 하네스는 쇼를 시작하지 않으므로 실행 확인은 쇼 없이 한 키 단계까지): 듀얼 모니터의 쇼 시작(`Start_Presentation` 4703행, `GoLive`의 `FocusOutputArea(); Focus();`)은 `FocusOutputArea`로 끝나므로 자막 탭이 보이면 키보드는 자막 칸이다(본창 `Focus()`는 활성 컨트롤인 자막 칸으로 돌려준다). 단일 모니터는 쇼가 모달이라 그동안 본창 키가 없다. 자막 칸의 키는 WPF 창이 받으므로 본창의 `KeyPreview`·`KeyDown`은 보지 않는다.

   | 화살표 후킹 | 탭의 싱크 | 위·아래 (자막 칸에 키보드) | 왼쪽·오른쪽 |
   |---|---|---|---|
   | 켜짐 (`GlobalHookKey_Arrow`, 또는 Ctrl+화살표에 `GlobalHookKey_CtrlArrow`) | 상관없음 | 후킹이 KeyUp에서 송출을 한 번 넘긴다(쇼 창이 따른다). 탭은 `CaptionTabKey`가 막아 넘기지 않는다. 자막은 화면을 따라간다. | 후킹이 쓰지 않음: 아래 "꺼짐" 줄과 같다 |
   | 꺼짐 (Ctrl 후킹만 켜지고 Ctrl 없이 누른 것도 여기) | 켜짐 | 탭이 `StepOutput` → `MoveToSlide(Gf.OutputItem, …)`로 한 번 넘긴다(본창의 다음·이전과 같다, 쇼 창이 따른다). 누르고 있으면 반복하지 않는다. 덱의 악보 줄을 보이는 중이면 먼저 줄을 넘긴다. | 위·아래와 같다 |
   | 꺼짐 | 꺼짐 (기본) | 송출은 넘어가지 않는다. 글·성경: 상태 줄에 "싱크를 켜세요"(`SyncOff`). 따라가는 덱: 자막만 다음·이전 장으로(송출 화면은 그대로). | 위·아래와 같다 |
   | 글 상자에 키보드 | — | 글의 키(후킹도 `TypingInCaptions`로 쉼) | 글의 키 |

   하네스 확인(쇼 없이): 후킹 켜짐 → 탭이 넘기지 않음, 후킹 꺼짐·싱크 켜짐 → 한 번, 싱크 꺼짐 → 넘기지 않음(기존 줄). 더 할지는 설계자 판단.
2. **닫기의 단계마다 감싸기**(`FrmMain.Events.cs` `RunClosingWork`, 기존 296~341행): 예전에는 한 `try { … } catch { }`가 `Closing with …` 기록부터 임시 폴더 놓기까지를 감싸, 앞 단계가 던지면 뒤 단계(PowerPoint 끄기 포함)를 건너뛰고 아무것도 남기지 않았다. 이제 지역 함수 `Closing(what, step)`이 단계마다 감싸고 실패를 `WriteDebugLogThrottled("Closing: " + what, ex)`로 기록한다. 감싼 것: `Closing with` 기록, `RemoveHookBlackScreen`, `RemoveHookSlideUpDown`(둘 다 안에서 `Win32Exception`만 잡는다), `SaveFormStateToRegistry`(두 갈래), `Gf.ShutdownPowerpoint(MainPPT)`, `Gf.ReleaseSessionTempDirectory`. 감싸지 않은 것: `EndShowBeforeClosing`(안에서 잡고 기록한다), 세션 종료 안내 `WriteDebugLog`. 순서와 각 단계의 일은 그대로. 끝 줄은 실패가 없으면 예전과 같은 `=== FORM CLOSED SUCCESSFULLY ===`, 있으면 `=== FORM CLOSED (a closing step failed: logged above) ===`. 하네스(닫은 뒤): 이번 실행의 앱 로그에 `SUCCESSFULLY`가 있고 `Closing: `이 없다.
3. **느린 더블클릭**(`WorshipListPicks.Pressed`): 목록의 `MouseDown`에서 `Clicks >= 2`면 기다리던 클릭을 취소하고 그 놓기도 고르기가 아니다(목록이 `DoubleClick`을 두 번째 놓기 때, 앱 처리기 뒤에야 알리므로 첫 클릭의 기다림이 먼저 끝날 수 있었다). 테스트 `ASlowDoubleClickIsNoPick`(더블클릭 시간 300ms, 첫 놓기 0ms, 두 번째 누름 150ms, 그 누름을 첫 클릭의 기다림이 끝난 뒤까지 쥐었다가 550ms에 놓음; 고치기 전 `Actual: row 1`).
4. **남은 키 상태**(`WorshipListPicks.FocusLost`): 목록이 포커스를 잃으면 눌린 키 상태를 지운다(Alt+Tab처럼 놓기가 목록에 오지 않은 키). 테스트 `AKeyReleasedElsewhereLeavesNoStaleState`(고치기 전 `Actual: row 2`).
5. **탭은 미리보기를 다시 불러오지 않는다**: `ICaptionCommands.PickedInPreview`(미리보기가 예배 순서의 그 행: `Source == WorshipList`, `CurItemNo == 행 번호`, 종류+ID가 같음)를 더했고, 호스트의 `CanSendPicked`는 그것이 거짓이면 거짓(던지지도 기록하지도 않는다). `SendPickedToOutput`은 `WorshipListIndexChanged()`를 부르지 않고, 다시 확인(미리보기가 그 행, 쇼 아님, 아직 선택됨) 뒤 `CopyPreviewToOutput()`만. 보통의 흐름: `WorshipListItems`의 `MouseUp`·`KeyUp`에는 디자이너가 단 앱의 처리기(`WorshipList_MouseUp` → `WorshipListIndexChanged`, 미리보기에 불러옴)가 먼저 있고, 고르기 감시는 `Form1_Load` 끝에서 그 뒤에 붙는다. 그래서 고르기가 알려질 때 미리보기는 이미 그 행이다. 하네스: 라이브 탭에서 행을 고르고 곡 목록의 곡을 미리보기에 연 뒤 자막 탭을 보이면, 미리보기는 곡 그대로, 송출 칸도 그대로, `CanSendPicked` 거짓, 상태 줄과 앱 로그에 오류 없음. 이어 다른 행을 고르면 미리보기에서 올라간다. 남는 것(판단 필요): 같은 행을 다시 누르면 호스트가 고른 행이 바뀌지 않았다고 보아(`CaptionRow`의 같은 `Key`·`Id`는 같은 고르기, Phase 1 2e.6) 올리지 않는다. 운영자는 송출로 보내기나 다른 행을 거쳐야 한다.
6. **숨어 있는 동안의 크기 변화와 덱 썸네일**: `ShowCaptionColumn`이 송출 칸을 다시 보일 때, 숨긴 때와 `panelOutputTop` 크기가 다르고 덱 썸네일이 보이면 `DisplayOutputPowerPointThumbnails(Gf.OutputItem.CurSlide)`(그 칸의 `Resize` 처리기가 숨은 동안 건너뛴 일). 하네스: 덱이 송출 칸에 있을 때 자막 탭에서 창을 240 DIP 좁히고 라이브 탭으로 → 썸네일 폭이 지금 폭의 값(1393→1178, 452→381; 고치기 전 597 그대로 FAIL).

**회중 화면의 카메라 자막 (Phase 2b, 구현자 2026-11-29, 2.13·2h)**

- **파일**: 새 `Axicultuss\Captions\CameraCaptionWindow.cs`(규칙 `CameraCaptionRules`와 창 `CameraCaptionWindow`). 기존 파일: `FrmMain.Captions.cs`(세션 만들기 `NewCaptionSession`, 구독 셋, 따라가기 메서드, 쇼 창 사건 듣기, 끝낼 때 닫기, "카메라" 상자를 숨기던 줄 삭제), `WinFormsCaptionHost.cs`(읽기마다 `finally`에서 부르는 `Polled` 사건), `Axicultus.Win32\NativeMethods.txt`(`DwmSetWindowAttribute`, `GetWindow` 2줄: 가리기(cloak)와 쇼 창 바로 위 자리. 이 저장소의 Win32 호출은 CsWin32로 만든다), 자막 라이브러리의 `ToCameraTip` 글(한국어·영어, "Axicultus 송출 화면" → "송출 화면": Axicultuss에서도 맞게). 쇼 창·송출 로직(`FrmLaunchShow*`, `ImageTransitionControl*`, `gfDisplay.cs`, `MoveToSlide*`, `LoadItem`, `Gf.DrawText*`)과 `FrmMain.Designer.cs`는 변경 0.
- **보이는 때**(`CameraCaptionRules.Shows`): 쇼가 돌고(`Gf.ShowRunning`), 쇼 창이 떠 있고(핸들이 있고 `Visible`), 검은 화면이 아니고(`Gf.ShowLiveBlack`), 세션에 카메라 자막이 있을 때(`CaptionSession.HasAudienceText` = 내보내는 중 && "카메라" 켜짐 && 내보낸 글·그림이 있음. 라이브가 `Hidden`이면(검은 화면·지우기) 내보낸 글이 비므로 거짓, 쇼가 끝나 `Off`가 되면 세션이 자막을 내린다). 그리고 영역이 비어 있지 않을 때. 그 밖에는 숨긴다(`Hide`, 창은 남는다).
- **영역**(`CameraCaptionRules.Area`): 쇼 창의 사각형(장치 픽셀, 출력 모니터나 수동 영역에 놓인 그대로). 쇼 창이 0×0이면(`NoPowerpointPanelOverlay`, PowerPoint 쇼 위) `Gf.LS_*`(쇼 창이 보통 놓이는 회중 영역). 자리는 `SetWindowPos`로 장치 픽셀에 바로 놓는다. 앱은 `SystemAware`라 WinForms 픽셀과 이 창의 픽셀이 같고, 자막 보기의 크기 맞춤(`Fit`)은 WPF가 준 창 크기(DIP)로 한다(WPF 앱의 송출 창과 같다). 이 PC는 시스템 배율 125%: 쇼 창 2560×1440 픽셀, 자막 창 2560×1440 픽셀 = 2048×1152 DIP(하네스).
- **창**(`CameraCaptionWindow`, 2i 뒤): WPF `Window`가 아니라 `HwndSource` 하나(팝업, `UsesPerPixelOpacity`로 투명, 배경 투명). 만들 때 확장 스타일 `WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_TOPMOST`(작업 표시줄·Alt+Tab에 없음, 활성화·키보드 없음, 마우스 통과), 주인은 쇼 창(`ParentWindow`). 안에 라이브러리의 `CameraCaptionView` 하나(가운데·아래, 칸 크기가 바뀌면 `Fit`). 보이기·숨기기는 `ShowWindow`(WPF의 `Show()`도 이것)를 쓰지 않고 `SetWindowPos(SWP_SHOWWINDOW/SWP_HIDEWINDOW | SWP_NOACTIVATE | SWP_NOOWNERZORDER)`만 쓴다: 실험으로 확인한 것은 소유된 창을 `ShowWindow`로 보이면 매번(첫 번째만이 아니라) 주인이 그 위에 놓인 다른 topmost 창 위로 올라간다는 것(`ShowWindow(SW_SHOWNA)`: 다른 창 4→5, 주인 5→4), `WM_WINDOWPOSCHANGING`에서 `SWP_NOOWNERZORDER`를 더해도 막히지 않는다는 것, `SetWindowPos`로 보이면 주인이 그대로라는 것. 보일 때 자리는 쇼 창 바로 위(쇼 창 위의 창 아래, 그런 창이 없으면 topmost 맨 위)이고, 주인이 topmost가 아니면 자막도 아니다(쇼 창과 같은 층). 보이는 동안만 보기가 세션에 묶이고 보인다(숨으면 `Collapsed`, 묶임 풂: 숨은 자막은 쪽 넘김에 레이아웃 일을 하지 않는다, 쇼 중 숨김 0.2ms).
- **띄우고 숨기기**(2h.1, 2i.3): `FrmMain.Captions.cs`의 `FollowShowWithCameraCaption`을 (1) 호스트의 0.2초 읽기마다(`Polled`, 읽기가 실패한 주기에도 `finally`에서), (2) 세션의 `HasAudienceText`가 바뀔 때(F6, "카메라" 상자), (3) 쇼 창의 `VisibleChanged`(쇼 창 객체의 사건을 밖에서 듣는다; 쇼 창 객체가 바뀌면 새 객체도) 부른다. 쇼 창의 `HandleDestroyed`와 본창의 Go Live 상자(`cbGoLive`)의 `CheckedChanged`(꺼질 때)에서는 바로 숨긴다. 본창의 `GoLive(false)`(정지 단추, F12, 쇼 창이 스스로 끝났다는 알림)는 맨 처음 `cbGoLive.Checked = false`를 하고 그 뒤에 `ShowRunning = false`, `LiveShow.StopShow()`(글 지우기, PowerPoint 정리, 그 뒤 숨기기)를 하므로, 기존 코드를 고치지 않고 정리 전에 숨길 수 있다(하네스: 상자가 풀리는 순간 이미 숨어 있음). 쇼 창이 스스로 끝내는 단일 모니터의 Esc는 `FormClosingCleanup`의 `ShowRunning = false` 뒤 정리 → `Hide()`이므로 숨는 순간(`VisibleChanged`)이나 그 전의 읽기에서 숨는다. 처음 보일 때 만들고, 그 뒤로는 숨기고 보이기만 한다. 쇼 창이 바뀌면(다른 핸들) 그 창을 주인으로 다시 만든다. 주인 쇼 창이 없어지면 Windows가 자막 창도 없앤다(`HwndSource.Disposed` → `Closed`, 참조를 지움, 테스트). 본창이 닫힐 때 `EndCaptions`가 닫는다. 실패하면 기록하고 이번 실행에서는 자막 창을 더 쓰지 않는다. 쇼는 그대로 돈다.
- **쇼 창이 스스로 쇼를 끝낼 때(한계, 코드 리뷰 2)**: 단일 모니터에서 쇼 창의 Esc(그리고 `-`, F12)는 쇼 창의 `ProcessCmdKey` → `ItemKeyPressed` → `StopShowAndTellMainForm`이 바로 처리한다. `ProcessCmdKey`는 어떤 키 사건보다 먼저라 밖에서 들을 사건이 없고, 그다음 `StopShowSteps`(글 지우기 → `FormClosingCleanup`: 미디어·무대 창 닫기, `ShowRunning = false`, PowerPoint 정리(`ClearUpPowerpointWindows`) → `Hide()`) 동안에도 밖에서 들리는 사건은 쇼 창이 숨는 `VisibleChanged`뿐이다(`ShowRunning = false`는 값일 뿐이고, 정리 중 PowerPoint 호출이 메시지를 돌려 타이머가 들어오면 그때 숨는다). 그래서 이 길에서는 정리가 끝나 쇼 창이 숨는 순간에 숨는다(덱이 있는 예배 순서면 몇 초 남을 수 있다). 쇼 코드를 고치지 않았다. 듀얼 모니터의 Esc는 쇼 창이 본창에 알려(`OnMessage(10)` → `Remote_EndShow` → `GoLive(false)`) Go Live 상자에서 바로 숨는다. 쇼 창을 닫으라는 요청(작업 관리자 등)은 듀얼 모니터에서는 같은 길이고, `PostEndShowRequest`의 "본창이 끝내지 않았을 때"(듀얼 모니터가 아닌 비모달 쇼, `Start_Presentation`에는 없는 경우)만 위와 같다.
- **다시 보일 때 옛 자막이 비치지 않게**(2i.2): 투명(layered) 창은 마지막으로 내보낸 그림을 들고 있고, 숨은 창은 그리지 않는다(`SetWindowPos`로 숨겨도 같다: 아래 "고치기 전" 하네스 실행에서 다시 보인 직후 화면에 1쪽 자막이 2쪽 화면 위에 그대로 있었다). 그래서 보일 때 먼저 DWM으로 가리고(`DWMWA_CLOAK`) 보인 뒤, WPF가 새 자막으로 세 프레임을 그린 다음(`CompositionTarget.Rendering` 세 번) 가리기를 푼다. 보인 직후의 화면에는 아무 자막도 없고(하네스 `reveal-instant`: 상자 자리 671096 중 670390 픽셀이 1쪽 자막과 다름) 곧 새 자막이 뜬다(`reveal-settled`). 숨기는 것은 바로다(`SWP_HIDEWINDOW`). 보이기까지 몇 프레임(약 50ms)이 더 걸린다.
- **가리기 실패**(코드 리뷰 3): DWM 가리기·풀기 호출의 실패는 예외로 던지지 않는다. 보일 때 가리기가 실패하면 창을 보이지 않고(가리지 않고 보이면 들고 있던 옛 그림이 보인다) 숨긴 상태로 두며, 실패를 알리면 본창이 `WriteDebugLogThrottled`로 남기고(되풀이되는 동안 처음 한 번과 100번째마다 한 줄) 다음 읽기(0.2초)에 다시 해 본다. 이번 실행 동안 자막을 막지 않는다. 풀기(`Rendering` 처리기)가 실패하면 창을 숨긴다(보이지만 가려진 채로 남으면, 보이는 창의 다시 보이기는 풀지 않으므로 끝까지 가려진다). 다음 보이기가 다시 해 본다. 실패를 일으킬 길(제품 훅 없이 DWM 호출을 바꿔 끼울 길)이 없어 단위 테스트는 없고 코드로만 확인했다.
- **"카메라"의 처음 값**(2i.1, 코드 리뷰 1): `NewCaptionSession`: 세션을 만든 뒤, 자막 설정 파일에서 카메라 선택을 라이브러리의 관대한 읽기(`SettingsJson.Read`, 카메라 항목 하나)로 직접 읽어 "켜짐"이 읽혔을 때만 켜 둔다. 파일이 없거나, 잠겨 있거나, JSON이 아니거나, 카메라 항목이 없거나 잘못된 값이면(라이브러리는 그때 기본값 켜짐을 쓴다) `AudienceEnabled = false`로 끈다(라이브러리가 바로 저장한다: 읽을 수 없던 파일은 그때 새 값으로 덮인다, 잠긴 파일은 저장이 실패하고 끈 값은 메모리에만). 라이브러리의 동작과 기본값(켜짐)은 그대로(Axicultus). 첫 시작 때 `caption-style.json`이 설정 파일 폴더에 생긴다(하네스 `saved now: True`). Phase 2 빌드가 저장한 파일에는 아무도 고르지 않은 `"Camera": true`가 들어 있다: Phase 2 빌드는 배포되지 않았으므로 기록만 한다(Phase 2 빌드를 써 본 운영자는 상자를 한 번 꺼야 한다).
- **지연**: F6과 "카메라"는 바로(하네스 0ms, 보이기는 가리기를 풀 때까지 약 50ms 더). 검은 화면·지우기는 호스트의 다음 읽기까지(최대 0.2초, 하네스 30~60ms). 쇼 끝은 Go Live 상자가 풀리는 순간.
- **쇼 창이 PowerPoint 쇼 위에 있는 방식(코드에서 찾은 것)**: 쇼 창은 `TopMost`(디자이너, 듀얼 모니터 쇼 시작 때 `base.TopMost = true`). PowerPoint 항목을 돌리면 앱이 PowerPoint 쇼 창을 맨 위로 올린 뒤 쇼 창을 다시 그 위로 올린다: 본창의 `LoadItem`은 `RunPowerpointSong` 바로 뒤 `LiveShow.KeepAboveSlideShow()` → `Gf.KeepWindowTopMost(Handle)` = `SetWindowPos(HWND_TOPMOST, NOMOVE|NOSIZE|NOACTIVATE)`; 쇼 창 자신의 `LoadItem`은 `SetScreenOnTop(false)`(TopMost 끔) → `RunPowerpointSong` → `SetScreenOnTop(true)`(TopMost 켬). `NoPowerpointPanelOverlay`로 0×0이 된 쇼 창도 `Visible`이라 같은 길로 올라간다. 자막 창은 쇼 창이 주인이므로 Windows가 늘 쇼 창 바로 위에 두고, 쇼 창이 맨 위로 올라가거나 TopMost가 꺼지고 켜질 때 함께 움직인다(소유된 창은 주인보다 아래로 가지 않는다). 그래서 따로 z-순서를 고치는 코드가 없다. 하네스: 자막 창의 주인 = 쇼 창, 최상위 창 순서에서 자막 창이 쇼 창 바로 위(3 < 4), `WS_EX_TOPMOST`. PowerPoint 쇼 위에서의 실제 모양은 사람이 확인한다.
- **쇼가 돌 때 화면 모양**: 자막 상자는 회중 화면 아래쪽 88% 폭에 겹친다(WPF 앱의 송출 창과 같은 규칙). 찬양 화면의 마지막 줄 가사와 겹칠 수 있다(하네스 그림 `on-screen`: 4줄 찬양의 넷째 줄 위). 모양 규칙은 공용이라 바꾸지 않았다.
- **고치기 전·후 하네스**(2i): 가리기를 잠시 끈 빌드로 돌린 `a047p2bi-nocloak`에서 새 확인이 FAIL(다시 보인 직후 상자 자리 671096 픽셀 중 102746만 1쪽 자막과 다름 = 옛 자막이 비침, 그림 `a047p2bi-nocloak-reveal-instant-screen.png`: 2쪽 가사 위에 1쪽 자막 상자). 되돌린 뒤 `a047p2bi-show1`은 PASS.
- **사람이 확인할 것**: PowerPoint 쇼 위의 자막(쇼 창 위·`NoPowerpointPanelOverlay`의 0×0 쇼 창), 수동 영역 지정(`DualMonitorSelectAutoOption = 1`), 단일 모니터의 모달 쇼(호스트 타이머가 모달 안에서도 돌므로 자막 창이 뜬다고 읽었으나 하네스가 돌리지 못함), 쇼 창과 다른 배율의 모니터(시스템 배율과 다른 모니터에서는 Windows가 늘려 그린다), 영상 항목(미디어 창이 쇼 창 위로 올라오는 경우의 순서), 무대 모니터 창, 단일 모니터에서 회중 화면에 자막이 있는 동안 쇼 창의 Esc로 쇼를 끝낼 때(정리가 끝날 때까지 자막이 남는지).

## 5. 위험과 대응

- **예배 중 안정성**: 자막 코드의 예외가 본창을 끝내면 안 된다. 연결부의 타이머 본문과 자막 탭 만들기는 예외를 잡아 기록하고 자막만 멈춘다. 자막 탭 만들기가 실패하면 탭 줄 없이 본창은 평소대로 뜬다.
- **회중 화면의 자막 창**: 포커스를 가져가거나 쇼 창·PowerPoint 쇼 창 뒤로 숨거나, 쇼가 끝난 뒤 남으면 예배에 바로 보인다. 하네스 `captionshow` 단계가 찬양 항목으로 "보임·숨김·쇼 끝에 사라짐·포커스 그대로"를 검사하고, PowerPoint 쇼 위는 사람이 확인할 항목으로 둔다. 자막 창을 만들다 실패하면 자막만 회중 화면에 나가지 않고 쇼는 평소대로 돈다.
- **런타임 누락**: ASP.NET Core 런타임이 없는 PC에서는 앱이 뜨지 않는다. 배포 안내에 적고, 방송 PC 배포 전에 확인한다.
- **최소 폭과 분할 값**: 탭 줄과 자막 칸이 새 UI의 폭 계산과 `ChangeKeepingSplitterDistances`에 걸린다. 본창 최소 크기와 저장된 분할 값으로 다시 열었을 때의 그림을 하네스로 확인한다.
- **상태 읽기의 비용**: 200ms마다 값 비교만 하고, 글 만들기는 달라졌을 때만 한다. 긴 성경 본문(수백 페이지)에서도 송출이 끊기지 않는지 하네스로 잰다.
- **실제 데이터**: 하네스 보호 검사와 저장 위치 규칙(2.9)으로 막는다. 구현 에이전트는 실제 앱을 직접 실행하지 않는다(하네스만 쓴다).

## 6. 배포 안내 (2026-11-29)

배포는 사용자가 요청할 때만 한다. 방송 PC(SSMB-1)는 운영 중인 PC다.

**먼저 확인할 것: ASP.NET Core 런타임**
- 이 빌드부터 Axicultuss는 시작할 때 세 런타임을 요구한다: `Microsoft.NETCore.App` 11.0, `Microsoft.WindowsDesktop.App` 11.0, `Microsoft.AspNetCore.App` 11.0. 앞의 둘은 지금 빌드도 쓰고, 셋째가 새로 필요하다.
- 방송 PC에서 `dotnet --list-runtimes`를 실행해 `Microsoft.AspNetCore.App 11.`으로 시작하는 줄이 있는지 본다. 없으면 .NET 11의 "ASP.NET Core Runtime"(x64)을 설치한다("Hosting Bundle"이 아니어도 된다).
- 없는 채로 새 빌드를 실행하면 앱은 뜨지 않고 "필요한 .NET을 설치하라"는 안내 창만 뜬다. 자막을 쓰지 않아도 마찬가지다.

**늘어나는 파일** (`Axicultuss\bin\Release\net11.0-windows7.0` 기준)
- `Axicultus.Captions.dll`, `CommunityToolkit.Mvvm.dll`, `ko\Axicultus.Captions.resources.dll`.
- `ocr\` 폴더(가사 인식 도우미: `Axicultus.Ocr.exe`와 그 dll들, 약 25MB). 없으면 PPT 그림 속 가사 인식만 안 된다.
- 바뀌는 파일: `Axicultuss.exe`·`Axicultuss.dll`, `Axicultuss.runtimeconfig.json`(요구 런타임), `Axicultuss.deps.json`, `Axicultus.Core.dll`(.NET 11 대상), `Axicultus.Win32.dll`.
- 설정 폴더(`%APPDATA%\Axicultuss`)에 자막을 처음 쓸 때 `caption-style.json`이 생기고, OBS를 연결하면 `obs.json`, 직접 입력 초안이 있으면 `CaptionRecovery` 폴더가 생긴다. 기존 `settings.json`과 데이터 폴더의 형식은 바뀌지 않는다.

**배포 순서**
1. 방송 PC에서 Axicultuss를 끝낸다. 프로그램 폴더 전체를 날짜를 붙인 폴더로 복사해 둔다(되돌릴 때 쓴다).
2. 런타임을 확인한다(위).
3. Release 출력 폴더를 프로그램 폴더에 덮어쓴다. 데이터 폴더(`Admin` 등)는 지우거나 덮어쓰지 않는다(출력 폴더에 그 폴더들은 없다. 폴더를 통째로 미러 복사하지 않는다).
4. 실행해 본창이 뜨는지, 송출 칸 위에 `라이브 / 자막` 탭 줄이 보이는지 본다. 예배 순서와 송출이 평소와 같은지 본다.

**되돌리기**
- 앱을 끝내고 1에서 복사해 둔 폴더의 프로그램 파일로 덮어쓴다. 새로 생긴 `Axicultus.Captions.dll`, `CommunityToolkit.Mvvm.dll`, `ocr\`는 남아 있어도 옛 빌드는 쓰지 않는다.
- `%APPDATA%\Axicultuss`의 `caption-style.json`, `obs.json`, `CaptionRecovery`는 옛 빌드가 읽지 않으므로 그대로 두어도 된다.

**처음 쓸 때 알아 둘 것**
- 내보낼 곳 "카메라"(회중 화면의 자막)는 꺼져 있다. 켜면 쇼가 도는 동안 회중 화면 아래쪽에 자막 상자가 뜬다. 글 항목(찬양·성경)에서는 같은 글이 한 번 더 보이고 마지막 줄을 가린다.
- OBS 브라우저 소스 주소와 OBS 연결은 Axicultus와 같다(자막 서버 포트 17948). Axicultus와 Axicultuss를 같은 PC에서 동시에 켜면 포트가 겹친다.
- 자막 탭을 켜 둔 채 긴 성경 본문을 처음 넘기면 최대 0.3초쯤 걸릴 수 있다. 탭을 숨겨 두면(라이브 탭) 추가 비용이 없다.
- 사람이 확인할 것은 tasks.md의 "총괄 검증" 기록들에 모아 두었다(실제 키, 한글 입력, 실제 OBS, PowerPoint 쇼 위의 자막, 단일 모니터).
