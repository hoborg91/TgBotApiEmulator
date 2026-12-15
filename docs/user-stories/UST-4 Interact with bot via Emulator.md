# UST-4 Interact with bot via Emulator

## User story

- **As a** developer testing the Telegram bot,
- **I want to** have an option to interact with the bot using the Emulator (not the real Telegram client and servers),
- **so that** I can get rid of the dependency on the real Telegram infrastructure.

## Use cases

### USC-4.1

- **Given** the Emulator is running,
- **and given** the database contains records for the sample bot token used in this story (the session),
- **and given** the user sees the session of the bot in the web GUI,
- **and given** the bot is operating in Emulator mode (retranslation off),
- **when** the user sends a message (or invokes other Telegram functionality),
- **then** the bot receives the corresponding update.
