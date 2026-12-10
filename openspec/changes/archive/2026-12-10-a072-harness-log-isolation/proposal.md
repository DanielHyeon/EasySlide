# a072 WPF 하네스가 실제 로그 폴더에 쓰지 않는다

## Why

WPF 하네스(`tools/AxicultusHarness`)는 앱을 격리된 사본(프로필·데이터)으로 돌린다. 그런데 실행할 때마다 실제 `%LOCALAPPDATA%\Axicultus\Logs`에 `errors-<날짜>-<pid>.log`가 생긴다. 앱의 `OperationalErrorLog.Default`(`Axicultus/Support/OperationalErrorLog.cs`)가 `Environment.SpecialFolder.LocalApplicationData`를 바로 쓰기 때문이다.

이 문제는 a065~a070의 하네스 보고마다 "알려진 문제"로 남아 있었다. 실제 데이터를 읽기만 해야 한다는 원칙에 어긋나고, 운영자의 실제 오류 로그에 시험 로그가 섞인다.

## What Changes

- 하네스로 실행된 WPF 앱은 오류 로그를 그 실행의 격리 폴더(사본의 프로필 쪽, 하네스 로그 폴더 옆)에 쓴다.
  - 방법은 둘 중 작은 쪽을 쓴다. 이미 하네스가 프로필을 넘기는 방식(환경 변수나 인자)이 있으면 그 경로를 따른다.
    - 하네스가 실행할 때 `LOCALAPPDATA`를 사본 폴더로 바꾼다. 이때 다른 `LocalApplicationData` 사용처(싱잉 모델, OCR 모델 경로 등)가 깨지지 않는지 확인한다.
    - 또는 앱이 하네스가 정해 주는 로그 폴더를 받는다.
- 하네스의 실제 데이터 검사에 `%LOCALAPPDATA%\Axicultus\Logs`를 넣는다. 실행 전후로 새 파일이 생기면 REAL DATA CHANGED로 실패한다.
- Axicultuss 하네스도 같은 종류의 누수(실제 `%LOCALAPPDATA%`나 `C:\Axicultuss\Axicultus_Debug.log`에 쓰기)가 있는지 확인한다. 있으면 같은 방식으로 막는다.
- 실제 로그 폴더에 이미 쌓인 하네스 로그는 지우지 않는다. 운영자 데이터이므로 목록만 보고에 적는다.

## 하지 않는 것

- 실제 앱의 로그 위치를 바꾸지 않는다.

## Impact

- `Axicultus/Support/OperationalErrorLog.cs` (필요할 때만)
- `tools/AxicultusHarness`의 실행부와 실제 데이터 검사, 필요하면 `tools/AxicultussHarness`
