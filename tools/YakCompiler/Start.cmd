@echo off
setlocal
powershell.exe -NoProfile -File "%~dp0Compile.ps1"
set "result=%errorlevel%"
if not "%result%"=="0" echo Build failed. See the error above.
pause
exit /b %result%
