@rem User-facing text must use translation keys only, including English. Edit language resources first.
@echo off
setlocal
set "CHECKOUT=%TEMP%\HeyYak-%RANDOM%-%RANDOM%-%RANDOM%"
if exist "%CHECKOUT%" exit /b 1
git clone --quiet --depth 1 --single-branch --branch main https://github.com/MellowYAK/mellowyak.git "%CHECKOUT%"
if errorlevel 1 goto failed
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%CHECKOUT%\tools\YakCompiler\Update.ps1"
if errorlevel 1 goto failed
rmdir /s /q "%CHECKOUT%"
pause
exit /b 0
:failed
pause
exit /b 1
