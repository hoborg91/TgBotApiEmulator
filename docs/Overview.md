# Overview

## Purpose

The Telegram Bot API Emulator is a framework for testing Telegram bots offline. It lets you decouple bot development and regression testing from the real Telegram infrastructure (api.telegram.org).

Instead of pointing your bot at Telegram servers, you point it at the Emulator (`http://localhost:5134`). The Emulator can operate in two modes, per bot token:

- **Recording proxy mode** (default): the Emulator forwards the bot's requests to the real Telegram servers, records both the requests and the responses, and returns the upstream body to the bot. You interact with the bot normally via a real Telegram client while the conversation is recorded.
- **Emulator mode**: the Emulator answers the bot's requests directly (no network to Telegram). The bot receives updates that were previously recorded (or injected via the Emulator's `/emulate` methods). You interact with the bot using the Emulator's own methods instead of a real Telegram client.

The typical regression-testing workflow is:

1. **Record** a conversation with the bot in recording proxy mode (Phase 1).
2. **Replay** it: run the recorded flow against the Emulator in Emulator mode, either as a Postman collection or through the web GUI player (Phase 2).

See `readme.md` for the end-to-end example, and `docs/How to.md` for the console commands.

## What the project contains

| Part | Location | What it does |
|------|----------|--------------|
| Server (backend) | `src/TgBotApiEmulator` | ASP.NET Core 10 API. Bot-facing endpoints (`/bot<token>/<method>`), admin endpoints (`/admin/...`), and test-only endpoints (`/test/...`). |
| Web GUI (frontend) | `src/tgbotapiemulator-webgui` | Next.js 15 app on port 3000. Session list on the left, message player on the right. |
| Sample bot | `src/TgBotSample` | A counting bot ("Text length: N") you can aim at the Emulator for manual testing. |
| Tests | `src/TgBotApiEmulator.Tests` | NUnit + Moq + in-memory SQLite. |
| Docs | `docs/` | User stories (UST), bugs (BUG), debt (DBT), tasks (TSK), terms, how-to. |

## How it works in general

1. A bot sends `getUpdates` / `sendMessage` / `setMessageReaction` / `getMe` / `deleteWebhook` to `http://localhost:5134/bot<token>/<method>`.
2. `RecordingProxyMiddleware` intercepts the request. In **RecordingProxy** mode it records the request + Telegram response and forwards upstream. In **Emulator** mode it lets ASP.NET controllers (`BotController`) handle the request directly.
3. Recorded traffic is stored in EF Core SQLite (no migrations; delete the `.db` file to reset). Each bot token gets its own operating mode, stored by SHA256 hash of the token.
4. The web GUI reads recorded sessions/updates via `/test/...` endpoints and renders them in a two-pane page: session list (left) + player (right).
5. A recorded conversation can be exported as a Postman collection (`/test/bot/<token>/postman-collection`) and replayed with Postman/newman against the Emulator in Emulator mode.

## Docs map

| Folder | Contents |
|--------|----------|
| `docs/user-stories/UST-*.md` | User stories |
| `docs/bugs/BUG-*.md` | Bugs and a stub template (BUG-N). |
| `docs/debt/DBT-*.md` | Technical and UX debt items and a stub template (DBT-N). |
| `docs/tasks/TSK-*.md` | Implementation tasks and a stub template (TSK-N). |
| `docs/How to.md` | Console commands to run the Emulator, WebGUI, sample bot, database cleanup, mode switching, Postman flows. |
| `docs/Terms.md` | Glossary of terms used in the user stories. |
| `docs/screenshots/` | GUI screenshots. |

## Key conventions

- Strongly typed IDs (`TgSessionId`, `TgSessionRecordId`, `UpdateOffset`, …) compare via `.Value`; their `<`/`>` operators throw.
- The `getUpdates` offset is a **queue position** (record primary key), not a Telegram update ID.
- Bot-produced updates (`isProducedByBot: true`) are stored but hidden from `getUpdates`; they are visible via `AssertController`.
- `.editorconfig` enforces `var` everywhere, `_camelCase`/`s_` field prefixes, and warnings-as-errors.
- **(Temporal)** No EF Core migrations: schema changes require deleting the local `*.db` file.
