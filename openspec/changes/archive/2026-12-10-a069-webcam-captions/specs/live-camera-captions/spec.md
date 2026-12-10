## ADDED Requirements

### Requirement: Webcam on the output with camera captions, without ATEM or OBS
Both apps SHALL let the operator turn a USB webcam on and off on the output screen from the menu, a shortcut, a camera button above the output column that lists devices by name, and the caption tab. While the webcam is on, it SHALL fill the output screen across item changes, with no lyrics or slide text drawn over it, and the camera captions SHALL be drawn over the video. Turning it off SHALL bring back the current item.

#### Scenario: Captions over the webcam
- **WHEN** the operator turns the live camera on and shows a caption with the "카메라" destination
- **THEN** the output screen shows the webcam picture with the lower third visibly over it, and no lyrics

#### Scenario: Back to slides
- **WHEN** the operator turns the live camera off
- **THEN** the output shows the current item's slide again

### Requirement: Chosen device is remembered by path
The system SHALL identify the webcam by device path, remember it across restarts, and use the same device again. If that device is missing, the system SHALL report it and SHALL NOT silently use another device.

#### Scenario: Remembered device missing
- **WHEN** the saved webcam is not connected at start
- **THEN** the status bar says the camera is not connected and no other camera is shown

### Requirement: Aspect kept
The webcam picture SHALL keep its aspect ratio, centred with black around it, and SHALL NOT be stretched.

#### Scenario: 4:3 webcam on a 16:9 screen
- **WHEN** a 4:3 webcam is shown on a 16:9 output
- **THEN** the picture is 4:3 with black bars at the sides

### Requirement: Unplug and replug
When the webcam is unplugged, the system SHALL show "카메라 연결 끊김" in the main status bar, keep the output black under the captions, and reconnect to the same device path when it returns.

#### Scenario: Replug during the service
- **WHEN** the webcam is unplugged and plugged back in while it is on
- **THEN** the status shows the loss, and the picture returns on the same device without operator action
