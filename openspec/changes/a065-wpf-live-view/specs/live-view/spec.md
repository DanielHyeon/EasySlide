## MODIFIED Requirements

### Requirement: 두 앱의 Live View가 같다

Axicultus(WPF)는 SHALL Axicultuss와 같은 Live View 1단계 동작을 가진다. 그 동작은 다음과 같다.

- 송출 중인 항목의 서식 변경이 바로 반영된다.
- 고르기와 송출이 분리돼 있다.
- 항목 설정 패널이 있다.
- 통합 검색(Ctrl+K)이 있고, Ctrl+K는 입력 칸의 입력을 빼앗지 않는다.
- 다음 항목 줄과 Shift+F11 이전 송출이 있다.
- 미리보기를 접을 수 있다.

화면 배치와 이름은 Axicultuss와 같다. 다만 컨트롤의 모양은 WPF UI 스타일을 따른다.

#### Scenario: WPF에서 이전 송출

- **GIVEN** Axicultus에서 예배 순서의 3번째 항목이 송출 중이다
- **WHEN** 운영자가 Shift+F11을 누른다
- **THEN** 2번째 항목이 송출된다

#### Scenario: WPF에서 고르기만 하기

- **GIVEN** Axicultus에서 곡 A가 송출 중이다
- **WHEN** 운영자가 예배 순서에서 곡 B를 한 번 누른다
- **THEN** 송출 화면은 곡 A 그대로이고 항목 설정 패널은 곡 B를 보여 준다
