# a122 예배 준비 서버: 다른 예배, 사진, 미디어 행, 새 디자인

## Why

운영자의 요청(2026-12-25): "성탄절부터 다른 예배들도 MCP에서 인식하도록 해 주고, 설교 파일에 이미지를 삽입하거나 워십 리스트에 멀티미디어 파일도 추가할 수 있도록 개선할 것. 특별예배의 경우 기존 설교를 제외한 기존 PPT의 디자인을 변경하도록 MCP를 개선할 것."

지금의 서버(조사: `D:\claude-work\easislides\a122\investigation.md`, 2026-12-25):

- 목록은 모두 읽지만, `<목록 이름>.json` 레시피가 없으면 저장을 거절한다(`ListSaver.cs`:25). 저장소의 레시피는 01.주일예배, 03.수요예배, 07.금요예배뿐이다. 04.성탄예배는 이 PC에서 손으로 만든 것이다. 다음 예배는 12월 31일의 송구영신이다.
- `pptx_edit`의 동작은 `set_text`, `duplicate_slide`, `delete_slide`, `move_slide` 넷이다. 사진을 넣거나 바꾸거나 옮길 수 없다. `pptx_read`는 사진과 자리를 알려 주지 않는다.
- `service_list_save`는 새 행으로 `powerpoint`, `text`, `bible`, `song`만 받는다. 미디어 행은 거절한다(`ListSaver.cs`:114).
- `pptx_edit`는 새 글꼴과 마스터·레이아웃·테마의 변경을 거절한다. 성탄예배의 세 파일은 서버 밖에서 Python으로 다시 디자인했다.

## What Changes

묶음(WP)마다 따로 만들고 따로 리뷰한다.

### WP1 다른 예배와 미디어 행 (12월 31일 전에 필요)

- 일반 레시피 `일반예배.md`: 자신의 레시피가 없는 목록에 `recipe_get`이 이것을 `general: true`와 함께 돌려준다. 내용: 목록의 행과 순서를 따른다, 모르는 행은 묻는다, 작년의 성경·곡·미디어는 확인 전까지 옛것으로 본다, 다른 목록과 함께 쓰는 텍스트 파일은 이름을 말한다, 그 목록의 첫 `.json`을 운영자에게 제안한다.
- 저장은 그 목록 자신의 `.json`이 생길 때까지 계속 거절한다. 레시피가 곧 허락이기 때문이다. 서버는 레시피를 쓰지 않는다.
- `service_lists`는 목록마다 `recipe: "own" | "general"`을 알린다.
- 저장소에 레시피 추가: `04.송구영신`, 그리고 연도에 묶이지 않게 고친 `04.성탄예배`. 레시피에는 사람 이름을 넣지 않는다.
- `service_list_save`의 새 행 종류 `{"kind":"media","path":…, "volume"?:0-100, "repeat"?:bool, "mute"?:bool}`. "M1", 전체 경로, 준 옵션만 `formatData`(52 음량, 54 플래그)에 쓴다. 확장자는 앱의 `AudioExtensions.txt`, `VideoExtensions.txt`에서 온다. 없는 파일, 틀린 확장자, 사진 파일은 거절한다. 두 앱의 읽는 코드로 저장한 행을 다시 읽는 테스트를 둔다. 시작 위치는 두 앱이 저장하지 못하므로 받지 않는다.

### WP2 예배 폴더에 파일 넣기

- PC마다 정하는 레시피 키 `serviceFolder`, 새 도구 `service_file_add`(`list`, `source`, `target`, `operatorApproved`, `job`): 파일 하나를 그 폴더에 복사한다. 새 파일만 만들고 덮어쓰지 않는다.
- 이렇게 넣은 파일을 같은 준비에서 `editableFiles` 없이 편집해도 되는지는 운영자가 정한다(정할 것 7).

### WP3 사진

- `pptx_read`: 슬라이드 크기, 사진마다 `shapeId`·이름·자리, 글상자의 자리.
- `pptx_edit`의 새 동작: `insert_picture`, `replace_picture`(새 그림 부품으로: 복사한 슬라이드가 같은 부품을 함께 쓰기 때문이다), `move_picture`, `remove_picture`, `picture_slide`(같은 파일의 레이아웃으로 새 슬라이드).
- JPEG와 PNG만 받는다. 비율을 지킨다. 사진의 회전 정보를 적용한다. 아주 큰 사진은 줄인다(긴 변 3840px).
- 편집 뒤의 검사: 말한 슬라이드만 바뀌고, 예전 그림은 바이트까지 같다.
- 새 도구 `picture_deck_create`: 사진 한 장을 한 슬라이드로 하는 16:9 파일을 만든다. 두 앱에는 사진 행이 없으므로, 목록의 사진은 이 파일의 `powerpoint` 행이 된다.
- 레시피: 원고의 `사진)` 칸은 `picture_slide`가 된다. 맞는 사진 파일이 없으면 묻는다. 찾거나 고르지 않는다.

### WP4 특별예배의 새 디자인

- 새 도구 둘. `pptx_edit`의 글꼴 규칙은 평소 예배를 위해 그대로 둔다.
  - `design_draft`: 슬라이드마다 배경, 글상자의 자리·글꼴·크기·색·정렬·그림자·판. 초안을 `Admin\Mcp\designs\<id>\`에 쓰고 앞뒤 그림을 돌려준다. 교회 파일은 건드리지 않는다.
  - `design_apply`: 운영자가 승인하면 예전 파일을 `<이름>-기존디자인.pptx`로 옆에 남기고, 백업하고, 바꾼다. 초안 뒤에 파일이 바뀌었으면 거절한다.
- 허락: 레시피의 새 키 `redesignFiles`에 적힌 파일만. 키가 없으면 거절하므로 01, 03, 07은 바뀌지 않는다.
- 설교: 파일 이름에 `설교`가 있으면 키에 적혀 있어도 항상 거절한다.
- 글: 앞뒤의 글이 정확히 같아야 한다. 사진, 로고, 노트, 슬라이드 순서, 마스터와 레이아웃은 남는다.
- 초안이 알리는 것: 애니메이션, 전환, 마스터의 로고가 가려지는지. 소리나 동영상이 있는 슬라이드는 거절한다.
- 이 PC에 없는 글꼴은 거절하고, 방송 PC의 글꼴을 확인하라고 알린다.

### 하지 않는 것

- 사진에서 사람을 오려 내는 것은 서버 밖의 일이다.
- Python 없이 배경 그림을 그리는 도구(`art_draw`)는 원하면 나중에 한다. 지금은 준 그림, 배경 모음(`Admin\Mcp\backgrounds`)의 그림, 색이나 그라데이션을 쓴다.
- 오래된 `.ppt`(새벽기도회 설교 등)와 암호가 있는 파일은 계속 거절한다.
- 이미 PC에 있는 레시피는 Setup이 고치지 않는다(지금 규칙 그대로).

## Impact

- `Axicultus.Mcp`: `ListSaver.cs`, `ReadTools.cs`, `PptxReader.cs`, `PptxEditor.cs`, `WriteTools.cs`, `JobStore.cs`, `Recipes/`, 새 파일(디자인, 사진 파일)
- 테스트의 고정된 목록: `RecipeFilesTests.cs`, `ServerTests.cs`(도구 이름), `Test-Installer.ps1`(레시피 파일 수), `New-RehearsalCopy.ps1`
- 설치: `Install.ps1`의 레시피 비교는 PC마다 다른 키(`editableFiles`, 새 `serviceFolder`, `redesignFiles`)를 빼고 비교한다.
- 설치된 서버는 Claude를 닫아야 바꿀 수 있다. 12월 31일의 준비를 시작하기 전에 WP1을 설치해야 한다.
- 두 앱: 서버의 도구는 `--app`으로 두 앱 모두에 쓰인다. 이 PC의 `C:\Axicultus`에는 레시피가 없다(Setup을 돌리면 생긴다).
- 스펙: service-prep-mcp (요구사항 추가)
