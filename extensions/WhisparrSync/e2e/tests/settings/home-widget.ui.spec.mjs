// @ts-check
// Cove adds the widget to its home page through its own picker. The widget's reads are answered
// here, so no Whisparr is started.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import { SETUP_READY } from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { test } from "../../lib/whisparr-sync-fixtures.mjs";

const WHISPARR = "https://whisparr.invalid/base";

test("Cove's widget picker adds the Whisparr Sync widget to the home page", async ({
  page,
  baseUrl,
  api,
}) => {
  await answerRoute(page, "GET", "setup", () => SETUP_READY);
  await answerRoute(page, "GET", "activity", () => ({
    queueCount: 2,
    lastImportAtUtc: null,
    pages: {
      queue: `${WHISPARR}/activity/queue`,
      wanted: `${WHISPARR}/wanted/missing`,
      calendar: `${WHISPARR}/calendar`,
    },
  }));

  const customize = page.getByRole("button", { name: "Customize", exact: true });
  await visit(page, baseUrl, customize, "the home page");
  // Other tests share this Cove, so its home page is put back at the end.
  const [{ id }] = (await api.get("/api/dashboards")).json;
  const before = (await api.get(`/api/dashboards/${String(id)}`)).json;
  try {
    await customize.click();
    await page.getByRole("button", { name: "Add Widget", exact: true }).click();
    await page.getByRole("searchbox", { name: "Search widgets", exact: true }).fill("Whisparr");
    await page.getByRole("button", { name: /^Whisparr Sync/ }).click();
    const saved = page.waitForResponse(
      (response) =>
        new URL(response.url()).pathname === `/api/dashboards/${String(id)}` &&
        response.request().method() === "PUT",
    );
    await page.getByRole("button", { name: "Done", exact: true }).click();
    await saved;

    const widget = page.getByRole("region", { name: "Whisparr Sync", exact: true });
    await expect(widget.getByText("2 items", { exact: true })).toBeVisible();
  } finally {
    const { version } = (await api.get(`/api/dashboards/${String(id)}`)).json;
    const restored = await api.put(`/api/dashboards/${String(id)}`, {
      name: before.name,
      expectedVersion: version,
      widgets: before.widgets,
    });
    expect(restored.status, restored.text).toBe(200);
  }
});
