# a117 design

조사 원문: `D:\claude-work\easislides\a116-review\menus-and-drop.txt` B부(file:line 포함). a116 병합 뒤의 main에서 다시 확인하고 시작한다.

## 자리의 규칙 (두 앱이 같은 함수를 쓴다)

```
int InsertIndex(int rowUnderPointer, int count, double y, double rowTop, double rowHeight)
    rowUnderPointer < 0 (마지막 줄 아래, 빈 목록)   -> count
    y < rowTop + rowHeight / 2                       -> rowUnderPointer
    그 밖                                            -> rowUnderPointer + 1
```

- 줄은 높이로만 찾는다. 마우스가 줄의 오른쪽 빈 곳이나 스크롤 막대 위에 있어도 그 높이의 줄이다. 첫 줄보다 위는 0이다.
- 두 앱의 테스트가 같은 표를 쓴다(줄 높이 20, 줄 3개): 위쪽 절반 (1,3,y=22,top=20)->1; 꼭 가운데 (1,3,30,20)->2; 아래쪽 절반 (1,3,39,20)->2; 마지막 줄 아래쪽 (2,3,59,40)->3; 마지막 줄 아래 (-1,3,200,0)->3; 빈 목록 (-1,0,5,0)->0; 첫 줄 위쪽 (0,3,0,0)->0.
- 옮기기의 결과도 같은 표로 붙잡는다: (순서, 옮기는 줄들, 틈) -> 새 순서. 아래로, 위로, 제자리(바로 앞 틈과 바로 뒤 틈), 맨 끝, 여러 줄(WinForms).
- 자리는 놓는 순간의 마우스 좌표로 다시 구한다. 마지막 DragOver의 값을 쓰지 않는다(fix-worship-list-drop이 고친 사고와 같은 종류다).

## Axicultus (WPF), 약 60~80줄

- `WorshipListPanel.xaml`:312의 `QueueList`를 싼 Grid에 선을 겹친다: `Border x:Name="DropLine"`, 높이 3, `VerticalAlignment="Top"`, `IsHitTestVisible="False"`, 처음에는 숨김, 강조 색 브러시. Adorner는 쓰지 않는다.
- `QueueList_DragOver`(:448): 높이로 줄을 찾고 `InsertIndex`를 구해 `DropLine.Margin.Top`을 줄 컨테이너의 `TranslatePoint`로 놓는다. 끝이면 마지막 컨테이너의 아래다. 고정 줄 높이를 쓰지 않는다.
- 가장자리의 스크롤은 아래 "리뷰 뒤에 정한 것"의 규칙을 따른다(처음 생각은 약 100 ms마다 한 줄이었다).
- `QueueList_Drop`(:476): `target = index < Queue.Count ? Queue[index] : null`. 선을 숨긴다. 인덱스가 아니라 항목을 들고 있는다(찬양집 경로가 await한다).
- `DragLeave`를 새로 붙여 선을 숨긴다.
- `MoveQueueItemRelativeTo`(`MainViewModel.cs`:2809): 대상이 옮기는 줄보다 아래면 대상 인덱스 - 1. 이 메서드는 패널만 부른다. `MainViewModelTests`:2283의 기대값을 새 규칙으로 바꾼다.
- 받을 수 없는 파일뿐이면 `DragDropEffects.None`(`AddExternalFilesRelativeTo`의 규칙).

## Axicultuss (WinForms), 약 40~60줄

- 목록은 `ListView`(Details 보기, 새 모양에서는 직접 그림)다. `ListView.InsertionMark`는 Details 보기에서 그려지지 않으므로 쓰지 않는다.
- `WorshipList_DragOver`(:1403): 노란 배경 대신 "틈 n에 선"을 기억한다(`WorshipListInsertAt`이 이미 있다). 값이 바뀌면 옛 선의 띠만 무효화하고 `Update()`한 뒤 `Graphics.FromHwnd(list.Handle)`로 0번 열 폭에 3픽셀을 그린다. 줄 n의 위, 끝이면 마지막 줄의 아래, 빈 목록이면 y = 0. 효과가 None이 아닐 때만 그린다. DragOver마다 다시 그린다.
- 두 `EnsureVisible` 호출은 남긴다. 스크롤한 뒤에는 틈을 다시 구하고 목록 전체를 무효화한다.
- `WorshipListDropIndex`(:1441)는 그림 파일용으로 "마우스 아래 줄"을 그대로 돌려준다. 틈은 새 함수가 돌려준다.
- DragEnter, DragDrop, DragLeave에서 선을 지운다.
- `WorshipList_DragDrop`(:1501): 틈을 쓴다. `LicenceWiringTests`:77, :151이 글 순서(`WorshipListInsertAt=`, 거절 블록의 `ResetListViewBackgroundColour(WorshipListItems)` 뒤 return)를 붙잡고 있다. 순서를 지키거나 테스트를 함께 고친다.
- 여러 파일: 목록 파일(.esw, .json)이 넣은 줄 수만큼 `addedCount`를 올린다(:1585-1590).

## 테스트

- 두 앱: `InsertIndex` 표, 옮기기 결과 표.
- WPF: `MoveQueueItem*` 기존 테스트, `AddExternalFilesRelativeTo*`.
- WinForms: 만든 `DragEventArgs`로 DragOver/DragDrop을 부르는 테스트(폼을 만들 수 있는 범위에서). 여러 파일 + 목록 파일의 자리.
- 손으로만: 탐색기에서 실제로 끌기, 화면의 선, Esc, 가장자리 스크롤, 고대비.

## 위험

- 놓는 자리가 바뀌면 교회의 목록 파일 순서가 바뀐다(WinForms는 바로 저장한다). 표 테스트가 먼저다.
- WinForms의 선이 깜박이거나 남는 것: 옛 띠를 무효화한 뒤에만 그리고, 스크롤 뒤에만 전체를 무효화한다.
- 옮기기의 하나 차이: WPF의 `MoveQueueItemRelativeTo`만 해당한다.

## 리뷰 뒤에 정한 것 (2026-12-25)

두 앱의 구현을 각각 두 번 리뷰했다. 리뷰 원문은 `D:\claude-work\easislides\a117\`의 `winforms-review1.txt`, `winforms-review2.txt`, `wpf-review1.txt`, `wpf-review2.txt`다.

### 두 앱에 같은 규칙

- **클릭이 끌기로 읽혀도 줄은 움직이지 않는다.** 목록의 줄을 끌 때는 마우스가 끄는 줄이 아닌 다른 줄에 간 적이 있거나 목록을 떠난 적이 있어야 스크롤한다. 끌고 있는 줄 위에 놓으면 아무 일도 하지 않는다. 처음 구현에서는 누르고 조금 미끄러진 뒤 놓으면 가장자리 스크롤 때문에 줄이 움직이고 저장되었다(예전 코드에도 있던 위험이다).
- **스크롤은 0.3초 규칙이다.** 스크롤할 수 있는 줄에 0.3초 넘게 머물러야 처음 스크롤하고, 그 뒤 0.3초에 많아야 한 걸음이다. 시계는 테스트에서 바꿔 끼울 수 있고, 테스트는 잠들지 않는다. 숨은 줄 20개를 지나는 데 약 6초가 걸린다.
- **타이머가 필요하다.** Windows는 마우스가 움직일 때만 DragOver를 보낸다. 그래서 두 앱 모두 50 ms 타이머가 "가만히 있는 동안"을 센다. 타이머는 놓기, 떠나기, 끌기의 끝에서 멈춘다. 놓기는 끌어 온 데이터를 읽기 전에 타이머를 먼저 멈춘다(읽다가 예외가 나도 타이머가 남지 않는다).

### Axicultus (WPF)에만 있는 것

- **누른 자리.** 맨 아래의 잘린 줄을 누르면 WPF가 그 줄을 다 보이게 하려고 목록을 바로 스크롤한다. 마우스는 그대로인데 그 밑에 다음 줄이 온다. 그래서 누르는 순간의 줄 자리를 기억하고, 마우스가 다른 줄에 갔고 그 자리도 벗어난 뒤에만 선, 스크롤, 이동을 허용한다. 목록의 아래 가장자리에 닿은 줄의 자리는 목록의 끝까지다.
  - 이 규칙의 값: 잘린 맨 아래 줄을 눌러 곧장 아래로 끌면 아무 일도 없다. 위의 다른 줄이나 목록 밖을 한 번 거치면 된다.
- **바뀐 줄을 따라간다.** Word 문서 줄은 누르면 문서를 읽은 뒤 줄 객체가 바뀐다. 끄는 동안 목록이 그 줄을 바꾸면(Replace) 끌기는 새 객체를 따라간다. 목록에 더는 없는 줄(목록을 다시 읽음)은 선도 스크롤도 놓기도 없다.
- **타이머는 스스로 멈춘다.** 목록에서 사라진 요소에서 난 DragLeave는 패널에 오지 않는다. 그래서 타이머는 틱마다 Windows에 커서 위치와 마우스 버튼을 묻고(`GetCursorPos`, `GetAsyncKeyState`), 목록 밖이거나 버튼이 떨어져 있으면 선과 타이머를 끝낸다. 다음 끌기 이벤트가 다시 시작한다.
- **받지 않는 파일 묶음은 한 번만 검사한다.** DragOver마다 다시 검사하면 문서 1000개에서 이벤트 하나가 0.7초 걸렸다.
- **선택된 다른 줄 위에 놓으면 옮긴다.** WPF는 누른 줄 하나만 옮기기 때문이다. 테스트 하나가 이것을 붙잡는다.
- `DragEnter`도 `DragOver`의 처리기를 쓴다. WPF는 마우스가 한 줄의 부분들 사이를 건널 때 떠남과 들어옴을 보내서, 그러지 않으면 선이 깜박인다.
- 스크롤은 `ScrollViewer.LineUp`/`LineDown`이다(한 걸음이 한 줄).

### Axicultuss (WinForms)에만 있는 것

- 선의 굵기는 화면 배율을 따른다. 그림 파일의 표시는 줄을 두른 테두리다.
- 순서가 바뀌지 않는 이동에도 커서는 "link" 그대로다. 놓으면 미리보기를 읽기 때문이다.
- 가장자리의 줄이 잘려 있으면 한 걸음이 두 줄이다.

### 받아들인 것과 남은 차이

- WinForms: 잘린 맨 아래 줄에서 버튼을 0.5초 넘게 누르고 있으면 Windows가 목록을 스크롤해서 이동으로 끝날 수 있다(리뷰 2의 낮음 2). 손으로 확인할 목록에 있다.
- 두 앱의 차이로 남긴 것(모두 a117 전부터 있었다): 여러 줄을 함께 끄는 것은 Axicultuss만 된다. 커서 모양이 다르다(Axicultus는 제 줄에 "move", 그 밖에 "copy"). 받는 파일의 종류가 다르다(그림, txt, doc, esi는 Axicultuss만. 섞인 묶음은 Axicultus는 받을 수 있는 것만 받고 Axicultuss는 모두 거절한다). 쇼가 도는 동안 탐색기에서 끌어 온 ppt·pptx는 Axicultuss는 거절하고 Axicultus는 받는다.
- 줄 수는 처음 어림보다 많다(WPF 패널 약 200줄). 제 줄을 지키는 규칙과 0.3초 규칙이 리뷰 뒤에 들어왔기 때문이다.
- 뒤로 미룬 정리(운영자에게 보이는 것은 없다): Axicultuss의 `ResetListViewBackgroundColour`는 이제 줄의 배경색을 쓰는 유일한 코드이고 보통 색만 쓴다. 그래서 DragDrop의 두 호출과 그리는 코드의 `customBack` 갈래는 하는 일이 없다. `LicenceWiringTests`가 그 호출 하나를 붙잡고 있으므로 함께 지워야 한다.
- Axicultus의 찬양집 놓기는 곡마다 기다리는 동안 대상 줄을 들고 있다. 그 줄이 그때 문서를 읽는 Word 줄이면 객체가 바뀌어 남은 곡이 맨 끝에 들어갈 수 있다. a117 전부터 있던 것이고 끄는 줄만 따라가게 고쳤다. 재현한 적은 없다.
- 하네스는 끌어다 놓기를 꺼 두므로, 실제 끌기(OLE 이벤트, Esc, 화면의 선, 끄는 동안의 타이머)는 손으로만 확인할 수 있다.
