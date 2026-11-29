전제: a047이 보관되어 있다(`feat/a047-winforms-camera-captions`의 HEAD). 한 번에 한 묶음만 코드를 고친다. 이 개발 PC에는 ATEM과 Blackmagic 소프트웨어가 없다.

## Phase 0. 조사와 기준 (코드를 고치지 않는다)

- [x] 0.1 브랜치 `feat/a052-atem-camera-buttons`. Debug 빌드와 `dotnet test Axicultus.sln` 결과 기록
- [x] 0.2 네트워크 구현의 선택지 견주기: `AtemSharp`(라이선스, 대상 프레임워크, 유지 상태, 프로그램 입력 바꾸기와 상태 읽기의 호출, 넣는 크기, 가짜 장치로 시험하는 방법), `LibAtem`(LGPL이라 제외. 확인만), 필요한 부분만 직접 구현(연결 악수, 확인 응답·다시 보내기, 프로그램 입력 명령과 상태: 규모와 참고할 공개 문서·구현). 권고와 근거
- [x] 0.3 USB(공식 SDK): `ConnectTo`의 주소 규칙, 필요한 인터페이스(찾기, 스위처, 믹스 이펙트 블록, 프로그램 입력 속성, 바뀜 알림)와 그 정의를 얻을 곳(SDK의 IDL: 내려받는 조건과 라이선스), 버전이 다른 설치본에서의 동작, COM 스레드 규칙, 연결이 실패하는 경우의 오류 값
- [x] 0.4 두 앱에서 단추를 놓을 자리: 송출 칸 위 탭 줄의 구조와 남는 폭(Axicultus `MainWindow`, Axicultuss `FrmMain.Captions.cs`), 자막이 시작에 실패했을 때의 Axicultuss, 좁은 폭. 그림이나 치수로 보고
- [x] 0.5 design 1·2의 사실 대조와 고칠 점
- DoD: 총괄이 0.2~0.4의 보고로 design 2.2(네트워크 구현), 2.5(자리), 2.6(쓰지 않음일 때 보이기)을 확정한다.
- Constraints: 사용자의 이름·메일·프로젝트 이름을 외부 사이트의 양식에 넣지 않는다. 가입이나 양식이 필요한 내려받기는 하지 않고 보고한다.

## Phase 1. 연결 (공용 프로젝트, 화면 없음)

- [x] 1.1 실패하는 테스트 먼저: 가짜 장치(UDP)에 붙기, 프로그램 입력 읽기, 바꾸기(`CPgI`), 장치가 바꾼 것 따라가기, 끊김과 다시 붙기(기다리던 보내기는 실패로 끝남), 응답 없는 주소(취소되고, 닫은 뒤에는 아무것도 보내지 않음), 닫기, 패킷 번호가 32768에서 도는 경계, 길이가 잘못된 명령, 10054 예외
- [x] 1.2 `Axicultus.Atem` 프로젝트와 연결 인터페이스, 네트워크 구현(design 2.2: 직접 구현, 출처 표시)
- [x] 1.3 USB 구현(COM, design 2.2: 손으로 적은 선언과 Blackmagic의 허락 문구). 실패 이유 셋(찾을 수 없음, 버전이 맞지 않음, SDK가 준 이유), 시간 제한과 뒤늦은 성공 놓기, 끊긴 뒤 스스로 다시 붙지 않음, 객체 놓기. COM 없이 볼 수 있는 부분(이 PC에는 COM이 없다: 찾을 수 없을 때의 동작, 상태 전이)을 테스트
- [x] 1.4 설정 파일(`atem.json`: 쓰지 않음·USB·주소), 망가진 파일
- DoD: Debug·Release 빌드 오류 0, 전체 테스트 통과, 기존 프로젝트 변경 없음(솔루션에 프로젝트 추가만)

## Phase 2. 단추 화면과 두 앱

- [x] 2.1 실패하는 테스트 먼저: 단추 화면의 상태(연결 안 됨이면 꺼짐과 이유, 지금 입력 표시, 누르면 명령이 가고 표시는 장치의 알림 뒤에 바뀜)
- [x] 2.2 카메라 단추 컨트롤과 연결 설정 창
- [x] 2.3 Axicultus에 놓기
- [x] 2.4 Axicultuss에 놓기(`FrmMain.Atem.cs`, design 2.5. 디스패처 예외 처리기는 옮기지 않는다: design 2.7), 닫을 때 정리
- [x] 2.5 하네스: 두 앱에서 단추가 보이고 꺼져 있는지, 그림
- Tests: 2.1, 두 하네스의 `captiontab`, 기존 키와 송출 칸 동작이 그대로인지
- DoD: 하네스 통과, 실제 폴더 unchanged, 전체 테스트 통과, 쇼 창·송출 로직·`FrmMain.Designer.cs` 변경 없음

## Phase 3. 리뷰와 기록

- [x] 3.1 묶음(Phase 1, 2)마다 적대적 리뷰(구현자와 다른 에이전트) 지적 사항 처리
- [x] 3.2 묶음마다 `/code-review`
- [x] 3.3 총괄 완료 검증(그림 포함)과 "검증 결과" 기록. 사람이 확인할 것(design 3)을 방송 PC에서 따라 할 수 있는 순서로 적기
- [x] 3.4 커밋·푸시, 아카이브(새 `openspec/specs/atem-camera-switch/spec.md`)

## 검증 결과

(구현 뒤 기록)

### Phase 0 (2026-11-29, 조사 담당. 자세한 근거는 총괄에게 보낸 보고)

- 0.1 기준: 브랜치 `feat/a052-atem-camera-buttons`(ccdf0aa에서). Debug 빌드 오류 0, 경고 39(모두 NU1701·NU1510·NU1902·NETSDK1137 복원·SDK 경고). 테스트: Analyzers.Tests 20 통과, Axicultuss.Tests 591 통과/2 건너뜀, Axicultus.Tests 3900 통과/22 건너뜀.
- 0.2 네트워크: `AtemSharp` 0.3.0(MIT, net9.0, 의존성 없음, DLL 436 KB)은 상태 바뀜 알림이 없고(공개 이벤트 없음), 가짜 장치로 돌려 본 결과 응답 없는 주소에서 연결이 취소되지 않고 버린 뒤에도 매초 연결 요청을 보내며, 장치가 7초 끊겼다 돌아와도 상태가 "연결됨"인 채 명령이 끝나지 않았다. `LibAtem`은 LGPL-3.0(제외). 권고: 필요한 부분만 직접 구현(약 400~500줄, `atem-connection` MIT를 참고), 테스트는 테스트 안의 가짜 UDP 장치(약 150~250줄).
- 0.3 USB: 설명서(2026-11판) `ConnectTo`: 주소가 비면 USB만, 주소가 응답 없으면 USB로 넘어감(공개 기록에서 2.3~2.8초 뒤 USB로 붙음), 동기 호출. SDK 내려받기는 가입 양식 뒤(받지 않음). 공개 IDL(SDK 8.5대, Blackmagic의 Boost식 허락 문구)과 8.6.1 TLB에서 필요한 IID·순서를 확인. 10.2.1에도 같은 순서의 옛 인터페이스(`_v8_10`, `_v9_8_3`)가 있음(이름 기준). USB는 한 번에 한 프로그램만 제어한다는 공개 보고가 있음(나중에 붙은 쪽이 가져감): 방송 PC에서 확인 필요.
- 0.4 자리: 탭 줄 오른쪽에는 자막 송출 스위치(약 200 DIP)가 있어, WPF 기본 창(송출 칸 약 440 DIP)이나 최소 폭(240 DIP)에서는 단추 4개(약 330 DIP)가 들어가지 않는다. 권고: 탭 줄 바로 아래에 자막과 따로인 한 줄(약 34 DIP).
- 0.5 design 1의 "자막 시작 실패 시 디스패처 처리기가 없다"는 틀림(처리기는 `StartCaptions` 첫 줄에서 걸리고 폼이 닫힐 때까지 남는다).
- 총괄 확정(2026-11-29): design 2.2 네트워크는 직접 구현, USB는 손으로 적은 선언(8.5~8.6.1 묶음). 2.3 USB는 끊긴 뒤 스스로 다시 붙지 않는다(ATEM Software Control과 서로 빼앗지 않게). 2.5 탭 줄 아래의 따로인 한 줄. 2.6 "쓰지 않음"일 때도 줄은 보인다. 2.7 처리기는 옮기지 않는다. design 1의 틀린 문장과 설정 폴더를 고쳤고, spec에 "버전이 맞지 않는 SDK", "USB 연결이 끊김"을 더했다.

### Phase 1 (2026-11-29, 구현 담당)

- 1.1 테스트를 먼저 썼다(`Axicultus.Tests/Atem/`, 110개). 구현 없이(메서드는 `NotImplementedException`, COM 인터페이스는 빈 선언) 빌드해 돌린 결과: 107개 모두 실패, 통과 0. 이유는 모두 "구현 없음"이거나 선언 순서·서명 불일치였다(뒤에 처리기 예외 1개, 숫자 mode 1개, 콜백 CCW 1개를 더했다). 10054 테스트는 수정을 빼고(`SIO_UDP_CONNRESET` 끄기와 10054 잡기를 지우고) 돌려 실패함을 확인했다(받기 루프가 끝나 확인 응답을 읽지 못하고 보내기가 `false`).
- 가짜 장치(`FakeAtem`, 루프백·임시 포트): 실제 기록처럼 인사의 세션으로 악수 확인을 받고 그 뒤에는 스위처의 세션만 받는다. 침묵, 받은 패킷 버리기, 확인 보류, 다시 보내기 요청, 세션 다시 시작(재부팅), 포트 닫기·다시 열기(ICMP → 10054), 스스로 입력 바꾸기, 잘못된 명령 보내기, 확인 받지 못한 패킷 다시 보내기. 실제 ATEM Mini의 연결 기록(데이터그램 10개)을 그대로 다시 보내는 모드도 있다.
- 1.2 네트워크: 연결·입력 읽기·`CPgI` 바이트(`00 00 00 03`)·표시는 `PrgI` 뒤에만 바뀜·본체에서 바꾼 것 따라가기·카메라가 아닌 입력은 0·M/E 0만·길이 8 미만/0/패킷보다 긴 명령에서 그 패킷의 해석 중단·다시 보내기·다시 보내기 요청·없는 번호의 다시 보내기 요청은 다시 시작·10번 뒤 포기하고 번호를 1부터·침묵 → 끊김 → 다시 붙음(기다리던 보내기 `false`)·스위처 재부팅·"다시 연결"·응답 없는 주소(닫은 뒤 가짜 장치가 받는 수가 그대로)·모든 상태에서 닫기·두 쪽 패킷 번호가 32768에서 도는 경계(한 번의 확인 0이 32766·32767·0을 덮음)·실제 연결 기록·10054·IPv4가 아닌 주소·처리기 예외.
- 1.3 USB: 대역(`IUsbSdk`)으로 연결·입력·콜백·보내기·모든 SDK 호출이 한 MTA 스레드(콜백 스레드가 아님)·끊긴 뒤 스스로 다시 붙지 않음과 "다시 연결"·장치가 답하지 않으면 다시 시도·다른 실패는 다시 시도하지 않음·시간 초과와 뒤늦은 성공 놓기·시간 초과 뒤 다시 시도·연결 중/연결됨에서 닫기(기다리던 보내기 `false`, 닫은 뒤 보내지 않음)·SDK 예외. 실제 COM: 이 PC(SDK 없음)에서 `CoCreateInstance`가 0x80040154 → "찾을 수 없음"(SDK가 등록된 PC에서는 USB를 실제로 잡지 않도록 이 테스트는 아무것도 하지 않는다). 선언 고정: 인터페이스 6개의 IID, 메서드 이름·순서·개수(IDL에서 옮긴 목록), 부르는 메서드의 서명, 상수, 콜백을 QueryInterface와 vtable 3번 자리로 부를 수 있는지.
- 1.4 설정: 파일 없음, 망가진 모양 12가지(빈 파일, JSON 아님, 잘림, null, 배열, 문자열, 빈 객체, 틀린 형, null 값, 모르는 mode, 빈 mode, 숫자 문자열), 항목마다 따로 읽기, 폴더가 파일 자리에 있음, 쓰고 읽기(임시 파일이 남지 않음), 연결 만들기(쓰지 않음 → 없음, USB, 네트워크, 주소 없는 네트워크는 USB로 넘어가지 않고 "주소가 잘못됨").
- 반복: ATEM 테스트 110개를 10번 연속 모두 통과(각 약 6초). CPU 128개를 모두 바쁘게 한 채로 3번 모두 통과. 처음 부하 실행에서 1개(`ExplicitReconnectStartsANewSession`)가 실패했다: 테스트의 첫 재시도 간격(50 ms)이 부하에서 인사 답보다 짧아 인사가 한 번 더 가서 "인사 2번"이라는 정확한 수가 맞지 않았다. 테스트를 "인사가 늘었다"로 바꾸고 기본 재시도 간격을 1초로 했다(구현은 그대로).
- 빌드: Debug·Release 모두(--no-incremental) 오류 0, 경고 1805(바꾸기 전과 같음. 새 코드의 경고 0). 테스트(Debug와 Release 같음): Analyzers.Tests 20 통과, Axicultuss.Tests 591 통과/2 건너뜀, Axicultus.Tests 4008 통과/22 건너뜀/2 실패(바꾸기 전 3900 + 새 110 - 실패 2). 실패 2개(CaptionConsoleTests.AtEveryHeightTheColumnSettles, 자막 화면의 배치 반복 검사)는 이 변경과 무관하다: 이 변경이 없는 2f2bbb0을 따로 받아 빌드해도 이 PC에서 지금 같은 2개가 실패한다(아침의 기준 실행에서는 통과했다. 이 PC의 화면 상태에 따라 달라지는 것으로 보인다. 총괄에게 넘김).
- openspec validate: 유효.

### Phase 1 리뷰 수정 (2026-11-29, 구현 담당. 적대적 리뷰의 지적을 총괄이 정한 대로)

- S1 USB: 시간을 넘긴 `ConnectTo`가 아직 SDK 안에 있으면 다시 시도·"다시 연결"이 새 호출을 쌓지 않고 상태는 "시간 초과"에 머문다. 그 호출이 돌아오면 늦은 결과를 놓고 다음 시도가 제 시간 제한으로 간다. 시간 제한은 줄에 넣을 때부터 잰다(남의 멈춘 호출 뒤에서 기다려도 "시간 초과"가 된다).
- S2: 이 라이브러리의 모든 스레드 입구(SDK 스레드의 일 하나하나, 타이머, 소켓 받기, COM 콜백, 알림 배출)가 예외를 잡는다. 닫은 뒤 스위처를 놓다 던져도 프로세스가 끝나지 않고 같은 SDK 스레드가 계속 일한다(테스트).
- S3: 알림은 풀 스레드의 배출기 하나가 "가장 최근 상태"를 읽어 올린다. 부르는 쪽은 처리기를 기다리지 않는다(처리기가 부르는 쪽의 끝을 기다려도 `Reconnect`·`SetProgramInputAsync`·`Dispose`가 돌아온다는 테스트, 부르는 쪽 스레드에서 처리기가 돌지 않는다는 테스트, 처리기가 겹치지 않고 순서대로 온다는 테스트).
- S4: `AddCallback`이 실패하면 붙인 것을 떼고 모두 놓은 뒤 "버전과 맞지 않음". 테스트는 SDK 모양의 네이티브 COM 객체(vtable·참조 수·QueryInterface, `unsafe` 없이)로 실제 COM 코드를 돌린다: 연결·읽기·쓰기·놓기 뒤 참조 0, 'sedi'만 끊김('sevd'·'setc'·'sepw'는 아님), 'pgiC'만 다시 읽기, `Next`의 S_FALSE는 실패, `ConnectTo` 실패 이유, Discovery를 한 번만 만듦, 클래스 없음 → 다음에 다시 만들어 봄.
- S5: 리뷰의 살아남은 돌연변이 11개를 모두 죽였다(M6·M7·M8·M9·M10·M11·M17·M18·M21·M22·M23). 이번 수정에 대한 돌연변이 13개(S1, S2, S3 두 가지와 옛 동작, S3b, S4 두 가지, N1 두 가지, N2 두 가지, N3)도 모두 죽였다. 처음 돌릴 때 살아남은 3개(S3: 동기 배출, S3b: 배출기 겹침, N1b: IOException)는 테스트를 더해 죽였다. 가짜 장치는 이제 제 패킷을 버리고·순서를 바꾸고·겹쳐 보내고, 다시 보내기를 끌 수 있다. 기다리는 모든 보내기에 시간 제한(20초)을 두었다. 닫은 뒤의 "아무것도 없음" 검사는 이미 올리던 알림이 끝날 틈을 두고 본다. 포트를 닫았다 다시 여는 테스트는 Windows의 동적 포트 범위 밖의 포트를 쓴다.
- N1 설정: `File.ReadAllText`(BOM·UTF-16), 끝 쉼표·주석 허용, 잠긴 파일은 짧게 다시 해 보고 기본값. `Write`는 `bool`(저장하지 못하면 `false`, 던지지 않음).
- N2 네트워크: 인사 답이 0x02가 아니면 `Refused`(새 이유 값). 닫을 때와 다시 시작·"다시 연결" 전에 끊음 패킷(0x04)을 보낸다. 근거는 기록(`wire.jsonl`)의 SDK 끊음 `…04`와 답 `…05`. atem-connection은 둘 다 하지 않는다.
- N3 USB: 프로세스에 하나뿐인 배경 MTA 스레드와 Discovery 하나(atem-sweep과 같은 방식). 테스트는 저마다 제 SDK 스레드를 쓴다.
- N5: `THIRD-PARTY-NOTICES.md`에 sofie-atem-connection(MIT, NRK), atem-mini-emulator의 기록(MIT, Tin Lam), Blackmagic IDL 선언(Blackmagic의 허락 문구)을 더했다.
- 검증: Debug·Release 빌드(--no-incremental) 오류 0, 경고 1805(새 코드 0). ATEM 테스트 148개를 20번 연속 모두 통과, 모든 코어를 바쁘게 한 채로 6번 모두 통과(돌린 부하 프로세스는 끝냈다). 전체(Debug): Analyzers.Tests 20, Axicultuss.Tests 591 통과/2 건너뜀, Axicultus.Tests 4048 통과(3900 + 148)/22 건너뜀, 실패 0. openspec validate 유효. 리뷰의 재현(usbstuck, usbthrow, netdeadlock, com --addfail)을 사본으로 다시 돌려 모두 고쳐진 것을 보았다.

### Phase 1 코드 리뷰 수정 (2026-11-29, 구현 담당. 이번에는 테스트를 먼저 쓰고 고치기 전에 실패를 보았다)

- 1 주소: 0~255의 십진수 네 조각만. `192.168.010.240`(8진수로 읽혀 192.168.8.240), `127.0.0.01`, `0x7f.0.0.1`은 고치기 전 테스트에서 연결 시도로 갔다(실패 3개) → 이제 "주소가 잘못됨". 부호·공백·256·전각 숫자·빈 조각도 테스트에 더했다.
- 2 악수 확인을 잃음: 가짜 장치가 첫 악수 확인을 버리고 확인이 올 때까지 인사 답을 다시 보낸다(덤프는 확인 뒤에만). 고치기 전: 20초 안에 연결되지 않음(되풀이되는 인사 답이 침묵 시계를 계속 새로 해서 다시 시작도 하지 않는다). 고친 뒤: 같은 시도에서 연결(인사 1번).
- 3 거절: 고치기 전 거절 뒤 답이 없어도 계속 "거절됨"(20초 시간 초과), 되풀이되는 거절마다 알림 2개(Detail 없는 것과 있는 것). 고친 뒤: 답이 없는 시도는 "응답 없음", 같은 거절은 알림이 다시 오지 않음.
- 4 처리기: 먼저 구독한 처리기가 던지면 뒤의 처리기가 상태를 못 받았다(20초 시간 초과) → 처리기마다 따로 부른다.
- 5 테스트 자체의 한계: `AnAcknowledgementCoversOnlyWhatItAcknowledges`는 포기 한계를 길게(500 ms × 1000) 하고 둘째 명령이 끝나지 않았음을 본 뒤 닫아서 `false`를 확인한다. `ResendsACommandTheSwitcherDidNotGet`도 포기 한계를 길게. USB의 시간 초과 테스트 셋은 다음 시도가 넘어야 할 한계를 2초로.
- 6 설정: mode의 앞뒤 공백을 지운다("usb ", "\tNetwork\n" 테스트, 고치기 전 실패 2개).
- 7 Discovery를 놓지 않는 까닭을 필드의 주석 한 줄과 design §4(16)에 적었다.
- 검증: 고치기 전 새 테스트 9개 실패(위의 이유), 고친 뒤 ATEM 테스트 164개 10번 연속·모든 코어 부하에서 3번 모두 통과(부하 프로세스는 끝냈다). 돌연변이 표를 다시 돌려 이번 것 9개 중 8개를 죽였다(CR3c는 같은 잠금 안에서 상태를 두 번 정하는 것이라 밖에서 구별되지 않는 같은 동작). Debug·Release 빌드 오류 0, 경고 1805. 전체(Debug): Analyzers.Tests 20, Axicultuss.Tests 591/2 건너뜀, Axicultus.Tests 4064(3900 + 164)/22 건너뜀, 실패 0. openspec validate 유효.

### Phase 2 (2026-11-29, 구현 담당)

- 2.1 테스트를 먼저 썼다(`Axicultus.Tests/Atem/AtemCameraSwitchTests.cs`, 76개. 가짜 연결: 알림을 풀 스레드에서 올리고 UI를 기다리지 않는 라이브러리와 같은 모양, 네트워크·COM 없음). 화면과 조정 클래스를 빈 껍데기(아무것도 하지 않는 `Show`, 빈 `Describe`, 연결을 만들지 않는 생성자)로 두고 빌드해 돌린 결과: 75개 실패, 1개 통과(단추가 키보드 포커스를 받지 않는다: XAML의 구조라 껍데기에서도 참). 다룬 것: 쓰지 않음(설정 단추만 켜짐, 기록 없음), 모든 상태·실패 이유(한국어·영어, 이유가 상태 줄·도구 설명에, `Detail`은 기록에만), 이유마다 다른 문구, 눌린 모양은 스위처가 알린 입력만 따름(누르면 명령만 가고 모양은 그대로), 입력 0이면 아무것도 눌리지 않음, 받지 못한 컷과 던지는 연결은 기록만, "다시 연결"이 보이는 경우와 누르면 `Reconnect`, 좁은 폭(이름은 숫자로, 화면 읽기 이름과 도구 설명은 그대로, 단추는 잘리지 않고 상태가 말줄임), 풀 스레드의 알림이 UI 스레드에서 보임, 닫은 뒤와 닫기 전에 줄에 들어간 알림은 아무것도 하지 않음, 설정 창(지금 설정과 상태가 살아서 보임, 두 번 열면 같은 창, 확인은 저장하고 옛 연결을 닫고 새 연결을 시작, 쓰지 않음 저장, 취소, 잘못된 주소 6가지, 저장 실패는 알리고 창과 연결을 그대로), 닫으면 설정 창도 닫힘, 호스트의 준비(모양·키보드)가 줄과 창에 함께 감. Axicultuss: 전역 후크 테스트에 ATEM 주소 칸의 입력 경우를 더했다(`GlobalHookTests`). 문구 검사(`UiTextCoverageTests`)는 이제 `Axicultus.Atem`의 리소스와 `AtemText` 사용도 본다("ATEM", "ATEM Software Control"은 번역하지 않는 이름).
- 2.2 `Axicultus.Atem`: `AtemCameraRow`(줄), `AtemSettingsWindow`(설정 창), `AtemCameraSwitch`(연결·설정·UI 스레드로 옮기기·정리를 갖는 조정 클래스), 문구 `Localization/Text/AtemCameraRow(.ko).resx`, `AtemSettingsWindow(.ko).resx`(`UiTextCatalog`을 쓰려고 `Axicultus.Core`를 참조했다. 자막 라이브러리와는 서로 참조하지 않는다). 주소 검사는 라이브러리의 규칙(`NetworkAtemConnection.Dotted`, internal로 바꿈)을 그대로 쓴다.
- 2.3 Axicultus: `OutputColumnHost`에 `Auto` 줄 하나(`AtemHost`)를 탭 줄 아래에 더하고 자막 탭과 송출 칸을 한 줄 내렸다. `MainWindow.Atem.cs`가 Loaded에서 만들고 창이 닫히면 닫는다. 자막 코드는 그대로다.
- 2.4 Axicultuss: `FrmMain.Atem.cs`. `Form1_Load`에서 `StartCaptions` 앞에 부른다. `ElementHost` 하나를 `splitContainer2.Panel2` 위쪽에 `KeepingOutputSplit` 안에서 넣고 높이를 WPF 내용에서 바로 정한다(`FitStripHost`와 같은 방식). 탭 줄은 나중에(OBS 설정을 읽은 뒤) 들어오므로 패널의 `ControlAdded`에서 자식 순서를 다시 맞춘다(탭 줄 → 카메라 줄 → 채우는 것). 폼이 Disposed되면 닫는다. `StopCaptions`, `FrmMain.Designer.cs`, 디스패처 예외 처리기는 그대로다. 주소 칸에 입력하는 동안 화살표·미디어 후크가 키를 가져가지 않게 `GlobalShortcutRouter.TypingInAtem`을 더했다(a047의 `TypingInCaptions`와 같은 일. `StopCaptions`가 그것을 지워도 남도록 따로 둔다).
- 2.5 하네스: 두 하네스의 `captiontab` 단계에 "카메라 줄이 탭 줄 바로 아래에 있고, 네 단추는 꺼져 있고, 설정 단추는 켜져 있으며, 사본에 atem.json이 없다"와 본창 그림을 더했다. 카메라 단추를 누르거나 설정 창을 여는 것은 없다.
- 결과: Axicultuss `captiontab`(종료 0, PASS 53/FAIL 0, 실제 폴더 모두 unchanged), Axicultuss `smoke`(종료 0, unchanged), Axicultus `captiontab`(종료 0, FAIL 없음, unchanged). 화면은 켜져 있었다(상태 1). 그림: `%LOCALAPPDATA%\AxicultussHarness\logs\a052p2-captiontab-atem.png`, `…-least-width-live.png`(가장 좁은 창), `%LOCALAPPDATA%\AxicultusHarness\logs\captiontab-atem.png`.
- 빌드: Debug·Release(--no-incremental) 오류 0, 경고 1805(바꾸기 전과 같은 목록). 테스트(Debug와 Release 같음): Analyzers.Tests 20, Axicultuss.Tests 592 통과/2 건너뜀(591 + 1), Axicultus.Tests 4140 통과(4064 + 76)/22 건너뜀, 실패 0.

### Phase 2 리뷰 수정 (2026-11-29, 구현 담당. 적대적 리뷰의 지적을 총괄이 정한 대로. 테스트를 먼저 쓰고 고치기 전에 실패를 보았다)

- B1 카메라 자리: `TheCamerasStayPutWhateverTheStatus`(240~520 DIP를 4 DIP씩, 한국어·영어, 쓰지 않음·연결 안 됨·연결 중·연결됨(입력 0~4)·모든 실패에서 카메라 넷과 ⚙의 자리가 같고, "다시 연결"이 카메라 자리에 겹치지 않음). 고치기 전: 영어 344 DIP에서 "응답 없음"일 때 카메라 1이 55-114.5에서 186-214로 옮겨 감(실패). 고친 뒤: "다시 연결"은 상태와 함께 왼쪽 칸(잘림)에 있고, 이름·숫자는 "다시 연결"의 자리를 언제나 셈에 넣어 정한다. 둘째 그물 `AClickOnACameraRightAfterReconnectIsNotSent`(주입한 시계: 다시 연결 뒤 499 ms의 카메라 클릭은 보내지 않고 500 ms는 보냄. 고치기 전: 보냄).
- S1 키보드: 두 앱에서 카메라·다시 연결 클릭 뒤 키보드를 송출 칸으로 옮기던 처리기를 지웠다. 하네스 H1: 실제 클릭이 보내는 메시지를 줄의 WPF 창에 보내도 예배 순서·검색 칸의 포커스(Win32·WPF)와 송출 칸(항목, 쪽, 스크롤)이 그대로다(Axicultuss, Axicultus 모두 통과). ElementHost는 이 클릭으로 Win32 포커스를 가져가지 않으므로 되돌릴 것이 없다.
- S2: WPF 디스패처 예외 처리기를 `Form1_Load`에서 `StartAtem`·`StartCaptions`보다 먼저 한 번 단다(`StartCaptions`에서는 뺐다). 소스 순서 테스트 `TheWpfCatchIsOnBeforeTheAtemRowAndTheCaptions`(고치기 전 실패). 하네스의 디스패처 확인은 새 기록 이름 "WPF (camera captions, ATEM)"으로 통과.
- S3: `atem.json`이 없으면 예외 없이 기본값(`AMissingFileIsReadWithoutAnException`: 고치기 전 첫 기회 예외 1개).
- T1: USB 시간 초과 문구에서 "30초마다"를 빼고 할 일(케이블·전원, 다시 연결, 앱 다시 시작)을 말한다. 거절은 "…수 있습니다"(테스트 2개, 고치기 전 실패).
- T2: 주소 칸 IME 끔(고치기 전 실패). T3: 확인으로 바꾼 순간 UI 스레드의 줄에 들어가 있던 옛 연결의 알림이 보이지 않음을 테스트한다(조정 클래스가 알림이 가져온 상태를 보이게 바꾸었고, 옛 연결 확인을 지우면 이 테스트가 실패함을 보았다). T4: ⚙의 글꼴은 그대로(자막 쪽에 아이콘 글꼴 토큰이 없다).
- T5 시작 시간(Debug 하네스, `ATEM: the camera row was made in … ms`): `Form1_Load` 안에서 523, 522, 516 ms(창이 처음 보이기 전). 창이 처음 그려진 뒤(첫 `Shown` 다음 유휴)로 옮긴 뒤 74, 72, 78 ms(captiontab 81 ms). Release는 하네스 스크립트가 Debug만 빌드·실행해서 재지 않았다.
- 하네스: H1(위), H2(⚙로 설정 창을 열면 본창 소유, 본창의 화면, 그림. Axicultuss는 주소 칸에 포커스를 두고 숫자를 넣고 후크가 부르는 대로 화살표를 넘겨도 송출 칸이 그대로: `TypingInAtem = () => false`로 바꾸어 돌리면 이 확인이 실패함을 보았다(`a052r-h2probe2`). Cancel로 닫으면 atem.json 없음, 키보드는 예배 순서로. WPF는 밝은·어두운 모양 둘 다), H3(Axicultuss 최소 폭 336 DIP의 줄, 360 DIP의 줄과 "다시 연결"이 보일 때의 줄).
- T6 `PowerPointWorkerTests.ExportOverItsTimeLimitStillKillsTheChild`: 클래스만 50번(부하 없음) 실패 0, 모든 코어(64)를 바쁘게 한 채로 50번 실패 0, 전체 묶음과 함께 Debug 3번·Release 1번 실패 0. 재현하지 못해 그대로 두었다(이전 기록의 실패 "No process is associated with this object"는 2f2bbb0이 고친 핸들 경쟁이다).
- 검증: Debug·Release 빌드(--no-incremental) 오류 0, 경고 1805(바꾸기 전과 같은 목록). 테스트(Debug): Analyzers.Tests 20, Axicultuss.Tests 593 통과/2 건너뜀(591 + 2), Axicultus.Tests 4146 통과(4064 + 82)/22 건너뜀, 실패 0. 하네스(화면 켜짐, 실제 폴더 모두 unchanged): Axicultuss `captiontab` `a052r3-captiontab`(FAIL 0), `smoke` `a052r3-smoke`, Axicultus `captiontab` `a052r4-captiontab`(FAIL 0). openspec validate 유효.

### Phase 2 코드 리뷰 수정 (2026-11-29, 구현 담당. 총괄이 정한 대로. 테스트를 먼저 쓰고 고치기 전에 실패를 보았다)

- 1 설정 파일의 짝 없는 서로게이트 이스케이프(`{"mode":"\ud800"}`, `{"address":"\udc00"}`): 고치기 전 `InvalidOperationException`이 `Read` 밖으로 나왔다(테스트 2개 실패). 이제 그 항목만 기본값.
- 2 Axicultuss 전역 후크: ATEM 설정 창이 활성 창인 동안 화살표·미디어 후크가 어떤 키에도 움직이지 않는다(`InAtemSettings`, 이름도 바꿈). 하네스 H2에 고르기 단추 단계를 더했고, 주소 칸만 보던 연결로 돌리면 그 단계가 실패했다(`a052cr-h2before`: 송출 칸 2쪽 → 3쪽). 라우터 테스트와 주석을 고쳤다. Axicultus(WPF)는 같은 길이 없음을 코드로 확인했다(design §4 Phase 2의 7).
- 3 설정 창을 보이다 실패하면 놓는다: 고치기 전 둘째 ⚙ 클릭이 창을 열지 못했다(테스트 실패).
- 4 확인 뒤 새 연결을 만들지 못하면 줄은 "실패(예상하지 못한 문제)", 카메라 꺼짐, 까닭은 기록: 고치기 전 옛 연결의 "연결됨"과 켜진 카메라가 남았다(테스트 실패). 그때 "다시 연결"은 연결을 다시 만들어 본다. 이것으로 닫은 뒤의 "다시 연결"이 새 연결을 만들던 구멍이 생겼고 기존 테스트(`AfterDisposalAnEventDoesNothing`)가 잡았다: 닫은 뒤에는 만들지 않는다.
- 5 기록: 줄마다 실패인지 알린다. Axicultus는 실패만 오류 기록에, 보통의 줄은 `Debug.WriteLine`. Axicultuss는 둘 다 `Axicultus_Debug.log`(실행 기록). 테스트 `OnlyFailuresAreLoggedAsFailures`(고치기 전 실패).
- 6 하네스가 `Gf.GlobalHookKey_Arrow`를 원래 값으로 되돌린다.
- 7 설정 창의 "쓰지 않음" 상태는 "ATEM을 쓰지 않음"만(고치기 전 테스트 실패).
- 검증: Debug·Release 빌드(--no-incremental) 오류 0, 경고 1805(같은 목록). 테스트(Debug): Analyzers.Tests 20, Axicultuss.Tests 593 통과/2 건너뜀, Axicultus.Tests 4151 통과(4146 + 5)/22 건너뜀, 실패 0. 하네스(화면 켜짐, 실제 폴더 모두 unchanged): Axicultuss `captiontab` `a052cr-captiontab`(FAIL 0), `smoke` `a052cr-smoke`, Axicultus `captiontab` `a052cr-captiontab`(FAIL 없음).

### 총괄 검증 (2026-11-29)

- Phase 1 (커밋 8e63656 전): Debug·Release `--no-incremental` 빌드 오류 0, 경고 1805(변경 전과 같음). `dotnet test Axicultus.sln`: Analyzers.Tests 20, Axicultuss.Tests 591 통과/2 건너뜀, Axicultus.Tests 4064 통과/22 건너뜀, 실패 0. openspec 전체 검증 통과.
- Phase 2 (리뷰와 코드 리뷰 수정 뒤): Debug·Release `--no-incremental` 빌드 오류 0, 경고 1805. Analyzers.Tests 20, Axicultuss.Tests 593 통과/2 건너뜀, Axicultus.Tests 4151 통과/22 건너뜀, 실패 0. `FrmMain.Designer.cs`와 `Axicultus.Captions` 변경 없음, 새 코드에 한글 없음.
- 하네스(총괄 실행, 화면 켜짐, 격리 사본, ATEM "쓰지 않음"): Axicultuss `captiontab` 59 PASS·0 FAIL, Axicultuss `smoke` 통과(카메라 줄은 첫 화면 뒤 76 ms에 만들어짐), Axicultus `captiontab` 26 PASS·0 FAIL. 세 번 모두 실제 폴더와 레지스트리 unchanged(Axicultuss 23줄, Axicultus 3줄), 실행 뒤 POWERPNT 없음.
- 그림(총괄이 직접 봄): Axicultuss 본창(줄이 탭 줄 바로 아래), 최소 폭(단추 "1"~"4", 상태 글만 줄어듦), 360 DIP에서 "쓰지 않음"과 "USB 연결이 끊겼습니다… 다시 연결"(카메라 단추가 같은 자리), 설정 창(Axicultuss, Axicultus 밝은·어두운 모양: 글자 잘림 없음, "지금 상태: ATEM을 쓰지 않음").
- 확인하지 못한 것: 실제 ATEM과 ATEM Software Control이 있어야 하는 모든 것(design 3의 1~6을 방송 PC에서 순서대로). 실제 마우스로 카메라 단추를 눌렀을 때 키보드가 있던 자리에 남는지(하네스는 클릭 메시지를 보낸 것이다), 실제 키 후킹으로 설정 창이 활성일 때 화살표·미디어 키가 송출을 움직이지 않는지, 150% 배율에서의 설정 창. `PowerPointWorkerTests.ExportOverItsTimeLimitStillKillsTheChild`는 리뷰어의 전체 실행에서 한 번 실패했으나 부하를 건 100회에서 재현되지 않았다.
