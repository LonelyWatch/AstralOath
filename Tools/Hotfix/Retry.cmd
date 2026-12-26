@echo off
setlocal DisableDelayedExpansion
cd /d "%~dp0..\.."
".tools\powershell\pwsh.exe" -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0Build.ps1" -Action Export
if errorlevel 1 (pause & exit /b 1)
pause
