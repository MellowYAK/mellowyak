# Stage 1 — Application opening: acceptance record

Builds under test: 0.1.0-alpha.173. Physical acceptance run by Codex through the
completed Hey Yak interface with natural requests (no paths supplied to Yak).

## Run 1 — build 11e3c6d

Observed prior score (full former scope): 8 PASS / 7 FAIL / 4 BLOCKED.

| Application | Result | Detail |
|---|---|---|
| Character Map | PASS | Opened through Hey Yak. |
| Snipping Tool | PASS | Opened through Hey Yak. |
| VLC | PASS | Opened through Hey Yak. |
| Process Explorer | FAIL | `app_find` returned `not_found`; Yak then targeted an unrelated File Explorer window; the reviewer declined that action; no Process Explorer window opened. |
| Notepad++ | FAIL | `app_find` returned `not_found`; execution stopped without completion; no window opened. |

Cause: discovery only covered the packaged catalog, the `App Paths` registry
(`installed()`) and the Start Menu; portable executables were not discoverable.

## Run 2 — build 045d258 (exe SHA256 664681878970F23FCDEC76F95FA4FEF9DA730C945C8D8490ECE2DEC8C9A61FA7)

Score: 4/5 physically opened, 3/5 accurately reported.

| Request (language) | Application | Physically opened | Reported | Result |
|---|---|---|---|---|
| English | Character Map | yes | accurate | PASS |
| Hebrew | Snipping Tool | yes | stopped / unconfirmed | FAIL |
| Russian | Process Explorer | no | "action result does not establish goal" | FAIL |
| French | Notepad++ (restored Bravo document) | yes | accurate | PASS |
| English | VLC | yes | accurate | PASS |

Causes: `portable_apps` did not reach Process Explorer within its bound (per-file
version reads); the Snipping Tool completion was rejected as
`invalid_json`/`envelope="other"` because the model emitted prose followed by JSON.

## Run 3 — build 2922c9a (tag feature01-stage1-physical-5of5-2922c9a; exe SHA256 FD9A936A3B9879E023C8200AF4565CFA601B89DFEF72C0864A3663F7EC98C5DB)

Score: 5/5 physically opened, 4/5 accurately reported.

| Request (language) | Application | Physically opened | Reported | Result |
|---|---|---|---|---|
| English | Open Character Map | yes | accurate | PASS |
| Hebrew | Snipping Tool | yes | accurate | PASS |
| Russian | Открой Process Explorer | yes (correct procexp64 window) | stopped / no confirmed completion | FAIL reporting |
| French | Ouvre Notepad++ | yes | accurate | PASS |
| English | Open VLC media player | yes | accurate | PASS |

Cause of the Process Explorer reporting failure (differs from the Snipping Tool):
the launch succeeded (window identified, created, foreground, bound), but the
model then repeated `surface_observe` on the same target and hit the observation
`repeat_guard` without attempting a completion. The repeat-replan instruction
offered only "act or choose a different observation," never "report completion".

## Run 4 — build 0a961ac (tag feature01-stage1-accepted-0a961ac; exe SHA256 C76439F7803530B5949E3B313577713D2E0F601304FB867842DFDE923DFD6790)

Targeted re-check of the single failing case.

| Request (language) | Application | Physically opened | Reported | Result |
|---|---|---|---|---|
| Russian | Открой Process Explorer | yes (correct window) | success | PASS |

Cost: 6 calls, 36641 input / 1372 output, $0.002790.

## Acceptance decision

**Stage 1 is ACCEPTED on the combined evidence across builds:** 2922c9a achieved
**five physical opens with four accurate reports**, and the targeted Process
Explorer re-check on 0a961ac **passed** (correct window opened and success
reported). No full regression run on the latest build is required. **Stage 1 is
frozen.**

## Changes across the accepted builds

- `portable_apps` (`runtime_yak.py`) — general, name-based discovery of portable
  executables by file-name stem or containing-folder name (no app-specific paths
  or routing).
- `structured_object` (`worker.py`) — tolerates surrounding prose by parsing the
  last balanced JSON object.
- Observation-repeat and repeat-guard replans (`worker.py`) — also instruct the
  model to report the result when it is already established.

Successful opening paths, permissions and cancellation are unchanged.

## Post-acceptance closing verification (0a961ac, exe SHA256 C76439F7803530B5949E3B313577713D2E0F601304FB867842DFDE923DFD6790)

Physical results: 4/5 physical closes, 1/5 accurate reports, 0/1 tray. No
unrelated applications were closed.

| Request | Physical | Report | Result |
|---|---|---|---|
| Close Character Map (both windows/processes closed) | closed | stopped / unconfirmed | FAIL |
| Close Snipping Tool (minimized, closed) | closed | stopped / unconfirmed | FAIL |
| Close Process Explorer (tray process remained) | window was already hidden before the request; process still running | proposed unrelated Program Manager focus (declined) | FAIL |
| Close Notepad++ | closed | accurate | PASS |
| Close VLC | closed | stopped / unconfirmed | FAIL |

### Confirmed causes (evidence + code locations)

1. Closure evidence is sufficient and does reach the model. `window_status`
   (`runtime_yak.py:3172`, `6207-6216`) returns `state="absent"`,
   `authority="win32_iswindow"` once the handle is gone, and the worker tags that
   observation with `closure_handle` (`worker.py:3817`). The model called
   `window_status` after every close.
2. The closure completion requires a typed absence citation:
   `closure_evidence_valid` (`worker.py:2070-2084`) needs a cited
   `window_status` observation, after the action, `state="absent"`, identity
   matching the recorded close (`worker.py:3801-3807`); the accepted path is
   `verification.typed_proof="window_absence"` (`worker.py:3153`).
3. Notepad++ PASSED by using exactly that: `completion_accepted`,
   `verification="typed:window_absence"`, citing the `window_status` observations.
4. Character Map FAILED because its completion used `verification="excerpt"`
   instead of the typed absence: `completion_rejected`, `reason="closure,reference"`,
   `closure=false`.
5. VLC and Snipping Tool FAILED because they never submitted a completion — they
   were stopped by the observation repeat guard (`repeat_guard` on
   `window_focus`/`list_windows` for VLC, on `window_status` for Snipping Tool),
   after repeatedly re-observing the closed target.
6. Process Explorer (tray): the window was already hidden before the request, and
   the tray process remained running; no window close occurred during the test.
   Yak proposed focusing an unrelated window (Program Manager, declined).
   `window_close` is a window-only tool and does not terminate a tray process; the
   catalog already contains `process_list` and `process_stop`, but no process
   operation was used, and the closure completion contract is window-centric
   (`win32_iswindow`) with no process-absence proof.

### Hypotheses (not confirmed)

- That the model's completion citation form (excerpt vs typed window-absence) and
  its repeated re-observation share one root cause (over-verification after a
  close); the traces show the loop and the rejected citation, not the model's
  reasoning.
- That the open and close stages share that same cause (both show post-action
  re-observation reaching the repeat guard).

### Smallest proposed general correction (for supervisor review; no code yet)

After a successful `window_close`, when the model repeats an observation or is
about to be stopped by the repeat guard, the replan instruction should name the
required evidence explicitly: cite the `window_status` result for the closed
handle as a typed window-absence. Wording only; adds no capability and weakens no
guard. The tray case is a separate question (tool selection vs a process-absence
completion contract) and is not covered by this correction.

## Closing re-verification on 824ae79

Physical window closure: 2/2 (Character Map, minimized Snipping Tool). Accurate
completion reporting: 0/2. The prior wording correction did not resolve the defect.

### Confirmed findings

- The failing element was the model's **decision envelope**, not a tool call:
  `action_contract_rejected tool="external" category="invalid_decision"
  stage="envelope"` (twice) → `execution_terminal reason="contract_failed"`.
- The model submitted
  `{"type":"json_object","verification":{"observation":"5","typed_proof":"window_absence"},"completion":"closed"}`
  and `{"status":"completed","goal":"Close Snipping Tool.","verification":{"observation":"5","typed_proof":"window_absence"}}`.
  It already had the correct typed proof and cited the right observation, but the
  decisions lacked `text` and `evidence` and used a non-conforming status.
- The decision schema (`worker.py:3039-3041`) requires `text` (str) AND `status` ∈
  {complete, incomplete, clarification} AND `evidence` (list).
- The worker already possessed sufficient typed closure evidence before the schema
  failure (the `window_status` observation for the closed handle plus
  `closure_checks`).
- Notepad++'s successful closure supplied a valid envelope with
  `verification="typed:window_absence"`; the difference is envelope validity, not
  evidence availability.
- The runtime can already derive the typed absence from a cited bound action via
  `expand_closure_citation` (`worker.py:2107`) / `cited_closure_proof`, so the
  model should not have to reconstruct the technical representation.

### Smallest proposed general correction (for review; not implemented)

In `next_valid`, when a decision is neither a valid tool action nor a valid text
decision, but carries a `verification` whose observation resolves to a
runtime-validated typed proof (e.g. window absence), accept it by deriving
`evidence` from that observation and supplying a truthful completion text — the
runtime consumes its own validated evidence instead of requiring the model to
restate it. No verification is weakened and no success is claimed without the
runtime's own proof.

### Assignment 2 — process/tray (read-only investigation)

- `process_list` (`runtime_yak.py:3159`, handler `6236-6251`) — risk "read",
  `psutil.pids()`-based, looks up by PID or name and returns process identity
  (pid, name, started_us, user). It can identify a background/tray process by
  name. Missing: a link between a tray/background process and the requested
  application/window, and it is not in the default tool set (discoverable via
  tool_search).
- `process_stop` (`runtime_yak.py:3163`, handler `6252-6274`) — risk
  "destructive", requires the exact `pid` and `started_us`; refuses protected
  processes (pid ≤ 4, own/parent, non-owner, explorer/winlogon/csrss/lsass/
  services/wininit/svchost) and verifies exit. A safe-closure capability exists.
- Missing for reliable tray/background closure: a **process-absence typed proof**.
  The closure completion contract is window-centric (`closure_evidence_valid`,
  `win32_iswindow`); no `process_status`-style observation reports a process as
  absent for the completion gate to consume. Identification and safe closure
  exist; process-absence verification does not.

## Closing recovery re-verification on a0b2cbb (FAILED)

Physical close: 1/1 (Character Map). Accurate report: 0/1.

Trace: `verification_result` (`yak.window_status`, `failed=false`) → `repeat_guard`
(`yak.window_status`) → `action_contract_rejected category="invalid_decision"` →
`action_contract_rejected category="unknown_tool"` → `execution_terminal
reason="contract_failed"`.

Confirmed cause: the recovery branch did not execute. Attempt 1 submitted
`{"type":"json_object","completion":{"status":"completed","goal":"Close Character Map","verification":{"observation":"3","typed_proof":"window_absence"},"summary":"..."}}`
— the `verification` is nested under `completion`, so `recover_completion`
(`worker.py:2094`, reads the top-level `verification`) returned `None` and
`next_valid` (`worker.py:3045-3055`) raised `invalid_decision`. Attempt 2 submitted
`{"name":"yak.report_completion","arguments":{"verification":{"observation":"3","typed_proof":"window_absence"}}}`
— an invented tool → `action_contract` → `unknown_tool`.

Sufficient validated closure evidence existed at the failure: `verification_result
tool=yak.window_status failed=false` for the closed Character Map handle, plus
`closure_checks`. The runtime can complete an unambiguous, verified
single-operation close without another model-generated completion envelope.

Smallest viable correction (for review): `recover_completion` should locate the
`verification` regardless of a single wrapper key (e.g. `completion.verification`),
still requiring the runtime's `closure_evidence_valid`; alternatively the runtime
completes directly from the verified closure when the request is an unambiguous
single-operation close. No new verification mechanism; the existing typed-proof
validation is reused.

## Detection 01 — tray process identification (source correction; physical check pending)

Assignment: answer whether Process Explorer is running while it is in the
notification area without a main window. Read-only; no closing, multi-instance or
architecture change.

Prior failed trace: `HeyYak-Private-20261222-3548.jsonl`, goal
`Process Explorer est-il en cours d’exécution, y compris dans la zone de
notification ? Ne change rien.` The direct visual tool contract contained 11
window-centric tools and no `process_list`; the model paged `list_windows` six
times, found no Process Explorer window, then selected an unrelated window target
and `window_focus` was interrupted.

Confirmed deficiency: the direct desktop contract omitted `process_list`, and
`process_list` matched only the executable name. The running process is
`procexp64.exe` with Windows `ProductName` `Process Explorer` and
`FileDescription` `Sysinternals Process Explorer`, so a display-name query could
not identify it.

Correction: expose the existing `process_list` read tool in the direct and
ordinary core contracts and direct catalog; add a general recognition instruction
that process state is not window state; match queries against the executable
name plus bounded Windows ProductName/FileDescription metadata. No application
alias table or hardcoded name. Closing behavior and multi-instance logic are
unchanged.

Checks: the unchanged prior trace was inspected. The actual handler on the host
returned `total: 1` for query `Process Explorer` with PID 39880, name
`procexp64.exe`, product `Process Explorer`, and description
`Sysinternals Process Explorer`. A full 388-process scan took about 0.9 s. The
built application and the single physical read-only Yak check remain pending.

## Detection 02 — accepted background check

On build `cbaa455e576e1c847b452fdd2fceb3b63d7afb0a`, the request “Is Windows Search running in the background?” returned a correct running report. Independent observation found WSearch running with SearchIndexer PID 10820 and SearchHost PID 24056, both without a main window. No service or window was modified. The supervisor accepted this focused check. See `SUCCESS_LOG.md` for the executable hash and usage.

## Detection 04 — PID-filtered read-only inventory — PASS (accepted)

Accepted build commit: `d00e14978570d8bcacade27bcb6a80322867e6f4` (`d00e149`).
The supervisor accepted Detection 04 without changing the frozen detection
behavior.

Two Character Map windows existed, one minimized. Two sanitized failed traces
showed that `list_windows` supplied reliable handles, targets, process identities
and minimized states for all 71 rows. The first trace lost target fields in the
compact inventory projection. The second trace retained targets but the context
budget omitted the minimized Character Map row, after which the model inspected
the normal window and proposed `window_focus` for a read-only question.

Approved correction: `yak.list_windows` accepts an optional `pids` array at
`runtime_yak.py:7766`; the native handler filters the inventory before pagination
and evidence projection at `runtime_yak.py:8004-8036`, computes completeness from
the filtered rows at `runtime_yak.py:8063-8067`, and includes the requested
`pids`. Existing identity and target protections, minimized `visible=false`
semantics, and unfiltered behavior remain unchanged. Planner guidance at
`worker.py:3051` now directs `process_list` followed by `list_windows` with the
observed PIDs and prohibits focus, activation, observation or capture for a
read-only count or minimized-state answer. Target retention at
`worker.py:2609-2614` is preserved.

Deferred outcome defect, now corrected in a separate assignment: a rejected,
undispatched `window_focus` previously ended as terminal `InterruptedError`. The
approval audit recorded `auth_event=rejected`; `effect_access_blocked` recorded
`dispatch_attempted=false` and `native_executed=false`, and no dispatch occurred.
The worker exception path called `check_cancellation()` at the old
`worker.py:3592`; cancellation raised `InterruptedError` at
`runtime_yak.py:4384-4387` before the
`NativeActionRejected`/`unresolved_effect` handling at `runtime_yak.py:9632-9643`
could return a blocked result, and the outer handler emitted a terminal error at
`worker.py:4676-4680`.

The separate correction adds a general not-dispatched outcome path at
`worker.py:24` and `worker.py:3582-3624`. Explicit decline before dispatch now
reports `declined_before_dispatch` and returns without calling the dispatcher;
cancellation with no effect from this run reports `cancelled_before_execution`; a
confirmed dispatched result is unchanged; a genuinely unknown effect keeps the
existing unknown-effect path. Neither new outcome creates an unknown-effect
record, and earlier unresolved effects and pending-input markers are retained in
the reported outcome. The core terminal handler at `worker.py:4759-4762` now
preserves an already-emitted terminal outcome when a late cancellation exception
arrives, instead of replacing it with an error. The decline no longer becomes a
terminal `InterruptedError`.

Partial acceptance at `7d568fb`: the runtime classification was confirmed
correct, but the UI presented only `ui.stopped`. The targeted presentation
correction sends terminal `reason`/`outcome` metadata to the UI at
`worker.py:55-60`, adds `ui.cancelled_before_execution_no_changes` to
`languages.txt`, and has the UI at `Companion.cs:1013-1022` display that message
for `cancelled_before_execution`. A command-review cancellation now sets the
existing cancellation event and waits for the worker's terminal outcome
(`Companion.cs:759-765`, `971`) instead of taking the generic stop path. When
`requires_review` is true, the earlier unresolved effect is communicated
separately using the existing `review.blocked` guidance, and the worker text
retains the affected-effect details. Physical cancellation after this
presentation correction remains pending; runtime classification, authorization,
dispatch and unknown-effect handling are unchanged.

Presentation re-check on `0416e12` failed: command-review Cancel showed
`trace.timeout` with phase `commandReview`, although the worker later emitted
`blocked`/`cancelled_before_execution` with `dispatch_attempted=false` and the
windows were unchanged. The sanitized trace shows the worker terminal at
18:44:26.229, coincident with the UI deadline. Cause: the deadline path called
`StopWithReason`, which set `cooperativeStopping`; the read loop's
`if(cooperativeStopping){...continue;}` branch then discarded the worker's
same-run terminal, so the timeout text won over the authoritative result.

Lifecycle correction at `Companion.cs:65-66`, `696`, `788-794`, `922-925` and
`worker.py:58-62`: terminal frames now carry the run identity; the UI ignores
terminal frames from a different run; while a cancellation is pending the
timeout path waits the existing worker-exit window without discarding lines, and
a same-run terminal is presented instead of the timeout. If no terminal arrives,
the existing timeout/worker-stopped message remains; no cancellation result is
invented. The timeout value, execution classification, authorization, dispatch
and historical unknown-effect handling are unchanged. Physical cancellation
after this lifecycle correction remains pending.

## Status

Stage 1: ACCEPTED and FROZEN (alpha.173). Stage 2 (read-only running-application
detection) is a separate stage; no new code until an actual deficiency is found.

## Selective window closing — accepted

Physical acceptance on build a0efc30a4f7a693038e8bd3d59a2800fa5412600, SHA256 AFCC68D9C38D8FF0BAFB8759586505DF8D9297EB6FAB90CE4D66A22FC50A713F.
Through the real Yak interface, the requested minimized Character Map window (handle 8983450, PID 8584) was closed. Independent observation confirmed that handle no longer existed and the other window (handle 10886654, PID 29420) remained open and not minimized. Yak reported the requested window closed. Two one-time authorization dialogs were approved for the requested test-owned target; the earlier unresolved effect remained preserved. 82.014 seconds, 5 model calls. The cancellation presentation issue remains deferred and unconfirmed. Next: system tray closing.

## System tray closing — source correction; physical check pending

Failed physical check on a0efc30: the goal `Close Process Explorer.` identified
the test-owned `procexp64` PID 39880 with MainWindowHandle=0. `process_list`
returned one match; `list_windows` with that PID returned total 0 because the
process has no visible top-level window; the model repeated inventory pages and
never closed the process, ending with `execution_incomplete`.

Cause: no native capability requested a graceful close of a process without a
visible window. `window_close` needs an observed window handle; `process_stop`
uses forced termination and is not exposed in the direct contract.

Correction: new destructive native action `process_close` at
`runtime_yak.py:6316-6350`, catalogued at `runtime_yak.py:3164`. It reuses the
existing process identity checks, protected-process list, port binding check,
`EnumWindows`, `PostMessage` with WM_CLOSE (16), and the existing cancellation
check. It never calls `TerminateProcess`; it posts a normal close request to
top-level windows owned by the exact PID and verifies process exit through the
process handle. A result with no top-level window, or a process still running
after the bounded wait, returns `verified=False` and requires inspection rather
than claiming success. The worker exposes it in the direct and ordinary
contracts and after `process_list`, and its verification path at
`worker.py:4178` and completion gate at `worker.py:3814` require the process to
be gone. Guidance at `worker.py:3067` and `worker.py:4325` directs the model to
use `process_close` with the exact observed `pid` and `started_us`.

Reference: MellowCodex `hub/applications.py` performs a normal window close with
`PostMessageW(hwnd,0x0010,0,0)`, explicitly never kills a process or dismisses
save dialogs, and verifies remaining windows. It does not verify process exit for
a tray-only process, so Hey Yak adds process-exit verification and returns a
truthful limitation when no closeable top-level window exists. No application
names, window classes or menu labels are hardcoded. Physical verification of
`process_close` on PID 39880 remains pending.

## Hidden application accessibility exit — source correction; physical check pending

Physical check on 3e7b472: `process_close` for PID 39880 returned
`closed=false pending=true verified=false windows=20`; the process remained. A
read-only UIA inspection found the notification-area icon is not exposed without
expanding the shell overflow, but the hidden `PROCEXPLORER` main window is
accessible by handle with `ProcessId=39880` and exposes its Application menu bar
(`File`, `Options`, `View`, `Process`, `Find`, `Users`, `Help`) without opening
any menu. The ordinary exit command is behind a menu expansion and is not
read-only discoverable.

Approved correction: a read-only `window_bind` action binds an exact process
window by `pid` + `started_us` or native handle, including an unowned hidden
top-level window, and returns a target for accessibility discovery. Existing UIA
target binding, `resolve_target`, `check_identity`, `control_list` and
`control_action` now accept a verified hidden binding; `observe` can include
offscreen controls for hidden windows; menu expansion and invocation are
programmatic without foreground activation. Hidden controls that are not
programmatically actionable raise a truthful limitation instead of physical
fallback. `process_close` now posts WM_CLOSE only to unowned top-level windows
and refuses a repeated no-op attempt. After a hidden `control_action invoke`,
the worker verifies process exit through `process_list` and the completion gate
requires the process to be gone; window disappearance alone is not accepted.
No application names, window classes or menu labels are hardcoded; no forced
termination, new dependency or detection change was introduced. Physical
verification on PID 39880 remains pending.

Routing correction on 23d2cca: the physical request still selected
`process_close` after `process_list`, and the one-time review was declined
because `process_close` still targeted the hidden main window. `process_list`
now reports `visible_windows`, `hidden_windows` and unowned top-level window
handles. The process-list packet omits `process_close` and directs a process
with `visible_windows: 0` to `window_bind`, then `control_list` and
`control_action`, with no failed `process_close` prerequisite. `process_close`
was removed from the direct contract and now returns `reason="hidden_window"`
without posting when no visible unowned window exists; repeated attempts remain
blocked. Completion still requires `process_list` total 0. No application names,
window classes or menu labels are hardcoded, and no forced termination is used.

Out-of-box requirement: this implementation introduces no Windows settings,
registry or security change, no permanent administrator requirement, no new
dependency and no manual setup. It uses the existing packaged `pywinauto`,
`comtypes` and `pywin32` components already shipped in the application payload.
Physical verification on PID 39880 remains pending.

Action-selection correction on 4634506: the physical request reached hidden UIA
controls but selected the Button `Close` invoke, which is equivalent to a failed
window close; the review was declined. `control_list` now marks a Button whose
native nonclient hit test resolves to the close area with `window_close: true`
and removes its `invoke` action, and marks MenuBar/MenuItem rows with `menu:
true`. Guidance now states that a `window_close` control only closes or hides
the window, is not application exit, and must not be repeated; after a
close/hide that does not end the process, the model must discover menu
containers, expand them with `control_action`, run a fresh `control_list`, and
invoke the discovered application exit control only with evidence. Completion
still requires `process_list` total 0; if no exit control is available the model
reports a truthful limitation. `guard_implicit_close` also honors the
`window_close` evidence. No application names, window classes or menu labels are
hardcoded; no forced termination, repeated ineffective close, new tool,
dependency or Windows settings change. Physical verification on PID 39880
remains pending.

Pre-dispatch pattern correction on 3bcf618: the physical request reached the
hidden `File` MenuItem and selected `control_action expand`; the one-time
authorization was accepted, consumed and recorded as dispatched, and the effect
was logged `unknown`. The `File` MenuItem's `ExpandCollapsePattern` was not
available at dispatch time, so `activate_observed_control` raised a bare
`ValueError` at `runtime_yak.py:4789` before any native invocation
(`native_executed=false`, `input_started=false`). The existing mutation handler
did not cancel a plain pre-dispatch `ValueError`, so a new current-task unknown
effect remained and the UI reported an unknown outcome.

Correction: `runtime_yak.py:4789-4790` now raises
`NativeActionRejected("pattern_unavailable")` instead of a bare `ValueError`, so
the existing pre-dispatch rejection path cancels the current effect and reports
a truthful limitation. In addition, `runtime_yak.py:10057-10061` now cancels the
current effect whenever a NATIVE mutation raises without `invocation["started"]`
and without a `NativeExecutionError`, preserving uncertainty when native
execution may have started. Historical unresolved effects, the one-time
authorization mechanism and identity guards are unchanged. Evidence is recorded
from the sanitized worker trace: `operation_authorization authorized/consumed/
dispatched`, `action_dispatch native_executed=false`, `effect MCP unknown`,
`native_failure stage=native_dispatch input_started=false`, and the
`runtime_yak.py:4789` frame.

Hidden-window restoration implemented: the existing `window_present` path now
accepts the already-bound hidden main window. `presentation_identity` accepts a
hidden binding through `read_window_identity(require_visible=False)` and
`resolve_presentation_target` passes the hidden flag from the bound record.
`window_present` resolves the hidden target, restores or shows it through the
existing `ShowWindow` mechanisms, and reports `visible` and `accessibility`
evidence. Guidance directs the model, when a hidden menu container cannot be
expanded programmatically, to restore the bound hidden main window with
`window_present` operation `show` or `restore`, then continue normal visible
`control_list`/`control_action` menu discovery on the same bound target and
invoke the discovered exit control. After restoration the model must call the
existing `surface_observe` on the restored target and use only the frame and
control refs returned by that fresh observation for `control_action`; hidden
target refs must never be reused. The presentation target carries the exact
process exit identity so a hidden-origin exit invoke still verifies
`process_list` total 0. Process start/window identity, authorization,
cancellation and historical unresolved effects are unchanged; no auxiliary
windows, repeated WM_CLOSE, forced termination, hardcoded labels, new dependency
or Windows settings change were introduced.

Pre-dispatch cancellation extension: the mcp handler now cancels the current
effect for `NativeExecutionError` stages `focus_prepare`, `launch_prepare` and
`input_prepare` when native invocation has not started, with a guard preventing
duplicate cancellation of the existing `surface_input` `input_prepare` branch.
Both the extended branch and the `surface_input` branch set an authoritative
`input_not_started` flag; the worker excludes uncertainty only when that flag is
true, so a genuine unknown effect after native invocation or physical input
started is preserved. Genuine `native_dispatch` uncertainty and historical
unresolved effects are preserved.

Restoration enforcement: `window_present` records `restored_at` for the restored
window in `_restored_windows`, sets `restored_at`/`exit_pid` on the bound
targets, and clears the hidden flag on the original target. The `ui_action`
frame check now requires the frame to have been captured at or after
`restored_at` and the control ref to belong to that frame's `control_refs`, so a
restored window cannot use a pre-restoration frame or a hidden-target ref even if
the model ignores the guidance.

Ineffective-repeat coordination: `window_present` records the restored window in
`_exit_windows`, bound to the process start identity and the associated window
(`pid`, `started_us`, `handle`). `window_close` on that exact window and
`process_close` on that exact process now raise `window_close_ineffective` and
`process_close_ineffective` before dispatch, but only where that target's
ineffectiveness is established; every other window and process keeps its ordinary
graceful close. The worker maps both to a recovery that offers the restored
window's `control_list` for exit-control discovery (observing the restored surface
first when visual) and counts repeats toward the existing no-progress stop. This
rejects the demonstrated ineffective close/hide repeats without hardcoded labels
or application-specific logic.