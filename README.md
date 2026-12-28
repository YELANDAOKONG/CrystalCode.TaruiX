# Tauri + Vue + TypeScript + .NET

A desktop application template that combines a Vue/TypeScript WebView with a Rust Tauri host. The host starts a bundled .NET CLR in the same process and loads the `TauriApplication` managed assembly. Java/JVM hosting is deferred.

## Current status

- The backend project is `TauriApplication` in `backend/TauriApplication`.
- At startup, the Rust host uses `hostfxr` to initialize CLR and load the TauriApplication bridge entry points.
- TauriApplication registers Crystal Code session requests and an event stream through the in-process Bridge.
- Desktop startup opens the local workspace picker. The More menu offers a remote server connection. The browser client retains its existing connection form.
- Android and iOS are not currently supported by this repository's .NET host/build scripts.

## Prerequisites for desktop development

Install the tools required by Tauri and this repository:

- Node.js and pnpm
- Rust and the target platform's Tauri prerequisites
- .NET 11 SDK, because `backend/TauriApplication/TauriApplication.csproj` targets `net11.0`

The first Tauri build also needs network access to download the configured .NET package using Microsoft's official installer script.

## Run the desktop app

From the repository root:

```bash
pnpm install
pnpm tauri:dev
```

The first run prepares the configured runtime. Cargo's build script publishes the configured .NET backend projects before building Tauri.

For a release build:

```bash
pnpm tauri:build
```

To build the backend library without starting Tauri:

```bash
pnpm backend:build
```

## .NET solutions and project configuration

The repository has two .NET solutions:

```text
package.sln        # application/backend projects, currently TauriApplication
bridge.sln         # standalone Bridge framework project
```

Build either solution from the repository root:

```bash
dotnet build package.sln
dotnet build bridge.sln
```

Backend projects are listed in `tauri/dotnet-backend.json`. `base` and `outputBase` are relative to `tauri/`; each project's `project` path is relative to `base`. Projects publish to `outputBase/{name}`. Add new projects to that list to include them in development and Tauri builds. Each project that should be callable through the sample bridge must register routes through `IBridgeModule`; listing a project alone does not expose its APIs.

The desktop adapter requires the shared ASP.NET Core assemblies included in the `sdk` and `aspnetcore` runtime packages.

### Crystal Code desktop routes

`TauriApplication` hosts one Crystal Code `ServerSession` per desktop host. The session uses the local Crystal home and provider configuration. Its Bridge adapter runs entirely in process and opens no listening socket.

Send frames with the Tauri command `bridge_send` and read replies on `dotnet-bridge-frame`. Give each active call a unique string `id`. For example, open a workspace with a request frame like this.

```json
{"version":0,"type":"request","id":"open-1","method":"crystal.open","params":{"workspace":"/absolute/path/to/project"}}
```

Desktop accepts Crystal Code session flags on the executable, for example `tauri-app --provider local --model my-model --thinking high`. These defaults last for the app process. In the workspace picker, **Launch options → Standard** sets provider, model, thinking, approval and mode for the next new or resumed session. **Advanced** exposes all editable launch fields with search by CLI flag. Use one line per repeated value. Both views share one draft. Apply accepts the entire draft, and closing the dialog discards unconfirmed changes. Empty fields inherit process defaults, then saved configuration. Retrying an open preserves the overrides. Switching conversations in the sidebar starts a fresh runner when temporary overrides were supplied. The desktop sends these values in memory and never saves them to local storage or `config.json`. Explicit settings commands retain their normal persistence behavior.

History reads and moves use the same process-level `--home`, `--session-storage` and `--search-all-session-storages` as session startup. Only native process arguments may set these three options. The managed bridge rejects overrides from the UI. Run `node --test scripts/launch.test.mjs` with Node 24 to check flag coverage against the linked CrystalCode submodule.

The desktop home page uses `crystal.history` to group saved sessions by workspace. Refresh reads the session store again and preserves the current project, search and category. `crystal.history.move` accepts a saved session `id` and a `category` of `interactive`, `automation`, `archived` or `null` to restore the default. The session store checks its lock before editing. The project picker and session sidebar resume conversations by ID. A launch error dialog retains the selected workspace and session ID for retry.

The desktop host registers the built-in ChatGPT authentication integration alongside the provider connections. Existing Crystal login records are shared with the CLI. Rebuild the managed host and restart the desktop process after changing built-in registrations.

1. `crystal.open` starts asynchronously so the client can answer startup questions. Include `resume` with a saved session ID to continue it. Use `crystal.status` to read the state and any launch error.
2. Request `crystal.snapshot` and use its `lastSeq` as `after` in a `stream` frame for `crystal.events`. Each event carries the Crystal envelope in `params`. Use its `seq` for reconnection. On `resync`, fetch a fresh snapshot and subscribe again. A Bridge `cancel` frame with the stream ID ends that subscription.
3. Answer pending snapshot interactions or `interaction.opened` events through `crystal.answer` with `{"id":"<interaction id>","answer":{"trust":true}}` for an approved workspace trust prompt. The answer object depends on the interaction kind.
4. Once ready, send `crystal.input` with `{"text":"/help"}` or a message. Use `crystal.option` with string fields `id` and `value`, `crystal.interrupt` to stop a turn, and `crystal.recall` to recall queued input.
5. Await `crystal.close` before switching workspaces. Host shutdown also closes the session.

### Desktop operation catalog

`crystal.info` returns the registered Bridge methods, supported event types, interaction kinds and slash commands. Desktop code calls managed handlers directly. The operation signatures below identify the shared Crystal Code implementations. The adapter builds their argument and result buffers in memory. Rust and the WebView exchange only Bridge frames.

Use a flat JSON object for `params`. Supply route placeholders by name, together with the query or body fields used by that operation. Pass an empty object for parameterless methods. Supply a unique `clientRequestId` for each mutation that supports retries and reuse it when retrying the same action. A Bridge frame ID identifies one call. A request ID deduplicates an action within the session.

- `crystal.input` accepts either `text` or an ordered `content` array. An example is `{"content":[{"type":"text","text":"Describe this"},{"type":"attachment","kind":"image","number":1}]}`. Use the same parts for `crystal.draft`.
- `crystal.resources.upload` accepts `kind`, `name`, `base64` and optional `clientRequestId`. The kind is `image`, `audio`, `video` or `document`. Use the returned `kind` and `number` for `crystal.resources.get`. The result contains `mimeType` and either `base64` or `uri`.
- `crystal.export` accepts `format` (`markdown` or `json`) and `system` (boolean). The result contains `fileName`, `mimeType` and `text`.
- `crystal.interactions.resolve` takes the same `{id, answer}` object as `crystal.answer`. `crystal.options.set` accepts `{id, value, clientRequestId}`, supports boolean and string values and returns the updated catalog.
- Desktop lifecycle methods cover health (`crystal.status`), event delivery (`crystal.events`), queue recall (`crystal.recall`) and shutdown (`crystal.close`). The embedded desktop client has admin access. The network-only ticket and token operations are excluded.

| Bridge request | Shared Server operation |
| --- | --- |
| `crystal.info` | `GET /info` |
| `crystal.snapshot` | `GET /snapshot` |
| `crystal.session.stats` | `GET /session/stats` |
| `crystal.stats` | `GET /stats` |
| `crystal.input` | `POST /input` |
| `crystal.interrupt` | `POST /interrupt` |
| `crystal.queue.retract` | `POST /queue/retract` |
| `crystal.mode` | `POST /mode` |
| `crystal.verbose` | `POST /verbose` |
| `crystal.draft` | `PUT /draft` |
| `crystal.resources.upload` | `POST /resources/{kind}` |
| `crystal.resources.get` | `GET /resources/{kind}/{number}` |
| `crystal.quickPrompts` | `GET /quick-prompts` |
| `crystal.quickPrompts.send` | `POST /quick-prompts/{name}/send` |
| `crystal.side.cancel` | `POST /side/cancel` |
| `crystal.side.clear` | `POST /side/clear` |
| `crystal.children` | `GET /children` |
| `crystal.children.get` | `GET /children/{id}` |
| `crystal.export` | `GET /export` |
| `crystal.interactions` | `GET /interactions` |
| `crystal.interactions.resolve` | `POST /interactions/{id}` |
| `crystal.sessions` | `GET /sessions` |
| `crystal.sessions.category` | `PUT /sessions/{id}/category` |
| `crystal.models` | `GET /models` |
| `crystal.options` | `GET /options` |
| `crystal.options.set` | `PUT /options/{id}` |
| `crystal.agents` | `GET /agents` |
| `crystal.skills` | `GET /skills` |
| `crystal.mcp` | `GET /mcp` |
| `crystal.plugins` | `GET /plugins` |
| `crystal.bash.previews` | `GET /bash/previews` |
| `crystal.tasks` | `GET /tasks` |
| `crystal.tasks.logs` | `GET /tasks/{id}/logs` |
| `crystal.estimators` | `GET /estimators` |
| `crystal.estimator` | `GET /estimator` |
| `crystal.estimator.set` | `PUT /estimator` |
| `crystal.estimator.estimate` | `POST /estimator/estimate` |
| `crystal.estimator.statistics` | `GET /estimator/statistics` |
| `crystal.estimator.reset` | `DELETE /estimator/statistics` |
| `crystal.pursue` | `GET /pursue` |
| `crystal.pursue.checks` | `GET /pursue/checks` |
| `crystal.pursue.checks.get` | `GET /pursue/checks/{id}` |
| `crystal.pursue.configuration` | `GET /pursue/configuration` |
| `crystal.pursue.limits.set` | `PUT /pursue/limits/{name}` |

Run `dotnet run --file scripts/check-crystal-bridge.cs` to exercise the managed Bridge with a temporary workspace and isolated Crystal home. The check uses local slash commands and a one-pixel attachment. It compares the event catalog with Crystal Code and invokes every advertised method, including invalid-ID cases for absent tasks, children and saved sessions.

## Bundled .NET package

Edit `tauri/dotnet-runtime.json` to choose the exact version and one package:

```json
{
  "version": "11.0.101",
  "package": "sdk"
}
```

Use `sdk` or `aspnetcore` for TauriApplication. Crystal Code Server uses the Microsoft.AspNetCore.App shared framework for its in-memory handlers. The `runtime` package is available for hosts that only need Microsoft.NETCore.App. The selection controls which official .NET files are bundled; CLR is still initialized through the Rust `hostfxr` host. When `package` is `sdk`, `version` must be an SDK version such as `11.0.101`; for `runtime` or `aspnetcore` it is a runtime version such as `11.0.1`. Backend projects are published framework-dependent, not self-contained.

The wire codec is selected in `tauri/dotnet-bridge.json`:

```json
{
  "codec": "json",
  "host": {
    "project": "TauriApplication",
    "assembly": "TauriApplication",
    "type": "TauriApplication.TauriApplicationBridgeHost",
    "methods": {
      "initialize": "Initialize",
      "dispatch": "Dispatch",
      "shutdown": "Shutdown"
    }
  }
}
```

Choose `json` or `messagepack`. The `host` block selects the project, assembly, managed type, and native entrypoint names; `host.project` must match a project `name` in `tauri/dotnet-backend.json`. The configured entrypoints must implement the bridge ABI used by the template; developers configure that contract without editing Rust. The Cargo build script applies the selected codec on both sides of the Rust-to-.NET bridge. The WebView-to-Rust Tauri command/event boundary still uses Tauri's own JSON serialization.

The configured methods must be static Cdecl `UnmanagedCallersOnly` entrypoints with these signatures:

```csharp
int Initialize(int codecKind, nint sendToHost, nint context);
int Dispatch(byte* payload, int payloadLength);
int Shutdown();
```

The callback supplied to `Initialize` has the signature `int callback(nint context, byte* payload, int payloadLength)`. Input and callback buffers are borrowed for the duration of each call. The selected codec determines the frame bytes passed through this ABI.

The build currently recognizes these desktop Rust targets:

- macOS: `x86_64-apple-darwin`, `aarch64-apple-darwin`
- Linux: x64/arm64 GNU and musl targets
- Windows: x64/arm64 MSVC targets

The runtime preparation script rejects cross-OS runtime preparation. Build on the target operating system. Universal macOS builds are not supported by the current single-RID resource layout.

## Android and CoreCLR

Microsoft documents that .NET 11 Android applications use CoreCLR by default; .NET 10 and earlier use Mono by default. Android development requires the .NET 11 SDK and Android workload, plus Android SDK/NDK tooling. See Microsoft's [.NET for Android build properties](https://learn.microsoft.com/dotnet/android/building-apps/build-properties) and [Tauri Android prerequisites](https://tauri.app/start/prerequisites/).

That does **not** make Android work with this template today. The current Rust target map does not include Android triples, and `scripts/prepare-dotnet.mjs` downloads desktop runtime packages rather than Android workload runtime packs. Android also needs an Android-specific runtime packaging and native-host startup path. The .NET 11 desktop runtime configured in `dotnet-runtime.json` does not make Android work either. Android CoreCLR support needs a separate implementation and device/emulator validation before it can be advertised as supported.

## IDE

Recommended setup: VS Code with Vue - Official, Tauri, and rust-analyzer extensions.
