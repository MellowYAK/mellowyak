# CAPTCHA exam — accessible verification handoff

Status: PAUSED for another owner-directed task. This document is the entry point when work on this subject resumes. It is a development record, not a claim of completed behavior or an instruction to begin work without the owner's request.

## Mandatory orientation

Read AGENTS.md, PROJECT_HANDOFF.md, README.md, VER/VERSIONINFO.md, VER/A2/VERSIONINFO.md and ACCESSIBLE_VERIFICATION_PLAN.md. Inspect actual Git branch, HEAD, VERSION and working tree before editing. Respect the owner's current session instructions. Edit source only in this src checkout. Do not run functional, visual or synthetic tests unless explicitly requested; the owner performs acceptance. For every code change, update VERSION, README, handoff and existing version records, then run the required compiler workflow from the parent directory: `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Compile.ps1 -BuildOnly -Format exe`. Verify build, commit and push separately. Do not assume installation or acceptance from a build.

## Baseline when written

- Branch main, source VERSION 0.1.0-alpha.148, HEAD 658f132b23d9b465847125ababc1ee361bebf1a7. Recheck actual state.
- The alpha.148 compiler reported a successful EXE build and Git push. Build directory: `D:\YAKCOMPILER\HeyYak\Builds\HeyYak-0.1.0-alpha.148\20261220-131803-658f132b-61868fe1`.
- The installed version, runtime results and owner acceptance of this workflow have not been established. Source, committed code, package, installation and acceptance are separate facts.
- The pre-existing untracked `tools/YakCompiler/SDK/` directory is not part of this work; preserve it. This handoff itself is a documentation change after that HEAD.

## User goal and non-negotiable accessibility

Hey Yak is a user-directed Windows accessibility assistant, including for people unable to use hands, mouse, keyboard or speech and people with limited speech or vision. The person remains in control. Do not require the person to click, type, speak, view a screen or install a plugin as the only route. Respect their saved choices and the named application. Recognize that an assistant conveying a person's instruction is an assistive tool; do not reject ordinary user-directed actions merely because an assistant is involved.

When a site presents a verification challenge, notice and describe what is actually observed, ask for the person's accessible instruction or response, act on that instruction using available interfaces, inspect the site's actual response, and continue the original task when the actual state supports it. A checkbox, visual selection, numbers, arithmetic or other challenge may require different assistance. Do not claim a challenge passed from a consent, a click dispatch or an assumed outcome. Offer a clear accessible alternative or support route if the particular challenge cannot be completed. These requirements do not assert universal support or predict a site's decision.

For user-directed posting or submission preserve the person's content and intent; do not invent a service policy or equate input dispatch with service acceptance. Supply consistent product context across models and providers, but do not assume prompts override all model behavior.

## Workflow and implementation status

Six stages are recorded in ACCESSIBLE_VERIFICATION_PLAN.md:

1. Observe and bind: the bounded eight-item source checklist is marked written in alpha.146. It includes UI Automation hints, managed browser frame observation, selected-window visual candidates, target bindings and stale-observation recovery. Coverage is limited; visual interpretation and external browser support are not proven. No owner acceptance of this stage is claimed.
2. Accessible conversation and pending task: four sub-steps. The source checklist marks items 1 and 2 written in alpha.147: bounded pending description and original goal, waiting state/revision, optional observed window identity and fresh re-observation. Items 3 and 4 remain IN PROGRESS after alpha.148: local repeat/cancel phrases and planner guidance exist, but complete accessible response/correction, explicit response-to-target binding, cancellation/completion lifecycle, actual service-result verification and reliable continuation are not complete.
3. User-directed interaction: incomplete. Implement the person's instruction using the freshly observed control, selected browser mode and available accessibility/keyboard/mouse interface. Support bounded checkbox, text/numbers and selectable choices where exposed; image selections and arbitrary challenges may not be available. Handle interruptions and release agent-held input.
4. Outcome and continuation: incomplete. Reobserve and distinguish actual site acceptance, another challenge, visible error or unknown state; retain and resume the original user task appropriately without silently repeating uncertain input.
5. Model/provider continuity: partially addressed by the shared `persona` in worker.py and context in selected visual/planning paths. Full cross-provider coverage and behavior are not established.
6. Owner acceptance and evidence: not performed. Once the implementation is integrated, supply a concrete owner-facing scenario or sandbox if helpful, explain expected behavior and let the owner test. The owner does not want a test request after every intermediate change.

## Source map and important limitations

- `runtime_yak.py`: `surface`, `desktop_snapshot`, `desktop_observe`, `surface_visual_observe`, `surface_visual_target`, `blocking_visual_target`, `target_window_observe`, `browser_verification_observe`, and `BrowserLane.inspect` provide bounded observations. Managed browser frame references and ordinary browser/window references are separate; exact window identity, geometry, hit-testing and freshness matter. Visual output is a candidate, not a fact or authority.
- `runtime_yak.py`: `pending_verification`, `save_pending_verification`, `transition_pending_verification` and `pending_verification_observe` store local conversation-scoped context and recheck an observed window when possible. A saved description is not consent. Do not assume a PID, HWND, stale frame or model output remains valid. Pending lifecycle completion remains unfinished.
- `worker.py`: `persona`, routing and `run_tools` carry accessibility guidance and can record an evidence-backed pending clarification. Existing repeat/cancel phrases are bounded English/Hebrew/Russian commands in chat; voice depends on the existing transcription path and has not been accepted. Do not assume correction, switch access or no-speech use is fully implemented.
- `Interaction.cs` and `Companion.cs`: selected browser interaction and visual assistance settings are saved/passed to the worker. Browser automation-only enforcement is not comprehensive. The managed Playwright browser is Edge-specific and does not automatically control the user's ordinary browser.
- `languages.txt`: all user-facing text must use stable translation keys. Do not hardcode messages in code or use display text as keys.
- Existing unresolved action records represent uncertain previous effects, not ordinary approval preferences. Do not silently clear or replay them. Automatic action approval is a saved user preference and must be honored where applicable.

## Required next action when resumed

Resume existing Stage 2 sub-steps 3 and 4: implement the accessible response/repeat/correction/stop path and explicitly bind the person's instruction to the pending observed interaction; then complete cancellation/resolution, independent service-response observation and original-goal continuation. Inspect the actual call paths and state transitions first. Break difficult work into concrete bounded tasks and continue implementing across steps without pausing merely because the owner has not yet tested intermediate code. If a real blocker prevents completion, state the exact missing part and next action; do not label partial work complete.

Keep development records, user files, credentials, screenshots, personal data and conversation content out of the shipped payload and Git. Do not add a third-party model, browser extension or service as a dependency without appropriate review and user direction. Use Codex internal browser only for the assistant's browser tasks unless the owner changes that preference.