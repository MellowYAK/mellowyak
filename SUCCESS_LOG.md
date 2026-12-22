# Success log

## Stage 1 — Application opening (0.1.0-alpha.173)

| Build | Physically opened | Accurately reported | Notes |
|---|---|---|---|
| 11e3c6d | 3/5 | 3/5 | Character Map, Snipping Tool, VLC PASS; Process Explorer and Notepad++ FAIL (discovery). Prior full-scope score: 8 PASS / 7 FAIL / 4 BLOCKED. |
| 045d258 | 4/5 | 3/5 | Character Map, VLC, Notepad++ PASS; Snipping Tool opened but reported stopped (completion envelope rejected); Process Explorer no window (discovery). |
| 2922c9a (tag feature01-stage1-physical-5of5-2922c9a) | 5/5 | 4/5 | Character Map, Snipping Tool, Notepad++, VLC PASS; Process Explorer opened correctly but no confirmed completion (observation repeat guard). |

Corrections after 2922c9a: the observation-repeat replan now also asks the model to
report the result when it is already established. Stage 1 is not accepted;
re-verification pending.
