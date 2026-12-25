## ADDED Requirements

### Requirement: 레시피가 없는 목록도 준비를 시작할 수 있다

서버는 SHALL 자신의 레시피가 없는 목록에 일반 레시피를 돌려주고, 그것이 일반 레시피임을 알린다. 서버는 SHALL 그 목록 자신의 설정 파일이 생길 때까지 그 목록의 저장을 거절한다. `service_lists`는 SHALL 목록마다 자신의 레시피가 있는지 알린다.

#### Scenario: 레시피가 없는 목록

- **GIVEN** `05.청년부예배`에는 레시피 파일이 없다
- **WHEN** `recipe_get`을 그 목록으로 부른다
- **THEN** 일반 레시피의 글과 `general: true`가 돌아온다

#### Scenario: 저장은 거절

- **GIVEN** 목록에 자신의 `.json`이 없다
- **WHEN** `service_list_save`를 그 목록으로 부른다
- **THEN** 거절하고, 운영자가 승인한 설정 파일이 먼저 있어야 한다고 알린다

#### Scenario: 목록의 표시

- **WHEN** `service_lists`를 부른다
- **THEN** 목록마다 `recipe`가 `own`이나 `general`이다

### Requirement: 목록에 미디어 행을 넣는다

서버는 SHALL `service_list_save`에서 소리·동영상 파일의 행을 새로 넣는다. 저장한 행은 SHALL 두 앱(Axicultuss, Axicultus)이 자신이 만든 미디어 행과 같게 읽는다. 없는 파일, 앱이 미디어로 보지 않는 확장자, 사진 파일은 SHALL 거절한다.

#### Scenario: 동영상 행

- **GIVEN** 있는 `.mp4` 파일의 경로
- **WHEN** 그 경로로 `media` 행을 넣어 목록을 저장한다
- **THEN** 목록 파일에 `itemId` "M1"과 그 전체 경로의 행이 있고, 두 앱의 읽는 코드가 그것을 미디어 행으로 읽는다

#### Scenario: 음량과 반복

- **WHEN** `volume` 60과 `repeat` true를 준다
- **THEN** 행의 `formatData`에 목록의 미디어 설정(음량, 균형, 플래그, 출력 모니터)이 들어가고 그 위에 준 값이 놓인다. 두 앱이 음량 60과 반복으로 읽고, 목록의 다른 설정은 그대로다

#### Scenario: 옵션이 없다

- **WHEN** 옵션 없이 `media` 행을 넣는다
- **THEN** 행의 `formatData`는 비어 있고, 목록의 미디어 설정으로 재생된다

#### Scenario: 있던 미디어 행의 값

- **GIVEN** 미디어 행에 자신의 음량이나 반복, 소리 끄기가 있다
- **WHEN** `service_list_get`을 부른다
- **THEN** 그 행의 답에 `volume`, `repeat`, `mute`가 있고, 목록과 다른 균형·출력 모니터·와이드 화면은 `otherMedia`에 이름이 나온다

#### Scenario: 사진 파일

- **WHEN** `.jpg` 파일을 `media` 행으로 준다
- **THEN** 거절하고, 사진은 한 장짜리 PowerPoint 파일로 넣으라고 알린다

#### Scenario: 없는 파일

- **WHEN** 없는 경로나 크기가 0인 파일을 준다
- **THEN** 거절하고 목록은 바뀌지 않는다

### Requirement: 예배 폴더에 새 파일을 넣는다

서버는 SHALL `service_file_add`로 파일 하나를 그 목록의 `serviceFolder` 안에 복사한다. 있는 파일은 덮어쓰지 않는다. 폴더 밖, 네트워크 경로, 승인이 없는 호출은 거절한다. 대상의 첫 폴더는 PC의 시계로 올해나 내년의 네 자리 숫자다. 같은 준비에서의 편집 허락은 파일을 넣고 30일이 지나면 끝난다. PC의 시계가 넣은 때보다 하루 넘게 이르면 거절한다.

#### Scenario: 새 파일

- **GIVEN** 레시피에 `serviceFolder`가 있고 대상 이름의 파일이 없다
- **WHEN** 승인과 함께 `service_file_add`를 부른다
- **THEN** 파일이 복사되고, 경로·크기·해시가 돌아오고, 그 작업(job)에 기록된다

#### Scenario: 큰 동영상

- **GIVEN** 64MB가 넘는 동영상 파일
- **WHEN** 승인과 함께 `service_file_add`로 연도 폴더에 넣는다
- **THEN** 파일이 복사되고 해시가 원본과 같다. 대상 드라이브의 여유가 모자라면 거절하고 아무것도 남기지 않는다

#### Scenario: 이미 있는 이름

- **WHEN** 대상 이름의 파일이 이미 있다
- **THEN** 거절하고 있는 파일은 그대로다

#### Scenario: 방금 넣은 파일은 같은 준비에서 편집할 수 있다

- **GIVEN** 서버가 이 준비(job)에서 `service_file_add`로 예배 폴더에 새 파일을 넣었다
- **WHEN** 같은 준비에서 그 파일을 편집한다
- **THEN** `editableFiles`에 적혀 있지 않아도 편집된다

#### Scenario: 다른 준비, 전부터 있던 파일, 원본 파일

- **GIVEN** 파일이 다른 준비에서 들어왔거나, 전부터 폴더에 있었거나, 복사의 원본이다
- **WHEN** 그 파일을 편집한다
- **THEN** `editableFiles`에 적혀 있지 않으면 거절하고, 다음에 할 일을 알린다. 다른 준비에서 들어온 파일이면 그 작업(job)의 id도 알린다

#### Scenario: 서버 밖에서 바뀐 파일

- **GIVEN** 서버가 넣은 파일을 누가 서버 밖에서 바꾸거나 바꿔 넣었다
- **WHEN** 같은 준비에서 그 파일을 편집한다
- **THEN** 거절하고, `editableFiles`에 적어야 한다고 알린다

#### Scenario: 연도 폴더가 아닌 대상

- **GIVEN** 오늘은 2026년이다
- **WHEN** 대상이 예배 폴더 바로 아래이거나 `1999\` 폴더 안이다
- **THEN** 거절하고, `2026\`이나 `2027\` 안에 넣으라고 알린다

#### Scenario: 30일이 지난 파일

- **GIVEN** 서버가 이 준비에서 파일을 넣은 지 30일이 지났다
- **WHEN** 같은 준비에서 그 파일을 편집한다
- **THEN** 거절하고, `editableFiles`에 적어야 한다고 알린다

#### Scenario: 되돌리기와 서버 밖에서 바뀐 파일

- **GIVEN** 서버가 넣은 파일의 자리에 운영자가 자신의 파일을 놓았다
- **WHEN** 그 준비를 `backup_restore`로 되돌린다
- **THEN** 그 파일은 건너뛰고 이름과 이유를 알린다. 운영자의 파일은 그대로다. 그 파일을 고친 다른 준비를 되돌려도 같다

#### Scenario: 편집하는 동안 다른 프로그램이 바꾼 파일

- **GIVEN** 서버가 파일을 읽은 뒤 다른 프로그램이 그 파일을 저장했다
- **WHEN** 서버가 편집한 내용을 쓰려고 한다
- **THEN** 거절하고 아무것도 쓰지 않는다. `editableFiles`에 적힌 파일도 같다

#### Scenario: 준비의 두 쓰기 사이에 다른 사람이 바꾼 파일

- **GIVEN** 준비가 쓴 파일을 운영자가 고치고, 같은 준비가 그 파일을 다시 썼다
- **WHEN** 그 준비를 `backup_restore`로 되돌린다
- **THEN** 답이 그 파일의 이름과 운영자가 고친 판이 남은 위치를 알린다. 이전 서버가 시작한 준비면 알 수 없다고 알린다

#### Scenario: 아직 쓰고 있는 원본

- **GIVEN** 다른 프로그램이 원본을 쓰려고 열어 두었거나 원본의 크기가 0이다
- **WHEN** `service_file_add`를 부른다
- **THEN** 거절하고 이유를 알린다

#### Scenario: 똑같아 보이는 이름

- **WHEN** 대상 이름에 보이지 않는 글자가 있거나, 있는 파일과 글자의 조합 방식만 다르다
- **THEN** 거절한다

#### Scenario: 송출 중의 큰 파일

- **GIVEN** 송출 중이다
- **WHEN** 64MB가 넘는 파일을 넣는다
- **THEN** 거절하고, 예배가 끝난 뒤에 복사하라고 알린다

### Requirement: 발표 파일에 사진을 넣고 바꾼다

서버는 SHALL `pptx_read`에서 슬라이드 크기와 사진·글상자의 자리를 알린다. `pptx_edit`는 SHALL 사진을 넣고, 바꾸고, 옮기고, 지우고, 사진 슬라이드를 만든다. 사진의 비율은 지킨다. 말하지 않은 슬라이드와 예전 그림은 바뀌지 않는다. 지금의 보호(방송 중인 파일, PowerPoint에서 열린 파일, 승인, 백업)는 그대로 적용한다.

#### Scenario: 사진 넣기

- **GIVEN** 설교 파일과 JPEG 사진
- **WHEN** `insert_picture`를 슬라이드와 상자와 함께 부른다
- **THEN** 사진이 상자 안에 비율대로 들어가고, 다른 슬라이드는 바이트까지 같고, PowerPoint가 그 파일을 연다

#### Scenario: 복사한 슬라이드의 사진 바꾸기

- **GIVEN** 한 그림을 두 슬라이드가 함께 쓴다
- **WHEN** 한 슬라이드에서 `replace_picture`를 부른다
- **THEN** 그 슬라이드의 사진만 바뀐다

#### Scenario: 사진 슬라이드

- **WHEN** `picture_slide`를 부른다
- **THEN** 같은 파일의 빈 레이아웃으로 새 슬라이드가 생기고 사진 한 장이 들어간다

#### Scenario: 빈 레이아웃이 없는 파일의 사진 슬라이드

- **GIVEN** `blank` 형식의 레이아웃도 없고, 날짜·바닥글·쪽 번호만 있는 레이아웃도 없다
- **WHEN** `picture_slide`를 부른다
- **THEN** 레이아웃의 이름을 알리고 거절한다

#### Scenario: 사진에 적힌 개인 정보

- **GIVEN** GPS 위치와 소유자가 EXIF에 적힌 JPEG 사진
- **WHEN** 그 사진을 발표 파일에 넣는다
- **THEN** 발표 파일의 그림에는 위치도 소유자도 없고, 사진의 방향과 색은 같고, 원래 사진 파일은 바뀌지 않는다

#### Scenario: 끝까지 받지 못한 사진

- **WHEN** 받다가 끊긴 JPEG나 PNG 파일을 준다
- **THEN** 거절하고 발표 파일은 그대로다

#### Scenario: 받지 않는 형식

- **WHEN** HEIC 파일을 준다
- **THEN** 거절하고 JPEG나 PNG로 달라고 알린다

#### Scenario: 사진 파일로 만든 한 장짜리 발표 파일

- **WHEN** `picture_deck_create`를 사진 두 장으로 부른다
- **THEN** `serviceFolder`의 해 폴더에 16:9 슬라이드 두 장의 새 파일이 생긴다. 이름, 해, 승인, 같은 준비에서의 편집은 `service_file_add`와 같다

#### Scenario: 사진 하나를 받을 수 없는 발표 파일

- **GIVEN** 사진 두 장 가운데 하나가 깨졌거나 설명이 두 줄을 넘는다
- **WHEN** `picture_deck_create`를 부른다
- **THEN** 거절하고 파일도 폴더도 만들지 않는다

#### Scenario: 설교 원고의 사진 칸

- **GIVEN** 설교 원고의 표에 `사진)`으로 시작하는 칸이 있다
- **WHEN** 설교 파일을 준비한다
- **THEN** 칸마다 운영자가 말한 파일로 사진 슬라이드 하나를 만들고, 원고에 설명이 있을 때만 설명을 넣는다. 파일을 받지 못하면 찾거나 고르지 않고 묻는다

### Requirement: 특별예배 파일의 새 디자인

서버는 SHALL 레시피의 `redesignFiles`에 적힌 파일만 새 디자인으로 바꾼다. 이름에 `설교`가 있는 파일은 SHALL 항상 거절한다. 새 디자인의 앞뒤에서 글은 SHALL 정확히 같다. 서버는 SHALL 먼저 초안과 앞뒤 그림을 만들고, 운영자가 승인한 뒤에만 교회 파일을 바꾸며, 예전 파일을 옆에 남긴다.

#### Scenario: 키가 없는 레시피

- **GIVEN** 레시피에 `redesignFiles`가 없다
- **WHEN** `design_draft`를 부른다
- **THEN** 거절한다

#### Scenario: 설교 파일

- **GIVEN** `redesignFiles`에 `…설교.pptx`가 적혀 있다
- **WHEN** 그 파일로 `design_draft`를 부른다
- **THEN** 거절한다

#### Scenario: 초안

- **WHEN** 허락된 파일로 `design_draft`를 부른다
- **THEN** 교회 파일은 그대로이고, 초안과 슬라이드마다의 앞뒤 그림이 돌아오고, 잃을 수 있는 것(애니메이션, 전환, 가려지는 로고)이 적혀 있다

#### Scenario: 글이 달라진 초안

- **WHEN** 초안의 글이 원래 글과 한 글자라도 다르다
- **THEN** 거절한다

#### Scenario: 적용

- **GIVEN** 운영자가 초안을 승인했다
- **WHEN** `design_apply`를 부른다
- **THEN** 예전 파일이 `<이름>-기존디자인.pptx`로 남고, 백업이 생기고, 파일이 새 디자인으로 바뀐다

#### Scenario: 초안 뒤에 바뀐 파일

- **GIVEN** 초안을 만든 뒤에 누가 그 파일을 고쳤다
- **WHEN** `design_apply`를 부른다
- **THEN** 거절하고 파일은 그대로다
