import { test, expect } from "@playwright/test"
import { mockBackendEndpoints } from "./mockBackend"
import { SCREENSHOTS_DIR } from "./screenshotDir"
import { setTheme, screenshotPathForTheme } from "./setTheme"

const THEMES: ("light" | "dark")[] = ["light", "dark"]

test("smoke test: main page renders SessionList and Player", async ({ page }) => {
  await mockBackendEndpoints(page)

  await page.goto("/", { waitUntil: "networkidle" })

  // Bots are collapsed by default; expand a bot group to see its sessions.
  await page.getByText("…aaa111").click()
  await expect(page.getByText("Session #1")).toBeVisible()
  await expect(page.getByText("Open mocked session")).toBeVisible()
  await expect(page.getByText("Select a session to play it back.")).toBeVisible()

  for (const theme of THEMES) {
    await setTheme(page, theme)
    await page.screenshot({
      path: screenshotPathForTheme(
        SCREENSHOTS_DIR,
        "smoke-main-page",
        theme
      ),
      fullPage: true,
    })
  }
})
