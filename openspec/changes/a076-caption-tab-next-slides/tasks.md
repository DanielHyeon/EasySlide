# a076 tasks

## 1. Axicultuss
- [x] 1.1 축소판 줄과 손잡이를 송출 열 전체의 아래(다음 항목 줄 바로 위)로 옮긴다. 라이브 탭에서 보이는 모양과 송출 그림 크기 맞추기는 전과 같다.
- [x] 1.2 자막 탭에서도 축소판 줄이 보인다. 다음 항목 줄의 작은 그림은 늘 보인다(운영자 결정 2026-12-10: 두 앱, 두 탭, 축소판 줄이 보일 때도).
- [x] 1.3 자막 탭에서 축소판 누르기는 미리보기 슬라이드만 바꾸고 송출하지 않으며 자막 탭의 상태를 바꾸지 않는다.

## 2. Axicultus(WPF)
- [x] 2.1 1.1~1.3과 같게.

## 3. 하네스와 테스트
- [x] 3.1 두 앱 captiontab 단계: 자막 탭이 열린 채 축소판 줄이 보이고 미리보기 항목의 장이 다 찬다, 작은 그림은 미리보기 항목의 그림으로 보인다, 축소판 누르기는 송출을 바꾸지 않는다, 1줄/2줄 전환이 된다.
- [x] 3.2 바뀌기 전과 뒤 그림(두 앱, 라이브 탭과 자막 탭)을 artifacts\a076-gallery\에 남긴다.
- [x] 3.3 필요한 단위 테스트(작은 그림 보이기 조건 등).

## 4. 확인
- [x] 4.1 두 앱 하네스 smoke, liveview, captiontab, gallery 전체 통과. 실제 데이터는 그대로.
- [x] 4.2 Debug와 Release 빌드, Axicultus.Tests와 Axicultuss.Tests 전체 통과.
- [x] 4.3 /code-review high를 하고 고친다.

## 결과

브랜치 feat/a076-caption-tab-next-slides (main bd4db12a에서).

### 바뀐 것
- Axicultuss: 축소판 줄과 손잡이를 `splitContainer2.Panel2`(송출 열 전체)로 옮겼다. 도킹 순서는 뒤에서부터 손잡이, 축소판 줄, 다음 항목 줄이다(`KeepNextStripOrder`). 자막 탭에서도 보이고, `_nextThumb`는 늘 보인다(운영자 결정 2026-12-10). `RefreshNextStrip`은 자막 탭에서도 축소판 줄을 채우고, 작은 그림은 늘 미리보기 그림을 그린다(자막 탭에서도 숨은 송출 그림이 아니라 미리보기 항목의 그림).
- Axicultuss 작은 그림의 검은 칸(버그, a073부터): 작은 그림을 `PreviewScreen.DrawToBitmap`으로 찍었는데, a073부터 `PreviewScreen`은 접힌 미리보기 열 안에 있어 창 핸들이 만들어지지 않는다. 그래서 `RefreshNextStrip`이 늘 그리기 전에 돌아갔고, 작은 그림 칸은 자기 배경색(검정)만 보였다. 배포된 bd4db12a도 자막 탭과 찬양집 모드에서 이 검은 칸을 보인다(축소판 줄이 보일 때는 작은 그림이 숨어 있어 가려졌다). a076-ss9에서 늘 보이게 하자 드러났다. 고침(1b8dc9f2): 작은 그림은 축소판 줄이 그린 미리보기 장의 그림(메모리나 파일)이고, PowerPoint 항목은 내보낸 그림, 축소판 줄이 없을 때(찬양집 모드)는 같은 방식(`DrawSlidePicture`)으로 한 번 그린다. 아직 안 그려졌으면 그림 없이 두고 다음 틱(600 ms)에 다시 본다. 3초마다 다시 찍기는 PowerPoint 항목만 한다.
- 하네스 검사(39db92c7): 작은 그림은 가장 흔한 색에서 벗어난 화소가 0.5 % 이상이어야 한다(한 색 그림은 실패). 실행마다 먼저 검정 단색과 채움 단색이 실패하는지 본다. Axicultuss는 열쇠가 미리보기 항목과 장에 맞는지도 본다.
- Axicultuss 자막 탭에서 축소판을 누르면: 축소판도, 미리보기 가사 칸도 키보드를 가져가지 않는다(`KeyboardActionHandler`, `LyricsSlidePanel.Highlight(takeFocus)`). Tab 키로도 축소판에 가지 않는다(TabStop). 설정 패널의 PPT 축소판은 전처럼 키보드를 가져간다.
- Axicultuss 송출 그림 맞추기: 자막 탭에 가려진 열은 맞추지 않고 남겨 두었다가(`_fitOutputWhenShown`) 라이브 탭이 보일 때 한 번 맞춘다. 자막이 끝날 때(`StopCaptions`)에도 남은 맞추기를 한다. 자막 탭에서 닫으면 저장할 값을 계산한다. 아무것도 보이지 않고(`OutputLyricsToSave`), 숨길 때 기록한 열 안의 다른 줄 높이와 여백을 쓴다.
- WPF: `OutputColumnHost`가 6줄이 되었다(자막 줄, ATEM, 내용, 손잡이, 축소판 줄, 다음 항목 줄). 작은 그림의 OutputSplit 숨김 트리거와 IsNextSlidesShown 숨김 트리거를 뺐다(작은 그림은 늘 보이고, 미리보기 항목이 없을 때만 Hidden). 자막 탭에서는 축소판이 포커스를 받지 않는다(`Focusable`가 OutputSplit.IsVisible에 묶임). 숨은 동안의 다시 맞추기는 남겨 두었다가 라이브 탭에서 한다(`_refitOutputWhenShown`). 라이브 탭에서 축소판 줄 빈 곳을 누르면 전처럼 라이브 칸에 키보드가 간다.
- 라이브 탭의 맞춘 가사 높이는 전과 같다. 축소판 줄이 열 밖으로 나가면서 열 높이와 열 안의 다른 줄(chrome)이 같은 만큼 줄었기 때문이다. 공식(height - chrome - 그림)에서 그 차이가 지워진다.

### 닫을 때 저장되는 분할선(근거)
- 자막 탭에서 줄 수를 바꾸면 맞추기가 남는다. 하네스에서 확인한 세 값이 모두 같다(225): 라이브 탭으로 돌아가서 맞춘 값, 같은 변경을 라이브 탭에서 했을 때의 값(a076 전 경로), 자막 탭에서 그대로 닫을 때 저장되는 값.
- 746 -> 745 원인: .NET SplitContainer(FixedPanel None)는 레이아웃마다 floor(Height / (Height / 거리))를 double로 다시 계산한다. a076에서 열 높이가 983 px이 되었고, 983 / (983 / 746) = 745.9999999999999라서 745가 된다. main의 같은 창(열 1099 px)에서는 746.0이라 보이지 않을 뿐이고, main도 다른 높이(예: 844)에서는 같은 일이 생긴다. 한 번만 1 px 줄고 다시 레이아웃해도 745로 그대로다(누적되지 않음). 단계별 기록: "F2 settled 746 of 983" -> "live again 745 of 983".
- 제품 수정은 하지 않았다(리플렉션으로 private 필드를 쓰는 것은 피했고, FixedPanel을 바꾸면 창 크기 조절 동작이 바뀐다). 중간에 넣었던 KeepingOutputSplit 감싸기는 효과가 없어서 되돌렸다. 하네스의 닫기 검사(a047)와 단계 시작 검사는 시작 값이나, 열 높이에서 같은 double 계산으로 나오는 floor(H / (H / 시작 값))만 받고, 어느 쪽인지 기록한다.
- WPF는 이런 일이 없다. `IsNextSlidesShown`은 늘 true이고, 손잡이와 축소판 줄 높이는 줄 수(1/2)로만 바뀐다. 줄 수가 바뀌면 늘 다시 맞춘다(자막 탭이면 남겨 두었다가). 가사 줄을 저장하지도 않는다.

### 하네스(격리 사본)
- a076-ss1 21:46~21:53: 146 PASS / 4 FAIL. 자막 탭 축소판 누르기가 키보드를 가져감, 최소 크기 분할선, 닫을 때 분할선. 고쳤다.
- a076-wpf1 21:53~21:59: 97 PASS / 0 FAIL.
- a076-ss2 22:00~22:07: 150 / 1 (746 -> 225: 새 검사가 라이브 탭에서 맞춘 분할선을 되돌리지 않음).
- a076-ss3 22:11~22:18: 150 / 1 (746 -> 745). 자막 탭에서 닫을 때 맞춤이 저장되지 않던 제품 문제를 찾아서 고쳤다.
- a076-wpf2 22:20~22:26: 98 / 0. WPF 가사 줄이 이 창 크기에서 최소 180 DIP라서 같은지만 보는 비교로는 의미가 없었다. 그래서 먼저 맞춤에서 벗어나게(60 %) 두고 다시 맞춰지는지 보도록 바꿨다.
- a076-ss4 22:26~22:33, a076-ss5 22:35~22:42, a076-ss6 22:49~22:56: 각 1 FAIL (746 -> 745). ss5의 기록("이 단계에서 745, 남은 맞추기 없음")으로 첫 설명이 틀렸음을 확인했다.
- a076-wpf3 22:43~22:49: 97 / 1. liveview search의 Esc 키보드 검사가 실패했다(keyboard 비어 있음). 그때 운영자가 VS Code에 입력 중이어서 창이 앞에서 밀린 것으로 본다. WPF 앱 코드는 wpf2와 같다. 더 강한 다시 맞추기 검사는 통과했다(399.2 -> 180, 라이브 탭과 같음).
- a076-ss7 22:58~23:04: 149 / 2. 단계 기록으로 원인 단계를 찾았다(위).
- a076-ss8 23:10~23:16: 151 PASS / 0 FAIL, exit 0 (작은 그림을 늘 보이기 전 최종). 닫기 검사: "outputLyricsHeightRatio 746 -> 745 (live list: SplitContainer's layout rounding at 983 px)". 실제 데이터 그대로.
- 작은 그림을 늘 보이게 한 뒤(운영자 결정 2026-12-10):
  - a076-ss9 23:49~23:55 (8c68a8e1): exit 1, 7 FAIL. 5개는 작은 그림이 검은 칸(그림 없음, key '')이라서 실패: 위의 a073부터 있던 버그. 2개는 atem settings의 키보드/앞 창 검사(앞 창이 Chrome): 운영자의 Chrome·VS Code 사용 때문으로 보며, ss10에서는 다시 나지 않았다.
  - a076-ss10 00:04~00:10 (1b8dc9f2, 39db92c7): 152 PASS / 0 FAIL, exit 0 (Axicultuss 최종). 작은 그림 내용 있음(212x119, 가장 흔한 색 62~68 %). 단색 자체 검사 PASS. 닫기: 746 -> 745(983 px에서의 SplitContainer 반올림, ss8과 같음).
  - a076-wpf4 00:11~00:16: 94 PASS / 5 FAIL, exit 0. 5개 모두 작은 그림 검사: 화면에는 그림이 제대로 보였지만(captiontab-a076-slides.png), 검사가 테두리를 VisualBrush로 다시 그리면서 안쪽 VisualBrush가 검게 나왔다. 검사를 창 전체를 그려 잘라 보는 방식으로 고쳤다(b960e028). 끝날 때 "POWERPNT before=0 after=1": 실행이 띄운 PowerPoint가 아직 떠 있었다. 실행 뒤 최대 30초 기다리고, 남으면 FAIL과 exit 14, 절대 끄지 않게 했다(f79a113c).
  - a076-wpf5 00:18~00:24 (b960e028, f79a113c): 99 PASS / 0 FAIL, exit 0. 작은 그림 내용 있음. "the run's PowerPoint exited 2 s after the harness", POWERPNT before=0 after=0.
  - WPF 버그(d46ed7a2, a065부터): 다음 줄 제목의 툴팁 MultiBinding이 StringFormat을 ToolTip(Object)에 바로 써서 늘 비어 있었다(Binding Error 28, wpf5에서 369번). ToolTip 안 TextBlock에서 글자를 만들게 고쳤다. XAML 테스트와 하네스 검사(툴팁 글자에 종류와 n/m, 63952d59)를 넣었다.
  - a076-wpf6 00:30~00:36 (d46ed7a2, 63952d59): 100 PASS / 0 FAIL, exit 0 (WPF 최종). 툴팁: "Song · Selected 1/2". nextTitle Binding Error 0번. PowerPoint는 하네스 2초 뒤 끝남, POWERPNT before=0 after=0.
- 실제 데이터 줄은 모든 실행에서 unchanged였다(C:\Axicultuss, C:\Axicultus, C:\EasiSlides, D:\예배자료, %APPDATA%, %LOCALAPPDATA%, HKCU Axicultuss/Axicultus/EasiSlides).

### 테스트
- Axicultuss.Tests 791 통과 / 2 건너뜀. Axicultus.Tests 4507 통과 / 22 건너뜀. Debug, Release 빌드 오류 0 (d46ed7a2에서 다시 확인).
- 새 단위 테스트: `LyricsSlidePanelTests.NavigateTakesTheKeyboardOnlyWhenAsked`. WPF XAML 테스트 두 개(`MainWindowCollapsedTests`, `LiveViewStage2Tests` D3)를 새 배치에 맞게 고쳤다.
- 하네스 검사: 두 앱 captiontab "next slides" 단계. 배치, 다 그려짐, 작은 그림이 보이고 미리보기 항목의 그림이며 비어 있지 않음, 1줄·2줄에서 버튼과 작은 그림이 잘리지 않음, 누르기는 미리보기만 바꾸고 키보드·송출·자막·단계는 그대로, 1/2줄, 남겨 둔 맞추기와 닫을 때 저장되는 값을 본다.

### 그림
- `artifacts\a076-gallery\index.html`: 두 앱, 라이브 탭과 자막 탭, 전(bd4db12a)과 후(Axicultuss a076-ss10, WPF a076-wpf6).

### 운영자/관리자 판단
- 창이 낮을 때 자막 탭에서 축소판 2줄을 쓰면 자막 탭이 그만큼 줄어든다(단계 목록은 스크롤).
- "다음" 옆 작은 그림: 운영자가 늘 보이게 하기로 정했다(2026-12-10). 두 앱, 두 탭에 반영했다(d21f7ec5).
- 스펙 delta: live-view spec.md:56(작은 그림)과 :220(축소판은 송출 그림 아래)도 MODIFIED로 넣어야 하고, 시나리오에 "예배 모드"를 적는 편이 맞다. live-camera-captions spec.md:340은 예전 미리보기 열을 아직 말한다(a076 전부터).
- 축소판을 누른 뒤 화살표: WPF에서는 송출을 넘기고, Axicultuss에서는 미리보기를 옮긴다(a076 전부터 다름).
