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

## Correction (this change)

The observation-repeat replan (`worker.py`) now also instructs the model to
**report the result as the final answer when it is already established** by the
evidence it has, before falling back to acting or choosing a different
observation. General wording only; no guard, limit or evidence rule is weakened
and no application-specific logic is added.

Successful opening paths, permissions and cancellation are unchanged.

## Status

Stage 1 remains NOT ACCEPTED pending the Process Explorer reporting re-check.
alpha.173 is unchanged.
