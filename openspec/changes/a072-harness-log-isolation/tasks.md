# a072 tasks

- [x] 1 WPF 하네스 실행 때 실제 `%LOCALAPPDATA%\Axicultus`에 쓰는 것을 모두 찾는다(오류 로그 말고도 있는지). Axicultuss 하네스도 실제 `%LOCALAPPDATA%`와 `C:\Axicultuss` 로그 쓰기를 확인한다. 찾은 것을 여기 적는다.
  - WPF 하네스는 앱을 같은 프로세스(`Axicultus.Tests.exe`)에서 `App.ConfigureServices`로 띄우고, 프로필·작업 폴더·로그 경로를 인자로 넘긴다. 제품의 `Startup` 처리기는 거치지 않으므로 처리되지 않은 예외 처리기는 걸리지 않는다.
  - 실제 `%LOCALAPPDATA%\Axicultus`에 쓰는 것은 `OperationalErrorLog.Default` 하나뿐이다. 하네스 실행에서는 `MainWindow.KeyScreen.cs`의 `[Captions] key screen ...` 줄(실행마다 87~353바이트), ATEM 실패 줄(`MainWindow.Atem.cs`), 자막 호스트(`MainViewModelCaptionHost`)의 오류가 이리로 간다.
  - 같은 폴더의 다른 사용처는 읽기만 한다: `Singing`(`SingingModels`, 없을 때만 받음), `Kiwi`(`KiwiModel`, 없을 때만 받음), `Engines\MuseScore-4.6.5`(`MuseScoreEngine.Find`). 이 PC에는 모두 있어 쓰기가 없다. `LOCALAPPDATA` 환경 변수를 바꾸는 방법은 쓰지 않았다: .NET의 `GetFolderPath`는 환경 변수를 읽지 않아 효과가 없고, 효과가 있다 해도 모델을 잃는다.
  - Axicultuss 하네스: 앱 코드에 `LocalApplicationData` 사용처가 없다. `Axicultus_Debug.log`는 앱 어셈블리 옆(드라이버의 `bin`)에 쓰이고 드라이버가 이미 검사한다(`Program.cs`). 임시 폴더는 하네스 폴더로 돌려져 있다. 누수는 찾지 못했다. 다만 실제 데이터 검사에 `%LOCALAPPDATA%\Axicultus(s)`가 없었다.
  - 실제 `%LOCALAPPDATA%\Axicultus\Logs`에 이미 있는 파일(지우지 않음, 2026-12-10 13시 기준 68개): `errors-20261121-40776.log`, `errors-20261127-41552.log`, `errors-20261130-42200.log`, 그리고 2026-12-09 18:43부터 2026-12-10 12:54까지의 `errors-20261209-*.log` 53개와 `errors-20261210-*.log` 12개. 12-09 이후 65개는 모두 `[Captions]`·`[ATEM]` 줄뿐이다(하네스의 키 화면 기록). 앞의 3개는 다른 내용이라 실제 앱의 것일 수 있다.
- [x] 2 찾은 것을 격리 폴더로 돌린다. 가장 작은 방법을 쓴다.
  - `OperationalErrorLog.Default`를 `{ get; set; }`로 바꾸고, WPF 하네스 드라이버가 시작할 때 `logs\<Name>-errors\`로 바꾼다(`tools/AxicultusHarness/Program.cs`). 실제 앱의 로그 위치는 그대로다.
- [x] 3 하네스의 실제 데이터 검사에 `%LOCALAPPDATA%\Axicultus\Logs`(와 1에서 찾은 곳)를 넣는다.
  - WPF `Run-Harness.ps1`: `C:\Axicultus\Admin` 대신 `C:\Axicultus` 전체, 그리고 `C:\Axicultuss`, `%LOCALAPPDATA%\Axicultus`(Logs 포함 전체), `%LOCALAPPDATA%\Axicultuss`를 더했다.
  - Axicultuss `HarnessSafety.ps1`: 보호 폴더에 `%LOCALAPPDATA%\Axicultus`, `%LOCALAPPDATA%\Axicultuss`를 더했다. 있으면 목록(metadata) 검사를 받고, 하네스의 쓰기 대상이 될 수 없다.
- [ ] 4 단위 테스트 또는 하네스 검사: 하네스 실행 뒤 실제 로그 폴더에 새 파일이 없다.
- [ ] 5 WPF 하네스 `smoke`(와 Axicultuss 하네스 `smoke`)를 돌려 실제 데이터가 그대로인지 확인한다.
- [x] 6 Debug와 Release 빌드, 두 테스트 프로젝트 전체를 통과한다.
  - `Axicultus.sln` Debug·Release 빌드 오류 0, 두 하네스 프로젝트 빌드 오류 0.
  - Axicultus.Tests 4499 통과, 22 건너뜀, 0 실패(전체 4521). Axicultuss.Tests 739 통과, 2 건너뜀, 0 실패(전체 741).
  - 테스트 실행 전후로 실제 `%LOCALAPPDATA%\Axicultus`의 파일 목록(2438개)이 같았다. 단위 테스트는 실제 로그 폴더에 쓰지 않는다.
