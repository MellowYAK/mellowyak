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
