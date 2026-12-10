# worship-list-store Specification

## Purpose

Both apps (Axicultuss and Axicultus) read and write the same JSON worship lists and praise books in the working folder, without losing the other app's fields or an outside change. Created by archiving a067-shared-worship-list-store.

## Requirements

### Requirement: One worship-list file shared by both apps
Axicultuss and Axicultus SHALL read and write worship lists in the same folder (`<working folder>\Admin\WorshipLists\Json`) in the shared `ServiceListDocument` JSON format. The lists are shared only when both apps point at the same working folder; neither app SHALL change or move the other's working folder. A list saved in either app SHALL open with the same items, order, titles, formats and file paths in the other app. Neither app SHALL write `.esw` files; `.esw` files SHALL still be imported once as today.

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

### Requirement: Praise books shared the same way
Axicultus SHALL read and write praise books in the folder Axicultuss uses (`<working folder>\Admin\PraiseBooks\Json`, as `ServiceListDocument.WorkingDirectory(..., ".esp")` gives it) in the shared format: an entry is `D<song id>` with its title and, as its format data, the number it shows. `.esp` files SHALL still be imported once and never written. The praise books Axicultus kept in its own folder SHALL move once as the worship lists do (`<name> (WPF)` on a clash, originals in `Migrated\`, a receipt). Both apps SHALL keep the fields of a praise book they do not use and SHALL NOT silently overwrite a praise book changed on disk after it was read.

#### Scenario: Praise book changed in WinForms while open in WPF
- **WHEN** Axicultuss saves the praise book "주일예배" after Axicultus opened it, and Axicultus then saves it
- **THEN** Axicultuss's file is unchanged, Axicultus saves its version as "주일예배 (WPF)" and says so

#### Scenario: A song not found keeps its title
- **WHEN** Axicultuss reads a praise book with a song not in the database and saves it again
- **THEN** the saved title has no "not found" suffix

### Requirement: Text typed in WPF shows in WinForms
A list row that carries the optional `text` field and has no file behind it SHALL show that text as its content in Axicultuss, and the field SHALL survive Axicultuss's save.

#### Scenario: A notice typed in WPF
- **WHEN** the operator types a notice into "01.주일예배" in Axicultus and Axicultuss opens the list and shows that row
- **THEN** Axicultuss shows the typed text, and after Axicultuss saves the list the row still has it

#### Scenario: Two notices with the same title
- **WHEN** the list has two typed rows titled "공지" with different texts
- **THEN** each row shows its own text, taken from the entry that row was read from
