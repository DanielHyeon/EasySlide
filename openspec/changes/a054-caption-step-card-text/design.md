# a054 설계: 단계 카드의 글

## 1. 현재 구조 (영향 근거)

- `Axicultus.Captions/CaptionConsole.Operator.cs`: 단계 목록을 만든다. 페이지 단계(476줄 근처)와 PPT 장 단계(501줄 근처)가 `FirstLine(text)`를 `CaptionStep.Text`로 넣는다. `FirstLine`은 비어 있지 않은 첫 줄(앞뒤 공백 제거).
- `Axicultus.Captions/CaptionConsoleViewModel.cs`: `CaptionStep(Slide, Row, Label, Name, Text, Thumbnail)`. `Spoken`은 `Name · Text`.
- `Axicultus.Captions/CaptionConsole.xaml`(283~308줄): 카드 `Border Width=140 Height=62`, 글 `TextBlock`은 `TextWrapping=Wrap`, `TextTrimming=CharacterEllipsis`, 풍선 도움말은 `Text`. 카드는 이미 여러 줄을 그릴 수 있다.
- 테스트: `CaptionConsoleTests.PickingAStepInTheStripMovesOnlyTheCaption`(1250줄, "일장"·"둘째 줄" 장의 첫 줄을 고정), `CaptionConsoleTabTests`(315줄), `CaptionHostTests`(197줄), `CaptionConsoleStepNumberTests`(61줄).

## 2. 결정

- `CaptionStep.Text` = 그 단계의 글에서 비어 있지 않은 줄을 앞뒤 공백 없이 빈칸 하나로 이은 것. 줄바꿈을 살리지 않는 이유: 카드의 폭을 다 써서 세 줄 안에 더 많은 글이 들어간다(네 줄짜리 쪽도 대부분 다 보인다).
- XAML은 바꾸지 않는다(이미 줄바꿈과 말줄임표). 카드에서 글이 넘칠 때 마지막 줄이 말줄임표로 끝나는지는 테스트나 하네스 그림으로 확인하고, 그렇지 않으면 가장 작은 방법으로 맞춘다.
- 풍선 도움말과 `Spoken`은 `Text`를 그대로 쓴다(따로 첫 줄을 두지 않는다). 스펙의 "첫 줄" 문구를 "글"로 바꾼다.
- 악보 줄 단계(그림, `Text`가 빈 문자열)는 그대로다.

## 3. 사람이 확인할 것

- 실제 앱에서 사도신경과 긴 성경 구절의 카드가 읽기 좋은지.

## 4. 구현 뒤 기록

브랜치 `fix/a054-caption-step-card-text`(f03823a에서). 커밋하지 않음.

**바꾼 것**
- `Axicultus.Captions/CaptionConsole.Operator.cs:506-507`: `FirstLine`을 `StepText`로 바꿨다. 줄마다 앞뒤 공백을 지우고 빈 줄을 빼고 빈칸 하나로 잇는다(`\r\n`도 `Trim`으로 정리). 쓰는 곳은 페이지 단계(476줄)와 PPT 장 단계(501줄) 둘뿐(`FirstLine`을 다른 곳에서 쓰지 않음을 grep으로 확인). 악보 줄 단계(500줄, `Text` = "")는 그대로.
- 주석만: `CaptionConsoleViewModel.cs:15`(`Spoken` 설명), `CaptionConsole.xaml:237`의 "first line" → "text". XAML의 카드(크기, 번호, 테두리, `TextWrapping`·`TextTrimming`)는 바꾸지 않았다.
- 테스트: 새 `Axicultus.Tests/Shell/CaptionConsoleStepCardTextTests.cs`(`APageStepsCardShowsAllTheLinesOfThePage`: 앞뒤 공백·빈 줄·`\r\n`이 섞인 네 줄짜리 사도신경 쪽 → `Text`와 `Spoken`, 풍선 도움말이 이은 글, 카드는 140×62 그대로, 글이 한 줄보다 높게 그려짐). 고친 테스트: `CaptionConsoleTests.cs:1250`(PPT 장 "일장"+"둘째 줄" → "일장 둘째 줄"), `CaptionConsoleRoundThreeTests.cs:217`(`TheStripsStepsHaveNames`, 화면 읽기 이름 "1장 · 일장 둘째 줄"). `CaptionConsoleTabTests:315`, `CaptionHostTests:197`, `CaptionConsoleStepNumberTests:61`은 한 줄짜리 쪽이라 고칠 필요가 없었다.
- 하네스: `tools/AxicultussHarness/CaptionTabPhase.cs:371-373`에 확인 한 줄(각 단계의 글 = 그 쪽의 줄을 이은 글, 그리고 여러 줄인 쪽이 있음).

**먼저 실패한 테스트(옛 코드)**: `APageStepsCardShowsAllTheLinesOfThePage`(실제 "나는 그의"), `PickingAStepInTheStripMovesOnlyTheCaption`(실제 "일장"). `TheStripsStepsHaveNames`는 전체 실행에서 잡혀 새 동작으로 고쳤다.

**말줄임표**: 임시 테스트로 카드를 그림으로 그려 봤다(지운 테스트). 긴 글은 카드의 마지막으로 보이는 줄이 "…"로 끝난다. WPF TextBlock이 높이에 맞춰 마지막 줄을 잘라 주므로 XAML 수정이 필요 없었다.

**숫자**
- 빌드 `--no-incremental`: Debug·Release 모두 오류 0, 경고 1805(기준과 같음).
- `dotnet test Axicultus.sln -c Debug`: Analyzers.Tests 20, Axicultuss.Tests 598 통과/2 건너뜀, Axicultus.Tests 4209 통과/22 건너뜀(기준 4208 + 새 테스트 1).
- 첫 전체 실행에서 `ACheckBoxChosenWithTabKeepsItsSpace`가 실패했다. 이 변경을 되돌린 코드에서도 같게 실패했고(키보드 포커스가 테스트 창에 오지 않음), 마지막 전체 실행에서는 통과했다. 같은 시각 WinForms 하네스(`a054-captiontab`)의 ATEM 설정 "취소 뒤 키보드가 예배 순서에" 확인도 포커스가 빈 채로 FAIL이었고, 다시 돌린 `a054b-captiontab`에서는 PASS. 이 변경과 무관한 환경(전면 창) 문제로 본다.
- `openspec validate --all`: 65 통과.
- 하네스 `captiontab`: WinForms `a054b-captiontab` driver exit=0, FAIL 0, 실제 폴더·레지스트리 모두 unchanged, a054 확인 PASS(사도신경 10쪽). WPF `a054-captiontab` exit=0, FAIL 0, PASS 30, unchanged, POWERPNT before=0 after=0.

**그림**
- `%LOCALAPPDATA%\AxicultussHarness\logs\a054-captiontab-steps-wpf.png`: 사도신경 카드 1/10~9/10이 세 줄씩 보이고("나는 그의 유일하신 아들, 우리 주 예수 그리스도를 믿습니…"), 넘치는 카드(3/10, 7/10)는 말줄임표로 끝나며 노란 번호와 겹치지 않는다. 카드 크기는 그대로.
- `a054-captiontab-ppt.png`: PPT 악보 줄 단계(1-1, 1-2 …)는 예전과 같다.
- WPF `%LOCALAPPDATA%\AxicultusHarness\logs\captiontab-following.png`(이름에 실행 이름이 붙지 않음): 긴 성경 구절 쪽 1/2가 세 줄과 말줄임표로 보인다.

**확인하지 않은 것**
- WPF 앱의 `captiontab`은 사도신경을 띄우지 않는다. 그 앱에서 여러 줄짜리 쪽의 카드는 테스트(같은 라이브러리)로만 확인했다.
- 글이 아주 긴 항목에서 목록을 만드는 시간은 재지 않았다(느려진 것은 보이지 않았다).
- 실제 예배에서 읽기 좋은지(§3)는 사람이 볼 일.

**리뷰 수정** (적대적 리뷰와 `/code-review`의 지적, 위의 기록 중 바뀐 것은 여기가 맞다)
1. 카드 글이 한국어 낱말 안에서 줄을 바꿨다(그림 `a054b-captiontab-steps-wpf.png`의 "아버/지", "창/조주를", "(사도신/경)"). `CaptionConsole.xaml:12`에 자막과 같은 `CaptionWordWrapping` 변환기(`LyricWordBreaks.ForDisplay`)를 두고 카드 글(`:302`)에 썼다. `CaptionStep.Text`와 `Spoken`은 그대로(낱말 이음표 없음, 테스트로 확인).
2. 풍선 도움말이 한 줄로 화면 밖까지 길어졌다. 이제 `ToolTip` 안의 `TextBlock`(줄바꿈, `MaxWidth=400`, 같은 변환기)이다(`:287-291`). 빈 글이면 `DataTemplate` 트리거가 도움말을 없앤다(`:307-311`; 카드 `Border`에 `x:Name="Card"`). 도움말을 `<ToolTip>`으로 감싼 것은 테스트에서 열어 실제 글과 크기를 보기 위해서다(닫힌 도움말에는 바인딩이 아직 풀리지 않는다).
3. `StepText`(`CaptionConsole.Operator.cs:506-507`)는 이제 모든 공백 덩어리(줄바꿈, 탭, 여러 칸, `\v`, U+2028 등)를 빈칸 하나로 바꾼다: `string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))`. 이전 경우(줄 앞뒤 공백, 빈 줄, `\r\n`)는 결과가 같다.
4. 말줄임표를 늘 확인하는 테스트를 두었다: 긴 쪽의 카드는 140×62 그대로, 글 블록은 `Wrap`+`CharacterEllipsis`, 높이는 카드 안, 그리고 `VisualTreeHelper.GetDrawing`으로 글 블록이 실제로 그린 글리프의 글자가 "…"로 끝나고 마지막 낱말("나누사")은 그리지 않았음을 본다(공개 API). WPF 내부의 줄 결과(`GetLineResults`의 `_cchEllipses`)는 말줄임표가 그려질 때도 0이라 쓰지 않았다.
5. 하네스(`tools/AxicultussHarness/CaptionTabPhase.cs:371-373`): 기대하는 글을 제품과 다른 방법(`Regex.Replace(text, @"\s+", " ").Trim()`)으로 만들고, "여러 줄인 쪽이 있다"는 실패 조건이 아니라 NOTE 줄이 되었다(이번 목록: 10쪽 중 10쪽).
6. §5에 두 줄 추가(화면 읽기 프로그램이 쪽 전체를 읽음, 두 영역 쪽의 둘째 언어는 대개 말줄임표 뒤).

테스트(`Axicultus.Tests/Shell/CaptionConsoleStepCardTextTests.cs`):
- `APageStepsCardShowsAllTheLinesOfThePage`(:25): 탭·여러 칸·`\v`·U+2028이 섞인 쪽 → 고치기 전 실패("나는 \t 그의 유일하신   아들,\v우리 주 예수 …"). 카드 글이 변환된 글인지도 본다.
- `ACardsTextBreaksItsLinesBetweenWords`(:45, 새): 글자 위치(`GetCharacterRect`)로 줄이 시작하는 곳을 찾아 바로 앞이 공백인지 본다 → 고치기 전 실패(9곳 중 7곳이 낱말 안, 예 "혼돈|하고").
- `ALongPagesCardEndsInAnEllipsisAndItsTipWraps`(:58, 새): 말줄임표 부분은 고치기 전에도 통과(말줄임표는 원래 동작), 도움말 부분은 고치기 전 실패(도움말이 문자열).
- `CaptionConsoleStepNumberTests.cs:61`: 카드 글을 변환된 글로 찾도록 고침(고치기 전 XAML 변경 뒤 실패할 것을 미리 고침, 먼저 실패 확인).

숫자(리뷰 수정 뒤): 빌드 Debug·Release `--no-incremental` 오류 0, 경고 1805. 테스트 Analyzers 20, Axicultuss.Tests 598/2 건너뜀, Axicultus.Tests 4211 통과/22 건너뜀(새 테스트 2개). openspec 65 통과. 하네스 WinForms `a054c-captiontab` driver exit=0, FAIL 0, a054 PASS와 NOTE "10 of 10", 모두 unchanged(실행 뒤 남은 PowerPoint는 스스로 끝날 때까지 기다림). WPF `a054c-captiontab` exit=0, PASS 30, FAIL 0, unchanged, POWERPNT before=0 after=0.

그림: `%LOCALAPPDATA%\AxicultussHarness\logs\a054c-captiontab-steps-wpf.png` — 낱말 안에서 줄이 바뀌는 곳이 없다("아버지 하나님,", "(사도신경)", "창조주를…"), 긴 카드(2·3·4·5·7/10)는 말줄임표로 끝나고 노란 번호와 겹치지 않는다. WPF `%LOCALAPPDATA%\AxicultusHarness\logs\captiontab-following.png` — 1/2 카드 "교회가 평안하여 / 든든히 서 가고 / 주를 경외함과 성…"(전에는 "든/든히").

확인하지 않은 것: 실제 마우스를 올려 도움말이 뜨는 모습(테스트에서 `IsOpen`으로 열어 확인했을 뿐). PPT 그림(`a054c-captiontab-ppt.png`)은 이번에는 보지 않았다(악보 줄 카드는 글이 없어 바뀐 XAML의 영향은 도움말이 없는 것뿐).

### 총괄 검증 (2026-11-29, 총괄이 직접)

- 리뷰: 적대적 리뷰(구현자와 다른 에이전트)와 `/code-review`의 지적을 모두 고쳤다(위 "리뷰 수정"). 가장 큰 것은 카드의 글이 단어 안에서 줄바꿈되던 것으로, 총괄이 하네스 그림(`a054b-captiontab-steps-wpf.png`의 "아버/지", "창/조주를")에서 확인한 뒤 고치게 했다. 고치지 않은 것: `tools/Installer`에 대한 지적(중단된 별개 작업).
- 코드를 읽음: `CaptionConsole.Operator.cs`의 `StepText`와 쓰는 두 곳, `CaptionConsole.xaml`의 카드(글과 풍선 도움말의 단어 줄바꿈 변환, 빈 글이면 도움말 없음), 하네스의 확인 줄. 카드 크기·번호·테두리·동작은 그대로다.
- 빌드: Debug·Release `--no-incremental` 오류 0, 경고 1805(늘지 않음).
- 테스트: `dotnet test Axicultus.sln -c Debug` Analyzers.Tests 20, Axicultuss.Tests 598 통과/2 건너뜀, Axicultus.Tests 4211 통과/22 건너뜀, 실패 0. openspec validate 65개 통과.
- 하네스(격리 사본): Axicultuss `captiontab`(`a054v-captiontab`) 종료 0, PASS 65 / FAIL 0, a054 확인 PASS(사도신경 10쪽 모두 여러 줄); Axicultus `captiontab`(`a054v-captiontab`) 종료 0, PASS 30 / FAIL 0. 두 번 모두 실제 폴더와 레지스트리 unchanged, 가드 거절 없음.
- 그림을 봄: `a054v-captiontab-steps-wpf.png`에서 사도신경 카드가 단어 사이에서만 줄바꿈되고("나는 전능하신 / 아버지 하나님, / 천지의 창조주를…"), 넘치는 카드는 말줄임표로 끝나며, 노란 번호와 겹치지 않는다. `a054v-captiontab-ppt.png`에서 PPT 악보 줄 카드는 예전과 같다.
- 확인하지 못한 것: 실제 마우스를 올려 뜨는 풍선 도움말(테스트가 열어서 확인), 어두운 테마의 카드, 실제 예배에서 읽기 좋은지(§3).

## 5. 위험과 대응

- `Text`가 같다는 것으로 단계를 비교하는 곳(`steps.SequenceEqual`)이 있다 → 값이 길어질 뿐 비교 방식은 그대로다.
- 아주 긴 글(성경 한 쪽)을 모든 카드에 넣으면 목록을 만드는 비용이 늘 수 있다 → 글은 이미 메모리에 있고 카드는 화면에 보이는 만큼만 그려진다. 느려지는 것이 보이면 기록한다.
- 화면 읽기 프로그램은 이제 단계마다 그 쪽의 글 전체를 읽는다 → 스펙이 그렇게 요구한다(받아들임).
- 두 영역짜리 쪽(가사와 번역)은 한 문단으로 이어지므로 둘째 언어는 대개 카드의 말줄임표 뒤로 간다 → 카드는 어느 쪽인지 알아보는 용도이고 풍선 도움말에 전체가 보인다(받아들임).
