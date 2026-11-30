# 악보 그림 속 가사를 PP-OCRv4로 읽고, 띄어쓰기는 곡 DB와 Kiwi로

## Why

악보 그림 속 가사는 Windows 내장 OCR이 읽는다. 2026-11-30에 사용자의 요청으로 korean_PP-OCRv4_rec와 비교했더니(새찬송가 42곡 370장, 복음성가 67곡 577장) PP-OCRv4가 훨씬 정확했다: 읽은 음절 중 맞은 비율 98% 대 91%. 다만 PP-OCRv4는 띄어쓰기를 읽지 않는다. 사용자가 고른 구성: (1) PP-OCRv4를 ONNX Runtime으로, (2) 곡 DB에서 곡을 찾으면 DB 가사의 띄어쓰기, (3) DB에 없는 곡은 Kiwi.

## What Changes

- OCR 도우미(`ocr\Axicultus.Ocr.exe`)에 PP-OCRv4를 넣는다: PP-OCRv4 글자 위치 모델과 한국어 읽기 모델(ONNX, 도우미와 함께 배포, 27MB)을 ONNX Runtime으로 실행한다. 도우미는 앱과 다른 프로세스라, 자동 넘김(a056)이 앱 안에서 쓰는 ONNX Runtime과 섞이지 않는다.
- PP-OCR이 읽은 줄은 띄어쓰기가 없다. 곡 DB에서 그 PPT의 곡을 찾으면 곡 가사의 띄어쓰기를 그 줄에 옮기고(그 뒤 한 음절 오독 교정은 지금과 같다), 곡이 없거나 곡의 어느 부분과도 닮지 않은 줄은 Kiwi(형태소 분석기, 도우미가 실행)로 띄어 쓴다.
- Kiwi(라이브러리와 모델, 약 120MB)는 배포본에 넣지 않고, 악보 PPT를 처음 읽을 때 공식 릴리스에서 `%LOCALAPPDATA%\Axicultus\Kiwi\0.25.0`으로 한 번 내려받는다(SHA-256 확인). 다 받기 전에는 지금처럼 Windows OCR이 읽는다.
- PP-OCR을 실행하지 못하면(도우미가 오류로 끝남) 그 실행부터 Windows OCR로 읽고 오류 기록에 한 번 남긴다.

## Non-goals

- 기울어진 글줄 읽기(상자를 바로 선 사각형으로 본다), 영어 가사의 띄어쓰기.
- 구형 `.ppt`와 슬라이드 렌더 경로의 측정(코드는 같은 경로를 타지만 수치는 재지 않았다).
- 읽기 엔진을 화면에서 고르는 설정.

## Impact

- 새 의존: `Microsoft.ML.OnnxRuntime` 1.32.0(도우미만), 모델 파일 3개가 저장소 `Axicultus.Ocr\Models`에 들어간다(27MB). 앱 폴더의 `ocr\`가 약 25MB에서 72MB가 된다.
- 속도: 그림 한 장 0.04초에서 0.3~0.4초(개발 PC). 곡마다 한 번, 백그라운드에서 읽는다.
- 처음 한 번 인터넷이 필요하다(Kiwi). 없으면 Windows OCR로 계속 읽는다.

## Capabilities

### Modified Capabilities

- `live-camera-captions`: 요구사항 "그림 속 가사는 PP-OCR로 읽고 띄어쓰기를 되살린다" 추가.
