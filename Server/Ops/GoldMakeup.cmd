@echo off
setlocal DisableDelayedExpansion
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoLogo -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0GoldMakeup.ps1" -Interactive
set "rc=%errorlevel%"
pause
exit /b %rc%
