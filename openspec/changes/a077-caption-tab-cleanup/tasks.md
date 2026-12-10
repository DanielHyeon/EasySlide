# a077 tasks

Start from main after a076 is merged and archived. Both apps. Most of the caption-tab work is in the shared `Axicultus.Captions` library.

## 1. Before you change anything

- [ ] 1.1 Take "before" gallery pictures from main with both harnesses (captiontab, liveview). Include:
  - the caption tab with a song and with a PPT;
  - the settings window;
  - the ATEM settings window;
  - the View menu.
- [ ] 1.2 Write failing tests or harness checks first for the three risky behaviours. Each must FAIL on main.
  - "다음" with sync off on a song moves the output page.
  - Space on the caption tab steps, and does not show or hide.
  - The overlap warning shows.
  - 결과(단위 테스트): `Axicultus.Tests/Shell/CaptionCleanupTests.cs` 3개를 3f1ebc49(a077-base 워크트리)에서 실행 — 2026-12-11 04:55:01–04:55:53, **3/3 FAIL** (다음: PagesAsked 기대 [1] 실제 [] / Space: Assert.True 실패(자막이 숨겨짐) / 겹침 경고: Assert.NotNull 실패). a077 브랜치에서는 3/3 PASS.

## 2. Caption tab (Axicultus.Captions, both apps)

- [ ] 2.1 "다음/이전" always step.
  - Make `Step(int)` do what `StepPicked` does for non-deck items, whatever the sync setting.
  - When a step cannot happen, show the reason in red under the buttons.
  - The dashed "next" card must be the card that "다음" goes to.
- [ ] 2.2 Replace the sync checkbox with a two-part selector "자막만 넘김 | 화면도 넘김".
  - It saves to the same key.
  - The "다음" text follows the choice.
  - For song, Bible and text items it is greyed, with the tooltip from the spec.
- [ ] 2.3 Show "자동 넘김" as "찬양 듣고 넘기기", with a "듣는 중" band and the progress while it is on.
- [ ] 2.4 Keys:
  - Space on the caption tab = 다음. F6 and the switch are the only show/hide.
  - Esc still hides.
  - Space still types in text boxes and during Korean composition, and presses a focused checkbox, selector or button.
  - Axicultuss: update `CaptionTabKey` / `GlobalHookTakes` to match.
- [ ] 2.5 Names: apply the "화면 이름" table in ko and en resx, including tooltips and automation names. Fix "자막 설정(⚙)" tooltips. Add the "가져올 곳" and "보낼 모양" labels. Keep the saved keys.
- [ ] 2.6 Overlap warning: "앞 스크린" plus "키 화면" or "ATEM 미디어 풀" shows an orange warning next to the destinations. It never blocks.
- [ ] 2.7 Status chip row (OBS, ATEM, key screen, recording) above the preview.
  - Grey when unused, green when OK, red with short text on a problem.
  - Clicking a chip shows details and fix buttons.
  - Move the scattered status texts into it. The hint line only reports the operator's last action.
- [ ] 2.8 Put a "복구…" button next to the recovery hint.
- [ ] 2.9 Position: "자막 3/7" large next to 이전/다음, with the item name small under it. Give the step-card area the "자막 단계 · 송출 중 항목" label.
- [ ] 2.10 "모양 ▸" fold.
  - Closed by default; the state is saved.
  - The header shows a one-line summary of the current style.
  - Move the destinations next to the status chips.
- [ ] 2.11 Move the caption settings window's "ATEM 자막" card to the ATEM settings window.
  - The card has the key screen monitor and key colour, and the media pool keyer, slots and CUT/AUTO.
  - Same files and same keys.
  - Every tooltip that names where to set them points at "ATEM 설정".

## 3. ATEM row (Axicultus.Atem)

- [ ] 3.1 Rename the buttons to "ATEM 1"~"ATEM 4". Name the gear "ATEM 설정".
- [ ] 3.2 The row's status text moves to the ATEM chip. On the live tab, show a small status dot with a tooltip at the row's end.

## 4. Main window (live-view)

- [ ] 4.1 Add a View-menu "썸네일 줄" toggle in both apps, default OFF and saved.
  - When it is off, there is no slides row and no grip, and nothing is drawn or prefetched.
  - Turning it on draws the current preview item first.
  - The worship list height does not change.
  - Keep the code.
- [ ] 4.2 The item settings panel header shows "다음 송출(F11) · name" or "지금 송출 중 · name", in both apps.
- [ ] 4.3 Check the a076 behaviours with the slides row on and off:
  - the picture fit;
  - the close-time save;
  - no keyboard taken on the caption tab;
  - the small picture always showing, and never black.

## 5. Tests, harness, gallery

- [ ] 5.1 Unit tests for each new rule: step always moves, the selector replaces sync with the same saved value, the overlap warning, chip states, the toggle saved and loaded, and the header text.
- [ ] 5.2 Harness:
  - Extend the captiontab and liveview phases in both apps to check each new behaviour.
  - Each new check must FAIL on main where the behaviour is new.
  - Real data must stay unchanged in every run.
  - Ask the manager for the harness slot before each run.
- [ ] 5.3 Take "after" gallery pictures for the same views as 1.1. Add:
  - the "모양" fold open and closed;
  - the overlap warning;
  - a red chip with its detail open;
  - the ATEM settings window with the moved card;
  - the slides row off and on.
- [ ] 5.4 Build Debug and Release with 0 errors. Run every test project with no filters.
- [ ] 5.5 Run `/code-review high` on the branch diff and fix the findings.

## 6. Results

- [ ] 6.1 Write the results in Korean below: every run with its time, PASS/FAIL counts and real-data lines, the gallery path, and the commit list.

### 6.2 main(3f1ebc49)에서의 실행 — 새 확인이 빨간지

| 실행 | 시각 (2026-12-11) | 결과 | 실제 데이터 |
|---|---|---|---|
| 1 Axicultuss `a077-base-ss1` (captiontab,liveview,gallery) | 05:51:17–05:58:12 | 새 확인 20개 FAIL(의도한 대로), 옛 확인 FAIL 0 | 비교한 항목 모두 `unchanged` |
| 2 Axicultus(WPF) `a077-base-wpf1` (captiontab,liveview,gallery) | 05:59:50–06:05:09 | **불완전.** 새 확인 4개 FAIL(줄·헤더). 자막 탭 공용 확인은 돌지 않음(세 쪽 이상인 항목을 앞 8개에서 못 찾아 단계가 일찍 끝남, 하네스 수정 실수). 옛 확인 2개 FAIL(그림 `chords`, `region2`: 자막 탭이 열린 채 liveview가 시작된 탓으로 보임, 다시 돌려 확인) | 실행기가 비교한 항목 `unchanged`. `%APPDATA%\Axicultuss`, `C:\EasiSlides` 전체, `D:\예배자료`, 레지스트리는 그때 실행기가 비교하지 않았고, 실행 뒤 따로 잰 해시가 실행 1 끝의 값과 같음 |
| 2 다시 Axicultus(WPF) `a077-base-wpf2` (captiontab,liveview,gallery) | 06:12:28–06:18:22 | 새 확인 21개 FAIL(의도한 대로. 공용 16, 줄·헤더 5: "줄 끄기"는 두 단계에서 한 번씩), 옛 확인 FAIL 0. `chords`, `region2`도 PASS: 앞 실행의 두 FAIL은 자막 탭이 열린 채 liveview가 시작된 탓이 맞음 | 넓힌 목록(8개 폴더, 레지스트리 3개) 모두 `unchanged` |

실행 1의 새 확인 20개 구분(실행 2 다시의 21개도 같은 확인이다):

- **동작이 달랐던 것 (7)**: 자막만 넘김일 때 찬양에서 "다음"이 쪽을 넘기지 않음(위험 1) / Space가 자막을 숨김(위험 2) / 마지막 쪽에서 "이전"도 넘기지 않음 / 썸네일 줄이 처음부터 보임 / 자막 설정 창에 "ATEM 자막" 카드가 있음 / ATEM 버튼 이름이 "카메라 1~4", 톱니가 "ATEM 연결 설정" / ATEM 설정 창에 카드가 없음
- **컨트롤이나 글이 없던 것 (13)**: 위치와 항목 이름 / 빨간 까닭 줄 / 넘기는 범위 막대 / 막대가 저장값을 따름 / 이름표와 "복구…" / 상태 칩 / "모양" 접기 / 겹침 경고 켜짐(위험 3) / 겹침 경고 꺼짐 / ATEM 상태 점 / 보기 메뉴의 썸네일 줄 항목 / 항목 설정 헤더 "지금 송출 중" / 헤더 "다음 송출(F11)"
