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

대응표는 주보의 어느 칸이 어느 순서와 PPT에 들어가는지 적은 파일입니다. 대응표가 없는 예배 순서는 일반 대응표(3-3 참고)로 준비를 시작할 수 있습니다. 저장하려면 그 예배 순서의 `.json` 파일이 있어야 합니다.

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

### 3-3. 대응표가 없는 예배: 일반 대응표

`일반예배.md`는 자신의 대응표가 없는 예배 순서에 쓰는 대응표입니다. 설치 파일이 다른 대응표와 함께 넣습니다.

1. "예배 순서 목록을 보여 줘"라고 하면 예배 순서마다 `recipe`가 나옵니다. `own`은 자신의 대응표가 있다는 뜻이고, `general`은 없다는 뜻입니다.
2. `general`인 예배를 준비해 달라고 하면 Claude는 목록의 줄을 차례대로 보이고, 줄마다 이번 내용을 묻습니다. 지난번의 성경, 곡, 영상은 옛것으로 봅니다.
3. 다른 예배와 함께 쓰는 txt가 있으면 Claude가 그 이름을 알립니다. 그 파일을 고치면 다른 예배의 화면도 바뀝니다. 서버가 연결된 앱의 목록만 비교합니다. 다른 앱의 목록은 보지 않습니다. 읽지 못한 목록이 있으면 그 이름을 알립니다.
4. Claude가 그 예배의 첫 설정 파일(`<예배 순서 이름>.json`)을 제안합니다. 고쳐도 되는 파일의 경로를 확인하고 승인하세요. 이 파일이 `recipes` 폴더에 없으면 서버는 저장을 거절합니다.

### 3-4. 한 해에 한 번인 예배

`04.송구영신`과 `04.성탄예배`의 대응표도 들어 있습니다. 두 대응표에는 해마다 바뀌는 것이 적혀 있지 않습니다.

- **송구영신**: 올해의 추억의 영상과 카운트다운 영상의 경로를 직접 말해 주세요. Claude는 지난해의 영상을 묻지 않고 다시 쓰지 않습니다.
- **성탄예배**: 지난해의 PPT를 그 해의 새 폴더에 복사한 뒤에 고칩니다. 복사는 Claude에게 맡길 수 있습니다(3-6 참고). 지난해의 폴더는 고치지 않습니다.
- `■2부 예배.txt`는 두 예배가 함께 씁니다.

처음 쓰기 전에 두 `.json` 파일의 `editableFiles`를 3-2의 3번처럼 채우세요.

### 3-5. 예배 순서에 영상과 음원 넣기

"이 영상을 카운트다운 줄에 넣어 줘"처럼 말하고 파일의 전체 경로를 주세요.

- 음량(0-100), 반복, 소리 끄기를 함께 정할 수 있습니다. 하나도 말하지 않으면 그 예배 순서의 미디어 설정으로 재생되고, 나중에 그 설정을 바꾸면 함께 바뀝니다.
- 하나라도 정하면 그 줄은 나머지 값(음량, 좌우 균형, 반복, 소리 끄기, 와이드 화면, 출력 모니터)을 저장한 날의 예배 순서 설정으로 갖습니다. 나중에 예배 순서의 미디어 설정을 바꿔도 그 줄은 바뀌지 않습니다.
- 이미 있던 줄을 새 파일로 바꾸면 옛 줄의 음량, 반복, 소리 끄기는 이어지지 않습니다. Claude가 옛 값을 보이고 그대로 둘지 묻습니다.
- 시작 위치는 정할 수 없습니다.
- 앱이 재생하는 확장자만 됩니다. 확장자 목록은 작업 폴더의 `Admin\Database\VideoExtensions.txt`와 `AudioExtensions.txt`입니다.
- 사진은 영상 줄로 넣을 수 없습니다. "이 사진을 예배 순서에 넣어 줘"라고 하면 Claude가 사진 PPT를 만들어 넣습니다(3-7 참고).
- 크기가 0인 파일은 거절합니다. 복사나 내려받기가 끊긴 파일이니 다시 받으세요.
- 저장한 뒤에는 앱에서 예배 순서를 다시 열고 한 번 재생해 보세요.

### 3-6. 예배 폴더에 새 파일 넣기

Claude가 지난해의 PPT나 받은 자료를 그 예배의 폴더에 복사할 수 있습니다. 도구의 이름은 `service_file_add`입니다. 먼저 폴더를 정해 주세요.

1. 그 예배의 `.json` 파일에 `serviceFolder`를 더하고 그 예배의 자료 폴더를 전체 경로로 적습니다. 한 해의 폴더가 아니라 해마다 같은 바탕 폴더입니다. 한 번만 적으면 다음 해에도 그대로 씁니다. 서버는 이 항목을 쓰지 않습니다. PC마다 다르므로 설치 파일의 대응표에도 없습니다.

```json
"serviceFolder": "D:\\예배자료\\예시\\송구영신"
```

2. 해마다의 파일은 그 아래의 네 자리 해 폴더에 둡니다(`2027`, 다음 해는 `2028`). 서버는 PC의 시계로 올해나 내년의 폴더에만 넣습니다. 바탕 폴더 바로 아래나 다른 해의 폴더에는 넣지 않습니다. 송구영신은 새해의 숫자를 씁니다. 2026년 12월 31일의 예배는 `2027`입니다. 성탄예배는 예배를 드리는 해입니다. 해 폴더를 미리 만들고 받은 자료를 넣어 두어도 됩니다.
3. "지난해의 1부 PPT를 올해 폴더에 복사해 줘"처럼 말합니다. Claude가 원본과 새 파일의 경로를 보이면 확인하고 승인하세요. 해 폴더가 없으면 도구가 만듭니다.

- 한 번에 파일 하나를 새로 만듭니다. 같은 이름의 파일이 있으면 거절합니다. 덮어쓰거나 이름을 바꾸지 않습니다. 눈으로 구별할 수 없는 이름(보이지 않는 글자가 든 이름 등)도 거절합니다.
- 넣을 수 있는 파일은 pptx, txt, jpg, jpeg, png, hwp, hwpx, pdf와 앱이 재생하는 영상과 음원입니다. 크기 제한은 없습니다. 큰 PPT도 읽고 고칠 수 있지만, 클수록 메모리와 시간이 더 듭니다. 64MB가 넘는 PPT는 `pptx_render`와 `pptx_pictures`가 거절하므로 PowerPoint에서 직접 확인하세요.
- 올해의 영상도 이렇게 해 폴더에 넣고, 예배 순서의 영상 줄이 그 파일을 가리키게 합니다. 영상을 직접 해 폴더에 넣어도 됩니다.
- 드라이브의 여유가 파일 크기에 500MB를 더한 것보다 적으면 거절합니다. 복사하는 동안 원본이 바뀌어도 거절합니다. 거절하면 남는 파일이 없습니다.
- 크기가 0인 파일은 거절합니다. 다른 프로그램이 쓰려고 열어 둔 파일도 거절합니다. 내려받기나 녹화가 끝나거나 그 프로그램에서 파일을 닫은 뒤에 다시 하세요.
- 복사하는 중에 서버가 꺼지면 해 폴더에 `.tmp`로 끝나는 파일이 남을 수 있습니다. 다음에 그 폴더에 파일을 넣을 때 답에 그 이름이 나옵니다. 서버는 지우지 않으므로 직접 지우세요.
- 송출 중에는 64MB가 넘는 파일을 거절합니다. 예배가 끝난 뒤에 복사하세요. 작은 파일은 송출 중에도 넣을 수 있습니다.
- 정한 폴더의 밖, 다른 곳을 가리키는 링크, 네트워크에 있는 원본은 거절합니다.
- 드라이브 전체, 앱의 `Admin` 폴더, 찬송가와 복음성가 폴더는 `serviceFolder`로 쓸 수 없습니다. 이 폴더들을 품은 상위 폴더도 안 됩니다.
- 새로 넣은 파일은 같은 준비(같은 작업 id)에서만 `editableFiles`에 적지 않아도 고칠 수 있습니다. 이 허락은 넣은 지 30일이 지나면 끝납니다. 그 뒤에는 적어야 합니다. PC의 날짜가 파일을 넣은 날보다 하루 넘게 이르면 고치지 않습니다. 날짜를 바로잡으세요. 전부터 있던 파일, 원본 파일, 다른 준비에서 넣은 파일은 적어야 합니다. 넣은 뒤에 직접 고치거나 바꿔 넣은 파일도 적어야 합니다.
- 해 폴더에 직접 넣은 파일(예: 받은 설교 PPT)은 전부터 있던 파일입니다. Claude에게 같은 폴더에 새 이름으로 복사해 그 사본을 고치라고 하거나, 그 경로를 `editableFiles`에 적으세요.
- 작업을 되돌려도 넣은 파일은 지워지지 않습니다. 필요 없으면 직접 지우세요.
- 넣은 파일을 직접 고치거나 바꿔 넣었으면 되돌리기는 그 파일을 건너뜁니다. 넣은 지 30일이 지난 파일도 건너뜁니다. 그 파일을 고친 다른 작업을 되돌릴 때도 같습니다. 답에 그 파일의 이름과 이유가 나옵니다. 그 파일도 되돌리려면 `editableFiles`에 적고 다시 되돌리세요.

### 3-7. 예배 순서에 사진 넣기

두 앱의 예배 순서에는 사진 줄이 없습니다. 그래서 사진은 한 장에 하나씩 넣은 새 PPT로 만들고, 그 PPT를 예배 순서에 넣습니다. 도구의 이름은 `picture_deck_create`입니다.

1. 3-6의 1번처럼 `serviceFolder`를 먼저 정합니다.
2. 사진 파일의 전체 경로를 보일 차례대로 말해 주세요. Claude는 사진을 인터넷에서 찾거나 폴더에서 고르지 않습니다. 설명을 넣으려면 설명도 말해 주세요.
3. Claude가 사진, 설명, 새 파일의 경로를 보이면 확인하고 승인하세요.

- 새 파일은 3-6의 규칙을 따릅니다. 올해나 내년의 폴더에만 만들고, 있는 파일은 덮어쓰지 않습니다. 같은 준비에서는 30일 동안 고칠 수 있습니다. 작업을 되돌려도 지워지지 않습니다.
- 화면은 16:9이고 배경은 검은색입니다. 사진은 자르거나 늘이지 않고, 둘레에 여백을 둡니다. 설명은 사진 아래에 두 줄까지 들어갑니다.
- 사진 하나라도 거절되면 파일을 만들지 않습니다. 사진의 규칙은 8에 있습니다.

### 3-8. 특별예배 PPT를 새로 디자인하기

"성탄예배 PPT를 새로 디자인해 줘"처럼 말하면 Claude가 글은 그대로 두고 배경, 글꼴, 색, 자리를 바꾼 파일을 만들어 보여 줍니다. 도구의 이름은 `design_draft`와 `design_apply`입니다. 설교는 바꾸지 않습니다.

1. 3-6의 1번처럼 `serviceFolder`를 먼저 정합니다.
2. 그 예배의 `.json` 파일에 `redesignFiles`를 더하고, 새로 디자인할 PPT를 전체 경로로 적습니다. 이 항목이 없거나 비어 있으면 서버가 거절합니다. PPT는 `serviceFolder`의 올해나 내년 폴더(`2026`처럼 네 자리 숫자)에 있어야 하고, 지난해 폴더의 것은 거절합니다. 그래서 경로도 해마다 고칩니다.

```json
"redesignFiles": [ "D:\\예배자료\\예시\\성탄예배\\2026\\성탄예배-1부.pptx" ]
```

3. Claude가 견본 한 장의 앞뒤 그림을 보입니다. 마음에 들면 나머지 PPT의 초안을 부탁하세요. 이때까지 예배 폴더의 파일은 바뀌지 않습니다.
4. PPT마다 모든 장의 앞뒤 그림(한 번에 네 장씩 보여 줍니다)과 "잃을 수 있는 것"(애니메이션, 전환, 소리와 영상, 가려진 로고, 링크 등)을 확인하고 승인하세요.
5. 승인하면 PPT가 새 디자인으로 바뀝니다. 예전 파일은 옆에 `<이름>-기존디자인.pptx`로 남습니다. 앱에서 예배 순서를 다시 여세요.
6. 방송 PC에 새 글꼴(예: `한컴 말랑말랑 Bold`)이 설치되어 있는지 확인하고, 예배 전에 그 PC에서 바뀐 PPT를 한 번 넘겨 보세요. 서버는 이 PC의 글꼴만 볼 수 있습니다.

- 새 디자인의 파일은 Claude가 자신의 작업 폴더에서 만듭니다. 그래서 Claude Code처럼 파일을 만들 수 있는 곳에서만 됩니다. 서버는 그 파일을 검사하고, 그리고, 바꿔 넣습니다.
- 글이 한 글자라도 다르면 거절합니다. 표, 묶음, 스마트아트, 노트의 글과, 레이아웃과 마스터에 새로 생긴 글도 봅니다. 장의 수나 차례, 번호 목록의 시작 번호가 달라도 거절합니다. 그림 속의 글자, 뒤의 색과 같은 색의 글자, 상자 밖으로 넘친 글은 서버가 알 수 없으니 앞뒤 그림을 한 장도 빼지 말고 보세요.
- 이름이나 폴더 이름에 `설교`가 있는 파일은 `redesignFiles`에 적어도 거절합니다.
- 이 PC에 없는 글꼴, 64MB가 넘는 PPT, 매크로나 엑셀이 든 차트, 파일 밖으로 이어진 그림이나 영상이 있는 PPT는 거절합니다.
- 초안을 만든 뒤에 누가 PPT를 고쳤으면 바꾸지 않습니다. 초안을 다시 만들어야 합니다.
- `-기존디자인` 파일이 이미 있으면 거절합니다. 옮기거나 이름을 바꾸세요. 서버는 덮어쓰지 않습니다.
- `-기존디자인` 파일은 디자인을 바꾸기 바로 전의 PPT입니다. 올해의 글은 그대로 두고 디자인만 되돌리려면 앱과 PowerPoint를 닫고 이 파일을 원래 이름으로 복사해 덮어쓰세요.
- 작업을 되돌리면(`backup_restore`) 더 앞으로 갑니다. 같은 작업에서 먼저 고친 올해의 글도 PPT에서 사라지고, 그 작업의 다른 파일도 되돌아갑니다. 그 글은 `-기존디자인` 파일에만 남습니다. 이 파일은 지워지지 않으니 필요 없으면 직접 지우세요.
- 초안과 그림은 그 작업의 백업 폴더(`Admin\Mcp\backup`)에 있고, 백업과 함께 지워집니다.
- 초안은 이 PC의 PowerPoint로 그리므로 송출 중에는 만들 수 없습니다.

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
2. "01.주일예배 대응표를 읽어 줘": `recipe_get`을 부릅니다. `There is no recipe for`로 시작하는 답이 오거나 답에 `general`이 있으면 3-2의 1번을 다시 하세요.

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

`library_add`, `service_file_add`, `picture_deck_create`, `design_apply`는 운영자가 승인했다는 표시(`operatorApproved`)가 없으면 거절합니다. `text_write`, `pptx_edit`, `service_list_save`, `backup_restore`에는 그 표시가 없습니다. 이 도구들은 승인을 받았는지 스스로 확인하지 못합니다. Claude는 대응표에 따라 전후 비교표를 보이고 승인을 받은 뒤에 이 도구들을 부릅니다. 서버는 대응표의 `.json`이 허락한 목록과 파일, 이번 준비에서 새로 넣은 파일만 고칩니다.

| 구분 | 도구 |
| --- | --- |
| 읽는 도구 | `service_lists`, `service_list_get`, `recipe_get`, `library_find`, `bible_lookup`, `hwp_read`, `text_read`, `pptx_read`, `pptx_render`, `pptx_pictures`, `score_read`, `score_deck_get`, `backups` |
| 쓰는 도구 | `service_list_save`, `text_write`, `pptx_edit`, `score_transcribe`, `score_compare`, `score_deck_create`, `library_add`, `service_file_add`, `picture_deck_create`, `design_draft`, `design_apply`, `download_fetch`, `backup_restore` |

`score_transcribe`는 악보 그림을 읽어 새 악보 파일을 `Admin\Mcp\scores\read`에 씁니다. `score_compare`는 비교한 결과를 `Admin\Mcp\scores`에 적기만 합니다. `download_fetch`는 인터넷에서 파일을 받습니다. `design_draft`는 초안과 그림을 작업의 백업 폴더에 쓰기만 하고 예배 폴더의 파일은 바꾸지 않습니다.

`pptx_edit`는 발표 파일에 사진을 넣고(`insert_picture`), 바꾸고(`replace_picture`), 옮기고(`move_picture`), 지우고(`remove_picture`), 사진 슬라이드를 만듭니다(`picture_slide`). `picture_deck_create`는 사진만 있는 새 발표 파일을 만듭니다. 사진은 이 규칙을 따릅니다.

- JPEG와 PNG 파일만 받습니다. 받다가 끊긴 파일이나 깨진 파일은 거절합니다. 다시 받거나 다른 사본을 주세요. 아이폰의 HEIC 사진은 JPEG로 저장해 주세요.
- 64MB가 넘는 사진이나, 넣으면 발표 파일이 64MB를 넘는 사진은 거절합니다. 크기를 줄여 주세요. 긴 쪽이 3840화소를 넘는 사진은 서버가 줄여서 넣습니다.
- 설명은 사진 아래에 두 줄까지입니다. 더 길면 거절합니다.
- 거절하면 발표 파일은 그대로입니다. 같은 부탁의 다른 편집도 저장하지 않습니다.
- 사진에 함께 적힌 정보(EXIF: 찍은 곳의 GPS 위치, 소유자, 기기, 시각, 작은 미리보기 그림)는 발표 파일에 넣지 않습니다. 사진의 방향은 먼저 바로잡으므로 보이는 모습은 같습니다. 원래 사진 파일은 바뀌지 않습니다.
- `replace_picture`는 예전 사진의 자르기를 버립니다. 묶음(그룹) 안의 사진, 도형을 채운 그림, 배경 그림은 바꾸지 않습니다.
- `picture_slide`는 그 파일의 빈 레이아웃을 씁니다. 빈 레이아웃이 없으면 레이아웃 이름을 알리고 거절합니다.
- 설교 원고의 `사진)` 칸은 사진 슬라이드가 됩니다. 사진 파일을 그날의 자료 폴더에 넣고, 칸마다 어느 파일인지 말해 주세요.

주보에는 교인의 이름이 들어 있습니다. 도구가 읽은 내용은 Claude와의 대화로 들어가므로, 주보는 대응표에 정한 표만 읽게 하세요.

## 9. 서버를 새 버전으로 바꾸기

1. Claude Code와 Claude Desktop을 모두 끝냅니다. 서버가 켜져 있으면 파일을 바꿀 수 없습니다.
2. 새 설치 파일을 실행합니다. 저장소가 있는 PC에서는 2단계의 `dotnet publish` 명령을 다시 실행해도 됩니다.
3. Claude를 다시 켭니다. 위치가 그대로이므로 다시 등록하지 않아도 됩니다.

설치 파일은 이전 서버를 `%LOCALAPPDATA%\AxicultusMcpServer.old-<날짜-시각>`에 남겨 둡니다. 새 서버에 문제가 있으면 Claude를 끝내고 `AxicultusMcpServer` 폴더를 지운 뒤, 이 폴더의 이름을 `AxicultusMcpServer`로 바꾸세요.

설치 파일은 이미 있는 대응표를 바꾸지 않습니다. 이 PC의 대응표가 새것과 다르면 설치 결과에 그 파일의 이름이 나옵니다. 새 대응표는 `%LOCALAPPDATA%\AxicultusMcpServer\Recipes`에 있습니다. 새 규칙을 쓰려면 이름이 나온 파일을 새것에 맞추세요. `.md` 파일은 통째로 바꿔도 됩니다. `.json` 파일은 통째로 바꾸지 마세요. 이 PC의 경로가 적힌 `editableFiles`, `serviceFolder`, `redesignFiles`는 그대로 두고, 나머지 항목만 새것과 같게 고치세요.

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
| `has no recipe settings file of its own` | 그 예배 순서의 `.json` 파일이 없음 | 3-3의 4번을 함 |
| `is not a media file the app plays` | 영상이나 음원이 아닌 파일임. 사진도 여기에 들어감 | 3-5를 봄 |
| `The operator must set the folder first` | 그 예배의 `.json` 파일에 쓸 수 있는 `serviceFolder`가 없음 | 3-6의 1번을 함 |
| `A new file goes into the folder of its year` | 대상이 올해나 내년의 폴더가 아님 | 메시지에 나온 두 폴더 가운데 하나에 넣음. PC의 날짜도 확인함 |
| `was changed by another program during the edit` | 고치는 동안 다른 프로그램이 그 파일을 저장함. 서버는 아무것도 쓰지 않음 | 그 프로그램에서 파일을 닫고 다시 시킴 |
| txt나 PPT를 고치지 못함 | `editableFiles`에 그 파일이 없음. 이번 준비에서 새로 넣은 파일은 3-6의 예외를 봄 | 3-2의 3번을 함. 답에 작업 id가 나오면 같은 준비인지 확인하고 그 id로 다시 시킴 |
| 찬송가를 찾지 못함 | 찬송가 폴더를 모름 | 3-2의 4번을 함 |

고친 내용을 되돌리려면 Claude에게 "백업 목록을 보여 줘"라고 한 뒤, 되돌릴 작업을 골라 달라고 하세요. `backups`와 `backup_restore` 도구를 씁니다. 작업 전체가 되돌아갑니다. 파일 하나만 되돌릴 수는 없습니다. 작업 뒤에 직접 고친 파일도 함께 되돌아가며, 답에 그 파일의 이름이 나옵니다. 직접 고친 내용은 되돌리기가 만든 새 백업에 남습니다. 작업이 같은 파일을 두 번 쓰는 사이에 직접 고친 내용은 그 작업의 백업 폴더에 남고, 답에 그 위치가 나옵니다. 이전 버전의 서버가 시작한 작업은 이런 기록이 없습니다. 그때는 답에 "not known"이라고 나옵니다. 새로 넣은 파일(3-6)은 다릅니다. 직접 고쳤거나 30일이 지났으면 되돌리지 않고 건너뜁니다.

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

송구영신과 성탄예배는 그 예배를 준비할 때 같은 방법으로 정하세요.

찬송가 폴더나 복음성가 폴더를 찾지 못하면 3-2의 4번대로 `service-prep.json`을 만드세요. `bible_lookup`이 개역개정이 아닌 번역본을 쓰면 `bibleVersion`도 이때 적으세요.

### 11-5. 처음 쓰는 주

처음에는 전후 비교표까지만 만들어 보고, 표가 맞을 때 저장을 승인하세요. 저장한 뒤에는 앱에서 예배 순서를 다시 열어 슬라이드를 끝까지 넘겨 보세요.
