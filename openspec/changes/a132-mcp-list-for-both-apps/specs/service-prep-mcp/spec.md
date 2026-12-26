## ADDED Requirements

### Requirement: 목록을 읽을 때 다른 앱의 같은 목록을 알려 준다

서버는 SHALL `service_list_get`의 답에 다른 앱(`--app`이 Axicultuss이면 Axicultus, 반대도 같다)의 같은 이름 목록을 넣는다: 앱 이름, 파일 경로, stamp, 그리고 두 목록에서 서로 다른 줄. 줄은 itemId, title, folder로 견주고 formatData는 견주지 않는다. 다른 앱의 작업 폴더를 알 수 없거나 그 목록이 없거나 읽을 수 없으면 서버는 SHALL 그 이유를 알려 주고 대상 앱의 목록은 그대로 돌려준다. `--data-root`로 띄운 서버는 SHALL NOT 다른 앱을 찾는다.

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

#### Scenario: 다른 앱에 그 목록이 없다

- **GIVEN** 다른 앱의 목록 폴더에 그 이름의 파일이 없다
- **WHEN** `service_list_get`을 부른다
- **THEN** 대상 앱의 목록이 돌아오고, 답이 다른 앱에는 그 목록이 없다고 알린다

#### Scenario: 연습용 폴더

- **GIVEN** 서버가 `--data-root <폴더>`로 떠 있다
- **WHEN** `service_list_get`을 부른다
- **THEN** 답에 다른 앱의 목록이 없고, 서버는 다른 앱의 폴더를 읽지 않는다

### Requirement: 목록을 두 앱에 한 번에 저장한다

서버는 SHALL `service_list_save`에서 대상 앱의 목록을 저장한 뒤 다른 앱의 같은 이름 목록을 새 목록의 줄 차례대로 저장한다. 줄마다, 저장 전의 다른 앱 목록에 같은 줄(itemId, title, folder가 같고 아직 쓰지 않은 첫 줄)이 있으면 서버는 SHALL 그 줄을 formatData와 모르는 필드까지 그대로 쓴다. 없으면 서버는 SHALL itemId, title, folder가 대상 앱에 저장한 줄과 같고 formatData는 서버가 그 종류의 새 줄에 쓰는 값(미디어 줄은 받은 옵션, 나머지는 빈 값)인 줄을 넣는다. 다른 앱 목록의 머리(systemId, notes, formatData)와 그 목록에서 온 줄은 SHALL 값이 그대로 남고, 파일이 이미 지금 형식으로 쓰여 있으면 바이트까지 그대로 남는다. 옛 형식(version 1)의 파일은 SHALL 지금 형식으로 쓰고 답의 다른 앱 부분이 그렇게 알린다. 목록 쓰기가 지키지 못하는 머리 필드가 있으면 서버는 SHALL 두 파일 어느 것도 쓰지 않고 거절한다. 다른 앱의 옛 파일은 SHALL 같은 job의 백업에 들어간다. 답은 SHALL 다른 앱의 결과(저장 여부, stamp, 경로, 저장하지 않은 이유)를 담는다.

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
