@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0tools\startup.ps1" -Remove
set "result=%errorlevel%"
pause
exit /b %result%
