## ADDED Requirements

### Requirement: 목록을 읽을 때 다른 앱의 같은 목록을 알려 준다

서버는 SHALL `service_list_get`의 답에 다른 앱(`--app`이 Axicultuss이면 Axicultus, 반대도 같다)의 같은 이름 목록을 넣는다: 앱 이름, 파일 경로, stamp, 그리고 두 목록에서 서로 다른 줄. 줄은 itemId, title, folder와 줄이 스스로 담은 글(직접 친 안내)로 견주고 formatData는 견주지 않는다. 파일 줄(powerpoint, text, media, info, word)의 경로는 대소문자를 가리지 않는다. 두 목록에 다 있는 미디어 줄의 음량, 반복, 음소거가 서로 다르면 서버는 SHALL 두 목록에서의 줄 번호와 다른 점을 따로 알려 준다. 다른 앱의 작업 폴더를 알 수 없거나(앱을 한 번도 시작하지 않아 설정 파일이 없을 때도 그렇다. 드라이브에 남은 옛 폴더를 그 앱의 폴더로 여기지 않는다) 그 목록이 없거나 읽을 수 없으면 서버는 SHALL 그 이유를 알려 주고 대상 앱의 목록은 그대로 돌려준다. `--data-root`로 띄운 서버는 SHALL NOT 다른 앱을 찾는다.

#### Scenario: 두 목록의 줄이 같다

- **GIVEN** 두 앱에 `01.주일예배`가 있고 줄이 같다
- **WHEN** `service_list_get`을 부른다
- **THEN** 답에 다른 앱의 이름, 경로, stamp가 있고 서로 다른 줄은 없다

#### Scenario: 다른 앱의 목록에만 있는 줄

- **GIVEN** 다른 앱의 목록에 운영자가 넣은 미디어 줄이 세 개 더 있다
- **WHEN** `service_list_get`을 부른다
- **THEN** 답이 그 세 줄을 다른 앱에만 있는 줄로 알려 준다

#### Scenario: 줄의 서식만 다르다

- **GIVEN** 두 목록의 줄이 itemId, title, folder는 같고 한 줄의 formatData만 다르다
- **WHEN** `service_list_get`을 부른다
- **THEN** 서로 다른 줄은 없다

#### Scenario: 안내의 글만 다르다

- **GIVEN** 두 목록에 제목이 같은 직접 친 안내가 있고 글이 다르다
- **WHEN** `service_list_get`을 부른다
- **THEN** 답이 그 줄을 두 쪽 모두에서 서로 다른 줄로 알려 준다

#### Scenario: 미디어 줄의 음소거만 다르다

- **GIVEN** 두 목록에 같은 미디어 줄이 있고 한쪽만 음소거다
- **WHEN** `service_list_get`을 부른다
- **THEN** 서로 다른 줄은 없고, 답이 그 미디어 줄의 두 줄 번호와 음소거가 다르다는 것을 알려 준다

#### Scenario: 경로의 대소문자만 다르다

- **GIVEN** 두 목록의 한 파일 줄이 경로의 대소문자만 다르다
- **WHEN** `service_list_get`을 부른다
- **THEN** 서로 다른 줄은 없다

#### Scenario: 다른 앱을 한 번도 시작하지 않았다

- **GIVEN** Axicultus의 설정 파일이 없고 드라이브에 옛 설치의 폴더와 같은 이름의 목록이 있다
- **WHEN** Axicultuss의 서버에서 `service_list_get`을 부른다
- **THEN** 답이 그 앱의 작업 폴더를 알 수 없다고 이유와 함께 알린다

#### Scenario: 다른 앱에 그 목록이 없다

- **GIVEN** 다른 앱의 목록 폴더에 그 이름의 파일이 없다
- **WHEN** `service_list_get`을 부른다
- **THEN** 대상 앱의 목록이 돌아오고, 답이 다른 앱에는 그 목록이 없다고 알린다

#### Scenario: 연습용 폴더

- **GIVEN** 서버가 `--data-root <폴더>`로 떠 있다
- **WHEN** `service_list_get`을 부른다
- **THEN** 답에 다른 앱의 목록이 없고, 서버는 다른 앱의 폴더를 읽지 않는다

### Requirement: 목록을 두 앱에 한 번에 저장한다

서버는 SHALL `service_list_save`에서 대상 앱의 목록을 저장한 뒤 다른 앱의 같은 이름 목록을 새 목록의 줄 차례대로 저장한다. 줄마다, 저장 전의 다른 앱 목록에 같은 줄(읽을 때와 같이 견주어 같고 아직 쓰지 않은 첫 줄)이 있으면 서버는 SHALL 그 줄을 formatData와 모르는 필드까지 그대로 쓴다. 없으면 서버는 SHALL itemId, title, folder가 대상 앱에 저장한 줄과 같고 formatData는 서버가 다른 앱 목록에 그 종류의 새 줄을 쓸 때의 값(미디어 줄은 대상 앱 줄 자신의 음량, 반복, 음소거를 다른 앱 목록의 미디어 설정 위에 얹은 것, 나머지는 빈 값)인 줄을 넣는다. 줄이 스스로 담은 글은 SHALL 함께 들어간다. 이번 저장이 미디어 줄에 음량, 반복, 음소거를 주었고 다른 앱 목록에 그 줄이 있으면 서버는 SHALL 준 것만 그 줄에 얹고 나머지는 그대로 둔다. 음량은 따로 있는 값이다. 반복, 음소거, 와이드는 줄의 서식에서 한 필드이므로, 그 필드가 없던 줄에 반복이나 음소거를 주면 셋이 모두 정해진다: 주지 않은 것은 그 목록의 값이 되고, 목록에서 가져올 값이 없으면(목록에 그 필드가 없거나, Axicultus에서 그 줄에 다른 미디어 옵션이 이미 있으면) 반복과 음소거는 꺼짐, 와이드는 Axicultus에서 켜짐, Axicultuss에서 꺼짐이 된다. 저장한 뒤에도 음량, 반복, 음소거가 다른 미디어 줄이 있으면 답은 SHALL 두 목록에서의 줄 번호와 다른 점을 알려 주고, SHALL NOT 다른 앱의 목록이 이미 같다고 말한다. 다른 앱 목록의 머리(systemId, notes, formatData)와 그 목록에서 온 줄(미디어 옵션을 얹은 줄은 그 옵션을 빼고)은 SHALL 값이 그대로 남고, 파일이 이미 지금 형식으로 쓰여 있으면 바이트까지 그대로 남는다. 옛 형식(version 1)의 파일은 SHALL 지금 형식으로 쓰고 답의 다른 앱 부분이 그렇게 알린다. 목록 쓰기가 지키지 못하는 머리 필드가 있으면 서버는 SHALL 두 파일 어느 것도 쓰지 않고 거절한다. 다른 앱의 옛 파일은 SHALL 쓰기 전에 같은 job의 백업에 들어간다. 저장하지 못한 목록은 SHALL NOT 그 저장 때문에 job에 남는다. 답은 SHALL 다른 앱의 결과(저장 여부, stamp, 경로, 저장하지 않은 이유)를 담는다.

#### Scenario: 두 앱에 저장

- **GIVEN** 두 앱에 `01.주일예배`가 있고, 두 stamp를 `service_list_get`에서 받았다
- **WHEN** `service_list_save`를 두 stamp와 새 줄로 부른다
- **THEN** 두 파일의 줄이 차례와 itemId, title, folder에서 새 줄과 같다
- **AND** 다른 앱 파일의 머리는 저장 전과 바이트까지 같다
- **AND** 답에 두 stamp가 있다

#### Scenario: 다른 앱에만 있던 줄

- **GIVEN** 다른 앱의 목록에만 있는 줄이 있고, 그 목록의 stamp를 받았다
- **WHEN** `service_list_save`를 부른다
- **THEN** 다른 앱의 목록도 새 줄만 가진다
- **AND** `backup_restore`가 그 목록을 저장 전으로 되돌린다

#### Scenario: 다른 앱의 줄에 그 앱의 서식이 있다

- **GIVEN** 다른 앱의 목록의 한 줄에 대상 앱의 목록에는 없는 formatData가 있다
- **WHEN** 그 줄은 두고 옆의 줄을 바꾸어 `service_list_save`를 부른다
- **THEN** 다른 앱의 그 줄은 저장 전과 바이트까지 같다
- **AND** 다른 앱에 새로 들어간 줄은 대상 앱 줄의 서식을 갖지 않는다

#### Scenario: 직접 친 안내의 글이 다르다

- **GIVEN** 두 목록에 제목이 같은 안내가 있고 다른 앱의 것은 지난 주 글이다
- **WHEN** 이번 주 글의 줄로 `service_list_save`를 부른다
- **THEN** 다른 앱의 목록에도 이번 주 글의 줄이 있고 지난 주 글의 줄은 없다

#### Scenario: 옵션이 있는 미디어 줄이 다른 앱에 새로 들어간다

- **GIVEN** 대상 앱 목록의 미디어 줄이 음소거이고 다른 앱의 목록에는 그 줄이 없다
- **WHEN** `service_list_save`를 부른다
- **THEN** 다른 앱의 그 줄도 음소거이고, 음량과 나머지는 다른 앱 목록의 설정을 따른다

#### Scenario: 준 옵션의 미디어 줄이 다른 앱에 이미 있다

- **GIVEN** 다른 앱의 목록에 같은 미디어 줄이 자신의 서식과 음량으로 있다
- **WHEN** 그 파일의 새 줄을 음소거로 주어 `service_list_save`를 부른다
- **THEN** 다른 앱의 그 줄이 음소거가 되고, 그 줄의 서식과 음량은 그대로다

#### Scenario: 저장한 뒤에도 미디어 줄이 다르다

- **GIVEN** 두 목록에 같은 미디어 줄이 있고 음량이 다르다
- **WHEN** 그 줄을 그대로 두고(keep) `service_list_save`를 부른다
- **THEN** 답이 그 줄의 두 줄 번호와 두 음량을 알려 주고, 다른 앱의 목록이 이미 같다고 말하지 않는다

#### Scenario: 저장하지 못한 목록

- **GIVEN** 백업을 만든 뒤에 목록 파일을 쓸 수 없게 됐다
- **WHEN** 저장이 실패하고, 그 뒤에 `backup_restore`로 그 job을 되돌린다
- **THEN** 쓰지 않은 목록은 되돌리기가 건드리지 않는다

#### Scenario: 같은 줄이 다른 자리에 있다

- **GIVEN** 새 목록의 한 줄이 다른 앱의 목록에서는 다른 자리에 있다
- **WHEN** `service_list_save`를 부른다
- **THEN** 다른 앱의 목록은 자신의 그 줄을 새 자리에서 그대로 쓴다

#### Scenario: 같은 파일이 목록에 두 번 있다

- **GIVEN** 다른 앱의 목록에 같은 파일의 줄이 둘 있고 서식이 서로 다르다
- **WHEN** 그 파일이 두 번 있는 새 목록을 저장한다
- **THEN** 다른 앱의 두 줄이 차례대로 하나씩 쓰인다

#### Scenario: 한 앱의 목록만 옛 형식이다

- **GIVEN** 두 목록 가운데 하나가 version 1이다
- **WHEN** `service_list_save`를 부른다
- **THEN** 두 파일이 모두 지금 형식(version 2)이고, 머리와 남은 줄의 값은 저장 전과 같다
- **AND** 답이 옛 형식이던 목록을 알린다

#### Scenario: 지킬 수 없는 머리 필드

- **GIVEN** 다른 앱의 목록에 목록 쓰기가 모르는 머리 필드가 있다
- **WHEN** `service_list_save`를 부른다
- **THEN** 거절하고, 두 파일은 바뀌지 않는다

#### Scenario: 다른 앱에 그 목록이 없다

- **GIVEN** 다른 앱에 그 이름의 목록 파일이 없다
- **WHEN** `service_list_save`를 부른다
- **THEN** 대상 앱의 목록만 저장되고, 답이 다른 앱에는 저장하지 않았다고 이유와 함께 알린다
- **AND** 다른 앱의 폴더에 새 파일이 생기지 않는다

### Requirement: 다른 앱의 목록을 보지 않고 덮어쓰지 않는다

다른 앱의 목록이 있으면 서버는 SHALL `otherStamp`가 그 목록의 지금 stamp와 같을 때만 저장한다. `otherStamp`가 없거나 다르면 서버는 SHALL 두 파일 어느 것도 쓰지 않고 거절하며, `service_list_get`을 다시 부르라고 알린다. 다른 앱의 목록에 새로 들어가는 찬양 줄이나 성경 줄이 그 앱에서 같은 것을 뜻하지 않으면 서버는 SHALL 두 파일 어느 것도 쓰지 않고 거절하며 그 줄을 알려 준다. 다른 앱의 목록에 이미 있던 줄은 그 앱의 것이므로 견주지 않는다. 운영자가 한 앱만 저장하라고 한 경우를 위해 서버는 SHALL `otherApp: "skip"`을 받으면 대상 앱의 목록만 저장하고 답에 그렇게 적는다.

#### Scenario: otherStamp 없이 저장

- **GIVEN** 다른 앱에 그 목록이 있다
- **WHEN** `service_list_save`를 `otherStamp` 없이 부른다
- **THEN** 거절하고, 두 파일은 바뀌지 않는다

#### Scenario: 읽은 뒤에 다른 앱에서 목록을 고쳤다

- **GIVEN** `service_list_get` 뒤에 운영자가 다른 앱에서 그 목록을 저장했다
- **WHEN** `service_list_save`를 옛 `otherStamp`로 부른다
- **THEN** 거절하고, 두 파일은 바뀌지 않는다

#### Scenario: 찬양 id가 다른 앱에서는 다른 곡이다

- **GIVEN** 두 앱이 서로 다른 찬양 데이터베이스를 쓰고, 새 목록의 찬양 줄의 id가 다른 앱의 데이터베이스에서는 다른 제목이거나 없다
- **WHEN** `service_list_save`를 부른다
- **THEN** 거절하고, 그 줄을 알려 주며, 두 파일은 바뀌지 않는다

#### Scenario: 그 성경이 다른 앱에 없다

- **GIVEN** 새 목록의 성경 줄이 가리키는 성경이 다른 앱의 작업 폴더에 없다
- **WHEN** `service_list_save`를 부른다
- **THEN** 거절하고, 그 줄을 알려 주며, 두 파일은 바뀌지 않는다

#### Scenario: 한 앱만 저장

- **GIVEN** 운영자가 다른 앱의 목록은 그대로 두라고 했다
- **WHEN** `service_list_save`를 `otherApp: "skip"`으로 부른다
- **THEN** 대상 앱의 목록만 저장되고, 답이 다른 앱은 건너뛰었다고 알린다

#### Scenario: 송출 중

- **GIVEN** 두 앱 중 하나에서 쇼가 송출 중이다
- **WHEN** `service_list_save`를 부른다
- **THEN** 이 change 이전과 같이 거절하고, 두 파일은 바뀌지 않는다
