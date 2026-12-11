# a078 tasks

## 1. Red first

- [x] 1.1 WPF: a check that each thumbnail equals the output scene for a deck of slides with mixed line counts (a short slide before a four-line slide). Show it FAILS on 4f88956f. Prove the cause before fixing it; the reused scene is only a lead.
- [x] 1.2 A red test for each of: the retry after a failed drawing (Axicultuss), the last deck's picture under a new title (WPF), the black tile for a video (WPF), two red chips for one lost ATEM.

## 2. Fix

- [x] 2.1 WPF thumbnails draw every line. The output window's pixels do not change.
- [x] 2.2 Axicultuss: a failed drawing is tried again a limited number of times, then left as the strip's background. No endless retries, no log line per tick.
- [x] 2.3 WPF: the strip's picture belongs to the item named beside it, or is the strip's background.
- [x] 2.4 WPF: an item without pictures gets no thumbnail tile.
- [x] 2.5 Chips: when the media pool's problem is the ATEM connection itself, only the ATEM chip is red. A problem of the pool's own (the SDK is missing while the ATEM answers, an upload failed) stays red on its chip.
- [x] 2.6 BlackmagicSdkTests: make the flaky test independent of timing. Run the full project 5 times to show it holds.

## 3. Verify

- [x] 3.1 Harness: Axicultuss smoke,captiontab,liveview,gallery; WPF captiontab,liveview,splitter,gallery. Real data unchanged. Open the pictures.
- [x] 3.2 Output reference pictures identical to before, in both apps. Thumbnail speed for Ps 119 not worse than the a070/a074 targets.
- [x] 3.3 Debug and Release 0 errors, all test projects, /code-review high on the branch diff.
- [x] 3.4 Gallery: before/after of the WPF thumbnails (사도신경), the strip while a deck loads, a video with the slides row on, the chips with the ATEM lost.

## 4. 결과

시각은 모두 2026-12-11.

### 4.1 원인

1. **WPF 썸네일이 끝줄을 자름** (증명됨). "돌려 쓰는 장면의 글 칸이 앞 장의 높이를 갖고 있다"는 단서는 맞지 않았다. 글 칸(`LyricParagraphSurface`)의 높이는 새 장의 것이고, 앞 장의 높이로 남아 글을 자르는 것은 **그 부모**(`StackPanel`과 그 위)다. `LayOutScene`의 `Measure`는 장면 자신이 바뀌지 않아 건너뛰고, 이어지는 `Arrange`가 바뀐 글 칸을 배치 중에 잰다. WPF는 배치 중에 잰 크기를 부모에게 알리지 않는다. 물려받는 글자 붓이 장마다 새것이라 모든 부모가 다시 배치될 것으로 표시되어 이 길을 탄다(붓을 고정하면 잘리지 않았다). 바뀐 것을 먼저 `UpdateLayout`하면 고쳐진다. 송출 창은 배치 관리자가 재기를 먼저 하므로 이 길을 타지 않으며, 그 코드는 바꾸지 않았다. 같은 모양의 코드인 `CaptionAtemPool`의 그림은 30가지 순서로 재 보아 이상이 없었다.
2. **Axicultuss 작은 그림이 한 번 실패하면 빔** (증명됨). 실패가 "그 장의 그림 없음"으로 기록되어 다시 시도하지 않았다.
3. **WPF 새 제목 옆의 앞 PPT 그림** (증명됨). `PowerPoint.PreviewImage`는 새 그림이 올 때까지 앞 덱의 것이다. 읽은 파일이 지금 항목의 파일일 때만 쓴다. 장 수("1/18")도 같은 까닭으로 앞 덱의 것이었다.
4. **WPF 동영상의 빈 칸** (증명됨). 쪽이 없는 항목에는 늘 장면 하나를 넣었다. 이 PC의 사본에서는 배경이 파란색이라 검은색이 아니라 파란 빈 칸이었다.
5. **빨간 칩 둘** (증명됨). ATEM이 끊기고 **SDK도 없거나 맞지 않을 때**만 둘 다 빨강이었다. SDK가 있으면 a077부터 회색이었다.
6. **가끔 실패하는 SDK 시험** (증명됨). 잠금과 올리기의 제한 시간이 둘 다 50ms라, 시험이 다음 호출을 하기 전에 다른 쪽 시간이 먼저 끝날 수 있었다. 각 호출 앞에 150ms를 넣으면 옛 시험은 실패하고 새 시험은 통과한다.

### 4.2 고치기 전에 빨갛던 것과 그것을 보인 방법

| 확인 | 빨강을 보인 것 | 초록 |
|---|---|---|
| 앞 장과 상관없이 온전한 썸네일 | 단위 테스트, `a078-base-wpf1` | `a078-wpf1`, `a078-wpf2` |
| 새 PPT를 읽는 동안 앞 PPT의 그림이 없음 | 단위 테스트, `a078-base-wpf1` | 같음 |
| 앞 PPT의 장 수가 없음 | 단위 테스트(하네스 확인은 기준 실행 뒤에 넣음. 기준 실행의 그림에는 "1/18"이 보임) | 같음 |
| WPF 못 그린 장을 다시 그림, 동영상에 칸 없음 | `a078-base-wpf1` | 같음 |
| ATEM이 끊겨도 빨강 하나(USB, 이더넷), ATEM 설정 필요 | 단위 테스트, `a078-base-wpf1` | `a078-wpf2`, `a078-ss2` |
| 미디어 풀의 연결만 실패하면 빨강, 다시 시도하는 동안에도 | 단위 테스트(하네스에는 ATEM이 없음) | 단위 테스트 |
| Axicultuss 작은 그림이 스스로 다시 그려짐, 세 번만 시도 | `a078-base-ss1`, `a078-base-ss2` | `a078-ss2` |
| 썸네일도 다시 시도, 줄이 못 그리면 작은 그림은 따로 그림 | `a078-base-ss2`(`ss1`에서는 작은 그림 부분의 확인이 약해 통과했다) | `a078-ss2` |
| Axicultuss 동영상에 칸 없음 | 단위 테스트, `a078-base-ss2` | `a078-ss2` |
| 리뷰에서 나온 미디어 풀 연결 문제(끊긴 연결 되찾기, 준비 중, 키어를 못 돌려놓음)와 자기 배경이 있는 동영상 | 단위 테스트 | 단위 테스트 |

### 4.3 하네스 실행

모든 실행에서 실행기가 비교한 실제 데이터는 전부 `unchanged`였다(WPF 11개, Axicultuss 24개. 일부는 앞뒤 모두 `MISSING`). 실행 전마다 앱과 PowerPoint가 없고 모니터가 2대인지 확인했다.

| 실행 | 코드 | 시각 | 결과 |
|---|---|---|---|
| `a078-base-wpf1` (captiontab,liveview) | 4f88956f | 10:09:20–10:14:47 | PASS 126, FAIL 7(모두 a078의 확인) |
| `a078-base-ss1` (liveview) | 4f88956f | 10:14:57–10:18:55 | PASS 56, FAIL 3(모두 a078의 확인) |
| `a078-wpf1` (captiontab,liveview) | 2477d3e5 | 10:20:58–10:26:44 | PASS 133, FAIL 0 |
| `a078-ss1` (liveview) | 77b953ab | 10:27:26–10:31:40 | PASS 59, **FAIL 1**: 한 번 실패한 뒤 성공하면 다음 실패 때 두 번만 시도. 실제 잘못이라 고침(4c084106) |
| `a078-base-ss2` (liveview) | 4f88956f | 11:55:15–11:59:23 | PASS 56, FAIL 4(모두 a078의 확인) |
| **`a078-ss2`** (smoke,captiontab,liveview,gallery) | 0679fd43 | 11:59:38–12:06:47 | **PASS 183, FAIL 0** |
| **`a078-wpf2`** (captiontab,liveview,splitter,gallery) | 0679fd43 | 12:07:00–12:14:04 | **PASS 133, FAIL 0** |

마지막 두 실행 뒤에는 문서만 바뀌었다. `splitter` 단계는 폭을 적기만 하고 PASS/FAIL이 없다. 일곱 실행의 그림을 모두 열어 보았다(본창과 새 확인의 그림은 크게, 나머지는 모아 놓은 그림으로).

- **송출 그림**: WPF는 원본 크기 12장("사도신경" 10장, 코드가 있는 곡, 두 번째 영역)이 4f88956f와 바이트까지 같다. Axicultuss는 a074 기준 그림과의 비교가 모두 "the same"이다(송출 화면, 기본·단색·무늬·그림·그림자·테두리·코드, 미리보기).
- **시편 119편** (실행마다 한 번씩 잰 값): WPF 747ms → 748ms, 보이는 것 167 → 165(목표 1500/300). 테두리·그림자·코드를 켜면 1170 → 1207, 보이는 것 203 → 215. Axicultuss 2150 → 2152, 보이는 것 283 → 281(목표 2500/400). 먼저 하는 `UpdateLayout`의 비용은 실행 사이의 차이보다 크게 나타나지 않았다.

### 4.4 그림을 열어 보거나 리뷰하다가 찾아 고친 것

- 앞 PPT의 장 수가 새 제목 옆에 보임(그림에서 찾음).
- Axicultuss도 동영상에 빈 배경 칸과 작은 그림을 보임. 두 앱 모두 자기 배경 그림이 있는 동영상은 그대로 보인다.
- 썸네일도 한 번 실패하면 그 항목을 다시 골라도 비어 있었다(두 앱). 0.4초 간격으로 세 번 시도하고, 항목을 다시 고르면 또 시도한다.
- 미디어 풀의 연결이 풀을 끈 동안 끊기면 다시 켜도 되찾지 않았다. 켤 때 한 번 되찾는다(풀이 따로 연 연결만. USB는 다른 프로그램이 쓰고 있을 수 있어 그대로 둔다).
- 키어를 바꿀 때 앞 키어를 돌려놓지 못하면 "정상"으로 보였다. 이제 빨강이다.
- ATEM 설정 창의 카드가 칩과 다른 말을 했다. 이제 같은 글이다.

`/code-review high`: 첫 번째 8건 중 7건을 고쳤고, 1건은 일부러 두었다(카메라 연결이 끊긴 동안 미디어 풀 자신의 문제는 회색 칩의 둘째 줄에만 보인다. 관리자 결정). 두 번째(첫 번째의 고침)는 7건 모두 고쳤다. 두 번째의 고침(190eb483)과 그 뒤의 시험 커밋(0679fd43)은 리뷰를 다시 돌리지 않았다. 190eb483의 ATEM과 자막 쪽 코드는 관리자가 읽었다.

### 4.5 빌드와 테스트 (0679fd43)

- Debug, Release 오류 0.
- 필터 없이: Axicultus.Tests **다섯 번 모두** 4538 통과·실패 0·건너뜀 22, Axicultuss.Tests 791 통과·실패 0·건너뜀 2, Axicultus.Analyzers.Tests 20 통과·실패 0.
- **이름을 잃은 실패 하나**: 그 전 커밋(190eb483)에서 다섯 번 돌린 전체 실행의 첫 번째에서 시험 1개가 실패했다. 출력을 걸러 이름이 남지 않았다. 이어진 전체 실행 여덟 번은 통과했다. 일부러 바쁘게 만든 PC(코어 수만큼 도는 프로세스)에서는 `AtemStillOutputTests` 4개가 실패했다: "60ms 동안 조용하면 끝"으로 기다렸기 때문이다. 이제 출력이 일을 마칠 때까지 기다리고, 같은 부하에서 ATEM과 칩 시험 89개가 네 번 모두 통과했다. 잃어버린 실패가 이것이었을 가능성이 크지만 **증명되지 않았다**.

### 4.6 보지 않은 것

- 실제 ATEM과 OBS에는 연결해 보지 않았다. 이 PC에는 ATEM Software Control이 없어, 미디어 풀의 연결만 실패하는 경우는 단위 테스트로만 보았다.
- PPT를 오래 읽는 동안의 화면: 이 PC에서는 40ms쯤에 읽혀 한 장면만 보았다. 오래 걸리는 경우는 단위 테스트가 본다.
- 실제 동영상 파일의 재생. 자기 배경 그림이 있는 동영상의 썸네일은 단위 테스트(있다/없다)만 있고 그림으로 보지 않았다.
- Axicultuss의 못 그리는 상황은 하네스가 일부러 만든 것이다. 배경 그림을 못 만든 뒤 다시 만드는 길과, 장을 파일로 저장하지 못한 뒤 작은 그림을 따로 그리는 길은 따로 시험하지 않았다.

### 4.7 갤러리

앞/뒤: `artifacts/a078-gallery/index.html`(a078 워크트리, git에 넣지 않음). 앞은 `a078-base-wpf1`과 `a078-base-ss2`, 뒤는 `a078-wpf2`와 `a078-ss2`.

### 4.8 커밋 (4f88956f 위, 이 문서의 커밋 전까지)

- `73ca56ae` docs(a078): proposal, tasks and spec deltas - the next item's pictures, one red chip per problem
- `6a72e206` test(a078): a thumbnail drawn after a shorter slide loses its last lines (red on 4f88956f)
- `6311d12b` fix(live-view): a thumbnail after a shorter slide shows all its lines (WPF)
- `504cbd3c` test(a078): the strip shows the last deck's slide beside a new deck's title (red)
- `f40978de` fix(live-view): the strip's picture is the preview item's own, never the last deck's (WPF)
- `d8e98c15` fix(live-view): a slide that cannot be drawn is tried three times, then left; no thumbnail for an item without a picture
- `df993873` test(a078): one red chip per problem - the ATEM lost with the SDK missing, the pool's own connection, no ATEM set up (red)
- `22cfa5cf` fix(captions): one red chip per problem - the pool waits grey while the ATEM is lost, red for its own connection and with no ATEM set up
- `73690e05` test(a078): the hanging transfer's test waits for one limit only, so a busy machine cannot fail it
- `f22b5313` docs(a078): the chip rules the manager decided - the SDK line, the pool's own connection, no ATEM set up
- `5512550d` test(a078): harness checks - the creed's thumbnails against the output, a deck being read, failed drawings, a video, one red chip
- `2477d3e5` fix(live-view): nor the last deck's slide count beside the title of a deck being read (WPF)
- `77b953ab` fix(live-view): no thumbnail of a video's empty background, nor its picture in the strip (Axicultuss)
- `4c084106` fix(live-view): a strip picture drawn after a failure has all its tries again (Axicultuss, found by a078-ss1)
- `38a8f40e` fix(a078): review findings - a drop while off is taken back, no red while the pool is set up again, one text on chip and card, the row waits before it tries again
- `190eb483` fix(a078): second review - the pool says it is being set up or that a keyer was not put back, an old drop is taken back at once, a video's own background picture counts in both apps
- `aff10d1a` docs(harness): the a078 checks in the READMEs
- `0679fd43` test(a078): the media pool tests wait for the output's own end of work, not for 60 ms of quiet