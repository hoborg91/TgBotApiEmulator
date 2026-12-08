# TSK-28 End-to-end tests (Done)

Build an automated end-to-end test that exercises the full record-and-replay
workflow (UST-1) against the real Emulator, the real Sample Bot and the generated
Postman collection. The only mocked part is the outbound Telegram call made by
`RecordingProxyMiddleware`.

**This addresses DBT-9 End-to-end tests:**

> "I find that it is increasingly annoying to add new features because I have to
> fulfill regression tests mostly manually."

## Goal

One test run should reproduce the manual flow from `readme.md` without a human:

1. Launch the Emulator (partly mocked).
2. Launch the Sample Bot aimed at the running Emulator.
3. Let the bot talk to the mocked Telegram through `RecordingProxyMiddleware`
   using a fixed, pre-recorded scenario.
4. Download the generated Postman collection, run it, and assert success.

Scope: **scenario 1 only**. The harness must make adding scenario 2, 3, ... a
drop-in exercise (add one fixture file, add one test case).

## Design

### Phase overview

| Phase | What runs | Operating mode |
| --- | --- | --- |
| 1. Record | Emulator + Sample Bot against mocked Telegram | `RecordingProxy` |
| 2. Replay | Postman collection (newman) against the same Emulator | `Emulator` |

### 1. Scenario fixture (JSON)

Replace the temporary `e2e/e2e-scenario-1.yml` with a curated
`e2e/scenarios/scenario-1.json`.

The JSON is kept free of escape noise by storing headers and bodies as **nested
JSON values** rather than as strings:

```json
{
  "name": "scenario-1",
  "comment": "(1) User texts \"hi\", bot replies text length; (2) user texts \"reaction\", bot sets reaction and replies text length",
  "exchanges": [
    {
      "request": {
        "verb": "POST",
        "method": "getMe",
        "headers": { "Host": "localhost:5134", "Content-Length": "0" },
        "body": null
      },
      "response": {
        "statusCode": 200,
        "body": { "ok": true, "result": { "id": 1234567890, "is_bot": true, "username": "bot_under_test" } }
      }
    }
  ]
}
```

Data fixes applied while converting from the recording:

- `"Content-Length":"Doe"` -> `"Content-Length":"2"`.
- `"language_statusCode":"en"` -> `"language_code":"en"`.

Matching rules:

- `verb` and `method` are asserted (strict, in order).
- `body` is compared **semantically** (`JsonNode.DeepEquals`); `null` and `""`
  are treated as equal.
- `headers` are stored for documentation only and are **never asserted** (the
  recording contains corrupted/redacted values such as `Host`).

### 2. Scenario playback mock

`ScenarioHttpMessageHandler : HttpMessageHandler` (test-only):

- Loads the fixture and keeps a FIFO cursor over `exchanges`.
- On `SendAsync`:
  - reads the outgoing body, derives the Telegram method from the URI path;
  - pops the next expected exchange and asserts `verb`/`method`/`body`;
  - returns `HttpResponseMessage` with the recorded `statusCode` and the
    response `body` serialized back to a UTF-8 JSON string.
- After the script is exhausted it returns benign responses (an empty
  `getUpdates` result), with a short delay so the still-polling bot does not spin
  the CPU, until the test switches the Emulator to `Emulator` mode.
- Exposes a `Task` that completes once every exchange has been consumed, plus
  the list of actually observed requests for diagnostics.

`ScenarioHttpClientFactory : IHttpClientFactory` returns an `HttpClient` backed
by the handler. It replaces the real factory registered by
`builder.Services.AddHttpClient()`.

### 3. In-process Emulator host

A test fixture hosts the Emulator in-process via `WebApplicationFactory<Program>`
but bound to a **real Kestrel socket** on `http://127.0.0.1:0`, so that an
external collection runner can reach it:

- `ConfigureWebHost`: `UseKestrel()` + `UseUrls("http://127.0.0.1:0")`; the actual
  port is read from `IServer`/`IServerAddressesFeature`.
- `ConfigureTestServices`: replace `IHttpClientFactory` with the scenario factory.
- Connection string is overridden to a unique temp SQLite file
  (`Data Source=<temp>.db`), deleted on teardown.
- The test project gains `InternalsVisibleTo` access to `Program` (the Emulator
  assembly already uses this pattern for `TgBotApiEmulator.Tests`).

> Fallback if `WebApplicationFactory` cannot be coaxed into a real socket:
> launch the Emulator as a child `dotnet <dll> --urls ...` process. This is not
> the preferred path (it needs a production-side hook) and is only a safety net.

### 4. Sample Bot refactor

`src/TgBotSample/Program.cs` is split so the logic is reusable:

- New `SampleBot.RunAsync(string token, string baseUrl, CancellationToken ct)`
  contains GetMe -> DeleteWebhook -> DropPendingUpdates -> subscribe handlers ->
  wait until cancellation.
- `Program.cs` keeps only the token/args parsing and the `Console.ReadKey` loop,
  delegating to `SampleBot.RunAsync`.
- This makes the bot runnable headless (no `Console.ReadKey` failure) when driven
  from tests, and lets the test project reference the bot.
- The Emulator must **not** depend on the bot; only the test project does.

### 5. Test orchestration

`EndToEndTests` (NUnit):

1. Create the temp DB and the in-process Emulator host; wait until ready.
2. Start the bot in-process: `_ = SampleBot.RunAsync(token, host.BaseUrl, botCt)`.
3. Await scenario completion, then wait until the recorded session holds the
   expected number of updates (poll `GET /test/sessions/{id}/updates`).
4. Download the collection: `GET /test/bot/{token}/postman-collection`.
5. Switch mode: `PUT /admin/operatingMode/{token}/Emulator`.
6. Run the collection (see 6).
7. Assert the run succeeded (exit code 0, no failed assertions).
8. Teardown: cancel the bot, dispose the host, delete temp files.

### 6. Running the collection

Use **newman** (`newman run <collection> --env-var emulatorUrl=<baseUrl>
--env-var botToken=<token>`), assert exit code 0, and surface stdout/stderr on
failure. Rationale vs `postman`: same runner engine, npm-installable, no login,
clean CI exit code. `justfile` keeps `postman collection run` for humans.

### 7. Build / CI wiring

- New project `src/TgBotApiEmulator.E2E.Tests` added to `TgBotApiEmulator.sln`.
- `just e2e` recipe (and inclusion in `just test`).
- Release workflow: `npm i -g newman` + `dotnet test` of the E2E project.

## Acceptance criteria

- `e2e/scenarios/scenario-1.json` exists and encodes the 8 recorded exchanges.
- The E2E test passes locally with `dotnet test src/TgBotApiEmulator.E2E.Tests`.
- The test fails clearly if the bot deviates from the recorded request sequence.
- The generated Postman collection runs green via newman; a non-zero newman exit
  fails the test.
- The Emulator project has no dependency on the Sample Bot; only the test project
  references it.
- No changes to Emulator runtime behaviour (the Telegram mock lives entirely in
  the test project).
- `dotnet build` / `dotnet test` of the existing projects stay green.

## Affected files

- `e2e/scenarios/scenario-1.json` (new; replaces `e2e/e2e-scenario-1.yml`)
- `src/TgBotApiEmulator.E2E.Tests/TgBotApiEmulator.E2E.Tests.csproj` (new)
- `src/TgBotApiEmulator.E2E.Tests/EndToEndTests.cs` (new)
- `src/TgBotApiEmulator.E2E.Tests/EmulatorHost.cs` (new)
- `src/TgBotApiEmulator.E2E.Tests/Scenario/*.cs` (new: model, loader, handler, factory)
- `src/TgBotSample/SampleBot.cs` (new)
- `src/TgBotSample/Program.cs` (refactor to call `SampleBot.RunAsync`)
- `src/TgBotApiEmulator/Program.cs` (`InternalsVisibleTo` for the new test assembly)
- `src/TgBotApiEmulator.sln` (add the new project)
- `justfile` (`e2e` recipe)
- `.github/workflows/release.yml` (install newman, run E2E tests)

## Risks / open points

- **Kestrel via `WebApplicationFactory`** is the main technical risk; verify early,
  fall back to a child Emulator process if needed.
- **Startup logging**: `Program.cs` calls `builder.Logging.AddElasticsearch()`.
  Confirm it does not throw/block when no Elasticsearch endpoint is configured.
- **`UseHttpsRedirection`**: with an HTTP-only Kestrel binding there is no HTTPS
  port, so no redirect should occur; verify.
- **Bot busy loop after the scenario ends**: mitigated by the mock's delayed empty
  `getUpdates` response.
- **Strictness**: the bot must keep producing the exact recorded sequence; any
  change to the Sample Bot requires re-recording the scenario.

## Result

- `e2e/scenarios/scenario-1.json` replaces the temporary `e2e/e2e-scenario-1.yml`.
- `src/TgBotApiEmulator.E2E.Tests` hosts the Emulator in-process on a real Kestrel port
  (`WebApplicationFactory<Program>.UseKestrel(0)`), replaces `IHttpClientFactory` with the
  scenario playback mock, and drives `SampleBot.RunAsync` against it.
- The Postman collection is generated and run with newman; a non-zero exit code fails the test.
- The collection's "Begin test run" switches the operating mode to `Emulator` and creates the
  test session, which also aborts the bot's in-flight recording-proxy poll, so no manual
  mode switch is needed.
- `dotnet test` on the solution is green: `TgBotApiEmulator.Tests` (29) and
  `TgBotApiEmulator.E2E.Tests` (1).
- Wired into `just test` and the release workflow (installs newman before the .NET tests).

## References

- docs/debt/DBT-9 End-to-end tests (Paid off).md
- docs/user-stories/UST-1 Record interaction with bot and replay it (Implemented).md
- docs/how-to.md
- readme.md
- e2e/scenarios/scenario-1.json
