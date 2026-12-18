@echo off
setlocal
cd /d "%~dp0"
set "NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "W=%NET%\WPF"
set "SPEECH="
for /r "%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\System.Speech" %%s in (System.Speech.dll) do if exist "%%s" set "SPEECH=%%s"
if not defined SPEECH (
 echo System.Speech missing. Enable .NET Framework 4.8 on Windows x64.
 exit /b 1
)
if not exist dist mkdir dist
"%NET%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:dist\HeyYak.exe /r:"%W%\PresentationCore.dll" /r:"%W%\PresentationFramework.dll" /r:"%W%\WindowsBase.dll" /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:"%SPEECH%" /resource:mascot.png,mascot.png /resource:motion.png,motion.png /resource:languages.txt,languages.txt Companion.cs Studio.cs NativeModels.cs
if errorlevel 1 exit /b 1
copy /y worker.py dist\worker.py >nul
if errorlevel 1 exit /b 1
copy /y runtime_yak.py dist\runtime_yak.py >nul
if errorlevel 1 exit /b 1
echo Built dist\HeyYak.exe
