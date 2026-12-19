# A2 — Model coordination and shell

Status: IN_PROGRESS. Date: 2026-12-19. Source version: alpha.45 on main. Original target: attached Hey Yak roadmap stage A2, not a new stage number. Base: alpha.32.

## Implemented source

Alpha 33 ranked tool catalog plus search/describe; alpha 34 one managed terminal; alpha 37 SSH; existing provider adapters retained; alpha 40 adds declared local model profiles and Whisper/image/speech adapters.

## Verification and remaining tasks

Python syntax and static translation-key checks passed. No Windows build, installation, live external service or customer acceptance was performed by the agent (owner-side YakCompiler workflow). Multiple isolated terminal sessions, formal measured model profiles, complete independent goal verification and deeper planner/recovery integration.

## Next action

Resume from the missing items above using the existing implementation; consult PROJECT_HANDOFF.md and VER/VERSIONINFO.md for source checkpoints. Keep runtime files and secrets outside Git. Do not claim stage completion or a deployed version until its actual conditions are met.

2026-12-19 — Alpha 44: explicit multilingual disk file/folder comparisons bypass provider planning; directory total size includes descendants, with bounded scan, skipped-entry report and reviewed selection. Added generic pre-dispatch intent schema validation + one correction and action routing eligibility. Focused pure Python checks passed. Owner Explorer and Windows build verification pending. Follow-up optional Hebrew normalization/translation model is deferred by user; no dependency added. Read PROJECT_HANDOFF.md for current next action.

2026-12-19 — Alpha 45: local keyboard-layout candidates plus selected-model semantic interpretation; common structured planner across action types, exact original preserved for target/permission guards; optional web guidance, OpenRouter explicit format rejection fallback, local CLI route/interpret/chat/task/tools/call. Owner Windows/model acceptance pending. No specialist model dependency.
