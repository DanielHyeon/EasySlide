# a064 설계·기록: Axicultuss 키 화면이 교회 PC에서 반응이 없는 문제

## 0. 재현

### 0.1 화면 상태 (2026-12-09, 구현 담당)

- 작업 처음에는 `[System.Windows.Forms.Screen]::AllScreens`가 `WinDisc 0,0,1084,1494` 하나뿐이었다(콘솔 세션 끊김). 그동안 코드와 기록으로 기제를 보고(0.2), 판단 기록과 2.2를 테스트 먼저 고치고, 하니스를 확장해 빌드만 했다.
- 17:3x에 화면이 돌아왔다: `\\.\DISPLAY1 0,0,3440,1440 (주 모니터)`, `\\.\DISPLAY2 3440,0,2560,1440`. (a053 때와 달리 DISPLAY1이 주 모니터다.) a059 담당의 하니스가 17:26에 끝난 뒤, 앱·PowerPoint·다른 `Run-Harness.ps1`이 없을 때만 돌렸다.

### 0.2 코드와 기록으로 본 기제

1. **저장된 가사 모니터는 쇼 없이도 "다른 출력"으로 예약되었다.** `DisplayInfo.Lyrics`는 앱 시작 때와 옵션 저장 때 `MonitorLayout.ResolveLyrics`로 풀리고, `FrmMain.StartKeyScreen`은 그 값을 그대로 키 화면의 출력 영역으로 넘겼다. 그런데 가사 창은 쇼가 돌 때만 열린다(`FrmLaunchShow.OpenLyricsMonitor`: `Gf.Show.Running && DisplayInfo.Lyrics.Enabled`). 격리 사본(`%LOCALAPPDATA%\AxicultussHarness\iso.pristine\profile\settings.json`, 읽기만)은 `LyricsMonitorName = \\.\DISPLAY1`, `OutputmonitorName = \\.\DISPLAY3`(없는 모니터), `AlwaysTryDualMonitor = 0`, `AlwaysTrySecondaryLyricsMonitor = 0`이다. a053 하니스 기록 `a053v-captiontab.log`(2026-11-29)에서도 쇼 없이 출력 영역에 가사 모니터가 들어 있었다.
2. **거절된 모니터는 설정 창 목록에서 고를 수 없고, 그때 탭에는 아무 이유도 나오지 않는다.** `CaptionConsole.FillKeyMonitors`는 거절되는 모니터를 "(다른 출력 화면)" 표시와 함께 `IsEnabled = false`로 넣는다. 한 번도 고른 적이 없으면 탭의 "키 화면" 체크 상자는 꺼진 채(`IsEnabled = false`)이고 안내 줄(`KeyStatus`)은 비어 있다(`Problem`은 모니터를 고른 뒤에만 생긴다). "아무 반응이 없다"와 맞는 경로다. 이유는 목록의 흐린 표시 하나뿐이다(원인 후보 3의 한 형태).
3. **가사 모니터는 저절로 잡힐 수 있다.** `ResolveLyrics`는 저장된 이름이 "None"이 아니고 그 이름의 모니터가 후보(주 모니터, 송출과 겹치는 모니터 제외)에 없으면, `LyricsUseSecondary`(설정 `AlwaysTrySecondaryLyricsMonitor`, 기본 켬)일 때 본창 모니터가 아닌 첫 후보를 고른다. 모니터가 넷인 교회 PC에서는 ATEM 3번으로 가는 모니터가 이렇게 가사 모니터가 될 수 있다. 교회 PC의 값은 모른다.
4. 같은 종류의 예약이 하나 더 있다: 옵션의 미디어 모니터(`Gf.ListFormat.MediaOutputMonitorName`)는 미디어 창이 없어도 늘 "다른 출력"이다(a053 코드 리뷰 3에서 일부러 더함). 2.2는 가사 모니터만 말하므로 바꾸지 않았다. 이쪽이 원인이면 판단 기록의 출력 목록에 `other`로 보인다.

### 0.3 실제 창 재현 (하니스 `a064`, 고친 코드)

하니스 확장: `tools/AxicultussHarness/KeyScreenChecks.cs`의 `KeyScreenOnASpareMonitor`(`captiontab` 단계, 기존 키 화면 확인 다음). 사본의 메모리 설정만 바꿔(송출 "None", 가사 모니터 "None", `DisplayInfo.SizeLaunchDisplay()`) 모니터 하나를 비우고, 본창을 다른 모니터에 최대화한다. 키 화면 모니터는 주 모니터가 아닌 것(가사 모니터는 주 모니터가 될 수 없어 0.4에 필요). 실제 컨트롤을 자동화 피어로 쓴다: 설정 버튼 Invoke, 모니터 목록을 펼쳐(닫힌 목록의 피어에는 항목 피어가 없다) 항목 Select, 탭의 체크 상자 Toggle. 모니터를 캡처해 키 색이 아닌 화소를 센다(자막은 숨김). 체크 상자로 끄고, 그 시도 동안 앱 기록에 쓴 판단 줄이 1~8줄인지 본다. `finally`에서 스타일·자막 표시·모니터 설정·본창 자리를 되돌린다.

- 배치: 키 화면 DISPLAY2(2560×1440), 본창 DISPLAY1에 최대화, 송출·가사 "None".
- 목록 `쓰지 않음 | 1: 3440 × 1440 (주 모니터) (본창) [고를 수 없음] | 2: 2560 × 1440`. DISPLAY2를 피어로 골랐다.
- 체크 상자 켬 뒤: `enabled=True checked=True`, 안내 줄 숨김, `Problem` 빈칸. 창 `3440,0,2560,1440`(모니터 전체), 캡처 3,686,400 화소 중 키 색(`#00FF00`) 아닌 화소 0. 체크 상자로 끄면 창 없음.
- 캡처: `%LOCALAPPDATA%\AxicultussHarness\logs\a064-key-spare-screen.png`, 설정 창 `a064-key-spare-settings.png`.
- 기록 4줄(목록, off, shown, off). 예: `captions: key screen: shown; chosen \\.\DISPLAY2 on #00FF00; monitors \\.\DISPLAY1 0,0,3440,1440 primary, \\.\DISPLAY2 3440,0,2560,1440; main window 0,0,3440,1440 on \\.\DISPLAY1; outputs none`.

### 0.4 가사 모니터만 그 모니터로 (쇼 없음)

- 고친 코드(`a064`): `DisplayInfo.Lyrics`가 `\\.\DISPLAY2 3440,0,2560,1440 Enabled`로 풀렸는데도(쇼 없음) 목록에서 DISPLAY2를 고를 수 있었고, 키 화면이 모니터 전체를 덮었다(키 색 아닌 화소 0, 안내 줄 숨김). 캡처 `a064-key-lyrics-saved-screen.png`. 기록 `key screen list: … \\.\DISPLAY2 3440,0,2560,1440 free; … outputs none`.
- 바꾸기 전 규칙(`StartKeyScreen`의 한 줄만 `DisplayInfo.Lyrics`로 되돌린 임시 빌드, 실행 뒤 되돌림, 커밋 안 함, 하니스 `a064-before-fix`): 목록 `… | 2: 2560 × 1440 (다른 출력 화면) [고를 수 없음]`, 피어의 Select가 `ElementNotEnabledException`. 창 없음(캡처의 3,686,400 화소 모두 키 색 아님: 바탕 화면). 기록 `key screen list: … \\.\DISPLAY2 3440,0,2560,1440 KeyOnOtherOutput; … outputs 3440,0,2560,1440 other`, `key screen: refused KeyOnOtherOutput; …`. 이 실행에서는 앞 시도(0.3)가 이미 DISPLAY2를 골라 둔 상태라 체크 상자가 켜졌고 안내 줄에 `키 화면: 모니터 2은(는) 앱의 다른 출력 화면(무대·가사 모니터)이라 띄우지 않았습니다.`가 나왔다. 한 번도 고르지 않은 운영자라면 목록에서 고를 수 없어 체크 상자가 꺼진 채이고 안내 줄도 없다(0.2의 2). 캡처 `a064-before-fix-key-lyrics-saved-screen.png`, `a064-before-fix-key-lyrics-saved-settings.png`. 하니스 요약 FAIL 2(그 두 확인, 기대한 실패), 드라이버 종료 1, 실데이터 unchanged.

### 0.5 결론

교회 PC의 원인은 **확정하지 못했다**(교회 PC의 설정을 모른다). 이 PC에서 확인한 것: (1) Axicultuss의 키 화면 배선은 실제 창에서 동작한다(목록에서 고르고 체크 상자로 켜면 남는 모니터 전체가 키 색, 원인 후보 2는 이 PC에서는 재현되지 않음). (2) 저장된(또는 저절로 잡힌) 가사 모니터는 쇼 없이도 그 모니터를 막았고, 그 모니터는 목록에서 고를 수 없어 운영자에게는 "반응 없음"으로 보인다(후보 1과 3). 2.2로 고쳤고, 교회 PC의 다음 시험에서 원인을 가릴 수 있게 판단 기록을 더했다.
## 1. 판단 기록

- `CaptionKeyScreen`에 선택 인자 `noted`(`Action<string>`)를 더했다(기존 `failed` 옆). 두 종류의 줄을 각각 마지막에 쓴 줄과 다를 때만 쓴다. 200 ms 읽기가 같은 것을 보면 아무것도 쓰지 않는다. 기록을 쓰다 실패해도 키 화면은 계속된다.
  - 판단 줄 `key screen: <판단>; chosen <모니터|none> <on|off> <키 색>; monitors <이름 x,y,w,h [primary]>, …; main window <x,y,w,h|none> on <모니터|none>; outputs <x,y,w,h congregation|other>, …|none`. 판단은 `shown`, `refused <이유 키>`(`KeyMissing`, `KeyOnMainWindow`, `KeyOnOutput`, `KeyOnOtherOutput`), `failed: <탭에 말한 이유>`, `off`, `waiting for the displays to be read`. 꺼져 있거나 디스플레이를 기다리는 동안은 재료를 읽지 않으므로(a053의 결정: 꺼져 있으면 스타일만 본다) `key screen: off; chosen …`까지만 쓴다.
  - 목록 줄 `key screen list: <이름 x,y,w,h [primary] free|이유 키>, …; chosen …; main window …; outputs …`. 설정 창이 모니터 목록을 채울 때(창을 열 때마다) 쓴다. 0.2의 경로처럼 운영자가 모니터를 고르지 못하면 판단 줄은 `off; chosen none`뿐이라 원인이 남지 않으므로 더했다. 설정 창은 이제 `Listed()` 하나로 목록과 이유를 받는다(`Screens()`는 쓰는 곳이 없어 지웠다).
  - 본창: 줄에는 사각형과 놓인 모니터(`main window x,y,w,h on <모니터>`)를 쓰지만, 새 줄은 본창이 놓인 모니터가 바뀔 때만 쓴다(리뷰 2: 처음에는 사각형이 바뀔 때마다 썼다).
- Axicultuss: `line => WriteDebugLog("captions: " + line)`. 실행 파일 옆의 `Axicultus_Debug.log`(배포본 `C:\Axicultuss\Axicultus_Debug.log`). Axicultus: `OperationalErrorLog.Default.Write("Captions", line)`, `%LOCALAPPDATA%\Axicultus\Logs\errors-<날짜>-<pid>.log`의 `[Captions] key screen: …`.
- 테스트(먼저 썼고, 껍데기 구현에서 3개 실패를 보았다): `TheDecisionIsWrittenOnlyWhenItOrWhatItIsMadeFromChanges`(시작 때 off 한 줄, 같은 판단의 읽기 다섯 번은 0줄, 출력·본창·켬끔이 바뀔 때마다 한 줄, 줄의 형식 그대로), `AFailureAndTheWaitsAreWrittenOnce`(실패는 같은 재료 동안 한 줄, 디스플레이 기다림, 없는 모니터), `TheSettingsListIsWrittenWhenItChanges`(목록과 이유, 같으면 쓰지 않음), `ALogThatThrowsDoesNotStopTheKeyScreen`.

## 2. 고친 것

- 2.2 가사 모니터: 키 화면은 가사 모니터를 그 창이 실제로 열려 있을 때만 출력으로 센다. `FrmLyricsScreen.Placement`(만들 때의 자리), `FrmLaunchShow.LiveLyricsArea`(가사 창이 열려 있으면 그 자리, 아니면 null; `LiveMediaArea`와 같은 모양), `FrmMain.StartKeyScreen`이 `DisplayInfo.Lyrics` 대신 `LiveShow?.LiveLyricsArea`를 넘긴다. 쇼 중 가사 창이 열려 있으면 지금처럼 거절한다. 쇼가 시작되어 가사 창이 키 화면 모니터에 열리면 다음 200 ms 읽기에서 키 화면이 닫힌다(그 사이 최대 200 ms 키 화면이 가사 창 위에 있다. 미디어 창과 같은 정도).
- 테스트 `KeyScreenWiringTests.TheLyricsMonitorCountsOnlyWhileItsWindowIsOpen`: 쇼 창을 만들고(가사 창 없음: null), 가사 창을 넣으면(실제로 여는 길은 앱 설정을 읽으므로 필드에 넣음) 그 자리, 닫으면 null. 예전 뜻(풀린 가사 모니터를 창과 상관없이)으로 둔 속성에서 실패를 보고 고쳤다.
- 설정 창 목록의 표시도 같은 출력 영역을 쓰므로, 쇼가 없으면 저장된 가사 모니터를 고를 수 있다.

## 3. 확인

- 3.1 빌드(리뷰 수정 뒤 코드): Axicultuss·Axicultus 각각 Debug·Release 오류 0. 하니스 둘(`tools/AxicultussHarness`, `tools/AxicultusHarness`) 빌드 오류 0.
- 테스트(마지막 코드, 화면 둘): `Axicultuss.Tests` 643 통과/2 건너뜀/실패 0, `Axicultus.Tests` 4251 통과/22 건너뜀/실패 0. Analyzers는 건드리지 않아 돌리지 않았다.
- 화면이 끊겼을 때(WinDisc 하나)의 첫 실행에서는 `Axicultus.Tests`의 화소 테스트 32개(121건; `CaptionScorePictureTests` 23개, `OutlinedTextBlockTests`, `CameraCaptionPixelTests`, `CaptionKeyScreenTests.OnTheChosenMonitorTheWindowCoversItAllInTheKeyColour` 등)가 실패했다. 같은 32개를 바꾸기 전 코드(main)로 같은 세션에서 돌려도 110건 모두 실패해, 화면 없는 세션의 탓으로 보았다. 화면이 돌아온 뒤에는 모두 통과했다.
- 3.2 하니스 `smoke,captiontab` `a064`(마지막 코드 bb1c8326): 드라이버 종료 0, 요약 "0 FAIL", PASS 76줄, 실제 폴더·레지스트리 모두 unchanged. 기록의 FIRSTCHANCE 5줄 중 키 화면 단계의 것은 창을 닫을 때의 `Win32Exception (1400)`(a053에서 본 WPF 자동화 피어의 것, 스스로 잡힘)이다. 실행 뒤 그 실행이 띄운 `LEFTOVER POWERPNT`는 다음 실행 전에 스스로 끝났다.
- 비교 실행 `a064-before-fix`(`captiontab`, 가사 규칙 한 줄만 되돌린 임시 빌드): 요약 FAIL 2(0.4의 기대한 실패), 드라이버 종료 1, 실제 폴더·레지스트리 unchanged. 실행 뒤 코드는 커밋된 것과 같음(`git diff` 비어 있음)을 보았다.
- 3.3 커밋: 25651e0d(판단 기록), 402f8615(가사 모니터 규칙), 6bb255f2(하니스), bb1c8326(리뷰 수정), 그리고 이 기록.

## 4. 리뷰

`/code-review high`(브랜치 `main...fix/a064-key-screen-axicultuss`, 커밋 25651e0d~6bb255f2)의 지적 7가지(중요 2, 사소 5)와 처리:

1. (중요) 저장된 가사 모니터를 키 화면 모니터로 쓰면 예배 전 시험은 되지만, 쇼가 시작되어 가사 창이 그 모니터에 열리면 키 화면이 닫힌다(ATEM 키어의 소스가 예배 내내 비게 된다). 쇼 없이 연 설정 창 목록도 그 모니터를 "고를 수 있음"으로 보인다. **고치지 않음**: 과제 2.2가 정한 동작 그대로다(쇼 중 가사 창이 열리면 거절). 총괄이 정할 것: 설정 목록·안내 줄에 "쇼 중에는 가사 모니터라 거절됨"을 미리 말할지, 아니면 교회 PC에서 가사 모니터를 "None"으로 두라고 안내할지(a060이 가사 모니터를 없애면 사라지는 문제).
2. (중요) 본창 사각형이 줄에 들어 있어, 키 화면이 켜진 동안 본창을 끌면 Axicultus(WPF)는 `LocationChanged`마다(마우스 움직임마다) 한 줄을 쓴다. **고침**(bb1c8326): 줄에는 사각형과 본창이 놓인 모니터(`main window x,y,w,h on <모니터>`)를 쓰지만, 새 줄은 판단이나 본창이 놓인 모니터가 바뀔 때만 쓴다. 테스트를 먼저 바꿔 실패를 보았다(같은 모니터 안의 끌기 0줄, 다른 모니터로 옮기면 1줄).
3. (사소) Axicultus는 판단 줄을 오류 기록(`errors-*.log`)에 쓰므로 오류가 없어도 그 파일이 생긴다. **고치지 않음**: 과제가 정한 "기존 오류 기록 경로"다. 따로 정보 기록을 둘지는 총괄이 정한다.
4. (사소) 꺼져 있을 때도 200 ms마다 짧은 문자열을 하나 만든다. 비용은 무시할 만해 그대로 두고, "꺼져 있으면 아무것도 하지 않는다"던 `StartKeyScreen` 주석을 "꺼져 있으면 선택만 본다"로 고쳤다.
5. (사소) 기록 쓰기가 예외를 던지면 그 줄은 다시 쓰지 않는다. **고치지 않음**: 두 앱의 기록 함수(`WriteDebugLog`, `OperationalErrorLog.Write`)는 스스로 모든 예외를 삼켜 던지지 않는다. 던지는 기록이 오면 매 읽기마다 다시 쓰려 하는 쪽이 더 나쁘다.
6. (사소) 하니스: 모니터 목록이 비면 `screens[0]`에서 예외. **고침**: 비면 NOTE를 남기고 건너뜀.
7. (사소) 하니스: 최대화된 본창을 되돌릴 때 최대화 사각형을 보통 크기로 넣음. **고침**: 보통 상태가 아니면 `RestoreBounds`를 저장해 되돌림.

## 교회 PC의 다음 시험에서 볼 것

- 키 화면을 시험한 뒤 `C:\Axicultuss\Axicultus_Debug.log`에서 `captions: key screen`으로 시작하는 줄. `key screen list:` 줄은 설정 창을 열 때의 모니터별 판단(ATEM 모니터에 `KeyOnOtherOutput`이면 가사·미디어 모니터, `KeyOnOutput`이면 송출, `KeyOnMainWindow`이면 본창), `key screen:` 줄은 켠 뒤의 판단이다. `shown`인데 ATEM에 초록이 보이지 않으면 창이 아니라 그 모니터의 출력(Windows 디스플레이 설정, 복제·해상도) 쪽을 본다.
- 줄이 하나도 없으면 이 빌드가 아니거나 키 화면이 만들어지지 않은 것이다(`captions: start the camera captions` 같은 실패 줄을 본다).
