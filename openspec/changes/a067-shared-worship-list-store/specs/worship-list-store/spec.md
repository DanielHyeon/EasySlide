## ADDED Requirements

### Requirement: One worship-list file shared by both apps
Axicultuss and Axicultus SHALL read and write worship lists in the same folder (`<working folder>\Admin\WorshipLists\Json`) in the shared `ServiceListDocument` JSON format. A list saved in either app SHALL open with the same items, order, titles, formats and file paths in the other app. Neither app SHALL write `.esw` files; `.esw` files SHALL still be imported once as today.

#### Scenario: Edit in WPF, open in WinForms
- **WHEN** the operator adds an item to "01.주일예배" in Axicultus and saves
- **THEN** Axicultuss opens "01.주일예배" with that item in the same position

#### Scenario: Edit in WinForms, open in WPF
- **WHEN** the operator reorders "01.주일예배" in Axicultuss and saves
- **THEN** Axicultus opens it in the new order, with no stale copy of its own taking precedence

### Requirement: App-only fields survive the other app's save
Optional fields that one app adds to the shared format SHALL be preserved when the other app saves the same list.

#### Scenario: WinForms save keeps WPF fields
- **WHEN** a list carrying an optional WPF field is opened and saved in Axicultuss
- **THEN** the field is still present with the same value

### Requirement: One-time move of WPF's own lists without data loss
On first start of a build with this change, Axicultus SHALL move each list from its own folder into the shared folder once. A list whose name already exists in the shared folder SHALL be added as `<name> (WPF).json` and SHALL NOT overwrite the shared one. Original files SHALL be kept under `Migrated\`.

#### Scenario: Name clash
- **WHEN** both folders hold "01.주일예배"
- **THEN** the shared file is unchanged, "01.주일예배 (WPF)" appears in the list, and the original WPF file is in `Migrated\`

### Requirement: No silent overwrite of an outside change
An app SHALL NOT overwrite a list file that changed on disk after it was loaded; it SHALL tell the operator instead.

#### Scenario: Both apps edit the same list
- **WHEN** Axicultuss saves "01.주일예배" while Axicultus has it open with unsaved changes, and Axicultus then saves
- **THEN** Axicultus does not overwrite the file and shows a message
