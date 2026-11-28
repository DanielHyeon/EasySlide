전제: a046이 끝나 있다(공용 라이브러리와 확정된 호스트 인터페이스).

## Phase 0. 기준, 영향, 하네스

- Goal: 실제 데이터를 건드리지 않고 Axicultuss를 실행해 볼 수단을 만든다. 제품 코드는 바꾸지 않는다.
- [x] 0.1 브랜치 `feat/a047-winforms-camera-captions`. `Axicultuss` Debug 빌드, `Axicultuss.Tests` 전체 결과 기록
- [x] 0.2 design 1의 사실을 지금 코드와 대조(줄 번호 갱신). a046의 호스트 인터페이스에 모자란 것이 있으면 목록으로 보고(고치는 것은 총괄이 결정)
- [x] 0.3 `tools\AxicultussHarness`: 격리 사본 스크립트, 실행 스크립트(보호 검사), 드라이버, `smoke` 단계, README
- Tests: 보호 검사가 조건마다 실행을 막는지(모니터 1대는 사람이 확인하기 어려우므로 스크립트 조건을 코드로 읽어 검토), `smoke` 실행 뒤 실제 폴더 해시 unchanged
- DoD: `smoke`가 격리 사본에서 통과하고 로그에 처리되지 않은 예외가 없다. 실행 전 사용자에게 창이 뜬다고 알렸다.
- Constraints: 보호 검사를 풀거나 우회하지 않는다. 실제 앱(`C:\Axicultuss\Axicultuss.exe`)을 실행하지 않는다. 실행 중인 Axicultuss가 있으면 멈추고 보고한다.

## Phase 1. 호스트 연결부 (상태 읽기)

- Goal: 송출 상태를 읽어 호스트 인터페이스로 내놓는다. 화면은 아직 없다.
- [x] 1.1 실패하는 테스트 먼저: `SongSettings`로 만든 항목에서 상태 묶음 만들기(쇼가 돌 때는 LiveItem, 아니면 OutputItem; 종류 맞춤; 지금 글과 페이지 목록; 검은 화면; PPT 경로와 장; `Slide[,]`를 바꾸지 않음), 달라졌을 때만 알림
- [x] 1.2 `Axicultuss.csproj`: `UseWPF`, `Microsoft.AspNetCore.App`, `Axicultus.Captions` 참조. 기존 빌드와 테스트가 그대로인지
- [x] 1.3 연결부 구현(design 2.1~2.3, 2.9, 2.11): 상태 읽기 순수 함수, 타이머, 넘기기·올리기, 곡 목록, 저장 폴더(작은 장 그림은 design 2.11의 결정으로 뺐다)
- Tests: 1.1, 저장 폴더 규칙(`AXICULTUSS_SETTINGS_FILE`이 있을 때와 없을 때), 올리기는 쇼가 돌면 하지 않음
- DoD: `Axicultuss` Debug·Release 빌드 오류 0, `Axicultuss.Tests`·`Axicultus.Tests` 전체 통과, 쇼 창·송출 로직 파일에 변경 없음(`git diff --stat`로 확인)
- Constraints: 식별자·주석 영어. DB 접근은 `SQLiteController`·`gfDatabase` 경유. 새 메서드는 알맞은 `Global\gf*.cs`나 새 파일(연결부)로.

## Phase 2. 본창의 탭과 키

- Goal: 자막 탭이 본창에 보이고 조작된다.
- [x] 2.1 `FrmMain.Captions.cs`: 탭 줄과 자막 칸 놓기, 탭 전환, 새 UI 층과 맞추기(design 2.4, 2.5, 2.8)
- [x] 2.2 출력 메뉴 항목 둘과 F2·F6, 메뉴 글(한국어·영어)(design 2.6)
- [x] 2.3 설정 창 키보드 연동, 닫을 때 끝내기, 예배 순서가 바뀌면 다시 만들기, 실패해도 본창은 뜸(design 2.7, 2.12, 5)
- [x] 2.4 OCR 도우미 복사, 옛 .ppt 안내 (내보낼 곳 "카메라"는 Phase 2b가 끝날 때까지 꺼 둔다)
- [x] 2.5 하네스 `captiontab` 단계와 그림
- [x] 2.6 자막 라이브러리: 복구 안내가 화면 맞춤에 지워지지 않게(design 2d, 2f.4), 설정 창의 주인과 위치(design 2b, 2f.5)
- [x] 2.7 키 한 번에 한 번만 넘기기(design 2f.1), 본창이 불러오는 중(design 2f.2), 하네스의 자막 서버 포트(design 2f.3), 실행 스크립트의 화면 유지(design 2d)
- [x] 2.8 Phase 1 리뷰가 남긴 하네스 확인(design 2e 끝): 로딩 중의 반쯤 읽힌 상태, 서식·영역 변경 뒤의 페이지, 영역 표시 0·1·2, PPT 행을 고를 때의 멈춤 시간과 겹쳐 올리기, 정보 화면·Word·글 파일·두 번역 성경, 예배 순서를 다시 읽는 동안의 고른 행, 예배 순서 변경 뒤 탭 다시 만들기의 이벤트 순서, 시작 직후의 송출 칸 상태, 렌더러 없는 "악보만" 모드. 쇼가 필요한 것(쇼 중 변경, 단일 모니터 모달 쇼, PowerPoint 안에서 넘긴 장)은 Phase 2b로 넘긴다
- Tests: 하네스 `captiontab`(탭 줄이 시작부터 보임, F2 전환, 고른 항목이 송출 칸에 올라가고 자막이 준비됨, F6으로 자막이 나감, 페이지 단계, 다른 예배 순서, 닫기), 본창 최소 크기와 저장된 분할 값에서의 그림, 기존 키(F3·F5·F9·F11·F12, 송출 칸의 Space·화살표)가 그대로인지
- DoD: 하네스 통과, 실제 폴더 unchanged, Debug·Release 빌드(저장소 bin), 전체 테스트 통과, `FrmMain.Designer.cs`에 변경 없음
- Constraints: 기존 클릭·더블클릭·끌어 놓기·단축키를 바꾸지 않는다.

## Phase 2b. 회중 화면의 카메라 자막

- Goal: 쇼가 도는 동안 자막이 회중 화면 아래쪽에 보인다(내보낼 곳 "카메라").
- Scope: design 2.13. 쇼 창의 그리기 코드는 바꾸지 않는다.
- [x] 2b.1 실패하는 테스트 먼저: 자막 창이 보이는 조건(쇼·송출·"카메라"·검은 화면), 영역 맞추기 계산
- [x] 2b.2 자막 창(투명, 클릭 통과, 활성화되지 않음)과 열기·닫기·영역 맞추기, 쇼 창을 만들고 끝내는 곳의 호출
- [x] 2b.3 내보낼 곳 "카메라" 선택을 Axicultuss에서 켜기
- [x] 2b.4 하네스 `captionshow` 단계: 찬양 항목으로 쇼를 잠깐 띄워 자막 창이 회중 화면 영역에 보이는지, 자막을 끄면 숨는지, 검은 화면에서 숨는지, 쇼가 끝나면 사라지는지, 본창의 키보드 포커스가 그대로인지. 그림 저장
- Tests: 2b.1, 하네스 `captionshow`, 자막을 끈 상태의 회중 화면이 변경 전과 같은지(자막 창이 숨겨져 있음)
- DoD: 하네스 통과, 실제 폴더 unchanged, 쇼 창 그리기 파일(`ImageTransitionControl*.cs`, `gfDisplay.cs`)에 변경 없음, 사람이 확인할 것에 "PowerPoint 쇼 위의 자막"과 "수동 영역 지정" 기록
- Constraints: 쇼를 띄우는 하네스 단계는 짧게 하고 끝나면 반드시 쇼를 멈춘다. PowerPoint를 띄우는 단계는 넣지 않는다.

## Phase 3. 회귀와 배포 준비

- [x] 3.1 Debug·Release 빌드, `Axicultuss.Tests`·`Axicultus.Tests` 전체, 하네스 `smoke`·`captiontab`, WPF 하네스 `captiontab`
- [x] 3.2 긴 본문(성경 여러 장)에서 상태 읽기 비용 재기(하네스 로그)
- [x] 3.3 배포 안내: 늘어나는 파일, ASP.NET Core 런타임 확인 방법, 되돌리는 방법. 방송 PC 배포는 사용자가 한다

## Phase 4. 리뷰와 기록

- [x] 4.1 묶음(Phase 0, 1, 2, 2b)마다 적대적 리뷰(구현자와 다른 에이전트) 지적 사항 처리
- [x] 4.2 묶음마다 `/code-review`
- [x] 4.3 총괄 완료 검증(그림 포함)과 "검증 결과" 기록. 사람이 확인할 것 목록: 한글 조합 입력, 실제 OBS 연결, 듀얼 모니터 쇼에서의 따라가기
- [x] 4.4 커밋·푸시, 아카이브(`openspec/changes/archive/<날짜>-a047-winforms-camera-captions`, 새 `openspec/specs/winforms-camera-captions/spec.md`)

## 검증 결과

### Phase 0 (구현자, 2026-11-28)

- 기준: `dotnet build Axicultus.sln -c Debug` 오류 0(경고 1805). `Axicultuss.Tests` 478 통과, 2 건너뜀, 실패 0.
- 하네스: `tools\AxicultussHarness` 드라이버 빌드 오류 0. 스크립트 셋은 PowerShell 파서로 구문 오류 0.
- 실행하지 않고 확인한 것: `HarnessSafety.ps1`의 함수를 임시 폴더(스크래치)에만 넣어 시험했다. 하네스 폴더 밖·하네스 폴더 자체·보호 폴더와 겹침·연결 지점(junction)을 지나는 쓰기 대상, 원본과 대상 겹침, 하네스 안의 원본, 이미 있는 대상, 연결 지점이 든 폴더 지우기·미러는 모두 종료 코드 20으로 거부됐고 연결 지점 너머의 파일은 그대로였다. 원본의 연결 지점은 복사되지 않았다(`/XJ`). 설정 경로 바꾸기는 경로 경계(`C:\Axicultuss2`는 그대로), 대소문자, 배열 값, 종류 앞 글자가 붙은 값(`PC:\...`), 한글, DWord·Binary 값 보존을 확인했다. 실제 `settings.json`은 메모리에서만 바꿔 보았다(파일 수정 시각 그대로): 바뀌는 값 5개(`root_directory`, `export_dir`, `import_dir`, `praiseoutput_dir`, `media_dir`), 남는 실제 루트 경로 0.
- 아직 확인하지 못한 것(첫 실행에서 총괄이 확인): 보호 검사 1~4의 실제 동작, `smoke` 통과와 실행 전후 해시 unchanged, 드라이버의 격리 확인, 로그 내용.

### Phase 0 리뷰 반영 (구현자, 2026-11-28)

- 결정 a: `Run-Harness.ps1`은 PowerPoint가 돌고 있으면 실행하지 않는다(15). 실행 뒤 남은 PowerPoint는 `LEFTOVER POWERPNT #pid started 시각`으로 출력만 한다.
- 결정 b: `Harness.csproj`의 빌드 뒤 단계가 출력 폴더에서 `Axicultuss.exe`, `Axicultuss.runtimeconfig.json`, `Axicultuss.runtimeconfig.dev.json`을 지운다. 빌드 뒤 확인: 출력 폴더의 실행 파일은 `Axicultuss.Tests.exe`, runtimeconfig는 드라이버 것뿐이다. `Run-Harness.ps1`도 남아 있으면 13으로 거부한다.
- B1: 비교 대상은 있는 보호 폴더 전부(`D:\OneDrive - 산소망교회` 추가)와, 사본의 설정·JSON·`*.esw` 등이 가리키는 사본 밖 폴더(실행할 때 사본에서 모아 맨 위 폴더로 줄이고 `check:` 줄로 출력). README의 "PPT는 임시 사본을 연다"는 틀린 문장을 고쳤다(원본을 읽기 전용으로 연다).
- M1: `New-IsolatedCopy.ps1`도 앱이 돌고 있으면 거부하고(11), 원본을 복사 전후로 해시해 바뀌면 30, 읽을 수 없으면 31로 끝난다.
- M2: 해시는 폴더도 포함하고 속성까지 본다. `%APPDATA%\Axicultuss`, `%APPDATA%\Axicultus`, 실제 루트의 `Admin`은 파일 내용(SHA-256)까지, 나머지는 목록 방식. 어느 방식인지 출력한다. 읽을 수 없는 것이 있으면 `UNREADABLE`이고 실패(31)다.
- M3: 드라이버가 사용자 키·마우스 단추 입력을 앱 창에 전하지 않는다(`IMessageFilter`, `[INPUT-DROPPED]`). 대화상자(`#32770` 창, 또는 본창이 1초 넘게 비활성)가 뜨면 0.1초 안에 그것을 비활성화하고 제목과 글을 `[MODAL]`로 남긴 뒤 답하지 않고 끝낸다(6).
- 작은 것 1~10: 경로를 앱처럼 풀어 비교(변수, `/`, `\\?\`, `..`, 8.3 이름). 드라이버 로그 경로 확인. 종료 코드를 나누고(40 시간 초과, 41 스크립트 오류) README에 전부 적음. `GetFolderPath` 사용과 없는 필수 폴더 거부(16). 하네스 루트의 위쪽 폴더까지 연결 지점 확인. 지우기·미러 전에 하네스 폴더 안의 읽기 전용 속성 해제. `EnableUnsafeBinaryFormatterSerialization`. 바꾼 설정만 새로 씀. 레지스트리 키 셋. README 보강.
- 실행하지 않고 확인한 것(스크래치 폴더만): 쓰기 거부 13가지(하네스 루트 위쪽의 연결 지점, 두 번 쓰기 포함)가 모두 거부됐고 연결 지점 너머 파일은 그대로였다. 해시: 새 빈 폴더, 속성만 바꾼 것, 크기와 시각을 되돌린 내용 변경(내용 방식만 잡는다. 목록 방식의 알려진 한계), 읽기 거부 폴더 → `UNREADABLE`. 경로 표기 `C:/…`, `%SystemDrive%\…`, `C:\AXICUL~1\…`(이 PC에 있는 짧은 이름), 스크래치 폴더의 짧은 이름, `\\?\`, `..`, 앞 글자가 붙은 값(`PC:/…`)이 PowerShell 함수와 드라이버의 C# 규칙(`Guards.cs`를 스크래치 콘솔 프로젝트로 컴파일해 시험) 양쪽에서 같게 풀렸다. 스크래치 사본에서 찾은 폴더: `D:\예배자료`, `D:\OneDrive - 산소망교회`, `C:\EasiSlides`, `C:\Axicultus`, 변수 경로, 다른 프로필(`C:\Users` 전체가 아니라 그 아래 폴더). 읽기 전용 파일이 든 사본 지우기·미러. 실제 폴더는 읽기만 해 보았다: 실제 설정의 경로 바꾸기(5개, 남는 실제 경로 0), 실제 `Admin`의 파일에서 찾은 폴더, 실제 폴더 해시(내용 방식 `Admin` 0.2초, `%APPDATA%\Axicultus` 2초, `D:\예배자료` 목록 0.2초, 모두 읽기 성공).
- 드라이버 빌드 오류 0, 스크립트 셋 구문 오류 0.

### Phase 0 2차 리뷰 반영 (구현자, 2026-11-28)

- N1: `New-IsolatedCopy.ps1`은 이전 표식을 맨 먼저 지우고, 새 표식은 복사 전후 비교가 통과한 뒤 마지막에 쓴다(30·31·41로 끝난 사본에는 표식이 없다).
- N2: `Run-Harness.ps1`은 드라이버를 띄운 뒤의 처리를 try/finally로 묶었다. 오류·Ctrl+C에도 비교, `LEFTOVER PROCESSES`, `LEFTOVER POWERPNT`가 나오고, 비교 자체가 실패하면 `NOT VERIFIED`(32), 드라이버가 살아 있으면 `DRIVER STILL RUNNING #pid`. 실행 전 해시가 이미 `UNREADABLE`이면 실행하지 않는다(31).
- N3: `*.esp`·`*.esi`도 읽고, 네트워크 경로(`\\서버\공유`)를 찾는다. 네트워크 경로와 네트워크 드라이브는 파일 시스템을 건드리지 않고 `not checked (network path)`로 보여 준다. 실제 `Admin`에서 `\\Mac\Home`이 새로 나왔다.
- N4: `AppData\Local\Microsoft`·`Temp`·`Packages`, `AppData\Roaming\Microsoft`는 시스템 폴더처럼 `not checked`.
- N5: 드라이버가 본창과 모든 컨트롤의 `AllowDrop`을 끈다(만든 뒤, 뜬 뒤, 기다리는 동안 0.5초마다). README에 끌어 놓기와 UI 자동화 도구 금지를 적었다.
- 작은 것: 단어 안의 드라이브 글자는 경로로 보지 않는다(`http://`는 경로 아님, `file:///C:/…`는 `C:\…`, 한 글자 종류 앞 글자 `PD:\`는 글 첫머리나 단어가 아닌 글자 뒤에서 허용). `Axicultuss.runtimeconfig*.json`이 남아도 13. `dotnet build`에만 Path를 바꾸고 되돌린다.
- 확인(스크래치만): 위 경로 경우들을 PowerShell 함수와 드라이버의 C# 규칙 양쪽에서 시험, 네트워크 경로의 맨 위 폴더와 건너뜀, 시스템 폴더 건너뜀, `.esp`·`.esi` 읽기, 이전 쓰기 거부 13가지 재시험 통과. 표식 순서는 스크립트 줄 순서로 확인(함수가 아니라 스크립트 본문이라 실행 없이는 시험할 수 없다). 드라이버 빌드 오류 0, 출력 폴더에 앱의 exe·runtimeconfig 없음.

### 첫 실행 (총괄 실행, 2026-11-28)

- `New-IsolatedCopy.ps1` 종료 0, 모든 원본 unchanged, 출력은 예상대로.
- `Run-Harness.ps1 -Phases smoke -Name smoke1` 종료 0: 드라이버 exit=0(pass), 모든 폴더와 레지스트리 키 unchanged. `LEFTOVER POWERPNT #16392 started 14:01:24`(몇 초 뒤 스스로 끝남). FIRSTCHANCE 1건(닫을 때 `NetOffice.Core.TryLoadAssembly`의 `NullReferenceException`, 알려진 무해한 것). 로그: 루트가 `iso\work` 아래, 예배 순서 '01.주일예배' 23개 항목, 시작할 때의 `SaveWorshipList`가 사본에 씀, 본창 dispose, 처리되지 않은 예외 0. 드라이버 시간 약 9초.

### `/code-review` 반영 (구현자, 2026-11-28)

- 1: 앱·드라이버와 PowerPoint 검사를 `Process.Start` 바로 앞에서 다시 한다(11, 15). 그때의 POWERPNT PID를 기록하고, 실행 뒤에는 그때 없던 것만 `LEFTOVER POWERPNT`로 보여 준다.
- 2: 사본이 가리키는 폴더의 맨 위 폴더가 저장소(드라이버의 bin)를 품으면 그 전체를 비교하지 않고, 그 경로가 든 폴더를 비교한다. 그 폴더도 저장소와 겹치면 `not checked (it holds the harness's own files …)`. 스크래치 시험: 저장소 밖 덱 폴더는 비교, 저장소 안 덱은 이유와 함께 제외, `D:\예배자료`는 그대로 비교.
- 3: smoke의 대기 단계에서 무엇이 실패해도 본창을 닫는다. 실패는 `[HARNESS-ERROR]`로 남기고 종료 코드 1. 뜬 직후의 끌어 놓기 끄기도 같은 방식.
- 4: `%` 변수가 든 값은 펼친 값 전체를 경로로 읽고(다시 쓰기는 값 전체를 바꿈), 펼친 글 안의 경로도 찾아 거부한다. PowerShell과 드라이버 양쪽. 스크래치 시험: `%AXI_MEDIA%` → `C:\Axicultuss\Media`를 찾고, 다시 쓰고, 거부함. 목록 변수 안의 8.3 경로도 거부.
- 5: 드라이버의 경로 정리에서 드라이브 루트는 `C:\`로 남는다(스크래치 C# 시험).
- 6: 멈춤 감시도 끝내기 전에 앱 로그를 하네스 로그로 옮긴다.
- 7: `Stop-Guard`는 `Write-Host`로 쓴다. 스크래치 시험: 값으로 받는 호출 안에서도 메시지가 보이고 종료 코드가 맞다.
- 8: 프로세스 검사에 WPF 하네스의 드라이버 `Axicultus.Tests`를 넣었다.
- 9: 본창을 만드는 동안(본창 창이 아직 없을 때) 프로세스의 어떤 창이든 보이면 대화상자로 보고 0.1초 안에 끝낸다. 실행 중에는 본창이 꺼지고 다른 창이 보이면 0.1초, 다른 창 없이 본창만 꺼지면 1초. 닫는 동안은 Windows 대화상자만. README의 시간을 이것과 맞췄다.
- 10: 스크립트 주석의 한글 폴더 이름을 영어 설명으로 바꿨다(코드의 문자열은 그대로).
- 드라이버 빌드 오류 0, 스크립트 구문 오류 0, 이전 스크래치 시험(쓰기 거부 13가지, 해시, 복사·미러·지우기, 경로 표기) 모두 다시 통과.

총괄 검증 — Phase 0 (2026-11-28):

- 적대적 리뷰(별도 에이전트) 두 번. 1차 판정은 "실행하지 말 것": 실행 전후 비교가 사본이 가리키는 실제 폴더(`D:\예배자료`, `C:\EasiSlides`, `C:\Axicultus`)를 보지 않음, 비교가 빈 폴더·속성·내용 변경을 놓치고 읽지 못한 폴더를 건너뜀, 격리 사본 스크립트에 실행 중인 앱 검사 없음, 실행 중 사용자 입력(Delete → 예 → 실제 PPT가 휴지통으로)이 닿을 수 있음. 모두 고쳤다. 2차 판정은 "실행해도 됨"(치명·주요 0), 사소 6건도 고쳤다(표식은 검사 통과 뒤에만, 드라이버가 뜬 뒤에는 비교가 항상 출력, 끌어 놓기 끔 등).
- `/code-review`(하네스 폴더): 10건 모두 고쳤다(실행 직전 보호 검사 다시, 하네스 자신의 출력이 든 폴더는 좁혀서 검사, 보고 중 예외에도 본창 닫기, 환경 변수만 있는 설정 값, 드라이브 루트, 멈춤 때 앱 로그, 보호 검사 글이 삼켜지던 것, WPF 하네스 드라이버 이름, 본창 만들기 중의 대화상자, 주석의 한글).
- 총괄이 스크립트 세 개를 직접 읽었다: 쓰기·삭제·미러 대상은 모두 `Assert-HarnessTarget`을 거친 하네스 폴더이고 실제 폴더는 복사 원본으로만 쓰인다.
- 총괄이 직접 실행(모니터 2대, PowerPoint 없음, 실행 전 사용자에게 알림): `New-IsolatedCopy.ps1` 두 번 모두 종료 코드 0, 실제 폴더 unchanged, 87.7MB·325개 파일 복사. `Run-Harness.ps1 -Phases smoke` 두 번(`smoke1.log`, 수정 뒤 `smoke2.log`) 모두 종료 코드 0: 드라이버 pass, 실제 폴더 20곳과 레지스트리 키 3개 unchanged, 처리되지 않은 예외 0. 로그로 사본에서 뜬 것을 확인했다(루트 `iso\work`, 예배 순서 01.주일예배 23개 항목, 시작할 때의 예배 순서 저장이 사본에 쓰임).
- 남는 것: 실행 뒤 숨은 PowerPoint 하나가 `LEFTOVER POWERPNT`로 보고되고 몇 초 뒤 스스로 끝난다(두 번 모두). 끝나기 전에 다시 실행하면 보호 검사 15가 거부한다. first-chance 1줄은 닫을 때의 `NetOffice.Core.TryLoadAssembly` NullReferenceException으로 WPF 하네스에서도 보던 것이다.
- 이 PC의 사본 설정에서 회중 화면은 주 모니터(`\\.\DISPLAY2`, 3440×1440) 쪽으로 잡힌다(설정의 모니터 이름이 이 PC의 번호와 다르다). 쇼를 띄우는 Phase 2b 하네스 단계는 이것을 감안한다.

### Phase 1 (구현자, 2026-11-28)

- 새 파일: `Axicultuss\Captions\ICaptionCommands.cs`, `CaptionOutputState.cs`, `WinFormsCaptionHost.cs`, `Axicultuss.Tests\CaptionHostAdapterTests.cs`. `Axicultuss.csproj`에 6줄(`UseWPF`, `FrameworkReference Microsoft.AspNetCore.App`, `Axicultus.Captions` 참조). 본창·쇼 창·송출 로직 파일 변경 0.
- 테스트 먼저: 코드 전 빌드는 오류 줄 25개(`Axicultus.Captions`·`Axicultus.Wpf` 이름공간 없음, `CaptionAppState`·`ICaptionCommands`·`CaptionRow`·`WinFormsCaptionHost` 없음 등)으로 실패. 코드 뒤 새 테스트 27개(Fact 14개, Theory 2개 13행) 통과.
- 빌드: 솔루션 Debug·Release 모두 오류 0, 경고 1805 → 1805(이름이 매번 바뀌는 `*_wpftmp.csproj`를 맞춘 뒤 목록이 같다. 새 경고 0). 하네스 드라이버 빌드 오류 0, 출력 폴더에 앱의 exe·runtimeconfig 없음.
- 테스트: Analyzers.Tests 20, `Axicultuss.Tests` 522 통과 / 2 건너뜀(495 + 27), `Axicultus.Tests` 3891 통과 / 22 건너뜀. 실패 0.
- 앱 출력 폴더에 늘어난 파일: `Axicultus.Captions.dll`(+pdb), `CommunityToolkit.Mvvm.dll`. `Axicultuss.runtimeconfig.json`의 프레임워크에 `Microsoft.AspNetCore.App` 11.0.0이 더해졌다(방송 PC에 ASP.NET Core 런타임 11 필요, Phase 1부터).
- 남은 것: 실제 앱에서의 동작은 Phase 2 하네스에서.

### Phase 1 리뷰 반영 (구현자, 2026-11-28, design 2e)

- 테스트 먼저: 새·고친 테스트를 넣고 API 모양만 바꾼 코드(`CaptionRow`의 키, `HasItemBeside`, `CaptionAppState`의 새 값, `StorageFolder`)로 `--no-incremental` 빌드 뒤 실행하니 46개 중 21개 실패(2e.1 다시 나눈 페이지 1, 2e.2 영역 7, 2e.3·4 실패 나누기 1, 2e.5 읽지 못한 항목 1, 2e.6 고른 행 1, 2e.7 넘기기 1, 2e.8 라이브 1, 2e.9 PPT 쇼 5, 2e.10 절 번호 1, 2e.11 저장 폴더 1, 2e.13 `Now()` 1). 고친 뒤 46개 모두 통과.
- 2e.1: 비교 값에 첫 가사 줄 객체·줄 수·`SongSequence`, 그리고 `Slide[1..전체, 1..4]`(복사해 둔 값과 견줌). 바뀐 것이 없는 읽기는 같은 묶음, 할당 0바이트(테스트로 잼).
- 2e.2: 영역 = `(기본 서식이면 Gf.ShowLyrics 아니면 Format.ShowLyrics + Gf.ShowRunning_ShowLyrics) % 3`, 비교 값.
- 2e.3·2e.4: 읽기 넷(상태, 페이지 글, 예배 순서 이름, 고른 행)과 알림(듣는 쪽마다)을 따로 감쌈. 되풀이 실패는 동작마다 한 번 기록, 그 동작이 성공하면 잊음. 던지는 듣는 쪽을 먼저 달아도 뒤의 듣는 쪽이 받음(테스트: 5주기, 알림 10·라이브 5, 기록 5줄).
- 2e.5: 글을 못 읽으면 항목 없음·라이브는 읽은 값, 앱 상태를 못 읽으면 항목 없음·라이브 `Hidden`(앞이 `Off`면 `Off`). 옛 동작을 확인하던 테스트를 바꿨다.
- 2e.6: `CaptionRow(Key, Id, Title)`, 키는 참조로. 2e.7: `ICaptionCommands.HasItemBeside(int)`. 2e.8: `Live.Current`도 부를 때 읽음. 2e.9: PPT 항목이 `NotStarted`이거나 `Started`+`RunShowLost`이면 `Hidden`, 덱 없음(design 4).
- 2e.10: `gfLyrics.cs`는 고치지 않았다. `GetSlideContents`의 코드 없는 길(가사 줄 + `SubstituteDashes`)을 연결부로 옮기고 `\u0098`을 빈칸 하나로. 찬양 글이 `GetSlideContents`와 같음을 테스트로 확인. `git diff --name-only -- Axicultuss/Forms Axicultuss/Global` 비어 있음.
- 2e.11: `RegUtil.Profile`은 경로를 내놓지 않아, 호스트를 만들 때 같은 식으로 한 번 풀어 `StorageFolder`에 둔다.
- 2e.13: `CaptionAppState.Now()`(실제 `Gf` 값, 끝에 되돌림), 환경 변수를 읽는 `CaptionStorage.Folder()`(절대·상대·없음, 끝에 되돌림), 타이머와 `Dispose`(메시지를 돌려 알림 2개, `Dispose` 뒤 0.7초 동안 0개), `DatabasePath`. 테스트 묶음은 `DisableParallelization = true`(다른 어떤 테스트와도 동시에 돌지 않음).
- 빌드: 솔루션 Debug·Release 오류 0, 경고 1805 → 1805(새 경고 0). 하네스 드라이버 오류 0(경고 1636), 출력 폴더에 앱의 exe·runtimeconfig 없음.
- 테스트: Analyzers.Tests 20, `Axicultuss.Tests` 541 통과 / 2 건너뜀(495 + 46), `Axicultus.Tests` 3891 통과 / 22 건너뜀. 실패 0.

### `/code-review` 반영 (구현자, 2026-11-28, 7건)

- 테스트 먼저: 첫 빌드는 오류 줄 6개(`JsonProfileStore.FilePath`·`DbController.OpenReadOnly`·`CaptionStorage.Folder(store)` 없음). 두 기존 파일에 더하기를 넣은 뒤 `--no-incremental` 실행: 67개 중 8개 실패 — 1(페이지 누르기: 3장짜리 송출 칸 항목에 `[5, 2]`가 보내짐), 2(본창이 불러오는 중에도 `CanSendPicked` 참), 3(넘기기 4행: 간격 항목에서 이전, 마지막 항목의 닫는 간격), 4(값을 읽기 전 실패에서 쇼 중인데 `Off`), 6(같은 원인 기록이 주기마다 4번). 고친 뒤 67개 모두 통과.
- 1: 페이지 누르기는 보이는 페이지가 송출 칸 항목의 것일 때만, 그 항목의 장 수 안에서만(`ShowsOutputItem`). 넘기기는 원래 `Gf.OutputItem`으로 판단(같은 항목에 작용), 테스트로 확인. 2: `ICaptionCommands.IsLoadingAnItem`. 3: `CanStep`이 `MoveToSlide`/`MoveToSlideOutputItem`의 갈래를 그대로 따름(`GapItemOption`을 `CaptionAppState`로), 이론 17행. 4: 쇼 중 `Hidden`, 아니면 `Off`. 5: `JsonProfileStore.FilePath`(더하기 3줄), `CaptionStorage.Folder()` = `RegUtil.Profile`의 폴더, 환경 변수 규칙 중복 없앰, 환경 변수를 바꾸던 테스트는 임시 경로 저장소 테스트로 바꿈. 6: 기록을 동작+출처(듣는 쪽, 넘기기·올리기·페이지 확인 각자의 이름)로. 7: `DbController.OpenReadOnly`(더하기 19줄), 곡 목록이 그것을 씀.
- 빌드: 솔루션 Debug·Release 오류 0, 경고 1805 → 1805(새 경고 0). 하네스 드라이버 오류 0(경고 1636), 출력 폴더에 앱의 exe·runtimeconfig 없음. `git diff --name-only -- Axicultuss/Forms Axicultuss/Global` 비어 있음. 기존 앱 파일은 `Axicultuss.csproj`와 더하기만 한 `Util\JsonProfileStore.cs`·`SQLite\SQLiteController.cs`.
- 테스트: Analyzers.Tests 20, `Axicultuss.Tests` 562 통과 / 2 건너뜀(495 + 67), `Axicultus.Tests` 3891 통과 / 22 건너뜀. 솔루션 전체 실행 두 번 모두 `Axicultus.Tests`의 `PowerPointWorkerTests.ExportOverItsTimeLimitStillKillsTheChild` 1건이 실패했다(자식 PowerShell이 2초 안에 끝나는지 보는 시간 시험, WPF 쪽, Axicultuss 코드를 쓰지 않음). 그 시험만 세 번, `Axicultus.Tests` 어셈블리만 한 번(3891 통과 / 22 건너뜀) 돌리면 모두 통과했다. 리뷰 2차 전의 전체 실행에서는 통과했다. 세 어셈블리를 함께 돌릴 때의 부하로 보이지만 확정하지 못했다(총괄 확인 필요).

총괄 검증 — Phase 1 (2026-11-28):

- 적대적 리뷰(별도 에이전트): 치명 1, 주요 6, 사소 7. 치명은 "같은 항목의 페이지가 제자리에서 다시 나뉘면 자막이 옛 페이지 글을 낸다"(실행으로 증명). 모두 처리했다(design 2e). 총괄 결정: 자막은 회중 화면이 보여 주는 영역만 따른다, 읽지 못하는 항목의 자막을 계속 내보내지 않는다, PowerPoint 쇼가 떠 있지 않으면 송출 중이 아니다, 성경 절 번호와 글 사이에 빈칸, 작은 장 그림은 주지 않는다(design 2.11).
- `/code-review`: 7건 모두 처리. 쇼 중 페이지 누르기가 다른 항목에 적용되던 것, 본창이 불러오는 중의 올리기(`IsLoadingAnItem`), 간격 화면 옵션에서의 넘기기 판단, 그 밖의 사소 4건.
- 기존 앱 코드의 변경은 추가뿐이다: `Axicultuss.csproj` 6줄(`UseWPF`, `Microsoft.AspNetCore.App`, `Axicultus.Captions` 참조), `Util\JsonProfileStore.cs` 3줄(설정 파일 경로 읽기), `SQLite\SQLiteController.cs` 19줄(읽기 전용 연결 열기). `Axicultuss\Forms`와 `Axicultuss\Global`은 변경 0.
- 총괄이 직접 돌린 결과(`--no-incremental`): Debug·Release 오류 0, 경고 1805(바꾸기 전과 같음). `dotnet test Axicultus.sln` 두 번 모두 분석기 20, `Axicultuss.Tests` 562 통과·2 건너뜀(연결부 테스트 67개), `Axicultus.Tests` 3891 통과·22 건너뜀, 실패 0. 구현자가 한 번 본 `PowerPointWorkerTests.ExportOverItsTimeLimitStillKillsTheChild` 실패는 재현되지 않았다(자식 프로세스가 2초 안에 끝나는지 보는 테스트, 이 변경의 코드와 무관). `openspec validate --all` 통과.
- Axicultuss 하네스 `smoke`(`a047p1-smoke.log`): 종료 코드 0, 실제 폴더와 레지스트리 unchanged, 처리되지 않은 예외 0. WPF와 자막 라이브러리 참조가 들어간 뒤에도 본창이 격리 사본에서 뜨고 닫힌다.
- 배포 조건(확정): `Axicultuss.runtimeconfig.json`이 `Microsoft.NETCore.App`·`Microsoft.WindowsDesktop.App`·`Microsoft.AspNetCore.App` 11.0.0을 요구한다. ASP.NET Core 런타임이 없는 PC에서는 이 빌드가 뜨지 않는다. 출력 폴더에 `Axicultus.Captions.dll`, `CommunityToolkit.Mvvm.dll`이 늘었다.
- Phase 2가 받을 것: 명령 인터페이스 `ICaptionCommands`의 8개 멤버를 `FrmMain`에 구현(design 4의 표), 리뷰어가 남긴 하네스 확인 12가지(design 2e 끝), 복구 안내 경쟁(design 2d), 전역 화살표 키 후킹에 대한 결정(design 2c).

### Phase 2 (구현자, 2026-11-28)

- 새 파일: `Axicultuss\Forms\FrmMain.Captions.cs`, `Axicultus.Tests\Shell\CaptionHostedTabTests.cs`, `tools\AxicultussHarness\CaptionTabPhase.cs`. 기존 본창 파일은 부르는 줄만: `FrmMain.cs` 1줄(`StartCaptions()`), `FrmMain.Events.cs` 1줄(`EndCaptions()`), `FrmMain.ModernUi.cs`(`outputWidth` 매개변수), `FrmMain.ModernUi.Surface.cs`(제외 목록에 `ElementHost`). `FrmMain.Designer.cs` 변경 0. 메뉴 글 `Output_CaptionToggle`(한국어·영어). `Axicultuss.csproj`에 OCR 도우미 대상.
- 라이브러리(테스트 먼저, `--no-incremental` 빌드 뒤 실행): 새 테스트 2개가 실패(`the hint went with the screen's sync`; 설정 창 주인 `Expected: 6819248 Actual: 5179294` = WPF의 숨은 주인 창). 고친 뒤 자막 테스트 433개 통과. 복구 안내는 `Status` 아래 자기 줄(`RecoveryHint`), 복구하면 사라짐. 설정 창은 WPF 창이 없으면 `PresentationSource`의 최상위 HWND(`DesktopWindows.GetRootWindow`, 더한 1줄)를 주인으로, 그 창의 사각형으로 놓는다. 기존 테스트 5곳은 `Status.Text == Recoverable` 대신 `RecoveryHint`를 본다.
- OCR 도우미: Axicultus의 `BuildOcrHelper`와 같은 `Build` 호출(같은 속성)이라 솔루션 빌드에서 도우미는 한 번만 빌드된다(Release `-v normal` 로그: `Axicultus.Ocr` 구성 11의 Rebuild 하나, 두 앱의 Build 호출은 그 결과를 씀). 복원은 `obj\project.assets.json`이 없을 때만(Axicultus는 매번 복원, 그대로). a051 리뷰의 "다른 전역 속성" 문제는 그대로이고 더 나빠지지 않았다. 하네스 드라이버의 출력 폴더에는 `ocr\`가 없다(드라이버에서는 OCR이 "없음"으로 안내).
- 하네스 `captiontab`(이번 실행 5번, 모두 실제 폴더 unchanged): 1회차 6 FAIL(이전·다음은 싱크가 꺼져 있으면 송출 칸을 넘기지 않는 라이브러리 동작을 몰랐던 확인 3, 성경 절 표기 "5:8 " 정규식, PPT 단계 수(악보 줄 단계), 같은 예배 순서 다시 읽기에서 1번 행이 송출 칸에 올라감 = 제품 결함, design 4 "고른 행"), 3회차에서 자막 칸이 빈칸인 결함(숨긴 `ElementHost`의 WPF 창이 숨은 채), 4회차에서 최소 폭에서 탭이 옆으로 스크롤되는 결함(300 → 336). 마지막 `a047p2-tab5`: 종료 0, FAIL 0.
- 빌드: 솔루션 Debug·Release `--no-incremental` 오류 0, 경고 1805(같음, 바꾼 파일의 경고 0). 테스트: Analyzers 20, `Axicultuss.Tests` 562/2, `Axicultus.Tests` 3893/22(+2). 실패 0.
- Phase 2b로 넘김: 쇼 중 고르기·서식·영역 변경, 검은 화면(F9)·지우기(F3)에서의 자막, 단일 모니터 모달 쇼에서 타이머, PowerPoint 쇼 안에서 넘긴 장의 지연, 쇼 중 F6, 내보낼 곳 "카메라".
- 사람이 확인할 것: 자막 칸·설정 창의 한글 조합 입력, 실제 키(F2·F6·F9가 자막 칸에 포커스가 있을 때 본창 메뉴로 가는지, Space·화살표, 전역 화살표 후킹이 켜진 실제 설정에서 키 한 번에 한 장), 실제 OBS, 탭 줄을 마우스로 누른 뒤 키보드 위치.
### Phase 2 리뷰 반영 (구현자, 2026-11-28, design 2g)

- 먼저 실패한 것: 라이브러리 새 테스트 5개(복구 안내가 화면 맞춤에 남음 — 문구 키 `RecoverableDraft` 없음 `[CaptionConsole.RecoverableDraft]`, 닫는 중 저장 `Expected "닫기 직전 초안"`, 넓고 낮은 칸 `the tab scrolls by 496 (preview 880 high)`, 조금 낮춘 칸 `scrolls by 40`). Axicultuss 쪽 새 테스트(디스패처 잡기, 글 입력 판단, 고르기, 후킹 라우터)는 고치기 전에는 대상이 없어 빌드 오류였다. 하네스: 시작할 때 분할 746 → 718(첫 실행), 닫을 때 746 → 731.
- 2g.1 디스패처 예외: `CatchCaptionExceptions`(시작 첫 줄, 풀기는 본창 `Disposed`). 테스트: 큐에 넣은 일·타이머 틱의 예외가 기록되고 처리됨, 푼 뒤에는 밖으로 나감. 하네스: 드라이버가 디스패처 예외를 세어 실패로 하고, 일부러 던진 예외가 앱 로그에 남고 본창이 계속 도는지 본다(PASS).
- 2g.2 분할: 탭 줄을 재어 높이를 바로 정하고(`AutoSize` 대신) 그 전후로 `splitContainerOutput` 거리를 지킨다. 하네스: 시작 때 저장값 그대로(5개), 닫을 때 저장값 = 시작 전 값(5개). 하네스 자신의 최소 크기 시험 뒤에는 거리를 되돌린다(앱 비례 축소 때문, 기록됨).
- 2g.3 글 입력 중 후킹: `GlobalShortcutRouter.TypingInCaptions` + `FrmMain.IsCaptionTextInput`. 테스트: 판단 함수(탭·설정 창 안의 글·암호 상자만 참), 라우터(글 입력 중 위·아래·Space·Enter·Esc·S·M은 안 보냄, F9는 보냄; 아니면 모두 보냄). 하네스: 실제 포커스로 판단(표면 거짓, 직접 입력 칸 참, 다시 표면 거짓).
- 2g.4·5 고르기: `WorshipListPicks`. 테스트 1개(오른쪽 클릭, 왼쪽 클릭의 기다림, 더블클릭, 밖에서 눌린 키, 움직이지 않은 키, 반복 키, Delete, 클릭 뒤 키). 하네스: 시작 뒤 F2 처리기만으로 송출 칸이 비어 있음, 오른쪽 클릭·Tab·움직이지 않은 키·더블클릭(감시의 처리기를 직접 부름, 앱의 더블클릭 처리기는 송출을 시작하므로 부르지 않음)은 고르기가 아님, 움직인 키는 고르기.
- 2g.6 올리기 직전 확인, 2g.7 실패 시 전부 치우기: 코드로만 확인(본창에서 실패를 일으킬 길이 없다).
- 2g.8 미리보기 높이, 2g.9 작은 것: 라이브러리 테스트 통과, WPF 앱의 기존 미리보기 크기 테스트도 통과. 하네스 그림에서 미리보기가 칸 안에 들어오고 모양·내보낼 곳 줄이 보이며 스크롤이 없다(덱 따라가기에서 스크롤 막대 없음 확인).
- 하네스 2g.10: F2·F6 줄은 "메뉴 항목의 처리기를 부름"으로, F2가 송출 칸을 바꾸면 실패, 쇼는 단계마다와 100ms마다, 긴 성경 본문 비용(갈라디아서 2:11-21, 11쪽: 바뀐 것 없는 읽기 평균 0.04ms, 모든 쪽을 새로 만드는 읽기 0.06ms; 쪽을 넘긴 뒤의 한 틱은 자막 탭 자신의 일까지 평균 약 160ms 최대 약 440ms — 라이브러리 쪽 UI 일, 아래 남은 것), 디스패처 예외 수, 고르기 아닌 것들. 자기 자신과 비교하던 화살표 플래그 줄은 실제 포커스로 판단 함수를 보는 확인으로 바꿨다.
- 하네스 실행: `a047p2r-tab1`(6 FAIL: 분할, 고르기 아닌 것 확인 셋이 잘못 쓰임 — 오른쪽 클릭은 선택을 더해 앞의 고른 행이 그대로 남는다, 성경 비용이 탭의 일까지 잼, 덱 단계 확인이 너무 이름), `tab2`(2 FAIL: 덱 확인이 앞 탭의 뷰 모델을 봄, 숨은 송출 칸에 분할을 되돌림), `tab3` 0 FAIL, `final` 0 FAIL, `final2`(덱에서 스크롤 막대 없음 확인 추가) 0 FAIL. 모두 실제 폴더·레지스트리 unchanged. 실행 중 사용자의 마우스 휠 하나가 버려졌다(`[INPUT-DROPPED]`, 앱에 닿지 않음).
- 남은 것: 넓은 칸에서 쪽을 넘길 때 자막 탭(라이브러리)의 UI 일이 평균 약 160ms(최대 약 440ms) 걸린다. 송출은 끊기지 않지만 본창이 그만큼 멈춘다(원인은 아직 모름). 라이브 탭에서 창을 줄이고 자막 탭으로 바꾼 뒤 키우고 닫으면 송출 칸 분할이 줄어든 값으로 저장될 수 있다(design 4).
### 쪽 넘김 비용과 숨은 송출 칸 (구현자, 2026-11-29, 리뷰 2차)

- 측정: 하네스 `turncost`(새 단계). 한 넘김의 UI 스레드 시간을 앱 자신의 넘김과 자막의 일로 나눔, 상태 a~e × 글(사도신경 10쪽)·성경(갈라디아서 2:11-21, 11쪽)·덱(18장), 상태마다 20번. 표(평균/최대 ms, 자막의 일):

| 항목 | 앱 자신의 넘김 | a 숨김·안 열림 | b 연 뒤 숨김 | c 숨김·송출 중 | d 보임 | e 보임·송출 중 |
|---|---|---|---|---|---|---|
| 글, 고치기 전 | 35.6/59.9 | 50.3/100.5 | 54.5/107.8 | 24.6/45.4 | 51.6/101.7 | 24.1/40.3 |
| 글, 고친 뒤 | 36.1/49.4 | 0.2/0.2 | 0.2/0.2 | 0.2/0.2 | 19.1/46.2 | 16.9/40.5 |
| 성경, 고치기 전 | 35.7/49.0 | 160.0/436.5 | 176.4/471.1 | 76.2/257.8 | 172.1/468.6 | 74.0/256.2 |
| 성경, 고친 뒤 | 35.3/49.8 | 0.2/0.2 | 0.2/0.2 | 0.2/0.2 | 58.7/260.3 | 55.8/249.4 |
| 덱, 고치기 전 | 100.5/142.2 | 3.2/4.7 | 3.9/8.1 | 3.6/5.5 | 7.6/18.6 | 6.8/18.1 |
| 덱, 고친 뒤 | 100.7/142.7 | 2.6/4.3 | 3.3/8.0 | 3.2/5.5 | 8.0/18.5 | 5.6/18.0 |

- 원인(하네스 스톱워치): 보류 미리보기의 실제 보기에서 긴 성경 쪽의 글 맞춤 한 번 150~210ms, 한 변화에 두 번(묶인 값마다). 단계 목록 0.1ms. 앱 자신의 넘김은 바뀌지 않았다(기준선).
- 고친 것(라이브러리, design 4): 숨은 탭은 화면 일을 하지 않음, 보기가 맞춘 결과를 기억, `CaptionFit` 반으로 나눠 찾기. 하네스 FAIL 기준: 숨은 상태(a, b)의 자막 일 평균 5ms·최대 15ms.
- 먼저 실패한 테스트: `AHiddenTabDoesNoVisualWorkOnAChangeAndCatchesUpWhenShown`(`Assert.Null() Failure ... CaptionLook { PublicText = 첫째 절 ... }`). 맞춤 결과 같음 테스트 둘(하나씩과 반으로, 다시 온 글)은 결과가 같음을 지키는 것이라 고치기 전에도 통과. `TheHeldPreviewIsKeptWhileWhatItShowsIsTheSame`는 고치기 전에도 통과(같은 보류 미리보기는 이미 다시 알리지 않았다: 처음 가설이 틀렸고, 측정이 실제 원인을 보였다).
- 숨은 송출 칸: `FrmMain.Captions.cs`에서 자막 칸 호스트의 크기를 따라가게 함(기존 `FrmMain*` 파일 수정 없음). 하네스 확인 PASS(줄이기 → 자막 탭 → 키우기 → 닫기, 저장값 그대로).
- 빌드 Debug·Release 오류 0, 경고 1805. 테스트: 분석기 20, `Axicultuss.Tests` 567/2, `Axicultus.Tests` 3900/22. 하네스: `turncost`(`a047p2c-after2`) 0 FAIL, `captiontab`(`a047p2c-captiontab`) 0 FAIL, 둘 다 실제 폴더 unchanged.

### 코드 리뷰 여섯 가지 (구현자, 2026-11-29, design 4 "코드 리뷰 반영")

- 먼저 실패한 것: 단위 테스트 `ASlowDoubleClickIsNoPick`(`Actual: ListViewItem: {row 1}`), `AKeyReleasedElsewhereLeavesNoStaleState`(`Actual: ListViewItem: {row 2}`), `APickIsNotSentWhileTheShowRunsNorForMedia`의 새 줄(미리보기가 그 행이 아니면 `CanSendPicked` 거짓; `Assert.False() Failure Actual: True`). 하네스(고친 것을 잠시 끄고 실행 `review6-revert`): 포커스 FAIL `tab False, list True`, 썸네일 FAIL `thumbnail width 597 -> 597, for this width 381`. 되돌린 뒤 둘 다 PASS(`review6-a`).
- 1 `FocusOutputArea`: 기존 `FrmMain.Layout.cs` 335행 한 줄 + `FocusCaptionTabInstead`. 하네스 `captiontab focus`: 목록에 키보드 → `CopyPreviewToOutput()` → 자막 칸(표면). 라이브 뒤 위·아래 표는 design 4.
- 2 닫기: `FrmMain.Events.cs` `RunClosingWork` 296~341행, 단계마다 감싸고 기록. 하네스(닫은 뒤): 앱 로그에 `=== FORM CLOSED SUCCESSFULLY ===`, `Closing: ` 없음.
- 3·4 고르기: `WorshipListPicks`의 `MouseDown`(Clicks ≥ 2 취소)과 `LostFocus`(키 상태 지움).
- 5 미리보기: `ICaptionCommands.PickedInPreview`, `CanSendPicked`에 반영, `SendPickedToOutput`은 `CopyPreviewToOutput()`만. 하네스 `captiontab preview kept`: 라이브 탭에서 고르기 → 곡 목록의 곡을 미리보기에 → 자막 탭 → 미리보기·송출 칸 그대로, 오류 없음; 이어 다른 행 고르기 → 미리보기에서 올라감, 키보드는 목록에 남음. 남은 것: 같은 행을 다시 누르면 올리지 않음(design 4, 판단 필요).
- 6 썸네일: 송출 칸이 다시 보일 때 크기가 바뀌었으면 `DisplayOutputPowerPointThumbnails`. 하네스 `captiontab PowerPoint`: 자막 탭에서 창을 240 DIP 좁힌 뒤 라이브 탭 → 썸네일 폭 452→381 = 지금 폭의 값.
- 빌드 Debug·Release(`--no-incremental`) 오류 0, 경고 1805. 테스트 `dotnet test Axicultus.sln -c Debug --no-build`: 분석기 20, `Axicultuss.Tests` 569/2, `Axicultus.Tests` 3900/22. 첫 솔루션 실행에서만 `Axicultus.Tests` 하나가 실패(3899)했고 이름은 남기지 못했다. 같은 명령 다시(결과 파일 포함)와 프로젝트만 두 번은 모두 통과(간헐적, 이번 변경과 무관해 보이나 확인 못 함).
- 하네스 마지막: `captiontab`(`review6-final`) 0 FAIL, `turncost`(`review6-turncost2`) 10 PASS 0 FAIL, 둘 다 실제 폴더·레지스트리 unchanged. 그림: 이번 라운드의 실행들은 PC 화면이 꺼진 뒤(마지막 입력 00:15, 화면 끄기 15분)라 WPF가 화면에 그리지 않아 `PrintWindow`·`-screen` 그림에서 자막 탭과 탭 줄이 비어 보인다(WinForms 부분은 보임). 탭의 내용은 WPF 자체 그림(`-wpf`)으로 확인. 사람이 화면을 켠 뒤 다시 찍어야 화면 그림을 볼 수 있다.

총괄 검증 — Phase 2 (2026-11-29):

- 적대적 리뷰(별도 에이전트): 치명 1(WPF 디스패처로 나간 예외가 앱을 끝냄, 시험 프로그램으로 증명), 주요 3(송출 칸 분할 위치가 시작마다 줄어듦, 영상 재생 중 자막 입력이 영상을 조작, 증명하지 않는 하네스 확인), 사소 5. 모두 처리(design 2g). 쇼가 도는 중에 자막 탭이 송출 칸을 바꾸는 길은 찾지 못했다.
- 총괄이 따로 문제 삼은 것: 쪽을 넘길 때마다 자막 쪽이 UI 스레드를 평균 160ms(최대 440ms) 쓰던 것. 숨은 탭은 그리지 않게 하고 글 맞춤 결과를 기억하게 해, 숨은 탭 0.2ms, 보이는 탭 글 19ms·성경 59ms(긴 쪽을 처음 볼 때 최대 260ms)가 됐다. 하네스 `turncost` 단계가 재고 숨은 상태에 실패 기준(평균 5ms, 최대 15ms)을 둔다.
- `/code-review`: 6건 모두 처리. 자막 탭이 보일 때 송출 뒤 키보드가 예배 순서에 남던 것, 탭을 열 때 운영자의 미리보기를 바꾸던 것, 느린 더블클릭, 남은 키 상태, 숨은 동안 크기가 바뀐 썸네일, 그리고 전부터 있던 결함(닫는 단계 하나가 실패하면 PowerPoint 정리까지 건너뛰던 것).
- 기존 파일의 변경: `FrmMain.cs` 1줄(시작), `FrmMain.Layout.cs` 1줄(포커스), `FrmMain.Events.cs`(닫는 단계를 하나씩 감싸기와 끝내기 호출), `FrmMain.ModernUi.cs`·`FrmMain.ModernUi.Surface.cs`(최소 폭, 표면 제외), `GlobalShortcutRouter.cs`(글 입력 중 후킹 끔). `FrmMain.Designer.cs`와 쇼 창·송출 로직 파일은 변경 0. 하네스의 보호 검사 파일은 `Run-Harness.ps1`의 화면 유지 7줄뿐.
- 총괄이 직접 돌린 결과(`--no-incremental`): Debug·Release 오류 0, 경고 1805. `dotnet test Axicultus.sln` 두 번 모두 분석기 20, `Axicultuss.Tests` 569 통과·2 건너뜀, `Axicultus.Tests` 3900 통과·22 건너뜀, 실패 0. `openspec validate --all` 통과.
- Axicultuss 하네스(총괄 실행): `captiontab`(`a047p2-verify-captiontab.log`)과 `turncost`(`a047p2-verify-turncost.log`) 모두 종료 코드 0, FAIL 0, 실제 폴더와 레지스트리 unchanged. 숨은 탭의 쪽 넘김 비용 0.2ms를 다시 확인.
- WPF 하네스(자막 라이브러리가 바뀌었으므로) `pptcaption,captiontab`(`a047p2-wpf.log`): 실제 데이터 unchanged, `captiontab` 16 PASS·0 FAIL, `[PPT]` 69줄과 `[AIR]` 67줄이 a051 실행과 모두 같다.
- 그림(총괄이 봄): 화면이 켜져 있던 실행의 본창 그림(`a047p2c-captiontab-steps.png`, `-ppt.png`): 탭 줄 `라이브 / ● 자막`, 쪽 단계 카드와 노란 번호, 탭 안에 들어온 미리보기와 잘리지 않은 자막 네 줄, 아래의 모양·내보낼 곳 줄이 스크롤 없이 보인다. PPT는 악보 줄 단계(1-1 … 5-1)와 미리보기의 악보 줄. 마지막 실행은 화면이 꺼진 뒤라(무입력 90분) 화면을 찍는 그림에 WPF 부분이 비어 나왔고, WPF가 직접 그린 그림(`a047p2-verify-captiontab-steps-wpf.png`)으로 같은 배치를 확인했다.
- 사람이 확인할 것(하네스로 볼 수 없음): 자막 탭 안에 포커스가 있을 때 실제 F2·F6·F3·F5·F9·F11·F12·Space·화살표, 한글 조합 입력(직접 입력 칸, 설정 창), Tab으로 본창·탭 줄·자막 탭 오가기, 오른쪽 클릭 메뉴, 실제 화살표 후킹에서 키 한 번에 한 번, 영상 재생 중 자막 입력, 실제 OBS, 자막 탭에서 연 설정 창의 위치.
- 받아들인 것: 같은 행을 다시 클릭해도 다시 올라가지 않는다(같은 행은 같은 고르기다. 다른 행을 고르거나 송출 칸으로 보내기를 쓴다). 탭이 보이는 동안 화살표 후킹이 켜져 있으면 탭 안의 목록·콤보는 화살표로 움직이지 않는다. 후킹이 꺼져 있고 싱크가 꺼져 있으면 자막 탭에 포커스가 있을 때 화살표가 송출을 넘기지 않는다(design 4의 표).

### Phase 2b (구현자, 2026-11-29, design 2.13·2h)

- 새 파일: `Axicultuss\Captions\CameraCaptionWindow.cs`(규칙 `CameraCaptionRules.Shows`·`Area`, 창 `CameraCaptionWindow`), `Axicultuss.Tests\CameraCaptionWindowTests.cs`, `tools\AxicultussHarness\CaptionShowPhase.cs`. 기존 파일: `FrmMain.Captions.cs`(구독 두 줄, `FollowShowWithCameraCaption`, `EndCaptions`의 닫기, "카메라" 상자를 숨기던 줄 삭제), `WinFormsCaptionHost.cs`(`Polled` 사건), `Axicultus.Win32\NativeMethods.txt`(`SetWindowLongPtrW`), 자막 라이브러리 `CaptionConsole(.ko).resx`의 `ToCameraTip`("Axicultus" 뺌), 하네스 `Program.cs`(단계 등록)·`CaptionTabPhase.cs`("카메라" 확인을 "보임"으로)·`README.md`. 쇼 창·송출 로직 파일과 `FrmMain.Designer.cs` 변경 0. 자세한 것은 design 4 "회중 화면의 카메라 자막".
- 테스트 먼저: 코드 전 빌드 오류 8줄(`CameraCaptionRules` 없음 7, `CameraCaptionWindow` 없음 1). 코드 뒤 새 테스트 11개(이론 6행 포함) 통과. 창 테스트는 화면 밖 좌표에서 확장 스타일(NOACTIVATE·TRANSPARENT·TOOLWINDOW·TOPMOST, APPWINDOW 아님), 주인, 픽셀 자리, 전경 창 그대로, WPF 단위의 맞춤 폭, 숨김 뒤 같은 핸들, 쇼 창이 없어지면 함께 닫힘을 본다.
- 빌드: 솔루션 Debug·Release `--no-incremental` 오류 0, 경고 1805(같음, 바꾼 파일의 경고 0). 테스트: 분석기 20, `Axicultuss.Tests` 579 통과 / 2 건너뜀(569 + 10, 마지막에 1개 더해 580), `Axicultus.Tests` 3900 / 22. 실패 0.
- 하네스 `captionshow`: `a047p2b-show1`(종료 1: 화면 캡처 도우미가 같은 그림을 두 번 잠가 `[HARNESS-ERROR]` 4줄, 확인은 모두 PASS), `a047p2b-show2`(종료 0, PASS 31, FAIL 0). 둘 다 실제 폴더·레지스트리 unchanged, 쇼는 `finally`에서 멈춤(`END: the show is not running`). 쇼가 뜬 시간 약 37초. 회중 영역 = 주 모니터의 2560×1440(440,0), 시스템 배율 125%(자막 창 2048×1152 DIP).
- 회귀: `captiontab`(`a047p2b-captiontab`) PASS 51·FAIL 0, `turncost`(`a047p2b-turncost`) PASS 10·FAIL 0, 둘 다 실제 폴더 unchanged.
- 쇼 중 쪽 넘김(갈라디아서 2:11-21, 11쪽, 20번씩): 앱 자신의 넘김 평균 약 73~76ms. 자막의 일: 회중 화면에 자막이 보일 때 평균 20~24ms(최대 82~89ms, 처음 보는 쪽의 글 맞춤과 그리기), 자막을 끈 때 평균 0.2~0.5ms(최대 5.7ms).
- 그림(구현자가 봄, 화면이 켜져 있었음): `a047p2b-show2-on-screen.png`(화면 캡처: 찬양 1쪽 위 아래쪽 88% 폭의 어두운 상자에 1쪽 네 줄), `-on-wpf.png`(WPF가 그린 자막 창: 투명 바탕에 같은 상자), `-black-screen.png`(화면 캡처: 검은색 한 색, 자막 없음), `-off-before-screen.png`·`-off-after-screen.png`(화면 캡처: 자막 없음, 픽셀 0개 다름).
- 사람이 확인할 것: PowerPoint 쇼 위의 자막(쇼 창 위, `NoPowerpointPanelOverlay`의 0×0 쇼 창), 수동 영역 지정, 단일 모니터 모달 쇼, 시스템 배율과 다른 배율의 모니터, 영상 항목의 미디어 창과의 순서, 실제 F6·F9·F3 키.
### Phase 2b 적대적 리뷰 반영 (구현자, 2026-11-29, design 2i)

- 먼저 실패한 것: 단위 테스트 `TheRevealLeavesTheShowWindowsZOrder`(`the reveal lifted the show window: other 5, owner 4, caption 3`), `AFailedPollStillTellsPolled`(`Expected: 1 Actual: 0`), "카메라" 처음 값과 가리기 테스트는 대상이 없어 빌드 오류(CS0117 `NewCaptionSession`·`CanRenderNow` 5줄). 하네스: 가리기를 잠시 끈 빌드의 `a047p2bi-nocloak`에서 새 "다시 보인 직후" 확인이 FAIL(상자 671096 픽셀 중 102746만 다름), 그림 `a047p2bi-nocloak-reveal-instant-screen.png`(화면 캡처: 2쪽 가사 위에 1쪽 자막 상자). 화면 밖 창을 `PrintWindow`로 찍는 단위 확인은 0픽셀이라 쓸 수 없었다(하네스의 화면 캡처로 본다).
- 2i.1: `FrmMain.NewCaptionSession`(설정 파일이 없으면 `AudienceEnabled = false`, 라이브러리가 저장). 테스트: 처음 꺼짐, 켜면 다음에도 켜짐, 끄면 꺼짐, 라이브러리 기본은 켜짐.
- 2i.2: 창을 WPF `Window`에서 `HwndSource`로 바꾸고, 보일 때 DWM 가리기 → 세 프레임 뒤 풀기. 숨길 때 바로 숨기고 보기를 비운다. 테스트: 처음·다시 보일 때 가려진 채 보이고, 그린 뒤 풀린다, 숨기면 비어 있다.
- 2i.3: 쇼 창의 `VisibleChanged`·`HandleDestroyed`, 본창 `cbGoLive.CheckedChanged`(꺼질 때)를 `FrmMain.Captions.cs`에서 듣는다(기존 코드 변경 없음). `Polled`는 `finally`에서, 감싸서. 하네스: 쇼를 끌 때 Go Live 상자가 풀리는 순간·쇼 창이 숨는 순간·바로 뒤 모두 자막 창이 이미 숨어 있음.
- 2i.4: 보이기·숨기기는 `SetWindowPos(SWP_NOOWNERZORDER)`만(실험: `ShowWindow`는 매번 주인을 올리고 `WM_WINDOWPOSCHANGING`에서 막을 수 없다). 자리는 쇼 창 바로 위. 테스트: 첫·둘째 보이기 모두 주인 순서 그대로, 자막은 주인 바로 위, topmost. 하네스: 자막 위의 창 = 처음 보이기 전 쇼 창 위의 창, 자막 아래 = 쇼 창.
- 2i.6: 숨김·다시 보임을 화면 캡처로도 본다(검은 화면·지우기·"카메라" 끔에서 상자 자리가 자막과 다름, "카메라" 끔은 전체가 자막 창 전 캡처와 0픽셀 다름, 다시 보이면 처음 자막과 거의 같음 159픽셀). 무엇이든 통과하던 줄 둘을 지우고, 캡처가 한 색이면 `NOT CHECKED`. README에 화면 보호기 설정이 남을 수 있음을 적음.
- 빌드: 솔루션 Debug·Release `--no-incremental` 오류 0, 경고 1805(같음). 테스트: 분석기 20, `Axicultuss.Tests` 584 통과 / 2 건너뜀(569 + 15), `Axicultus.Tests` 3900 / 22. 실패 0.
- 하네스: `a047p2bi-nocloak`(고치기 전 증명, 종료 1, FAIL 1), `a047p2bi-show1`(종료 0, PASS 40, FAIL 0, NOT CHECKED 0, 쇼 43초, 끝에 쇼 멈춤 확인), 회귀 `a047p2bi-captiontab` PASS 52·FAIL 0, `a047p2bi-turncost` PASS 10·FAIL 0, 모두 실제 폴더·레지스트리 unchanged.
### Phase 2b `/code-review` 반영 (구현자, 2026-11-29, 여섯 가지)

- 먼저 실패한 것: `TheCameraIsOnOnlyWhenASavedChoiceOfOnWasRead` 4행(JSON이 아님, 카메라 항목 없음, 잘못된 값, 잠긴 파일: 모두 `Expected: False Actual: True`), `APolledFailureIsWrittenAgainAfterACallThatWorked`(`Expected: 2 Actual: 1`).
- 1: `NewCaptionSession`은 파일이 있는지가 아니라 읽은 것으로 정한다(라이브러리의 `SettingsJson.Read`로 카메라 항목만 읽고, "켜짐"이 읽혔을 때만 켜 둔다). 라이브러리 동작은 그대로. Phase 2 빌드가 저장한 파일의 `"Camera": true`는 그대로 쓰인다: Phase 2 빌드는 배포되지 않았다. Phase 2 빌드를 써 본 운영자는 "카메라" 상자를 한 번 꺼야 한다.
- 2: 단일 모니터에서 쇼 창의 Esc로 끝내는 길에는 정리 전에 밖에서 들을 사건이 없다(`ProcessCmdKey`가 바로 `StopShowAndTellMainForm`). 쇼 코드를 고치지 않고 한계로 적었다(design 4). 사람이 확인할 것에 더했다.
- 3: 가리기 호출은 던지지 않는다. 보일 때 실패하면 보이지 않고 다음 읽기에 다시(기록은 `WriteDebugLogThrottled`, 막지 않음), 풀기 실패는 창을 숨긴다. 제품 훅 없이 DWM 호출을 바꿔 끼울 길이 없어 코드로만 확인했다.
- 4: `FrmMain.cs` `EndFailedShowStart` 주석(Go Live 상자의 `CheckedChanged` 듣는 쪽은 자막만 숨기고 `GoLive`를 부르지 않는다). 주석만.
- 5: 이번 묶음의 코드 주석에서 한글을 뺐다("카메라" → "camera").
- 6: `Polled`가 성공하면 그 동작의 기억된 실패를 지운다(`Succeed`).
- 테스트 정리: 창 테스트 묶음을 다른 테스트와 함께 돌지 않게 하고(`Caption host globals`), z-순서 테스트의 전제(두 창이 topmost)를 `SetWindowPos`로 확실히 했다(전체 실행에서 시험용 주인 창이 topmost가 아닌 때가 있어 한 번씩 실패했다. 제품 동작은 맞았다: 자막은 주인과 같은 층).- 빌드: 솔루션 Debug·Release `--no-incremental` 오류 0, 경고 1805(같음). 테스트: 분석기 20, `Axicultuss.Tests` 591 통과 / 2 건너뜀(569 + 22), `Axicultus.Tests` 3900 / 22. 실패 0. `Axicultuss.Tests` 프로젝트만 여섯 번 더 돌려 모두 통과.
- 하네스 `a047p2bcr-show`(`captionshow`): 종료 0, PASS 40, FAIL 0, NOT CHECKED 0, 실제 폴더·레지스트리 unchanged, 쇼 43초, 끝에 쇼 멈춤(`END`).

총괄 검증 — Phase 2b (2026-11-29):

- 적대적 리뷰(별도 에이전트): 치명 1(숨겼다 다시 보일 때 옛 자막이 먼저 보임, 화면을 찍어 증명), 주요 2(글 항목에서 자막 상자가 가사 마지막 줄을 가림: 제품 판단, 쇼를 끝낼 때 정리 동안 자막이 남음), 사소 7. 처리(design 2i): 자막 창을 가린 채 띄우고 새 자막이 그려진 뒤에 보임, 쇼 창이 숨거나 없어질 때와 송출 단추가 꺼질 때 바로 숨김, 읽기가 실패한 주기에도 숨김 판단, 첫 표시가 쇼 창의 앞뒤 순서를 바꾸지 않음. 총괄 결정: Axicultuss에서 내보낼 곳 "카메라"는 기본으로 꺼져 있다.
- `/code-review`: 6건 모두 처리. 설정 파일을 읽지 못했을 때도 "카메라"가 꺼진 채 시작, 화면 표시 호출 실패가 예배 끝까지 자막을 끄지 않음, 그 밖의 사소 3건. 쇼 창이 스스로 쇼를 끝내는 경로(단일 모니터의 Esc)는 정리 전에 밖에서 들을 수 있는 신호가 없어 한계로 적었다(쇼 코드는 고치지 않는다).
- 기존 파일의 변경: `FrmMain.Captions.cs`(Phase 2의 새 파일), `WinFormsCaptionHost.cs`(`Polled`), `FrmMain.cs` 주석 두 줄, `Axicultus.Win32\NativeMethods.txt`, 자막 라이브러리의 도구 설명 글. 쇼 창·송출 로직 파일과 `FrmMain.Designer.cs`는 변경 0.
- 총괄이 직접 돌린 결과(`--no-incremental`): Debug·Release 오류 0, 경고 1805. `dotnet test Axicultus.sln` 두 번 모두 분석기 20, `Axicultuss.Tests` 591 통과·2 건너뜀, `Axicultus.Tests` 3900 통과·22 건너뜀, 실패 0. `openspec validate --all` 통과.
- Axicultuss 하네스(총괄 실행, 화면 켜짐): `captionshow`(`a047p2b-verify-captionshow.log`) 40 PASS·0 FAIL·확인 못 함 0, 쇼는 43초 떠 있었고 단계 안에서 멈춤, 남은 드라이버 프로세스 0. `captiontab` 52 PASS·0 FAIL, `turncost` 종료 코드 0. 모두 실제 폴더와 레지스트리 unchanged.
- WPF 하네스 `pptcaption,captiontab`(`a047p2b-wpf.log`): 실제 데이터 unchanged, 16 PASS·0 FAIL, `[PPT]` 69줄과 `[AIR]` 67줄이 앞 실행과 모두 같다.
- 그림(총괄이 봄, 화면을 찍은 것): 자막을 다시 띄운 직후의 회중 화면에는 자막 상자가 없고(`…-reveal-instant-screen.png`), 잠시 뒤 지금 쪽의 자막이 보인다(`…-reveal-settled-screen.png`). 자막이 보일 때는 화면 폭 88%의 어두운 상자가 아래쪽에 놓이고, 글 항목에서는 같은 가사가 한 번 더 보이면서 마지막 가사 줄을 가린다.
- 사람이 확인할 것: PowerPoint 슬라이드 쇼 위의 자막(0×0 쇼 창 포함), 덱이 있는 예배 순서에서 쇼를 끝낼 때, 단일 모니터 쇼와 거기서 Esc로 끝낼 때, 수동 송출 영역, 배율이 다른 모니터, 영상 항목, 쇼 창 아래쪽의 알림 띠, 본창이 앞에 있을 때 실제 F6·F9·F3, 직접 입력 모드에서 "카메라"가 켜져 있으면 치는 글이 그대로 회중 화면에 나간다는 점.
- 받아들인 것: 검은 화면·글 지우기 뒤 자막이 사라지기까지 최대 0.2초(잰 값 30~60ms). 자막이 회중 화면에 보이는 동안 쪽 넘김에 평균 20ms쯤 더 든다. 자막 창이 실패하면 기록만 남는다.

Phase 3·4 (2026-11-29): 3.1과 3.2는 묶음마다의 총괄 검증으로 끝났다(전체 빌드·테스트, 하네스 `smoke`·`captiontab`·`turncost`·`captionshow`, WPF 하네스; 쪽 넘김 비용은 `turncost`가 잰다). 3.3 배포 안내는 design 6. 4.1~4.3은 묶음마다의 기록에 있다. 사람이 확인할 것은 끝나지 않았다(각 "총괄 검증"의 목록): 이 변경은 그 목록을 남긴 채 보관한다.
