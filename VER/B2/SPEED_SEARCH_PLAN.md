<!-- Translation policy: this is a development record in English; every text a person sees comes from languages.txt keys. -->
# Yak Studio speed search: hardware-aware plans and a fair comparison of every way

Stage: B2 (Yak Studio). Source base: alpha.727, commit 7b90ff2. Status: IMPLEMENTED in alpha.728 (see VER/B2/VERSIONINFO.md); the owner's physical check follows.
Written for the engineer who implements it. Read AGENTS.md, PROJECT_HANDOFF.md, VER/VERSIONINFO.md and this file before you start.

## 1. What the owner wants

Owner's words (2026-12-29, from Hebrew): Yak Studio must be smart and at the same time very simple. It looks at the computer (how many graphics cards, how much memory on each, how much RAM, CPU), at the model size, and tells the person in one plain sentence what it found and what it recommends to compare, and how many tries are worth it, for example: "you have 2 cards and one of 24 GB holds the whole model: I suggest 30 tries, so that everything on that card and a split between the cards both get a fair chance". The person keeps full freedom: Yak's guess must never stop the search from measuring the other ways, because the owner has seen every outcome on this computer (one card faster than a split; a split faster than one card that holds everything; one card plus RAM faster than a split over two cards). Advanced settings stay, but folded away. No small extra model is downloaded for this; plain rules and the hardware facts are enough.

## 2. Why the search behaves as it does now (root cause, with evidence)

Evidence: `TestTools/work/tune725.txt` (huihui-gpt-oss-20b q4_k_m, 20 tries, cards RTX 3050 8 GB = CUDA0 and Tesla P40 24 GB = CUDA1).

- Try 1 was `one_card` on CUDA1 (the P40): step 6.8 s, reading 986 t/s, writing 65 t/s. It was never measured again.
- Tries 2..20 were all on both cards (`CUDA0+CUDA1`, splits 33/67, 41/59, ...). Best 5.3 s.

In the code:

1. `models.py fastest()`, the plan loop: after a best exists and `number>=max(2,most//2)`, the remaining divisions are skipped (`if best and number>=max(2,most//2) and source!="shared":continue`).
2. The tuning rounds (`tuner.round_of`) work only around the single global best (`ground`). Small changes (batch, flash attention, guesser, threads, ...) are tried only on that one layout.
3. Another division gets tuned only as a `rival` when it is within 6% of the best (`r["step"]<best["step"]*1.06` in `tuner.round_of`). The P40-alone way was 28% slower in its first raw try, so it never got a single tuning step. A raw first try of a way is not its real speed; tuned, it can pass the leader.

So the search is greedy: the way that happens to win the first raw comparison takes all the tuning budget. That is the defect to fix.

## 2a. Owner's addition (2026-12-29): equal tries for every way

Owner's words (from Hebrew): Yak explains to the person "this is your setup: we found these graphics cards, this much RAM, this CPU. So that the test is worth it, we recommend not to run random tries for a time, but equal tries for every way: for example 10 tries on one graphics card, 10 tries split between the cards, and 10 tries split between a card and RAM."

So the budget is chosen **per way**, not as one total: the person picks "tries for each way" and the total is `tries_per_way × number_of_ways + 2` (2 for the final confirmation). This is the default mode, called **even**. The adaptive mode of 4.3 (floor, then more tries to the ways still close to the leader) stays as an option under Advanced, called **adaptive**. Sections 4.3, 5.1 and 8 below describe both.

## 3. The design in one paragraph

Every layout belongs to a **way** (a family: one card, several cards, card plus RAM, cards plus RAM, CPU only). Before the search, an **advisor** reads the hardware and the model and returns the ways that make sense here, a plain-language explanation, and a recommended number of tries. The search then measures **one baseline of every way**, gives **every way a guaranteed minimum of tuning tries**, and only after that spends the rest of the budget on the ways that are still close to the leader (successive halving). The confirmation at the end compares **the best of the two best ways**, not two neighbours of one way. The results page shows **the best of each way** at the top, each with a Choose button. The person picks what to compare from 3 to 5 large, plain choices with Yak's recommendation preselected; card-by-card choices and the existing manual settings live under "Advanced".

## 4. Python changes

### 4.1 `tuner.py`: `way(layout)`

Add a pure function that names the way of a layout. It must work on every row already stored in `engine-tries.json`, so no stored field is needed.

```python
def way(layout):
    """The way a layout divides the model: one card, several cards, a card or cards with ordinary memory, or the processor alone. Small settings do not change it."""
    cards=tuple(sorted(layout.get("cards") or ()))
    ram=bool(layout.get("layers") or layout.get("experts_out"))   # some of the model lies in ordinary memory
    if not cards:return "cpu"
    if len(cards)==1:return ("card_ram:" if ram else "card:")+cards[0]
    return ("cards_ram:" if ram else "cards:")+"+".join(cards)
```

- `eyes`, `draft`, `guesser`, `split` ratios, `batch`, `flash`, threads etc. do **not** change the way: they are tuning inside a way. Different split ratios of the same cards are the same way `cards:CUDA0+CUDA1`.
- LM Studio and strata layouts: use the same rule on whatever `cards` they carry. LM Studio rows without `cards` count as `cpu` only if `layers==0`; otherwise give them `cards:auto`.
- `kind(way)` helper returns the part before `:` (`card`, `cards`, `card_ram`, `cards_ram`, `cpu`), used for the person's choice of scope.

### 4.2 `models.py`: `advise(about,cards,cpu)` and the command `--advise MODEL`

New pure function, no model is loaded. Inputs: `engine.facts(model)` (`mb`, `eyes_mb`, `layers`, `experts`, `guessers`), `engine.cards_free("llama")` (each card `id`, `name`, `total`, `free`), `psutil.virtual_memory()` (total and available RAM), `processor()`.

Use the same size rule as `layouts()`: `need = about["mb"]*1.04 + about["eyes_mb"] + 900 + context*.03`, `context=min(NEEDED_CONTEXT, about["context"] or NEEDED_CONTEXT)`. Put that rule in one helper `need_mb(about,context)` and use it from `layouts()`, `divisions()` and `advise()`, so they cannot disagree.

Output (also sent as the event `advice` by `--advise`):

```json
{"event":"advice","model":"...","need_mb":12950,"ram_free_mb":51000,
 "cards":[{"id":"CUDA1","name":"Tesla P40","total":24473,"free":24317,"fits":true},
          {"id":"CUDA0","name":"NVIDIA GeForce RTX 3050","total":8191,"free":7194,"fits":false}],
 "case":"fits_big_card",
 "ways":[{"way":"card:CUDA1","kind":"card","why":"fits"},
         {"way":"cards:CUDA0+CUDA1","kind":"cards","why":"split"},
         {"way":"card_ram:CUDA1","kind":"card_ram","why":"check"}],
 "scopes":["auto","one_card","cards","cards_ram"],
 "recommended_scope":"auto","recommended_tries":30,"minimum_fair":12}
```

The cases, decided in this order (the first that matches). They are a starting point, never a limit: every case keeps at least two ways where the hardware allows two, so that Yak's guess is always checked.

| case | condition | ways measured in scope "auto" | recommended tries |
|---|---|---|---|
| `cpu_only` | no card from `cards_free` | `cpu` | 10 |
| `one_card_fits` | 1 card, `need<=free` | `card:X`, `card_ram:X` (one baseline only, see 4.3) | 15 |
| `one_card_short` | 1 card, does not fit | `card_ram:X` (layers), `card_ram:X` with `experts_out` when `experts`, `cpu` | 20 |
| `fits_big_card` | 2+ cards, at least one card fits alone | every card that fits alone, `cards:all`, and `card_ram:biggest` as one baseline | 10 per way that fits alone + 10, rounded up to an offered count (2 cards: 30) |
| `fits_together` | 2+ cards, none alone, all together fit | `cards:all`, every pair when there are 3+ cards, `card_ram:biggest`, `cards_ram:all` | 30, with 3+ cards 40 |
| `too_big` | does not fit all cards together | `cards_ram:all`, `card_ram:biggest` (experts when `experts`), `cpu` as one baseline | 30 |

`minimum_fair = 3 * number_of_ways + 2`: below that not every way can get one baseline and two tuning tries plus the final confirmation. The UI warns when the chosen count is lower (5.3).

Offered counts: change `Wizard.Counts` from `{5,10,20,40}` to `{10,20,30,40,60,100}`. `recommended_tries` is rounded **up** to the nearest offered count. Minutes stay `most*2` as now.

Scopes the person can choose (only those that make sense for the case are listed):

- `auto`: the ways of the case table.
- `one_card`: only `card:*` ways (offered only when some card fits alone).
- `cards`: every way on graphics cards with nothing in RAM (`card:*`, `cards:*`).
- `cards_ram`: everything with cards, RAM allowed (`card:*`, `cards:*`, `card_ram:*`, `cards_ram:*`).
- `cpu`: only `cpu`.

Advanced: `--cards CUDA1,CUDA0` limits every way to those cards (a way that uses another card is dropped).

Facts that only guide the order, never the limits (put them in `advise()` as comments with the reason; they are general llama.cpp behaviour, not advice found for one model):
- Two unequal cards over PCIe: the slower card sets the pace of its layers, so one big card that holds everything is often as fast or faster. That is why `card:big` is measured first.
- Pascal cards (P40, P100; `engines.older(card)` already knows them) have slow FP16: tuning on them must include flash attention on/off and `split_mode` row for multi-card ways. Check that `tuner.neighbours` offers both; add them if not.
- MoE models: `experts_out` (`--n-cpu-moe`) on one big card is often faster than splitting dense layers between cards. Keep the existing `experts_alone`, `experts_guess`, `experts_both` layouts as members of their ways.

### 4.3 `models.py fastest()`: budget per way

New parameters: `fastest(model,minutes,most,web,scope="auto",only_cards=None)`. Command line: `--scope auto|one_card|cards|cards_ram|cpu`, `--cards CUDA1,CUDA0`, `--per-way N` (mode even) or `--adaptive` with `--most` (all optional; default auto, all cards, even with the advisor's N). Keep the Ollama first measurement, the other engines step, the Ollama batch step and the web tips exactly as they are, but count them inside the way they belong to.

Replace the plan loop and the tuning loop with these phases. Use one `rows_by_way` dict built from `tried` with `tuner.way`.

**Phase A, baselines.** `plan = layouts(about,cards,context,kind)` as now, then keep only layouts whose `tuner.way()` is in the advised ways of the chosen scope. For each way, take its first layout in `layouts()` order (one card first, then splits, then RAM). Measure the ways in this order: the advisor's first way, then the rest. A way that already has an ok row in `known` (earlier searches) counts as measured and costs nothing. A way whose baseline fails with `no_room` is dropped and reported (event `speed_way`, `state:"no_room"`). The remaining split ratios of `several_cards` are **not** baselines: they become tuning candidates of the `cards:*` way.

**Mode even (default).** Parameter `--per-way N` (5, 10, 15 or 20; default from the advisor, 10). Then `most = N * ways + 2` and `minutes = most * 2`. After Phase A every alive way gets exactly `N - 1` tuning tries (its baseline is the first of its N), in rounds of 2 tries per way so that all ways progress together and a stopped search has measured every way about equally. A way that fails with `no_room` gives its tries back to nobody: the search simply ends sooner. Phases B and C are not used; Phase D is the same. A way that already has tries from earlier searches gets only what is missing to reach N (so "Continue the search" with the same N measures nothing again, and with a larger N adds the difference to each way).

**Mode adaptive (Advanced, `--adaptive`).** `--most` as now, then Phases B and C:

**Phase B, guaranteed tuning.** `left = most - used - 2` (2 are kept for confirmation). `floor = max(2, left // (2 * ways_alive))`. For each alive way, in order of its best step, run up to `floor` tries from `tuner.round_of(number, about, ground=best_of_way, rows=rows_of_that_way, cards, cpu, floor)`. Pass only the rows of that way, so the neighbours and pairs are built inside the way. In `round_of`, the `rival` block must also only consider rows of the same way (or be removed: the rival idea is replaced by this phase).

**Phase C, successive halving.** While budget is left: the leader is the way with the lowest best step (with `right` not lower than the leader's). A way stays alive while `its_best_step <= leader_step * 1.20`. Each round gives every alive way 2 tries, the leader first. A way that had its floor and is more than 20% slower is closed with event `speed_way` `state:"slower"`, `percent`. When only the leader is alive, the rest goes to the leader, as today.

**Phase D, confirmation.** Confirm the best row of the best way, and the best row of the second best way when it is within 15%; otherwise the second best row of the leader (as now). Keep the existing `understands()` deep quality check and the existing rules for storing. This way the final choice is between two different ways whenever they are close.

**Continue the search.** A new search with the same model rebuilds `rows_by_way` from `known`. Ways that are alive and under their floor get their tries first; then Phase C goes on. Never repeat a layout (`seen` stays).

**Small budgets.** If `most < minimum_fair`, Phase A measures the ways in advisor order until half of `most` is used, and the rest is tuning of the best way as now. The UI has already warned (5.3). The event `speed_plan` says which ways were left out (`skipped`), so the results page can say "not measured this time".

### 4.4 Events (new and changed)

All events are JSON lines from `say()`. The Studio reads them in `Wizard.cs`.

- `speed_plan` (new, right after `speed_start`): `case`, `scope`, `ways:[{way,kind,cards:[names],why}]`, `most`, `floor`, `skipped:[way]`.
- `speed_try` / `speed_result`: add `way` (the `tuner.way()` of the layout).
- `speed_way` (new): `way`, `state` one of `measuring|tuning|slower|no_room|leader`, `best_step`, `tries`, `percent` (how much slower than the leader, for `slower`).
- `speed_end`: add `ways:[{way,kind,best_step,best_id,tries,state}]`.
- `--tries MODEL` output: add `ways` with the same summary built from the stored tries (so the results page works for old searches too), and add `way` to every row.

### 4.5 Answers counted wrong (already fixed in alpha.727)

`workload()` now gives 600 tokens for each answer, so thinking models (gpt-oss) are no longer cut. Rows measured before alpha.727 for thinking models carry `right:0` that is not true. In `--tries`, mark rows that have `right==0` and a `time` older than the alpha.727 build of a model that thinks (`reasoning_content` seen, or `gpt-oss` in the architecture) as `old_check:true`; the results page shows "measured with the old check" and the delete button (alpha.727) removes them. Do not change stored rows silently.

## 5. Yak Studio interface (`Wizard.cs`, speed page and results)

Principles: one sentence that explains, a few large choices, the recommended one already chosen, nothing technical unless "Advanced" is opened. Every control has an accessible name; all keyboard reachable; every text a `languages.txt` key; Hebrew right to left like the rest of the Studio.

### 5.1 Speed page (`SpeedPage()`)

1. On opening, run `models.py --advise "MODEL"` (fast, no model load). While waiting show `task.wait`.
2. **Yak's recommendation** (a `Notice("info", ...)` at the top). Text from keys, filled with facts:
   - `advice.found_cards`: "I found {0} graphics cards: {1}, and {2} GB of memory." (`{1}` = "Tesla P40 24 GB, RTX 3050 8 GB")
   - `advice.found_none`: "I found no graphics card that Yak can use. The model runs on the processor and {0} GB of memory."
   - `advice.cpu_found`: "Processor: {0} cores, {1} threads." (from `processor()`; the advice event carries `cpu:{cores,threads}` and `ram_total_mb`)
- `advice.need`: "This model needs about {0} GB."
   - one sentence per case: `advice.case.cpu_only`, `advice.case.one_card_fits`, `advice.case.one_card_short`, `advice.case.fits_big_card` ("It fits on {0} alone. Sometimes one card is quicker, sometimes a split between the cards is, so I compare both and tune each of them."), `advice.case.fits_together`, `advice.case.too_big`.
   - `advice.tries`: "Recommended: {0} tries, about {1} minutes. Fewer tries still work, but then not every way gets a fair chance."
3. **What to compare**: large radio tiles (one `RadioButton` per scope, styled like the existing `Entry` rows, 56 px high, title + one line). Only the scopes of `advice.scopes` are shown. The recommended one has the tag "Recommended" (`advice.recommended`) and is chosen when the page opens.
   - `scope.auto` "Let Yak choose" / "Compares every way that makes sense on this computer."
   - `scope.one_card` "One card only" / "Everything on one graphics card."
   - `scope.cards` "Graphics cards only" / "One card and the cards together, nothing in memory."
   - `scope.cards_ram` "Cards and memory" / "Also ways where part of the model waits in memory. Slower, but larger models fit."
   - `scope.cpu` "Processor only" / "Without graphics cards."
4. **How many tries, for each way** (mode even, the default): a picker `advice.per_way` "Tries for each way" with 5, 10, 15, 20; the advisor's choice (10) is marked recommended. Right under it, one line that does the arithmetic for the person, from the chosen scope: `advice.total` "{0} ways × {1} tries = {2} tries, about {3} minutes." and the list of the ways in words (`WayName`), for example "Everything on Tesla P40 · Split between RTX 3050 + Tesla P40 · Tesla P40 and memory". Changing the scope or the number updates the line at once.
   The setup sentence of 2. ends with `advice.even` "So that the comparison is fair, every way gets the same number of tries, instead of random tries for a fixed time."
   Under Advanced: a checkbox `advice.adaptive` "Give more tries to the ways that are close to the best" (mode adaptive). When it is ticked, the picker changes to the total count (the existing `HowMany()` with the new counts, the recommended item `say.up_to_recommended`, and the warning `advice.too_few` "With {0} tries some ways get only one try. For a fair comparison choose {1}." when the count is lower than `minimum_fair`).
5. **Advanced** (an `Expander`, collapsed, `advice.advanced`): a checkbox per card (`advice.use_card` "Use {0}"), the existing "Try online recommendations", "Manual settings" and "Manage engines" buttons. Move those three here from the main area.
6. The Start button passes `--scope` and, when not all cards are ticked, `--cards`.

### 5.2 Run page (`speed.run`)

Under the existing progress, a small list of the ways from `speed_plan`, one line each, updated from `speed_way` and `speed_result`:
- `way.measuring` "Measuring…", `way.best` "best so far {0} s a step", `way.slower` "stopped: {0}% slower than the best way", `way.no_room` "does not fit", `way.leader` "the quickest so far".
Way names come from one helper `WayName(way)` that turns the way into words: `way.card` "Everything on {0}", `way.cards` "Split between {0}", `way.card_ram` "{0} and memory", `way.cards_ram` "{0} and memory", `way.cpu` "Processor only". Card names from the `cards` of the advice; join with " + ".

### 5.3 Results page (`speed.results`)

Above the table add **"The best of each way"** (`results.by_way`): one row per way from `ways` of `--tries`, quickest first:
"Everything on Tesla P40 — best 6.1 s a step, reads 1,050 and writes 66 tokens a second · 7 tries" with a Choose button (the existing `Star` on that row's `best_id`). The quickest way has the tag "Quickest", the one in use "In use". A way measured with only its baseline says `results.one_try` "measured only once — Continue the search to tune it". A way of the advice that was never measured says `results.not_measured` "not measured yet".
In the table, add the way as the first words of the configuration cell (`WayName`), so the long list can be read by way.

### 5.4 Settings → Model → Configurations (`Look.cs ShowConfigs`)

Group the rows the same way: the first row of each way is shown, the rest folded under the existing "Show all". Use `WayName` as a small heading text. Delete buttons (alpha.727) stay.

## 6. Translation keys to add (`languages.txt`, `key|English|Russian`)

`advice.found_cards`, `advice.found_none`, `advice.need`, `advice.case.cpu_only`, `advice.case.one_card_fits`, `advice.case.one_card_short`, `advice.case.fits_big_card`, `advice.case.fits_together`, `advice.case.too_big`, `advice.tries`, `advice.recommended`, `advice.too_few`, `advice.advanced`, `advice.use_card`, `advice.per_way`, `advice.total`, `advice.even`, `advice.adaptive`, `advice.cpu_found` ("Processor: {0} cores, {1} threads."), `scope.auto`, `scope.auto_help`, `scope.one_card`, `scope.one_card_help`, `scope.cards`, `scope.cards_help`, `scope.cards_ram`, `scope.cards_ram_help`, `scope.cpu`, `scope.cpu_help`, `say.up_to_recommended`, `way.card`, `way.cards`, `way.card_ram`, `way.cards_ram`, `way.cpu`, `way.measuring`, `way.best`, `way.slower`, `way.no_room`, `way.leader`, `results.by_way`, `results.one_try`, `results.not_measured`, `results.old_check`. Hebrew text goes in the matching `he.` keys as for the other Studio texts. Placeholders `{0}` `{1}` must stay in every language. Run `CheckLanguages.ps1` through `build.cmd`.

## 7. Order of work

1. `tuner.way()` and `kind()`; `need_mb()` shared by `layouts()`, `divisions()`, `advise()`.
2. `advise()` and `--advise`; `--tries` gets `way` per row and `ways`.
3. `fastest()` phases A–D, `--scope`, `--cards`, new events; `round_of` gets rows of one way and loses the cross-way rival.
4. `Wizard.cs` speed page, run page, results page; `Look.cs` grouping.
5. Keys in `languages.txt`.
6. VERSION, README.md, PROJECT_HANDOFF.md, VER/VERSIONINFO.md, VER/B2/VERSIONINFO.md; build with `Compile.ps1 -BuildOnly -Format exe` (it commits and pushes).

## 8. How it is checked

The owner tests by himself and gives feedback; the assistant does not start speed searches (owner rule 2026-12-29). The implementer checks only:
- the build passes (`build.cmd`, `CheckLanguages.ps1`), Python files parse;
- `models.py --advise "huihui-gpt-oss-20b-bf16-abliterated-v1-q4_k_m"` prints case `fits_big_card`, ways `card:CUDA1`, `cards:CUDA0+CUDA1`, `card_ram:CUDA1`, recommended 30 (this loads no model);
- `models.py --tries` of that model returns `ways` with `card:CUDA1` best 6.8 s and `cards:CUDA0+CUDA1` best 5.3 s from the stored rows.

What the owner will look at: the sentence on the speed page, the tiles, the recommended count; during a 30-try search, that the P40-alone way gets several tuning tries before it is closed or wins; the "best of each way" block on the results page.

Done means: on this computer with this model, the default search (mode even, 10 for each way, scope "auto") shows "3 ways × 10 tries = 32 tries" before it starts and measures exactly 10 on `card:CUDA1`, 10 on `cards:CUDA0+CUDA1` and 10 on `card_ram:CUDA1`; in mode adaptive, a 30-try search tunes `card:CUDA1` at least `floor` times and shows the best of each way; a 10-try search warns that it is too few; nothing is shown about a model other than the chosen one.

## 9. Limits and open points

- The 20% and 15% margins and the floor formula are starting values. Record the outcome of the owner's searches in VER/B2/VERSIONINFO.md and change them only from that evidence.
- Ollama decides by itself how to divide a model; its baseline stays one way of its own (`ollama`), outside this budget, as now.
- Several cards of the same kind (for example two P40) give many equal subsets; treat subsets of equal cards as one way (`card:P40` for any one of them) to save tries.
