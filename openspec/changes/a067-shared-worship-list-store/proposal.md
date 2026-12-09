# a067 두 앱의 예배 목록을 JSON 하나로 통일

## 왜
지금 예배 목록 파일은 다음과 같이 다뤄진다(2026-12-10 확인).

- **.esw 가져오기**: 두 앱 모두 `ServiceListDocument.WorkingDirectory`를 쓴다. `C:\EasiSlides\Admin\WorshipLists\*.esw`를 처음 한 번만 `Json\<이름>.json`으로 바꾸고 `Json\.imported`에 영수증을 남긴다. 그 뒤로 .esw는 읽지도 쓰지도 않는다.
- **Axicultuss(WinForms)**: `Json\<이름>.json`을 공용 형식(`ServiceListDocument`)으로 읽고 쓴다.
- **Axicultus(WPF)**: 자기 폴더 `%APPDATA%\Axicultus\WorshipLists\<이름>.json`에 따로 저장하고 형식도 다르다(`WorshipListItemDto` 배열). 목록을 열 때 같은 이름이 두 곳에 있으면 WPF 자기 파일이 이긴다(`LoadLegacyXmlAsync`).

그래서 WPF에서 한 번 저장한 목록은 그 뒤 Axicultuss에서 고친 내용을 보지 못한다. 반대로 WPF에서 고친 내용도 Axicultuss에 보이지 않는다. 실제로 이 PC의 WPF `01.주일예배.json`(2026-11-22)은 공용 파일과 따로 놀고 있다.

운영자 결정(2026-12-10): **JSON 하나로 통일한다.** 두 앱 모두 `C:\EasiSlides\Admin\WorshipLists\Json`(작업 폴더 기준)의 같은 파일을 읽고 쓴다. .esw는 지금처럼 처음 한 번만 가져오며, .esw에 쓰지는 않는다.

## 무엇을
1. WPF가 예배 목록을 공용 폴더에 공용 형식(`ServiceListDocument`)으로 읽고 쓴다. 저장·불러오기·이름 바꾸기·삭제(휴지통)·복원·목록 보기가 모두 공용 폴더를 쓴다.
2. 공용 형식에 없는 WPF 필드(`Lyrics`, `ContentPath`, `SongLayout`, `Sequence`, `SourceFolderNo`, `Capo`, `Notations`, `UseIndividualFormatting`, `SlideNumber`)를 하나씩 조사한다.
   - Axicultuss가 같은 항목을 불러올 때처럼 DB·파일·서식 문자열에서 다시 만들 수 있으면 저장하지 않는다.
   - 다시 만들 수 없는데 운영자가 잃으면 안 되는 값은, Axicultuss가 읽을 때 무시하는 선택 필드로 공용 형식에 더한다. 이때 버전과 호환성을 지킨다. Axicultuss의 읽기·쓰기는 그 필드를 지우지 않고 보존해야 한다.
   - 조사 결과는 표로 정리해 제안서에 적는다.
3. **한 번만 하는 이전(migration)**: WPF 자기 폴더의 기존 목록을 공용 폴더로 옮긴다.
   - 같은 이름이 공용 폴더에 없으면 공용 형식으로 바꿔 넣는다.
   - 같은 이름이 있으면 공용 파일을 그대로 둔다(Axicultuss가 주로 쓰는 앱이다). WPF 쪽 파일은 `<이름> (WPF).json`으로 공용 폴더에 함께 넣어 운영자가 고를 수 있게 한다.
   - 원본 WPF 파일은 지우지 않고 `%APPDATA%\Axicultus\WorshipLists\Migrated\`로 옮긴다. 이전은 영수증으로 한 번만 한다.
4. 같은 파일을 두 앱이 동시에 열 수 있다. 저장 직전 파일이 바깥에서 바뀌었으면 덮어쓰지 않고 운영자에게 알린다. Axicultuss에 이미 이런 검사가 있으면 같은 방식을 쓴다.
5. 공용 형식 쓰기는 지금처럼 원자적으로 한다(임시 파일에 쓴 뒤 교체, 손상·최신 문서는 덮어쓰지 않음).
6. **찬양책(.esp)도 같은 방식으로**(운영자 결정 2026-12-10, 1.4 조사 뒤 추가): WPF `PraiseBookStore`가 `WorkingDirectory(<작업 폴더>\Admin\PraiseBooks, ".esp")`가 주는 공용 폴더(`Admin\PraiseBooks\Json`)를 공용 형식으로 읽고 쓴다. 자기 폴더(`%APPDATA%\Axicultus\PraiseBooks`)의 책은 예배 목록과 같은 방법으로 한 번 옮긴다(같은 이름은 `<이름> (WPF)`, 원본은 `Migrated\`, 영수증). 저장 전 바깥 변경 검사와 모르는 필드 보존도 같다.
7. **WPF에서 직접 쓴 글**(선택 필드 `text`)을 Axicultuss가 그 행의 내용으로 보여 준다(파일이 없는 텍스트 행의 내용으로). 저장해도 남는다.

작업 폴더는 앱마다 따로 둔다(운영자 결정 2026-12-10). 이 PC에서 Axicultuss는 `C:\Axicultuss`, Axicultus는 `C:\Axicultus`를 쓴다. 두 앱이 목록과 찬양책을 함께 쓰는 것은 **두 앱이 같은 작업 폴더를 가리킬 때만**이다. 이 변경은 어느 앱의 작업 폴더도 바꾸지 않고, 작업 폴더를 옮기는 이전도 하지 않는다.

## 하지 않는 것
- .esw에 쓰기, .esw를 다시 가져오기.
- 작업 폴더 위치 바꾸기, 두 앱의 작업 폴더를 맞추는 이전.

## 영향
- 실제 데이터: 이 변경은 운영자 목록 파일을 옮긴다. 개발·테스트·하니스는 모두 격리 사본에서만 한다. 실제 파일은 형식을 보려고 읽기만 한다. 실제 이전은 운영자가 새 빌드를 설치할 때 일어난다.
- 코드: `Axicultus/Shell/WorshipListStore.cs`, `MainViewModel` 목록 저장·불러오기, `Axicultus.Core/ServiceListDocument.cs`(선택 필드를 더할 때), Axicultuss 목록 읽기·쓰기(보존 확인).
- a065 위에서 시작한다(a065의 .esw·JSON 불러오기 수정에 의존). a065 다음에 합친다.

## 조사 결과(1.1–1.4, 2026-12-10)

### 1.1 WPF 전용 필드
| 필드 | 다시 만들 수 있나 | 결정 |
|---|---|---|
| `Id`, `Kind` | 예. 공용 `ItemId`의 종류 코드(D/B/P/M/T/I/W)에서 | 저장 안 함. 곡 `D<번호>`, 성경 `B<참조>`, 파일 `<코드>1` + 경로를 `Title`에(FrmMain과 같다) |
| `SlideNumber` | 저장할 값 아님(큐에서는 늘 0, 송출 때만 씀) | 저장 안 함 |
| `Lyrics`(곡) | 예. DB에서(FrmMain도 열 때마다 DB에서 읽는다) | 저장 안 함. DB에 없는 곡은 FrmMain처럼 제목만 남는다 |
| `Lyrics`(성경) | 예. 참조에서(`ExpandSelectionBody`) | 저장 안 함 |
| `Lyrics`(.txt·.esi·Word 파일 항목) | 예. 파일에서(a065: 열 때 다시 읽음, Word는 처음 볼 때) | 저장 안 함. 파일이 없어지면 FrmMain처럼 제목만 |
| `Lyrics`(직접 쓴 공지·파일 없는 Word 글) | **아니오**. 파일이 없다 | 선택 필드 **`text`**. 항목은 `T1`(Word는 `W1`) + 제목 |
| `ContentPath` | 예. `Title`(경로)에서 | 저장 안 함(공용 `Title`이 경로) |
| `FormatData` | 공용 필드 | 그대로(`formatData`) |
| `UseIndividualFormatting` | false면 아니오(꺼 둔 서식) | FrmMain은 끈 항목의 서식을 비운다. 공용 `formatData`는 비우고, 꺼 둔 서식은 선택 필드 **`disabledFormatData`**에. Axicultuss가 다시 서식을 넣으면 그쪽이 이긴다 |
| `Sequence` | 예. DB에서. 지금도 WPF는 열 때 DB 값으로 덮는다 | 저장 안 함 |
| `SongLayout` | 예. 폴더·성경 판에서 | 저장 안 함 |
| `SourceFolderNo` | 예. DB에서 | 번호는 저장 안 함. 곡 행의 공용 `folder`에 폴더 **이름**을 쓴다(FrmMain처럼. 다른 PC 목록은 제목+폴더로 곡을 찾는다). 파일에 이미 있던 이름은 지킨다 |
| `Capo`, `Notations` | 예. DB에서 | 저장 안 함 |
| 세션 서식(`Format`) | 공용 `formatData`(머리) | WPF 세션 서식이 있으면 쓰고, 없으면 파일의 머리를 지킨다. 새 목록은 지금 설정으로 |
| 세션 메모(`SessionNotes\*.txt`) | 공용 `notes` | 이름 있는 목록의 메모는 파일의 `notes`. 예전 메모 파일은 지우지도 읽지도 않는다(이전 때 같은 이름 목록에 넣는다) |
| `systemId` | Axicultuss 등록 ID(HKCU\Software\Axicultuss\config\ID) | 파일에 있던 값을 지키고, 새 목록은 그 레지스트리 값. 이 값이 맞아야 Axicultuss가 곡을 번호로 찾는다 |

버전은 2 그대로 둔다. 선택 필드는 없으면 쓰지 않고, 옛 Axicultuss는 읽을 때 무시한다. 모르는 필드는 `ServiceListEntry.Extensions`로 그대로 지킨다.

### 1.2 Axicultuss 저장이 모르는 필드를 지키는가
아니었다(ListView에서 항목을 새로 만들어 썼다). 고침: 읽은 항목을 행의 `Tag`에 두고, 저장 때 같은 행(같은 ItemID, 파일 행은 같은 경로)이면 `with`로 나머지 필드를 지킨다. 끌어 옮기기(`Clone`)도 `Tag`를 지킨다.

### 1.3 Axicultuss의 "바깥에서 바뀐 파일" 검사
없었다(편집마다 그냥 덮어썼다). 두 앱 모두 더했다: 읽을 때·쓸 때 파일 바이트의 SHA-256을 기억하고, 저장 직전에 다르면 쓰지 않는다.
- Axicultus: 덮어쓰지 않고 이 목록을 `<이름> (WPF).json`으로 따로 저장한 뒤 그 목록으로 바꾸고 상태줄에 알린다(둘 다 남는다. 편집마다 저장이 막혀 다른 목록을 못 여는 일이 없다).
- Axicultuss: 예/아니요 창(예 = 덮어쓰기, 아니요 = 저장된 목록 다시 열기).

### 1.4 찬양책(.esp)
같은 문제가 있었다. WPF `PraiseBookStore`는 자기 폴더(`%APPDATA%\Axicultus\PraiseBooks`)에 자기 형식으로 쓰고, 공용 `Admin\PraiseBooks\Json`은 읽기만 했다(삭제·이름 바꾸기는 두 곳 모두 건드렸다). 운영자 결정으로 이번 변경에서 고쳤다(5.x).
- 공용 형식: 항목은 `D<곡 번호(ID)>`, 제목, 폴더(Axicultuss는 비워 쓴다), 서식 자리에 보이는 번호(`{"displayNumber": "12"}`). WPF 찬양집 항목(제목·번호·곡 ID)은 모두 여기에 들어가므로 선택 필드가 필요 없다.
- 머리(서식), 메모, systemId, 폴더 이름, 모르는 필드는 파일에 있던 값을 지킨다. 새 책의 systemId는 Axicultuss 등록 ID.
- 찾다가 고친 Axicultuss 버그: 찬양집을 읽을 때 DB에 없는 곡은 제목 끝에 "<Error - Item Not Found>"가 붙는데, 저장할 때 떼지 않아 저장할 때마다 하나씩 늘었다(이 PC의 `Admin\PraiseBooks\Json\주일예배.json`에 여섯 개). 이제 저장 때 끝의 것을 모두 뗀다.
- 이 PC에는 WPF 자기 찬양집 폴더가 없다(`%APPDATA%\Axicultus\PraiseBooks` 없음). 옮길 책이 없다.

### 리뷰(4.3) 뒤 고친 것
- Axicultuss: "아니요"로 다시 여는 일을 저장을 부른 동작이 끝난 뒤로 미뤘다(곡 추가 직후 행 번호가 바뀐 목록을 가리키던 문제). 저장 뒤에는 파일을 다시 읽지 않고 쓴 내용의 도장을 기억한다. Axicultuss에서 서식을 새로 넣으면 WPF가 꺼 둔 서식은 버린다.
- Axicultus: 휴지통·삭제가 실패하면 도장을 지키고, 병합으로 읽은 목록은 열린 목록으로 치지 않는다. 지우기·삭제·복원 앞의 저장이 사본으로 갔으면 그 동작을 멈춘다. 공용 폴더는 작업 폴더마다 한 번 정하고(Axicultuss가 시작 때 정하듯) 저장의 파일 작업은 UI 스레드 밖에서 한다.
- 그대로 둔 것: 행별 절 순서·DB에 없는 곡의 가사는 저장하지 않는다(절 순서는 a067 전에도 열 때 DB 값으로 덮였다. 가사는 FrmMain처럼 DB에서). 저장 확인 창이 떠 있는 동안의 Axicultuss 저장 실패 알림은 그대로 뜬다.

### 직접 쓴 글(7)
Axicultuss의 각 행은 읽은 항목을 `Tag`에 갖고 있다. 미리보기·송출·라이브 쇼가 목록의 행을 불러올 때 **그 행의 항목**의 `text`를 함께 넘기고(`SongSettings.ListEntryText`, 라이브 쇼는 `WorshipSongs[n].Text`), 파일이 없으면 그 글을 내용으로 쓴다(`gfFileHelpers.TypedText`). 항목 ID(`T` + 제목)로 찾지 않으므로 제목이 같은 직접 쓴 글이 둘이어도(예: "공지" 둘) 각 행이 자기 글을 보여 준다. 예배 목록으로 만드는 문서(`FrmGenerateDoc`)도 같은 규칙으로 그 행의 글을 찍는다(`DocumentItem.Text`, 파일이 있으면 파일). 저장 때는 읽은 항목의 `text`를 그대로 쓴다.
