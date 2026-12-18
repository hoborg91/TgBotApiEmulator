# Telegram Bot API Emulator

[![Release build](https://github.com/hoborg91/TgBotApiEmulator/actions/workflows/release.yml/badge.svg)](https://github.com/hoborg91/TgBotApiEmulator/actions/workflows/release.yml)

This is a framework for Telegram bot testing. It allows to decouple the part of development and testing cycle from Telegram infrastructure.

> **⚠ The project is in draft stage**
> - Messages and message reactions testing is supported. Other Telegram features (keyboards, inline keyboards, inline requests, polls and quizzes, checklists) are not supported — see [DBT-7](<./docs/debt/DBT-7 Support main Telegram features.md>).
> - Only the `getUpdates` (long polling) technique of bot update delivery from Telegram is supported. Webhook-based delivery is not supported.

## Example: regression testing

You can use the Emulator to record some proper interaction of users with the bot. Once you add new feature to the bot you can run that previously recorded flow to check if the flow is broken. This test can be saved as a Postman collection. Also it can be played in draft version of GUI.

```mermaid
sequenceDiagram
    title TgBotApiEmulator — How It Works

    actor Dev as Bot Developer
    participant Bot as Bot
    participant Emu as Emulator
    participant TG as Telegram Bot API
    participant CI as Postman / CI

    Note over Dev,CI: Phase 1 — Record
    Dev->>Bot: Interact with bot
    Bot->>Emu: Bot API call
    Emu->>TG: Forward
    TG-->>Emu: Response
    Emu-->>Bot: Response
    Note right of Emu: Call + response<br/>are recorded<br/>by Emulator

    Dev->>Emu: Ask for Postman collection
    Emu-->>Dev: regressionTest.json

    Note over Dev,CI: Phase 2 — Replay / Regression
    Dev->>CI: Run regression tests
    CI->>Emu: Replay recorded calls
    Emu->>Bot: Forward to bot
    Bot-->>Emu: Bot response
    Emu->>Emu: Assert response == recorded
    Emu-->>CI: Pass / Fail
    CI-->>Dev: Test report
```

### Phase 1. Prepare Postman collection for regression testing

1. Run the Emulator and your bot. Aim your bot at the Emulator (instead of Telegram servers). The default Emulator address is http://localhost:5134. Now the Emulator will translate the bot calls to Telegram servers, record both the calls and Telegram responses. The recorded responses become the expected values for regression assertions in Phase 2.

```pwsh
docker compose -f ./src/docker-compose.yml up --pull always
```

2. Interact with the bot as usual and utilize the bot functionality which you want to cover by regression tests. Once you done, make Postman collection representing that interaction via GUI (http://localhost:3000/) or command line. Example:

```pwsh
$Env:TOKEN = "1234567891:abcdefghijklmnopqrstuvwxyz123456789"
curl "http://localhost:5134/test/bot/$Env:TOKEN/postman-collection" -o regressionTest.json
```

> `1234567891:abcdefghijklmnopqrstuvwxyz123456789` is an example bot token. Replace it with your token.

### Phase 2. Run regression tests

1. Run the Postman collection you obrained earlier:

```pwsh
postman collection run regressionTest.json --env-var 'emulatorUrl=http://localhost:5134' --env-var "botToken=$Env:TOKEN"
```

During the run, the Emulator:
- receives requests from Postman,
- forwards them to the bot,
- compares the bot's responses with the recorded ones (assertion),
- reports mismatches as test failures.

2. Integrate the Postman collection to your development and testing cycle, if necessary.

3. Play the recorded workflow in the GUI (http://localhost:3000/) to visualize it.

<picture>
  <source srcset="./docs/screenshots/gui-general-261014-dark.png" media="(prefers-color-scheme: dark)">
  <img src="./docs/screenshots/gui-general-261014.png">
</picture>

> **Tip.** Restart your bot after integration testing. Otherwise it may lose some upcoming updates.

Refer to the [Overview](./docs/Overview.md) and other content of _./docs/_ folder for more information.
