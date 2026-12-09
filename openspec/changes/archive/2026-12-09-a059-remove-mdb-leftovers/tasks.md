# 작업

브랜치 `chore/a059-remove-mdb-leftovers`. 단순 정리라 리뷰 단계 없음.

## 0. 기준

- [x] 0.1 `.mdb`, `OleDb`, `Jet`, `ACE.OLEDB`, `DAO`, `JRO`, `Access`, `ODBC` 검색 결과를 다시 확인한다(제안서의 목록과 다르면 기록)
  - 기록: 제안서보다 넓었다. 주석 처리된 `//using NetOffice.DAOApi;`가 Forms의 폼 11개(cs와 Designer), `LyricsEditorForm`, `gf.cs`, `gfConstants`에, DAO 레코드셋 주석(`//recordset.MoveFirst()`, `//while (!recordset.EOF)`, `//Recordset ... DbDaoController`, `//tableRecordSet.Index`)이 `FrmImport`, `FrmLookupTitles`, `FrmRecoverDeleted`, `FrmSmartMerge`, `FrmMain.Songs`, `FrmExport`, `gfBible`에 있었다. 모두 지웠다. `FrmImport`의 `BtnImportHelper_Click`은 디자이너에 버튼이 없어 이미 쓰이지 않던 처리기였다. `Axicultuss.csproj.user`의 `FrmImportAccessHelper` 항목도 지웠다. `AdminDB/WorshipLists/*.esw`의 `개역개정-20131025.mdb` 항목 ID는 예배 순서 데이터라 그대로 둔다.

## 1. Axicultuss

- [x] 1.1 `FrmImport`: Access 파일 형식 항목, Helper 버튼, `Import_AccessDatabase` 경로를 지운다. `FrmImportAccessHelper`(cs, Designer, resx, ko.resx)를 지운다. `FrmImport(.ko).resx`의 Access 문구를 지운다
- [x] 1.2 `FrmOptions`의 성경 목록 검색에서 `*.mdb`를 뺀다
- [x] 1.3 `gfConstants`: `DefaultDBFilename` 삭제, `Access_Ext` 삭제, Usage/Bible 이름을 `.db`로, `gfConfig`의 `.Replace(".mdb", ".db")` 삭제, `gfDatabase` 백업 이름의 문자열을 `.db`로(결과 파일 이름이 같은지 테스트로 확인)
- [x] 1.4 주석 처리된 DAO/JRO/OleDb 코드 삭제(`gfConstants`, `gf.cs`, `FrmExport(.Designer)`, `FrmGenerateHtml`)
- [x] 1.5 `Axicultuss.csproj`의 `ODBC` 정의 삭제
- [x] 1.6 테스트: `AccessImportTests` 삭제, `BibleVersionCatalogTests`를 `.db`만으로 고침

## 2. Axicultus (WPF)

- [x] 2.1 `ImportExportService`/`ImportExportViewModel`/`ImportExportWindow`에서 Access 가져오기 경로와 `msys` 필터, 관련 resx 문구(ko/en) 삭제
- [x] 2.2 테스트: `ImportExportServiceTests`, `ImportExportViewModelTests`의 Access 사례 삭제
- [x] 2.3 `docs/wpf-migration/02-content-authoring-library.md`의 "SQLite-backed .mdb" 설명 정리

## 3. 저장소

- [x] 3.1 `git rm` `AdminDB/Database/{AxicultusDb.mdb, AxicultusDb-원본.mdb, EsBiblesList.mdb, EsUsage.mdb, AxicultusDb.accdb, AxicultusDb.accdb.dsn}`
- [x] 3.2 `SQLiteTestConsole/Program.cs`의 ACE.OLEDB 주석 삭제

## 4. 확인

- [x] 4.1 두 앱 Debug/Release 빌드(저장소 bin), `dotnet test Axicultuss.Tests`, `dotnet test Axicultus.Tests` 통과
  - 빌드 4개 오류 0, `Axicultuss.Tests` 641 통과(건너뜀 2), `Axicultus.Tests` 4242 통과(건너뜀 22, 실패 0). 모니터가 꺼져 있던 첫 실행에서는 WPF 그림 테스트 121개가 빈 픽셀로 실패했고, main(5a30410e)에서도 같았다. 모니터를 켠 뒤에는 모두 통과
- [x] 4.2 Axicultuss 하니스 전체(`smoke,listformat,editwindows,showkeys,captiontab,captionshow`) 통과
  - 실행 이름 `a059`: PASS 145, FAIL 0, 종료 코드 0, 실제 데이터 비교 23개 모두 `unchanged`(REAL DATA CHANGED 없음). `LEFTOVER POWERPNT` 한 줄이 나왔으나 확인했을 때는 이미 끝나 있었다
- [x] 4.3 검색 결과에 `.mdb`/`OleDb`/`Access` 코드 참조가 남지 않음(문서·변경 기록 제외)
