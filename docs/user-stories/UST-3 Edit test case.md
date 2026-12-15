# UST-3 Edit test case

## User story

- **As a** developer testing the Telegram bot,
- **I want to** have an option to tune the Postman collection representing the bot session (and the corresponding regression test),
- **so that** I can make the regression test more or less strict (fragile).

## Use cases

### USC-3.1 Open test page

- **Given** the Emulator is running,
- **and given** the database contains records for the sample bot token used in this story (the session),
- **and given** the user sees the session of the bot in the web GUI,
- **when** the user wants to download the corresponding Postman collection,
- **then** the user visits the special test case page in the web GUI which
    - shows that Postman collection in a user friendly way,
    - allows to download the collection (which in turn makes the collection frozen),
    - allows to tune the collection before downloading,
    - allows to view the information about the runs of the Postman collection representing the test case.

#### Example of test case tuning for message

Given the session (and thus the test case) contains the assertion that the bot should send the message with the specific text. The user can
- change the expected text,
- replace the exact match with single or multiple "contains" condition,
- replace the exact match with regular expression.

### USC-3.2 Create multiple test cases for one session

- **Given** the Emulator is running,
- **and given** the database contains records for the sample bot token used in this story (the session),
- **and given** the database contains at least one frozen Postman collection for the session,
- **and given** the user sees the test case page (with the collection mentioned above) in the web GUI,
- **when** the user wants tune the collection,
- **then** the user sees a new test case which is similar to the previous one but is editable.

## Functional requirements

- Each test case is associated with one session. Each session may have zero to many associated test cases.
- Once the user downloads the Postman collection, the test case becomes frozen (not editable).
- Each Postman collection run is associated with one test case. Each test case may have zero to many associated Postman collection runs.
