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
(`installed()`) and the Start Menu; portable executables (`procexp.exe`,
`notepad++.exe`) were not discoverable.

## Run 2 — build 045d258 (exe SHA256 664681878970F23FCDEC76F95FA4FEF9DA730C945C8D8490ECE2DEC8C9A61FA7)

Score: 4/5 physically opened, 3/5 accurately reported.

| Request (language) | Application | Physically opened | Reported | Result |
|---|---|---|---|---|
| English | Character Map | yes | accurate | PASS |
| Hebrew | Snipping Tool | yes | stopped / unconfirmed | FAIL |
| Russian | Process Explorer | no | "action result does not establish goal" | FAIL |
| French | Notepad++ (restored Bravo document) | yes | accurate | PASS |
| English | VLC | yes | accurate | PASS |

Causes:
- Process Explorer: `app_find` still returned `not_found`. The `portable_apps`
  scan was dominated by per-executable version-info reads and did not reach the
  app within its bound.
- Snipping Tool: `app_open` succeeded (window identified, created, foreground),
  but the completion was rejected as `invalid_json` / `envelope="other"` because
  the model emitted prose followed by JSON and `structured_object` required the
  whole reply to be JSON. The retry chose an observation and the repeat guard
  stopped it.

## Correction (this change)

1. `portable_apps` (`runtime_yak.py`) now matches by executable stem **or**
   containing-folder name (cheap, no per-file version read) within a bounded scan
   of the fixed drive roots — general and name-based, no app-specific paths or
   routing.
2. `structured_object` (`worker.py`) tolerates surrounding prose by parsing the
   last balanced JSON object when the whole reply is not valid JSON.

Successful opening paths (packaged catalog, App Paths, Start Menu), permissions
and cancellation are unchanged.

## Status

Stage 1 remains NOT ACCEPTED. Re-verification of all five applications across the
four languages is required after this correction. alpha.173 is unchanged.
