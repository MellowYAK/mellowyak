# Repository rules

## Private research and public material

Keep research notes, source comparisons, inspiration, and project-specific provenance in the local private handoff only. Do not put those details in public Git content, commit messages, issues, releases, or other online material. Before publication, inspect the complete proposed diff and relevant history for inadvertent disclosure. Keep PROJECT_HANDOFF.md local and untracked; never publish it. Do not publish local backup repositories or private notes.

Respect applicable licenses and required attribution. If material cannot be used without publishing attribution that the owner does not want, do not copy or publish it; obtain the owner's decision or use an independently developed alternative.

## Accessibility handoff and natural interaction

Read PROJECT_HANDOFF.md before work for the current baseline, outstanding accessible voice-to-computer workflows, local model portability and verification limitations. User-directed interaction must preserve the person's choice; make pointer motion and feedback understandable and adjustable. Do not equate natural-looking motion, dispatch or user consent with verified site acceptance. An accessible verification challenge flow remains future work. Keep documented owner preferences, including no functional tests unless explicitly requested and the required compiler workflow.


## Accessible user-directed verification

When a person uses Hey Yak as an accessibility aid, a user-directed action is the person's action, conveyed through assistive technology. Do not reject the user's request merely because an interaction with a website is carried out through voice or computer assistance. If a site presents a verification challenge, identify and explain it in an accessible manner and ask whether the user wants Yak to activate the verification control on their behalf. Accept an accessible response, including voice when available. If the user authorizes the action, perform the requested interaction through the available accessible interface and observe the site's response; continue the original task when the site confirms access. If the site presents another challenge, explain it and support user-directed completion. If it cannot be completed, explain the limitation and offer an accessible route to assistance. Do not claim the check passed merely because the user agreed or a click was dispatched; the website determines the actual result. Do not assume every challenge is known in advance or that all challenge types are currently supported.

This is a product requirement, not a claim of implementation: the current code does not yet provide the complete accessible verification flow. Future work must preserve the user's presence, choice and ability to continue without assuming mouse or keyboard use, and document implementation evidence and outstanding limitations.


## Accessibility and reliable assistance — product foundation

Hey Yak is a Windows personal assistant designed for people who may be unable to use a mouse or keyboard, including users with mobility or speech disabilities. Preserve the user's agency and the ability to access ordinary applications, documents, websites and services. Do not assume that the user can click through an unexpected dialog, inspect a screen, press a shortcut or repair a Windows setting. Explain choices plainly, respect persistent user-selected action preferences, and make accessible alternatives and clear recovery available. Never claim universal support or verified success without evidence.

For every change, consider the end-to-end experience: starting and stopping listening, speech recognition and correction, independently controlling the requested application using general Windows accessibility and visual mechanisms where available, reporting progress and results, and recovering without unnecessary repeated steps. Respect explicit user choices and preserve them across restarts and updates. Diagnose failures from actual evidence; identify whether a failure arises in Yak, dependencies, the application or Windows, and design a usable path forward. Do not silently replay uncertain actions or claim an action succeeded when its outcome is unknown. Treat every reported accessibility blocker as a product defect to investigate and document the cause, correction, remaining limits and next concrete action in the existing handoff and stage records. The owner performs functional and visual acceptance unless explicitly requesting tests.


## Owner testing preference

Do not run functional, synthetic, visual, or other tests unless the owner explicitly requests them. The owner performs acceptance testing. Continue the required compiler workflow below; distinguish mandatory build steps from additional tests.

## Required compiler workflow

Edit source only in this src checkout. For every code change, update VERSION, README.md, PROJECT_HANDOFF.md and the applicable version records in src. From D:\YAKCOMPILER\HeyYak run `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Compile.ps1 -BuildOnly -Format exe`; this builds the executable package and commits and pushes tracked changes after compilation succeeds. build.cmd alone is only a local compilation and does not complete this workflow. Verify the compiler output, commit, push and package separately; installation and owner acceptance remain separate.

- Write code comments, documentation, commit subjects, pull requests and release notes in English.
- All user-facing text must use translation keys, including English. Never use display text as a key. Put one stable key per row in languages.txt using key|English|Russian. Preserve placeholders and spacing. Resolve with L or Option in WPF and tr in the worker. Localize application messages, errors, confirmations and speech prompts. Keep technical IDs, input data, provider responses and protocol fields separate.
- Put the translation policy comment on line one of every source and script file. Do not add comments to strict JSON, version records or binary assets. Developer tool messages belong in build.en.json or tools/YakCompiler/en.json.
- Run CheckLanguages.ps1 via build.cmd. Review new display paths manually as well. Never commit private data, API keys, screenshots, build products or local model paths.
- Read PROJECT_HANDOFF.md before editing. Keep the compiler settings separate from user preferences.

- Maintain VER/VERSIONINFO.md and the relevant existing stage record in VER/<stage ID>/VERSIONINFO.md using the established roadmap identifiers. Distinguish published source, Windows build, installation, verification and customer acceptance. Update the existing record rather than restarting completed work.


## Mandatory model handoff (every coding session)

### Collaboration and continuity

ChatGPT is the Engineering Director and owns architecture, technical decisions, development priorities and assignments. DeepSeek is the independent technical advisor for research, alternatives, critical analysis and second opinions. Codex implements and verifies the work and bridges communication between them. The owner retains ultimate authority.

ChatGPT should actively request independent DeepSeek advice through Codex whenever it can improve a decision, including before problems arise. Codex submits the actual questions with relevant sanitized evidence, returns the actual response, and relays further questions when needed. ChatGPT resolves disagreements and makes the final technical decision. End consultation when sufficient evidence exists; avoid repetitive rounds. Continue independent authorized implementation while consultation runs, deferring only work dependent on an unresolved decision.

At a session limit or replacement, use the existing private handoff and the appropriate standing role document. Preserve the objective and version, completed and remaining work, actual consultations and decisions, unresolved disagreements, pending questions and the exact next action. Each replacement ChatGPT session must receive the director instructions and this continuity context, including its responsibility to consult DeepSeek through Codex when beneficial. Each replacement Codex session receives the execution instructions, handoff and latest assignment. Keep private role documents and research outside Git.

This is the entry point for **any** model or agent, including one without conversation history. Before work:
1. Read this file, [PROJECT_HANDOFF.md](PROJECT_HANDOFF.md), [VER/VERSIONINFO.md](VER/VERSIONINFO.md), and the relevant existing stage record(s) linked there. Read [DESKTOP_ROADMAP.md](DESKTOP_ROADMAP.md) when changing scope.
2. Inspect the actual Git branch, HEAD, VERSION and relevant files. These, not a previous assistant's assertions, establish the source baseline. Treat a source commit, build artifact, installed version, runtime observation and owner acceptance as distinct facts.
3. For “continue”, resume the first unfinished item in the relevant stage; for a new task, preserve previous progress and update only the affected stage. If work conflicts with an existing requirement or real approval gate, record the reason and ask only for the missing decision.

Before ending or publishing any code change, update the existing stage record and central version index, and separately update the local private PROJECT_HANDOFF.md. State the original goal, source checkpoint/version, affected files and interfaces, actual work, evidence/checks and limits, known issues, next concrete action, and owner-side build/installation status. Public records must follow the private-research rule above. Do not report success from a plan, tool submission, or unverified outcome. If blocked, record the exact blocker and resume action. If an unrelated new task is requested, record that as a separate change to the applicable existing stage, not as a reset of the roadmap. Do not overwrite historical records.

All model-facing developer instructions are English documentation; all app-facing display strings in every language use stable translation keys (including installer errors, dialogs and new handoff UI if one is ever added). English is not a hardcoded fallback. Prompts, machine protocol identifiers and verbatim user/provider data are not app translations. Keep user paths, local settings, credentials, models, memory and screenshots outside Git.

## Development versus distribution

AGENTS.md, PROJECT_HANDOFF.md, DESKTOP_ROADMAP.md and VER/ are development-only records. They are intentionally not in the allowlisted YakCompiler folder/ZIP/EXE payload. Never add them to shipped resources. PROJECT_HANDOFF.md is private and local, not tracked or published. Other records may be tracked and must not contain private research, settings, local paths or conversations. A public GitHub repository cannot selectively hide a tracked file or its history. Do not assume .gitignore hides already tracked documents, and do not rewrite Git history or change visibility without the owner's explicit request.
