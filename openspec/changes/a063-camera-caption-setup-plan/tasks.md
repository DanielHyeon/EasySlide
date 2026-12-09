# 작업

브랜치 `docs/a063-camera-caption-setup-plan`. 문서 변경이라 리뷰 단계 없음.

## 1. 문서

- [x] 1.1 원래 대화를 `docs/NDI 카메라 자막 합성 - 원본 대화.md`로 옮긴다. 마지막 줄의 base64 그림은 `(그림 생략)`으로 바꾼다
- [x] 1.2 `docs/NDI 카메라 자막 합성.md`를 제안서의 목차대로 다시 쓴다. 근거는 코드와 스펙에서 가져온다: `Axicultus.Captions/CaptionKeyScreen.cs`, `CaptionSession.cs`(키 화면 설정), `Axicultuss/Forms/FrmMain.Captions.cs`, `Axicultus/MainWindow.KeyScreen.cs`, `openspec/specs/live-camera-captions/spec.md`(키 화면 요구사항), 보관된 a052/a053의 design.md 점검표
- [x] 1.3 모든 설정 이름·메뉴 이름은 앱의 실제 한국어 화면 문구와 같게 쓴다(resx에서 확인)
- [x] 1.4 신호 경로는 텍스트 그림(코드 블록)으로 그린다

## 2. 확인

- [x] 2.1 문서 속 파일 경로와 설정 이름이 저장소에 실제로 있는지 확인
- [x] 2.2 두 문서 모두 커밋(원본 대화 파일 포함)
