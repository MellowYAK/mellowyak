# A1 — Persistent core and execution fence

Status: IN_PROGRESS. Date: 2026-12-19. Source version: alpha.39 on main. Original target: attached Hey Yak roadmap stage A1, not a new stage number. Base: alpha.32.

## Implemented source

Alpha 34 private inherited-pipe core, per-request mutex release, clean-completion handshake, job lifetime and global Stop; alpha 39 class policy.

## Verification and remaining tasks

Python syntax and static translation-key checks passed. No Windows build, installation, live external service or customer acceptance was performed by the agent (owner-side YakCompiler workflow). Named-pipe service alternative, independent background jobs, clipboard save/restore, WGC, complete policy UI and desktop-native enforcement.

## Next action

Resume from the missing items above using the existing implementation; consult PROJECT_HANDOFF.md and VER/VERSIONINFO.md for source checkpoints. Keep runtime files and secrets outside Git. Do not claim stage completion or a deployed version until its actual conditions are met.
