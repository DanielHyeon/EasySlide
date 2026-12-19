# 예배 준비 MCP 서버 연결 방법

이 문서는 `Axicultus.Mcp`를 Claude Code나 Claude Desktop에 연결하는 방법을 설명합니다.

`Axicultus.Mcp`는 Claude가 예배 순서, 안내 txt, PPT를 읽고 고칠 수 있게 해 주는 프로그램입니다. MCP는 Claude가 다른 프로그램의 도구를 부를 때 쓰는 규격입니다. 서버는 이 PC 안에서만 돕니다. Claude가 필요할 때 켜고 끄므로 직접 실행할 필요가 없습니다.

아직 설치 프로그램에는 이 서버가 들어 있지 않습니다. 그래서 아래 순서대로 직접 연결해야 합니다.

## 먼저 알아 둘 점

> **`--data-root` 없이 연결하면 서버는 교회의 실제 자료를 다룹니다.** 처음에는 3-1의 방법으로 복사본에 연결해 시험하세요. 도구 이름이 같아서, 대화 화면만 보고는 어느 자료를 고치는지 알기 어렵기 때문입니다.

- 서버는 파일을 고치기 전에 자동으로 백업합니다. 백업은 작업 폴더의 `Admin\Mcp\backup`에 90일 동안 둡니다.
- 송출 중에는 파일을 고치지 않습니다.
- Axicultuss나 Axicultus가 켜져 있어도 예배 순서를 저장할 수 있습니다. 저장한 뒤에는 앱에서 예배 순서를 다시 열어야 바뀐 내용이 보입니다.

## 1. 필요한 것

| 항목 | 필요한 경우 |
| --- | --- |
| Windows와 .NET 11 Desktop Runtime | 항상 |
| Claude Code 또는 Claude Desktop | 항상 |
| PowerPoint | 슬라이드를 그림으로 볼 때, 글자 맞춤을 다시 계산할 때 |
| MuseScore Studio 4 | 악보 PPT를 만들 때 |
| homr(악보 그림을 읽는 프로그램) | 옮긴 악보를 원본 그림과 비교할 때. 없어도 나머지 기능은 됩니다 |
| .NET 11 SDK와 이 저장소 | 2단계에서 서버를 빌드하는 PC만 |

## 2. 서버 파일 만들기

저장소의 `bin` 폴더에 있는 파일을 바로 연결하지 마세요. Claude가 서버를 켜 두면 파일이 잠겨서 다음 빌드가 실패합니다. 대신 다른 폴더에 따로 만듭니다.

1. PowerShell을 엽니다.
2. 저장소 폴더로 이동합니다. 대응표(3-2 참고)가 들어 있는 브랜치여야 합니다. 2026년 12월 18일 현재는 `feat/a089-p3-refit`입니다.
3. 아래 명령을 실행합니다.

```powershell
dotnet publish Axicultus.Mcp\Axicultus.Mcp.csproj -c Release -o "$env:LOCALAPPDATA\AxicultusMcpServer"
```

다른 PC에서 쓰려면 이렇게 만든 `AxicultusMcpServer` 폴더를 통째로 복사합니다. 그 PC에는 .NET 11 Desktop Runtime만 있으면 됩니다.

## 3. 작업 폴더 준비하기

### 3-1. 시험할 때: 복사본 만들기

아래 명령은 실제 자료를 복사해 시험용 폴더를 만듭니다. 실제 자료는 읽기만 합니다.

```powershell
pwsh -File tools\AxicultusMcp\New-RehearsalCopy.ps1 -Name test1
```

시험용 작업 폴더는 `%LOCALAPPDATA%\AxicultusMcpRehearsal\test1\data`입니다. 대응표와 설정 파일도 함께 들어 있으므로 3-2는 건너뛰세요.

### 3-2. 실제로 쓸 때: 대응표와 설정 파일 넣기

대응표는 주보의 어느 칸이 어느 순서와 PPT에 들어가는지 적은 파일입니다. 대응표가 없는 예배 순서는 읽기만 되고 고칠 수 없습니다.

1. 아래 명령으로 대응표를 작업 폴더에 복사합니다. 이미 있는 파일은 덮어쓰지 않습니다. 작업 폴더가 `C:\Axicultuss`가 아니면 첫 줄을 고치세요.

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

실제 자료에 연결할 때:

```powershell
claude mcp add --scope user axicultus -- $exe
```

이름을 `axicultus-test`와 `axicultus`로 나누면 어느 자료에 연결했는지 구분할 수 있습니다. 시험할 때는 `axicultus-test`만 등록해 두세요.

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
| 쓰는 도구 | `service_list_save`, `text_write`, `pptx_edit`, `score_compare`, `score_deck_create`, `library_add`, `download_fetch`, `backup_restore` |

`score_compare`는 비교한 결과를 `Admin\Mcp\scores`에 적기만 합니다. `download_fetch`는 인터넷에서 파일을 받습니다.

주보에는 교인의 이름이 들어 있습니다. 도구가 읽은 내용은 Claude와의 대화로 들어가므로, 주보는 대응표에 정한 표만 읽게 하세요.

## 9. 서버를 새 버전으로 바꾸기

1. Claude Code와 Claude Desktop을 모두 끝냅니다. 서버가 켜져 있으면 파일을 바꿀 수 없습니다.
2. 2단계의 `dotnet publish` 명령을 다시 실행합니다.
3. Claude를 다시 켭니다. 위치가 그대로이므로 다시 등록하지 않아도 됩니다.

## 10. 문제가 생겼을 때

서버가 왜 켜지지 않는지 보려면 PowerShell에서 서버를 직접 실행하세요.

```powershell
& "$env:LOCALAPPDATA\AxicultusMcpServer\Axicultus.Mcp.exe"
```

정상이면 `Axicultus.Mcp: working folder`와 작업 폴더가 나오고 입력을 기다립니다. `Ctrl+C`로 끝내세요.

| 메시지나 증상 | 원인 | 할 일 |
| --- | --- | --- |
| `Unknown argument` | 옵션 이름이 틀림. 쓸 수 있는 옵션은 `--data-root`뿐 | 4단계나 5단계의 옵션을 고침 |
| `the working folder … does not exist` | 작업 폴더가 없음 | `--data-root`의 경로를 확인함 |
| .NET을 설치하라는 메시지 | 런타임이 없음 | .NET 11 Desktop Runtime을 설치함 |
| `A show is on air` | 송출 중 | 송출이 끝난 뒤 다시 함 |
| `Another Axicultus.Mcp server … is changing files` | Claude Code와 Claude Desktop이 동시에 고치고 있음 | 한쪽이 끝난 뒤 다시 함 |
| `MuseScore Studio 4 is needed` | MuseScore를 찾지 못함 | MuseScore 4를 설치함. 다른 곳에 설치했으면 환경 변수 `AXICULTUS_MUSESCORE_EXE`에 `MuseScore4.exe`의 경로를 넣음 |
| txt나 PPT를 고치지 못함 | `editableFiles`에 그 파일이 없음 | 3-2의 3번을 함 |
| 찬송가를 찾지 못함 | 찬송가 폴더를 모름 | 3-2의 4번을 함 |

고친 내용을 되돌리려면 Claude에게 "백업 목록을 보여 줘"라고 한 뒤, 되돌릴 작업을 골라 달라고 하세요. `backups`와 `backup_restore` 도구를 씁니다.

Claude Desktop의 로그 파일은 `mcp.log`와 `mcp-server-axicultus.log`입니다. 보통 `%APPDATA%\Claude\logs`에 있습니다.
