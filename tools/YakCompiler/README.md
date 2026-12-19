# Hey Yak Windows compiler

Run Update.cmd from a separate download location. It fetches MellowYAK/mellowyak main and updates only the compiler files under `D:\YAKCOMPILER\HEYYAK`. Earlier files are backed up under Backups. Keep local settings in YakCompiler.settings.json. Existing Builds and other compiler projects are untouched.

## Build

Use Windows x64, Windows PowerShell 5.1, .NET Framework 4.8 with System.Speech and internet access. No system Python or pip is needed. Without Git, local builds fetch a commit-specific GitHub source archive. Update.cmd still requires Git. Copy the entire HEYYAK directory including SDK/Portable to reuse the verified runtime, pip wheel and dependency wheels on another Windows computer. The cache is keyed by the dependency list. Use -PrepareOnly to fill it without compiling or publishing. No GitHub CLI is needed for local builds. Run Start.cmd. Choose 1 or Enter for local output. Option 2 explicitly publishes the selected assets as a prerelease with authenticated gh. No existing release is overwritten.

| Key | output_format | Contents |
| --- | --- | --- |
| Z | zip | ZIP and expanded HeyYak folder, default |
| E | exe | Single self-extracting launcher |
| B | both | ZIP, folder and launcher |
| F | folder | Expanded folder only, local builds |

Press Enter at the format prompt to use the JSON default. For unattended local output use `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Compile.ps1 -BuildOnly -Format zip`. When `src` beside the installed compiler is a Git checkout of MellowYAK/mellowyak on main, the compiler checks origin/main, builds that local source, then commits tracked changes and pushes main only after the EXE build succeeds. Use `-CommitMessage "..."` for a specific commit subject. Add new files explicitly with Git before running the compiler; it stages tracked changes with `git add -u`. If no local checkout exists, the compiler builds a fresh GitHub clone and does not push. For example, `Builds\HeyYak-0.1.0-alpha.19\20261219-010101-abcdef12-12345678`. VERSION.txt identifies the built source commit. Every build gets its own directory even when the same commit is built twice.

## Portable use

Extract the entire ZIP and run HeyYak.exe, or launch the EXE from the expanded folder. Keep Python and the workers beside the application. The single EXE option expands its embedded package once under %LOCALAPPDATA%\HeyYak\Packages per distinct archive. It creates no installer, shortcuts or system Python environment. Windows .NET Framework 4.8 and System.Speech remain required. No models, credentials, histories or user settings are bundled.

The compiler downloads CPython 3.12.10 x64 embedded from python.org, compares SHA-256 with its published Sigstore bundle digest and stages compatible binary wheels from requirements.txt. This digest check is not an independent verification of the signer. A worker import check and archive inventory check precede delivery. No API call is made. Keep SHA256SUMS.txt beside the artifacts. A failed publish retains the local output.
