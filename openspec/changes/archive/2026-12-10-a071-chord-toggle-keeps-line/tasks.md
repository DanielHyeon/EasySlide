# a071 tasks

- [x] 1 코드 표시가 바뀌어 송출 중인 곡의 장이 다시 나뉘는 길을 모두 찾아 이 파일에 적는다.
  - 결과: 세 길이다.
    1. 송출 화면의 N 키: `FrmLaunchShow.Keys.cs` `ToggleShowNotations`(`Gf.Show.NotationsToggled`). 전에는 `ShowSong(Gf.LiveItem, 1, None)`으로 1장으로 갔다. 듀얼 모니터 쇼에서는 송출 창의 키가 쇼 끝내기(Esc 등)만 받으므로, 이 키는 단일 모니터(모달) 쇼에서 쓰인다.
    2. 본창 항목 설정 패널의 코드 단추: `FrmMain.Events.cs` `Ind_Items_MouseUp`의 `Ind_Notations` → `UpdateFormatData(StartAtFirstSlide: true)`. 전에는 미리보기가 첫 장으로 갔고(`ShowSong(..., 0)`), 송출 칸과 송출 화면은 `ApplyPreviewChangesToLive`에서 장 번호만 지켜(`KeepSlideInRange`) 다른 줄이 보였다.
    3. 본창 목록 서식(기본 서식) 패널의 코드 단추: `FrmMain.Formats.cs` `Def_Items_MouseUp`의 `Def_Notations` → `ApplyDefaultData(StartAtFirstSlide: true)`. 전에는 미리보기, 송출 칸, 송출 화면(`Remote_SongChanged`)이 모두 1장으로 갔다(송출 칸 항목이 목록 서식을 쓸 때).
  - 넣지 않은 것: 메뉴 "미리보기에 코드 표시"·옵션 창 `cbPreviewShowNotations`(`OperatorScreen.PreviewShowNotations`, 운영자용 가사 글 미리보기만 바뀌고 장은 다시 나뉘지 않음), `Def_ToZero`(카포 0, 코드 줄 자리는 그대로라 장 수가 바뀌지 않음. 지금처럼 1장으로 감), 서식 일괄 적용(`DefApplyDefaultsBtn`)·서식 템플릿 불러오기(서식 전체를 바꾸는 일), 문서·HTML 만들기의 `PraiseBookFormat.ShowNotations`(송출과 무관).
- [x] 2 바꾸기 전 첫 줄이 든 장을 고르는 함수를 만든다. 찾지 못하면 장 번호를 새 장 수 안으로 맞춘다. 단위 테스트(코드 있는 곡, 2절 곡, 제목 장, 마지막 장)를 넣는다.
  - 결과: `gfSlides.cs` `SlideAtSameLine`(바꾸기 전 장의 첫 행이 같은 순서 자리(몇 번째 반복인지)로 든 새 장. 없으면 장 번호를 1..새 장 수로)과 `FormatKeepingShownLine`(장을 다시 나누고 그 장으로. PowerPoint·미디어 항목은 장 번호 그대로).
  - 테스트: `LiveSlideRangeTests`에 표로 만든 장 나눔 19건(코드 켜기 6, 끄기 7, 두 번째 영역만 있는 장 1, 제목 장(줄 없음)·마지막 장·범위 밖 5. 후렴을 두 번 부르는 곡에서 두 번째 후렴이 두 번째 후렴으로 가는지 포함), `LyricsProcessingTests.ChordSwitch_CutsTheSlidesAgain_AndKeepsTheLineShownFirst`(코드가 있는 곡을 실제 `FormatDisplayLyrics`로 나눠 3장에서 코드를 켜면 장 수가 늘고 같은 줄이 든 장으로, 마지막 장에서 끄면 마지막 장으로).
- [x] 3 찾은 모든 길이 그 함수를 쓰게 한다. 미리보기에 같은 곡이 있으면 미리보기도 같게 한다.
  - 결과: N 키는 `FormatKeepingShownLine` 뒤 `ShowSlide`(전환 None). 쓰지 않게 된 송출 창의 `ShowSong`은 지웠다.
  - 두 코드 단추는 `StartAtFirstSlide: false`로 바꾸고, 그 길(서식 변경 중 첫 장으로 가지 않는 것)에서 미리보기(`UpdateFormatData`, `RefreshDefaultPreview`)와 송출 칸(`ApplyPreviewChangesToLive`, `RefreshDefaultOutput`)이 각자 처음 보이던 줄을 지킨다. 송출 화면은 송출 칸의 장으로 다시 읽으므로(`Remote_SongChanged`), `RefreshDefaultOutput`은 쇼에 알리기 전에 송출 칸의 장을 다시 나눈다.
  - 같은 길을 쓰는 다른 서식 변경(글꼴 크기 등)도 장 번호 대신 줄을 지킨다. 장 나눔이 그대로면 결과는 전과 같다.
  - 고친 것: `RefreshDefaultOutput`의 같은 두 가지(if/else 두 쪽이 똑같음)를 하나로 합쳤다. 미리보기는 전에는 장 수가 줄어도 장 번호를 맞추지 않았다(`UpdateFormatData`, `RefreshDefaultPreview`). 이제 새 장 수 안으로 맞는다.
- [x] 4 하네스(Axicultuss): 코드가 있는 곡을 3장째 송출 중에 코드 표시를 켜고 끈다. 송출 화면에 같은 첫 줄이 남아 있는지 확인한다. 실제 데이터는 그대로여야 한다.
  - 단계 `chordswitch`(`tools\AxicultussHarness\ChordSwitchPhase.cs`)를 더했다.
  - 실행(2026-12-10, `-Phases chordswitch -Name a071-chordswitch`): 종료 코드 0, 확인 11개 모두 PASS. 곡 `우리주의성령이`(코드 있음, 32장)를 3장째 송출 중에 N 키 토글과 `Def_Notations`를 각각 켜고 끔: 송출 화면·송출 칸은 3장 "우리 주의 성령이 내게 임하여"에, 미리보기는 2장 "주를 찬양합니다"에 머묾(전 코드면 1장으로 감). 실제 데이터 비교 모두 `unchanged`. `LEFTOVER POWERPNT`(실행이 띄운 숨은 PowerPoint)가 한 번 보였으나 곧 스스로 끝남. `[FIRSTCHANCE]` 1줄은 쇼를 끌 때 NetOffice `TryLoadAssembly`의 NullReferenceException(이 변경과 무관, 이전부터 있음).
  - 한계: 이 사본의 설정(글 넘침 켬)에서 이 곡은 한 장에 한 줄이라 코드를 켜도 장 수가 32 그대로였다. 그래서 단계를 고쳤다: 사본의 곡(코드 있는 곡 먼저, 120곡까지)을 코드를 켜고 끈 두 가지로 나눠 보고, 장 수가 다르고 둘 다 4장 이상인 첫 곡을 고른다. 바꿀 때마다 장 수가 바뀌었는지(N 키는 송출 화면, 서식 단추는 송출 화면·송출 칸·미리보기)도 확인한다.
  - 두 번째 실행(`a071-chordswitch2`): 곡 `주임재안에서`(코드 있음) 5장 -> 8장 -> 5장. N 키와 `Def_Notations` 모두 송출 화면·송출 칸이 3/5장 "주 임재 안에서" -> 5/8장 "주 임재 안에서" -> 3/5장으로 줄을 지킴. 실제 데이터 모두 `unchanged`. FAIL 1: `Def_Notations`로 코드를 켰을 때 미리보기가 2/5장 "다 주님 앞에"에서 2/8장 "나의 생명까지"로, 줄이 아니라 장 번호를 지켰다.
  - 그 원인(고침): `ApplyDefaultData`가 `RefreshDefaultPreview`보다 먼저 `NoIndividualFormat`을 부르고, 그것이 미리보기의 장을 이미 다시 나눈다(`RefreshSlidesFonts`). 그래서 줄을 찾을 때는 바꾸기 전 장 나눔이 없었다. 이제 `ApplyDefaultData`가 그 전에 미리보기의 장 나눔을 받아 두고 그 뒤에 `Gf.KeepShownLine`으로 줄을 지킨다.
  - 세 번째 실행(`a071-chordswitch3`, 고친 뒤): 종료 코드 0, 확인 17개 모두 PASS. 같은 곡 5장 -> 8장 -> 5장, N 키와 `Def_Notations` 모두 송출 화면·송출 칸이 "주 임재 안에서"(3/5 -> 5/8 -> 3/5), 미리보기가 "다 주님 앞에"(2/5 -> 3/8 -> 2/5)에 머묾. 실제 데이터 23개 항목 모두 `unchanged`. 실행이 띄운 숨은 PowerPoint는 곧 스스로 끝남. `[FIRSTCHANCE]`는 앞과 같은 NetOffice 줄.
- [x] 5 Debug와 Release 빌드, 두 테스트 프로젝트 전체를 통과한다.
  - 결과: `Axicultus.sln` Debug·Release 빌드 오류 0. Axicultuss.Tests 739 통과, 2 건너뜀(Debug, Release 같음). Axicultus.Tests 4493 통과, 22 건너뜀(Debug, Release 같음). 하네스 드라이버(`Harness.csproj`)도 빌드된다.
