import { remainingVisitBudgetMs } from "@cove-extensions/e2e";
import { test, expect, pollUntil, EXTENSION_ID, ROUTE } from "../lib/renamer-fixtures.mjs";

// The first visit makes Cove load the script of the page.
const COLD_START_BUDGET_MS = 120_000;

test(
  "disabling the extension removes it from the API and UI; re-enabling restores both",
  { tag: "@smoke" },
  async ({ page, baseUrl, api }) => {
    const before = await api.get("/api/extensions");
    expect(before.json.find((e) => e.id === EXTENSION_ID)?.enabled).toBe(true);

    const disable = await api.post(`/api/extensions/${EXTENSION_ID}/disable`);
    expect(disable.ok).toBe(true);

    const afterDisable = await api.get("/api/extensions");
    const disabledEntry = afterDisable.json.find((e) => e.id === EXTENSION_ID);
    // Disable keeps the entry in the list. Only uninstall removes it.
    expect(
      disabledEntry,
      "a disabled extension left the listing, which is uninstall's job",
    ).toBeDefined();
    expect(disabledEntry.enabled).toBe(false);

    // The tab is also missing while Cove still loads its extensions. Cove changes the address of an unknown tab
    // only after that.
    await page.goto(`${baseUrl}/settings/renamer`);
    await page.waitForURL((url) => !url.pathname.startsWith("/settings/renamer"), {
      timeout: remainingVisitBudgetMs(COLD_START_BUDGET_MS),
    });
    await expect(page.getByRole("button", { name: "Renamer", exact: true })).toHaveCount(0);

    const enable = await api.post(`/api/extensions/${EXTENSION_ID}/enable`);
    expect(enable.ok).toBe(true);

    const afterEnable = await api.get("/api/extensions");
    expect(afterEnable.json.find((e) => e.id === EXTENSION_ID)?.enabled).toBe(true);

    await page.goto(`${baseUrl}/settings/extensions/installed`);
    await expect(page.getByRole("button", { name: "Renamer", exact: true })).toBeVisible({
      timeout: remainingVisitBudgetMs(COLD_START_BUDGET_MS),
    });

    // The routes come back a moment after the enable answers, and the next test needs them.
    await pollUntil(
      () => api.get(`${ROUTE}/options`).then((answered) => answered.status),
      (status) => status === 200,
      { label: "the enabled extension to answer" },
    );
  },
);
