# **NDI 카메라 자막 합성**

[https\://gemini.google.com/app/cd497862952d7ea3](https://gemini.google.com/app/cd497862952d7ea3)

*User prompt: ndi 카메라가 찍은 화면에 자막을 넣어서 출력하고 싶은데 방법이 없을까?*

Response: NDI 카메라 피드에 자막을 합성해 출력하는 가장 실용적이고 안정적인 방법은 **NDI 수신/합성 툴(OBS Studio \+ NDI 플러그인 또는 vMix/NDI Tools)에서 자막 소스를 올린 뒤 NDI 또는 HDMI/SDI(디스플레이/캡처)로 재출력**하는 것입니다.

라이브 송출·자막 구성과 관련해 실무에서 바로 쓸 수 있는 주요 경로와 구현 방식을 정리해 드립니다.

### **1\. 가장 빠른 실무 구성: OBS Studio \+ DistroAV(구 NDI OBS 플러그인)**

별도 개발 없이 현재 장비와 워크플로우로 가장 빠르게 구축할 수 있는 조합입니다.

> 1. **NDI 입력 받기:** OBS Studio에 NDI 플러그인을 설치하고 NDI Source를 추가해 NDI 카메라 스트림을 불러옵니다.  
> 2. **자막 레이어 구성:**  
   * **수동/실시간 자막 입력:** 텍스트(GDI+) 또는 텍스트(FreeType 2\) 소스를 카메라 소스 위에 배치하고, 단축키·스크립트·외부 제어로 텍스트를 갱신합니다.  
   * **자동/외부 자막 연동:** 실시간 자막 툴이나 웹 오버레이(브라우저 소스, 투명 배경 HTML/CSS)를 최상단 레이어에 올려 자막 스타일·애니메이션을 제어합니다.  
> 3. **자막 합성 화면 출력:**  
   * **디스플레이/프로젝터/모니터 출력:** OBS의 전체 화면 프로젝터(소스 또는 프로그램)를 대상 디스플레이로 보냅니다.  
   * **NDI 재출력 / 캡처 카드 출력:** OBS NDI Output으로 자막이 합성된 피드를 네트워크로 다시 내보내거나, 캡처 장치/별도 출력 경로로 전달합니다.

**참고:** NDI 피드는 네트워크 대역폭과 프레임 동기화에 영향을 받으므로, 카메라·믹서·송출 PC가 동일 기가비트/10GbE 유선 네트워크에 물려 있는지 먼저 확인하는 것이 안정적입니다.

### **2\. 전용 프로덕션 툴 활용 (vMix / NDI Studio Monitor 조합)**

> * **vMix:** NDI 입력을 기본 지원하며, Title / XAML 오버레이로 자막 템플릿을 띄우고 실시간 텍스트를 교체한 뒤 External Output 또는 NDI Output으로 바로 내보낼 수 있습니다.  
> * **NDI Tools(Studio Monitor):** 카메라 수신 확인용으로 유용하며, 단순 자막 오버레이까지 한 번에 처리하려면 OBS나 vMix, 또는 별도 오버레이 렌더러를 결합하는 편이 확장성이 좋습니다.

### **3\. 커스텀 앱 / 크로마·투명 오버레이 파이프라인 구축**

자막 위치, 다중 출력(운영자 화면, 송출 화면, 자막 오버레이 등), 자동화 제어를 직접 제어해야 한다면 다음 구조가 적합합니다.

> * **NDI SDK / NDIlib 연동:** 수신 측에서 NDI 비디오 프레임을 받아 렌더링 엔진(예: .NET/WPF·WinUI 기반 멀티 디스플레이 렌더러 또는 웹/캔버스 오버레이) 위에 자막을 합성하고, 대상 모니터 전체 화면 또는 NDI/오버레이 채널로 출력합니다.  
> * **투명 배경 오버레이 방식:** 자막 렌더러를 투명 배경(또는 크로마/알파 채널)으로 띄워 송출 화면 위에 얹으면, 카메라 원본이나 자막 스타일을 독립적으로 갱신하기 수월합니다.

### **4\. 적용 전 확인 사항**

> * **지연 시간(Latency):** NDI 디코딩 \+ 자막 렌더링 \+ 출력 경로를 거치면서 수십\~수백 ms의 지연이 생길 수 있으므로, 현장 모니터/음성(예: X32 등 오디오 콘솔)과 싱크가 맞는지 확인해야 합니다.  
> * **해상도 및 프레임레이트 일치:** 카메라 NDI 출력(예: 1080p60)과 OBS/렌더러 캔버스·출력 설정을 맞추면 불필요한 스케일링 부하와 프레임 드롭을 줄일 수 있습니다.

현재 자막을 사람이 직접 입력(오퍼레이터 타이핑/미리 작성된 대본 전환)하는 방식인지, **음성 인식(STT)이나 외부 데이터(DB/파일/API) 연동**인지, 그리고 최종 출력을 **모니터·프로젝터 직접 출력**으로 할지 **NDI·캡처 출력**으로 할지에 따라 가장 알맞은 구성을 더 구체화할 수 있습니다.

---

*User prompt: OBS 없이 할 수 있는 방법은?*

Response: OBS 없이 NDI 카메라 화면에 자막을 넣어 출력하는 방법은 전용 프로덕션 툴(vMix 등)을 쓰거나, **자막 오버레이 전용 앱/브라우저를 별도 디스플레이(또는 캡처·NDI)에 띄우는 방식**, 또는 **NDI SDK / .NET(WPF·WinUI) 등으로 직접 합성·출력기를 만드는 방식**으로 나뉩니다.

OBS를 빼면 플러그인 버전 충돌이나 오디오/캡처 경로 꼬임을 피할 수 있고, 목적에 따라 구조를 훨씬 단순하게 가져갈 수 있습니다.

### **1\. vMix 사용 (별도 개발 없이 가장 직관적인 대안)**

OBS 대신 라이브 스위처/프로덕션 툴을 쓰는 방식입니다.

> * **입력 및 자막 합성:** vMix에서 Add Input \-\> NDI / Desktop Capture로 카메라 피드를 받고, Title / XAML이나 Web Browser 오버레이로 자막을 얹습니다.  
> * **출력:** External Output(HDMI/SDI/캡처 장치/디스플레이) 또는 NDI Output으로 자막이 포함된 화면을 바로 내보냅니다.  
> * **장점:** 자막 템플릿(GT Title Designer 등)과 오디오/비디오 라우팅이 한 프로그램 안에 있어 안정적입니다. 유료 라이선스 비용과 PC 리소스(GPU/CPU) 점유는 고려해야 합니다.

### **2\. NDI Studio Monitor \+ 별도 자막 오버레이/프레젠테이션 앱**

카메라 화면 띄우기와 자막 출력을 분리하는 구조입니다.

> * **카메라 수신:** NDI Tools(Studio Monitor)로 NDI 카메라 피드를 받아 특정 모니터나 창에 띄웁니다.  
> * **자막 얹기:**  
  * **별도 자막/프레젠테이션 화면 활용:** 자막 전용 뷰어 또는 프레젠테이션 앱을 하단 자막 영역(로어 서드)이나 별도 디스플레이에 배치합니다.  
  * **투명/반투명 오버레이 창:** 최상단(Topmost) 반투명·투명 윈도우로 자막 텍스트만 렌더링해 화면 위에 겹쳐 띄웁니다.  
> * **장점:** OBS의 복잡한 씬/소스 구조를 피할 수 있고, 자막 앱만 단독으로 갱신·제어하기 쉽습니다. 단, 창 경계·멀티모니터 포커스·화면 찢어짐(tearing) 여부를 현장에서 점검해야 합니다.

### **3\. 커스텀 앱(.NET WPF / WinUI / 웹 오버레이)으로 직접 구현**

자막 스타일, 단축키/대본 전환, 다중 화면 출력(운영자 화면, 본 화면/자막 화면 등)을 내 입맛대로 제어해야 한다면 직접 만드는 것이 가장 깔끔합니다.

> * **NDI 수신:** NDIlib(.NET 바인딩/P/Invoke 또는 네이티브 라이브러리)로 카메라 비디오 프레임을 수신합니다.  
> * **자막 렌더링 및 출력:**  
  * **WPF / WinUI** 기반 렌더러로 텍스트·배경 박스·페이드/전환을 그리고 대상 디스플레이 전체 화면(또는 별도 출력 창/NDI 송출)으로 출력합니다.  
  * **웹(HTML/CSS/JS) 렌더러**를 로컬에서 띄워 자막 디자인과 실시간 텍스트 업데이트를 분리할 수도 있습니다.  
> * **장점:** 불필요한 송출 기능을 덜어내어 가볍게 유지할 수 있고, 기존에 구상한 멀티 디스플레이/자막 제어 구조와 자연스럽게 맞출 수 있습니다.

### **선택 기준 요약**

> * **설치·세팅 위주, 빠른 검증:** NDI Studio Monitor \+ 별도 자막/프레젠테이션 화면 조합  
> * **상용 프로덕션 툴 선호:** vMix  
> * **커스텀 제어·다중 화면·가벼운 구조:** NDI SDK \+ 직접 만든 렌더러(WPF/WinUI 또는 로컬 웹 오버레이)

최종 결과물을 **모니터/프로젝터에 바로 띄울지**, **다른 장비나 NDI 스트림으로 다시 넘길지**, 그리고 자막 입력 방식(직접 타이핑·대본 넘김·자동 연동)을 알려주시면 그에 맞춰 가장 현실적인 구성안을 잡아드릴 수 있습니다.

---

*User prompt: API는 없나?*

Response: 네, **NDI SDK**가 공식 API를 제공합니다. 네이티브 C/C++ 라이브러리(Processing.NDI.Lib)를 중심으로 C\#/.NET, Python, Rust, Go 등 다양한 언어용 래퍼나 미디어 SDK를 통해 NDI 스트림을 수신하고 자막을 합성한 뒤 다시 NDI로 송출할 수 있습니다.

### **1\. NDI SDK 핵심 API 구조**

NDI API는 크게 세 축으로 나뉩니다.

> * **탐색(NDIlib\_find\_\*):** 네트워크상의 NDI 카메라·송출 소스를 찾습니다.  
> * **수신(NDIlib\_recv\_\*):** 대상 소스에 연결해 비디오 프레임(NDIlib\_video\_frame\_v2\_t), 오디오 프레임, 메타데이터를 받아옵니다.  
> * **송출(NDIlib\_send\_\*):** 자막이 합성된 비디오 프레임(NDIlib\_send\_send\_video\_v2 / 비동기 전송)과 오디오 프레임을 새 NDI 소스로 네트워크에 내보냅니다.

**참고:** NDI 수신 측에서 알파 채널(BGRA 등)을 지원하는 컬러 포맷을 지정하거나, 수신한 프레임 버퍼 위에 자막 비트맵/텍스트를 그린 뒤 다시 NDIlib\_send\_\*로 넘기면 OBS 없이도 자막 합성 NDI 피드를 만들 수 있습니다.

### **2\. 구현 방식 선택지**

> * **C\# / .NET 직접 연동 또는 미디어 SDK 활용:** 윈도우 데스크톱·멀티디스플레이 환경이라면 C\#에서 NDI 네이티브 라이브러리를 호출하거나, NDI 송수신 블록을 제공하는 .NET 미디어 SDK(예: VisioForge Media Blocks SDK .NET 등)를 활용해 프레임 수신·렌더링·NDI 출력을 파이프라인으로 구성할 수 있습니다.  
> * **별도 자막 오버레이 채널 분리(합성 대신 레이어 분리):** 카메라 NDI는 그대로 두고, 자막만 투명 배경(알파 채널 포함) NDI 소스나 별도 오버레이 출력으로 송출한 뒤 수신단/스위처에서 겹치는 방식도 자막 텍스트 갱신 부하를 줄이는 데 유리합니다.

### **3\. API 구현 시 챙길 포인트**

> 1. **버퍼 수명과 비동기 전송:** 비동기 프레임 송출(\_async)을 쓸 때는 송출 완료가 보장되기 전에 프레임 메모리 버퍼를 재사용하거나 해제하지 않도록 동기화 규칙을 지켜야 합니다.  
> 2. **프레임레이트·오디오 패스스루:** 카메라 원본의 해상도·프레임레이트 및 48kHz 오디오 동기화를 유지해야 자막 합성 화면과 음성이 어긋나지 않습니다.  
> 3. **연결 수 기반 렌더링 최적화:** 수신자가 없는 동안(NDIlib\_send\_get\_no\_connections 등) 불필요한 자막 합성·송출 연산을 줄이면 CPU/GPU 자원을 아낄 수 있습니다.

[C\#으로 NDI 영상 송수신 구현하기](https://www.youtube.com/watch?v=76pKYRA9hs0)

이 영상은 C\# 환경에서 NDI 소스를 송수신하는 기본 코드 흐름을 짧게 보여 주어 커스텀 NDI 파이프라인을 붙일 때 참고하기 좋습니다.

**Sources**

> 1. [NDI DirectShow Filters: Send and Receive NDI Streams \- Datastead](https://www.datastead.com/ndi-filters/)  
> 2. [NDI Video and Audio Streaming over IP Network in C\# .NET](https://www.visioforge.com/help/docs/dotnet/general/network-streaming/ndi/)  
> 3. [NDI-SEND \| Docs and Guides](https://docs.ndi.video/all/developing-with-ndi/sdk/ndi-send)  
> 4. [ndi-sdk-delphi/Include/Processing.NDI.Send.pas at master \- GitHub](https://github.com/DelphiForBroadcasting/ndi-sdk-delphi/blob/master/Include/Processing.NDI.Send.pas)  
> 5. [Sending \| Docs and Guides \- NDI documentation](https://docs.ndi.video/all/developing-with-ndi/advanced-sdk/ndi-sdk-review/sending)

---

*User prompt: 지연이 생기나?*

Response: **네, 지연(Latency)이 생깁니다.** NDI 카메라 피드를 받아 자막을 합성하고 다시 출력하는 파이프라인에서는 인코딩/디코딩, 버퍼링, 렌더링, 출력 경로가 더해지면서 보통 수십 ms에서 수백 ms(상황에 따라 0.1\~0.5초 이상)의 지연이 발생할 수 있습니다.

지연이 커지는 원인과 줄이기 위한 점검·조치 순서는 다음과 같습니다.

### **1\. 지연이 생기는 주된 구간**

> * **카메라 인코딩 및 네트워크 전송:** NDI 인코딩 지연과 네트워크 대역폭 여유 부족·패킷 재전송에 따른 지터.  
> * **수신·합성·렌더링:** 프레임 디코딩, 자막 비트맵/텍스트 합성, 해상도 스케일링, 버퍼 큐 대기 시간.  
> * **출력 경로:** 디스플레이 주사(VSync/프로젝터 처리 지연), NDI 재송출, 또는 캡처·오디오 경로를 거칠 때의 추가 버퍼링.

### **2\. 지연 줄이기 및 점검 절차**

> 1. **유선 네트워크 대역폭과 포트 속도 확인**  
   * 카메라, 합성 PC, 수신/출력 장비를 무선이나 허브 병목 없이 기가비트(1GbE) 이상 유선 스위치에 연결합니다.  
   * *확인 기준:* 네트워크 인터페이스 속도가 1000Mbps(또는 그 이상)로 협상되어 있고, 전송 중 패킷 드롭이나 재전송 스파이크가 없어야 합니다.  
> 2. **해상도·프레임레이트 일치 및 불필요한 스케일링 제거**  
   * 카메라 NDI 출력(예: 1080p60)과 합성/렌더러의 작업 해상도·FPS를 동일하게 맞춥니다.  
   * *확인 기준:* 수신 프레임과 출력 프레임이 같은 FPS로 일정하게 유지되고, 별도 리사이징 연산으로 인한 프레임 밀림이 줄어들어야 합니다.  
> 3. **버퍼링·비동기 큐 깊이 최소화**  
   * NDI 수신/송출 버퍼 및 자막 렌더러 큐를 과도하게 길게 잡지 않고, 실시간 송출에 맞는 최소 버퍼 수준으로 맞춥니다.  
   * *확인 기준:* 자막 입력이나 화면 전환 후 화면 반영까지의 체감 반응 속도가 빨라지고, 시간이 지나도 지연이 누적되지 않아야 합니다.  
> 4. **오디오·현장 화면 싱크 점검**  
   * 현장 소리와 화면/자막 출력 간 어긋남이 있는지 확인하고, 필요하면 오디오 콘솔이나 출력 측에서 딜레이를 맞춰 동기화합니다.  
   * *확인 기준:* 발화 타이밍과 화면·자막 표시 사이의 차이가 현장 용도에 허용되는 수준으로 맞아야 합니다.

### **3\. 용도별 체감 기준**

> * **일반 송출·녹화·현장 스크린:** 수십\~백 수십 ms 수준이면 실사용에 무리가 없는 경우가 많습니다.  
> * **실시간 연주·대화·현장 모니터 직결:** 수백 ms 지연이 생기면 입 모양이나 현장 소리와 어긋나 거슬릴 수 있으므로, **자막 전용 투명 오버레이를 별도 레이어로 분리**하거나 **출력 경로를 단순화**해 지연을 더 줄이는 편이 유리합니다.

---

*User prompt: 일반 웹 카메라 가지고도 테스트가 가능 한가?*

Response: **네, 일반 웹캠으로도 충분히 테스트할 수 있습니다.** 별도의 NDI 카메라 장비가 없어도 웹캠을 NDI 소스로 변환하거나, 웹캠 영상과 자막 오버레이를 함께 띄워 NDI 송출/출력을 검증할 수 있습니다.

웹캠으로 테스트하는 가장 실용적인 방법과 확인 절차는 다음과 같습니다.

### **1\. 웹캠을 NDI 소스로 변환해 테스트하는 방법**

실제 NDI 카메라 파이프라인을 그대로 흉내 내어 수신·자막 합성·재송출·지연 시간을 검증할 때 유용합니다.

> * **NDI Tools(Webcam / NDI 변환 유틸리티) 또는 미디어 파이프라인 활용:** PC에 연결된 일반 웹캠 입력을 NDI 소스로 송출한 뒤, 수신 측이나 자막 오버레이 렌더러에서 해당 NDI 소스를 불러와 자막을 합성하고 출력합니다.  
> * **OBS 없이 자막만 별도 레이어로 검증:** 웹캠 화면을 띄운 상태에서 별도 자막 오버레이 창/렌더러를 올리거나, NDI 스트림으로 넘긴 뒤 자막 소스를 결합해 출력 품질과 지연을 먼저 확인할 수 있습니다.

### **2\. 웹캠 테스트 진행 및 확인 순서**

> 1. **웹캠 기본 동작 및 해상도·프레임레이트 확인**  
   * OS 카메라 앱이나 장치 관리/설정에서 웹캠이 정상 인식되고 원하는 해상도(예: 1080p 또는 720p)와 프레임레이트로 잡히는지 확인합니다.  
   * *확인 기준:* 카메라 영상이 끊김 없이 표시되고 다른 앱에서 웹캠 장치를 점유하고 있지 않아야 합니다.  
> 2. **NDI 소스 송출 및 수신 확인**  
   * 웹캠 피드를 NDI 소스로 내보낸 뒤 NDI 수신 측(NDI Studio Monitor 등)이나 자막 합성 앱에서 해당 소스 이름이 목록에 뜨는지 확인합니다.  
   * *확인 기준:* 수신 화면에 웹캠 라이브 영상이 나타나고, 네트워크/루프백 환경에서 프레임 드롭 없이 갱신되어야 합니다.  
> 3. **자막 합성 및 출력·지연 확인**  
   * 웹캠 영상 위에 자막 텍스트나 오버레이를 띄우고 대상 출력(모니터/프로젝터 또는 NDI 출력)으로 내보내며, 화면 갱신 속도와 자막 가독성·지연을 점검합니다.  
   * *확인 기준:* 자막 변경이 화면에 즉시 반영되고, 테스트 환경에서 지연 수준이 목표치 안에 들어와야 합니다.

### **3\. 웹캠 테스트 시 주의할 점**

> * **실제 NDI 카메라와의 차이:** 일반 웹캠은 USB 대역폭·센서 노출/프레임 제약·로컬 PC 점유 특성을 가지므로, 실제 NDI 카메라와 **화질·네트워크 부하·지연 패턴**이 완전히 같지는 않습니다. 파이프라인 로직과 자막 동작 검증용으로는 충분하지만, 최종 현장 세팅 전에는 실제 카메라와 네트워크 환경으로 한 번 더 확인하는 것이 안전합니다.  
> * **장비 독점 접근:** 한 프로세스가 웹캠을 독점 점유하면 다른 앱이나 NDI 송출기에서 웹캠을 열지 못할 수 있으므로 동시에 여러 앱에서 웹캠을 열지 않도록 정리하는 것이 좋습니다.

현재 테스트하려는 환경이 **윈도우(데스크톱/노트북)인지 리눅스인지**와 **자막 합성·출력을 어떤 도구/방식으로 붙일지** 알려주시면 웹캠 기반 테스트 세팅을 더 구체적으로 맞춰 드릴 수 있습니다.

---

*User prompt: c\# 코드로 하는 방법은?*

Response: C\# 코드로 NDI 카메라 피드를 받아 자막을 합성하고 다시 NDI로 송출하려면 **NDI 네이티브 런타임(Processing.NDI.Lib.x64.dll 등)을 P/Invoke로 호출**하거나 NDI 래퍼/미디어 SDK를 연결해 **수신(recv) → 프레임 버퍼에 자막 렌더링 → 송출(send)** 루프를 돌리면 됩니다.

실무에서 가장 제어하기 쉬운 구조는 **전용 수신/송출 루프(별도 백그라운드 스레드 또는 워커)에서 BGRA 프레임 버퍼를 받아 자막을 그린 뒤 NDIlib\_send\_send\_video\_v2로 내보내는 방식**입니다. WPF 멀티 디스플레이/오버레이 렌더러와 붙일 때도 UI 스레드를 블로킹하지 않도록 프레임 수신·합성·송출을 워커 스레드로 분리하는 것이 핵심입니다.

### **1\. 핵심 파이프라인 구조**

> 1. **초기화 및 소스 탐색:** NDIlib\_initialize() 후 NDIlib\_find\_create\_v2()로 네트워크의 NDI 카메라 소스를 찾습니다.  
> 2. **수신(recv) 설정:** NDIlib\_recv\_create\_v3() 호출 시 색 공간을 NDIlib\_recv\_color\_format\_BGRX\_BGRA로 지정하면, 알파/BGRA 바이트 배열 기준으로 자막 비트맵·텍스트를 합성하기 편합니다.  
> 3. **자막 합성 및 송출(send):** 수신한 비디오 프레임(NDIlib\_video\_frame\_v2\_t)의 p\_data 버퍼에 자막을 렌더링하고, NDIlib\_send\_create()로 생성한 송출 핸들을 통해 NDIlib\_send\_send\_video\_v2()로 재송출합니다.

### **2\. C\# P/Invoke 기본 골격 예시**

실제 프로젝트에서는 NDI SDK 배포판의 네이티브 DLL(Processing.NDI.Lib.x64.dll) 경로와 구조체 패킹(LayoutKind.Sequential, CharSet \= CharSet.Ansi)을 환경에 맞게 맞춰 사용해야 합니다.

`using System;`  
`using System.Runtime.InteropServices;`  
`using System.Threading;`

`namespace NdiSubtitlePipeline`  
`{`  
    `[StructLayout(LayoutKind.Sequential)]`  
    `public struct NDIlib_find_create_t`  
    `{`  
        `public IntPtr p_groups;`  
        `[MarshalAs(UnmanagedType.I1)] public bool show_local_sources;`  
        `public IntPtr p_extra_ips;`  
    `}`

    `[StructLayout(LayoutKind.Sequential)]`  
    `public struct NDIlib_source_t`  
    `{`  
        `public IntPtr p_ndi_name;`  
        `public IntPtr p_url_address;`  
    `}`

    `[StructLayout(LayoutKind.Sequential)]`  
    `public struct NDIlib_recv_create_v3_t`  
    `{`  
        `public NDIlib_source_t source_to_connect_to;`  
        `public int color_format; // 1 = BGRX_BGRA (환경에 맞는 enum 값 확인)`  
        `public int bandwidth;    // 100 = highest`  
        `public int allow_video_fields; // 1 = progressive/fields 허용`  
        `public IntPtr p_ndi_recv_name;`  
    `}`

    `[StructLayout(LayoutKind.Sequential)]`  
    `public struct NDIlib_video_frame_v2_t`  
    `{`  
        `public int xres;`  
        `public int yres;`  
        `public int FourCC;`  
        `public int frame_rate_N;`  
        `public int frame_rate_D;`  
        `public float picture_aspect_ratio;`  
        `public int frame_format_type;`  
        `public long timecode;`  
        `public IntPtr p_data;`  
        `public int line_stride_in_bytes;`  
        `public IntPtr p_metadata;`  
        `public long timestamp;`  
    `}`

    `[StructLayout(LayoutKind.Sequential)]`  
    `public struct NDIlib_send_create_t`  
    `{`  
        `public IntPtr p_ndi_name;`  
        `public IntPtr p_groups;`  
        `[MarshalAs(UnmanagedType.I1)] public bool clock_video;`  
        `[MarshalAs(UnmanagedType.I1)] public bool clock_audio;`  
    `}`

    `internal static class NdiNative`  
    `{`  
        `private const string DllName = "Processing.NDI.Lib.x64.dll";`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `[return: MarshalAs(UnmanagedType.I1)]`  
        `public static extern bool NDIlib_initialize();`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `public static extern void NDIlib_destroy();`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `public static extern IntPtr NDIlib_find_create_v2(ref NDIlib_find_create_t settings);`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `[return: MarshalAs(UnmanagedType.I1)]`  
        `public static extern bool NDIlib_find_wait_for_sources(IntPtr p_instance, uint timeout_in_ms);`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `public static extern IntPtr NDIlib_find_get_current_sources(IntPtr p_instance, out uint p_num_sources);`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `public static extern IntPtr NDIlib_recv_create_v3(ref NDIlib_recv_create_v3_t settings);`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `public static extern void NDIlib_recv_destroy(IntPtr p_instance);`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `public static extern int NDIlib_recv_capture_v3(`  
            `IntPtr p_instance,`  
            `out NDIlib_video_frame_v2_t p_video_data,`  
            `IntPtr p_audio_data,`  
            `IntPtr p_metadata,`  
            `uint timeout_in_ms);`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `public static extern void NDIlib_recv_free_video_v2(IntPtr p_instance, ref NDIlib_video_frame_v2_t p_video_data);`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `public static extern IntPtr NDIlib_send_create(ref NDIlib_send_create_t settings);`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `public static extern void NDIlib_send_destroy(IntPtr p_instance);`

        `[DllImport(DllName, CallingConvention = CallingConvention.Cdecl)]`  
        `public static extern void NDIlib_send_send_video_v2(IntPtr p_instance, ref NDIlib_video_frame_v2_t p_video_data);`  
    `}`

    `public sealed class SubtitleFrameComposer`  
    `{`  
        `private readonly object _lock = new();`  
        `private string _currentSubtitle = string.Empty;`

        `public void SetSubtitle(string text)`  
        `{`  
            `lock (_lock)`  
            `{`  
                `_currentSubtitle = text ?? string.Empty;`  
            `}`  
        `}`

        `public string GetSubtitle()`  
        `{`  
            `lock (_lock)`  
            `{`  
                `return _currentSubtitle;`  
            `}`  
        `}`

        `// 실제 적용 시에는 사전 렌더링된 자막 비트맵/버퍼를 BGRA 행렬(line_stride_in_bytes)에 복사/블릿합니다.`  
        `public void ComposeOntoBgraFrame(ref NDIlib_video_frame_v2_t frame)`  
        `{`  
            `string subtitle = GetSubtitle();`  
            `if (string.IsNullOrWhiteSpace(subtitle) || frame.p_data == IntPtr.Zero)`  
                `return;`

            `// 예: 하단 자막 영역(y: frame.yres * 0.82 ~ 0.92)에 미리 만든 BGRA 반투명 바/글리프 버퍼를 합성`  
            `int stride = frame.line_stride_in_bytes;`  
            `int barTop = (int)(frame.yres * 0.82);`  
            `int barHeight = Math.Max(1, (int)(frame.yres * 0.10));`

            `unsafe`  
            `{`  
                `byte* basePtr = (byte*)frame.p_data;`  
                `for (int y = barTop; y < Math.Min(frame.yres, barTop + barHeight); y++)`  
                `{`  
                    `byte* row = basePtr + (long)y * stride;`  
                    `for (int x = 0; x < frame.xres; x++)`  
                    `{`  
                        `int idx = x * 4;`  
                        `// 간단한 반투명 어두운 밴드 예시 (B, G, R, A)`  
                        `row[idx + 0] = (byte)(row[idx + 0] * 0.4);`  
                        `row[idx + 1] = (byte)(row[idx + 1] * 0.4);`  
                        `row[idx + 2] = (byte)(row[idx + 2] * 0.4);`  
                    `}`  
                `}`  
            `}`  
        `}`  
    `}`  
`}`

### **3\. 실무 구현 시 주의할 C\# 포인트**

> * **프레임마다 GDI+/WPF 시각 요소를 새로 그리지 않기:** 자막 텍스트가 바뀔 때만 자막 박스 비트맵(BGRA 배열)을 다시 렌더링해 캐시해 두고, 매 비디오 프레임(1080p60 기준 약 16.6ms 주기)에서는 **캐시된 자막 버퍼만 대상 영역에 복사**해야 프레임 드롭과 지연을 막을 수 있습니다.  
> * **수신 프레임 해제(NDIlib\_recv\_free\_video\_v2) 필수:** NDIlib\_recv\_capture\_v3로 받은 프레임은 처리 후 반드시 NDIlib\_recv\_free\_video\_v2로 반환해야 네이티브 메모리 누수가 발생하지 않습니다.  
> * **구조체 크기·Enum 값 정합성:** NDI SDK 헤더(Processing.NDI.Lib.Video.h, Processing.NDI.Recv.h)의 enum 정수값과 64비트(x64) 정렬을 정확히 맞춰야 하며, 마샬링 실수가 걱정되면 검증된 C\# NDI 래퍼 패키지나 C++/CLI 브리지를 두는 것도 방법입니다.  
> * **오디오와 스레드 분리:** 카메라 오디오를 함께 유지하려면 오디오 프레임(NDIlib\_recv\_capture\_v3의 p\_audio\_data)도 수신·송출 경로에 함께 태우고, UI 스레드와 합성 스레드는 스레드 안전한 자막 상태(SubtitleFrameComposer)로만 통신해야 합니다.

자막을 **합성된 NDI 스트림으로 다시 내보내는 구조**로 가실지, 아니면 **카메라 NDI는 그대로 두고 WPF 오버레이 창/별도 출력으로 띄우는 구조**로 가실지에 따라 렌더링 파이프라인을 더 구체적으로 잡을 수 있습니다.

---

*User prompt: 어떤게 좋아 현재는 카메라 화면이 그대로 TV로 송출 되는데*

Response: 현재 카메라 화면이 **TV로 직접(또는 해당 출력 경로로) 바로 송출되고 있는 상태**라면, 핵심 기준은 **TV 화면에 자막을 얹는 경로의 단순함**과 **실시간 지연·안정성**입니다.

현재 구조에서 가장 실용적인 선택지는 두 가지로 좁혀집니다.

### **1\. 가장 추천하는 방향: 별도 자막 오버레이/출력 경로로 TV에 얹기 (또는 WPF/오버레이 앱 활용)**

현재 TV로 가는 영상 경로를 크게 뜯어고치지 않고 자막 레이어만 추가할 수 있는 방식입니다.

> * **언제 가장 좋은가:**  
  * 카메라 원본의 화질·프레임레이트와 기존 송출 세팅을 최대한 유지하고 싶을 때  
  * 자막 텍스트 전환, 스타일, 다중 출력(운영자 확인용/TV 출력용)을 직접 제어하고 싶을 때  
  * 앞서 검토하신 **WPF 기반 멀티 디스플레이·오버레이 구조**와 자연스럽게 이어가려는 경우  
> * **동작 방식:**  
  * NDI 카메라 피드를 받거나 TV용 출력 화면을 구성할 때, 자막 전용 레이어(투명/하단 자막 오버레이 창 또는 렌더러)를 TV 디스플레이 출력 위에 올리거나 합성 출력으로 내보냅니다.  
  * 자막 문구가 바뀔 때만 자막 이미지를 갱신하면 되므로 평소 부하가 적습니다.

### **2\. 빠르게 검증·운영할 때 좋은 방향: 전용 툴(vMix 등) 또는 NDI 수신·합성 파이프라인**

> * **vMix:** 별도 코드 없이 NDI 입력을 받고 자막(Title)을 얹어 외부 출력(External Output)이나 NDI로 바로 내보낼 수 있어, 당장 현장 세팅을 검증하거나 운영 툴로 쓰기에 직관적입니다.  
> * **C\# NDI 수신 → 합성 → 송출 (NDIlib):** 자막이 합쳐진 NDI 스트림 자체를 하나의 새 소스로 만들어 다른 장비나 출력 경로에 넘겨야 할 때 적합합니다. 다만 수신·합성·송출이 한 경로에 묶이므로 지연과 버퍼/메모리 관리를 꼼꼼히 잡아야 합니다.

### **선택 기준 요약**

> * **당장 별도 개발 없이 화면부터 띄워 보며 검증:** vMix 또는 NDI Studio Monitor \+ 자막 오버레이 구성  
> * **오랫동안 안정적으로 쓰며 자막 제어·다중 화면을 내 방식대로 맞추고 싶을 때:** 자막 레이어를 분리·제어하는 **커스텀 앱(WPF 등) 또는 NDI 합성 파이프라인**으로 구축

지금 TV로 들어가는 현재 연결 방식(예: 카메라/스위처에서 TV로 직접 HDMI·NDI 연결인지, PC를 거쳐 TV로 가는지)과 원하는 자막 입력 방식(직접 입력/대본 넘김/자동 연동)을 알려주시면 그에 맞춰 가장 깔끔한 한 가지 구성을 바로 잡아드릴 수 있습니다.

---

*User prompt: ATEM 인데 HDMI 인지 NDI 인지 모르겠어*

Response: **Blackmagic Design ATEM 스위처는 기본적으로 NDI가 아니라 HDMI 또는 SDI 기반 장비**입니다. 현재 TV로 카메라 화면이 그대로 나가고 있다면, 대부분 **ATEM의 출력 단자(HDMI OUT 등)에서 TV로 케이블이 연결되어 있거나, 중간 컨버터/분배기를 통해 TV로 들어가는 구조**일 가능성이 높습니다.

(그림 생략) 단자와 연결 상태를 보고 HDMI 경로인지 NDI 변환 경로가 끼어 있는지 바로 확인하는 순서는 다음과 같습니다.

### **1\. ATEM 출력 경로 확인 및 자막 합성 방법**

**1ATEM 후면 출력 단자와 케이블 확인**

1\~2분

ATEM 본체 뒷면에서 TV 쪽으로 이어진 케이블이 HDMI OUT(또는 SDI OUT) 단자에 꽂혀 있는지 확인합니다. *Verification:* ATEM 출력 포트에서 출발한 케이블이 TV 입력 포트 또는 중간 분배기·컨버터로 직접 이어지는 경로가 육안으로 확인되어야 합니다.

**2중간 NDI 변환기·PC·캡처 경로 유무 확인**

2\~3분

ATEM 출력과 TV 사이에 별도의 NDI 인코더/컨버터 박스, 이더넷(RJ45) 브리지, 또는 PC(HDMI 캡처/송출 PC)가 끼어 있는지 확인합니다. *Verification:* TV 입력 단자에 꽂힌 케이블의 반대쪽 끝이 ATEM의 HDMI 출력인지, 별도 컨버터/PC의 출력인지 명확히 구분되어야 합니다.

**3자막 오버레이 방식 선택**

현장 구성 기준

* **HDMI/SDI 출력 경로라면:** ATEM의 업스트림 키어(Upstream Keyer / Luma·Chroma Key)로 별도 자막 소스(예: 자막용 PC의 HDMI 출력)를 합성해 TV로 내보내거나, 자막 전용 오버레이 경로를 결합해 출력합니다.  
* **NDI 경로가 연결되어 있다면:** NDI 스트림을 수신해 자막을 합성한 뒤 다시 NDI 또는 출력 장치로 넘기는 방식을 사용합니다. *Verification:* 자막 텍스트를 띄웠을 때 TV 화면에 자막이 겹쳐 보이고 기존 카메라 영상이 끊기지 않아야 합니다.

### **2\. 한눈에 보는 구분 기준**

| 구분 항목 | HDMI / SDI 직접·키어 합성 | NDI 변환·네트워크 합성 |
| :---- | :---- | :---- |
| **기본 지원 여부** | ATEM 기본 하드웨어 신호 경로 | 별도 NDI 컨버터·소프트웨어 브리지 필요 |
| **케이블 형태** | HDMI 케이블(또는 SDI 동축 케이블) | 이더넷(LAN) 네트워크 스트림 |
| **유리한 상황** | TV 직결·현장 지연 최소화가 최우선일 때 | 네트워크 기반 라우팅·원격/다중 수신이 필요할 때 |

### **3\. 현장 점검 팁**

> * **지연과 싱크 확인:** TV 화면에 자막과 카메라 영상이 함께 나올 때 현장 소리(예: 믹서/스피커)와 어긋나지 않는지 확인하세요.  
> * **사진으로 더 정확한 확인 가능:** ATEM 모델명과 뒷면 케이블 연결 상태, TV 뒤쪽 단자 연결 사진을 올려주시면 현재 신호 흐름과 자막을 넣을 가장 알맞은 위치를 바로 짚어드릴 수 있습니다.

---

*User prompt: HDMI 방식이고 ATEM Mini Pro 야*

Response: ATEM Mini Pro에서 카메라 화면이 HDMI로 TV에 나가고 있다면, PC의 보조 모니터 출력을 ATEM의 남는 HDMI 입력 단자에 연결한 뒤 ATEM 자체 다운스트림 키어(DSK) 또는 업스트림 루마 키(Luma Key)를 활성화하여 검은색 배경의 자막만 영상 위에 투명하게 합성하는 방식이 지연이 없고 가장 안정적입니다.

NDI 변환이나 OBS 인코딩을 거치지 않으므로 하드웨어 레벨에서 지연 없이 즉각 TV로 출력됩니다.

### **자막 합성 및 출력 절차**

**1자막 송출용 PC와 ATEM 연결**

HDMI 케이블 연결

PC(노트북 또는 데스크톱)의 HDMI 디스플레이 출력을 ATEM Mini Pro의 빈 입력 단자(예: CAM 2 또는 CAM 4)에 연결합니다. 윈도우 디스플레이 설정에서 디스플레이 확장 모드로 지정하고 해상도를 ATEM 프로젝트 설정과 동일하게 1920x1080으로 맞춥니다. *Verification:* ATEM Mini Pro 전면 버튼에서 해당 번호를 눌렀을 때 TV 또는 멀티뷰 모니터에 PC의 확장 바탕화면이 신호 끊김 없이 표시되어야 합니다.

**2검은색 배경의 자막 창 배치**

WPF/PPT/자막 툴 전체 화면 실행

자막을 표시할 프로그램(직접 제작한 WPF 자막 뷰어, PowerPoint 슬라이드 쇼, 웹 오버레이 등)을 확장 모니터(ATEM 입력 화면)로 이동시킨 후 전체 화면(F11 또는 슬라이드 쇼)으로 띄웁니다. 배경색은 완전한 검은색(RGB 0, 0, 0), 자막 글씨는 흰색 또는 밝은 노란색에 얇은 테두리를 줍니다. *Verification:* 해당 입력 채널 화면 전체가 검은색으로 채워지고 하단에 자막 텍스트만 선명하게 보여야 합니다.

**3ATEM Software Control에서 루마 키(Luma Key) 설정**

PC 제어 소프트웨어 설정

PC에서 ATEM Software Control을 실행하고 우측 메뉴의 **Upstream Key 1** 또는 **Downstream Key(DSK)** 패널을 엽니다.

1. **Key Type:** Luma 선택  
2. **Fill Source:** PC가 연결된 HDMI 입력 포트 선택  
3. **Key Source:** Fill Source와 동일한 포트 선택  
4. **Clip / Gain 조절:** Clip 값을 서서히 올려 배경의 검은색 영역이 완전히 투명해지고 자막 글자만 남도록 조절합니다. *Verification:* 제어 패널 미리보기에서 검은 배경이 투명하게 제거되고 글자 윤곽이 깨끗하게 마스킹되어야 합니다.

**4자막 레이어 ON / OFF 송출**

하드웨어 버튼 또는 소프트웨어 제어

카메라 채널(예: CAM 1)을 Program(생방송 출력)으로 선택한 상태에서, ATEM Mini Pro 전면 패널 우측 상단의 **ON AIR** (또는 DSK 1 / KEY 1\) 버튼을 켭니다. *Verification:* TV 화면의 카메라 라이브 영상 위에 검은색 배경 없이 자막 글씨만 깔끔하게 오버레이되어 나타납니다.

### **실무 운영 팁**

> * **PowerPoint를 자막기로 쓰는 경우:** 슬라이드 배경을 완전한 블랙(RGB: 0, 0, 0)으로 두고 텍스트 상자를 화면 하단에 배치한 뒤, 슬라이드 쇼 설정에서 출력 모니터를 ATEM으로 지정하면 페이지 전환 단축키(스페이스바, 엔터)만으로 대본 자막을 쉽게 송출할 수 있습니다.  
> * **직접 만든 WPF/윈도우 앱을 쓰는 경우:** 윈도우 스타일을 WindowStyle="None", WindowState="Maximized", Background="Black"으로 설정하고, 텍스트가 바뀔 때만 화면을 갱신하도록 구성하면 CPU 점유율을 거의 쓰지 않고 딜레이 0ms로 자막을 갱신할 수 있습니다.  
> * **오디오 싱크:** 카메라 영상과 TV 사이의 변환 과정이 하드웨어 스위처 내부에서만 이뤄지므로 영상 딜레이가 1프레임 미만으로 유지되어 오디오(마이크/믹서)와 입 모양이 어긋나지 않습니다.

---

*User prompt: 직접 만든 WPF/윈도우 앱을 쓰는데 특정 부분만 출력하고 싶거든*

Response: WPF 윈도우 앱에서 화면 전체가 아니라 **특정 영역(예: 하단 자막 밴드나 특정 패널)만 ATEM Mini Pro 쪽 확장 디스플레이로 출력**하려면, 출력 대상 모니터 좌표(System.Windows.Forms.Screen 또는 Win32 EnumDisplayMonitors)에 맞춰 **원하는 크기의 보더리스(WindowStyle="None") 창을 띄우고, 그 안에 해당 영역의 VisualBrush 또는 자막 컨트롤만 배치**하는 방식이 가장 깔끔합니다.

ATEM Mini Pro의 루마 키(Luma Key)로 합성할 때는 **배경은 순수 검정(\#000000)**, 자막/오버레이 영역은 밝은 색상(흰색·노란색 등)으로 고정해 두면 특정 영역만 정확히 떼어내어 TV로 내보낼 수 있습니다.

### **1\. WPF 특정 영역 출력 구조**

> 1. **별도 자막 출력 창(SubtitleOutputWindow) 분리:** 메인 운영자 창과 별개로 ATEM에 연결된 보조 모니터의 작업/전체 좌표(Left, Top, Width, Height)에 맞추어 WindowStyle="None", ResizeMode="NoResize", Topmost="True" 창을 띄웁니다.  
> 2. **출력 영역 크기·위치 제한:** 창 전체를 가득 채우더라도 내부 자막 컨테이너(Grid 또는 Border)를 원하는 하단 영역(예: 높이 140px, 하단 여백 60px)으로만 한정하거나, 창 자체의 Width/Height를 해당 영역 크기로 지정합니다.  
> 3. **기존 컨트롤/비주얼 공유(VisualBrush):** 앱 내 이미 그려진 특정 FrameworkElement(예: SubtitlePreviewBorder)를 그대로 넘기려면 VisualBrush로 바인딩하면 중복 렌더링을 줄일 수 있습니다.

### **2\. WPF 구현 예시 (특정 영역 전용 창 \+ 순수 검정 루마 키 배경)**

#### **XAML (SubtitleOutputWindow.xaml)**

`<Window x:Class="BroadcastApp.SubtitleOutputWindow"`  
        `xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"`  
        `xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"`  
        `WindowStyle="None"`  
        `ResizeMode="NoResize"`  
        `ShowInTaskbar="False"`  
        `Topmost="True"`  
        `Background="#000000">`  
    `<Grid Background="#000000">`  
        `<!-- 화면 하단 특정 영역만 자막 출력 영역으로 사용 -->`  
        `<Border x:Name="SubtitleBand"`  
                `VerticalAlignment="Bottom"`  
                `Margin="120,0,120,70"`  
                `Padding="24,14"`  
                `Background="#000000">`  
            `<TextBlock x:Name="SubtitleText"`  
                       `TextAlignment="Center"`  
                       `TextWrapping="Wrap"`  
                       `FontSize="56"`  
                       `FontWeight="Bold"`  
                       `Foreground="#FFFFFF">`  
                `<TextBlock.Effect>`  
                    `<DropShadowEffect Color="#000000" BlurRadius="4" ShadowDepth="2" Opacity="1" />`  
                `</TextBlock.Effect>`  
            `</TextBlock>`  
        `</Border>`  
    `</Grid>`  
`</Window>`

#### **C\# 코드 비하인드 (SubtitleOutputWindow.xaml.cs)**

`using System.Linq;`  
`using System.Windows;`  
`using System.Windows.Forms; // System.Windows.Forms 참조 필요 시`

`namespace BroadcastApp`  
`{`  
    `public partial class SubtitleOutputWindow : Window`  
    `{`  
        `public SubtitleOutputWindow()`  
        `{`  
            `InitializeComponent();`  
        `}`

        `// ATEM Mini Pro에 연결된 보조 모니터(예: index 1)에 배치`  
        `public void PlaceOnScreen(int screenIndex)`  
        `{`  
            `var screens = Screen.AllScreens;`  
            `if (screens.Length == 0) return;`

            `var target = (screenIndex >= 0 && screenIndex < screens.Length)`  
                `? screens[screenIndex]`  
                `: screens.FirstOrDefault(s => !s.Primary) ?? screens[0];`

            `// WPF DIP 단위로 변환 (DPI 배율이 100%가 아닐 경우 VisualTreeHelper / DpiScale 반영 권장)`  
            `WindowStartupLocation = WindowStartupLocation.Manual;`  
            `Left = target.Bounds.Left;`  
            `Top = target.Bounds.Top;`  
            `Width = target.Bounds.Width;`  
            `Height = target.Bounds.Height;`  
        `}`

        `public void UpdateSubtitle(string text)`  
        `{`  
            `if (!Dispatcher.CheckAccess())`  
            `{`  
                `Dispatcher.Invoke(() => UpdateSubtitle(text));`  
                `return;`  
            `}`

            `SubtitleText.Text = text ?? string.Empty;`  
        `}`  
    `}`  
`}`

### **3\. 실무 적용 시 점검할 포인트**

> * **DPI 스케일링(100% vs 125%/150%):** 윈도우 디스플레이 배율이 100%가 아니면 Screen.Bounds 픽셀 값과 WPF DIP(1/96 인치) 사이에 차이가 생길 수 있습니다. PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice를 이용해 픽셀 좌표를 DIP로 변환하면 모니터 경계가 어긋나지 않습니다.  
> * **Luma Key 배경 고정:** ATEM Mini Pro 루마 키를 쓸 때는 자막 출력 창과 자막 뒤쪽 배경을 \#000000(완전 검정)으로 유지해야 검은 영역이 키잉(투명 처리)되고 자막 글자만 남습니다. 만약 자막 뒤에 반투명 박스 배경을 깔고 싶다면 회색조 밝기(Clip/Gain 조정 범위)가 카메라 영상과 겹칠 때 번지지 않는지 먼저 확인해야 합니다.  
> * **전체 화면 대신 일부 사각형만 키잉하려면:** ATEM Software Control의 **Mask(마스크)** 기능을 함께 켜면 Luma Key 영역 중에서도 상·하·좌·우 경계를 잘라내어 의도한 자막 띠 영역만 더 깔끔하게 남길 수 있습니다.

원하는 출력 형태가 **화면 하단 자막 밴드 고정 위치**인지, 아니면 **앱 내 특정 컨트롤/영역을 동적으로 잘라 내어 별도 창으로 띄우는 구조**인지 알려주시면 그에 맞춰 구조를 더 다듬어 드릴 수 있습니다.

---

*User prompt: 웹 캠으로 어떻게 테스트 해볼 수 있어*

Response: 웹캠으로 ATEM Mini Pro \+ WPF 자막 루마 키(Luma Key) 출력을 테스트하려면, **PC에 연결된 웹캠 화면을 띄운 뒤 ATEM 입력 채널로 받아 두고, 그 위에 WPF 자막 출력 창(\#000000 배경 \+ 자막 영역)을 얹어 TV로 출력**해 보면 됩니다.

단, 일반 웹캠은 USB 출력만 되므로 ATEM Mini Pro에 직접 꽂으려면 **HDMI 출력이 되는 웹캠/카메라** 또는 **HDMI 캡처/변환 경로**가 필요하고, 만약 USB 웹캠만 있다면 **자막 오버레이 창과 TV/모니터 출력 경로를 먼저 검증**하는 방식으로 테스트할 수 있습니다.

### **웹캠 기반 테스트 절차**

**1웹캠 연결 및 기본 영상 확인**

1\~2분

테스트할 웹캠을 PC에 연결하고 Windows 카메라 앱 또는 장치 관리자에서 정상 인식되는지 확인합니다. *Verification:* 카메라 영상이 끊김 없이 표시되고 해상도(예: 1920x1080)와 프레임레이트가 확인되어야 합니다.

**2디스플레이 확장 및 WPF 자막 창 배치**

2\~3분

ATEM Mini Pro의 빈 HDMI 입력 포트(또는 테스트용 보조 디스플레이)를 연결한 뒤 Windows 디스플레이 설정에서 디스플레이 확장으로 맞춥니다. WPF 자막 창을 해당 확장 화면에 띄우고 배경을 \#000000으로 설정한 뒤 자막 텍스트를 표시합니다. *Verification:* 확장 화면에서 순수 검정 배경 위에 원하는 자막 영역(SubtitleBand 또는 지정 위치)만 선명하게 보여야 합니다.

**3ATEM Software Control에서 Luma Key 적용**

2\~3분

ATEM 입력으로 들어오는 소스를 Fill Source와 Key Source에 연결하고 Key Type을 Luma로 설정한 뒤 Clip과 Gain 값을 조절합니다. *Verification:* 검정(\#000000) 영역은 투명 처리되고 자막 글씨만 분리되어 미리보기 화면에 나타나야 합니다.

**4TV 출력 및 지연·가독성 점검**

1\~2분

카메라 입력(Program)을 선택한 상태에서 키어(ON AIR / KEY 1 / DSK 1)를 켜고 TV 화면의 자막 위치, 글자 크기, 테두리 가독성, 지연 여부를 확인합니다. *Verification:* TV 화면의 카메라 영상 위에 자막이 겹쳐 보이고, 자막 텍스트를 바꿨을 때 즉각 반영되어야 합니다.

### **테스트 환경별 참고 사항**

> * **USB 웹캠만 있는 경우:** ATEM Mini Pro는 HDMI 입력(IN 1\~IN 4)을 받으므로 USB 웹캠 신호를 곧바로 ATEM HDMI 입력에 넣을 수는 없습니다. 대신 USB 웹캠 화면으로 WPF 자막 창의 위치·폰트·배경(\#000000)을 먼저 검증한 뒤, 실제 카메라/HDMI 소스를 ATEM에 물려 Luma Key를 테스트하는 순서가 깔끔합니다.  
> * **자막 색상과 테두리:** 순수 흰색(\#FFFFFF) 자막만 쓰면 밝은 배경에서 글자가 묻힐 수 있으므로, 어두운 외곽선(DropShadowEffect 또는 얇은 테두리)을 함께 두면 TV 화면에서 가독성이 높아집니다.

---

*User prompt: 현재는 ATEM Mini Pro가 없어 교회에 있지*

Response: 교회에 ATEM Mini Pro가 있고 현재 집/작업실에는 PC와 일반 USB 웹캠만 있는 환경이라면, **ATEM 하드웨어 없이도 동일한 루마 키(Luma Key) 합성 메커니즘과 자막 레이아웃을 로컬 PC 모니터 1대(또는 듀얼 모니터)에서 완전히 시뮬레이션**해 볼 수 있습니다.

핵심은 **WPF 앱 안에서 웹캠 피드를 배경으로 깔고, 그 위에 자막 창(또는 오버레이 레이어)을 얹어 글자 가독성, 위치, 전환 반응성을 미리 검증**한 뒤, 현장에 가서는 모니터 출력 위치만 ATEM HDMI 입력으로 돌리는 것입니다.

### **로컬 시뮬레이션 테스트 3단계**

**1WPF에서 USB 웹캠 영상 배경 띄우기**

1\~2분

ATEM의 카메라 입력 역할을 대신할 수 있도록 WPF 창에 웹캠 라이브 영상을 배경 레이어로 띄웁니다. .NET 환경에서는 MediaCapture(Windows.Media)나 경량 라이브러리(OpenCvSharp 또는 DirectShow 래퍼)를 활용해 웹캠 프레임을 WPF Image 컨트롤에 바인딩합니다. *Verification:* 웹캠 앞에 서거나 손을 흔들었을 때 WPF 창에 라이브 화면이 끊김 없이 실시간으로 표시되어야 합니다.

**2자막 오버레이 레이어 얹기 및 특정 영역 조정**

2\~3분

웹캠 화면 위에 실제 ATEM으로 송출할 자막 레이어(SubtitleBand, 하단 마진, 폰트 크기, 외곽선)를 그대로 얹어 배치합니다.

* 텍스트 폰트 크기(약 48\~56pt), 자막 밴드 높이, 화면 하단 여백(Margin)을 실제 교회 TV 비율(16:9 1080p 기준)에 맞춰 조절합니다.  
* 글자 뒤에 검은색 외곽선이나 은은한 그림자(DropShadowEffect)를 주어, 배경 영상이 밝아져도 글자가 묻히지 않는지 확인합니다. *Verification:* 카메라 영상의 밝은 배경(흰 벽, 조명)과 어두운 배경 모두에서 자막 텍스트가 또렷하게 읽혀야 합니다.

**3현장 송출용 검은 배경 모드 분리 검증**

1\~2분

동일한 자막 UI를 단독 창(배경 \#000000, 글자 흰색)으로 분리하여 띄워봅니다.

* 보조 모니터가 있다면 해당 모니터에 전체 화면으로 띄워 경계선이나 작업표시줄이 침범하지 않는지 확인합니다.  
* 이 검은 배경 창이 교회에 가서 ATEM Mini Pro의 HDMI 입력 포트로 그대로 들어갈 화면이 됩니다. *Verification:* 창 바깥 테두리 없이 순수 블랙 배경과 자막 글자만 화면에 꽉 차게 렌더링되어야 합니다.

### **빠른 로컬 검증을 위한 WPF 프로토타입 구조**

WPF 단일 창에서 \[웹캠 프리뷰 \+ 자막 오버레이\]를 한 번에 검증할 수 있는 XAML 구조 예시입니다.

`<Window x:Class="BroadcastApp.LocalPreviewWindow"`  
        `xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"`  
        `xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"`  
        `Title="ATEM Luma Key Local Simulator"`  
        `Width="1280" Height="720"`  
        `WindowStartupLocation="CenterScreen"`  
        `Background="Black">`  
    `<Grid>`  
        `<!-- 1. ATEM 카메라 입력을 대신하는 웹캠 배경 화면 -->`  
        `<Image x:Name="WebcamPreviewImage" Stretch="UniformToFill" />`

        `<!-- 2. TV로 나갈 실제 자막 오버레이 (특정 하단 영역) -->`  
        `<Border x:Name="SubtitleBand"`  
                `VerticalAlignment="Bottom"`  
                `Margin="60,0,60,40"`  
                `Padding="20,12"`  
                `HorizontalAlignment="Center"`  
                `Background="#66000000"`   
                `CornerRadius="8">`  
            `<TextBlock x:Name="SubtitleText"`  
                       `Text="테스트 자막 문구입니다. 교회 TV 송출 시 가독성을 확인합니다."`  
                       `FontSize="36"`  
                       `FontWeight="Bold"`  
                       `Foreground="#FFFFFF"`  
                       `TextAlignment="Center">`  
                `<TextBlock.Effect>`  
                    `<DropShadowEffect Color="Black" BlurRadius="6" ShadowDepth="2" Opacity="0.9" />`  
                `</TextBlock.Effect>`  
            `</TextBlock>`  
        `</Border>`  
    `</Grid>`  
`</Window>`

### **교회 현장(ATEM) 도착 후 바로 전환하는 방법**

집에서 위와 같이 자막 배치와 폰트 가독성을 다 잡아두셨다면, 교회에 가서는 코드 수정 없이 다음 작업만 진행하시면 됩니다.

> 1. **PC HDMI 포트 ➔ ATEM Mini Pro 빈 채널(CAM 2 등) 연결**  
> 2. **윈도우 디스플레이 설정에서 디스플레이 확장 선택**  
> 3. **WPF 앱에서 SubtitleOutputWindow(배경 \#000000)를 확장 모니터 좌표로 띄우기**  
> 4. **ATEM Software Control에서 해당 채널에 Upstream Key 또는 DSK ➔ Luma Key 적용**

이렇게 준비해 두시면 교회 방송실에 도착해서 케이블을 꽂고 루마 키 버튼을 누르는 즉시 집에서 테스트했던 비율 그대로 TV 화면에 자막이 올라옵니다.

---

*User prompt: 이미 PC는 연결되어 있음 1번은 1번 카메라 2번은 2번 카메라 4번은 PC 화면 현재는 버튼을 누르면 해당 출력이 바로 나감, 각각*

Response: 이미 1번(카메라1), 2번(카메라2), 4번(PC 화면)이 연결되어 있고 버튼을 누를 때마다 단독 전환(Cut/Auto)만 되고 있다면, 케이블을 새로 꽂을 필요 없이 **4번(PC 화면)을 자막 키 소스로 두고 1번 또는 2번 카메라 위에 키잉(Luma Key)으로 겹치는 설정**만 하면 됩니다.

### **현재 배선 기준 핵심 세팅 순서**

**14번 입력에 자막 전용 화면 띄우기**

PC 디스플레이 설정

4번 채널로 들어가는 PC 화면(확장 모니터 또는 지정 영역)에 **검은색 배경(\#000000) 위에 자막 텍스트**만 띄웁니다. 평상시에는 4번 버튼을 눌러 PC 화면 전체를 송출하지 않고, 1번 또는 2번 카메라를 송출 상태로 둡니다. *Verification:* 4번을 단독으로 눌렀을 때 검은 배경과 자막이 보이고, 1번/2번을 눌렀을 때 기존 카메라 화면이 그대로 나와야 합니다.

**24번 소스를 Luma Key(Fill/Key)로 지정**

ATEM Software Control

ATEM Software Control에서 **Upstream Key 1** 또는 Downstream Key(DSK)를 열고 Key Type을 **Luma**로 맞춥니다. Fill Source와 Key Source 모두 **Input 4**로 지정한 뒤, Clip과 Gain을 조절해 검정(\#000000) 배경이 빠지고 자막만 남게 합니다. *Verification:* 키어 미리보기에서 자막 글자만 분리되고 검정 배경이 투명하게 처리되어야 합니다.

**3카메라 버튼은 그대로 두고 키어 버튼으로 자막 제어**

키어 ON / OFF 운영

기존처럼 1번·2번 버튼으로 카메라를 전환하면서, 자막을 띄울 때만 KEY 1 / DSK 1(또는 ON AIR)를 켜고 끌 수 있습니다. 4번 버튼을 직접 눌러 프로그램 화면을 통째로 바꾸지 않아도 됩니다. *Verification:* 1번이나 2번 카메라가 송출되는 상태에서 키어를 켰을 때 카메라 영상 위로 자막이 겹쳐 보이고, 껐을 때 깨끗한 카메라 화면으로 돌아와야 합니다.

### **운영 시 주의할 점**

> * **4번 버튼을 직접 누르면 전환됨:** 현재 버튼 동작이 단독 전환으로 되어 있으므로, 자막 합성 중 실수로 4 버튼을 누르면 카메라 대신 4번 PC 화면 전체가 프로그램으로 넘어가게 됩니다. 키어(KEY 1 / DSK 1\) 온오프로 자막을 제어하는 습관을 들이는 것이 안전합니다.  
> * **4번 화면에 다른 창이 겹치지 않게 하기:** 4번으로 넘어가는 PC 영역에 알림 창이나 운영자 창이 뜨면 그 부분도 루마 키 밝기 기준에 따라 함께 잡힐 수 있으므로, 자막 출력 창만 해당 영역에 고정해 두는 것이 좋습니다.

---

*User prompt: 그런데 4번도 전체 자막을 띄워야 할때가 있는데*

Response: 4번(PC 화면)이 전체 화면 자막이나 PPT·슬라이드·문구 자체로 송출되어야 하는 순간이 있다면, **4번 입력을 루마 키(Luma Key) 소스로 고정해 둔 상태에서 4번 버튼을 누를 때 자막이 두 번 겹치거나 사라지는 현상**을 피하도록 **키어(Keyer) 상태와 4번 전환을 분리해 운영**하는 것이 핵심입니다.

### **1\. 4번 전체 송출 시 충돌을 피하는 운영 원칙**

> * **4번 버튼을 누를 때는 키어(USK/DSK)를 끄거나(OFF) 키 소스를 분리:** 4번 PC 화면 자체가 전체 화면 자막·PPT·안내 화면으로 나가야 할 때 키어(Luma Key)가 켜져 있으면, 4번 화면 위에 또 한 번 키잉이 걸리거나 의도치 않은 영역이 잘릴 수 있습니다. 반대로 4번을 풀스크린(전체 자막/슬라이드)으로 내보낼 때는 키어를 끄고 **4번을 Program으로 직접 전환**하는 편이 깔끔합니다.  
> * **카메라(1번·2번)에 자막을 얹을 때만 키어 ON:** 1번 또는 2번 카메라가 송출될 때만 키어(KEY 1 / DSK 1)를 켜서 4번 입력의 자막 영역을 투명 합성합니다.

### **2\. 현장 전환 절차 (1·2번 카메라 키잉 ↔ 4번 전체 송출)**

**11번·2번 카메라 위에 자막 얹기**

카메라 송출 중

1번 또는 2번 카메라를 선택하고 ATEM Software Control(또는 스위처 키어 제어)에서 Luma Key를 활성화한 뒤, 4번 PC 화면의 자막 영역이 카메라 위에 올라오게 둡니다. *Verification:* TV 화면에 1번 또는 2번 카메라 영상과 자막이 함께 표시되어야 합니다.

**2키어(Luma Key)를 끄고 4번 화면을 전체 자막/화면으로 전환**

4번 전체 전환 전

4번 PC 화면 전체를 띄워야 할 때는 먼저 키어를 끄고, 4번 입력에 전체 자막·슬라이드 화면을 띄운 뒤 4번 버튼을 눌러 프로그램 출력으로 전환합니다. *Verification:* TV 화면에 4번 PC의 전체 자막/화면에 이중 키잉이나 잘림 없이 그대로 출력되어야 합니다.

**3카메라(1번·2번) 복귀 후 필요한 경우만 키어 ON**

다시 카메라 복귀 시

다시 1번 또는 2번 카메라로 돌아올 때 카메라 버튼을 누르고, 하단 자막 오버레이가 필요한 구간에서만 키어를 다시 켭니다. *Verification:* 카메라 영상이 정상 복귀하고, 자막 오버레이가 필요한 시점에만 깔끔하게 겹쳐 나타나야 합니다.

### **3\. WPF 앱 쪽에서 함께 맞추면 편한 구성**

WPF 자막 출력 앱에서 **하단 밴드 자막 모드**와 **전체 화면 자막/안내 모드**를 한 창이나 전환 명령으로 함께 지원하도록 만들어 두면, 4번 화면을 전체 송출로 돌릴 때 창 크기나 레이아웃을 매번 수동으로 고치지 않아도 됩니다.

> * **하단 밴드 모드:** 순수 검정(\#000000) 배경에 하단 자막 영역만 표시 → 1·2번 카메라 위 Luma Key 합성용  
> * **전체 화면 자막 모드:** 전체 화면에 큰 자막/문구 표시 → 키어 OFF 후 4번 직접 송출용

현재 4번에 띄우는 "전체 자막"이 **설교/찬양 가사 같은 큰 자막 화면**인지, **PPT/안내 슬라이드 화면**인지에 따라 WPF 전환 방식이나 ATEM 매크로/제어 흐름을 더 단순하게 맞출 수 있습니다.

---

*User prompt: 현재 집에서 이 환경를 구성하고 테스트하고 코딩 하는 방법은/ 교회에서는 간단한 설정으로 전환 할 수 있도록*

Response: 집에서 ATEM Mini Pro 하드웨어 없이 개발·검증하고 교회 현장에서는 설정 스위치 하나로 바로 운영할 수 있도록, **'로컬 시뮬레이션 모드'와 '교회 현장 송출 모드'를 하나의 WPF 구조 안에 캡슐화하는 아키텍처**로 구성합니다.

핵심은 **자막 렌더링 엔진(UI/Visual)은 하나로 유지하되, 집에서는 \[웹캠 배경 \+ 자막 합성 프리뷰 창\]으로 검증하고, 교회에서는 \[ATEM 4번 입력용 독립 검정 배경 창\]으로 모니터 좌표만 타겟팅하는 구조**입니다.

### **1\. 전체 아키텍처 및 화면 모드 정의**

> * **운영 환경 플래그 (EnvironmentMode):**  
  * HomeSimulation: 단일 모니터(또는 집 듀얼 모니터)에서 웹캠 라이브 영상을 백그라운드로 깔고, 그 위에 실제 자막 레이아웃을 얹어 시각적 마진과 가독성을 실시간 확인.  
  * **ChurchLive**: 웹캠 캡처를 끄고, ATEM 4번 포트에 할당된 보조 모니터(Screen.AllScreens의 해당 인덱스)에 순수 블랙(WindowStyle="None", Background="\#000000") 창을 풀스크린으로 투사.  
> * **자막 출력 모드 (DisplayLayoutMode):**  
  * LowerThird: 화면 하단 10\~15% 영역 밴드 자막 (교회 1·2번 카메라 위 Luma Key 합성용)  
  * FullScreen: 화면 중앙 전체 가사/성경 구절/안내문 (교회 4번 직접 송출 시 Luma Key OFF 상태용)

### **2\. 프로젝트 구성 및 핵심 C\# 구현**

외부 복잡한 프레임워크 없이 .NET 8/9 WPF 기반으로 즉시 동작 가능한 구조입니다. 웹캠 캡처는 윈도우 기본 미디어 API나 경량 래퍼를 쓸 수 있으나, 로컬 테스트 검증용으로는 프레임 제어가 가벼운 DirectShow 기반 또는 비동기 비디오 프레임 바인딩을 적용합니다.

#### **(1) 방송 상태 및 뷰모델 (BroadcastViewModel.cs)**

`using System;`  
`using System.ComponentModel;`  
`using System.Runtime.CompilerServices;`

`namespace ChurchBroadcastApp`  
`{`  
    `public enum EnvironmentMode`  
    `{`  
        `HomeSimulation, // 집: 웹캠 배경 + 자막 오버레이 시뮬레이터`  
        `ChurchLive      // 교회: ATEM 4번 포트 보조 모니터에 검은 배경 창 투사`  
    `}`

    `public enum SubtitleLayout`  
    `{`  
        `LowerThird, // 하단 밴드 자막 (ATEM 루마 키 합성용)`  
        `FullScreen  // 전체 화면 자막 (4번 직접 송출용)`  
    `}`

    `public class BroadcastViewModel : INotifyPropertyChanged`  
    `{`  
        `private EnvironmentMode _envMode = EnvironmentMode.HomeSimulation;`  
        `private SubtitleLayout _layout = SubtitleLayout.LowerThird;`  
        `private string _subtitleText = "말씀을 인용하거나 찬양 가사를 입력합니다.";`  
        `private string _speakerText = "";`

        `public EnvironmentMode EnvMode`  
        `{`  
            `get => _envMode;`  
            `set { _envMode = value; OnPropertyChanged(); }`  
        `}`

        `public SubtitleLayout Layout`  
        `{`  
            `get => _layout;`  
            `set { _layout = value; OnPropertyChanged(); }`  
        `}`

        `public string SubtitleText`  
        `{`  
            `get => _subtitleText;`  
            `set { _subtitleText = value; OnPropertyChanged(); }`  
        `}`

        `public string SpeakerText`  
        `{`  
            `get => _speakerText;`  
            `set { _speakerText = value; OnPropertyChanged(); }`  
        `}`

        `public event PropertyChangedEventHandler PropertyChanged;`  
        `private void OnPropertyChanged([CallerMemberName] string prop = null)`   
            `=> PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));`  
    `}`  
`}`

#### **(2) 공통 자막 컨트롤 (SubtitleRendererControl.xaml)**

집 시뮬레이터와 교회 송출 창 모두에서 공유할 UserControl입니다.

`<UserControl x:Class="ChurchBroadcastApp.SubtitleRendererControl"`  
             `xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"`  
             `xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"`  
             `xmlns:local="clr-namespace:ChurchBroadcastApp">`  
    `<Grid>`  
        `<!-- 1. 하단 밴드 모드 (Luma Key 최적화: 배경 완전 검정, 글자 순백색 + 블랙 섀도우) -->`  
        `<Border x:Name="LowerThirdContainer"`  
                `VerticalAlignment="Bottom"`  
                `Margin="80,0,80,60"`  
                `Padding="24,14"`  
                `Background="#000000"`  
                `CornerRadius="6"`  
                `Visibility="{Binding Layout, Converter={x:Static local:LayoutToVisibilityConverter.LowerThirdInstance}}">`  
            `<StackPanel HorizontalAlignment="Center">`  
                `<TextBlock Text="{Binding SpeakerText}"`   
                           `FontSize="22" FontWeight="SemiBold" Foreground="#FFD700"`   
                           `HorizontalAlignment="Center" Margin="0,0,0,4"`  
                           `Visibility="{Binding SpeakerText, Converter={x:Static local:StringEmptyToVisibilityConverter.Instance}}"/>`  
                `<TextBlock Text="{Binding SubtitleText}"`  
                           `FontSize="44" FontWeight="Bold" Foreground="#FFFFFF"`  
                           `TextWrapping="Wrap" TextAlignment="Center">`  
                    `<TextBlock.Effect>`  
                        `<DropShadowEffect Color="#000000" BlurRadius="6" ShadowDepth="2" Opacity="1.0" />`  
                    `</TextBlock.Effect>`  
                `</TextBlock>`  
            `</StackPanel>`  
        `</Border>`

        `<!-- 2. 전체 화면 모드 (4번 단독 송출: 가사, 성경 본문) -->`  
        `<Grid x:Name="FullScreenContainer"`  
              `Margin="120"`  
              `Visibility="{Binding Layout, Converter={x:Static local:LayoutToVisibilityConverter.FullScreenInstance}}">`  
            `<TextBlock Text="{Binding SubtitleText}"`  
                       `FontSize="52" FontWeight="Bold" Foreground="#FFFFFF"`  
                       `VerticalAlignment="Center" HorizontalAlignment="Center"`  
                       `TextWrapping="Wrap" TextAlignment="Center" LineHeight="72">`  
                `<TextBlock.Effect>`  
                    `<DropShadowEffect Color="#000000" BlurRadius="8" ShadowDepth="3" Opacity="1.0" />`  
                `</TextBlock.Effect>`  
            `</TextBlock>`  
        `</Grid>`  
    `</Grid>`  
`</UserControl>`

#### **(3) 교회 현장용 송출 윈도우 (AtemOutputWindow.xaml.cs)**

ATEM Mini Pro의 4번 입력 포트(확장 모니터)에 딱 맞춰 전체 화면으로 띄우는 윈도우입니다.

`using System;`  
`using System.Linq;`  
`using System.Windows;`  
`using System.Windows.Forms; // Windows Forms Screen 클래스 참조`

`namespace ChurchBroadcastApp`  
`{`  
    `public partial class AtemOutputWindow : Window`  
    `{`  
        `public AtemOutputWindow(BroadcastViewModel vm)`  
        `{`  
            `InitializeComponent();`  
            `DataContext = vm;`  
            `WindowStyle = WindowStyle.None;`  
            `ResizeMode = ResizeMode.NoResize;`  
            `Background = System.Windows.Media.Brushes.Black;`  
            `ShowInTaskbar = false;`  
            `Topmost = true;`  
        `}`

        `// 특정 모니터(보통 인덱스 1: ATEM 4번 포트)로 창 이동 및 풀스크린 고정`  
        `public void AttachToScreen(int targetScreenIndex)`  
        `{`  
            `var screens = Screen.AllScreens;`  
            `if (screens.Length == 0) return;`

            `var target = (targetScreenIndex >= 0 && targetScreenIndex < screens.Length)`  
                `? screens[targetScreenIndex]`  
                `: screens.FirstOrDefault(s => !s.Primary) ?? screens[0];`

            `// DPI 배율 안전 계산`  
            `var source = PresentationSource.FromVisual(this);`  
            `double dpiScaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;`  
            `double dpiScaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;`

            `WindowStartupLocation = WindowStartupLocation.Manual;`  
            `Left = target.Bounds.Left / dpiScaleX;`  
            `Top = target.Bounds.Top / dpiScaleY;`  
            `Width = target.Bounds.Width / dpiScaleX;`  
            `Height = target.Bounds.Height / dpiScaleY;`

            `Show();`  
        `}`  
    `}`  
`}`

#### **(4) 메인 제어 콘솔 창 (MainWindow.xaml.cs)**

집과 교회를 원클릭 토글하고, 웹캠 시뮬레이션을 관리하는 중앙 허브입니다.

`using System;`  
`using System.Windows;`

`namespace ChurchBroadcastApp`  
`{`  
    `public partial class MainWindow : Window`  
    `{`  
        `private readonly BroadcastViewModel _vm = new();`  
        `private AtemOutputWindow _atemWindow;`

        `public MainWindow()`  
        `{`  
            `InitializeComponent();`  
            `DataContext = _vm;`  
            `ApplyEnvironment();`  
        `}`

        `private void OnToggleEnvironmentClicked(object sender, RoutedEventArgs e)`  
        `{`  
            `_vm.EnvMode = (_vm.EnvMode == EnvironmentMode.HomeSimulation)`   
                `? EnvironmentMode.ChurchLive`   
                `: EnvironmentMode.HomeSimulation;`

            `ApplyEnvironment();`  
        `}`

        `private void ApplyEnvironment()`  
        `{`  
            `if (_vm.EnvMode == EnvironmentMode.HomeSimulation)`  
            `{`  
                `// 집 모드: 외부 송출 창 닫고, 메인 콘솔의 내부 프리뷰 활성화`  
                `_atemWindow?.Close();`  
                `_atemWindow = null;`  
                `StartLocalWebcamSimulator();`  
            `}`  
            `else`  
            `{`  
                `// 교회 모드: 웹캠 캡처 해제 후 ATEM 보조 모니터로 투사 창 실행`  
                `StopLocalWebcamSimulator();`  
                `if (_atemWindow == null)`  
                `{`  
                    `_atemWindow = new AtemOutputWindow(_vm);`  
                    `_atemWindow.AttachToScreen(1); // 1번 보조 모니터 (ATEM 4번 연결선)`  
                `}`  
            `}`  
        `}`

        `private void StartLocalWebcamSimulator()`  
        `{`  
            `// 집에서 웹캠 영상을 메인 창 내부 프리뷰 Image(WebcamPreview)에 공급하는 로직`  
            `// 예: OpenCvSharp VideoCapture 또는 DirectShow 기반 캡처 스레드 가동`  
        `}`

        `private void StopLocalWebcamSimulator()`  
        `{`  
            `// 리소스 절약 및 디바이스 잠금 해제`  
        `}`  
    `}`  
`}`

### **3\. 집에서 실전처럼 테스트하는 루틴**

> 1. **집 모니터 환경 세팅:**  
   * 듀얼 모니터가 있다면 보조 모니터를 ATEM 4번 포트로 가정한 뒤 ChurchLive 모드를 켜서 검은색 창이 완벽하게 풀스크린(작업표시줄 안 보임)으로 올라가는지 확인합니다.  
   * 단일 모니터라면 메인 창의 HomeSimulation 탭에서 웹캠 라이브 화면 위에 자막 텍스트를 입력해 봅니다.  
> 2. **루마 키 시각적 검증:**  
   * 하단 밴드의 검은색 박스(Background="\#000000")와 텍스트의 그림자(DropShadowEffect)가 적절한지 봅니다.  
   * 영상 배경이 아주 밝은 흰 벽이나 창문일 때도 글자 윤곽이 뚜렷하게 읽히는지 확인합니다.  
> 3. **레이아웃 전환 테스트:**  
   * 단축키(F1 / F2)를 바인딩하여 LowerThird(하단 자막) ↔ FullScreen(전체 가사) 모드가 즉시 전환되는지 점검합니다.

### **4\. 교회 도착 후 전환 체크리스트**

교회에 도착해서는 코드를 고칠 필요 없이 단 3단계로 끝납니다.

> 1. **HDMI 케이블 확인:** PC 보조 HDMI 출력이 ATEM Mini Pro **Input 4**에 꽂혀 있는지 확인합니다.  
> 2. **앱 실행 후 모드 전환:** 프로그램을 켜고 ChurchLive 모드를 누릅니다. (ATEM 4번 화면으로 검정 바탕의 자막 창이 풀스크린으로 넘어갑니다.)  
> 3. **ATEM 키어 한 번만 세팅:**  
   * 카메라 1번/2번 송출 시: ATEM 패널에서 **DSK 1 (또는 ON AIR)** 버튼을 눌러 자막 합성. (Input 4, Luma Key 적용)  
   * 전체 자막(찬양 가사 등) 송출 시: DSK 1을 끄고, ATEM 패널의 **4번 버튼**을 직접 눌러 풀스크린 송출.

---

*User prompt: 이미 OBS에는 자막이 나가게끔 만들어져 있어*

Response: 이미 OBS에 자막 파이프라인이 완성되어 있다면, 새로 자막 렌더러를 처음부터 만들 필요 없이 **OBS의 자막 출력을 ATEM Mini Pro 4번 입력(또는 현장 송출 경로)으로 브리지(Bridge)하는 방식**이 가장 빠르고 안전합니다.

현재 OBS에서 나오는 자막 신호를 TV와 ATEM으로 전달하는 가장 깔끔한 방법은 두 가지입니다.

### **1\. 가장 추천: OBS "전체 화면 프로젝터" ➔ ATEM 4번 포트 투사**

PC의 보조 HDMI 출력(그래픽카드 보조 포트)이 이미 ATEM Mini Pro 4번에 연결되어 있으므로, OBS 내장 기능을 그대로 활용합니다.

> 1. **검은 배경 자막 전용 씬(Scene) 또는 소스 준비:**  
   * 기존 자막 소스가 올라간 OBS 씬의 기본 배경색을 완전한 검은색(RGB 0, 0, 0)으로 둡니다.  
> 2. **보조 모니터(ATEM 4번)로 프로젝터 출력:**  
   * OBS의 해당 자막 씬(또는 프로그램 화면)을 우클릭하고 \[전체 화면 프로젝터 (미리보기/프로그램/씬)\] ➔ \[보조 모니터(ATEM 4번)\]를 선택합니다.  
   * 이렇게 하면 OBS에서 렌더링된 자막 화면이 그대로 ATEM 4번 입력으로 실시간 투사됩니다.  
> 3. **ATEM Mini Pro 루마 키 적용:**  
   * ATEM Software Control에서 DSK 또는 Upstream Key의 Key Type을 **Luma**, Source를 **Input 4**로 지정하고 ON AIR 버튼을 켜면, 1·2번 카메라 영상 위에 OBS 자막 글자만 깨끗하게 얹힙니다.  
> 4. **4번 전체 자막 송출 시:**  
   * 전체 가사/본문 화면을 OBS에서 띄우고, ATEM의 DSK를 끈 뒤 패널의 **4번 버튼**을 직접 누르면 전체 화면으로 TV에 송출됩니다.

### **2\. 가상 카메라 / NDI 대신 HDMI 프로젝터를 쓰는 이유**

> * **지연 제로(0ms에 수렴):** OBS의 가상 카메라(Virtual Camera)나 NDI를 거쳐 다시 다른 앱으로 받아서 내보내면 디코딩/인코딩 버퍼가 누적되지만, OBS '전체 화면 프로젝터'는 GPU가 디스플레이 포트로 직접 프레임을 쏘기 때문에 딜레이가 거의 발생하지 않습니다.  
> * **X32 오디오 싱크 일치:** 카메라 영상과 자막이 ATEM 하드웨어 스위처 내부에서 물리적인 HDMI 신호로 합성되므로, X32 콘솔에서 들어오는 마이크 음성과 입 모양 싱크가 틀어지지 않습니다.

### **3\. 집에서 웹캠으로 미리 테스트하는 절차**

집에서 ATEM 없이도 OBS 자막 송출 흐름을 완전히 시뮬레이션할 수 있습니다.

> 1. **OBS에 웹캠 소스 추가:** 비디오 캡처 장치로 웹캠을 추가해 교회 현장의 '카메라 1번' 역할을 맡깁니다.  
> 2. **기존 자막 소스를 웹캠 위에 배치:** 이미 만들어 두신 자막(브라우저 오버레이, 텍스트 소스, 또는 WPF 연동 윈도우 캡처 등)을 웹캠 레이어 위에 올려 봅니다.  
> 3. **듀얼 모니터가 있다면:**  
   * 자막 소스만 따로 묶은 씬을 만든 뒤, 보조 모니터에 \[전체 화면 프로젝터\]로 띄워 검은 배경에 자막만 깔끔하게 넘어가는지 확인합니다.  
> 4. **전환 반응성 확인:** 자막 문구를 넘기거나 전체 화면 모드로 바꿀 때 프로젝터 화면이 즉각 반응하는지 점검합니다.

교회 현장에서는 OBS를 켜고 **ATEM 4번으로 프로젝터만 쏴준 뒤 ATEM의 루마 키 버튼만 활성화**하면 즉시 실전 적용이 가능합니다.

---

*User prompt: 코딩은*

Response: 이미 OBS에서 자막이 나가고 있다면, C\# 코딩은 **자막을 새로 그리는 것보다 OBS의 씬 전환·자막 텍스트 갱신·프로젝터 출력 제어를 자동화하거나, 집에서 웹캠으로 리허설하고 교회에서 한 번에 전환하도록 묶어 주는 역할**에 집중하는 것이 좋습니다.

OBS WebSocket v5(obs-websocket-dotnet 등)로 OBS의 자막 씬/텍스트 소스를 제어하면서, 집(HomeTest)에서는 웹캠 프리뷰와 함께 확인하고 교회(ChurchAtem)에서는 ATEM 4번 출력용 자막 씬/전체 자막 모드로 전환하는 C\# 제어 서비스 구조입니다.

### **1\. 자막·모드 전환용 제어 모델 및 서비스 (SubtitleBridgeService.cs)**

OBS에서 자막 텍스트 소스(예: LowerThirdText, FullScreenText)와 씬(예: Sub\_LowerThird, Sub\_FullScreen)을 미리 만들어 두었다고 가정하고, C\#에서 문구 갱신과 모드 전환을 한 곳에서 호출하는 구조입니다.

`using System;`  
`using System.Threading.Tasks;`

`namespace ChurchSubtitleController`  
`{`  
    `public enum VenueMode`  
    `{`  
        `HomeWebcamTest, // 집: 웹캠 테스트 및 자막 문구·전환 검증`  
        `ChurchAtem4     // 교회: ATEM Mini Pro 4번 입력용 자막 출력`  
    `}`

    `public enum CaptionDisplayMode`  
    `{`  
        `LowerThird, // 1·2번 카메라 위 Luma Key 합성용 하단 자막`  
        `FullScreen  // 4번 직접 송출용 전체 화면 자막 (ATEM 키어 OFF 후 전환)`  
    `}`

    `public interface IObsSubtitleClient`  
    `{`  
        `Task ConnectAsync(string url, string password);`  
        `Task SetActiveSceneAsync(string sceneName);`  
        `Task SetTextAsync(string sourceName, string text);`  
        `Task OpenProjectorOnMonitorAsync(string sceneName, int monitorIndex);`  
    `}`

    `public sealed class SubtitleBridgeService`  
    `{`  
        `private readonly IObsSubtitleClient _obs;`  
        `private VenueMode _venueMode = VenueMode.HomeWebcamTest;`  
        `private CaptionDisplayMode _captionMode = CaptionDisplayMode.LowerThird;`

        `public SubtitleBridgeService(IObsSubtitleClient obs)`  
        `{`  
            `_obs = obs ?? throw new ArgumentNullException(nameof(obs));`  
        `}`

        `public VenueMode CurrentVenue => _venueMode;`  
        `public CaptionDisplayMode CurrentCaptionMode => _captionMode;`

        `public async Task SwitchVenueAsync(VenueMode targetVenue, int atemMonitorIndex = 1)`  
        `{`  
            `_venueMode = targetVenue;`

            `if (_venueMode == VenueMode.ChurchAtem4)`  
            `{`  
                `// 교회 4번 포트용 모니터에 현재 자막 씬 프로젝터를 띄움`  
                `string scene = GetSceneName(_captionMode);`  
                `await _obs.SetActiveSceneAsync(scene);`  
                `await _obs.OpenProjectorOnMonitorAsync(scene, atemMonitorIndex);`  
            `}`  
        `}`

        `public async Task SwitchCaptionModeAsync(CaptionDisplayMode targetMode, int atemMonitorIndex = 1)`  
        `{`  
            `_captionMode = targetMode;`  
            `string scene = GetSceneName(_captionMode);`

            `await _obs.SetActiveSceneAsync(scene);`

            `if (_venueMode == VenueMode.ChurchAtem4)`  
            `{`  
                `await _obs.OpenProjectorOnMonitorAsync(scene, atemMonitorIndex);`  
            `}`  
        `}`

        `public async Task PushCaptionTextAsync(string text)`  
        `{`  
            `string targetSource = _captionMode == CaptionDisplayMode.LowerThird`  
                `? "LowerThirdText"`  
                `: "FullScreenText";`

            `await _obs.SetTextAsync(targetSource, text ?? string.Empty);`  
        `}`

        `private static string GetSceneName(CaptionDisplayMode mode) =>`  
            `mode == CaptionDisplayMode.LowerThird ? "Sub_LowerThird" : "Sub_FullScreen";`  
    `}`  
`}`

### **2\. OBS WebSocket v5 연동 어댑터 골격 (ObsWebSocketAdapter.cs)**

obs-websocket-dotnet 패키지를 쓰는 경우, OBSWebsocket 인스턴스로 씬 전환과 텍스트 필터/소스 값 갱신을 연결합니다. 현장에서 OBS가 재시작될 수 있으므로 연결 상태 확인과 재연결 루프를 함께 두는 것이 안전합니다.

`using System;`  
`using System.Text.Json;`  
`using System.Threading.Tasks;`  
`using OBSWebsocketDotNet;`

`namespace ChurchSubtitleController`  
`{`  
    `public sealed class ObsWebSocketAdapter : IObsSubtitleClient, IDisposable`  
    `{`  
        `private readonly OBSWebsocket _client = new();`

        `public bool IsConnected => _client.IsConnected;`

        `public Task ConnectAsync(string url, string password)`  
        `{`  
            `if (_client.IsConnected)`  
                `return Task.CompletedTask;`

            `_client.ConnectAsync(url, password);`  
            `return Task.CompletedTask;`  
        `}`

        `public Task SetActiveSceneAsync(string sceneName)`  
        `{`  
            `if (_client.IsConnected && !string.IsNullOrWhiteSpace(sceneName))`  
            `{`  
                `_client.SetCurrentProgramScene(sceneName);`  
            `}`  
            `return Task.CompletedTask;`  
        `}`

        `public Task SetTextAsync(string sourceName, string text)`  
        `{`  
            `if (!_client.IsConnected || string.IsNullOrWhiteSpace(sourceName))`  
                `return Task.CompletedTask;`

            `// OBS 텍스트 소스(GDI+ / FreeType 2)의 inputSettings 중 text 갱신`  
            `var settings = new JsonObjectWrapper()`  
                `.Add("text", text);`

            `_client.SetInputSettings(sourceName, settings.ToJsonElement());`  
            `return Task.CompletedTask;`  
        `}`

        `public Task OpenProjectorOnMonitorAsync(string sceneName, int monitorIndex)`  
        `{`  
            `if (_client.IsConnected && !string.IsNullOrWhiteSpace(sceneName))`  
            `{`  
                `// obs-websocket v5 요청: OpenSourceProjector / OpenVideoMixProjector 등 버전별 메서드 확인`  
                `_client.OpenSourceProjector(sceneName, monitorIndex, null);`  
            `}`  
            `return Task.CompletedTask;`  
        `}`

        `public void Dispose()`  
        `{`  
            `if (_client.IsConnected)`  
            `{`  
                `_client.Disconnect();`  
            `}`  
        `}`

        `private sealed class JsonObjectWrapper`  
        `{`  
            `private readonly System.Collections.Generic.Dictionary<string, object?> _dict = new();`

            `public JsonObjectWrapper Add(string key, object? value)`  
            `{`  
                `_dict[key] = value;`  
                `return this;`  
            `}`

            `public JsonElement ToJsonElement()`  
            `{`  
                `string json = JsonSerializer.Serialize(_dict);`  
                `using var doc = JsonDocument.Parse(json);`  
                `return doc.RootElement.Clone();`  
            `}`  
        `}`  
    `}`  
`}`

### **3\. 집 테스트 vs 교회 운영에서 코딩 포인트**

> * **집(HomeWebcamTest):** OBS에 웹캠 소스를 카메라 1번 대용으로 올리고, WPF 앱에서는 자막 텍스트 입력·단축키 전환(LowerThird ↔ FullScreen)과 SubtitleBridgeService 호출만 테스트합니다. 실제 ATEM 프로젝터 모니터 좌표(atemMonitorIndex)는 설정값(appsettings.json 등)으로 빼 두면 교회 PC에 옮겼을 때 코드 수정 없이 인덱스만 바꿀 수 있습니다.  
> * **교회(ChurchAtem4):** LowerThird 모드일 때는 ATEM에서 1·2번 카메라 \+ 4번 Luma Key를 켜 두고, FullScreen 모드로 넘어갈 때는 OBS에서 전체 화면 자막 씬으로 바꾼 뒤 ATEM 키어를 끄고 4번 버튼으로 전환하는 흐름을 운영 체크리스트로 함께 가져가면 실수를 줄일 수 있습니다.

현재 자막 텍스트가 OBS 텍스트 소스(GDI+/FreeType2)로 들어가 있는지, 아니면 OBS 브라우저 소스(HTML/로컬 웹)로 들어가 있는지에 따라 텍스트를 넘기는 코드(SetInputSettings vs 웹소켓/파일/로컬 엔드포인트)를 바로 맞출 수 있습니다.

---

*User prompt: 설정을 하면 바로 전환되게 하고 싶은데*

Response: 설정을 바꾸는 즉시 UI 재시작이나 수동 조작 없이 **\[집 테스트 모드 ↔ 교회 송출 모드\]** 및 \[하단 밴드 ↔ 전체 자막\]이 실시간 반영되도록 만드는 C\# WPF 구현 코드입니다.

설정 클래스(AppSettings)를 변경하면 이벤트가 발생하고, 이를 구독한 VenueManager가 **OBS 씬 변경, 프로젝터 창 재배치, 로컬 프리뷰 토글**을 즉각 단일 트랜잭션으로 실행합니다.

### **1\. 반응형 설정 모델 (BroadcastSettings.cs)**

설정 값이 바뀌면 SettingChanged 이벤트가 즉시 발생해 수신 측에 알립니다.

`using System;`  
`using System.ComponentModel;`  
`using System.IO;`  
`using System.Runtime.CompilerServices;`  
`using System.Text.Json;`

`namespace ChurchBroadcastApp`  
`{`  
    `public enum EnvironmentTarget`  
    `{`  
        `HomeSimulation, // 집: OBS 웹캠 씬 모니터링 / 로컬 프리뷰`  
        `ChurchAtem      // 교회: ATEM 4번 입력(보조 모니터)으로 전체 화면 프로젝터 투사`  
    `}`

    `public enum SubtitleLayoutType`  
    `{`  
        `LowerThird, // 하단 밴드 (ATEM 1·2번 카메라 루마 키 합성용)`  
        `FullScreen  // 전체 화면 (ATEM 키어 OFF 후 4번 직접 송출용)`  
    `}`

    `public class BroadcastSettings : INotifyPropertyChanged`  
    `{`  
        `private static readonly string ConfigPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "broadcast_settings.json");`

        `private EnvironmentTarget _targetEnv = EnvironmentTarget.HomeSimulation;`  
        `private SubtitleLayoutType _activeLayout = SubtitleLayoutType.LowerThird;`  
        `private int _atemMonitorIndex = 1; // 0: 주 모니터, 1: ATEM 4번 연결 보조 모니터`  
        `private string _obsWsUrl = "ws://127.0.0.1:4455";`  
        `private string _obsWsPassword = "";`

        `public event Action<string> SettingChanged;`

        `public EnvironmentTarget TargetEnv`  
        `{`  
            `get => _targetEnv;`  
            `set => SetField(ref _targetEnv, value);`  
        `}`

        `public SubtitleLayoutType ActiveLayout`  
        `{`  
            `get => _activeLayout;`  
            `set => SetField(ref _activeLayout, value);`  
        `}`

        `public int AtemMonitorIndex`  
        `{`  
            `get => _atemMonitorIndex;`  
            `set => SetField(ref _atemMonitorIndex, value);`  
        `}`

        `public string ObsWsUrl`  
        `{`  
            `get => _obsWsUrl;`  
            `set => SetField(ref _obsWsUrl, value);`  
        `}`

        `public string ObsWsPassword`  
        `{`  
            `get => _obsWsPassword;`  
            `set => SetField(ref _obsWsPassword, value);`  
        `}`

        `private void SetField<T>(ref T field, T value, [CallerMemberName] string propName = null)`  
        `{`  
            `if (Equals(field, value)) return;`  
            `field = value;`  
            `OnPropertyChanged(propName);`  
            `SettingChanged?.Invoke(propName);`  
            `Save();`  
        `}`

        `public event PropertyChangedEventHandler PropertyChanged;`  
        `protected void OnPropertyChanged([CallerMemberName] string propName = null) =>`  
            `PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propName));`

        `public void Save()`  
        `{`  
            `try`  
            `{`  
                `string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });`  
                `File.WriteAllText(ConfigPath, json);`  
            `}`  
            `catch { /* 로그 처리 */ }`  
        `}`

        `public static BroadcastSettings Load()`  
        `{`  
            `try`  
            `{`  
                `if (File.Exists(ConfigPath))`  
                `{`  
                    `string json = File.ReadAllText(ConfigPath);`  
                    `return JsonSerializer.Deserialize<BroadcastSettings>(json) ?? new BroadcastSettings();`  
                `}`  
            `}`  
            `catch { /* 기본값 폴백 */ }`  
            `return new BroadcastSettings();`  
        `}`  
    `}`  
`}`

### **2\. 즉시 전환 조정자 (VenueTransitionCoordinator.cs)**

설정이 바뀌는 즉시 OBS WebSocket 명령을 날려 씬을 교체하고 프로젝터를 타겟 모니터로 이동시킵니다.

`using System;`  
`using System.Threading.Tasks;`  
`using System.Windows;`  
`using OBSWebsocketDotNet;`

`namespace ChurchBroadcastApp`  
`{`  
    `public sealed class VenueTransitionCoordinator : IDisposable`  
    `{`  
        `private readonly BroadcastSettings _settings;`  
        `private readonly OBSWebsocket _obs = new();`  
        `private bool _isConnecting;`

        `public VenueTransitionCoordinator(BroadcastSettings settings)`  
        `{`  
            `_settings = settings ?? throw new ArgumentNullException(nameof(settings));`  
            `_settings.SettingChanged += OnSettingChanged;`  
        `}`

        `public async Task InitializeAsync()`  
        `{`  
            `await EnsureConnectedAsync();`  
            `await ApplyCurrentConfigurationAsync();`  
        `}`

        `private async void OnSettingChanged(string propName)`  
        `{`  
            `// 속성이 바뀌는 즉시 백그라운드에서 OBS 및 디스플레이 동기화`  
            `if (propName == nameof(BroadcastSettings.TargetEnv) ||`  
                `propName == nameof(BroadcastSettings.ActiveLayout) ||`  
                `propName == nameof(BroadcastSettings.AtemMonitorIndex))`  
            `{`  
                `await ApplyCurrentConfigurationAsync();`  
            `}`  
        `}`

        `public async Task ApplyCurrentConfigurationAsync()`  
        `{`  
            `if (!_obs.IsConnected)`  
            `{`  
                `await EnsureConnectedAsync();`  
                `if (!_obs.IsConnected) return;`  
            `}`

            `string targetScene = ResolveSceneName(_settings.ActiveLayout, _settings.TargetEnv);`

            `Application.Current.Dispatcher.Invoke(() =>`  
            `{`  
                `// 1. OBS 프로그램 씬 즉시 전환`  
                `_obs.SetCurrentProgramScene(targetScene);`

                `// 2. 환경에 따른 프로젝터 투사 전환`  
                `if (_settings.TargetEnv == EnvironmentTarget.ChurchAtem)`  
                `{`  
                    `// 교회: ATEM 4번 포트(지정 보조 모니터)로 전체 화면 프로젝터 투사`  
                    `_obs.OpenSourceProjector(targetScene, _settings.AtemMonitorIndex, null);`  
                `}`  
                `else`  
                `{`  
                    `// 집: 모니터 투사가 필요 없으면 주 모니터 창 모드 프리뷰로 전환하거나 닫기`  
                    `// (집에서는 OBS 자체 UI 또는 메인 창 프리뷰로 확인)`  
                `}`  
            `});`  
        `}`

        `public async Task UpdateSubtitleTextAsync(string text)`  
        `{`  
            `if (!_obs.IsConnected) return;`

            `string sourceName = _settings.ActiveLayout == SubtitleLayoutType.LowerThird`  
                `? "LowerThirdText"`  
                `: "FullScreenText";`

            `// OBS 텍스트 소스 갱신 (GDI+ 기준)`  
            `var settings = new Newtonsoft.Json.Linq.JObject`  
            `{`  
                `["text"] = text ?? string.Empty`  
            `};`

            `await Task.Run(() => _obs.SetInputSettings(sourceName, settings));`  
        `}`

        `private string ResolveSceneName(SubtitleLayoutType layout, EnvironmentTarget env)`  
        `{`  
            `// 집 테스트용 웹캠 합성 씬 vs 순수 검은 배경 자막 씬 구분 가능`  
            `return layout switch`  
            `{`  
                `SubtitleLayoutType.LowerThird => (env == EnvironmentTarget.HomeSimulation)`   
                    `? "Home_Webcam_LowerThird"`   
                    `: "Atem_Sub_LowerThird",`  
                `SubtitleLayoutType.FullScreen => "Atem_Sub_FullScreen",`  
                `_ => "Atem_Sub_LowerThird"`  
            `};`  
        `}`

        `private async Task EnsureConnectedAsync()`  
        `{`  
            `if (_obs.IsConnected || _isConnecting) return;`  
            `_isConnecting = true;`

            `try`  
            `{`  
                `await Task.Run(() => _obs.ConnectAsync(_settings.ObsWsUrl, _settings.ObsWsPassword));`  
            `}`  
            `catch`  
            `{`  
                `// 연결 실패 시 예외 억제 및 재시도 플래그 해제`  
            `}`  
            `finally`  
            `{`  
                `_isConnecting = false;`  
            `}`  
        `}`

        `public void Dispose()`  
        `{`  
            `_settings.SettingChanged -= OnSettingChanged;`  
            `if (_obs.IsConnected) _obs.Disconnect();`  
        `}`  
    `}`  
`}`

### **3\. WPF 원클릭 토글 UI (MainWindow.xaml & MainWindow.xaml.cs)**

라디오 버튼이나 토글 스위치를 클릭하면 별도의 저장 버튼 없이 바인딩을 통해 즉시 설정 모델과 OBS에 반영됩니다.

#### **XAML**

`<Window x:Class="ChurchBroadcastApp.MainWindow"`  
        `xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"`  
        `xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"`  
        `xmlns:local="clr-namespace:ChurchBroadcastApp"`  
        `Title="교회 자막 제어 콘솔" Height="380" Width="640"`  
        `WindowStartupLocation="CenterScreen">`  
    `<Window.Resources>`  
        `<!-- 열거형 불리언 변환기 등록 -->`  
        `<local:EnumToBooleanConverter x:Key="EnumConverter" />`  
    `</Window.Resources>`

    `<Grid Margin="20">`  
        `<Grid.RowDefinitions>`  
            `<RowDefinition Height="Auto"/>`  
            `<RowDefinition Height="Auto"/>`  
            `<RowDefinition Height="*"/>`  
            `<RowDefinition Height="Auto"/>`  
        `</Grid.RowDefinitions>`

        `<!-- 1. 환경 즉시 전환 -->`  
        `<GroupBox Header="실행 환경 (원클릭 즉시 전환)" Grid.Row="0" Margin="0,0,0,15" Padding="10">`  
            `<StackPanel Orientation="Horizontal">`  
                `<RadioButton Content="🏠 집 (웹캠 테스트 모드)" Margin="0,0,30,0" FontWeight="Bold"`  
                             `IsChecked="{Binding Settings.TargetEnv, Converter={StaticResource EnumConverter}, ConverterParameter={x:Static local:EnvironmentTarget.HomeSimulation}}"/>`  
                `<RadioButton Content="⛪ 교회 (ATEM Mini Pro 4번 송출)" FontWeight="Bold"`  
                             `IsChecked="{Binding Settings.TargetEnv, Converter={StaticResource EnumConverter}, ConverterParameter={x:Static local:EnvironmentTarget.ChurchAtem}}"/>`  
            `</StackPanel>`  
        `</GroupBox>`

        `<!-- 2. 자막 레이아웃 즉시 전환 -->`  
        `<GroupBox Header="자막 모드" Grid.Row="1" Margin="0,0,0,15" Padding="10">`  
            `<StackPanel Orientation="Horizontal">`  
                `<RadioButton Content="하단 밴드 (카메라 1·2번 루마 키)" Margin="0,0,30,0"`  
                             `IsChecked="{Binding Settings.ActiveLayout, Converter={StaticResource EnumConverter}, ConverterParameter={x:Static local:SubtitleLayoutType.LowerThird}}"/>`  
                `<RadioButton Content="전체 화면 (가사/본문, 키어 OFF)"`  
                             `IsChecked="{Binding Settings.ActiveLayout, Converter={StaticResource EnumConverter}, ConverterParameter={x:Static local:SubtitleLayoutType.FullScreen}}"/>`  
            `</StackPanel>`  
        `</GroupBox>`

        `<!-- 3. 실시간 자막 입력 -->`  
        `<TextBox x:Name="SubtitleInputBox" Grid.Row="2" Margin="0,0,0,10"`  
                 `TextWrapping="Wrap" AcceptsReturn="True" FontSize="18" Padding="10"`  
                 `TextChanged="OnSubtitleInputChanged"/>`

        `<TextBlock Grid.Row="3" Text="* 환경 또는 자막 모드를 누르면 OBS 및 ATEM 프로젝터 화면이 즉시 전환됩니다."`  
                   `Foreground="Gray" FontSize="12"/>`  
    `</Grid>`  
`</Window>`

#### **Code-Behind**

`using System.Windows;`  
`using System.Windows.Controls;`

`namespace ChurchBroadcastApp`  
`{`  
    `public partial class MainWindow : Window`  
    `{`  
        `public BroadcastSettings Settings { get; }`  
        `private readonly VenueTransitionCoordinator _coordinator;`

        `public MainWindow()`  
        `{`  
            `InitializeComponent();`  
            `Settings = BroadcastSettings.Load();`  
            `_coordinator = new VenueTransitionCoordinator(Settings);`

            `DataContext = this;`  
            `Loaded += async (s, e) => await _coordinator.InitializeAsync();`  
            `Closing += (s, e) => _coordinator.Dispose();`  
        `}`

        `private async void OnSubtitleInputChanged(object sender, TextChangedEventArgs e)`  
        `{`  
            `if (sender is TextBox tb)`  
            `{`  
                `await _coordinator.UpdateSubtitleTextAsync(tb.Text);`  
            `}`  
        `}`  
    `}`  
`}`

### **4\. 전환 동작 메커니즘**

> 1. **집에서 실행 시:**  
   * 라디오 버튼 **\[집\]** 선택 상태.  
   * ActiveLayout에 따라 OBS의 Home\_Webcam\_LowerThird 씬으로 자동 전환되어 웹캠 영상 위에 자막이 올라간 상태로 즉시 테스트 가능합니다.  
> 2. **교회 도착 후:**  
   * 앱을 켜고 라디오 버튼 **\[교회\]** 클릭.  
   * 클릭 즉시 OBS가 Atem\_Sub\_LowerThird 씬(순수 검정 바탕에 자막만 있는 화면)으로 바뀌고, 설정된 보조 모니터(AtemMonitorIndex \= 1, ATEM 4번 포트)로 전체 화면 프로젝터가 자동 투사됩니다.  
> 3. **설교/찬양 중 전체 가사 송출 시:**  
   * **\[전체 화면\]** 라디오 버튼 클릭 ➔ OBS 씬이 Atem\_Sub\_FullScreen으로 즉시 변경되고 프로젝터 화면도 즉각 전환됩니다.

---

(그림 생략)
