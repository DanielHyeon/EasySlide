## ADDED Requirements

### Requirement: PPT 항목을 송출하면 회중 화면에 PowerPoint 쇼가 보인다

Axicultus는 SHALL 송출 영역이 조작 창과 다른 모니터에 있을 때, 송출 중인 PPT 항목의 PowerPoint 쇼 창을 Axicultus 송출 창 위에 둔다. 쇼 창은 SHALL PPT 항목이 송출되는 동안 계속 위에 있다. Axicultus는 SHALL 쇼 창을 올린 뒤에 결과를 확인하고, 올리지 못했으면 운영자에게 알린다. 쇼 창을 올리는 일은 SHALL NOT 조작 창의 키보드 포커스를 가져간다.

#### Scenario: 다른 모니터로 PPT 항목을 송출한다

- **GIVEN** 송출 영역이 조작 창과 다른 모니터에 있다
- **WHEN** 운영자가 PPT 항목을 송출한다
- **THEN** PowerPoint 쇼 창이 Axicultus 송출 창 위에 있다
- **AND** 회중은 PowerPoint의 애니메이션과 화면 전환을 본다
- **AND** 키보드 포커스는 조작 창에 남는다

#### Scenario: 슬라이드를 넘긴다

- **GIVEN** PPT 항목이 송출 중이고 쇼 창이 송출 창 위에 있다
- **WHEN** 운영자가 다음 슬라이드로 넘긴다
- **THEN** 쇼 창은 계속 송출 창 위에 있다

#### Scenario: 송출 중인 PPT를 저장해서 쇼 창이 바뀐다

- **GIVEN** PPT 항목이 송출 중이다
- **WHEN** 그 PPT 파일이 저장되어 Axicultus가 쇼를 다시 시작한다
- **THEN** 새 쇼 창이 송출 창 위에 있다

#### Scenario: 쇼 창을 올리지 못한다

- **GIVEN** 송출 영역이 조작 창과 다른 모니터에 있다
- **WHEN** PowerPoint가 쇼 창을 위로 올리는 요청을 받아들이지 않는다
- **THEN** Axicultus는 운영자에게 쇼 창이 송출 창 아래에 있다고 알린다

#### Scenario: 송출 영역이 조작 창과 같은 모니터에 있다

- **GIVEN** 모니터가 한 대이거나 "싱글 모드"가 켜져 있다
- **WHEN** 운영자가 PPT 항목을 송출한다
- **THEN** 쇼 창은 "항상 위"가 되지 않는다

### Requirement: 쇼 창이 위에 있어도 송출 조작은 이전과 같다

Black과 Hide는 SHALL PowerPoint 쇼를 검게 한다. Clear는 SHALL 쇼를 그대로 둔다. PPT가 아닌 항목으로 넘어가면 Axicultus는 SHALL 쇼를 닫고 송출 창의 그림을 보여 준다. 그 사이에 SHALL NOT 이전 슬라이드나 빈 배경이 보인다. 동영상 줄과 슬라이드 위의 동영상은 SHALL 쇼 창 위에 보인다. 쇼가 끝나거나 앱이 끝나면 SHALL NOT "항상 위"인 PowerPoint 창이 남는다.

#### Scenario: PPT 항목 송출 중에 Black을 누른다

- **GIVEN** PPT 항목이 송출 중이고 쇼 창이 송출 창 위에 있다
- **WHEN** 운영자가 Black을 누른다
- **THEN** 회중 화면은 검다

#### Scenario: PPT 항목 다음에 찬양을 송출한다

- **GIVEN** PPT 항목이 송출 중이고 쇼 창이 송출 창 위에 있다
- **WHEN** 운영자가 찬양 항목을 송출한다
- **THEN** 쇼가 닫히고 회중 화면에 찬양 가사가 보인다
- **AND** 그 사이에 이전 슬라이드나 빈 배경이 보이지 않는다

#### Scenario: PPT 항목 다음에 동영상 줄을 송출한다

- **GIVEN** PPT 항목이 송출 중이고 쇼 창이 송출 창 위에 있다
- **WHEN** 운영자가 동영상 줄을 송출하고 재생한다
- **THEN** 회중 화면에 동영상이 보인다

#### Scenario: 쇼를 끝낸다

- **GIVEN** PPT 항목이 송출 중이고 쇼 창이 송출 창 위에 있다
- **WHEN** 운영자가 쇼를 끝내거나 앱을 닫는다
- **THEN** "항상 위"인 PowerPoint 쇼 창이 남지 않는다
