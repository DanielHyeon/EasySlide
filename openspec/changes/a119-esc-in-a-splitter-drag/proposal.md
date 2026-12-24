# a119 칸막이를 끄는 중의 Esc는 끌기만 취소한다

## Why

a118의 리뷰에서 찾은 오래된 결함이다(main 786f7f68에도 있다). 쇼 중에 본창의 칸막이를 끌다가 Esc를 누르면 쇼가 끝나거나 자막이 숨겨지고, 끌기는 계속된다. 운영자는 끌기를 취소하려고 Esc를 눌렀는데 예배 화면이 꺼진다.

a118은 항목 설정 패널의 가장자리 하나만 고쳤다. 같은 규칙을 다른 칸막이에도 적용한다.

- Axicultus(WPF): `MainWindow.xaml`의 GridSplitter 3곳(:2580 탭/예배 순서, :2802 예배 순서/오른쪽, :3981 라이브 목록/그림)은 창이 Esc를 먼저 받아 쇼를 끝낸다.
- 자막 탭: `Axicultus.Captions/CaptionConsole.xaml`:480(카메라 미리보기 칸막이)은 Esc가 자막을 숨긴다. 이 파일은 두 앱이 함께 쓴다.
- Axicultuss(WinForms): 본창의 SplitContainer는 스스로 Esc를 받아 끌기를 취소한다. 다만 동영상이 화면에 있거나 라이브 PPT가 앞에 있으면 키보드 후킹이 Esc를 먼저 보고 동영상을 닫거나 쇼를 끝낸다(테스트로 확인했다).
- Axicultuss의 슬라이드 줄 손잡이(`FrmMain.LiveView.NextSlides.cs`, 직접 만든 Panel): Esc가 쇼를 끝내고 끌기는 계속된다. 구현 중에 찾았다.
- Axicultuss의 자막 탭: 자막 탭은 WPF 화면을 담은 것이라 키가 본창보다 먼저 자막 탭으로 간다. 그래서 키보드가 자막 탭에 있으면 끄는 중의 Esc가 자막을 숨긴다. a118의 패널 가장자리도 이 경로에서는 같은 결함이 있었다.

## What Changes

- 본창이나 자막 탭에서 칸막이(크기를 바꾸는 손잡이)를 마우스로 끄는 중에 Esc를 누르면 끌기만 취소한다. 칸막이는 끌기 전의 자리로 돌아간다. 쇼, 동영상, mp3, 자막은 그대로다.
- 취소한 그 Esc를 누르고 있어서 생기는 반복 입력은 아무 일도 하지 않는다.
- 끌고 있지 않을 때의 키는 a116의 표 그대로다. `MediaKeys`와 그 테스트는 바꾸지 않는다.

## 하지 않는 것

- 스크롤 막대, 슬라이더는 요구한 범위가 아니다. 다만 Axicultus는 한 자리에서 "마우스로 끌고 있는 손잡이"를 모두 다루므로 스크롤 막대와 슬라이더도 포함된다. 끄는 중의 Esc는 그 끌기만 끝내고 쇼는 남는다. Axicultuss는 포함하지 않는다.
- 끌기가 Esc가 아닌 이유로 끝난 경우(마우스 잡기를 잃음)에 칸막이의 크기를 되돌리는 것은 하지 않는다. a118의 패널 가장자리만 되돌린다.
- 악보 편집 창(`NativeScoreWindow.xaml`)의 칸막이는 쇼의 키를 받지 않는 창이므로 건드리지 않는다. 확인만 한다.
- 다른 프로그램이 키보드를 가진 경우는 a118과 같다(그 프로그램이 Esc를 받는다).

## Impact

- Axicultus: `MainWindow.LiveView.cs`(`CancelHandleDrag`, a118의 `CancelItemSettingsDrag`를 대신한다), `MainWindow.xaml.cs`(OnPreviewKeyDown의 첫 줄)
- Axicultuss: `Forms/FrmMain.SplitterDrag.cs`(새 파일, 규칙의 한 자리), `FrmMain.Captions.cs`(`CaptionTabKey`), `FrmMain.LiveView.NextSlides.cs`, 부르는 자리 `FrmMain.LiveView.cs`·`FrmMain.MediaPlayer.cs`·`FrmLaunchShow.Keys.cs`·`GlobalShortcutRouter.cs`
- 함께 쓰는 `Axicultus.Captions`는 바꾸지 않았다.
- WPF의 GridSplitter는 `CancelDrag`만으로는 크기가 돌아가지 않는다. 먼저 칸막이 자신의 Esc를 보내고, 그다음 `CancelDrag`를 부른다. 두 앱 모두 이렇게 한다.
- 스펙: live-view (요구사항 추가)
- a118 위에서 만든다. a118이 main에 들어간 뒤에 병합한다.
