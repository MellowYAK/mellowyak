@rem User-facing text must use translation keys only, including English. Edit language resources first.
@echo off
setlocal
powershell.exe -NoProfile -File "%~dp0Compile.ps1"
set "result=%errorlevel%"
pause
exit /b %result%
