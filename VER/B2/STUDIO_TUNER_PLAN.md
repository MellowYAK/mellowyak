# Yak Studio tuner v2: every engine, every computer, never the same try twice

Stage: B2 (Yak Studio speed search). Status: PLAN, written 2026-12-29. Nothing in this document is implemented yet.
Written so that another model can implement it step by step without guessing.

---

## 0. Read this first

### 0.1 Before any change

1. Read `AGENTS.md`, `PROJECT_HANDOFF.md`, `NEW_CHAT_HANDOFF.md` section 0 (the one work log), `VER/VERSIONINFO.md`, `VER/B2/VERSIONINFO.md` and `VER/B2/SPEED_SEARCH_PLAN.md` (implemented in alpha.728 to alpha.731).
2. The sources, measured numbers and links behind every fact in this plan are in the owner's private research report. Its location is in the private handoff, never in Git. Read it when a step says "see the research".
3. Inspect the real baseline: `git log`, `VERSION`, HEAD. When this plan was written, alpha.731 was being prepared in the working copy and was not committed. It already does these things, so build on them and do not redo them:
   - ways are measured one after another, never mixed, with an unload and a 30 s settle between ways (`pause()` in `fastest()`);
   - any number of tries per way from 1 to 5000;
   - the states `slow` and `no_more`;
   - `retries(w)` for a way whose first layouts failed;
   - the `against` argument, so a try is judged against its own way.
4. Do the phases in section 5 in order. Each phase ends with `Compile.ps1 -BuildOnly -Format exe`, the records in `VER/`, the work log, and a short report to the owner. Each phase must leave Yak fully usable.

### 0.2 Owner rules that bind every step

| Rule | What it means here |
|---|---|
| Any hardware, never the owner's cards | No code may branch on a card model name. Every decision comes from probed capabilities (section 5, phases 4 and 5). The owner's PC is only one test machine. |
| Global fixes only | A fix is made for every engine, model and computer, never for one case. |
| The assistant never runs speed searches | Only the owner starts searches and judges them. Allowed checks: compiling, and read-only information commands such as `models.py --advise`, plus the new `--hardware`, `--engines`, `--arms` and `--space` (section 4.7). |
| Test physically only | No synthetic or simulated tests. The compiler's own checks remain. |
| One way at a time, in order | All tries of one arm, then unload everything, wait 20–40 s, then the next arm. Never jump between ways. |
| Never measure the same configuration twice | Except the few deliberate checks of the best in section 8.6, which are shown as "checking the best again" and are not counted as tries. |
| Everything downloadable and optional | Each engine and build is a choice the person makes inside Yak, with size and licence shown, and a readme or explanation. |
| Speed with quality | A setting that changes answers must pass the quality check. |
| Visible movement, never a frozen wait | Something on screen changes at least every 2 s. |
| Simple for a person, full control for an expert | Guided pages with Yak's recommendation already chosen, and an Advanced part for experts. |
| Translation keys for every text | `languages.txt`, `key|English|Russian`. The policy comment goes on line 1 of every new file. Run `CheckLanguages.ps1`. |
| One work log | Every step begun, done or stopped is written at once in `NEW_CHAT_HANDOFF.md` section 0. |
| Track every created file | Write each new file, temporary ones included, in the work log. |

---

## 1. What the owner asked for

| # | Goal | In the owner's words (translated) |
|---|---|---|
| G1 | Live progress | "Show what it is testing right now: which card, which configuration out of which." |
| G2 | Practical numbers | "Steps, what are steps? I want the best token speeds found, input and output." |
| G3 | Starting point and visible improvement | "Show configuration zero, where everything started, and show live that auto-tuning really does something." |
| G4 | Continue forever without repeats | Old configurations always stay and are never tested again, unless the owner deletes them. A search can be continued day after day. |
| G5 | No fixed limits | Any number of tries, or leave it overnight or for days. Tries are divided equally when equal mode is chosen. |
| G6 | Engines in the contest, experimental too | "How do you know if you didn't try?" Engines that do not declare support are tried anyway, as experimental. |
| G7 | Full control over each engine's settings | Every engine has its own settings, with control over as many as possible. |
| G8 | Two budget modes for engines | A combined budget split equally over every engine and configuration, or N tries for each engine, run one engine after another. |
| G9 | Exhaustive tuning | Every possible tweak is checked, aiming at results nobody has published. |
| G10 | Every computer | No GPU, a 15-year-old card, the newest card, AMD, Intel Arc, iGPUs, NPUs. |
| G11 | Professional and simple | Yak guides hand in hand and makes the best choices, with the option to intervene. |
| G12 | LocalMaxxer included | The owner called it "LOCALMAXER". |

---

## 2. Where the code stands

### 2.1 Files and roles

| File | Role today |
|---|---|
| `models.py` | Studio worker. `--speed` runs `fastest()`; it also has `advise()`, `scope_ways()`, `way_layout()`, `ways_of()`, `workload()`, `lay()`, `fitted()`, `need_mb()`. Events are JSON lines on stdout; `stop` arrives on stdin. |
| `tuner.py` | `way(layout)`, `kind()`, `neighbours()` (the changes tried: ahead, batch, cache, eyes, flash, guess, guesser, more_layers, order, pack, prio, several_cards, threads, way), `round_of()`, web tips. |
| `engine.py` | `program()` finds llama-server; `arguments()` maps layout keys to flags; `Server`; `start()`; `remember()`, `tries()`, `drop_tries()`; `mark()`, `alike()`, `short()`; `fingerprint()`, `same_cards()`; `settled()`, `release()`. |
| `engines.py` | `KNOWN` (llama, kobold, lmstudio, strata), install and remove, adapters `Kobold`, `LmStudio`, `Strata`, `suits()` (Strata is blocked unless it knows the model), `older()` (Pascal check). |
| `Wizard.cs` | Studio pages: `SpeedPage`, `FindFastest`, `SpeedRun`, `SpeedResults`, plus helpers `Advise`, `WayName`, `WayState`, `TestPlan`. |
| `Look.cs`, `Configs.cs` | Settings → Configurations list grouped by way; `Configs.WayName`. |
| `%LOCALAPPDATA%\HeyYak\engine-tries.json` | Every measured configuration, per model. |
| `engine-profiles.json` | Saved profiles and the starred one. |

### 2.2 The stored row today

`remember()` writes:

```
{quality?, ok, why, right, step, reading, writing, look, kept, places, load,
 layout:{engine, cards, layers, split, way, experts_out, talk, pack, flash, keep, threads,
         threads_batch, lock, prio, guess, guesser, draft, cache, eyes, see_min, see_max,
         context, batch, think},
 setting, source, runs, cards:<fingerprint>, time}
```

The key is `mark(layout)`, which is sorted JSON without `plain`. A measurement repeated on the same key is averaged over at most 5 runs.

### 2.3 Measurement today

`workload()` measures:
- two Yak-like steps, each with about 12,000 tokens of context (a fixed system part plus a new part), answering in JSON;
- a 128-token story to measure writing;
- an optional picture test.

`step` is a synthetic "seconds per Yak step": `(5000·again or 12000)/reading + 110/writing + look`. A try is cut short (`why="slow"`) when its reading predicts more than 1.5× the best step.

### 2.4 Defects to fix (phase 1)

| # | Defect | Fix |
|---|---|---|
| D1 | The run page's engine table shows `Why(why)` for the last row of each engine. Check every state that `models.py` can emit (`slow`, `no_more`, `own`, `old_server`, `stopped`) against `languages.txt`. `layout.why_own` is missing, so the run page shows `[layout.why_own]`. | Add the missing keys. `own` means "this model runs only in Yak's own engines, so there is no Ollama starting point"; phase 3 replaces it with configuration zero. |
| D2 | A way whose first try was cut short as `slow` was dropped in equal mode, instead of getting its N tries. | A `slow` try is a measured try of that way. It counts toward N, and the way continues. It is pruned only against its own way's leader (section 8.4). Verify that alpha.731 really does this. |
| D3 | The early cut in `workload()` compares against the overall best. | Compare against the arm's own leader. alpha.731 passes `against`; verify that every caller passes it. |
| D4 | "s a step" is shown to the person. | Show reading t/s, writing t/s and the wait before the first word (phase 1). Keep `step` only as the internal score. |
| D5 | Repeated measurements overwrite an average. | Keep each sample in `samples[]` and show the median (phase 3). |
| D6 | Rows do not record the engine build or backend, so an engine update cannot be detected. | History v2 (phase 3). |

---

## 3. Target design

### 3.1 Terms (use these names in code and texts)

| Term | Meaning |
|---|---|
| Engine | A program family: llama.cpp, ik_llama.cpp, koboldcpp, Ollama, LM Studio, Strata, LocalMaxxer, mistral.rs, and later non-GGUF engines. |
| Build | One installed binary of an engine: engine + version + backend asset. Example: `llama.cpp b13793 vulkan-x64`. Id: `<engine>@<version>/<asset>`. |
| Backend | cpu, cuda12, cuda13, vulkan, rocm, sycl, openvino, opencl, metal-none, npu-*. It is part of the build. |
| Device | What a build can see: `--list-devices` ids such as CUDA0, Vulkan1 or SYCL0, plus the CPU. Each has a vendor, a friendly name and memory. |
| Way | Where the model lives. The existing `tuner.way()` names (`cpu`, `card:X`, `cards:X+Y`, `card_ram:X`, `cards_ram:X+Y`), with devices named per build. |
| Arm | One build and one way: `<build id>|<way>`. Each arm has its own optimiser state, leader and configuration zero. |
| Configuration | One full layout plus environment for an arm. |
| Try | One measured configuration, which costs one unit of budget. |
| Check | A deliberate re-measurement of a known configuration (noise control). It is not counted as a try. |
| Key | A canonical hash of a configuration (section 4.5). Never measured twice. |
| Configuration zero | An arm's engine defaults: what the engine does by itself on that way. |
| Starting point | What Yak used before this search (the starred configuration), measured at the start of the session. |
| Leader | The best configuration of one arm. |
| Champion | The best configuration over all arms. |

### 3.2 Modules

Every new file starts with the translation policy comment on line 1.

| New or changed file | Contents |
|---|---|
| `hardware.py` (new) | The probe of any computer (phase 4): `hardware.json` and the `--hardware` command. |
| `catalogue.py` (new) | The engine catalogue: entries, which builds fit this computer, downloads with checksum, release check (phase 5). `engines.py` keeps install, remove and its adapters, and calls into the catalogue. |
| `adapters.py` (new) | One interface for every engine (section 4.4). It wraps `engine.Server`, `engines.Kobold`, `LmStudio` and `Strata`, and adds new ones. |
| `probe.py` (new) | The capability probe of one build: `--version`, `--help` parsing, `--list-devices`, a tiny load. Cached by the binary's sha256. Generates the settings space (section 6). |
| `history.py` (new) | Trial store v2 on top of `engine-tries.json`: keys, samples, migration, deletion, seeds (phase 3). |
| `planner.py` (new) | Arms, eligibility states, budget modes, order, settle pauses, rounds, time limits (phase 6). |
| `optimizer.py` (new) | Staged search per arm, TPE, pruning, the out-of-memory model, noise control (phase 7). |
| `models.py` | `fastest()` becomes a thin orchestrator: probe, then planner, then per arm the optimizer and `lay()` (or `adapter.measure`), with events. `workload()` gains phases and a first-word time. |
| `engine.py` | `arguments()` reads the generated flag map instead of fixed flags. `start()` gains a wait callback. Job Object safety (phase 7). |
| `Wizard.cs` | Guided speed pages, the live run page, the results page (section 9). A new partial file `Tuner.cs` may hold the run page drawing, so Wizard.cs stays readable. |
| `Look.cs` | Configurations grouped by engine, build and way; delete per configuration, arm or engine. |

### 3.3 Flow of one search

1. `hardware.probe()` runs, cached; it reruns when the drivers, cards or RAM change.
2. `catalogue.eligible(hardware, model)` lists the engines and builds that fit, each with a state: installed, downloadable, experimental, not for this computer (with a plain reason).
3. The person chooses on the guided page (section 9). The defaults are Yak's recommendation.
4. `probe.capabilities(build)` runs for each chosen build, cached. It gives flags, devices and the settings space.
5. `planner.arms()` builds the arms. `planner.schedule(mode, budget)` gives an ordered list of blocks; a block is (arm, number of tries).
6. At session start, the starting point is measured 3 times as checks. This gives the noise floor.
7. For each block, in order:
   1. emit `speed_arm` (start);
   2. if the arm has never been measured, measure configuration zero;
   3. `optimizer.next(arm, count)` proposes configurations, never a stored key;
   4. each try runs `lay()` with phase events;
   5. the results go to history; leader and champion are updated, with `speed_best` when either changes;
   6. at the end of the block: unload everything, settle 20–40 s (`pause()`), emit `speed_arm` (end).
8. After every 20 tries or 45 minutes, the champion is re-measured as a check.
9. The run ends when the budget or time is used up, the person stops it, or every arm is exhausted. Then `speed_end` is emitted with the starting point, the champion, the leaders and the improvement.

---

## 4. Data formats

### 4.1 `%LOCALAPPDATA%\HeyYak\hardware.json`

```json
{"probed":"2026-12-29 12:00","os":{"build":26300,"arch":"x64"},
 "cpu":{"name":"...","vendor":"intel|amd|arm|other","physical":6,"logical":12,
        "isa":["sse4_2","avx","avx2","fma","f16c","avx512f","avx512_vnni","amx"],"hybrid":false,"p_cores":6,"e_cores":0},
 "ram":{"total_mb":32768,"free_mb":20000,"speed_mts":3200},
 "power":{"battery":false},
 "gpus":[{"index":0,"vendor":"nvidia|amd|intel|qualcomm|microsoft|other","name":"...","dedicated_mb":24576,
          "shared_mb":16384,"integrated":false,"driver":"580.xx","luid":"...",
          "nvidia":{"compute_cap":"6.1","tcc":false},"amd":{"gfx":"gfx1100"},"intel":{"eus":null}}],
 "npus":[{"vendor":"intel|amd|qualcomm","name":"...","driver":"..."}],
 "fingerprint":"<sha1 of the parts that matter for speed>"}
```

How each part is found, without hard-coded models:
- **CPU:** `platform`, `psutil` (physical and logical cores), and the ISA from `cpuid` through `ctypes`, or `IsProcessorFeaturePresent` for the Windows-known flags. For hybrid cores, use `GetLogicalProcessorInformationEx` with EfficiencyClass.
- **GPUs of every vendor:** DXGI adapters through `ctypes` (`CreateDXGIFactory1`, `EnumAdapters1`, `DXGI_ADAPTER_DESC1`: dedicated and shared memory, LUID, vendor id 0x10DE NVIDIA, 0x1002 AMD, 0x8086 Intel, 0x5143 Qualcomm). Skip the "Microsoft Basic Render Driver".
- **NVIDIA extras:** `nvidia-smi --query-gpu=name,memory.total,compute_cap,driver_version,driver_model.current --format=csv,noheader` when it exists.
- **AMD gfx target:** from the ROCm or Vulkan build's `--list-devices` in phase 5, filled in later.
- **NPUs:** PnP devices of class ComputeAccelerator (`Get-PnpDevice -Class ComputeAccelerator`, or SetupAPI), named by vendor.

### 4.2 A catalogue entry (`catalogue.py`, data as Python dicts)

```python
dict(id="llama.cpp", family="llama.cpp", licence="MIT", source="github.com/ggml-org/llama.cpp",
     release=dict(kind="github", repo="ggml-org/llama.cpp"),          # newest release via the GitHub API; sha256 from each asset's "digest"
     assets=[dict(id="cpu-x64",    match=r"llama-.*-bin-win-cpu-x64\.zip",       backend="cpu",    needs=dict(arch="x64")),
             dict(id="cuda12-x64", match=r"llama-.*-bin-win-cuda-12\.\d+-x64\.zip", backend="cuda12", needs=dict(nvidia_cc_min="5.0"), extra=r"cudart-llama-bin-win-cuda-12.*-x64\.zip"),
             dict(id="cuda13-x64", match=r"llama-.*-bin-win-cuda-13\.\d+-x64\.zip", backend="cuda13", needs=dict(nvidia_cc_min="7.5"), extra=r"cudart-llama-bin-win-cuda-13.*-x64\.zip"),
             dict(id="vulkan-x64", match=r"llama-.*-bin-win-vulkan-x64\.zip",    backend="vulkan", needs=dict(any_gpu=True)),
             dict(id="rocm-x64",   match=r"llama-.*-bin-win-rocm-.*-x64\.zip",   backend="rocm",   needs=dict(amd_gfx_in="probe")),
             dict(id="sycl-x64",   match=r"llama-.*-bin-win-sycl-x64\.zip",      backend="sycl",   needs=dict(vendor="intel")),
             dict(id="openvino-x64", match=r"llama-.*-bin-win-openvino-.*-x64\.zip", backend="openvino", needs=dict(vendor_any=["intel"])),
             dict(id="cpu-arm64",  match=r"llama-.*-bin-win-cpu-arm64\.zip",     backend="cpu",    needs=dict(arch="arm64")),
             dict(id="vulkan-arm64", match=r"llama-.*-bin-win-vulkan-arm64\.zip", backend="vulkan", needs=dict(arch="arm64", any_gpu=True)),
             dict(id="opencl-adreno-arm64", match=r"llama-.*-bin-win-opencl-adreno-arm64\.zip", backend="opencl", needs=dict(vendor="qualcomm"))],
     server=dict(exe="llama-server.exe", ready="/health", timings="llama"),
     declares="any-gguf",                      # the test load is the proof
     status="official")
```

Required fields:
- `id`, `family`, `licence`, `source`, `release`, `assets` (each with `match`, `backend` and `needs`), `server` (start, readiness, timings parser);
- `declares`: a list of GGUF `general.architecture` values, or `"any-gguf"`;
- `status`: official, community or unofficial;
- `notes_key`: the translation key of its one-line plain explanation;
- `readme_key`: the translation key of its explanation page.

### 4.3 Capability cache (`%LOCALAPPDATA%\HeyYak\engine-capabilities.json`, keyed by binary sha256)

```json
{"<sha256>":{"build":"llama.cpp@b13793/vulkan-x64","version":"b13793","probed":"...",
  "devices":[{"id":"Vulkan0","name":"...","vendor":"nvidia","total_mb":24576,"free_mb":23800}],
  "flags":{"-ub":{"long":"--ubatch-size","type":"int","default":"512"},
           "-sm":{"long":"--split-mode","type":"enum","values":["none","layer","row","tensor"],"default":"layer"},
           "-lm":{"long":"--load-mode","type":"enum","values":["auto","none","mmap","mlock","mmap+mlock","dio"]},
           "--spec-type":{"type":"enum","values":["none","ngram-simple","..."]}},
  "loads":true,"load_error":"","help_hash":"..."}}
```

### 4.4 The adapter interface (`adapters.py`)

```python
class Adapter:
    kind: str                      # engine id
    def start(self, about, config, port, on_wait) -> "Running": ...   # on_wait(seconds, text) at least every 2 s while loading
class Running:
    ready: bool; seconds: float; error: str
    def chat(self, messages, max_tokens, timeout, stream=False, on_token=None, **extra) -> dict  # returns OpenAI-shaped reply + "timings"
    def places(self) -> dict       # where the model really landed (VRAM per device, RAM)
    def close(self): ...           # stops the process and waits until memory is free
```

`timings` must always have `prompt_n`, `prompt_per_second`, `predicted_n`, `predicted_per_second` and `first_token_s`. Where an engine does not report them, the adapter measures on the client from the stream:
- first-word wait = the time to the first streamed token;
- reading ≈ new prompt tokens ÷ first-word wait;
- writing = (tokens − 1) ÷ (time of the last token − time of the first).

Where each engine reports speed:

| Engine | Where |
|---|---|
| llama.cpp, ik_llama.cpp | `timings` in every reply |
| koboldcpp | `/api/extra/perf` |
| Ollama | `eval_count`, `eval_duration` (ns), `prompt_eval_*` |
| LM Studio | `POST /api/v1/chat` `stats` |
| Lemonade | `/v1/stats` |
| mistral.rs | `usage.avg_prompt_tok_per_sec`, `avg_compl_tok_per_sec` |
| Strata | `/slots`, `/metrics` |
| LocalMaxxer fork, LocalAI, GenieX | on the client |

Ports: always `engine.free_port()`, never a default. Several engines share 1234 and 8080.

### 4.5 Trial row v2 (in `engine-tries.json`, same file, new fields added)

```json
{"key":"<sha1>","arm":"llama.cpp@b13793/cuda12-x64|card:CUDA0","engine":"llama","build":"llama.cpp@b13793/cuda12-x64",
 "backend":"cuda12","way":"card:CUDA0","model_id":"<file size>-<sha1 of first and last 4 MiB>",
 "layout":{...},"env":{"GGML_CUDA_DISABLE_GRAPHS":"1"},"stage":"placement|compute|memory|extras|backend|zero|seed|audit",
 "ok":true,"why":"","right":2,"quality":null,
 "reading":1418.0,"writing":62.7,"first_word":1.9,"look":0.0,"load":21.4,"step":12.3,"score":12.3,
 "samples":[{"reading":1420,"writing":62.5,"first_word":1.9,"time":"..."}],
 "places":{...},"spilled":false,"throttled":false,
 "setting":"batch","source":"","cards":"<hardware fingerprint>","time":"2026-12-29 12:00"}
```

**The key is** `sha1(json.dumps([build, backend, model_id, way, canon(layout), canon(env)], sort_keys=True))`, where `canon()`:
1. drops `plain` and every key that does not apply (for example `experts_out` on a dense model, `split` with one device, or thread keys when `tuner.partly()` says nothing runs on the processor);
2. fills defaults, so that an omitted value and its default give the same key (`flash` omitted equals `auto`; `batch` omitted equals the default of `arguments()`);
3. quantises the split shares to steps of 5% (this replaces the 3% rule of `engine.alike()`);
4. sorts lists that have no order (but not the device order, which is a setting).

**Migration of old rows:** a row without `build` gets the build of the same engine kind that is installed at migration time, and its backend is derived from that build. Old configurations are therefore never measured again. Write `"migrated":true`. Never delete old rows.

**Engine updates:** a new build gives new keys. The top 5 configurations of the old build in each way are queued first as seeds; they count as new tries because the build differs.

**Deleting:** deleting in Settings → Configurations removes the rows, and the keys become untested again. Add delete buttons for one configuration, a whole arm and a whole engine, each with a plain confirmation.

### 4.6 Events (JSON lines on stdout)

Keep every existing event. Add:

| Event | Fields | When |
|---|---|---|
| `speed_hardware` | the `hardware.json` summary | at start |
| `speed_arms` | `arms:[{arm, engine, build, backend, way, state, tries_done, tries_planned, zero_key}]`, `mode`, `budget`, `until` | after planning |
| `speed_arm` | `arm, state (starting|running|done|exhausted|not_compatible|skipped), index, of, tries_done, tries_planned` | at the start and end of each block |
| `speed_phase` | `phase (preparing|loading|warming|reading|writing|looking|checking|unloading|settling), arm, number, of, seconds, of_seconds?, tokens?, devices:[names]` | every phase change, and as a heartbeat every 1–2 s during long phases |
| `speed_change` | `arm, setting, old, new, stage, why_key` | before each try: what this try changes against the arm's leader, in plain words |
| `speed_zero` | `arm, key, reading, writing, first_word, score` | when an arm's configuration zero is measured or found in history |
| `speed_start_point` | `key, reading, writing, first_word, score, cv` | the starting point, after its 3 checks |
| `speed_best` | `scope (arm|champion), arm, key, reading, writing, first_word, score, gain_pct, vs (zero|start_point)` | when a leader or the champion changes |
| `speed_eta` | `tries_left, seconds_left` | after each try |

`speed_end` gains `start_point`, `champion`, `leaders[]` and `exhausted[]`.

### 4.7 Command line (`models.py`)

The new read-only information commands print JSON and change nothing. They are the allowed checks.
- `--hardware`
- `--engines "<model>"`: eligible engines and builds with their states.
- `--arms "<model>" [--engines a,b] [--ways ...]`
- `--space "<build id>"`: the generated settings space.

New options for `--speed`:
- `--engines id1,id2`: builds to include.
- `--experimental`
- `--budget N --unit way|engine|total`
- `--until HH:MM | --forever`
- `--rounds-block 10`
- `--objective balanced|writing|start`

`--per-way` and `--ways` stay as they are.

---

## 5. Phases, in order

Each phase is one or more alpha builds, starting from the next free version. After each phase: build, records, work log, report.

### Phase 1: honest states and practical numbers (small, first)

**Files:** `models.py`, `Wizard.cs`, `Look.cs`, `languages.txt`.

1. Fix D1: add every missing `layout.why_*` key. Grep each `why="..."` value in the Python files and each `Why(` in C#. Add `layout.why_own`.
2. Fix D2 and D3, and verify alpha.731: a `slow` try counts as a measured try of its way. The way keeps getting its tries, and pruning compares only with the way's own leader.
3. Fix D4, practical numbers. Everywhere the person sees a result (the run page engine table, the ways sheet, "The best of each way", the configurations table), show three columns:
   - **Reading** (prompt tokens per second);
   - **Writing** (generated tokens per second);
   - **First word** (seconds before the first word of a typical Yak step).

   Add `first_word` to `workload()`:
   - stream the second step's request;
   - take the time to its first token (llama.cpp: send `stream:true` and read the `timings` from the last chunk);
   - when streaming is not possible, use `prompt_n_new / prompt_per_second` as the estimate.

   Remove the "s a step" column. When a single overall figure is needed for sorting, show it as "overall" in relative terms ("2.3× faster than the start"), never as seconds per step. The internal `step` stays, renamed `score` in new code, with a code comment explaining it.
4. Remove from the person's view any text that uses the word "step" for speed.

**Keys:** `col.reading`, `col.writing`, `col.first_word`, `col.overall`, `say.times_faster`, `layout.why_own`, and any other missing `layout.why_*`.

**Owner's check:** run a short search of his choice. No `[key]` shows anywhere, the columns are reading / writing / first word, and a way cut short as slower is shown as such and still gets its tries.

### Phase 2: live progress

**Files:** `models.py`, `engine.py`, `Wizard.cs` (or a new `Tuner.cs`), `languages.txt`.

1. **Heartbeat.** One heartbeat thread in `fastest()` holds the current phase and emits `speed_phase` every 1.5 s with the elapsed seconds. Phases change in:
   - `lay()`: preparing, then loading through `engine.start(..., on_wait=...)`, then warming, then reading (each of the two steps), writing, looking, unloading;
   - `pause()`: settling, with seconds left.
2. **Devices in plain names.** The `devices` field carries the friendly names of the devices this try uses, taken from the layout's cards through the probe or advice names.
3. **The change being tried.** Before each try, emit `speed_change`: the first differing setting of this configuration against the arm's leader, or "configuration zero" or "a seed from an earlier search". `SettingName` and `SettingValue` already exist in Wizard.cs; reuse them.
4. **ETA.** After each try, the mean seconds per try of this arm × the tries left in the schedule, plus settle pauses. Emit `speed_eta`.
5. **The run page** (section 9.3), drawn with stable controls that are updated in place:
   - the "Now testing" card;
   - the starting point next to the best so far;
   - the chart;
   - the arms list;
   - the ETA.

   Do not rebuild the whole page on every heartbeat: keep references to the TextBlocks and update their text, at most 2 updates a second. Screen readers hear only phase changes and new bests (`AutomationProperties.LiveSetting=Polite` on one announcement line), never every second.
6. **The chart.** A WPF `Polyline` per measure (writing, reading) over the try number, with a dot per try coloured by arm and a stepped "best so far" line that can only rise. It needs a plain text summary for `AutomationProperties.Name` ("Writing rose from 31 to 62 tokens a second over 40 tries"). It must look good in both themes; follow the existing Yak Pink style.

**Keys:** `run.now_testing`, `run.phase_preparing`, `run.phase_loading`, `run.phase_warming`, `run.phase_reading`, `run.phase_writing`, `run.phase_looking`, `run.phase_checking`, `run.phase_unloading`, `run.phase_settling`, `run.try_of`, `run.way_of`, `run.overall_of`, `run.changing`, `run.config_zero`, `run.seed`, `run.time_left`, `run.start_point`, `run.best_so_far`, `run.chart_summary`.

**Owner's check:** during a search, the page always shows which way and device, which try out of how many, what is changed, and a phase that moves; the best-so-far line visibly rises.

### Phase 3: history v2, starting point, open-ended budgets, resume

**Files:** `history.py` (new), `engine.py` (`remember` and `tries` delegate to history), `models.py`, `Wizard.cs`, `Look.cs`, `languages.txt`.

1. `history.py`:
   - `key(arm, layout, env)`, `canon(about, layout)`, `migrate()` (once, when it is opened, with a backup copy `engine-tries.backup-<date>.json`);
   - `add(row)` (appends a sample when the key exists and the call is a check);
   - `seen(key)`, `leader(arm)`, `zero(arm)`, `rows(model, arm=None)`;
   - `delete(model, key|arm|engine)`;
   - `seeds(arm, n=5)`, from older builds and from the same way.
2. `remember()` keeps its signature and writes v2 rows through history. `tries()` returns v2 rows. The configuration list keeps working.
3. **Configuration zero per arm.** It is the engine's defaults restricted to the way's devices:
   - llama.cpp: `--fit on`, `-ngl auto`, `-dev <way devices>`, no other tuning flags, Yak's context and template;
   - ik_llama.cpp: its own defaults (`-sm none`, `-ngl 999`), with `-dev` from the way;
   - Ollama, LM Studio and Strata: their defaults.

   Its key is stored once and never re-measured. Emit `speed_zero`.
4. **The starting point.** At session start, measure the configuration in use (the starred one) 3 times as checks. If there is none, use the configuration zero of the first arm. This gives the starting numbers and the noise floor (CV = standard deviation ÷ mean of the score). Emit `speed_start_point`.
5. **Budgets:**
   - tries per way, per engine or in total;
   - `--until HH:MM` (it stops at the end of the try running at that time);
   - `--forever` (until stopped).

   In the open-ended modes the planner runs rounds (section 8.1).
6. **Resume.** Stopping, closing Yak or a restart loses nothing measured: every try is written at once. "Continue the search" plans again from history. Tries already done count toward the per-arm targets, as now, and no key is measured again.
7. **Exhaustion.** When the optimiser of an arm cannot propose an unseen valid key after 50 proposals, the arm is `exhausted` ("everything near its best was tried"). The planner skips it. When every arm is exhausted, the run ends with the plain message "Everything Yak can change here was tried".

**Keys:** `budget.title`, `budget.per_way`, `budget.per_engine`, `budget.total`, `budget.until`, `budget.forever`, `budget.summary`, `budget.counts_done`, `results.start_point`, `results.config_zero`, `results.gain`, `results.exhausted`, `configs.delete_one`, `configs.delete_arm`, `configs.delete_engine`, `configs.delete_confirm`, `say.everything_tried`.

**Owner's check:** stop a search midway and continue it the next day; nothing already measured is measured again, and the starting point and gain are shown.

### Phase 4: hardware probe for any computer, and ways from the probe

**Files:** `hardware.py` (new), `models.py` (`advise` uses it), `languages.txt`.

1. Implement section 4.1. Cache the result. Probe again when DXGI adapters, driver versions or total RAM differ.
2. **`advise()` uses device lists, not "cards".** A device is any GPU a build can see.

   What fits where (`need_mb`): for a discrete GPU, count its dedicated memory less 700 MB. For an integrated GPU, count min(shared memory, RAM free − 4 GB), and say plainly in the advice that it shares the computer's memory.
3. **Ways from devices.** The ways follow the advice cases already implemented, extended:
   - `cpu` always;
   - each device alone (`card:X` if it fits, `card_ram:X` otherwise);
   - with 2–4 devices, every combination of 2 or more (`cards:` and `cards_ram:`);
   - with more than 4, all together plus the two largest.

   Devices of different vendors can share one way only in a Vulkan build. The planner checks this per build.
4. **Names in plain words, from the probe, never from a list of models.** For example: "Everything on the <GPU name>", "Split between <A> and <B>", "<GPU name> together with the computer's memory", "The processor only". `Configs.WayName` already does this from card names; feed it the probe names.
5. **CPU-only computers** get the CPU way and every CPU build. The advice text explains that writing speed depends on memory speed, and that fewer threads can be faster.

**Keys:** `hw.title`, `hw.cpu`, `hw.ram`, `hw.gpu`, `hw.gpu_integrated`, `hw.npu`, `hw.none`, `advice.shares_memory`, `advice.cpu_only_hint`.

**Check:** `models.py --hardware` prints a correct JSON on the test machine. The owner checks that the Studio's recommendation names his devices correctly.

### Phase 5: engine catalogue, builds and capability probe

**Files:** `catalogue.py` (new), `probe.py` (new), `engines.py`, `engine.py`, `Wizard.cs`, `languages.txt`, plus a `readme` key per engine.

1. **The catalogue entries** (section 4.2), first for the llama.cpp family:
   - llama.cpp: all assets listed;
   - ik_llama.cpp: community Windows builds, `status="community"`, CPU assets per ISA and CUDA assets, no Vulkan or ROCm;
   - koboldcpp: `koboldcpp.exe` (CUDA 12.1), `koboldcpp-nocuda.exe` (CPU and Vulkan), `koboldcpp-oldpc.exe` (CUDA 11.4 with AVX1, for Kepler cards and AVX-only processors);
   - Ollama and LM Studio, as in the existing code;
   - Strata, with its cuda12, cuda13, hip and sycl engines downloaded by its app;
   - LocalMaxxer (section 5.8.5);
   - mistral.rs;
   - Lemonade, as a source of AMD builds and NPU engines.

   Keep `engines.KNOWN` as a view of the catalogue, so older code keeps working.
2. **Build selection** (section 7). For each hardware type it gives the recommended builds and the other possible ones. The recommended set always includes the CPU build, and, where a GPU exists, the best vendor build plus Vulkan, because the backend is a contest axis.
3. **Downloads.** Each one is a choice the person confirms in Yak, showing name, size, licence and status (official, community or unofficial). The flow is:
   1. GitHub API for the newest release;
   2. asset match;
   3. download with progress, using the existing `engines.fetch` pattern;
   4. sha256 check against the API's `digest`;
   5. unpack, with CUDA builds also unpacking their runtime zip into the same folder;
   6. probe.

   "Check for newer engines" is a button. It never updates by itself during a search.
4. **The capability probe** (`probe.py`) runs once per binary (cached by sha256):
   - `--version`;
   - `--help`, parsed into the flags map: short and long names, type (flag, int, float, enum from `{a,b}`, `a|b|c` or `one of:` lists, string), default from "(default: …)";
   - `--list-devices`;
   - a tiny load (the smallest GGUF Yak has, or the model itself with `-c 512 -n 1`) to prove the backend works.

   A failure gives `loads:false` and a short error line. The build is shown as "does not run on this computer" with that reason, and stays installed until the person removes it.
5. **`engine.arguments()` from the flags map.** Each Yak setting concept (section 6) maps to whichever flag the build offers:
   - when a concept has no flag in that build, the setting is not offered for that arm;
   - old and new names are both listed in the concept table, so builds from before and after the 2026 renames both work (for example `-lm` versus `--mlock`/`--no-mmap`, and `--spec-draft-n-max` versus `--draft-max`).
6. **GGUF architecture.** Read `general.architecture` from the GGUF header (`engine.head` already reads the header). It decides `declares` and the experimental state.

**Keys:** `eng.title`, `eng.status_official`, `eng.status_community`, `eng.status_unofficial`, `eng.installed`, `eng.download`, `eng.size_licence`, `eng.not_here`, `eng.not_here_reason_*` (cc_too_old, cc_too_new_for_build, needs_avx2, needs_vulkan13, needs_amd, needs_intel, needs_arm64, needs_npu, does_not_load), `eng.check_newer`, `eng.newer_found`, `readme.<engine>`.

**Check:** `--engines` and `--space` print sensible lists. The owner downloads a second llama.cpp build in the Studio, and it appears with its devices.

### Phase 6: arms, budget modes and the experimental lane

**Files:** `planner.py` (new), `models.py`, `Wizard.cs`, `languages.txt`.

1. **`planner.arms(model, builds, ways)`** gives every (build, way) pair the build's devices allow. The arm state is one of:

| State | Meaning |
|---|---|
| `declared` | The engine says it supports the model's architecture. |
| `not_declared` | The engine does not say so. Shown only when Experimental is on. |
| `refused` | The engine rejects the model before loading. Shown with the engine's reason; experimental mode may still try a route that bypasses the importer. |
| `not_compatible` | 3 failed starts with different configurations, none of them out of memory. Shown with the last error line; "Try again" clears the state but keeps the rows. |
| `no_room` | Every configuration of the way is out of memory. |
| `exhausted` | Everything near its best was tried. |

   `engines.suits()` stops returning a boolean and returns this state.
2. **Budget modes** (section 8.1):
   - **equal for every way** (the current mode, now over arms);
   - **combined** (a total split equally over all arms);
   - **each engine the same** (N per engine, engine after engine, split equally over that engine's ways);
   - **follow the fastest** (a fair first round of 3 per arm, then only the leading arm, plus the second arm while it is within 15%);
   - **only what I tick**.
3. **The order rule.** Arms run one after another in blocks:
   - all tries of a block in one arm;
   - then `engine.release()`, a 30 s settle and `engine.settled()`;
   - the next block starts only when memory and the cards are back to their idle levels (at most 60 s);
   - between blocks of different engines, stop every engine process Yak started.
4. **Experimental toggle.** "Also try engines that do not say they support this model (experimental)". It is off by default; when on, `not_declared` and `refused`-with-route arms are added. Their results are labelled experimental. A crash or refusal is recorded with the engine's own error line, shown as engine data and not translated.

**Keys:** `arm.declared`, `arm.not_declared`, `arm.refused`, `arm.not_compatible`, `arm.no_room`, `arm.exhausted`, `arm.try_again`, `mode.combined`, `mode.per_engine`, `mode.fastest_engines`, `mode.experimental`, `mode.experimental_help`, `run.engine_error`.

**Owner's check:** choose 2 engines × 3 ways with 10 tries each. They run engine after engine and way after way, with settle pauses shown, and the experimental lane shows the real error of an engine that fails.

### Phase 7: the staged optimiser, safety and noise control

**Files:** `optimizer.py` (new), `models.py`, `engine.py`, `tuner.py` (its `neighbours` and `round_of` become the seed generators of stage placement and audit), `languages.txt`.

Implement section 8 completely. Order inside the phase:
1. the stages with seeds and one-dimensional sweeps;
2. TPE;
3. pruning;
4. the out-of-memory model;
5. noise control;
6. safety (Job Object, preflight, timeouts, battery, throttle and spill flags).

**Owner's check:** an overnight search ("until 07:00") on 2 arms ends with leaders above their configuration zero, no repeated keys (the Configurations list shows the tries per arm), and no frozen machine.

### Phase 8: more engine adapters

**Files:** `adapters.py`, `engines.py`, `catalogue.py`, `languages.txt`.

1. **ik_llama.cpp.** Same server API as llama.cpp, with its own settings space (section 6.2). Configuration zero uses its own defaults. Known risks: on Pascal and Volta some flash-attention steps run on the processor, `-ctk q8_KV` crashes those cards, and `-sm graph` with partial offload can produce gibberish. So the quality check is mandatory for its graph and `-ser` settings.
2. **koboldcpp.** Extend the existing `Kobold` class:
   - start: `--skiplauncher --port N --model file`;
   - settings: `--usecuda [mmq] [rowsplit] | --usevulkan | --usecpu`, `--gpulayers`, `--tensor_split`, `--moecpu N`, `--flashattention`, `--quantkv 0|1|2`, `--blasbatchsize`, `--threads`, `--blasthreads`, `--usemmap`, `--usemlock`, plus draft and MTP options when `--help` lists them;
   - timings from `/api/extra/perf`.
3. **Ollama on a private port.** Environment settings need a server restart. So for the contest Yak starts its own `ollama serve`:
   - `OLLAMA_HOST=127.0.0.1:<free port>`, with `OLLAMA_MODELS` pointing at the same models folder;
   - Yak never stops or reconfigures the person's own Ollama;
   - settings (environment): `OLLAMA_FLASH_ATTENTION`, `OLLAMA_KV_CACHE_TYPE` (f16, q8_0, q4_0), `OLLAMA_LLM_LIBRARY` (each library its install contains, read from its `lib\ollama` subfolders), `OLLAMA_SCHED_SPREAD`;
   - settings (per request): `num_ctx` fixed to Yak's context, `num_batch`, `num_gpu`, `num_thread`.
4. **LM Studio.** Keep the existing class. Its settings: `lms load --gpu`, `--context-length`, and the REST load fields `eval_batch_size`, `flash_attention` and `offload_kv_cache_to_gpu`. Runtime selection is interactive, so it is not searched.
5. **Strata.** Keep the class and turn `suits()` into states. Its settings (from its DETAILS documentation, verified with `--help`): `--kv int8|q4_0|k8v4`, `--kv-streaming`, `--vram-reserve-mib`, `--resident-experts`, `--gpus`, `--adapt-*`, and the `STRATA_*` environment variables. Its importer accepts only some architectures; when it refuses, record the state `refused` with its message.
6. **LocalMaxxer.**
   - The official app has no server or command line. So the arm uses the community fork that adds an OpenAI-compatible server at `127.0.0.1:8484`. That server handles one request at a time, needs an API key Yak generates, and is up only while the app runs.
   - The arm is `status="unofficial"` and experimental, and needs Vulkan 1.3 and an AVX2 processor.
   - Its engine source lists the architectures qwen4exp, qwen35moe, qwen3moe, lfm2moe, gpt-oss, deepseek2 and gemma4. The app itself offers fewer, so for other models the state is `not_declared`.
   - It has no documented settings, so it gets only configuration zero, timed on the client.
   - For a fair comparison, show the same model's llama.cpp `-ncmoe` leader next to it.
7. **mistral.rs.** Start with `mistralrs serve -f <file.gguf> --port N` and probe its settings from `--help`. For gpt-oss its paged attention is unavailable, so keep it off. Timings come from `usage`.
8. **Lemonade.** Use it as a source of builds: its ROCm llama.cpp builds for AMD, and its NPU engines `flm` and `ryzenai-llm` for AMD XDNA2. It passes raw llama-server flags (`--llamacpp-args`), so it reuses the llama.cpp space.

**Owner's check:** each new engine appears only on computers where it can run, downloads on request, and either measures or shows its real reason.

### Phase 9: full control of each engine's settings (Advanced)

**Files:** `Wizard.cs`, `languages.txt`. Store the choices in `%LOCALAPPDATA%\HeyYak\tuner-settings.json`; these are user preferences, not compiler settings.

1. Under Advanced → "Settings of each engine", there is one page per build, generated from the probe. For each setting it shows:
   - Yak's plain name when the concept is known (section 6);
   - the flag;
   - the engine's own one-line help text, shown as engine data and not translated;
   - the default;
   - the values Yak would search.
2. Each setting has a choice: **Yak decides** (the default), **Keep this value**, **Never change**, or **Search these values** (a field listing values).
3. **Unknown flags** (in `--help` but not in the concept table) are listed under "Other settings of this engine". They are not searched unless the person chooses "Search", or turns on "Try unknown settings too (experimental)". That switch adds stage 6 (section 8.2).
4. The optimiser reads these constraints before proposing configurations.

**Keys:** `adv.engine_settings`, `adv.yak_decides`, `adv.keep_value`, `adv.never_change`, `adv.search_values`, `adv.other_settings`, `adv.try_unknown`, `adv.engine_help`.

### Phase 10 (later): NPUs and non-GGUF engines

Only after phases 1–9 are accepted. Each needs other model files, so it ties into the model download page.

| Engine | Covers | Notes |
|---|---|---|
| ONNX Runtime GenAI and Foundry Local | CPU, DirectML, CUDA, QNN, OpenVINO, VitisAI | gpt-oss-20b ONNX exists for CUDA and CPU |
| OpenVINO GenAI | Intel CPU, GPU and NPU | |
| TabbyAPI with ExLlamaV3 | NVIDIA Turing and newer | Its own settings space, about 40 keys |
| vLLM community Windows wheel | NVIDIA Ampere and newer | Useful when Yak sends parallel requests |

An NPU is shown honestly as "uses less power, usually slower".

### Phase 11 (later, opt-in): shared seeds

A path-free record holds the hardware fingerprint, the engine build, the model family, quantisation and size, and the top configurations. Shared results only seed arms (they are queued first) and never count as local tries. This is off until the person turns it on, and nothing personal is ever sent. It needs the owner's decision on where records are hosted.

---

## 6. The settings space (concept table)

Every concept has a Yak name (a key `set.<concept>`), the flags that express it in each build, values, a stage, validity rules and where it matters. Values are always checked against the probed flags map.

### 6.1 llama.cpp mainline (late 2026 flag names, with older names as fallbacks)

| Concept | Flags (new, old) | Values to search | Stage | Validity and notes |
|---|---|---|---|---|
| layers on GPU | `-ngl N|auto|all` | 0..layers (binary search), `auto` as seed | P | monotone: more layers is faster until memory runs out |
| experts on CPU | `-ncmoe N` (`--n-cpu-moe`), `-cmoe` | 0..layers (binary search) | P | MoE only; which end the count starts from differs between docs, so treat N as a monotone count |
| dense FFN on CPU | `-ncffn N` | 0..8 | P | if listed |
| device list and order | `-dev A,B`, `-mg` | each order of the way's devices | P | main device first; the fastest device with the widest PCIe first is a seed |
| split mode | `-sm none|layer|row|tensor` | layer; tensor if listed | P | `tensor` needs FA on, f16/bf16/f32 KV, `--fit off`, similar devices of one vendor; risky on HIP and Vulkan; `row` is deprecated, try only if listed |
| split shares | `-ts a,b` | 5% steps around proportional-to-memory; 3:1, 2:1, 1:1, 1:2 as seeds | P | quantised to 5% for the key |
| tensor overrides | `-ot "regex=dev,..."` | presets: attention and dense on the fastest device with experts on CPU; first N layers' experts on a GPU | P | one comma-joined argument; the first match wins |
| auto fit | `-fit on|off`, `-fitt`, `-fitc` | `on` only for configuration zero and as a seed | zero/seed | Yak uses `off` while tuning so that out-of-memory is explicit |
| batch | `-b` | ≥ ub: {ub, 2048, 4096, 8192} | C | `-ub ≤ -b` |
| micro-batch | `-ub` | 256, 512, 1024, 2048, 4096, 8192 | C | sets the compute buffer size; gpt-oss guidance: 2048 |
| threads | `-t` | 1..logical, dense near the physical count, P-cores only on hybrid processors | C | only when something runs on the processor (`tuner.partly`) |
| batch threads | `-tb` | same | C | same |
| priority, polling | `--prio 0..3`, `--poll 0..100` | 0, 2; 0, 50 | C | |
| op offload | `--op-offload` / `--no-op-offload`, environment `GGML_OP_OFFLOAD_MIN_BATCH` | on/off; 32, 128, 512 | C | hybrid placement only |
| flash attention | `-fa on|off|auto` | all three | M | on some older AMD and Arc cards FA slows reading; measure |
| KV types | `-ctk`, `-ctv` | pairs f16/f16, q8_0/q8_0, q4_0/q4_0, bf16/bf16 | M | quantised KV needs FA on; official CUDA builds compile FA only for matching pairs; quality check required |
| KV in RAM | `-nkvo` | off/on | M | |
| load mode | `-lm auto|none|mmap|mlock|mmap+mlock|dio` (older: `--mlock`, `--no-mmap`, `--direct-io`) | all listed | M | `dio` keeps RAM low |
| repack | `--repack` / `-nr` | on/off | M | a repacked CPU layer cannot be held by the MoE cache |
| host buffers | `--no-host` | off/on | M | |
| MoE cache | `--moe-cache-mib`, `--moe-cache-host-mib`, `--moe-cache-cpu-share`, `--moe-cache-fit` | 0, then 25/50/75% of the free memory of the main GPU; fit as a seed | M | `-ub` and `-np` ≤ 32 for non-host buffers; the small-batch lookup is CUDA only and needs pinned experts (`-lm none`, `mlock` or `dio`); leave 2 processors free when a CPU share is set |
| full sliding window | `--swa-full` | off/on | M | only on models with sliding windows |
| speculation type | `--spec-type` | none, ngram-simple, ngram-mod, ngram-map-k, ngram-cache, draft-mtp (model has MTP), draft-simple (a draft model exists), draft-eagle3 / draft-dflash (drafter files exist) | X | quality check; MoE favours long n-gram drafts |
| draft depth | `--spec-draft-n-max` (older `--draft-max`), `--spec-draft-n-min`, `--spec-draft-p-min` | 1..8; 0..2; 0.5..0.9 | X | deep drafts can be slower than none; search from 2 upwards |
| prompt cache reuse | `--cache-reuse` | 0, 256 | X | helps Yak's repeated prefixes |
| context | `-c` | **fixed** by Yak's need, never tuned down | none | a smaller context is faster but breaks Yak's work |
| reasoning | `--reasoning`, `--reasoning-effort` | **not a speed setting** | none | changes answers; product setting |

### 6.2 ik_llama.cpp extras (added to 6.1 for ik builds)

| Concept | Flags | Values | Stage | Notes |
|---|---|---|---|---|
| fused MoE | `-fmoe` / `--no-fmoe` | on/off | C | default on |
| only active experts | `-ooae` | on/off | P | default on |
| merged up/gate, merged QKV | `-muge`, `-mqkv` | off/on | C | `-mqkv` needs no mmap |
| MLA mode, K×Q buffer | `-mla 0..3`, `-amb` | 1, 2, 3; 128, 256, 512 | M | MLA models only |
| smart expert reduction | `-ser Kmin,t` | off, 1,6 | X | changes answers: quality check |
| Hadamard KV | `-khad`, `-vhad` | off/on | M | only with quantised KV |
| graph split | `-sm graph|attn`, `--max-gpu`, `-smf16`, `-grt` | listed values | P | multi-GPU; quality check |
| graph reuse, async scheduler | `-gr`, `-sas` | on/off | C | |
| CUDA options | `-cuda graphs=0, fa-fabsum=1, offload-batch-size=N` | listed | E | `fa-fabsum` bounds FP16 error on Pascal 6.0/6.2 |
| speculation auto-tune | `--spec-autotune` | on as a seed | X | |
| repack at runtime | `-rtr` | **never** with hybrid MoE offload | none | rule |

ik defaults differ from mainline (`-sm none`, `--fit off`, `-ngl 999`), so configuration zero is ik's own.

### 6.3 Backend environment variables (stage E, one try each against the leader, kept only if better)

The research found these names in the documentation. They cannot be seen in `--help`, so each is tried once and dropped if it has no effect.

| Backend | Variables |
|---|---|
| CUDA | `GGML_CUDA_DISABLE_GRAPHS=1`; `CUDA_SCALE_LAUNCH_QUEUES=4x` (multi-GPU); `GGML_CUDA_P2P=1` only in experimental mode with the quality check (it can corrupt output) |
| Vulkan | `GGML_VK_DISABLE_COOPMAT=1`, `GGML_VK_DISABLE_F16=1`, `GGML_VK_PREFER_HOST_MEMORY=1` |
| ROCm / HIP | `ROCBLAS_USE_HIPBLASLT=1` |
| SYCL | `GGML_SYCL_ENABLE_OPT=0/1`, `GGML_SYCL_ENABLE_GRAPH=1`, `GGML_SYCL_DEV2DEV_MEMCPY=2` (multi-GPU) |
| CPU on Arm | `GGML_KLEIDIAI_SME=1` |

Visible-device variables (`CUDA_VISIBLE_DEVICES`, `GGML_VK_VISIBLE_DEVICES`, `HIP_VISIBLE_DEVICES`, `ONEAPI_DEVICE_SELECTOR`) are never search axes: Yak uses `-dev`.

### 6.4 Validity rules (reject before launch; never spend a try)

- `-ub` > `-b`.
- Quantised KV with FA off.
- On official CUDA builds, mismatched K/V types.
- `-sm tensor` together with FA off, quantised KV, `--fit on`, devices of different vendors, or a single device.
- A non-host MoE cache with `-ub` or `-np` > 32.
- `-rtr` together with experts on the processor.
- Threads above the logical count.
- A configuration whose estimated RAM need exceeds 85% of the RAM free now (`fitted()` already does a version of this).
- A setting the build does not list.

---

## 7. Build selection by hardware (recommended, then optional)

Rules, applied to the probe and never to card names:

1. **Always** the CPU build for the processor's architecture: x64 picks its best CPU variant at runtime; arm64 has its own.
2. **NVIDIA.** Read each card's compute capability:
   - every card 7.5 or newer: recommend `cuda13`; offer `cuda12` and `vulkan`;
   - any card 5.0–7.0 (Maxwell, Pascal, Volta): recommend `cuda12`, because CUDA 13 dropped these; offer `vulkan` as recommended too, since on some older cards Vulkan writes faster while CUDA reads faster;
   - any card below 5.0 (Kepler): `vulkan`, and koboldcpp-oldpc.
3. **AMD:** `rocm` when the probe's gfx target is in that build's list; `vulkan` always.
4. **Intel GPU:** `sycl`, `vulkan` and `openvino`. On an iGPU with few execution units, say plainly that it may be slower than the processor.
5. **Several vendors in one computer:** a way that uses more than one vendor needs `vulkan`. Each vendor's own build serves the single-vendor ways.
6. **Windows on Arm:** cpu-arm64 and vulkan-arm64; opencl-adreno on Snapdragon.
7. **NPUs:** only phase 10 engines.
8. After download, the probe's `--list-devices` and tiny load are the truth. A build that does not load is shown as such with its reason.

Plain reasons for a build that does not fit (keys `eng.not_here_reason_*`), for example:
- "needs a graphics card from about 2018 or newer";
- "your card is older than this version supports; Yak uses the other version for it";
- "needs a processor with AVX2".

---

## 8. Search algorithm

### 8.1 Allocation (planner)

**Budget units:**
- **for each way:** N per arm;
- **for each engine:** N per engine, split equally over that engine's arms;
- **in total:** T split equally over all arms, rounded up, with the person told the exact sum.

Tries already stored for an arm count toward its target. Only what is missing is measured, as alpha.731 does per way.

**Order.** Arms are grouped by engine, then build, then way, in Yak's recommended order. The arm with the fewest tries goes first inside each group.

**Rounds in open-ended modes (`--until`, `--forever`).** Each round gives every arm one block of B tries (default 10), arm after arm. The starting arm rotates each round. This keeps the comparison fair whenever the person stops.

**Follow the fastest:**
1. a fair first round of 3 tries per arm;
2. then only the leading arm;
3. a second arm whose leader is within 15% gets every third block.

**Settle between blocks:** `engine.release()`, a 30 s pause (20–40 s), and `engine.settled()` (at most 60 s), shown as the phase "settling".

### 8.2 Stages inside an arm

| Stage | Axes | Share of the arm's budget |
|---|---|---|
| 0 zero | configuration zero (engine defaults) | 1 try |
| seed | Yak's first guess (`way_layout`), the `--fit` result read from the log, earlier-build seeds, web tips (existing `tuner.tips`) | up to 4 |
| P placement | layers, experts on CPU, split shares, device order, split mode, tensor presets, KV in RAM | 35% |
| C compute | ub/b, threads, batch threads, priority, polling, op offload | 25% |
| M memory | FA, KV types, load mode, repack, host buffers, MoE cache | 20% |
| X extras | speculation types and depths, cache reuse | 10% |
| E backend environment | section 6.3 | 10% |
| 6 unknown (experimental only) | unknown boolean or enum flags whose names suggest speed (cache, batch, thread, offload, split, fused, graph, kv, flash, spec, draft, moe, expert, mmap, lock, prio, poll, numa, repack, host): one try per value against the leader | rest |
| audit | re-run the earlier stages around the new leader, starting with the axis whose change gained most | every round after the first |

Budget sizes decide the method inside a stage:
- **up to 20 tries per arm:**
  - one-dimensional sweeps of the most important axis per stage;
  - monotone axes (`-ngl`, `-ncmoe`, MoE cache size) by binary search: fewer CPU layers is faster until memory runs out, and one out-of-memory marks every larger value as no-room without running it;
  - others in order of impact.
- **21 to about 200 tries per arm:** TPE inside each stage (8.3), with the stage's axes only and the others fixed at the leader.
- **Open-ended:** after all stages, cycles of audit, then TPE over all axes of the arm, plus 10% random valid configurations, until exhausted.

### 8.3 TPE (own small implementation in `optimizer.py`, no new dependency)

- History is the arm's rows with `ok`, scored by the objective (lower is better).
- γ = 0.25: the best quarter is the "good" set, the rest "bad". There are 10 random starting tries when the arm has fewer than 10 rows.
- **Categorical axes:** smoothed frequencies, with weights (count + 1) / (n + k).
- **Ordinal axes** (powers of two, integers): a discrete Parzen kernel over neighbouring values.
- Sample 24 candidates from the good model. Score each as l(x) / g(x) × p_feasible(x). Skip invalid configurations and stored keys, and take the best.
- **p_feasible:** 1 − (share of out-of-memory or failed tries among the 5 nearest stored configurations, where distance = number of differing axes, with ordinal axes counted by rank distance). Skip any candidate below 0.2.
- Keep this simple and deterministic: seed with the try number, as `round_of` does now.

### 8.4 Pruning (multi-fidelity) against the arm's own leader only

The first Yak step of `workload()` is the cheap fidelity. The try is stopped as `slow` and counted as a try (it is a key and never re-run) when both hold:
- its predicted score exceeds 1.4× the arm leader's score;
- its reading is below 70% of the leader's reading.

A try whose score comes within 5% of the leader's gets one more full measurement later. It is interleaved, not right after, and counted as a check. It becomes the leader only if it still wins (8.6).

### 8.5 Out-of-memory

1. Validity rules (6.4).
2. The estimate: `need_mb()` plus the KV cache (context × KV type) per device, against the probe's free memory.
3. Monotone inference: after one out-of-memory, every configuration that needs strictly more memory on the same device is `no_room` without running.
4. p_feasible (8.3).
5. **Spill detection on Windows.** The driver can silently move VRAM into shared memory. Read the "GPU Adapter Memory" counters (Shared Usage per adapter LUID) before and after load, through the performance counters API or `typeperf`. If shared usage rose by more than 500 MB and writing fell below 50% of the arm leader, the row is `spilled:true` and `why="spilled"`. The person sees "ran out of the card's own memory and used the computer's memory".

### 8.6 Noise, drift, throttling

- **Noise floor:** the starting point is measured 3 times at session start (checks), giving CV. A new leader or champion must beat the old one by more than max(2%, 2·CV); otherwise it is "about the same" and the old one stays.
- **Champion re-check:** every 20 tries or 45 minutes, a check that does not count as a try. If it drifted by more than 2·CV, mark the session `drift`, settle 60 s and check again. Show "the computer was slower for a moment (heat or another program)".
- **Finalists:** at the end of a run, the champion and the best other arm are compared interleaved (A, B, A, B) as 4 checks, when they are within 5%.
- **Throttling:** on NVIDIA, read `nvidia-smi --query-gpu=clocks_event_reasons.active` (older drivers: `clocks_throttle_reasons.active`) after each measured request, and mark the row `throttled:true` for thermal or power reasons. Other vendors rely on the champion re-check.
- **Background load:** before each try, if another process uses more than 15% of the processor or GPU for 5 s, wait (phase "waiting for the computer to be free", with a heartbeat) up to 2 minutes, then run and mark the row `busy:true`.

### 8.7 Objective

The default **balanced** objective is the existing Yak-step score (reading the new part of a long context, writing a decision, looking), because it is Yak's real work. Two other objectives:
- **fastest writing:** maximise writing, subject to reading ≥ 80% of the best reading;
- **fastest start:** minimise the wait before the first word.

Every component is stored, so changing the objective re-sorts history without measuring anything. Quality gate: `right` must be ≥ the starting point's, and settings that can change answers (quantised KV, speculation, `-ser`, graph split, P2P) must also pass `understands()` (the existing 10-task check) at the arm's leader before it can be starred.

### 8.8 Safety on weak machines

- **Job Object.** Every engine process Yak starts runs inside a Windows Job Object (`CreateJobObject`, `SetInformationJobObject` with `JOBOBJECT_EXTENDED_LIMIT_INFORMATION.ProcessMemoryLimit` = 85% of the RAM free at start, and `KILL_ON_JOB_CLOSE`), through `ctypes` after `Popen`. A runaway configuration fails as `no_room` instead of paging the machine.
- **Timeouts.** The load timeout is 120 s + 15 s per GB of model; a measured request times out at 3× the arm leader's time (at least 120 s). A timeout is a failed try.
- **Battery.** On battery, a long search asks first. In open-ended modes it pauses when the power cable is removed.
- **Pause while the person works** (an option, on by default only in open-ended modes). When the person uses the computer (`GetLastInputInfo` shows input within 60 s), Yak finishes the current try and waits. Yak's own voice use counts as use.

---

## 9. Studio screens (guided first, expert second)

Visual rules: the existing Yak Pink style, large tiles, one decision per section, Yak's recommendation pre-chosen and marked, and a plain sentence under each choice. Everything works by keyboard, voice and screen reader.

### 9.1 Speed page: "Find the fastest way to run <model>"

1. **Yak's recommendation (Notice).** One paragraph naming this computer's devices, which engines and ways Yak suggests, and why. A large button "Start Yak's recommendation" runs it at once.
2. **"What should Yak compare?"** (when the person wants to choose):
   - **Ways:** the checkbox list from alpha.730.
   - **Engines:** a checkbox list. Each row shows the engine's name, a one-line description (`eng.*`), and its state: installed, "can be downloaded (size, licence)", or not for this computer (greyed, with the reason). Builds show as "versions for your graphics card", for example "for NVIDIA cards (CUDA 12)", "for every graphics card (Vulkan)", "processor only". The recommended ones are ticked.
   - **"Also try engines that do not say they support this model (experimental)":** off by default. When on, the extra rows appear marked experimental.
3. **"How long should Yak search?"**
   - a number box with a unit choice: for each way / for each engine / in total;
   - "Until a time" with a time box;
   - "Until I stop it".
   - A summary sentence underneath, for example "3 engines × 4 ways = 12 groups, 10 tries each: 120 tries, about 3 h 20 min. 14 are done already, so 106 new." For open-ended modes: "Yak tests every group 10 tries at a time, one after another, and goes round again. Stop whenever you like; nothing is lost and the next search goes on from there."
4. **"What matters most?"** Balanced (recommended) / fastest writing / fastest start, each with one plain sentence.
5. **Start button** with the number of new tries, or "until 07:00", or "until you stop it".
6. **Advanced expander:** per-engine settings (phase 9), web tips, diagnostics, "Check for newer engines".

### 9.2 Downloads before the search

If chosen engines are not installed, a short page lists them with size and licence and a "Download and continue" button. Each download shows progress. Any of them can be removed later in Settings → Engines.

### 9.3 Run page (live)

```
┌ Now testing ──────────────────────────────────────────────┐
│ llama.cpp · for every graphics card (Vulkan)               │
│ Everything on the <GPU name>                               │
│ Group 2 of 6 · try 7 of 20 in this group · 31 of 120 in all │
│ ● Writing test… 9 s                                         │
│ Trying now: 4096 tokens read at once instead of 2048        │
└────────────────────────────────────────────────────────────┘
┌ Starting point ──────────┐  ┌ Best so far ── +38% ────────┐
│ Reading 812 t/s           │  │ Reading 1,418 t/s           │
│ Writing 41 t/s            │  │ Writing 62.7 t/s            │
│ First word 3.1 s          │  │ First word 1.9 s            │
└──────────────────────────┘  └────────────────────────────┘
[chart: writing per try, dots by group, best-so-far step line]
Groups:  <name>  done 20/20  best 62.7 t/s
         <name>  running 7/20 best 48.0 t/s
         <name>  waiting
         <name>  not for this computer: needs ...
About 1 h 40 min left · Stop (everything found is kept)
```

### 9.4 Results page

- At the top: the starting point next to the champion, the three numbers, "+X% faster", and the button **"Use the best"** (it stars it).
- **"The best of each group":** each arm's leader with its numbers, its tries and a Choose button. The tags are Quickest, In use, Experimental, Spilled, and "about the same" when within noise.
- **Three presets** from the stored components: fastest writing, fastest start, balanced.
- **"Continue the search"** goes to the speed page with the same choices. Tries already done are shown as counted.
- **Plain explanations** for unequal groups (from alpha.729) and for exhausted groups.

---

## 10. Translation keys

Add every key named in the phases, in `languages.txt`, as `key|English|Russian`: exact English, a correct Russian translation, placeholders kept. Hebrew is not needed (no Studio text has Hebrew yet). Run `CheckLanguages.ps1` after each phase. Engine help texts and engine error lines are provider data: show them as they are, in a separate labelled area, and never translate them.

---

## 11. Owner's physical test after each phase (the assistant does not run searches)

| Phase | What the owner does | What he should see |
|---|---|---|
| 1 | A short search | No `[key]`; reading, writing and first-word columns; slow ways keep their tries |
| 2 | Any search | A "Now testing" card that changes every 1–2 s; the chart's best line rises |
| 3 | Stop midway; continue the next day | No repeats; starting point and gain shown; "until 07:00" works |
| 4 | Open the speed page | The devices are named right; ways match the devices |
| 5 | Download a second llama.cpp build | It appears with its devices or with a plain reason |
| 6 | 2 engines × 3 ways × 10 | Order kept, settle pauses shown, experimental errors shown |
| 7 | Overnight on 2 arms | Leaders above zero, no repeats, machine stays responsive |
| 8 | Each new engine | Measures, or shows its real reason |
| 9 | Fix one setting, exclude another | The search respects both |

---

## 12. Risks and open questions

- **`--help` formats differ between engines and versions.** The parser must accept unknown lines without failing. Show what was not understood under Advanced.
- **Community and unofficial builds** (ik_llama.cpp Windows builds, the LocalMaxxer fork) can disappear. The catalogue must handle a missing release without breaking the Studio.
- **Ollama private instance:** make sure it never fights the person's Ollama over the same port or GPU. Stop it at the end of every block.
- **Tesla cards in TCC mode** are invisible to some APIs (DXGI, WSL). The probe must also read `nvidia-smi` and the build's `--list-devices`.
- **Licences:** koboldcpp is AGPL-3.0, downloaded and run as a separate program, never bundled into Yak. Show each engine's licence before download. Resolve where licence terms are unclear (LM Studio app terms) before offering an automatic install.
- **Time cost:** each try costs a model load. A request-only setting (none today in llama.cpp, but the adapter interface allows it) could be measured without reloading. Keep that open in `Adapter`.
- **The owner must decide** where shared seeds would be hosted (phase 11), and whether phase 10 starts at all.
