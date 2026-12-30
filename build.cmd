@rem User-facing text must use translation keys only, including English. Edit language resources first.
@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0CheckLanguages.ps1"
if errorlevel 1 exit /b 1
set "NET=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "W=%NET%\WPF"
set "SPEECH="
for /r "%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\System.Speech" %%s in (System.Speech.dll) do if exist "%%s" set "SPEECH=%%s"
if not defined SPEECH (
 powershell.exe -NoProfile -Command "(Get-Content -Raw build.en.json | ConvertFrom-Json).speech"
 exit /b 1
)
if not exist dist mkdir dist
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0PackCharacters.ps1"
if errorlevel 1 exit /b 1
"%NET%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:dist\HeyYak.exe /r:"%W%\PresentationCore.dll" /r:"%W%\PresentationFramework.dll" /r:"%W%\WindowsBase.dll" /r:"%W%\UIAutomationProvider.dll" /r:"%W%\UIAutomationTypes.dll" /r:System.Security.dll /r:System.Xaml.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:"%SPEECH%" /resource:mascot.png,mascot.png /resource:StudioTheme.xaml,StudioTheme.xaml /resource:motion.png,motion.png /resource:desktop_yak_states.png,desktop_yak_states.png /resource:desktop_yak_listening.png,desktop_yak_listening.png /resource:settings_yaks.png,settings_yaks.png /resource:settings_advanced_yak.png,settings_advanced_yak.png /resource:VERSION,VERSION /resource:languages.txt,languages.txt /resource:languages.he.txt,languages.he.txt /resource:languages.ar.txt,languages.ar.txt /resource:themes.json,themes.json /resource:actions.json,actions.json /resource:scenes.json,scenes.json /resource:dist\characters.zip,characters.zip /resource:words.json,words.json /resource:setup_speech.py,setup_speech.py /resource:speech_runtime.py,speech_runtime.py /resource:speech_source_manifest.json,speech_source_manifest.json Companion.cs Backup.cs Look.cs Runs.cs Small.cs Trail.cs Overlay.cs Mouth.cs Palette.cs Tongues.cs Characters.cs Feelings.cs Configs.cs Studio.cs NativeModels.cs ManagedLocal.cs Interaction.cs SetupWizard.cs Plan.cs Motion.cs Tick.cs Newest.cs Sizes.cs Later.cs Rig.cs Placement.cs Chat.cs Extras.cs Microphone.cs Ear.cs Wake.cs Team.cs VoiceOptions.cs WhatsNew.cs DeviceArt.cs
if errorlevel 1 exit /b 1
"%NET%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:dist\YakCalibration.exe /r:"%W%\PresentationCore.dll" /r:"%W%\PresentationFramework.dll" /r:"%W%\WindowsBase.dll" /r:"%W%\UIAutomationProvider.dll" /r:"%W%\UIAutomationTypes.dll" /r:System.Xaml.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /resource:languages.txt,languages.txt /resource:languages.he.txt,languages.he.txt /resource:languages.ar.txt,languages.ar.txt /resource:themes.json,themes.json /resource:words.json,words.json /resource:practice.html,practice.html /resource:practice_second.html,practice_second.html /resource:practice_site.html,practice_site.html /resource:StudioTheme.xaml,StudioTheme.xaml /resource:VERSION,VERSION Calibration.cs Shell.cs Results.cs Practice.cs PracticePaint.cs PracticeFiles.cs PracticeSkills.cs PracticeVision.cs Wizard.cs Eyes.cs Tick.cs Newest.cs Sizes.cs Palette.cs Tongues.cs Configs.cs Improve.cs DeviceArt.cs Guide.cs WhatsNew.cs
if errorlevel 1 exit /b 1
copy /y worker.py dist\worker.py >nul
if errorlevel 1 exit /b 1
copy /y runtime_yak.py dist\runtime_yak.py >nul
if errorlevel 1 exit /b 1
copy /y runs.py dist\runs.py >nul
if errorlevel 1 exit /b 1
copy /y studio.py dist\studio.py >nul
copy /y models.py dist\models.py >nul
if errorlevel 1 exit /b 1
copy /y engine.py dist\engine.py >nul
copy /y expert_plan.py dist\expert_plan.py >nul
if errorlevel 1 exit /b 1
copy /y tuner.py dist\tuner.py >nul
copy /y improve.py dist\improve.py >nul
if errorlevel 1 exit /b 1
copy /y bench.py dist\bench.py >nul
if errorlevel 1 exit /b 1
copy /y health.py dist\health.py >nul
if errorlevel 1 exit /b 1
copy /y ceiling.py dist\ceiling.py >nul
if errorlevel 1 exit /b 1
copy /y sight.py dist\sight.py >nul
if errorlevel 1 exit /b 1
copy /y custom.py dist\custom.py >nul
if errorlevel 1 exit /b 1
copy /y adapters.py dist\adapters.py >nul
if errorlevel 1 exit /b 1
copy /y optimizer.py dist\optimizer.py >nul
if errorlevel 1 exit /b 1
copy /y planner.py dist\planner.py >nul
if errorlevel 1 exit /b 1
copy /y probe.py dist\probe.py >nul
if errorlevel 1 exit /b 1
copy /y catalogue.py dist\catalogue.py >nul
if errorlevel 1 exit /b 1
copy /y hardware.py dist\hardware.py >nul
if errorlevel 1 exit /b 1
copy /y history.py dist\history.py >nul
if errorlevel 1 exit /b 1
copy /y engines.py dist\engines.py >nul
copy /y contest.py dist\contest.py >nul
copy /y backup.py dist\backup.py >nul
if errorlevel 1 exit /b 1
copy /y exam.py dist\exam.py >nul
if errorlevel 1 exit /b 1
copy /y usage_report.py dist\usage_report.py >nul
if errorlevel 1 exit /b 1
copy /y LICENSE-APACHE-2.0.txt dist\LICENSE-APACHE-2.0.txt >nul
if errorlevel 1 exit /b 1
copy /y THIRD_PARTY_NOTICES.md dist\THIRD_PARTY_NOTICES.md >nul
if errorlevel 1 exit /b 1
copy /y graphics_capture.py dist\graphics_capture.py >nul
if errorlevel 1 exit /b 1
copy /y seen.py dist\seen.py >nul
if errorlevel 1 exit /b 1
copy /y setup_speech.py dist\setup_speech.py >nul
if errorlevel 1 exit /b 1
copy /y speech_runtime.py dist\speech_runtime.py >nul
if errorlevel 1 exit /b 1
copy /y speech_source_manifest.json dist\speech_source_manifest.json >nul
if errorlevel 1 exit /b 1
copy /y languages.txt dist\languages.txt >nul
copy /y languages.he.txt dist\languages.he.txt >nul
copy /y languages.ar.txt dist\languages.ar.txt >nul
if errorlevel 1 exit /b 1
copy /y model-list.json dist\model-list.json >nul
if errorlevel 1 exit /b 1
copy /y words.json dist\words.json >nul
if errorlevel 1 exit /b 1
echo dist\HeyYak.exe
