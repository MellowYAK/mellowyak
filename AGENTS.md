# Repository rules

- Write code comments, documentation, commit subjects, pull requests and release notes in English.
- All user-facing text must use translation keys, including English. Never use display text as a key. Put one stable key per row in languages.txt using key|English|Russian. Preserve placeholders and spacing. Resolve with L or Option in WPF and tr in the worker. Localize application messages, errors, confirmations and speech prompts. Keep technical IDs, input data, provider responses and protocol fields separate.
- Put the translation policy comment on line one of every source and script file. Do not add comments to strict JSON, version records or binary assets. Developer tool messages belong in build.en.json or tools/YakCompiler/en.json.
- Run CheckLanguages.ps1 via build.cmd. Review new display paths manually as well. Never commit private data, API keys, screenshots, build products or local model paths.
- Read PROJECT_HANDOFF.md before editing. Keep the compiler settings separate from user preferences.

- Maintain VER/VERSIONINFO.md and the relevant existing stage record in VER/<stage ID>/VERSIONINFO.md using the established roadmap identifiers. Distinguish published source, Windows build, installation, verification and customer acceptance. Update the existing record rather than restarting completed work.
