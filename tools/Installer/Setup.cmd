@echo off
rem Launched by the self-extracting Setup exe (IExpress) from its temp folder. Keep this file pure ASCII.
rem The IExpress stub may be 32-bit: prefer the 64-bit Windows PowerShell so Program Files and robocopy are the 64-bit ones.
rem AXICULTUS_SETUP_ARGS is appended to the Install.ps1 call (other install folders, -PlanOnly, ...).
rem AXICULTUS_SETUP_NOPAUSE=1 skips the final pause (self-test only).
setlocal
set "PSEXE=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if exist "%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe" set "PSEXE=%SystemRoot%\Sysnative\WindowsPowerShell\v1.0\powershell.exe"
"%PSEXE%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install.ps1" %AXICULTUS_SETUP_ARGS%
set "RC=%ERRORLEVEL%"
echo.
if not "%AXICULTUS_SETUP_NOPAUSE%"=="1" pause
exit /b %RC%
