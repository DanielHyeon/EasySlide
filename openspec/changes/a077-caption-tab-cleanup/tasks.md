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
