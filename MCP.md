# Hey Yak MCP | Alpha 32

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
