# a133 PPT 항목을 송출하면 회중 화면에 PowerPoint 쇼가 보인다

## Why

사용자 보고(2026-12-27): "axicultus는 왜 powerpoint 쇼로 안보여 주지?"

Axicultus는 PPT 항목을 송출하면 PowerPoint 쇼를 시작한다. 그런데 회중은 그 쇼를 보지 못한다. Axicultus가 그린 정지 슬라이드 그림만 본다. PowerPoint의 애니메이션, 화면 전환, 슬라이드 안의 동영상은 나오지 않는다.

사용자가 실행 중인 앱(main a168eb58, 개발 PC, 모니터 두 대)에서 창을 읽기만 해서 확인한 것:

| 창 | 위치·크기 | 항상 위 | 순서 |
|---|---|---|---|
| Axicultus 송출 창 | (-3000, 0) 2560x1440 | 예 | 맨 위 |
| Axicultus 조작 창 | 주 모니터 | 아니오 | 그 아래 |
| PowerPoint 쇼 창 (`screenClass`) | (-3000, 0) 2560x1440 | 아니오 | 맨 아래 |

- 쇼 창은 송출 영역과 같은 자리에 같은 크기로 떠 있다. "항상 위"가 아니어서 송출 창에 가려진다.
- 코드의 의도는 쇼 창이 송출 창 위에 오는 것이다(`MainViewModel.AlignNativeShowAsync`의 주석, `OfficePowerPointSlideShowControl.StartCoreAsync`가 넘기는 `topmost`).
- 실제 설정의 `OutputAsSingle`은 꺼져 있다. 앱은 쇼 창을 올리라고 요청하는 경로를 탄다.
- 같은 상태를 a129 작업 때 하네스에서도 봤다(변경 전과 후가 같았다). 그때는 "창 순서는 사용자가 정한다"로 남겼다.

가장 유력한 원인(실험으로 증명하지 않았다):

- `Axicultus\Platform\DesktopWindowPlacement.SetTopmost`는 `HWND_TOPMOST`를 한 번 보내고, 실제로 올라갔는지 확인하지 않는다.
- `OfficeLib\PowerPoint.Windows.cs`의 `RaiseCurrentSlideShowWindow`에 이미 기록되어 있다: PowerPoint 16은 다른 창 뒤에서 뜬 쇼 창에 대한 `HWND_TOPMOST`를 무시한다(호출은 성공하고 아무것도 바뀌지 않는다). `HWND_NOTOPMOST`를 먼저 보내고 그 뒤에 `HWND_TOPMOST`를 보내면 받아들인다. Axicultuss는 이 방법을 쓰고 결과도 확인한다.

사용자 결정(2026-12-27): "네 PowerPoint 쇼 창이 위에 오도록 고쳐줘". 다음 결과를 알고 정한 것이다.

- PPT 항목에서는 PowerPoint 자체의 애니메이션과 전환이 나온다.
- a124의 Axicultus 전환 효과(페이드, 없음)는 PPT 항목의 슬라이드에서는 보이지 않는다.
- Axicultus가 송출 창에 그리는 제목과 공지는 PPT 항목에서 쇼 창에 가려진다.

## What Changes

1. 먼저 측정한다. 하네스의 격리된 복사본에서 PPT 항목을 송출하고, 쇼 창과 송출 창의 순서와 "항상 위" 상태를 읽는다. 위의 원인을 증명하거나 반증한다: `topmost`가 참으로 넘어가는지, `HWND_TOPMOST` 한 번이 무시되는지, 올라간 뒤에 다시 내려가는 때가 있는지.
2. 송출 영역이 조작 창과 다른 모니터에 있을 때, 송출용 PowerPoint 쇼 창은 Axicultus 송출 창 위에 온다. 올린 뒤에 결과를 확인한다. 올리지 못하면 운영자에게 알린다.
3. PPT 항목이 송출되는 동안 쇼 창은 계속 위에 있다: 슬라이드를 넘긴 뒤, 송출 창이 다시 놓이거나 다시 보인 뒤, 저장된 PPT를 다시 읽어 쇼 창이 바뀐 뒤, 슬라이드 위의 동영상이 끝난 뒤.
4. 쇼 창을 올릴 때 키보드 포커스를 가져가지 않는다. 운영자의 키는 조작 창에 남는다.
5. 송출 영역이 조작 창과 같은 모니터에 있을 때(모니터 한 대, "싱글 모드")는 지금과 같다. 쇼 창을 "항상 위"로 만들지 않는다.
6. 바뀌지 않는 것:
   - Black과 Hide는 쇼를 검게 한다. Clear는 쇼를 그대로 둔다.
   - PPT가 아닌 항목으로 넘어가면 쇼가 닫히고 송출 창의 그림이 보인다. 그 사이에 이전 슬라이드나 빈 배경이 끼어들지 않는다.
   - 쇼가 뜰 때까지는 송출 창의 슬라이드 그림(a129)이 그 자리를 채운다.
   - 동영상 줄과 슬라이드 위의 동영상은 쇼 창 위에 보인다(a128~a131의 규칙 그대로).
   - 쇼가 끝나거나 앱이 끝나면 "항상 위"인 PowerPoint 창이 남지 않는다.
7. 쇼 창이 위에 오면 가려지는 것을 조사해서 목록으로 적는다(제목 패널, 공지, 참조 알림, "다음 항목 표시", 자막 등). Axicultuss가 같은 경우에 무엇을 보여 주는지도 적는다. 이 변경에서 덧씌우는 창을 새로 만들지 않는다.

## Impact

- 코드: `Axicultus\Platform\DesktopWindowPlacement.cs`, `Axicultus\Interop\OfficePptSession*.cs`, `Axicultus\Rendering\PowerPointSlideShowControl.cs`, 필요하면 `Axicultus\OutputWindow.xaml.cs`, `Axicultus\Shell\MainViewModel.cs`. 쇼 창을 올리는 방법은 `OfficeLib\PowerPoint.Windows.cs`에 있는 것을 쓴다.
- Axicultuss는 바꾸지 않는다. 키 표(`Axicultus\Input\MediaPlayerKeyMap.cs`, `MediaKeys.cs`)도 바꾸지 않는다.
- 하네스: 쇼 창의 순서를 읽는 새 단계. a124ppt, a129, a128ppt 단계는 회중 화면의 픽셀을 읽으므로 결과가 달라질 수 있다. 달라지는 줄은 이유와 함께 적는다.
- 알려진 결과(사용자가 받아들임): PPT 항목의 슬라이드에서는 a124의 전환 효과가 보이지 않고, 송출 창에 그리는 제목과 공지가 가려진다.
