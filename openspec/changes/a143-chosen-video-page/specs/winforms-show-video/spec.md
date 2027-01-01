## ADDED Requirements

### Requirement: 운영자가 재생한 동영상도 libVLC가 재생한다

Axicultuss는 SHALL 운영자가 송출 모니터에서 재생한 동영상 파일(미디어 페이지의 재생 단추, "출력 모니터에서 재생")을 송출한 동영상과 같은 방식으로 libVLC로 재생한다. DirectShow를 쓰는 예외와 DirectShow로 넘어가는 조건은 송출한 동영상과 같다(a142).

#### Scenario: 끝난 동영상을 페이지에서 다시 재생한다

- **GIVEN** 동영상을 송출해 끝까지 재생했다
- **WHEN** 운영자가 미디어 페이지의 재생 단추를 누른다
- **THEN** 그 동영상이 libVLC로 재생되고 화면이 움직인다

### Requirement: DirectShow도 이어서 재생하지 못하면 검은 창이 남지 않는다

Axicultuss는 SHALL 재생 중인 동영상을 DirectShow로 넘겨야 하는데(a142) DirectShow가 그 파일을 열지 못하면 재생이 끊긴 것으로 다룬다. 운영자가 재생한 동영상이면 송출 모니터의 창을 내리고, 어느 쪽이든 열지 못했다고 알린다.

#### Scenario: 코덱이 없는 동영상의 균형을 옮긴다

- **GIVEN** libVLC는 재생하지만 DirectShow는 열지 못하는 동영상을 미디어 페이지에서 재생 중이다
- **WHEN** 운영자가 균형을 가운데에서 옮긴다
- **THEN** 송출 모니터에 검은 창이 남지 않고, 상태 줄에 알림이 보인다
