# MellowCodex comparative source review

## Scope

Read-only inspection of `E:/AI/repos/local-agent-hub` and the existing Hey Yak runtime. The desktop shortcut `MellowCodex - Start.lnk` points to `start.ps1` in that repository. No service was started or changed for this review. Source inspection establishes code paths, not live availability or universal correctness.

## Native execution

`hub/tools.py` defines the JSON schemas in `CATALOG` and dispatches in `execute` (line 222). For example, `app_find` at line 568 calls `Applications.find`. `hub/applications.py` lines 58–68 combine installed application metadata, desktop windows and process names. This is a direct inventory operation without mouse input. `app_open` delegates to `Applications.open`, which can activate an executable or existing window and checks a fresh window and foreground state (lines 110–155). Browser and accessibility actions have separate implementations. Some actions still require desktop interaction.

The normal model loop records intent in `hub/engine.py` lines 745–761, invokes `runner.execute`, then records the result at lines 793–795. This is distinct from the direct MCP route. `hub/mcp_gateway.py` lines 433–458 exposes `direct_action` and returns an admission receipt with `model_inference=False`. `hub/app.py` lines 1633–1638 calls `dispatch_native` and enqueues the task. `hub/development/commands.py` lines 39–55 checks the permitted tool and validates arguments against the native schema. `next_command` at lines 60–65 creates the exact tool call. `hub/engine.py` lines 447–456 consumes that call and returns a receipt after execution. No local model is needed for this path. The external caller supplies the tool and arguments.

## Evidence and completion

`hub/store.py` lines 136–159 records a pending action before execution and its result afterward. The recorded outcome defaults to `returned_unverified` and explicitly has `semantic_verified=False`. A cancelled or interrupted effect remains pending for reconciliation. `hub/development/commands.py` lines 68–84 validates the exact action and result but returns `awaiting_director_review` with `semantic_verified=False`. `hub/engine.py` lines 286–298 checks declared file criteria. Lines 675–688 distinguish verification and review; desktop tasks can remain in `waiting_review`. A successful tool return is therefore not proof of the entire user objective. `hub/direct_read_lane.py` lines 14–65 provides a bounded read lane with the same durable records and no automatic replay.

## MCP connectivity

`hub/mcp_gateway.py` constructs `MCPServer` at line 27, registers tools with `@mcp.tool`, and mounts the streamable HTTP app at line 917. Additional tool groups are registered at lines 759–966. `direct_action` is a concrete example of schema-derived tool exposure and result retrieval through task IDs. Authentication is configured at the server and local access is bound to loopback at line 996. Remote access needs a separately configured reachable HTTPS route and OAuth consent. This is primarily an MCP server facade. It does not establish that MellowCodex can consume arbitrary external MCP servers.

Hey Yak already has native tool dispatch and MCP support in `runtime_yak.py` lines 9630 onward, including catalog discovery and effect checks. `worker.py` lines 3006–3015 expose native tools and line 3591 dispatches through the MCP runtime. The existing process and window evidence paths should be retained. Compare the actual upstream connector configuration and permission model before adding any second client.

## Candidate improvements for supervisor review

1. Reuse the existing native application and process APIs where they provide evidence. Separate read-only inventory, window activation and physical input. Avoid importing MellowCodex application-specific workflows.
2. Consider a narrow direct tool execution path for externally selected operations, with durable request identity, result receipts and explicit unknown-effect handling. Preserve Yak's existing authorization and cancellation checks. MellowCodex's receipt proves execution scope only.
3. Reuse the current MCP integration where possible. Check whether the needed direction is Yak connecting to external servers, Yak exposing tools to clients, or both. Keep discovery, schema validation, permissions and output provenance explicit. Do not copy public relay or OAuth configuration into the local client.
4. Validate requested postconditions against fresh evidence. MellowCodex also retains human review for desktop outcomes, so its implementation does not establish a universal automatic completion solution.

No product source changes or physical tests were performed for this review. Recommendations await supervisor review.
