# A3 — Voice and experience

Status: IN_PROGRESS. Date: 2026-12-19. Source version alpha.43 on main. Preserve WPF companion, voice fallback and activity controls. Alpha 40 adds local Whisper-compatible transcription and TTS through attached audio and MCP model adapters, not live microphone capture. Existing System.Speech PTT/wake fallback remains.

Remaining: microphone-to-local-STT push-to-talk wiring, Hebrew/Russian recognition quality, Hebrew WPF language resources and RTL, complete user-facing activity controls and Windows runtime validation. Continue with the existing media and speech interfaces rather than replacing the WPF host. The owner builds and tests via YakCompiler. Python syntax and static translation references checked; no live model calls or customer acceptance.

2026-12-19 — User requested reuse of EmberVideo Hebrew/Russian/English language handling. Base alpha.40; goal: integrate installed EmberVideo specialized ASR and native TTS with existing media/model and MCP interfaces; no modifications to EmberVideo, no new weights, no Windows build.

Implemented: opt-in Ember ASR, TTS, translation and short speech-to-speech route, with source/target language config and reuse of installed models. Static Python syntax verified, no live Windows/Ember execution. User builds with YakCompiler. Next: actual mic-to-ASR and reply playback, UI locale/RTL and quality validation.

2026-12-19 — Alpha 42: owner requested shared source paths on development PC instead of copying model weights; future independent installer chooses storage folder and reuses audited EmberVideo RC34 selective setup. Includes automatic model aliases and isolated TTS; no model weights committed. Source only, local copy cancellation/configuration evidence is separate, target Windows installer not yet built/validated.

2026-12-19 — Alpha 43: owner alpha.42 build reported missing localization policy header setup_speech.py. Fixed full speech setup localization, embedded script + manifest, and explicit standalone package entries in YakCompiler. Static equivalent localization gate passed 21 source files; localized CLI help and Python syntax passed. Owner should rebuild; Windows compile not performed here.
