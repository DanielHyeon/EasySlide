# Installer (Setup exe for the broadcast PC)

- `Build-Installer.ps1` (pwsh 7): packs the existing Release outputs of Axicultuss and Axicultus plus the .NET 11 runtime installers into `artifacts\installer\Axicultus-Setup-<yyyyMMdd>-<commit>.exe` (IExpress) and copies `설치방법.txt` beside it. Refuses a dirty tree or outputs older than HEAD unless `-AllowDirty`.
- The package also holds `models\Singing` (the singing recognizer's models of a056, about 230 MB): `Build-Installer.ps1` takes them from this PC's `%LOCALAPPDATA%\Axicultus\Singing` and refuses unless their SHA-256 values are the ones `Axicultus.Captions\SingingModels.cs` pins; `Install.ps1` copies the ones missing or different to the installing user's `%LOCALAPPDATA%\Axicultus\Singing`. `models\Kiwi\<version>` (a057, about 130 MB) is made from the release's two archives, kept in the cache and checked against the SHA-256 values `Axicultus.Captions\KiwiModel.cs` pins; its `ready` mark is copied last, so a copy cut short is never taken for whole.
- For a new PC (a085) the package also holds `basedata\<App>\<data folder>` (this PC's `C:\Axicultuss` / `C:\Axicultus` data folders without `Admin\Database\Backups`), `Sys\` in both payloads (from `C:\EasiSlides\Sys`: the original databases, `Defdb.dat`, the help file; a file the build put there wins) and `baseprofile\<App>\` (this PC's settings files: paths into the install folders become `{{AXICULTUSS}}` / `{{AXICULTUS}}`, other paths, the Axicultuss install ID, the OBS secret and window places are left out). `Build-Installer.ps1` refuses while an app runs. `Install.ps1` copies a base data folder only where that folder is missing (and checks it by SHA-256), and the settings only when neither app nor EasiSlides has settings there (files under `%APPDATA%` or `HKCU\Software` keys), writing the targets in for the tokens; test runs (`-RequireUnder`) use `<RequireUnder>\Roaming` and no registry.
- `Install.ps1` (Windows PowerShell 5.1) does the install; `Setup.cmd` starts it from the exe and appends `AXICULTUS_SETUP_ARGS`.
- `Test-Installer.ps1` (pwsh 7): self-test; every install goes to a test folder under `%TEMP%`.

## Known limits

- The `Sys` rule is all-or-nothing: files a new release adds to an existing `Sys` folder do not arrive.
- Junctions and paths over 260 characters inside the data folders are not handled specially by the fingerprint or robocopy.
- Closing the console window mid-copy leaves a partial update; the next run's plan and the backup folder are the way back.
- Backup folders are never pruned.
- The exe is unsigned, and it always returns 0 (the IExpress stub does not pass on the script's exit code); the result is in the summary and the log.
- No check that the data fingerprint would actually detect a change (it uses names, sizes and times, plus content for `Admin` and `Sys`).
