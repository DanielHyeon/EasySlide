# a079 tasks

- [x] 1.1 Find what depends on the live picture being visible in each app (the output itself, video, the live camera, the strip, the thumbnails, the fit code, the caption tab's hidden column) and report it before building.
- [x] 1.2 Red tests or harness checks first: hide and show at once, the output identical, the height back after showing, the saved height after a close while hidden, the state after a restart, old settings read as shown.
- [x] 2.1 Axicultuss: the button, hide/show, the saved state, the fit that waits.
- [x] 2.2 Axicultus (WPF): the same.
- [x] 2.3 The button at the least window width: its whole text, or an icon with a tooltip if it doesn't fit; never over the other buttons.
- [x] 2.4 The next strip: previous, next with its menu, picture, title, n/m, all at the left, in both apps and both tabs. The buttons' rectangles don't change with the title, the picture or the next/again text. Keep the tab order and the menu's contents.
- [x] 2.5 Both apps: the item settings panel moves from the right end to between the worship order column and the live column, with its rail, its floating panel (peek), its fixed width and saved state, and the tab order. The rail's top icon unfolds it. The fold and unfold icons share one screen position.
- [x] 2.6 After the move: the live column's width, the picture's fit, the strip and the caption tab are as before at the normal and the least window width.
- [x] 2.7 The next strip lives at the bottom of the open panel (large picture above, buttons below) and under the live column when the panel is folded. The send buttons keep one screen place.
- [x] 3.1 Harness in both apps: smoke (Axicultuss), liveview, captiontab, gallery, and a restart while hidden. Real data unchanged. Open the pictures.
- [x] 3.2 Debug and Release 0 errors, all test projects, /code-review high on the diff.
- [x] 3.3 Gallery: before, shown, hidden with a song, hidden with a PPT, hidden with the slides row on, least width.

## 결과

시각은 2026-12-11 22:40부터 2026-12-12 새벽까지다.

### 1. 송출 그림이 보이지 않아도 되는가 (1.1)

- 송출 화면, 동영상과 소리, 카메라, 자막, 다음 항목 줄, 썸네일 줄 가운데 본창의 큰 그림이나 자막 미리보기에서 그려지는 것은 없다. 두 앱 모두 같다.
- 예외는 하나였다. Axicultuss의 **참조 알림 단추(Z)** 는 알림이 떠 있는지를 큰 그림이 그려질 때 판단했다. 그래서 자막 탭이 열려 있으면 알림이 끝난 뒤에도 한 번 헛눌렸다(main에 이미 있던 오류). 이제 알림이 시작된 때와 남은 시간으로 판단한다.
- 크기 맞춤은 그림이 숨어 있으면 미뤄 두었다가 펼칠 때 한 번 한다.

### 2. 만든 것

1. 라이브 제목 띠의 아이콘 하나로 큰 송출 그림을 숨기고 펼친다. 누른 자리에서 다시 누르면 되돌아온다. 상태는 저장된다.
2. "이전 송출", "다음 송출", "▾"를 아이콘으로 나란히 두었다. "다시 송출" 아이콘에는 숫자가 없다(옆의 "1/23"과 헷갈렸다).
3. 항목 설정 패널이 예배 순서와 송출 열 사이로 왔다. 첫 탭 이름은 "미리보기"다.
4. 패널이 펼쳐져 있으면 다음 항목의 큰 그림과 송출 단추가 패널 맨 아래에 있고, 접혀 있으면 송출 열 아래에 한 줄로 있다. 두 송출 단추의 화면 자리는 같다. 막대에서 띄운 패널은 이 줄 위에서 끝나고, 떠 있는 동안에도 단추가 눌린다.
5. 큰 그림과 장 번호는 미리보기 목록에서 고른 장을 바로 따라간다. 송출 중인 장을 넘겨도 바뀌지 않는다.
6. **Axicultus에서 송출이 시작되는 장이 바뀐다.**
   - F11, F8, 단추, "▾"는 그림이 보이는 장부터 보낸다. 전에는 찬양집의 곡을 F8이나 "▾"로 보내거나, 순서에 없는 항목을 보내거나, 출력이 꺼진 채 PPT의 다른 장을 골라 F11을 누르면 1장부터 나갔다.
   - 예배 순서를 두 번 누르면 늘 1장부터 시작하고 미리보기도 1장으로 간다. 전에는 PPT와, 찬양집에 없는 곡과 텍스트가 고른 장부터 나갔다. Axicultuss는 원래 그랬다.
7. Axicultus 어두운 테마에서 다음 항목 줄, 패널 머리와 막대, 라이브 제목 띠의 글자 대비가 모두 4.5:1 이상이다.

### 3. 고치기 전에 빨갛던 것

- 하네스의 새 확인을 main(07472ca6)에서도 돌렸다: `a079-base-ss-gallery`(PASS 1, FAIL 14)와 `a079-base-wpf-gallery`(FAIL 11). 모두 새 자리, 새 이름, 새 단추의 확인이다.
- 숨기기와 저장, 참조 알림, 보내는 장, 두 번 누르기, 그려지지 않은 장은 단위 테스트로 빨강을 먼저 보이고 고쳤다. 다시 켠 뒤의 상태는 하네스(`kept`)로도 보았다.
- 창을 가장 좁게 했을 때 예배 순서 열이 25px만 남는 것은 main도 같다. 그대로 두었다.

### 4. 하네스 실행

마지막 실행만 적는다. 모든 실행(앞의 것도 포함)에서 실제 데이터는 전부 `unchanged`였다. 실행 전마다 앱과 PowerPoint가 없고 모니터가 2대인지 확인했다.

| 실행 | 코드 | 시각 | 결과 |
|---|---|---|---|
| `a079-ss-gallery7` (gallery) | 4d068fbd | 01:29–01:33 | PASS 50, FAIL 0 |
| `a079-ss-live3` (smoke,liveview) | 4d068fbd | 01:33–01:39 | PASS 97, FAIL 0 |
| `a079-ss-caption4` (smoke,captiontab) | 4d068fbd | 02:11–02:14 | PASS 127, FAIL 0 |
| `a079-ss-kept2` (숨긴 채 닫고 다시 켬) | 4d068fbd | 01:42 | PASS 3, FAIL 0 |
| `a079-wpf-gallery6` (gallery) | fd864fba | 01:08–01:11 | PASS 30, FAIL 0 |
| `a079-wpf-live3` (liveview,captiontab) | fd864fba | 01:11–01:18 | PASS 168, FAIL 0 |
| `a079-wpf-set1`, `a079-wpf-kept1` (숨긴 채 닫고 다시 켬) | fd864fba | 01:27 | PASS 3과 4, FAIL 0 |

- fd864fba 뒤의 코드 변경은 Axicultuss뿐이라(4d068fbd) WPF는 다시 돌리지 않았다.
- **무효로 친 실행**: `a079-ss-caption2`(01:39, FAIL 5)는 앱이 뜨는 동안 모니터 두 대가 사라져 1024x768 한 대에서 시작했다. `a079-ss-caption3`(01:43, FAIL 4)은 도는 동안 다른 사람이 PC를 썼다. Windows 빠른 설정이 앞에 나온 기록이 있다. 같은 코드로 다시 돌린 `a079-ss-caption4`에서는 모두 통과했다. 이때 앞에 있는 창을 따로 기록했는데, 처음부터 끝까지 앱의 창만 앞에 있었고 다른 입력은 없었다. 두 번 다 실패했던 "취소하면 키보드가 예배 순서로 돌아온다"도 통과했다.
- **송출 화면**: 숨기기 전과 뒤의 앞 스크린이 한 픽셀도 다르지 않다.
- **큰 그림과 송출 화면**: 곡, 성경, 텍스트의 같은 장을 같은 크기로 줄여 비교해 허용한 차이 안에 있고, 나란히 놓은 그림도 같아 보인다. "우리교회말씀"의 글이 왼쪽 1%에서 시작하는 것은 송출 화면도 그렇다.
- **시편 119편**: Axicultuss 2285ms, 보이는 것 286ms(목표 2500/400). Axicultus 886ms, 보이는 것 197ms(목표 1500/300).

### 5. 그림을 열어 보고 찾아 고친 것

- 자막 탭에서 띄운 패널이 송출 단추를 가렸다.
- 숨기기 아이콘의 화살표가 그림 아이콘과 겹쳤다.
- Axicultus의 PPT 큰 그림에 운영자용 번호와 테두리가 함께 나왔다.
- Axicultus의 미리보기 목록이 고른 장을 따라 내려오지 않았다.
- Axicultuss에서 썸네일 줄을 켜면 큰 그림이 흐렸다(썸네일을 늘려 썼다). 이제 따로 그린다.
- Axicultus 어두운 테마에서 글자가 거의 보이지 않았다.

### 6. 리뷰, 빌드, 테스트

- `/code-review` 두 번. 첫 번째(high) 8건은 모두 고쳤다. 두 번째(medium) 7건 중 6건을 고쳤고, 1건은 일어날 수 없음을 테스트로 확인해 그대로 두었다.
- **두 번째 리뷰 뒤의 2237dc7c, fd864fba, 4d068fbd는 `/code-review`를 다시 돌리지 않았고, 관리자가 읽었다.** 큰 그림의 선명도, Axicultus 미리보기 목록의 스크롤, PPT 큰 그림의 표시, 하네스 확인이다.
- 4d068fbd에서 Debug와 Release 오류 0. 필터 없이 Axicultus.Tests 4575 통과(건너뜀 22), Axicultuss.Tests 812 통과(건너뜀 2), Axicultus.Analyzers.Tests 20 통과, 실패 0.

### 7. 보지 않은 것

- 소리가 있는 실제 동영상, 실제 ATEM과 OBS.
- 실제 PowerPoint 쇼에서 두 번 누르기가 걸리는 시간.
- Windows 고대비 화면(색은 코드로만 맞췄다).
- 실제 예배 순서에서의 손 조작. 하네스는 단추와 목록에 직접 명령을 보낸다.

### 8. 이 변경 밖에서 본 것(고치지 않음)

- Axicultus 어두운 테마: 폴더 상자의 흰 글자가 밝은 바탕에 있고, 예배 순서 도구 아이콘이 어두운 바탕에 어둡다.
- Axicultus 썸네일 줄(한 줄): 24장인 곡에서 마지막 썸네일이 다음 줄로 넘어가 거의 보이지 않는다(`a079-shown.png`). 폭을 더할 때의 반올림 때문으로 보이나 확인하지 않았다. 줄 나눔 코드는 main과 같다.
- Axicultuss를 1024x768 한 대에서 켰을 때 썸네일과 다음 항목의 그림에서 글이 오른쪽으로 잘렸다(무효로 친 `a079-ss-caption2`에서 한 번 봄). 송출 화면도 그런지는 보지 못했다.

### 9. 갤러리

`artifacts/a079-gallery/index.html`(a079 워크트리, git에 넣지 않음). 앞은 main의 `a079-base-*`, 뒤는 위의 마지막 실행이다.

### 10. 커밋 (07472ca6 위, 이 문서의 커밋 전까지)

- `420cafae` docs(a079): proposal, spec delta and tasks - the caption tab's big preview folds
- `5226c387` docs(a079): the operator meant the live tab's big output picture - hide and show it with one button
- `7848f669` fix(show): whether the reference alert runs comes from its time, not from the live picture's paints (Axicultuss)
- `0160295f` feat(live-view): hide and show the live tab's big output picture with one button (Axicultuss)
- `31079e6e` feat(live-view): hide and show the live tab's big output picture with one button (WPF); the live line stays in view
- `ba3e5537` docs(a079): the send next button moves beside send previous
- `202fd803` docs(a079): the strip's send buttons are icons
- `1239c45f` docs(a079): the live picture's surround looks like the caption tab's preview
- `9163ba25` docs(a079): the live picture's surround stays as it is (the operator cancelled it)
- `443ca6c4` docs(a079): the item settings panel moves beside the live column, at its left
- `8f25d55f` docs(a079): the mock the operator saw
- `ebafe876` fix(live-view): the live picture's button is an icon in the live title's band, so it stays under the mouse (both apps)
- `d9f4ea66` feat(live-view): the strip's send buttons are icons side by side at its left (both apps)
- `a29bf9d4` feat(live-view): the item settings panel stands between the worship list and the live column (Axicultuss)
- `42fd81ce` feat(live-view): the item settings panel stands between the worship order and the live column (WPF)
- `bf9bcdee` docs(a079): the decisions in the spec delta - the icon's place, the rail's icon, the fixed panel width, the saved height, the reference alert
- `08afbbd7` test(a079): harness checks - the picture's button, the panel's place, the strip's buttons, the reference alert, a restart
- `2115932b` fix(show): a reference alert due while the live picture is not painted goes on after a slide is turned (Axicultuss)
- `789ffb74` fix(a079): review findings - the live list is left as scrolled until it turns, the worship order's share on a resize (WPF); the keyboard in a moved row, the rail's line, the button's colours in high contrast (Axicultuss)
- `2f73a2f1` test(a079): a slide turned while the alert runs, the list scrolled by hand
- `de6b491e` test(a079): the Axicultuss checks: the clipped order column, a strip without a picture, hidden really hidden
- `786fba86` fix(ui): 'send again' without a digit in its icon; the live picture button's arrow clear of its icon
- `97cf8285` fix(ui): the floating item settings panel ends above the next strip, whose buttons send; the worship order's width survives a narrow window (WPF)
- `7976050a` test(a079): harness: the strip free under the peek, the order's width after a narrow window, real strip crops in WPF
- `6bba352c` docs(a079): spec: the peek above the strip, the icon without a digit, the narrow window
- `f50494de` fix(ui): the live picture button wide enough for its icon and its arrow (Axicultuss)
- `858bae07` feat(ui): the item settings' first tab is called Preview (미리보기), as the worship order marks the item
- `f1e590d6` docs(a079): the next item's picture and send buttons live in the open panel
- `ca5615e6` fix(show): the WPF app sends the preview's highlighted slide for a library song and a preview that is no order row too
- `b30074b8` feat(ui): the next item's picture and send buttons at the foot of the open item settings panel, under the live column while it is folded
- `0334bb1c` docs(a079): spec: the picture is the preview's highlighted slide, the live one leaves it, what is sent starts there
- `ca543145` test(a079): harness: the strip in the panel, the picture and n/m after every way to pick a slide, the foreground at the ATEM check
- `5103949f` fix(show): a double click on an order row starts the item at its first slide in the WPF app, and takes the preview with it
- `7c66dd82` fix(ui): the text on the next strip and the item settings panel's head is readable with the dark theme (WPF)
- `5e57167a` test(a079): harness: the large picture against the output of the same slide, the text on the bars with either theme
- `462c1858` fix(show): a deck's slide goes out as picked in the WPF app: sent before it is drawn, by a send that opens the output, and in the output panel while the output is off
- `cebca508` fix(ui): review: the strip's picture back after a low panel, the keyboard after a fold and a peek, a failed picture's tries, the order's width from a folded start
- `cfdbd415` test(a079): harness: the folded strip's crop
- `394eb654` fix(show): second review: the first slide's picture waited for a moment on a double click, the output panel draws a deck sent undrawn, a deck saved with fewer slides, the keyboard after a peek
- `5431d950` test(a079): harness: a double click on an order row
- `2fb7f7d7` docs(harness): the a079 checks in the READMEs
- `50e6c2df` docs(a079): proposal: what is sent in the WPF app, the dark theme
- `4f852164` docs(a079): proposal: the operator's request in our words
- `2237dc7c` fix(ui): the strip's own picture as sharp as the output shrunk; harness: the checks of the last runs that looked at the wrong thing
- `fd864fba` fix(ui): the preview list keeps its highlighted line in view, and the strip's picture of a deck has no operator marks (WPF)
- `4d068fbd` fix(ui): the strip's large picture is drawn on its own once the slides row has its slides (the row's picture was soft at that size)
