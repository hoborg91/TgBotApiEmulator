import type { TgBot } from "@/app/page"

// Fixed, deterministic bots used across GUI tests.
export const MOCK_BOTS: TgBot[] = [
  {
    bot_token_hash: "aaa111",
    session_count: 1,
  },
  {
    bot_token_hash: "bbb222",
    session_count: 1,
  },
]
