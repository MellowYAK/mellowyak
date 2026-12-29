<!-- User-facing text uses translation keys only; add one key|English|Russian row in languages.txt. -->
# Yak Studio speed tuner, version 3

Status: started on 2026-12-29 from source `0.1.0-alpha.761`. This is a development record and is not part of the shipped package.

## Goal

The tuner stops asking "which flags are quickest" and starts asking "what holds this machine back". It has to say honestly how quick the engine is as a person installs it, what was broken, what tuning added, and how far the hardware still allows. Everything is decided from measured capabilities. No card, model or computer name is ever a condition.

The unit of speed is one Yak step:

`step = overhead + new prompt tokens / reading speed + answer tokens / writing speed`

## What was wrong up to alpha.761

| Part | Today | Consequence |
|---|---|---|
| `engine.raw_arguments`, `zero` | Yak's own launch with automatic fitting on the chosen devices | The comparison is not with what a person would have had |
| `models.workload` | A changing first line, random prose, two requests | No reuse of the prompt, guessing ahead cannot show its gain, no measure of noise |
| `step` | Computed from a fixed 12000 or 5000 read and 110 written | Does not see a broken prompt cache |
| `models.run_search` | No ceiling, no smallest detectable effect | Keeps searching where nothing is left to win |
| `optimizer.propose` | Small knobs compete with placement from the start | Most tries go to knobs below the noise |
| `optimizer.preflight` | Knows only that a start failed | A run that spills into shared memory looks like a slow setting |
| `engines.SERVERS` | A fixed set of engines | An engine that Yak does not know cannot be measured |

## Work order

| # | Work | Where |
|---|---|---|
| 1 | Out-of-the-box baseline and noise floor | `engine.raw_arguments` (`stock`), `bench.py`, `models.run_search` |
| 2 | Broken states | `health.py` |
| 3 | Prompt cache health | `bench.py`, `health.py`, the prompt builder in `runtime_yak.py` |
| 4 | Ceiling and headroom | `ceiling.py` |
| 5 | Placement | `optimizer.stages` |
| 6 | Backend and build | `planner`, `engines` |
| 7 | Reading in mixed runs: micro-batch and operation offload | `optimizer.stages` |
| 8 | Guessing ahead, on tool-call answers | `optimizer.stages`, `bench.py` |
| 9 | Small knobs, one at a time | `optimizer.stages` |
| 10 | Stop rule and confirmation | `models.run_search` |
| 11 | Report to the person | `models.py`, `Wizard.cs` |

## Stage 1. Baseline and workload

- `bench.py` holds a workload in the shape of a Yak step: a stable beginning (instructions and tools), a short record of the steps done, the newest screen in place of the one before, and a decision in JSON as the answer. One cold step carries a unique mark at its front. Warm steps keep the beginning. Before the last one the model is asked something small with other rules, as Yak does, so that a cache that loses its place is seen.
- A row stores `bench=3`, `cold`, `warm`, `cached` (share of the prompt taken from the cache), `cv` and the number of samples. The step is the mean over one task of a cold step and four warm ones. Writing is normalised to one answer length.
- Rows from older tests stay seen and are not measured again. The leader of a way is measured once with the new test before it is compared with anything new.
- `stock=True` marks the engine as a person installs it: only the model, the context that Yak needs and what makes it reachable. One per engine build, measured before the ways of that engine, never counted as a try. A stock run that cannot start is a finding, not an error.
- The former zero remains the first try of its way under the name "the engine's own placement".

## Stage 2. Health, ceiling and noise floor

- `health.py` turns a running server into findings with codes: `spill`, `layers_off`, `kv_off`, `cpu_only`, `threads`, `ram_low`, `ram_slow`, `cache_broken`. Each finding is shown through a translation key.
- `ceiling.py` reads the sizes of the tensors, counts the bytes read for one token (experts by the share used), and divides measured or reported memory bandwidth by them. The realistic ceiling is 0.85 of the nominal one. A better measured value raises it.
- Smallest detectable effect: `2.8 * cv * sqrt(2 / n)`, never below 3%.

## Stage 3. Search

1. Structure: placement, split computed from free memory, experts on the processor at the computed count and one more or less, micro-batch and operation offload where the processor takes part, guessing ahead where the model brings it.
2. Screening: one value per small knob against the best structure. A knob below the noise floor is dropped.
3. Refinement of the knobs that are left, coarse to fine.

The stage is derived from the stored rows, so a stopped search continues where it was. A way ends when writing reaches 90% of the realistic ceiling and the prompt cache holds, when several tries in a row do not beat the best by more than the noise floor, or when the time is over. Every way first gets its equal minimum of tries. The reason for stopping is shown.

## Stage 4. Results

Seconds per step out of the box, tuned and at the ceiling. The gain is split into repair (what was broken) and tuning. A difference below the noise floor is called "no measurable difference". One plain sentence says what would still help.

## Stage 5. Engines

- Builds for different hardware backends are ways of their own. The one that suits the card is offered first, from its reported capabilities.
- An engine that Yak does not know is described in `custom-engines.json`: program, launch template, health address, refusal patterns. Options come from its `--help`. It is timed over the common streaming endpoint and must pass the same correctness questions.
- Results are keyed by the build of the engine.

## Done

Each stage is built, pushed, installed and checked on the screen of the built product, with its limits written in `VER/B2/VERSIONINFO.md`. Long searches are run by the owner.
