# Hey Yak source version continuity

Date: 2026-12-19. Branch: main. Development source: 0.1.0-alpha.46.2. Base: 0.1.0-alpha.32 (7bd5539f30521b1e8886fe7c57803d126f35c287). Windows build, installed version and customer acceptance: not verified. Source-only delivery; owner builds with YakCompiler. Original assignment: implement the attached Hey Yak architecture and reuse relevant MellowCodex capabilities. No MellowCodex or Guard source modified.

## Roadmap stages

- [A0 — Windows accessibility and target fencing](A0/VERSIONINFO.md): IN_PROGRESS; substantial source implementation published, complete exit criteria not established.
- [A1 — Persistent core and execution fence](A1/VERSIONINFO.md): IN_PROGRESS; substantial source implementation published, complete exit criteria not established.
- [A2 — Model coordination and shell](A2/VERSIONINFO.md): IN_PROGRESS; substantial source implementation published, complete exit criteria not established.
- [B1 — Browser, documents, OCR and MCP](B1/VERSIONINFO.md): IN_PROGRESS; substantial source implementation published, complete exit criteria not established.
- [B2 — Learning, skills and scheduling](B2/VERSIONINFO.md): IN_PROGRESS; substantial source implementation published, complete exit criteria not established.
- [A3 — voice and experience](A3/VERSIONINFO.md): IN_PROGRESS; local transcription and speech provider integration added, microphone and locale work remain.
- B3 (recovery, packaging and owner validation): incomplete; build and install are owner-side.

## Source checkpoints (newest first)

- Alpha 46.1: searchable cached local/cloud model catalogs in setup and settings. Source-only hotfix; owner Windows build pending.

- Alpha 46: provider-neutral iterative tools, local conversation/task continuity, diagnostic export, tool-aware optional Google advisor, reviewed Python scripts, system resources, standalone desktop MCP and authenticated loopback API; source-only, owner build pending.

- Alpha 45: general input interpretation, bounded optional background search consultation, local CLI with optional upstream MCP; this source checkpoint.
- Alpha 44: provider-independent disk comparisons, structured routing correction and mandatory development handoff — 52115047bf566a9cd52c4871650f070cd61a1fd5.
- Alpha 43: fix speech setup localization gate and package resources for older/newer YakCompiler — 154d0ae5f2f8c06cc4be507d706c6ae716eff858.
- Alpha 42: selective per-user speech setup and shared development paths, no bundled weights — 77fcc3acc0d5d485800c5bd13b74d44a52179a64.
- Alpha 41: A3 native EmberVideo transcription, translation, TTS and short audio dubbing — a6a89bf50f7cf0a7420bca0c0079a21c9ad609f5.
- Alpha 40: configurable local transcription, image and TTS model adapters — f4ac73f8cba175f1ef6db8ea373fcbf1e16f36be.
- Alpha 39: local capability policy and learned parameterized skill candidates — 4bb5f8394cfc4294d1598f2158f8975143f95a70.
- Alpha 38: reviewed scheduled workspace skills — 38201282b2867049a89907129f9e7957c0902813.
- Alpha 37: reviewed SSH — 4ff72176d6d8dc6f38b4abf4cfb55e06f0728745.
- Alpha 36: PDF/DOCX/XLSX/ZIP/OCR — 0172fa3aca3a27ea65d34a75ca5860c1d9ced40c.
- Alpha 35: dedicated Playwright browser — fd001f2c836225a2ed90309c3dbb2625b36c2d89.
- Alpha 34: warm core and terminal — 314785de56615d6c575b0c4e6f82ddd5f063090d.
- Alpha 33: cached UIA, identity and reviewed skills — b5cbb4c4816c3e796c5be3af9f1d5200b6657dad.
- Alpha 32: original MCP milestone — 7bd5539f30521b1e8886fe7c57803d126f35c287.

See PROJECT_HANDOFF.md and MCP.md for exact usage and restrictions. Continue from the first incomplete roadmap requirement; do not restart or recopy completed work.

- Alpha 46.2: removed invalid empty translation row; equivalent static localization validation passes (509 keys). Windows build pending.
