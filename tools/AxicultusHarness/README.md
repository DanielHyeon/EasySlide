| `gallery` | 앱의 창을 모두 하나씩 열어 그림을 찍고 닫는다(`GalleryPhase.cs`, a061): 본창(1600x1000 DIP, 탭마다, 자막 탭), 자막 설정·ATEM 설정, DI에 있는 창, 본창의 메뉴 처리기로 여는 창(출력 서식, 공지 화면, 찬송가 색인, 예배 메모 등), 나머지는 예시 값으로 만든 창. 크기를 바꿀 수 있는 창은 1200x820 DIP. 그림과 `manifest.txt`는 `logs\<Name>-gallery\`. 송출·미리보기 창과 데모 창은 열지 않는다(목록에 이유). a079: 본창을 두 탭에서 패널을 펴고, 접고, 띄운 모습으로 보통 폭과 최소 폭에서 찍고(그때마다 송출 단추 자리와 열 순서를 본다), 다음 항목 줄과 제목 띠를 밝은 테마와 어두운 테마에서 두 배로 찍고, 그 위의 글자가 바탕과 4.5:1 이상인지 잰다 |
# Axicultus 실행 검증 하네스

WPF 운영 콘솔(`Axicultus/`)을 **격리한 프로필과 데이터 사본**으로 실행해 창, 메뉴, 명령, 단축키, 라이브 송출, PowerPoint 연동을 자동으로 점검한다. 예외와 바인딩 오류를 모두 로그에 남긴다.

실제 교회 데이터가 있는 PC에서 쓰도록 만들었다. 실제 프로필과 데이터는 읽기만 한다.

## 안전 규칙

`Run-Harness.ps1`은 다음 경우 앱을 실행하지 않는다. 이 검사를 풀거나 우회하지 않는다.

- 모니터가 2대 미만이다.
- Axicultus, Axicultuss, Easislides가 이미 실행 중이다.
- 격리 사본이 없다(`.axicultus-isolated` 표식 파일 기준).
- 하네스 빌드가 실패했다.
- 단계 이름이 없는 이름이다(드라이버가 `[ABORT] FAIL unknown phase(s)` 줄을 남기고 앱을 띄우지 않으며, 종료 코드 5. a077).

종료 코드(`RunExit.ps1`, 나쁜 것부터): 30 `REAL DATA CHANGED`, 드라이버의 코드(2 격리 사본 아님, 3 멈춤, 5 없는 단계), 14 실행이 띄운 PowerPoint가 남음, 1 `FAIL` 줄이 있거나 실행이 도중에 깨짐, 0 통과. 마지막 `result:` 줄에 FAIL 줄 수와 함께 적는다. 규칙만 확인하려면 `. tools\AxicultusHarness\RunExit.ps1; Test-RunExit`.

`Run-OwnPowerPoint.ps1`은 PowerPoint가 이미 실행 중이면 실행하지 않는다. `ppt2` 단계는 PowerPoint 프로세스를 강제 종료하므로, 작업 중인 PowerPoint가 있으면 PowerPoint 단계를 돌리지 않는다.

실행 전후로 `%APPDATA%\Axicultus`, `%APPDATA%\Axicultuss`, `C:\Axicultus`, `C:\Axicultuss`, `C:\EasiSlides`, `D:\예배자료`, `%LOCALAPPDATA%\Axicultus`, `%LOCALAPPDATA%\Axicultuss`의 파일 목록 해시와 `HKCU\Software`의 `Axicultuss`, `Axicultus`, `EasiSlides` 키를 비교해 출력한다. 앱의 오류 로그(`errors-<날짜>-<pid>.log`)는 실제 `%LOCALAPPDATA%\Axicultus\Logs`가 아니라 `logs\<Name>-errors\`에 쓴다(a072). `REAL DATA CHANGED`가 나오면 원인을 찾기 전에는 다시 실행하지 않는다.

## 사용법

```powershell
# 1. 격리 사본 만들기 (실제 데이터가 바뀌면 다시 실행)
tools\AxicultusHarness\New-IsolatedCopy.ps1

# 2. 단계를 골라 실행
tools\AxicultusHarness\Run-Harness.ps1 -Phases 'tabs,windows,queue' -Name 'check1'

# 3. 전체 회귀 (약 25분)
tools\AxicultusHarness\Run-All.ps1
```

사본, 실행 상태, 로그는 `%LOCALAPPDATA%\AxicultusHarness`에 둔다(`-Root`로 변경). 로그는 `logs\<Name>.log`다. 매 실행은 `iso.pristine`을 `iso`로 복사한 뒤 시작하므로 이전 실행의 흔적이 남지 않는다.

로그에서 먼저 볼 것: `[UNHANDLED-UI]`, `[UNHANDLED-DOMAIN]`, `[SCENARIO-ABORT]`, `[HANG]`, `[BINDING]`, `[FIRSTCHANCE]`.

## 단계

| 단계 | 내용 |
|---|---|
| `tabs`, `windows` | 모든 탭과 창 열기 |
| `queue` | 예배 순서의 모든 항목 선택 |
| `menu`, `commands`, `shortcuts` | 주 메뉴 전체, 뷰모델 명령 전체, 단축키 |
| `empty` | 빈 예배 순서에서 명령 실행 |
| `live`, `liveppt`, `live2` | 송출, PPT 송출, 블랙·지우기·포커스·모니터 없음 |
| `gap`, `trash`, `wlist` | 간격 화면, 휴지통, 예배 순서 저장과 복원 |
| `chords` | 저장된 코드(MSC) 표시 |
| `bible2` | 성경 본문 흐름(1개 버전, 2개 버전, 기본 글꼴과 작은 글꼴), 높은 절의 글꼴 축소 |
| `rows` | 실제 곡의 송출 줄 높이, 2개 언어 곡의 화면 분할(처음 세 화면) |
| `ppt2`, `ppt2hang`, `ppt3` | 실제 PowerPoint: 블랙·숨김, 강제 종료, 멈춤, 블랙 중 이동 |
| `pptown` | 운영자가 먼저 연 PowerPoint 보호 (`Run-OwnPowerPoint.ps1`로 실행) |
| `showend` | PPT 항목 F11 송출 → Esc 뒤 송출 칸 썸네일·장 번호 유지, 남은 썸네일에서 고른 장 다시 송출, 출력 창 닫기로 송출 칸 비움, 간격 화면에서 이전 항목은 첫 장부터, 예배 순서 비우기·되돌리기에도 송출 칸 유지, 덱 없는 예배 순서를 불러오면 송출 칸 비움 (`PASS`/`FAIL` 줄) |
| `pptcaption` | 카메라 하단 자막 창: 송출 PPT 찾기, 송출 화면 따라가기, 악보 상단·하단, 글자색. 창 그림을 `logs\pptcaption-*.png`로 저장 |
| `captiontab` | 메뉴처럼 자막 탭을 열어 송출(라이브) 칸에 자막 탭이 보이고 미리보기 칸은 그대로 보이며 화면 따라가기·숨김으로 시작하는지, 쇼가 꺼진 동안 예배 순서에서 고른 항목이 송출 칸에 올라가고 아무것도 나가지 않는지, 두 쪽 이상인 항목을 라이브로 보낸 뒤 F6으로 자막이 송출 화면 글로 나가는지, 자막 탭에서 Space가 자막만 숨기고 보이게 하는지, 자막 탭의 Esc가 자막만 숨기고 쇼는 라이브인지, F2로 라이브 탭이 되고 거기서 Space가 송출을 넘기면 숨은 자막 탭이 따라가는지, F2로 자막 탭에 돌아오는지(a045). 이어서 본창 예배 순서의 항목 더블클릭은 그 항목을, 빈 곳 더블클릭은 아무것도 송출하지 않는지, 곡 목록 더블클릭은 곡을 추가하는지(a041). 결과는 `[CAPTIONTAB] PASS/FAIL`, 본창 그림 `logs\captiontab-*.png` a076: 자막 탭을 열기 전에 라이브 탭에서 세 장 이상인 글 행을 미리보기에 두고, 자막 탭 아래에 손잡이와 다음 항목 축소판 줄이 다음 항목 줄 위에 보이는지(작은 그림은 늘 보이고 미리보기 장면을 그림), 축소판이 다 그려지는지, 축소판을 마우스처럼 누르면 미리보기 장만 바뀌고 송출·자막·단계·키보드는 그대로인지(축소판이 키보드를 가져가지 않음), 1줄·2줄이 바뀌고 두 경우 모두 다음 항목 줄이 잘리지 않는지, 자막 탭에서 줄 수를 바꾼 뒤 라이브 탭에서 다시 맞춰지는지도 본다(`captiontab-a076-*.png`). |
| `a079set`, `a079kept` | 큰 송출 그림을 숨기고 항목 설정 패널을 접은 상태가 다시 시작해도 그대로인지(a079, `A079Checks.cs`). `a079set`을 혼자 돌린 뒤 `-KeepState -Phases a079kept`로 다시 시작한다. 예배 순서 열의 시작 폭이 패널을 옮기기 전과 같은지도 본다 |
| `a086`, `a086b`, `a118` | 항목 설정 패널을 작은 창에서 펼치고 접기(a086), 프로필이 남긴 창에서(a086b), 패널의 오른쪽 가장자리를 끌어 폭 바꾸기(a118). 결과는 `[A086] PASS/FAIL`. 하네스는 저장된 폭을 0으로 되돌리고 시작한다. `-PanelWidth 700`을 주면 넓은 폭이 저장된 채로 시작한다(`a086`, `a086b`를 한 번 더 돌릴 때). `gallery`, `liveview`, `a079set`, `a079kept`는 기본 폭을 재므로 `-PanelWidth`와 함께 주면 스크립트가 거절한다(종료 코드 9) |
| `a120set`, `a120kept` | 다시 시작해도 그대로인지(a120, `A120Checks.cs`): 텍스트 파일 항목의 고친 글(`.txt`에도), 한가할 때 저장된 예배 순서, 기본 서식, 두 분할선, 창 자리. `a120set`을 혼자 돌린 뒤 `-KeepState -Phases a120kept`로 다시 시작한다. `a120kept`는 이어서 닫을 때 묻는 창(저장할 수 없는 예배 순서, 곡·폴더·정보 화면 편집기)도 본다. 결과는 `[A120] PASS/FAIL` |
| `a121` | 항목 설정 패널을 기본 폭보다 좁게: 최소 폭에서 잘린 컨트롤이 없는지, 실제 마우스 포인터로 가장자리 끌기, 작은 창에서 펼치기, 임의 크기 바꾸기 200번. 결과는 `[A121] PASS/FAIL`. **실제 포인터를 약 10초 움직이고 제자리로 돌려놓는다.** 끌기 전에 시작점과 끝점 아래의 창을 본다. 다른 창이 있으면 앱을 맨 위로 올리고 다시 본다. 그래도 가려져 있으면 끌지 않고 `NOTE step not run`을 남긴다(PASS도 FAIL도 아니다). 끄는 동안 다른 손이 포인터를 움직이면 `NOTE`를 남기고 한 번만 다시 한다. 마지막 줄이 실행하지 못한 단계의 수를 말한다(`RealDrag.cs`, 두 하네스가 함께 쓴다). `-PanelWidth 260`을 주면 좁은 폭이 저장된 채로 시작하는 것도 본다 |
| `a077set`, `a077kept` | 썸네일 줄(보기 메뉴)과 자막 탭의 "모양" 접기가 다시 시작해도 고른 대로인지. `a077set`을 혼자 돌려 둘 다 켜고 끝낸 뒤, `-KeepState -Phases a077kept`로 다시 시작해 둘 다 켜져 있는지 보고 끈다 |
| `liveview` | 라이브 보기(a065, WinForms a062): 예배 순서 한 번 클릭은 고르기만 하고 더블클릭은 송출, 송출 중인 줄의 서식 변경이 그 쪽 그대로 송출에 반영, 항목 설정 패널(미리보기·서식·정보, "검사기" 없음)과 미리보기 접기·펴기(머리 버튼, 레일, 보기 메뉴, 설정 저장), 라이브 배지, 다음 항목 줄(다음 송출, Shift+F11, 첫 항목에서는 아무것도 안 함), Ctrl+K(글 입력 칸에서는 그대로)와 통합 검색(Enter는 고르기, Ctrl+Enter는 송출, Esc는 닫고 쇼 유지). 결과는 `[LIVEVIEW] PASS/FAIL`, 그림은 `logs\liveview-*.png`. a078(`A078Checks.cs`, `[A078]` 줄): "사도신경"의 썸네일이 송출 창의 그림과 픽셀 줄마다 같은지(잘린 줄이 없는지), 새 PPT를 읽는 동안 앞 PPT의 그림·장 수가 안 보이는지, 못 그린 장을 다시 그리는지, 그림 없는 동영상에 칸이 없는지. 송출 창의 원본 크기 그림은 `logs\<Name>-a078\`(두 실행을 비교). a079(`A079Checks.cs`, `[A079]` 줄): 열의 순서(예배 순서, 항목 설정, 라이브)와 접고 펴는 아이콘의 자리, 송출 그림 숨기기·펼치기(단추 자리, 목록 높이, 송출 창 그림, 키보드, 기다리는 맞춤, 자막 탭, 성경·PPT·동영상), 다음 항목 줄이 패널 안과 라이브 아래를 오갈 때 송출 단추의 자리, 1·3·끝 장을 목록·키·썸네일 줄·절로 골랐을 때 큰 그림과 장 번호, F8과 예배 순서 더블클릭이 시작하는 장 |
| `ppttext` | 자막 창 자동 표시: 예배 순서의 PPT와 `AXI_A036_DECKS`(세미콜론으로 구분한 경로, 격리 작업 폴더 `a036`에 복사해 읽음)를 슬라이드별로 따라가며 전체 글자·악보 줄 기록, 1장 상자가 없는 슬라이드의 빈 자막 수 |
| `editorscan` | 모든 곡을 편집기로 열어 수정 없는 저장 결과 비교 |
| `bodyoffset`, `splitter` | 본문 세로 위치, 왼쪽 열 너비 |
| `editopen` | 앱을 켠 채로 서버가 글상자를 고친다(a089 3.0, `EditOpenPhase.cs`, 공용 `HarnessShared\EditOpenRun.cs`). **먼저** `tools\AxicultussHarness\New-EditedDecks.ps1`. 송출 중이 아닐 때 `EditedDecks --open`이 `iso\work\editopen`의 원본 사본 글상자를 서버 코드로 맞춤 다시 계산하고 그 슬라이드를 그린다(서버의 PowerPoint는 보이지 않는 데스크톱). 보통 데스크톱의 PowerPoint 창을 20 ms마다 본다. 먼저 앱이 원본의 쇼용 사본(`iso\work\editopen-show`)을 송출 칸에 올려 PowerPoint를 쥐게 한다. 확인: 두 일 모두 보이지 않는 데스크톱에서, 전에 없던 PowerPoint로, 서버가 답할 때까지 새로 보인 PowerPoint 창 없음, 서버가 답한 때 앱의 PowerPoint의 Visible과 열린 파일이 편집 전과 같음(ROT로 읽음; 앱의 PowerPoint가 ROT에 없으면 `NOT CHECKED` NOTE로 무엇을 보지 않았는지 적는다), 앱의 PowerPoint 같은 프로세스, 도구의 PowerPoint가 남지 않음. 서버의 PowerPoint가 아직 끝나는 동안 앱이 쇼를 시작하고(반대 방향) 도구가 끝난 뒤에도 쇼가 도는지 본 뒤 끈다. 그 뒤 고친 덱을 `98.editopen` 목록으로 열어 `editeddeck`처럼 보인다. `[EDITEDDECK] ... editopen:` 줄 |
| `editeddeck` | 서버가 고친 덱(a089 2.5, `EditedDeckPhase.cs`). **먼저** `pwsh -NoProfile -File tools\AxicultussHarness\New-EditedDecks.ps1`로 덱과 `manifest.json`을 만든다(그 하네스 README의 `editeddeck` 줄; `AXI_EDITEDDECKS`로 다른 manifest). 덱을 이번 실행의 `iso\work\editeddeck`에 복사(SHA-256 대조)해 목록 `99.editeddeck`으로 저장했다 다시 열고, 덱마다 고르기(미리보기 슬라이드 수, 썸네일) → 송출로 보내기(슬라이드마다 썸네일) → 캡션 탭이 읽은 글(바뀐 글이 manifest의 슬라이드에) → **쇼**(라이브) → 슬라이드마다 다음(앱과 슬라이드 쇼가 같은 슬라이드) → 끄기(라이브 중지, 송출 창이 남아 있으면 닫기). 끌 때 송출 중 표시(on-air mark)도 본다(a089 리뷰 1): 슬라이드 쇼 중 표시가 있고, 표시는 슬라이드 쇼 닫기가 성공한 뒤(`_nativeShowMayExist` false)에만 사라진다(다른 스레드에서 1 ms마다 표시 → 상태 순으로 읽음). "쇼 꺼짐", "정리 끝", "표시 사라짐" 시각을 `[ONAIR] NOTE`로 남긴다. PowerPoint 대화 상자(복구 묻기 등)나 앱의 다른 창이 뜨면 FAIL. `[EDITEDDECK]`, `[ONAIR] PASS`/`FAIL` 줄 |
| `slidesahead` | 예배 순서의 PPT 그림을 미리 만드는 기능(a093, `SlidesAheadPhase.cs`). `editeddeck`처럼 먼저 `New-EditedDecks.ps1`로 덱을 만든다. 덱을 이번 실행의 사본 폴더에 넣은 예배 순서 `99.slidesahead`를 열고, 아무것도 누르지 않아도 그림이 다 생기는지, 행을 고르면 그림을 다시 만들지 않는지 본다. 본창이 활성 창이어야 한다. 이 기능의 타이머는 다른 모든 단계에서 꺼져 있다: 사본의 예배 순서에 적힌 실제 덱을 열지 않게 하기 위해서다 |
| `a117` | 예배 순서에 끌어다 놓을 자리의 선(a117, `A117DropLinePhase.cs`): 만든 DragOver 이벤트로 줄의 위·아래 절반, 마지막 줄 아래, 빈 목록, 긴 목록의 끝에서 선의 자리와 보임을 본다. 마우스를 쓰지 않고 놓지도 않는다. `[A117] PASS`/`FAIL` 줄과 그림 |
| `a124`, `a124ppt` | 송출 화면이 바뀌는 동안 회중 화면의 실제 픽셀(a124, `A124TransitionPhase.cs`). `a124`: 녹색 배경 위에 빨강·파랑 전체 그림 두 장을 보내 Fade 중에 배경이 비치지 않는지, 끝난 뒤 옛 그림이 남지 않는지, Fade 중 다시 넘기기·키를 누르고 있기(33 ms마다 3초)·블랙, "없음"은 바로 바뀌는지 본다(PowerPoint를 쓰지 않음). `a124ppt`: 사본 예배 순서의 실제 덱 두 개로 장과 항목을 넘기며 두 장 어느 쪽도, 섞인 것도 아닌 순간이 없는지 보고, 화면을 덮은 창을 `NOTE` 줄로 적는다. 둘 다 화면 패널을 켜고 한 번, 끄고 한 번 돌고, 바꾼 설정을 모두 되돌린다. 결과는 `[A124]` 줄 |
| `a127` | 항목 자신의 전환(a127, `A127ItemTransitionPhase.cs`): 목록의 전환이 "없음"일 때와 Fade일 때, 자기 전환이 없는 찬양, Fade로 들어와 바로 넘기는 찬양, 바로 들어와 Fade로 넘기는 찬양을 다음 항목·절 명령으로 넘기며 회중 화면의 실제 픽셀을 읽는다. Fade면 두 그림 사이의 값이 읽히고, 바로 바뀌면 하나도 없다. 바꾼 설정을 되돌린다. PowerPoint를 쓰지 않는다. 결과는 `[A127]` 줄 |
| `a129` | 아무것도 송출하지 않을 때 PPT 항목을 바로 송출(a129, `A129GoLiveOnADeckPhase.cs`): 명령 전부터 PowerPoint 쇼가 뜬 뒤까지 회중 화면의 실제 픽셀을 읽는다. 녹색 배경과 자홍색 글자를 써서 배경만 보인 시간, 큰 글자(파일 이름)가 보인 시간, 슬라이드가 처음 보인 때를 잰다. 그림이 없을 때·있을 때, 송출 창을 닫은 채·먼저 연 채, 더블 클릭, F9, Fade, 송출 중인 찬양에서 넘어갈 때를 화면 패널을 켜고 한 번, 끄고 한 번 본다. 정지한 동영상 뒤의 송출(그 영상을 내리는지), 미리보기 뒤에 저장했거나 없어진 덱(옛 그림이 안 나오는지), "Show title on panel"을 켰을 때의 구석 제목, 첫 송출 전에 PowerPoint 라이브러리를 읽어 두었고 PowerPoint는 켜지 않았는지도 본다. 정지한 소리 파일이 다음 항목 송출 뒤에도 남아 Ctrl+M으로 다시 재생되는지도 본다. 글자나 배경만 보여도 되는 시간은 90 ms(화면 한 번 읽기 약 60 ms)다. 90 ms를 넘고 150 ms 이하면 같은 상태를 다시 만들어 한 번 더 재고, 두 번 다 넘으면 FAIL이다(두 값을 모두 적는다). 150 ms를 넘으면 바로 FAIL이다. Fade는 시작 40 ms가 배경처럼 보이므로 두 한계에 40 ms를 더한다. 작업 표시줄이 송출 창 아래쪽을 덮은 때는 `NOTE ... KNOWN` 줄로만 적는다(창 순서 문제, 여기서 판정하지 않음). 다른 작업을 돌리지 않을 때 재야 한다. 사본 목록의 덱 두 개를 복사해 쓰고, 바꾼 설정과 목록을 되돌린다. 결과는 `[A129]` 줄. `A129_SHOTS`에 폴더를 주면 읽은 화면을 줄여서 저장한다(그 모니터의 다른 창도 찍힐 수 있다) |
| `a130` | 송출 중인 미디어 항목의 제목(파일 이름)이 회중 화면에 없는지(a130, `A130MediaTitlePhase.cs`): 표시 패널을 켜고 끈 채로 동영상·소리 파일(여기서 만든 파일)과 카메라 항목을 송출하고, 재생 전·재생·일시 정지·정지·플레이어를 내린 뒤에 회중 화면의 실제 픽셀을 읽는다. 패널과 "Show title on panel"을 함께 켜고, 패널만 끄고, 제목 옵션만 끄고 한 번씩 세 번 본다(옵션을 켜면 구석 제목만 있어야 한다). 카메라는 켜지 않는다. 운영자 화면의 이름은 그대로인지도 본다. 다른 종류(찬양, 성경, 텍스트, 정보 화면, Word, 공지)는 `NOTE` 줄로 적기만 한다. 다만 가사 없는 찬양은 가운데에 제목이 없는지 본다(a131). PowerPoint와 Word를 쓰지 않는다. 결과는 `[A130] PASS/FAIL` 줄, 그림은 `logs\a130\` |
| `licence` | 라이선스 확인(a114, `LicencePhase.cs`). **맨 뒤에** 적는다(저장을 기다리는 변경을 남기고 끝나고, 앱이 닫힐 때 그 변경이 저장되는지 본다). 상태 9개를 앱의 내부 방법(`ApplyLicence`)으로 하나씩 넣고 본다: 띠가 보이는지(상태 표시줄을 숨겨도 같은지), 예배 순서 행, 성경 찾기, 공지, 카메라, 자막, 송출 중 메시지가 나가는지 막히는지, 더하기·옮기기·지우기·다른 이름으로 저장이 되는지 막히는지(막히면 순서와 목록 파일이 그대로), 라이선스 창이 메뉴와 띠에서 하나만 열리는지, 송출 중에 상태가 나아져도 쇼가 그대로인지. 서버, 하드웨어, 상태 파일은 쓰지 않는다. 카메라를 잠깐 켠다. 화면 그림 `logs\licence-*.png`. `[LICENCE] PASS`/`FAIL` 줄 |
| `onair` | 송출 표식(a089 2.9, `OnAirPhase.cs`): 표식(`Local\Axicultus.ShowOnAir`)이 처음에 없는지, 출력 창을 열면(쇼 없이) 있는지, 글 행을 송출하는 동안 있는지, 송출을 멈추고 출력 창을 닫으면 없는지, 본창을 닫은 뒤 없는지. `[ONAIR] PASS`/`FAIL` 줄 |
| `onairkill` | 혼자 돌린다. 출력 창을 열어 표식이 있는지 본 뒤 드라이버 자신을 `Process.Kill`로 끝낸다(드라이버 종료 코드 -1). PowerPoint가 돌고 있으면 끝내지 않고 FAIL. 실행 뒤 `pwsh -NoProfile -Command "$m=$null; if ([Threading.Mutex]::TryOpenExisting('Local\Axicultus.ShowOnAir',[ref]$m)) { $m.Dispose(); 'MARK PRESENT'; exit 1 } else { 'mark absent' }"`가 `mark absent`를 찍어야 한다 |

## 구조

어셈블리 이름이 `Axicultus.Tests`다. 제품의 `InternalsVisibleTo`를 쓰기 위해서이며, 같은 이름의 테스트 프로젝트와 함께 빌드할 수 없어 `Axicultus.sln`에 넣지 않았다. 제품의 `Startup` 처리기를 거치지 않고 `App.xaml` 리소스만 읽은 뒤 격리 경로로 `App.ConfigureServices`를 호출한다. 전역 키 후킹은 시작하지 않는다.
