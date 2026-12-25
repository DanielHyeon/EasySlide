## ADDED Requirements

### Requirement: Axicultus는 Axicultuss 없이 자신의 자료를 지킨다

Axicultus는 SHALL Axicultuss가 설치되지 않은 PC에서 설정, 목록, 찬양집, 안내 화면, 곡의 편집을 자신의 프로필과 작업 폴더에 저장하고, 다시 시작한 뒤에 그대로 읽는다. Axicultuss가 함께 있는 PC에서는 두 앱이 각자의 설정과 목록을 가진다.

#### Scenario: 다른 앱이 없는 PC

- **GIVEN** Axicultuss의 프로필, 폴더, 레지스트리가 없다
- **WHEN** 운영자가 Axicultus에서 설정을 바꾸고, 목록을 만들고, 곡을 편집하고, 앱을 다시 켠다
- **THEN** 모두 그대로 있다

#### Scenario: 나중에 Axicultuss를 설치

- **GIVEN** Axicultus의 설정이 저장되어 있다
- **WHEN** 같은 PC에 Axicultuss를 설치한다
- **THEN** Axicultus의 저장된 설정은 바뀌지 않는다

### Requirement: 저장된 작업 폴더를 지킨다

Axicultus, MCP 서버, 설치 스크립트는 SHALL 운영자가 저장한 작업 폴더에 곡 데이터베이스가 있으면, `C:\Axicultus`나 `C:\EasiSlides`가 있어도 그 폴더를 쓴다.

#### Scenario: 문서 폴더 아래의 작업 폴더

- **GIVEN** 저장된 작업 폴더가 문서 폴더 아래에 있고 곡 데이터베이스를 가지고 있으며, `C:\Axicultus`도 있다
- **WHEN** Axicultus를 시작한다
- **THEN** 저장된 폴더를 쓴다

### Requirement: 설정을 읽거나 쓰지 못하면 알리고 덮어쓰지 않는다

Axicultus는 SHALL 설정 파일을 쓰지 못하면 예외로 끝나지 않고 상태 줄에 알린다. 시작할 때 설정 파일을 읽지 못하면 그 파일을 기본값으로 덮어쓰지 않고, 운영자에게 알린다.

#### Scenario: 저장 실패

- **GIVEN** `settings.json`을 쓸 수 없다
- **WHEN** 운영자가 설정을 바꾼다
- **THEN** 바꾼 설정은 이번 실행에 쓰이고, 상태 줄에 저장하지 못했다고 한 번 나오며, 다음에 저장될 때 함께 저장된다

#### Scenario: 시작할 때 파일이 잡혀 있다

- **GIVEN** 다른 프로그램이 `settings.json`을 잡고 있다
- **WHEN** Axicultus를 시작하고 설정을 바꾼다
- **THEN** 앱은 기본값으로 시작하고 알림이 나온다. 파일이 풀린 뒤 설정을 바꾸면 파일을 먼저 읽고, 이번 실행에서 바꾼 값만 그 위에 저장한다

#### Scenario: 깨진 설정 파일

- **GIVEN** `settings.json`의 내용이 설정이 아니다
- **WHEN** Axicultus를 시작한다
- **THEN** 그 파일의 복사본이 남고, 알림이 복사본의 이름을 말한다

### Requirement: 본창의 배치와 자막 모양을 지킨다

Axicultus는 SHALL 왼쪽 열의 너비, 라이브 목록의 높이, 자막 모양을 다음 시작 때 그대로 쓴다. 프로필 폴더가 아직 없는 PC에서도 자막 모양을 저장한다.

#### Scenario: 칸막이 두 개

- **GIVEN** 운영자가 왼쪽 열의 칸막이와 라이브 목록의 칸막이를 옮겼다
- **WHEN** 앱을 닫았다가 다시 켠다
- **THEN** 두 칸막이는 옮긴 자리에 있다

#### Scenario: 프로필 폴더가 없는 PC의 자막 모양

- **GIVEN** Axicultus의 프로필 폴더가 아직 없다
- **WHEN** 운영자가 자막의 줄 수와 색을 바꾸고 앱을 다시 켠다
- **THEN** 바꾼 그대로다

### Requirement: 라이브러리 편집 창은 편집을 잃지 않는다

Axicultus는 SHALL 안내 화면을 그 `.esi` 파일에 저장한다. 곡 편집 창, 폴더 편집 창, 안내 화면 창은 SHALL 저장하지 않은 편집이 있으면 닫을 때 묻는다(예/아니요/취소). 삭제나 저장이 실패하면 성공한 것처럼 보여 주지 않는다.

#### Scenario: 안내 화면을 저장하고 다시 시작

- **GIVEN** 목록의 한 행이 어떤 `.esi` 파일을 가리킨다
- **WHEN** 운영자가 안내 화면 창에서 그 안내 화면을 편집해 저장하고, 앱을 다시 켜서 목록을 연다
- **THEN** 그 행은 새 본문을 보여 주고, Axicultuss에서도 새 본문이 보인다

#### Scenario: 저장하지 않고 닫기

- **GIVEN** 곡 편집 창에 저장하지 않은 편집이 있다
- **WHEN** 운영자가 X로 창을 닫는다
- **THEN** 저장할지 묻는다. 취소를 고르면 창이 남는다

#### Scenario: 편집 없이 닫기

- **GIVEN** 편집 창을 열고 아무것도 바꾸지 않았다
- **WHEN** 창을 닫는다
- **THEN** 묻지 않는다

#### Scenario: 이름에 점이 있는 안내 화면

- **GIVEN** 이름이 "12.25 성탄"인 `.esi` 파일이 있다
- **WHEN** 운영자가 안내 화면 목록에서 그것을 열거나 지운다
- **THEN** 열리고 지워진다
