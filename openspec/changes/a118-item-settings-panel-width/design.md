# a118 design

조사 원문: `D:\claude-work\easislides\a116-review\preview-size.txt` (main 8d83efe6을 읽은 결과, 실행하지 않음).

## 폭의 규칙 (두 앱이 같은 식을 쓴다)

```
wanted = 운영자가 끌어 놓은 폭. 저장한다. 0 = 끈 적 없음.
least  = 지금의 폭. Axicultus 340 DIP, Axicultuss SettingsWidth(300 DIP 이상).
most   = 송출 쪽(패널 + 송출 열)의 폭 - 송출 열의 최소 폭.
shown  = max(least, min(wanted, most))
```

- `shown`은 송출 쪽의 폭이 바뀔 때 다시 계산한다. `wanted`는 그 계산으로 바뀌지 않는다. 끌기가 끝났을 때만 바뀐다.
- 순수 함수 하나로 둔다: `ItemSettingsWidth.Shown(wanted, least, room)` (`room` = most). 두 앱의 테스트가 같은 표를 쓴다: 끈 적 없음, least보다 좁게, most보다 넓게, room이 least보다 작음, 꼭 맞음.
- 저장 단위는 두 앱 모두 DIP(96분의 1인치)다. Windows 배율이 바뀌어도 같은 폭이다.

## a086과 함께 일하는 법 (가장 큰 위험)

a086은 패널이 열릴 때 창을 키우고, 창과 열의 최소 폭을 패널 폭에서 계산한다. a086에서 "크기 조절이 끝없이 반복되는" 문제를 고친 적이 있다(`MainWindow.LiveView.cs:39`의 주석).

- `GrowForOpenPanel`, `FitMinWidthToItemSettingsPanel`(WPF), `LiveViewSideWidth` → `SizeMainColumns` → `ApplyHeaderMinimumWidths`(WinForms)는 **least**를 쓴다. 실제 폭을 쓰지 않는다. 그래야 끄는 동안 창이 커지지 않고, WinForms의 `MinimumSize`가 올라가서 재시작까지 남는 일(`Math.Max(old, new)`)이 없다.
- `shown`의 계산은 **송출 쪽의 폭만** 읽는다. 패널 자신의 폭을 읽으면 안 된다. 그 폭은 계산의 결과이기 때문이다.
- WPF `panelAtStart`(:36)는 열려 있을 때 least + 테두리로 계산한다. 예배 순서 열의 시작 폭이 저장된 넓은 패널 때문에 좁아지면 안 된다.
- `ApplyHeaderMinimumWidths`의 매개변수는 바꾸지 않는다(테스트가 리플렉션으로 부른다).
- 끄는 동안 `SetSplitterMinimumWidths`(WinForms)를 부르지 않는다. 좁을 때마다 대기 처리기가 쌓인다.

## Axicultus (WPF)

- `ItemSettingsPanelHost`에 Auto 열 하나를 더하고, 그 안에 `Thumb`(폭 약 4 DIP, 커서 SizeWE)을 쪽의 오른쪽에 둔다. 패널이 펼쳐져 있을 때만 보인다.
  - `ClassicRightConsole`에 `GridSplitter`를 두지 않는다. 테스트(`MainWindowCollapsedTests`:103)가 금지하고, Auto 열과도 맞지 않는다.
  - 쪽 위에 겹치지 않는다. 쪽의 스크롤 막대를 가린다.
  - 새 열 정의는 기존 행 정의 뒤에 둔다(`MainWindowCollapsedTests`:181).
- `DragDelta`: `ItemSettingsBody.Width`와 `nextStrip.Width`를 `shown`으로 놓고 `SizeNextPicture`를 부른다. `DragCompleted`: 저장한다. 단계마다 저장하지 않는다.
- 두 번 누르기: `wanted = 0`.
- XAML의 `Width="340"`과 상수 `ItemSettingsOpenWidth = 340`은 기본값으로 남는다(`MainWindowCollapsedTests`:185).
- 설정: `MainItemSettingsPanelWidth` = `general.mainItemSettingsPanelWidth`, int, 기본 0. `MainItemSettingsPanelShown` 옆의 여섯 자리(`SettingsService.cs` 다섯 곳, `LegacySettingsMap.cs` 한 곳). 접두어 `general.main`을 지킨다. 다른 키는 `NextSlides_SettingsChanged`가 모든 슬라이드를 다시 그리게 한다.
- 덮어 보기(Peek): 같은 폭을 쓰되 송출 영역 안으로 자른다. 손잡이는 숨긴다.

## Axicultuss (WinForms)

- `_settingsPanel` 뒤에 `System.Windows.Forms.Splitter`를 Dock Left로 둔다. `MinSize = least`, `MinExtra = 송출 열의 최소 폭 - 접힌 막대의 폭`(Splitter는 숨은 막대의 폭도 쓰인 폭으로 센다). 끄는 동안 선만 보이고 놓을 때 폭이 바뀐다. PPT 항목에서는 폭이 바뀔 때마다 미리보기와 송출의 썸네일을 모두 다시 만들기 때문에 놓을 때 한 번만 바꾼다.
- `LiveViewSideWidth`는 열려 있을 때 least + 손잡이 폭을 돌려준다.
- `splitContainerMain.Panel2.Resize`에서 `shown`을 다시 놓는다.
- 접혔을 때와 덮어 보기에서는 손잡이를 숨긴다. 덮어 보기는 패널의 자식 순서를 저장했다가 되돌린다(`Peek.cs`:58, :84). 도킹된 세 조각(막대, 패널, 손잡이)의 순서를 지킨다.
- 설정: `ItemSettingsPanelWidth`, `Reg_ItemSettingsShown` 옆. `SaveLiveViewState`에서 저장한다. DIP로 저장한다.
- 먼저 확인할 것(조사에서 실행하지 못함): `Splitter`가 접힌 막대 옆에서 어느 컨트롤을 대상으로 잡는지. 다르면 손잡이를 직접 그리는 좁은 패널(MouseDown/Move/Up, 놓을 때 적용)로 바꾼다.

## 문구

손잡이의 도움말과 접근성 이름: 한국어 "항목 설정 패널 폭 조절 (두 번 누르면 기본 폭)", 영어 "Resize the item settings panel (double-click for the default width)". 두 앱 모두.

## 테스트와 하네스

- 단위: 폭 규칙 함수의 표(두 앱 같은 표). 설정 키의 왕복(WPF는 `LegacySettingsMapTests`가 새 키를 요구한다).
- WPF: 넓은 `wanted`를 준 채로 `FitMinWidth...`와 `GrowForOpenPanel`이 least로 계산한 값을 내는지.
- WinForms: 넓은 `wanted`에서 `LiveViewSideWidth`가 least 기준인지, `MinimumSize`가 올라가지 않는지.
- 하네스: 두 앱 모두 시작할 때 폭을 0으로 되돌린다(Axicultuss는 `Program.cs`:147의 방식). a086(WPF는 a086b도), gallery, liveview, captiontab을 돌린다. a086은 넓은 폭을 저장한 채로 한 번 더 돌린다. a079의 그림 크기 검사("largeOk")는 넓은 패널에서 실패하도록 되어 있으므로 기본 폭에서만 본다.
- 하네스는 실제 화면에 창을 띄운다. 운영자가 PC를 쓰는 동안에는 돌리지 않는다. 관리자가 때를 정한다.

## 위험

- a086 되풀이(위).
- WinForms PPT 썸네일 다시 만들기: 놓을 때 한 번.
- WPF 썸네일은 보이는 폭 328 DIP부터 한 줄에 2장, 492부터 3장이다. 조금만 넓혀도 2장이 된다. 의도한 동작이다.
- 시작할 때 접혀 있으면 손잡이를 숨기고, 처음 펼칠 때 폭을 적용한다.
- Axicultus의 설정 초기화는 폭을 0으로 되돌린다. Axicultuss에는 이 폭을 되돌리는 초기화가 없다. 가장자리를 두 번 누르면 기본 폭으로 돌아간다.

## 리뷰 뒤에 정한 것 (2026-12-25)

### 두 앱이 같은 것

- 끄는 중에 Esc를 누르면 끌기만 취소한다. 패널은 끌기 전의 폭으로 돌아가고, 저장된 폭은 바뀌지 않는다. 쇼는 끝나지 않고, 동영상과 mp3도 그대로다. a116의 키 표는 바꾸지 않았다. 끌고 있지 않을 때의 Esc는 a116의 표 그대로다.
- 끄는 중에 마우스 잡기를 잃으면(다른 창이 앞으로 나오는 경우) 끌기를 끝내고 폭은 바꾸지 않는다. 저장도 하지 않는다.
- 취소한 그 Esc를 누르고 있어서 생기는 반복 입력은 아무 일도 하지 않는다. 손을 뗐다가 다시 누른 Esc부터 a116의 표대로 일한다.
- 끌고 있지 않을 때는 예전 코드가 그대로 돈다. `MediaKeys`와 a116의 테스트는 바꾸지 않았다.
- 가장자리는 마우스로만 끈다. 화면 낭독기가 읽을 이름은 있지만, 폭을 바꾸는 키는 없다. 키로는 Ctrl+]로 접고 편다.
- 가장 넓게 끌면 송출 열은 최소 폭(340 DIP)이 된다. 그 폭에서는 송출 열의 긴 단추 글자가 잘릴 수 있다. main도 좁은 창에서 같다.

### 두 앱이 다른 것 (받아들인 차이)

- Axicultus는 끄는 동안 폭이 따라 바뀌고, 놓을 때 저장한다. Axicultuss는 끄는 동안 선만 보이고 놓을 때 폭이 바뀐다. PPT 항목의 썸네일을 한 번만 다시 만들기 위해서다.
- Axicultus는 놓을 때 바로 설정에 저장한다. Axicultuss는 앱을 닫을 때 `SaveLiveViewState`에서 저장한다. 그래서 Axicultuss가 비정상으로 끝나면 그 실행에서 바꾼 폭은 남지 않는다. 접힘 상태 등 다른 라이브 화면 설정도 같은 때에 저장한다.
- Axicultuss의 창 최소 폭은 손잡이 폭(4 DIP)만큼 커졌다. Windows 배율 125 %에서 846 px → 851 px이다. Axicultus의 창 최소 폭은 그대로다.

- 끄는 중에 다른 창이 키보드를 가져간 경우가 다르다. Axicultuss는 키보드 후킹이 Esc를 먼저 보므로, 송출 창이나 PowerPoint 쇼가 키보드를 가진 때에도 끌기만 취소한다. 다른 프로그램이 앞에 있으면 그 프로그램이 Esc를 그대로 받고, 끌기는 취소되며 동영상은 남는다. Axicultus는 본창이 키보드를 가진 때만 끌기를 취소한다. 끄는 중에 송출 창이나 PowerPoint 쇼가 키보드를 가져가면 Esc는 그 창의 것이고 a116의 표대로 일한다.
- Axicultuss에서 끌기가 끝난 것을 앱이 보지 못한 드문 경우(끄는 중에 손잡이의 창 핸들이 없어짐, 놓는 신호가 오지 않음)에는 Esc를 한 번 더 눌러야 쇼가 끝난다. 그 Esc, 놓기, 새로 누르기, 가장자리 위의 마우스 이동 가운데 하나로 풀린다. Axicultus는 이 경우에도 Esc 한 번이면 된다.

### 함께 고친 것

- Axicultuss: 가장자리를 실제로 두 번 누르면 기본 폭으로 갔다가 곧바로 예전 폭으로 돌아왔다. Windows는 두 번 누르기 신호를 두 번째 놓기보다 먼저 보내고, Splitter는 놓을 때마다 마지막 위치를 적용하기 때문이다. 손잡이를 `SettingsGrip`(끌기를 취소할 수 있는 Splitter)으로 바꾸고, 끌기가 없는 놓기는 적용하지 않게 했다.
- Axicultuss: 그림 줄이 0으로 눌렸을 때 그림 아래 두 줄의 높이를 약 30 px 작게 세던 오래된 결함을 고쳤다(`OutputRowsHeight`). main은 한계에 꼭 맞아 통과했고, 손잡이의 5 px 때문에 드러났다. 2,080가지 크기에서 main보다 나빠진 경우는 없다.
- Axicultuss 하네스: a086이 창을 자기 화면 안에 두고, 송출 열의 띠가 실제로 그려졌는지 확인한다. 전에는 넓힌 창이 화면 밖으로 나가 검은 띠가 찍혔다. 앱의 결함은 아니었다.

### 끝없는 크기 조절 (a086)

되풀이는 찾지 못했다. Axicultus는 임의의 6,000 단계, Axicultuss는 1,500 단계를 넣어 보았고 잘못된 폭은 0건이다.

### 다음 change로 넘긴 것

- Axicultus 본창의 다른 칸막이 3곳(`MainWindow.xaml`의 GridSplitter)과 자막 탭의 칸막이(`CaptionConsole.xaml`)는 main에서도 같은 결함이 있다. 끄는 중에 Esc를 누르면 쇼가 끝나거나 자막이 숨겨지고, 끌기는 계속된다. Axicultuss 본창의 SplitContainer는 스스로 Esc를 받아 끌기를 취소하므로 본창에서는 결함이 없다. 다만 동영상이 화면에 있거나 라이브 PPT가 앞에 있으면 후킹이 Esc를 먼저 본다.
- 가장자리의 폭을 키로 바꾸는 방법.
