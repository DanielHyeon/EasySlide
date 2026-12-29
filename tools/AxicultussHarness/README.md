# Axicultuss 실행 검증 하네스

WinForms 앱 Axicultuss(`Axicultuss/`)를 **격리한 설정과 데이터 사본**으로 실행해 본창을 점검한다. 단계, 처리되지 않은 예외, 첫 예외(first-chance), 앱의 콘솔·Trace 출력, 앱 자신의 `Axicultus_Debug.log`에 이번 실행이 더한 줄을 모두 한 로그에 남긴다. WPF 앱용 하네스(`tools\AxicultusHarness`)와 같은 짜임이다.

실제 교회 데이터가 있는 PC에서 쓰도록 만들었다. 실제 설정과 데이터는 읽기만 한다. **PowerShell 7.4 이상(`pwsh`)이 필요하다.**

## 안전 규칙

### 실행을 막는 검사

`Run-Harness.ps1`은 아래 검사를 이 순서로 하고, 하나라도 걸리면 아무것도 실행하지 않는다. 이 검사를 풀거나 우회하지 않는다.

| 순서 | 조건 | 종료 코드 |
|---|---|---|
| 1 | 모니터가 2대 미만 | 10 |
| 2 | `Axicultuss`, `Axicultus`, `Easislides`, 또는 이 하네스나 WPF 하네스의 드라이버(`Axicultuss.Tests`, `Axicultus.Tests`)가 실행 중 | 11 |
| 3 | PowerPoint(`POWERPNT`)가 실행 중. 앱은 시작할 때 PowerPoint에 붙으므로, 운영자의 PowerPoint에 붙지 않게 한다 | 15 |
| 4 | 격리 사본이 없음(`iso.pristine\profile\.axicultuss-isolated` 표식 기준) | 12 |
| 5 | 드라이버 빌드 실패, 또는 빌드 뒤 출력 폴더에 앱의 `Axicultuss.exe`나 `Axicultuss.runtimeconfig*.json`이 남음 | 13 |
| 6 | 반드시 있어야 할 실제 폴더(`%APPDATA%\Axicultuss`, 실제 데이터 루트)나 시스템 폴더가 없음 | 16 |

드라이버도 본창을 만들기 **전에** 스스로 확인하고, 하나라도 어긋나면 `[ABORT]`를 남기고 종료 코드 2로 끝난다.

- 로그 파일이 하네스 `logs` 폴더 안이다(아니면 로그도 쓰지 않고 끝난다).
- 설정 파일이 `%LOCALAPPDATA%\AxicultussHarness\iso\profile` 안에 있고, `AXICULTUSS_SETTINGS_FILE`이 그 파일이며, 앱의 설정 저장소(`RegUtil.Profile`)가 실제로 그 파일로 만들어졌다.
- 설정 파일 옆에 표식 파일이 있다.
- 앱이 읽는 `config\root_directory`가 `iso\work` 안에 있고, 그 폴더와 곡 DB가 있다(없으면 앱이 작업 폴더를 묻거나 DB 설치를 묻는다).
- 설정의 어떤 문자열도 실제 데이터 루트나 실제 프로필로 풀리지 않는다. 경로는 앱처럼 풀어서 비교한다: 환경 변수(`%SystemDrive%`), `/`, `\\?\`, `..`, 8.3 짧은 이름(`C:\AXICUL~1`). `%` 변수가 든 값은 펼친 값 전체도 경로로 읽는다(`%AXI_MEDIA%` 하나만 있는 값이 `C:\Axicultuss\Media`를 가리켜도 걸린다).
- 임시 폴더(`%TEMP%`)가 하네스 폴더 안이다(`Run-Harness.ps1`이 드라이버 프로세스에만 바꾼다).
- 앱 어셈블리를 드라이버 폴더에서 읽었다. 앱은 `Axicultus_Debug.log`를 자기 어셈블리 옆에 쓰므로 이 로그는 드라이버의 `bin` 폴더에 생기고 `C:\Axicultuss`에는 생기지 않는다.

### 실행 중: 손대지 않는다

실행하는 동안 키보드와 마우스로 앱 창을 건드리지 않는다. 탐색기에서 앱 창으로 파일을 끌어 놓지 않고, UI 자동화 도구(agent-desktop, 화면 읽기 프로그램 등)를 하네스 창에 쓰지 않는다. 드라이버는 끌어 놓기를 막으려고 본창과 그 안의 모든 컨트롤의 `AllowDrop`을 끈다(만든 뒤, 뜬 뒤, 그리고 기다리는 동안 0.5초마다 다시). 끌어 놓기는 OLE로 오므로 아래의 입력 버리기에 걸리지 않고, 예배 순서에 놓으면 파일이 추가되고 PPT가 원래 자리에서 열리기 때문이다. UI 자동화는 메시지를 거치지 않고 컨트롤을 직접 누를 수 있어 막을 수 없다. 드라이버는 사용자의 키와 마우스 단추 입력(휠, 제목 줄 클릭, 작업 표시줄의 "창 닫기" 포함)을 앱 창에 전하지 않고 버린다(종류마다 한 번 `[INPUT-DROPPED]` 줄). 예: PowerPoint 목록에서 Delete를 누르면 기본값이 "예"인 확인 창 뒤에 실제 PPT 파일이 휴지통으로 간다. 버리는 것은 앱의 메시지 루프를 거치는 입력뿐이고 마우스 이동은 그대로다.

대화상자가 뜨면(앱의 `MessageBox`, 파일 대화상자 같은 Windows 대화상자, 본창을 막는 WinForms 모달 창) 드라이버는 0.1초 안에 그것을 찾아(본창을 만드는 동안에는 프로세스의 어떤 창이든 보이면 대화상자로 본다. 예: 작업 폴더를 묻는 창. 다른 창 없이 본창만 꺼진 경우는 1초 뒤) 비활성화하고(입력으로 답할 수 없게), 제목과 글을 `[MODAL]` 줄로 남긴 뒤, **답하지 않고** 프로세스를 끝낸다(종료 코드 6). 답이 주어지지 않으므로 대화상자 뒤의 동작(삭제, DB 교체 등)은 일어나지 않는다. `smoke`에서 대화상자가 뜨는 것은 실패다. 이렇게 끝나면 앱의 닫기 처리(창 위치 저장, PowerPoint 정리)는 돌지 않는다. 사본의 설정만 덜 저장되고, 숨은 PowerPoint가 남을 수 있다(아래 `LEFTOVER POWERPNT`).

### 실행 전후 비교

실행 전후로 아래를 해시해 항목마다 `unchanged:`, `REAL DATA CHANGED:`, `UNREADABLE`을 출력한다. 실행 전에 `check:` 줄로 목록과 방식을 먼저 보여 준다.

- **내용(content)**: 폴더와 파일 목록, 크기, 수정 시각, 속성, 그리고 파일마다 SHA-256. 대상: `%APPDATA%\Axicultuss`, `%APPDATA%\Axicultus`, 실제 데이터 루트의 `Admin`(설정 템플릿, DB, 예배 순서. 이 PC에서 약 74MB).
- **목록(metadata)**: 폴더와 파일 목록, 크기, 수정 시각, 속성. 대상:
  - 실제 데이터 루트의 데이터 폴더 각각과 실제 데이터 루트 전체(실행 파일 옆의 파일 포함)
  - 있는 보호 폴더 전부: `%LOCALAPPDATA%\Axicultuss`, `%LOCALAPPDATA%\Axicultus`(WPF 앱의 오류 로그, 싱잉·Kiwi·엔진 모델, a072), `C:\Axicultuss`, `C:\Axicultus`, `C:\EasiSlides`, `D:\예배자료`(이 PC에서 21GB, 3242개), `D:\OneDrive - 산소망교회`(이 PC에는 없음)
  - 사본이 가리키는 사본 밖의 실제 폴더 전부. 사본의 설정, JSON 파일(예배 순서, 찬양집), `*.esw`·`*.est`·`*.esp`·`*.esi`·`*.xml`·`*.txt`·`*.ini`에 있는 경로를 실행할 때마다 모아 맨 위 폴더(드라이브 + 첫 폴더, 사용자 프로필 아래면 그 아래 첫 폴더, 네트워크 경로면 `\\서버\공유`)로 줄인다. 웹 주소(`http://…`)는 경로로 보지 않고, `file:///C:/…`는 `C:\…`로 읽는다. 이 PC에서는 `D:\예배자료`, `D:\OneDrive - 산소망교회`, `C:\EasiSlides`, `C:\Users\Admin\Desktop`, `X:\...pptx`, `\\Mac\Home`이 나온다.
  - 맨 위 폴더가 하네스 자신(저장소, 드라이버의 `bin`에서 앱의 `Axicultus_Debug.log`가 실행마다 자란다)을 품으면 그 폴더 전체는 비교하지 않고, 대신 그 경로가 든 폴더를 비교한다. 그 폴더도 저장소와 겹치면 `not checked (it holds the harness's own files …)`로 보여 준다.
  - 비교하지 않고 `not checked (…)`로 보여 주는 것: 시스템이 관리하는 폴더(Windows, Program Files, ProgramData, 임시 폴더, `AppData\Local\Microsoft`, `AppData\Local\Temp`, `AppData\Local\Packages`, `AppData\Roaming\Microsoft`. 저절로 바뀌고 교회 데이터가 없다)와 네트워크 경로·네트워크 드라이브(닿지 않는 서버가 실행을 멈추게 할 수 있다. 이 PC의 `\\Mac\Home`). 네트워크 경로의 파일은 비교하지 않는다는 뜻이다.
- **레지스트리**: `HKCU\Software\Axicultuss`, `HKCU\Software\Axicultus`, `HKCU\Software\EasiSlides`. 앱은 레지스트리에 쓰지 않는다. 설정 파일이 없을 때만 이 키들을 읽어 설정을 옮긴다.

없는 폴더는 `MISSING`으로 나와 빈 폴더와 구별된다(없다가 생기면 바뀐 것). 읽을 수 없는 폴더나 파일이 하나라도 있으면 `UNREADABLE`이고 실패로 다룬다(종료 코드 31). `unchanged`로 보지 않는다. 실행 전에 이미 읽을 수 없으면 실행하지 않는다(31).

앱·드라이버와 PowerPoint 검사(11, 15)는 드라이버를 띄우기 직전에 한 번 더 한다(빌드, 해시, 미러가 시간이 걸리므로). 실행 뒤 `LEFTOVER POWERPNT`는 그때 없던 PowerPoint만 보여 준다. 드라이버를 띄운 뒤에는 무슨 일이 있어도(스크립트 오류, Ctrl+C 포함) 실행 뒤 비교, `LEFTOVER PROCESSES`, `LEFTOVER POWERPNT`를 출력한다. 비교 자체가 실패하면 `NOT VERIFIED`(종료 코드 32)다. 스크립트가 중단돼 드라이버가 아직 돌고 있으면 `DRIVER STILL RUNNING #<pid>`를 출력한다(끝내지 않는다).

격리 사본의 표식은 `New-IsolatedCopy.ps1`이 마지막에, 복사 전후 비교가 통과한 뒤에만 쓴다. 이전 표식은 맨 먼저 지운다. 그래서 중간에 실패한 사본에는 표식이 없고 `Run-Harness.ps1`이 거부한다(12).

**비교하지 않는 것**: PowerPoint 자신의 레지스트리와 최근 파일 기록(`HKCU\Software\Microsoft\Office`, 최근 문서 목록), 사용자 임시 폴더, 목록 방식 폴더에서 크기와 수정 시각을 그대로 둔 채 내용만 바뀐 경우. PowerPoint는 예배 순서의 PPT를 원본 그대로 읽기 전용으로 연다(그 파일이 이미 PowerPoint에 열려 있을 때만 임시 사본을 연다). 그래서 `D:\예배자료`에 Office 소유자 파일(`~$...`)이 잠깐 생기면 목록 비교에 걸린다.

`REAL DATA CHANGED`가 나오면 원인을 찾기 전에는 다시 실행하지 않는다.

### 실제 폴더가 쓰기 대상이 되지 않게 하는 방법

모든 쓰기는 `HarnessSafety.ps1`의 `Assert-HarnessTarget`을 거친다. 대상이 하네스 폴더(`%LOCALAPPDATA%\AxicultussHarness`, 앱처럼 `GetFolderPath`로 찾는다) 아래가 아니거나, 대상이나 그 위의 어느 폴더가 연결 지점(junction, symlink)이거나, 보호 폴더(`%APPDATA%\Axicultuss`, `%APPDATA%\Axicultus`, `%LOCALAPPDATA%\Axicultuss`, `%LOCALAPPDATA%\Axicultus`, `C:\Axicultuss`, `C:\Axicultus`, `C:\EasiSlides`, `D:\예배자료`, `D:\OneDrive - 산소망교회`, 설정이 가리키는 실제 데이터 루트)와 겹치면 멈춘다. 실제 경로는 복사의 원본으로만 쓴다. 격리 사본은 비어 있는 새 폴더에 복사하므로 `/MIR`·`/PURGE`가 없다. 설정은 경로를 바꾼 글만 새 파일로 쓴다(실제 루트를 가리키는 원본 그대로의 사본은 하네스 폴더에 한 번도 생기지 않는다). 지우는 것은 검사를 거친 하네스 폴더뿐이고, 그 안에 연결 지점이 하나라도 있으면 지우지 않으며, 지우기 전에 그 안의 읽기 전용 속성만 푼다. 복사는 `/XJ`로 연결 지점을 따라가지 않는다.

빌드할 때마다 `Harness.csproj`가 출력 폴더에서 참조 때문에 따라온 앱의 `Axicultuss.exe`, `Axicultuss.runtimeconfig.json`, `Axicultuss.runtimeconfig.dev.json`을 지운다. 그 파일들로는 앱이 실제 설정으로 뜨기 때문이다. 출력 폴더의 실행 파일은 드라이버(`Axicultuss.Tests.exe`)뿐이다.

## 사용법

```powershell
# 1. 격리 사본 만들기 (실제 데이터가 바뀌면 다시 실행). 앱이 돌고 있으면 거부한다.
pwsh -NoProfile -File tools\AxicultussHarness\New-IsolatedCopy.ps1

# 2. 실행 (창이 뜬다는 것을 사용자에게 먼저 알린다. 실행 중에는 손대지 않는다)
pwsh -NoProfile -File tools\AxicultussHarness\Run-Harness.ps1 -Phases smoke -Name smoke1
```

사본, 임시 폴더, 로그는 `%LOCALAPPDATA%\AxicultussHarness`에 둔다(바꿀 수 없다).

- `iso.pristine\profile\settings.json`: 실제 설정의 사본. 실제 데이터 루트로 풀리는 모든 경로(`root_directory`, `export_dir`, `import_dir`, `praiseoutput_dir`, `media_dir`, 어떤 표기든)를 `iso\work` 아래로 바꾼다. `D:\예배자료` 같은 루트 밖 경로(PowerPoint 원본 폴더, 최근 편집 목록)는 그대로 둔다. 앱은 그 파일을 읽기만 한다. 예배 순서 파일 안의 경로도 그대로다(위의 비교 대상).
- `iso.pristine\work\<폴더>`: 데이터 폴더 `Admin`, `Backgrounds`, `Documents`, `HolyBibles`, `Html`, `Images`, `InfoScreens`, `Media`, `Music`, `Powerpoint`, `User Images` 중 실제로 있는 것. 실행 파일, dll, `ko`, `runtimes`, `win-x86`은 복사하지 않는다. 이 PC에서 약 88MB(`Admin` 74MB, `HolyBibles` 10MB, 나머지 그림).
- `iso`: 실행마다 `iso.pristine`을 미러링한 것. 이전 실행의 흔적이 남지 않는다.
- `temp`: 드라이버 프로세스의 `%TEMP%`·`%TMP%`. 앱의 세션 폴더(PPT 장 그림), 외부 PPT 미리보기 캐시, PPT 임시 사본이 실제 앱과 함께 쓰는 사용자 임시 폴더 대신 여기에 생긴다. 실행마다 비운다.
- `logs\<Name>.log`: 드라이버 로그.

로그에서 먼저 볼 것: `[ABORT]`, `[MODAL]`, `[HARNESS-ERROR]`, `[UNHANDLED-UI]`, `[UNHANDLED-DOMAIN]`, `[UNOBSERVED-TASK]`, `[HANG]`, `[INPUT-DROPPED]`, `[FIRSTCHANCE]`. `[GUARD]` 줄은 드라이버가 확인한 경로, `[SMOKE]` 줄은 본창이 보여 준 것(제목, 예배 순서 이름과 항목 수, 모니터, 데이터 루트), `[APPLOG]` 줄은 앱 자신의 `Axicultus_Debug.log`에 이번 실행이 더한 줄이다. `[CONSOLE]`·`[TRACE]`는 앱 자신의 진단 출력이다.

실행 뒤 `LEFTOVER POWERPNT #<pid> started <시각>`이 나오면 이번 실행이 띄운 숨은 PowerPoint가 남은 것이다(실행 전에 PowerPoint가 없었으므로). 실행기는 드라이버가 끝난 뒤 30초까지 저절로 끝나기를 기다리고 걸린 시간을 적는다. 그래도 남으면 이 줄과 종료 코드 17이다(앱이 PowerPoint를 남기면 안 된다). 하네스는 끝내지 않는다. 확인한 뒤 작업 관리자로 끝낸다.

## 종료 코드

`Run-Harness.ps1`:

| 코드 | 뜻 |
|---|---|
| 0 | 통과 |
| 1 | 처리되지 않은 UI 예외나 하네스 자체의 오류(`[HARNESS-ERROR]`)가 로그에 있음(드라이버. 하네스 오류가 나도 본창은 닫는다) |
| 2 | 드라이버의 격리 확인이 거부함 |
| 3 | 멈춤: 120초 동안 단계가 없음(드라이버) |
| 4 | 본창이 시작하지 못함(드라이버) |
| 5 | 모르는 단계(드라이버) |
| 6 | 대화상자가 떠서 답하지 않고 끝냄(드라이버) |
| 10 | 모니터 2대 미만 |
| 11 | 앱이나 드라이버가 실행 중 |
| 12 | 격리 사본(표식)이 없음 |
| 13 | 드라이버 빌드 실패, 또는 출력 폴더에 앱의 exe나 runtimeconfig가 남음 |
| 14 | `iso.pristine` → `iso` 미러 실패 |
| 15 | PowerPoint가 실행 중 |
| 16 | 있어야 할 실제 폴더나 시스템 폴더가 없음 |
| 20 | 쓰기 대상 경로 검사가 거부함 |
| 30 | REAL DATA CHANGED |
| 31 | 실제 폴더를 읽을 수 없어 비교하지 못함(실행 전이면 실행하지 않음) |
| 32 | NOT VERIFIED: 실행 뒤 비교 자체가 실패함 |
| 40 | 드라이버가 제한 시간(`-TimeoutSeconds`, 기본 300초) 안에 끝나지 않아 끝냄 |
| 41 | 스크립트 오류(`SCRIPT ERROR:` 줄) |

`New-IsolatedCopy.ps1`: 0 준비됨, 11 앱이 실행 중, 16 시스템 폴더를 모름, 20 쓰기 대상 경로 검사 거부, 21 실제 설정 파일이 없음, 22 쓸 수 있는 `root_directory`가 없음, 23 복사 실패, 24 바꾼 설정이 아직 실제 폴더를 가리킴, 30 복사하는 동안 실제 데이터가 바뀜, 31 실제 폴더를 읽을 수 없음, 41 스크립트 오류.

## 단계

| 단계 | 내용 |
|---|---|
| `smoke` | 본창을 만들고 띄운다. 최소 5초, 그리고 시작할 때의 PowerPoint 연결(작업 스레드)이 끝날 때까지(최대 30초) 아무것도 하지 않고 기다린 뒤, 본 것을 기록하고 본창을 닫는다. 쇼 시작, PowerPoint 조작, 입력 주입, 목록 편집은 하지 않는다. 대화상자가 뜨면 실패(6) |
| `captiontab` | `smoke`의 기다림 뒤 카메라 자막 탭(a047)을 본창의 메서드와 탭의 라우티드 이벤트로 움직인다(OS 입력 없음). 시작할 때의 탭 줄, F2·F6(메뉴 항목의 `PerformClick`), 예배 순서 행 고르기(행 선택 + 목록의 `OnMouseUp`), 페이지 단계, 전역 화살표 후킹 플래그와 탭의 화살표, 영역 표시 0·1·2, 성경·글 파일, PPT 행(멈춤 시간과 겹쳐 올리기), "악보만", 같은 예배 순서 다시 읽기, 다른 예배 순서, 본창 최소 폭, 닫기. 그리고(a047 2g) 고르기가 아닌 것(오른쪽 클릭, Tab, 선택을 옮기지 않은 키, 더블클릭), 글 입력 중 후킹 판단, 긴 성경 본문에서 읽기 비용, 시작·닫기의 분할 값(저장값과 같은지), WPF 디스패처 예외(드라이버가 세어 실패로 하고, 일부러 던진 것은 앱 로그에 남고 본창이 계속 도는지), 쇼가 돌지 않았는지(단계마다, 100ms마다). 그리고(a047 코드 리뷰) 자막 탭을 보여도 미리보기를 다시 불러오지 않는지(라이브 탭에서 고른 뒤 곡을 미리보기에 열고 자막 탭), 자막 탭이 보일 때 `FocusOutputArea`의 키보드가 자막 칸으로 가는지, 숨은 동안 창을 좁힌 뒤 송출 칸 덱 썸네일이 새 폭인지, 닫기가 실패 없이 끝났는지(앱 로그). F2·F6은 메뉴 항목의 처리기를 부르는 것이다(키가 WPF 탭에서 메뉴까지 가는지는 사람이 확인). 확인마다 `[CAPTIONTAB] PASS`/`FAIL`/`NOTE` 줄, 그림은 `logs\<Name>-*.png`(본창은 `PrintWindow`, 탭의 WPF 그림은 `-wpf`, 화면에서 뜬 것은 `-screen`). FAIL이 하나라도 있으면 종료 코드 1. 자막 서버는 빈 포트(0)로 만든다(실제 17948 아님). 쇼를 띄우지 않고, 행을 두 번 누르지 않는다(두 번 누르면 송출 시작). PowerPoint 행은 원본을 읽기 전용으로 열고 장 그림을 `temp`에 만든다 a076: F2로 자막 탭을 열면 손잡이와 다음 항목 축소판 줄이 다음 항목 줄 위에 있고 작은 그림(미리보기 항목의 그림)도 보이는지, 미리보기에 곡을 둔 자막 탭에서 축소판이 다 그려지는지, 축소판 누르기·두 번 누르기가 미리보기 장만 바꾸고 송출·자막·고른 행·단계·키보드를 바꾸지 않는지(행 송출 로그 없음), 1줄·2줄 전환에 자막 탭 높이가 바뀌고 숨은 송출 칸이 탭의 크기를 따르고 다음 항목 줄이 잘리지 않는지, 남겨 둔 그림 맞추기가 라이브 탭과 닫을 때 같은 값인지도 본다(갤러리에 `FrmMain-a076-captiontab*.png`). |
| `turncost` | `smoke`의 기다림 뒤 송출 칸 한 번 넘김의 UI 스레드 시간을 잰다(a047 리뷰 2차): 앱 자신의 넘김(자막 호스트의 타이머를 잡아 두고 `MoveToSlide`와 그 뒤 큐)과 자막의 일(호스트의 한 번 읽기와 그 뒤 큐)을 따로. 상태 a(탭 숨김, 한 번도 안 열림)·b(연 뒤 숨김)·c(숨김, 자막 송출 중)·d(보임)·e(보임, 송출 중), 글 약 10쪽·사본의 가장 긴 성경 본문·덱마다 20번. `[TURNCOST]` 줄에 평균·최대와 넘김마다의 값. 숨은 상태(a, b)의 자막 일이 평균 5ms, 최대 15ms를 넘으면 FAIL. 행은 미리보기의 "송출 칸으로"와 같이 올린다. `captiontab`과 따로 돌린다(앞 상태를 바꾸므로) |
| `captionshow` | `smoke`의 기다림 뒤 **쇼를 띄워** 회중 화면의 카메라 자막 창(a047 Phase 2b)을 본다(`CaptionShowPhase.cs`). 사본 설정이 듀얼 모니터(모달이 아닌 쇼)가 아니면 `SKIPPED` 줄을 남기고 아무것도 띄우지 않는다. 쇼는 글 행만 있는 예배 순서 `여름성경`(성경 한 행)에서 앱의 `GoLive(true)`(F12·Go Live와 같은 길)로 시작한다: PowerPoint 행이 없으므로 PowerPoint 쇼가 시작되거나 미리 열리는 일이 없다. 쇼 중에는 곡 목록의 곡과 성경 패널의 본문(갈라디아서 2:11-21)을 미리보기 → "송출 칸으로"로 올린다. 확인: "카메라" 상자(저장된 자막 설정이 없으면 꺼진 채로 시작), F6 처리기로 자막 창이 뜨는지(글, 영역 = 쇼 창, 키보드 포커스·전경 창 그대로, 확장 스타일·주인·z-순서, 자막 상자 가운데의 `WindowFromPoint`가 쇼 창, 클릭은 넣지 않음), 검은 화면(F9 처리기)·지우기(F3 처리기)·"카메라" 끔에서 숨고 다시 나오는지(창의 상태와 화면 캡처 둘 다), 다시 보일 때 옛 자막이 화면에 비치지 않는지(자막을 끄고 쪽을 넘긴 뒤 켜서 바로 찍음), 처음 보일 때 쇼 창의 앞뒤 순서가 그대로인지, 쇼 중의 고르기가 송출 칸에 올라가지 않는지와 올리기 직전 확인(2g.6), 쇼 중 영역 표시 0·1·2, 쇼 중 긴 성경 본문의 쪽 넘김 비용(`TURNCOST` 줄, 자막이 꺼져 있을 때 평균 5ms·최대 15ms 넘으면 FAIL), 자막을 끈 회중 화면 캡처가 자막 창을 만들기 전의 캡처와 같은지(픽셀 비교), 쇼를 끌 때 정리 전에(Go Live 상자가 풀리는 순간) 이미 숨는지, 본창을 닫으면 창이 없어지는지. 쇼는 `finally`에서 어떤 경우에도 멈추고 마지막 줄(`END`)이 쇼가 돌지 않음을 확인한다. 실행 중 회중 화면(이 PC는 주 모니터 쪽)에 쇼가 약 40초 뜬다. 쇼 시작은 앱 동작대로 화면 보호기 설정을 바꾸고 쇼를 끄면 되돌린다. 화면 보호기가 있는 PC에서 `captionshow` 도중 드라이버가 강제로 끝나면(시간 초과, 대화상자, 멈춤) 화면 보호기 설정(메모리 안의 값)이 로그오프할 때까지 꺼진 채로 남을 수 있다. 디스플레이가 잠들어 캡처가 한 색이면 화면 캡처 확인은 `NOT CHECKED`로 적고 건너뛴다. 그림: `-screen`(회중 영역 화면 캡처, 디스플레이가 잠들면 한 색), `-wpf`(자막 창을 WPF가 그린 것). PowerPoint 쇼 위의 자막, 단일 모니터 모달 쇼, 수동 영역은 사람이 확인한다 |
| `singing` | `smoke`의 기다림 뒤 자막 탭의 "자동 넘김"(a056)을 **이 PC의 실제 녹음 장치와 스피커로** 본다(`SingingPhase.cs`). 실행 전에 환경 변수 둘을 준다: `HARNESS_SINGING_AUDIO`(찬양 녹음 파일, 읽기만 한다)와 `HARNESS_SINGING_LYRICS`(그 가사의 글 파일, 쪽 사이에 빈 줄). 가사를 사본 안에 글 파일과 예배 순서 `99.singing`으로 만들어 송출 칸에 올리고, 자막 탭에서 "자동 넘김"을 켠 뒤 녹음을 Windows 기본 출력 장치로 끝까지 튼다. 마이크가 들은 소리로 마지막 쪽까지 넘어가야 통과다. `[SINGING]` 줄: 진행률이 바뀔 때마다 녹음의 자리, 쪽, 마이크 최대 레벨, 들은 글, 그리고 `TURN` 줄. **스피커에서 소리가 난다.** 스피커 음량은 바꾸지 않으므로 실행 전에 맞춘다. 쇼를 띄우지 않는다. 녹음 시간만큼 걸리므로 `-TimeoutSeconds`를 넉넉히 준다 |
| `editwindows` | `smoke`의 기다림 뒤 찾기·노래 편집·정보 화면 편집 창과 본창이 타이머 없이 직접 호출과 이벤트로 주고받는지 본다(`EditWindowsPhase.cs`, Gf 정리 2번 묶음). 찾기 창을 두 번 열면 하나만 남는지, 찾기 결과가 OK 직후 본창에 나오는지, 예배 순서의 노래를 편집 창에서 열고 열린 창에 다른 노래를 요청하는지, 제목을 바꿔 저장하면 예배 순서 행과 목록 파일에 새 제목이 들어가고 되돌리면 돌아오는지, 다른 폴더로 저장하면 본창이 그 폴더에서 노래를 고르는지(그리고 되돌림), 정보 화면 파일을 열고 바꾸지 않고 저장하면 본창 목록이 그 파일을 고르는지. **사본의 노래 제목·폴더와 예배 순서 파일을 바꿨다가 되돌린다.** 쇼를 띄우지 않는다 |
| `showkeys` | `smoke`의 기다림 뒤 **쇼를 띄워** 다음 항목·이전 항목·"현재 항목 다시 시작"이 송출 화면에 전달되는지 본다(`ShowKeysPhase.cs`, Gf 정리 3b). 노래목록의 노래 세 곡으로 예배 순서 `99.showkeys`를 사본 안에 만들어 쓴다. 매번 송출 화면이 송출 칸과 같은 항목인지, 다시 시작하면 첫 쪽인지 본다. 사본 설정이 듀얼 모니터가 아니면 `SKIPPED`. 쇼는 어느 경우에도 단계 끝에서 끈다 |
| `gallery` | `smoke`의 기다림 뒤 앱의 창을 모두 하나씩 열어 그림을 찍고 닫는다(`GalleryPhase.cs`, a061). 본창(1600x1000 DIP로 맞춤, 자막 탭을 연 모습 포함), 자막 설정·ATEM 설정 창, 그리고 대화 상자 30여 개(탭이 있으면 탭마다). 크기를 바꿀 수 있는 창은 1200x820 DIP로 맞추고, 고정 크기 대화 상자는 제 크기 그대로 찍는다. 그림과 `manifest.txt`(파일, 창, 크기, 메모. 열지 않은 창은 `-`와 이유)는 `logs\<Name>-gallery\`에. 글이 컨트롤보다 넓으면 `[GALLERY] NOTE` 줄. 송출 창(쇼 창, 미디어 창)은 열지 않는다. 저장하지 않는다. a079: 송출 그림을 숨기고 성경·글·PPT·동영상·찬양을 송출 열에 올린 모습, 본창을 두 탭에서 패널을 펴고, 접고, 띄운 모습(보통 폭, 최소 폭), 다음 항목 줄·제목 띠·패널 탭 줄의 두 배 그림. 큰 그림이 같은 장을 송출한 그림과 같은지(항목 종류마다 첫 장과 끝 장, 나란히 놓은 그림은 `a079-same-*.png`), 1·3·끝 장을 목록·키·썸네일 줄·절 단추로 골랐을 때 큰 그림과 장 번호가 바로 따라오는지 |
| `a077kept` | 혼자 돌린다. 본창을 만들기 전에 사본의 설정에 썸네일 줄을 켠 값을 써 두고(닫을 때 저장되는 값과 같다), 시작한 본창에 줄과 손잡이가 보이고 보기 메뉴에 체크되어 있는지, 라이브 가사 칸의 높이가 저장값대로인지 본다. 끝으로 자막 탭을 연 채 자막을 멈추면(`StopCaptions`) ATEM 줄의 상태 점이 돌아오는지 본다(그 뒤 이 실행에는 자막이 없다) |
| `a079kept` | 혼자 돌린다. 본창을 만들기 전에 사본의 설정에 "송출 그림 숨김"을 써 두고(닫을 때 저장되는 값과 같다), 숨긴 채 시작하는지, 펼치면 저장된 가사 높이인지, 숨긴 채 닫으면 그 높이가 그대로 저장되는지 본다(a079) |
| `a121` | 항목 설정 패널의 오른쪽 가장자리를 **실제 마우스 포인터로**(`SendInput`) 끈다(`A121Checks.cs`): 넓히고, 다시 좁히고, 기본 폭보다 좁게 최소 폭까지. 최소 폭의 세 탭 그림, 피크, 닫은 뒤 저장된 폭. 가장자리가 포인터 아래의 창일 때만 누르고, 포인터를 처음 자리로 돌려 놓는다. 다른 창이 가리거나 사람이 마우스를 움직여 끌지 못한 단계는 `NOTE step not run`이다(PASS도 FAIL도 아니다. 마지막 줄이 그 수를 말한다). 다른 단계와 함께 돌리지 않는 것이 좋다(좁은 채로 닫는다) |
| `a121kept` | 혼자 돌린다. 최소 폭이 저장된 채 시작하고, 실제 두 번 누르기로 기본 폭으로 돌아간다 |
| `a077upgrade` | 혼자 돌린다. 업데이트 뒤 첫 시작: 사본의 설정에는 썸네일 줄 값이 없고 손으로 맞춘 라이브 가사 높이가 있다. 아무것도 하지 않고 닫아, 줄은 꺼져 있고 시작도 닫기도 분할 값을 바꾸지 않는지 본다 |
| `livecam` | `smoke`의 기다림 뒤 **쇼를 띄워** 라이브 카메라(a069, ATEM·OBS 없이 USB 웹캠)를 송출 화면에 켜고 그 위의 카메라 자막을 본다(`LiveCamPhase.cs`). `captionshow`처럼 듀얼 모니터 사본에서만, 글 행만 있는 `여름성경`에서 `GoLive(true)`로 쇼를 시작하고 `finally`에서 멈춘다. 카메라는 사본 설정(RegUtil.Profile)에 고르고 끝나면 되돌린다: 연결된 웹캠을 먼저, 없으면 첫 캡처 장치(이 PC는 OBS Virtual Camera). 확인: 기억한 카메라가 없을 때(없는 경로) 상태 줄이 알리고 다른 카메라를 열지 않으며 화면이 검은지, 켜면 경로로 연 카메라를 상태 줄이 이름으로 알리고 메뉴·버튼이 체크되는지, 카메라 창이 회중 영역을 덮고 쇼 창 아래인지, 영상 창이 영상의 비율을 지키고 가운데인지(DirectShow 영상 창 위치), 옆 막대가 검은지, 자막 상자가 카메라 영상 위에 보이는지(작업 1.2, 허용 오차를 둔 픽셀 비교, 자막 → 쇼 창 → 카메라 z-순서), 쪽 넘김과 다음 행 송출에도 같은 카메라 창이 도는지, 검은 화면이 카메라를 덮는지, 끄면 카메라를 놓고 1행을 다시 보내면 카메라 전과 같은지(픽셀), OBS 카메라 모드가 켜지면 라이브 카메라가 꺼지고 카메라를 놓는지(자막 탭의 규칙, Axicultus와 같음)와 OBS가 가진 동안 켜면 카메라를 열지 않고 상태 줄이 까닭을 말하는지(OBS가 놓으면 저절로 열리는지), 카메라가 켜진 채 쇼를 끄면 함께 꺼지는지. 실행 중 실제 웹캠(또는 가상 카메라)이 열리고 회중 화면에 쇼가 약 30초 뜬다. 영상은 움직이므로 가사가 없는지는 그림(`-livecam-on`, `-livecam-item-change`)으로 사람이 본다. 뽑기·다시 꽂기, 4:3 웹캠, 단일 모니터 모달 쇼는 사람이 확인한다 |
| `chordswitch` | `smoke`의 기다림 뒤 **쇼를 띄워** 송출 중 코드 표시를 바꿔도 보던 줄에 머무는지 본다(a071, `ChordSwitchPhase.cs`). 사본의 곡 DB(쓰는 폴더)에서 코드가 있는 곡을 먼저, 없으면 다른 곡을 120곡까지 미리보기로 열어 코드를 켠 장 수와 끈 장 수가 다르고 둘 다 4장 이상인 첫 곡을 고르고(`99.chordswitch-pick`, 잰 장 수는 로그에), 그 곡으로 예배 순서 `99.chordswitch`를 사본 안에 만들어 송출 칸에 올려 `GoLive(true)`로 쇼를 시작한 뒤 3장으로 넘기고 미리보기는 2장으로 둔다. 쇼 창의 코드 토글(N 키의 `ToggleShowNotations`)과 서식 패널의 코드 단추(목록 서식이면 `Def_Notations`, 항목 서식이면 `Ind_Notations`)를 각각 켜고 끄면서, 바꿀 때마다 장 수가 바뀌는지(쇼 키는 송출 화면, 서식 단추는 송출 화면·송출 칸·미리보기 모두), 송출 화면·송출 칸·미리보기가 바꾸기 전 처음 보이던 줄이 든 장에 있는지, 되돌리면 원래 장(3장, 2장)인지 본다. 서식 단추는 사본의 예배 순서(항목 서식이면 사본의 곡 DB)에 저장했다가 되돌린다. 사본 설정이 듀얼 모니터가 아니면 `SKIPPED`. 쇼는 어느 경우에도 단계 끝에서 끈다 |
| `liveview` | 라이브 보기(a062~a077: 항목 설정 패널, 다음 항목 줄, 썸네일 줄, 시편 119편의 속도, 송출 기준 그림). a078(`A078Checks.cs`, `[A078]` 줄): 미리보기 항목의 가사 영역을 잠깐 빼서 그리기를 일부러 실패시키고, 작은 그림이 스스로 다시 그려지는지, 늘 실패하면 세 번만 시도하고 바탕색으로 남는지(로그도 한 번), 썸네일도 세 번씩 시도하고 항목을 다시 고르면 그려지는지, 동영상에 썸네일과 작은 그림이 없는지. a079(`A079Checks.cs`, `[A079]` 줄): 열의 순서와 접고 펴는 아이콘의 자리, 송출 그림 숨기기·펼치기(단추 자리, 목록 높이, 열 번 눌러도 안 밀리는지, 창 높이를 바꿨을 때, 기다리는 맞춤, 저장할 높이, 자막 탭), **쇼를 띄워** 앞 스크린이 그대로인지와 참조 알림 단추가 알림의 시간을 따르는지(숨겼을 때, 자막 탭 아래), 다음 항목 줄이 패널 안과 라이브 아래를 오갈 때 송출 단추의 자리, 그리고 `gallery`와 같은 큰 그림 검사 |

| `editopen` | 앱을 켠 채로 서버가 글상자를 고친다(a089 3.0, `EditOpenPhase.cs`, 공용 `HarnessShared\EditOpenRun.cs`). **먼저** `New-EditedDecks.ps1`(manifest가 도구와 원본 사본을 적는다). 송출 중이 아닐 때 `EditedDecks --open`이 이번 실행의 `iso\work\editopen`에 둔 원본 사본의 "넘치면 글자 줄이기" 글상자를 서버 코드로 맞춤 다시 계산하고 그 슬라이드를 `pptx_render`로 그린다(서버의 PowerPoint는 보이지 않는 데스크톱). 그동안 보통 데스크톱의 PowerPoint 창을 20 ms마다 본다. 먼저 앱이 원본의 쇼용 사본(`iso\work\editopen-show`)을 목록 `98.editopen`으로 열어 송출 칸에 올리므로 앱은 편집 전에 PowerPoint를 쥔다(확인). 확인: 두 일 모두 "보이지 않는 데스크톱"에서, 전에 없던 PowerPoint로(앱의 것이 아님), 서버가 답할 때까지 새로 보인 PowerPoint 창 없음, 서버가 답한 때 앱의 PowerPoint의 Visible과 열린 파일이 편집 전과 같음(ROT로 읽음)이고 서버가 연 파일이 없음(`MainPPT`의 열린 파일), 앱의 PowerPoint는 같은 프로세스, 도구의 PowerPoint가 남지 않음. 서버의 PowerPoint가 아직 끝나는 동안 앱이 쇼를 시작한다(반대 방향; 듀얼 출력이 없으면 SKIPPED NOTE): 쇼가 1번 슬라이드에서 돌고, 그때 서버의 PowerPoint가 아직 있었고, 도구가 끝난 뒤에도 쇼가 돈다, 그리고 끈다. 그 뒤 고친 덱을 같은 목록 `98.editopen`의 둘째 줄로 열어 `editeddeck`처럼 고르기 → 송출 칸 → 캡션 → 쇼 → 끄기. `[EDITEDDECK] ... editopen:` 줄 |
| `editeddeck` | 서버가 고친 덱(a089 2.5, `EditedDeckPhase.cs`). **먼저** `pwsh -NoProfile -File tools\AxicultussHarness\New-EditedDecks.ps1 [-Source <덱>]`로 덱을 만든다: 서버 코드(`EditedDecks\`, 별도 프로그램)가 원본 덱(지정 없으면 사본 예배 순서의 `.pptx` 행, 읽기만, 복사본만 연다)의 사본에 `pptx_edit`(한글 `set_text`, `duplicate_slide`, `move_slide`, `delete_slide` 두 번), PowerPoint 맞춤 다시 계산(`refit`), `score_deck_create`(MuseScore)를 해 `%LOCALAPPDATA%\AxicultussHarness\editeddecks`에 덱과 `manifest.json`을 둔다(PowerPoint가 떠 있으면 15로 거절). 단계는 덱을 이번 실행의 `iso\work\editeddeck`에 복사(SHA-256 대조)해 자기 목록 `99.editeddeck`에 넣고, 덱마다 고르기 → 송출 칸(슬라이드 수, 슬라이드마다 썸네일 그림) → 캡션 탭이 읽은 글(바뀐 글이 manifest의 슬라이드에) → **쇼**(듀얼 모니터 사본만) → 슬라이드마다 다음(앱과 슬라이드 쇼가 같은 슬라이드) → 쇼 끄기(멈춤 버튼과 같은 `GoLive(false)`). 끌 때 송출 중 표시(on-air mark)도 본다(a089 리뷰 1): 슬라이드 쇼 중 표시가 있고, "쇼 꺼짐"(`Running` false) 때 표시가 아직 있으며, 표시는 앱의 PowerPoint 정리가 남은 슬라이드 쇼 없음을 알린 뒤(`Gf.Show.PowerPointShowMayBeUp` false)에만 사라진다(다른 스레드에서 1 ms마다 표시 → 상태 순으로 읽음). 세 시각을 `[ONAIR] NOTE`로 남긴다. PowerPoint 대화 상자(복구 묻기 등)가 뜨면 FAIL, 앱의 모달은 실행을 끝낸다(6). `-TimeoutSeconds 900`. `[EDITEDDECK]`, `[ONAIR] PASS`/`FAIL` 줄 |
| `slidesahead` | 예배 순서의 PPT 그림을 미리 만드는 기능(a092, `SlidesAheadPhase.cs`). `editeddeck`처럼 먼저 `New-EditedDecks.ps1`로 덱을 만든다. 덱을 이번 실행의 사본 폴더에 넣은 예배 순서 `99.slidesahead`를 열고, 아무것도 누르지 않아도 그림이 다 생기는지, PowerPoint에 열린 파일이 남지 않는지, 행을 고르면 그림을 다시 만들지 않는지 본다. 본창이 활성 창이어야 한다. 이 기능의 타이머는 다른 모든 단계에서 꺼져 있다: 사본의 예배 순서에 적힌 실제 덱을 열지 않게 하기 위해서다 |
| `a126` | 재생을 누른 때부터 첫 소리와 첫 그림까지의 시간(a126, `A126MediaStartPhase.cs`, 공용 `HarnessShared\MediaStartMeter.cs`): 미리보기 재생 단추와 송출 모니터 재생, 일시정지 뒤, 다시 재생. 줄 더블클릭과 메뉴 `미디어 재생`(제목이 같은 파일이 있는 찬양 줄의 메뉴도): 소리 파일은 앱에서 소리가 나고 다른 프로그램이 뜨지 않아야 하고, 동영상은 Windows 기본 플레이어를 실제로 띄워 보고 끝낸다(이미 떠 있으면 `NOTE step not run`). 소리가 조금 난다. `FAIL`은 소리가 1초 넘어 나거나 그림이 움직이지 않는 것(DirectShow 재생에서 가끔 검은 화면이 남는다, a126: 약 20번에 한 번), `OPEN`은 주 모니터가 아닌 화면에서 처음 1-2초 그림이 멈추는 알려진 문제다. `A126_MEDIA`에 폴더를 주면 그 폴더의 파일을 하나씩 잰다(재는 법은 WPF 하네스 README의 `a126` 줄). 이때 송출은 주 모니터가 아닌 화면으로 바꿔 재고 되돌린다. `[A126] PASS`/`FAIL`/`OPEN` 줄 |
| `licence` | 라이선스 상태마다 본창이 허용하고 막는 것(a114, `LicencePhase.cs`). 상태는 코드로 정한다(`LicenceSession.Fixed`): 서버도 상태 파일도 쓰지 않는다. 글 행만 있는 `여름성경`과 노래가 셋 이상인 노래 폴더를 쓴다. 상태별 띠와 서식 칸, 유예·잠김에서 막힌 편집(행과 목록 파일이 그대로이고 창이 뜨지 않는다), 막힌 송출(예배 순서 밖의 노래, 알림, 라이브 카메라, 카메라 자막), 유예에서 예배 순서 행의 **쇼 시작**(듀얼 모니터 사본만, 아니면 `[ONAIR] NOTE SKIPPED`)과 막힌 F7, 라이선스 창. 끝나면 `Off`로 돌린다. 막혀야 할 대화 상자가 뜨면 종료 코드 6이다. `[LICENCE] PASS`/`FAIL` 줄 |
| `a134` | 쇼 시작에서 송출 창·첫 그림·슬라이드 쇼까지 걸리는 시간(a134, `A134FirstShowPhase.cs`; 혼자 실행한다). `A134_CASE`가 경우를, `A134_DECKS`가 덱 폴더를 정한다(값은 파일 머리의 주석). `decks=1,sound=1`은 소리 줄을 더블클릭해도 송출 중인 동영상과 소리가 그대로인지(`[A126] PASS`/`FAIL`)와, 줄에서 시작한 소리가 쇼 시작·다음 항목·검은 화면·쇼 끝에서 이어지고 자기 미디어가 있는 줄에서 멈추는지(송출 모니터 재생은 a116 규칙대로인지)를 본다(a126, `A126ShowPhase.cs`; 약 2분, 소리가 조금 난다). `proof=1`은 창 없이 열린 덱의 쇼(영상·애니메이션·전환·자리·포커스)를, `stopat=<ms>`는 파일을 여는 중의 정지·재시작을 본다(a135, `A135DeckShowPhase.cs`, `[A135] PASS`/`FAIL` 줄). `decks=2,step=1`은 넘긴 슬라이드의 자동 영상과 전환이 끊기지 않는지와 넘김 시간을 본다(a136, `A136SlideStepPhase.cs`), `decks=2,step=2`는 끝없이 도는 동영상 중에 운영자 창이 멎지 않고 넘김이 모두 받아들여지는지와, 창은 대답하지만 호출을 받지 않는 PowerPoint를 "응답 없음"으로 알리는지를 본다(`A136BusyPhase.cs`; 하네스가 PowerPoint 창에 메시지를 몰아 보낸다). 둘 다 `[A136] PASS`/`FAIL` 줄, `-TimeoutSeconds 600`. `change=1,listkeys=1`은 송출 중에 다른 목록을 골라도 넘김 키가 듣는지를 본다(a137, `A137ListKeysPhase.cs`, `[A137]` 줄). `change=1,bad=1,listkeys=2`는 그때 회중 화면에 무엇이 보이는지를 화면의 색으로 본다(a137, `A137SeenPhase.cs`; 약 8분). `change=1,listkeys=3`은 고른 목록을 앱의 명령으로 편집하고 같은 것을 본다(a137, `A137EditPhase.cs`; 약 7분. `SAME` 줄은 같은 목록의 편집으로, 고치기 전 실행과 비교하는 값이다). `change=1,listkeys=4`는 비워진 목록, 복사본 목록, 송출 중인 줄 앞에 넣은 파일을 본다(같은 파일; 약 6분) |
| `onair` | 송출 표식(a089 2.9, `OnAirPhase.cs`): `smoke`의 기다림 뒤 표식(`Local\Axicultus.ShowOnAir`)이 없는지, `captionshow`의 글 행만 있는 `여름성경`으로 **쇼를 띄워** 있는지, 쇼를 끄면 없는지, 본창을 닫은 뒤 없는지. 듀얼 모니터 사본만(아니면 `SKIPPED`). `[ONAIR] PASS`/`FAIL` 줄 |
| `onairkill` | 혼자 돌린다. 쇼를 띄워 표식이 있는지 본 뒤, 화면 보호기 설정을 되돌리고 앱의 PowerPoint를 닫아(60초 안에 없어져야 한다) 드라이버 자신을 `Process.Kill`로 끝낸다. 드라이버 종료 코드는 -1이다. 실행 뒤 `pwsh -NoProfile -Command "$m=$null; if ([Threading.Mutex]::TryOpenExisting('Local\Axicultus.ShowOnAir',[ref]$m)) { $m.Dispose(); 'MARK PRESENT'; exit 1 } else { 'mark absent' }"`가 `mark absent`를 찍어야 한다 |

`Run-Harness.ps1`은 드라이버가 도는 동안 화면이 꺼지지 않게 한다(`SetThreadExecutionState`, 끝나면 되돌림).

## 드라이버

`Harness.csproj` + `Program.cs`(단계) + `Guards.cs`(경로 풀기, 입력 버리기, 대화상자 감시). 어셈블리 이름이 `Axicultuss.Tests`다. 제품의 `InternalsVisibleTo("Axicultuss.Tests")`를 쓰기 위해서이며, 같은 이름의 테스트 프로젝트와 함께 빌드할 수 없어 `Axicultus.sln`에 넣지 않았다.

앱의 `Program.Main`을 거치지 않는다. 건너뛰는 것: 같은 이름의 다른 프로세스 끝내기(`OverlapProcessKill`), 창 없는 PowerPoint 끝내기, 맨 위에 남은 PowerPoint 쇼 창 내리기, 시작 화면. 똑같이 하는 것: 코드 페이지 등록, UI 스레드 예외 모드, 설정 파일 읽기(`RegUtil.Profile.Initialize`), 메뉴 언어, DPI 모드, 글자 렌더링, 시각 스타일. 그리고 전역 키 후킹 옵션(F7~F10, 화살표)을 이 실행 동안 끈다. 하네스가 도는 동안에도 PC를 쓰기 때문이다.

본창은 시작할 때 PowerPoint에 연결한다(`Gf.InitAppData`의 작업 스레드 넷, 본창의 `MainPPT.Init`). 이것은 앱 동작이라 드라이버가 막지 않는다. 그래서 PowerPoint가 이미 돌고 있으면 실행하지 않는다(검사 3). 앱이 띄운 숨은 PowerPoint는 닫을 때 앱이 정리한다.

## 구조

| 파일 | 내용 |
|---|---|
| `HarnessSafety.ps1` | 경로 검사와 풀기, 복사, 미러, 지우기, 설정 경로 바꾸기, 사본이 가리키는 실제 폴더 찾기, 해시. 두 스크립트가 함께 쓴다 |
| `New-IsolatedCopy.ps1` | 격리 사본 만들기(앞뒤로 원본 해시 비교) |
| `Run-Harness.ps1` | 보호 검사, 해시 비교, 드라이버 실행 |
| `Harness.csproj`, `Program.cs`, `Guards.cs` | 드라이버 |
| `CaptionTabPhase.cs`, `TurnCostPhase.cs`, `CaptionShowPhase.cs` | 단계 `captiontab`, `turncost`, `captionshow` |
| `LicencePhase.cs` | 단계 `licence` |
| `LiveCamPhase.cs` | 단계 `livecam` |
| `ChordSwitchPhase.cs` | 단계 `chordswitch` |
