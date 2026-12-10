# a075 tasks

## 0. 기준
- [x] 0.1 지금 코드로 하네스(WPF) `liveview`, `gallery`를 돌려 기준값(시 119 채움, 보이는 칸)과 기준 그림(송출 창, 본창 송출·미리보기 그림, 축소판)을 남긴다. 테두리·그림자·코드·두 번째 영역이 있는 곡을 고른다(격리 사본의 곡 목록에서 찾거나 사본에만 만든다).
  - 결과: d25c9f01에 새 하네스 파일만 얹은 별도 작업 폴더에서 돌렸다(`a075-base`~`a075-base4`). 사본에는 코드와 두 번째 영역이 함께 보이는 곡이 없다(둘 다 있는 곡은 하나뿐이고, 두 번째 영역을 숨기는 폴더에 있다). 그래서 코드 곡('목마른사슴이시냇물찾듯')과 두 영역 곡('Although I do not know everything')을 따로 고른다. 사본의 영역 표시 설정은 두 번째 영역을 숨겨서 검사하는 동안 "둘 다"로 바꾸고 되돌린다. 기준값(`a075-base`, 사본 설정): 시 119(100칸) 채움 763 ms, 보이는 칸 185 ms, 가장 긴 칸 21 ms. 테두리·그림자·코드·헤딩을 켜면(`a075-base4`) 채움 932 ms, 보이는 칸 168 ms. 기준 그림은 `logs\a075-base4-a075\`.
  - 알게 된 것: 지금 코드도 폴더 서식 곡은 `LyricBodyHost`가 견본 문단으로 바꿔 그려 테두리·코드·두 번째 영역이 이미 보였다. 빠진 것은 제목 헤딩, 절 헤딩, 패널 제목·곡 번호 같은 정보 표시와 본문 위치다. 그림 전체의 평균 차이는 배경이 대부분이라 4.8~5.9로 한계 6 안에 들어, 평균만으로는 버그를 못 잡는다(3.1 참고).

## 1. 같은 장면
- [x] 1.1 송출 창의 장면을 함께 쓸 수 있는 컨트롤로 뗀다. 송출 창은 그것을 쓰고, 픽셀이 이전과 같다.
  - 결과: `Controls/OutputScene.xaml(.cs)`(Grid). 송출 창의 루트 Grid를 그대로 옮겼다(한글 주석은 영어로). 창이 물려주던 글꼴·글자색 기본값(시스템 메시지 글꼴, 장면 글자색)과 `UseLayoutRounding`·`SnapsToDevicePixels` 끔을 장면에 직접 둬서 본창 안에서도 같게 그린다. `OutputWindow.xaml`은 `<controls:OutputScene x:Name="Scene"/>`만 갖고, 코드비하인드는 `ContentArea`, `PreviousLayer`, 미디어, 카메라 부분을 `Scene`에서 받는다. 카메라 자막(`CameraCaption`)의 DataContext는 앱이 송출 창에만 준다(견본은 null). 픽셀 비교 테스트(`ScreenshotRegressionTests`, `CameraCaptionPixelTests` 기준 그림, `TextFileProjectionTests`) 통과. 하네스에서 같은 쪽의 송출 창 그림(실제 픽셀 크기)이 전과 후 바이트까지 같다.
- [x] 1.2 본창의 송출·미리보기 그림이 그 컨트롤을 쓴다.
  - 결과: `ClassicPreviewBack`과 `ClassicOutputBack` 안의 `TextBlock`(본문), 위치 n/m을 지우고 `Viewbox Stretch=Fill` 안의 `OutputScene`(`ClassicPreviewOutputScene`, `ClassicOutputScene`)으로 바꿨다. 장면의 크기는 `SceneWidth`×`SceneHeight`(송출 창의 DIP 크기)이고, 960 폭 틀과 그림자, PowerPoint·그림 덮개(`SlidePreviewControl`)는 그대로다. 견본(`PreviewSample`, `OutputSample`)은 960 폭 가짜 배치 대신 `MainViewModel.AudienceState`(열린 송출 창, 닫혀 있으면 열릴 자리)를 받는다. 위치 n/m은 송출 설정을 따라 장면이 직접 그린다. 송출 그림의 LIVE/STANDBY 글은 운영자용이라 장면 위에 그대로 덧그린다(장면 밖이라 그림 비교는 장면으로 한다). 본창의 송출 그림은 라이브 중 송출과 같은 스냅숏을 받고(`SessionChanged`), 미리보기·송출 글이 바뀌면 항목 종류와 상관없이 견본을 다시 만든다.
- [x] 1.3 다음 항목 축소판과 큰 그림(마우스 올림)이 그 컨트롤을 작은 픽셀 크기로 그린다.
  - 결과: `NextSlideScene`이 `OutputScene`을 만든다(배경 + `TextBlock` 사본을 지움). `DrawSlidePicture`는 장면을 `SceneWidth`×`SceneHeight`로 배치하고, 축소판 픽셀 크기(높이 × 960 / `SampleScreenHeight`)의 `RenderTargetBitmap`에 낮은 DPI로 그린다. 큰 그림(320 DIP)도 같은 경로다. 동영상·카메라·PowerPoint는 그대로다.
- [x] 1.4 단위 테스트: 같은 슬라이드를 송출 크기와 축소판 크기로 그렸을 때 줄 수와 줄바꿈 위치가 같다.
  - 결과: `OutputSceneSizeTests`(`[Collection("WPF Application")]`). 1920×1080(100%, 125%)과 1280×1024(150%) 송출에서 코드가 있는 폴더 서식 곡(문단)과 일반 글(평문 본문)을 송출 크기, 320×180 Viewbox 안, 121×68 px `RenderTargetBitmap`으로 그린다. 문단의 줄(위치, 높이)과 평문 본문의 배치 크기가 셋 다 같다. 장면 크기는 송출 창의 DIP 크기(배치 픽셀 ÷ DPI)다. 3개 통과.

## 2. 속도
- [x] 2.1 시 119 채움과 보이는 칸을 잰다. 목표(0.3초/1.5초)를 못 맞추면 a070 방식(예산, 양보, 미리 그리기) 안에서 줄여 보고, 그래도 못 맞추면 숫자와 이유를 적고 멈춘다.
  - 결과(`a075-new1`): 사본 설정에서 채움 750 ms, 보이는 칸 176 ms, 가장 긴 칸 19 ms(전 763/185 ms). 테두리·그림자·코드·헤딩을 켜면 채움 1179 ms, 보이는 칸 211 ms, 가장 긴 칸 24 ms(전 932/168 ms). 목표 안이라 a070 방식으로 더 줄이지 않았다. 시 23 109 ms, 그리는 중 F11 38 ms.

## 3. 하네스
- [x] 3.1 송출 창 그림 대 본창 미리보기 그림, 대 축소판 비교(평균 차이 6 이하). 송출 창 그림은 기준 그림과 같다.
  - 결과: `PictureMatchChecks.cs`(liveview 단계). 테두리·그림자·코드·제목 헤딩·절 헤딩·패널 제목·곡 번호를 켜고, 코드 곡과 두 영역 곡을 하나씩 송출한 뒤 미리보기를 같은 쪽에 맞춘다. 두 가지를 본다. (1) 부분 비교: 송출 창에 보이는 부분(코드, 두 번째 영역, 헤딩, 패널 글, 위치, 테두리)이 본창 송출·미리보기 그림에도 보이고, 축소판이 송출 창과 같은 장면 형식으로 그려진다. (2) 평균 차이: 송출·미리보기 그림은 640×360, 축소판은 121×68, 큰 그림은 400×225에서 6 이하이고, 다른 쪽 축소판과는 더 다르다. 전(`a075-base4`)은 (1)이 두 곡 다 FAIL이었다(제목 헤딩·절 헤딩·패널 제목 없음, 축소판은 Border). 후(`a075-new1`)는 둘 다 PASS, 차이는 모두 0.0(다른 쪽 2.6, 9.0). 송출 창 그림은 같은 쪽에서 전과 후가 바이트까지 같다(`chords-output-full.png`, `chords-output.png` SHA256 같음).
- [x] 3.2 gallery: 바뀌기 전과 뒤 비교 화면을 artifacts\a075-gallery\에 만든다.
  - 결과: `artifacts\a075-gallery\index.html`(두 곡 × 송출 창, 본창 송출 그림, 미리보기 그림, 축소판 ×4, 큰 그림 = 10쌍, 빠진 그림 없음). 전은 `a075-base4`, 후는 `a075-new1`.

## 4. 확인
- [x] 4.1 하네스(WPF) smoke, liveview, captiontab, gallery 전체 통과. 실제 데이터는 그대로.
  - 결과: `a075-final`(20:53:52~20:59:46, LIVE 글 되살린 뒤) PASS 95, FAIL 0. 두 곡 모두 빠진 부분 없음, 송출 창과의 차이 본창 송출·미리보기·축소판·큰 그림 모두 0.0(다른 쪽 축소판 2.6, 9.3). 시 119 채움 750 ms, 보임 174 ms, 효과를 켜면 1135 ms, 185 ms. 오른쪽 패널 감시 PASS(곡·성경 미리보기 중 PowerPoint 탭 안 보임). 실제 데이터: Axicultus(Roaming, Local), C:\Axicultus, C:\Axicultuss, C:\EasiSlides\Admin 모두 unchanged, Local\Axicultuss는 원래 없음. 하네스가 띄운 격리 PowerPoint는 끝난 뒤 남지 않았다.
- [x] 4.2 Debug와 Release 빌드, Axicultus.Tests와 Axicultuss.Tests 전체 통과.
  - 결과: `Axicultus.sln` Debug, Release 오류 0. 필터 없이 Axicultus.Tests 4507 통과, 22 건너뜀, 실패 0. Axicultuss.Tests 772 통과, 2 건너뜀, 실패 0(LIVE 글 되살린 뒤, 21:01~21:05). 그 전 한 번의 전체 실행에서 `BlackmagicSdkTests.ATransferThatHangsIsCancelledAndOneTheSwitcherFailedIsNot`가 부하 중 한 번 실패했으나 단독과 다시 돌린 전체에서는 통과했다(시간에 기대는 불안정한 테스트, 이 변경과 무관).
- [x] 4.3 /code-review high를 하고 고친다.
  - 결과: 7건(중요 2, 사소 5). 고친 것: (1) 축소판 캐시 열쇠가 송출 화면의 배율을 빼먹어, 같은 해상도에 배율만 다른 화면으로 옮기면 옛 줄바꿈의 축소판이 남았다. 열쇠를 장면 크기(DIP, `OutputWindowViewModel.SceneSize`)로 바꾸고 테스트에 배율 경우를 더했다. (2) 축소판 작업과 큰 그림마다 장면의 `MediaElement`가 네이티브 플레이어를 만들었다. 플레이어를 공유하지 않는 리소스(`x:Shared="False"`)로 옮기고 송출 창이 처음 물을 때만 만든다(`OutputScene.OutputMediaElement`). (3) 장면 모양과 틀 모양이 조금 다를 때 글자가 늘어나지 않게 `Viewbox`를 `Uniform`으로, 축소판 폭을 장면 모양으로. (4) 라이브 중 한 번의 변화로 송출 견본을 두세 번 다시 만들던 것: 같은 스냅숏·같은 송출이면 건너뛴다. (5) 단위 테스트가 축소판 경로를 실제로 타지 않던 것: `NextSlideScene`, `LayOutScene`, `DrawScene`을 그대로 부른다. (6) 하네스: 한 쪽짜리 곡에서 거짓 실패. 리뷰가 짚은 본창 송출 그림의 LIVE/STANDBY 글 없어짐은 관리자 지시로 장면 위 덧그림으로 되살렸다(하네스는 송출 그림을 장면으로 비교).

## 결과
