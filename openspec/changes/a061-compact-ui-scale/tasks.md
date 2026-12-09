# 작업

브랜치 `feat/a061-compact-ui-scale`. a059·a060 병합 뒤 main에서 시작. 리뷰 있음. 운영자 사진 승인 있음.

## 0. 사진 기준

- [x] 0.1 하니스에 `gallery` 단계를 더한다: Axicultuss의 모든 폼(본창, 설정, 편집, 찾기, 알림, 내보내기, 문서 만들기, 정보 화면, 사용 기록, 미디어 제어, 폴더 등)과 Axicultus의 모든 창(본창, 설정, 출력 서식, 자막, ATEM, 성경, 찬송가 색인, 예배 메모, 가져오기/내보내기, 미리보기 등)을 열어 PNG로 저장하고 닫는다. 격리 사본만 쓴다. 열 수 없는 창은 목록에 이유와 함께 적는다
- [x] 0.2 지금 main으로 `gallery`를 돌려 "전" 사진을 남긴다

## 1. 테스트 먼저

- [x] 1.1 WPF 토큰 테스트: `Type.Body.FontSize`=11, `Type.Title1.FontSize`=14, `Spacing.ButtonHeight.Md`=26 등 기준표 값을 검사(`ThemeServiceTests` 옆). 배율 1.2/1.4에서 곱해지는지도
- [x] 1.2 WPF: XAML에 숫자로 적힌 `FontSize`가 없는지 검사하는 테스트(또는 기존 간격 분석기 확장). 예외 목록은 송출 화면 XAML만
- [x] 1.3 WinForms: 기본 글꼴이 Segoe UI 8.25pt인지, 도구 막대 `ImageScalingSize`가 20인지 검사

## 2. WPF

- [x] 2.1 `Typography.xaml`, `Spacing.xaml` 값 변경, `Font.Primary` Segoe UI 우선
- [x] 2.2 `Es*` 컨트롤의 고정 높이·여백을 토큰으로
- [x] 2.3 창마다 따로 적은 글꼴 크기·높이를 토큰으로(검색: `FontSize="1`, `MinHeight="40"`, `Height="40"`, `Padding="24`)

## 3. WinForms

- [x] 3.1 `Program.cs`에 `Application.SetDefaultFont`
- [x] 3.2 Designer의 중복 글꼴 지정 정리, 제목·머리글만 남김
- [x] 3.3 도구 막대 아이콘 20, 버튼 높이 26/28, 빈 공간 정리 (버튼은 글꼴 배율로 약 27 DIP가 된다. 사진으로 확인)
- [x] 3.4 이미 있던 잘림: 옵션 › 모니터 탭의 "사용자 지정:" 라디오 글자가 "위쪽:" 라벨에 가려 "사용자 ㅈ"로 보인다(하니스 사진 `a060-options-tabPageMonitors.png`). a060으로 비게 된 그 탭 아래쪽 공간도 정리

## 4. 확인

- [x] 4.1 두 앱 Debug/Release 빌드, 두 테스트 프로젝트 통과
- [x] 4.2 하니스 전체 통과, 실데이터 변경 없음
- [x] 4.3 `gallery` "후" 사진. 전/후를 한 페이지에 나란히 놓은 비교 파일을 만든다. 잘림·겹침·라벨 줄바꿈을 직접 훑어 고친다. WPF-UI 스크롤 막대가 내용 위에 그려지던 팝업(자막 설정, 곡 편집, 찬송가 색인, 곡 찾기, 라이브러리 폴더 목록)은 `Thickness.ScrollGutter` 여백으로 막대 자리를 둔다. 두 번째 손질: App.xaml의 그리드·목록 행·체크 상자·라디오 스타일은 WPF UI의 이름 붙은 기본 스타일(`DefaultCheckBoxStyle` 등)에 기댄다. 형식 키로 기대면(`{StaticResource {x:Type X}}`) 컴파일된 App.xaml에서 자기 자신을 찾아 아무것에도 기대지 않게 되어, 그리드가 고전 모양이 되고 고른 라디오에 강조 고리가 없었다
- [x] 4.4 비교 파일을 운영자에게 보여 승인받는다(매니저가 진행) — 운영자 승인 2026-12-10

## 5. 리뷰

- [x] 5.1 리뷰 돌리고 지적 처리
