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

### Requirement: 목록 행의 본문 편집은 그 행의 원본에 저장된다

Axicultus는 SHALL 예배 목록의 행을 편집해 저장하면, 그 행이 가리키는 원본(텍스트 파일, 안내 화면 파일, 행의 성경 참조)에 편집한 내용을 쓴다. 쓰지 못하면 운영자에게 알리고, 저장된 것처럼 보이지 않게 한다. 이 앱에서 편집할 수 없는 행은 편집을 거절하고 알린다.

#### Scenario: 텍스트 파일 행을 편집하고 다시 시작

- **GIVEN** 목록에 `.txt` 파일을 가리키는 행이 있다
- **WHEN** 운영자가 Axicultus에서 그 행의 본문을 편집해 저장하고, 앱을 끝냈다가 다시 켠다
- **THEN** 그 행은 편집한 본문을 보여 주고, `.txt` 파일에도 그 본문이 있다(UTF-8 BOM, CRLF)

#### Scenario: Axicultuss에서도 보인다

- **GIVEN** 두 앱의 목록이 같은 `.txt` 파일을 가리킨다
- **WHEN** Axicultus에서 그 행을 편집해 저장한다
- **THEN** Axicultuss에서 그 목록을 다시 열면 편집한 본문이 보인다

#### Scenario: 파일을 쓸 수 없다

- **GIVEN** 행의 `.txt` 파일이 읽기 전용이거나 다른 프로그램이 잡고 있다
- **WHEN** 운영자가 편집을 저장한다
- **THEN** 앱은 저장하지 못했다고 알리고, 파일은 예전 그대로다

#### Scenario: 안내 화면 행

- **GIVEN** 목록에 `.esi` 파일을 가리키는 행이 있다
- **WHEN** 운영자가 그 행의 본문을 편집해 저장한다
- **THEN** 같은 `.esi` 파일에 본문이 쓰이고, 편집 창이 보여 주지 않는 요소는 파일에 그대로 남는다

#### Scenario: 편집할 수 없는 행

- **GIVEN** 이 앱에서 편집할 수 없는 종류의 행이 선택되어 있다
- **WHEN** 운영자가 항목 편집을 고른다
- **THEN** 앱은 "'{0}' 항목은 이 앱에서 편집할 수 없습니다."라고 알리고 아무것도 바꾸지 않는다

#### Scenario: 편집 창이 열린 동안 다른 행이 선택된다

- **GIVEN** 한 행의 편집 창이 열려 있고, 자동 순환이 다른 행을 선택했다
- **WHEN** 운영자가 편집을 저장한다
- **THEN** 편집은 창을 열었던 행에 저장된다. 그 행이 목록에 없으면 저장하지 않고 알리며, 다른 행은 바뀌지 않는다

### Requirement: 기본 서식을 바꾸면 열린 목록도 저장된다

Axicultus는 SHALL 기본 서식이나 기본 미디어를 바꾸면 이름이 있는 열린 목록에도 그 서식을 저장한다. 다음 시작 때 목록의 예전 서식이 바꾼 값을 덮지 않는다.

#### Scenario: 기본 서식을 바꾸고 다시 시작

- **GIVEN** 이름이 있는 목록이 열려 있다
- **WHEN** 운영자가 서식 탭에서 글자 색과 패널 높이를 바꾸고, 앱을 끝냈다가 다시 켠다
- **THEN** 두 값은 바꾼 그대로다

#### Scenario: 송출 중에만 쓰는 모양

- **GIVEN** 송출 중에 단축키로 영역이나 그림자를 바꿨다
- **WHEN** 목록이 저장되거나 송출이 끝난다
- **THEN** 목록과 템플릿에는 운영자가 정한 값이 남고, 송출이 끝나거나 출력 창을 닫으면 그 값으로 돌아온다. 설정 파일을 읽지 못한 채 시작했어도 단축키는 파일의 값을 바꾸지 않는다

#### Scenario: 작업 폴더를 바꾼다

- **GIVEN** 이름이 있는 목록이 열려 있고, 새 작업 폴더에 같은 이름의 다른 목록이 있다
- **WHEN** 운영자가 작업 폴더를 바꾸고 화면의 항목을 편집한다
- **THEN** 새 폴더의 목록은 바뀌지 않는다. 운영자가 목록을 열거나 이름을 정해 저장할 때까지 자동으로 저장하지 않으며, 이를 한 번 알린다

#### Scenario: 저장 중에 작업 폴더를 바꾼다

- **GIVEN** 목록이나 찬양집의 저장이 시작되었다
- **WHEN** 파일에 쓰기 전에 작업 폴더가 바뀐다
- **THEN** 저장은 시작할 때의 폴더로 간다

#### Scenario: 방금 쓴 메모

- **GIVEN** 목록의 메모를 고쳤고 아직 저장되지 않았다
- **WHEN** 운영자가 작업 폴더를 바꾼다
- **THEN** 그 메모는 이름 없는 목록의 메모 뒤에 구분선과 함께 남고, 상태 줄이 이를 알린다

### Requirement: 복구본은 작업 폴더마다 따로 둔다

Axicultus는 SHALL 자막 탭의 복구본을 목록 이름과 작업 폴더마다 하나씩 둔다. 같은 폴더인지는 대소문자, 끝의 구분자, `..`, 연결된 네트워크 드라이브와 대체 드라이브(subst)를 풀어서 정한다. 다른 폴더의 복구본은 보여 주지 않고, 지우지도 않는다.

#### Scenario: 두 폴더에 같은 이름의 목록

- **GIVEN** 두 작업 폴더에 "주일" 목록이 있고, 두 폴더에서 차례로 저장 전에 앱이 멈췄다
- **WHEN** 운영자가 어느 순서로든 각 폴더에서 "주일"을 열고 복구한다
- **THEN** 각 폴더에서 그 폴더의 복구본이 나오고, 다른 폴더의 목록과 복구본은 그대로다

#### Scenario: 폴더를 모르는 예전 복구본

- **GIVEN** 폴더가 적히지 않은 예전 빌드의 복구본이 있다
- **WHEN** 새 빌드에서 그 이름의 목록을 처음 여는 작업 폴더가 있다
- **THEN** 복구본은 그 폴더의 것이 되어 전처럼 제시되고, 다른 폴더에서는 나오지 않는다. 그 폴더에 이미 복구본이 있으면 나중에 쓴 것이 앞서고, 앞의 것은 백업으로 남는다

#### Scenario: 다른 폴더가 적힌 복구본

- **GIVEN** 예전 이름의 복구본 파일에 다른 작업 폴더가 적혀 있다
- **WHEN** 지금 폴더에서 같은 이름의 목록을 연다
- **THEN** 복구본은 제시되지 않고 파일은 그대로 남아, 그 폴더로 돌아가면 나온다

#### Scenario: 폴더가 없어졌다

- **GIVEN** 복구본의 작업 폴더에 지금 닿을 수 없다
- **WHEN** 앱을 시작한다
- **THEN** 복구본은 지워지지 않고, 같은 폴더가 설정되어 있으면 그대로 찾는다

#### Scenario: 이름 없는 순서가 열린 채 폴더를 바꾼다

- **GIVEN** 이름 없는 순서가 화면에 있다
- **WHEN** 운영자가 작업 폴더를 바꾼다
- **THEN** 화면의 순서와 자막 초안은 새 폴더의 복구본으로 저장되고, 예전 폴더의 복구본은 그대로다

### Requirement: 같은 이름의 다른 목록은 묻고 나서 덮어쓴다

Axicultus는 SHALL 다른 목록이 이미 쓰는 이름으로 예배 순서를 저장하기 전에, 그 목록의 이름을 넣어 덮어쓸지 묻는다. 질문은 덮어쓰면 그 목록의 지금 내용이 사라진다고 말한다. 기본 단추는 "아니요"다. 같은 이름인지는 파일 시스템이 보는 대로 정한다(대소문자, 앞뒤 공백). 열린 목록을 제 이름으로 저장할 때는 묻지 않는다.

#### Scenario: 아니요

- **GIVEN** "대림절" 목록이 저장되어 있고 다른 목록이나 이름 없는 순서가 열려 있다
- **WHEN** 운영자가 목록 관리 창에서 "대림절"로 저장하고, 질문에 "아니요"를 고르거나 질문을 닫는다
- **THEN** 두 목록의 파일과 화면의 순서는 그대로이고, 입력한 이름도 창에 남는다

#### Scenario: 예

- **GIVEN** 같은 질문이 열려 있다
- **WHEN** 운영자가 "예"를 고른다
- **THEN** 그 목록은 화면의 순서, 메모, 기본 서식으로 바뀌고 열린 목록이 된다

#### Scenario: 질문이 열린 동안 그 목록이 바뀐다

- **GIVEN** "대림절"을 덮어쓸지 묻는 질문이 열려 있다
- **WHEN** 그동안 Axicultuss나 다른 프로그램이 "대림절"을 고치거나 지우거나 새로 만들고, 운영자가 "예"를 고른다
- **THEN** 아무 목록도 덮어쓰지 않는다. 화면의 순서는 저장되지 않은 채로 남고, 상태 줄이 그 목록이 바뀌었다고 알린다

#### Scenario: 질문이 열린 동안 열린 목록이 복사본으로 간다

- **GIVEN** 열린 목록이 다른 곳에서 바뀌었고, "대림절"을 덮어쓸지 묻는 질문이 열려 있다
- **WHEN** 그동안 화면의 순서가 "이름 (WPF)"로 저장되고, 운영자가 "예"를 고른다
- **THEN** "대림절"은 그대로다. 상태 줄이 복사본의 이름과 함께 "대림절"은 덮어쓰지 않았다고 알린다

#### Scenario: 제 이름과 새 이름

- **WHEN** 운영자가 열린 목록을 제 이름으로(대소문자나 앞뒤 공백이 달라도), 또는 아직 없는 이름으로 저장한다
- **THEN** 묻지 않고 저장한다

#### Scenario: 사용권이 편집을 막는다

- **GIVEN** 사용권 상태 때문에 목록을 바꿀 수 없다
- **WHEN** 운영자가 이미 있는 이름으로 저장한다
- **THEN** 묻지 않고 거절하며 이유를 보여 준다. 질문이 열린 동안 막히게 되어도 저장하지 않는다

#### Scenario: 아직 파일이 없는 목록

- **GIVEN** 가져온 목록이나 방금 비운 목록이 열려 있고, 그 이름의 파일은 아직 없다
- **WHEN** 첫 저장 전에 다른 프로그램이 그 이름으로 목록을 저장한다
- **THEN** 그 목록은 바뀌지 않는다. 화면의 순서는 "이름 (WPF)"로 저장되고, 상태 줄이 이를 알린다

### Requirement: 행의 개별 서식은 저장된 그대로다

Axicultus는 SHALL 목록의 곡 행에 개별 서식이 없으면 그 행을 기본 서식으로 보여 준다. 곡 데이터베이스에 저장된 서식을 행에 채워 넣지 않는다.

#### Scenario: 개별 서식을 지우고 다시 시작

- **GIVEN** 개별 서식이 있는 곡 행이 있다
- **WHEN** 운영자가 그 행의 개별 서식을 지우고, 앱을 끝냈다가 다시 켠다
- **THEN** 그 곡은 기본 서식으로 나온다

### Requirement: 저장하지 못한 목록의 변경은 잃지 않는다

Axicultus는 SHALL 목록의 변경(템플릿 적용, 메모 포함)을 쓰지 못했으면 그 목록을 저장 안 된 것으로 둔다. 다음 편집, 목록 바꾸기, 종료 때 다시 쓰고, 종료할 때도 쓰지 못하면 운영자에게 묻는다.

#### Scenario: 템플릿을 적용했는데 저장이 실패

- **GIVEN** 목록 파일을 쓸 수 없는 상태다
- **WHEN** 운영자가 목록에 템플릿을 적용하고 앱을 닫는다
- **THEN** 앱은 저장하지 않고 끝낼지 묻는다

#### Scenario: 쓰는 동안 바꾼 메모

- **GIVEN** 목록 파일이 쓰이는 중이다
- **WHEN** 운영자가 메모를 바꾼다
- **THEN** 바꾼 메모가 남고, 다음 쓰기에 들어간다
