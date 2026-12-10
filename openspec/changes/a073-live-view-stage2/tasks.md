# a073 tasks

운영자가 D1~D9를 권장안대로 정했다(2026-12-10). main에 합치는 것은 D9에 따라 운영자가 따로 정한다.

## 0. 준비
- [x] 0.1 하네스 `gallery`로 지금 화면(두 앱, 열 펼침/접힘, 자막 탭)을 찍어 둔다(비교용).
  - 결과: Axicultuss `gallery,liveview`(a073-before-ss) 종료 코드 0, PASS 44, FAIL 없음. WPF `gallery,liveview`(a073-before-wpf) 종료 코드 0, PASS 49, FAIL 없음, 실제 데이터 그대로. Axicultuss 실행의 실제 데이터 비교 줄은 남기지 못했다(완료 실행에서 다시 확인한다). 그림은 `artifacts\a073-gallery\before\`(ss, wpf)에 복사해 두었다.

## 1. 옮기기 (열을 지우기 전에, 두 앱)
- [x] 1.1 D1: 출력 메뉴 세 항목, 다음 항목 줄의 ▾ 메뉴, 앱 안 F8.
  - 결과: 두 앱 모두 출력 메뉴의 "이전 항목 송출" 아래에 세 항목(Menu_CopyToOutput F8, Menu_CopyToOutputMoveNext, Menu_CopyToOutputStartShow)이 있다. 다음 송출 단추 오른쪽의 ▾(nextSendWays)가 같은 세 항목을 연다. 각 항목은 예전 미리보기 단추의 처리기와 명령을 그대로 쓴다. Axicultuss: F8은 전역 F8 옵션이 꺼져 있을 때 `ProcessCmdKey`가 처리한다(켜져 있으면 훅이 하므로 두 번 보내지 않는다). WPF: F8은 원래 앱 안에서도 동작했다. 출력 › 컨트롤 하위 메뉴의 F8 항목은 위로 옮겨 하나만 남겼다.
- [ ] 1.2 D2: 예배 순서 열 아래 메모 띠. 메모 단추가 더는 미리보기를 펼치지 않는다.
- [ ] 1.3 D3: 자막 탭 아래에 다음 항목 줄.
- [ ] 1.4 D4: 패널 머리글 편집 단추(두 번 누르기 편집과 같은 일, 성경 구절 고치기 포함).
- [ ] 1.5 D5: 축소판의 절 표시.
- [ ] 1.6 D6: 축소판 위 큰 그림.
- [ ] 1.7 D7: 다음 항목 줄 제목의 n/m과 툴팁.
- [ ] 1.8 단위 테스트(메뉴 항목과 명령, 메모 띠 표시, 편집 단추가 고른 항목을 여는지, 절 표시 위치).

## 2. 열 지우기
- [ ] 2.1 Axicultuss: 열, 머리글, 막대, 덮어 보기, 보기 메뉴와 Ctrl+[, 폭 저장을 지운다. `PreviewScreen`은 화면 밖에 둔다. 축소판 줄은 예배 모드에서 늘 보인다.
- [ ] 2.2 WPF: 같은 일. `ClassicPreviewScene`은 화면 밖에 둔다(축소판의 VisualBrush와 스타일 조회가 계속 동작하는지 확인).
- [ ] 2.3 설정: 위 키를 더 읽지 않는다(지우지 않는다). 예전 설정 파일로 시작해도 문제없는지 테스트한다.
- [ ] 2.4 쓰지 않게 된 resx 문구와 메뉴 문구를 지운다. 두 언어 검사(UiTextCoverageTests)를 통과한다.

## 3. 하네스와 테스트 고치기
- [ ] 3.1 Axicultuss 하네스: `Program.cs`의 `PreviewPaneShown` 강제 설정, `LiveViewPhase`(panel, preview collapse), `LiveViewCollapsedChecks`(rails, ctrl+brackets, peek preview, `SetPreviewShown`), `NextSlidesChecks`, `SlideFitChecks`, `CaptionTabPhase`(F2가 미리보기 상태를 지키는 검사), `SharedListPhase`(`PreviewNotes`). 직접 부르던 `btnToOutputMoveNext_Click`는 새 명령으로 바꾼다.
- [ ] 3.2 WPF 하네스: `LiveViewPhase`(default, preview), `NextSlidesChecks`, `SlideFitChecks`, `Program.cs`의 자막 탭 검사.
- [ ] 3.3 WPF 단위 테스트: `MainWindowCollapsedTests`, `MainViewModelTests.Collapsed`, `MainViewModelTests.LiveView`, `MainMenuBarTests`, `WinFormsMenuParityTests`.
- [ ] 3.4 새 하네스 검사: 열이 없다. 송출 그림이 넓어졌다. 축소판 줄이 늘 보인다. 세 송출 방식이 메뉴와 ▾에서 동작한다. 메모 띠, 자막 탭 아래 줄, 편집 단추, 절 표시, 큰 그림, n/m.

## 4. 확인
- [ ] 4.1 두 앱 하네스 전체(smoke, liveview, captiontab, gallery). 실제 데이터는 그대로여야 한다.
- [ ] 4.2 바뀌기 전과 뒤 화면을 갤러리 페이지로 만들어 운영자에게 보여 준다.
- [ ] 4.3 Debug와 Release 빌드, 두 테스트 프로젝트 전체를 통과한다.
- [ ] 4.4 /code-review high를 하고 고친다.
- [ ] 4.5 합치기와 배포는 운영자의 결정(D9)을 따른다.
