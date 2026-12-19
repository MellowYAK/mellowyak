# B1 — Browser, documents, OCR and MCP

Status: IN_PROGRESS. Date: 2026-12-19. Source version: alpha.46 on main. Original target: attached Hey Yak roadmap stage B1, not a new stage number. Base: alpha.32.

## Implemented source

Alpha 35 dedicated Edge Playwright DOM lane; alpha 36 scoped document/ZIP tools and optional OCR; alpha 37 reviewed SSH. Public stdio remains workspace-scoped.

## Verification and remaining tasks

Python syntax and static translation-key checks passed. No Windows build, installation, live external service or customer acceptance was performed by the agent (owner-side YakCompiler workflow). Runtime installation checks, advanced browser workflows/frames, full PDF editing, integrated screenshot OCR and richer multimodal model adapters.

## Next action

Resume from the missing items above using the existing implementation; consult PROJECT_HANDOFF.md and VER/VERSIONINFO.md for source checkpoints. Keep runtime files and secrets outside Git. Do not claim stage completion or a deployed version until its actual conditions are met.

2026-12-19 — Alpha 45: optional session-scoped Google search assistance through one bounded public HTML request; no browser UI, API key or cookie jar. Spelling and general procedural snippets are summarized as untrusted context; no challenge bypass. CLI upstream MCP connection is explicitly opt-in, public stdio unchanged. Live web and Windows verification pending.

2026-12-19 — Alpha 46: Tool-aware Google modes and failure consultation; existing configured MCP discovery and reviewed dispatch reused; actual Google and remote MCP services not live-tested. No Qt, Broker or SelfDevelop changes. Owner Windows build and acceptance pending; see PROJECT_HANDOFF.md.

Alpha 46 — standalone desktop MCP and authenticated loopback REST/MCP API expose the native registry independently of MellowCodex. Existing workspace mode unchanged. Windows owner review, shared action mutex and existing permission fences. Public ChatGPT connector/relay and live client acceptance remain pending.
