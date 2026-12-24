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
- 가장자리 근처에서 약 100 ms마다 한 줄 스크롤한다.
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
