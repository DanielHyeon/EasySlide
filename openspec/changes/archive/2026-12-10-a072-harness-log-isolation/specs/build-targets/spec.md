## ADDED Requirements

### Requirement: 하네스는 실제 로그 폴더에 쓰지 않는다

두 앱의 하네스는 SHALL 앱을 격리된 사본으로 실행하며, 실행된 앱이 남기는 오류 로그와 진단 파일을 그 실행의 격리 폴더에 둔다. 실제 `%LOCALAPPDATA%\Axicultus`, `%LOCALAPPDATA%\Axicultuss`, `C:\Axicultuss`, `C:\Axicultus`에는 새 파일이 생기지 않는다. 하네스의 실제 데이터 검사는 이 폴더들을 포함한다.

#### Scenario: WPF 하네스 실행
- **GIVEN** 실제 `%LOCALAPPDATA%\Axicultus\Logs`의 파일 목록을 적어 두었다
- **WHEN** WPF 하네스가 `smoke` 단계를 돌리고 앱이 오류 로그를 쓴다
- **THEN** 오류 로그는 그 실행의 격리 폴더에 있고, 실제 로그 폴더의 파일 목록은 그대로다
