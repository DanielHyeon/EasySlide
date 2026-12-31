## ADDED Requirements

### Requirement: libVLC와 LibVLCSharp는 저장소의 소스에서 빌드한 것이다

시스템 SHALL LibVLCSharp를 저장소의 `LibVLCSharp\` 소스에서 .NET 11 대상으로 빌드하고, NuGet 패키지 `LibVLCSharp`를 참조하지 않는다. libVLC 본체는 SHALL VideoLAN의 소스(태그와 커밋을 `LibVLC\README.md`에 적는다)에 `LibVLC\patches`의 패치를 적용해 직접 빌드한 `LibVLC\win-x64`의 파일을 쓰고, NuGet 패키지 `VideoLAN.LibVLC.Windows`를 참조하지 않는다. 앱을 빌드하면 그 파일이 출력 폴더의 `libvlc\win-x64`에 복사된다. libVLC를 다시 빌드하는 방법은 `LibVLC\README.md`에 있고, 앱의 빌드에는 .NET 11 SDK만 있으면 된다.

#### Scenario: 저장소를 새로 받아 빌드한다

- **GIVEN** PC에 .NET 11 SDK만 있고 WSL과 Docker는 없다
- **WHEN** `Axicultus.sln`을 빌드한다
- **THEN** 빌드가 성공하고 Axicultuss의 출력 폴더에 `LibVLCSharp.dll`과 `libvlc\win-x64\libvlc.dll`이 있다
- **AND** `LibVLCSharp.dll`의 대상 프레임워크는 .NET 11이다

#### Scenario: libVLC 없이 빌드해 DirectShow만 쓴다

- **GIVEN** 빌드 속성 `VlcWindowsX64Enabled`를 `false`로 주었다
- **WHEN** Axicultuss를 빌드한다
- **THEN** 출력 폴더에 `libvlc` 폴더가 복사되지 않는다
