# Terms

This document defines the terms used in the user stories.

**Sample bot** — the sample bot from this repository. It counts the symbols in each received message. The user supplies the bot token when starting the bot.

**Postman collection** — a file that represents the recorded conversation between the user and the bot and can be replayed by Postman.

**Recording proxy mode (request retranslation on)** — an Emulator operating mode in which requests from the bot are forwarded to Telegram servers. Both those requests and the responses to them are saved to the Emulator database. The user can interact with the bot in the usual way, via a common Telegram client.

**Emulator mode (request retranslation off)** — an Emulator operating mode in which the Emulator acts as a terminal agent answering the bot's requests. The bot receives updates from the Emulator database. The user interacts with the bot using the Emulator's `/emulate` methods.

**The server** — the back-end part of the Emulator. It provides all the functionality, but can be accessed only via HTTP (e.g., cURL, Postman).

**The web GUI (graphical user interface)** — the front-end part of the Emulator. It provides a visual player for the recorded conversation.
