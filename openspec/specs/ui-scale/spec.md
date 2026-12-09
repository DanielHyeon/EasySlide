# ui-scale Specification

## Purpose

Axicultus(WPF)와 Axicultuss(WinForms)의 운영자 창이 같은 촘촘한 글자·컨트롤 크기 기준을 쓰도록 정한다. 송출 화면의 글자 크기는 이 기준 밖이다.

## Requirements

### Requirement: 두 앱은 같은 촘촘한 글자·컨트롤 기준을 쓴다

Axicultus와 Axicultuss의 운영자 창은 SHALL 같은 기준을 쓴다: 글꼴 Segoe UI, 본문 11 DIP, 보조 10, 머리글 12, 대화 상자 제목 14, 입력·버튼 높이 26(주 버튼 28), 도구 막대 아이콘 20. 송출 화면의 글자 크기는 이 기준을 따르지 않는다. Axicultus의 시니어 배율은 이 기준에 곱해진다.

#### Scenario: 기본 배율에서 설정 창을 연다

- **GIVEN** 시니어 배율이 1.0이다
- **WHEN** 운영자가 Axicultus 설정 창과 Axicultuss 설정 창을 연다
- **THEN** 두 창의 본문 글자는 11 DIP, 버튼 높이는 26 DIP이며 잘리거나 겹친 라벨이 없다

#### Scenario: 시니어 배율 1.4

- **GIVEN** Axicultus의 시니어 배율이 1.4다
- **WHEN** 운영자가 아무 창이나 연다
- **THEN** 글자와 컨트롤이 기준의 1.4배로 커진다
