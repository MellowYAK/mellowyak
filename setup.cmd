@rem User-facing text must use translation keys only, including English. Edit language resources first.
@echo off
setlocal
cd /d "%~dp0"
call build.cmd
if errorlevel 1 exit /b 1
set "V=%LOCALAPPDATA%\HeyYak\runtime"
if not exist "%V%\Scripts\python.exe" py -3.12 -m venv "%V%"
if not exist "%V%\Scripts\python.exe" exit /b 1
"%V%\Scripts\python.exe" -m pip install -r requirements.txt
if errorlevel 1 exit /b 1
start "" "%~dp0dist\HeyYak.exe"
