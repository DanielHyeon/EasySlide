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

- `_settingsPanel` 뒤에 `System.Windows.Forms.Splitter`를 Dock Left로 둔다. `MinSize = least`, `MinExtra = 송출 열의 최소 폭`. 끄는 동안 선만 보이고 놓을 때 폭이 바뀐다. PPT 항목에서는 폭이 바뀔 때마다 미리보기와 송출의 썸네일을 모두 다시 만들기 때문에 놓을 때 한 번만 바꾼다.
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
- 설정 초기화는 폭을 0으로 되돌린다.
