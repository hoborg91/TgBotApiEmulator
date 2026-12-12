# DBT-11 Updates in emulator mode contain mocked credentials

**As a** developer of the Emulator **I find that it is increasingly** uncomfortable **to** record constant mocked IDs and credentials of update authors in `BotController` and `EmulatorController` **because** it can litter a session and make it hard to analyze it.

## Preliminary analysis

Affected code for the time of debt item created:

- `BotController`
    - `GetMeAsync`
    - `SendMessageAsync`
    - `SetMessageReaction`
- `EmulatorController`
    - `MessageAsync`
    - `SetMessageReactionAsync`
- `RecordingProxyFacade`
    - `RecordSendMessageAsync`
    - `RecordSetMessageReactionAsync`

In general all code which allows to record updates (both by bot and user in emulator mode) is affected.

For the `BotController` in most cases the true credentials (IDs and names) have been already collected (during conversation in recording proxy mode). Thus they can be retrieved from the database and substituted in updates. Same logic could be applied to `RecordingProxyFacade`.

For now `RecordingProxyFacade.SetBotCredentialsAsync` is called during `sendMessage` handling only. Is should be called during the handling of `getUpdates` and `setMessageReaction` to obtain the bot credentials as early as possible. Also one should check if this method can become private.

For the `EmulatorController` more analyzis should be applied. The most obvious option is to include credentials in input DTOs (`MessageRequest` and `MessageReactionRequest` for the time of debt item created). This credentials should be set in `ToPostmanItem` which has access to the real update recorded previously.

## Affected use cases

- UST-1 Record interaction with bot and replay it
    - USC-1.2 Open session in web GUI
