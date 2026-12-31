// @ts-check
// Cove adds the widget to its home page through its own picker. The widget's reads are answered
// here, so no Whisparr is started.
import { expect } from "@cove-extensions/e2e";
import { visit } from "@cove-extensions/e2e/visit";

import { SETUP_READY } from "../../../src/WhisparrSync.Ui/src/common/lib/testAnswers.ts";
import { LINK_IN_QUESTION } from "../../../src/WhisparrSync.Ui/src/settings/settingsCopy.ts";
import { answerRoute } from "../../lib/scripted-routes.mjs";
import { test } from "../../lib/whisparr-sync-fixtures.mjs";

const WHISPARR = "https://whisparr.invalid/base";

test("Cove's widget picker adds the Whisparr Sync widget to the home page, and its line opens Cove's list of the links in question", async ({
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

  // Cove's own route, which its lowest supported version does not have.
  await page.route("**/api/videos/match-results/bins", (route) =>
    route.fulfill({ json: [{ outcome: "LinkQuestioned", fromPercent: 95, count: 1 }] }),
  );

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
    // Cove draws each widget again after a save, and a press in that moment is lost.
    await visit(page, baseUrl, widget.getByText("2 items", { exact: true }), "the added widget");

    const listAsksForThem = () =>
      page.waitForRequest(
        (request) =>
          new URL(request.url()).pathname === "/api/videos/find" &&
          (request.postData() ?? "").includes("LinkQuestioned"),
      );
    const onThePress = listAsksForThem();
    await widget.getByRole("link", { name: `${LINK_IN_QUESTION}: 1 video`, exact: true }).click();
    await onThePress;
    const onAFirstLoad = listAsksForThem();
    await page.reload();
    await onAFirstLoad;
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
