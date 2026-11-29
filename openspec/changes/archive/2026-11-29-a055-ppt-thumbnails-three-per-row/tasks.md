전제: a054와 설치 도구가 `main`에 있다(7bd55dc). 브랜치 `fix/a055-ppt-thumbnails-three-per-row`. 한 번에 한 묶음만 코드를 고친다.

## Phase 0. 재현 (코드를 고치지 않는다)

- [x] 0.1 테스트로 재현: 실제 `PowerPointThumbnailPanel`과 가짜 슬라이드 그림으로, 칸 폭의 범위와 스크롤바가 있을 때·없을 때, 그린 뒤 칸이 좁아질 때 셋째 썸네일이 첫째와 같은 줄에 있는지. 2개씩 놓이는 조건을 design 4에 적는다
- [x] 0.2 재현된 원인이 design 2와 다르면 멈추지 말고 design 4에 적은 뒤 그 원인에 맞는 가장 작은 고침을 고른다. 재현하지 못하면 멈추고 보고한다

## Phase 1. 한 줄에 3개

- [x] 1.1 실패하는 테스트 먼저(0.1의 테스트가 그것이다): 모든 폭에서 첫 세 썸네일이 한 줄, 넷째는 다음 줄. 칸 크기가 바뀐 뒤에도 같다
- [x] 1.2 `PowerPointThumbnailPanel`의 폭 계산과 다시 맞추기
- [x] 1.3 하네스(`captiontab`의 라이브 PPT 단계)에 확인 한 줄: 라이브 칸의 첫 세 썸네일이 한 줄, 넷째가 다음 줄
- Tests: 1.1, 전체 테스트, Axicultuss 하네스의 `captiontab`과 `smoke`
- DoD: Debug·Release 빌드 오류 0(경고 수 늘지 않음), 전체 테스트 통과, 하네스 통과와 실제 폴더 unchanged, 썸네일 모양·번호·테두리 변경 없음, `FrmMain.Designer.cs` 변경 없음

## Phase 2. 리뷰와 검증

- [x] 2.1 적대적 리뷰(구현자와 다른 에이전트)와 고침
- [x] 2.2 `/code-review`와 고침
- [x] 2.3 총괄 검증: 빌드, 전체 테스트, 하네스, 그림
- [x] 2.4 design 4 기록, 커밋, 보관(스펙 반영)
