# Installer (Setup exe for the broadcast PC)

- `Build-Installer.ps1` (pwsh 7): packs the existing Release outputs of Axicultuss and Axicultus plus the .NET 11 runtime installers into `artifacts\installer\Axicultus-Setup-<yyyyMMdd>-<commit>.exe` (IExpress) and copies `설치방법.txt` beside it. Refuses a dirty tree or outputs older than HEAD unless `-AllowDirty`.
- `Install.ps1` (Windows PowerShell 5.1) does the install; `Setup.cmd` starts it from the exe and appends `AXICULTUS_SETUP_ARGS`.
- `Test-Installer.ps1` (pwsh 7): self-test; every install goes to a test folder under `%TEMP%`.

## Known limits

- The `Sys` rule is all-or-nothing: files a new release adds to an existing `Sys` folder do not arrive.
- Junctions and paths over 260 characters inside the data folders are not handled specially by the fingerprint or robocopy.
- Closing the console window mid-copy leaves a partial update; the next run's plan and the backup folder are the way back.
- Backup folders are never pruned.
- The exe is unsigned, and it always returns 0 (the IExpress stub does not pass on the script's exit code); the result is in the summary and the log.
- No check that the data fingerprint would actually detect a change (it uses names, sizes and times, plus content for `Admin` and `Sys`).
