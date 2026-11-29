# ATEM Mini Pro 카메라 전환 단추 4개

## Why

사용자 요청(2026-11-28): ATEM Mini Pro는 이미 방송 신호 경로에 연결되어 있다. 앱에서 카메라 입력을 고르고 싶다. 단추 4개. 자막 이식(a047) 뒤의 별도 변경으로 한다.

지금은 카메라를 바꾸려면 운영자가 ATEM 본체의 단추를 누르거나 ATEM Software Control로 가야 한다. 예배 중 운영자는 본창에서 손을 떼지 않고 카메라를 바꾸고 싶다.

사용자 흐름: 예배 중 송출 운영(찬양·설교 사이의 카메라 전환).

## 사용자가 정한 것 (2026-11-29)

- ATEM Mini Pro는 방송 PC에 **USB로만** 연결되어 있다. **USB와 이더넷을 둘 다 지원한다**: ATEM의 주소를 넣으면 이더넷으로, 넣지 않으면 USB로 붙는다.
- **Axicultus(WPF)와 Axicultuss(WinForms) 둘 다** 지원한다. 앱, OBS, ATEM은 같은 PC(방송 PC)에 있다.
- 방송 PC에 ATEM Software Control이 설치되어 있다. 예배 중에 켜 둘 때도 있고 안 켤 때도 있다.
- 단추는 라이브 뷰(송출 칸) 쪽에 둔다. 자리는 알맞게 정한다.
- 누르면 바로 바뀌는 컷이다.
- 단추 이름은 "카메라 1"~"카메라 4"다.

## What Changes

- 두 앱의 송출 칸 쪽에 카메라 단추 4개를 둔다(ATEM의 입력 1~4). 누르면 ATEM의 프로그램 출력이 그 입력으로 바로 바뀐다(컷).
- 지금 나가는 입력의 단추가 표시된다. ATEM 본체나 ATEM Software Control에서 바꿔도 따라간다.
- 연결 방법 둘:
  - **이더넷**: ATEM의 주소(IP)를 넣으면 네트워크로 제어한다.
  - **USB**: 주소를 비워 두면 Blackmagic 공식 SDK(ATEM Software Control과 함께 설치된다)로 USB를 통해 제어한다.
- 연결되어 있지 않으면 단추는 꺼져 있고 이유가 보인다. 연결은 스스로 다시 시도한다. ATEM이 없거나 연결이 끊겨도 본창과 송출은 영향을 받지 않는다.
- ATEM의 주소(또는 USB)는 한 번 정하면 저장된다.

## Non-goals

- 전환 효과(오토·디졸브), 미리보기 버스, 키어·화면 속 화면, 오디오, 녹화·스트리밍 제어, 매크로.
- ATEM Software Control을 대신하는 것. ATEM의 설정은 그 프로그램에서 한다.
- 입력이 4개보다 많은 스위처의 다섯째 이후 입력, 여러 대의 스위처.
- 단축키(필요해지면 따로 넣는다. 지금 두 앱의 키는 건드리지 않는다).
- ATEM에 붙인 입력 이름을 읽어 보여 주기.
- OBS 씬 전환(자막 탭의 씬 단추가 이미 한다).

## 조사한 것 (2026-11-29, 웹 검색. Phase 0에서 다시 확인한다)

- 공식 SDK 설명서(ATEM Switchers SDK, 2025-12): `IBMDSwitcherDiscovery::ConnectTo`에 주소를 비워 주면 USB로만 붙는다. 주소를 주고 네트워크 연결이 실패하면 USB로 붙기를 시도한다. 연결은 동기 호출이고 몇 초 걸릴 수 있다.
- 네트워크로 붙는 다른 프로그램·라이브러리(Bitfocus Companion, `atem-connection`, 그 C# 포팅인 `AtemSharp`, `LibAtem`)는 USB로는 붙지 못한다. 이더넷이 있어야 한다(UDP 9910).
- ATEM Software Control은 USB로도 붙는다. USB 제어와 USB 웹캠 출력은 한 PC에서 같이 쓸 수 있다.
- 확인하지 못한 것: ATEM Software Control이 USB로 붙어 있는 동안 다른 프로그램도 SDK로 USB에 붙을 수 있는지, 방송 PC에 설치된 ATEM Software Control의 버전.
- .NET 쪽 후보: `AtemSharp`(NuGet 0.3.0, 의존성 없음), `LibAtem`(LGPL), 필요한 부분만 직접 구현. Phase 0에서 라이선스·크기·시험 가능성을 견줘 정한다.

## Impact

- 영향: 새 공용 프로젝트(ATEM 연결과 카메라 단추), 두 앱의 본창(단추를 놓는 곳과 연결 설정), 설정 파일(ATEM 주소), 테스트. 쇼 창과 송출 로직은 바꾸지 않는다.
- 시험: 이 개발 PC에는 ATEM도 ATEM Software Control도 없다. 이더넷 쪽은 가짜 장치로 테스트한다. **USB 쪽과 실제 전환은 방송 PC에서 사람이 확인해야 한다.**
- 배포: USB로 쓰려면 방송 PC에 ATEM Software Control(공식 SDK의 COM 구성 요소)이 설치되어 있어야 한다(이미 있다). 없어도 앱은 평소대로 뜨고 단추만 꺼져 있다.

## Capabilities

### New Capabilities

- `atem-camera-switch`: 두 앱의 본창에서 ATEM의 프로그램 입력을 고르는 단추.
