# a077 tasks

Start from main after a076 is merged and archived. Both apps. Most of the caption-tab work is in the shared `Axicultus.Captions` library.

## 1. Before you change anything

- [x] 1.1 Take "before" gallery pictures from main with both harnesses (captiontab, liveview). Include:
  - the caption tab with a song and with a PPT;
  - the settings window;
  - the ATEM settings window;
  - the View menu.
- [x] 1.2 Write failing tests or harness checks first for the three risky behaviours. Each must FAIL on main.
  - "다음" with sync off on a song moves the output page.
  - Space on the caption tab steps, and does not show or hide.
  - The overlap warning shows.
  - 결과(단위 테스트): `Axicultus.Tests/Shell/CaptionCleanupTests.cs` 3개를 3f1ebc49(a077-base 워크트리)에서 실행 — 2026-12-11 04:55:01–04:55:53, **3/3 FAIL** (다음: PagesAsked 기대 [1] 실제 [] / Space: Assert.True 실패(자막이 숨겨짐) / 겹침 경고: Assert.NotNull 실패). a077 브랜치에서는 3/3 PASS.

## 2. Caption tab (Axicultus.Captions, both apps)

- [x] 2.1 "다음/이전" always step.
  - Make `Step(int)` do what `StepPicked` does for non-deck items, whatever the sync setting.
  - When a step cannot happen, show the reason in red under the buttons.
  - The dashed "next" card must be the card that "다음" goes to.
- [x] 2.2 Replace the sync checkbox with a two-part selector "자막만 넘김 | 화면도 넘김".
  - It saves to the same key.
  - The "다음" text follows the choice.
  - For song, Bible and text items it is greyed, with the tooltip from the spec.
- [x] 2.3 Show "자동 넘김" as "찬양 듣고 넘기기", with a "듣는 중" band and the progress while it is on.
- [x] 2.4 Keys:
  - Space on the caption tab = 다음. F6 and the switch are the only show/hide.
  - Esc still hides.
  - Space still types in text boxes and during Korean composition, and presses a focused checkbox, selector or button.
  - Axicultuss: update `CaptionTabKey` / `GlobalHookTakes` to match.
- [x] 2.5 Names: apply the "화면 이름" table in ko and en resx, including tooltips and automation names. Fix "자막 설정(⚙)" tooltips. Add the "가져올 곳" and "보낼 모양" labels. Keep the saved keys.
- [x] 2.6 Overlap warning: "앞 스크린" plus "키 화면" or "ATEM 미디어 풀" shows an orange warning next to the destinations. It never blocks.
- [x] 2.7 Status chip row (OBS, ATEM, key screen, recording) above the preview.
  - Grey when unused, green when OK, red with short text on a problem.
  - Clicking a chip shows details and fix buttons.
  - Move the scattered status texts into it. The hint line only reports the operator's last action.
- [x] 2.8 Put a "복구…" button next to the recovery hint.
- [x] 2.9 Position: "자막 3/7" large next to 이전/다음, with the item name small under it. Give the step-card area the "자막 단계 · 송출 중 항목" label.
- [x] 2.10 "모양 ▸" fold.
  - Closed by default; the state is saved.
  - The header shows a one-line summary of the current style.
  - Move the destinations next to the status chips.
- [x] 2.11 Move the caption settings window's "ATEM 자막" card to the ATEM settings window.
  - The card has the key screen monitor and key colour, and the media pool keyer, slots and CUT/AUTO.
  - Same files and same keys.
  - Every tooltip that names where to set them points at "ATEM 설정".

## 3. ATEM row (Axicultus.Atem)

- [x] 3.1 Rename the buttons to "ATEM 1"~"ATEM 4". Name the gear "ATEM 설정".
- [x] 3.2 The row's status text moves to the ATEM chip. On the live tab, show a small status dot with a tooltip at the row's end.

## 4. Main window (live-view)

- [x] 4.1 Add a View-menu "썸네일 줄" toggle in both apps, default OFF and saved.
  - When it is off, there is no slides row and no grip, and nothing is drawn or prefetched.
  - Turning it on draws the current preview item first.
  - The worship list height does not change.
  - Keep the code.
- [x] 4.2 The item settings panel header shows "다음 송출(F11) · name" or "지금 송출 중 · name", in both apps.
- [x] 4.3 Check the a076 behaviours with the slides row on and off:
  - the picture fit;
  - the close-time save;
  - no keyboard taken on the caption tab;
  - the small picture always showing, and never black.

## 5. Tests, harness, gallery

- [x] 5.1 Unit tests for each new rule: step always moves, the selector replaces sync with the same saved value, the overlap warning, chip states, the toggle saved and loaded, and the header text.
- [x] 5.2 Harness:
  - Extend the captiontab and liveview phases in both apps to check each new behaviour.
  - Each new check must FAIL on main where the behaviour is new.
  - Real data must stay unchanged in every run.
  - Ask the manager for the harness slot before each run.
- [x] 5.3 Take "after" gallery pictures for the same views as 1.1. Add:
  - the "모양" fold open and closed;
  - the overlap warning;
  - a red chip with its detail open;
  - the ATEM settings window with the moved card;
  - the slides row off and on.
- [x] 5.4 Build Debug and Release with 0 errors. Run every test project with no filters.
- [x] 5.5 Run `/code-review high` on the branch diff and fix the findings.

## 6. Results

- [x] 6.1 Write the results in Korean below: every run with its time, PASS/FAIL counts and real-data lines, the gallery path, and the commit list.

### 6.2 main(3f1ebc49)에서의 실행 — 새 확인이 빨간지

| 실행 | 시각 (2026-12-11) | 결과 | 실제 데이터 |
|---|---|---|---|
| 1 Axicultuss `a077-base-ss1` (captiontab,liveview,gallery) | 05:51:17–05:58:12 | 새 확인 20개 FAIL(의도한 대로), 옛 확인 FAIL 0 | 비교한 항목 모두 `unchanged` |
| 2 Axicultus(WPF) `a077-base-wpf1` (captiontab,liveview,gallery) | 05:59:50–06:05:09 | **불완전.** 새 확인 4개 FAIL(줄·헤더). 자막 탭 공용 확인은 돌지 않음(세 쪽 이상인 항목을 앞 8개에서 못 찾아 단계가 일찍 끝남, 하네스 수정 실수). 옛 확인 2개 FAIL(그림 `chords`, `region2`: 자막 탭이 열린 채 liveview가 시작된 탓으로 보임, 다시 돌려 확인) | 실행기가 비교한 항목 `unchanged`. `%APPDATA%\Axicultuss`, `C:\EasiSlides` 전체, `D:\예배자료`, 레지스트리는 그때 실행기가 비교하지 않았고, 실행 뒤 따로 잰 해시가 실행 1 끝의 값과 같음 |
| 2 다시 Axicultus(WPF) `a077-base-wpf2` (captiontab,liveview,gallery) | 06:12:28–06:18:22 | 새 확인 21개 FAIL(의도한 대로. 공용 16, 줄·헤더 5: "줄 끄기"는 두 단계에서 한 번씩), 옛 확인 FAIL 0. `chords`, `region2`도 PASS: 앞 실행의 두 FAIL은 자막 탭이 열린 채 liveview가 시작된 탓이 맞음 | 넓힌 목록(8개 폴더, 레지스트리 3개) 모두 `unchanged` |

실행 1의 새 확인 20개 구분(실행 2 다시의 21개도 같은 확인이다):

- **동작이 달랐던 것 (7)**: 자막만 넘김일 때 찬양에서 "다음"이 쪽을 넘기지 않음(위험 1) / Space가 자막을 숨김(위험 2) / 마지막 쪽에서 "이전"도 넘기지 않음 / 썸네일 줄이 처음부터 보임 / 자막 설정 창에 "ATEM 자막" 카드가 있음 / ATEM 버튼 이름이 "카메라 1~4", 톱니가 "ATEM 연결 설정" / ATEM 설정 창에 카드가 없음
- **컨트롤이나 글이 없던 것 (13)**: 위치와 항목 이름 / 빨간 까닭 줄 / 넘기는 범위 막대 / 막대가 저장값을 따름 / 이름표와 "복구…" / 상태 칩 / "모양" 접기 / 겹침 경고 켜짐(위험 3) / 겹침 경고 꺼짐 / ATEM 상태 점 / 보기 메뉴의 썸네일 줄 항목 / 항목 설정 헤더 "지금 송출 중" / 헤더 "다음 송출(F11)"

### 6.3 a077에서의 실행

모든 실행에서 실행기가 비교한 실제 데이터 항목은 전부 `unchanged`였다(Axicultuss 24개, WPF 11개. 일부는 앞뒤 모두 `MISSING`). 시각은 모두 2026-12-11.

| 실행 | 시각 | 결과 |
|---|---|---|
| `a077-unknown` (없는 단계 이름) | 06:24:04–06:24:41 | 앱을 띄우지 않고 종료 코드 5 |
| `a077-ss1` Axicultuss 전체 | 06:30:15–06:36:35 | FAIL 2, 하네스 오류 1. 하네스 수정 실수(갤러리가 중간에 끊김, 라이브 가사 높이를 되돌리지 않음) |
| `a077-ss2` Axicultuss 전체 | 06:41:44–06:48:51 | PASS 173, FAIL 2. 가사 높이 1px 반올림(746→745)을 칸의 높이 하나로만 보던 확인. 실제로 놓인 높이마다 보게 고침 |
| `a077-upgrade` 업데이트 뒤 첫 시작 | 06:50:17–06:50:54 | PASS 2. 썸네일 줄 값이 없고 손으로 맞춘 746: 시작도 닫기도 746 그대로 |
| `a077-kept-nofix` (ATEM 점 고침을 뺌) | 06:51:28–06:52:10 | 점 확인 FAIL(의도한 대로) |
| `a077-kept` | 06:52:10–06:52:37 | PASS 3 |
| `a077-ss3` Axicultuss 전체 | 06:52:45–06:59:33 | PASS 175, FAIL 0. 그림에서 작은 그림의 검은 상자를 발견 |
| `a077-wpf1` WPF 전체 | 07:07:22–07:14:12 | PASS 126, FAIL 0. 그림에서 작은 그림이 검은 상자 속 몇 픽셀임을 발견 |
| `a077set` → `a077kept` (WPF, 다시 시작) | 07:14:30–07:15:05 | PASS 2, PASS 2. 썸네일 줄과 "모양"이 고른 대로 |
| `a077-wpf2-nofix` (WPF 작은 그림 고침을 뺌) | 07:25:01–07:27:31 | 작은 그림 확인 FAIL 5(의도한 대로), 종료 코드 1 |
| `a077-wpf2` WPF 전체(liveview, splitter, gallery 포함) | 07:27:31–07:34:01 | PASS 128, FAIL 0 |
| `a077-ss4` Axicultuss 전체 | 07:34:17–07:41:11 | PASS 178, FAIL 0 |
| `a077-ss4-nofix` (열쇠 고침만 뺌) | 07:41:28–07:44:09 | FAIL 2(그림 없는 항목 뒤 작은 그림이 돌아오지 않음). 다른 예배 순서 확인은 PASS |
| `a077-ss5-nofile` (파일 없음 처리만 뺌) | 07:49:28–07:52:07 | PASS 126, FAIL 0 |
| `a077-outputlines` (WPF, 재기만) | 07:52:17–07:52:57 | 송출 창은 네 줄을 모두 그림(6.6의 1) |
| `a077-ss6-oldstrip` (작은 그림 코드를 f83acb59로) | 08:04:53–08:07:57 | FAIL 3: 다른 예배 순서, 가장 좁은 폭의 작은 그림, 그림만 다시 그리는 함수 없음 |
| **`a077-ss7` Axicultuss 전체(마지막)** | 08:07:57–08:14:54 | **PASS 178, FAIL 0** |
| **`a077-wpf3` WPF captiontab(마지막)** | 08:14:54–08:16:58 | **PASS 70, FAIL 0** |

WPF의 liveview·splitter·gallery 단계는 `a077-wpf2`(b4e59042)가 마지막이다. 그 뒤 WPF에 닿는 제품 변경은 자막 탭의 영어 이름과 흐린 넘기는 범위 막대뿐이고 `a077-wpf3`가 본다. 다시 시작 확인(`a077set`, `a077kept`, `a077-upgrade`)은 작은 그림 고침 전에 돌렸다. `splitter` 단계는 폭을 적기만 하고 PASS/FAIL이 없다.

### 6.4 그림을 열어 보고 찾은 것 (확인은 모두 초록이었다)

- **Axicultuss 작은 그림의 검은 상자** (main에도 있음): 다른 예배 순서를 연 뒤 앞선 실행 4번 중 3번(`a077-base-ss1`, `a077-ss1`, `a077-ss3`)에서 검었고 `a077-ss2`에서는 정상이었다. 목록을 읽는 동안 밀린 라이브 화면의 박자(600ms)가 첫 장을 그리기 전에 오면, 옛 코드는 앞 항목의 열쇠를 그대로 두고 다시 시도하지 않았다. 하네스가 그 박자를 일부러 넣으면 옛 코드는 앞 항목의 열쇠를 든 채 그림이 비고(`a077-ss6-oldstrip` FAIL), 새 코드는 PASS다(`a077-ss7`). 앞선 세 실행이 바로 이 길을 탔는지는 그때 상태가 기록되지 않아 직접 확인되지 않았지만 증상이 같다. 우연히 나타나므로 고침을 하나씩 뺀 두 실행이 이 확인을 통과한 것은 증거가 되지 않는다.
- **WPF 작은 그림** (main에도 있음): 붓이 장면 밖으로 나간 그림까지 담아, 장면이 검은 상자 속 몇 픽셀로 보였다. 장면 크기만 담게 했고, 확인은 작은 그림을 장면과 비교한다. 16:9와 4:3을 오가도 따라온다.
- **그림이 없거나 아직 없는 항목**: 두 앱 모두 검은 상자 대신 그 줄의 배경. Axicultuss는 박자마다 파일만 찾는다(한 번에 0.25ms, 로그 0자, PowerPoint 띄우지 않음). 망가진 그림 파일은 따로 시험하지 않았다.
- **"악보+글자"가 잘림** (a077에서 생김): 이름표가 자리를 차지해서. 339와 300 DIP에서 두 언어로 단위 테스트(고치기 전 FAIL).
- **흐린 넘기는 범위 막대가 "자막만 넘김"으로 보임** (a077에서 생김, 관리자가 그림에서 발견): 찬양·성경·Text에서는 "화면도 넘김"으로 보이고 저장된 선택은 그대로다. 단위 테스트(고치기 전 FAIL).

### 6.5 코드 리뷰, 빌드, 테스트, 갤러리

- `/code-review high` 첫 번째(전체): 10건과 목록 밖 1건, 모두 고침(36831d52). 두 번째(36831d52 뒤의 제품 커밋, b4e59042까지): 6건 중 3건 고침, 3건은 a077 전부터 있던 것이라 6.6으로 넘김. 그 뒤의 작은 제품 커밋 세 개(388507f3, 6ce5c8ec, 61dae32b)는 리뷰를 돌리지 않았고 테스트와 마지막 실행이 본다.
- 빌드(a8900ec7): Debug, Release 오류 0.
- 전체 테스트(필터 없음, a8900ec7): Axicultus.Tests 4527 통과·실패 0·건너뜀 22, Axicultuss.Tests 791 통과·실패 0·건너뜀 2, Axicultus.Analyzers.Tests 20 통과·실패 0.
- "복구…" 질문의 주인 창은 어느 창이 넘어가는지만 테스트한다(실제 메시지 상자는 열지 않음). 실제 ATEM과 OBS는 연결해 보지 않았다.
- 갤러리(앞/뒤): `artifacts/a077-gallery/index.html`(a077 워크트리, git에 넣지 않음). 뒤 그림은 `a077-ss7`과 `a077-wpf3`, WPF 설정 창 두 개와 본창은 `a077-wpf2`.

### 6.6 다음 변경으로 넘김

1. **WPF 썸네일이 마지막 줄을 자른다** (main에도 있음). "사도신경" 2, 7, 10장의 썸네일에서 끝줄이 잘린다. 송출 창은 자르지 않는다: 글 영역 2048x1152, 글 자리 높이 1036에 네 줄 1034.4, 글꼴 171, 화면 캡처(2560x1440)에서 다섯 장(2, 3, 7, 8, 10) 모두 네 줄. 그래서 a075의 "그림은 송출과 같다"가 썸네일에서 깨진다. 쪽이 바뀌는 동안의 송출 창은 보지 않았다.
   - 단서(증명 안 됨): 잘린 장은 모두 네 줄이고 바로 앞 장의 줄 수가 더 적다(1, 6, 9장). 앞 장도 네 줄인 3, 8장은 온전하다. 줄은 장면 하나를 돌려 쓰며 그린다: `Axicultus/MainWindow.LiveView.NextSlides.cs` 480 `DrawSlidePicture`, 494 `LayOutScene`, 505 `DrawScene`. 글은 `Axicultus/Controls/LyricParagraphSurface.cs` 181 `OnRender`에서 `RenderSize`로 잘린다: 앞 장의 높이가 남는지 볼 것.
   - 캡처, 로그, 재는 코드: `artifacts/a077-gallery/output-lines/`. Axicultuss에서 같은 장을 찍은 그림은 찾지 못했다.
2. **Axicultuss: 썸네일 줄이 꺼져 있을 때 그리기가 한 번 실패하면 작은 그림이 다음 고르기까지 빈다.** `Axicultuss/Forms/FrmMain.LiveView.NextSlides.cs` 830–838 `NextStripPicture`: 실패와 "그린 것 없음"이 "나중에 다시"가 아니라 끝으로 기록된다. 횟수를 정해 다시 시도하는 쪽이 좋다(끝없이 다시 그리지 않게).
3. **WPF: 새 덱을 읽는 동안 작은 그림이 앞 덱의 장을 새 제목 옆에 보인다.** `Axicultus/Shell/MainViewModel.cs` 1040 `HasNextPicture`와 1036 `HasPreviewVisualSource`: `PowerPoint.PreviewImage`가 새 그림이 올 때까지 앞 것이다. `Axicultus/Rendering/PowerPointPreviewViewModel.cs` 104 `LoadedContentPath`가 항목의 파일과 같은지 보면 된다.
4. **WPF: 썸네일 줄이 켜져 있으면 그림 없는 동영상에 검은 칸 하나가 보인다.** `Axicultus/MainWindow.LiveView.NextSlides.cs` 306–311 `LoadNextSlides`: 쪽이 없는 항목은 늘 장면 하나를 넣는다. `HasNextPicture`일 때만 넣으면 된다.

### 6.7 커밋 (3f1ebc49 위, 이 문서의 커밋 전까지)

- `88eb391e` docs(a077): proposal, tasks and spec deltas for the caption tab cleanup
- `4e400292` test(a077): the three risky caption tab behaviours (red on 3f1ebc49)
- `9f13340f` docs(a077): spec delta - the five decisions (chip details, connecting ATEM, Previous text, the card applies at once, key chip name)
- `ba67766c` feat(a077): ATEM row buttons "ATEM 1~4", status dot, settings window takes sections
- `6b796ce7` feat(a077): caption tab cleanup - steps always move, scope selector, status chips, look fold
- `40022b32` fix(a077): the scope selector follows a deck being followed; the look fold opens by automation too
- `10f6f66d` feat(a077): View > slides row (off by default, saved) in both apps; item settings header says next or live
- `9999be39` test(a077): harness checks for the caption tab cleanup, the slides row and the header in both apps
- `7b21399d` test(a077): View menu picture in the WPF check, F2 stage name kept; tasks 1.2 red result recorded
- `3bb19578` fix(harness): an unknown phase refuses the WPF run (exit 5) instead of a WARN line
- `83d4735e` test(harness): the WPF run compares all the real data folders and registry keys
- `d405181b` test(a077): the slides row and the look fold after a restart; the WPF caption phase finds a three-page row and ends on the live tab
- `f21d3e12` fix(harness): a WPF run with a FAIL line or changed real data no longer ends with exit 0
- `36831d52` fix(a077): review findings - a page not turned is told, a stale reason goes, grey OBS chip, Esc on the chip details
- `9c0ddb30` docs(a077): runs 1 and 2 on 3f1ebc49, red checks split into behaviour and missing control
- `f1ee4775` test(a077): the recover question's owner, the open ATEM window's card, the ATEM dot after the captions stop
- `921ff09b` test(a077): the Axicultuss gallery opens the ATEM window again, the live list is put back, element pictures keep their shape
- `4f36a511` test(a077): the first start after the update keeps the live list's height; its rounding counts at both column heights
- `f83acb59` fix(harness): the Axicultuss run waits for its PowerPoint to go and fails (17) when it stays
- `50230129` fix(a077): the source and display choices show their whole text at the least width
- `510127d6` fix(live-view): the strip's small picture is tried again when its first try came too early (it stayed black)
- `5073cb2c` test(a077): the source choices' panel may be any panel
- `92d7c84c` fix(live-view): the WPF strip's small picture is the whole scene, not a few pixels of it in a black box
- `b4e59042` fix(live-view): no picture in the strip is the strip's own background, never a black box
- `388507f3` fix(a077): the English source choices fit the tab's own least width too
- `6ce5c8ec` fix(live-view): the strip follows a deck's new slide count and the item's changed words
- `61dae32b` fix(a077): the greyed scope selector shows what Next does there, "screen too"; the kept choice is untouched
- `a8900ec7` test(a077): the greyed selector's harness check compiles
