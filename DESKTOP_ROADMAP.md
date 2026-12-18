# Hey Yak desktop roadmap

## Scope and delivery

Focus on the desktop companion and cloud providers. Leave local tuning available. Keep stable provider IDs and translation keys. The owner compiles on Windows through YakCompiler. Stages 14–16 share one source version, 0.1.0-alpha.18. Stages 17 and 18 ship together in alpha.18. Stages 19–21 have partial implementations.

## Alpha 18 implementation status

- Chat bubbles, incremental cloud chat, opt-in folded previews, file drop, local archive, tone, context menu, wake phrase, fullscreen hiding and editable encrypted instruction templates are wired in source. No automatic execution of saved templates.
- Catalog loading is user initiated. Manual IDs remain available. Provider-reported usage is per answer. No billing reconciliation. A JSON reply can be read on a streaming request. Unsupported streams or interrupted requests are never silently submitted twice.
- Browser tasks bind to one visible UI Automation document with an HTTP(S) URL. Other tabs and browser chrome are excluded from control observation. Window screenshots, when enabled, still cover the window. DOM integration is open.
- Task execution allows one invalid proposal refresh within seven planning calls and checks elapsed time between steps. User approval and plan review remain mandatory. MCP lists up to eight pages and previews schemas.
- Scoped chat recall uses two recent exchanges and an earlier match ranked by term rarity and shared context. No embedding model is installed. Local archive management supports editing, deletion and explicit export. Skills are templates, not learned executable sequences.

## 14 · Character layers

Rig.cs builds a WPF vector yak from a body, head, horns, eyes, pupils, eyelids, brows, muzzle, mouth and two paws. Motion.cs supplies a shared clock. A head pivot and separate eye offsets follow the active task pointer. Speech events animate jaw opening by timing. The original sprite option retains the earlier poses. No phoneme-specific mouth shapes are supplied.

## 15 · Reactions

| Trigger | Response |
| --- | --- |
| Idle | Breathing, blinking, scanning and stretching |
| One minute at rest | Closed eyes and lowered head |
| Hover or typing | Wake and glance toward input |
| Thinking | Raised gaze and scratching gesture |
| Listening or speaking | Lean or timed mouth movements |
| Physical task | Miniature desk, mouse press and anonymous key lights |
| Approval or failure | Asymmetric brows or puzzled tilt |
| Reply | Raised paws and bounce |

Reduced motion keeps static expressions. Minimize animation work when hidden. Never log pointer coordinates or typed characters for animation.

## 16 · Placement

Placement.cs separates clicks from dragging at five logical units. Save the monitor name, right and bottom offsets, zoom and theme under LocalAppData. Recompute bounds on display and work area changes. Use the primary display when the saved monitor is absent. Settings resets placement and size. Keep chat and Stop at normal scale.

### Owner checks after compilation

1. Compare both themes, reduced motion and hidden tray behavior. Speak a reply and interrupt it.
2. Drag with chat open and folded. Check both size limits, negative monitor origins, mixed scaling, restart and monitor removal.
3. Try ordinary chat and an approved window task. Verify that approval remains readable and Stop interrupts work. Confirm that silent mode hides the desk.

## 17 · Conversation UI

Separate conversation history from task receipts. Render localized bubbles, provider identity, pending and interrupted responses. Add worker progress events for chat streaming with a complete-response fallback. Persist only completed messages when memory is enabled. Keep partial model output away from action dispatch.

## 18 · Cloud setup

Prioritize OpenAI, Claude and OpenRouter. Load model lists on explicit request, expose errors and retain manual IDs. Add opt-in per-provider Windows DPAPI storage with removal and session-only fallback. Never send credentials to another provider. Preserve per-request data disclosure.

## 19 · Browser and Windows

Add a scoped browser adapter with origin and tab checks, accessible element references and post-action evidence. Invalidate targets after navigation. Preserve UI Automation fallback, read-only mode and explicit approval for changes.

## 20 · Task continuity

Extend the encrypted plan checkpoint and receipt journal. Bound retries and runtime, expose pause and resume, and require review after uncertain effects. Never automatically replay an unverified external change.

## 21 · Personal memory

Add opt-in local semantic retrieval scoped by provider and account. Let users inspect, correct, export and delete memories and derived indexes. Store editable skills separately. A remembered action cannot authorize future execution.
