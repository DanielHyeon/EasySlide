## ADDED Requirements

### Requirement: Live는 목록의 PowerPoint 파일을 기다리지 않는다

Axicultuss는 SHALL 운영자가 Live를 누르면 목록의 다른 PowerPoint 파일을 여는 일을 기다리지 않고 송출 창을 띄운다. 송출 창을 띄우기 전에는 지금 보내는 줄에 필요한 파일만 연다. 나머지 파일은 송출 창이 뜬 뒤 앱이 한가할 때 편집 창 없이 연다.

#### Scenario: 찬양 줄에서 Live를 누른다

- **WHEN** 목록에 PowerPoint 줄이 11개 있고 운영자가 찬양 줄에서 Live를 누른다
- **THEN** 송출 창은 PowerPoint 파일이 없는 목록에서와 같은 시간 안에 뜬다
- **AND** PowerPoint 파일은 그 뒤에 한 개씩 열린다

#### Scenario: PowerPoint 줄에서 Live를 누른다

- **WHEN** 운영자가 PowerPoint 줄에서 Live를 누른다
- **THEN** 그 줄의 파일만 먼저 열리고 슬라이드 쇼가 시작된다
- **AND** 첫 슬라이드가 보일 때까지의 시간은 고치기 전보다 길지 않다

#### Scenario: PowerPoint 줄이 송출 중이면 다른 파일을 미리 열지 않는다

- **WHEN** PowerPoint 줄이 송출 중이고(Black, Clear, Hide 상태도 포함한다) 목록의 다른 파일이 아직 열리지 않았다
- **THEN** 그 파일들은 저마다 자기 줄을 보낼 때까지 하나도 열리지 않으므로, 여는 데 오래 걸리는 파일이 송출 중인 덱의 슬라이드 넘김 입력을 빼앗지 않는다
- **AND** PowerPoint 줄이 아닌 줄이 송출되면 남은 파일이 한 개씩 열린다

#### Scenario: 아직 열리지 않은 PowerPoint 줄을 보낸다

- **WHEN** 나머지 파일을 여는 도중에 운영자가 아직 열리지 않은 PowerPoint 줄을 보낸다
- **THEN** 그 파일이 그때 열리고 슬라이드 쇼가 시작된다
- **AND** 같은 파일이 두 번 열리지 않는다

#### Scenario: 보낸 PowerPoint 줄의 파일이 열리지 않는다

- **WHEN** 운영자가 PowerPoint 줄을 보냈는데 PowerPoint가 그 파일을 열지 못한다
- **THEN** 파일 이름이 든 알림이 보낼 때마다 한 번 나온다
- **AND** 목록 전체에 대한 알림은 그 파일을 다시 알리지 않는다
- **AND** 찾을 수 없는 파일은 예외로, 지금까지와 같이 쇼마다 한 번만 "찾을 수 없다"고 알리고 그 줄을 다시 보내도 알리지 않는다
- **AND** 쇼 도중에 파일을 고치고 그 줄을 다시 보내면 파일이 열리고 슬라이드 쇼가 시작된다

#### Scenario: 여는 도중에 쇼를 끝낸다

- **WHEN** 나머지 파일을 여는 도중에 운영자가 쇼를 끝내거나 앱을 닫는다
- **THEN** 남은 파일은 열지 않는다
- **AND** 이미 열린 파일은 닫히고 숨은 PowerPoint가 남지 않는다

#### Scenario: 편집 창이 뜨지 않는다

- **WHEN** Axicultuss가 송출용으로 PowerPoint 파일을 연다
- **THEN** PowerPoint 편집 창은 뜨지 않는다
- **AND** 사용자가 PowerPoint에서 직접 열어 둔 파일과 창은 바뀌지 않는다

#### Scenario: 여는 일을 포기한 파일이 PowerPoint에 남는다

- **WHEN** PowerPoint가 답하지 않아 여는 일을 포기했고, 뒤에 PowerPoint가 다시 답한다
- **THEN** Axicultuss는 남은 자기 복사본을 닫는다
- **AND** 자기 것인지 가릴 수 없으면 아무것도 닫지 않는다

#### Scenario: 운영자의 입력이 오래 기다리지 않는다

- **WHEN** 나머지 파일을 여는 도중에 운영자가 키를 누르거나 클릭한다
- **THEN** 그 입력은 파일 하나를 여는 시간보다 오래 기다리지 않는다
