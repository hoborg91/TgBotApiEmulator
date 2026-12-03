# TSK-26 Session isolation during testing (DBT-8)

**This addresses DBT-8 complaints:**
- "it is increasingly frustrating to see test updates right after real updates in the same session"
- hard to distinguish (1) test and real updates and (2) test updates from different Postman collection runs

## Chosen design

**Postman collection run → new isolated session, auto-active after test ends.**

When a Postman collection run (test) starts for a bot token:
1. A new `TgSession` is created for that bot token hash.
2. The new session immediately becomes the current (active) session for the token (per `SettingsStorage.SetCurrentTgSessionAsync`).
3. `TgBotSettings.TestingRunActive` is set to `true` and `TgBotSettings.OperatingMode` is switched to `Emulator`. A new `TgBotSettings` entity is created unconditionally (the previous active one is deactivated but retained in the DB). `TgBotSettings` is immutable — `BeginTestRunAsync` never mutates an existing entity.
4. All updates recorded during the run are written to this new session only.
5. When the run ends, `TestingRunActive` is set to `false` and `OperatingMode` is restored from the previous settings entity (the one active before the test run started); the test session remains the current session (it does **not** revert to the initial session).

While `TestingRunActive` is `true` for a bot token, only the current (test) session may receive new updates. All other sessions for that token are blocked. Blocking is enforced at two layers:
- **Controller layer**: `POST /test/bot/{botToken}/sessions` and `POST /test/bot/{botToken}/sessions/{sessionId}/set-active` return `409 Conflict` while a test run is in progress.
- **Storage layer**: `ThrowIfTestRunInProgress` in `RecordBotRequestAsync`, `RecordTgServerResponseAsync`, and `RecordUpdateAsync` throws if `TestingRunActive` is `true` and the target session is not the current test session.

This keeps test updates isolated from real updates and from other Postman collection runs, and makes the newest test session the active one so replay/assert flows target it by default.

## Postman hook (automatic begin/end)

The Postman collection downloaded via `GET /test/bot/{botToken}/postman-collection` or `GET /test/sessions/{sessionId}/postman-collection` now includes two auto-generated requests:

- **First item:** `POST /test/bot/{botToken}/test-run/begin` — starts the test run (creates test session, sets `TestingRunActive = true`, sets test session active).
- **Last item:** `POST /test/bot/{botToken}/test-run/end` — ends the test run (sets `TestingRunActive = false`; test session stays active).

The `botToken` is pre-populated as a collection variable. No external caller is needed — the begin/end calls happen automatically when the collection is run in Postman/Newman. URLs are resolved via `IEndpointRegistry` (not hardcoded).

## Acceptance criteria

- `TgBotSettings` is immutable (all properties `{ get; init; }`).
- `TgBotSettings.TestingRunActive` flag added (bot-level, not per-session).
- `TgBotSettings.PreviousOperatingMode` removed — it is redundant because the previous settings entity remains in the DB (deactivated) and can be loaded to obtain the previous operating mode.
- `BeginTestRunAsync` sets `OperatingMode = Emulator` and creates a new `TgBotSettings` entity unconditionally (never mutates the existing active one).
- `EndTestRunAsync` sets `TestingRunActive = false` and restores `OperatingMode` from the previous settings entity; creates a new `TgBotSettings` entity (never mutates).
- `ITgBotSessionStorage` exposes `BeginTestRunAsync`, `EndTestRunAsync`, `IsTestRunInProgressAsync`, `GetSessionsByTokenAsync`.
- `IPostmanFacade.MakeUtf8Bytes` accepts `botToken` and prepends `begin test run` / appends `end test run` requests to the collection.
- Test-run endpoints accept `botToken` (not `botTokenHash`) as route parameter.
- During an active test run for a token:
  - recording proxied requests go to the test session only (enforced by `ThrowIfTestRunInProgress` in all three record methods);
  - other sessions for that token cannot receive new updates;
  - `POST /test/bot/{botToken}/sessions` returns 409 (conflict) while a run is in progress;
  - selecting a different session for that token returns 409 while a run is in progress.
- `SettingsStorage.SetCurrentTgSessionAsync` preserves `TestingRunActive` and `OperatingMode` across session switches by loading the previous settings entity (no `PreviousOperatingMode` property needed).
- When the run ends, `TestingRunActive` is `false`, `OperatingMode` is restored from the previous settings entity; the test session stays current/active for that token; the block is lifted.
- Test updates are stored under the new session and are not mixed with real/previous updates in the same session.

## Affected files

- `src/TgBotApiEmulator/Contracts/Monikers.cs` — added `TgBotId` strongly typed ID
- `src/TgBotApiEmulator/Storage/Contracts/Entities.cs` — added `TgBot` entity (`BotTokenHash`, `BotName`, `TgUserId`, `DtmCreated`); `TgBotSettings` made immutable (`{ get; init; }`); `PreviousOperatingMode` removed; `BotTokenHash`/`BotName`/`TgUserId` moved to `TgBot`; `TgBotId` FK added; `TgSession` gained `TgBotId` FK + `TgBotSettingsId` FK so sessions are linked to their bot and settings row and never orphaned; added `TgBotSettings.CreateSuccessor(...)` static factory so all successor-entity creation lives in one place
- `src/TgBotApiEmulator/Storage/Contracts/ISettingsStorage.cs` — added `ActivateSuccessorAsync(tgBotId, previous, successor, cancellationToken)` that centralizes the full TgBotSettings lifecycle: deactivate old active settings via bulk update, add new successor, save changes
- `src/TgBotApiEmulator/Storage/Contracts/ITgBotSessionStorage.cs` — replaced `IsSessionBlockedAsync` with `IsTestRunInProgressAsync(botTokenHash)`; `CreateTgSession` accepts `TgBotId` (required) + optional `TgBotSettingsId?`; added `GetOrCreateTgBotId(botTokenHash)`
- `src/TgBotApiEmulator/Storage/TgBotSessonContext.cs` — added `DbSet<TgBot>`; configured `TgBot`/`TgBotSettings`/`TgSession` relationships; added `TgBotId` converter
- `src/TgBotApiEmulator/Storage/TgBotSessionStorage.cs` — now implements both `ITgBotSessionStorage` and `ISettingsStorage` (unified aggregate storage); depends on `IRetranslatedRequestManager` instead of `ISettingsStorage` (no circular dependency); all `TgBotSettings` creation goes through `CreateSuccessor` + `ActivateSuccessorAsync`; `TgBot` created lazily via `GetOrCreateTgBotId`; `TgSession` stores both `TgBotId` and `TgBotSettingsId`
- `src/TgBotApiEmulator/Storage/SettingsStorage.cs` — **deleted**; merged into `TgBotSessionStorage`
- `src/TgBotApiEmulator/Program.cs` — DI registers `TgBotSessionStorage` as both `ITgBotSessionStorage` and `ISettingsStorage` (same instance per scope)
- `src/TgBotApiEmulator/Application/Postman/PostmanFacade.cs` — `MakeUtf8Bytes` accepts `botToken`, uses `IEndpointRegistry` for begin/end URLs, prepends begin / appends end test run requests
- `src/TgBotApiEmulator/Application/Postman/EndpointRegistry.cs` — added `GetTestRunBegin()` / `GetTestRunEnd()`
- `src/TgBotApiEmulator/Application/Postman/IEndpointRegistry.cs` — added `GetTestRunBegin()` / `GetTestRunEnd()` to interface
- `src/TgBotApiEmulator/Application/RecordingProxyFacade.cs` — added `BeginTestRunAsync`, `EndTestRunAsync`, `IsTestRunInProgressAsync` to `ISessionUpdateFacade` and implementation; depends on both `ITgBotSessionStorage` and `ISettingsStorage` (same runtime instance); `CreateSessionAsync` resolves `botTokenHash` → `TgBotId` via `GetOrCreateTgBotId`; `StorageToApplication` gets `BotTokenHash`/`BotName`/`TgUserId` from `TgBot` navigation on settings
- `src/TgBotApiEmulator/Controllers/TestController.cs` — 409 on create/select during active run; token-only `begin`/`end` endpoints; `GetPostmanCollectionAsync` passes `botToken` to `MakeUtf8Bytes`; removed `BeginTestRunAndGetPostmanCollectionAsync`
- `src/TgBotApiEmulator/Controllers/BotController.cs` — removed `[FromRoute]` from private `GetSessionIdAsync` helper (no effect on non-action method)

## References

- docs/debt/DBT-8 Session management during testing.md
- docs/tasks/TSK-16-allow-multiple-sessions-per-bot-token-schema.md (enables multiple sessions per token)
- docs/tasks/TSK-18-settings-storage-current-session-per-bot-token.md (current session per token)
- docs/tasks/TSK-20-api-endpoints-sessions-per-bot-token.md (session list/create/select endpoints)
- docs/tasks/TSK-21-webgui-session-list-multiple-sessions-per-token.md (WebGUI session management)
- docs/tasks/TSK-7-get-postman-collection-in-web-gui.md (Postman collection generation)
