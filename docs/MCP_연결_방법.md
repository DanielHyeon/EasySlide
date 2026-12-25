# 예배 준비 MCP 서버 연결 방법

이 문서는 `Axicultus.Mcp`를 Claude Code나 Claude Desktop에 연결하는 방법을 설명합니다.

`Axicultus.Mcp`는 Claude가 예배 순서, 안내 txt, PPT를 읽고 고칠 수 있게 해 주는 프로그램입니다. MCP는 Claude가 다른 프로그램의 도구를 부를 때 쓰는 규격입니다. 서버는 이 PC 안에서만 돕니다. Claude가 필요할 때 켜고 끄므로 직접 실행할 필요가 없습니다.

Axicultuss 설치 파일과 Axicultus 설치 파일에 이 서버가 들어 있습니다. 두 파일의 서버는 같고, 같은 폴더에 들어갑니다. 설치 파일은 서버와 대응표(3-2 참고)를 넣기만 하고, Claude의 설정은 바꾸지 않습니다. 그래서 Claude에 연결하는 일은 직접 해야 합니다.

교회 방송 PC처럼 설치 파일로 설치한 PC에서는 [11. 교회 방송 PC에서 처음 준비하기](#11-교회-방송-pc에서-처음-준비하기)의 순서를 따르세요.

## 먼저 알아 둘 점

> **`--data-root` 없이 연결하면 서버는 교회의 실제 자료를 다룹니다.** 처음에는 3-1의 방법으로 복사본에 연결해 시험하세요. 도구 이름이 같아서, 대화 화면만 보고는 어느 자료를 고치는지 알기 어렵기 때문입니다.

- 서버는 파일을 고치기 전에 자동으로 백업합니다. 백업은 작업 폴더의 `Admin\Mcp\backup`에 90일 동안 둡니다.
- 송출 중에는 파일을 고치지 않습니다.
- Axicultuss나 Axicultus가 켜져 있어도 예배 순서를 저장할 수 있습니다. 저장한 뒤에는 앱에서 예배 순서를 다시 열어야 바뀐 내용이 보입니다.

## 어느 앱의 자료를 다루는지

Axicultuss와 Axicultus는 예배 순서를 각자의 작업 폴더에 둡니다. 서버 하나는 한 앱의 자료만 다룹니다. 어느 앱인지는 연결할 때 `--app` 옵션으로 정합니다.

| 옵션 | 다루는 자료 | 작업 폴더를 읽는 곳 |
| --- | --- | --- |
| 없음 또는 `--app Axicultuss` | Axicultuss의 예배 순서 | `%APPDATA%\Axicultuss\settings.json` |
| `--app Axicultus` | Axicultus의 예배 순서 | `%APPDATA%\Axicultus\settings.json` |

대응표(3-2 참고)와 `service-prep.json`도 그 앱의 작업 폴더에 있는 것을 씁니다. 그래서 `editableFiles`도 앱마다 따로 정합니다.

- 두 앱을 모두 쓰는 PC에서는 4단계처럼 이름을 나누어 두 번 연결하세요.
- Axicultus가 Axicultuss의 작업 폴더를 함께 쓰도록 설정된 PC에서는 두 옵션이 같은 자료를 다룹니다.
- `--data-root`를 주면 그 폴더를 씁니다. 이때 `--app`은 작업 폴더를 바꾸지 않습니다.

## 1. 필요한 것

| 항목 | 필요한 경우 |
| --- | --- |
| Windows와 .NET 11 Desktop Runtime | 항상 |
| Claude Code 또는 Claude Desktop | 항상 |
| PowerPoint | 슬라이드를 그림으로 볼 때, 글자 맞춤을 다시 계산할 때 |
| MuseScore Studio 4 | 악보 PPT를 만들 때 |
| homr(악보 그림을 읽는 프로그램) | 악보 그림을 프로그램이 읽게 할 때와, 옮긴 악보를 원본 그림과 비교할 때. 없어도 나머지 기능은 됩니다 |
| .NET 11 SDK와 이 저장소 | 2단계에서 서버를 빌드하는 PC만 |

## 2. 서버 파일 만들기

설치 파일로 설치했으면 이 단계는 건너뛰세요. 서버가 이미 `%LOCALAPPDATA%\AxicultusMcpServer`에 있습니다.

저장소의 `bin` 폴더에 있는 파일을 바로 연결하지 마세요. Claude가 서버를 켜 두면 파일이 잠겨서 다음 빌드가 실패합니다. 대신 다른 폴더에 따로 만듭니다.

1. PowerShell을 엽니다.
2. 저장소 폴더로 이동합니다. 브랜치는 `main`을 씁니다.
3. 아래 명령을 실행합니다.

```powershell
dotnet publish Axicultus.Mcp\Axicultus.Mcp.csproj -c Release -o "$env:LOCALAPPDATA\AxicultusMcpServer"
```

다른 PC에서는 설치 파일을 쓰세요. 설치 파일에는 .NET 11 Desktop Runtime도 들어 있습니다.

## 3. 작업 폴더 준비하기

### 3-1. 시험할 때: 복사본 만들기

아래 명령은 실제 자료를 복사해 시험용 폴더를 만듭니다. 실제 자료는 읽기만 합니다.

```powershell
pwsh -File tools\AxicultusMcp\New-RehearsalCopy.ps1 -Name test1
```

시험용 작업 폴더는 `%LOCALAPPDATA%\AxicultusMcpRehearsal\test1\data`입니다. 대응표와 설정 파일도 함께 들어 있으므로 3-2는 건너뛰세요.

### 3-2. 실제로 쓸 때: 대응표와 설정 파일 넣기

대응표는 주보의 어느 칸이 어느 순서와 PPT에 들어가는지 적은 파일입니다. 대응표가 없는 예배 순서는 읽기만 되고 고칠 수 없습니다.

1. 설치 파일로 설치했으면 대응표가 이미 있으므로 2번으로 가세요. 아니면 아래 명령으로 대응표를 작업 폴더에 복사합니다. 이미 있는 파일은 덮어쓰지 않습니다. Axicultus의 작업 폴더는 보통 `C:\Axicultus`입니다. 작업 폴더가 `C:\Axicultuss`가 아니면 첫 줄을 고치세요.

```powershell
$work = 'C:\Axicultuss'
$to = "$work\Admin\Mcp\recipes"
New-Item -ItemType Directory -Force $to | Out-Null
Get-ChildItem "$env:LOCALAPPDATA\AxicultusMcpServer\Recipes" -File |
    Where-Object { -not (Test-Path -LiteralPath "$to\$($_.Name)") } |
    Copy-Item -Destination $to
```

2. `recipes` 폴더에서 예배마다 있는 `.json` 파일을 엽니다.
3. `editableFiles`에 Claude가 고쳐도 되는 txt와 PPT의 전체 경로를 적습니다. 처음에는 비어 있습니다. PC마다 경로가 다르므로 직접 적어야 합니다. 어떤 파일이 필요한지는 같은 이름의 `.md` 파일 3절에 있습니다.

```json
"editableFiles": [ "D:\\예배자료\\예시\\안내.txt", "D:\\예배자료\\예시\\설교.pptx" ]
```

4. `Admin\Mcp\service-prep.json` 파일을 만들고 찬송가 폴더와 성경 번역본을 적습니다.

```json
{
  "hymnFolder": "D:\\예배자료\\찬송가\\새찬송가-wide",
  "songFolder": "D:\\예배자료\\찬송가\\복음성가-wide",
  "bibleVersion": "개역개정"
}
```

JSON 파일에서는 경로의 `\`를 `\\`로 적어야 합니다. `bibleVersion`을 적지 않으면 목록의 첫 번째 번역본을 씁니다.

악보 PPT는 MuseScore로 그립니다. Axicultus의 자체 엔진으로 그리려면 같은 파일에 `"scoreEngine": "axicultus"`를 더하세요. 자체 엔진이 그리지 못하는 기호가 있는 곡은 자동으로 MuseScore로 그리고, 답에 까닭을 적습니다. 되돌리려면 그 줄을 지우거나 `"musescore"`로 바꾸세요.

## 4. Claude Code에 연결하기

1. PowerShell에서 서버의 위치를 변수에 넣습니다.

```powershell
$exe = "$env:LOCALAPPDATA\AxicultusMcpServer\Axicultus.Mcp.exe"
```

2. 둘 중 하나를 실행합니다.

복사본에 연결할 때:

```powershell
claude mcp add --scope user axicultus-test -- $exe --data-root "$env:LOCALAPPDATA\AxicultusMcpRehearsal\test1\data"
```

Axicultuss의 실제 자료에 연결할 때:

```powershell
claude mcp add --scope user axicultus -- $exe
```

Axicultus의 실제 자료에 연결할 때:

```powershell
claude mcp add --scope user axicultus -- $exe --app Axicultus
```

이름을 `axicultus-test`와 `axicultus`로 나누면 어느 자료에 연결했는지 구분할 수 있습니다. 시험할 때는 `axicultus-test`만 등록해 두세요.

두 앱을 모두 쓰는 PC에서는 연결마다 이름이 달라야 합니다. 이미 `axicultus`로 Axicultuss에 연결해 둔 PC에서는 그 연결을 그대로 두고, Axicultus를 다른 이름으로 더하세요.

```powershell
claude mcp add --scope user axicultus-wpf -- $exe --app Axicultus
```

Claude에게 일을 시킬 때는 어느 앱의 예배 순서인지 말해 주세요. `service_list_get`의 답에 있는 `path`를 보면 어느 작업 폴더의 파일인지 알 수 있습니다.

`--scope user`를 붙이면 모든 폴더에서 서버를 쓸 수 있습니다. 붙이지 않으면 명령을 실행한 폴더에서만 쓸 수 있습니다.

3. Claude Code를 새로 엽니다.
4. `/mcp`를 입력해 서버가 연결됐는지 봅니다. 터미널에서는 `claude mcp list`로도 볼 수 있습니다.

연결을 끊을 때는 이렇게 합니다.

```powershell
claude mcp remove axicultus --scope user
```

## 5. Claude Desktop에 연결하기

1. Claude Desktop에서 설정(Settings)을 열고 Developer 탭으로 갑니다.
2. Edit Config를 누릅니다. `claude_desktop_config.json`의 위치가 열립니다.
3. 파일에 아래 내용을 넣습니다. `사용자이름`은 Windows 계정의 폴더 이름으로 바꾸세요. 이미 `mcpServers`가 있으면 그 안에 `axicultus` 부분만 더합니다.

```json
{
  "mcpServers": {
    "axicultus": {
      "command": "C:\\Users\\사용자이름\\AppData\\Local\\AxicultusMcpServer\\Axicultus.Mcp.exe",
      "args": []
    }
  }
}
```

Axicultus의 자료에 연결할 때는 `args`를 이렇게 적습니다.

```json
"args": ["--app", "Axicultus"]
```

복사본에 연결할 때는 이름을 `axicultus-test`로 하고 `args`를 이렇게 적습니다.

```json
"args": ["--data-root", "C:\\Users\\사용자이름\\AppData\\Local\\AxicultusMcpRehearsal\\test1\\data"]
```

4. Claude Desktop을 완전히 끝냈다가 다시 켭니다. 창만 닫으면 설정을 다시 읽지 않을 수 있습니다.

설정 파일은 탐색기로 찾지 말고 Edit Config로 여세요. 안내된 위치는 `%APPDATA%\Claude`이지만, Microsoft Store 방식으로 설치된 Claude Desktop은 다른 폴더를 쓸 수 있기 때문입니다.

## 6. 연결 확인하기

Claude에게 이렇게 물어보세요. 둘 다 파일을 고치지 않습니다.

1. "예배 순서 목록을 보여 줘": `service_lists`를 부르고 예배 순서의 이름과 줄 수를 답합니다.
2. "01.주일예배 대응표를 읽어 줘": `recipe_get`을 부릅니다. `There is no recipe for`로 시작하는 답이 오면 3-2의 1번을 다시 하세요.

## 7. 매주 받은 자료 두는 곳

받은 자료는 **내려받기(Downloads) 폴더에 주일 날짜로 폴더를 만들어** 한곳에 두세요. 예: `Downloads\2026-12-20`. 서버는 이 PC의 드라이브(C:, D:)에 있는 파일만 읽습니다. 네트워크 폴더에 있는 파일은 읽지 않습니다.

| 자료 | 두는 방법 |
| --- | --- |
| 주보, 예배말씀찬송(설교 원고), 찬양대 선곡 hwp | 받은 이름 그대로 |
| 찬양팀 악보 그림 | 부르는 순서대로 `1.jpg`, `2.png`처럼 이름을 붙임 |
| 찬양팀 곡 목록 | `콘티.txt`로 저장하거나 Claude에게 글로 붙여 넣음 |

`D:\예배자료`에는 받은 자료를 넣지 마세요. 그곳은 앱이 송출할 때 쓰는 폴더이고, 완성한 PPT와 txt는 Claude가 승인을 받은 뒤 그곳에 저장합니다.

자료를 넣은 뒤 Claude Code를 새로 열고 이렇게 말하세요.

> 이번 주 자료는 `Downloads\2026-12-20`에 있어. 01.주일예배 대응표를 읽고 전후 비교표부터 보여 줘. 승인하기 전에는 저장하지 마.

## 8. 도구 목록과 허용

Claude Code는 도구를 처음 부를 때 허용할지 묻습니다. 읽는 도구는 항상 허용해도 됩니다. 쓰는 도구는 항상 허용하지 말고, 부를 때마다 확인하는 것이 좋습니다.

| 구분 | 도구 |
| --- | --- |
| 읽는 도구 | `service_lists`, `service_list_get`, `recipe_get`, `library_find`, `bible_lookup`, `hwp_read`, `text_read`, `pptx_read`, `pptx_render`, `pptx_pictures`, `score_read`, `score_deck_get`, `backups` |
| 쓰는 도구 | `service_list_save`, `text_write`, `pptx_edit`, `score_transcribe`, `score_compare`, `score_deck_create`, `library_add`, `download_fetch`, `backup_restore` |

`score_transcribe`는 악보 그림을 읽어 새 악보 파일을 `Admin\Mcp\scores\read`에 씁니다. `score_compare`는 비교한 결과를 `Admin\Mcp\scores`에 적기만 합니다. `download_fetch`는 인터넷에서 파일을 받습니다.

`pptx_edit`는 발표 파일에 사진을 넣고(`insert_picture`), 바꾸고(`replace_picture`), 옮기고(`move_picture`), 지우고(`remove_picture`), 사진 슬라이드를 만듭니다(`picture_slide`). 사진은 이 규칙을 따릅니다.

- JPEG와 PNG 파일만 받습니다. 받다가 끊긴 파일이나 깨진 파일은 거절합니다.
- 사진에 함께 적힌 정보(EXIF: 찍은 곳의 GPS 위치, 소유자, 기기, 시각, 작은 미리보기 그림)는 발표 파일에 넣지 않습니다. PNG 사진도 같습니다. 사진의 방향은 먼저 바로잡으므로 보이는 모습은 같습니다. 원래 사진 파일은 바뀌지 않습니다.
- `replace_picture`는 예전 사진의 자르기를 버립니다. 묶음(그룹) 안의 사진, 도형을 채운 그림, 배경 그림은 바꾸지 않습니다.
- `picture_slide`는 빈 레이아웃(날짜, 바닥글, 쪽 번호만 있는 레이아웃)만 씁니다. 빈 레이아웃이 없으면 레이아웃의 이름을 알리고 거절합니다. 새 슬라이드의 배경과 색은 바로 앞 슬라이드와 같습니다.
- 알려진 한계
  - 끝 표시만 없는 JPEG와, 글자 정보나 끝 부분의 검사값(CRC)만 틀린 PNG도 거절합니다. Windows는 이런 파일을 보여 줍니다. 사진 앱에서 다시 저장한 파일을 주세요.
  - 아주 넓은 글꼴에서 숫자가 100자쯤 이어지는 설명은 설명 칸을 넘칠 수 있습니다.
  - `pptx_read`는 PowerPoint 테마의 배경 목록에서 온 배경 그림을 알리지 않습니다. `pptx_render`로 보면 나옵니다.
- `picture_slide`는 그 파일의 빈 레이아웃을 씁니다. 빈 레이아웃이 없으면 레이아웃 이름을 알리고 거절합니다.

주보에는 교인의 이름이 들어 있습니다. 도구가 읽은 내용은 Claude와의 대화로 들어가므로, 주보는 대응표에 정한 표만 읽게 하세요.

## 9. 서버를 새 버전으로 바꾸기

1. Claude Code와 Claude Desktop을 모두 끝냅니다. 서버가 켜져 있으면 파일을 바꿀 수 없습니다.
2. 새 설치 파일을 실행합니다. 저장소가 있는 PC에서는 2단계의 `dotnet publish` 명령을 다시 실행해도 됩니다.
3. Claude를 다시 켭니다. 위치가 그대로이므로 다시 등록하지 않아도 됩니다.

설치 파일은 이전 서버를 `%LOCALAPPDATA%\AxicultusMcpServer.old-<날짜-시각>`에 남겨 둡니다. 새 서버에 문제가 있으면 Claude를 끝내고 `AxicultusMcpServer` 폴더를 지운 뒤, 이 폴더의 이름을 `AxicultusMcpServer`로 바꾸세요.

설치 파일은 이미 있는 대응표를 바꾸지 않습니다. 이 PC의 대응표가 새것과 다르면 설치 결과에 그 파일의 이름이 나옵니다. 새 대응표는 `%LOCALAPPDATA%\AxicultusMcpServer\Recipes`에 있습니다. 새 규칙을 쓰려면 이름이 나온 파일을 새것에 맞추세요. `.md` 파일은 통째로 바꿔도 됩니다. `.json` 파일은 통째로 바꾸지 마세요. 이 PC의 경로가 적힌 `editableFiles`는 그대로 두고, 나머지 항목만 새것과 같게 고치세요.

## 10. 문제가 생겼을 때

서버가 왜 켜지지 않는지 보려면 PowerShell에서 서버를 직접 실행하세요.

```powershell
& "$env:LOCALAPPDATA\AxicultusMcpServer\Axicultus.Mcp.exe"
```

정상이면 `Axicultus.Mcp: working folder`와 작업 폴더, 괄호 안에 앱 이름이 나오고 입력을 기다립니다. `Ctrl+C`로 끝내세요. Axicultus의 작업 폴더를 보려면 명령 끝에 `--app Axicultus`를 붙이세요.

| 메시지나 증상 | 원인 | 할 일 |
| --- | --- | --- |
| `Unknown argument` | 옵션 이름이 틀림. 쓸 수 있는 옵션은 `--data-root`와 `--app`뿐 | 4단계나 5단계의 옵션을 고침 |
| `is not an app` | `--app` 뒤의 이름이 틀림 | `Axicultuss`나 `Axicultus`로 고침 |
| `has saved no working folder on this PC … but Axicultus is here` | `--app` 없이 연결했는데 이 PC에 Axicultuss의 설정과 `C:\Axicultuss`가 없고 Axicultus만 있음 | 연결할 때 `--app Axicultus`를 붙임 |
| `Axicultus has not started on this PC yet` | Axicultus의 설정 파일이 아직 없음. Axicultus는 처음 켤 때 이전 설정과 작업 폴더를 가져오므로, 그 전에는 서버가 작업 폴더를 정하지 않음. 설치 파일로 설치한 PC에서는 설치할 때 이 설정을 만들므로 나오지 않음 | Axicultus를 한 번 켰다가 닫고 Claude를 다시 켬 |
| `… has SchemaVersion …, which Axicultus does not use` | Axicultus가 쓰지 않는 버전의 설정 파일임. 앱은 기본값으로 켜지고 이 파일을 기본값으로 덮어씀 | Axicultus를 켜서 설정을 한 번 저장한 뒤 서버를 다시 켬. 또는 `--data-root`로 폴더를 줌 |
| `the working folder … does not exist` | 작업 폴더가 없음. 메시지에 어느 앱의 폴더인지 나옴 | `--data-root`의 경로나 `--app`의 앱 이름을 확인함. 그 앱을 한 번도 켜지 않았으면 한 번 켰다가 닫음 |
| .NET을 설치하라는 메시지 | 런타임이 없음 | .NET 11 Desktop Runtime을 설치함 |
| `A show is on air` | 송출 중 | 송출이 끝난 뒤 다시 함 |
| `Another Axicultus.Mcp server … is changing files` | Claude Code와 Claude Desktop이 동시에 고치고 있음 | 한쪽이 끝난 뒤 다시 함 |
| `Another Axicultus.Mcp server is changing '…' now` | 다른 서버(다른 앱에 연결한 서버 포함)가 같은 파일을 고치고 있음 | 그 작업이 끝난 뒤 다시 함 |
| `MuseScore Studio 4 is needed` | MuseScore를 찾지 못함 | MuseScore 4를 설치함. 다른 곳에 설치했으면 환경 변수 `AXICULTUS_MUSESCORE_EXE`에 `MuseScore4.exe`의 경로를 넣음 |
| `The program that reads the words is missing` | 서버는 가사를 읽는 프로그램을 `작업 폴더\ocr`에서 찾고, 없으면 설치 파일이 앱을 설치한 폴더의 `ocr`에서 찾음. 메시지에 찾아본 자리가 모두 나옴. 설치 파일로 설치하지 않은 PC이거나 `ocr` 폴더가 지워짐 | 앱의 설치 파일을 다시 실행함. 또는 그 작업 폴더의 `Admin\Mcp\service-prep.json`에 `"ocrFolder": "C:\\Axicultus\\ocr"`처럼 설치 폴더의 `ocr` 폴더를 적음 |
| txt나 PPT를 고치지 못함 | `editableFiles`에 그 파일이 없음 | 3-2의 3번을 함 |
| 찬송가를 찾지 못함 | 찬송가 폴더를 모름 | 3-2의 4번을 함 |

고친 내용을 되돌리려면 Claude에게 "백업 목록을 보여 줘"라고 한 뒤, 되돌릴 작업을 골라 달라고 하세요. `backups`와 `backup_restore` 도구를 씁니다.

Claude Desktop의 로그 파일은 `mcp.log`와 `mcp-server-axicultus.log`입니다. 보통 `%APPDATA%\Claude\logs`에 있습니다.

## 11. 교회 방송 PC에서 처음 준비하기

> **예배나 송출이 없는 날에 하세요.** 설치하려면 Axicultuss와 Axicultus를 닫아야 하기 때문입니다.

> **원격 데스크톱(RDP)으로 하지 말고 방송 PC 앞에서 하세요.** RDP로 접속하면 OBS의 화면과 X32 소리가 끊길 수 있기 때문입니다.

### 11-1. 미리 확인하기

| 확인할 것 | 없으면 |
| --- | --- |
| Claude Code 또는 Claude Desktop이 설치되어 있고 로그인되어 있음 | 설치하고 로그인함 |
| `D:\예배자료\찬송가`에 `새찬송가-wide`와 `복음성가-wide` 폴더가 있음 | 실제 위치를 적어 둠. 11-4에서 씀 |
| PowerPoint가 있음 | 슬라이드를 그림으로 보는 일과 글자 맞춤을 할 수 없음 |
| Microsoft Office(한국어)의 HY 글꼴(HY견고딕, HY견명조)이 있음 | 악보의 '찬송가' 모양을 맑은 고딕으로 그림 |

악보 엔진(homr, MuseScore 4.6.5), 악보 배경 그림, `service-prep.json`, Pretendard 글꼴은 설치 파일에 들어 있습니다. 따로 설치하지 않아도 됩니다. 위 표의 것이 없으면 설치 결과 요약에 `[확인]`으로 나옵니다.

### 11-2. 설치하기

1. 방송 PC에서 쓰는 앱의 설치 파일(`Axicultuss-Setup-....exe` 또는 `Axicultus-Setup-....exe`), `설치방법.txt`, `MCP_연결_방법.md`를 방송 PC에 복사합니다.
2. Axicultuss, Axicultus, EasiSlides, Claude를 모두 닫습니다.
3. 설치 파일을 실행합니다.
4. 설치 계획에서 `예배 준비 서버`와 `대응표` 줄의 폴더를 확인하고 Enter를 누릅니다.
5. 결과 요약에 `[완료] 예배 준비 서버`가 나오는지 봅니다.

`대응표: 넣지 않았습니다`가 나오면 그 줄에 나온 앱을 한 번 켰다가 닫고, 설치 파일을 다시 실행하세요.
Axicultus는 설치 프로그램이 첫 설정을 직접 만들기 때문에 보통 이 줄이 나오지 않습니다.
`예배 준비 서버는 더 새 버전이어서 그대로 두었습니다`가 나오면 그대로 쓰면 됩니다. 더 새 설치 파일이 넣은 서버가 이미 있다는 뜻입니다.

설치 파일은 악보 배경 그림(`Admin\Mcp\backgrounds`)과 `service-prep.json`을 작업 폴더의 `Admin\Mcp`에 넣습니다. 이미 있는 파일은 그대로 둡니다. `service-prep.json`의 찬송가 폴더가 방송 PC에 없으면 결과 요약에 `[확인] service-prep.json 의 hymnFolder 폴더가 이 PC에 없습니다`가 나옵니다. 이때는 개발 PC의 그 폴더를 같은 자리로 복사하거나, `service-prep.json`의 경로를 실제 위치로 고치세요.

### 11-3. Claude에 연결하기

4단계(Claude Code)나 5단계(Claude Desktop)의 방법 가운데 실제 자료에 연결하는 방법을 쓰세요. 방송 PC에서 Axicultus를 쓰면 `--app Axicultus`를 붙이는 방법을 쓰세요. 그런 다음 6단계로 확인하세요.

### 11-4. 고칠 수 있는 파일 정하기

예배 자료의 위치는 PC마다 다릅니다. 그래서 고칠 수 있는 파일의 목록(`editableFiles`)은 방송 PC에서 새로 정해야 합니다. 개발 PC의 `.json` 파일을 복사하지 마세요. 다른 PC의 경로가 들어 있기 때문입니다.

1. Claude에 아래 글을 붙여 넣습니다.

> 예배 준비 서버(axicultus)를 이 PC에서 처음 쓰려고 해. 01.주일예배, 03.수요예배, 07.금요예배마다 recipe_get과 service_list_get을 읽어 줘. 각 대응표의 3절이 말하는 파일을 이 PC의 목록에서 찾아서, 예배별로 전체 경로와 파일이 있는지(exists)를 표로 보여 줘. 찾지 못한 파일은 비슷한 것으로 채우지 말고 못 찾았다고 적어 줘. 그리고 library_find로 "1"과 "은혜"를 찾아서 찬송가 폴더와 복음성가 폴더를 찾는지도 알려 줘. 내가 승인하기 전에는 아무 파일도 바꾸지 마.

2. 표의 경로가 실제로 쓰는 파일인지 하나씩 확인합니다. 여기에 적은 파일은 Claude가 고칠 수 있게 되므로, 고치면 안 되는 파일이 있으면 빼 달라고 합니다.
3. 맞으면 이렇게 말합니다.

> 승인할게. 이 PC의 대응표 폴더에 있는 세 .json 파일의 editableFiles에 이 경로를 적어 줘. 다른 항목은 바꾸지 마. 적은 뒤에 recipe_get으로 다시 읽어서 확인해 줘.

이 저장은 Claude Code에서만 됩니다. 서버의 도구는 대응표를 고치지 않기 때문입니다. Claude Desktop만 있으면 3번에서 파일에 넣을 글을 달라고 하고, 3-2의 2번과 3번처럼 직접 넣으세요.

찬송가 폴더나 복음성가 폴더를 찾지 못하면 3-2의 4번대로 `service-prep.json`을 만드세요. `bible_lookup`이 개역개정이 아닌 번역본을 쓰면 `bibleVersion`도 이때 적으세요.

### 11-5. 처음 쓰는 주

처음에는 전후 비교표까지만 만들어 보고, 표가 맞을 때 저장을 승인하세요. 저장한 뒤에는 앱에서 예배 순서를 다시 열어 슬라이드를 끝까지 넘겨 보세요.
