## ADDED Requirements

### Requirement: 운영자가 재생한 동영상도 libVLC가 재생한다

Axicultuss는 SHALL 운영자가 송출 모니터에서 재생한 동영상 파일(미디어 페이지의 재생 단추, 더블클릭, 메뉴 "미디어 재생", "출력 모니터에서 재생")을 송출한 동영상과 같은 방식으로 libVLC로 재생한다. DirectShow를 쓰는 예외와 DirectShow로 넘어가는 조건은 송출한 동영상과 같다(a142).

#### Scenario: 끝난 동영상을 페이지에서 다시 재생한다

- **GIVEN** 동영상을 송출해 끝까지 재생했다
- **WHEN** 운영자가 미디어 페이지의 재생 단추를 누른다
- **THEN** 그 동영상이 libVLC로 재생되고 화면이 움직인다
