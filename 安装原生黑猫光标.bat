@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0cursor-pack\install.ps1"
set "result=%errorlevel%"
pause
exit /b %result%
