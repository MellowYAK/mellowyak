# A3 — Voice and experience

Status: IN_PROGRESS. Date: 2026-12-19. Source version alpha.40 on main. Preserve WPF companion, voice fallback and activity controls. Alpha 40 adds local Whisper-compatible transcription and TTS through attached audio and MCP model adapters, not live microphone capture. Existing System.Speech PTT/wake fallback remains.

Remaining: microphone-to-local-STT push-to-talk wiring, Hebrew/Russian recognition quality, Hebrew WPF language resources and RTL, complete user-facing activity controls and Windows runtime validation. Continue with the existing media and speech interfaces rather than replacing the WPF host. The owner builds and tests via YakCompiler. Python syntax and static translation references checked; no live model calls or customer acceptance.
