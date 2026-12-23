# DBT-10 Remove redundant requests (Paid off)

**As a** developer of the Emulator **I find that it is increasingly** confusing **to** issue separate `GET /admin/operatingMode/hash/...` requests **because** it creates redundant network bandwidth burden.

## Preliminary analysis

The handler of the initial `GET /test/sessions` request could return information about operating mode also, so extra requests would not be required.

## Affected use cases

- UST-1 Record interaction with bot and replay it
    - USC-1.2 Open session in web GUI
