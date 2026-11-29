# a055 설계: PPT 썸네일 한 줄에 3개

## 1. 현재 구조 (영향 근거)

- `Axicultuss/Forms/PowerPointThumbnailPanel.cs`: `FlowLayoutPanel`(자동 스크롤). `Display(prefix, requestedSlide, toolTip)`가 `width = (Width - 35) / 3`, 높이는 슬라이드 비율로 정해 모든 썸네일(`ImageCanvas`)을 `BuildImageThumbnail`로 그 크기로 만든다. `renderedWidth`가 같으면 다시 만들지 않는다.
- `ImageCanvas.BuildImageThumbnail`(`ImageCanvas.cs` 448줄~): `Size = (requestedWidth, height)`. 여백은 컨트롤 기본값이다(따로 정하지 않는다).
- 부르는 곳: `FrmMain.DisplayPowerPointThumbnails`(`FrmMain.Layout.cs` 393줄), `panelPreviewTop_Resize`·`panelOutputTop_Resize`(`FrmMain.Events.cs` 112~141줄: 칸이 보일 때만), 자막 탭에서 라이브 탭으로 돌아올 때(`FrmMain.Captions.cs` 218줄: 숨겨진 동안 `panelOutputTop`의 크기가 바뀌었을 때만).
- 앱은 `HighDpiMode.SystemAware`(`Program.cs` 79줄). 이 PC는 두 모니터 모두 125%라 세로 스크롤바가 21화소다.
- 하네스 그림 `a054v-captiontab-ppt-narrower-live.png`(창 폭 1671): 3개가 놓이지만 셋째 썸네일의 오른쪽 끝이 스크롤바 1화소 앞이다.

## 2. 결정

- 썸네일 폭은 고정값 35가 아니라 실제 값으로 계산한다: 칸의 안쪽 폭에서 세로 스크롤바의 폭(언제나 그 자리를 남겨 둔다: 스크롤바가 생겼다 없어져도 줄이 바뀌지 않게)과 썸네일 셋의 좌우 여백, 칸의 안쪽 여백을 뺀 것을 3으로 나눈다. 한 줄에 3개가 반드시 들어가고 4개는 들어가지 않는다.
- 칸 자신의 크기가 바뀌면 썸네일을 다시 맞춘다(부르는 쪽의 `Resize` 처리에만 기대지 않는다). 이미 그린 그림을 다시 읽지 않고 크기만 바꿀 수 있으면 그렇게 한다.
- 미리보기 칸과 라이브 칸은 같은 클래스라 함께 고쳐진다.
- Phase 0에서 2개씩 놓이는 조건을 테스트로 재현한다(칸 폭의 범위, 스크롤바 폭 17·21·26, 스크롤바가 있을 때와 없을 때, 그린 뒤에 칸이 좁아질 때). 재현된 원인이 위와 다르면 design 4에 적고 그 원인을 고친다.

## 3. 사람이 확인할 것

- 실제 앱에서 지금 2개씩 보이던 창 크기 그대로 라이브 탭의 썸네일이 3개씩 놓이는지.

## 4. 구현 뒤 기록

### 4.1 재현 (Phase 0, 제품 코드를 고치기 전)

- 방법: `Axicultuss.Tests`에서 실제 `PowerPointThumbnailPanel`(AutoScroll, `CreateControl`로 핸들만 만들고 화면에 띄우지 않음)과 `ImageCanvas`, 가짜 슬라이드 그림(160×90 PNG, `SlideImageManifest.ImagePath(prefix, n)` 이름, 임시 폴더). 테스트 프로세스의 `SystemInformation.VerticalScrollBarWidth`는 **21**이고 실제 칸도 `Width - ClientSize.Width = 21`이었다(이 PC 125%, 테스트 프로세스가 시스템 DPI를 그대로 받음). 그래서 21화소 경우를 실제 배치로 쟀다. 17·26·34는 아래 계산 함수의 테스트로만 덮는다.
- 18장, 칸 높이 400, 폭 300..1300을 1화소씩 올리며(그리고 1500·1800·2200·2500·2800) 매번 `Display`(부르는 쪽 Resize 처리와 같다): **1006개 폭 가운데 965개에서 한 줄 2개**(셋째가 둘째 줄, 예: 폭 341에서 위치 3,3,71). 3개로 남은 41개는 300..340, 곧 아직 세로 스크롤바가 없던 폭뿐이다.
- 3장(스크롤바 없음): 2500·2800 두 폭만 2개. 썸네일 높이가 칸 높이 400을 넘어 스크롤바가 생긴 경우다.
- 새 칸을 폭마다 만들어 처음 `Display`(그때는 스크롤바가 없음): 146개 폭 모두 3개. 다만 셋째가 스크롤바 아래까지 가고 가로 스크롤바가 생긴다(예: 폭 1500, 클라이언트 1479, 셋째 오른쪽 끝 1479에 여백 3이 더 나감). 같은 폭에서 `PerformLayout`이나 다른 덱을 `Display`해도 3개(가로 스크롤 범위가 넓어져 있어서).
- 폭 800에서 처음 그린 뒤 폭을 바꾸고 `Display`: 799·797·790·700(좁아짐)·801은 3개, **803·810·900(넓어져 썸네일 폭이 커짐)은 2개**(가로 스크롤바가 사라지고 클라이언트 폭으로 다시 배치됨).
- 폭만 바꾸고 `Display`를 부르지 않으면(좁아짐·넓어짐 모두) 배치는 그대로 3개지만 썸네일 폭이 칸에 맞지 않는다. 숨긴 부모 안에서 그린 뒤 다른 폭으로 보이게 해도 같다(3개, 폭은 예전 그대로).

### 4.2 원인

`Display`의 썸네일 폭 `(Width - 35) / 3`에서 35는 100% 배율의 스크롤바 17화소와 썸네일 셋의 좌우 여백 18(3+3씩)의 합이라, 125%(스크롤바 21화소)에서는 세 칸이 스크롤바 옆 공간보다 2~4화소 넓다. 그래서 세로 스크롤바가 이미 보이는 상태에서 새 폭으로 다시 배치되면(창·구분선을 넓힐 때 등) `FlowLayoutPanel`이 셋째를 다음 줄로 넘기고, 스크롤바가 없을 때 처음 배치된 경우만 셋째가 스크롤바 밑으로 들어간 채 3개로 남는다(하네스 그림이 그 경우). 곧 2개가 되는지는 배율과 배치 이력에 달려 있었다. 오늘의 다른 변경과는 관계없다.

### 4.3 바꾼 것

- `Axicultuss/Forms/PowerPointThumbnailPanel.cs`
  - 103줄 `ThumbnailWidth(innerWidth, scrollBarWidth, padding, margins)`: `(안쪽 폭 - 스크롤바 폭 - 칸 안쪽 여백 - 3 × 썸네일 좌우 여백) / 3`, 최소 1.
  - 106줄 `FittedWidth()`: 안쪽 폭 = `ClientSize.Width`(핸들이 있고 스크롤바가 보이면 그 폭을 더함), 스크롤바 폭 = `SystemInformation.GetVerticalScrollBarWidthForDpi(DeviceDpi)`, 여백 = 첫 썸네일의 `Margin.Horizontal`, `Padding.Horizontal`. 스크롤바 자리는 언제나 남긴다.
  - 56줄 `Display`가 `FittedWidth()`를 쓴다. 54줄 마지막 `ToolTip`을 기억한다(15줄 필드).
  - 117~134줄 `OnSizeChanged`·`OnVisibleChanged`·`Refit`: 칸이 보이는 동안, 덱이 표시된 뒤 계산한 썸네일 폭이 `renderedWidth`와 다르면 같은 덱·같은 선택 장으로 `Display`를 다시 부른다(4.7 리뷰 수정 참고). 폭이 같으면 아무것도 하지 않는다. 그림은 다시 디코드된다: `Display`가 `externalPowerPoint: true`로 부르므로 `BuildImageThumbnail`이 다시 만들기 분기(`ImageCanvas.cs` 491줄)를 타고, 다음 그리기에서 JPG를 다시 읽는다(843~849줄). PowerPoint 내보내기는 일어나지 않는다. 이것은 이 변경 전 부르는 쪽 Resize 처리의 `Display`와 같은 경로다(처음 기록의 "디스크에서 다시 읽지 않는다"는 틀렸다).
  - 부르는 쪽(`FrmMain.*`), `FrmMain.Designer.cs`, `ImageCanvas`, 썸네일 모양·번호·테두리, 이미지 탭의 `Gf.ThumbImagesPerRow`는 바꾸지 않았다.
- `Axicultuss.Tests/PowerPointThumbnailPanelTests.cs`: 새 테스트 5개(사례 8개). `ThreeThumbnailsShareTheFirstRowAtEveryWidth`(18장, 폭 300..1300 1화소씩 `Display`와 함께 올리고 1300..300을 `Display` 없이 내림, 큰 폭 5개; 매 폭에서 1·2·3장이 첫 줄, 4장이 다음 줄, 셋째 칸이 스크롤바 자리 앞에서 끝나고 네 칸은 들어가지 않음), `ThreeSlidesWithoutAScrollBarShareTheFirstRow`, `ThumbnailsFitAWidthReachedWhileTheColumnWasHidden`, `ThumbnailWidthFitsThreeBesideTheScrollBar`(스크롤바 17·21·26·34, 안쪽 폭 0..3000), `ATinyPanelKeepsThumbnailsAtLeastOnePixelWide`. 기존 테스트의 칸 폭(335·395·455·755·995, `width*3+35`)은 옛 공식에 묶여 있어 `PanelWidthFor(썸네일 폭)`(= 썸네일×3 + 18 + 스크롤바 폭)으로 바꿨다. 기대값(100×60 등)은 그대로다.
- `tools/AxicultussHarness/CaptionTabPhase.cs` 634~654줄: 라이브 PPT 단계에서 라이브 칸의 첫 세 썸네일이 같은 위치(top), 넷째가 그 아래, 셋째(여백 포함)가 클라이언트 폭 안에서 끝나는지 두 폭(보통 크기, 좁힌 창)에서 확인. 기존 "좁힌 창에서 다시 배치" 확인의 기대 폭을 `(Width - 35) / 3`에서 `FittedWidth()`로 바꿨다.

### 4.4 먼저 실패한 테스트

고치기 전 코드에서: `ThreeThumbnailsShareTheFirstRowAtEveryWidth` 실패(2007개 검사 가운데 2007개 문제, 그중 1966개가 한 줄 2개: 올릴 때 341 이상 전부, 내릴 때 전부), `ThreeSlidesWithoutAScrollBarShareTheFirstRow` 실패(폭 300에서 셋째 칸이 282에서 끝나 스크롤바 자리 279를 넘음), `ThumbnailsFitAWidthReachedWhileTheColumnWasHidden` 실패(숨긴 동안 넓힌 뒤에도 폭 201: 다시 맞추지 않음, 옛 공식). `ThumbnailWidthFitsThreeBesideTheScrollBar`는 고친 뒤 생긴 함수를 쓰므로 고치기 전에는 돌릴 수 없었다. `ATinyPanel…`은 지킴 테스트라 그 전에도 통과.

### 4.5 결과 숫자

- 기준(63ab9d9): Debug 빌드 오류 0·경고 1805, 테스트 Analyzers 20, Axicultuss 598 통과/2 건너뜀, Axicultus 4211/22.
- 고친 뒤: `--no-incremental` Debug·Release 모두 오류 0, 경고 1805. 테스트 Analyzers 20, **Axicultuss 606 통과/2 건너뜀**(+8), Axicultus 4211/22. `openspec validate --all`: 65 통과.
- 하네스 `a055-captiontab`: 통과(driver exit 0, FAIL 0). 새 확인: 보통 크기 칸 1393(클라이언트 1372, 스크롤바 있음) 위치 3,3,3,279, 셋째 끝 1368; 좁힌 창 칸 1178(클라이언트 1157) 위치 3,3,3,236, 셋째 끝 1152, 썸네일 폭 451→379(옛 공식이면 381). `a055-smoke`: 통과. 두 번 모두 실제 폴더·레지스트리 unchanged. FIRSTCHANCE 줄은 직전 a054v·a053v와 같은 종류·개수. 두 번 모두 끝에 `LEFTOVER POWERPNT` 한 줄이 있었고 그 PowerPoint는 몇 초 뒤 스스로 끝났다.
- 그림(`%LOCALAPPDATA%\AxicultussHarness\logs`): `a055-captiontab-ppt-narrower-live.png` 라이브 칸 3개씩, 셋째와 스크롤바 사이에 틈, 미리보기 칸도 3개씩; `a055-captiontab-ppt.png` 미리보기 칸 3개씩. 썸네일의 틀·번호·테두리는 그대로.

### 4.6 확인하지 못한 것

- 소유자의 실제 창 크기(2개씩 보이던 그 폭)는 모른다. 칸 폭 300..1300의 모든 화소와 1500·1800·2200·2500·2800은 21화소 스크롤바에서 실제 배치로 확인했지만, 소유자의 폭이 그 안에 있는지는 확인하지 못했다(design 3, Phase 2·사람 확인).
- 17·26·34화소 스크롤바는 계산 함수 테스트로만 확인했다(그 배율의 실제 배치는 돌리지 않음).
- 실제 앱에서 창을 넓히며 2개가 되던 순서(4.1의 803·810·900)는 하네스에서 따로 재현하지 않았다(테스트로만).
- 100% 배율(스크롤바 17화소)에서는 옛 공식과 새 공식이 같은 값이다(35 = 17 + 18). 그래서 실제 배치로 재는 줄 테스트는 125% 이상(스크롤바 21화소 이상)인 PC에서만 옛 코드를 잡는다. 다른 배율은 계산 함수 테스트(17·21·26·34)가 덮는다.

### 4.7 리뷰 수정 (적대적 리뷰와 `/code-review`)

1. **(중대, 이 변경의 회귀) 한 번에 크게 바뀐 크기.** `OnSizeChanged`가 `base.OnSizeChanged` 뒤에 다시 맞춰서, 기본 처리가 먼저 옛 폭의 썸네일을 새 크기에 배치했다. 그때 스크롤바가 바뀌면 다시 맞추기가 그 배치 안에서 돌고 스크롤바가 다시 계산되지 않았다(가로 스크롤바가 남고, 넷이 한 줄, 다시 넓히면 내용이 칸보다 높은데 세로 스크롤바가 없어 7~18장에 닿을 수 없음). 고침: 다시 맞추기를 `base.OnSizeChanged(e)` **앞**에서 한다(`PowerPointThumbnailPanel.cs` 117~121줄). 그때 `ClientSize`는 이미 새 값이고 계산은 스크롤바 상태에 기대지 않는다.
   - 테스트 `OneLargeSizeStepKeepsThreePerRowAndTheScrollBars`(테스트 파일 616줄, 사례 4개: 700→2800, 2800→600, 1078→316, 1078→236→1078): 칸을 **화면 밖(-21000,-21000)에 띄운 테두리 없는 폼**(`ShowWithoutActivation`, 작업 표시줄에 안 보임, 596줄 `OffScreenHost`, `CameraCaptionWindowTests`의 `Quiet`와 같은 방식)에 넣어 실제로 보이는 창처럼 스크롤바가 움직이게 했다. 칸이 스스로 맞춘 뒤와 부르는 쪽처럼 `Display`를 부른 뒤 모두: 셋이 첫 줄·넷째가 다음 줄, 가로 스크롤바 없음, 줄이 칸보다 높으면 세로 스크롤바가 보임, 마지막 장을 `ScrollControlIntoView`로 보이게 할 수 있음. 고치기 전 코드에서 4개 모두 실패했다: 700→2800 "rows 3336 high in a 600-px panel with no vertical scroll bar", 2800→600 "the fourth thumbnail is on the first row", 1078→316 "a horizontal scroll bar", 1078→236 "the fourth thumbnail is on the first row".
2. **(작음) 다시 들어오기.** `Display`가 `renderedWidth`·`imagePrefix`·`selectedSlide`를 `ResumeLayout` 뒤에야 적어서, 그 배치에서 스크롤바가 바뀌어 `OnSizeChanged`로 다시 들어오면 옛 값으로 다시 그릴 수 있었다. 고침: 세 값을 배치 전에 적는다(64~70줄; 선택 표시 갱신은 앞의 값 `previous`로). 다시 들어와도 폭이 같아 아무것도 하지 않는다. 이것만 따로 보는 테스트는 없다(1의 큰 단계 테스트가 스크롤바가 바뀌는 배치를 지난다).
3. **(작음) 숨겨진 칸의 다시 맞추기.** 다른 종류의 항목 때문에 숨겨진 칸도 크기가 바뀔 때마다 앞 덱의 모든 썸네일에 `BuildImageThumbnail`을 돌렸다. 고침: 칸이 보일 때만 다시 맞추고(`Refit`, 129~134줄의 `Visible` 조건), 보이게 될 때 `OnVisibleChanged`(123~127줄)에서 숨겨진 동안의 크기에 맞춘다(부모가 숨겨졌다 보일 때도 이 처리가 불린다). 테스트 `APanelHiddenByItsOwnFlagIsRefittedWhenShown`(664줄): 자기 `Visible`로 숨긴 칸의 폭을 바꾸면 썸네일 폭이 그대로(일하지 않음), 보이면 새 폭; 도킹된 칸을 숨기고 부모 폭을 바꾼 경우도 같다. 고치기 전에는 숨긴 동안 이미 300으로 바뀌어 실패했다(기대 200). 기존 `ThumbnailsFitAWidthReachedWhileTheColumnWasHidden`은 계속 통과한다. 남는 것: 앱이 새 덱을 위해 칸을 보이게 할 때 장 수가 같아 `SetSlideCount`가 선택을 지우지 않았고 폭이 달라졌다면, 보이는 순간 **앞 덱**의 썸네일을 한 번 새 폭으로 맞춘 뒤 새 덱의 `Display`가 이어진다. 비용은 `BuildImageThumbnail` 한 바퀴(그림은 보이는 것만 그릴 때 읽음)라 막는 장치를 더하지 않았다.
4. **(사소) 핸들 없는 칸.** 핸들이 없으면 AutoScroll이 `VerticalScroll.Visible`만 켜고 `ClientSize`는 줄이지 않아 폭이 스크롤바의 1/3만큼 넓게 나왔다. 테스트 `AHandlelessPanelKeepsTheScrollBarsPlaceOnce`(708줄)로 먼저 확인했다: 고치기 전 107(기대 100). 고침: 핸들이 있을 때만 스크롤바 폭을 더한다(110줄).
5. **테스트.** `ThePanelsPaddingAndTheThumbnailsMarginsAreLeftOut`(735줄): 칸의 `Padding`(5, 0, 7, 0)과 썸네일 `Margin`(4, 3, 6, 3)이 칸을 거쳐 계산에 들어가는지(폭 100, 줄 검사). 이 테스트는 고치기 전 코드에서도 통과한다(안쪽 여백을 0으로 넘기는 변형을 잡기 위한 것). 줄 검사 도우미 `RowProblem`도 칸의 안쪽 여백을 뺀다. 100% 배율에 대한 메모는 4.6에 적었다.
6. **하네스**(`tools/AxicultussHarness/CaptionTabPhase.cs` 633~649줄): 장이 넷보다 적은 덱은 FAIL이 아니라 NOTE; 셋째의 끝을 스크롤바가 없어도 그 자리 앞으로 제한; 가로 스크롤바가 없어야 함; 좁힌 창 확인의 기대 썸네일 폭을 제품의 `FittedWidth()` 대신 하네스가 `ClientSize`·스크롤바 폭(`GetVerticalScrollBarWidthForDpi`)·여백·안쪽 여백으로 직접 계산(637~638, 658줄).
7. **기록 정정.** 4.3의 "그림은 디스크에서 다시 읽지 않는다"는 틀렸다. 다시 맞추기는 그림을 다시 디코드한다(이 변경 전 부르는 쪽 Resize 처리와 같다). 4.3을 고쳤다.

스펙 델타는 총괄이 고쳤다(썸네일이 1화소 최소 폭인 아주 좁은 칸은 예외, 최대화·복원 같은 한 번의 큰 크기 변화 시나리오). 위 1의 테스트가 그 시나리오의 크기들이다. 1화소 예외는 `ATinyPanelKeepsThumbnailsAtLeastOnePixelWide`가 지킨다.

**리뷰 수정 뒤 숫자**: `--no-incremental` Debug·Release 오류 0, 경고 1805. 테스트 Analyzers 20, **Axicultuss 613 통과/2 건너뜀**(첫 고침보다 +7), Axicultus 4211/22. 하네스 `a055r-captiontab` 통과(FAIL 0; 보통 크기 칸 1393·클라이언트 1372·자리 1372, 위치 3,3,3,279, 셋째 끝 1368, 가로 스크롤바 없음; 좁힌 창 1178·1157, 위치 3,3,3,236, 셋째 끝 1152, 썸네일 폭 451→379, 하네스 계산 379), `a055r-smoke` 통과. 두 번 모두 실제 폴더·레지스트리 unchanged, FIRSTCHANCE는 앞 실행과 같은 종류·개수(4, 1), 끝에 `LEFTOVER POWERPNT` 한 줄씩(스스로 끝남). 그림 `a055r-captiontab-ppt-narrower-live.png`, `a055r-captiontab-ppt.png`는 첫 고침의 그림과 같다(라이브·미리보기 칸 모두 한 줄 3개, 스크롤바 앞에 틈).

### 총괄 검증 (2026-11-29, 총괄이 직접)

- 리뷰: 적대적 리뷰(구현자와 다른 에이전트)와 `/code-review`의 지적을 모두 고쳤다(4.7). 가장 큰 것은 첫 고침이 만든 회귀(칸이 한 번에 크게 바뀌면 세로 스크롤바가 사라지거나 가로 스크롤바가 남음)로, 적대적 리뷰가 보이는 폼에서 재현했고 `/code-review`도 같은 것을 짚었다. 다시 맞추기를 기본 처리보다 먼저 하도록 고쳤다.
- 코드를 읽음: `PowerPointThumbnailPanel.cs`의 `Display`(값을 배치 전에 적어 둠), `ThumbnailWidth`·`FittedWidth`, `OnSizeChanged`·`OnVisibleChanged`·`Refit`. 부르는 쪽과 `FrmMain.Designer.cs`, `ImageCanvas`는 바뀌지 않았다.
- 빌드: Debug·Release `--no-incremental` 오류 0, 경고 1805(늘지 않음).
- 테스트: `dotnet test Axicultus.sln -c Debug` Analyzers.Tests 20, Axicultuss.Tests 613 통과/2 건너뜀, Axicultus.Tests 4211 통과/22 건너뜀, 실패 0. openspec validate 65개 통과.
- 하네스(격리 사본): Axicultuss `captiontab`(`a055v-captiontab`) 종료 0, PASS 67 / FAIL 0; `smoke`(`a055v-smoke`) 종료 0. 두 번 모두 실제 폴더와 레지스트리 unchanged, 가드 거절 없음. 새 확인: 보통 크기(칸 1393, 클라이언트 1372) 위치 3,3,3,279, 셋째 끝 1368, 가로 스크롤바 없음; 좁힌 창(칸 1178, 클라이언트 1157) 위치 3,3,3,236, 셋째 끝 1152, 가로 스크롤바 없음.
- 그림을 봄: `a055v-captiontab-ppt-narrower-live.png`에서 라이브 칸과 미리보기 칸 모두 한 줄에 3개이고, 셋째 썸네일과 스크롤바 사이에 틈이 있다(고치기 전 `a054v-…`에서는 셋째가 스크롤바 1화소 앞까지 갔다). 썸네일의 틀·번호·테두리는 그대로다.
- 확인하지 못한 것: 사용자가 2개씩 보던 바로 그 창 크기(§3), 17·26·34화소 스크롤바의 실제 배치(계산 테스트만), 한 번에 크게 바뀌는 경우의 실제 앱 동작(보이지 않는 자리의 폼에서 테스트로만).

## 5. 위험과 대응

- 썸네일을 다시 맞추는 일이 창 크기를 끄는 동안 여러 번 일어난다 → 폭이 같으면 아무것도 하지 않는다(지금의 `renderedWidth` 비교).
- 아주 좁은 칸 → 폭은 1보다 작아지지 않는다(지금과 같다).
