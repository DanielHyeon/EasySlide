# a053 설계: ATEM 키어용 자막 화면

## 1. 현재 구조 (영향 근거)

- 자막의 내보낼 곳은 둘이다(`CaptionStyle.Camera`, `CaptionStyle.Obs`, `caption-style.json`). `CaptionSession.AudienceEnabled`/`ObsEnabled`가 이를 바꾸고 저장한다. OBS에는 `ForObs`(OBS가 꺼져 있으면 빈 자막)가 나간다.
- 송출 화면의 자막은 `CameraCaptionView`(공용 라이브러리)다. `Fit(크기)`가 놓인 화면의 크기에서 자막 영역을 정한다. Axicultus는 송출 창 안에, Axicultuss는 쇼 창 위의 투명 창(`Axicultuss/Captions/CameraCaptionWindow.cs`)에 이 뷰를 둔다.
- Axicultuss에서 내보낼 곳 "카메라"는 저장된 "켬"이 없으면 꺼진 채 시작한다(`FrmMain.NewCaptionSession`).
- 자막 탭의 내보낼 곳 체크 상자는 `CaptionConsole.xaml`의 `ToCamera`, `ToObs`다. 연결·장치 설정은 `CaptionSettingsWindow`에 있다.
- ATEM Mini Pro: HDMI 입력 4개(입력마다 형식 변환기가 있다), 업스트림 키어 1개(루마·크로마·패턴·DVE), 다운스트림 키어 1개(루마). 키어의 소스는 어느 입력이든 고를 수 있다.

## 2. 결정

### 2.1 셋째 내보낼 곳 "키 화면"

`CaptionStyle`에 키 화면의 켬/끔, 모니터, 키 색을 더한다(없는 값은 끔·모니터 없음·초록으로 읽는다. 이전 파일은 그대로 읽힌다). 자막 탭의 내보낼 곳 줄에 "키 화면" 체크 상자를 더한다. 모니터를 고르지 않았으면 체크 상자는 꺼져 있고 툴팁이 설정에서 고르라고 말한다.

### 2.2 키 화면 창

- 고른 모니터의 전체(작업 영역이 아니라 모니터 전체, 장치 화소)를 덮는 테두리 없는 창. 맨 위(topmost), 활성화되지 않음, 키보드를 받지 않음, 마우스는 통과, 작업 표시줄과 Alt+Tab에 없음. 포커스를 가져가지 않는다(예배 중 본창의 키가 그대로여야 한다).
- 바탕은 키 색 단색: 초록 `#00FF00` 또는 검정 `#000000`. 투명 창이 아니다(바탕 화면이 비치면 안 된다).
- 내용은 `CameraCaptionView` 하나, 아래 가운데, `Fit`으로 그 모니터의 크기에 맞춘다(송출 화면의 카메라 자막과 같은 규칙). 자막은 세션이 지금 내보내는 것이다: 숨김, 회중 화면 꺼짐 대기일 때는 비어 있다(OBS에 나가는 것과 같은 때에 같은 글·악보 줄).
- 자막 배경 상자가 켜져 있으면 키 화면에서는 **불투명**하게 그린다. 반투명 상자는 키 색과 섞여 키어가 반쯤 빼거나 초록이 묻는다. 다른 화면(송출 화면, 미리보기, OBS)의 상자는 그대로다.
- 창은 "키 화면"이 켜져 있고 고른 모니터가 있는 동안 떠 있다. 자막이 숨김이어도 떠 있다(키어가 늘 키 색을 봐야 한다). 쇼가 꺼져 있어도 떠 있다.
- 창을 만들거나 옮기다 실패해도 본창과 송출은 영향을 받지 않는다(기록하고, 자막 탭의 안내 줄에 이유).

### 2.3 모니터 고르기

- 설정 창의 새 구획 "키 화면 (ATEM)": 모니터 목록(번호, 해상도, 주 모니터 표시)과 "쓰지 않음"(기본), 키 색(초록·검정), 한 줄 설명(이 모니터의 출력을 ATEM 입력에 꽂고 ATEM에서 키어를 켠다).
- 모니터는 Windows의 장치 이름(`\\.\DISPLAYn`)으로 저장한다.
- **뜨지 않는 경우**: 저장된 모니터가 지금 없다, 본창이 그 모니터에 걸쳐 있다, 그 모니터가 회중 송출 화면이거나 앱이 쓰는 다른 출력 화면(Axicultus의 무대(스테이지) 창이 열려 있는(또는 모니터를 기다리는) 모니터, Axicultuss의 가사 모니터와 미디어 모니터)이다. 이때 창은 닫히고(이미 떠 있었어도) 자막 탭의 안내가 이유를 말한다. 목록에서도 그런 모니터는 이유와 함께 고를 수 없게 표시한다. 모니터가 다시 맞으면 스스로 다시 뜬다.
  - 본창: 본창 사각형이 조금이라도 놓인 모니터는 모두 거절한다. 다만 가장자리 16 장치 화소는 빼고 본다. 최대화된 본창은 그 모니터 하나다(최대화된 창의 테두리는 DPI에 따라 옆 모니터로 8~20 화소 넘어가므로 사각형으로 보지 않는다). 어느 모니터에도 없으면 가운데에서 가장 가까운 모니터. 최소화된 본창은 되돌아올 자리로 본다: 보통 창은 Windows의 복원 사각형, 최대화에서 최소화된 창은 그 복원 사각형이 가장 많이 놓인 모니터. 본창이 아직 없을 때만 "본창 없음"이다. (Axicultuss는 단일 모니터 모드에서 쇼를 시작할 때 본창을 스스로 최소화한다.)
  - 출력 화면: 호스트가 출력 영역의 목록을 준다(영역마다 회중 송출인지 다른 출력인지). Axicultus는 열린 출력 창, 고른 출력 모니터에서 출력 창이 놓일 자리, 열린 무대 창(창이 모니터를 기다리는 동안은 고른 무대 모니터). 앱이 스스로 고른 무대 모니터는 무대 창을 열기 전에는 출력이 아니다. Axicultus의 미디어와 PowerPoint 쇼는 출력 모니터에 뜬다(§4). Axicultuss는 `DisplayInfo.Output`, `DisplayInfo.Lyrics`(쓰는 동안), 옵션의 미디어 모니터(`Gf.MediaOutputMonitorName`을 쇼와 같은 규칙 `MonitorLayout.ResolveMedia`로 푼 것), 지금 떠 있는 미디어 창의 모니터(항목이 따로 정할 수 있다).
- **언제 다시 보나**: 키 화면의 선택이 바뀔 때, 본창이 움직이거나 크기·상태가 바뀔 때(Axicultus: 창의 이벤트, Axicultuss: 200 ms 읽기), 앱의 출력이 바뀔 때(그 자리에서 한 번, 바뀜이 끝난 뒤 한 번 더). 모니터 구성이 바뀌면 창을 먼저 닫고, 앱이 새 구성을 읽은 뒤(Axicultus: 250 ms 기다림 뒤의 `RefreshDisplays`, Axicultuss: `RefreshMonitorLayout`) 앱이 알려 줄 때에만 다시 판단한다.
- **제자리**: 창은 볼 때마다 실제 자리를 모니터와 견주어 다르면 제자리로 돌린다. 창이 옮겨지거나 DPI가 바뀌면(창 자신의 `WM_WINDOWPOSCHANGED`·`WM_DPICHANGED`) 바로 다시 본다. 돌리지 못하면 닫고 이유를 말한다.
- **실패**: 실패는 기록하고 자막 탭에 이유를 말한다. 그 뒤로는 판단에 드는 것(키 화면의 선택, 모니터 목록, 본창이 걸친 모니터, 출력 영역)이 바뀔 때까지 창을 다시 만들지 않는다.
- 송출 화면이 어느 모니터인지는 호스트 앱이 안다. 공용 라이브러리는 키 화면을 만들 때 호스트에서 본창의 자리와 출력 영역의 목록을 함수로 받는다(`ICaptionHost`에는 키 화면 하나만 더했다. §4).

### 2.4 ATEM은 제어하지 않는다

키어의 종류·소스·세기와 켜기는 ATEM Software Control에서 한 번 맞추고 시작 상태로 저장한다. 앱은 키 색 화면만 낸다.

- 이유: 자막을 숨기면 화면이 키 색뿐이라 키어를 켜 둔 채로 두어도 아무것도 얹히지 않는다. 그래서 앱이 키어를 켜고 끌 필요가 없다. 이 PC에서 시험할 수 없는 프로토콜 작업도 생기지 않는다. USB·이더넷·연결 안 함 어느 쪽에서도 같다.
- 4번(PC 송출 화면)을 내보낼 때도 키 자막이 얹힌다. 내보낼 곳 "카메라"까지 켜 두면 4번에서는 자막이 두 번 그려지므로, 키 화면을 쓸 때는 "카메라"를 끈다(Axicultuss의 기본은 끔). 설정 창의 설명 줄에 적는다.

### 2.5 키 색

- 초록(기본): ATEM의 업스트림 키어를 크로마 키로. 악보 줄(흰 바탕의 검은 음표)과 어두운 글자·상자가 그대로 얹힌다.
- 검정: 다운스트림 키어나 업스트림 루마 키로. 검정에 가까운 것은 빠진다(악보의 검은 음표, 어두운 상자는 비친다). 흰·노란 글자만 쓰는 경우에 가장자리가 깨끗하다.
- 어느 쪽이 방송 PC의 화면에서 나은지는 실제 ATEM으로만 알 수 있다. 그래서 둘 다 고를 수 있게 한다.

### 2.6 키 화면 모니터에 다른 것이 보일 때

앱이 꺼지거나 죽으면 그 모니터에는 Windows의 바탕 화면이 보이고, ATEM의 키어가 켜져 있으면 그것이 방송에 얹힌다. 앱은 이를 막을 수 없다. 대응은 운영 설정이다(3의 점검표): 그 모니터의 바탕 화면을 키 색 단색으로, 작업 표시줄은 주 모니터에만, 그 모니터에 창과 아이콘을 두지 않는다. 설정 창의 설명 줄이 이를 한 줄로 말한다.

### 2.7 어디에 두나

창과 규칙(언제 뜨는지, 어느 모니터인지)은 `Axicultus.Captions`에 둔다. 두 앱은 자막을 시작·끝낼 때 그것을 만들고 닫는 만큼만 배선한다. Axicultuss의 `CameraCaptionWindow`(투명, 쇼 창 소유)와는 다른 창이다. 겹치는 부분이 있으면 함께 쓰되, 그 창의 동작은 바꾸지 않는다.

## 3. 시험할 수 없는 것과 사람이 확인할 것 (방송 PC, 순서대로)

1. 방송 PC의 어느 모니터가 ATEM 3번으로 가는지. 사용자가 알려 준 것(2026-11-29): HDMI가 넷이고 Windows에 모니터 넷으로 보이며, 케이블은 모두 꽂혀 있고 3번에도 꽂혀 있다. ATEM에서 3번을 누르면 아무것도 없다. 총괄의 해석: PC의 출력 하나가 이미 3번에 꽂혀 있고 지금은 빈 바탕 화면(또는 복제·꺼짐)이다. 확인: Windows 디스플레이 설정의 "식별"로 번호를 띄우고 ATEM에서 3번을 눌러 보이는 번호가 그 모니터다.
2. 그 모니터를 Windows에서 "디스플레이 확장", 1920x1080, 배율 100%. 그 모니터의 바탕 화면을 키 색 단색으로, 작업 표시줄은 주 모니터에만.
3. 앱의 자막 설정에서 키 화면 모니터를 고르고, 자막 탭에서 "키 화면"을 켠다. ATEM의 멀티뷰에서 3번이 초록(또는 검정)으로 가득 차 보이는지.
4. ATEM Software Control: 업스트림 키 1을 크로마로, 채움 소스 3번, 초록을 찍어 맞추고 On Air. (검정이면 다운스트림 키 1, 채움·키 소스 3번, 루마.) 시작 상태로 저장.
5. 카메라 1·2번에서 자막이 얹히는지: 글자 가장자리의 초록 번짐, 배경 상자, 악보 줄, 노란 글자. 자막을 숨기면 아무것도 남지 않는지.
6. 4번(PPT)에서 자막이 한 번만 보이는지(내보낼 곳 "카메라"는 끔).
7. 앱을 끄면 방송에 아무것도 얹히지 않는지(바탕 화면이 키 색이어야 한다). 마우스를 그 모니터로 넘기면 방송에 보인다는 것을 운영자가 아는지.
8. OBS(ATEM 웹캠 출력)에도 키 자막이 들어가므로 OBS의 자막 소스와 겹친다. OBS 쪽 내보내기를 끌지 정한다.

## 4. 구현 뒤 기록

### Phase 0 (2026-11-29, 구현 담당)

- 0.1 기준(바꾸기 전, 4bb1f03): Debug·Release 빌드 오류 0, 경고 1805. `dotnet test Axicultus.sln -c Debug`: Analyzers.Tests 20 통과, Axicultuss.Tests 593 통과/2 건너뜀, Axicultus.Tests 4150 통과/22 건너뜀/**1 실패**(`CaptionConsoleTests.AMouseClickLeavesSpaceToTheOnAirSwitch`). 그 테스트만 다시 돌리면 통과했고, 바꾼 뒤의 전체 실행에서도 통과했다. 재현하지 못해 원인을 찾지 못했다.
- 0.2 사실 대조(design 1·2):
  - `CaptionStyle`과 저장: 맞다. 기록 하나(`Color, Box, Camera, Obs, Sync, Lines, Score, Display, Preview`)를 `SetStyle`이 `caption-style.json`에 통째로 쓰고, 읽을 때는 `SettingsJson.Read`(항목마다, 못 읽는 항목만 기본값)와 `CaptionStyle.Parse`(범위 맞춤)를 거친다. `AudienceEnabled`·`ObsEnabled`·`ForObs`도 적힌 대로다.
  - `CameraCaptionView.Fit`: 맞다. 놓인 화면 크기에서 너비 88%, 아래 여백 5%, 글자 높이 5%. 배경 상자는 `LowerThirdArea.Background`가 `CaptionSession.CaptionBackground`(상자 켬 `#CC101010`, 끔 투명)에 묶여 그려진다. 이 브러시는 세션 하나에 하나라 송출 화면·미리보기·Axicultuss 카메라 자막 창이 같이 쓴다.
  - Axicultuss의 "카메라" 기본 끔(`FrmMain.NewCaptionSession`): 맞다.
  - 내보낼 곳 줄: `CaptionConsole.xaml`의 `LookRow`(WrapPanel) 안 가로 StackPanel(`내보낼 곳`, `ToCamera`, `ToObs`). 설정 창은 두 열의 카드. 맞다.
  - 자막을 시작·끝내는 곳: Axicultus는 세션이 앱에 하나(DI 싱글턴), 자막 탭(`CaptionConsole`)은 예배 순서마다 새로 만들어진다(`MainWindow.OpenCaptions`, `CaptionsEnded`). 끝은 본창이 닫힐 때다. Axicultuss는 `StartCaptions`(Form1_Load)와 `EndCaptions`(닫기, 시작 실패), 탭은 역시 예배 순서마다 새로 만든다.
  - 송출 영역(2.3): `ICaptionHost`에는 없다. Axicultus는 `MainViewModel.AudiencePlacement`(열린 출력 창의 자리, 닫혀 있으면 놓일 자리. 장치 화소)와 `IsOutputDisabled`("None"), Axicultuss는 `DisplayInfo.Output`(`Bounds`, `Enabled`. `Gf.LS_*`와 같은 값)이 이미 있다.
  - 남는 폭: 탭의 열은 최소 300 DIP(`Column MinWidth`). 체크 상자 셋을 한 줄(가로 StackPanel)에 두면 라이브러리 모양(Axicultuss)에서는 한국어 256.8, 영어 267.9 DIP(테스트), 244.4 DIP(Axicultuss 하네스)로 들어간다. 그러나 Axicultus는 앱의 컨트롤 테마(WPF UI)가 체크 상자에 최소 폭 120 DIP를 주어 줄이 446.4 DIP다(WPF 하네스). 지금의 둘(카메라, OBS)만으로도 300 DIP 열에서 OBS가 열 밖으로 나간다(테스트: 한국어 191.3~311.3 DIP. 아래 "고친 것").
  - design 1의 ATEM Mini Pro 사실은 코드와 관계없어 대조하지 않았다.
- 해석한 것(동작은 design 2 그대로):
  - "본창이 있는 모니터": 본창 사각형의 가운데가 있는 모니터(어느 모니터에도 없으면 가장 가까운 모니터. 설정 창을 놓는 `CaptionWindowPlacement.At`과 같은 규칙). 본창이 최소화되어 있으면 본창이 없는 것으로 본다(Windows가 최소화한 창을 모든 모니터 밖에 둔다). **리뷰 수정에서 바뀜**: 아래 "리뷰 수정"과 §2.3.
  - "회중 송출 화면인 모니터": 송출 영역(모니터 전체, 또는 수동 영역)이 한 화소라도 겹치는 모니터(가장자리만 닿는 것은 아님). 송출 "None"이면 송출 화면이 없다. Axicultus는 출력 창이 닫혀 있어도 놓일 자리로 본다. **리뷰 수정에서 바뀜**: 다른 출력 화면도 거절한다.
  - 창의 수명은 자막 탭이 아니라 세션을 따른다. 두 앱은 세션 옆에서 키 화면을 만들고 자막이 끝날 때 닫는다. 그래서 예배 순서가 바뀌어 탭이 새로 만들어질 때 창이 닫혔다 다시 뜨지 않는다.
  - 모니터를 다른 것으로 바꿔 고르면 켬·끔은 그대로다. "쓰지 않음"을 고르면 꺼진다.
  - 모니터의 번호는 장치 이름 `\\.\DISPLAYn`의 n이다. 저장된 이름의 모니터가 다른 자리나 해상도로 돌아오면 그 이름을 따라가고, Windows가 이름을 바꾸면 "없음"이다(다른 모니터로 옮겨 가지 않는다).
- 0.3 design 2의 동작을 바꿔야 할 것은 없었다.

### Phase 1 (2026-11-29, 구현 담당)

- 1.1 테스트를 먼저 썼다(`Axicultus.Tests/Shell/CaptionKeyScreenTests.cs`, 처음 31개). 모양만 있고 동작이 없는 껍데기(`Parse`가 새 항목을 버림, `KeyEnabled`는 늘 끔, 키 화면은 창을 만들지 않고 이유도 없음, 탭과 설정 창의 새 컨트롤은 연결 안 됨)로 빌드해 돌린 결과: 25개 실패, 6개 통과. 통과한 6개는 기록의 기본값만으로 참인 것(이전 설정 파일, 키 화면 항목이 없거나 못 읽는 파일 3가지)과 XAML 모양만 보는 줄 폭 2개(한국어·영어)다. 뒤에 1개를 더했다(설정 창의 모니터 목록이 열린 채 Esc: 고치기 전 실패를 보았다. 아래 "고친 것").
  - 고정한 것: 이전 `caption-style.json`은 끔·모니터 없음·초록이고 다른 항목은 그대로이며 파일을 다시 쓰지 않음, 새 항목을 하나씩 읽음(켬인데 모니터가 없거나 빈칸이면 끔, 초록·검정 밖의 색은 초록, 형이 틀린 항목은 그 항목만 기본값), 저장과 다시 읽기, 모니터 없이 켤 수 없음과 "쓰지 않음"이면 꺼짐, 고른 모니터 전체(작업 영역이 아님, 장치 화소)를 덮는 창과 키 색 바탕(WPF가 그린 구석의 화소까지)과 색 바꾸기, 창의 확장 스타일(활성화 안 됨, 마우스 통과, 도구 창, 맨 위, 레이어드)과 전경 창이 그대로, 뜨지 않는 세 경우와 그 이유 문구, 모니터가 없어지면 닫히고(창 핸들도 없어짐) 다른 모니터로 가지 않으며 돌아오면 다시 뜸, 본창이 오면 닫히고 가면 다시 뜸, 송출 영역의 일부만 겹쳐도 뜨지 않음과 송출 "None", 이유가 바뀔 때만 알림, 나가는 자막(글, 다음 쪽, 숨김·검은 화면·대기에서 빔, 악보 줄 그림), 키 화면에서만 상자 불투명(`#FF101010`, 세션과 송출 화면의 상자는 `#CC101010` 그대로, 상자 끔이면 투명), 자리와 크기(너비 88%, 아래 5%, 아래 가운데), 끄면 닫힘, 자막이 끝나면 닫히고 다시 뜨지 않음, 실패는 이유로 알리고 기록은 되풀이되는 동안 한 번, 다른 자막은 그대로. 탭: 체크 상자가 OBS 옆, 모니터가 없으면 꺼져 있고 툴팁이 설정에서 고르라고 말함(꺼진 상자에도 툴팁), 뜨지 않으면 안내 줄에 이유, 키 화면이 없는 호스트는 아무것도 보이지 않음, 설정 창의 목록("쓰지 않음" 먼저, 본창·송출 화면은 표시하고 고를 수 없음, 주 모니터 표시, 연결 안 된 저장 모니터도 표시하고 고른 채로), 색 고르기, 줄의 폭이 300 DIP 안(한국어·영어).
  - 모니터는 실제 모니터와 겹치지 않는 먼 좌표(-30000 부근)의 가짜 목록이고, 본창·송출 영역도 주입한다. 이 PC의 모니터, DPI, 시간 지연(Task.Delay)에 기대지 않는다(디스패처 유휴를 기다림).
- 1.2 `Axicultus.Captions`
  - `CaptionStyle`에 `Key`, `KeyMonitor`, `KeyColor`(`GreenKey` `#00FF00` 기본, `BlackKey` `#000000`)를 끝에 더했다. `Parse`와 `SetStyle`이 같은 규칙(`WithKey`)으로 맞춘다. `CaptionSession.KeyEnabled`(탭의 체크 상자가 묶임).
  - `CaptionScreen`에 장치 이름 `Name`(기본 "")을 더하고 `CaptionWindowPlacement.Screens()`가 채운다.
  - 새 `CaptionKeyScreen.cs`: `CaptionKeyScreen`(공개: 생성자 `(session, mainWindow, outputArea, failed)`, `Update()`, `Problem`, `Changed`, `Dispose()`. 내부: 모니터 목록 주입 생성자, `Window`, `Screens()`, `Refusal`, `Label`)과 `CaptionKeyWindow`(내부). 세션의 `Style` 바뀜과 `SystemEvents.DisplaySettingsChanged`를 스스로 따른다. 창은 Axicultuss `CameraCaptionWindow`처럼 HwndSource(팝업, 활성화 안 됨, 마우스 통과, 도구 창, 맨 위, 장치 화소)이지만 주인이 없고 바탕이 불투명한 키 색이다. 자리는 `DesktopPixels.Place`, 보이기는 `SetWindowPos(HWND_TOPMOST, …, SWP_NOACTIVATE|SWP_SHOWWINDOW)`. 상자는 이 창의 뷰에서만 불투명하게 다시 묶는다.
  - `ICaptionHost.KeyScreen`(가장 작은 하나): 호스트가 세션과 함께 만든 키 화면, 없으면 null. 탭은 만들어질 때 한 번 읽는다. 송출 영역은 `ICaptionHost`에 더하지 않고 앱이 키 화면을 만들 때 함수로 준다(키 화면이 탭보다 오래 살아서, 탭마다 새로 만들어지는 Axicultus의 호스트 객체에는 둘 수 없다).
  - 자막 탭(`CaptionConsole.xaml`, `CaptionConsole.Operator.cs`): 내보낼 곳 줄에 "키 화면" 체크 상자(`ToKey`), 상태 줄 아래 안내 줄(`KeyStatus`, 이유가 있을 때만). 내보낼 곳 줄은 가로 StackPanel에서 WrapPanel(`DestinationRow`)로 바꿨다: 좁은 열에서는 상자가 열 밖으로 나가지 않고 다음 줄로 간다. 설정 창(`CaptionSettingsWindow.xaml`) 오른쪽 열 카메라 카드 아래에 "키 화면 (ATEM)" 카드(`KeyScreenCard`: 설명, 모니터 목록 `KeyMonitors`, 키 색 `KeyGreen`/`KeyBlack`, 바탕 화면·작업 표시줄·"카메라" 끄기를 말하는 설명 줄). 목록은 설정 창을 열 때마다 지금의 모니터로 채운다.
  - 문구: `CaptionConsole(.ko).resx`에 7개, `CaptionSettingsWindow(.ko).resx`에 13개.
- 1.3 배선
  - Axicultus: `MainWindow.KeyScreen.cs`. 처음 자막 탭을 열 때(`OpenCaptions`) 한 번 만들어 호스트(`MainViewModelCaptionHost`의 새 선택 인자 `keyScreen`)에 주고, 본창이 닫히면 닫는다. 본창·송출 영역·다시 보는 때는 리뷰 수정에서 바뀌었다(아래). `Update`는 본창의 `LocationChanged`·`SizeChanged`·`StateChanged`와 뷰모델의 `AudiencePlacement`·`SelectedOutputDisplay`·`OutputMonitorCaption` 알림에서.
  - Axicultuss: `FrmMain.Captions.cs`의 `StartKeyScreen`. `StartCaptions`에서 세션 바로 뒤에 만들어 `WinFormsCaptionHost.KeyScreen`에 넣고, `EndCaptions`에서 닫는다. 본창·송출 영역은 리뷰 수정에서 바뀌었다(아래). `Update`는 호스트의 200 ms 읽기(`Polled`)마다(꺼져 있으면 스타일만 보고 끝난다).
  - 모니터 목록은 두 앱 모두 라이브러리의 `CaptionWindowPlacement.Screens()`(WinForms `Screen.AllScreens`, 장치 화소).
- 고친 것(이전부터 있던 문제): Axicultus에서 탭이 가장 좁을 때(열 300 DIP) 내보낼 곳 줄의 "OBS" 상자가 열 밖으로 나갔다(앱 테마의 체크 상자 최소 폭 120 DIP). 줄을 WrapPanel로 바꿔 고쳤다. 테스트 `TheDestinationsStayInTheLeastColumn`(한국어·영어, 상자 최소 폭 0과 120): 가로 StackPanel로 되돌리면 최소 폭 120의 두 경우가 실패한다(한국어 OBS 191.3~311.3, 영어 180.9~300.9 DIP / 열 300).
- 고친 것(이 변경의 것): 설정 창의 Esc는 열린 목록만 닫는다(`OnSettingsKey`의 목록에 `KeyMonitors`를 더함). 더하기 전에는 모니터 목록이 열린 채 Esc를 누르면 자막이 숨었다(새 테스트 `EscWithTheMonitorListOpenOnlyClosesIt`가 고치기 전 실패).
- 1.4 하네스(두 앱의 `captiontab`에 키 화면 확인을 더함: `tools/AxicultussHarness/KeyScreenChecks.cs`, `tools/AxicultusHarness/KeyScreenChecks.cs`, 그리고 Axicultuss `CaptionTabPhase.cs`의 가장 좁은 폭 단계):
  - Axicultuss `captiontab` `a053p1b-captiontab`: 드라이버 종료 0, PASS 64 / FAIL 0, 실제 폴더·레지스트리 모두 unchanged. 사본은 키 화면 꺼짐·모니터 없음, 체크 상자는 꺼져 있고 툴팁이 설정을 말함, 키 창 없음. 가장 좁은 폭(탭 열 320 DIP)에서 세 상자가 열 안(키 화면 상자 끝 228.4 DIP). 설정 창 목록 "쓰지 않음 | 2: 3440 × 1440 (주 모니터) (송출 화면) | 1: 2560 × 1440 (본창)"(둘 다 고를 수 없음). 이 PC의 모니터 둘이 송출 화면과 본창이라 키 화면을 모니터에 띄우는 확인은 하지 않았다(NOTE).
  - Axicultus `captiontab` `a053p1-captiontab`: 종료 0, PASS 32 / FAIL 0, 실제 폴더 unchanged, PowerPoint 전후 0. 이 사본은 송출 모니터가 본창과 같은 DISPLAY1이라 주 모니터 DISPLAY2(3440×1440)가 비어 있어, 키 화면을 그 모니터에 약 1초 띄웠다: 창 자리 = 모니터 전체(0,0,3440,1440), 전경 창과 키보드(Surface) 그대로, 화면 캡처의 구석 화소 `#00FF00`, 자막은 불투명 상자와 함께 아래 가운데. 끈 뒤 창 없음. 이 단계에서 WPF 안의 첫 예외 하나(`Win32Exception (1400): Invalid window handle`)가 창을 닫을 때 기록되었다(WPF가 스스로 잡음, 창은 닫힘). 화면 밖에 띄운 단위 테스트에서는 생기지 않아 원인을 찾지 못했다.
  - Axicultuss `smoke`: 실행하지 못했다. 바로 앞의 `captiontab`이 띄운 숨은 PowerPoint가 아직 끝나기 전이라 하네스의 보호 검사가 거부했다(`GUARD: PowerPoint is running (#67564); close it first; not launching`, 종료 15). 그 PowerPoint는 잠시 뒤 스스로 끝났다. 규칙대로 다시 돌리지 않고 멈췄다.
  - 그림: `%LOCALAPPDATA%\AxicultussHarness\logs\a053p1b-captiontab-key-row.png`, `…-key-row-least-width.png`, `…-key-settings.png`, `…-key-settings-section.png`; `%LOCALAPPDATA%\AxicultusHarness\logs\captiontab-key-row.png`, `captiontab-key-settings.png`, `captiontab-key-settings-section.png`, `captiontab-key-screen.png`(키 화면 모니터의 화면 캡처).
- 빌드와 테스트(마지막 코드): Debug·Release(`--no-incremental`) 오류 0, 경고 1805(바꾸기 전과 같음). `dotnet test Axicultus.sln -c Debug`: Analyzers.Tests 20, Axicultuss.Tests 593 통과/2 건너뜀, Axicultus.Tests 4185 통과(4151 + 34)/22 건너뜀, 실패 0. openspec validate 통과.
- 확인하지 못한 것: ATEM의 키 결과(가장자리, 색, 지연)와 design 3의 모든 항목(방송 PC). 실제 마우스·키보드로 키 화면을 켰을 때(하네스는 세션의 설정을 바꿈). Axicultuss에서 키 화면이 모니터에 뜨는 것(이 PC에 남는 모니터가 없음). 모니터를 실제로 뽑았다 꽂는 것(테스트는 목록을 바꿔 `Update`를 부름; `DisplaySettingsChanged`에서 `Update`가 불리는 것은 확인하지 않음). 100%가 아닌 배율의 모니터. 새 레이어드 창이 처음 그려지기 전의 한 프레임(코드의 shortcut 주석).
- design과 다른 점: 2.3의 "본창이 다른 모니터로 옮겨질 때 다시 본다" 외에, 설정 창의 목록 표시(고를 수 없음)는 설정 창을 열 때의 상태다. 창이 열린 채 본창을 옮기면 목록 표시는 다음에 열 때 바뀐다(키 화면 자체는 바로 따른다).

### 리뷰 수정 (2026-11-29, 구현 담당. 적대적 리뷰의 지적을 총괄이 정한 대로. 테스트를 먼저 쓰고 고치기 전에 실패를 보았다)

새 테스트를 새 모양(출력 영역 목록, 디스플레이 감시 주입, `Placer`, `WindowsMade`, `OutputChanged`·`DisplaysRead`)에 예전 동작만 넣은 코드로 먼저 돌렸다: Axicultus.Tests의 새·바뀐 테스트 중 15개 실패, Axicultuss.Tests의 새 4개 중 2개 실패. 아래의 "고치기 전 실패"는 그 실행이다.

1. 최소화된 본창: `CaptionWindowPlacement.Main(handle)`(새, `Axicultus.Captions/CaptionWindowPlacement.cs`)이 최소화된 창은 `GetWindowPlacement`의 복원 사각형(작업 공간 좌표를 화면 좌표로)으로, 창이 없으면 null로 준다. 두 앱 모두 이것을 쓴다(Axicultus `MainWindow.KeyScreen.cs`, Axicultuss `FrmMain.MainFormArea(Form)`). `Axicultus.Win32/NativeMethods.txt`에 `GetWindowPlacement`를 더했다. 테스트 `AMinimizedMainWindowCountsWhereItComesBack`(화면 밖에 둔 창을 활성화 없이 최소화: 고치기 전 실패, Windows가 둔 자리 0,1346,199,34를 돌려줌), Axicultuss `TheMainFormsAreaIsReadFromItsWindow`.
2. 본창 규칙: 본창 사각형을 가장자리 16 장치 화소만큼 줄여 조금이라도 겹치는 모니터는 모두 거절, 어느 모니터에도 없으면 가운데에서 가장 가까운 모니터(`CaptionKeyScreen.Refusal`). 테스트 `TheMainWindowRefusesEveryMonitorItLiesOn`(두 모니터에 걸친 창은 둘 다, 최대화된 창의 11 화소 테두리는 아님, 40 화소 넘어가면 거절, 모든 모니터 밖이면 가장 가까운 것: 고치기 전 실패).
3. 제자리: 볼 때마다 창의 실제 사각형을 모니터와 견주어 다르면 돌리고, 돌린 뒤에도 다르면 닫고 "KeyNotInPlace"를 말한다(`CaptionKeyWindow.Show`). 창의 `WM_WINDOWPOSCHANGED`·`WM_DPICHANGED`에서 한 번 다시 본다(`Moved` → 큐에 한 번). 테스트 `AWindowMovedByAnythingElseIsPutBack`(`SetWindowPos`로 옮긴 뒤 `Update`로, 그리고 아무것도 부르지 않고 유휴만 기다려도 돌아옴: 고치기 전 실패), `AWindowThatCannotBePutBackIsClosed`(고치기 전 실패).
4. 다른 출력 화면: 출력 영역은 `CaptionOutputArea(Rect, Congregation)`의 목록이다. 회중이 아닌 영역은 이유 "KeyOnOtherOutput"(앱의 다른 출력 화면: 무대·가사 모니터)과 목록 표시 "(다른 출력 화면)". Axicultus: `MainViewModel.OutputAreas`(열린 출력 창, 고른 출력 모니터에서의 자리, 열린 무대 창, 고른 무대 모니터). Axicultuss: `FrmMain.OutputAreas(DisplayInfo.Output, DisplayInfo.Lyrics)`. 두 앱에서 확인한 다른 전체 화면 출력은 Axicultus의 무대(스테이지, `PreviewWindow`) 모니터, Axicultuss의 가사 모니터다. **코드 리뷰에서 틀림**: "미디어는 송출 모니터에 뜬다"는 Axicultuss에서 틀렸다(아래 "코드 리뷰 수정" 3). 테스트 `AnotherOutputScreenOfTheAppIsRefused`, `TheSettingsListMarksTheAppsOtherOutputs`, `TheOutputAreasAreTheAudienceAndTheStage`(Axicultus), `TheOutputAreasAreTheShowAndTheLyricsMonitor`(Axicultuss) — 넷 모두 고치기 전 실패.
5. 낡은 출력 영역: (a) Axicultus의 출력 영역은 `IsOutputDisabled` 대신 고른 출력 모니터(`SelectedOutputDisplay`)를 읽는다. 이 값은 바뀜의 첫 알림 때 이미 새 값이라, 그 알림에서 판단해도 새 모니터를 거절하고 출력 창이 옮겨지기 전에 닫는다. 테스트 `TheFirstNoticeOfAnOutputChangeReadsTheNewMonitor`(저장된 출력 "None"에서 모니터를 고를 때 첫 알림의 영역: 고치기 전 실패). 앱의 출력 바뀜 알림은 `OutputChanged()`로 가서 그 자리에서 한 번, 큐의 일이 끝난 뒤 한 번 더 판단한다(`AnOutputChangeIsJudgedAgainOnceSettled`: 고치기 전 실패). (b) 디스플레이 설정이 바뀌면 키 화면은 그 자리에서 창을 닫고, 앱이 새 구성을 읽은 뒤 `DisplaysRead()`를 부를 때까지 다시 띄우지 않는다(시간을 짐작해 기다리지 않는다). Axicultus는 250 ms 기다림 뒤의 `RefreshAfterDisplayChange`에서 `RefreshDisplays` 다음에, Axicultuss는 `OnMonitorSettingsChanged`의 `RefreshMonitorLayout` 다음에(둘 다 `finally`) 부른다. 테스트 `ADisplayChangeClosesTheWindowUntilTheAppHasReadTheDisplays`(고치기 전 실패), 소스 순서 테스트 `AfterReadingTheDisplaysTheAppTellsTheKeyScreen`(Axicultus), `AfterReadingTheMonitorsTheFormTellsTheKeyScreen`(Axicultuss) — 둘 다 고치기 전 실패.
6. 실패 가두기: `Changed`의 처리기 예외, 창 닫기의 예외, 디스플레이 감시의 시작·끝 예외를 잡아 기록한다. `Update`, `OutputChanged`, `DisplaysRead`, `Dispose`, 세션·디스플레이·창 이동 처리기는 던지지 않는다. 테스트 `AListenerThatThrowsDoesNotEscape`(고치기 전 실패: `SetStyle`에서 예외가 나왔다).
7. 실패 되풀이: 보이기에 실패하면 그때의 판단 재료(키 화면 선택, 모니터 목록과 자리, 본창이 걸친 모니터, 출력 영역)를 적어 두고, 그것이 바뀔 때까지 창을 다시 만들지 않는다(같은 실패의 기록도 한 번). 테스트 `AfterAFailureItIsTriedAgainOnlyWhenSomethingChanged`(같은 모니터 안의 본창 이동은 다시 하지 않음, 본창의 모니터·출력·색·모니터 목록이 바뀌면 다시 함: 고치기 전 실패).
8. 설정 창의 설명 줄에 한 문장을 더했다(키 색은 자막 글자 색과 다르게: 검정 키에 검은 글자, 초록 키에 연두 글자는 함께 빠진다). 한국어·영어.
9. 살아남던 돌연변이: 가짜 남는 모니터의 작업 영역을 바깥 영역과 다르게, 배율을 1.5로 했다(창은 바깥 영역 그대로, 장치 화소). 디스플레이 감시를 주입할 수 있게 해 처리기의 동작과 `Dispose`의 감시 끝을 본다(5b의 테스트). `KeyEnabled` 바뀜 알림: 설정 창에서 "쓰지 않음"을 고르면 탭의 체크 상자가 풀린다(`NotUsedClearsTheTabsCheckBox`: 알림을 지운 코드로 돌리면 실패함을 보았다). 가장 가까운 모니터(2의 테스트). 앱 배선: Axicultus `MainWindow.FollowKeyScreen`(창 이동·크기·상태, 뷰모델의 출력 알림; 끊은 뒤에는 보지 않음) 테스트 `TheKeyScreenLooksAgainWhenTheMainWindowOrTheOutputsChange`(예전에도 있던 동작이라 고치기 전에도 통과), Axicultuss `FrmMain.FollowPolls` 테스트 `EachPollMakesTheKeyScreenLookAgain`(같음), 그리고 1·4·5의 테스트.
10. 하네스: 남는 모니터는 하네스가 스스로 고른다(본창의 사각형, 앱의 출력·무대 창과 고른 출력·무대 모니터, Axicultuss는 `DisplayInfo.Output`·`Lyrics`와 `Gf.LS_*`의 어느 부분도 없는 모니터. 제품의 `Refusal`은 기록에만). 띄워 두는 시간은 약 0.6초 기다림과 확인·캡처(1.5초 안), 끄기는 `finally`. Axicultus 하네스의 `Keep.Add(console.Settings)`를 try/finally 안에 넣었다.
11. 테스트 주석의 한국어 명세 인용을 영어로 바꿨다. 영어 목록 표시 "(main)" → "(primary)". 내보낼 곳 상자의 사이 띄움을 각 상자의 오른쪽으로 옮겨, 줄이 넘어가도 새 줄이 왼쪽 끝에서 시작한다(`TheDestinationsStayInTheLeastColumn`에 확인을 더함: 예전 왼쪽 띄움 12 DIP로 되돌리면 상자 최소 폭 120의 두 경우가 실패함을 보았다).
12. 기준 실행의 불안정 테스트 `CaptionConsoleTests.AMouseClickLeavesSpaceToTheOnAirSwitch`: 실패를 다시 보지 못했다. 시도한 것: 리뷰 수정 뒤의 Debug 빌드로 `CaptionConsoleTests` 전체(부분 클래스 전부, 197개)를 그냥 15번, 그리고 128개의 바쁜 실행 공간(한 pwsh 프로세스의 `ForEach-Object -Parallel` 무한 루프)을 띄운 채 15번 돌렸다: 30번 모두 196 통과/1 건너뜀, 그 테스트는 매번 통과. 부하 중의 실행 시간(2분 4초)이 부하 없을 때(2분 3초)와 거의 같아, CPU가 실제로 얼마나 바빴는지는 재지 않았다. 그 밖에 `dotnet test Axicultus.sln` 전체를 기준 실행 뒤 세 번 더 돌려 모두 통과했다. 기준 실행에서 실패했을 때의 메시지는 남기지 못했다(출력을 줄여 걸렀다). 짐작(확인 안 됨): 전체 실행에서는 Axicultuss.Tests가 같은 때에 다른 프로세스에서 창을 띄우고 활성화한다. 이 테스트는 논리 포커스를 보지만 클릭 뒤의 `ReleaseFocus`가 키보드 포커스를 쓰므로 그 영향을 받을 수 있다. 원인을 찾지 못해 테스트와 제품은 그대로 두었다.
- 손대지 않기로 한 것(총괄 결정):
  - 창을 닫을 때의 `Win32Exception (1400)`: WPF의 UI 자동화 피어가 데스크톱의 자동화 클라이언트가 이름을 물을 때 없어진 HWND로 `GetWindowText`를 부르다 던지고 스스로 잡는다. 밖으로 나오지도, 창을 남기지도 않는다.
  - 창이 뜬 첫 프레임에는 그 자리에 있던 것(바탕 화면)이 보인다: 레이어드 창의 성질. 운영 점검표가 그 모니터의 바탕 화면을 키 색으로 하라고 한다.
  - 키 화면이 떠 있는 동안 자막이 바뀔 때마다 `CameraCaptionView`의 맞춤이 한 번 더 돈다.
  - 이전 빌드가 `caption-style.json`을 다시 쓰면 키 화면 항목이 빠진다.
- 앞의 Phase 1 Axicultus 하네스(`a053p1-captiontab`)에서 키 화면을 띄운 DISPLAY2는 그 사본의 무대(스테이지) 모니터였다. 예전 규칙이 무대 화면을 몰랐기 때문이다(4에서 고침). 이번 실행에서는 그 모니터를 무대 화면으로 거절했다.
- 하네스(마지막 코드, 화면 켜짐, 격리 사본):
  - Axicultuss `captiontab` `a053r-captiontab`: 드라이버 종료 0, PASS 64 / FAIL 0, 실제 폴더·레지스트리 모두 unchanged. 가장 좁은 폭에서 세 상자 모두 열 안(320 DIP 열, 키 화면 상자 끝 228.4). 목록 "2: 3440 × 1440 (주 모니터) (송출 화면) | 1: 2560 × 1440 (본창)". 남는 모니터 없음(본창이 최대화되어 DISPLAY1에, 그 테두리가 DISPLAY2로 9 화소 넘어감 3431,-9; 송출 440,0,2560,1440; 가사 모니터 3440,0,2560,1440): 키 화면을 모니터에 띄우지 않았다. 실행 뒤 `LEFTOVER POWERPNT`(그 실행이 띄운 것)는 5초 안에 스스로 끝났다.
  - Axicultuss `smoke` `a053r-smoke`: 그 PowerPoint가 끝난 뒤 실행, 종료 0, 실제 폴더·레지스트리 모두 unchanged.
  - Axicultus `captiontab` `a053r-captiontab`: 종료 0, PASS 29 / FAIL 0(앞 실행의 32에서 모니터에 띄운 3개가 빠짐), 실제 폴더 unchanged, PowerPoint 전후 0. 목록 "2: 3440 × 1440 (primary) (other output screen) | 1: 2560 × 1440 (main window)". 남는 모니터 없음(DISPLAY2는 무대 모니터, DISPLAY1은 본창과 송출).
  - 그림: `%LOCALAPPDATA%\AxicultussHarness\logs\a053r-captiontab-key-row.png`, `…-key-row-least-width.png`, `…-key-settings.png`, `…-key-settings-section.png`; `%LOCALAPPDATA%\AxicultusHarness\logs\captiontab-key-row.png`, `captiontab-key-settings.png`, `captiontab-key-settings-section.png`.
- 빌드와 테스트(리뷰 수정 뒤): Debug·Release `--no-incremental` 오류 0, 경고 1805. `dotnet test Axicultus.sln -c Debug`: Analyzers.Tests 20, Axicultuss.Tests 597 통과(593 + 4)/2 건너뜀, Axicultus.Tests 4200 통과(4185 + 15)/22 건너뜀, 실패 0. openspec validate 65개 통과.
- 여전히 확인하지 못한 것: 앞의 목록과 같고, 이번에는 두 앱 모두 남는 모니터가 없어 키 화면을 실제 모니터에 띄운 확인이 없다(앞 실행의 DISPLAY2 확인은 예전 규칙에서였다). 실제 디스플레이 구성 바뀜(케이블 뽑기)과 실제 DPI 바뀜에서 창이 닫혔다 다시 뜨고 제자리로 돌아오는 것은 테스트의 주입과 `SetWindowPos`로만 보았다.

### 코드 리뷰 수정 (2026-11-29, 구현 담당. `/code-review`의 8가지를 총괄이 정한 대로. 테스트를 먼저 쓰고 고치기 전에 실패를 보았다)

고치기 전 실행: 새 테스트 중 Axicultus.Tests 8개(`AfterAFailureOffAndOnTriesAgainAndTellsWhy`, `AfterAFailureARefusalThatEndsTriesAgain`, `AWindowClosedFromOutsideIsMadeAgain`, `AClosedWindowLetsGoOfTheSession`, `AMaximizedMainWindowIsItsMonitor`, `TheWheelOverTheClosedMonitorListDoesNotPick`, `PassingNotUsedAndBackKeepsTheKeyScreenOn`, `AChosenStageDisplayCountsOnlyWhileTheStageIsOpen`)와 Axicultuss.Tests 1개(`TheMediaMonitorsAreOtherOutputs`)가 실패했다. 고친 뒤 모두 통과.

1. 실패가 남는 문제: 실패는 그때의 판단 재료와 그때 말한 이유를 함께 적어 둔다(`CaptionKeyScreen.cs` 160~215 `Judge`, 185). 꺼짐·디스플레이 기다림·거절로 판단을 떠나면 그 기록을 지운다(`Succeeded`, 211). 그래서 운영자가 껐다 켜거나 거절의 조건이 사라졌다 돌아오면 새로 시도하고, 같은 재료의 실패는 언제나 그 실패의 이유를 말한다(이유가 비거나 낡지 않는다). 테스트 `AfterAFailureOffAndOnTriesAgainAndTellsWhy`, `AfterAFailureARefusalThatEndsTriesAgain`.
2. 무대 화면: Axicultus의 `MainViewModel.OutputAreas`는 무대 창이 열려 있을 때만, 또는 창이 모니터를 기다리는 동안 고른 무대 모니터를 센다(`MainViewModel.cs` 349). 기본 옵션(`StagePreferSecondary`)에서 앱이 스스로 고른 무대 모니터는 더 이상 거절되지 않는다. 무대 창을 열면 `IsStageMonitorOpen` 알림(`OnPreviewChanged`)으로 `FollowKeyScreen`이 `OutputChanged`를 불러 그 자리에서 닫는다. 테스트 `AChosenStageDisplayCountsOnlyWhileTheStageIsOpen`(가짜 모니터 셋, 앱이 무대 모니터를 고른 상태에서 그 모니터에 키 화면이 뜨고, 무대 창을 열면 바로 닫히고 이유 "다른 출력 화면", 닫으면 다시 뜸). 남는 것: 무대 창이 먼저 옮겨지고 같은 호출 안에서 키 화면이 닫힌다(무대 서비스가 키 화면보다 먼저 알림을 받는다).
3. 미디어 화면: Axicultuss는 미디어 창을 항목의 모니터나 옵션의 `Gf.MediaOutputMonitorName`(`MonitorLayout.ResolveMedia`, `FrmLaunchShow.cs` 371~373)에 둔다. 출력 영역에 (a) 옵션의 미디어 모니터(쇼와 같은 `ResolveMedia`로 푼 것, `FrmMain.Captions.cs` 441 `MediaMonitor`)와 (b) 지금 떠 있는 미디어 창의 자리(`FrmLaunchShow.LiveMediaArea`, 읽기 전용, `FrmLaunchShow.cs` 83)를 다른 출력으로 더했다(`FrmMain.Captions.cs` 428 `OutputAreas`; 송출과 같은 자리는 송출로 센다). 미디어가 시작·끝날 때는 호스트의 200 ms 읽기(`Polled` → `Update`)가 본다: 미디어 창이 키 화면 모니터에 뜨면 길어야 한 번의 읽기(200 ms) 동안 키 화면이 그 위에 있다. 테스트 `TheMediaMonitorsAreOtherOutputs`. Axicultus를 코드로 다시 보았다: 파일 미디어는 출력 모니터에서 재생된다(`MainViewModel.cs` 5799: `PlayerDisplay = _output.Current.Display ?? SelectedOutputDisplay …`), 캡처 장치에 모니터가 정해져 있으면 출력 창 자체를 그 모니터로 옮긴다(`MainViewModel.cs` 6010 `OpenAssignedMediaDisplay`, 출력 영역으로 센다), 송출 PowerPoint 쇼는 출력 모니터의 자리에 놓인다(`PowerPointSlideShowControl.cs` 189). 그래서 Axicultus에는 더할 것이 없다.
4. 모니터 목록: 닫힌 목록 위의 휠은 고르지 않고 설정 창을 스크롤한다(`CaptionConsole.Operator.cs` 299 `ScrollPastMonitors`). 설정 창을 연 동안 "쓰지 않음"을 지나 다른 모니터를 고르면, 지나기 전에 켜져 있던 키 화면을 다시 켠다(287 `KeyMonitorPicked`; 설정 창을 열 때 잊는다). 테스트 `TheWheelOverTheClosedMonitorListDoesNotPick`(닫힌 목록의 휠은 처리됨, 열린 목록은 목록의 것), `PassingNotUsedAndBackKeepsTheKeyScreenOn`(꺼져 있던 경우는 꺼진 채). 휠의 실제 선택 바뀜(키보드 포커스가 있는 닫힌 목록)은 테스트 창이 활성화되지 않아 재현하지 않았다: 테스트는 휠이 목록에 닿지 않음(처리됨)을 본다.
5·6. 최대화된 본창: `CaptionWindowPlacement.Main`은 최대화된 창이면 그 창의 모니터(`Screen.FromHandle`), 최대화에서 최소화된 창(`WPF_RESTORETOMAXIMIZED`)이면 복원 사각형이 가장 많이 놓인 모니터(`Screen.FromRectangle`, `MonitorFromRect`)의 바깥 영역을 준다(`CaptionWindowPlacement.cs` 67, 79). 보통 창의 16 화소 여유는 그대로. 테스트 `AMaximizedMainWindowIsItsMonitor`: 테두리 있는 테스트 창을 보이지 않게(레이어드 알파 0, 마우스 통과, 활성화 안 됨) 잠깐 최대화하면 이 PC의 주 모니터를 덮는다. 고치기 전 결과 -9,-9,3458,1398(테두리 9 화소가 넘어감), 고친 뒤 그 모니터 0,0,3440,1440. 최대화에서 최소화한 뒤도 같다. 순수 규칙 테스트는 그대로.
7. 밖에서 없어진 창: 창의 HWND가 없어졌으면 없는 창으로 보고 같은 판단에서 새로 만든다(`CaptionKeyScreen.cs` 188, `CaptionKeyWindow.Alive` 328). HwndSource가 스스로 정리되면(`Disposed`, 324) 한 번 다시 본다. 테스트 `AWindowClosedFromOutsideIsMadeAgain`(`WM_CLOSE`를 보내면 유휴 뒤 저절로, 그리고 `Update`에서 새 창이 모니터 위에; 고치기 전: 창이 없어지고 실패가 남음).
8. 닫은 창: `CaptionKeyWindow.Close`가 뷰의 `DataContext`와 상자 바탕의 바인딩을 먼저 지운다(374). 테스트 `AClosedWindowLetsGoOfTheSession`.
- 하네스(마지막 코드, 격리 사본, 실행 사이마다 그 전 실행이 남긴 PowerPoint가 스스로 끝나기를 기다림): Axicultuss `captiontab` `a053cr-captiontab` 드라이버 종료 0, PASS 64 / FAIL 0, 실제 폴더·레지스트리 모두 unchanged; Axicultuss `smoke` `a053cr-smoke` 종료 0, 모두 unchanged; Axicultus `captiontab` `a053cr-captiontab` 종료 0, PASS 29 / FAIL 0, unchanged, PowerPoint 전후 0. 목록: Axicultuss "2 (주 모니터) (송출 화면) | 1 (본창)", Axicultus "2 (primary) | 1 (main window)"(DISPLAY2는 앱이 스스로 고른 무대 모니터이고 무대 창은 닫혀 있어 이제 고를 수 있다). 두 하네스 모두 하네스 자신의 판단으로 남는 모니터가 없어(하네스는 고른 무대 모니터도 피한다) 키 화면을 모니터에 띄우지 않았다.
- 빌드와 테스트(코드 리뷰 수정 뒤): Debug·Release `--no-incremental` 오류 0, 경고 1805. `dotnet test Axicultus.sln -c Debug`: Analyzers.Tests 20, Axicultuss.Tests 598 통과/2 건너뜀, Axicultus.Tests 4208 통과/22 건너뜀, 실패 0. openspec validate 65개 통과.

### 총괄 검증 (2026-11-29, 총괄이 직접)

- 리뷰: 적대적 리뷰(구현자와 다른 에이전트)의 지적 12가지와 `/code-review`의 8가지를 모두 고쳤다(위 두 절). `/code-review`의 지적 중 1·3·7은 총괄이 코드에서 확인했고, 2·4·5·6은 구현 담당이 코드에서 확인한 뒤 고쳤다.
- 코드를 읽음: `CaptionKeyScreen.cs`(`Judge`, 실패 기록, 밖에서 없어진 창), `CaptionWindowPlacement.Main`, 두 앱의 출력 영역(`MainViewModel.OutputAreas`, `FrmMain.OutputAreas`·`MediaMonitor`·`FrmLaunchShow.LiveMediaArea`), 자막 탭의 모니터 목록 배선, `CaptionStyle.WithKey`. 줄바꿈 흠 두 곳만 총괄이 고쳤다(동작 변화 없음). 바꾸지 않기로 한 곳(`Axicultus.Atem`, `FrmMain.Designer.cs`, `ObsConnection.cs`)은 변경이 없고, `FrmLaunchShow.cs`는 읽기 전용 속성 한 줄뿐이다.
- 빌드: Debug·Release `--no-incremental` 오류 0, 경고 1805(늘지 않음). 줄바꿈을 고친 뒤 두 구성을 다시 빌드, 오류 0.
- 테스트: `dotnet test Axicultus.sln -c Debug` Analyzers.Tests 20, Axicultuss.Tests 598 통과/2 건너뜀, Axicultus.Tests 4208 통과/22 건너뜀, 실패 0. openspec validate 65개 통과.
- 하네스(격리 사본, 실행 사이에 PowerPoint가 스스로 끝나기를 기다림): Axicultuss `captiontab`(`a053v-captiontab`) 종료 0, PASS 64 / FAIL 0; Axicultuss `smoke`(`a053v-smoke`) 종료 0; Axicultus `captiontab`(`a053v-captiontab`) 종료 0, PASS 29 / FAIL 0. 세 번 모두 실제 폴더와 레지스트리 unchanged, 가드 거절 없음.
- 그림을 봄: Axicultuss 설정 창의 "키 화면 (ATEM)" 구획(모니터 "쓰지 않음"), 가장 좁은 폭의 내보낼 곳 줄(카메라·OBS·키 화면 셋이 한 줄, 키 화면은 모니터를 고르기 전이라 흐림), Axicultus 설정 창의 영어 구획과 내보낼 곳 줄.
- 확인하지 못한 것: 마지막 코드로 키 화면을 실제 모니터에 띄운 것(이 PC에는 남는 모니터가 없다. 창을 만들고 제자리에 두는 것은 테스트가 실제 창으로 본다), 실제 케이블 뽑기와 DPI 바뀜, 250% 모니터, 닫힌 모니터 목록 위의 실제 휠, 실제 마우스·키보드, ATEM의 키 결과 전부(§3).

## 5. 위험과 대응


- 키 화면 창이 운영자의 화면이나 회중 화면을 덮는다 → 2.3의 뜨지 않는 경우. 테스트로 고정한다.
- 창이 포커스를 가져가 예배 중 키가 먹지 않는다 → 활성화되지 않는 창. 하네스에서 창이 뜬 뒤 키보드가 있던 자리에 있는지 본다.
- 바탕 화면이 방송에 얹힌다 → 2.6.
- 모니터를 뽑거나 Windows가 모니터 번호를 바꾼다 → 저장된 이름의 모니터가 없으면 뜨지 않고 이유를 말한다. 다른 모니터로 옮겨 가지 않는다.
- 배율이 100%가 아닌 모니터 → 창은 장치 화소로 모니터를 덮고, 자막은 `Fit`이 WPF 단위의 크기로 맞춘다(Axicultuss의 카메라 자막 창과 같은 방식).
