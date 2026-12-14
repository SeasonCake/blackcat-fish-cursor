@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0cursor-pack\uninstall.ps1"
set "result=%errorlevel%"
pause
exit /b %result%
