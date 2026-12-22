# Success log

## Stage 1 — Application opening (0.1.0-alpha.173) — ACCEPTED

| Build | Scope | Physically opened | Accurately reported | Notes |
|---|---|---|---|---|
| 11e3c6d | full former scope | 3/5 | 3/5 | Prior full-scope score: 8 PASS / 7 FAIL / 4 BLOCKED. |
| 045d258 | five opens | 4/5 | 3/5 | Portable discovery too slow; Snipping Tool completion envelope. |
| 2922c9a (tag feature01-stage1-physical-5of5-2922c9a) | five opens | 5/5 | 4/5 | Process Explorer opened, no confirmed completion. |
| 0a961ac (tag feature01-stage1-accepted-0a961ac) | targeted Process Explorer | 1/1 | 1/1 | Russian request opened the correct window and reported success. |

**Acceptance:** Stage 1 ACCEPTED on combined evidence across builds (2922c9a five
opens / four accurate reports + 0a961ac targeted Process Explorer pass). Frozen;
no full regression required.

## Stage 1 closing verification (0a961ac, exe SHA256 C76439F7…)

| Request | Physical result | Report | Result |
|---|---|---|---|
| Close Character Map (both windows/processes closed) | closed | stopped / unconfirmed | FAIL |
| Close Snipping Tool (minimized, closed) | closed | stopped / unconfirmed | FAIL |
| Close Process Explorer (tray process remained) | window already hidden before the request; process still running | proposed unrelated Program Manager focus (declined) | FAIL |
| Close Notepad++ | closed | accurate | PASS |
| Close VLC | closed | stopped / unconfirmed | FAIL |

Score: 4/5 physical, 1/5 accurate, 0/1 tray. No unrelated applications were
closed. Findings: see the closing-investigation section in
`VER/STAGE1_ACCEPTANCE.md`.

## Stage 1 closing re-verification (824ae79)

| Request | Physical result | Report | Result |
|---|---|---|---|
| Close Character Map | closed | no completion (invalid decision envelope) | FAIL reporting |
| Close minimized Snipping Tool | closed | no completion (invalid decision envelope) | FAIL reporting |

Score: 2/2 physical, 0/2 accurate. The prior wording correction did not resolve the
defect. Confirmed cause: the model's **decision envelope** failed validation
(`invalid_decision`, missing `text`/`evidence`, non-conforming status) even though
it already carried the correct `typed_proof="window_absence"` and cited the right
observation; the runtime already held sufficient closure evidence. See
`VER/STAGE1_ACCEPTANCE.md` for the full findings, the Notepad++ comparison, the
proposed general correction, and the Assignment 2 process/tray investigation.

## Stage 1 closing recovery re-verification (a0b2cbb) — FAILED

| Request | Physical result | Report | Result |
|---|---|---|---|
| Close Character Map | closed | no completion (verification nested under `completion`; then invented tool) | FAIL reporting |

Score: 1/1 physical, 0/1 accurate. The runtime recovery branch did not execute: the
model nested `verification` under `completion`, so `recover_completion` did not
match, and its retry used an unknown tool. Validated closure evidence was present.
See `VER/STAGE1_ACCEPTANCE.md` for the confirmed cause and the smallest viable
correction.

## Detection 01 — tray process identification — PASS (accepted)

| Item | Observed result |
|---|---|
| Build | `cbaa455e576e1c847b452fdd2fceb3b63d7afb0a` |
| Executable SHA256 | `BC96264686F78EFC22C06CED44DA3B511B3C4160218F3B0D4EF90E953B5FBD68` |
| Request | “Is Process Explorer running?” |
| Physical state | Test-owned tray `procexp64` PID 39880, MainWindowHandle 0 |
| Yak report | Correctly reported running |
| Effect | Unchanged |
| Usage | 4 calls, 8.266 s, 14,098 input tokens, 285 output tokens, $0.000927 |

Supervisor accepted Detection 01. No source changes after the verified build.
Ready to commit/push; Codex creates the tag. Detection 02 physical check is
underway.

## Detection 02 — background Windows Search — PASS (accepted)

| Item | Observed result |
|---|---|
| Build | `cbaa455e576e1c847b452fdd2fceb3b63d7afb0a` |
| Executable SHA256 | `BC96264686F78EFC22C06CED44DA3B511B3C4160218F3B0D4EF90E953B5FBD68` |
| Request | “Is Windows Search running in the background?” |
| Physical state | WSearch running, SearchIndexer PID 10820 and SearchHost PID 24056, both without a main window |
| Yak report | Correctly reported both processes active |
| Effect | No state changes |
| Usage | 2 calls, 7,226 input tokens, 253 output tokens, $0.000524 |

The supervisor accepted Detection 02 on the unchanged tested build. Multiple-instance and absent-application detection remain pending.

## Detection 03 — absent application — PASS (accepted)

On build `cbaa455e576e1c847b452fdd2fceb3b63d7afb0a`, “Is Notepad++ currently running?” correctly returned no. Independent observation confirmed no Notepad++ process. Yak distinguished Windows Notepad and made no changes. The task took 26.797 seconds. Repeated window inventory calls added overhead. The supervisor accepted the focused result.

