# Hey Yak MCP | Alpha 57.1

## Alpha 57.1 · 2026-12-19 · Language validation hotfix

The media picker now reads the OpenRouter automatic model ID from router.auto_id in both locales. Language checks remain unchanged. Owner build pending.

## Alpha 57 · 2026-12-19 · Conversational rendering

On main, parent 78c1213703bc318e832b40373d503abc1b7539d5. Choose a text model for chat. Settings → Image and video models stores separate OpenRouter IDs in LocalAppData/HeyYak/media-preferences.json. Selecting a renderer while a known media model occupies the OpenRouter chat field switches the field to openrouter/auto. Other chat providers require a previously saved OpenRouter key for rendering. Advanced JSON is session-only. Chat planning and rendering can incur separate charges.

The conversation model selects answer or generate and writes a standalone scene brief. Successful output cards can branch via Continue from here. Media → New scene clears the active scene. Direct media-only mode combines previous instructions without a separate planner. A renderer advertising image references may receive the last generated image during a revision. An explicit attachment takes precedence. Reference support and likeness vary by model.

With saved memories enabled, successful descriptions and local file associations survive conversation and build changes. Manage memories edits titles and descriptions or deletes associations, leaving output files intact. Cloud history retrieval requires result sharing. Up to three candidates from 300 recent creations are ranked by words and phonetic keys. This is bounded retrieval, not guaranteed identification. Only locally generated PNG files can be loaded as historical references. No paid generation, compilation or runtime test performed.

## Alpha 56 · 2026-12-19 · Remembered launches and OpenRouter media

On main, parent a5281389384bf98746cccf9d3bfd0ca4e64abf1f. Choose OpenRouter → Media → Image or Video, select a model, type a prompt and optionally attach an image. Advanced JSON accepts model-specific parameters such as duration, resolution, task and input_references. Chat returns to the configured main model. Results stay under %LOCALAPPDATA%/HeyYak/Generated. Image and video catalogs are merged with general discovery. Dedicated images use inline base64. Video jobs use authenticated polling and MP4 download. Stop only stops local waiting. Check the job before resubmitting. The key probe does not generate billable media.

With saved memories enabled, supported desktop launches and local listeners can retain a local launch profile. Manage memories → Link EXE associates a trusted launcher with an existing entry. For a previously captured service this preserves its listener identity. Reviewed yak.saved_app checks the current target before opening or closing. Executable and script hashes are checked before restarting. Ambiguous owners, changed binaries and unsupported arguments require user intervention. No arbitrary command lines or inherited secrets are stored in launch profiles. Window close requests can still require an application save decision. The owner builds on Windows. No live paid generation or Windows acceptance run performed.

## Alpha 55 · 2026-12-19 · Durable references and compound comparisons

Source 0.1.0-alpha.55. Manage memories in Settings. Saved notes are local to the Windows profile, independent of model, chat and build. This alpha enables note retrieval by default. Matching notes may reach a cloud provider when result sharing is enabled. Raw history has its own setting. Structured listener observations and reported tool sequences can be indexed from retained events. User quotes require model selection or manual entry. Matching uses words and approximate phonetic keys, not guaranteed translation. Add aliases to a title to resolve ambiguity. Deleting a note removes its linked source, not diagnostic logs. Future observations may create new notes.

The reviewed saved_web_open tool requires a previously observed executable and a live matching loopback HTTP listener. It checks the application, source and current identity. It does not restart stopped processes. Dispatch alone does not prove page rendering. File ranking supports both categories in one pass, reporting both paths in chat. Invalid router alternatives are repaired from user context or rejected before dispatch. Source only, owner build pending.

## Alpha 54 · 2026-12-19 · Follow-up actions and shell startup

Source 0.1.0-alpha.54 based on 526b10b54e4d959897259cbb49114644fc0128eb. The composer snapshots submitted chat before clearing it. Recent evidence and tool discovery carry across model switches subject to result sharing. Recheck process identity before acting. Planning allows up to 30 seconds per call and 60 seconds of total inference. Timeout messages retain the latest step and process matches. Shell startup uses explicit Windows job handles and reports the failing stage and source line. No automatic replay. The reported TypeError could not be attributed to a specific line without the local trace. Owner build and runtime verification pending.

## Alpha 53 · 2026-12-19 · Private live diagnostics

Source 0.1.0-alpha.53 on main, based on f5e71dca6f08d9c9b9704796d180413de3c58285. With detailed capture enabled (alpha default), open Settings → Open execution logs → Private. Each HeyYak-Private JSONL stream combines one worker's timing and event metadata with filtered conversation, model, decision and tool data as it happens. Match host_run and turn across logs. A missing terminal event indicates an incomplete trace, not proof of failure. Files expire after 14 days on a later worker launch. Large records may be truncated. Treat all private files as sensitive. Keep them outside source control. Private export defaults to detailed JSON. Support ZIP remains technical only. No automatic upload. Source only, pending owner build.

## Alpha 52 · 2026-12-19 · Local execution diagnostics

Source 0.1.0-alpha.52 on main, based on 22a7f6e576b999d576777f6f537ccc20a70ee9d3. Use **Support ZIP** for the current conversation. It saves summary.json and timeline.jsonl locally. No automatic transmission. **Private export** contains chat or detailed diagnostic content and must stay private. Older support archives can include conversations and model requests. Regenerate a technical report before sharing.

Local evidence under %LOCALAPPDATA%/HeyYak includes memory.sqlite3 and Logs. Technical records use host run correlation, nested spans, durations, model request and response counts, route decisions, validation failures, approval waits, command receipts, verification and speech events. ZIP generation reads event identifiers, types and timestamps separately from private payloads. It exports allowlisted metadata with relative times and turn numbers. Paths, prompts, arguments, free-form output, media, account identifiers and exception messages are excluded. Live data and reports do not belong in Git.


## Alpha 51 · 2026-12-19 · Bounded planning and review recovery

Source 0.1.0-alpha.51 on main. Base 7c8d013195eedb87bfc38b1ba97b4b2da1ef795b. Standard desktop chat combines interpretation, routing and validated arguments where possible. The router and tool planner share 35 seconds of model time, with an 18-second request timeout and a separate host watchdog. Tool time, review and explicit research are separate. This is not an end-to-end duration guarantee. Use yak.port_list with a string prefix for partial ports. Application labels are hints only. Confirm PID, creation time and listener identity before a reviewed stop.

Read only remains accessible during review. Enabling it while waiting for review leaves the old outcome unresolved and returns to chat. During execution the selection applies to the next request. The interface distinguishes model waits, tool preparation and observations.


## Alpha 50 · 2026-12-19 · Chat and action recovery

Source 0.1.0-alpha.50 on main includes Alpha 49 (fac1ddf72c3481d9e143a55f8f1c474435b56bdc). The conversation, settings and window tools share the center of the card. The composer stays below them. Enter adds a line, Ctrl+Enter sends, and Ctrl+Shift+Space switches writing direction until the editor is cleared. Automatic direction uses the first letter. Mixed URL and path formatting is display-only. The composer grows up to eight lines depending on available height. The last error stays available after the animation ends. Settings opens with Read only and Review actions. Review an uncertain effect against the original target before marking its outcome.


## Alpha 49 · 2026-12-19 · Independent execution and verification

Development source 0.1.0-alpha.49 on executor-alpha-49, based on main ede3af849e9ee92513a8de6041b22d9ec8b6f185. Owner evaluation of Alpha 48 remains separate. This branch maps the 12 donor skill families into discoverable native operations. The runtime adds directory ranking, verified folder copies, ZIP trees, configured service bundles and local visual localization. Direct calls and chat share postcondition checks for supported file, process, service and Git operations. Chat can request a distinct observation if evidence is insufficient.

### Alpha 49 contracts

- Call yak.skill_catalog with no arguments for a family inventory or with family for per-operation schemas. Invoke the returned tools individually. Existing workspace recipes remain isolated.
- yak.directory_rank takes path, kind (files or directories), smallest, recursive, pattern and limit. Directory rankings count direct files by default. Check complete, omitted and limited before treating results as exhaustive.
- yak.folder_copy, yak.archive_pack and yak.archive_unpack require absolute path and a new destination. Reviewed local trees are bounded to 10,000 entries and 512 MiB. Linked paths, unsafe names and overwrites are refused. The workspace ZIP tools retain their smaller limits.
- yak.service_bundle_status and yak.service_bundle_control require an owner-managed %LOCALAPPDATA%/HeyYak/MCP/service-bundles.json object keyed by bundle alias. Each value has adapter set to ember-video, root pointing to a trusted local application folder containing ember_video/manage.py and python pointing to its trusted python.exe. This loads installed application code. Check both hashes and paths in the review dialog. Target may be standard, extended, all or an individual service. Operations are start, stop and restart. Status reports the manager snapshot. No automatic service discovery or activation occurs.
- Use yak.surface_observe with a unique target. Choose a vision_profiles alias configured for local JPEG input. Pass target, alias, frame and query to yak.surface_locate. A proposal is advisory only. An unchanged frame, matching window, foreground ownership and a reviewed yak.surface_input action are required for input. Chat requires active mode. Inspect the next observation. Do not send physical input on an ambiguous or protected surface.


## Alpha 48 · 2026-12-19 · Independent execution

Source 0.1.0-alpha.48 on main builds on 9b9ffb132b1e6d5aabca12e403b03938ad3ca8e5. The goal is independent Windows operation across local and cloud chat, CLI, MCP and HTTP. The desktop registry gains 41 tools. See [MCP.md](/MCP.md) for configuration and [MIGRATION.tsv](/MIGRATION.tsv) for the 24 newly mapped partial adapters. The restricted workspace server retains its separate scope. No donor service is required.

### Local tasks and direct execution

Use the bundled interpreter with `-I -B worker.py --cli` and one JSON line such as `{"mode":"direct","name":"yak.port_list","arguments":{"port":8080}}`. Direct mode uses the Windows review dialog for protected tools. Supply a UUID in request_id to deduplicate a call. Maintain the same conversation UUID for follow-ups. Discover exact schemas with GET /api/tools on the existing authenticated loopback API.

POST /api/tasks/submit accepts name, arguments, request_id (required UUID) and optional conversation UUID. POST /api/tasks/get and /api/tasks/cancel accept {"id":"<UUID>"}. The local MCP endpoint also accepts custom methods tasks/submit, tasks/get and tasks/cancel. A worker runs one stateless desktop call. Use /api/call for browser, terminal and transfer sessions. Queued, running, returned, cancelled and unconfirmed are distinct. A returned response still requires inspection. Cancellation cannot undo actions. A server restart leaves interrupted work unconfirmed. Token rotation changes task access. Task responses may include sensitive local data. Completed task records expire after 14 days at API startup.

### Optional OAuth connector

Run `worker.py --connector PORT` separately from --api. It listens only on 127.0.0.1. A TLS reverse proxy must expose only /mcp and the OAuth protected-resource discovery paths and rewrite Host to 127.0.0.1:PORT. Use an external authorization server with client registration, user consent, token issuance, introspection and revocation. Set environment variables HEY_YAK_ISSUER, HEY_YAK_RESOURCE (HTTPS URL ending in /mcp), HEY_YAK_INTROSPECTION (HTTPS URL), HEY_YAK_INTROSPECTION_BASIC (private encoded client credentials), HEY_YAK_SUBJECT, HEY_YAK_CLIENT_ID and HEY_YAK_SCOPES (space-separated allowed native tool names). Supply these through an owner-managed process environment. Keep credentials out of Git.

Each call requires active introspection with matching iss, aud, sub, client_id, exp and scope. The intersection of owner and token scopes governs listing and use. Start with a minimal read scope. For mutations the client must supply a UUID in params._meta["heyYak/requestId"]. Local review remains authoritative. No public endpoint, issuer, remote registration or client compatibility has been provisioned or tested.

### Desktop adapter contracts

- project_index accepts an absolute fixed-drive root. Local SQLite snapshots include selected source text. Fast mode reads files up to 64 KiB and full mode up to 256 KiB. Default limit is 1000 files. Exclusions cannot identify all secrets. Use a suitable source tree. Refresh after edits. context_expand verifies the current digest. Anchors refer to exact user text, with no inherited action permission.
- model_install reads %LOCALAPPDATA%/HeyYak/MCP/downloads.json keyed by alias. Each entry needs repo, revision (40 lowercase hex characters), filename (GGUF) and sha256. model_install_huggingface accepts the same fields directly. Both need a unique request_id UUID. Poll model_install_status or request model_install_cancel by id. Verified files are stored in the local Models directory. Activation is separate.
- browser_extensions accepts status, install with local unpacked path, enable, disable or remove by id. Reviewed MV3 folders start disabled. Enabled extensions require Playwright Chromium and browser restart. Default browser remains Edge. find_login leaves credentials and MFA to the user.
- surface_observe returns native window pixel bounds and frame digest. surface_input requires the same target and digest, a foreground interactive desktop and explicit review. Use UIA or DOM first. Do not infer visual access from a text-only model.
- package tools use winget. Driver submission uses PnPUtil and the reviewed INF digest. Windows may require manual elevation or restart. Reinspect installed state. Never infer installation from command submission.
- For a separately built portable folder, inspect portable_manifest and compare with a trusted digest. Run the previous worker in a separate owner console with --switch-portable and one JSON line containing current, candidate, pid, started_us, sha256, version and optional note. Close the old app normally within 180 seconds. The helper checks the candidate again, launches it, waits for the PID/version handshake and records pending effects. A failed launch or early exit can reopen the unchanged previous folder. A live process without a valid handshake requires manual review. Read update_history before resuming. No task is automatically repeated.

## Alpha 47 · 2026-12-19 · Independent Windows execution

Source 0.1.0-alpha.47 on main, based on 9126211f98fccf9e9891754adb02da21e809da4c. Shared runtime_yak.py and worker.py add 48 typed desktop tools for chat and opted-in desktop integrations. Use port_list, inspect the owner, then process_stop with PID, started_us and port for an approved stop. Recheck the listener before claiming success. Browser, files, documents, services, Git and system tools use the shared policy and receipt path. Public tool exposure remains restricted.

Companion.cs and languages.txt track approval delivery, stage timeouts and failures. Run once flushes a control frame and waits up to 15 seconds for acknowledgment. Check %LOCALAPPDATA%\\HeyYak\\Logs for daily host and worker JSONL by worker PID and time. Worker cleanup targets files older than 14 days. Metadata excludes command bodies and model content. Existing conversation diagnostics are separate. Do not retry uncertain changes without inspection.



## Connect a client

In Settings open **MCP tools and media models** and select **Copy MCP config**. Paste the copied mcpServers object into a trusted desktop client. It launches the bundled Python with -I -B -u, the absolute worker.py path and --mcp. Refresh this configuration after moving or upgrading the portable folder. No web listener, Codex window, install service or model key is required. This is a local stdio server, not a hosted HTTP endpoint.

The server supports initialize, notifications/initialized, ping, tools/list pagination and tools/call. It exposes yak.list_files, yak.read_file, yak.create_file, yak.read_media and yak.save_media under %LOCALAPPDATA%\HeyYak\MCP\Workspace. Documents are UTF-8 and writes are create-only. A configured local model also enables yak.model. Clients with access to the server can read this shared workspace and invoke published services. Keep private data elsewhere. Desktop execution and the shell are excluded from the public server.

## Connect upstream tools and models

Use **Edit servers** to edit %LOCALAPPDATA%\HeyYak\MCP\servers.json. Supply only servers you trust. The following is an example, not an installed service inventory. Replace the aliases, ports, programs, model and field names with the actual provider values. Remove unused entries.

```json
{
  "servers": {
    "studio": {
      "port": 9001,
      "publish": ["generate"],
      "media": {
        "tool": "generate",
        "prompt": "prompt",
        "data": "base64",
        "mime": "mimeType",
        "defaults": {"format":"png"}
      }
    },
    "office": {
      "command": "C:\\Tools\\ExampleMcp.exe",
      "args": ["--stdio"],
      "publish": []
    }
  },
  "models": {
    "local": {
      "engine": "ollama",
      "port": 11434,
      "model": "replace-with-installed-id",
      "inputs": ["image/jpeg"]
    }
  }
}
```

Use one transport per server. HTTP uses loopback /mcp. Stdio uses a local absolute executable and a fixed argument array. Editing command entries is equivalent to installing trusted executable software. No credentials belong in this file. Interactive OAuth is not implemented here. An authenticated service requires an already authorized compatible endpoint or provider client. The external ChatGPT connector and its account authorization are not transferred to the Windows app.

Enable **Share MCP tool schemas with chat this session** for connected tools. Select the tools list to inspect availability. Configured names are alias.tool. The legacy loopback port remains available without a prefix if not duplicated. Empty publish arrays keep upstream tools desktop-only. Only exact names in publish can be forwarded through stdio. Names identifying Guard, SelfDevelop or Broker are filtered. A name filter does not sandbox untrusted services.

## Models without tool calling

The chat planner reads compact names and descriptions, then requests arguments against the selected schema through ordinary JSON text. Native function calling is not required. The model must follow JSON instructions. **Send tool results to the selected model for follow-up steps** enables up to four calls per request. It can disclose tool results to the selected provider. The default returns the first result locally. Shell results remain local. Duplicate calls stop within a turn. Compatible task submissions use the same server's wait_task when available. Connection loss does not trigger automatic replay. External jobs may require separate cancellation.

Desktop-only tools include yak.list_windows, yak.inspect_accessibility and yak.run_shell. Commands run once after review, under a non-elevated Windows account with a 1–90 second timeout. Review the entire command. A working folder is not a sandbox. PowerShell execution policy remains in force. Stop cannot undo completed changes. The effects journal records uncertain dispatches.

## Media

Attach a JPEG, PNG, WAV, MP3, OGG or FLAC, or enter a prompt alone. Enter a configured alias under **MCP tools and media models** and select **Send to model**. Images become JPEG. For an MCP service the media mapping specifies top-level parameter names. Responses may contain text and MCP image/audio content blocks. Supported binary outputs are saved under unique names in Workspace. File payloads are limited to 4 MiB and desktop images are resized. A model must support the requested input and output.

Models configured with engine ollama use loopback /api/chat. Engine openai uses an unauthenticated local /v1/chat/completions service. Both return text. Optional input MIME types must be explicitly listed. OpenAI-compatible audio input supports WAV and MP3. For synthesized audio or images use a service returning native MCP content blocks.

## Source lineage

Adapted from MellowYAK/MellowCodex a7f3bf1a5e5d16b5421fe07ba282479b8dd2b246. The paged reader comes from hub/text_files.py. Command preparation, bounds and dispatch use hub/shell_commands.py, hub/development/commands.py and hub/tools.py as references. The stdio adapter is independent of the Codex supervision server and UI. No changes to MellowCodex, Guard, SelfDevelop or OwnerBroker. No claim of full native tool parity.

## Alpha 33: progressive discovery and reviewed recipes

The initial chat catalog is context-bounded. Ask for an unavailable capability using `yak.tool_search` (query) and `yak.tool_describe` (name); these are desktop model tools, not public stdio tools.

`yak.skill_save` saves an immutable reviewed recipe version after schema validation. A recipe has a description, a list of string input names and up to eight steps. Example arguments:

```json
{"name":"write-note","recipe":{"description":"Create a note in the MCP workspace","inputs":["filename","body"],"steps":[{"tool":"yak.create_file","arguments":{"path":{"input":"filename"},"text":{"input":"body"}}}]}}
```

`yak.skill_search` lists matching saved recipes. `yak.skill_run` accepts name, inputs (an object mapping input names to strings), and optional version (0 means latest). The desktop shows the resolved steps for review before dispatch. Only workspace list, read and create-file operations are supported; no replacement, path escape, shell or arbitrary Python. Writes are verified by reading the SHA-256 digest; failed or interrupted sequences may leave partial output and are never automatically replayed. The recipe hash detects local corruption, not malicious editing by the same Windows user. Public MCP clients may search skills but must use the desktop for saving or execution. No approval is stored with a skill.

The full executable skill lifecycle, remote skill installation, automatic learning from verified traces and durable background sessions remain future work.

## Alpha 34: desktop terminal sessions

The local desktop model can start a reviewed long-running cmd or PowerShell shell:

```json
{"shell":"powershell","command":"Get-ChildItem","cwd":"C:/Users/Public"}
```

The example is illustrative, not a machine-specific setting. The actual working directory must be supplied by the user/model and exist on a local fixed drive. The terminal returns the session ID, output offset, next offset, dropped-byte count, running flag and shell exit code. The shell process status is not an individual command's exit status. Use `yak.terminal_read` with the next offset to retrieve new output, or omit the session ID to address the current shell. `yak.terminal_write` reviews literal input and a newline. `yak.terminal_stop` requests teardown; the host retires the worker and its job. The global Stop shortcut also ends the terminal. A failed turn may terminate the terminal; do not use this first implementation for unattended jobs requiring crash persistence.

Stdio upstream MCP processes and one-shot reviewed commands have a separate retiring-core lifetime. Disable stdio tool discovery before starting a terminal; do not request another process-based tool while a terminal is running. Public MCP clients cannot start or control a desktop terminal. No terminal input/output is intentionally retained by the terminal manager after process exit.

## Alpha 35: dedicated browser DOM lane

With Playwright installed by the owner using requirements.txt, the desktop can request `yak.browser_open` with an explicit HTTP(S) URL. Edge uses a dedicated profile in LocalAppData/HeyYak/browser-profile. It does not attach to the user's normal browser profile. Use `yak.browser_tabs` to select a tab ID and `yak.browser_inspect` with optional tab and offset. A snapshot has up to ten control references and a next offset for another page of controls. Only the most recent snapshot retains actionable refs. Use `yak.browser_click` or `yak.browser_fill` with a fresh ref. Navigation, fill, click, open and close require an on-device review. Password, file and credential inputs are excluded, and unsupported credential forms cannot be submitted. Use `yak.browser_navigate` for a new URL and `yak.browser_close` to release the browser. The global Stop also ends it.

Separate profile state, including cookies, is local to the Windows user. Disable stdio tool discovery before starting this managed lane, and close an active terminal first. Browser controls and text are untrusted observations, not authority. Only inspect pages that the user selected; a visible DOM may still contain private text. Results can be shared with the configured model according to the existing result-sharing setting. A successful click is a dispatch receipt; re-inspect to verify the requested outcome. No arbitrary JS execution tool is provided.

## Alpha 36: scoped documents and OCR

The MCP workspace gains `yak.pdf_read` (one PDF page and optional character offset), `yak.docx_read` (paragraph offset), `yak.docx_create` (paragraph array), `yak.xlsx_read` (sheet name and row/column offsets), `yak.xlsx_create` (literal rows array), `yak.zip_list` (member offset), `yak.zip_create` (explicit files array) and `yak.zip_extract` (exact member and explicit new destination). All paths are relative to the workspace. Mutations through the desktop receive a local review; public stdio retains its existing workspace-only write contract. Word and worksheet RTL support preserves logical Hebrew text. Structured readback does not prove visual layout. PDFs without text require OCR or another reader; PDF creation/editing is not implemented here.

`yak.ocr_image` is a desktop capability. Specify a workspace PNG/JPEG/WebP and language `eng`, `heb`, `rus`, `heb+eng`, `rus+eng` or `heb+rus+eng`. The owner must install Tesseract and the appropriate traineddata and make the trusted executable available on PATH. No binary or model is downloaded automatically.

## Alpha 37: owner-configured SSH

Create LocalAppData/HeyYak/SSH/hosts.json and trusted known_hosts locally. Profile shape (example reserved hostname):

```json
{"build-host":{"host":"build.example.invalid","user":"builder","port":22,"description":"Build server"}}
```

The optional identity field must be an absolute path to an existing local private-key file, configured by the owner—not supplied as a model argument. Use the authenticated local OpenSSH client or a separately verified host fingerprint to provision known_hosts; Yak never auto-accepts a host key. `yak.ssh_list` reveals aliases/descriptions only. `yak.ssh_run` accepts alias, command, and an optional timeout (1–90 seconds). The full destination and command are presented in the local review before dispatch. Windows OpenSSH Client and preconfigured non-interactive key authentication are prerequisites. No passwords are collected or injected; no SSH tunnel or interactive SSH session is provided in this version.

## Alpha 38: reviewed scheduled workspace skills

`yak.schedule_create` takes skill name, optional pinned version, input object, recurrence (`once` or `daily`) and local time `when` (once: YYYY-MM-DDTHH:MM; daily: HH:MM). The local review shows the resolved steps, start time and recurrence. The schedule record is DPAPI-protected and registered with Windows Task Scheduler using the interactive current-user token. The scheduled invocation only executes the pinned workspace recipe; no arbitrary code or model inference runs. It shares the desktop's action mutex and leaves uncertain writes for the existing Review actions flow. `yak.schedule_list` returns IDs and last outcome metadata; `yak.schedule_remove` disables the saved schedule before deleting its OS registration. An execution already dispatched cannot be undone by deleting the schedule.

A recurring recipe with a fixed create-file destination will not overwrite it: later runs fail and need review. No task starts while the desktop action lock is held; missed tasks are not replayed. Scheduled execution is for a logged-in Windows user only.

## Alpha 39: learned candidates and capability policy

Memory-enabled successful workspace tool calls can leave a parameterized candidate. The candidate index keeps tool shapes and counts, not original path, command, text or result values. `yak.skill_candidates` lists them; `yak.skill_learn` accepts candidate ID, name and description and saves a new reviewed immutable skill. Only supported workspace tools enter the recipe; complex array/object inputs are not learned automatically. A reviewed candidate must still be run with fresh parameters and review.

`yak.policy_list` shows owner-defined capability classes and `yak.policy_set` sets a class to ask, allow or deny through explicit local review. Local state is permissions.json in LocalAppData/HeyYak. Hard-reviewed system, network, remote, shell and destructive/send classes cannot silently auto-run. The public scoped MCP server has no local dialog and retains its existing contract, except explicit denies are enforced. This policy is not a sandbox and does not yet replace every WPF direct action permission.

## Alpha 40: local model profiles and additional media adapters

`yak.model_profiles` reports configured aliases and declared capabilities. Add appropriate entries to the existing local MCP servers.json models object, for example:

```json
{
  "speech-in": {"engine":"whisper","port":9002,"model":"installed-whisper-model","inputs":["audio/wav","audio/mpeg"],"language":"he"},
  "art": {"engine":"openai-image","port":9003,"model":"installed-image-model","size":"512x512","inputs":[]},
  "speech-out": {"engine":"openai-tts","port":9004,"model":"installed-tts-model","voice":"installed-voice","format":"wav","inputs":[]}
}
```

These are examples, not installed services. Whisper uses local /v1/audio/transcriptions and accepts WAV/MP3 media with optional language. Image generation uses local /v1/images/generations and requires b64_json, not remote URLs. Speech synthesis uses local /v1/audio/speech and accepts text, configured voice, and WAV/MP3 output. All adapters use loopback, reject redirects and cap output. Configure actual locally running compatible servers; weights, servers and language models are not bundled. The existing desktop media attachment/Send to model path supports them, as does the workspace MCP server. Live microphone transcription and automatic capability probes are still separate work.


## EmberVideo speech and translation (Alpha 41)

Reuse the installed EmberVideo project instead of adding a second speech model library. Verified implementation reference: [EmberVideo rc12-copper source, cc9b32e](https://github.com/MellowYAK/EmberVideo/tree/cc9b32eda3a0fd20a841af6ca215f09f0fe3f2f3/ember_video). The Windows installation itself was not inspected.

- `ember-asr`: calls the installed `ember_video.transcription.recognize` using EmberVideo's existing interpreter and model cache. Hebrew selects its pinned ivrit.ai large-v3-turbo CT2 or configured large-v3; Russian/English use the installed multilingual small model. Uses CPU INT8, VAD, five-beam decoding and no previous-text conditioning. No automatic model download.
- `ember-tts`: calls the native loopback voice server on port 8890, submits a job using the required Ember request header, waits for completion and returns the WAV. Saved voice settings (including Hebrew Dicta/Phonikud and Russian pronunciation preprocessing where supported by the selected model and voice) remain in EmberVideo, not duplicated in Yak.
- `ember-translate`: uses the installed `dubbing_worker.translate_texts` offline CT2 route, including English pivot between Hebrew and Russian and repetition handling. Supports explicit source/target he/ru/en, chunked text.
- `ember-dub`: short WAV/MP3 -> Ember specialized ASR -> installed translation -> selected target voice. Returns the translated text and generated audio. This is speech-to-speech, not video dubbing or timing/lip-sync.

Merge example aliases into the existing `models` object in `MCP/servers.json` (do not replace unrelated entries). The path below is an illustrative placeholder; confirm it contains the actual `ember_video` package and adjust `voice_home`/interpreter if the installed layout differs.

```json
{
  "models": {
    "ember-he-listen": {"engine":"ember-asr","model":"ivrit-ai/whisper-large-v3-turbo-ct2","app_path":"C:/Example/EmberVideoApp","language":"he","languages":["he","ru","en"],"inputs":["audio/wav","audio/mpeg"]},
    "ember-he-speak": {"engine":"ember-tts","model":"chatterbox","port":8890,"voice":"general","language":"he","languages":["he","ru","en"],"use_saved":true,"inputs":[]},
    "ember-he-to-ru": {"engine":"ember-translate","model":"ember-local-ct2","app_path":"C:/Example/EmberVideoApp","language":"he","target_language":"ru","languages":["he","ru","en"],"inputs":[]},
    "ember-he-dub-ru": {"engine":"ember-dub","model":"chatterbox","app_path":"C:/Example/EmberVideoApp","port":8890,"voice":"general","language":"he","target_language":"ru","languages":["he","ru","en"],"use_saved":true,"inputs":["audio/wav","audio/mpeg"]}
  }
}
```

The ASR/translation adapters default to `<app_path>/.tools/voice` and its `venv/Scripts/python.exe`. Set absolute `voice_home` and `python` if EmberVideo uses different paths. Model files and required packages must already be installed; no download or installation is initiated. Start EmberVideo's local voice server for TTS/dub. A named existing user voice may be set instead of general; with `use_saved:true`, the saved voice model/settings take precedence over the configured model. For explicit model selection use `use_saved:false` and a compatible voice/model (chatterbox supports he/ru/en; espeech_ru supports ru; qwen3_1_7b and cosyvoice3 support ru/en in the inspected version).

Use Send to model under MCP tools and media models, or call `yak.model` with the same alias and optional `language` and `targetLanguage`. Desktop uses the alias defaults. For example switch source Russian to target Hebrew by configuring a second alias or passing language=ru,targetLanguage=he via MCP. The existing scoped output handling saves returned WAV files. Inputs and generated audio stay bounded to 4 MiB; long media is outside this adapter's scope. Explicit Stop may leave an already submitted Ember voice job running; the adapter requests cancellation on its own polling timeout. Existing policy checks remain in effect. These are trusted owner-configured installed paths; they cannot be provided by a model call.

Source-only: no live Ember job, Windows build, PTT capture, automatic playback, real-time mixed-language transcription, Hebrew RTL UI or installed voice quality has been verified. The existing Windows dictation and speech paths remain unchanged.


## Speech storage and optional setup (Alpha 42)

Development may use the installed EmberVideo paths **without copying weights or voices**. The owner can create `%LOCALAPPDATA%/HeyYak/speech-location.json` with:

```json
{"mode":"shared","app_path":"C:/Example/EmberVideoApp","voice_home":"C:/Example/EmberVideoApp/.tools/voice","python":"C:/Example/EmberVideoApp/.tools/voice/venv/Scripts/python.exe","port":8890}
```

This points to the existing model cache, Hebrew ASR activation config, voice library, pronunciation models and Python runtime. Shared TTS uses the already-installed EmberVideo loopback voice server; speech and translation require its installed packages. This is an owner-local development configuration, never a hardcoded production dependency. Existing explicit servers.json aliases remain supported.

For a new user, Settings → **Install or repair local speech models** opens a folder picker and then the online installer. Alternatively run `python setup_speech.py --root "D:/MyYakSpeech"` with trusted Windows Python 3.12. No EmberVideo installation is required. The installer retrieves source pinned to EmberVideo **0.3.440-rc34** (cc9b32e), verifies each allowed source file against the tracked Git blob hash, and runs its selective audio/dubbing online installer in the chosen directory. The engine source, packages, weights and caches stay there; no model weights are committed to the Hey Yak repository or bundled in its installer. Only a small location pointer lives in AppData. An existing shared setting is replaced only after independent setup succeeds.

Default components: Chatterbox, Hebrew pronunciation frontends, multilingual Whisper small, Ivrit.ai large-v3-turbo and HE/RU/EN translation. CLI flags `--compute cuda`, `--extra hebrew-full`, `--extra espeech`, `--extra cosyvoice`, `--extra qwen`, `--extra enhance`, `--public-voices` are optional. It uses Ember's existing receipt/inventory/reconciliation mechanisms and downloads missing dependencies/models; the underlying model downloads have the same pinning limitations as the pinned Ember installer. New local TTS calls run in the independent Python process rather than starting Ember's UI or using its port. Model aliases are automatically discovered after setup (or shared config): `yak-he-listen`, `yak-ru-speak`, `yak-he-to-ru`, `yak-he-to-ru-dub`, and other he/ru/en combinations. Owner-defined aliases may override them.

Source-only change. Installer and inference not run in the cloud; no Windows build, PTT, real-time voice playback or customer acceptance verified. Setup is optional and user-triggered; the basic Yak package remains lightweight.

Alpha 43 embeds speech installer source, manifest and localization in HeyYak.exe, materializing them under local AppData only when the user explicitly opens speech setup. Older YakCompiler packages therefore still expose the setup button. The updated compiler also packages the standalone scripts. The optional independent provisioning requires a trusted full Windows Python 3.12 (venv and ensurepip); the UI offers a picker if the portable embedded Python is selected. Shared development mode does not require running this installer.


## Alpha 45: local CLI and search assistance

From the built application directory, use its bundled Python, or the installed trusted Python 3.12. Examples below use `python` from PATH; replace it with the actual portable executable if needed. The CLI has no Hey Yak GUI dependency and reads one UTF-8 JSON line on stdin. Output is newline-delimited worker event JSON. In Windows PowerShell 5 set `$OutputEncoding = [System.Text.UTF8Encoding]::new($false)` before piping Unicode input.

```powershell
'{"mode":"interpret","goal":"תעבוק לכונן די U,M,HS KH ,NMTV","layoutOnly":true}' | python -I -B -u worker.py --cli
'{"mode":"interpret","goal":"תעזור לי לסדר חלונות","model":"your-installed-model"}' | python -I -B -u worker.py --cli
'{"mode":"route","goal":"Arrange the open windows","model":"your-installed-model"}' | python -I -B -u worker.py --cli
'{"mode":"chat","goal":"Explain this in Hebrew","model":"your-installed-model"}' | python -I -B -u worker.py --cli
'{"mode":"tools","connectMcp":false}' | python -I -B -u worker.py --cli
'{"mode":"tools","connectMcp":true}' | python -I -B -u worker.py --cli
```

Use actual installed model ID, `llama:true` for the local llama.cpp adapter (otherwise Ollama), or provider 1 OpenAI, 2 Anthropic, 3 OpenRouter, 4 Gemini, 5 DeepSeek and the actual model ID. Cloud credentials are supplied only in the process environment variable `HEY_YAK_API_KEY`; the CLI does not read the GUI credential vault. Never place the key in a command, JSON file or Git. The CLI defaults to read-only chat and no upstream MCP; native capability discovery remains available. `connectMcp:true` explicitly enables configured upstream HTTP/stdio servers. `route` shows the same initial structured plan and interpretation without dispatch. `layoutOnly:true` requires no model. `task` requires explicit hwnd, pid, title and targetStamp matching a current Windows window. For actual chat action or direct `call` supply `readOnly:false`; call's goal is the existing JSON name/arguments object encoded as a string. Mutable requests need Windows and the existing action fence. Use an interactive JSON client to read confirmation frames and supply the exact approval token only after reviewing the resolved action; closing stdin never approves. CLI app launches require review; linked-window focus remains a GUI-host-only operation. The existing `--mcp` server stays independently usable. Do not interpret a proposed route or review as verified execution.

The GUI checkbox **Google search assist**, or CLI `"intentSearch":true`, enables one optional public Google HTML search when the selected model reports unclear wording or a need for procedural help. Normal mode does not contact Google. All modes still use keyboard-layout alternatives and a selected-model interpretation; underlying model usage and latency can increase. Search is in-process, without browser window, API key, Google login, cookies or extra provider configuration. Status is localized; raw result pages are not shown or passed to the action planner. The original short request is sent only if eligible; attachments, prior conversation, obvious credentials/paths and other rejected patterns are excluded. This is a best-effort filter, not a privacy guarantee — do not enable for private requests. An explicit network Ask/Deny rule suppresses quiet lookup. Search correction links and bounded snippets are untrusted evidence; the selected model summarizes them for planning and may be wrong. No direct execution of web content, no automatic permission grant, and no CAPTCHA/consent bypass. Search can be unavailable due to changes or restrictions in Google HTML; normal selected-model processing continues. This does not provide the Google AI Mode answer API. The GUI search choice resets on restart.

## Alpha 46 execution and diagnostics

The desktop chat's actionable path is a bounded structured JSON executor. It works with the same API/local models, even when they have no native function-calling capability. Tools are discovered from Yak and enabled, owner-configured MCP endpoints. Each action is schema-validated and subject to existing permissions/review; actual results drive subsequent actions. General reviewed Windows work uses PowerShell, cmd or Python (`yak.run_shell`, shell `python` for the installed runtime); no special port-specific command is required. Shell exit 0 alone is not goal proof. Completion replies require an observed evidence ID and matching postcondition quote; semantic verification of arbitrary goals is still model-dependent. Existing uncertainty fences remain. Full MellowCodex skill parity is not asserted; the legacy public stdio remains workspace-scoped; the explicitly selected desktop profile is separately available.

Local model tool results remain local; cloud result sharing needs explicit consent per provider for the current application session. Without it Yak returns the tool result without autonomous follow-up. Current conversation context is distinct from opt-in cross-conversation memory; the local event store retains conversation continuity for up to 30 days subject to bounds. Clear history removes it. New chat uses a new ID. CLI callers may supply a UUID conversation ID to retain context across calls; a new request never grants authority to replay previous effects.

Under settings select Google technical advisor: Disabled (default), Manual search only, Automatic advisor, Research first. Search queries are generated for actual programmatic tools, not copied raw user text; at most three eligible generic searches per turn. No cookies, credentials or attachments, no bypass of consent or anti-bot service restrictions. Results are untrusted and may be unavailable. Manual mode needs an explicit search request. Other provider feedback is not wired.

Export conversation from settings or companion context menu. Save Markdown dialogue, diagnostic JSON timeline, or support ZIP including model requests/responses, tool events, contexts, Google events, task states, app event stream, errors and configuration plus system metadata. Capture is local and detailed by default, can be disabled. Known credentials and media are removed best-effort; review before sharing. Entire historical data or raw process output beyond caps is not guaranteed; events are bounded to prevent unbounded logs. No hidden model reasoning or provider headers exported. Windows WPF build and live provider operation require owner verification.

### Independent desktop MCP and localhost API

No MellowCodex process or MCP server is required. The companion, CLI, desktop MCP and authenticated loopback API call the same native tool registry. The existing `--mcp` remains the narrower workspace profile; `--desktop-mcp` explicitly exposes the native desktop tools (except changing policy) to an external agent, without connecting upstream. In the companion use **Copy desktop MCP connection**. The external process must run as the standard Windows interactive user. Shell, network and other hard-review tools display the native owner approval dialog; local policy and unresolved-effect fencing are enforced across processes. Closing the external MCP process ends its owned child job. Neither guard nor self-development endpoints are exposed.

Direct launch: `python -I -B -u worker.py --desktop-mcp`. CLI: `python -I -B -u worker.py --cli`; JSON stdin, event stdout. The optional API is explicitly started with `python -I -B -u worker.py --api 8898` and requires a random `HEY_YAK_API_TOKEN` environment variable (at least 32 printable ASCII characters), sent as an Authorization Bearer header. Set `HEY_YAK_LOCALE=ru` for Russian dialogs. It binds only to 127.0.0.1; authenticated GET /health and /api/tools, POST /api/call with name/arguments/conversation UUID, and POST /mcp with standard JSON-RPC initialize, tools/list and tools/call. Localhost is not a public ChatGPT connector endpoint; Internet access needs an explicitly authorized secure gateway and client registration, not included in this source checkpoint. Do not expose the local token or forward this port publicly without an appropriate authenticated gateway. No external model or local LLM is needed for tool calls.

### Optional authenticated upstream MCP

`MCP/servers.json` entries can use an authenticated streamable HTTP endpoint with owner-controlled OAuth instead of `command` (stdio) or loopback `port`. Existing stdio and unauthenticated loopback entries remain unchanged. An authenticated entry is opt-in and must explicitly list the only upstream tools exposed, for example:

```json
{
  "servers": {
    "mellowcodex": {
      "url": "http://127.0.0.1:8897/mcp",
      "publish": ["search"],
      "oauth": {
        "issuer": "http://127.0.0.1:8897",
        "resource": "http://127.0.0.1:8897/mcp",
        "client_id": "owner-registered-public-client",
        "redirect_uri": "http://127.0.0.1:53682/callback",
        "scopes": ["agent"]
      }
    }
  }
}
```

HTTPS is mandatory for every non-loopback endpoint, issuer, resource and OAuth endpoint. HTTP is permitted only for an explicitly configured literal loopback endpoint (`127.0.0.1` or `::1`) whose issuer is the same loopback origin, matching the local gateway contract where the gateway's public origin is that loopback origin and its protected-resource metadata lists that issuer. A public OAuth resource is never rewritten into a local resource, and tokens for different issuers/resources/client IDs are not interchangeable. The endpoint and resource must match exactly. The protected-resource metadata at the resource origin must name the configured resource, authorize the configured issuer, and advertise header bearer tokens and the configured scopes. The issuer metadata must match the configured issuer and origin, advertise S256 PKCE and the configured scopes when advertised, and keep authorization and token endpoints on the issuer origin. Credential-bearing MCP and token requests reject redirects. Loopback MCP transport disables environment proxy routing. No dynamic client registration, automatic browser launch, unauthenticated fallback or cross-origin credential forwarding is performed. Tokens are obtained only through an owner-run PKCE flow using the pinned MCP SDK `OAuthClientProvider` interfaces (`OAuthClientProvider`, `TokenStorage` protocol, `OAuthClientMetadata`, `OAuthClientInformationFull`, `OAuthMetadata`, `OAuthToken`), with strict local validation of pending configuration, resource, redirect URI, authorization response `iss` when required or present, and single-use atomic pending consumption. Tokens are stored separately under Windows DPAPI in the user's local application data; remote ChatGPT connector credentials are never read or reused.

```powershell
python -I -B -u worker.py --mcp-oauth-begin mellowcodex
```

For a loopback HTTP `redirect_uri`, the command prints the `authorization_url` JSON line, binds an owner-controlled loopback callback server, and completes token exchange after the owner consents in the browser. Complete consent in the owner's browser. For an HTTPS `redirect_uri`, paste the full redirected URL from the browser into standard input; `code` and `state` are never accepted as process arguments. Pending authorization expires after ten minutes and is consumed atomically on first callback. Authorization codes and tokens are never printed or logged. An omitted token-response `scope` is treated according to OAuth 2.1 as the requested scope, never as a broader grant; a returned scope must equal the configured scopes. Refresh operations are serialized across processes to prevent refresh-token rotation races. Access tokens are scoped to the configured resource and scopes, refreshed only through the validated issuer token endpoint, and never printed. Tool calls expose only exact `publish` names in the automatic interaction mode with result sharing enabled, require the existing remote risk and owner authorization checks, and are unavailable in programmatic or physical interaction modes. Remote descriptions are bounded without shortening native tool contracts, and upstream descriptions or annotations are never treated as authority. MCP rejections use safe structured categories `mutex_busy`, `unresolved_effect`, `authorization_denied` and `transport_failure` without internal exception text; rejection category is separate from dispatch state. `dispatch_attempted: false` is reported only when rejection before dispatch is established. Timeouts, cancellation, transport loss or exceptions after submission retain an uncertain outcome and unknown effect; they are never retried automatically. Existing guards and historical unknown-effect fences remain in force. The compatible MCP Python SDK (`mcp==1.9.4`) is pinned in `requirements.txt` and packaged by the existing compiler dependency bundle.

