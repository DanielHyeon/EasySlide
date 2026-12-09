# .mdb(Access) 잔재를 지운다

## Why

두 앱은 EasiSlides에서 왔고, EasiSlides는 곡·성경·사용 기록을 MS Access(.mdb)에 OleDb/Jet로 담았다. 지금은 모든 DB 접근이 SQLite다(`DbController`, `DbConnection` = `SQLiteConnection`). 2026-12-09 점검에서 살아 있는 OleDb/Jet/ACE/DAO 코드는 없었다. 남은 것은:

- 두 앱의 **"Access 데이터베이스(.mdb) 가져오기"**: 파일을 SQLite로 열기 때문에 진짜 Access 파일은 "ReadError"로 실패한다(Axicultuss `FrmImport` + `FrmImportAccessHelper`, Axicultus `ImportExportService`/`ImportExportViewModel`/`ImportExportWindow`). 운영자 결정(2026-12-09): 메뉴를 없앤다.
- 성경 목록이 `*.mdb`도 찾는다(`FrmOptions.cs:1033`). Jet 파일이면 조용히 건너뛴다.
- 안 쓰는 상수(`gfConstants.DefaultDBFilename`, `Access_Ext`), `.mdb` → `.db` 치환(`gfConfig.cs:238-239`), 백업 이름의 `"AxicultusDb.mdb"` 문자열(`gfDatabase.cs:280,284`), 주석 처리된 DAO/JRO/OleDb 코드, 쓰이지 않는 `ODBC` 빌드 기호, ODBC `.dsn`.
- 저장소에 든 Access 원본 5개(약 24 MB): `AdminDB/Database/AxicultusDb.mdb`, `AxicultusDb-원본.mdb`, `EsBiblesList.mdb`, `EsUsage.mdb`, `AxicultusDb.accdb`. 코드는 이 파일들을 쓰지 않는다(옆의 `.db`를 쓴다).

사용 흐름: 곡 가져오기(Import), 성경 목록(설정), 백업.

## What Changes

- 두 앱에서 Access 가져오기를 없앤다: 파일 형식 목록의 Access 항목, Access Helper 창과 그 버튼, 관련 코드·리소스 문구(ko/en)·테스트. 다른 가져오기 형식(EasiSlides XML, 텍스트, JSON 등)은 그대로다.
- 성경 목록은 `.db`만 찾는다.
- 상수는 `.db` 이름으로 고치고 안 쓰는 것은 지운다. `.Replace(".mdb", ".db")`를 없앤다. 백업 파일 이름은 `.db` 이름에서 만든다(만들어지는 이름은 같다).
- 주석 처리된 DAO/JRO/OleDb 코드, `ODBC` 정의, `AdminDB/Database/AxicultusDb.accdb.dsn`을 지운다.
- 저장소에서 위 Access 원본 5개를 지운다(git 이력에는 남는다).
- "Compact and Repair Databases" 메뉴 문구는 SQLite VACUUM을 하므로 그대로 둔다.

## Non-goals

- 설치 폴더(`C:\Axicultuss`, `C:\Axicultus`, `C:\EasiSlides`)의 `.mdb` 파일은 건드리지 않는다(실데이터). 설치 파일도 그것을 지우지 않는다.
- `.mdb` → `.db` 변환 기능을 새로 만들지 않는다.
- `SQLiteTestConsole/`(솔루션 밖)의 주석은 지우되 프로젝트는 그대로 둔다.

## 영향

- 라이브 송출, 미리보기, Office interop, DB 동기화, 모니터 배치: 영향 없음.
- 저장된 데이터: 바뀌지 않는다. 설정 키도 그대로다.
- 운영자에게 보이는 변화: 가져오기 창의 Access 항목과 Access Helper가 없어진다.
