# 두 앱의 글자·컨트롤 크기를 하나의 촘촘한 기준으로 맞춘다

## Why

운영자(2026-12-09): Axicultus(WPF)의 버튼·컴포넌트·글꼴이 전반적으로 크다. Axicultuss(WinForms)와 그 새 UI도 크다. 본창만이 아니라 모든 창에서 두 앱을 통일해 달라.

점검 결과:

- WPF: `EsButton`/`EsTextBox`/`EsComboBox` 높이 40(`Spacing.ButtonHeight.Md`), 큰 여백 24(`Thickness.Xl`), 제목 24(`Type.Title1`). 설정 창·출력 서식 창은 14, 자막·ATEM 설정은 16을 따로 쓴다. 125% 배율의 WinForms 픽셀 값을 DIP로 옮겨 적은 자리가 있어 한 번 더 커졌다. 글꼴은 Pretendard.
- WinForms: 기본 Segoe UI 9pt(12 DIP). 도구 막대 아이콘 24(`ImageScalingSize`, 66곳), 버튼 높이 33~39. 모든 폼이 `AutoScaleMode.Font`라 `Program.cs`에서 기본 글꼴 하나로 전체 배율을 바꿀 수 있다.
- 운영 상황: 마우스로 쓰는 데스크톱 콘솔, 두 모니터, 시간 압박. 터치 기준 44px은 필요 없고, 클릭 대상 24px 이상(WCAG 2.5.8)이면 충분하다. 글자는 줄이되 대비와 포커스 표시는 그대로 둔다.

## What Changes

공통 기준(DIP, 100% 배율 기준; Windows 배율은 그 위에 곱해진다):

| 항목 | 값 |
|---|---|
| 글꼴 | Segoe UI(한글은 Malgun Gothic 대체), 두 앱 같음 |
| 본문 | 11 |
| 보조 글자 | 10 |
| 묶음 머리글 | 12 semibold |
| 대화 상자 제목 | 14 semibold |
| 입력·버튼 높이 | 26 (주 버튼 28) |
| 목록 행 | 22 |
| 도구 막대 아이콘 | 20 |
| 메뉴·목록 아이콘 | 16 |
| 대화 상자 바깥 여백 | 12, 컨트롤 사이 8 |

- **WPF**: `Typography.xaml`, `Spacing.xaml`의 기본값을 위 기준으로 바꾼다(제목 단계 14/13/12, 버튼 높이 Sm 24/Md 26/Lg 28, `TargetMin`은 24, `Thickness.Xl`은 16, 입력 안쪽 여백 8,4). `Font.Primary`를 Segoe UI 우선으로 바꾼다. `Es*` 컨트롤의 고정 `MinHeight`를 토큰으로 바꾼다. 창마다 따로 적은 `FontSize="14"`/`"16"`/고정 높이를 토큰으로 바꾼다(설정, 출력 서식, 자막, ATEM, 성경, 찬송가 색인, 예배 메모, LiveBar, 본창 등). 시니어 배율(`ScaleFactor` 1.0/1.2/1.4)은 그대로 둔다. 큰 글자가 필요한 운영자는 그 설정으로 키운다.
- **WinForms**: `Program.cs`에서 `Application.SetDefaultFont(new Font("Segoe UI", 8.25f))`(11 DIP). 폼·컨트롤 Designer에 따로 적힌 글꼴 중 기본과 같은 것은 지우고, 머리글·제목만 기준 크기로 남긴다. 도구 막대 `ImageScalingSize` 24→20, 버튼 높이를 기준으로 맞춘다. 남는 빈 공간은 Designer의 배치로 메운다.
- **확인 수단**: 하니스에 "창 모음 촬영" 단계를 더해 두 앱의 모든 창을 같은 크기로 찍는다. 바꾸기 전과 후의 사진을 나란히 두고 운영자 승인을 받는다(승인 전 병합 금지).

## Non-goals

- 회중 화면·키 화면·가사 등 송출 글자 크기는 바꾸지 않는다(운영자 설정 값).
- 색, 테마, 아이콘 모양은 바꾸지 않는다. Pretendard 글꼴 파일은 설치본에서 빼지 않는다(나중 결정).
- 창 배치를 다시 설계하지 않는다(본창 개편은 a062).

## 영향

- 라이브 송출·Office interop·DB: 영향 없음. 화면 배치: 모든 대화 상자 크기가 줄어든다. 잘림, 겹침, 줄바꿈된 라벨이 위험 요소이므로 사진 비교가 관문이다.
- 의존: a059(가져오기 창 삭제), a060(가사 모니터 삭제) 병합 뒤에 시작한다. 지워질 창을 손보지 않기 위해서다.
