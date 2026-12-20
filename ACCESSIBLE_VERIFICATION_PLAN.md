# Accessible verification and user-directed assistance plan

Status: RESEARCH AND PLAN. Baseline: main, source 0.1.0-alpha.135, 08f00f77. Verify actual Git, version and owner installation before work. This is not a claim of implemented or accepted functionality. Continue the existing A2 stage and preserve the general input milestone.

## Product outcome

A person directs Hey Yak to use an application or service, potentially without mouse, keyboard or speech. Yak notices a possible verification challenge, describes what it can actually observe, supports the person's chosen accessible input and output, acts on the person's instruction, observes the service response, and resumes the original task only when the actual state supports it. Do not treat consent, input dispatch, natural-looking movement or a missing error as proof of acceptance. The person can stop, correct, change their mind or request help. Do not assume every person can see, hear, type, speak, click, solve a puzzle or operate a separate settings window.

For user-directed publishing or submission, retain the person's intent and exact content, respect saved choices and report the service's actual response. An assistant conveying a person's action is an accessibility aid; do not fabricate a service policy or assume acceptance. Model-specific prompting alone cannot guarantee identical behavior.

## Research basis

- W3C, Inaccessibility of CAPTCHA: https://www.w3.org/TR/turingtest/ — visual, auditory, motor and cognitive obstacles differ; no single modality covers everyone.
- W3C, Understanding Accessible Authentication: https://www.w3.org/WAI/WCAG22/Understanding/accessible-authentication-minimum.html — applies to authentication and includes specific alternatives and exceptions; do not represent it as a blanket requirement for every verification challenge.
- W3C, Non-text Content: https://www.w3.org/WAI/WCAG21/Understanding/non-text-content.html — identifies alternative modalities and support as accessibility approaches.
- Google reCAPTCHA accessibility help: https://support.google.com/recaptcha/answer/6175971?hl=en — examples of an audio option and actual widget feedback; availability varies.

## Existing source baseline

Alpha.135 adds possible visible verification-frame hints to the managed browser's bounded inspection. It does not establish that all challenges are detected. The managed browser and physical input routes have different scopes; the managed browser is not automatically the person's existing browser. surface_input requires a fresh target frame and foreground window; desktop observation/click has bounded target references. Vision checkpoints may send a screenshot to a configured provider subject to settings. Chat includes voice and typed interaction, but these facts do not prove accessible end-to-end challenge continuation. Browser mode selection and user-directed challenge instructions exist; complete enforcement, frame interaction and voice consent remain open. User testing, installed version and outcomes are separate facts.

## Stage 1 — Observe and bind

SOURCE CHECKLIST WRITTEN at alpha.146: the eight bounded observation and binding items are in source. Coverage is limited; this is not a claim of universal challenge detection or owner acceptance. Stage 2 accessible continuation remains open.

### Stage 1 source checklist — alpha.146

The owner grouped items 5–8 into one combined mission; do not stop at the boundary between them. The following eight items define the bounded source work for this stage. “Written” means present in source, not owner-tested.

1. **Written:** capture selected-window geometry, physical cursor coordinates and image scale metadata.
2. **Written:** inspect bounded Windows UI Automation labels and report possible verification indicators with provenance and incomplete-coverage status.
3. **Written:** inspect visible candidate frames and their exposed controls in the managed browser, with short-lived references.
4. **Written:** bind eligible Windows UIA candidates to a short-lived window/process/control identity and hit-tested point.
5. **Written:** inspect visible selected-window pixels and bind candidate regions to identity, geometry and freshness. Detect an overlapping root and bind either an available UIA control or a short-lived visual candidate; recheck its identity, pixels and hit test without input. Owner acceptance remains separate.
6. **Written:** bind a unique named or foreground application window, or an observed desktop/blocker reference, to a short-lived task-local surface target. Managed-browser refs remain separate. Coverage depends on supported visible windows; owner acceptance remains separate.
7. **Written:** carry bounded visual descriptions with source, scope and explicit uncertainty through candidate and recheck results into the general task loop. The model output is not a confirmed fact; owner acceptance remains separate.
8. **Written:** route stale or changed observation errors to a scoped fresh-observation suggestion without replaying input; permit window rebinding only after checking the original identity; retain evidence-backed window identity as a non-authorizing pending-task hint. Unrecoverable or ambiguous scope requires reselection. Owner acceptance remains separate.
Identify candidate challenges through bounded UI Automation, browser accessibility, optional visual observation and actual visible frames. Record uncertainty and provenance; do not equate a keyword with a confirmed challenge. Bind a short-lived observation to application, window, process creation identity, frame or element, screen geometry and session. Reobserve after any material change. Support different browsers and ordinary Windows applications without mandatory plugins. Describe controls and visible choices in plain language; preserve the selected scope and disclose unsupported observation.

## Stage 2 — Accessible conversation and pending task

### Stage 2 source checklist — alpha.148

The owner requested a small set of sub-steps and implementation of the first two. “Written” is source status; owner acceptance is separate.

1. **Written:** persist a bounded conversation-scoped pending description, original goal, waiting state and revision. Restoring the state is not consent.
2. **Written:** store an evidence-backed window identity when available and provide a fresh observation target only after rechecking handle, class, PID, creation time and visibility. A missing or changed target remains unavailable; old references are never revived as proof.
3. **In progress:** explicit repeat and cancel phrases are handled locally through chat or available speech transcription, and the planner receives context for answers and corrections. Complete accessible controls across modalities and explicitly bind the person's instruction to the pending interaction.
4. **In progress:** explicit cancellation uses a revision-checked local state transition. Complete independent service-response verification, completion and original-goal continuation without replaying uncertain actions.

Create a bounded pending-interaction state containing the original goal, observed challenge, target binding, available choices and explicit status. Preserve it across model changes and worker restarts without storing secrets or relying on a provider's conversation memory. Ask a concise question and accept text, voice transcription with correction, and existing accessible switches or assistive interfaces where actually supported. Provide accessible stop, repeat, correction and help. Do not assume speech; incomplete speech must be confirmable or correctable. Do not infer agreement from silence or timeouts. Protect against stale targets and accidental duplicate responses.

## Stage 3 — User-directed interaction

After the person's instruction, map the selected response to a freshly observed control using the selected mode and available interface: accessibility patterns, keyboard, pointer or managed browser controls. Support simple activation, text and number entry, choices and image-grid selections where the controls are actually observable. For an image or arithmetic question, distinguish user-provided answer from any proposed description; communicate uncertainty and let the person correct. Never require an inaccessible hotkey or physical fallback. Ensure bounded actions and release agent-held inputs on interruption. Do not claim a universal solver.

## Stage 4 — Outcome and continuation

Inspect the service after action; distinguish success, a new challenge, visible error, blocked observation and unknown result. Keep the pending task available across new prompts and provider changes. Resume the original user request only on evidence sufficient for the next step; offer a user-directed accessible alternative or contact route if the challenge remains inaccessible. Do not replay uncertain inputs automatically.

## Stage 5 — Model and provider continuity

Send a compact, consistent accessibility and user-agency context to all relevant route, action and vision calls, including on new chat and model/provider changes. Keep policy and actual action authority in the local harness rather than trusting model wording; provide observed context and user choice, not full unrelated history. Detect unsupported vision or voice capability and report it clearly. Verify that untrusted page text cannot replace user instruction. Do not assume provider behavior is controlled by a prompt.

## Stage 6 — Owner acceptance and evidence

Owner selects ordinary, non-destructive scenarios and performs acceptance. Evaluate simple checkbox, text/number, image selection, new challenge, failed/unknown outcome, cancellation, no-speech operation, limited speech correction, screen reader/keyboard/switch access when available, provider change and restoration of original task. Record actual app, build, installation, observations and limits, without storing personal content in Git. Use support traces and explicit observation to distinguish source implementation from tested success. Do not run functional, visual or synthetic tests unless the owner requests them.

## Next implementation step

Begin Stage 1 and Stage 2 with a typed pending-state contract and accessible, persistent user-response flow; inspect existing conversation, speech and browser code before changes. Update PROJECT_HANDOFF.md and existing A2 records with each implementation checkpoint. Use the required compiler workflow for code changes. Do not mark the project complete based on this plan.