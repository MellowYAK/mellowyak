## Alpha.172 window activation

Window focus uses the existing identity-checked activation helper and reports whether the foreground change was confirmed. Stale window identities can be refreshed through window discovery.

## Alpha.172 saved-document verification

A verified application Save As receipt binds subsequent file readback to the saved destination. Matching filesystem evidence can establish the requested outcome alongside desktop observations.

## Alpha.172 accessibility input correction

Control observations prioritize actionable elements and report focus and text entry capabilities. The existing control dispatcher supports verified multiline Unicode input, explicit replacement and append operations, and guarded native input when accessibility writing is unavailable.

## Alpha.172 discovery and approval correction

Application discovery returns a request-scoped reference for launch, with executable identity revalidated before execution. Routine file operations respect the existing automatic approval setting and explicit policy restrictions.

## Alpha.172 general model-led execution

Desktop and filesystem requests share the primary model's tool loop. The model receives the original goal, relevant conversation, registered tool contracts and bounded observations. It selects and composes authorized operations and verifies their outcomes. The execution ledger retains receipts and prevents further mutations after an uncertain outcome until a matching observation is available. Tool permissions, cancellation and input ownership remain enforced by the existing dispatcher. Program Memory remains deferred.

## Alpha.171 explicit destination naming

The compound request path recognizes a trailing explicit filename and preserves it over a generic request for a new file. Existing destination protection remains active. Live verification is pending.

## Alpha.170 desktop request routing

Recognize Hebrew action conjunctions and punctuation in explicit open-and-type requests. The existing bound-window dispatcher handles the complete request. The support trace showed repeated unavailable targets and no keyboard dispatch. Live verification remains pending.

## Alpha.169 visible conversation and launch verification

Keep the chat card visible during desktop work without forcing it above the target. Launch preview checks the existing discovery digest and revalidates the executable instead of repeating a literal goal-name check. Live verification is pending.

## Alpha.168 named save requests

Explicit named saves without a folder use the existing authorized Save As path in Documents. The destination must be new. The support trace showed a menu click followed by control inspection, with no Save As dispatch. Live verification remains pending.

## Alpha.167 document selection recovery

Prefer a unique empty document over other edit controls. When no unique empty target is available, request a new document once without replacing existing content. Live verification is pending.

## Alpha.166 continuous desktop execution

Launch verification uses bound accessibility controls instead of requiring a screenshot. Literal Hebrew compound requests retain the requested typing and save steps through the existing dispatcher. Live verification is pending.

## Alpha.165 desktop observation policy

Desktop snapshots are classified as read-only, preserving explicit policy decisions. Replanning after a repeated inspection can select the same tool with different arguments. Live completion remains unverified.

## Alpha.164 owned menu observation

The shared accessibility inspector includes visible native menus owned by the verified target. Hybrid input readback uses the same window's accessibility controls when screenshots may be obstructed. Input is not replayed. Applications without accessible menus or usable captures can still require another observation method. Windows acceptance remains pending.

# A1 — Persistent core and execution fence

## Alpha.163 global interaction modes

The existing preference now applies across desktop operations. Automatic mode prefers authorized programmatic controls with physical fallback before uncertain dispatch. Programmatic and physical modes constrain the corresponding dispatch paths. Contextual follow-ups include scoped current-window controls. Build and live acceptance are recorded separately.

Foreground window tracking supports implicit follow-ups. Literal open, type and save requests retain all three steps through the existing dispatcher.

Live checks exposed a common Save dialog filename commitment failure and repeated review prompts for scoped observations. Automatic mode now uses guarded physical filename entry for that dialog. Scoped observations use the existing automatic approval path when no explicit policy requires review.

A contextual follow-up exposed an invalid Windows maximized-state API call in window observation. Window placement now supplies that state consistently for observation, launch and presentation.

Implicit requests to open a named view in the current application resolve a unique visible control through the existing dispatcher and check the resulting view. The mode selector presents programmatic, automatic and physical modes in that order while retaining stored preferences.

A programmatic-only Save As check exposed the same filename commitment issue. The programmatic path now updates the verified native edit and sends its change notification before invoking Save.

## Alpha.162 desktop interaction

Shared persistent controls expose desktop permissions and automatic execution in Settings and Interaction. Literal open-and-type requests verify control text, and active control clicks use the native pointer dispatcher. Managed browser scrolling and label inspection reuse the existing browser lane. Live acceptance remains separate from the build.

Explicit Save As requests for new text files use the linked window's physical menu and owned dialog. Scoped identity and destination checks remain in the existing policy dispatcher.

## Alpha.161 visual context awareness

Global visual awareness respects existing capture and sharing permissions. The worker supplies monitor geometry, cursor and bound window evidence to the existing planner and uses scoped observations for verification. Screenshots are held in memory. Alternate vision requires explicit authorization. A focused Windows fixture covers the observation-to-input pipeline. Owner acceptance remains separate.

## Alpha.160 native desktop execution

Native launch, window binding, capture geometry and input observation share the existing authorization path. Bounded recovery and structural diagnostics distinguish native failures and uncertain input outcomes. A focused Windows fixture verifies discovery through mouse and Unicode input readback. Publication and installation remain separate from owner acceptance.

## Alpha.159 tool contract integration

Registered tool schemas now drive streamed and final action validation. Schema corrections retain the task and prior observations, and internal contract failures remain distinct from provider failures. Support exports include structural rejection and dispatch metadata. Focused integration checks use the real policy dispatcher with simulated native input.

## Alpha.158 global agent routing

Agent Tools persists in the user profile and gates autonomous execution. Disabling it stops active agent work. Compound launch plans retain the original goal and require outcome evidence through the existing dispatcher. Local discovery precedes optional remote discovery. Focused simulated routing checks passed. Build and publication use YakCompiler. Live installation and owner acceptance remain separate.

## Alpha.157 streaming execution

The provider stream reader now decodes SSE and UTF-8 incrementally. A separate record scanner recognizes complete leading JSON objects and hands validated actions to the existing dispatcher. Intentional handoffs have distinct diagnostics. Tool discovery is reused and native receipt metadata is retained with observations. Focused parser checks passed. Windows build and publication follow the compiler workflow. Owner desktop acceptance remains pending.

## Alpha.156 input cleanup recovery

Native input tracks acknowledged downs and checks physical input before releasing owned inputs. Local process markers survive forced termination and require explicit cleanup review before further changes. WPF Stop checks the worker marker after bounded shutdown. Runtime behavior and owner acceptance remain unverified.

## Alpha.155 cancellation and input lifetime

The WPF Stop and timeout paths signal the per-worker cancellation event before forced termination. The worker polls inherited control pipes during approval waits and interrupts model response reads. The serialized native lane tracks accepted key and button downs and releases them during cooperative cleanup. Forced process termination can bypass cleanup. Unknown effects remain fenced for review. Runtime acceptance is pending.


Status: IN_PROGRESS. Date: 2026-12-19. Source version: alpha.39 on main. Original target: attached Hey Yak roadmap stage A1, not a new stage number. Base: alpha.32.

## Implemented source

Unreleased alpha.155 adds cancellation checks at the streamed-action handoff and after approval before dispatch. Cooperative shutdown, blocked network reads and native input cleanup are incomplete. The source is not built or published; installation and acceptance are unverified. Continue cancellation and cleanup before release.

An active streaming read attempts socket shutdown on cancellation; cancelled requests are not returned to the warm pool. Forced-termination cleanup and cancellation during connection setup remain open. Source syntax was checked; runtime behavior is unverified.

Alpha 34 private inherited-pipe core, per-request mutex release, clean-completion handshake, job lifetime and global Stop; alpha 39 class policy.

## Verification and remaining tasks

Python syntax and static translation-key checks passed. No Windows build, installation, live external service or customer acceptance was performed by the agent (owner-side YakCompiler workflow). Named-pipe service alternative, independent background jobs, clipboard save/restore, WGC, complete policy UI and desktop-native enforcement.

## Next action

Resume from the missing items above using the existing implementation; consult PROJECT_HANDOFF.md and VER/VERSIONINFO.md for source checkpoints. Keep runtime files and secrets outside Git. Do not claim stage completion or a deployed version until its actual conditions are met.
