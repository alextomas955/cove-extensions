// @ts-check
// Cove adds the widget to its home page through its own picker. The widget's reads are answered
// here, so no Whisparr is started.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import { SETUP_READY } from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { test } from "../../lib/whisparr-sync-fixtures.mjs";

const WHISPARR = "https://whisparr.invalid/base";

test("the home widget links Whisparr's queue, wanted and calendar pages", async ({
  page,
  baseUrl,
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
  await customize.click();
  await page.getByRole("button", { name: "Add Widget", exact: true }).click();
  await page.getByRole("searchbox", { name: "Search widgets", exact: true }).fill("Whisparr");
  await page.getByRole("button", { name: /^Whisparr Sync/ }).click();
  await page.getByRole("button", { name: "Done", exact: true }).click();

  const widget = page.getByRole("region", { name: "Whisparr Sync", exact: true });
  await expect(widget.getByText("2 items", { exact: true })).toBeVisible();
  for (const [name, path] of [
    ["Queue", "activity/queue"],
    ["Wanted", "wanted/missing"],
    ["Calendar", "calendar"],
  ]) {
    const link = widget.getByRole("link", { name: `Open ${name} in Whisparr`, exact: true });
    await expect(link).toHaveAttribute("href", `${WHISPARR}/${path}`);
    await expect(link).toHaveAttribute("target", "_blank");
  }
});
