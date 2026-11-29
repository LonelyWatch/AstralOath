@echo off
setlocal
if not defined ASTRAL_OATH_WORKSPACE set "ASTRAL_OATH_WORKSPACE=D:\UnityProjects\AstralOath"
"%ASTRAL_OATH_WORKSPACE%\.tools\powershell\pwsh.exe" -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0local\Start-R55IsolatedTrial.ps1" -Repository "%ASTRAL_OATH_WORKSPACE%" -TrialRoot "%~dp0." %*
if errorlevel 1 (
  echo.
  echo R55 trial could not start. See the message above.
  if "%~1"=="" pause
  exit /b 1
)
exit /b 0
