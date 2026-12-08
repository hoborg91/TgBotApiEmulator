# DBT-9 End-to-end tests (Paid off)

**As a** developer of the Emulator, **I find that it is increasingly**
- annoying **to** add new features **because** I have to fulfill regression tests mostly manually.

## Preliminary analysis

User stories should be covered by end-end tests.

## Affected use cases

- UST-1 Record interaction with bot and replay it

## Resolution

Paid off by TSK-28 (see docs/tasks/TSK-28-end-to-end-tests.md). An end-to-end test now
records the Sample Bot against a mocked Telegram (the only mocked part is the outbound
call of `RecordingProxyMiddleware`), then runs the generated Postman collection against
the same Emulator and asserts success. Scenario 1 is covered; additional scenarios can
be added as fixtures under `e2e/scenarios`.
