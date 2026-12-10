@echo off
setlocal
set "TaskRoot=%~dp0.."
if not exist "%TaskRoot%\.tools\powershell\pwsh.exe" (
  echo PowerShell 7 is missing. Run Tools\SetupToolchain.ps1 first.
  pause
  exit /b 1
)
"%TaskRoot%\.tools\powershell\pwsh.exe" -NoProfile -File "%~dp0BuildPackage.ps1" %*
set "TaskExit=%ERRORLEVEL%"
if "%~1"=="" pause
exit /b %TaskExit%
