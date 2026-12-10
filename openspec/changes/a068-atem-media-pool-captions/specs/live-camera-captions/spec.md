## ADDED Requirements

### Requirement: ATEM media pool caption destination
The system SHALL offer "ATEM 미디어 풀" as a caption destination alongside the key screen. When it is on, each caption page SHALL be rendered as a transparent, premultiplied image at the ATEM's video resolution. Pages SHALL be uploaded into the configured still slots around the current page, and Media Player 1 SHALL show the current page's slot. The key screen destination SHALL keep working unchanged.

#### Scenario: Page change is instant when pre-uploaded
- **WHEN** captions are on air through the media pool and the operator moves to the next page, which is already uploaded
- **THEN** Media Player 1 switches to that page's slot without a new upload

#### Scenario: Page not yet uploaded
- **WHEN** the operator jumps to a page that is not uploaded yet
- **THEN** the page is uploaded first, the caption tab shows "ATEM에 올리는 중" meanwhile, and no other page's image is shown in its place

#### Scenario: Operator's slots are untouched
- **WHEN** the slot range is 11–20
- **THEN** slots 1–10 are never written

### Requirement: The app drives the chosen keyer
The system SHALL configure the chosen keyer (DSK 1, the default, or USK 1 as Luma) with fill Media Player 1, key Media Player 1 Key and pre-multiplied key on. Caption show and hide (F6 or the switch) SHALL turn that keyer's ON AIR on and off, by CUT or AUTO as set. The keyer's previous settings SHALL be restored when the destination is turned off.

#### Scenario: Show and hide
- **WHEN** the operator presses F6 to show captions with DSK 1 chosen
- **THEN** DSK 1 goes on air with the current page, and F6 again takes it off air

#### Scenario: Restore on switch-off
- **WHEN** the operator switches the destination back to the key screen
- **THEN** DSK 1's fill, key and pre-multiplied settings are what they were before

### Requirement: Recovery after reconnect or power loss
The system SHALL re-upload the pages and re-apply the keyer settings when the ATEM reconnects or its media pool comes back empty.

#### Scenario: ATEM power cycled during the service
- **WHEN** the ATEM loses power and comes back while the media pool destination is on
- **THEN** the current page and its neighbours are uploaded again and the keyer is set again, without operator action
