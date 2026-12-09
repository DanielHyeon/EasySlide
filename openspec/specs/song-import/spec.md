# song-import

## Requirements

### Requirement: 가져오기는 Access 데이터베이스를 받지 않는다

시스템 SHALL 곡 가져오기에서 Access 데이터베이스(.mdb) 형식과 Access Helper를 제공하지 않는다. 다른 가져오기 형식은 그대로 제공한다. 성경 목록은 SQLite(.db) 파일만 찾는다.

#### Scenario: 가져오기 창의 형식 목록

- **GIVEN** 운영자가 가져오기 창을 연다
- **WHEN** 파일 형식 목록을 본다
- **THEN** Access 데이터베이스 항목과 Access Helper 버튼은 없다

#### Scenario: 성경 폴더에 .mdb가 있다

- **GIVEN** 성경 폴더에 같은 이름의 `.mdb`와 `.db`가 있다
- **WHEN** 설정의 성경 목록을 만든다
- **THEN** `.db` 하나만 목록에 오른다
